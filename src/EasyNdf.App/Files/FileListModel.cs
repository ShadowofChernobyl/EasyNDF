using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;
using EasyNdf.Engine;
using EasyNdf.Engine.Export;
using EasyNdf.Engine.Ndf;
using EasyNdf.App.Text;

namespace EasyNdf.App.Files;

/// <summary>
/// The file list behind the Files tab: its rows, which are shown and in what order, which are selected, and the
/// buttons' states. The screen (Pages/FilesPage.xaml) shows it and passes the clicks on.
/// </summary>
public sealed class FileListModel : INotifyPropertyChanged
{
    private readonly List<FileEntry> entries = [];
    private readonly Dictionary<FileEntry, FileRow> rowOf = [];
    private FileRow? lastClicked;
    private int nextId = 1;

    /// <summary>Starts an empty list.</summary>
    public FileListModel()
    {
        Refilter(); // so the empty list says "No files yet"
        // the Mods column marks a mod in a conflict with ⚠, found by a run
        Mods.ModConflictList.Changed += () =>
        {
            foreach (FileRow row in rowOf.Values) row.Refresh();
        };
    }

    /// <summary>
    /// Raised when something the app keeps between sessions has changed: the columns, their order or widths, the sort,
    /// or "Group by folder". The page saves them (see <see cref="SaveView"/>).
    /// </summary>
    public event Action? ViewChanged;

    /// <summary>
    /// Raised when files are added to the list or taken out of it, so what offers the listed files (the rule window's
    /// Property scan, a Lookup rule's other file) can offer them again.
    /// </summary>
    public event Action? FilesChanged;

    /// <summary>Raised for each listed row a newly added file replaced: a File Editor tab showing it reads it again.</summary>
    public event Action<FileEntry>? RowReplaced;

    /// <summary>
    /// Takes the view the app saved last time: columns, order and sort from the settings (the HTML app's <c>cols</c>,
    /// <c>sort</c> and <c>groupFolders</c>, and the "Show only" choice, <c>showOnly</c>), and column widths from what it
    /// remembers (<c>cols.jobsCols</c>).
    /// </summary>
    public void LoadView(JsonObject settings, JsonObject state)
    {
        if (settings["cols"] is JsonObject columns)
        {
            List<FileColumn> order = IdsToColumns(columns["order"] as JsonArray);
            AddNewColumns(order);
            columnOrder = order;
            hiddenColumns = [.. IdsToColumns(columns["hidden"] as JsonArray)];
        }
        if (settings["sort"] is JsonObject sort && FileColumnIds.FromId((string?)sort["id"]) is FileColumn sortColumn && FileListView.CanSort(sortColumn))
        {
            SortColumn = sortColumn;
            SortAscending = sort["dir"]?.GetValue<int>() != -1;
        }
        groupByFolder = settings["groupFolders"]?.GetValue<bool>() == true;
        // kept by name, so a choice added later doesn't shift the saved one
        if (Enum.TryParse(settings["showOnly"]?.GetValue<string>(), out ShowOnly saved) && Enum.IsDefined(saved)) showOnly = saved;
        if (state["cols"]?["jobsCols"] is JsonObject widths)
        {
            manualWidths = [];
            foreach (var (id, width) in widths)
                if (FileColumnIds.FromId(id) is FileColumn column && width?.GetValue<double>() is double value && value >= NarrowestColumn)
                    manualWidths[column] = value;
        }
        Refilter();
    }

    /// <summary>
    /// Columns the saved order does not have yet (added in a later version, such as Armory) go where a new list has
    /// them: before the next column that comes after them there, else at the end.
    /// </summary>
    private static void AddNewColumns(List<FileColumn> order)
    {
        for (int at = DefaultColumnOrder.Length - 1; at >= 0; at--)
        {
            FileColumn column = DefaultColumnOrder[at];
            if (order.Contains(column)) continue;
            int next = DefaultColumnOrder.Skip(at + 1).Select(later => order.IndexOf(later)).FirstOrDefault(place => place >= 0, -1);
            if (next < 0) order.Add(column);
            else order.Insert(next, column);
        }
    }

    /// <summary>Writes the view into the settings and what the app remembers, in the HTML app's form.</summary>
    public void SaveView(JsonObject settings, JsonObject state)
    {
        settings["cols"] = new JsonObject
        {
            ["order"] = new JsonArray([.. columnOrder.Select(c => (JsonNode)FileColumnIds.Id(c))]),
            ["hidden"] = new JsonArray([.. columnOrder.Where(hiddenColumns.Contains).Select(c => (JsonNode)FileColumnIds.Id(c))]),
        };
        settings["sort"] = new JsonObject { ["id"] = FileColumnIds.Id(SortColumn), ["dir"] = SortAscending ? 1 : -1 };
        settings["groupFolders"] = groupByFolder;
        settings["showOnly"] = showOnly.ToString();
        if (state["cols"] is not JsonObject remembered) state["cols"] = remembered = [];
        if (manualWidths is null) remembered.Remove("jobsCols");
        else remembered["jobsCols"] = new JsonObject(manualWidths.Select(pair => KeyValuePair.Create(FileColumnIds.Id(pair.Key), (JsonNode?)pair.Value)));
    }

    private static List<FileColumn> IdsToColumns(JsonArray? ids) =>
        ids is null ? [] : [.. ids.Select(id => FileColumnIds.FromId((string?)id)).OfType<FileColumn>().Distinct()];

    /// <summary>
    /// The mods, their switches or their rule sets changed (see <see cref="AppData.ModsChanged"/>): which mods run on each
    /// file is worked out again. A row whose mods changed loses its last message, which was about other rules. Returns
    /// the rows to read now: those with rules that have not been read.
    /// </summary>
    public IReadOnlyList<FileEntry> FollowMods()
    {
        static bool SameMods(IReadOnlyList<ModOnFile> before, IReadOnlyList<ModOnFile> now)
        {
            if (before.Count != now.Count) return false;
            for (int i = 0; i < now.Count; i++)
                if (before[i].Mod != now[i].Mod || before[i].HasArmoryChanges != now[i].HasArmoryChanges || !before[i].RuleSets.SequenceEqual(now[i].RuleSets)) return false;
            return true;
        }
        // each file's mods before are held against those now as they are: put together as text for every file, twice, it
        // took longer than working them out. Tuned for speed: Keep it that way when tidying.
        List<IReadOnlyList<ModOnFile>> before = [.. entries.Select(entry => entry.ModsOnFile)];
        MarkModsOnFiles(entries);
        for (int i = 0; i < before.Count; i++)
            if (!SameMods(before[i], entries[i].ModsOnFile)) entries[i].ClearMessage();
        Refilter();
        return entries.Where(e => e.Source is not null && e.HasRules && !e.Scanned).ToList();
    }

