using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Files;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using Microsoft.Win32;

namespace EasyNdf.App.Dialogs;

/// <summary>What the Export window was left with: the folder for the files that need one, and the files left out.</summary>
/// <param name="Folder">The folder chosen; null when every file keeps its own.</param>
/// <param name="LeftOut">Files on the list not to export this time (those not selected, with "Selected").</param>
/// <param name="OverwriteSource">"Overwrite my source files" was ticked.</param>
/// <param name="Zip">With "Pack into one .zip", the .zip to write in the folder chosen; else null.</param>
/// <param name="Generate">With "Generate the mod after export", the mod to generate once the files are written; else null.</param>
/// <param name="Launch">"Launch WARNO": the game is started with the mod once it is generated.</param>
/// <param name="DevMode">"Dev mode": the game is started in dev mode.</param>
/// <param name="SkipIntro">"Skip Intro": the game starts without its intro films.</param>
/// <param name="Maps">The map mods ticked under "Maps...", started with the mod (by name).</param>
/// <param name="SelectedFiles">"Selected": every selected file is written, edited or not, whatever scope is saved.</param>
public sealed record ExportChoice(string? Folder, IReadOnlySet<FileEntry> LeftOut, bool OverwriteSource = false, string? Zip = null,
    GameModFolder? Generate = null, bool Launch = false, bool DevMode = false, bool SkipIntro = false, IReadOnlyList<string>? Maps = null,
    bool SelectedFiles = false);

/// <summary>One line of the Export window's list.</summary>
/// <param name="Entry">The file list's row it is written from; null for a file a File rule carries.</param>
public sealed record ExportLine(string Name, string Folder, string Size, string Status, Brush StatusBrush, string Path, string Kind, FileEntry? Entry);

/// <summary>
/// The Export window: where the files go, typed or picked with Browse…, or one of the folders used last; a warning,
/// with a box to tick, when that would write over the files they were added from; the export's options (the Settings
/// tab's Export settings, kept when Export is clicked); and every file it will write, new or replacing one.
/// </summary>
public partial class ExportWindow : UserControl
{
    /// <summary>How many folders "Recent" offers.</summary>
    private const int RecentCount = 5;

    private TaskCompletionSource<ExportChoice?>? answer;
    private IReadOnlyList<FileEntry> entries = [];
    private IReadOnlyList<FileEntry> selected = [];
    private List<ExportLine> lines = [];
    private int overSource;
    private bool filling;

    /// <summary>For this opening: each file's carried files, and the stored files' sizes; neither depends on the folder.</summary>
    private readonly Dictionary<FileEntry, List<EasyNdf.Data.Divisions.FileAndTextRules.CarriedFile>> carried = [];
    private readonly Dictionary<string, long?> storedSizes = new(StringComparer.Ordinal);

    /// <summary>For one look at the list: the files of each folder looked in, so thousands of files cost one listing per folder.</summary>
    private readonly Dictionary<string, HashSet<string>?> folderFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Waits for typing in the folder box to pause before working out the list again: thousands of File rule files are checked.</summary>
    private readonly System.Windows.Threading.DispatcherTimer typed;

    /// <summary>Builds the window, closed.</summary>
    public ExportWindow()
    {
        InitializeComponent();
        typed = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        typed.Tick += (_, _) =>
        {
            typed.Stop();
            _ = Refresh();
        };
    }

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>
    /// While the tutorial runs: the window only shows what an export would write. Its Export button stays off, and the
    /// summary says so; nothing is exported during the tour.
    /// </summary>
    public bool TourOnly { get; set; }

