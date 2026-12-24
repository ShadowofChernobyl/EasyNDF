using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The pop-up for a unit's transports in one division, opened from the transport button on its tile: every transport
/// the game accepts for the unit, each with a tick (ticked, the unit has it in the division), grouped by kind, with a
/// search box, a nation filter, a choice of order (by name, cost or nation), Tick All and Untick All, and "No
/// transport needed", as cards (the Armory's tiles) or a table with column headings that sort. It is made for long lists: a freedom deck gives a
/// unit every transport it can have, dozens of them, so the list scrolls at a fixed height and each kind can be folded
/// away or ticked at once. Done or Enter keeps the changes, Cancel, Esc or a click outside leaves them.
/// </summary>
public sealed class DivisionTransportPopup
{
    /// <summary>The pop-up's width, and the most its list grows to before it scrolls.</summary>
    private const double Width = 419, ListHeight = 495;

    /// <summary>The layer of the app's window the pop-up is drawn on, in the middle over the app dimmed (see <see cref="FloatingPanel"/>).</summary>
    private readonly FloatingPanel floating;
    private readonly DivisionUnit rule;
    private readonly IDivisionEditing editing;
    private readonly Func<Unit, bool> isFirstSide;

    /// <summary>Every transport offered: the ones the game accepts, then any the unit has that it does not.</summary>
    private readonly List<Unit> offered;

    // what is being changed; kept only by Done or Enter
    private readonly HashSet<string> ticked;
    private bool noTransportNeeded;

    private readonly HashSet<TransportKinds.Kind> folded = [];
    private readonly TextBox search;
    private readonly ComboBox nationChoice = new();
    private readonly ComboBox sortChoice = new();
    private readonly TextBlock summary = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The list, made only as it scrolls into view: a freedom deck offers hundreds of transports.</summary>
    private readonly ItemsControl lines = new();

    /// <summary>The table's column headings, over the rows; hidden in the Cards view.</summary>
    private readonly Grid headings = new();

    /// <summary>The scale the list is drawn at (Ctrl+wheel), 1 at 100%.</summary>
    private double listScale = 1;

    /// <summary>How many cards fit across, as in the Armory: fewer as the list is zoomed in, more as it is zoomed out.</summary>
    private int cardColumns = 2;

    /// <summary>
    /// The cards laid out again when a different number fits across the list at its zoom, each in an equal share of
    /// the width, as the Armory's.
    /// </summary>
    private void FitCards()
    {
        double width = lines.Template?.FindName("Scroller", lines) is ScrollViewer scroller && scroller.ViewportWidth > 0 ? scroller.ViewportWidth : lines.ActualWidth;
        if (width <= 0) return;
        int columns = CardRowView.ColumnsFor(width / listScale);
        if (columns == cardColumns) return;
        cardColumns = columns;
        if (ShowsCards) ShowList(keepPlace: true);
    }

    /// <summary>The transports ticked, as the cards show them: a ticked card is sunk, as a picked one in Add Units.</summary>
    private readonly UnitSelection tickedCards = new();

    /// <summary>Whether the transports are shown as cards rather than a table, as the pop-up was last left.</summary>
    private static bool ShowsCards
    {
        get => (string?)AppData.Current.State["transportsView"] == "cards";
        set
        {
            AppData.Current.State["transportsView"] = value ? "cards" : "table";
            AppData.Current.SaveState();
        }
    }

    /// <summary>Opens the pop-up from a tile's transport button.</summary>
    /// <param name="button">The button clicked.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="divisionName">The division's name, for the pop-up's second line.</param>
    /// <param name="rule">How the division has the unit now.</param>
    /// <param name="accepted">The transports the game accepts for the unit (see <see cref="Transports.ValidFor"/>).</param>
    /// <param name="units">The source's units by descriptor, for the transports the unit has that the game does not accept.</param>
    /// <param name="isFirstSide">Whether a unit is on the game's first side, for its nation's mark.</param>
    /// <param name="editing">What keeps the changes, in the open mod.</param>
    public static void Open(FrameworkElement button, Unit unit, string divisionName, DivisionUnit rule, IReadOnlyList<Unit> accepted,
        IReadOnlyDictionary<string, Unit> units, Func<Unit, bool> isFirstSide, IDivisionEditing editing) =>
        _ = new DivisionTransportPopup(button, unit, divisionName, rule, accepted, units, isFirstSide, editing);

