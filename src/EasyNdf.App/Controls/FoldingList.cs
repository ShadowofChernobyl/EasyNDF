using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EasyNdf.App.Text;

namespace EasyNdf.App.Controls;

/// <summary>A row of a <see cref="FoldingList"/>: a name, what kind of thing it is, dim, and what there is to know of it.</summary>
/// <param name="name">What it is about.</param>
/// <param name="kind">Its kind, or whatever tells two of the same name apart; empty for none.</param>
/// <param name="what">What there is to know, worked out when the row is first drawn: a list can have thousands.</param>
public sealed class ListedRow(string name, string kind, Func<string> what)
{
    private string? written;

    public string Name { get; } = name;

    public string Kind { get; } = kind;

    public string What => written ??= what();

    /// <summary>The rows a click folds out under it; none for one that only tells.</summary>
    public IReadOnlyList<ListedRow> Under { get; init; } = [];

    /// <summary>What a click on one without rows under it does; null for nothing.</summary>
    public Action? Open { get; init; }

    /// <summary>Whether its rows are folded out.</summary>
    public bool IsOpen { get; set; }
}

/// <summary>
/// A sunken list for a pop-up, such as the units a change goes with: rows of one height, eight of them, then it scrolls, so
/// the pop-up is as large for 9 rows as for 2,000, of which only those in sight are made. A row can fold out others under it.
/// </summary>
internal sealed class FoldingList : ItemsControl
{
    /// <summary>The height of every row, and how many are in sight.</summary>
    private const double RowHeight = 26;
    private const int RowsInSight = 8;

    /// <summary>How far a row under another is in, and how much room the fold marks take.</summary>
    private const double Indent = 14;

    private readonly IReadOnlyList<ListedRow> rows;
    private readonly bool folds;
    private double nameWidth, kindWidth;