    /// <summary>
    /// What files are sorted by in the Armory column, for one sort (see <see cref="FileListView.ArmoryKeys"/>): the
    /// letters of the parts with rules for each file, such as "DU" (<see cref="FileRunner.ArmorySortKey"/>). A file
    /// whose name no Armory rule of its game names has none, and sorts as such at once: going through every rule of
    /// every part for each of the thousands of files made sorting by Armory take more than a second. The names the
    /// rules name are worked out once for the sort, for each game. The game's dictionary (UNITS.csv) is always looked
    /// at whole, as rules give it texts without naming it. Tuned for speed: the names are worked out once per sort.
    /// Keep it that way when tidying.
    /// </summary>
    public static Func<FileEntry, string> ArmorySortKeys()
    {
        var namedByRules = new Dictionary<GameTitle, IReadOnlySet<string>>();
        return entry =>
        {
            if (!Data.Divisions.DivisionExtras.IsNamesFile(entry.Name, entry.Game))
            {
                if (!namedByRules.TryGetValue(entry.Game, out IReadOnlySet<string>? named))
                    namedByRules[entry.Game] = named = FileRunner.FilesWithArmoryRules(entry.Game);
                if (!named.Contains(entry.Name)) return "";
            }
            return FileRunner.ArmorySortKey(entry);
        };
    }

    /// <summary>
    /// Works out which mods run on each of these files (<see cref="FileEntry.ModsOnFile"/>), and whether the Armory has
    /// changes for them. The mods are looked at once for the whole list, as a list can hold thousands of files.
    /// </summary>
    private static void MarkModsOnFiles(IEnumerable<FileEntry> files) => MarkModsOnFiles(files, FileRunner.ArmoryFilesByMod());

    /// <summary>
    /// Works out which mods run on each of these files, with the files each mod's Armory presets have rules for already
    /// worked out (<see cref="FileRunner.ArmoryFilesByMod"/>), so files added one by one can share them.
    /// </summary>
    private static void MarkModsOnFiles(IEnumerable<FileEntry> files, List<FileRunner.RunningMod> armoryFiles)
    {
        foreach (FileEntry entry in files)
        {
            entry.ModsOnFile = FileRunner.ModsOn(entry, armoryFiles);
            entry.HasDivisionRules = entry.ModsOnFile.Any(mod => mod.HasArmoryChanges);
        }
    }

    /// <summary>Every column, in the order they come in; the Columns popup lists them so.</summary>
    public IReadOnlyList<FileColumn> ColumnOrder => columnOrder;
    private List<FileColumn> columnOrder = [.. DefaultColumnOrder];

    /// <summary>The columns in the order a new list has them, as the HTML app's <c>COLS</c>.</summary>
    private static readonly FileColumn[] DefaultColumnOrder =
        [FileColumn.On, FileColumn.Number, FileColumn.File, FileColumn.Size, FileColumn.Lines, FileColumn.Modified, FileColumn.Armory, FileColumn.Mods, FileColumn.ExportFolder, FileColumn.Status];

    /// <summary>The columns the Columns popup has hidden. Source file is always shown.</summary>
    private HashSet<FileColumn> hiddenColumns = [FileColumn.Lines, FileColumn.Modified, FileColumn.ExportFolder];

    /// <summary>The columns shown, in their order.</summary>
    public IReadOnlyList<FileColumn> ShownColumns => columnOrder.Where(c => c == FileColumn.File || !hiddenColumns.Contains(c)).ToList();

    /// <summary>Whether a column is shown.</summary>
    public bool IsShown(FileColumn column) => column == FileColumn.File || !hiddenColumns.Contains(column);

    /// <summary>
    /// Column widths set by dragging the lines between the headings; null while the columns fit themselves. Once one
    /// line is dragged, every column keeps a width of its own.
    /// </summary>
    private Dictionary<FileColumn, double>? manualWidths;

    /// <summary>The narrowest a dragged column can be.</summary>
    public const double NarrowestColumn = 28;

    /// <summary>A column's width when it has none of its own yet (the HTML app's <c>COLS[id].w</c>).</summary>
    private static double StartingWidth(FileColumn column) => column switch
    {
        FileColumn.On => 40, FileColumn.Number => 44, FileColumn.File => 240, FileColumn.Size => 80, FileColumn.Lines => 70,
        FileColumn.Modified => 130, FileColumn.Armory => 92, FileColumn.Mods => 240, FileColumn.ExportFolder => 220, _ => 300,
    };

    /// <summary>A Columns popup checkbox: shows or hides a column. A hidden column the list was sorted by gives way to Source file.</summary>
    public void SetColumnShown(FileColumn column, bool shown)
    {
        if (column == FileColumn.File) return;
        if (shown) hiddenColumns.Remove(column);
        else hiddenColumns.Add(column);
        if (!shown && SortColumn == column) { SortColumn = FileColumn.File; SortAscending = true; }
        Refilter();
        ViewChanged?.Invoke();
    }

    /// <summary>A heading dropped on another: moves its column before that one, or after it when dropped on its right half.</summary>
    public void MoveColumn(FileColumn moved, FileColumn target, bool after)
    {
        if (moved == target) return;
        columnOrder.Remove(moved);
        columnOrder.Insert(columnOrder.IndexOf(target) + (after ? 1 : 0), moved);
        Refilter();
        ViewChanged?.Invoke();
    }

    /// <summary>"Reset columns": every column shown, in the first order, sorted by Source file, with automatic widths.</summary>
    public void ResetColumns()
    {
        columnOrder = [.. DefaultColumnOrder];
        hiddenColumns = [];
        SortColumn = FileColumn.File;
        SortAscending = true;
        manualWidths = null;
        Refilter();
        ViewChanged?.Invoke();
    }

    /// <summary>
    /// A column's line was dragged: from now on every column keeps its own width, starting from what it has now.
    /// </summary>
    /// <param name="current">Each shown column's width as drawn.</param>
    public void KeepColumnWidths(IReadOnlyDictionary<FileColumn, double> current) =>
        manualWidths ??= current.ToDictionary(pair => pair.Key, pair => Math.Max(NarrowestColumn, Math.Round(pair.Value, MidpointRounding.AwayFromZero)));

    /// <summary>A column's line was let go: its width is kept for next time.</summary>
    public void ColumnWidthsSettled() => ViewChanged?.Invoke();

    /// <summary>The width a dragged column now has.</summary>
    public void SetColumnWidth(FileColumn column, double width)
    {
        manualWidths ??= [];
        manualWidths[column] = Math.Max(NarrowestColumn, Math.Round(width, MidpointRounding.AwayFromZero));
        Changed();
    }

    /// <summary>The width a column has, for dragging its line: its own when it has one, else where it starts from.</summary>
    public double ColumnWidthFor(FileColumn column) => manualWidths?.GetValueOrDefault(column, StartingWidth(column)) ?? StartingWidth(column);

    /// <summary>Whether a column was given a width by hand, which "Reset column widths" would undo.</summary>
    public bool HasColumnWidthsByHand => manualWidths is { Count: > 0 };

