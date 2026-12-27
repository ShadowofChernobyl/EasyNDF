using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The choice of a battlegroup card's one transport, shared by the Add a Card window and a card's own Transport pop-up
/// (<see cref="CardTransportPopup"/>): a search box, the nation and order filters, every transport the division gives
/// the unit, by kind, and "No Transport" for a unit that can go without one. Each caller lays the parts out.
/// </summary>
/// <remarks>
/// Tuned for speed: a freedom deck gives a unit hundreds of transports, so the list's lines are made only as they
/// scroll into view, and a click makes two of them again. Keep it that way when tidying.
/// </remarks>
public sealed class TransportChoice
{
    private readonly List<Unit> offered;
    private readonly Func<Unit, bool> isFirstSide;
    private readonly HashSet<TransportKinds.Kind> folded;
    private readonly ComboBox nationChoice = new(), sortChoice = new();
    private readonly ItemsControl lines = new();

    /// <summary>The list's lines, and each transport's place among them.</summary>
    private ObservableCollection<LazyLine> shownLines = [];
    private readonly Dictionary<string, int> placeOf = new(StringComparer.Ordinal);

    /// <summary>The nation and the order the transports were last shown in, while the app runs.</summary>
    private static (string Nation, string Order) lastFilters = ("", "");

    /// <summary>The parts of the choice, filled and with the card's transport marked.</summary>
    /// <param name="rule">How the division has the unit: its transports, and whether it can go without one.</param>
    /// <param name="chosen">The transport chosen at first; null for none.</param>
    /// <param name="units">The source's units by descriptor.</param>
    /// <param name="isFirstSide">Whether a unit is on the game's first side, for its nation's mark.</param>
    /// <param name="folded">The kinds folded away, kept by the caller for as long as it likes.</param>
    /// <param name="searched">The text the search box starts with.</param>
    /// <param name="listHeight">The most the list grows to before it scrolls.</param>
    public TransportChoice(DivisionUnit rule, string? chosen, IReadOnlyDictionary<string, Unit> units, Func<Unit, bool> isFirstSide,
        HashSet<TransportKinds.Kind> folded, string searched = "", double listHeight = double.PositiveInfinity)
    {
        this.isFirstSide = isFirstSide;
        this.folded = folded;
        Chosen = chosen;
        offered = [.. rule.Transports.Select(units.GetValueOrDefault).OfType<Unit>()];
        SearchBox = TransportListParts.Search(() => ShowList(keepPlace: false));
        Filters = TransportListParts.Filters(nationChoice, sortChoice, offered, lastFilters.Nation, lastFilters.Order, () =>
        {
            lastFilters = (TransportListParts.NationOf(nationChoice), UnitOrder.Chosen(sortChoice));
            ShowList(keepPlace: false);
        });
        List = TransportListParts.LazyWell(lines, listHeight, headings: null);
        lines.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.ClickCount == 2 && Chosen is not null && RowAt(e.OriginalSource as DependencyObject) == Chosen) DoubleClicked?.Invoke();
        }), handledEventsToo: true);
        if (rule.AvailableWithoutTransport)
        {
            NoTransport = new RadioButton
            {
                Content = Texts.Get("Divisions.Battlegroup.AddCard.NoTransport"), IsChecked = chosen is null,
                Style = (Style)Application.Current.FindResource("PopupRadio"), Padding = new Thickness(0, 2, 0, 2), Margin = new Thickness(0, 6, 0, 0),
                ToolTip = Texts.Get("Divisions.Transports.NoneNeeded.Tip"),
            };
            NoTransport.Checked += (_, _) => Choose(null);
        }
        if (searched != "") SearchBox.Text = searched;
        else ShowList(keepPlace: false);
    }

    /// <summary>The transport chosen, by its descriptor; null for none.</summary>
    public string? Chosen { get; private set; }

    /// <summary>Raised when another transport is chosen, or none.</summary>
    public event Action? Changed;

    /// <summary>Raised by a double-click on a transport, which its first click has chosen.</summary>
    public event Action? DoubleClicked;

    /// <summary>The search box.</summary>
    public TextBox SearchBox { get; }

    /// <summary>The nation and order filters, side by side.</summary>
    public Grid Filters { get; }

    /// <summary>The list, in its sunken well.</summary>
    public Bevel List { get; }

    /// <summary>"No Transport", for under the list; null when the division gives the unit no such choice.</summary>
    public RadioButton? NoTransport { get; }

    /// <summary>Chooses a transport, or none: only its line and that of the one before are made again, so the list stays where it is.</summary>
    private void Choose(string? transport)
    {
        if (transport == Chosen) return;
        string? before = Chosen;
        Chosen = transport;
        if (NoTransport is not null) NoTransport.IsChecked = transport is null;
        foreach (string? each in new[] { before, transport })
            if (each is not null && placeOf.TryGetValue(each, out int place)) shownLines[place] = new LazyLine(shownLines[place].Make);
        Changed?.Invoke();
    }

    /// <summary>The list again: each kind's heading, then its transports unless it is folded away, as the search and the filters leave them.</summary>
    /// <param name="keepPlace">Whether it stays where it was scrolled to, as after a fold.</param>
    private void ShowList(bool keepPlace)
    {
        List<Unit> shown = TransportListParts.Shown(offered, SearchBox, nationChoice, sortChoice);
        var made = new ObservableCollection<LazyLine>();
        placeOf.Clear();
        foreach (IGrouping<TransportKinds.Kind, Unit> kind in shown.GroupBy(TransportKinds.KindOf).OrderBy(group => group.Key))
        {
            TransportKinds.Kind key = kind.Key;
            made.Add(new LazyLine(() => TransportListParts.KindHeading(key, folded.Contains(key), () =>
            {
                if (!folded.Remove(key)) folded.Add(key);
                ShowList(keepPlace: true);
            }, Texts.Number(offered.Count(transport => TransportKinds.KindOf(transport) == key)), null, null)));
            if (folded.Contains(key)) continue;
            foreach (Unit transport in kind)
            {
                placeOf[transport.Descriptor] = made.Count;
                made.Add(new LazyLine(() => Row(transport)));
            }
        }
        if (shown.Count == 0) made.Add(new LazyLine(() => TransportListParts.Note(Texts.Get("Divisions.Transports.Popup.NoneFound"))));
        var scroller = lines.Template?.FindName("Scroller", lines) as ScrollViewer;
        double offset = keepPlace ? scroller?.VerticalOffset ?? 0 : 0;
        shownLines = made;
        lines.ItemsSource = made;
        if (scroller is not null) scroller.Dispatcher.BeginInvoke(() => scroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>A transport's row, marked when it is the one chosen; a click chooses it.</summary>
    private Bevel Row(Unit transport)
    {
        bool isChosen = Chosen == transport.Descriptor;
        var name = new TextBlock { Text = transport.Name, ToolTip = transport.Name };
        Bevel row = TransportListParts.Row(transport, TransportListParts.ChoiceMark(isChosen), name, isChosen, isFirstSide, () => Choose(transport.Descriptor));
        row.Tag = new RowOf(transport.Descriptor);
        return row;
    }

    /// <summary>What marks a transport's row, for a click to be told from one on a kind's heading.</summary>
    private sealed record RowOf(string Transport);

    /// <summary>The transport whose row a part belongs to; null outside a row.</summary>
    private static string? RowAt(DependencyObject? part)
    {
        for (DependencyObject? at = part; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is Bevel { Tag: RowOf row }) return row.Transport;
        return null;
    }
}