    /// <summary>Opens the window; gives back what to export, or null when cancelled.</summary>
    /// <param name="all">The file list's rows.</param>
    /// <param name="selectedRows">The rows selected, for "Selected".</param>
    /// <param name="startFolder">The folder to start with: the one used last.</param>
    /// <param name="filesGame">The game the files are for, whose folder this export's becomes; null when not known.</param>
    /// <param name="recentFolders">The folders exported to last with that game's files, newest first.</param>
    public Task<ExportChoice?> Open(IReadOnlyList<FileEntry> all, IReadOnlyList<FileEntry> selectedRows, string? startFolder,
        Data.Game.GameTitle? filesGame = null, IReadOnlyList<string>? recentFolders = null)
    {
        game = filesGame;
        recent = recentFolders ?? [];
        entries = all;
        selected = selectedRows;
        carried.Clear();
        storedSizes.Clear();
        JsonObject settings = AppData.Current.Settings;
        filling = true;
        bool everyFile = (string?)settings["exportScope"] == "all";
        ScopeChanged.IsChecked = !everyFile;
        ScopeAll.IsChecked = everyFile;
        ScopeSelected.IsChecked = false;
        ScopeSelected.IsEnabled = selected.Count > 0;
        CommentsTick.IsChecked = settings["keepComments"]?.GetValue<bool>() != false;
        BackupTick.IsChecked = settings["backupOverwritten"]?.GetValue<bool>() == true;
        StampTick.IsChecked = settings["stamp"]?.GetValue<bool>() != false;
        OpenTick.IsChecked = settings["openAfterExport"]?.GetValue<bool>() == true;
        AskTick.IsChecked = settings["askExportFolder"]?.GetValue<bool>() != false;
        StructureTick.IsChecked = settings["keepFolderStructure"]?.GetValue<bool>() != false;
        ZipTick.IsChecked = settings["exportZip"]?.GetValue<bool>() == true;
        HoldBackTick.IsChecked = settings["holdBackFailing"]?.GetValue<bool>() != false;
        WatermarkTick.IsChecked = settings["updateWatermarkFirst"]?.GetValue<bool>() == true;
        RememberTick.IsChecked = settings["rememberExportFolder"]?.GetValue<bool>() != false;
        GenerateTick.IsChecked = settings["generateAfterExport"]?.GetValue<bool>() == true;
        LaunchTick.IsChecked = settings["launchAfterGenerate"]?.GetValue<bool>() == true;
        DevTick.IsChecked = settings["launchDevMode"]?.GetValue<bool>() == true;
        SkipIntroTick.IsChecked = settings["launchSkipIntro"]?.GetValue<bool>() == true;
        generateMod = null;
        mapsFolder = null;
        chosenMaps = [];
        // the list's filters as they were left at the last export
        fileFilter = Enum.TryParse(settings["exportFileFilter"]?.GetValue<string>(), out ShowOnly kept) && Enum.IsDefined(kept) ? kept : ShowOnly.All;
        string eol = (string?)settings["eol"] ?? "lf";
        LineEndChoice.SelectedItem = LineEndChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == eol) ?? LineEndChoice.Items[0];
        FolderBox.Text = startFolder ?? "";
        FilterBox.Text = "";
        string shown = (string?)settings["exportShow"] ?? "all";
        (shown == "new" ? ShowNew : shown == "replaces" ? ShowReplaces : ShowAll).IsChecked = true;
        SourceOk.IsChecked = false;
        filling = false;
        ShowRecent();
        _ = Refresh();
        Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => { FolderBox.Focus(); FolderBox.CaretIndex = FolderBox.Text.Length; }, System.Windows.Threading.DispatcherPriority.Input);
        answer = new TaskCompletionSource<ExportChoice?>();
        return answer.Task;
    }

    /// <summary>The files this export writes, as the run picks them, with the scope chosen here.</summary>
    private List<FileEntry> FilesNow()
    {
        if (ScopeSelected.IsChecked == true) return FileRunner.FilesThatRun(selected, everyFile: true);
        return FileRunner.FilesThatRun(entries, everyFile: ScopeAll.IsChecked == true);
    }

    /// <summary>Whether every file goes into the folder chosen, as the box under Options says (a .zip takes them all); off, files keep the folder kept for them.</summary>
    private bool AsksEachTime => AskTick.IsChecked == true || Zips;

    /// <summary>"Pack into one .zip".</summary>
    private bool Zips => ZipTick.IsChecked == true;

    /// <summary>The .zip's name, in the folder chosen: dated, so an export never replaces an earlier one.</summary>
    private static string ZipNameNow() => "EasyNDF export " + DateTime.Now.ToString("yyyy-MM-dd HH-mm", System.Globalization.CultureInfo.InvariantCulture) + ".zip";

    private string? ChosenFolder => FolderBox.Text.Trim() is { Length: > 0 } typed ? typed : null;

    /// <summary>A line worked out in the background: what is decided there, the texts and colours added on screen.</summary>
    private sealed record Planned(string Name, string Where, long? Size, string Path, string Kind, bool Carried, FileEntry? Entry = null);

    /// <summary>The mod in the game's Mods folder every written file goes into, for "Generate the mod after export"; null when none, or several.</summary>
    private GameModFolder? generateMod;

    /// <summary>How many game mods the files go into: one is needed to generate it.</summary>
    private int generateMods;

    /// <summary>The file filter's choice (the funnel), for this opening: All shows every file.</summary>
    private ShowOnly fileFilter = ShowOnly.All;

    /// <summary>Which working-out is the latest: an older one finishing late is dropped.</summary>
    private int version;

    /// <summary>The working-out under way, which Export waits for.</summary>
    private Task working = Task.CompletedTask;

    /// <summary>
    /// Works out where each file goes, which already exist, and which are the files they were added from. Tuned for
    /// speed: the looking (thousands of File rule files) runs in the background, the window staying usable; keep it so.
    /// </summary>
    private Task Refresh()
    {
        if (filling) return Task.CompletedTask;
        return working = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        int mine = ++version;
        List<FileEntry> files = FilesNow();
        bool asks = AsksEachTime, keep = StructureTick.IsChecked == true, zips = Zips;
        // a .zip is never written over anything, and its files are never kept in the folder they were gathered in
        AskTick.IsEnabled = BackupTick.IsEnabled = RememberTick.IsEnabled = !zips;
        List<FileEntry> needFolder = asks ? files : [.. files.Where(entry => entry.ExportFolder is null)];
        int keepOwn = files.Count - needFolder.Count;
        OwnFolders.Visibility = keepOwn > 0 ? Visibility.Visible : Visibility.Collapsed;
        OwnFolders.Text = Texts.Get("Files.Export.OwnFolders", ("files", FileListModel.Files(keepOwn)));
        // the folder is only used by files without one of their own, unless every file goes there
        bool folderUsed = needFolder.Count > 0;
        FolderBox.IsEnabled = BrowseButton.IsEnabled = RecentFolders.IsEnabled = folderUsed;
        string? folder = ChosenFolder;
        ExportButton.IsEnabled = false;
        (List<Planned> planned, int sources) = await Task.Run(() => { lock (carried) return Plan(files, folder, asks, keep, zips); });
        if (mine != version || !IsOpen) return;
        if (zips) (generateMod, generateMods) = (null, 0);
        else
        {
            List<GameModFolder> mods = await Task.Run(() => ModsOf(planned));
            if (mine != version || !IsOpen) return;
            (generateMod, generateMods) = (mods.Count == 1 ? mods[0] : null, mods.Count);
        }
        ShowPipeline();
        overSource = sources;
        Brush ok = Brush("ok"), caution = Brush("caution"), warn = Brush("warn"), muted = Brush("muted");
        string fileRule = " · " + Texts.Get("Files.Export.Status.FileRule");
        var said = new Dictionary<string, string>
        {
            ["new"] = Texts.Get("Files.Export.Status.New"), ["replaces"] = Texts.Get("Files.Export.Status.Replaces"),
            ["source"] = Texts.Get("Files.Export.Status.Source"), ["none"] = Texts.Get("Files.Export.Status.NoFolder"),
            ["clash"] = Texts.Get("Files.Export.Status.Clash"), ["zip"] = Texts.Get("Files.Export.Status.InZip"),
        };
        lines = [.. planned.Select(line => new ExportLine(line.Name, line.Where, line.Size is long size ? FileStatus.Size(size) : "",
            said[line.Kind] + (line.Carried ? fileRule : ""), line.Kind switch { "new" or "zip" => ok, "replaces" => caution, "source" or "clash" => warn, _ => muted },
            line.Path, line.Kind switch { "source" => "replaces", "zip" => "new", _ => line.Kind }, line.Entry))];
        SourceWarning.Visibility = overSource > 0 ? Visibility.Visible : Visibility.Collapsed;
        SourceWarningText.Text = Texts.Count("Files.Export.Source.Warning", overSource, ("files", FileListModel.Files(overSource)));
        int replacing = lines.Count(line => line.Kind == "replaces");
        Summary.Text = lines.Count == 0 ? Texts.Get("Files.Export.Summary.None")
            : zips ? Texts.Get("Files.Export.Summary.Zip", ("files", FileListModel.Files(lines.Count)), ("zip", ZipNameNow()))
            : Texts.Get("Files.Export.Summary", ("files", FileListModel.Files(lines.Count)), ("new", Texts.Number(lines.Count(line => line.Kind == "new"))), ("replaces", Texts.Number(replacing)));
        ShowLines();
        ExportButton.IsEnabled = !TourOnly && lines.Count > 0 && (needFolder.Count == 0 || folder is not null) && (overSource == 0 || SourceOk.IsChecked == true);
        ExportButton.ToolTip = TourOnly ? Texts.Get("Files.Export.TourOnly")
            : overSource > 0 && SourceOk.IsChecked != true ? Texts.Get("Files.Export.Source.TickFirst")
            : needFolder.Count > 0 && folder is null ? Texts.Get("Files.Export.NeedsFolder") : null;
        if (TourOnly) Summary.Text = Texts.Get("Files.Export.TourOnly");
    }

    /// <summary>The lines of the list, and how many would overwrite the files they were added from; run in the background.</summary>
    private (List<Planned> Lines, int OverSource) Plan(List<FileEntry> files, string? folder, bool asks, bool keep, bool zips)
    {
        var planned = new List<Planned>();
        int sources = 0;
        folderFiles.Clear();
        List<(FileEntry Entry, string? Path)> paths = FileRunner.PlannedPaths(files, folder, asks, keep);
        if (zips)
        {
            // where each file sits in the .zip: nothing on disk is replaced
            string? root = folder is null ? null : FileRunner.ZipRootFor(SafeFull(folder));
            foreach ((FileEntry entry, string? path) in paths)
                planned.Add(path is null ? new Planned(entry.Name, "", entry.Size, "", "none", false, entry)
                    : new Planned(entry.Name, Relative(Path.GetDirectoryName(SafeFull(path)) ?? "", root), entry.Size, path, "zip", false, entry));
            foreach ((string path, string stored) in FileRunner.PlannedModFiles(paths, carried))
                planned.Add(new Planned(Path.GetFileName(path), Relative(Path.GetDirectoryName(SafeFull(path)) ?? "", root), StoredSize(stored), path, "zip", true));
            foreach ((string path, string? from) in FileRunner.PlannedExtras(paths, entries))
                planned.Add(new Planned(Path.GetFileName(path), Relative(Path.GetDirectoryName(SafeFull(path)) ?? "", root), SizeOf(from), path, "zip", false));
            return (planned, 0);
        }
        // straight into the folder, two files of the same name would be one
        HashSet<string> clashing = keep ? [] : [.. paths.Where(each => each.Path is not null).GroupBy(each => each.Path!, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key)];
        foreach ((FileEntry entry, string? path) in paths)
        {
            long? size = entry.Size;
            if (path is null)
            {
                planned.Add(new Planned(entry.Name, "", size, "", "none", false, entry));
                continue;
            }
            // the folder under the export folder (the chosen one, or the file's own), the whole path in the tip
            string where = Path.GetDirectoryName(path) ?? "";
            string? root = folder is not null && IsUnder(where, folder) ? folder : entry.ExportFolder is string own && IsUnder(where, own) ? own : null;
            bool isSource = entry.Source is string source && entry.ArchivedContent is null
                && string.Equals(SafeFull(source), SafeFull(path), StringComparison.OrdinalIgnoreCase);
            if (isSource) sources++;
            bool exists = !isSource && InFolder(where, Path.GetFileName(path));
            planned.Add(new Planned(entry.Name, Relative(where, root), size, path, isSource ? "source" : clashing.Contains(path) ? "clash" : exists ? "replaces" : "new", false, entry));
        }
        // the files the File rules carry into the mod: models, pictures, sounds and the like
        foreach ((string path, string stored) in FileRunner.PlannedModFiles(paths, carried))
        {
            string where = Path.GetDirectoryName(path) ?? "";
            bool exists = InFolder(where, Path.GetFileName(path));
            planned.Add(new Planned(Path.GetFileName(path), Relative(where, folder is not null && IsUnder(where, folder) ? folder : null), StoredSize(stored), path, exists ? "replaces" : "new", true));
        }
        // what the export makes or copies besides: the dictionaries it makes (UNITS.csv) and the Armory's own pictures
        foreach ((string path, string? from) in FileRunner.PlannedExtras(paths, entries))
        {
            string where = Path.GetDirectoryName(path) ?? "";
            bool exists = InFolder(where, Path.GetFileName(path));
            planned.Add(new Planned(Path.GetFileName(path), Relative(where, folder is not null && IsUnder(where, folder) ? folder : null), SizeOf(from), path, exists ? "replaces" : "new", false));
        }
        return (planned, sources);
    }

    /// <summary>A file's size; null for none, or one that cannot be read.</summary>
    private static long? SizeOf(string? file)
    {
        try { return file is not null && File.Exists(file) ? new FileInfo(file).Length : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The size of a file the File rules carry, as it is stored; null when the store no longer has it.</summary>
    private long? StoredSize(string stored)
    {
        if (!storedSizes.TryGetValue(stored, out long? size))
            storedSizes[stored] = size = AppData.Current.ModFileStore.PathOf(stored) is string kept && SafeExists(kept) ? new FileInfo(kept).Length : null;
        return size;
    }

    private static string Relative(string where, string? root) =>
        root is null ? where : Path.GetRelativePath(root, where) is var inside && inside != "." ? inside : "";

    /// <summary>The list, filtered by the box and All / New / Replaces.</summary>
    private void ShowLines()
    {
        string filter = FilterBox.Text.Trim();
        string? kind = ShowNew.IsChecked == true ? "new" : ShowReplaces.IsChecked == true ? "replaces" : null;
        FileList.ItemsSource = lines.Where(line => (kind is null || line.Kind == kind) && Passes(line, fileFilter)
            && (filter == "" || line.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || line.Folder.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();
        ShowFileFilterButton();
    }

    /// <summary>The game the files are for, and the folders exported to last with its files.</summary>
    private Data.Game.GameTitle? game;
    private IReadOnlyList<string> recent = [];

    /// <summary>The folders exported to last, newest first, that are still there.</summary>
    private void ShowRecent()
    {
        RecentFolders.Children.Clear();
        List<string> folders = [.. recent.Where(Directory.Exists).Take(RecentCount)];
        foreach ((string folder, string label) in folders.Zip(RecentExportFolders.Labels(folders)))
        {
            var button = new Button { Content = label, ToolTip = folder, Margin = new Thickness(0, 0, 6, 0) };
            button.Click += (_, _) => FolderBox.Text = folder;
            RecentFolders.Children.Add(button);
        }
        Visibility shown = RecentFolders.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentFolders.Visibility = shown;
        RecentLabel.Visibility = shown;
    }

    private async void ExportClicked(object sender, RoutedEventArgs e)
    {
        // the list as the folder typed last says, before anything is decided on it
        if (typed.IsEnabled)
        {
            typed.Stop();
            _ = Refresh();
        }
        await working;
        if (!IsOpen || !ExportButton.IsEnabled) return;
        JsonObject settings = AppData.Current.Settings;
        // the options are the Settings tab's: kept as they are left here
        if (ScopeSelected.IsChecked != true) settings["exportScope"] = ScopeAll.IsChecked == true ? "all" : "changed";
        settings["keepComments"] = CommentsTick.IsChecked == true;
        settings["backupOverwritten"] = BackupTick.IsChecked == true;
        settings["stamp"] = StampTick.IsChecked == true;
        settings["openAfterExport"] = OpenTick.IsChecked == true;
        settings["askExportFolder"] = AskTick.IsChecked == true;
        settings["keepFolderStructure"] = StructureTick.IsChecked == true;
        settings["exportZip"] = ZipTick.IsChecked == true;
        settings["holdBackFailing"] = HoldBackTick.IsChecked == true;
        settings["updateWatermarkFirst"] = WatermarkTick.IsChecked == true;
        settings["rememberExportFolder"] = RememberTick.IsChecked == true;
        // kept as left only while they can be ticked: a folder outside a mod leaves them as they were
        if (GenerateTick.IsEnabled)
        {
            settings["generateAfterExport"] = GenerateTick.IsChecked == true;
            settings["launchAfterGenerate"] = LaunchTick.IsChecked == true;
            settings["launchDevMode"] = DevTick.IsChecked == true;
            settings["launchSkipIntro"] = SkipIntroTick.IsChecked == true;
        }
        settings["eol"] = (string?)(LineEndChoice.SelectedItem as ComboBoxItem)?.Tag ?? "lf";
        settings["exportShow"] = ShowNew.IsChecked == true ? "new" : ShowReplaces.IsChecked == true ? "replaces" : "all";
        settings["exportFileFilter"] = fileFilter.ToString();
        string? folder = ChosenFolder is string given ? Path.GetFullPath(given) : null;
        if (folder is not null) RecentExportFolders.Remember(settings, folder, game);
        SaveMaps();
        AppData.Current.SaveSettings();
        IReadOnlySet<FileEntry> leftOut = ScopeSelected.IsChecked == true ? entries.Except(selected).ToHashSet() : new HashSet<FileEntry>();
        string? zip = Zips && folder is not null ? FreeName(Path.Combine(folder, ZipNameNow())) : null;
        bool generate = GenerateTick.IsEnabled && GenerateTick.IsChecked == true && generateMod is not null;
        bool launch = generate && LaunchTick.IsEnabled && LaunchTick.IsChecked == true;
        Close(new ExportChoice(folder, leftOut, overSource > 0 && SourceOk.IsChecked == true, zip, generate ? generateMod : null, launch,
            launch && DevTick.IsEnabled && DevTick.IsChecked == true, launch && SkipIntroTick.IsEnabled && SkipIntroTick.IsChecked == true, MapsToLaunch(launch),
            ScopeSelected.IsChecked == true));
    }

    private void BrowseClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Texts.Get("Files.ExportFolder.Title") };
        if (ChosenFolder is string now && Directory.Exists(now)) dialog.InitialDirectory = now;
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) FolderBox.Text = dialog.FolderName;
    }

    private void FolderChanged(object sender, TextChangedEventArgs e)
    {
        SourceOk.IsChecked = false;
        typed.Stop();
        typed.Start();
    }

    private void ScopeClicked(object sender, RoutedEventArgs e) => _ = Refresh();

    /// <summary>A tick that changes where the files go: the folder box's, "Keep folder structure", "Pack into one .zip".</summary>
    private void OptionClicked(object sender, RoutedEventArgs e) => _ = Refresh();

    /// <summary>A path no file has yet: "(2)", "(3)"... before the extension when taken.</summary>
    private static string FreeName(string path)
    {
        string found = path;
        for (int number = 2; SafeExists(found); number++) found = Path.ChangeExtension(path, null) + " (" + number + ")" + Path.GetExtension(path);
        return found;
    }

    private void SourceOkClicked(object sender, RoutedEventArgs e) => _ = Refresh();

    // ---- generate the mod, launch the game ----

    /// <summary>The game mods the written files go into, each once (a file outside any is left out).</summary>
    private static List<GameModFolder> ModsOf(List<Planned> planned)
    {
        var found = new Dictionary<string, GameModFolder?>(StringComparer.OrdinalIgnoreCase);
        var mods = new List<GameModFolder>();
        foreach (string folder in planned.Where(line => line.Path != "").Select(line => Path.GetDirectoryName(line.Path) ?? "").Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (folder == "") continue;
            if (!found.TryGetValue(folder, out GameModFolder? mod)) found[folder] = mod = GameModFolder.Of(folder);
            if (mod is not null && !mods.Any(each => string.Equals(each.Folder, mod.Folder, StringComparison.OrdinalIgnoreCase))) mods.Add(mod);
        }
        return mods;
    }

    /// <summary>
    /// "Generate the mod after export", "Launch WARNO" and "Dev mode": each greyed out until the one before is ticked,
    /// all three when the files don't go into one mod in the game's Mods folder, or go into a .zip; the line under
    /// them names the mod, or says why.
    /// </summary>
    private void ShowPipeline()
    {
        string? why = Zips ? Texts.Get("Files.Export.Generate.NotZip")
            : generateMods > 1 ? Texts.Get("Files.Export.Generate.Several", ("count", generateMods))
            : generateMod is null ? Texts.Get("Files.Export.Generate.NotMod") : null;
        GenerateTick.IsEnabled = why is null;
        Controls.OffReason.SetText(GenerateTick, why);
        // "Launch" names the game of the mods that are on; with mods of two games on it is off, as is a launch of a
        // game other than the one the files go into
        List<string> games = [.. EasyNdf.App.Mods.ModStack.Running.Select(mod => mod.Game.Name).Distinct()];
        string game = games.Count == 1 ? games[0] : generateMod?.GameName ?? "WARNO";
        string? whyNoLaunch = games.Count > 1 ? Texts.Get("Files.Export.Launch.TwoGames", ("games", string.Join(", ", games)))
            : generateMod is not null && generateMod.GameName != game ? Texts.Get("Files.Export.Launch.OtherGame", ("game", generateMod.GameName))
            : null;
        LaunchTick.Content = games.Count > 1 ? Texts.Get("Files.Export.LaunchGame") : Texts.Get("Files.Export.Launch", ("game", game));
        LaunchTick.IsEnabled = GenerateTick.IsEnabled && GenerateTick.IsChecked == true && whyNoLaunch is null;
        Controls.OffReason.SetText(LaunchTick, whyNoLaunch);
        // Steel Division 2 takes the intro option, but no dev mode
        bool noDevMode = generateMod?.IsSteelDivision2 == true;
        SkipIntroTick.IsEnabled = LaunchTick.IsEnabled && LaunchTick.IsChecked == true;
        DevTick.IsEnabled = SkipIntroTick.IsEnabled && !noDevMode;
        Controls.OffReason.SetText(DevTick, noDevMode ? Texts.Get("Files.Export.Launch.WarnoOnly") : null);
        Controls.OffReason.SetText(SkipIntroTick, null);
        PipelineHint.Text = why ?? Texts.Get("Files.Export.Generate.Mod", ("mod", generateMod!.Name));
        PipelineHint.SetResourceReference(TextBlock.ForegroundProperty, why is null ? "muted" : "caution");
        ShowMaps();
    }

    private void PipelineClicked(object sender, RoutedEventArgs e) => ShowPipeline();

    // ---- the file filter: the File Editor's funnel ----

    /// <summary>Whether a line passes the filter's choice; a file a File rule carries shows with All only.</summary>
    private static bool Passes(ExportLine line, ShowOnly choice) =>
        choice == ShowOnly.All || line.Entry is FileEntry entry && FileListView.PassesShowOnly(entry, choice);

    /// <summary>The funnel, pressed in while a choice other than All is on, its tooltip saying which and how many files show.</summary>
    private void ShowFileFilterButton()
    {
        FileFilterButton.IsChecked = fileFilter != ShowOnly.All;
        FileFilterButton.ToolTip = fileFilter == ShowOnly.All ? Texts.Get("Files.Export.FileFilter.Tip")
            : Texts.Get("Files.Export.FileFilter.On.Tip", ("choice", Pages.EditorPage.ChoiceName(fileFilter)),
                ("listed", lines.Count(line => Passes(line, fileFilter))), ("all", lines.Count));
    }

    /// <summary>The funnel: opens the panel of choices, or closes it.</summary>
    private void FileFilterClicked(object sender, RoutedEventArgs e)
    {
        if (FileFilterPopup.IsOpen)
        {
            FileFilterPopup.IsOpen = false;
            return;
        }
        StackPanel[] columns = [FilterColumnOne, FilterColumnTwo];
        for (int column = 0; column < columns.Length; column++)
        {
            columns[column].Children.Clear();
            foreach ((string heading, ShowOnly[] choices) in Pages.EditorPage.FilterColumns[column])
            {
                var title = new TextBlock { Text = Texts.Get(heading), FontSize = 12, Margin = new Thickness(10, 5, 10, 2) };
                title.SetResourceReference(TextBlock.ForegroundProperty, "accent");
                columns[column].Children.Add(title);
                foreach (ShowOnly choice in choices) columns[column].Children.Add(FilterChoice(choice));
            }
        }
        FileFilterPopup.IsOpen = true;
    }

    /// <summary>A choice, with how many of the list's files it would show; chosen, the list shows those.</summary>
    private RadioButton FilterChoice(ShowOnly choice)
    {
        var button = new RadioButton
        {
            Style = (Style)FindResource("PopupRadio"),
            GroupName = "ExportFileFilter",
            Content = Pages.EditorPage.ChoiceName(choice),
            Tag = lines.Count(line => Passes(line, choice)).ToString(Texts.Catalog.Culture),
            IsChecked = fileFilter == choice,
        };
        button.Checked += (_, _) =>
        {
            fileFilter = choice;
            ShowLines();
        };
        return button;
    }

    /// <summary>The panel closed: the funnel shows again whether a choice is on (a click pressed or released it).</summary>
    private void FileFilterClosed(object? sender, EventArgs e) => ShowFileFilterButton();

    private void ShowClicked(object sender, RoutedEventArgs e) => ShowLines();

    private void FilterChanged(object sender, TextChangedEventArgs e) => ShowLines();

    private void CancelClicked(object sender, RoutedEventArgs e) => Close(null);

    /// <summary>Closes the window as Cancel does (the tutorial, going to a step outside it).</summary>
    internal void CancelNow()
    {
        if (IsOpen) Close(null);
    }

    private void Close(ExportChoice? choice)
    {
        FileFilterPopup.IsOpen = false;
        if (MapsOpen) CloseMaps();
        Visibility = Visibility.Collapsed;
        FileList.ItemsSource = null;
        lines = [];
        TaskCompletionSource<ExportChoice?>? waiting = answer;
        answer = null;
        waiting?.TrySetResult(choice);
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        // Esc and Enter belong to the Map Mods window while it is open
        if (MapsKey(e.Key)) e.Handled = true;
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            // Esc closes the file filter's panel first, as it does any menu
            if (FileFilterPopup.IsOpen) FileFilterPopup.IsOpen = false;
            else Close(null);
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is not Button)
        {
            e.Handled = true;
            ExportClicked(this, new RoutedEventArgs());
        }
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Backdrop)) return;
        if (MapsOpen) CloseMaps();
        else Close(null);
    }

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    /// <summary>860 pixels wide, or 96% of a narrower window; never higher than 96% of the window.</summary>
    private void BackdropResized(object sender, SizeChangedEventArgs e)
    {
        Box.Width = Math.Min(860, (e.NewSize.Width + 20) * 0.96);
        Box.MaxHeight = e.NewSize.Height * 0.96;
        PlaceMaps();
    }

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    /// <summary>Whether a folder holds a file, from one listing of the folder (none when it isn't there).</summary>
    private bool InFolder(string folder, string name)
    {
        if (!folderFiles.TryGetValue(folder, out HashSet<string>? names))
        {
            try { names = Directory.Exists(folder) ? new HashSet<string>(Directory.EnumerateFiles(folder).Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase) : null; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { names = null; }
            folderFiles[folder] = names;
        }
        return names?.Contains(name) == true;
    }

    private static bool IsUnder(string path, string folder)
    {
        string full = SafeFull(path), root = Path.TrimEndingDirectorySeparator(SafeFull(folder));
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeFull(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }

    private static bool SafeExists(string path)
    {
        try { return File.Exists(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException) { return false; }
    }
}
