using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// The Armory's Weapons sub-tab (see WeaponsArmory.xaml): the source's weapons, filtered, as cards or a table, and the
/// one selected (the one clicked last, with several selected as on Units) in the Weapon pane; or Compare, weapons side by side (WeaponsArmory.Compare.cs). Cards and Table each
/// keep their own zoom (WeaponsArmory.Zoom.cs). The Armory tab gives it the units it has read (<see cref="Show"/>), as the open mod
/// makes them; the weapons are their ammunition.
/// </summary>
public partial class WeaponsArmory : UserControl
{
    private readonly WeaponFilter filter = new();
    private IWeaponActions? actions;
    private UnitCatalog? catalog;
    private GameTitle game = GameTitle.Warno;
    private Dictionary<string, Unit> unitsByDescriptor = new(StringComparer.Ordinal);
    private List<Weapon> shown = [];
    private WeaponView view;

    /// <summary>The weapons selected, by descriptor, so they stay selected as the weapons are read again; the one clicked last is the Weapon pane's.</summary>
    private readonly Selection<string> selection = new(StringComparer.Ordinal);

    /// <summary>The cards or the table, whichever was shown last: what Compare gives way to when it has nothing left to show.</summary>
    private WeaponView listView = WeaponView.Cards;
    private int cardColumns = 1;

    /// <summary>The sub-tab's views: the weapons as cards or a table, or the weapons compared.</summary>
    private enum WeaponView { Cards, Table, Compare }

    /// <summary>Builds the sub-tab, empty until <see cref="Show"/> gives it the units.</summary>
    public WeaponsArmory()
    {
        InitializeComponent();
        ModSwitch.ShowIn(SourceHeading);
        Panes.FoldedPlace = PaneSlot;
        Panes.SecondTitle = Texts.Get("Weapons.Pane.Title");
        Texts.LanguageChanged += () => Panes.SecondTitle = Texts.Get("Weapons.Pane.Title");
        // "All Damage Types" is put in the list in code: before a source is read nothing else would change it
        Texts.LanguageChanged += FillDamageChoice;
        Table.WeaponClicked += Clicked;
        Table.WeaponRightClicked += RightClicked;
        // the cards or the table, as last used. Compare is not come back to: the weapons compared are not kept, and it
        // would open with nothing in it (where it was remembered before this, the cards are shown)
        view = (string?)AppData.Current.State["weaponView"] == nameof(WeaponView.Table) ? WeaponView.Table : WeaponView.Cards;
        listView = view;
        PrepareZoom();
        // the dropdowns say what they hold from the start, not blank until a source is chosen
        FillDamageChoice();
        ShowZoom();
        PreviewKeyDown += DeleteKey;
        LeftColumnSplit.Prepare(LeftColumn, LeftSplit);
        foreach (Control list in new Control[] { CardsList, Table })
        {
            list.Focusable = true;
            list.IsTabStop = true;
            list.PreviewKeyDown += WeaponListKeys;
            System.Windows.Automation.AutomationProperties.SetName(list, Texts.Get("Armory.Weapons"));
        }
    }

