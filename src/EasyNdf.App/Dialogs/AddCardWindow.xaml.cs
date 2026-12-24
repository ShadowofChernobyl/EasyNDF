using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Game;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// Add a Card, opened from the + at the end of a battlegroup's row, laid out as the New Unit window's first step: the
/// division's units, filtered by side, nations, role, the text typed and the type tabs (the row's type at first), as the
/// Armory's tiles (Cards) or as rows (Table), the view kept for next time. A click picks a unit; at the right, its
/// veterancy levels (as marks with the units in a card at each) and, for a unit that rides in one, its transport. Add
/// (or Enter, or a double-click) adds the card, and the window stays open for the next. A unit the battlegroup already
/// has as many cards of as the division allows is dim and cannot be picked. Close, ×, Esc or a click outside closes it.
/// </summary>
public partial class AddCardWindow : UserControl
{
    private IReadOnlyDictionary<string, Unit> units = new Dictionary<string, Unit>();
    private IBattlegroupEditing? editing;
    private Func<Unit, bool> isFirstSide = _ => true;
    private GameTitle game = GameTitle.Warno;

    /// <summary>The division as it is now: read again after each card added, for the counts.</summary>
    private Func<Division?> division = () => null;

    /// <summary>The division's units, each once, as the filters see them.</summary>
    private List<Unit> divisionUnits = [];

    private readonly UnitFilter filter = new();
    private bool fillingLists;

    /// <summary>The unit picked, as the tiles show their selection.</summary>
    private readonly UnitSelection pickedTile = new();

    /// <summary>Whether the units show as tiles rather than as rows; kept from one opening to the next.</summary>
    private bool showsCards = (string?)AppData.Current.State["addCardView"] == "cards";

    // the card being picked: its unit (null until one is), level and transport
    private DivisionUnit? picked;
    private int pickedLevel;
    private string? pickedTransport;

    /// <summary>How many tiles across the Cards view was last made with.</summary>
    private int cardColumns;

    /// <summary>Raised when the unit picked changes, for the Table view's rows to show it.</summary>
    private event Action? PickChanged;

