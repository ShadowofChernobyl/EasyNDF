using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Files;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;
using EasyNdf.Engine;
using Microsoft.Win32;
using EasyNdf.App.Text;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Files tab: the files to run the rules on, and what each run did. The list itself is a <see cref="FileListModel"/>;
/// this class passes the clicks on to it and keeps the parts the model cannot reach (the dialogs, the fonts) in step.
/// </summary>
public partial class FilesPage : UserControl
{
    /// <summary>The headings over the list's columns (thead), built from the shown columns in FilesPage.Columns.cs.</summary>
    internal readonly Grid ListHeader = new();

    /// <summary>The list's scrolling frame, part of the rows' template in FilesPage.xaml.</summary>
    private ScrollViewer ListScroller => (ScrollViewer)Rows.Template.FindName("ListScroller", Rows);

    /// <summary>The file list shown.</summary>
    public FileListModel Model { get; }

    /// <summary>Builds the tab, with an empty file list for the open mod, "My mod".</summary>
    public FilesPage()
    {
        InitializeComponent();
        // Ctrl+wheel zooms the list, headings and all, so they stay in line; Ctrl+middle button puts it back
        ListZoom.Attach(Rows, "filesListZoom", scale => Rows.LayoutTransform = ListZoom.Scale(scale));
        // the Conflicts button shows what the last run found
        Mods.ModConflictList.Changed += ShowConflictsButton;
        Texts.LanguageChanged += ShowConflictsButton;
        Panes.FoldedPlace = PaneSlot;
        ShowPaneTitles();
        Texts.LanguageChanged += () =>
        {
            ShowPaneTitles();
            // the column headings and the rows' sizes and statuses are written in code, so they are drawn again
            headingsBuiltFor = "";
            ShowHeadings();
            Model.ShowInNewLanguage();
            // Details is drawn again, in the new language
            detailsShown = null;
            if (DetailsArea.Content is DetailsPanel) DetailsArea.Content = new DetailsPanel();
            ShowDetails();
        };
        searchPause.Tick += SearchPaused;
        Rows.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(RowButtonClicked));
        // the Armory column sorts by the parts of the Armory with changes for each file
        FileListView.ArmoryKeys = FileListModel.ArmorySortKeys;
        Rows.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(RowMouseUp));
        Rows.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(RowDoubleClicked), handledEventsToo: true);
        ListBox.MouseRightButtonUp += ListRightClicked;
        // the headings sit in the list's scrolling frame, above the rows
        Rows.ApplyTemplate();
        ListScroller.Tag = ListHeader;
        ListScroller.ApplyTemplate();
        if (ListScroller.Template.FindName("HeadingsClip", ListScroller) is Border headingsClip)
        {
            // only the sides are clipped: the line under the headings, put on a whole pixel, may reach a little lower
            headingsClip.SizeChanged += (_, _) =>
                headingsClip.Clip = new RectangleGeometry(new Rect(0, -1, headingsClip.ActualWidth, headingsClip.ActualHeight + 2));
        }
        ListScroller.ScrollChanged += ListScrolled;
        ListHeader.RenderTransform = headingsOffset;
        Model = new FileListModel();
        // the columns, sort, grouping, "Show only" choice and sizes as the user left them
        Model.LoadView(AppData.Current.Settings, AppData.Current.State);
        ShowOnlyChoice.SelectedIndex = (int)Model.ShowOnly;
        Model.ViewChanged += SaveView;
        Model.FilterChanged += ShowFilter;
        AppData.Current.ModsChanged += FollowMods;
        // once a burst: reading a thousand files tells of a thousand changes
        var showState = new RunOnceSoon(ShowListState);
        Model.PropertyChanged += (_, _) => showState.Ask();
        // Add Its Files waits for a run, as Add files does
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is null or nameof(FileListModel.IsBusy)) SourceBar.RunGoing = Model.IsBusy;
            // a source chosen while a run went waited for it: its files are listed now
            if (e.PropertyName is null or nameof(FileListModel.IsBusy) && !Model.IsBusy) _ = FollowSource();
        };
        SourceBar.AddsFilesItself = AddsSourceFiles;
        SourceBar.AddFilesRequested += AddSourceFiles;
        DataContext = Model;
        ListBox.SizeChanged += (_, _) => FitColumns();
        Texts.LanguageChanged += () => Dispatcher.BeginInvoke(SizeShowOnly, DispatcherPriority.Loaded);
        Loaded += (_, _) =>
        {
            SizeShowOnly();
            if (MainView.Find(this) is not MainView view || followsSettings) return;
            followsSettings = true;
            view.SettingChanged += key => { if (key is "autoFit" or "wrapRows" or "") FitColumns(); };
            view.SettingChanged += key => { if (key is "folderTree" or "") Model.FolderTreeChanged(); };
            // Details' edits keep to one line each while Wrap text in lists is off
            view.SettingChanged += key => { if (key is "wrapRows" && DetailsArea.Content is DetailsPanel details) details.ApplyListWrap(); };
        };
        ShowListState();
    }

    /// <summary>
    /// Keeps the file list for next time; called as the window closes. It is kept whatever "Reopen the last files"
    /// says, for the empty list's Reopen Last List; an empty list leaves the one kept before as it is.
    /// </summary>
    public void KeepSession()
    {
        // closed during the tutorial: the list is kept as it was before it
        Model.PutBackAfterTutorial(TutorialSample.Is);
        if (Model.Entries.Count == 0) return;
        AppData.Current.Session = FileSession.Keep(Model.Entries);
        AppData.Current.SaveSession();
        // the Source goes with the list, for Reopen Last List
        AppData.Current.State["lastSource"] = SourceBar.Selection?.Chosen?.Key;
        AppData.Current.State["lastSourceName"] = SourceBar.Selection?.Chosen?.Name;
        AppData.Current.SaveState();
    }

    /// <summary>
    /// Brings back the file list of the last session: the files still where they were, each with its preset, On box
    /// and export folder, then reads them. When the app starts, only while "Reopen the last files" is on; otherwise
    /// the list starts empty and offers Reopen Last List.
    /// </summary>
    /// <param name="asked">Whether the user clicked Reopen Last List.</param>
    public async Task ReopenSession(bool asked = false)
    {
        List<FileSession.KeptRow> kept = FileSession.Rows(AppData.Current.Session);
        ReopenButton.Visibility = !asked && kept.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!asked && AppData.Current.Settings["reopenLastFiles"]?.GetValue<bool>() != true) return;
        ReopenButton.Visibility = Visibility.Collapsed;
        if (kept.Count == 0) return;
        List<(FileToAdd File, FileSession.KeptRow Row)> found = await Task.Run(() => FileSession.StillThere(kept));
        if (found.Count == 0) return;
        IReadOnlyList<FileEntry> rows = await Model.AddFiles([.. found.Select(f => f.File)], fromFolder: false, (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));
        for (int i = 0; i < rows.Count && i < found.Count; i++) Model.Restore(rows[i], found[i].Row);
        if (found.Count < kept.Count) Model.Say(Texts.Get("Files.Restore.Missing", ("files", FileListModel.Files(kept.Count - found.Count))), NoticeKind.Caution);
        // the Source comes back at once, as listed already: the list holds its files
        Data.Units.UnitSource? chosen = await ChooseLastSource();
        await ReadAll(rows);
        // then any of its files the list lacks (one added to it since) are added, the rows back kept as they are
        if (chosen is not null && SourceBar.Selection?.Chosen?.Key == chosen.Key && sourceListed == chosen.Key)
        {
            (sourceListed, sourceListedStart) = (null, null);
            await FollowSource(onlyMissing: true);
        }
    }

    /// <summary>
    /// Reopen Last List, and "Reopen the last files" at start-up, bring back the Source the list was used with, as the
    /// list's files come back, taken as listed already so its own files are not listed twice; its name shows while the
    /// sources are looked for. Nothing changes when that source is gone or another is chosen. The source chosen; null
    /// when none is.
    /// </summary>
    private async Task<Data.Units.UnitSource?> ChooseLastSource()
    {
        if (SourceBar.Selection is not Units.SourceSelection sources || sources.Chosen is not null) return null;
        if (AppData.Current.State["lastSource"] is not System.Text.Json.Nodes.JsonValue value || !value.TryGetValue(out string? key)) return null;
        string? name = AppData.Current.State["lastSourceName"] is System.Text.Json.Nodes.JsonValue kept && kept.TryGetValue(out string? keptName) ? keptName : null;
        if (name is not null) SourceBar.ShowComing(name);
        try { await sources.LookOnceAsync(); }
        finally { if (name is not null) SourceBar.ShowComing(null); }
        if (sources.Chosen is not null || sources.Sources.FirstOrDefault(source => source.Key == key) is not Data.Units.UnitSource last) return null;
        if (AddsSourceFiles) (sourceListed, sourceListedStart) = (last.Key, StartOf(last));
        sources.Choose(last);
        return last;
    }

    /// <summary>
    /// Adds files and reads them, as the Add files... and Add folder... buttons do. Files whose game is not known yet
    /// are given one first (<see cref="WithGames"/>); nothing is added when the user cancels that question.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <param name="fromFolder">Whether the files came from a folder or an archive.</param>
    public async Task AddAndRead(IReadOnlyList<FileToAdd> files, bool fromFolder)
    {
        // files dropped on the app, or a source's, wait for a run to finish: the run is using the list
        if (Model.IsBusy)
        {
            Model.Warn(Texts.Get("Files.Run.WaitToAdd"));
            return;
        }
        if (await WithGames(files) is not List<FileToAdd> withGames) return;
        files = OneGame(withGames);
        bool several = files.Count > 1;
        IReadOnlyList<FileEntry> toRead = await Model.AddFiles(files, fromFolder, (listed, picked) => AskAboutDuplicate(listed, picked, several));
        await ReadAll(toRead);
    }

    /// <summary>
    /// Reads rows in their order, so the first ones are ready soonest. While thousands are read, the window stays smooth
    /// (<see cref="Memory.DuringLongWork"/>), and what reading left behind is given back at the end. Tuned for speed:
    /// several files are read side by side, as one after the other a game's 5,000 took 8 to 14 seconds on any computer;
    /// what each holds is still shown and kept one by one, in order. Keep it that way when tidying.
    /// </summary>
    private async Task ReadAll(IReadOnlyList<FileEntry> rows)
    {
        if (rows.Count == 0) return;
        using Work.Job job = Work.Start("");
        using IDisposable longWork = Memory.DuringLongWork();
        using var free = new SemaphoreSlim(FilesReadAtOnce);
        var reading = new Queue<Task<LoadSummary?>>();
        long holding = Environment.TickCount64;
        for (int i = 0, started = 0; i < rows.Count; i++)
        {
            for (; started < rows.Count && reading.Count < FilesReadAtOnce * 4; started++)
            {
                FileEntry next = rows[started];
                Model.StartReading(next);
                reading.Enqueue(Task.Run(async () =>
                {
                    await free.WaitAsync();
                    try { return FileListModel.Read(next); }
                    finally { free.Release(); }
                }));
            }
            job.Rename(Texts.Get("Main.Usage.Job.ReadingFiles", ("done", i + 1), ("count", rows.Count)));
            ShowRead(rows[i], await reading.Dequeue());
            // many can be done at once: the window goes on between them
            if (Environment.TickCount64 - holding < 15) continue;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            holding = Environment.TickCount64;
        }
    }

    /// <summary>
    /// How many files are read side by side when many are: more take more memory, each file whole while it is read, for
    /// little more speed. One core is left to the window.
    /// </summary>
    private static readonly int FilesReadAtOnce = Math.Clamp(Environment.ProcessorCount - 1, 1, 6);

    /// <summary>
    /// Reads a row's file in the background, then shows what it holds; what it holds also fills the rule window's
    /// dropdowns (the property scan).
    /// </summary>
    public async Task ReadInBackground(FileEntry entry)
    {
        Model.StartReading(entry);
        ShowRead(entry, await Task.Run(() => FileListModel.Read(entry)));
    }

    /// <summary>Shows what a file just read holds, and keeps it for the rule window's dropdowns.</summary>
    private void ShowRead(FileEntry entry, LoadSummary? summary)
    {
        Model.RowChanged(entry);
        if (summary is not null) AppData.Current.SetScan(FileListModel.ScanKey(entry), summary);
    }

    /// <summary>
    /// Asks what to do with a file already in the list, showing the two side by side. With several files picked, the
    /// answer can go for the rest of them too.
    /// </summary>
    internal async Task<DuplicateAnswer> AskAboutDuplicate(FileEntry listed, FileToAdd picked, bool several)
    {
        var comparison = new FileComparison(listed, picked);
        string shown = (picked.Folder != "" ? picked.Folder + "/" : "") + picked.Name;
        DialogAnswer answer = await Messages.Ask(
            Texts.Get("Files.Duplicate.Ask", ("file", shown), ("verdict", comparison.Verdict)),
            new DialogOptions
            {
                Icon = DialogIcon.Question,
                Extra = new ComparisonTable(comparison),
                Ok = Texts.Get("Files.Duplicate.Replace"),
                Alternative = Texts.Get("Files.Duplicate.KeepBoth"),
                AlternativeIsDefault = true,
                Cancel = Texts.Get("Files.Duplicate.Skip"),
                CheckText = several ? Texts.Get("Files.Duplicate.SameForOthers") : null,
            });
        DuplicateChoice choice = answer.Choice switch
        {
            DialogChoice.Ok => DuplicateChoice.Replace,
            DialogChoice.Alternative => DuplicateChoice.KeepBoth,
            _ => DuplicateChoice.Skip,
        };
        return new DuplicateAnswer(choice, answer.IsChecked);
    }

    // ---- the game of the files added ----

    /// <summary>
    /// The files, each with the game it is for: a file that has none yet is given the game its path names (inside a
    /// game's folder, or a folder named for a game, <see cref="GameTitle.OfPath"/>). The files whose game is still not
    /// known are all given one game, asked once for the batch (<see cref="AskGame"/>). Null when the user cancels.
    /// </summary>
    private async Task<List<FileToAdd>?> WithGames(IReadOnlyList<FileToAdd> files)
    {
        List<(GameTitle Game, string Folder)> installs = GameInstalls();
        List<FileToAdd> found = [.. files.Select(file => file.Game is not null ? file : file with { Game = GameTitle.OfPath(file.Source, installs) })];
        if (found.All(file => file.Game is not null)) return found;
        // the list holds one game's files, so a file of no known game is taken to be that game's
        GameTitle? listed = Model.Entries.FirstOrDefault()?.Game;
        if ((listed ?? await AskGame()) is not GameTitle game) return null;
        return [.. found.Select(file => file.Game is null ? file with { Game = game } : file)];
    }

    /// <summary>
    /// The files of one game: the list's, or with an empty list the first file's. The list holds one game's files at a
    /// time, so an export never writes two games' files into one mod folder; the others are left out, and that is said.
    /// </summary>
    private List<FileToAdd> OneGame(List<FileToAdd> files)
    {
        GameTitle? game = Model.Entries.FirstOrDefault()?.Game ?? files.FirstOrDefault()?.Game;
        if (game is null) return files;
        List<FileToAdd> left = [.. files.Where(file => file.Game is not null && file.Game != game)];
        if (left.Count == 0) return files;
        Model.Warn(Texts.Count("Files.Game.OtherLeftOut", left.Count, ("count", Texts.Number(left.Count)), ("other", left[0].Game!.Name), ("game", game.Name)));
        return [.. files.Where(file => !left.Contains(file))];
    }

    /// <summary>The games found on this computer, with their folders, for telling which game a file added by hand is in.</summary>
    private List<(GameTitle Game, string Folder)> GameInstalls() =>
        [.. (SourceBar.Selection?.Sources ?? []).Where(source => source.Mod is null).Select(source => (source.Game, source.GameFolder))];

    /// <summary>
    /// The game of files added whose path names none. When the mods are all for one game (or there are none), that
    /// game, without asking: they could run on no other. Otherwise the user picks it in a dropdown, starting with the
    /// Source's game, or the open mod's. Null when the user cancels.
    /// </summary>
    private async Task<GameTitle?> AskGame()
    {
        List<GameTitle> withMods = [.. AppData.Current.Mods.Select(mod => mod.Game).Distinct()];
        if (withMods.Count <= 1) return withMods.FirstOrDefault() ?? GameTitle.Warno;
        var choice = new GameChoice(GameChoice.StartingGame(SourceBar.Selection?.Chosen?.Game));
        DialogAnswer answer = await Messages.Ask(Texts.Get("Files.Game.Ask"), new DialogOptions
        {
            Icon = DialogIcon.Question,
            Extra = choice.Labelled(GameChoice.Label, Texts.Get("Files.Game.Tip")),
            Note = Texts.Get("Files.Game.Note"),
            Ok = Texts.Get("Files.Game.Add"),
        });
        return answer.Choice == DialogChoice.Ok ? choice.Chosen : null;
    }

    /// <summary>Adds files and reads them straight away, without asking or waiting in the background.</summary>
    public void AddAndReadNow(IReadOnlyList<FileToAdd> files, bool fromFolder = false)
    {
        // the samples ask nothing: a file whose path names no game is WARNO's
        files = [.. files.Select(file => file.Game is not null ? file : file with { Game = GameTitle.OfPath(file.Source, GameInstalls()) ?? GameTitle.Warno })];
        Task<IReadOnlyList<FileEntry>> adding = Model.AddFiles(files, fromFolder, (_, _) => throw new InvalidOperationException("The sample files are all different."));
        foreach (FileEntry entry in adding.Result)
        {
            LoadSummary? summary = FileListModel.Read(entry);
            Model.RowChanged(entry);
            if (summary is not null) AppData.Current.SetScan(FileListModel.ScanKey(entry), summary);
        }
        Model.TellListChangedNow();
    }

    /// <summary>The message window of the main view this page is in.</summary>
    internal MessageOverlay Messages => MainView.Of(this).Messages;

    private async void AddFilesClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Texts.Get("Files.AddFiles.Title"),
            Filter = Texts.Get("Files.AddFiles.Filter"),
            Multiselect = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        await AddLooseFiles(dialog.FileNames);
    }

    // ---- the source ----

    /// <summary>
    /// "Add Its Files": the source's .ndf files are added as a folder's are, so a big one asks whether to take only the
    /// files the open mod has presets for. A mod's files are its own GameData folder; a game's are in its base.zip,
    /// which is read only for the files taken. The files are the source's game's.
    /// </summary>
    private async void AddSourceFiles()
    {
        if (SourceBar.Selection?.Chosen is not Data.Units.UnitSource source) return;
        try
        {
            if (source.Mod is not null)
            {
                await AddFolderFiles(ModSourceFiles(source));
                return;
            }
            string zip = Data.Game.GameInstall.BaseZipOf(source.GameFolder);
            Model.Say(Texts.Get("Files.Opening", ("file", Path.GetFileName(zip))), NoticeKind.Working);
            List<FileToAdd> listed = [.. (await Task.Run(() => ArchiveReader.NdfFilesListedIn(zip))).Select(file => file with { Game = source.Game })];
            Model.Say("");
            List<FileToAdd>? taken = await ChooseFolderFiles(listed);
            if (taken is null) return;
            Model.Say(Texts.Get("Files.Opening", ("file", Path.GetFileName(zip))), NoticeKind.Working);
            List<FileToAdd> read = [.. (await Task.Run(() => ArchiveReader.WithContent(zip, taken))).Select(file => file with { Game = source.Game })];
            Model.Say("");
            await AddAndRead(read, fromFolder: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Model.Say("");
            await Messages.Tell(Texts.Get("Files.Source.NotRead", ("name", source.Name), ("reason", error.Message)), DialogIcon.Error);
        }
    }

    /// <summary>
    /// Adds one of a source's files to the list and reads it, for the Armory to open a unit or weapon in the File Editor
    /// when its file is not listed yet: the mod's own copy for a mod that has one, else the game's. Where two files have
    /// the name, the one under Generated (where units and weapons are) is taken. Null when the source has no such file,
    /// it cannot be read, or the list is busy with a run.
    /// </summary>
    /// <param name="source">The Armory's source.</param>
    /// <param name="name">The file's name, such as "UniteDescriptor.ndf".</param>
    public async Task<FileEntry?> AddFromSource(Data.Units.UnitSource source, string name)
    {
        static FileToAdd? Pick(IEnumerable<FileToAdd> files, string name) =>
            files.Where(file => string.Equals(file.Name, name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => file.Folder.Contains("Generated", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        try
        {
            FileToAdd? found = null;
            if (source.Mod is not null)
            {
                string gameData = Path.Combine(source.Mod.Folder, "GameData");
                found = Pick(NdfFilesIn(Directory.Exists(gameData) ? gameData : source.Mod.Folder), name);
            }
            if (found is null)
            {
                string zip = Data.Game.GameInstall.BaseZipOf(source.GameFolder);
                if (!File.Exists(zip)) return null;
                Model.Say(Texts.Get("Files.Opening", ("file", Path.GetFileName(zip))), NoticeKind.Working);
                FileToAdd? listed = Pick(await Task.Run(() => ArchiveReader.NdfFilesListedIn(zip)), name);
                found = listed is null ? null : (await Task.Run(() => ArchiveReader.WithContent(zip, [listed]))).FirstOrDefault();
                Model.Say("");
            }
            if (found is null) return null;
            await AddAndRead([found with { Game = source.Game }], fromFolder: false);
            return Model.Entries.FirstOrDefault(entry => entry.Source is not null && string.Equals(entry.Name, found.Name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Model.Say("");
            await Messages.Tell(Texts.Get("Files.Source.NotRead", ("name", source.Name), ("reason", error.Message)), DialogIcon.Error);
            return null;
        }
    }

    /// <summary>The main window's source, shared with the Units tab, in the Source bar.</summary>
    public void UseSources(Units.SourceSelection sources)
    {
        SourceBar.Selection = sources;
        sources.Changed += () => _ = FollowSource();
        sources.RefreshAsked += () => _ = ReadSourceAgain();
    }

    /// <summary>
    /// ⟳ beside the Source: the source's files are listed again while "Add the source's files" is on (files it gained
    /// are added), and those of its rows read from its folder are read again, as they are on disk now; files taken from
    /// the game's base.zip, as they are in it now (<see cref="ReadBaseZipAgain"/>).
    /// </summary>
    private async Task ReadSourceAgain()
    {
        if (SourceBar.Selection?.Chosen is not Data.Units.UnitSource source || Model.IsBusy || followingSource) return;
        await ReadBaseZipAgain(source);
        if (source.Mod is null) return;
        if (source.Key == sourceListed)
        {
            // listed again on top of what is there: rows already listed are kept as they are (their rules, switches and
            // edits), only files the source gained are added
            (sourceListed, sourceListedStart) = (null, null);
            await FollowSource();
        }
        string start = StartOf(source);
        foreach (FileEntry entry in Model.Entries.ToList())
            if (entry.Scanned && entry.ArchivedContent is null && entry.Source is string path && path.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                await ReadInBackground(entry);
    }

    /// <summary>
    /// The listed files taken from the game's base.zip are read out of it again, as after an update of the game: a file
    /// that is another one now is replaced, one that is gone leaves the list, and with the game itself as the Source, files
    /// it gained are added while "Add the source's files" is on.
    /// </summary>
    private async Task ReadBaseZipAgain(Data.Units.UnitSource source)
    {
        string zip = Data.Game.GameInstall.BaseZipOf(source.GameFolder);
        string start = StartOfFilesIn(zip);
        bool adds = source.Mod is null && source.Key == sourceListed && AddsSourceFiles;
        var listed = new HashSet<string>(Model.Entries.Select(entry => entry.Source).OfType<string>().Where(place => place.StartsWith(start, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
        if (!adds && listed.Count == 0) return;
        followingSource = true;
        try
        {
            Model.Say(Texts.Get("Files.Opening", ("file", Path.GetFileName(zip))), NoticeKind.Working);
            List<FileToAdd> files = await Task.Run(() =>
            {
                List<FileToAdd> all = ArchiveReader.NdfFilesListedIn(zip);
                return ArchiveReader.WithContent(zip, adds ? all : [.. all.Where(file => listed.Contains(file.Source))]).Select(file => file with { Game = source.Game }).ToList();
            });
            Model.Say("");
            // a run started meanwhile goes on with the files it began with
            if (Model.IsBusy) return;
            await ReadAll(Model.ReadArchiveAgain(start, files, adds, MainView.Of(this).EditorTab.HasEditsOf));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Model.Say("");
            await Messages.Tell(Texts.Get("Files.Source.NotRead", ("name", source.Name), ("reason", error.Message)), DialogIcon.Error);
        }
        finally
        {
            followingSource = false;
        }
        // another source was chosen meanwhile
        if (SourceBar.Selection?.Chosen is Data.Units.UnitSource chosen && chosen.Key != source.Key) await FollowSource();
    }

    /// <summary>A mod source's .ndf files: those of its GameData folder, each of the source's game.</summary>
    private static List<FileToAdd> ModSourceFiles(Data.Units.UnitSource source)
    {
        string gameData = Path.Combine(source.Mod!.Folder, "GameData");
        return [.. NdfFilesIn(Directory.Exists(gameData) ? gameData : source.Mod.Folder).Select(file => file with { Game = source.Game })];
    }

    /// <summary>"Add the source's files" (Settings): choosing a Source lists all its files. On unless switched off.</summary>
    private static bool AddsSourceFiles => AppData.Current.Settings["addSourceFiles"]?.GetValue<bool>() != false;

    /// <summary>The setting was switched: Add Its Files shows or hides, and switched on, the source's files are listed now.</summary>
    internal void SourceFilesSettingChanged()
    {
        SourceBar.AddsFilesItself = AddsSourceFiles;
        _ = FollowSource();
    }

    /// <summary>The source whose files were listed by themselves, by its key; null for none yet.</summary>
    private string? sourceListed;

    /// <summary>Where that source's files are (<see cref="StartOf"/>), to take them out when another is chosen.</summary>
    private string? sourceListedStart;

    /// <summary>True while a source's files are being listed, so a second source chosen meanwhile waits its turn.</summary>
    private bool followingSource;

    /// <summary>
    /// Lists all the files of the source just chosen, while "Add the source's files" is on, in place of those of the
    /// source listed this way before. Only those go: a file added by hand from anywhere else stays, and one of the new
    /// source's that is listed already (by hand, or a row of the same name and folder) is left as it is. Every file is
    /// taken, without asking which: what a user needs of a source is theirs to say, and the list's filter shows the
    /// files with rules first. Waits for a run to finish.
    /// </summary>
    private async Task FollowSource(bool onlyMissing = false)
    {
        if (!AddsSourceFiles || followingSource || Model.IsBusy) return;
        if (SourceBar.Selection?.Chosen is not Data.Units.UnitSource source || source.Key == sourceListed) return;
        followingSource = true;
        try
        {
            List<FileToAdd> files;
            if (source.Mod is not null) files = await Task.Run(() => ModSourceFiles(source));
            else
            {
                string zip = Data.Game.GameInstall.BaseZipOf(source.GameFolder);
                Model.Say(Texts.Get("Files.Opening", ("file", Path.GetFileName(zip))), NoticeKind.Working);
                files = [.. (await Task.Run(() => ArchiveReader.WithContent(zip, ArchiveReader.NdfFilesListedIn(zip)))).Select(file => file with { Game = source.Game })];
                Model.Say("");
            }
            if (sourceListedStart is string before)
                Model.RemoveWhere(entry => entry.Source?.StartsWith(before, StringComparison.OrdinalIgnoreCase) == true);
            sourceListed = source.Key;
            sourceListedStart = StartOf(source);
            // after Reopen Last List: only the files the list lacks, without "4,966 duplicates skipped" for those it holds
            if (onlyMissing)
            {
                HashSet<string> listed = [.. Model.Entries.Select(entry => entry.Key)];
                files = [.. files.Where(file => !listed.Contains(EasyNdf.Engine.Export.FileReferences.Key(file.Folder, file.Name)))];
            }
            IReadOnlyList<FileEntry> toRead = await Model.AddFiles(files, fromFolder: true, (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.Skip, true)));
            await ReadAll(toRead);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Model.Say("");
            // not tried again for this source until another is chosen: the message would come back at every change
            sourceListed = source.Key;
            await Messages.Tell(Texts.Get("Files.Source.NotRead", ("name", source.Name), ("reason", error.Message)), DialogIcon.Error);
        }
        finally
        {
            followingSource = false;
        }
        // another source was chosen while this one's files were listed
        if (SourceBar.Selection?.Chosen is Data.Units.UnitSource now && now.Key != sourceListed) await FollowSource();
    }

    /// <summary>
    /// How the place of every file of a source starts: a mod's files are on disk in its folder; a game's are inside
    /// its base.zip ("...\base.zip > GameData/...").
    /// </summary>
    private static string StartOf(Data.Units.UnitSource source) => source.Mod is not null
        ? Path.GetFullPath(source.Mod.Folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar
        : StartOfFilesIn(Data.Game.GameInstall.BaseZipOf(source.GameFolder));

    /// <summary>How the place of every file taken from an archive starts.</summary>
    private static string StartOfFilesIn(string archive) => Path.GetFullPath(archive) + " > ";

    private async void AddFolderClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Texts.Get("Files.AddFolder.Title") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        await AddFolderFiles(NdfFilesIn(dialog.FolderName));
    }

    /// <summary>
    /// Adds the .ndf files found in a folder (the HTML app's <c>addFolderFiles</c>). For a big folder, such as the
    /// game's whole GameData, it offers to take only the files the open mod has presets for. Their game is found or
    /// asked first, as the mods that may run on them are those of their game.
    /// </summary>
    private async Task AddFolderFiles(List<FileToAdd> found)
    {
        if (found.Count == 0) { Model.Say(Texts.Get("Files.AddFolder.NoneFound"), NoticeKind.Caution); return; }
        if (await WithGames(found) is not List<FileToAdd> withGames) return;
        List<FileToAdd>? taken = await ChooseFolderFiles(withGames);
        if (taken is not null) await AddAndRead(taken, fromFolder: true);
    }

    /// <summary>
    /// The files to take of a folder's (the "Adding a folder" setting): every one, asking first for a big folder, or
    /// only those the open mod has presets for. Null when there are none to take, or the user cancels.
    /// </summary>
    private async Task<List<FileToAdd>?> ChooseFolderFiles(List<FileToAdd> found)
    {
        if (found.Count == 0) { Model.Say(Texts.Get("Files.AddFolder.NoneFound"), NoticeKind.Caution); return null; }
        // the "Adding a folder" setting: every file (asking first for a big folder), or only those with a preset
        bool onlyWithPreset = (string?)AppData.Current.Settings["folderMode"] == "matched";
        if (!onlyWithPreset && found.Count > 150)
        {
            DialogAnswer answer = await Messages.Ask(
                Texts.Get("Files.AddFolder.BigAsk", ("count", FileStatus.Count(found.Count))),
                new DialogOptions { Icon = DialogIcon.Question, Ok = Texts.Get("Files.AddFolder.AddAll"), Alternative = Texts.Get("Files.AddFolder.OnlyWithPreset"), Cancel = Texts.Get("Common.Cancel") });
            if (answer.Choice == DialogChoice.Cancel) return null;
            onlyWithPreset = answer.Choice == DialogChoice.Alternative;
        }
        if (onlyWithPreset)
        {
            int all = found.Count;
            // the files the Armory's changes are written into, those generated divisions are made from, and those a rule
            // set of a mod that is on applies to, count; only the mods of a file's own game run on it
            var armoryFiles = new Dictionary<GameTitle, IReadOnlySet<string>>();
            bool HasRules(FileToAdd file)
            {
                GameTitle game = file.Game ?? GameTitle.Warno;
                if (!armoryFiles.TryGetValue(game, out IReadOnlySet<string>? files))
                    armoryFiles[game] = files = new HashSet<string>(FileRunner.FilesWithArmoryRules(game).Concat(FileRunner.FilesGeneratedListsRead(game)), StringComparer.OrdinalIgnoreCase);
                return files.Contains(file.Name) || FileRunner.HasRuleSetsFor(file.Name, file.Folder, game);
            }
            found = found.Where(HasRules).ToList();
            if (found.Count == 0)
            {
                Model.Say(Texts.Get("Files.AddFolder.NoneWithPreset", ("count", FileStatus.Count(all))), NoticeKind.Caution);
                return null;
            }
        }
        return found;
    }

    /// <summary>
    /// Files and folders dropped on the app: files are added as Add files... adds them, and folders as Add folder...
    /// does; the files in dropped archives join those of the folders. Mods (.json) dropped here come with the Rules tab;
    /// for now they are passed over.
    /// </summary>
    public async Task AddDropped(IReadOnlyList<string> paths)
    {
        // mod files and packages (.mod.zip) dropped here are not game files: a package is not an archive of them
        var files = paths.Where(File.Exists).Where(path => !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !Data.ModPackage.IsPackage(path)).ToList();
        var folders = paths.Where(Directory.Exists).ToList();
        if (folders.Count == 0)
        {
            await AddLooseFiles(files);
            return;
        }
        await AddNdfFiles(files.Where(path => !ArchiveReader.IsArchive(path)).ToList());
        List<FileToAdd> inside = await OpenArchives(files.Where(ArchiveReader.IsArchive).ToList());
        foreach (string folder in folders) inside.AddRange(NdfFilesIn(folder));
        await AddFolderFiles(inside);
    }

    /// <summary>
    /// Files picked with Add files..., or dropped: .ndf files are added; .zip and .rar files are opened, and the .ndf
    /// files inside are added as a folder's are.
    /// </summary>
    private async Task AddLooseFiles(IReadOnlyList<string> paths)
    {
        await AddNdfFiles(paths.Where(path => !ArchiveReader.IsArchive(path)).ToList());
        List<FileToAdd> inside = await OpenArchives(paths.Where(ArchiveReader.IsArchive).ToList());
        if (inside.Count > 0) await AddFolderFiles(inside);
    }

    /// <summary>Adds the .ndf files among files that are not archives; the others are named in a message and left out.</summary>
    private async Task AddNdfFiles(IReadOnlyList<string> paths)
    {
        var notNdf = paths.Where(path => !IsNdf(path)).Select(path => Path.GetFileName(path)).ToList();
        if (notNdf.Count > 0) await Messages.Tell(NotLoadedMessage(notNdf), DialogIcon.Error);
        var ndf = paths.Where(IsNdf).Select(LooseFile).ToList();
        if (ndf.Count > 0) await AddAndRead(ndf, fromFolder: false);
    }

    /// <summary>
    /// Opens each archive in turn (the HTML app's <c>openArchives</c>); whatever could not be opened is said once, at the end.
    /// </summary>
    private async Task<List<FileToAdd>> OpenArchives(IReadOnlyList<string> archives)
    {
        var found = new List<FileToAdd>();
        if (archives.Count == 0) return found;
        var problems = new List<string>();
        var empty = new List<string>();
        foreach (string archive in archives)
        {
            string name = Path.GetFileName(archive);
            Model.Say(Texts.Get("Files.Opening", ("file", name)), NoticeKind.Working);
            try
            {
                List<FileToAdd> files = await Task.Run(() => ArchiveReader.NdfFilesIn(archive));
                if (files.Count > 0) found.AddRange(files);
                else empty.Add(name);
            }
            catch (Exception error) when (error is ArchiveProblem or IOException or UnauthorizedAccessException)
            {
                problems.Add(Texts.Get("Files.Archive.NotOpened", ("file", name), ("reason", error.Message)));
            }
        }
        Model.Say("");
        if (empty.Count > 0)
            problems.Add(Texts.Count("Files.Archive.Empty", empty.Count, ("files", string.Join(", ", empty.Select(n => "\"" + n + "\"")))));
        if (problems.Count > 0) await Messages.Tell(string.Join(" ", problems), DialogIcon.Error);
        return found;
    }

    /// <summary>
    /// What is said about files left out for not being .ndf files: their names, five at most (the HTML app's <c>ndfOnly</c>).
    /// </summary>
    private static string NotLoadedMessage(IReadOnlyList<string> names)
    {
        string named = string.Join(", ", names.Take(5).Select(name => "\"" + name + "\""));
        if (names.Count == 1) return Texts.Get("Files.NotNdf.One", ("file", named));
        if (names.Count > 5) named = Texts.Get("Files.NotNdf.AndMore", ("files", named), ("more", FileStatus.Count(names.Count - 5)));
        return Texts.Get("Files.NotNdf.Several", ("count", FileStatus.Count(names.Count)), ("files", named));
    }

    /// <summary>
    /// Whether a file can go on the list: an .ndf file, or a dictionary file (.csv) such as the mod's UNITS.csv, which
    /// the Armory's division names and Text rules are written into.
    /// </summary>
    private static bool IsNdf(string path) =>
        path.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase) || Data.Divisions.FileAndTextRules.IsDictionaryFile(path);

    /// <summary>
    /// A file added on its own, with the folders it sits in from GameData on when it is a dictionary file such as
    /// UNITS.csv, so the export puts it in the mod's Localisation folder as the game wants it.
    /// </summary>
    /// <summary>
    /// The File Editor's Open File: the file is added to the list too, so the two stay in step. A file of
    /// the same name already listed asks as Add Files does (Replace, Keep both, Skip, or the setting's answer). Gives back
    /// the row to open: the one added or replaced, or the listed one when this file was skipped; null when nothing was
    /// added (its game question cancelled, or a run going).
    /// </summary>
    /// <summary>
    /// The tutorial's Ammunition.ndf: the one listed already, else the built-in sample, added and read (it is the game's,
    /// in the game's folder for it). Null while a run is going.
    /// </summary>
    internal async Task<FileEntry?> EnsureTutorialFile()
    {
        FileEntry? Listed() => Model.Entries.FirstOrDefault(entry => string.Equals(entry.Name, TutorialSample.Name, StringComparison.OrdinalIgnoreCase));
        // the user's own Ammunition.ndf (the game's is large, deep in its folders, with other mods' edits) leaves the
        // list while the tutorial runs, so the tutorial works on its sample as it says; it comes back as the tutorial ends
        if (!Model.IsBusy)
            Model.SetAsideForTutorial(entry => string.Equals(entry.Name, TutorialSample.Name, StringComparison.OrdinalIgnoreCase) && !TutorialSample.Is(entry));
        if (Listed() is null && !Model.IsBusy)
            await AddAndRead([FileToAdd.OnDisk(TutorialSample.FilePath()) with { Game = GameTitle.Warno }], fromFolder: false);
        // a search or "Has rules" left from before would hide it (no rules apply to it yet): the list shows everything
        if (Listed() is FileEntry sample)
        {
            if (!Model.Shown.Any(row => row.Entry == sample))
            {
                Model.Search = "";
                Model.ShowOnly = ShowOnly.All;
            }
            // a closed folder hides its row, which the tutorial's later steps ask to click
            Model.OpenFoldersOf(entry => ReferenceEquals(entry, sample));
            if (Model.Shown.FirstOrDefault(row => ReferenceEquals(row.Entry, sample)) is FileRow shown) BringIntoSight(shown);
        }
        return Listed();
    }

    /// <summary>
    /// The tutorial has ended: the user's own Ammunition.ndf it set aside comes back, and its sample goes. During a run
    /// it waits for the run to end, as the run is using the list.
    /// </summary>
    internal void PutBackAfterTutorial()
    {
        if (!Model.IsBusy)
        {
            Model.PutBackAfterTutorial(TutorialSample.Is);
            return;
        }
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        wait.Tick += (_, _) =>
        {
            if (Model.IsBusy) return;
            wait.Stop();
            Model.PutBackAfterTutorial(TutorialSample.Is);
        };
        wait.Start();
    }

    internal async Task<FileEntry?> AddForEditor(string path)
    {
        FileToAdd file = LooseFile(path);
        string full = Path.GetFullPath(path);
        HashSet<FileEntry> before = [.. Model.Entries];
        await AddAndRead([file], fromFolder: false);
        // the row the file went into: new, or the listed one it replaced
        FileEntry? row = Model.Entries.LastOrDefault(entry => !before.Contains(entry) && string.Equals(entry.Source, full, StringComparison.OrdinalIgnoreCase))
            ?? Model.Entries.LastOrDefault(entry => string.Equals(entry.Source, full, StringComparison.OrdinalIgnoreCase));
        if (row is not null) return row;
        // skipped: the file already listed under that name
        string key = EasyNdf.Engine.Export.FileReferences.Key(file.Folder, file.Name);
        return Model.Entries.FirstOrDefault(entry => entry.Key == key);
    }

    private static FileToAdd LooseFile(string path)
    {
        if (!Data.Divisions.FileAndTextRules.IsDictionaryFile(path) || Data.Divisions.DivisionExtras.GameDataFolderOf(path) is not string gameData)
            return FileToAdd.OnDisk(path);
        string fromGameData = Path.GetRelativePath(Path.GetDirectoryName(gameData)!, Path.GetDirectoryName(path)!).Replace('\\', '/');
        return FileToAdd.OnDisk(path, fromGameData);
    }

    /// <summary>
    /// Shows or hides the dashed outline that marks the list as the place dropped files land (the HTML app's
    /// <c>#dropHint</c>): 4 pixels inside the list box, and 3 below its headings, clear of a scroll bar.
    /// </summary>
    public void ShowDropHint(bool show)
    {
        DropHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        double top = ListHeader.TranslatePoint(new Point(0, ListHeader.ActualHeight), ListArea).Y + 3;
        double scrollBar = ListScroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 14 : 0;
        DropHint.Margin = new Thickness(4, top, 4 + scrollBar, 4);
    }

    /// <summary>A key the focused control did not take (see <see cref="MainView.HandleShortcut"/>).</summary>
    public void HandleShortcut(KeyEventArgs e)
    {
        // Keys given to Details are its own: Delete there must not remove a file from the list above it
        if (Keyboard.FocusedElement is Visual focused && DetailsArea.IsAncestorOf(focused))
        {
            if (DetailsArea.Content is DetailsPanel details && Keyboard.FocusedElement is not TextBox) details.HandleShortcut(e);
            return;
        }
        // Keys typed in a text box or a dropdown are theirs; the list's own keys wait while a run goes, as the list does.
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem || Model.IsBusy) return;
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (Model.HasFiles) Model.SelectAllShown();
        }
        else if (e.Key == Key.Delete && KeyboardHelp.NoneOrShift())
        {
            e.Handled = true;
            if (Model.HasSelection) RemoveClicked(this, e);
        }
        // the same keys as the rule list's groups
        else if (Model.GroupByFolder && RulesPage.IsCollapseAllKey(e)) { e.Handled = true; Model.CloseAllFolders(); }
        else if (Model.GroupByFolder && RulesPage.IsExpandAllKey(e)) { e.Handled = true; Model.OpenAllFolders(); }
    }

    /// <summary>
    /// Every .ndf file in a folder and the folders under it, each with the folder it sat in, starting with the chosen
    /// folder's own name ("GameData/Gameplay/Unit"), as a browser names them.
    /// </summary>
    private static List<FileToAdd> NdfFilesIn(string folder)
    {
        string parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) ?? folder;
        var found = new List<FileToAdd>();
        // the game's copies of its own files in a mod folder (base, an update's backups) would list them twice
        foreach (string path in GameUpdateCheck.FilesLeavingOutGameCopies(folder))
        {
            if (!IsNdf(path)) continue;
            string relativeFolder = Path.GetRelativePath(parent, Path.GetDirectoryName(path)!).Replace('\\', '/');
            found.Add(FileToAdd.OnDisk(path, relativeFolder));
        }
        return found;
    }

    /// <summary>Waits for a pause in typing before searching, as the HTML app does, so a long list does not redraw at each key.</summary>
    private readonly DispatcherTimer searchPause = new() { Interval = TimeSpan.FromMilliseconds(160) };

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        searchPause.Stop();
        searchPause.Start();
    }

    private void SearchPaused(object? sender, EventArgs e)
    {
        searchPause.Stop();
        Model.Search = SearchBox.Text;
    }

    /// <summary>
    /// Makes "Show only" as wide as its longest choice, so none is cut short in any language: the box's own parts (its
    /// padding and arrow) are what it asks for beyond the choice shown now.
    /// </summary>
    private void SizeShowOnly()
    {
        string Choice(object item) => (item as ComboBoxItem)?.Content as string ?? "";
        ShowOnlyChoice.MinWidth = 0;
        ShowOnlyChoice.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double parts = ShowOnlyChoice.DesiredSize.Width - TextWidthExact(Choice(ShowOnlyChoice.SelectedItem));
        double widest = ShowOnlyChoice.Items.Cast<object>().Max(item => TextWidthExact(Choice(item)));
        ShowOnlyChoice.MinWidth = Math.Ceiling(parts + widest);
    }

    private void ShowOnlyChanged(object sender, SelectionChangedEventArgs e)
    {
        // The first change comes while the page is being built, before there is a list.
        if (Model is not null) Model.ShowOnly = (ShowOnly)ShowOnlyChoice.SelectedIndex;
    }

    // ---- Preview, Run export and what they leave ----

    internal FileRunner Runner => MakeRunner();

    /// <param name="overwriteSource">The Export window's "overwrite my source files" was ticked.</param>
    /// <param name="everyFileToChosenFolder">Every file goes into the folder chosen, as for a .zip.</param>
    /// <param name="everyFile">Every file that is on is written, edited or not, whatever scope is saved (the Export window's "Selected").</param>
    /// <param name="generateAsked">The export is to generate the mod: the popup about names the game no longer has says it was not.</param>
    private FileRunner MakeRunner(bool overwriteSource = false, bool everyFileToChosenFolder = false, bool everyFile = false, bool generateAsked = false) =>
        new(Model, RunSettings.From(AppData.Current.Settings) is var settings && everyFile ? settings with { ExportEveryFile = true } : settings)
        {
            AskGameMod = AskGameMod, ShowFilesWithErrors = ShowFilesWithErrors,
            ShowStops = stops => _ = ShowStops(stops, Texts.Get("Files.Run.ExportWouldStop.Title"), ""),
            AskRemovedNames = stopped => RemovedNamesFix.AskAfterRun(Messages, Model.Entries, generateAsked, stopped),
            OverwriteSource = overwriteSource, EveryFileToChosenFolder = everyFileToChosenFolder,
        };

    /// <summary>Fix for This WARNO Version…: the popup that takes the names the game no longer has out of the mods' rules.</summary>
    private async Task FixRemovedNames()
    {
        if (Model.IsBusy || Messages.IsOpen) return;
        await RemovedNamesFix.Open(Messages, [.. Model.Entries.Where(entry => entry.RemovedNames is { Count: > 0 })]);
    }

    /// <summary>
    /// "Show Them" on the notice of files a run found values in that would stop mod generation: the list shows only files
    /// with errors or warnings, and the first of those files is chosen, its Details open.
    /// </summary>
    private void ShowFilesWithErrors(FileEntry first)
    {
        MainView view = MainView.Of(this);
        view.ShowTab(view.FilesTabItem);
        Model.ShowOnly = ShowOnly.ErrorsOrWarnings;
        // a search that hides them is put aside
        if (!Model.Shown.Any(row => ReferenceEquals(row.Entry, first)) && Model.SearchText != "") Model.Search = "";
        // grouped by folder, their folders open: a closed folder's files are not rows to choose
        if (Model.GroupByFolder) Model.OpenFoldersOf(entry => ReferenceEquals(entry, first) || entry.LastRun?.ValueErrors.Count > 0);
        // the first in the list's order, which is not always the order the files ran in
        FileRow? chosen = Model.Shown.FirstOrDefault(row => row.Entry.LastRun?.ValueErrors.Count > 0) ?? Model.Shown.FirstOrDefault(row => ReferenceEquals(row.Entry, first));
        if (chosen is null) return;
        Model.Click(chosen, control: false, shift: false);
        BringIntoSight(chosen);
        if (Panes.IsFolded) Panes.Fold(false);
    }

    /// <summary>
    /// Asks which WARNO mod an EasyNDF mod's UNITS.csv is for, by the mod's folder name under WARNO\Mods; "" or null
    /// when cancelled.
    /// </summary>
    private async Task<string?> AskGameMod(string modName)
    {
        string typed = await Messages.AskName(Texts.Get("Files.Run.AskGameMod"), new DialogOptions
        {
            Icon = DialogIcon.Question,
            Input = FileRunner.KeptGameMod(modName) ?? "",
            Placeholder = Texts.Get("Files.Run.AskGameMod.Hint"),
            Note = Texts.Get("Files.Run.AskGameMod.Note", ("mod", modName)),
            NeedsInput = true,
        });
        if (typed == "") return null;
        // a path to the folder, as copied from Explorer, is taken for its last folder's name; it is joined to the export's
        // Localisation folder, so anything else that is not a folder name (".." or a drive) would send the files elsewhere
        string name = Path.GetFileName(typed.Trim().TrimEnd('\\', '/'));
        if (!FileRunner.IsFolderName(name))
        {
            await Messages.Tell(Texts.Get("Files.Run.AskGameMod.NotAName", ("typed", typed)), DialogIcon.Error);
            return null;
        }
        return name;
    }

    /// <summary>"WARNO Mod Folder…" in UNITS.csv's menu: the mod folder its export goes into, asked again and kept.</summary>
    private async Task ChangeGameMod()
    {
        string modName = AppData.Current.OpenMod.Name;
        if (await AskGameMod(modName) is string typed) FileRunner.KeepGameMod(modName, typed);
    }

    private async void PreviewClicked(object sender, RoutedEventArgs e) => await Preview();

    /// <summary>The progress line's Cancel: the run stops after the file it is on.</summary>
    private void CancelRunClicked(object sender, RoutedEventArgs e) => Model.CancelRun();

    /// <summary>The Conflicts button: shown with how many values more than one mod changes, once a run finds some.</summary>
    private void ShowConflictsButton()
    {
        int count = Mods.ModConflictList.Count;
        ConflictsButton.Content = Texts.Get("Files.Conflicts", ("count", Texts.Number(count)));
        ConflictsButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // and each file's, for "Has conflicts" and "Errors or warnings"
        Model?.ConflictsFound(Mods.ModConflictList.CountIn);
    }

    /// <summary>The Conflicts button: the Mod Conflicts window, on every conflict found.</summary>
    private void ConflictsClicked(object sender, RoutedEventArgs e) => MainView.Of(this).Conflicts.Open();

    /// <summary>
    /// What the Preview button does: the run, then what Export would ask about in the divisions and units (see
    /// <see cref="DivisionsAreChecked"/>) as notices, with no question.
    /// </summary>
    internal async Task Preview()
    {
        // during the tutorial only its Ammunition.ndf runs: quick, and only the tutorial's own rule shows
        if (MainView.Find(this)?.Tour.IsRunning == true
            && Model.Entries.FirstOrDefault(entry => string.Equals(entry.Name, TutorialSample.Name, StringComparison.OrdinalIgnoreCase)) is FileEntry sample)
        {
            await PreviewOnly(sample);
            return;
        }
        await Runner.Run(write: false, ChooseExportFolder);
        if (Model.IsCancelRequested) return;
        foreach (UnitsPage.ModWarnings mod in await DivisionWarningsFound())
        {
            string shown = string.Join(" ", mod.Warnings.Take(3))
                + (mod.Warnings.Count > 3 ? " " + Texts.Get("Files.Run.DivisionWarnings.More", ("count", mod.Warnings.Count - 3)) : "");
            Model.Say(Texts.Get("Files.Run.DivisionWarnings", ("mod", mod.Mod), ("warnings", shown)), NoticeKind.Problem);
        }
    }

    /// <summary>A Preview of one file only, as Details offers for a file with no run yet.</summary>
    internal Task PreviewOnly(FileEntry entry) => Runner.Run(write: false, ChooseExportFolder, Model.Entries.Where(other => !ReferenceEquals(other, entry)).ToHashSet());

    /// <summary>
    /// Export: the Export window (where, the options, what will be written) stands for the folder window; then the
    /// divisions' and watermarks' questions, and the run. With "Pack into one .zip" the files are gathered in a folder
    /// of their own first, in the folders the .zip keeps, then packed into the folder chosen. With "Remember this folder
    /// for these files" off (and always for a .zip) the files keep the folders they had.
    /// </summary>
    /// <summary>Opens the Export window as the Export button does (the tutorial, going to a step inside it).</summary>
    internal void OpenExportNow() => RunClicked(this, new RoutedEventArgs());

    private async void RunClicked(object sender, RoutedEventArgs e)
    {
        if (Model.IsBusy) return;
        // the mod is still being generated from the last export: its console comes forward
        if (Dialogs.GenerateWindow.IsBusy)
        {
            Dialogs.GenerateWindow.BringForward();
            Model.Say(Texts.Get("Generate.Busy"));
            return;
        }
        if (FileRunner.FilesThatRun(Model.Entries, everyFile: true).Count == 0)
        {
            await Runner.Run(write: true, ChooseExportFolder);
            return;
        }
        if (await MainView.Of(this).ExportWindow.Open(Model.Entries, Model.SelectedEntries, LastExportFolder(), GameOfList(),
                RecentExportFolders.For(AppData.Current.Settings, GameOfList(), GameInstalls())) is not ExportChoice choice) return;
        // the card shows at once: the checks before the run can take seconds
        Model.StartProgress(exporting: true);
        Model.ShowStep(Texts.Get("Files.Run.Card.GettingReady"));
        Model.IsPreparing = true;
        try
        {
            await ExportChosen(choice);
        }
        finally
        {
            Model.IsPreparing = false;
        }
    }

    /// <summary>Export after the Export window: the divisions' and watermarks' questions, then the run, as chosen there.</summary>
    private async Task ExportChosen(ExportChoice choice)
    {
        // weapon changes made before a game update follow their weapons first, as the export writes them
        await MainView.Of(this).UnitsTab.LookOverBeforeExport(Mods.ModStack.RunningOn(FilesToExport()));
        if (!await DivisionsAreChecked() || !await WatermarksAreUpToDate()) return;
        // a game mod folder a game update left behind: said before anything is written into it (not for a .zip)
        if (choice.Zip is null && !await ExportFoldersAreUpToDate(choice.Folder)) return;
        HashSet<FileEntry>? skipped = await AskAboutEarlierExports();
        if (skipped is null || Model.IsCancelRequested) return;
        skipped.UnionWith(choice.LeftOut);
        bool remember = AppData.Current.Settings["rememberExportFolder"]?.GetValue<bool>() != false && choice.Zip is null;
        Dictionary<FileEntry, string?> folders = Model.Entries.ToDictionary(entry => entry, entry => entry.ExportFolder);
        System.Text.Json.Nodes.JsonNode? modFolders = AppData.Current.State["exportFolders"]?.DeepClone();
        string? folder = choice.Folder, gathered = null;
        if (choice.Zip is not null && folder is not null)
        {
            gathered = Path.Combine(Path.GetTempPath(), "EasyNDF", "export-" + Guid.NewGuid().ToString("N")[..8]);
            string root = FileRunner.ZipRootFor(folder);
            folder = Path.Combine(gathered, Path.GetRelativePath(root, folder));
        }
        // "Selected" writes the selected files as the Export window counted them, edited or not; the files not selected are left out
        FileRunner runner = MakeRunner(choice.OverwriteSource, everyFileToChosenFolder: gathered is not null, everyFile: choice.SelectedFiles,
            generateAsked: choice.Generate is not null && choice.Zip is null);
        // one export is one step to undo: it sets the rows' folders as it starts and the mods' folders as it goes, which
        // were filed as two steps, the second with nothing to see when undone
        UndoHistory history = MainView.Of(this).History;
        bool wasPaused = history.IsPaused;
        history.IsPaused = true;
        try
        {
            await runner.Run(write: true, () => Task.FromResult(folder), skipped);
            if (runner.Stopped)
            {
                if (!remember) PutBackExportFolders(folders, modFolders);
                await SayExportStopped(runner);
                return;
            }
            string? opened = gathered is null ? MostExportedFolder() : null;
            if (gathered is not null && choice.Zip is not null) await Pack(gathered, choice.Zip);
            if (!remember) PutBackExportFolders(folders, modFolders);
            // names the game no longer has stop mod generation: the run asked about them, and the mod is not generated
            if (!Model.Entries.Any(entry => entry.RemovedNames is { Count: > 0 }) && await GenerationGoesAhead(choice, runner)) GenerateIfAsked(choice, runner);
            if (AppData.Current.Settings["openAfterExport"]?.GetValue<bool>() != true) return;
            if (choice.Zip is not null && File.Exists(choice.Zip)) ShowInExplorer(choice.Zip);
            else if (opened is not null) OpenFolder(opened);
        }
        finally
        {
            history.IsPaused = wasPaused;
            history.Mark();
            if (gathered is not null)
            {
                try { Directory.Delete(gathered, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>
    /// The export stopped before writing any file: what it stopped on, in a popup (<see cref="ShowStops"/>).
    /// </summary>
    private async Task SayExportStopped(FileRunner runner)
    {
        List<FileRunner.Stop> stops = [.. runner.StopsGeneration];
        if (stops.Count == 0) return;
        // the progress card goes: nothing is under way any more
        Model.IsPreparing = false;
        await ShowStops(stops, Texts.Get("Files.Run.ExportStopped.Title"), stops.All(stop => stop.Name is not null)
            ? Texts.Count("Files.Run.ExportStopped.Names", stops.Count, ("game", GameOfList().Name)) : Texts.Get("Files.Run.ExportStopped.Problems", ("game", GameOfList().Name)));
    }

    /// <summary>What stops mod generation, in a popup (<see cref="StopLines"/>). A click on a line opens the rule behind it, or shows the file it is in.</summary>
    private Task ShowStops(IReadOnlyList<FileRunner.Stop> stops, string title, string text) =>
        Dialogs.ListPopup.Show(Messages, DialogIcon.Error, title, text, StopLines.Of(stops, MainView.Of(this).RulesTab, ShowFilesWithErrors));

    /// <summary>
    /// Before "Generate the mod after export": what the export found that stops the game's mod generation (too few
    /// weapons for a squad's soldiers, and the like) is said in a popup, and the mod is not generated.
    /// </summary>
    private async Task<bool> GenerationGoesAhead(ExportChoice choice, FileRunner runner)
    {
        if (choice.Generate is null || choice.Zip is not null || runner.StopsGeneration.Count == 0) return true;
        int count = runner.StopsGeneration.Count;
        await Messages.Ask(Texts.Count("Files.Run.GenerationStops.Ask", count, ("count", FileStatus.Count(count)), ("first", runner.StopsGeneration[0].Line))
            + "\n\n" + Texts.Get("Files.Run.GenerationStops.NotGenerated"), new DialogOptions
        {
            Icon = DialogIcon.Error,
            Title = Texts.Get("Files.Run.RemovedNames.Title"),
            Ok = Texts.Get("Files.Run.RemovedNames.Close"),
            InfoOnly = true,
        });
        return false;
    }

    /// <summary>
    /// "Generate the mod after export": once the files are written into the mod, its console opens and runs the mod's
    /// GenerateMod.bat, then starts the game when "Launch" was ticked. Not when the export was stopped or wrote nothing there.
    /// </summary>
    private void GenerateIfAsked(ExportChoice choice, FileRunner runner)
    {
        if (choice.Generate is not GameModFolder mod || choice.Zip is not null || Model.IsCancelRequested) return;
        string inside = Path.TrimEndingDirectorySeparator(mod.Folder) + Path.DirectorySeparatorChar;
        int written = Model.Entries.Count(entry => entry.Done && entry.ExportedPath is string path && path.StartsWith(inside, StringComparison.OrdinalIgnoreCase));
        if (written == 0) return;
        // the dictionaries it made and the files the mods carry count too, as in the Export window's list
        HashSet<string> listed = new(Model.Entries.Where(entry => entry.Done && entry.ExportedPath is not null).Select(entry => Path.GetFullPath(entry.ExportedPath!)), StringComparer.OrdinalIgnoreCase);
        written += runner.AlsoWritten.Count(path => path.StartsWith(inside, StringComparison.OrdinalIgnoreCase) && !listed.Contains(path));
        Dialogs.GenerateWindow.Start(Window.GetWindow(this), MainView.Of(this).CaptionButtons.Visibility != Visibility.Visible, mod, choice.Launch, choice.DevMode, choice.SkipIntro, written, mod.Folder, choice.Maps ?? []);
    }

    /// <summary>"Pack into one .zip": the files gathered for it, in their folders, into the .zip; said under the list.</summary>
    private async Task Pack(string gathered, string zip)
    {
        List<FileEntry> written = [.. Model.Entries.Where(entry => entry.Done && entry.ExportedPath is string path && path.StartsWith(gathered, StringComparison.OrdinalIgnoreCase))];
        if (!Directory.Exists(gathered) || !Directory.EnumerateFiles(gathered, "*", SearchOption.AllDirectories).Any()) return;
        try
        {
            await Task.Run(() => System.IO.Compression.ZipFile.CreateFromDirectory(gathered, zip));
            Model.Say(Texts.Get("Files.Export.ZipDone", ("files", FileListModel.Files(Directory.EnumerateFiles(gathered, "*", SearchOption.AllDirectories).Count())), ("zip", Path.GetFileName(zip))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await Messages.Tell(Texts.Get("Files.Export.ZipFailed", ("reason", error.Message)), DialogIcon.Error);
        }
        // the gathered copies are gone with their folder: "Save as zip..." has nothing to pack from them
        foreach (FileEntry entry in written) entry.ExportedPath = null;
    }

    /// <summary>"Remember this folder for these files" off: each file has the export folder it had before, and each mod the folder kept for it.</summary>
    private void PutBackExportFolders(Dictionary<FileEntry, string?> folders, System.Text.Json.Nodes.JsonNode? modFolders)
    {
        // set straight, not as "Export folder..." does: the rows keep what the export said
        foreach ((FileEntry entry, string? folder) in folders)
        {
            if (entry.ExportFolder == folder || !Model.Entries.Contains(entry)) continue;
            entry.ExportFolder = folder;
            Model.RowChanged(entry);
        }
        AppData.Current.State["exportFolders"] = modFolders;
        AppData.Current.SaveState();
    }

    /// <summary>
    /// The files Run export writes, as the run itself picks them (<see cref="FileRunner.FilesThatRun"/>): files that run
    /// only because of another mod or the Armory are asked about too.
    /// </summary>
    private List<FileEntry> FilesToExport()
    {
        bool everyFile = (string?)AppData.Current.Settings["exportScope"] == "all";
        return FileRunner.FilesThatRun(Model.Entries, everyFile);
    }

    /// <summary>"Don't show again during this session" was ticked in the divisions' check: it is not shown again until the app restarts.</summary>
    private bool divisionCheckHidden;

    /// <summary>
    /// Before Run export: what may not work in the game in the divisions and units the mods that run on this export
    /// change (see <see cref="UnitsPage.DivisionWarnings"/>), with Export Anyway or Cancel. True to go on. A mod switched
    /// off, or for another game, is not checked: none of its divisions are written.
    /// </summary>
    private async Task<bool> DivisionsAreChecked()
    {
        // what stops mod generation stops the export, unless files that fail the safety check are written all the same
        bool mayGoOn = AppData.Current.Settings["holdBackFailing"]?.GetValue<bool>() == false;
        List<UnitsPage.ModWarnings> warnings = await DivisionWarningsFound();
        if (!mayGoOn && warnings.Any(mod => mod.Warnings.AnyStops))
        {
            await Messages.Ask(Texts.Get(warnings.Count > 1 ? "Divisions.Check.AskSeveral" : "Divisions.Check.Ask"), new DialogOptions
            {
                Icon = DialogIcon.Error, Title = Texts.Get("Files.Run.ExportStopped.Title"), Extra = WarningList(warnings), InfoOnly = true, Ok = Texts.Get("Files.Run.RemovedNames.Close"),
            });
            return false;
        }
        if (divisionCheckHidden || warnings.Count == 0) return true;
        DialogAnswer answer = await Messages.Ask(Texts.Get(warnings.Count > 1 ? "Divisions.Check.AskSeveral" : "Divisions.Check.Ask"), new DialogOptions
        {
            // one that stops mod generation is an error
            Icon = warnings.Any(mod => mod.Warnings.AnyStops) ? DialogIcon.Error : DialogIcon.Warning,
            Extra = WarningList(warnings),
            Ok = Texts.Get("Divisions.Check.ExportAnyway"),
            CheckText = Texts.Get("Divisions.Check.HideForSession"),
        });
        if (answer.IsChecked) divisionCheckHidden = true;
        return answer.Choice == DialogChoice.Ok;
    }

    /// <summary>
    /// What may not work in the game in the divisions and units changed by the mods that run on the files Export would
    /// write, by mod. A mod switched off, or for another game, is not checked: none of its divisions are written.
    /// </summary>
    private async Task<List<UnitsPage.ModWarnings>> DivisionWarningsFound()
    {
        HashSet<string> running = [.. Mods.ModStack.RunningOn(FilesToExport()).Select(mod => mod.Name)];
        if (running.Count == 0) return [];
        // the Armory may not have seen the Files tab's files since they changed: its units are brought up to date first
        UnitsPage armory = MainView.Of(this).UnitsTab;
        await armory.BringModValuesUpToDate();
        return [.. armory.DivisionWarnings().Where(found => running.Contains(found.Mod))];
    }

    /// <summary>
    /// The warnings in a sunken list, as Mod Conflicts lists its files: a line for each mod, with how many warnings it
    /// has, that a click (or Enter or Space) unfolds to its warnings. Every mod starts folded.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: only the lines in view are made (<see cref="LinesInView"/>), and a mod's warnings join the list
    /// when it is unfolded. A mod can have thousands; making a line for each before the popup opened took minutes.
    /// </remarks>
    private static FrameworkElement WarningList(List<UnitsPage.ModWarnings> found)
    {
        var open = new HashSet<UnitsPage.ModWarnings>();
        var headers = new Dictionary<UnitsPage.ModWarnings, Border>();
        var list = new LinesInView(item => item is UnitsPage.ModWarnings mod ? headers[mod] : WarningLine((WarningItem)item)) { MaxHeight = 300 };
        void Show(UnitsPage.ModWarnings? clicked)
        {
            var items = new List<object>();
            foreach (UnitsPage.ModWarnings mod in found)
            {
                items.Add(mod);
                if (open.Contains(mod)) items.AddRange(mod.Warnings.Select(warning => new WarningItem(warning, mod.Warnings.Stops(warning))));
            }
            list.ItemsSource = items;
            // the mod's line keeps the keyboard, and stays in sight
            if (clicked is not null)
                list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                {
                    list.ScrollIntoView(items.IndexOf(clicked));
                    headers[clicked].Focus();
                });
        }
        foreach (UnitsPage.ModWarnings mod in found)
            headers[mod] = ModLine(mod, () =>
            {
                bool opens = open.Add(mod);
                if (!opens) open.Remove(mod);
                Show(mod);
                return opens;
            });
        Show(null);
        var box = new Bevel { Child = list, Margin = new Thickness(0, 6, 0, 0) };
        box.SetResourceReference(Bevel.TopLeftProperty, "lo");
        box.SetResourceReference(Bevel.BottomRightProperty, "hi");
        box.SetResourceReference(Bevel.BackgroundProperty, "well");
        return box;
    }

    /// <summary>A warning in <see cref="WarningList"/>: a class of its own, so two warnings of the same text are two lines.</summary>
    private sealed record WarningItem(string Text, bool Stops)
    {
        public bool Equals(WarningItem? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }

    /// <summary>
    /// A list that makes only the lines in view (and a few around them) as it scrolls, one line for each item by the
    /// function given, and lets them go once out of sight.
    /// </summary>
    private sealed class LinesInView : ItemsControl
    {
        private readonly Func<object, UIElement> lineFor;

        public LinesInView(Func<object, UIElement> lineFor)
        {
            this.lineFor = lineFor;
            Focusable = false;
            VirtualizingPanel.SetIsVirtualizing(this, true);
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Standard);
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            scroll.SetValue(FocusableProperty, false);
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll };
        }

        /// <summary>Scrolls the line at this place into view.</summary>
        public void ScrollIntoView(int place)
        {
            if (place < 0) return;
            if (ItemsHost() is VirtualizingStackPanel panel) panel.BringIndexIntoViewPublic(place);
        }

        private VirtualizingStackPanel? ItemsHost()
        {
            if (VisualTreeHelper.GetChildrenCount(this) == 0) return null;
            var stack = new Stack<DependencyObject>([this]);
            while (stack.Count > 0)
            {
                DependencyObject node = stack.Pop();
                if (node is VirtualizingStackPanel panel) return panel;
                for (int at = 0; at < VisualTreeHelper.GetChildrenCount(node); at++) stack.Push(VisualTreeHelper.GetChild(node, at));
            }
            return null;
        }

        protected override bool IsItemItsOwnContainerOverride(object item) => false;

        protected override DependencyObject GetContainerForItemOverride() => new ContentPresenter();

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item) =>
            ((ContentPresenter)element).Content = lineFor(item);

        // a mod's line is kept and shown again: it lets go of the holder it was in
        protected override void ClearContainerForItemOverride(DependencyObject element, object item) =>
            ((ContentPresenter)element).Content = null;
    }

    /// <summary>
    /// A mod's line in the warnings: ▸ or ▾, its name in the accent colour, and how many warnings it has. A click (or
    /// Enter or Space) calls <paramref name="fold"/>, which says whether the mod is now open.
    /// </summary>
    private static Border ModLine(UnitsPage.ModWarnings mod, Func<bool> fold)
    {
        var arrow = new TextBlock { Text = "▸", Width = 12, VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var count = new TextBlock { Text = Texts.Number(mod.Warnings.Count), FontSize = 11, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        DockPanel.SetDock(count, Dock.Right);
        var name = new TextBlock { Text = mod.Mod, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var row = new DockPanel();
        row.Children.Add(count);
        row.Children.Add(arrow);
        row.Children.Add(name);
        var line = new Border
        {
            Child = row, Padding = new Thickness(4, 3, 0, 3), BorderThickness = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand,
            Focusable = true, FocusVisualStyle = null,
        };
        line.SetResourceReference(Border.BackgroundProperty, "panel");
        line.SetResourceReference(Border.BorderBrushProperty, "line");
        System.Windows.Automation.AutomationProperties.SetName(line, mod.Mod);
        void Fold() => arrow.Text = fold() ? "▾" : "▸";
        line.MouseLeftButtonUp += (_, _) => Fold();
        line.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            Fold();
            e.Handled = true;
        };
        return line;
    }

    /// <summary>A warning in a mod's fold: the caution mark, or a red ✕ for one that stops mod generation, then the warning, wrapped.</summary>
    private static Border WarningLine(WarningItem warning)
    {
        var mark = new TextBlock { Text = warning.Stops ? "✕" : "⚠", Margin = new Thickness(0, 0, 5, 0) };
        mark.SetResourceReference(TextBlock.ForegroundProperty, warning.Stops ? "warn" : "caution");
        DockPanel.SetDock(mark, Dock.Left);
        var row = new DockPanel();
        row.Children.Add(mark);
        row.Children.Add(new TextBlock { Text = warning.Text, TextWrapping = TextWrapping.Wrap });
        var line = new Border { Child = row, Padding = new Thickness(18, 3, 6, 3), BorderThickness = new Thickness(0, 0, 0, 1) };
        line.SetResourceReference(Border.BorderBrushProperty, "line");
        return line;
    }

    /// <summary>
    /// Files EasyNDF exported before (they start with its "Edited with EasyNDF" comment) would get the rules a second
    /// time. For each one, as Windows asks when replacing files: skip it, export it anyway, or cancel the export; the
    /// answer can go for the rest of them too. Gives back the files to skip, or null when the export is cancelled.
    /// </summary>
    private async Task<HashSet<FileEntry>?> AskAboutEarlierExports()
    {
        List<FileEntry> exportedBefore = [.. FilesToExport().Where(entry => entry.ExportStamp is not null)];
        var skipped = new HashSet<FileEntry>();
        DialogChoice? forTheRest = null;
        for (int at = 0; at < exportedBefore.Count; at++)
        {
            FileEntry entry = exportedBefore[at];
            DialogChoice choice;
            if (forTheRest is DialogChoice same) choice = same;
            else
            {
                int others = exportedBefore.Count - at - 1;
                DialogAnswer answer = await Messages.Ask(
                    Texts.Get("Files.Exported.Ask", ("file", entry.Name), ("stamp", entry.ExportStamp!.Replace("\n", " · "))),
                    new DialogOptions
                    {
                        Icon = DialogIcon.Warning,
                        Ok = Texts.Get("Files.Exported.Skip"),
                        Alternative = Texts.Get("Files.Exported.ExportAnyway"),
                        Cancel = Texts.Get("Files.Exported.CancelExport"),
                        CheckText = others > 0 ? Texts.Count("Files.Exported.SameForOthers", others) : null,
                    });
                choice = answer.Choice;
                if (answer.IsChecked && choice != DialogChoice.Cancel) forTheRest = choice;
            }
            if (choice == DialogChoice.Cancel) return null;
            if (choice == DialogChoice.Ok) skipped.Add(entry);
        }
        return skipped;
    }

    /// <summary>The folder the most files were exported to; null when none was.</summary>
    private string? MostExportedFolder() =>
        Model.Entries.Where(e => e.Done && e.ExportFolder is not null).GroupBy(e => e.ExportFolder!)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

    /// <summary>"Open the folder after export": a folder in File Explorer.</summary>
    private static void OpenFolder(string folder)
    {
        if (!Directory.Exists(folder)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>A file's folder in File Explorer, the file selected: a .zip, for "Open the folder after export", or a mod's file.</summary>
    internal static void ShowInExplorer(string file)
    {
        try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>
    /// The watermark question comes first (the HTML app's runJobs): for each mod whose files are exported, whose
    /// watermark is on and asks on export (or every such mod, with "Update watermark first"), the Watermark window
    /// offers to update it. Cancel stops the export.
    /// </summary>
    private async Task<bool> WatermarksAreUpToDate()
    {
        List<FileEntry> exported = FilesToExport();
        // with nothing to run, the run itself says so
        if (exported.Count == 0) return true;
        IEnumerable<Mod> asking = exported.SelectMany(e => e.ModsOnFile).Select(m => AppData.Current.ModStore.Find(m.Mod)).OfType<Mod>().Distinct()
            .Where(m => m.Watermark is { On: true } mark && (mark.Ask || AppData.Current.Settings["updateWatermarkFirst"]?.GetValue<bool>() == true));
        foreach (Mod mod in asking.ToList())
            if (!await MainView.Of(this).Watermark.AskBeforeExport(mod)) return false;
        return true;
    }

    /// <summary>Asks for an export folder, starting in the one used last; null when cancelled.</summary>
    private Task<string?> ChooseExportFolder()
    {
        var dialog = new OpenFolderDialog { Title = Texts.Get("Files.ExportFolder.Title") };
        if (LastExportFolder() is string last) dialog.InitialDirectory = last;
        return Task.FromResult(dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FolderName : null);
    }

    /// <summary>
    /// The folder exported to last, where the folder window starts: the open mod's, or else the one most files on
    /// the list have; null when none is kept, or it is gone. A folder of another game than the list's files is passed
    /// over, so Steel Division 2 files are not offered a WARNO mod.
    /// </summary>
    private string? LastExportFolder()
    {
        GameTitle? game = GameOfList();
        List<(GameTitle Game, string Folder)> installs = GameInstalls();
        string? modFolder = AppData.Current.ExportFolderOf(AppData.Current.OpenMod);
        if (modFolder is not null && game is not null && (RecentExportFolders.GameOf(AppData.Current.Settings, modFolder, installs) ?? game) != game) modFolder = null;
        string? folder = RecentExportFolders.For(AppData.Current.Settings, game, installs).FirstOrDefault(Directory.Exists)
            ?? modFolder
            ?? Model.Entries.Where(entry => entry.ExportFolder is not null).GroupBy(entry => entry.ExportFolder!).OrderByDescending(group => group.Count()).Select(group => group.Key).FirstOrDefault();
        return folder is not null && Directory.Exists(folder) ? folder : null;
    }

    /// <summary>The game of the files on the list, which holds one game's at a time; null for an empty list, or files of several.</summary>
    private GameTitle? GameOfList() =>
        Model.Entries.Select(entry => entry.Game).Distinct().Take(2).ToList() is [GameTitle only] ? only : null;

    /// <summary>"Export folder...": sets where the selected files are exported to.</summary>
    private async void ExportFolderClicked(object sender, RoutedEventArgs e)
    {
        string? folder = await ChooseExportFolder();
        if (folder is not null) Model.SetExportFolder(Model.SelectedEntries, folder);
    }

    /// <summary>"Save anyway": saves what the rules made for a file that failed the check, so it can be looked at.</summary>
    private void SaveAnyway(FileRow row)
    {
        if (row.Entry.HeldOutput is not string text) return;
        var dialog = new SaveFileDialog { Title = Texts.Get("Files.SaveAnyway"), FileName = row.Entry.Name, Filter = Texts.Get("Files.NdfFiles") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try { File.WriteAllText(dialog.FileName, text); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _ = Messages.Tell(Texts.Get("Files.SaveAnyway.Failed", ("reason", error.Message)), DialogIcon.Error); }
    }

    /// <summary>"Save as zip...": packs the files the last Run export wrote into one .zip, keeping their folders.</summary>
    private async void SaveZipClicked(object sender, RoutedEventArgs e)
    {
        List<FileEntry> written = Model.Entries.Where(entry => entry.Done && entry.ExportedPath is not null).ToList();
        if (written.Count == 0) return;
        var dialog = new SaveFileDialog { Title = Texts.Get("Files.SaveZip.Title"), FileName = "EasyNDF export.zip", Filter = Texts.Get("Files.ZipFiles") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            await Task.Run(() => ExportZip.Write(dialog.FileName, written));
            Model.Say(Texts.Get("Files.SaveZip.Done", ("files", FileListModel.Files(written.Count)), ("zip", Path.GetFileName(dialog.FileName))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await Messages.Tell(Texts.Get("Files.SaveZip.Failed", ("reason", error.Message)), DialogIcon.Error);
        }
    }

    private void SelectAllClicked(object sender, RoutedEventArgs e) => Model.SelectAll();

    private async void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (await AskToRemoveSelected()) Model.RemoveSelected();
    }

    /// <summary>Asks before Remove takes the selected rows out of the list.</summary>
    internal Task<bool> AskToRemoveSelected()
    {
        int count = Model.SelectedCount;
        return Messages.Confirm(Texts.Count("Files.Remove.Ask", count, ("files", FileListModel.Files(count))), Texts.Get("Files.Remove"), DialogIcon.Question);
    }

    private async void RemoveAllClicked(object sender, RoutedEventArgs e)
    {
        if (!Model.HasFiles) return;
        int hidden = Model.HiddenCount;
        string message = hidden > 0
            ? Texts.Get("Files.RemoveAll.AskWithHidden", ("files", FileListModel.Files(Model.Entries.Count)), ("hidden", FileStatus.Count(hidden)))
            : Texts.Get("Files.RemoveAll.Ask", ("files", FileListModel.Files(Model.Entries.Count)));
        if (await Messages.Confirm(message, Texts.Get("Files.RemoveAll"), DialogIcon.Question)) Model.RemoveAll();
    }

    /// <summary>
    /// A click on one of a row's buttons, which say what they do in their Tag (see <see cref="FileRowView"/>), as the HTML
    /// app's <c>data-a</c> does.
    /// </summary>
    private async void RowButtonClicked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement { DataContext: FileRow row, Tag: string action } || Model.IsBusy) return;
        e.Handled = true;
        switch (action)
        {
            case FileRowView.DetailsAction:
                // the row chosen, Details opened on it when it was folded away, and on the rules its status is about
                Model.Click(row, control: false, shift: false);
                if (Panes.IsFolded) Panes.Fold(false);
                ShowDetails();
                if (DetailsArea.Content is DetailsPanel details) details.ShowWhatStatusSays();
                break;
            case FileRowView.SaveAnywayAction:
                SaveAnyway(row);
                break;
            case FileRowView.FixRemovedAction:
                await FixRemovedNames();
                break;
            case FileRowView.ChooseFolderAction:
                if (await ChooseExportFolder() is string folder) Model.SetExportFolder([row.Entry], folder);
                break;
            case string armory when armory.StartsWith(FileRowView.ArmoryAction, StringComparison.Ordinal)
                                    && Enum.TryParse(armory[FileRowView.ArmoryAction.Length..], out ArmoryPart part):
                ShowArmoryRules(part);
                break;
        }
    }

    /// <summary>An Armory column letter: the Rules tab, with that part of the Armory's preset open.</summary>
    private void ShowArmoryRules(ArmoryPart part)
    {
        MainView view = MainView.Of(this);
        if (view.RefusedForOpenRule()) return;
        view.ShowTab(view.RulesTabItem);
        // a search there may have found nothing in it
        view.RulesTab.EndSearch();
        view.RulesTab.Model.OpenArmoryPart(part);
    }

    /// <summary>A click on a row, not on one of its controls (they take their own clicks): selects it.</summary>
    /// <summary>Opens a row's file in the Editor tab (set by the main view).</summary>
    public Action<FileEntry> OpenInEditor { get; set; } = _ => { };

    /// <summary>A double-click on a row opens its file in the Editor tab; one on its checkbox, dropdown or buttons does not.</summary>
    private void RowDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        FileRowView? view = null;
        // a click on text may come from a piece of it, which has no parent on screen: its parent is the text it is in
        for (DependencyObject? at = e.OriginalSource as DependencyObject; at is not null && view is null;
             at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is ButtonBase or ComboBox or TextBox) return;
            view = at as FileRowView;
        }
        // Opened once the button is released (see RowMouseUp): the release selects the row, and a tab whose page takes
        // the focus is shown again, which would take the user straight back from the Editor tab.
        if (view?.DataContext is FileRow { Entry.Source: not null } row) rowToOpen = row.Entry;
    }

    /// <summary>The file a double-click opens in the editor once its button is released; null for none.</summary>
    private FileEntry? rowToOpen;

    private void RowMouseUp(object sender, MouseButtonEventArgs e)
    {
        FileRowView? view = null;
        for (DependencyObject? at = e.OriginalSource as DependencyObject; at is not null && view is null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            view = at as FileRowView;
        FileEntry? toOpen = rowToOpen;
        rowToOpen = null;
        if (view?.DataContext is not FileRow row) return;
        ModifierKeys keys = Keyboard.Modifiers;
        Model.Click(row, control: keys.HasFlag(ModifierKeys.Control), shift: keys.HasFlag(ModifierKeys.Shift));
        // the arrow keys go on from the row clicked (see FilesPage.Keys.cs)
        keyRow = row;
        keysInUse = false;
        Rows.Focus();
        ShowKeyRow();
        // after everything the click does, so the Editor tab stays shown
        if (toOpen is not null) Dispatcher.BeginInvoke(() => OpenInEditor(toOpen), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    // ---- Group by folder ----

    /// <summary>A click on a folder's line opens or closes it; the second click of a double-click does nothing, so it does not close again.</summary>
    private void FolderClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FolderRow folder }) return;
        bool twice = lastFolderClick is { } last && last.Folder == folder.Path && DateTime.UtcNow - last.At < TimeSpan.FromMilliseconds(500);
        lastFolderClick = twice ? null : (folder.Path, DateTime.UtcNow);
        if (!twice) ToggleFolder(folder);
    }

    /// <summary>The folder clicked last and when, to tell a double-click from two clicks.</summary>
    private (string Folder, DateTime At)? lastFolderClick;

    private void FolderToggleClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FolderRow folder }) ToggleFolder(folder);
    }

    /// <summary>Opens a folder or closes it; with Alt held, every folder.</summary>
    private void ToggleFolder(FolderRow folder)
    {
        if (!RulesPage.IsForEveryFolder) Model.ToggleFolder(folder);
        else if (folder.IsOpen) Model.CloseAllFolders();
        else Model.OpenAllFolders();
    }

    private void FolderOnClicked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: FolderRow folder } box) Model.SetFolderOn(folder, box.IsChecked == true);
    }

    private void ExpandAllClicked(object sender, RoutedEventArgs e) => Model.OpenAllFolders();

    private void CollapseAllClicked(object sender, RoutedEventArgs e) => Model.CloseAllFolders();

    /// <summary>
    /// Shows what the model does not bind: the empty row, the sort arrow, which button is the next step, and the columns'
    /// widths.
    /// </summary>
    private async void ReopenClicked(object sender, RoutedEventArgs e) => await ReopenSession(asked: true);

    private void ShowListState()
    {
        ShownCount.Visibility = Model.ShownCount == "" ? Visibility.Collapsed : Visibility.Visible;

        // why a button is off, shown as its tooltip while it is
        string busy = Texts.Get("Files.Off.Busy");
        string noSelection = Model.IsBusy ? busy : Texts.Get("Files.Off.NoSelection");
        OffReason.SetText(ExportFolderButton, noSelection);
        OffReason.SetText(RemoveButton, noSelection);
        OffReason.SetText(RemoveAllButton, Model.IsBusy ? busy : Texts.Get("Files.Off.NoFiles"));
        OffReason.SetText(SaveZipButton, Model.IsBusy ? busy : Texts.Get("Files.Off.NothingExported"));

        ShowHeadings();

        // The bold look marks the next step: Add files... while the list is empty, then Run export.
        var plain = (Style)FindResource(typeof(Button));
        var go = (Style)FindResource("GoButton");
        SetLook(AddFilesButton, Model.AddFilesIsNextStep ? go : plain);
        SetLook(RunButton, Model.RunIsNextStep ? go : plain);

        // What is in the columns may have changed, and with it their widths.
        FitColumns();
        ShowDetails();
    }

    /// <summary>
    /// Gives a bar button its plain or bold look. Bold words are wider, and the bar (a SnappedRow) keeps each button at
    /// the width it measured, so it is told to measure again: otherwise "Run Export" turned bold is cut to "Run Expo".
    /// </summary>
    private static void SetLook(Button button, Style look)
    {
        if (ReferenceEquals(button.Style, look)) return;
        button.Style = look;
        (VisualTreeHelper.GetParent(button) as UIElement)?.InvalidateMeasure();
    }

    /// <summary>The row and run Details last showed, and whether the run had written its file by then, so it is drawn again only when one of them changes.</summary>
    private (FileEntry? Row, RunRecord? Run, bool Wrote)? detailsShown;

    /// <summary>The Details pane's heading before a row is chosen, and while it is folded.</summary>
    private void ShowPaneTitles()
    {
        Panes.FoldedTitle = Texts.Get("Files.Details");
        Panes.SecondTitle = Texts.Get("Files.Details");
    }

    /// <summary>Shows the chosen row's last run in Details, when the row or its run has changed since it was last shown.</summary>
    private void ShowDetails()
    {
        FileEntry? row = Model.DetailsRow;
        if (detailsShown is null && row is null) return; // nothing chosen yet: Details keeps its first words
        // an export writes its files once the rules of all have run, when Details may already show the run
        (FileEntry? Row, RunRecord? Run, bool Wrote) now = (row, row?.LastRun, row?.LastRun?.Wrote == true);
        if (detailsShown == now) return;
        detailsShown = now;
        if (DetailsArea.Content is not DetailsPanel panel) DetailsArea.Content = panel = new DetailsPanel();
        panel.Show(row);
    }

    /// <summary>Fits the columns to what is in them, measuring text in the list's fonts.</summary>
    private void FitColumns()
    {
        double inside = ListBox.ActualWidth - 2;
        if (inside <= 0) return;
        // "Save anyway": its text, 10 pixels of padding and an edge each side, then a space before the ×.
        double gap = TextWidthExact(" ");
        double saveAnyway = TextWidthExact(Texts.Get("Files.SaveAnyway")) + 22 + gap;
        Model.FitColumns(inside, TextWidth, saveAnyway, gap);

        // Columns sized by hand can be wider than the list: then it scrolls sideways, as the HTML app's table does.
        double scrollBar = ListScroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 14 : 0;
        bool tooWide = Model.Columns.ListMinWidth > inside - scrollBar;
        ListScroller.HorizontalScrollBarVisibility = tooWide ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Model.Columns.RowWidth = tooWide ? Model.Columns.ListMinWidth : double.NaN;
        ListHeader.Width = Model.Columns.RowWidth;
    }

    /// <summary>How wide a text is in one of the list's fonts, in whole pixels rounded up, as the HTML app measures it.</summary>
    private int TextWidth(string text, ColumnFit.ListFont font) => (int)Math.Ceiling(TextWidthExact(text, font));

    /// <summary>How wide a text is in one of the list's fonts (the interface font unless named), to a fraction of a pixel.</summary>
    private double TextWidthExact(string text, ColumnFit.ListFont font = ColumnFit.ListFont.Interface)
    {
        var family = (FontFamily)FindResource(font == ColumnFit.ListFont.Code ? "mono" : "ui-font");
        double size = font switch { ColumnFit.ListFont.Code => 12, ColumnFit.ListFont.Small => 11, _ => 12.5 };
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Brushes.Black,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return formatted.WidthIncludingTrailingWhitespace;
    }

    /// <summary>The mods changed on the Mods tab: the list follows, and reads the files that now have rules.</summary>
    private async void FollowMods(ModsChange change)
    {
        IReadOnlyList<FileEntry> toRead = Model.FollowMods();
        await ReadAll(toRead);
    }

    /// <summary>
    /// "Show only" or the search changed, maybe from the Editor tab's file filter, which shares them: the dropdown and the
    /// search box show them.
    /// </summary>
    private void ShowFilter()
    {
        ShowOnlyChoice.SelectedIndex = (int)Model.ShowOnly;
        if (SearchBox.Text != Model.SearchText) SearchBox.Text = Model.SearchText;
    }

    /// <summary>Saves the list's columns, sort, grouping and "Show only" choice, for next time.</summary>
    private void SaveView()
    {
        Model.SaveView(AppData.Current.Settings, AppData.Current.State);
        AppData.Current.SaveSettings();
        AppData.Current.SaveState();
    }

    /// <summary>Keeps a list's height for next time (the HTML app's <c>easyndf.sizes</c>), or forgets it when it is null.</summary>
    internal static void RememberSize(string list, double? height)
    {
        if (AppData.Current.State["sizes"] is not System.Text.Json.Nodes.JsonObject sizes) AppData.Current.State["sizes"] = sizes = [];
        if (height is double chosen) sizes[list] = chosen;
        else sizes.Remove(list);
        AppData.Current.SaveState();
    }

    /// <summary>Whether the page follows the Settings tab's changes yet (it is loaded again each time it is shown).</summary>
    private bool followsSettings;
}