    /// <summary>
    /// A key in the Cards or Table view, as on the Units sub-tab: the arrows select the weapon beside, above or below
    /// (Shift with them selects those between), Home and End the first and last, Enter picks the weapon alone, Space adds
    /// it to those selected or takes it away, and the menu key opens its menu. The views make only the cards in sight, so
    /// the keys move through the weapons shown, not through cards.
    /// </summary>
    private void WeaponListKeys(object sender, KeyEventArgs e)
    {
        // a heading of the table keeps its own keys
        if (!ReferenceEquals(e.OriginalSource, sender) || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        IReadOnlyList<Weapon> weapons = view == WeaponView.Table ? Table.WeaponsInOrder : shown;
        if (weapons.Count == 0) return;
        int at = -1;
        for (int index = 0; index < weapons.Count && at < 0; index++)
            if (weapons[index].Descriptor == selection.Selected) at = index;
        int across = view == WeaponView.Table ? 1 : Math.Max(1, cardColumns);
        int? to = e.Key switch
        {
            Key.Left => at - 1,
            Key.Right => at + 1,
            Key.Up => at - across,
            Key.Down => at + across,
            Key.Home => 0,
            Key.End => weapons.Count - 1,
            Key.Enter or Key.Space or Key.Apps => at,
            _ => null,
        };
        if (to is not int wanted) return;
        e.Handled = true;
        // a step past the first or last row stays where it is
        if (at >= 0 && (wanted < 0 || wanted >= weapons.Count)) return;
        Weapon weapon = weapons[Math.Max(0, wanted)];
        // the menu of those selected; the first weapon is selected for it when none is
        if (e.Key == Key.Apps)
        {
            if (at < 0) Select(weapon);
            OpenMenu(weapon, (FrameworkElement)sender);
            return;
        }
        if (at >= 0 && e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None) selection.Toggle(weapon.Descriptor);
        else if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key is not (Key.Enter or Key.Space)) selection.SelectRange([.. weapons.Select(each => each.Descriptor)], weapon.Descriptor);
        else selection.Selected = weapon.Descriptor;
        ShowSelected();
        ScrollToSelected();
    }