    private DivisionTransportPopup(FrameworkElement button, Unit unit, string divisionName, DivisionUnit rule, IReadOnlyList<Unit> accepted,
        IReadOnlyDictionary<string, Unit> units, Func<Unit, bool> isFirstSide, IDivisionEditing editing)
    {
        this.rule = rule;
        this.editing = editing;
        this.isFirstSide = isFirstSide;
        // a transport the mod gave the unit that the game would not is still offered, so it can be taken away
        offered = [.. accepted, .. rule.Transports.Where(transport => accepted.All(each => each.Descriptor != transport)).Select(units.GetValueOrDefault).OfType<Unit>()];
        ticked = [.. rule.Transports];
        noTransportNeeded = rule.AvailableWithoutTransport;
        floating = MainView.Of(button).Floating;
        search = TransportListParts.Search(ShowList);

        var parts = new StackPanel();
        parts.Children.Add(Title(unit.Name, divisionName, ViewButtons()));
        parts.Children.Add(search);
        // the filters as they were left last time, while the app runs, as in the Add Units window
        parts.Children.Add(TransportListParts.Filters(nationChoice, sortChoice, offered, left.Nation, left.Order, () => { KeepFilters(); ShowList(); }));
        parts.Children.Add(Tools());
        parts.Children.Add(TransportListParts.LazyWell(lines, ListHeight, Headings(), scale =>
        {
            listScale = scale;
            FitCards();
        }));
        lines.SizeChanged += (_, _) => FitCards();
        parts.Children.Add(Foot(unit));

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        ShowList();
        floating.ShowOverApp(box, floating.Close);
        // the keyboard goes to the search box, so typing finds a transport at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => search.Focus());
    }

    /// <summary>"Transports" in bold, and the unit and division dim under it; the view buttons at the right.</summary>
    private static DockPanel Title(string unitName, string divisionName, FrameworkElement viewButtons)
    {
        var title = new TextBlock { Text = Texts.Get("Divisions.Transports.Popup.Title"), FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = unitName + " · " + divisionName, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        viewButtons.VerticalAlignment = VerticalAlignment.Top;
        viewButtons.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(viewButtons, Dock.Right);
        return new DockPanel { Children = { viewButtons, new StackPanel { Children = { title, sub } } } };
    }

    /// <summary>Cards and Table, as icons joined side by side, as the Armory's and the Add Units window's.</summary>
    private StackPanel ViewButtons()
    {
        var pressed = (Style)Application.Current.FindResource("PressedToggle");
        var cards = new System.Windows.Controls.Primitives.ToggleButton { Style = pressed, Padding = new Thickness(0), Width = 26, Content = new ViewIcon { Shape = ViewShape.Cards }, ToolTip = Texts.Get("Units.AddUnits.Cards.Tip") };
        var table = new System.Windows.Controls.Primitives.ToggleButton { Style = pressed, Padding = new Thickness(0), Width = 26, Margin = new Thickness(-1, 0, 0, 0), Content = new ViewIcon { Shape = ViewShape.Table }, ToolTip = Texts.Get("Units.AddUnits.Table.Tip") };
        System.Windows.Automation.AutomationProperties.SetName(cards, Texts.Get("Units.Cards"));
        System.Windows.Automation.AutomationProperties.SetName(table, Texts.Get("Units.Table"));
        void Show()
        {
            cards.IsChecked = ShowsCards;
            table.IsChecked = !ShowsCards;
        }
        cards.Click += (_, _) => { ShowsCards = true; Show(); ShowList(keepPlace: false); };
        table.Click += (_, _) => { ShowsCards = false; Show(); ShowList(keepPlace: false); };
        Show();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { cards, table } };
    }

