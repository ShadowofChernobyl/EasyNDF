using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Files;
using EasyNdf.App.Rules;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.App.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// The rule window (the HTML app's <c>#ruleDlg</c>): opens on the rule selected on the Rules tab, shows what
/// <see cref="RuleEditor"/> builds for it, and stays on it while the tab's data changes; when the rule is gone (deleted,
/// or undone) the window closes.
/// </summary>
public partial class RuleWindow : UserControl
{
    /// <summary>
    /// The page border drawn around the view when it is drawn without a window, on each side. A web page's sizes in parts of the window
    /// (92vh, 50vw) count it, as a browser's window would include it.
    /// </summary>
    internal static double PageBorder { get; set; }

    /// <summary>
    /// How far from the side of the app the rule window and the row window sit while both are open: as far from the
    /// middle as 31rem, or 10 pixels from the edge (the HTML app's <c>max(10px, calc(50vw - 31rem))</c>).
    /// </summary>
    public static double BesideGap(double viewWidth, double ruleWidth)
    {
        // the two windows side by side, 32 pixels apart, in the middle; they only overlap when the app is too narrow for both
        double both = (double.IsNaN(ruleWidth) ? 480 : ruleWidth) + 32 + RowWidth;
        return Math.Max(10, (viewWidth + 2 * PageBorder - both) / 2) - PageBorder;
    }

    /// <summary>The condition or action window's width beside this one.</summary>
    public const double RowWidth = 480;

    /// <summary>This window's width, for the row window placed beside it.</summary>
    public double ShownWidth => Box.Width;

    /// <summary>The condition or action window, which closes first, and beside which this window moves left.</summary>
    public RowWindow? Rows { get; set; }

    /// <summary>The files on the Files tab (set by the main view): they fill the Property scan list.</summary>
    public Func<IReadOnlyList<FileEntry>> ListedFiles { get; set; } = () => [];

    /// <summary>The Files tab's list, whose search and Show only are the file filter of the dropdowns of files here.</summary>
    public Func<FileListModel?> FilesModel { get; set; } = () => null;

    /// <summary>The funnel beside the Property scan's dropdown.</summary>
    private Controls.FileFilterFunnel? scanFunnel;

    /// <summary>
    /// Whether the file filter lets a scanned or listed file (by its scan key) into a dropdown. With a filter on, the
    /// dropdown lists what the Files tab would: its files that pass. A file scanned before but not on the Files tab is
    /// left out then, as the Files tab does not show it either; with no filter on, every scanned file is offered.
    /// </summary>
    private Func<string, bool> FileFilterPass()
    {
        FileListModel? list = FilesModel();
        if (list is null || (list.ShowOnly == EasyNdf.Data.FileList.ShowOnly.All && list.Search == "")) return _ => true;
        var byKey = new Dictionary<string, FileEntry>();
        foreach (FileEntry entry in ListedFiles()) if (entry.Source is not null) byKey.TryAdd(FileListModel.ScanKey(entry), entry);
        return key => byKey.TryGetValue(key, out FileEntry? entry) && Controls.FileFilterFunnel.LetsThrough(list, entry);
    }

    /// <summary>Reads a file on the Files tab, which scans it (set by the main view).</summary>
    public Func<FileEntry, Task> ReadFile { get; set; } = _ => Task.CompletedTask;

    /// <summary>
    /// A copy of one of the Armory's rules that stay empty until the export makes what they write, with what it would write
    /// now, or why it cannot (set by the main view; <see cref="FileRunner.MadeNow"/>).
    /// </summary>
    public Func<Mod, JsonObject, Task<(JsonObject? Made, string? Cannot)>> MakeNow { get; set; } = (_, _) => Task.FromResult<(JsonObject?, string?)>((null, null));

    /// <summary>The rule being made so to be shown, once each time the window opens; null for none.</summary>
    private JsonObject? beingMade;

    /// <summary>What the foot says of it, in place of the scan's note: the file being read, or why it cannot be made.</summary>
    private string? madeNote;

    /// <summary>Whether a file was picked in the Property scan since the window opened: an Armory rule's own file fills it until then.</summary>
    private bool scanPicked;

    private RulesModel? model;
    private UndoHistory? history;
    private RuleEditor? editor;

    /// <summary>The parts built for the open rule, for the tutorial to point at; null before a rule is open.</summary>
    internal RuleEditor? Parts => editor;

