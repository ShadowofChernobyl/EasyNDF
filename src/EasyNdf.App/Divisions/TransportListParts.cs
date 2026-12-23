using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The parts of a list of transports, shared by the Transports pop-up (each ticked or not) and the Add a Card window
/// (one chosen): the search box, the nation and order filters, the sunken well the list scrolls in, a kind's heading
/// and a transport's row. Each caller decides what a click does and what mark leads a row.
/// </summary>
public static class TransportListParts
{
    /// <summary>The search box, with its hint and tooltip; it shows the list again as it is typed in.</summary>
    public static TextBox Search(Action changed)
    {
        var search = new TextBox
        {
            Margin = new Thickness(0, 0, 0, 5), Tag = Texts.Get("Divisions.Transports.Popup.Search.Hint"),
            ToolTip = Texts.Get("Divisions.Transports.Popup.Search.Tip"),
        };
        search.TextChanged += (_, _) => changed();
        return search;
    }

    /// <summary>
    /// The nation filter (all nations, then those of the transports offered, A to Z) and the order, side by side, as
    /// the Add Units window has them, set to the codes given (a nation no transport here is of is left at All).
    /// </summary>
    public static Grid Filters(ComboBox nationChoice, ComboBox sortChoice, IEnumerable<Unit> offered, string nation, string order, Action changed)
    {
        StringComparer names = StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true);
        nationChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.AddUnits.AllNations"), Tag = "" });
        foreach (string each in offered.Select(transport => transport.Nation).Distinct().OrderBy(UnitNames.Nation, names))
            nationChoice.Items.Add(new ComboBoxItem { Content = UnitNames.Nation(each), Tag = each });
        nationChoice.SelectedIndex = 0;
        nationChoice.ToolTip = Texts.Get("Units.AddUnits.Nation.Tip");
        UnitOrder.Fill(sortChoice);
        sortChoice.Margin = new Thickness(6, 0, 0, 0);
        Choose(nationChoice, nation);
        Choose(sortChoice, order);
        nationChoice.SelectionChanged += (_, _) => changed();
        sortChoice.SelectionChanged += (_, _) => changed();
        var filters = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(sortChoice, 1);
        filters.Children.Add(nationChoice);
        filters.Children.Add(sortChoice);
        return filters;
    }

    /// <summary>The nation code a nation filter is set to ("" for all).</summary>
    public static string NationOf(ComboBox nationChoice) => (nationChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    /// <summary>A filter set to the choice of that code, when it has one; left as it is otherwise.</summary>
    private static void Choose(ComboBox choice, string code)
    {
        if (code.Length > 0 && choice.Items.OfType<ComboBoxItem>().FirstOrDefault(each => (string?)each.Tag == code) is ComboBoxItem item) choice.SelectedItem = item;
    }

    /// <summary>The transports the search and the nation filter let through, in the order chosen.</summary>
    public static List<Unit> Shown(IEnumerable<Unit> offered, TextBox search, ComboBox nationChoice, ComboBox sortChoice)
    {
        string wanted = search.Text.Trim();
        string nation = NationOf(nationChoice);
        return UnitOrder.Sort(offered.Where(transport =>
            (wanted == "" || transport.Name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase)) && (nation == "" || transport.Nation == nation)),
            UnitOrder.Chosen(sortChoice));
    }

    /// <summary>The sunken well the list scrolls in, zoomed with Ctrl+wheel as every transport list is.</summary>
    public static Bevel Well(StackPanel list, ScrollViewer scroller)
    {
        scroller.Content = list;
        scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        ListZoom.Attach(scroller, "transportsZoom", scale => list.LayoutTransform = ListZoom.Scale(scale));
        var well = new Bevel { Child = scroller };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        return well;
    }

    /// <summary>
    /// The sunken well for a long list made only as it scrolls into view (see <see cref="LazyLine"/>), zoomed with
    /// Ctrl+wheel as every transport list is. Column headings, when given, stay above the list as it scrolls, ending
    /// where the scroll bar starts so their columns stay over the rows'.
    /// </summary>
    /// <param name="lines">The list; its scroller is named "Scroller" in its template.</param>
    /// <param name="maxHeight">The most the list grows to before it scrolls.</param>
    /// <param name="headings">The column headings; null for none.</param>
    /// <param name="zoomed">Told the scale the list is drawn at, each time it is zoomed; null when nothing needs it.</param>
    public static Bevel LazyWell(ItemsControl lines, double maxHeight, FrameworkElement? headings, Action<double>? zoomed = null)
    {
        var scroller = new FrameworkElementFactory(typeof(ScrollViewer), "Scroller");
        scroller.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        scroller.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        scroller.SetValue(ScrollViewer.CanContentScrollProperty, true);
        scroller.SetValue(FrameworkElement.MaxHeightProperty, maxHeight);
        scroller.SetValue(UIElement.FocusableProperty, false);
        scroller.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        lines.Focusable = false;
        lines.Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroller };
        lines.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        lines.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(LazyLineView)) };
        VirtualizingPanel.SetIsVirtualizing(lines, true);
        VirtualizingPanel.SetScrollUnit(lines, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(lines, true);
        ListZoom.Attach(lines, "transportsZoom", scale =>
        {
            ListZoom.ScaleItems(lines, scale);
            if (headings is not null) headings.LayoutTransform = ListZoom.Scale(scale);
            zoomed?.Invoke(scale);
        });
        FrameworkElement inside = lines;
        if (headings is not null)
        {
            lines.Loaded += (_, _) =>
            {
                if (lines.Template.FindName("Scroller", lines) is not ScrollViewer shown) return;
                shown.ScrollChanged += (_, _) => headings.Margin = new Thickness(0, 0, Math.Max(0, shown.ActualWidth - shown.ViewportWidth), 0);
            };
            DockPanel.SetDock(headings, Dock.Top);
            inside = new DockPanel { Children = { headings, lines } };
            Grid.SetIsSharedSizeScope(inside, true);
        }
        var well = new Bevel { Child = inside };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        return well;
    }

    /// <summary>A note in the list when nothing is shown.</summary>
    public static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return note;
    }

    /// <summary>
    /// A kind's heading: the fold button, then the kind's name in bold and the count given, dim. A click on the words
    /// does what is given, when anything is.
    /// </summary>
    public static Bevel KindHeading(TransportKinds.Kind kind, bool isFolded, Action fold, string count, Action? clicked, string? clickTip)
    {
        var foldButton = new Button
        {
            Content = isFolded ? "▸" : "▾", Style = (Style)Application.Current.FindResource("IconButton"),
            ToolTip = Texts.Get(isFolded ? "Divisions.Heading.Unfold.Tip" : "Divisions.Heading.Fold.Tip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(foldButton, (string)foldButton.ToolTip);
        foldButton.Click += (_, _) => fold();
        string heading = TransportKinds.Heading(kind);
        var name = new TextBlock { Text = heading, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        var countText = new TextBlock { Text = count, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        countText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var words = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Children = { name, countText } };
        if (clicked is not null)
        {
            words.Cursor = Cursors.Hand;
            words.ToolTip = clickTip;
            words.MouseLeftButtonUp += (_, _) => clicked();
            // Tab and the arrows reach the heading, Space does as a click does
            KeyPick.Make(words, clicked, "kind:" + kind);
        }
        System.Windows.Automation.AutomationProperties.SetName(words, heading);
        var bar = new Bevel { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { foldButton, words } }, Padding = new Thickness(2, 2, 6, 2), Edges = new Thickness(0, 1, 0, 1) };
        bar.SetResourceReference(Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return bar;
    }

    /// <summary>
    /// A transport's row: the mark given (a tick, or the mark of one chosen), its picture, its name, its nation's mark
    /// and its cost. Rows that are on lie on the hover colour, as the Add Units window's; the selection colour under
    /// the mouse. A click anywhere on it, or Space, does what is given. (Its seats are not shown: WARNO counts a whole
    /// group as one seat, and every transport has one.)
    /// </summary>
    /// <param name="tall">Rows half as tall again, with a picture to match (the Transports pop-up's); the usual height otherwise.</param>
    public static Bevel Row(Unit transport, FrameworkElement mark, TextBlock name, bool isOn, Func<Unit, bool> isFirstSide, Action clicked, bool tall = false)
    {
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.VerticalAlignment = VerticalAlignment.Center;
        if (!isOn) name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        // the cost as the Add Units window shows it
        var cost = new TextBlock { Text = transport.Cost is null ? "" : UnitNumbers.Of(transport.Cost), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ToolTip = Texts.Get("Units.Stat.Cost") };
        cost.SetResourceReference(TextBlock.FontFamilyProperty, "mono");

        var cells = new Grid();
        double pictureWidth = tall ? 64 : 40;
        foreach (GridLength width in new[] { new GridLength(18), new GridLength(pictureWidth), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        cells.ColumnDefinitions[4].MinWidth = 38;
        // the nation's and the cost's columns as wide as their widest cell, column headings above the rows included, so
        // the headings line up with them
        cells.ColumnDefinitions[3].SharedSizeGroup = NationColumn;
        cells.ColumnDefinitions[4].SharedSizeGroup = CostColumn;
        Place(cells, mark, 0, 0);
        Place(cells, new UnitPicture { Source = transport.PictureSource, Factory = transport.Factory, Width = pictureWidth }, 1, 2);
        Place(cells, name, 2, 6);
        Place(cells, new NationMark(transport.Nation, isFirstSide(transport)), 3, 6);
        Place(cells, cost, 4, 6);

        var row = new Bevel { Child = cells, Padding = new Thickness(4, 2, 4, 2), MinHeight = tall ? 45 : 0, Edges = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        void ShowState()
        {
            if (isOn) row.SetResourceReference(Bevel.BackgroundProperty, "hover");
            else if (row.IsMouseOver) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else row.Background = Brushes.Transparent;
        }
        row.MouseEnter += (_, _) => ShowState();
        row.MouseLeave += (_, _) => ShowState();
        row.MouseLeftButtonUp += (_, _) => clicked();
        // Tab and the arrows reach the transports, Space does as a click does
        KeyPick.Make(row, clicked, "transport:" + transport.Descriptor);
        System.Windows.Automation.AutomationProperties.SetName(row, transport.Name);
        ShowState();
        return row;
    }

    /// <summary>
    /// The mark of one choice among several, as the app's choices in a popup draw it: a sunken square with a square in
    /// the accent colour when chosen.
    /// </summary>
    public static Grid ChoiceMark(bool chosen)
    {
        var square = new Bevel();
        square.SetResourceReference(Bevel.TopLeftProperty, "lo");
        square.SetResourceReference(Bevel.BottomRightProperty, "hi");
        square.SetResourceReference(Bevel.BackgroundProperty, "well");
        var mark = new Grid { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Children = { square } };
        if (chosen)
        {
            var dot = new System.Windows.Shapes.Rectangle { Margin = new Thickness(3) };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "accent");
            mark.Children.Add(dot);
        }
        return mark;
    }

    /// <summary>The shared width of the rows' nation column, which column headings take too.</summary>
    public const string NationColumn = "TransportNation";

    /// <summary>The shared width of the rows' cost column, which column headings take too.</summary>
    public const string CostColumn = "TransportCost";

    /// <summary>Puts a cell in its column, with a gap before it.</summary>
    private static void Place(Grid cells, FrameworkElement cell, int column, double gapBefore)
    {
        cell.Margin = new Thickness(gapBefore, 0, 0, 0);
        Grid.SetColumn(cell, column);
        cells.Children.Add(cell);
    }
}