    /// <summary>
    /// Shows the weapons of the units read, keeping the filters and the weapon selected when the source is the same.
    /// </summary>
    /// <param name="units">The units as the open mod makes them, with their weapons (<see cref="UnitCatalog.Weapons"/>).</param>
    /// <param name="sourceName">Where they come from: "WARNO", or a mod's name.</param>
    /// <param name="weaponActions">What the tab does with a weapon.</param>
    /// <param name="vanillaWeapons">The vanilla game's weapons, by descriptor: any other is modded.</param>
    public void Show(UnitCatalog units, string sourceName, IWeaponActions weaponActions, IReadOnlySet<string> vanillaWeapons)
    {
        filter.VanillaWeapons = vanillaWeapons;
        catalog = units;
        game = units.Game;
        actions = weaponActions;
        // another source has none of the weapons compared: its weapons are shown, not Compare with nothing in it
        if (view == WeaponView.Compare && !compared.Any(descriptor => AllWeapons.Any(weapon => weapon.Descriptor == descriptor))) view = listView;
        unitsByDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in units.Units) unitsByDescriptor.TryAdd(unit.Descriptor, unit);
        TraitIcon.Known = units.Traits ?? new Dictionary<string, WeaponTrait>();
        if (filtersOf != game)
        {
            filtersOf = game;
            SetFiltersOf(game);
        }
        TitleText.Text = Texts.Get("Weapons.Title", ("source", sourceName));
        SavedInText.Text = weaponActions.SavedInLine;
        // switched off, with the reason, for a game the Armory does not add weapons to yet
        string? noNewWeapons = weaponActions.WhyWeaponsCannotBeAdded;
        NewWeaponButton.IsEnabled = noNewWeapons is null;
        OffReason.SetText(NewWeaponButton, noNewWeapons);
        FillSideChoices();
        FillDamageChoice();
        ShowAll();
    }

    /// <summary>The Source list shows the main window's sources, as the Units sub-tab's list does.</summary>
    public void UseSources(SourceSelection shared)
    {
        SourceChoice.Selection = SourceRefresh.Selection = shared;
        SourceRefresh.MatchHeightOf(SourceChoice);
    }


    /// <summary>The chosen source's game, named in the tooltip of the switch that shows only modded weapons.</summary>
    public void ShowGame(string gameName) => OnlyModded.ToolTip = Texts.Get("Weapons.OnlyModded.Tip", ("game", gameName));

    /// <summary>
    /// What the Armory says while there are no weapons to show: no game found, choose a source, or why it could not be
    /// read. The weapons shown before are let go of.
    /// </summary>
    public void ShowMessage(string text)
    {
        catalog = null;
        CardsList.ItemsSource = null;
        CardsList.Visibility = Visibility.Collapsed;
        Table.Visibility = Visibility.Collapsed;
        CompareBox.Visibility = Visibility.Collapsed;
        Panes.Visibility = Visibility.Visible;
        KindTabs.Children.Clear();
        NationList.Children.Clear();
        PaneContent.Content = null;
        EmptyText.Text = text;
        EmptyText.Visibility = Visibility.Visible;
        CountText.Text = "";
    }

    /// <summary>The game the filters are of: they stay as they are while its weapons are shown.</summary>
    private GameTitle? filtersOf;

    /// <summary>
    /// The filters for a game's weapons, shown for the first time or in another's place: those kept for it
    /// (<see cref="KeptFilters"/>), or none. A nation or kind of damage it no longer has is left out, as it would hide
    /// every weapon; one of a mod's that is on counts.
    /// </summary>
    private void SetFiltersOf(GameTitle shownGame)
    {
        JsonObject kept = KeptFilters.Of(shownGame, KeptFilters.Weapons) ?? [];
        HashSet<string> nations = KeptFilters.NationsKnown(unitsByDescriptor.Values, shownGame);
        string side = KeptFilters.Text(kept, "side"), damage = KeptFilters.Text(kept, "damage");
        filter.Side = UnitNames.SidesOf(shownGame).Contains(side) ? side : "";
        filter.Nations.Clear();
        filter.Nations.UnionWith(KeptFilters.Texts(kept, "nations").Where(nations.Contains));
        filter.DamageFamily = AllWeapons.Any(weapon => weapon.DamageFamily == damage) ? damage : "";
        filter.Category = Enum.TryParse(KeptFilters.Text(kept, "type"), out WeaponCategory type) ? type : null;
        OnlyInUse.IsChecked = filter.OnlyInUse = KeptFilters.Flag(kept, "onlyInUse");
        OnlyModded.IsChecked = filter.OnlyModded = KeptFilters.Flag(kept, "onlyModded");
    }

    /// <summary>Keeps the filters as they are now, for the next start.</summary>
    public void KeepFilters()
    {
        if (catalog is null) return;
        KeptFilters.Keep(game, KeptFilters.Weapons, new JsonObject
        {
            ["side"] = filter.Side, ["nations"] = KeptFilters.Array(filter.Nations), ["damage"] = filter.DamageFamily, ["type"] = filter.Category?.ToString() ?? "",
            ["onlyInUse"] = filter.OnlyInUse, ["onlyModded"] = filter.OnlyModded,
        });
    }

    /// <summary>The weapons of the units shown; none before any are read.</summary>
    private IReadOnlyList<Weapon> AllWeapons => catalog?.Weapons ?? [];

    // ---- the filters ----

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (filling) return;
        filter.Text = SearchBox.Text;
        // Tuned for speed: the pane of the weapon selected is left as it is. Typing changes the weapons listed, not the
        // one selected, and building its pane again for every letter held the typing up. Keep it that way when tidying.
        ShowAll(keepPane: true);
    }

    private void OnlyInUseClicked(object sender, RoutedEventArgs e)
    {
        filter.OnlyInUse = OnlyInUse.IsChecked == true;
        ShowAll();
    }

    /// <summary>"Only modded weapons", as the Units sub-tab's "Only modded units": those vanilla WARNO doesn't have.</summary>
    private void OnlyModdedClicked(object sender, RoutedEventArgs e)
    {
        filter.OnlyModded = OnlyModded.IsChecked == true;
        ShowAll();
    }

    /// <summary>Both, and each side by its name, as buttons that stay pressed, as on the Units sub-tab.</summary>
    private void FillSideChoices()
    {
        SideChoices.Children.Clear();
        foreach (string side in new[] { "" }.Concat(UnitNames.SidesOf(game)))
        {
            var button = new ToggleButton
            {
                Content = side == "" ? Texts.Get("Units.BothSides") : UnitNames.Side(side), IsChecked = filter.Side == side,
                Style = (Style)FindResource("PressedToggle"), Margin = new Thickness(SideChoices.Children.Count == 0 ? 0 : -1, 0, 0, 0),
                ToolTip = side == "" ? Texts.Get("Weapons.BothSides.Tip") : Texts.Get("Weapons.Side.Tip", ("side", UnitNames.Side(side))),
            };
            button.Click += (_, _) =>
            {
                filter.Side = side;
                FillSideChoices();
                ShowAll();
            };
            SideChoices.Children.Add(button);
        }
    }

    /// <summary>Every kind of damage the weapons have, by name, after "All damage types".</summary>
    private void FillDamageChoice()
    {
        filling = true;
        DamageChoice.Items.Clear();
        DamageChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Weapons.AllDamage"), Tag = "" });
        foreach (string family in AllWeapons.Select(weapon => weapon.DamageFamily).Where(family => family != "").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var item = new ComboBoxItem { Content = family.Replace('_', ' ').ToUpperInvariant(), Tag = family };
            DamageChoice.Items.Add(item);
            if (family == filter.DamageFamily) DamageChoice.SelectedItem = item;
        }
        if (DamageChoice.SelectedItem is null) DamageChoice.SelectedIndex = 0;
        filling = false;
    }

    /// <summary>Whether the lists are being filled, so their choices made in code are not taken as the user's.</summary>
    private bool filling;

    private void DamageChosen(object sender, SelectionChangedEventArgs e)
    {
        if (filling) return;
        filter.DamageFamily = (DamageChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        ShowAll();
    }

    /// <summary>
    /// The nations of the units that carry the weapons, under their side's name, each with a tick and how many weapons
    /// its units carry with the other filters.
    /// </summary>
    private void FillNationList()
    {
        NationList.Children.Clear();
        if (catalog is null) return;
        Dictionary<string, int> counts = filter.NationCounts(AllWeapons, unitsByDescriptor);
        IReadOnlyList<string> sides = UnitNames.SidesOf(game);
        foreach (string side in sides.Where(side => filter.Side == "" || filter.Side == side))
        {
            NationList.Children.Add(SideHeading(side, side == sides[0]));
            IEnumerable<string> nations = catalog.Units.Where(unit => unit.Side == side).Select(unit => unit.Nation).Distinct()
                .OrderBy(UnitNames.Nation, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
            foreach (string nation in nations) NationList.Children.Add(NationRow(nation, counts.GetValueOrDefault(nation)));
        }
    }

    /// <summary>A side's heading, bold on the panel colour with the side's stripe, as on the Units sub-tab.</summary>
    private static Bevel SideHeading(string side, bool firstSide)
    {
        var stripe = new System.Windows.Shapes.Rectangle { Width = 3, Margin = new Thickness(0, 0, 6, 0) };
        stripe.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, firstSide ? "side-a" : "side-b");
        var name = new TextBlock { Text = UnitNames.Side(side), FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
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
        DockPanel.SetDock(tick, Dock.Left);
        var name = new TextBlock { Text = UnitNames.Nation(nation), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var row = new Bevel
        {
            Child = new DockPanel { Children = { tick, countText, name } }, Padding = new Thickness(8, 3, 8, 3), Edges = new Thickness(0, 0, 0, 1),
            Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = Texts.Get("Weapons.Nation.Tip", ("nation", UnitNames.Nation(nation))),
        };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.MouseEnter += (_, _) => row.SetResourceReference(Bevel.BackgroundProperty, "sel");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        void Tick()
        {
            if (!filter.Nations.Remove(nation)) filter.Nations.Add(nation);
            ShowAll();
        }
        row.MouseLeftButtonUp += (_, _) => Tick();
        // Tab, the arrows and Space tick nations as clicks do
        KeyPick.Make(row, Tick, "nation:" + nation);
        System.Windows.Automation.AutomationProperties.SetName(row, UnitNames.Nation(nation));
        return row;
    }

    /// <summary>ALL, then each category, each with how many weapons it would show with the other filters.</summary>
    private void FillKindTabs()
    {
        KindTabs.Children.Clear();
        Dictionary<WeaponCategory, int> counts = filter.CategoryCounts(AllWeapons, unitsByDescriptor);
        KindTabs.Children.Add(KindTab(null, Texts.Get("Units.Factory.All.Short"), Texts.Get("Weapons.AllKinds"), counts.Values.Sum()));
        foreach (WeaponCategory category in Enum.GetValues<WeaponCategory>())
            KindTabs.Children.Add(KindTab(category, WeaponNames.CategoryTab(category), WeaponNames.CategoryHeading(category), counts.GetValueOrDefault(category)));
    }

    private ToggleButton KindTab(WeaponCategory? category, string shortName, string name, int count)
    {
        var countText = new System.Windows.Documents.Run(" " + Texts.Number(count)) { FontWeight = FontWeights.Normal, FontSize = 11 };
        countText.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "muted");
        var label = new TextBlock { Inlines = { new System.Windows.Documents.Run(shortName), countText } };
        var tab = new ToggleButton { Content = label, Style = (Style)FindResource("FactoryTab"), IsChecked = filter.Category == category, ToolTip = name };
        tab.Click += (_, _) =>
        {
            filter.Category = category;
            ShowAll();
        };
        return tab;
    }

    // ---- the views ----

    private void NewWeaponClicked(object sender, RoutedEventArgs e) => actions?.NewWeapon();

    private void ViewClicked(object sender, RoutedEventArgs e) =>
        ShowView(sender == TableButton ? WeaponView.Table : sender == CompareButton ? WeaponView.Compare : WeaponView.Cards);

    /// <summary>Shows a view, remembered for next time.</summary>
    private void ShowView(WeaponView shownView)
    {
        view = shownView;
        if (view != WeaponView.Compare)
        {
            listView = view;
            AppData.Current.State["weaponView"] = view.ToString();
            AppData.Current.SaveState();
        }
        ShowAll();
    }

    /// <summary>Shows everything again: the lists' counts, the weapons the filters leave, and the Weapon pane.</summary>
    /// <param name="keepPane">Whether the pane of the weapon selected is left as it is, when only the filters changed.</param>
    private void ShowAll(bool keepPane = false)
    {
        if (catalog is null) return;
        // as on the Units sub-tab: a nation that is gone goes with its tick
        if (filter.Nations.Count > 0) filter.Nations.IntersectWith(KeptFilters.NationsKnown(catalog.Units, game));
        FillNationList();
        FillKindTabs();
        shown = filter.Apply(AllWeapons, unitsByDescriptor);
        bool scrollToSelected = false;
        if (selectWhenShown is not null && AllWeapons.FirstOrDefault(weapon => weapon.Descriptor == selectWhenShown) is Weapon wanted)
        {
            selection.Selected = selectWhenShown;
            selectWhenShown = null;
            if (revealWanted && !shown.Contains(wanted)) ShowOnly(wanted);
            scrollToSelected = revealWanted;
            revealWanted = false;
        }
        KeepFilters();
        string? inPane = selection.Selected;
        LetGoOfWeaponsGone();
        if (selection.Selected != inPane) keepPane = false;
        CardsButton.IsChecked = view == WeaponView.Cards;
        TableButton.IsChecked = view == WeaponView.Table;
        CompareButton.IsChecked = view == WeaponView.Compare;
        // Compare takes the place of the weapons and the pane, as on the Units sub-tab
        bool compare = view == WeaponView.Compare;
        CompareBox.Visibility = compare ? Visibility.Visible : Visibility.Collapsed;
        Panes.Visibility = compare ? Visibility.Collapsed : Visibility.Visible;
        ShowZoom();
        if (compare)
        {
            ShowCompare();
            CountText.Text = Texts.CountWide("Weapons.Compared", compared.Count);
            FootnoteText.Text = Texts.Get("Weapons.Footnote");
            return;
        }
        CardsList.Visibility = view == WeaponView.Cards && shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Table.Visibility = view == WeaponView.Table && shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = Texts.Get("Weapons.NoneShown");
        if (view == WeaponView.Table) Table.Show(shown, selection.IsSelected);
        else ShowCards();
        CountText.Text = Texts.CountWide("Weapons.Shown", shown.Count);
        FootnoteText.Text = Texts.Get(view == WeaponView.Table ? "Weapons.Footnote.Table" : "Weapons.Footnote");
        if (!keepPane || PaneContent.Content is null) ShowPane();
        // once the list is laid out, so its rows' places are known
        if (scrollToSelected) Dispatcher.BeginInvoke(ScrollToSelected, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Lets go of the weapons selected that are no longer read (a copy taken out of the mod) and, with several selected,
    /// of those the filters hide, so their menu never acts on any out of sight.
    /// </summary>
    private void LetGoOfWeaponsGone()
    {
        if (selection.All.Count == 0) return;
        HashSet<string> read = [.. AllWeapons.Select(weapon => weapon.Descriptor)];
        if (!selection.All.All(read.Contains)) selection.Renew(descriptor => read.Contains(descriptor) ? descriptor : null);
        if (selection.All.Count > 1) selection.KeepOnly([.. shown.Select(weapon => weapon.Descriptor)]);
    }

    /// <summary>
    /// The filters set so a weapon asked for shows: its category's tab, and every other filter off (the search, the
    /// side, the nations, the damage and the toggles), as the filters hid it.
    /// </summary>
    private void ShowOnly(Weapon weapon)
    {
        filling = true;
        filter.Text = "";
        SearchBox.Text = "";
        filter.Side = "";
        filter.Nations.Clear();
        filter.DamageFamily = "";
        filter.OnlyInUse = false;
        filter.OnlyModded = false;
        OnlyInUse.IsChecked = false;
        OnlyModded.IsChecked = false;
        filter.Category = weapon.Category;
        filling = false;
        FillSideChoices();
        FillDamageChoice();
        FillNationList();
        FillKindTabs();
        shown = filter.Apply(AllWeapons, unitsByDescriptor);
    }

    /// <summary>The weapon selected brought into view: its row of cards, or its row of the table.</summary>
    private void ScrollToSelected()
    {
        if (selection.Selected is not string selected) return;
        if (view == WeaponView.Table)
        {
            Table.BringIntoView(selected);
            return;
        }
        int at = shown.FindIndex(weapon => weapon.Descriptor == selected);
        if (at >= 0 && VisualsIn<LinesPanel>(CardsList).FirstOrDefault() is LinesPanel rows)
            rows.BringIndexIntoViewPublic(at / Math.Max(1, cardColumns));
    }

    /// <summary>
    /// The Cards view: the weapons shown in rows of as many cards as fit across, each card an equal share of the
    /// width, as the units' tiles are.
    /// </summary>
    private void ShowCards()
    {
        WeaponCardRowView.IsSelected = selection.IsSelected;
        cardColumns = WeaponCardRowView.ColumnsFor(CardsRoom());
        var rows = new List<WeaponCardRow>();
        for (int start = 0; start < shown.Count; start += cardColumns)
            rows.Add(new WeaponCardRow([.. shown.Skip(start).Take(cardColumns)], cardColumns, IsLast: start + cardColumns >= shown.Count));
        LinesPanel.Show(CardsList, rows, (one, other) => one.Columns == other.Columns && one.IsLast == other.IsLast);
    }

    /// <summary>The width the cards have across, beside the scrollbar, in their own units: less when zoomed in.</summary>
    private double CardsRoom() => (CardsList.ActualWidth - SystemParameters.VerticalScrollBarWidth) / ScaleOf(WeaponView.Cards);

    /// <summary>The rows are made again when a different number of cards fits across.</summary>
    private void CardsListResized(object sender, SizeChangedEventArgs e)
    {
        if (view != WeaponView.Cards || WeaponCardRowView.ColumnsFor(CardsRoom()) == cardColumns) return;
        ShowCards();
    }

    /// <summary>A click on a card selects its weapon (see <see cref="Clicked"/>).</summary>
    private void CardsClicked(object sender, MouseButtonEventArgs e)
    {
        if (CardAt(e.OriginalSource) is not { Weapon: Weapon weapon }) return;
        // the list takes the keys, so the arrow keys go on from the card clicked
        CardsList.Focus();
        Clicked(weapon);
    }

    /// <summary>A right-click on a card opens its weapon's menu (see <see cref="RightClicked"/>).</summary>
    private void CardsRightClicked(object sender, MouseButtonEventArgs e)
    {
        if (CardAt(e.OriginalSource) is not { Weapon: Weapon weapon } card) return;
        e.Handled = true;
        RightClicked(weapon, card);
    }

    /// <summary>
    /// A click on a weapon's card or row, as on a unit's: it alone is selected; Ctrl+Click adds it to those selected, or
    /// takes it away; Shift+Click selects every weapon from the one clicked last to it.
    /// </summary>
    private void Clicked(Weapon weapon)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) selection.Toggle(weapon.Descriptor);
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) selection.SelectRange(InOrder(), weapon.Descriptor);
        else selection.Selected = weapon.Descriptor;
        ShowSelected();
    }

    /// <summary>
    /// A right-click on a weapon's card or row: its menu, and it is selected. On one of several selected, all of them stay
    /// selected, and the menu is for them all.
    /// </summary>
    private void RightClicked(Weapon weapon, FrameworkElement at)
    {
        // the menu first: selecting builds the Weapon pane, which takes a while for a weapon many units carry, and a menu
        // opened after it showed in the screen's corner until the pane was done
        OpenMenu(weapon, at);
        if (!IsOneOfSeveral(weapon)) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => Select(weapon));
    }

    /// <summary>Whether a weapon is one of several selected.</summary>
    private bool IsOneOfSeveral(Weapon weapon) => selection.All.Count > 1 && selection.IsSelected(weapon.Descriptor);

    /// <summary>The weapons shown, by descriptor, in the order they are on screen, for Shift+Click and Ctrl+A.</summary>
    private IReadOnlyList<string> InOrder() => [.. (view == WeaponView.Table ? Table.WeaponsInOrder : shown).Select(weapon => weapon.Descriptor)];

    /// <summary>Ctrl+A on the sub-tab: selects every weapon shown, the one clicked last staying in the Weapon pane. Nothing on Compare.</summary>
    /// <returns>Whether there was anything to select.</returns>
    public bool SelectAllShown()
    {
        if (catalog is null || view == WeaponView.Compare || shown.Count == 0) return false;
        selection.SelectAll(InOrder());
        ShowSelected();
        return true;
    }

    /// <summary>The card an element clicked is on; null for none.</summary>
    private static WeaponCard? CardAt(object clicked)
    {
        // what was clicked can be a piece of a text, which is not a Visual
        for (DependencyObject? at = clicked as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is WeaponCard card) return card;
        return null;
    }

    /// <summary>Selects a weapon alone: its card or row shows selected, and the Weapon pane shows it.</summary>
    private void Select(Weapon weapon)
    {
        selection.Selected = weapon.Descriptor;
        ShowSelected();
    }

    /// <summary>Shows which weapons are selected now, and the one clicked last in the Weapon pane.</summary>
    private void ShowSelected()
    {
        // only the cards or rows on screen are drawn again, in place: making the list again moved it under the mouse
        if (view == WeaponView.Table) Table.ShowSelected(selection.IsSelected);
        else ShowSelectedCards();
        ShowPane();
    }

    /// <summary>The cards on screen drawn again, those selected sunk; the list itself stays as it is.</summary>
    private void ShowSelectedCards()
    {
        WeaponCardRowView.IsSelected = selection.IsSelected;
        foreach (WeaponCard card in VisualsIn<WeaponCard>(CardsList))
            if (card.Weapon is Weapon shownWeapon) card.Show(shownWeapon, selection.IsSelected(shownWeapon.Descriptor));
    }

    /// <summary>Every element of a type drawn inside another.</summary>
    internal static IEnumerable<T> VisualsIn<T>(DependencyObject inside) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(inside, i);
            if (child is T found) yield return found;
            foreach (T deeper in VisualsIn<T>(child)) yield return deeper;
        }
    }

    private void ShowPane()
    {
        if (actions is null) return;
        Weapon? weapon = selection.Selected is not string selected ? null : AllWeapons.FirstOrDefault(each => each.Descriptor == selected);
        PaneContent.Content = WeaponPane.Build(weapon, unitsByDescriptor, actions, Compare);
    }

    /// <summary>The weapons selected, in the weapons' order.</summary>
    private List<Weapon> SelectedWeapons() => [.. AllWeapons.Where(weapon => selection.IsSelected(weapon.Descriptor))];

    /// <summary>The Delete key, outside a box: the weapons selected are deleted, or their changes taken back, once asked.</summary>
    private void DeleteKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || !KeyboardHelp.NoneOrShift() || actions is null || view == WeaponView.Compare) return;
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem) return;
        List<Weapon> weapons = SelectedWeapons();
        if (weapons.Count == 0) return;
        e.Handled = true;
        _ = KeyboardHelp.AskFromList(() => actions.DeleteWeapons(weapons));
    }

    /// <summary>A weapon just made, by descriptor, to select once the weapons shown have it.</summary>
    private string? selectWhenShown;

    /// <summary>
    /// Selects a weapon as soon as it is shown: a copy just made appears once the mod's weapons are worked out again,
    /// and is then selected, so the user can change it straight away.
    /// </summary>
    public void SelectWhenShown(string descriptor) => selectWhenShown = descriptor;

    /// <summary>Whether the weapon to select is also to be shown when the filters hide it, and brought into view.</summary>
    private bool revealWanted;

    /// <summary>
    /// "Show in Weapons", from a unit's weapons: the weapon selected as soon as it is shown, with the filters set so it
    /// shows, and brought into view.
    /// </summary>
    public void Reveal(string descriptor)
    {
        selectWhenShown = descriptor;
        revealWanted = true;
        if (catalog is not null) ShowAll();
    }

    // ---- for the workbench's checks ----

    /// <summary>The weapons the filters leave now.</summary>
    internal IReadOnlyList<Weapon> ShownNow => shown;

    /// <summary>The weapon selected now; null for none.</summary>
    internal Weapon? SelectedWeaponNow => AllWeapons.FirstOrDefault(weapon => weapon.Descriptor == selection.Selected);

    /// <summary>Selects a weapon, as a click on it does.</summary>
    internal void SelectNow(Weapon weapon) => Select(weapon);

    /// <summary>Chooses a category's tab; null for ALL.</summary>
    internal void ChooseCategoryNow(WeaponCategory? category)
    {
        filter.Category = category;
        ShowAll();
    }

    /// <summary>Shows the Cards view, or the Table view.</summary>
    internal void ShowTableNow(bool table) => ShowView(table ? WeaponView.Table : WeaponView.Cards);

    /// <summary>Adds weapons to Compare, which is shown.</summary>
    internal void CompareNow(IEnumerable<Weapon> weapons)
    {
        foreach (Weapon weapon in weapons) Compare(weapon);
    }

    /// <summary>The cards on Compare, the pinned weapon's first.</summary>
    internal IEnumerable<WeaponCompareCard> CompareCardsNow => CompareList.Children.OfType<WeaponCompareCard>();
}