    /// <summary>Builds the window, closed.</summary>
    public AddCardWindow()
    {
        InitializeComponent();
        // a double-click adds the unit picked by its first click: heard by the list, as picking draws it again
        UnitList.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.ClickCount == 2) AddPicked();
        }), handledEventsToo: true);
    }

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>Opens the window on a division's units, the row's type chosen and nothing picked.</summary>
    /// <param name="type">The row's type, such as "Tanks": its tab is chosen at first.</param>
    /// <param name="division">The division as it is now, read again after each card added.</param>
    /// <param name="units">The source's units by descriptor.</param>
    /// <param name="isFirstSide">Whether a unit is on the game's first side, for its nation's mark.</param>
    /// <param name="game">The game, for its sides and types.</param>
    /// <param name="editing">What adds the card, in the open mod.</param>
    public void Open(string type, Func<Division?> division, IReadOnlyDictionary<string, Unit> units, Func<Unit, bool> isFirstSide, GameTitle game,
        IBattlegroupEditing editing)
    {
        isFullSize = false;
        this.division = division;
        this.units = units;
        this.isFirstSide = isFirstSide;
        this.game = game;
        this.editing = editing;
        Division? now = division();
        divisionUnits = (now?.Units ?? []).Select(rule => units.GetValueOrDefault(rule.Unit)).OfType<Unit>().DistinctBy(unit => unit.Descriptor).ToList();
        DivisionText.Text = now?.Name ?? "";
        picked = null;
        pickedTile.Selected = null;
        fillingLists = true;
        SearchBox.Text = "";
        filter.Text = "";
        filter.Side = "";
        filter.Nations.Clear();
        filter.Role = "";
        filter.Factory = type;
        FillRoleFilter();
        fillingLists = false;
        Visibility = Visibility.Visible;
        FitSize();
        FillAll();
        Dispatcher.BeginInvoke(() => SearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Closes the window, letting go of its tiles, which hold the units' pictures.</summary>
    private void Close()
    {
        Visibility = Visibility.Collapsed;
        UnitList.ItemsSource = null;
        PickedPanel.Children.Clear();
        divisionUnits = [];
        editing = null;
    }

    // ---- the filters ----

    /// <summary>The filters, the units and the unit picked, as the filters leave them.</summary>
    private void FillAll()
    {
        FillSideChoices();
        FillNationList();
        FillFactoryTabs();
        ShowList();
        ShowPicked();
    }

    /// <summary>"All roles", then the roles the division's units have, by name.</summary>
    private void FillRoleFilter()
    {
        RoleFilter.Items.Clear();
        RoleFilter.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.AllRoles"), Tag = "" });
        foreach ((string code, string name) in divisionUnits.Where(unit => unit.Role != "").GroupBy(unit => unit.Role)
                     .Select(group => (group.Key, UnitNames.RoleOf(group.First()))).OrderBy(role => role.Item2, StringComparer.Create(Texts.Catalog.Culture, true)))
            RoleFilter.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        RoleFilter.SelectedIndex = 0;
    }

    /// <summary>Both, and each side, as buttons that stay pressed.</summary>
    private void FillSideChoices()
    {
        SideChoices.Children.Clear();
        foreach (string choice in new[] { "" }.Concat(UnitNames.SidesOf(game)))
        {
            var button = new ToggleButton
            {
                Content = choice == "" ? Texts.Get("Units.BothSides") : UnitNames.Side(choice), IsChecked = filter.Side == choice,
                Style = (Style)FindResource("PressedToggle"), Margin = new Thickness(SideChoices.Children.Count == 0 ? 0 : -1, 0, 0, 0),
            };
            button.Click += (_, _) =>
            {
                filter.Side = choice;
                FillAll();
            };
            SideChoices.Children.Add(button);
        }
    }

    /// <summary>The division's nations on the side chosen, each with its tick, mark, name and how many of its units show.</summary>
    private void FillNationList()
    {
        NationList.Children.Clear();
        foreach (string side in UnitNames.SidesOf(game).Where(side => filter.Side == "" || filter.Side == side))
        {
            Dictionary<string, int> counts = filter.NationCounts(divisionUnits, side);
            IEnumerable<string> nations = divisionUnits.Where(unit => unit.Side == side).Select(unit => unit.Nation).Distinct()
                .OrderBy(UnitNames.Nation, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
            foreach (string nation in nations) NationList.Children.Add(NationRow(nation, side, counts.GetValueOrDefault(nation)));
        }
    }

    /// <summary>A nation's row: its tick, mark, name and count; a click ticks or unticks it.</summary>
    private Bevel NationRow(string nation, string side, int count)
    {
        var tick = new CheckBox { Style = (Style)FindResource("Tick"), IsChecked = filter.Nations.Contains(nation), IsHitTestVisible = false, Margin = new Thickness(0, 0, 6, 0) };
        var mark = new NationMark(nation, side == UnitNames.SidesOf(game)[0]) { Margin = new Thickness(0, 0, 6, 0) };
        var countText = new TextBlock { Text = Texts.Number(count), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        countText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var name = new TextBlock { Text = UnitNames.Nation(nation), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(tick, Dock.Left);
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(countText, Dock.Right);
        var row = new Bevel { Child = new DockPanel { Children = { tick, mark, countText, name } }, Padding = new Thickness(8, 3, 8, 3), Edges = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.MouseEnter += (_, _) => row.SetResourceReference(Bevel.BackgroundProperty, "sel");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        void Tick()
        {
            if (!filter.Nations.Remove(nation)) filter.Nations.Add(nation);
            FillAll();
        }
        row.MouseLeftButtonUp += (_, _) => Tick();
        KeyPick.Make(row, Tick, "cardnation:" + side + nation);
        System.Windows.Automation.AutomationProperties.SetName(row, UnitNames.Nation(nation));
        return row;
    }

    /// <summary>The type tabs, as the Armory's: ALL, then each type of the game, each with how many of the division's units it would show.</summary>
    private void FillFactoryTabs()
    {
        FactoryTabs.Children.Clear();
        Dictionary<string, int> counts = filter.FactoryCounts(divisionUnits);
        FactoryTabs.Children.Add(FactoryTab("", Texts.Get("Units.Factory.All.Short"), Texts.Get("Units.Factory.All"), counts.Values.Sum()));
        foreach (string factory in UnitNames.FactoriesOf(game, divisionUnits))
            FactoryTabs.Children.Add(FactoryTab(factory, UnitNames.FactoryShort(factory), UnitNames.Factory(factory), counts.GetValueOrDefault(factory)));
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
            FillAll();
        };
        return tab;
    }

    private void RoleFilterChosen(object sender, SelectionChangedEventArgs e)
    {
        if (fillingLists) return;
        filter.Role = (RoleFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        FillAll();
    }

    /// <summary>Waits for a pause in the typing before the units are found, as the Armory's Find does.</summary>
    private readonly System.Windows.Threading.DispatcherTimer searchPause = new() { Interval = TimeSpan.FromMilliseconds(160) };

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (searchPause.Tag is null)
        {
            searchPause.Tag = true;
            searchPause.Tick += (_, _) =>
            {
                searchPause.Stop();
                if (filter.Text == SearchBox.Text.Trim()) return;
                filter.Text = SearchBox.Text.Trim();
                FillAll();
            };
        }
        searchPause.Stop();
        if (fillingLists) return;
        searchPause.Start();
    }

    /// <summary>Cards or Table clicked: the units are shown that way, and are the next time the window opens.</summary>
    private void ViewClicked(object sender, RoutedEventArgs e)
    {
        showsCards = ReferenceEquals(sender, CardsViewButton);
        AppData.Current.State["addCardView"] = showsCards ? "cards" : "table";
        AppData.Current.SaveState();
        ShowList();
    }

    /// <summary>The list was resized: in the Cards view, the tiles are laid out again when a different number fits across.</summary>
    private void ListResized(object sender, SizeChangedEventArgs e)
    {
        if (showsCards && IsOpen && CardRowView.ColumnsFor(TilesWidth) != cardColumns) ShowList();
    }

    /// <summary>The room for tiles: the list's width beside its scrollbar, which takes 14 pixels when it shows.</summary>
    private double TilesWidth => Math.Max(0, UnitList.ActualWidth - 14 - CardRowView.Gap);

    /// <summary>The rows of tiles as ready pictures, for a smooth scroll.</summary>
    private readonly Controls.KeptPictures rowPictures = new();

    /// <summary>The list's scroller, from its template.</summary>
    private ScrollViewer? Scroller => UnitList.Template?.FindName("Scroller", UnitList) as ScrollViewer;

    // ---- the list ----

    /// <summary>
    /// The division's units that pass the filters, type by type in the tabs' order and in the game's order within a
    /// type, as tiles or rows, each with the cards of it the battlegroup has now.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: only the lines in view are made (a division may have thousands of units), and picking a unit
    /// does not make the list again: the tiles follow the selection and the rows <see cref="PickChanged"/>. Keep it
    /// that way when tidying.
    /// </remarks>
    private void ShowList()
    {
        CardsViewButton.IsChecked = showsCards;
        TableViewButton.IsChecked = !showsCards;
        Division? now = division();
        AddButton.IsEnabled = picked is not null;
        if (now is null)
        {
            UnitList.ItemsSource = null;
            return;
        }
        IReadOnlyList<BattlegroupCard> cards = now.Battlegroup?.Cards ?? [];
        Dictionary<string, int> cardsOf = cards.GroupBy(card => card.Unit).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var shown = new HashSet<string>(filter.Apply(divisionUnits).Select(unit => unit.Descriptor), StringComparer.Ordinal);
        var rules = now.Units.Where(rule => shown.Contains(rule.Unit)).DistinctBy(rule => rule.Unit).ToList();
        List<string> order = [.. UnitNames.FactoriesOf(game, divisionUnits)];
        List<DivisionUnit> matching = rules.GroupBy(rule => units[rule.Unit].Factory)
            .OrderBy(group => order.IndexOf(group.Key) is int at and >= 0 ? at : int.MaxValue)
            .SelectMany(group => UnitGameOrder.Sort(group, rule => units[rule.Unit], units)).ToList();
        CountText.Text = Texts.CountWide("Units.New.Models", matching.Count);
        // the list stays where it was scrolled to when it is made again, as after a card is added
        double offset = Scroller?.VerticalOffset ?? 0;
        var lines = new List<AddCardLine>();
        if (matching.Count == 0)
        {
            lines.Add(new AddCardLine(() =>
            {
                // the division has none of the type at all, or none the filters leave
                bool noneOfType = filter.Factory != "" && !divisionUnits.Any(unit => unit.Factory == filter.Factory);
                string text = noneOfType ? Texts.Get("Divisions.Battlegroup.AddCard.None", ("division", now.Name)) : Texts.Get("Units.NoneMatch");
                var none = new TextBlock { Text = text, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
                none.SetResourceReference(TextBlock.ForegroundProperty, "muted");
                return none;
            }));
        }
        else if (showsCards)
        {
            cardColumns = Math.Max(1, CardRowView.ColumnsFor(TilesWidth));
            for (int at = 0; at < matching.Count; at += cardColumns)
            {
                List<DivisionUnit> row = matching.GetRange(at, Math.Min(cardColumns, matching.Count - at));
                bool first = at == 0;
                int columns = cardColumns;
                lines.Add(new AddCardLine(() =>
                {
                    // as many columns on every line, so a short last line keeps the tiles' width
                    var tiles = new UniformGrid { Columns = columns, Rows = 1, Margin = new Thickness(CardRowView.Gap / 2, first ? CardRowView.Gap / 2 : 0, CardRowView.Gap / 2, 0) };
                    foreach (DivisionUnit rule in row) tiles.Children.Add(Tile(rule, cardsOf.GetValueOrDefault(rule.Unit)));
                    rowPictures.KeepRow(tiles);
                    return tiles;
                }));
            }
        }
        else
        {
            foreach (DivisionUnit rule in matching) lines.Add(new AddCardLine(() => Row(rule, cardsOf.GetValueOrDefault(rule.Unit))));
        }
        UnitList.ItemsSource = lines;
        if (offset > 0) Dispatcher.BeginInvoke(() => Scroller?.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>How many cards of a unit the battlegroup has.</summary>
    private static int CardsOf(IReadOnlyList<BattlegroupCard> cards, DivisionUnit rule) => cards.Count(card => card.Unit == rule.Unit);

    /// <summary>
    /// A unit as the Armory's tile, sunk while picked, with its cards in the battlegroup of how many the division allows
    /// before its name; dim when it has as many as allowed.
    /// </summary>
    private FrameworkElement Tile(DivisionUnit rule, int cardsNow)
    {
        Unit unit = units[rule.Unit];
        var tile = new UnitTile(unit, isFirstSide(unit), pickedTile) { Margin = new Thickness(CardRowView.Gap / 2) };
        tile.ShowCards(Texts.Number(cardsNow) + "/" + Texts.Number(rule.Cards), DivisionNames.UnitsPerCard(rule),
            CardsTip(unit, cardsNow, rule), Texts.Get("Divisions.Card.UnitsPerCard.Tip", ("units", DivisionNames.UnitsPerCard(rule))));
        MakePickable(tile, rule, cardsNow);
        return tile;
    }

    /// <summary>
    /// A unit's row, as in the Add Units window: its picture and nation's mark, then its name and, dim under it, its
    /// cost and how many cards the battlegroup has of how many the division allows. Picked, the row is on the hover colour.
    /// </summary>
    private FrameworkElement Row(DivisionUnit rule, int cardsNow)
    {
        Unit unit = units[rule.Unit];
        var name = new TextBlock { Text = unit.Name, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock { Text = CardsTip(unit, cardsNow, rule), FontSize = 11 };
        detail.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { name, detail } };
        var picture = new UnitPicture { Source = unit.PictureSource, Factory = unit.Factory, Width = 54 };
        var mark = new NationMark(unit.Nation, isFirstSide(unit)) { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(picture, Dock.Left);
        DockPanel.SetDock(mark, Dock.Left);
        var row = new Bevel { Child = new DockPanel { Children = { picture, mark, words } }, Padding = new Thickness(6, 2, 6, 2), Edges = new Thickness(0, 0, 0, 1) };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        bool isFull = cardsNow >= rule.Cards;
        // the hover colour while picked, the selection colour under the mouse, else none
        void ShowState()
        {
            if (picked?.Unit == rule.Unit) row.SetResourceReference(Bevel.BackgroundProperty, "hover");
            else if (row.IsMouseOver && !isFull) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else row.Background = Brushes.Transparent;
        }
        ShowState();
        row.MouseEnter += (_, _) => ShowState();
        row.MouseLeave += (_, _) => ShowState();
        row.Loaded += (_, _) => { PickChanged -= ShowState; PickChanged += ShowState; ShowState(); };
        row.Unloaded += (_, _) => PickChanged -= ShowState;
        MakePickable(row, rule, cardsNow);
        return row;
    }

    /// <summary>"275 pts · 3 of 6 cards": the unit's cost, and its cards in the battlegroup of how many the division allows.</summary>
    private static string CardsTip(Unit unit, int cardsNow, DivisionUnit rule) =>
        Texts.Get("Divisions.Battlegroup.AddCard.Units", ("cost", UnitNumbers.Of(unit.Cost)), ("cards", Texts.Number(cardsNow)), ("allowed", Texts.Number(rule.Cards)));

    /// <summary>
    /// A click on a tile or row picks its unit; a unit with as many cards as the division allows is dim, and says so
    /// rather than being picked.
    /// </summary>
    private void MakePickable(FrameworkElement element, DivisionUnit rule, int cardsNow)
    {
        if (cardsNow >= rule.Cards)
        {
            element.Opacity = 0.45;
            element.ToolTip = Texts.Get("Divisions.Battlegroup.AddCard.Full");
            element.Cursor = Cursors.Arrow;
            return;
        }
        element.Cursor = Cursors.Hand;
        element.MouseLeftButtonUp += (_, _) => Pick(rule);
        // Tab and the arrows reach the units, Space picks one as a click does; Enter then adds it (see KeyPressed)
        KeyPick.Make(element, () => Pick(rule), "card:" + rule.Unit);
        System.Windows.Automation.AutomationProperties.SetName(element, units[rule.Unit].Name);
    }

    // ---- the unit picked: its veterancy and transport ----

    /// <summary>
    /// At the right, the unit picked: its picture larger, its name, nation and role, its cost and cards, then its
    /// veterancy levels (each its mark and the units in a card at it, the one chosen pressed, a level the division does
    /// not offer dim), then its transport, for a unit that rides in one.
    /// </summary>
    private void ShowPicked()
    {
        PickedPanel.Children.Clear();
        TransportPanel.Children.Clear();
        if (picked is not DivisionUnit rule || !units.TryGetValue(rule.Unit, out Unit? unit))
        {
            PickedPanel.Children.Add(Muted(Texts.Get("Divisions.Battlegroup.AddCard.Pick"), new Thickness(0)));
            return;
        }
        int cardsNow = CardsOf(division()?.Battlegroup?.Cards ?? [], rule);
        var name = new TextBlock { Text = unit.Name, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var what = Muted(UnitNames.Nation(unit.Nation) + " · " + UnitNames.RoleOf(unit), new Thickness(0));
        what.TextWrapping = TextWrapping.Wrap;
        PickedPanel.Children.Add(new UnitPicture { Source = unit.PictureSource, Factory = unit.Factory, EnlargesSharply = true });
        PickedPanel.Children.Add(name);
        PickedPanel.Children.Add(new DockPanel { Children = { new NationMark(unit.Nation, isFirstSide(unit)) { Margin = new Thickness(0, 0, 6, 0) }, what } });
        PickedPanel.Children.Add(Muted(CardsTip(unit, cardsNow, rule), new Thickness(0, 2, 0, 0)));
        PickedPanel.Children.Add(ListHeading(Texts.Get("Divisions.Battlegroup.AddCard.Veterancy")));
        PickedPanel.Children.Add(Levels(rule));
        ShowTransports(rule);
    }

    /// <summary>Dim words.</summary>
    private static TextBlock Muted(string text, Thickness margin)
    {
        var label = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return label;
    }

    /// <summary>A heading in the unit picked: bold, in the accent colour, with a line under it, as New Unit's.</summary>
    private static Bevel ListHeading(string text)
    {
        var words = new TextBlock { Text = text, FontWeight = FontWeights.Bold };
        words.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var heading = new Bevel { Child = words, Edges = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 2), Margin = new Thickness(0, 12, 0, 6) };
        heading.SetResourceReference(Bevel.BottomRightProperty, "line");
        return heading;
    }

    /// <summary>The unit's veterancy levels side by side, each its mark and the units in a card at it.</summary>
    private WrapPanel Levels(DivisionUnit rule)
    {
        var levels = new WrapPanel();
        for (int level = 0; level < rule.VeterancyMultipliers.Count; level++)
        {
            double share = rule.VeterancyMultipliers[level];
            int inCard = DivisionNames.UnitsAt(rule.UnitsPerCard ?? 1, share);
            var count = new TextBlock { Text = "×" + Texts.Number(inCard), FontSize = 11, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var button = new ToggleButton
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { VeterancyMarks.Mark(level, 11), count } },
                Style = (Style)FindResource("PressedToggle"), Padding = new Thickness(4, 1, 5, 1),
                Margin = new Thickness(levels.Children.Count == 0 ? 0 : -1, 0, 0, 0),
                IsChecked = pickedLevel == level, IsEnabled = share > 0,
                ToolTip = share > 0
                    ? Texts.Get("Divisions.Battlegroup.AddCard.Veterancy.Tip", ("level", level), ("units", inCard))
                    : Texts.Get("Divisions.Battlegroup.AddCard.NotOffered.Tip", ("level", level)),
            };
            ToolTipService.SetShowOnDisabled(button, true);
            int chosen = level;
            button.Click += (_, _) =>
            {
                pickedLevel = chosen;
                ShowPicked();
            };
            levels.Children.Add(button);
        }
        return levels;
    }

    // ---- the unit's transports, as the Transports pop-up lists them ----

    /// <summary>The transport kinds folded away, while the window is open.</summary>
    private readonly HashSet<TransportKinds.Kind> foldedKinds = [];

    /// <summary>The text typed in the transports' search box, for the unit picked.</summary>
    private string transportSearch = "";

    /// <summary>The nation and the order the transports were last shown in, while the app runs.</summary>
    private static (string Nation, string Order) transportFilters = ("", "");

    /// <summary>
    /// Under the unit picked, for a unit that rides in one: "Transport", a search box, the nation and order filters,
    /// then every transport the division gives the unit, by kind, as the Transports pop-up shows them; a click chooses
    /// the card's one. "No Transport" under the list, when the division lets the unit go without one.
    /// </summary>
    private void ShowTransports(DivisionUnit rule)
    {
        if (rule.Transports.Count == 0) return;
        List<Unit> offered = [.. rule.Transports.Select(units.GetValueOrDefault).OfType<Unit>()];
        var nationChoice = new ComboBox();
        var sortChoice = new ComboBox();
        var list = new StackPanel();
        TextBox search = null!;
        RadioButton? none = null;
        void ShowList()
        {
            list.Children.Clear();
            List<Unit> shown = TransportListParts.Shown(offered, search, nationChoice, sortChoice);
            foreach (IGrouping<TransportKinds.Kind, Unit> kind in shown.GroupBy(TransportKinds.KindOf).OrderBy(group => group.Key))
            {
                TransportKinds.Kind key = kind.Key;
                list.Children.Add(TransportListParts.KindHeading(key, foldedKinds.Contains(key), () =>
                {
                    if (!foldedKinds.Remove(key)) foldedKinds.Add(key);
                    ShowList();
                }, Texts.Number(offered.Count(transport => TransportKinds.KindOf(transport) == key)), null, null));
                if (foldedKinds.Contains(key)) continue;
                foreach (Unit transport in kind)
                {
                    bool chosen = pickedTransport == transport.Descriptor;
                    var name = new TextBlock { Text = transport.Name, ToolTip = transport.Name };
                    list.Children.Add(TransportListParts.Row(transport, TransportListParts.ChoiceMark(chosen), name, chosen, isFirstSide, () =>
                    {
                        pickedTransport = transport.Descriptor;
                        if (none is not null) none.IsChecked = false;
                        ShowList();
                    }));
                }
            }
            if (shown.Count == 0) list.Children.Add(TransportListParts.Note(Texts.Get("Divisions.Transports.Popup.NoneFound")));
        }
        // the text typed is kept while the pane is drawn again, as when a veterancy level is chosen
        search = TransportListParts.Search(() =>
        {
            transportSearch = search.Text;
            ShowList();
        });
        search.Text = transportSearch;
        Grid filters = TransportListParts.Filters(nationChoice, sortChoice, offered, transportFilters.Nation, transportFilters.Order, () =>
        {
            transportFilters = (TransportListParts.NationOf(nationChoice), UnitOrder.Chosen(sortChoice));
            ShowList();
        });
        ShowList();

        Bevel heading = ListHeading(Texts.Get("Divisions.Battlegroup.AddCard.Transport"));
        heading.ToolTip = Texts.Get("Divisions.Battlegroup.AddCard.Transport.Tip");
        foreach (FrameworkElement top in new FrameworkElement[] { heading, search, filters })
        {
            DockPanel.SetDock(top, Dock.Top);
            TransportPanel.Children.Add(top);
        }
        if (rule.AvailableWithoutTransport)
        {
            none = new RadioButton
            {
                Content = Texts.Get("Divisions.Battlegroup.AddCard.NoTransport"), IsChecked = pickedTransport is null,
                Style = (Style)FindResource("PopupRadio"), Padding = new Thickness(0, 2, 0, 2), Margin = new Thickness(0, 6, 0, 0),
                ToolTip = Texts.Get("Divisions.Transports.NoneNeeded.Tip"),
            };
            none.Checked += (_, _) =>
            {
                pickedTransport = null;
                ShowList();
            };
            DockPanel.SetDock(none, Dock.Bottom);
            TransportPanel.Children.Add(none);
        }
        TransportPanel.Children.Add(TransportListParts.Well(list, new ScrollViewer { MinHeight = 120 }));
    }

    /// <summary>
    /// Picks a unit: a unit picked anew starts at its lowest level offered, with no transport when it can go without
    /// one, else its first.
    /// </summary>
    private void Pick(DivisionUnit rule)
    {
        if (picked?.Unit != rule.Unit)
        {
            pickedLevel = Math.Max(0, rule.VeterancyMultipliers.ToList().FindIndex(share => share > 0));
            pickedTransport = rule.AvailableWithoutTransport || rule.Transports.Count == 0 ? null : rule.Transports[0];
            transportSearch = "";
        }
        picked = rule;
        pickedTile.Selected = units[rule.Unit];
        PickChanged?.Invoke();
        AddButton.IsEnabled = true;
        ShowPicked();
    }

    /// <summary>Adds the card picked; the window stays open for the next, its counts as they are now.</summary>
    private void AddPicked()
    {
        if (picked is not DivisionUnit rule || editing is null) return;
        if (!editing.AddCard(new BattlegroupCard(rule.Unit, pickedLevel, pickedTransport))) return;
        // the unit may now have as many cards as allowed: it is let go of, so it cannot be added once more
        Division? now = division();
        if (now is not null && CardsOf(now.Battlegroup?.Cards ?? [], rule) >= rule.Cards)
        {
            picked = null;
            pickedTile.Selected = null;
        }
        ShowList();
        ShowPicked();
    }

    private void AddClicked(object sender, RoutedEventArgs e) => AddPicked();

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is not ComboBox && picked is not null)
        {
            e.Handled = true;
            AddPicked();
        }
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Backdrop)) Close();
    }

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // ---- its size, as the New Unit window's ----

    private void BackdropResized(object sender, SizeChangedEventArgs e) => FitSize();

    /// <summary>The widest the window is made, and the tallest its list is, as New Unit's first step.</summary>
    private const double WidestWindow = 1600, TallestBody = 760;

    /// <summary>The room the title and the foot take above and below the lists.</summary>
    private const double TitleAndFoot = 110;

    /// <summary>The least height the lists are given, in a very small main window.</summary>
    private const double LeastBodyHeight = 160;

    /// <summary>The room the list of units keeps before the side columns give up any.</summary>
    private const double ListRoom = 360;

    /// <summary>Whether the window fills the app's window, chosen with its full-size button; never kept, so it always opens at its usual size.</summary>
    private bool isFullSize;

    /// <summary>
    /// The window's size: 1600 pixels wide and lists up to 760 tall, or 96% of a smaller main window; as large as the
    /// main window when full size is chosen. The side columns narrow first when room is short.
    /// </summary>
    private void FitSize()
    {
        if (Backdrop.ActualWidth <= 0) return;
        FullSizeButton.Content = isFullSize ? "" : "";
        FullSizeButton.ToolTip = Texts.Get(isFullSize ? "Main.Restore.Tip" : "Main.Maximize.Tip");
        System.Windows.Automation.AutomationProperties.SetName(FullSizeButton, (string)FullSizeButton.ToolTip);
        if (isFullSize)
        {
            Box.Width = Backdrop.ActualWidth;
            Box.MaxHeight = Backdrop.ActualHeight;
            Body.Height = Math.Max(LeastBodyHeight, Backdrop.ActualHeight - TitleAndFoot);
        }
        else
        {
            Box.Width = Math.Min(WidestWindow, (Backdrop.ActualWidth + 20) * 0.96);
            Box.MaxHeight = Backdrop.ActualHeight * 0.96;
            Body.Height = Math.Max(LeastBodyHeight, Math.Min(TallestBody, Backdrop.ActualHeight * 0.96 - TitleAndFoot));
        }
        const double filters = 220, details = 320, gaps = 24;
        double inside = Box.Width - Box.Padding.Left - Box.Padding.Right;
        double share = Math.Clamp(Math.Max(0, inside - gaps - ListRoom) / (filters + details), 1.0 / 3, 1);
        FiltersColumn.Width = new GridLength(Math.Floor(filters * share));
        PickedColumn.Width = new GridLength(Math.Floor(details * share));
    }

    private void FullSizeClicked(object sender, RoutedEventArgs e)
    {
        isFullSize = !isFullSize;
        FitSize();
    }
}

/// <summary>A line of the Add a Card window's list: a row of tiles, or one unit's row, made when it scrolls into view.</summary>
public sealed record AddCardLine(Func<FrameworkElement> Make);

/// <summary>Shows a line of the Add a Card window's list, made from its line when the list gives it one.</summary>
public sealed class AddCardLineView : ContentControl
{
    /// <summary>Makes the line's parts when the list gives it its line.</summary>
    public AddCardLineView()
    {
        Focusable = false;
        DataContextChanged += (_, _) => Content = (DataContext as AddCardLine)?.Make();
    }
}
