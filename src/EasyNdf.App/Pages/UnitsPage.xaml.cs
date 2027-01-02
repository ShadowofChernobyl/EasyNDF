using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Armory tab: reads the units of a game or mod (the Source list), filters them (Find and Nations), and shows them
/// as cards or a table with the Unit pane, or side by side on Compare, under three sub-tabs (UnitsPage.ArmoryParts.cs).
/// This file reads the units and runs the filters; UnitsPage.Views.cs fills the views, and UnitsPage.Menus.cs holds
/// what the buttons and menus do.
/// </summary>
public partial class UnitsPage : UserControl
{
    /// <summary>The ways the units can be shown, as the buttons at the top right choose.</summary>
    private enum UnitView { Cards, Table, Compare }

    /// <summary>The units shown, with where they came from; null until a source has been read.</summary>
    private LoadedUnits? loaded;

    /// <summary>Counts the reads started, so a read that a newer one has overtaken is ignored when it ends.</summary>
    private int readsStarted;

    /// <summary>While a list (the roles, the divisions) is being filled, its choice is not a user's.</summary>
    private bool fillingLists;

    private readonly UnitFilter filter = new();
    private UnitView view = UnitView.Cards;

    /// <summary>Builds the tab. Nothing is read until it is first shown.</summary>
    public UnitsPage()
    {
        InitializeComponent();
        ModSwitch.ShowIn(SourceHeading);
        ShowGeneratorIcons();
        LetDeadSpaceClearFocus();
        Panes.FoldedPlace = PaneSlot;
        PreparePaneButtons();
        selection.Changed += ShowUnitPane;
        IsVisibleChanged += (_, _) => ShowReadingCover();
        // a right-click in the Unit pane, but not on a weapon, opens the unit's menu
        UnitPaneContent.MouseRightButtonUp += (_, e) =>
        {
            if (selection.Selected is not Unit unit) return;
            e.Handled = true;
            OpenUnitMenu(unit, UnitPaneContent);
        };
        IsVisibleChanged += (_, _) => TabShown();
        ShowSource();
        // says All Roles from the start, not blank until a source is chosen
        FillRoleChoice();
        PreviewKeyDown += FoldKeys;
        PreviewKeyDown += ZoomKeys;
        PreviewKeyDown += SortKeys;
        PreviewKeyDown += SelectAllKey;
        PreviewKeyDown += FindKey;
        PreviewKeyDown += DeleteKey;
        // the page can take the keys, for Ctrl+A to reach it; a click on a unit gives them to its view (see UnitsPage.UnitKeys.cs)
        Focusable = true;
        IsTabStop = false;
        FocusVisualStyle = null;
        Texts.LanguageChanged += LanguageChanged;
        CardsList.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(UnitListDoubleClicked), handledEventsToo: true);
        TableList.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(UnitListDoubleClicked), handledEventsToo: true);
        PrepareZoom();
        PrepareDivisions();
        PrepareParts();
        PrepareModValues();
        PrepareUnitKeys();
        LeftColumnSplit.Prepare(LeftColumn, LeftSplit);
        // Cards or Table, whichever was used last; Compare, kept by an earlier version, counts as Cards
        view = RememberedView;
        ShowViewButtons();
    }

    /// <summary>The game the units shown are from; WARNO before any is read.</summary>
    public GameTitle Game => loaded?.Source.Game ?? GameTitle.Warno;

    /// <summary>
    /// The tab is shown: the first time, the games are looked for; each time, the Unit pane is drawn again, as files
    /// added on the Files tab meanwhile change what its "Show in File Editor" can open.
    /// </summary>
    private void TabShown()
    {
        if (!IsVisible) return;
        if (!started) _ = LookForGames();
        if (redrawWhenShown && loaded is not null)
        {
            redrawWhenShown = false;
            ShowAll();
        }
        // what the other tabs changed meanwhile (files added, say) is not all told to this one: the views kept for the
        // sub-tabs are drawn again when next shown
        ShownThingsChanged();
        ShowUnitPane();
        ModValuesMayHaveChanged();
    }

    /// <summary>Another language: the names of sides, roles and nations are shown in it, the filters kept.</summary>
    private void LanguageChanged()
    {
        ShowPaneButtons();
        ShowSource();
        // the message in the middle, such as "Choose a game or mod under Source"
        if (MessageArea.Visibility == Visibility.Visible) ShowMessageText(ChooseFolderButton.Visibility == Visibility.Visible);
        // "All Roles" is listed before a source is chosen too
        FillRoleChoice();
        if (loaded is null) return;
        FillSideChoices();
        ShowAll();
    }

    // ---- the source ----

    /// <summary>The games and mods found, and the one chosen in a Source list: the main window's, shared with the Files tab.</summary>
    private SourceSelection sources = new();

    /// <summary>Shows and reads the main window's source, which the Files tab's list chooses too.</summary>
    public void UseSources(SourceSelection shared)
    {
        sources.Changed -= SourceChanged;
        sources = shared;
        sources.Changed += SourceChanged;
        SourceChoice.Selection = shared;
        SourceRefresh.Selection = shared;
        SourceRefresh.MatchHeightOf(SourceChoice);
        shared.RefreshAsked -= ReadSourceAgain;
        shared.RefreshAsked += ReadSourceAgain;
        WeaponsView.UseSources(shared);
        ShowSource();
    }

    /// <summary>Whether the games have been looked for: the first time the tab is shown, not when the app starts.</summary>
    private bool started;

    /// <summary>The read started last, so the checks can wait for it.</summary>
    private Task lastRead = Task.CompletedTask;

    /// <summary>The source being read now, so it is not read twice at once.</summary>
    private string? readingKey;

    /// <summary>
    /// The first time the tab is shown: finds the games and their mods, unless another tab has already. Nothing is read
    /// until a source is chosen; one chosen on the Files or Divisions tab is being read already.
    /// </summary>
    private async Task LookForGames()
    {
        started = true;
        if (sources.Chosen is not null) return;
        if (!sources.HasLooked) ShowMessage(() => Texts.Get("Units.LookingForGames"), offerChooser: false);
        await sources.LookOnceAsync();
        // reading a game's units and pictures takes a while, and the user should know what started it
        if (sources.Chosen is not null) return;
        if (sources.Sources.Count > 0)
        {
            ShowMessage(() => Texts.Get("Units.ChooseSourceFirst"), offerChooser: false);
            return;
        }
        // a game Steam has, missing the file mods are made from, is named with that file, as choosing its folder does
        (Data.Game.GameTitle Game, string File)? missing = await Task.Run(() => Data.Game.GameTitle.All
            .Select(game => Data.Game.GameInstall.MissingBaseZipIn(game) is string file ? (game, file) : ((Data.Game.GameTitle, string)?)null)
            .FirstOrDefault(found => found is not null));
        if (sources.Chosen is not null) return;
        ShowMessage(() => missing is var (game, file) ? Texts.Get("Units.BaseZipMissing", ("game", game.Name), ("file", file)) : Texts.Get("Units.NoGame"), offerChooser: true);
    }

    /// <summary>⟳ beside the Source: the source chosen is read again, as it is on disk now; with none chosen, the games are looked for again.</summary>
    private void ReadSourceAgain()
    {
        if (sources.Chosen is UnitSource chosen) lastRead = Read(chosen);
        else if (started) _ = LookForGames();
    }

    /// <summary>A source was chosen in the list: it is shown in the heading and read, unless it is shown already.</summary>
    private void SourceChanged()
    {
        ShowSource();
        if (sources.Chosen is not UnitSource chosen || loaded?.Source.Key == chosen.Key || readingKey == chosen.Key) return;
        lastRead = Read(chosen);
    }

    /// <summary>
    /// Which source the units are from: in the heading, "Units in WTO x WiF", the game dimmed after a mod's name, and
    /// "Units" alone while none is chosen.
    /// </summary>
    private void ShowSource()
    {
        TitleText.Inlines.Clear();
        UnitSource? chosen = sources.Chosen;
        // the game the "only modded" switches compare with: the source's, WARNO until one is chosen
        string gameName = (chosen?.Game ?? GameTitle.Warno).Name;
        OnlyModded.ToolTip = Texts.Get("Units.OnlyModded.Tip", ("game", gameName));
        WeaponsView.ShowGame(gameName);
        if (chosen is null)
        {
            TitleText.Inlines.Add(new System.Windows.Documents.Run(Texts.Get("Main.Units")));
            return;
        }
        TitleText.Inlines.Add(new System.Windows.Documents.Run(Texts.Get("Units.Title", ("name", chosen.Name))));
        if (chosen.Mod is null) return;
        var game = new System.Windows.Documents.Run("  " + chosen.Game.Name) { FontWeight = FontWeights.Normal };
        game.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "muted");
        TitleText.Inlines.Add(game);
    }

    private void ChooseFolderClicked(object sender, RoutedEventArgs e) => SourceChoice.ChooseFolder();

    /// <summary>
    /// Reads a source's units in the background (a few seconds), then shows them with the filters cleared. The units
    /// compared and the unit selected belong to the source, so they are cleared too.
    /// </summary>
    private async Task Read(UnitSource source)
    {
        int mine = ++readsStarted;
        readingKey = source.Key;
        StartReading(source);
        // created here, so each step is told on the screen's thread
        var progress = new Progress<UnitReadStep>(step => { if (mine == readsStarted) ShowReadingStep(step); });
        ProblemsText.Visibility = Visibility.Collapsed;
        string cacheRoot = AppData.Current.Folders?.Cache ?? Path.Combine(Path.GetTempPath(), "EasyNDF", "Cache");
        LoadedUnits read;
        try
        {
            using Work.Job job = Work.Start(Texts.Get("Main.Usage.Job.Reading", ("source", source.Name)));
            read = await Task.Run(() => UnitLibrary.Load(source, cacheRoot, progress: progress));
        }
        // any failure, not only a file problem: one not caught left the reading card up for good, and the same source
        // could not be chosen again
        catch (Exception problem) when (problem is not OutOfMemoryException)
        {
            if (mine != readsStarted) return;
            readingKey = null;
            ShowMessage(() => Texts.Get("Units.CouldNotRead", ("name", source.Name), ("problem", problem.Message)), offerChooser: true);
            return;
        }
        if (mine != readsStarted) return;
        readingKey = null;

        loaded = read;
        gameUnits = read;
        Weapons.WeaponClassIcon.Use(read.Catalog);
        filter.VanillaUnits = read.VanillaUnits;
        // the open mod's values are worked out for this source once it shows
        ModMarks.Changes = UnitChanges.None;
        modValuesFrom = "";
        unitsByRules = null;
        addedUnitsShown = "";
        NotShownText.Visibility = Visibility.Collapsed;
        // the source before is let go of, and what reading this one left behind (the game's archive lists, its
        // dictionaries, its unit files) is given back
        UnitPictureLibrary.Current = new UnitPictureLibrary(read.Pictures, read.Catalog.FlagSources)
        {
            WeaponPicturesInColour = read.Source.Game.WeaponPicturesInColour,
            CardMarksInBoxes = read.Source.Game.CardMarksInBoxes,
        };
        UnitCountFont.Use(read.UnitCountFontFile);
        Memory.GiveBackSoon();
        ProblemsText.Visibility = read.Problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ProblemsText.ToolTip = ProblemsTip(read.Problems);
        ReadDivisions();
        // a game with no battlegroups (Steel Division 2) shows its divisions in the Battlegroups sub-tab's place
        if (part == Data.ArmoryPart.Battlegroups && !Game.HasBattlegroups)
        {
            part = Data.ArmoryPart.Divisions;
            AppData.Current.State["armoryPart"] = part.ToString();
        }
        ShowPartButtons();
        ResetFilters();
        SetKeptFilters();
        compared.Clear();
        pinned = null;
        selection.Selected = null;
        StopReading();
        MessageArea.Visibility = Visibility.Collapsed;
        ShowAll();
        ModValuesMayHaveChanged();
    }

    /// <summary>How many of the files not read the tooltip names; a longer list would run off the screen.</summary>
    private const int ProblemsNamed = 20;

    /// <summary>The files not read, the first few by name, then how many more, so none seem to be missing from the list.</summary>
    private static string ProblemsTip(IReadOnlyList<string> problems)
    {
        string tip = string.Join("\n", problems.Take(ProblemsNamed));
        if (problems.Count > ProblemsNamed) tip += "\n" + Texts.Get("Units.SomeNotRead.More", ("count", Texts.Number(problems.Count - ProblemsNamed)));
        return tip;
    }

    /// <summary>Shows a line where the units go: while reading, or when there is nothing to read; with "Choose a Game Folder…" when it helps.</summary>
    private void ShowMessage(Func<string> text, bool offerChooser)
    {
        StopReading();
        message = text;
        ShowMessageText(offerChooser);
    }

    /// <summary>The message in the middle, made again when another language is chosen.</summary>
    private Func<string>? message;

    /// <summary>Shows the message in the language in use.</summary>
    private void ShowMessageText(bool offerChooser)
    {
        if (message is null) return;
        string text = message();
        // a line in backticks (a file's path) in the code font
        MessageText.Inlines.Clear();
        MessageText.Inlines.AddRange(Text.RichText.Pieces(text, bold: run => new System.Windows.Documents.Bold(new System.Windows.Documents.Run(run)),
            code: Text.RichText.CodeRun, plain: run => new System.Windows.Documents.Run(run)));
        ChooseFolderButton.Visibility = offerChooser ? Visibility.Visible : Visibility.Collapsed;
        MessageArea.Visibility = Visibility.Visible;
        CountText.Text = "";
        WeaponsView.ShowMessage(text);
    }

    // ---- the filters ----

    /// <summary>
    /// The filters as at first, for a source just read: every type (ALL), side, nation, role, division and weapon, and
    /// every unit, those in no division too (a unit only some division's transport is in none, such as the M2A2 BRAT).
    /// </summary>
    private void ResetFilters()
    {
        usedWeapon = null;
        filtersBeforeWeapon = null;
        filter.Text = "";
        filter.Side = "";
        filter.Nations.Clear();
        filter.Role = "";
        filter.OnlyInDivision = false;
        filter.OnlyModded = false;
        filter.Factory = "";
        foldedRoles.Clear();
        SearchBox.Text = "";
        OnlyInDivision.IsChecked = false;
        OnlyModded.IsChecked = false;
        FillSideChoices();
        FillRoleChoice();
    }

    /// <summary>Both, and each side by its name, as buttons that stay pressed.</summary>
    private void FillSideChoices()
    {
        SideChoices.Children.Clear();
        foreach (string side in new[] { "" }.Concat(UnitNames.SidesOf(Game)))
        {
            var button = new ToggleButton
            {
                Content = side == "" ? Texts.Get("Units.BothSides") : UnitNames.Side(side), IsChecked = filter.Side == side,
                Style = (Style)FindResource("PressedToggle"), Margin = new Thickness(SideChoices.Children.Count == 0 ? 0 : -1, 0, 0, 0),
                ToolTip = side == "" ? Texts.Get("Units.BothSides.Tip") : Texts.Get("Units.Side.Tip", ("side", UnitNames.Side(side))),
            };
            button.Click += (_, _) =>
            {
                filter.Side = side;
                FillSideChoices();
                ShowFiltered();
            };
            SideChoices.Children.Add(button);
        }
        // set off from the buttons, which are not there before a source is chosen
        RoleChoice.Margin = new Thickness(6, 0, 0, 0);
    }

    /// <summary>All roles, then each role the units have, A to Z by name.</summary>
    private void FillRoleChoice()
    {
        fillingLists = true;
        RoleChoice.Items.Clear();
        RoleChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.AllRoles"), Tag = "" });
        IEnumerable<(string Code, string Name)> roles = (loaded?.Catalog.Units ?? [])
            .Where(unit => unit.Role != "")
            .GroupBy(unit => unit.Role)
            .Select(group => (group.Key, UnitNames.RoleOf(group.First())))
            .OrderBy(role => role.Item2, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
        foreach ((string code, string name) in roles) RoleChoice.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        // the role chosen stays chosen when the list is filled again in another language
        ShowRoleChosen();
    }

    /// <summary>The list shows the role chosen, drawing nothing else.</summary>
    private void ShowRoleChosen()
    {
        fillingLists = true;
        RoleChoice.SelectedItem = RoleChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == filter.Role) ?? RoleChoice.Items[0];
        fillingLists = false;
    }

    /// <summary>
    /// The search is applied once typing pauses, as on the Files tab: drawing the whole tab again for each letter made
    /// typing lag with many units.
    /// </summary>
    private readonly System.Windows.Threading.DispatcherTimer searchPause = new() { Interval = TimeSpan.FromMilliseconds(160) };

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (searchPause.Tag is null)
        {
            searchPause.Tag = true;
            searchPause.Tick += (_, _) =>
            {
                searchPause.Stop();
                filter.Text = SearchBox.Text.Trim();
                if (loaded is not null) ShowFiltered();
            };
        }
        searchPause.Stop();
        searchPause.Start();
    }

    private void RoleChosen(object sender, SelectionChangedEventArgs e)
    {
        if (fillingLists || RoleChoice.SelectedItem is not ComboBoxItem { Tag: string role }) return;
        filter.Role = role;
        ShowFiltered();
    }

    private void OnlyInDivisionClicked(object sender, RoutedEventArgs e)
    {
        filter.OnlyInDivision = OnlyInDivision.IsChecked == true;
        if (loaded is not null) ShowFiltered();
    }

    /// <summary>"Only modded units": the units vanilla WARNO does not have, those the open mod adds among them.</summary>
    private void OnlyModdedClicked(object sender, RoutedEventArgs e)
    {
        filter.OnlyModded = OnlyModded.IsChecked == true;
        if (loaded is not null) ShowFiltered();
    }

    /// <summary>
    /// The nations, under their side's name: each with a tick and how many units it has with the other filters. A nation
    /// can fight on both sides (Romania in Steel Division 2), so each side lists its own. Ticking nations shows only them.
    /// </summary>
    /// <param name="mayKeep">Whether the list may be left as it was drawn, when its counts are the same (a sub-tab switch).</param>
    private void FillNationList(bool mayKeep = false)
    {
        DrawnFor now = CountsDrawnForNow();
        if (IsDrawnFor(nationListDrawnFor, now, mayKeep)) return;
        nationListDrawnFor = now;
        NationList.Children.Clear();
        NewNationButton.Visibility = MakesNations ? Visibility.Visible : Visibility.Collapsed;
        if (loaded is null) return;
        NoteModNationNames();
        IReadOnlyList<string> sides = UnitNames.SidesOf(Game);
        foreach (string side in sides.Where(side => filter.Side == "" || filter.Side == side))
        {
            NationList.Children.Add(SideHeading(side, side == sides[0]));
            Dictionary<string, int> counts = filter.NationCounts(loaded.Catalog.Units, side);
            // the open mod's nations are listed before any unit is in them
            IEnumerable<string> nations = loaded.Catalog.Units.Where(unit => unit.Side == side).Select(unit => unit.Nation)
                .Concat(ModNationsShown.Where(nation => nation.Side == side).Select(nation => nation.Code)).Distinct()
                .OrderBy(UnitNames.Nation, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
            foreach (string nation in nations) NationList.Children.Add(NationRow(nation, counts.GetValueOrDefault(nation)));
        }
    }

    /// <summary>A side's heading in the nation list (see <see cref="GroupHeading"/>).</summary>
    private static Bevel SideHeading(string side, bool firstSide) => GroupHeading(UnitNames.Side(side), firstSide ? "side-a" : "side-b");

    /// <summary>
    /// A group's heading in the nation or division list, the same in both: bold, on the panel colour, with a stripe of
    /// a theme colour (a side's, or the accent for the mod's own divisions) and a line under it.
    /// </summary>
    private static Bevel GroupHeading(string text, string colour)
    {
        var stripe = new System.Windows.Shapes.Rectangle { Width = 3, Margin = new Thickness(0, 0, 6, 0) };
        stripe.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
        var name = new TextBlock { Text = text, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
        var row = new Bevel { Child = new DockPanel { Children = { stripe, name } }, Padding = new Thickness(8, 3, 8, 3), Edges = new Thickness(0, 0, 0, 1) };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return row;
    }

    /// <summary>A nation's row: its tick, name and count; a click ticks or unticks it.</summary>
    private Bevel NationRow(string nation, int count)
    {
        var tick = new CheckBox { Style = (Style)FindResource("Tick"), IsChecked = filter.Nations.Contains(nation), IsHitTestVisible = false, Focusable = false, Margin = new Thickness(0, 0, 6, 0) };
        var countText = new TextBlock { Text = Texts.Number(count), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        countText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        DockPanel.SetDock(countText, Dock.Right);
        var name = new TextBlock { Text = UnitNames.Nation(nation), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Data.Divisions.ModNation? own = ModNationsShown.FirstOrDefault(each => each.Code == nation);
        if (own is not null) name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var row = new Bevel { Child = new DockPanel { Children = { tick, countText, name } }, Padding = new Thickness(8, 3, 8, 3), Edges = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand, Background = System.Windows.Media.Brushes.Transparent };
        DockPanel.SetDock(tick, Dock.Left);
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.MouseEnter += (_, _) => row.SetResourceReference(Bevel.BackgroundProperty, "sel");
        row.MouseLeave += (_, _) => row.Background = System.Windows.Media.Brushes.Transparent;
        void Tick()
        {
            if (!filter.Nations.Remove(nation)) filter.Nations.Add(nation);
            ShowFiltered();
        }
        row.MouseLeftButtonUp += (_, _) => Tick();
        // the open mod's nation: Edit Nation…, Delete Nation…, Copy Code
        if (own is not null)
            row.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenNationMenu(own, row);
            };
        // Tab, the arrows and Space tick nations as clicks do
        KeyPick.Make(row, Tick, "nation:" + nation);
        System.Windows.Automation.AutomationProperties.SetName(row, UnitNames.Nation(nation));
        return row;
    }

    /// <summary>
    /// The factory tabs: ALL, then each factory of the game, each with how many units it would show with the other
    /// filters. Compare has none.
    /// </summary>
    /// <param name="mayKeep">Whether the tabs may be left as they were drawn, when their counts are the same (a sub-tab switch).</param>
    private void FillFactoryTabs(bool mayKeep = false)
    {
        DrawnFor now = CountsDrawnForNow();
        if (IsDrawnFor(factoryTabsDrawnFor, now, mayKeep)) return;
        factoryTabsDrawnFor = now;
        FactoryTabs.Children.Clear();
        if (loaded is null) return;
        Dictionary<string, int> counts = filter.FactoryCounts(loaded.Catalog.Units);
        FactoryTabs.Children.Add(FactoryTab("", Texts.Get("Units.Factory.All.Short"), Texts.Get("Units.Factory.All"), counts.Values.Sum()));
        foreach (string factory in TabsShown())
        {
            ToggleButton tab = FactoryTab(factory, TabLabel(factory), TabTip(factory), counts.GetValueOrDefault(factory));
            // WARNO's tabs can be edited, moved and added to: right-click
            if (Game == Data.Game.GameTitle.Warno)
                tab.MouseRightButtonUp += (_, e) => { e.Handled = true; OpenTabMenu(factory, tab); };
            FactoryTabs.Children.Add(tab);
        }
    }

    private ToggleButton FactoryTab(string factory, string shortName, string name, int count)
    {
        var countText = new System.Windows.Documents.Run(" " + Texts.Number(count)) { FontWeight = FontWeights.Normal, FontSize = 11 };
        countText.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "muted");
        var label = new TextBlock { Inlines = { new System.Windows.Documents.Run(shortName), countText } };
        var tab = new ToggleButton { Content = label, Style = (Style)FindResource("FactoryTab"), IsChecked = filter.Factory == factory, ToolTip = name };
        tab.Click += (_, _) =>
        {
            filter.Factory = factory;
            ShowFiltered();
        };
        return tab;
    }

    // ---- the view ----

    /// <summary>Cards or Table, whichever was shown last: Compare is never kept.</summary>
    private static UnitView RememberedView => (string?)AppData.Current.State["unitView"] == nameof(UnitView.Table) ? UnitView.Table : UnitView.Cards;

    private void ViewClicked(object sender, RoutedEventArgs e)
    {
        view = sender == TableButton ? UnitView.Table : sender == CompareButton ? UnitView.Compare : UnitView.Cards;
        // only Cards or Table is kept for next time: Compare starts empty, so the app never opens on it
        if (view != UnitView.Compare)
        {
            AppData.Current.State["unitView"] = view.ToString();
            AppData.Current.SaveState();
        }
        ShowViewButtons();
        if (loaded is not null) ShowAll();
    }

    /// <summary>
    /// The view chosen stays pressed; + Add Units… is on Compare. A battlegroup has no views or factory tabs: its cards
    /// are in rows, one a type.
    /// </summary>
    private void ShowViewButtons()
    {
        ViewButtons.Visibility = ShowsBattlegroup ? Visibility.Collapsed : Visibility.Visible;
        FactoryTabs.Visibility = ShowsBattlegroup ? Visibility.Collapsed : Visibility.Visible;
        CardsButton.IsChecked = view == UnitView.Cards;
        TableButton.IsChecked = view == UnitView.Table;
        CompareButton.IsChecked = view == UnitView.Compare;
        // a division's units are added from the Division pane's heading
        AddUnitsButton.Visibility = view == UnitView.Compare && !ShowsBattlegroup ? Visibility.Visible : Visibility.Collapsed;
        // a new unit is made among every unit, where it shows once made
        NewUnitButton.Visibility = part == Data.ArmoryPart.Units && view != UnitView.Compare ? Visibility.Visible : Visibility.Collapsed;
        // switched off, with the reason, for a game the Armory does not add units to yet
        string? noNewUnits = WhyUnitsCannotBeAdded();
        NewUnitButton.IsEnabled = noNewUnits is null;
        OffReason.SetText(NewUnitButton, noNewUnits);
        ShowZoom();
    }

    /// <summary>Shows everything again after a filter, the view or the source changed: the nations, the factory tabs and the view.</summary>
    private void ShowAll() => ShowAll(onlyPartChanged: false);

    /// <summary>
    /// Shows everything again; after only a sub-tab switch (<paramref name="onlyPartChanged"/>), the views and panes
    /// drawn since the last change are shown as they were (see UnitsPage.KeptViews.cs).
    /// </summary>
    private void ShowAll(bool onlyPartChanged)
    {
        if (loaded is null) return;
        if (!onlyPartChanged) ShownThingsChanged();
        // a nation deleted or taken back with Undo, or of a mod switched off, goes with its tick
        if (filter.Nations.Count > 0) filter.Nations.IntersectWith(NationsKnown());
        KeepADivisionChosen();
        UseDivisionMarks();
        // on the Divisions sub-tab, and on Units with a division chosen, only the division's units: the filters narrow them further
        filter.InDivision = ShowsDivisionUnits || UnitsShowOneDivision ? ChosenDivisionUnits() : null;
        NarrowToUsedWeapon();
        FillNationList(mayKeep: onlyPartChanged);
        FillFactoryTabs(mayKeep: onlyPartChanged);
        FillDivisionList(mayKeep: onlyPartChanged);
        ShowChosenDivision();
        ShowTitle();
        ShowViewButtons();
        // a battlegroup is shown whatever the view: it has no table, and Compare is the units'
        bool battlegroup = ShowsBattlegroup;
        bool compare = view == UnitView.Compare && !battlegroup;
        bool divisionCards = view == UnitView.Cards && ShowsDivisionUnits;
        FrameworkElement cardsView = battlegroup ? BattlegroupScroller : divisionCards ? DivisionCardsScroller : CardsList;
        bool cardsViewWasHidden = cardsView.Visibility != Visibility.Visible;
        Panes.Visibility = compare ? Visibility.Collapsed : Visibility.Visible;
        CompareBox.Visibility = compare ? Visibility.Visible : Visibility.Collapsed;
        CardsList.Visibility = view == UnitView.Cards && !divisionCards && !battlegroup ? Visibility.Visible : Visibility.Collapsed;
        DivisionCardsScroller.Visibility = divisionCards ? Visibility.Visible : Visibility.Collapsed;
        CostSlotsSwitch.Visibility = DivisionCardsScroller.Visibility;
        CostSlotsSwitch.IsChecked = Divisions.DivisionCards.SlotsShown;
        TableList.Visibility = view == UnitView.Table && !battlegroup ? Visibility.Visible : Visibility.Collapsed;
        BattlegroupScroller.Visibility = battlegroup ? Visibility.Visible : Visibility.Collapsed;
        filter.InADivision = UnitsInADivision();
        KeepFilters();
        shown = filter.Apply(loaded.Catalog.Units);
        // the battlegroup's cards are not filtered, so the unit selected there stays selected
        if (!battlegroup) selection.KeepOnly(shown);
        if (battlegroup || view == UnitView.Cards) ShowCardsView(cardsView, cardsViewWasHidden, mayKeep: onlyPartChanged);
        else if (view == UnitView.Table) ShowTable();
        else ShowCompare();
        if (onlyPartChanged) ShowUnitPaneUnlessDrawn();
        // a filter leaves the unit selected as it is drawn, unless it hid that unit
        else if (!StillRightAfterFilter(ref unitPaneDrawnFor, UnitPaneDrawnForNow())) ShowUnitPane();
        ShowDivisionPane(mayKeep: onlyPartChanged);
        ShowFootnote();
        CountText.Text = battlegroup ? BattlegroupCountText()
            : compare ? Texts.Count("Units.Comparing", compared.Count) : Texts.CountWide("Units.Shown", shown.Count);
        if (part == Data.ArmoryPart.Weapons) ShowWeapons();
    }

    /// <summary>The note at the foot of the tab: how Compare reads its numbers, or how to use the list.</summary>
    private void ShowFootnote()
    {
        if (ShowsBattlegroup)
        {
            Footnote.Text = Texts.Get("Divisions.Battlegroup.Footnote");
            return;
        }
        Footnote.Text = view == UnitView.Compare
            ? Texts.Get("Units.Footnote.Compare") + " " + Texts.Get(Game.RangeUnit == "GRU" ? "Units.Footnote.RangeGru" : "Units.Footnote.RangeMetres")
            : Texts.Get("Units.Footnote.List");
    }
}