    /// <summary>?: the Help page on rules, with how the open rule's kind works above it (kept off the popup's boxes).</summary>
    private void HelpClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && MainView.Find(button) is MainView view) view.HelpPopup.Open(button, "rules", editor?.HowTo());
    }
    private JsonObject? shownRule;

    /// <summary>Builds the window, closed.</summary>
    public RuleWindow()
    {
        InitializeComponent();
        IgnoreClicksAfterMove();
        SizeChanged += (_, _) => FitHeight();
        // a long file name is cut with "…" in the box and its list, which stays inside the window; the tooltip names it whole
        NarrowChoices.OfOptions(ScanChoice, tipShowsChoice: true, ownTip: Texts.Get("Rules.RuleWindow.ScanChoice.Tip"));
        ScanChoice.SelectionChanged += ScanChosen;
        // the file filter's funnel after the dropdown, as on the Editor tab: the same filter
        scanFunnel = new Controls.FileFilterFunnel(() => FilesModel()) { Margin = new Thickness(-1, 0, 0, 0) };
        scanFunnel.Changed += () => { ShowScan(); editor?.RefillFiles?.Invoke(); };
        if (ScanChoice.Parent is Panel foot)
        {
            // the dropdown and its funnel are one item of the row: together they take the room the dropdown had, and
            // give way before "..." is pushed to a second line (Done and Cancel stay at the bottom right)
            int at = foot.Children.IndexOf(ScanChoice);
            foot.Children.RemoveAt(at);
            var joined = new DockPanel { MaxWidth = ScanChoice.MaxWidth };
            ScanChoice.ClearValue(MaxWidthProperty);
            ScanChoice.ClearValue(Controls.FlexRow.GrowProperty);
            Controls.FlexRow.SetGrow(joined, 1);
            // small enough for "..." to stay on the line in German and Russian; a long name is cut short, with a tooltip
            Controls.FlexRow.SetBasis(joined, 110);
            DockPanel.SetDock(scanFunnel, Dock.Right);
            joined.Children.Add(scanFunnel);
            joined.Children.Add(ScanChoice);
            foot.Children.Insert(at, joined);
        }
        AppData.Current.ScansChanged += ScansChanged;
        Scroller.ScrollChanged += (_, _) => Editor.MinHeight = FitsContent(shownRule) ? 0 : Math.Max(0, Scroller.ViewportHeight - 20);
        ShowScan();
    }

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>Raised when the window closes, so the Rules tab's rule list takes the keys again.</summary>
    public event Action? Closed;

    /// <summary>Opens the window on the Rules tab's selected rule (the HTML app's <c>ruleOpen</c>).</summary>
    /// <param name="rules">The Rules tab's data.</param>
    /// <param name="undo">The tab's history, which files nothing while the window is open.</param>
    /// <param name="several">Whether it opens on all the selected rules as one (see <see cref="Mixed"/>).</param>
    public void Open(RulesModel rules, UndoHistory undo, bool several = false)
    {
        if (several) { if (!rules.StartEditingSeveral()) return; }
        else if (rules.OpenRule is null) return;
        if (!ReferenceEquals(model, rules))
        {
            if (model is not null) model.PropertyChanged -= ModelChanged;
            model = rules;
            model.PropertyChanged += ModelChanged;
        }
        history = undo;
        Rows?.Close();
        model.ActiveRowList = null;
        beingMade = null;
        scanPicked = false;
        Build();
        // the changes are kept until Done, and nothing is filed for Undo meanwhile: Cancel is the window's undo
        if (!several) model.StartEditingRule();
        history.IsPaused = true;
        // it opens in the middle (see ShowBeside)
        Box.HorizontalAlignment = HorizontalAlignment.Center;
        Box.Margin = new Thickness();
        Visibility = Visibility.Visible;
        Scroller.ScrollToTop();
        // the name takes the keys, with the caret ready to type a name when it has none
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (FindName() is TextBox name) { name.Focus(); if (name.Text == "") name.SelectAll(); }
        });
    }

    /// <summary>Done: closes the window and saves its changes, as one step to undo.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        Rows?.Close();
        CloseTextPopup(keep: false);
        Visibility = Visibility.Collapsed;
        shownRule = null;
        if (history is not null) history.IsPaused = false;
        model?.FinishEditingRule();
        // a change made elsewhere while the window was open is filed now: the next Undo took it back with no way to bring it again
        history?.MarkSoon();
        Closed?.Invoke();
    }

    /// <summary>×, Escape or a click outside: closes the window and throws its changes away, asking first when there are any.</summary>
    public async Task Cancel()
    {
        if (!IsOpen || model is null) return;
        // a rule only shown has no changes to throw away
        if (model.IsOpenRuleLocked) { Close(); return; }
        if (model.HasUnsavedRuleChanges && !await MainView.Of(this).Messages.Confirm(Texts.Get("Rules.DiscardChanges"), Texts.Get("Rules.Discard"), DialogIcon.Warning))
            return;
        bool tookAwayNewRule = model.CancelEditingRule();
        Close();
        // a rule just added and taken away again leaves nothing for Undo: the step that added it goes too
        if (tookAwayNewRule) history?.TakeBackLastStep();
    }

    /// <summary>The rule's name box, the first text box of the window.</summary>
    private TextBox? FindName() =>
        Editor.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBox>().FirstOrDefault();

    /// <summary>Builds the window again for the open rule (the HTML app's <c>renderEditor</c>).</summary>
    private void Build()
    {
        if (model?.OpenRule is not JsonObject rule) { Close(); return; }
        shownRule = rule;
        ForgetScans();
        string kind = RuleEditor.KindOf(rule);
        Title.Text = model.IsConfiguringSeveral ? Text.TitleCase.Of(RulesModel.CountRules(model.SeveralCount)) : RuleEditor.TitleOf(kind);
        // the Add Descriptor window is wider, for the descriptor's text: 64rem, or 96% of the app
        Box.Width = kind == "Add" ? AddWidth() : UsualWidth(kind);
        // the height too: a rule that fits its content does not keep the room the rule shown before it filled
        if (FitsContent(rule)) Editor.MinHeight = 0;
        FitHeight();
        // a Lookup rule's 20 more pixels go evenly to both sides of its framed sections, so they sit in the middle
        Editor.Margin = kind == "Lookup" ? new Thickness(22, 10, 22, 10) : new Thickness(12, 10, 12, 10);
        bool locked = model.IsOpenRuleLocked;
        if (locked && !model.IsOpenRuleMade && FileRunner.IsMadeAtExport(rule)) ShowWhatExportWrites(rule);
        ShowScan();
        CloseTextPopup(keep: false);
        editor = new RuleEditor(model, ScanListsFor(rule), Changed, () => Dispatcher.BeginInvoke(Build))
            { PopOut = OpenTextPopup, ListsFitRows = FitsContent(rule), ReadOnly = locked };
        Editor.Children.Clear();
        if (locked) Editor.Children.Add(LockedBanner(rule));
        foreach (UIElement part in editor.Build(rule))
        {
            // a rule the Armory made is only shown here: it is changed there. Its big texts can still be selected and
            // copied, and opened in their own popup to read
            if (locked) ShowReadOnly(part);
            Editor.Children.Add(part);
        }
        foreach (RowListView list in editor.Lists)
        {
            list.MenuAsked += ShowRowMenu;
            list.RowOpenAsked += (rows, at) => OpenRow(rows, at);
            list.NewRowOpenAsked += (rows, at) => OpenRow(rows, at, isNew: true);
            list.SeveralOpenAsked += OpenRows;
        }
    }

    /// <summary>
    /// An empty rule the export fills in: what it would write now is made in the background, then the window shows the
    /// rule with it. The foot says so meanwhile, and why when it cannot be made, as the export would.
    /// </summary>
    private async void ShowWhatExportWrites(JsonObject rule)
    {
        if (model is null || ReferenceEquals(beingMade, rule)) return;
        beingMade = rule;
        madeNote = Texts.Get("Editor.Viewer.ReadingFile", ("file", JsonValues.AsText(rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey])));
        JsonObject? made = null;
        string? cannot;
        try
        {
            (made, cannot) = await MakeNow(model.OpenMod, rule);
        }
        catch (Exception error)
        {
            cannot = Texts.Get("Editor.Export.Failed", ("problem", error.Message));
        }
        // closed, or on another rule, by now
        if (!IsOpen || !ReferenceEquals(beingMade, rule) || !ReferenceEquals(model.OpenRule, rule)) return;
        madeNote = cannot;
        if (cannot is null && made is not null) model.ShowMade(rule, made);
        else ShowScan();
    }

    /// <summary>
    /// The band at the top of a rule the Armory made: what it is, with Show in Armory, and Make Editable for keeping
    /// it by hand from now on.
    /// </summary>
    private Bevel LockedBanner(JsonObject rule)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        var bold = new System.Windows.Documents.Run("\U0001F512 " + Texts.Get("Rules.Locked.Title") + " ") { FontWeight = FontWeights.Bold };
        text.Inlines.Add(bold);
        // the file it writes, in the code font as in the rule list's heading; the text around it is a translator's to order
        if (RuleRow.FileLabelOf(rule) is { Length: > 0 } file)
        {
            string[] around = Texts.Get("Rules.Locked.Writes", ("file", "\n")).Split('\n');
            var name = new System.Windows.Documents.Run(file) { FontWeight = FontWeights.Bold };
            name.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "mono");
            name.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "ink");
            text.Inlines.Add(new System.Windows.Documents.Run(around[0]));
            text.Inlines.Add(name);
            text.Inlines.Add(new System.Windows.Documents.Run((around.Length > 1 ? around[1] : "") + " "));
        }
        text.Inlines.Add(new System.Windows.Documents.Run(Texts.Get("Rules.Locked.Text")));
        text.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        bold.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "ink");

        var show = new Button { Content = Texts.Get("Rules.Locked.ShowInArmory"), ToolTip = Texts.Get("Rules.Locked.ShowInArmory.Tip") };
        show.Click += (_, _) => ShowInArmory(rule);
        var editable = new Button { Content = Texts.Get("Rules.Locked.MakeEditable"), ToolTip = Texts.Get("Rules.Locked.MakeEditable.Tip") };
        editable.Click += (_, _) => _ = MakeEditable(rule);
        var band = new Bevel
        {
            Padding = new Thickness(8, 6, 8, 6),
            Child = new StackPanel { Children = { text, new WrapRow { Children = { show, editable } } } },
        };
        band.SetResourceReference(Bevel.TopLeftProperty, "line");
        band.SetResourceReference(Bevel.BottomRightProperty, "line");
        band.SetResourceReference(Bevel.BackgroundProperty, "well");
        return band;
    }

    /// <summary>Show in Armory: the window closes, and the Armory shows the division or unit the rule is for.</summary>
    private void ShowInArmory(JsonObject rule)
    {
        Close();
        MainView view = MainView.Of(this);
        view.ShowTab(view.UnitsTabItem);
        view.UnitsTab.ShowWhatRuleChanges(rule);
    }

    /// <summary>
    /// Make Editable, once the user says so: the rule (and the others of the same change) is kept by hand from now on,
    /// and the Armory lets go of the change. The window opens again on the rule, now editable.
    /// </summary>
    private async Task MakeEditable(JsonObject rule)
    {
        MainView view = MainView.Of(this);
        if (!await view.Messages.Confirm(Texts.Get("Rules.Locked.MakeEditable.Ask"), Texts.Get("Rules.Locked.MakeEditable"), DialogIcon.Warning)) return;
        if (model is null || !view.UnitsTab.CanMakeEditableIn(model.OpenMod))
        {
            await view.Messages.Tell(view.UnitsTab.ArmoryRulesBlockedReason ?? Texts.Get("Rules.Locked.ArmoryNotRead"), DialogIcon.Error);
            return;
        }
        JsonNode? armory = rule[DivisionChangeRules.ArmoryKey]?.DeepClone();
        Close();
        await view.UnitsTab.MakeEditable(rule, model.OpenMod);
        if (model is null || history is null || IsOpen) return;
        // the rule is now among those kept by hand, at the end of the preset
        int index = model.Rules.ToList().FindIndex(each =>
            (string?)each?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == (string?)armory?[DivisionChangeRules.DivisionKey]
            && (string?)each?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == (string?)armory?[DivisionChangeRules.ChangeKey]
            && (string?)each?["Name"] == (string?)rule["Name"]);
        if (index < 0) return;
        model.SelectOnly(index);
        Open(model, history);
    }

    /// <summary>Opens the condition or action window on a row (the HTML app's <c>rowOpen</c>).</summary>
    /// <param name="isNew">Whether the row was added just before, so Cancel takes it away again.</param>
    internal void OpenRow(string list, int index, bool isNew = false)
    {
        if (model is null || Rows is null) return;
        Rows.Open(model, list, index, NamesFor, model.OpenRule is { } rule ? ScanListsFor(rule) : null, isNew);
    }

    /// <summary>Opens the condition or action window on a list's selected rows as one.</summary>
    internal void OpenRows(string list)
    {
        if (model is null || Rows is null) return;
        Rows.OpenSeveral(model, list, model.SelectedRowsOf(list), NamesFor, model.OpenRule is { } rule ? ScanListsFor(rule) : null);
    }

    /// <summary>
    /// Moves the window to the left when the row window opens beside it (the HTML app's <c>#ruleDlg.side</c>), and back to
    /// the middle when that closes. What moves under the mouse then takes no click for a moment (<see cref="movedAt"/>),
    /// as a second click meant for Done would land on the Property scan list.
    /// </summary>
    public void ShowBeside(bool beside)
    {
        if (!beside && IsOpen) movedAt = Environment.TickCount64;
        Box.HorizontalAlignment = beside ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Box.Margin = beside ? new Thickness(BesideGap(ActualWidth, Box.Width), 0, 0, 0) : new Thickness();
        // the row window sits as far right of the middle, so it moves with this window's width
        if (beside) Rows?.PlaceBeside(Box.Width);
    }

    /// <summary>When the window moved back to the middle (Environment.TickCount64): a click in the next 0.4 s is ignored, as on the Armory's popups (<see cref="FloatingPanel"/>).</summary>
    private long movedAt;

    /// <summary>Whether the click under way is one of those ignored: its release is too.</summary>
    private bool isIgnored;

    private void IgnoreClicksAfterMove()
    {
        PreviewMouseDown += (_, e) => e.Handled = isIgnored = Environment.TickCount64 - movedAt < 400;
        PreviewMouseUp += (_, e) =>
        {
            e.Handled = isIgnored;
            isIgnored = false;
        };
    }

    /// <summary>A change in the window: it shows in the window's lists, and is saved on Done.</summary>
    private void Changed() => model?.SaveRules();

    /// <summary>
    /// The Rules tab's data changed: the window follows. Another rule (Undo brought back a copy of this one) builds it
    /// again; the same rule only draws its lists again, so the box being typed in keeps the keys.
    /// </summary>
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsOpen || model is null) return;
        if (model.OpenRule is not JsonObject rule) { Close(); return; }
        if (!ReferenceEquals(rule, shownRule)) { Build(); return; }
        foreach (RowListView list in editor?.Lists ?? []) list.Refresh();
    }

    // ---- the property scan (the HTML app's renderScan): which scanned file fills the dropdowns ----

    /// <summary>
    /// The scans and the file they give the open preset, worked out once each time the window is built rather than for
    /// each list that wants them: with a game's 4,000 files that took a noticeable moment each time.
    /// </summary>
    private (PropertyScans Scans, string CurrentFile)? scansNow;

    /// <summary>The scans, with the Files tab's files that are not scanned yet.</summary>
    private PropertyScans Scans() => ScansNow().Scans;

    /// <summary>The scans and the open preset's scanned file, made again after <see cref="ForgetScans"/>.</summary>
    private (PropertyScans Scans, string CurrentFile) ScansNow()
    {
        if (scansNow is { } made) return made;
        var scans = new PropertyScans(AppData.Current.Scans.Scans, [.. ListedFiles().Where(f => f.Source is not null).Select(FileListModel.ScanKey)]);
        scansNow = (scans, WorkOutScanFile(scans));
        return scansNow.Value;
    }

    /// <summary>The scans or the files changed, or the window is built again: they are worked out again when next wanted.</summary>
    private void ForgetScans() => scansNow = null;

    /// <summary>
    /// The file on the Files tab a rule from the Armory is for; null for any other rule, for a change's Text and File rules,
    /// which run on none, and when it is not there. Of two of one name, the one the Armory writes to.
    /// </summary>
    private FileEntry? OwnFileOf(JsonObject? rule) =>
        model is null || FileAndTextRules.IsTextOrFileRule(rule) || (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] is not string file ? null
            : ListedFiles().Where(entry => entry.Source is not null && entry.Game == model.OpenMod.Game && EasyNdf.Data.Units.UnitReader.SameFile(file, entry.Name))
                .OrderByDescending(DivisionChangeRules.WritesTo).ThenByDescending(entry => entry.On).FirstOrDefault();

    /// <summary>The scanned file whose names fill the open preset's dropdowns, or "".</summary>
    private string CurrentScanFile(PropertyScans scans) => ReferenceEquals(scans, scansNow?.Scans) ? scansNow.Value.CurrentFile : WorkOutScanFile(scans);

    private string WorkOutScanFile(PropertyScans scans)
    {
        if (model?.OpenPreset is not ModPreset preset) return "";
        // a rule from the Armory names its own file, whichever the rest of its preset's are for
        if (!scanPicked && OwnFileOf(model.OpenRule) is FileEntry own)
        {
            if (scans.IsScanned(FileListModel.ScanKey(own))) return FileListModel.ScanKey(own);
            ReadForLookup(FileListModel.ScanKey(own));
        }
        Mod mod = model.OpenMod;
        IEnumerable<string> withPreset = ListedFiles().Where(f => f.Source is not null && FileRunner.AppliesTo(preset, f)).Select(FileListModel.ScanKey);
        return scans.ForPreset(preset, mod.Presets, AppData.Current.ScanPickOf(mod, preset), withPreset);
    }

    /// <summary>What fills a rule's dropdowns of scanned names and a Lookup rule's other file.</summary>
    private ScanLists ScanListsFor(JsonObject rule)
    {
        PropertyScans scans = Scans();
        ScanInfo current = scans.Of(CurrentScanFile(scans));
        string sourceFile = JsonValues.AsText(rule["Params"]?["SourceFile"]);
        string sourceKey = scans.Find(sourceFile);
        // only a Lookup rule lists the files, for its other file: a game's 4,000 of them take a moment to name
        if (RuleEditor.KindOf(rule) != "Lookup") return new ScanLists(current.Names, current.Titles, current.Types, [], sourceKey != "", scans.Of(sourceFile).Names);
        // the other file is chosen among the files on the Files tab, where it must be: not among every file ever scanned
        scans = scans.OnFilesTab(sourceFile);
        sourceKey = scans.Find(sourceFile);
        Func<string, bool> pass = FileFilterPass();
        List<ChoiceOption> files = [.. scans.Keys.Where(key => key == sourceKey || pass(key)).Select(key => new ChoiceOption(
            key == sourceKey ? sourceFile : scans.ShortName(key), PropertyScans.BaseName(key),
            scans.Folder(key) is { Length: > 0 } folder ? PropertyScans.FolderTag(folder) : ""))];
        // the files on the Files tab not read yet are offered too, as the Property scan offers them; the one chosen is read
        foreach (string key in scans.Unread.Where(pass))
        {
            // named as a scanned file is: its name, with the folders that set it apart from another file of that name
            string folder = scans.Folder(key);
            string reference = folder != "" ? folder + "/" + PropertyScans.BaseName(key) : PropertyScans.BaseName(key);
            string dim = (folder != "" ? PropertyScans.FolderTag(folder) + " " : "") + Texts.Get("Files.Status.NotReadYet");
            files.Add(new ChoiceOption(reference, PropertyScans.BaseName(key), dim));
        }
        if (sourceKey == "" && sourceFile != "") ReadForLookup(sourceFile);
        return new ScanLists(current.Names, current.Titles, current.Types, files, sourceKey != "", scans.Of(sourceFile).Names,
            NewFunnel: () => new Controls.FileFilterFunnel(() => FilesModel()), SourceFilesNow: () => ScanListsFor(rule).SourceFiles, FilterChanged: ShowScan,
            SourceTypes: scans.Of(sourceFile).Types);
    }

    /// <summary>The files being read for a Lookup rule's other file, so each is read once.</summary>
    private readonly HashSet<FileEntry> readingForLookup = [];

    /// <summary>
    /// A Lookup rule names a file on the Files tab that is not read yet: it is read in the background, and once scanned
    /// the window builds itself again with its names (see <see cref="ScansChanged"/>).
    /// </summary>
    private async void ReadForLookup(string file)
    {
        // the rule names the file as a scanned file is named: by its name, or with folders in front
        string wanted = file.ToLowerInvariant();
        FileEntry? entry = ListedFiles().FirstOrDefault(each => each.Source is not null && NamesFile(FileListModel.ScanKey(each).ToLowerInvariant(), wanted));
        if (entry is null || !readingForLookup.Add(entry)) return;
        try
        {
            await ReadFile(entry);
        }
        finally
        {
            readingForLookup.Remove(entry);
        }
    }

    /// <summary>Whether a rule's reference to a file (in lower case) names this file's key (in lower case).</summary>
    private static bool NamesFile(string key, string reference) =>
        key == reference || key.EndsWith("/" + reference, StringComparison.Ordinal);

    /// <summary>The property names for a list's Operand or Target: a Lookup rule's other file's for its conditions there.</summary>
    private IReadOnlyList<string> NamesFor(string list)
    {
        PropertyScans scans = Scans();
        if (list == RulesModel.SourceConditions) return scans.Of(JsonValues.AsText(model?.OpenRule?["Params"]?["SourceFile"])).Names;
        return scans.Of(CurrentScanFile(scans)).Names;
    }

    private bool showingScan;

    /// <summary>The Property scan's dropdown and note.</summary>
    private void ShowScan()
    {
        PropertyScans scans = Scans();
        string current = CurrentScanFile(scans);
        var options = new List<ChoiceOption>();
        if (scans.Keys.Count == 0 && scans.Unread.Count == 0) options.Add(new ChoiceOption("", Texts.Get("Rules.Scan.NoFile")));
        else
        {
            if (current == "") options.Add(new ChoiceOption("", Texts.Get("Rules.Editor.Lookup.ChooseFile")));
            Func<string, bool> pass = FileFilterPass();
            options.AddRange(scans.Keys.Where(key => key == current || pass(key)).Select(key => new ChoiceOption(key, PropertyScans.BaseName(key), DimFolder(scans, key))));
            options.AddRange(scans.Unread.Where(key => key == current || pass(key)).Select(key => new ChoiceOption(key, PropertyScans.BaseName(key),
                (DimFolder(scans, key) is { Length: > 0 } folder ? folder + " " : "") + Texts.Get("Files.Status.NotReadYet"))));
        }
        showingScan = true;
        ScanChoice.ItemsSource = options;
        ScanChoice.SelectedItem = options.FirstOrDefault(o => o.Value == current) ?? options[0];
        showingScan = false;
        scanFunnel?.ShowButton();
        ScanNote.Text = madeNote is not null && beingMade is not null && ReferenceEquals(beingMade, model?.OpenRule) ? madeNote : current != ""
            ? Texts.Get("Rules.Scan.Properties", ("count", scans.Of(current).Names.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)), ("file", scans.Label(current)))
            : Texts.Get("Rules.Scan.Hint");
    }

    private static string DimFolder(PropertyScans scans, string key) => scans.Folder(key) is { Length: > 0 } folder ? PropertyScans.FolderTag(folder) : "";

    /// <summary>
    /// A file picked in the Property scan: it fills this preset's dropdowns from now on. A file on the Files tab that is
    /// not read yet is read first.
    /// </summary>
    private async void ScanChosen(object sender, SelectionChangedEventArgs e)
    {
        if (showingScan || model?.OpenPreset is not ModPreset preset || ScanChoice.SelectedItem is not ChoiceOption { Value: { Length: > 0 } file }) return;
        Mod mod = model.OpenMod;
        if (!AppData.Current.Scans.Scans.ContainsKey(file))
        {
            if (ListedFiles().FirstOrDefault(f => f.Source is not null && FileListModel.ScanKey(f) == file) is not FileEntry entry) return;
            ScanNote.Text = Texts.Get("Editor.Viewer.ReadingFile", ("file", entry.Name));
            await ReadFile(entry);
            if (!AppData.Current.Scans.Scans.ContainsKey(file))
            {
                ShowScan();
                await MainView.Of(this).Messages.Tell(Texts.Get("Rules.Scan.CouldNotRead", ("file", entry.Name), ("reason", entry.Message)), DialogIcon.Error);
                return;
            }
        }
        AppData.Current.RememberScanPick(mod, preset, file);
        scanPicked = true;
        Build();
    }

    /// <summary>"...": scans a file without adding it to the Files tab; it fills this preset's dropdowns.</summary>
    private async void ScanFileClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Rules.Scan.Title"), Filter = Texts.Get("Files.NdfFiles") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || model is null) return;
        string name = System.IO.Path.GetFileName(dialog.FileName);
        ScanNote.Text = Texts.Get("Rules.Scan.Scanning", ("file", name));
        try
        {
            string path = dialog.FileName;
            EasyNdf.Engine.LoadSummary summary = await Task.Run(() => new EasyNdf.Engine.NdfEngine().Load(System.IO.File.ReadAllText(path)));
            if (model.OpenPreset is ModPreset preset) AppData.Current.RememberScanPick(model.OpenMod, preset, name);
            scanPicked = true;
            AppData.Current.SetScan(name, summary);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or EasyNdf.Engine.Ndf.NdfParseException)
        {
            ShowScan();
            await MainView.Of(this).Messages.Tell(Texts.Get("Rules.Scan.Failed", ("file", name), ("reason", error.Message)), DialogIcon.Error);
        }
    }

    /// <summary>
    /// Files were added on the Files tab or taken off it: the Property scan offers them, and an open rule (a Lookup
    /// rule's other file among them) is built again.
    /// </summary>
    public void FilesChanged()
    {
        ForgetScans();
        // a closed window shows them when it next opens: adding a game's 4,000 files calls this often
        if (IsOpen && shownRule is not null) Build();
    }

    /// <summary>A file was scanned: the window shows it, building itself again when the names it shows changed.</summary>
    private void ScansChanged(string file)
    {
        ForgetScans();
        if (!IsOpen || shownRule is null) return;
        // a session's thousands of files are read just after the app starts: building the window again for each one
        // stalled it until all were read. Only the file that fills the dropdowns, or a Lookup rule's other file, changes
        // what it shows; any other only joins the Property scan's list
        if (MayFillWindow(file)) Build();
        else ShowScanSoon();
    }

    /// <summary>
    /// Whether a file just scanned may be the one whose names fill the open preset's dropdowns (see
    /// <see cref="PropertyScans.ForPreset"/>: the file picked for it, a file that has it on the Files tab, or one whose
    /// name the preset's name holds), or the open Lookup rule's other file.
    /// </summary>
    private bool MayFillWindow(string file)
    {
        if (model?.OpenPreset is not ModPreset preset) return true;
        if (AppData.Current.ScanPickOf(model.OpenMod, preset) == file) return true;
        if (OwnFileOf(model.OpenRule) is FileEntry own && FileListModel.ScanKey(own) == file) return true;
        if (preset.Name.Replace('\\', '/').Contains(PropertyScans.BaseName(file), StringComparison.Ordinal)) return true;
        if (ListedFiles().Any(entry => FileRunner.AppliesTo(preset, entry) && FileListModel.ScanKey(entry) == file)) return true;
        string sourceFile = JsonValues.AsText(shownRule?["Params"]?["SourceFile"]).ToLowerInvariant();
        return sourceFile != "" && NamesFile(file.ToLowerInvariant(), sourceFile);
    }

    /// <summary>Shows the Property scan's list again soon, at most twice a second while files are read one after another.</summary>
    private System.Windows.Threading.DispatcherTimer? scanListLater;

    private void ShowScanSoon()
    {
        if (scanListLater is null)
        {
            scanListLater = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            scanListLater.Tick += (_, _) =>
            {
                scanListLater.Stop();
                if (IsOpen) ShowScan();
            };
        }
        if (!scanListLater.IsEnabled) scanListLater.Start();
    }

    /// <summary>The window is as tall as 92% of the app, or 52rem; it stays beside the row window as the app is resized.</summary>
    // the window's height: 92% of the app, or 52rem
    private double tallest = 832;

    private void FitHeight()
    {
        // (kept for when the window is not laid out yet, as when a rule is opened while it is closed)
        if (ActualHeight > 0) tallest = Math.Min(832, (ActualHeight + 2 * PageBorder) * 0.92);
        // a rule with no lists to fill the window is only as tall as it is, up to that height
        bool fits = FitsContent(shownRule);
        Box.Height = fits ? double.NaN : tallest;
        Box.MaxHeight = fits ? tallest : double.PositiveInfinity;
        if (shownRule is not null && RuleEditor.KindOf(shownRule) == "Add") Box.Width = AddWidth();
        else Box.Width = UsualWidth(shownRule is null ? "" : RuleEditor.KindOf(shownRule));
        if (Box.HorizontalAlignment == HorizontalAlignment.Left) ShowBeside(true);
        // the text popup: as large as the app's window, 8 pixels in from each edge as the 3D showroom at full size
        if (ActualWidth > 0) TextPopupBox.Width = Math.Max(200, ActualWidth - 16);
        if (ActualHeight > 0) TextPopupBox.Height = Math.Max(200, ActualHeight - 16);
    }

    // ---- the text popup ----

    /// <summary>What Done in the text popup does with its text; null while it is closed.</summary>
    private Action<string>? keepText;

    /// <summary>The text popup's checks and tips for NDF, as the File Editor's; null otherwise.</summary>
    private EasyNdf.App.Editor.SyntaxProblems? textChecks;

    /// <summary>Whether a rule's text is open in its own popup over the window.</summary>
    internal bool IsTextPopupOpen => TextLayer.Visibility == Visibility.Visible;

    /// <summary>
    /// Opens a rule's big text in its own popup: NDF in the File Editor's own text box, with its checks and tips; other
    /// text (a table, lines of text) in a plain text box of the code font. The rule window is dimmed until Done or Cancel.
    /// </summary>
    /// <summary>A part of a locked rule: a big text read only, its label line with its popup button on, its lists to open and read, the rest off.</summary>
    private static void ShowReadOnly(UIElement part)
    {
        if (RuleEditor.IsTextHead(part)) return;
        if (part is RowListView list) { list.ShowOnly(); return; }
        if (part is TextBox { IsEnabled: true } plain) plain.IsReadOnly = true;
        else if (part is EasyNdf.App.Editor.NdfTextBox code) code.InnerEditor.IsReadOnly = true;
        else part.IsEnabled = false;
    }

    private void OpenTextPopup(string title, string text, bool ndf, Action<string>? keep)
    {
        if (IsTextPopupOpen) return;
        keepText = keep;
        TextTitle.Text = title;
        string name = model?.OpenRule is JsonObject rule ? JsonValues.AsText(rule["Name"]) : "";
        TextRuleName.Text = name.Trim() == "" ? "" : " · " + name;
        Control box;
        IInputElement focus;
        if (ndf)
        {
            // its own owner, so Cancel leaves the rule's text as it was
            var code = new EasyNdf.App.Editor.NdfTextBox(text, new JsonObject());
            var checks = new EasyNdf.App.Editor.SyntaxProblems(code.InnerEditor);
            textChecks = checks;
            MainView.Of(this).EditorTab.GiveTips(code.InnerEditor, checks);
            checks.Watch(code.InnerEditor.Document, EasyNdf.App.Editor.EditorGuide.IfRead);
            code.InnerEditor.IsReadOnly = keep is null;
            box = code;
            focus = code.InnerEditor.TextArea;
            code.Loaded += (_, _) => code.InnerEditor.CaretOffset = 0;
        }
        else
        {
            var plain = new TextBox { Text = text, IsReadOnly = keep is null };
            plain.SetResourceReference(StyleProperty, "TextArea");
            box = plain;
            focus = plain;
        }
        box.PreviewKeyDown += TextPopupKeyDown;
        TextEditorHost.Content = box;
        TextLayer.Visibility = Visibility.Visible;
        FitHeight();
        box.Loaded += (_, _) => focus.Focus();
    }

    /// <summary>Ctrl+Enter is Done, Escape Cancel, in the text popup.</summary>
    private void TextPopupKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            CloseTextPopup(keep: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseTextPopup(keep: false);
        }
    }

    /// <summary>Closes the text popup; with <paramref name="keep"/>, its text goes back into the rule.</summary>
    private void CloseTextPopup(bool keep)
    {
        if (!IsTextPopupOpen) return;
        string? text = TextEditorHost.Content switch
        {
            EasyNdf.App.Editor.NdfTextBox code => code.Text,
            TextBox plain => plain.Text,
            _ => null,
        };
        Action<string>? write = keepText;
        keepText = null;
        textChecks?.Watch(null);
        textChecks = null;
        TextEditorHost.Content = null;
        TextLayer.Visibility = Visibility.Collapsed;
        if (keep && text is not null) write?.Invoke(text);
    }

    private void TextDoneClicked(object sender, RoutedEventArgs e) => CloseTextPopup(keep: true);

    private void TextCancelClicked(object sender, RoutedEventArgs e) => CloseTextPopup(keep: false);

    /// <summary>Rules whose window is 760 wide and only as tall as the rule: a File rule, for its long paths.</summary>
    private static readonly HashSet<string> WideKinds = ["File", "Variable", "Text", "Edit", "Clone"];

    /// <summary>Rules whose window is only as tall as the rule, growing as conditions are added.</summary>
    private static readonly HashSet<string> FitKinds = ["File", "Variable", "Text", "Check", "Scale", "Formula", "Replace", "Group", "Remove"];

    /// <summary>The Add Descriptor window's width: 64rem, or 96% of the app (1280 wide until the window is laid out).</summary>
    private double AddWidth() => Math.Min(1024, (ActualWidth > 0 ? ActualWidth + 2 * PageBorder : 1280) * 0.96);

    private static bool FitsContent(JsonObject? rule) => rule is not null && FitKinds.Contains(RuleEditor.KindOf(rule));

    /// <summary>
    /// The window's width for every rule but Add Descriptor: 30rem, 20 pixels more for a Lookup rule (its framed
    /// the room goes between its framed sections and the scrollbar), or less in a window too narrow, 10 pixels in from each side.
    /// </summary>
    private double UsualWidth(string kind)
    {
        double widest = kind == "Lookup" ? 500 : WideKinds.Contains(kind) ? 760 : 480;
        return ActualWidth > 0 ? Math.Max(200, Math.Min(widest, ActualWidth - 20)) : widest;
    }

    private void DoneClicked(object sender, RoutedEventArgs e) => Close();

    private async void CancelClicked(object sender, RoutedEventArgs e) => await Cancel();

    /// <summary>A press outside the box cancels the window.</summary>
    private async void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Backdrop)) return;
        await CancelTopWindow();
    }

    /// <summary>Cancels the row's window if it is open, else this one.</summary>
    private async Task CancelTopWindow()
    {
        if (Rows?.IsOpen == true) await Rows.Cancel();
        else await Cancel();
    }

    /// <summary>A press in the box stays there.</summary>
    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    /// <summary>A key the focused control did not take, while the window is open (see <see cref="MainView.HandleShortcut"/>).</summary>
    public void HandleShortcut(KeyEventArgs e, Func<string, bool> paste)
    {
        if (model is null) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (IsTextPopupOpen) CloseTextPopup(keep: false);
            else _ = CancelTopWindow();
            return;
        }
        if (IsTextPopupOpen) return;
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem) return;
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool plain = Keyboard.Modifiers == ModifierKeys.None;
        if (control && e.Key == Key.V)
        {
            e.Handled = true;
            if (ClipboardText() is { Length: > 0 } text) paste(text);
            return;
        }
        if (model.ActiveRowList is not string list) return;
        if (control && e.Key == Key.Up) { e.Handled = true; model.MoveRows(list, -1); }
        else if (control && e.Key == Key.Down) { e.Handled = true; model.MoveRows(list, +1); }
        else if (control && e.Key == Key.A) { e.Handled = true; model.SelectAllRows(list); }
        else if (control && e.Key == Key.C) { e.Handled = true; CopyRows(list); }
        else if (control && e.Key == Key.X) { e.Handled = true; CutRows(list); }
        else if (plain && e.Key == Key.Delete) { e.Handled = true; model.DeleteRows(list); }
    }

    private void CopyRows(string list)
    {
        if (model?.RowsAsClipboardText(list) is not string text || !CopyToClipboard(text)) return;
        model.Say(Texts.Get("Rules.Copied", ("what", RulesModel.CountRows(list, model.SelectedRowsOf(list).Count))));
    }

    /// <summary>Puts text on the clipboard; false, and the status says so, when another program has it open.</summary>
    private bool CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            model?.Say(Texts.Get("Rules.ClipboardBusy"), NoticeKind.Caution);
            return false;
        }
    }

    /// <summary>The text on the clipboard; empty when it holds none, or another program has it open.</summary>
    private static string ClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : "";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return "";
        }
    }

    /// <summary>Ctrl+X: copies the selected rows, then deletes them.</summary>
    private void CutRows(string list)
    {
        if (model is null) return;
        if (model.IsOpenRuleLocked) { model.Say(Texts.Get("Rules.Locked.Refused"), NoticeKind.Caution); return; }
        if (model.RowsAsClipboardText(list) is not string text) return;
        int count = model.SelectedRowsOf(list).Count;
        // nothing is deleted when the copy failed, as when another program has the clipboard open
        if (!CopyToClipboard(text)) return;
        model.DeleteRows(list);
        model.Say(Texts.Get("Rules.Cut", ("what", RulesModel.CountRows(list, count))));
    }

    /// <summary>A list's right-click menu: for the row under the mouse, or for the list.</summary>
    private void ShowRowMenu(RowListView view, int index)
    {
        if (model is null) return;
        string list = view.List;
        string create = list == RulesModel.Actions ? Texts.Get("Rules.Rows.NewAction") : Texts.Get("Rules.Rows.NewCondition");
        IEnumerable<Controls.MenuChoice?> tail =
        [
            new Controls.MenuChoice(create, () => OpenRow(list, model.AddRow(list), isNew: true)),
            new Controls.MenuChoice(Texts.Get("Common.Menu.Paste"), () => MainView.Of(this).PasteFromClipboard(), Key: "Ctrl+V"),
        ];
        int count = model.SelectedRowsOf(list).Count;
        string several = RulesModel.CountRows(list, count);
        // a rule the Armory made is only shown: its rows are opened to read, and copied
        if (model.IsOpenRuleLocked)
        {
            if (index >= 0)
                Controls.Menus.Show(view,
                [
                    new Controls.MenuChoice(Texts.Get("Common.Menu.Configure"), () => OpenRow(list, index), IsEnabled: count == 1, Key: "Enter"),
                    new Controls.MenuChoice(count > 1 ? Texts.Get("Common.Menu.CopySeveral", ("what", several)) : Texts.Get("Common.Menu.Copy"), () => CopyRows(list), Key: "Ctrl+C"),
                ]);
            return;
        }
        if (index < 0) { Controls.Menus.Show(view, tail); return; }
        Controls.Menus.Show(view,
        [
            count > 1
                ? new Controls.MenuChoice(Texts.Get("Common.Menu.ConfigureSeveral", ("what", several)), () => OpenRows(list), Key: "Enter")
                : new Controls.MenuChoice(Texts.Get("Common.Menu.Configure"), () => OpenRow(list, index), IsEnabled: count == 1, Key: "Enter"),
            new Controls.MenuChoice(Texts.Get("Common.Menu.Duplicate"), () => model.DuplicateRows(list)),
            new Controls.MenuChoice(Texts.Get("Common.Menu.MoveUp"), () => model.MoveRows(list, -1), Key: "Ctrl+Up"),
            new Controls.MenuChoice(Texts.Get("Common.Menu.MoveDown"), () => model.MoveRows(list, +1), Key: "Ctrl+Down"),
            new Controls.MenuChoice(count > 1 ? Texts.Get("Common.Menu.CutSeveral", ("what", several)) : Texts.Get("Common.Menu.Cut"), () => CutRows(list), Key: "Ctrl+X"),
            new Controls.MenuChoice(count > 1 ? Texts.Get("Common.Menu.CopySeveral", ("what", several)) : Texts.Get("Common.Menu.Copy"), () => CopyRows(list), Key: "Ctrl+C"),
            new Controls.MenuChoice(count > 1 ? Texts.Get("Common.Menu.DeleteSeveral", ("what", several)) : Texts.Get("Common.Menu.Delete"), () => model.DeleteRows(list), Key: "Delete"),
            Controls.Menus.Line,
            .. tail,
        ]);
    }
}