    /// <summary>
    /// The table's column headings, in the rows' columns: Unit, Nation and Cost. A click sorts by the column, as the
    /// order dropdown does; Cost again sorts the other way.
    /// </summary>
    private Bevel Headings()
    {
        foreach (GridLength width in new[] { new GridLength(18), new GridLength(64), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            headings.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        headings.ColumnDefinitions[3].SharedSizeGroup = TransportListParts.NationColumn;
        headings.ColumnDefinitions[4].SharedSizeGroup = TransportListParts.CostColumn;
        var bar = new Bevel { Child = headings, Padding = new Thickness(4, 0, 4, 0), Height = 24, Edges = new Thickness(0, 0, 0, 1) };
        bar.SetResourceReference(Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return bar;
    }

    /// <summary>The column headings again, the one the list is sorted by marked with its direction.</summary>
    private void ShowHeadings()
    {
        ((FrameworkElement)headings.Parent).Visibility = ShowsCards ? Visibility.Collapsed : Visibility.Visible;
        headings.Children.Clear();
        string order = UnitOrder.Chosen(sortChoice);
        Heading("Units.Table.Unit", 1, 2, 2, order == UnitOrder.Name ? " ▴" : "", UnitOrder.Name, TextAlignment.Left);
        Heading("Units.Table.Nation", 3, 1, 6, order == UnitOrder.Nation ? " ▴" : "", UnitOrder.Nation, TextAlignment.Left);
        Heading("Units.Stat.Cost", 4, 1, 6, order == UnitOrder.CostLowest ? " ▴" : order == UnitOrder.CostHighest ? " ▾" : "",
            order == UnitOrder.CostLowest ? UnitOrder.CostHighest : UnitOrder.CostLowest, TextAlignment.Right);
    }

    /// <summary>One column heading: dim, the sorted one in full colour; a click sorts by it.</summary>
    private void Heading(string text, int column, int span, double gapBefore, string arrow, string sortsBy, TextAlignment alignment)
    {
        var words = new TextBlock
        {
            Text = Texts.Get(text) + arrow, FontSize = 11, TextAlignment = alignment, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(gapBefore, 0, 0, 0),
            Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = Texts.Get("Divisions.Transports.Popup.Sort.Tip"),
        };
        words.SetResourceReference(TextBlock.ForegroundProperty, arrow.Length > 0 ? "ink" : "muted");
        words.MouseLeftButtonUp += (_, _) =>
        {
            if (sortChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(each => (string?)each.Tag == sortsBy) is ComboBoxItem item) sortChoice.SelectedItem = item;
        };
        Grid.SetColumn(words, column);
        Grid.SetColumnSpan(words, span);
        headings.Children.Add(words);
    }

    /// <summary>The nation and the order as the pop-up was last left, while the app runs.</summary>
    private static (string Nation, string Order) left = ("", "");

    private void KeepFilters() => left = (TransportListParts.NationOf(nationChoice), UnitOrder.Chosen(sortChoice));

    /// <summary>Whether only the transports ticked are shown, as the pop-up was last left, while the app runs.</summary>
    private static bool onlyTicked;

    /// <summary>How many are ticked, then Tick All and Untick All, which act on the transports shown, and Ticked Only, which hides the rest.</summary>
    private DockPanel Tools()
    {
        summary.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        // a switch, left of Tick All
        var tickedOnly = new CheckBox
        {
            Style = (Style)Application.Current.FindResource("Toggle"), Content = Texts.Get("Divisions.Transports.Popup.TickedOnly"),
            ToolTip = Texts.Get("Divisions.Transports.Popup.TickedOnly.Tip"), IsChecked = onlyTicked, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        tickedOnly.Click += (_, _) =>
        {
            onlyTicked = tickedOnly.IsChecked == true;
            ShowList();
        };
        var tickAll = new Button { Content = Texts.Get("Divisions.Transports.Popup.TickAll"), ToolTip = Texts.Get("Divisions.Transports.Popup.TickAll.Tip"), Margin = new Thickness(4, 0, 0, 0) };
        tickAll.Click += (_, _) => TickShown(Shown(), true);
        var untickAll = new Button { Content = Texts.Get("Divisions.Transports.Popup.UntickAll"), ToolTip = Texts.Get("Divisions.Transports.Popup.UntickAll.Tip"), Margin = new Thickness(4, 0, 0, 0) };
        untickAll.Click += (_, _) => TickShown(Shown(), false);
        DockPanel.SetDock(untickAll, Dock.Right);
        DockPanel.SetDock(tickAll, Dock.Right);
        DockPanel.SetDock(tickedOnly, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 5), Children = { untickAll, tickAll, tickedOnly, summary } };
    }

    /// <summary>"No transport needed", marked when the mod changed it, and Done.</summary>
    private DockPanel Foot(Unit unit)
    {
        var tick = new CheckBox { Content = Texts.Get("Divisions.Transports.NoneNeeded"), ToolTip = Texts.Get("Divisions.Transports.NoneNeeded.Tip"), IsChecked = noTransportNeeded, VerticalAlignment = VerticalAlignment.Center };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        tick.Click += (_, _) => noTransportNeeded = tick.IsChecked == true;
        string unitName = unit.Descriptor;
        FrameworkElement markedTick = DivisionMarks.Mark(tick, DivisionMarks.UnitChanges(unitName, "NoTransport"),
            division => DivisionMarks.UnitIn(division, unitName) is DivisionUnit each ? (each.AvailableWithoutTransport ? "✓" : "–") : "");
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done"), Margin = new Thickness(8, 0, 0, 0) };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, its changes left
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => floating.Close();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(done, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false, Children = { cancel, done, markedTick } };
    }

    /// <summary>The transports the search, the nation filter and Ticked Only let through, in the order chosen.</summary>
    private List<Unit> Shown() => [.. TransportListParts.Shown(offered, search, nationChoice, sortChoice).Where(transport => !onlyTicked || ticked.Contains(transport.Descriptor))];

    /// <summary>The rows of tiles as ready pictures, for a smooth scroll.</summary>
    private readonly KeptPictures rowPictures = new();

    /// <summary>
    /// The list again: each kind's heading, then its transports, as cards or rows, unless it is folded away. Only the
    /// lines in view are made. After a tick or a fold the list stays where it was scrolled to.
    /// </summary>
    private void ShowList() => ShowList(keepPlace: false);

    private void ShowList(bool keepPlace)
    {
        ShowHeadings();
        List<Unit> shown = Shown();
        tickedCards.SetAll(offered.Where(transport => ticked.Contains(transport.Descriptor)));
        var made = new List<LazyLine>();
        foreach (IGrouping<TransportKinds.Kind, Unit> kind in shown.GroupBy(TransportKinds.KindOf).OrderBy(group => group.Key))
        {
            List<Unit> ofKind = [.. kind];
            made.Add(new LazyLine(() => KindHeading(kind.Key, ofKind)));
            if (folded.Contains(kind.Key)) continue;
            if (ShowsCards)
            {
                // as many across as fit, 8 pixels apart and in from the sides, as the Armory's cards
                int columns = cardColumns;
                for (int at = 0; at < ofKind.Count; at += columns)
                {
                    List<Unit> row = ofKind.GetRange(at, Math.Min(columns, ofKind.Count - at));
                    bool first = at == 0, last = at + columns >= ofKind.Count;
                    made.Add(new LazyLine(() =>
                    {
                        var tiles = new System.Windows.Controls.Primitives.UniformGrid
                        {
                            Columns = columns, Rows = 1, Margin = new Thickness(CardRowView.Gap / 2, first ? CardRowView.Gap / 2 : 0, CardRowView.Gap / 2, last ? CardRowView.Gap / 2 : 0),
                        };
                        foreach (Unit transport in row) tiles.Children.Add(Tile(transport));
                        rowPictures.KeepRow(tiles);
                        return tiles;
                    }));
                }
            }
            else
            {
                foreach (Unit transport in ofKind) made.Add(new LazyLine(() => Row(transport)));
            }
        }
        if (shown.Count == 0)
        {
            string empty = Texts.Get(offered.Count == 0 ? "Divisions.Transports.Popup.NoneAccepted" : "Divisions.Transports.Popup.NoneFound");
            made.Add(new LazyLine(() => TransportListParts.Note(empty)));
        }
        var scroller = lines.Template?.FindName("Scroller", lines) as ScrollViewer;
        double offset = keepPlace ? scroller?.VerticalOffset ?? 0 : 0;
        lines.ItemsSource = made;
        if (scroller is not null) scroller.Dispatcher.BeginInvoke(() => scroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
        summary.Text = Texts.Get("Divisions.Transports.Popup.Ticked", ("ticked", Texts.Number(ticked.Count)), ("total", Texts.Number(offered.Count)));
    }

    /// <summary>
    /// A kind's heading: the fold button, its name in bold and how many of the kind are ticked. A click on the name
    /// ticks every transport of the kind shown, or unticks them all when all are ticked.
    /// </summary>
    private Bevel KindHeading(TransportKinds.Kind kind, List<Unit> shownOfKind)
    {
        List<Unit> allOfKind = [.. offered.Where(transport => TransportKinds.KindOf(transport) == kind)];
        string count = Texts.Get("Divisions.Transports.Popup.Ticked", ("ticked", Texts.Number(allOfKind.Count(transport => ticked.Contains(transport.Descriptor)))), ("total", Texts.Number(allOfKind.Count)));
        return TransportListParts.KindHeading(kind, folded.Contains(kind), () =>
        {
            if (!folded.Remove(kind)) folded.Add(kind);
            ShowList(keepPlace: true);
        }, count, () => TickShown(shownOfKind, !shownOfKind.All(transport => ticked.Contains(transport.Descriptor))),
            Texts.Get("Divisions.Transports.Group.Tip", ("kind", TransportKinds.Heading(kind).ToLower(Texts.Catalog.Culture))));
    }

    /// <summary>
    /// A transport's row: its tick, picture, name, nation's mark and cost. A click anywhere on it ticks or unticks it. (Its
    /// seats are not shown: WARNO counts a whole group as one seat, and every transport has one.)
    /// A transport the mod gave the unit or took away has "*" after its name, in the headings' colour, and the tooltip.
    /// </summary>
    private Bevel Row(Unit transport)
    {
        bool isTicked = ticked.Contains(transport.Descriptor);
        var tick = new CheckBox { IsChecked = isTicked, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        var name = new TextBlock { Text = transport.Name };
        // marked as the mod saved it, not as it is being ticked here
        if (DivisionMarks.TransportTipIfChanged(rule.Unit, transport.Descriptor, rule.Transports.Contains(transport.Descriptor)) is string tip)
        {
            // the whole name first, as it is cut short in the narrow pop-up
            name.ToolTip = transport.Name + "\n" + tip;
            if (ModMarks.AreShown) name.Inlines.Add(ModMarks.Star());
        }
        // Enter keeps the pop-up's changes (see KeyPressed)
        return TransportListParts.Row(transport, tick, name, isTicked, isFirstSide, () => TickShown([transport], !isTicked), tall: true);
    }

    /// <summary>
    /// A transport as the Armory's tile, with the Add Units window's tick box on its picture; ticked, it is sunk on the
    /// selection colour. A click anywhere on it ticks or unticks it. A transport the mod gave the unit or took away
    /// says so in its tooltip.
    /// </summary>
    private UnitTile Tile(Unit transport)
    {
        bool isTicked = ticked.Contains(transport.Descriptor);
        var tile = new UnitTile(transport, isFirstSide(transport), tickedCards) { Margin = new Thickness(CardRowView.Gap / 2) };
        tile.ShowTick(alreadyChosen: false, "");
        if (DivisionMarks.TransportTipIfChanged(rule.Unit, transport.Descriptor, rule.Transports.Contains(transport.Descriptor)) is string tip) tile.ToolTip = tip;
        void Clicked() => TickShown([transport], !isTicked);
        tile.MouseLeftButtonUp += (_, _) => Clicked();
        // Tab and the arrows reach the transports, Space does as a click does
        KeyPick.Make(tile, Clicked, "transport:" + transport.Descriptor);
        System.Windows.Automation.AutomationProperties.SetName(tile, transport.Name);
        return tile;
    }

    /// <summary>Ticks or unticks some transports, and shows the list again.</summary>
    private void TickShown(IEnumerable<Unit> transports, bool tick)
    {
        foreach (Unit transport in transports)
        {
            if (tick) ticked.Add(transport.Descriptor);
            else ticked.Remove(transport.Descriptor);
        }
        ShowList(keepPlace: true);
    }

    /// <summary>Esc leaves the changes; Enter keeps them.</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            floating.Close();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>
    /// Done: the transports ticked and "No transport needed" kept in the mod, when they changed. The transports the unit
    /// had keep their order; those ticked here come after them, in the list's order.
    /// </summary>
    private void Keep()
    {
        floating.Close();
        List<string> transports = [.. rule.Transports.Where(ticked.Contains), .. offered.Select(transport => transport.Descriptor).Where(transport => ticked.Contains(transport) && !rule.Transports.Contains(transport))];
        if (transports.SequenceEqual(rule.Transports) && noTransportNeeded == rule.AvailableWithoutTransport) return;
        editing.ChangeRule(rule with { Transports = transports, AvailableWithoutTransport = noTransportNeeded });
    }
}