    private FoldingList(IReadOnlyList<ListedRow> rows)
    {
        this.rows = rows;
        folds = rows.Any(row => row.Under.Count > 0);
        Focusable = false;
        var scroller = new FrameworkElementFactory(typeof(ScrollViewer), "Scroller");
        scroller.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        scroller.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        scroller.SetValue(ScrollViewer.CanContentScrollProperty, true);
        scroller.SetValue(MaxHeightProperty, RowHeight * RowsInSight);
        // the arrow keys and the page keys scroll it
        scroller.SetValue(FocusableProperty, true);
        scroller.SetResourceReference(FocusVisualStyleProperty, "KeyboardFocusOutline");
        scroller.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroller };
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(Row)) };
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(this, true);
        Fill();
        // the names' and kinds' columns as wide as their longest, once the font is known
        Loaded += (_, _) => MeasureColumns();
    }

    /// <summary>The list in its sunken box.</summary>
    public static Bevel Make(IReadOnlyList<ListedRow> rows, string about)
    {
        var list = new FoldingList(rows);
        AutomationProperties.SetName(list, about);
        list.MeasureColumns();
        var well = new Bevel { Child = list, Margin = new Thickness(0, 2, 0, 10) };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        return well;
    }

    private void Fill() => ItemsSource = rows.SelectMany(row => row.IsOpen ? row.Under.Select(under => new Shown(this, under, IsUnder: true)).Prepend(new Shown(this, row, IsUnder: false)) : [new Shown(this, row, IsUnder: false)]).ToList();

    /// <summary>Folds a row's own rows out or in; the list stays where it is scrolled to, and the row keeps the keyboard.</summary>
    private void Toggle(ListedRow row)
    {
        var scroller = Template.FindName("Scroller", this) as ScrollViewer;
        double offset = scroller?.VerticalOffset ?? 0;
        row.IsOpen = !row.IsOpen;
        MeasureColumns();
        Fill();
        UpdateLayout();
        scroller?.ScrollToVerticalOffset(offset);
        Dispatcher.BeginInvoke(() =>
        {
            int at = ((List<Shown>)ItemsSource).FindIndex(shown => ReferenceEquals(shown.Row, row));
            if (ItemContainerGenerator.ContainerFromIndex(at) is ContentPresenter presenter && VisualTreeHelper.GetChildrenCount(presenter) > 0) (VisualTreeHelper.GetChild(presenter, 0) as Row)?.Focus();
        }, DispatcherPriority.Input);
    }

    /// <summary>The widths of the first two columns: their longest texts', at least the usual ones, and never more than leaves room for the third.</summary>
    private void MeasureColumns()
    {
        double Longest(Func<ListedRow, string> text, double extra)
        {
            // measuring thousands of texts takes too long: the longest is among those with the most letters
            IEnumerable<(string Text, bool IsUnder)> all = rows.Select(row => (text(row), false)).Concat(rows.Where(row => row.IsOpen).SelectMany(row => row.Under).Select(row => (text(row), true)));
            return all.Distinct().OrderByDescending(each => each.Item1.Length).Take(12).Select(each => WidthOf(each.Item1) + (each.Item2 ? extra : 0)).Append(0).Max();
        }
        double names = Math.Ceiling(Longest(row => row.Name, Indent)) + (folds ? Indent : 0) + 12, kinds = Math.Ceiling(Longest(row => row.Kind, 0));
        nameWidth = Math.Clamp(names, 190, 300);
        kindWidth = kinds == 0 ? 0 : Math.Clamp(kinds + 20, 110, 170);
    }

    private double WidthOf(string text) =>
        new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Brushes.Black, 1).Width;

    /// <summary>A row as it is listed now.</summary>
    private sealed record Shown(FoldingList List, ListedRow Row, bool IsUnder);

    /// <summary>What a row looks like; made for those in sight, and used again for others as the list scrolls.</summary>
    private sealed class Row : Border
    {
        public Row()
        {
            Height = RowHeight;
            Padding = new Thickness(8, 0, 8, 0);
            BorderThickness = new Thickness(0, 0, 0, 1);
            Background = Brushes.Transparent;
            SetResourceReference(BorderBrushProperty, "line");
            SetResourceReference(FocusVisualStyleProperty, "KeyboardFocusOutline");
            DataContextChanged += (_, _) => Draw();
        }

        private Shown? Now => DataContext as Shown;

        private Action? Click => Now is not { } shown ? null : shown.Row.Under.Count > 0 ? () => shown.List.Toggle(shown.Row) : shown.Row.Open;

        private void Draw()
        {
            if (Now is not { } shown) { Child = null; return; }
            var cells = new Grid { VerticalAlignment = VerticalAlignment.Center };
            foreach (GridLength width in new[] { new GridLength(shown.List.nameWidth), new GridLength(shown.List.kindWidth), new GridLength(1, GridUnitType.Star) }) cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            double indent = (shown.List.folds ? Indent : 0) + (shown.IsUnder ? Indent : 0);
            foreach ((string text, string color, int column) in new[] { (shown.Row.Name, "ink", 0), (shown.Row.Kind, "muted", 1), (shown.Row.What, "ink", 2) })
            {
                var cell = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(column == 0 ? indent : 0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                cell.SetResourceReference(TextBlock.ForegroundProperty, color);
                Grid.SetColumn(cell, column);
                cells.Children.Add(cell);
            }
            if (shown.Row.Under.Count > 0)
            {
                var mark = new TextBlock { Text = shown.Row.IsOpen ? "▾" : "▸", VerticalAlignment = VerticalAlignment.Center };
                mark.SetResourceReference(TextBlock.ForegroundProperty, "muted");
                cells.Children.Add(mark);
            }
            Child = cells;
            Background = Brushes.Transparent;
            Focusable = Click is not null;
            Cursor = Click is null ? null : Cursors.Hand;
            string spoken = string.Join(", ", new[] { shown.Row.Name, shown.Row.Kind, shown.Row.What }.Where(part => part != ""));
            AutomationProperties.SetName(this, shown.Row.Under.Count == 0 ? spoken : spoken + ". " + Texts.Get(shown.Row.IsOpen ? "Rules.Menu.FoldGroup" : "Rules.Menu.UnfoldGroup"));
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            if (Click is not null) SetResourceReference(BackgroundProperty, "sel");
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            Background = Brushes.Transparent;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (Click is not { } click) return;
            e.Handled = true;
            click();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key is not (Key.Enter or Key.Space) || Click is not { } click) return;
            e.Handled = true;
            click();
        }
    }
}