    /// <summary>A double-click on a column's line: the columns fit themselves again.</summary>
    public void FitColumnsAgain()
    {
        manualWidths = null;
        Changed();
        ViewChanged?.Invoke();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The file rows on screen, in the order shown: those that match the search and filter, less those in closed folders.</summary>
    public ReplaceableCollection<FileRow> Shown { get; } = [];

    /// <summary>What the list shows, in order: file rows, and with "Group by folder" a <see cref="FolderRow"/> above each folder's files.</summary>
    public ReplaceableCollection<object> ListItems { get; } = [];

    /// <summary>
    /// The rows that match the search and "Show only", in the order shown, in closed folders too. Select all, the
    /// selection count and Remove act on these, as in the HTML app.
    /// </summary>
    private List<FileRow> matching = [];

    /// <summary>"Group by folder": the files under a line for each folder, which opens and closes.</summary>
    public bool GroupByFolder { get => groupByFolder; set { groupByFolder = value; Refilter(); ViewChanged?.Invoke(); } }
    private bool groupByFolder;

    /// <summary>The folders opened with "Group by folder", by their path ("" for files added on their own).</summary>
    private readonly HashSet<string> openFolders = [];

    /// <summary>How many lines the list can have before it is drawn as a long list (the HTML app's <c>VIRT_MIN</c>).</summary>
    public const int LongListRows = 120;

    /// <summary>What the list says when it has no rows to show.</summary>
    public string EmptyText => entries.Count == 0
        ? Texts.Get("Files.List.Empty")
        : Texts.Get("Files.List.NoMatch");

    /// <summary>Whether no files are on the list at all: then the middle of the list says so, with the buttons that add some.</summary>
    public bool HasNoFiles => entries.Count == 0;

    /// <summary>Whether the list has no rows to show: then it says <see cref="EmptyText"/>.</summary>
    public bool ShowsEmptyText => ListItems.Count == 1 && ListItems[0] is EmptyListItem;

    /// <summary>The column the list is sorted by, and which way.</summary>
    public FileColumn SortColumn { get; private set; } = FileColumn.File;

    /// <summary>Whether the list is sorted A to Z (or smallest first).</summary>
    public bool SortAscending { get; private set; } = true;

    /// <summary>The "Show only" choice, remembered with the rest of the view.</summary>
    public ShowOnly ShowOnly
    {
        get => showOnly;
        set
        {
            if (value == showOnly) return;
            showOnly = value;
            Refilter();
            ViewChanged?.Invoke();
            FilterChanged?.Invoke();
        }
    }
    private ShowOnly showOnly = ShowOnly.All;

    /// <summary>The search box's text, trimmed and in small letters.</summary>
    public string Search
    {
        get => search;
        set
        {
            string wanted = value.Trim().ToLowerInvariant();
            if (wanted == search && value == SearchText) return;
            SearchText = value;
            search = wanted;
            Refilter();
            FilterChanged?.Invoke();
        }
    }
    private string search = "";

    /// <summary>The search box's text as it was typed, for the other box that shares it (the Editor tab's file filter).</summary>
    public string SearchText { get; private set; } = "";

    /// <summary>
    /// Raised when the "Show only" choice or the search changes, from the Files tab or from the Editor tab's file
    /// filter, so the other one can show it too.
    /// </summary>
    public event Action? FilterChanged;

    /// <summary>The widths of the shown columns, worked out by <see cref="ColumnFit"/>.</summary>
    public ColumnWidths Columns { get; } = new();

    /// <summary>Every row, shown or not, in the order they were added.</summary>
    public IReadOnlyList<FileEntry> Entries => entries;

    /// <summary>Whether the list has no rows at all (then it says how to add files).</summary>
    public bool IsEmpty => entries.Count == 0;

    /// <summary>How many rows are selected.</summary>
    public int SelectedCount => matching.Count(r => r.IsSelected);

    /// <summary>
    /// The note above the list (the HTML app's <c>#jobNote</c>): how to select several rows, or how many are selected.
    /// </summary>
    public string Note
    {
        get
        {
            return entries.Count == 0 ? "" : SelectedCount == 0 ? Texts.Get("Files.List.SelectHint") : Texts.Get("Files.List.Selected", ("count", SelectedCount));
        }
    }

    /// <summary>Gives a warning as a notification, such as "Nothing to run."</summary>
    public void Warn(string message) => Notices.Say(message, NoticeKind.Caution);

    /// <summary>Whether Preview or Run export is running: most buttons wait until it is done.</summary>
    public bool IsBusy
    {
        get => isBusy;
        set { isBusy = value; Changed(); }
    }
    private bool isBusy;

    /// <summary>Whether the run going is Run export, which writes files, rather than Preview: closing the app then asks first.</summary>
    public bool IsExporting { get; private set; }

    // ---- the run's card, over the file list while Preview or Run export runs ----

    /// <summary>The card's title: "Run export" or "Preview".</summary>
    public string RunTitle { get; private set; } = "";

    /// <summary>The count at the right of the title: "File 3 of 17"; "Starting..." before the first file.</summary>
    public string RunCount { get; private set; } = "";

    /// <summary>What the run is doing, under the title: "Exporting Ammunition.ndf", "Reading the units for deck codes...".</summary>
    public string RunDoing { get; private set; } = "";

    /// <summary>How far the run has got, from 0 to 1, by the files finished: the card's bar.</summary>
    public double RunFraction { get; private set; }

    /// <summary>The line beside Cancel: what cancelling leaves.</summary>
    public string RunNote { get; private set; } = "";

    /// <summary>Whether Cancel was pressed: the run stops once the file it is on is finished.</summary>
    public bool IsCancelRequested { get; private set; }

    /// <summary>The file being worked on, which the card names again once Cancel is pressed.</summary>
    private string runFile = "";

    /// <summary>Starts a run's card, at nothing done.</summary>
    /// <param name="exporting">True for Run export, false for Preview.</param>
    public void StartProgress(bool exporting)
    {
        IsExporting = exporting;
        IsCancelRequested = false;
        runFile = "";
        RunTitle = Texts.Get(exporting ? "Files.Run.Card.Export" : "Files.Run.Card.Preview");
        RunCount = Texts.Get("Files.Run.Card.Starting");
        RunDoing = "";
        RunFraction = 0;
        RunNote = Texts.Get(exporting ? "Files.Run.Card.ExportNote" : "Files.Run.Card.PreviewNote");
        ProgressChanged();
    }

    /// <summary>Says what the run does before its first file, such as reading the units for deck codes.</summary>
    public void ShowStep(string doing)
    {
        RunDoing = doing;
        ProgressChanged();
    }

    /// <summary>Shows which file the run is on, and how many are finished.</summary>
    /// <param name="fileName">The file being worked on now.</param>
    /// <param name="finished">How many files are finished.</param>
    /// <param name="total">How many files the run takes.</param>
    public void ShowProgress(string fileName, int finished, int total)
    {
        runFile = fileName;
        RunFraction = total == 0 ? 0 : (double)finished / total;
        RunCount = Texts.Get("Files.Run.Card.Count", ("done", finished + 1), ("total", total));
        if (!IsCancelRequested) RunDoing = Texts.Get(IsExporting ? "Files.Run.Progress.Exporting" : "Files.Run.Progress.Previewing", ("file", fileName));
        ProgressChanged();
    }

    /// <summary>Cancel on the card: the file being worked on is finished, and the rest are left as they are.</summary>
    public void CancelRun()
    {
        if (!isBusy && !isPreparing) return;
        IsCancelRequested = true;
        RunDoing = runFile == "" ? Texts.Get("Files.Run.Card.Stopping") : Texts.Get("Files.Run.Progress.Stopping", ("file", runFile));
        RunNote = Texts.Get("Files.Run.Card.StoppingNote");
        ProgressChanged();
    }

    /// <summary>Tells the card, and only it, to show the run's progress again: a run of thousands of files tells it often.</summary>
    private void ProgressChanged()
    {
        foreach (string name in new[] { nameof(RunTitle), nameof(RunCount), nameof(RunDoing), nameof(RunFraction), nameof(RunNote), nameof(IsCancelRequested) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Whether the buttons that change the list can be used now.</summary>
    public bool IsIdle => !isBusy && !isPreparing;

    /// <summary>
    /// Between Export in the Export window and the run itself (the divisions' check, the questions, reading what the
    /// run needs), which can take seconds: the run's card shows at once, "Getting ready…", and Cancel stops the export.
    /// </summary>
    public bool IsPreparing
    {
        get => isPreparing;
        set { isPreparing = value; Changed(); }
    }
    private bool isPreparing;

    /// <summary>Whether Remove and Export folder... can be used: there is a selection, and no run is going.</summary>
    public bool CanChangeSelected => !isBusy && SelectedCount > 0;

    /// <summary>Whether Remove all can be used.</summary>
    public bool CanRemoveAll => !isBusy && entries.Count > 0;

    /// <summary>Whether Save as zip... has anything to save: files the last Run export wrote.</summary>
    public bool CanSaveZip => !isBusy && entries.Any(e => e.Done && e.ExportedPath is not null);

    /// <summary>Whether any row shown has a "Save anyway" button, which widens the buttons column.</summary>
    public bool AnyHeldOutput => Shown.Any(r => r.Entry.HeldOutput is not null);

    /// <summary>The row Details describes: the one clicked last, or the first one run.</summary>
    public FileEntry? DetailsRow { get; set; }

    /// <summary>
    /// Gives rows an export folder. When rules run on one of them, it becomes the folder the open mod's new files start
    /// with: the mods export together, into the open mod's folder.
    /// </summary>
    public void SetExportFolder(IEnumerable<FileEntry> rows, string folder)
    {
        bool anyWithRules = false;
        foreach (FileEntry row in rows)
        {
            row.ExportFolder = folder;
            row.ClearMessage();
            anyWithRules |= row.HasRules;
            RowChanged(row);
        }
        if (anyWithRules) AppData.Current.RememberExportFolder(AppData.Current.OpenMod, folder);
    }

    /// <summary>"Clear export folder": the rows have none again.</summary>
    public void ClearExportFolder(IEnumerable<FileEntry> rows)
    {
        foreach (FileEntry row in rows)
        {
            row.ExportFolder = null;
            row.ClearMessage();
            RowChanged(row);
        }
    }

    /// <summary>The rows selected, in the order shown.</summary>
    public IReadOnlyList<FileEntry> SelectedEntries => matching.Where(r => r.IsSelected).Select(r => r.Entry).ToList();

    /// <summary>
    /// The count beside "Show only" while a search or filter hides rows (the HTML app's <c>#jobCount</c>), or "".
    /// </summary>
    public string ShownCount =>
        (ShowOnly != ShowOnly.All || Search != "") && entries.Count > 0
            ? Texts.Get("Files.List.Showing", ("shown", FileStatus.Count(matching.Count)), ("total", FileStatus.Count(entries.Count)))
            : "";

    /// <summary>Whether the note above the list has anything to say (it takes no room when it does not).</summary>
    public bool HasNote => Note != "";

    /// <summary>Whether the list has any rows (Remove all needs some).</summary>
    public bool HasFiles => entries.Count > 0;

    /// <summary>How many rows a search or filter is hiding.</summary>
    public int HiddenCount => entries.Count - matching.Count;

    /// <summary>Whether any row is selected (Remove and Export folder act on the selection).</summary>
    public bool HasSelection => SelectedCount > 0;

    /// <summary>Which button is the next step, drawn bold: Add files while the list is empty, then Run export.</summary>
    public bool AddFilesIsNextStep => entries.Count == 0;

    /// <inheritdoc cref="AddFilesIsNextStep"/>
    public bool RunIsNextStep => entries.Count > 0;

    /// <summary>
    /// Adds files from disk (the HTML app's <c>addSources</c>): each gets the open mod's preset its name points to. When a
    /// file of the same name and folder is already in the list, <paramref name="askAboutDuplicate"/> is asked whether to
    /// replace it, keep both or skip the new one, unless an earlier answer was for the whole batch. Returns the rows to
    /// read now: every new or replaced row when files were added on their own, and only those with a preset when they came
    /// from a folder, since a folder can hold hundreds of files.
    /// </summary>
    /// <param name="files">The files, from disk or from an archive.</param>
    /// <param name="fromFolder">Whether the files came from a folder or an archive.</param>
    /// <param name="askAboutDuplicate">Asks about a file already listed: the listed row, and the file just picked.</param>
    public async Task<IReadOnlyList<FileEntry>> AddFiles(IReadOnlyList<FileToAdd> files, bool fromFolder,
        Func<FileEntry, FileToAdd, Task<DuplicateAnswer>> askAboutDuplicate)
    {
        var fresh = new List<FileEntry>();
        int added = 0, replaced = 0, skipped = 0;
        DuplicateChoice? choiceForAll = null;

        // The first row of each key: a new file is compared with that one.
        var listed = new Dictionary<string, FileEntry>();
        foreach (FileEntry entry in entries) listed.TryAdd(entry.Key, entry);

        // The files each mod's Armory presets have rules for, worked out once for all the files rather than for each:
        // a big mod's thousands of rules, gone through again for each of a game's 4,000 files, held the window for
        // seconds. They are worked out again after asking about a duplicate, as the mods could change while the question waits.
        List<FileRunner.RunningMod>? armoryFiles = null;

        foreach (FileToAdd file in files)
        {
            string key = FileReferences.Key(file.Folder, file.Name);
            DuplicateChoice choice = DuplicateChoice.KeepBoth;
            if (listed.TryGetValue(key, out FileEntry? existing))
            {
                // the "Files already in the list" setting: ask, or always replace, or always skip
                string duplicates = (string?)AppData.Current.Settings["dupes"] ?? "ask";
                // the very file already listed, unchanged since (Add Its Files pressed twice): nothing to choose between
                bool sameFile = existing.ArchivedContent is null && file.ArchivedContent is null
                    && string.Equals(existing.Source, file.Source, StringComparison.OrdinalIgnoreCase)
                    && existing.Size == file.Size && existing.Modified == file.Modified;
                if (sameFile) choice = DuplicateChoice.Skip;
                else if (duplicates == "replace") choice = DuplicateChoice.Replace;
                else if (duplicates == "skip") choice = DuplicateChoice.Skip;
                else if (choiceForAll is DuplicateChoice sameAsBefore) choice = sameAsBefore;
                else
                {
                    DuplicateAnswer answer = await askAboutDuplicate(existing, file);
                    armoryFiles = null;
                    choice = answer.Choice;
                    if (answer.ForAll) choiceForAll = choice;
                }
            }

            if (choice == DuplicateChoice.Skip) { skipped++; continue; }
            armoryFiles ??= FileRunner.ArmoryFilesByMod();
            if (choice == DuplicateChoice.Replace)
            {
                Replace(existing!, file);
                RowReplaced?.Invoke(existing!);
                MarkModsOnFiles([existing!], armoryFiles);
                fresh.Add(existing!);
                replaced++;
                continue;
            }
            FileEntry row = NewRow(file, armoryFiles);
            entries.Add(row);
            fresh.Add(row);
            added++;
            listed.TryAdd(key, row);
        }

        int waiting = fromFolder ? fresh.Count(e => !e.HasRules) : 0;
        var said = new List<string>();
        if (fromFolder && added > 0) said.Add(Texts.Count("Files.Added.FromFolder", added, ("count", FileStatus.Count(added))));
        if (replaced > 0) said.Add(Texts.Count("Files.Added.Replaced", replaced));
        if (skipped > 0) said.Add(Texts.Count("Files.Added.Skipped", skipped));
        if (said.Count > 0)
            Say(string.Join(", ", said) + "." + (waiting > 0 ? " " + Texts.Get("Files.Added.Waiting", ("count", FileStatus.Count(waiting))) : ""));
        Refilter();
        if (added > 0 || replaced > 0) FilesChanged?.Invoke();
        return fromFolder ? fresh.Where(e => e.HasRules).ToList() : fresh;
    }

    /// <summary>
    /// An archive read again (⟳ beside the Source, as after an update of the game replaced its base.zip): a listed file
    /// that is another one in it now takes the new text, one it no longer has leaves the list, and with
    /// <paramref name="adds"/> the files it gained are added. A row keeps its On box and export folder, and a file with
    /// hand edits stays as it is. Returns the rows to read now: those with rules, and those read before.
    /// </summary>
    /// <param name="start">How the place of each of the archive's files starts: "C:\...\base.zip > ".</param>
    /// <param name="files">The archive's files as they are now: every one with <paramref name="adds"/>, else at least the listed ones.</param>
    /// <param name="adds">Whether files not listed yet are added.</param>
    /// <param name="hasTypedEdits">Whether the File Editor has edits to a row's file that the list does not use yet.</param>
    public IReadOnlyList<FileEntry> ReadArchiveAgain(string start, IReadOnlyList<FileToAdd> files, bool adds, Func<FileEntry, bool> hasTypedEdits)
    {
        var now = new Dictionary<string, FileToAdd>(StringComparer.OrdinalIgnoreCase);
        foreach (FileToAdd file in files) now.TryAdd(file.Source, file);
        var gone = new HashSet<FileEntry>();
        var changed = new List<(FileEntry Row, FileToAdd File)>();
        foreach (FileEntry row in entries)
        {
            if (row.ArchivedContent is not PackedBytes had || row.Source?.StartsWith(start, StringComparison.OrdinalIgnoreCase) != true) continue;
            // edits made by hand, used in the list already or still being typed, are not lost to the new text
            if (row.FirstContent is not null || hasTypedEdits(row)) continue;
            if (!now.TryGetValue(row.Source, out FileToAdd? file)) gone.Add(row);
            else if (file.ArchivedContent?.HoldsTheSameAs(had) == false) changed.Add((row, file));
        }
        entries.RemoveAll(gone.Contains);
        var toRead = new List<FileEntry>();
        foreach ((FileEntry row, FileToAdd file) in changed)
        {
            if (row.Scanned || row.HasRules) toRead.Add(row);
            Replace(row, file);
            RowReplaced?.Invoke(row);
        }

        List<FileToAdd> gained = [];
        if (adds)
        {
            HashSet<string> listed = [.. entries.Select(row => row.Key)];
            gained = [.. files.Where(file => !listed.Contains(FileReferences.Key(file.Folder, file.Name)))];
        }
        List<FileRunner.RunningMod> armoryFiles = gained.Count > 0 ? FileRunner.ArmoryFilesByMod() : [];
        foreach (FileToAdd file in gained)
        {
            FileEntry row = NewRow(file, armoryFiles);
            entries.Add(row);
            if (row.HasRules) toRead.Add(row);
        }
        if (changed.Count == 0 && gone.Count == 0 && gained.Count == 0) return [];

        var said = new List<string>();
        if (changed.Count > 0) said.Add(Texts.Count("Files.Added.Replaced", changed.Count));
        if (gained.Count > 0) said.Add(Texts.Count("Files.Added.FromFolder", gained.Count, ("count", FileStatus.Count(gained.Count))));
        string added = said.Count > 0 ? string.Join(", ", said) + "." : "";
        Say((added + " " + (gone.Count > 0 ? Texts.Get("Files.Removed", ("files", Files(gone.Count))) : "")).Trim());
        Refilter();
        FilesChanged?.Invoke();
        return toRead;
    }

    /// <summary>A new row for a file, with the mods that run on it.</summary>
    /// <param name="file">The file.</param>
    /// <param name="armoryFiles">The files each mod's Armory presets have rules for (<see cref="FileRunner.ArmoryFilesByMod"/>).</param>
    private FileEntry NewRow(FileToAdd file, List<FileRunner.RunningMod> armoryFiles)
    {
        var row = new FileEntry
        {
            Id = nextId++,
            Name = file.Name,
            Folder = file.Folder,
            Source = file.Source,
            ArchivedContent = file.ArchivedContent,
            Size = file.Size,
            Modified = file.Modified,
            Game = file.Game ?? GameTitle.Warno,
        };
        MarkModsOnFiles([row], armoryFiles);
        // A file with rules starts with the export folder the open mod last used: the mods export together, into it.
        if (row.HasRules) row.ExportFolder = AppData.Current.ExportFolderOf(AppData.Current.OpenMod);
        return row;
    }

    /// <summary>Puts a newly picked file in a listed row's place; the row keeps its export folder, and takes the new file's game when it has one.</summary>
    private static void Replace(FileEntry entry, FileToAdd file)
    {
        entry.Source = file.Source;
        entry.Game = file.Game ?? entry.Game;
        entry.ArchivedContent = file.ArchivedContent;
        entry.Name = file.Name;
        entry.Size = file.Size;
        entry.Modified = file.Modified;
        entry.ClearMessage();
        entry.Edits = null;
        entry.Info = "";
        entry.Scanned = false;
    }

    /// <summary>Gives a notification, such as "No .ndf files were found in that folder.", with a button for what to do next when given.</summary>
    public void Say(string message, NoticeKind kind = NoticeKind.Done, NoticeAction? action = null, NoticeAction? second = null, string details = "") => Notices.Say(message, kind, action, second, details);

    /// <summary>
    /// Reads a file to learn what it holds (the HTML app's <c>scanJob</c>), for its Status column and the Lines column.
    /// </summary>
    /// <remarks>It runs in the background; <see cref="RowChanged"/> shows the result.</remarks>
    /// <returns>What the file holds, for the property scan; null when it could not be read.</returns>
    public static LoadSummary? Read(FileEntry entry)
    {
        try
        {
            string text = FileContent.Text(entry);
            if (Data.Divisions.FileAndTextRules.IsDictionaryFile(entry.Name)) return ReadNamesFile(entry, text);
            LoadSummary summary = SharedNames(new NdfEngine().Load(text));
            entry.ExportStamp = ExportStamp.Of(text);
            entry.Holds(() => FileStatus.Holds(summary.Descriptors, summary.Constants, summary.Unnamed));
            entry.Lines = summary.Lines;
            entry.Message = "";
            entry.IsError = false;
            entry.Scanned = true;
            entry.References = summary.References;
            return summary;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NdfParseException)
        {
            entry.Message = Texts.Get("Files.ReadFailed", ("reason", error.Message));
            entry.IsError = true;
            return null;
        }
    }

    /// <summary>
    /// A dictionary file such as UNITS.csv is not NDF: its lines are counted, and it holds nothing the property scan or the references want.
    /// </summary>
    private static LoadSummary? ReadNamesFile(FileEntry entry, string text)
    {
        entry.Lines = text.Split('\n').Count(line => line.Trim() != "");
        entry.Info = "";
        entry.Message = "";
        entry.IsError = false;
        entry.Scanned = true;
        entry.References = [];
        return null;
    }

    /// <summary>
    /// What a file holds, with each name kept once for all files: a game's 4,000 files name the same types, properties
    /// and descriptors over and over, and a copy of each name for each file took some 100 MB. The references stay with
    /// the file's row; the other lists fill the property scan.
    /// </summary>
    private static LoadSummary SharedNames(LoadSummary summary) => summary with
    {
        Names = Shared(summary.Names),
        Titles = Shared(summary.Titles),
        Types = Shared(summary.Types),
        References = [.. summary.References.Select(declaration =>
            new DeclarationReferences(string.Intern(declaration.Name), string.Intern(declaration.Type), Shared(declaration.Refers)))],
    };

    private static List<string> Shared(List<string> names) => [.. names.Select(string.Intern)];

    /// <summary>A row's file as the property scans name it: its folder and name, such as "Gameplay/Gfx/Ammunition.ndf".</summary>
    public static string ScanKey(FileEntry entry) => (entry.Folder != "" ? entry.Folder + "/" : "") + entry.Name;

    /// <summary>Marks a row as being read, as its Status column says until it is done.</summary>
    public void StartReading(FileEntry entry)
    {
        entry.Message = Texts.Get("Files.Reading");
        entry.IsError = false;
        RowChanged(entry);
    }

    /// <summary>Tells the screen that a row has changed (after it was read in the background, for example).</summary>
    public void RowChanged(FileEntry entry)
    {
        if (rowOf.TryGetValue(entry, out FileRow? row)) row.Refresh();
        TellListChanged();
    }

    /// <summary>The least time between two tellings that the whole list changed, while rows change one after another.</summary>
    private static readonly TimeSpan ListNewsGap = TimeSpan.FromMilliseconds(200);

    /// <summary>When the whole list was last said to have changed, for <see cref="TellListChanged"/>.</summary>
    private DateTime listNewsTold;

    /// <summary>Tells the whole list later, when it was told less than <see cref="ListNewsGap"/> ago.</summary>
    private DispatcherTimer? listNewsLater;

    /// <summary>
    /// After a row's news, everything that shows the list as a whole is told (the note, the counts, the buttons, Undo, the
    /// Armory), but at most five times a second: each of them goes through every row, and a session of 4,000 files read
    /// one after another made the window stall for some ten seconds. A row's news leaves a warning in the note as it is.
    /// </summary>
    private void TellListChanged()
    {
        if (DateTime.UtcNow - listNewsTold >= ListNewsGap)
        {
            TellListChangedNow();
            return;
        }
        if (listNewsLater is null)
        {
            listNewsLater = new DispatcherTimer { Interval = ListNewsGap };
            listNewsLater.Tick += (_, _) => TellListChangedNow();
        }
        if (!listNewsLater.IsEnabled) listNewsLater.Start();
    }

    /// <summary>Tells everything that shows the list as a whole that it changed, now, rather than up to a fifth of a second later.</summary>
    internal void TellListChangedNow()
    {
        listNewsLater?.Stop();
        listNewsTold = DateTime.UtcNow;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>
    /// A click on a row: selects only it; with Ctrl, adds it to the selection or takes it out; with Shift, selects every
    /// row from the one clicked last to this one.
    /// </summary>
    /// <summary>Selects a file's row alone, as a click on it does (the tutorial); nothing when it is not shown.</summary>
    public void SelectEntry(FileEntry entry)
    {
        if (matching.FirstOrDefault(row => row.Entry == entry) is FileRow row) Click(row, control: false, shift: false);
    }

    public void Click(FileRow row, bool control, bool shift)
    {
        if (shift && lastClicked is not null && Shown.Contains(lastClicked))
        {
            int from = Shown.IndexOf(lastClicked), to = Shown.IndexOf(row);
            var range = Shown.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1).ToHashSet();
            foreach (FileRow other in matching) other.IsSelected = range.Contains(other);
        }
        else if (control)
        {
            row.IsSelected = !row.IsSelected;
            lastClicked = row;
        }
        else
        {
            foreach (FileRow other in matching) other.IsSelected = other == row;
            lastClicked = row;
        }
        DetailsRow = row.Entry;
        Changed();
    }

    /// <summary>"Select all": every row shown, or none when every row shown already is.</summary>
    public void SelectAll()
    {
        bool allSelected = matching.Count > 0 && matching.All(r => r.IsSelected);
        foreach (FileRow row in matching) row.IsSelected = !allSelected;
        Changed();
    }

    /// <summary>Ctrl+A: selects every row the search and filter leave, in closed folders too.</summary>
    public void SelectAllShown()
    {
        foreach (FileRow row in matching) row.IsSelected = true;
        Changed();
    }

    /// <summary>"Remove": takes the selected rows out of the list. Files on disk are not touched.</summary>
    public void RemoveSelected()
    {
        var selected = SelectedEntries.ToHashSet();
        if (selected.Count == 0) return;
        entries.RemoveAll(selected.Contains);
        Say(Texts.Get("Files.Removed", ("files", Files(selected.Count))));
        Refilter();
        FilesChanged?.Invoke();
    }

    /// <summary>
    /// Takes out the rows a test picks, without a notice: the files of the source chosen before, as another source is
    /// chosen and its files take their place. Files on disk are not touched. Gives how many went.
    /// </summary>
    public int RemoveWhere(Func<FileEntry, bool> picked)
    {
        int removed = entries.RemoveAll(entry => picked(entry));
        if (removed == 0) return 0;
        lastClicked = null;
        Refilter();
        FilesChanged?.Invoke();
        return removed;
    }

    /// <summary>Rows the tutorial took out of the list while it runs, each with where it was; null when none are.</summary>
    private List<(int Index, FileEntry Entry)>? tutorialAside;

    /// <summary>
    /// The tutorial uses its own sample: rows a test picks (the user's own Ammunition.ndf) leave the list while it runs,
    /// read as they are, so <see cref="PutBackAfterTutorial"/> gives them back unchanged. Nothing happens when rows are
    /// set aside already.
    /// </summary>
    public void SetAsideForTutorial(Func<FileEntry, bool> picked)
    {
        if (tutorialAside is not null) return;
        List<(int Index, FileEntry Entry)> aside = [.. entries.Select((entry, index) => (index, entry)).Where(pair => picked(pair.entry))];
        if (aside.Count == 0) return;
        tutorialAside = aside;
        entries.RemoveAll(entry => picked(entry));
        lastClicked = null;
        Refilter();
        FilesChanged?.Invoke();
    }

    /// <summary>
    /// The tutorial is over: the rows it set aside come back where they were, and the rows a test picks (its sample)
    /// go. Nothing happens when none were set aside. Gives whether rows came back.
    /// </summary>
    public bool PutBackAfterTutorial(Func<FileEntry, bool> added)
    {
        if (tutorialAside is null) return false;
        entries.RemoveAll(entry => added(entry));
        foreach ((int index, FileEntry entry) in tutorialAside) entries.Insert(Math.Min(index, entries.Count), entry);
        tutorialAside = null;
        lastClicked = null;
        Refilter();
        FilesChanged?.Invoke();
        return true;
    }

    /// <summary>"Remove all": empties the list. Files on disk are not touched.</summary>
    public void RemoveAll()
    {
        if (entries.Count == 0) return;
        Say(Texts.Get("Files.Removed", ("files", Files(entries.Count))));
        entries.Clear();
        lastClicked = null;
        Refilter();
        FilesChanged?.Invoke();
    }

    /// <summary>
    /// Undo and Redo: the list gets back the rows it had at an earlier moment, in that order, each with the On checkbox
    /// and export folder it had then. A row whose folder changes loses its last message.
    /// </summary>
    public void PutBack(IReadOnlyList<SavedFileRow> rows)
    {
        entries.Clear();
        foreach (SavedFileRow saved in rows)
        {
            FileEntry entry = saved.Entry;
            if (entry.ExportFolder != saved.ExportFolder) entry.ClearMessage();
            entry.On = saved.On;
            entry.ExportFolder = saved.ExportFolder;
            entries.Add(entry);
        }
        if (lastClicked is not null && !entries.Contains(lastClicked.Entry)) lastClicked = null;
        Refilter();
        FilesChanged?.Invoke();
    }

    /// <summary>A row brought back from the last session (see <see cref="FileSession"/>): its On box and its export folder.</summary>
    public void Restore(FileEntry entry, FileSession.KeptRow kept)
    {
        entry.On = kept.On;
        entry.ExportFolder = kept.ExportFolder;
        RowChanged(entry);
    }

    /// <summary>"1 file", "3 files".</summary>
    public static string Files(int count) => Texts.Count("Files.FileCount", count, ("count", FileStatus.Count(count)));

    /// <summary>
    /// Fits the columns to what is in them (the HTML app's <c>applyJobCols</c>).
    /// </summary>
    /// <param name="listWidth">The list's width inside its edges.</param>
    /// <param name="width">Measures text.</param>
    /// <param name="saveAnywayWidth">How wide the "Save anyway" button is, with the space after it.</param>
    /// <param name="gap">The space between two buttons in a row.</param>
    public void FitColumns(double listWidth, ColumnFit.TextWidth width, double saveAnywayWidth, double gap)
    {
        double buttonsWidth = ColumnWidths.PlainButtonsWidth + (AnyHeldOutput ? saveAnywayWidth : 0);
        IReadOnlyList<FileColumn> shown = ShownColumns;
        Dictionary<FileColumn, double> fitted;
        bool autoFit = AppData.Current.Settings["autoFit"]?.GetValue<bool>() != false;
        if (manualWidths is not null || !autoFit)
        {
            // Widths set by hand, or (with "Auto-fit file list columns" off) each column's starting width, where the HTML
            // app leaves the table to the browser; the last column takes the rest, but keeps room to be read.
            fitted = shown.ToDictionary(column => column, ColumnWidthFor);
            fitted[shown[^1]] = shown[^1] == FileColumn.Status ? 180 : 60;
        }
        else
        {
            int available = (int)Math.Floor(listWidth - buttonsWidth) - 2;
            fitted = ColumnFit.Widths(shown, entries, groupedByFolder: groupByFolder, available, width)
                .ToDictionary(pair => pair.Key, pair => (double)pair.Value);
        }
        Columns.Set(shown, fitted, buttonsWidth, gap);
    }

    /// <summary>
    /// A click on a column heading: sorts the list by that column, or the other way round when it already is.
    /// </summary>
    public void SortBy(FileColumn column)
    {
        if (!FileListView.CanSort(column)) return;
        SortBy(column, ascending: column != SortColumn || !SortAscending);
    }

    /// <summary>"Sort ascending" or "Sort descending" in a heading's menu.</summary>
    public void SortBy(FileColumn column, bool ascending)
    {
        if (!FileListView.CanSort(column)) return;
        SortColumn = column;
        SortAscending = ascending;
        Refilter();
        ViewChanged?.Invoke();
    }

    /// <summary>"Show every column" in a heading's menu.</summary>
    public void ShowEveryColumn()
    {
        hiddenColumns.Clear();
        Refilter();
        ViewChanged?.Invoke();
    }

    /// <summary>"Select Its Files" in a folder's menu: opens the folder and selects only its files.</summary>
    public void SelectFolder(FolderRow folder)
    {
        openFolders.Add(folder.Path);
        foreach (FileRow row in matching) row.IsSelected = row.Entry.Folder == folder.Path;
        Refilter();
    }

    /// <summary>"Switch On" or "Switch Off" in a row's menu: every selected file.</summary>
    public void SetSelectedOn(bool on)
    {
        foreach (FileRow row in matching.Where(r => r.IsSelected)) row.Entry.On = on;
        Refilter();
    }

    /// <summary>
    /// Draws every row again after the language changed: their sizes and statuses are written in the language in use.
    /// </summary>
    public void ShowInNewLanguage()
    {
        // what the last run said, made again in the new language
        foreach (FileEntry entry in entries) entry.SayAgain();
        foreach (FileRow row in rowOf.Values) row.Refresh();
        Refilter();
    }

    /// <summary>
    /// Gives each file how many conflicts the last run found in it (<see cref="FileEntry.ConflictCount"/>), from the
    /// conflicts by file key, and shows the list again when "Show only" goes by them.
    /// </summary>
    public void ConflictsFound(Func<string, int> countIn)
    {
        foreach (FileEntry entry in entries) entry.ConflictCount = countIn(entry.Key);
        if (ShowOnly is ShowOnly.HasConflicts or ShowOnly.ErrorsOrWarnings) Refilter();
    }

    /// <summary>
    /// Works out again which rows are shown and in what order. Rows the search or filter hides are deselected, so a
    /// button that acts on the selection never acts on something unseen; rows in a closed folder stay selected.
    /// </summary>
    private void Refilter()
    {
        // a set: looking each row up in the list took about ten million steps for each refresh of 4,000 files
        var listed = new HashSet<FileEntry>(entries);
        foreach (FileEntry gone in rowOf.Keys.Where(e => !listed.Contains(e)).ToList()) rowOf.Remove(gone);
        if (DetailsRow is not null && !listed.Contains(DetailsRow)) DetailsRow = null;
        Dictionary<string, int> sameFile = entries.GroupBy(e => e.Key).ToDictionary(group => group.Key, group => group.Count());

        matching = [];
        foreach (FileEntry entry in FileListView.SortedAndShown(entries, SortColumn, SortAscending, ShowOnly, Search))
        {
            if (!rowOf.TryGetValue(entry, out FileRow? row))
            {
                rowOf[entry] = row = new FileRow(entry);
                row.SwitchedOnOrOff += (_, _) => Changed();
            }
            row.SameFileCount = sameFile[entry.Key];
            matching.Add(row);
        }
        foreach (FileRow row in rowOf.Values.Except(matching)) row.IsSelected = false;
        // Details shows nothing of a file the search, the filter or a mod switched off now hides (one in a closed folder is still listed)
        if (DetailsRow is FileEntry details && !matching.Exists(row => row.Entry == details)) DetailsRow = null;

        Columns.ShowColumns(ShownColumns);
        // the lines are put together here, then shown in one go (see ReplaceableCollection)
        var shownRows = new List<FileRow>();
        var lines = new List<object>();
        if (!groupByFolder)
            foreach (FileRow row in matching) ShowRow(row, inFolder: false, shownRows, lines);
        else if (ShowsFolderTree)
            ShowTree("", 0, matching, shownRows, lines);
        else
        {
            // one line per folder, in name order, with its files under it when it is open; while searching, folders with matches are open
            foreach (IGrouping<string, FileRow> folder in matching.GroupBy(r => r.Entry.Folder).OrderBy(g => g.Key, StringComparer.CurrentCulture))
            {
                bool isOpen = openFolders.Contains(folder.Key) || Search != "";
                lines.Add(new FolderRow(folder.Key, [.. folder], isOpen));
                if (isOpen)
                    foreach (FileRow row in folder) ShowRow(row, inFolder: true, shownRows, lines);
            }
        }
        if (lines.Count == 0) lines.Add(new EmptyListItem(EmptyText));
        // A long list is drawn as the HTML app draws one: a file's folder and its size and date share one line.
        bool isLong = lines.Count > LongListRows;
        foreach (FileRow row in shownRows) row.IsInLongList = isLong;
        Shown.ReplaceAll(shownRows);
        ListItems.ReplaceAll(lines);
        Changed();
    }

    /// <summary>
    /// Whether "Group by folder" shows a tree (Settings, "Show folders as a tree", on at first): the top folders first,
    /// each opening to its own folders and files; off, a line for each folder's whole path.
    /// </summary>
    private static bool ShowsFolderTree => AppData.Current.Settings["folderTree"]?.GetValue<bool>() != false;

    /// <summary>
    /// The lines of the folders in a folder, as a tree: a line for each folder in it, in name order, with every file under
    /// it in its count and tick; then, under an open one, its own folders and files, a step further in. Files added on
    /// their own have a line of their own at the top. While searching, folders with matches are open.
    /// </summary>
    /// <param name="folder">The folder ("" for the top).</param>
    /// <param name="depth">How many folders it is in.</param>
    /// <param name="rows">The rows in it and under it.</param>
    private void ShowTree(string folder, int depth, List<FileRow> rows, List<FileRow> shownRows, List<object> lines)
    {
        string inside = folder == "" ? "" : folder + "/";
        var own = new List<FileRow>();
        var below = new SortedDictionary<string, List<FileRow>>(StringComparer.CurrentCulture);
        foreach (FileRow row in rows)
        {
            string path = row.Entry.Folder;
            if (path == folder)
            {
                own.Add(row);
                continue;
            }
            int slash = path.IndexOf('/', inside.Length);
            string next = slash < 0 ? path : path[..slash];
            if (!below.TryGetValue(next, out List<FileRow>? list)) below[next] = list = [];
            list.Add(row);
        }
        // files added on their own: their line, as the flat list has it, above the folders
        if (folder == "" && own.Count > 0)
        {
            bool isOpen = openFolders.Contains("") || Search != "";
            lines.Add(new FolderRow("", own, isOpen));
            if (isOpen)
                foreach (FileRow row in own) ShowRow(row, inFolder: true, shownRows, lines);
        }
        foreach ((string path, List<FileRow> under) in below)
        {
            bool isOpen = openFolders.Contains(path) || Search != "";
            lines.Add(new FolderRow(path, under, isOpen) { Depth = depth, Name = path[inside.Length..] });
            if (isOpen) ShowTree(path, depth + 1, under, shownRows, lines);
        }
        if (folder != "")
            foreach (FileRow row in own) ShowRow(row, inFolder: true, shownRows, lines, depth);
    }

    /// <summary>The setting "Show folders as a tree" changed: the list is shown again.</summary>
    public void FolderTreeChanged()
    {
        if (groupByFolder) Refilter();
    }

    /// <summary>Adds a file row to the lines to show, numbered in the order shown.</summary>
    /// <param name="depth">In a folder tree, how many folders the file's folder is in, which sets it further in.</param>
    private static void ShowRow(FileRow row, bool inFolder, List<FileRow> shownRows, List<object> lines, int depth = 0)
    {
        row.Number = shownRows.Count + 1;
        row.IsInFolder = inFolder;
        row.FolderDepth = depth;
        row.Refresh();
        shownRows.Add(row);
        lines.Add(row);
    }

    /// <summary>A click on a folder's line: opens it, or closes it.</summary>
    public void ToggleFolder(FolderRow folder)
    {
        if (!openFolders.Remove(folder.Path)) openFolders.Add(folder.Path);
        Refilter();
    }

    /// <summary>"Expand all": opens every folder.</summary>
    public void OpenAllFolders() => OpenFoldersOf(_ => true);

    /// <summary>Opens the folders of the files chosen, and for a tree the folders each is in, so their rows show.</summary>
    public void OpenFoldersOf(Func<FileEntry, bool> chosen)
    {
        foreach (FileEntry entry in entries.Where(chosen))
        {
            openFolders.Add(entry.Folder);
            for (int slash = entry.Folder.IndexOf('/'); slash > 0; slash = entry.Folder.IndexOf('/', slash + 1)) openFolders.Add(entry.Folder[..slash]);
        }
        Refilter();
    }

    /// <summary>"Collapse all": closes every folder.</summary>
    public void CloseAllFolders()
    {
        openFolders.Clear();
        Refilter();
    }

    /// <summary>A folder line's checkbox: switches on or off every file of that folder (in a tree, under it) the search and filter leave.</summary>
    public void SetFolderOn(FolderRow folder, bool on)
    {
        foreach (FileRow row in folder.Rows) row.Entry.On = on;
        Refilter();
    }

    /// <summary>
    /// Tells the screen that the list's own texts and button states may have changed. A warning in the note goes, as the
    /// list has moved on since.
    /// </summary>
    private void Changed()
    {
        foreach (FolderRow folder in ListItems.OfType<FolderRow>()) folder.Refresh();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}

/// <summary>A file row as it was at one moment, for Undo and Redo: the row itself, and what the user can change about it.</summary>
/// <param name="Entry">The row, kept whole with its file, so Undo can bring back a removed row as it was.</param>
/// <param name="On">The On checkbox then.</param>
/// <param name="ExportFolder">The export folder then.</param>
public sealed record SavedFileRow(FileEntry Entry, bool On, string? ExportFolder);

/// <summary>What to do with a file already in the list.</summary>
public enum DuplicateChoice
{
    /// <summary>Put the new file in the listed row's place.</summary>
    Replace,
    /// <summary>Add the new file as a row of its own.</summary>
    KeepBoth,
    /// <summary>Leave the new file out.</summary>
    Skip,
}

/// <summary>The answer about a file already in the list, and whether it goes for the rest of the batch too.</summary>
public sealed record DuplicateAnswer(DuplicateChoice Choice, bool ForAll);

/// <summary>What the list shows in place of rows when it has none: "No files yet..." or "No files match...".</summary>
/// <param name="Text">What it says.</param>
public sealed record EmptyListItem(string Text);
