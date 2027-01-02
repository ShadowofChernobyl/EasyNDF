using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// A division's Official Battlegroup, as the game's Battlegroups list shows it: its activation points at the top, then
/// its cards in rows, one a type, in the order the game shows them. Each card is a unit's tile with the units in it, its
/// veterancy and its transport. What would stop GenerateMod (see <see cref="BattlegroupCheck"/>) is listed above the
/// rows, and the cards it is about are outlined. The cards are changed in place: dragged within their row to change
/// the order, taken out with the × on their corner, their menu or the Delete key, and added with the + at the row's end.
/// Undo takes any of these back, so none asks first.
/// </summary>
public static class BattlegroupView
{
    /// <summary>The view of a division's battlegroup.</summary>
    /// <param name="division">The division, as the open mod has it, with its battlegroup.</param>
    /// <param name="units">The source's units by descriptor.</param>
    /// <param name="game">The game the units are from.</param>
    /// <param name="selection">Which unit is selected: a click on a card selects its unit.</param>
    /// <param name="columns">How many tiles across, as in a division's Cards view.</param>
    /// <param name="editing">What changes the battlegroup, saved in the open mod.</param>
    /// <param name="addClicked">What a row's + does, given the + and the row's type: Add a Card.</param>
    /// <param name="folded">The types folded away, by code.</param>
    /// <param name="foldClicked">Folds a type away, or brings it back, when its fold button is clicked.</param>
    /// <param name="hasPlace">
    /// Whether the division has a battlegroup to show and change: one of the game's, or the mod's new division's, which
    /// gets one with its first card. A game division the source gives none cannot get one (no rule could write it).
    /// </param>
    /// <param name="tried">The places of the cards Generation Settings being tried add, outlined in the accent colour.</param>
    /// <param name="whyChosen">Why a generated card was chosen, for its tooltip: "anti-air · good value".</param>
    public static FrameworkElement Build(Division division, IReadOnlyDictionary<string, Unit> units, GameTitle game, UnitSelection selection, int columns,
        IBattlegroupEditing editing, Action<FrameworkElement, string> addClicked, IReadOnlySet<string> folded, Action<string> foldClicked, bool hasPlace,
        IReadOnlySet<int>? tried = null, Func<GeneratedCard, string>? whyChosen = null, IReadOnlyList<string>? tabOrder = null)
    {
        // Steel Division 2's decks are laid out differently, and are not read
        if (game != GameTitle.Warno) return Muted(Texts.Get("Divisions.Battlegroup.NotForThisGame", ("game", game.Name)));
        if (!hasPlace) return Muted(Texts.Get("Divisions.Battlegroup.None", ("division", division.Name)));
        IReadOnlyList<BattlegroupCard> cards = division.Battlegroup?.Cards ?? [];

        var view = new StackPanel();
        Fill(view, cards, division, units, game, selection, columns, editing, addClicked, folded, foldClicked, tried, whyChosen, tabOrder);
        return view;
    }

    /// <summary>
    /// Brings a view <see cref="Build"/> made up to date after a change to nothing but the battlegroup's cards: the
    /// tiles of the cards that stay are kept as they are, and only the others, the headings and the line at the top are
    /// made. Tuned for speed: made again whole, the view took half the time of adding or taking out a card. Keep it that
    /// way when tidying.
    /// </summary>
    /// <returns>Whether it could; when not, nothing was changed, and the view is to be built again.</returns>
    public static bool Update(StackPanel view, Division division, IReadOnlyDictionary<string, Unit> units, GameTitle game, UnitSelection selection, int columns,
        IBattlegroupEditing editing, Action<FrameworkElement, string> addClicked, IReadOnlySet<string> folded, Action<string> foldClicked, IReadOnlyList<string>? tabOrder)
    {
        // a generated battlegroup's tiles say why each was chosen, and a card of an unknown unit has no tile
        if (division.Battlegroup is not { Generated: null, Cards: var cards } || !cards.All(card => units.ContainsKey(card.Unit))) return false;
        List<UniformGrid> rows = [.. view.Children.OfType<UniformGrid>()];
        if (!rows.All(row => row.Tag is Row && row.Columns == columns && row.Children.Cast<UIElement>().Take(row.Children.Count - 1).All(tile => tile is Border { Tag: CardPlace }))) return false;
        Fill(view, cards, division, units, game, selection, columns, editing, addClicked, folded, foldClicked, null, null, tabOrder);
        return true;
    }

    /// <summary>Puts what the view shows into it: rows of tiles it has already are kept, and changed only where their cards did.</summary>
    private static void Fill(StackPanel view, IReadOnlyList<BattlegroupCard> cards, Division division, IReadOnlyDictionary<string, Unit> units, GameTitle game, UnitSelection selection, int columns,
        IBattlegroupEditing editing, Action<FrameworkElement, string> addClicked, IReadOnlySet<string> folded, Action<string> foldClicked,
        IReadOnlySet<int>? tried, Func<GeneratedCard, string>? whyChosen, IReadOnlyList<string>? tabOrder)
    {
        string? TypeOf(string unit) => units.TryGetValue(unit, out Unit? found) ? found.Factory : null;
        List<BattlegroupProblem> problems = BattlegroupCheck.Problems(cards, division, TypeOf);
        HashSet<int> outlined = [.. problems.SelectMany(problem => problem.Cards)];
        Dictionary<string, UniformGrid> rowsBefore = view.Children.OfType<UniformGrid>().ToDictionary(row => ((Row)row.Tag).Type, StringComparer.Ordinal);
        // the parts in their order, top to bottom
        var parts = new List<UIElement>();
        parts.Add(PointsLine(BattlegroupCheck.Points(cards, division, TypeOf), division.ActivationPoints, cards.Count));
        if (cards.Count == 0) parts.Add(Muted(Texts.Get("Divisions.Battlegroup.Empty")));
        if (problems.Count > 0) parts.Add(ProblemsBox(problems, units));
        string firstSide = UnitNames.SidesOf(game)[0];
        // the rows in the order of the Armory's tabs (a mod's own order), then any other type
        IReadOnlyList<string> types = UnitNames.FactoriesOf(game, units.Values);
        if (tabOrder is { Count: > 0 }) types = [.. tabOrder.Where(types.Contains), .. types.Where(type => !tabOrder.Contains(type))];
        foreach (string type in types)
        {
            List<int> places = [.. Enumerable.Range(0, cards.Count).Where(place => TypeOf(cards[place].Unit) == type)];
            int room = division.Costs.TryGetValue(type, out IReadOnlyList<int>? costs) ? costs.Count : 0;
            // a type the division has no room for, and no card of, has no row
            if (places.Count == 0 && room == 0) continue;
            bool isFolded = folded.Contains(type);
            parts.Add(TypeHeading(type, places.Count, room, isFolded, foldClicked));
            if (isFolded) continue;
            if (!rowsBefore.TryGetValue(type, out UniformGrid? tiles))
            {
                // the + after the row's last card; dropped on, a card goes to the row's end
                var end = new CardPlace(0, type, null);
                tiles = new UniformGrid { Columns = columns, Margin = new Thickness(CardRowView.Gap / 2), Tag = new Row(type, end) };
                tiles.Children.Add(AddTile(type, end, addClicked, editing, units.Values.FirstOrDefault()));
            }
            // the cards at the row's start and end that are as they were keep their tiles
            List<CardPlace> before = [.. tiles.Children.OfType<Border>().Select(tile => tile.Tag).OfType<CardPlace>()];
            int first = 0, last = 0;
            while (first < before.Count && first < places.Count && before[first].Card == cards[places[first]]) first++;
            while (last < before.Count - first && last < places.Count - first && before[^(last + 1)].Card == cards[places[^(last + 1)]]) last++;
            tiles.Children.RemoveRange(first, before.Count - first - last);
            for (int at = first; at < places.Count - last; at++)
            {
                int place = places[at];
                string? why = division.Battlegroup?.Generated is { } generated && place < generated.Count ? whyChosen?.Invoke(generated[place]) : null;
                tiles.Children.Insert(at, Card(cards[place], new CardPlace(place, type, cards[place]), division, units, firstSide, selection, why, editing));
            }
            for (int at = 0; at < places.Count; at++)
            {
                if (tiles.Children[at] is not Border { Tag: CardPlace card } outline) continue;
                card.Place = places[at];
                card.IsLast = places[at] == cards.Count - 1;
                if (outlined.Contains(places[at])) outline.SetResourceReference(Border.BorderBrushProperty, "warn");
                else if (tried?.Contains(places[at]) == true) outline.SetResourceReference(Border.BorderBrushProperty, "accent");
                else outline.ClearValue(Border.BorderBrushProperty);
            }
            ((Row)tiles.Tag).End.Place = places.Count > 0 ? places[^1] + 1 : cards.Count;
            parts.Add(tiles);
        }
        // the rows kept stay in the view throughout: taken out and put back, they would be laid out and drawn again
        foreach (UIElement gone in view.Children.Cast<UIElement>().Except(parts).ToList()) view.Children.Remove(gone);
        for (int at = 0; at < parts.Count; at++)
            if (at >= view.Children.Count || !ReferenceEquals(view.Children[at], parts[at])) view.Children.Insert(at, parts[at]);
    }

    /// <summary>What a row of tiles is for: its type, and the place a card dropped on its + goes to.</summary>
    private sealed record Row(string Type, CardPlace End);

    /// <summary>
    /// The line at the top: "Activation Points 31/50", the points in the warning colour when they are more than the
    /// division has, and how many cards at the right.
    /// </summary>
    private static Bevel PointsLine(int points, int? allowed, int cards)
    {
        var label = new TextBlock { Text = Texts.Get("Divisions.Battlegroup.Points"), VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var value = new TextBlock
        {
            Text = Texts.Number(points) + "/" + UnitNumbers.Of(allowed), FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        if (allowed is int most && points > most) value.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        var count = new TextBlock { Text = Texts.Count("Divisions.Battlegroup.CardCount", cards), VerticalAlignment = VerticalAlignment.Center };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        DockPanel.SetDock(count, Dock.Right);
        DockPanel.SetDock(label, Dock.Left);
        var line = new Bevel { Child = new DockPanel { Children = { count, label, value } }, Padding = new Thickness(10, 6, 10, 6), Edges = new Thickness(0, 0, 0, 1) };
        line.SetResourceReference(Bevel.BottomRightProperty, "line");
        return line;
    }

    /// <summary>What would stop GenerateMod, a line each, in a box edged in the warning colour.</summary>
    private static Border ProblemsBox(IEnumerable<BattlegroupProblem> problems, IReadOnlyDictionary<string, Unit> units)
    {
        var lines = new StackPanel();
        // cards of units the source does not have, said once for all of them: what to do is the same for each
        List<string> unknown = [.. problems.Where(problem => IsUnknownUnit(problem, units)).Select(problem => problem.Subject).Distinct()];
        if (unknown.Count > 1) lines.Children.Add(ProblemLine(UnknownUnitsText(unknown, units)));
        foreach (BattlegroupProblem problem in problems.Where(problem => unknown.Count <= 1 || !IsUnknownUnit(problem, units)))
            lines.Children.Add(ProblemLine(ProblemText(problem, units)));
        var box = new Border { Child = lines, BorderThickness = new Thickness(1), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(10, 8, 10, 4) };
        box.SetResourceReference(Border.BorderBrushProperty, "warn");
        return box;
    }

    /// <summary>Several cards of units the source does not have, in one line: how many, the first five, and what to do.</summary>
    /// <param name="unknown">The units the source does not have.</param>
    /// <param name="units">The source's units, which tell the file a mod adds units to.</param>
    public static string UnknownUnitsText(IReadOnlyList<string> unknown, IReadOnlyDictionary<string, Unit> units) => Texts.Get("Divisions.Battlegroup.Problem.UnitsUnknown",
        ("count", Texts.Number(unknown.Count)), ("units", string.Join(", ", unknown.Take(5).Select(ShortName)) + (unknown.Count > 5 ? "…" : "")),
        ("file", UnitChangeRules.UnitsFileOf(units.Values)));

    /// <summary>A line of the problems box, with the warning sign.</summary>
    private static TextBlock ProblemLine(string text)
    {
        var line = new TextBlock { Text = "⚠ " + text, TextWrapping = TextWrapping.Wrap };
        line.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        return line;
    }

    /// <summary>
    /// Whether a problem is a card of a unit the source does not have at all. A mod adds such a unit with its rules on
    /// the units file (<see cref="UnitChangeRules.UnitsFileOf"/>), which the Armory runs only when that file is on the Files tab.
    /// </summary>
    private static bool IsUnknownUnit(BattlegroupProblem problem, IReadOnlyDictionary<string, Unit> units) =>
        problem.Kind == BattlegroupProblemKind.UnitNotInDivision && !units.ContainsKey(problem.Subject);

    /// <summary>A unit's descriptor without "Descriptor_Unit_": "YS_Doomsday".</summary>
    public static string ShortName(string descriptor) =>
        descriptor.StartsWith("Descriptor_Unit_", StringComparison.Ordinal) ? descriptor["Descriptor_Unit_".Length..] : descriptor;

    /// <summary>One problem in words: "M1A1 ABRAMS: 7 cards, the division allows 6."</summary>
    public static string ProblemText(BattlegroupProblem problem, IReadOnlyDictionary<string, Unit> units)
    {
        string unit = units.TryGetValue(problem.Subject, out Unit? found) ? found.Name : problem.Subject;
        string transport = problem.Transport is string each && units.TryGetValue(each, out Unit? ride) ? ride.Name : problem.Transport ?? "";
        return problem.Kind switch
        {
            BattlegroupProblemKind.UnitNotInDivision when found is null => Texts.Get("Divisions.Battlegroup.Problem.UnitUnknown", ("unit", ShortName(unit)), ("file", UnitChangeRules.UnitsFileOf(units.Values))),
            BattlegroupProblemKind.UnitNotInDivision => Texts.Get("Divisions.Battlegroup.Problem.UnitNotInDivision", ("unit", unit)),
            BattlegroupProblemKind.NeedsTransport => Texts.Get("Divisions.Battlegroup.Problem.NeedsTransport", ("unit", unit)),
            BattlegroupProblemKind.TransportNotAllowed => Texts.Get("Divisions.Battlegroup.Problem.TransportNotAllowed", ("unit", unit), ("transport", transport)),
            BattlegroupProblemKind.VeterancyNotOffered => Texts.Get("Divisions.Battlegroup.Problem.VeterancyNotOffered", ("unit", unit), ("level", problem.Count)),
            BattlegroupProblemKind.TooManyCardsOfUnit => Texts.Get("Divisions.Battlegroup.Problem.TooManyCardsOfUnit", ("unit", unit), ("count", problem.Count), ("allowed", problem.Allowed)),
            BattlegroupProblemKind.TooManyCardsOfType => Texts.Get("Divisions.Battlegroup.Problem.TooManyCardsOfType",
                ("type", UnitNames.Factory(problem.Subject)), ("count", problem.Count), ("allowed", problem.Allowed)),
            _ => Texts.Get("Divisions.Battlegroup.Problem.TooManyPoints", ("count", Texts.Number(problem.Count)), ("allowed", Texts.Number(problem.Allowed))),
        };
    }

    /// <summary>
    /// A type's heading, as in a division's Cards view: the fold button (▾, or ▸ when folded), its name in bold, and
    /// how many cards it has of how many the division has room for, dim; in the caution colour when full, the warning
    /// colour when over.
    /// </summary>
    private static Bevel TypeHeading(string type, int cards, int room, bool isFolded, Action<string> foldClicked)
    {
        var fold = new Button
        {
            Content = isFolded ? "▸" : "▾", Style = (Style)Application.Current.FindResource("HeadingButton"), Padding = new Thickness(0), Width = 20,
            Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Texts.Get(isFolded ? "Divisions.Battlegroup.Unfold.Tip" : "Divisions.Heading.Fold.Tip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(fold, (string)fold.ToolTip);
        fold.Click += (_, _) => foldClicked(type);
        var name = new TextBlock { Text = UnitNames.Factory(type), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        var count = new TextBlock
        {
            Text = Texts.Number(cards) + "/" + Texts.Number(room), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Texts.Get("Divisions.Battlegroup.TypeCount.Tip"),
        };
        count.SetResourceReference(TextBlock.ForegroundProperty, cards > room ? "warn" : cards == room ? "caution" : "muted");
        var heading = new Bevel { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { fold, name, count } }, Padding = new Thickness(4, 3, 8, 3), Edges = new Thickness(0, 1, 0, 1) };
        heading.SetResourceReference(Bevel.TopLeftProperty, "hi");
        heading.SetResourceReference(Bevel.BottomRightProperty, "lo");
        heading.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return heading;
    }

    /// <summary>
    /// One card: its unit's tile with the units in the card (as the division gives them at its veterancy), its
    /// veterancy and its transport. A unit the source does not have shows as its descriptor.
    /// </summary>
    /// <param name="at">Where it is, which changes as cards before it come and go: read when it is clicked, not before.</param>
    private static FrameworkElement Card(BattlegroupCard card, CardPlace at, Division division, IReadOnlyDictionary<string, Unit> units,
        string firstSide, UnitSelection selection, string? why, IBattlegroupEditing editing)
    {
        if (!units.TryGetValue(card.Unit, out Unit? unit)) return Muted(card.Unit);
        var tile = new UnitTile(unit, unit.Side == firstSide, selection);
        string? transport = card.Transport is null ? null : units.TryGetValue(card.Transport, out Unit? ride) ? ride.Name : card.Transport;
        string tip = transport is null
            ? Texts.Get("Divisions.Battlegroup.Card.Tip", ("unit", unit.Name), ("level", card.Veterancy))
            : Texts.Get("Divisions.Battlegroup.CardInTransport.Tip", ("unit", unit.Name), ("level", card.Veterancy), ("transport", transport));
        // a generated card says why it was chosen; it can't be dragged, as its place is chosen again at each export
        string more = why is null ? Texts.Get("Divisions.Battlegroup.Drag.Tip") : Texts.Get("Divisions.Battlegroup.Generation.Chosen.Tip", ("why", why));
        // the game's own cards all have Number 1; another (a mod's, such as YSM's 999) is kept, and said
        if (card.Number != 1) tip += "\n" + Texts.Get("Divisions.Battlegroup.CardNumber.Tip", ("number", card.Number));
        tile.ShowBattlegroupCard(UnitsInCard(card, division), transport, tip + "\n" + more);
        // its veterancy and transport, chosen on the strip and the button at the picture's right, as on a division's tile
        if (division.Units.FirstOrDefault(each => each.Unit == card.Unit) is DivisionUnit rule)
        {
            if (DivisionNames.UnitsAtEachVeterancy(rule) is { Count: > 0 } counts)
                tile.ShowVeterancyChoice(counts, card.Veterancy, level => editing.ChangeCard(at.Place, card with { Veterancy = level }));
            if (rule.Transports.Count > 0)
                tile.ShowTransports(card.Transport is not null, TransportTip(transport), button => CardTransportPopup.Open(button, unit, division.Name, rule, card.Transport, units,
                    each => each.Side == firstSide, chosen => editing.ChangeCard(at.Place, card with { Transport = chosen })));
        }
        tile.ShowTakeOut(Texts.Get("Divisions.Battlegroup.TakeOut.Tip"), () => editing.TakeOutCard(at.Place));
        var holder = new Grid { Children = { tile, DropMark() } };
        var outline = new Border { Child = holder, Margin = new Thickness(CardRowView.Gap / 2 - 1), BorderThickness = new Thickness(1), Tag = at };
        outline.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            selection.Selected = unit;
            Menus.Show(outline,
            [
                new MenuChoice(Texts.Get("Divisions.Battlegroup.TakeOut"), () => editing.TakeOutCard(at.Place), Tip: Texts.Get("Divisions.Battlegroup.TakeOut.Tip")),
                Menus.Line,
                new MenuChoice(Texts.Get("Divisions.Battlegroup.MoveEarlier"), () => editing.MoveCard(at.Place, at.Place - 1), IsEnabled: at.Place > 0),
                new MenuChoice(Texts.Get("Divisions.Battlegroup.MoveLater"), () => editing.MoveCard(at.Place, at.Place + 1), IsEnabled: !at.IsLast),
            ]);
        };
        MakeDraggable(outline, tile, at, editing);
        return outline;
    }

    /// <summary>The unit's tile in a card's place; null for the + at a row's end, or a unit the source does not have.</summary>
    public static UnitTile? TileIn(UIElement place) => place is Border { Tag: CardPlace, Child: Grid { Children: [UnitTile tile, ..] } } ? tile : null;

    /// <summary>The place in the battlegroup of the card a part of its tile belongs to; null outside a card.</summary>
    public static int? PlaceOf(DependencyObject part)
    {
        for (DependencyObject? at = part; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is Border { Tag: CardPlace card }) return card.Place;
        return null;
    }

    /// <summary>The transport button's tooltip: the card's transport, or that it has none.</summary>
    private static string TransportTip(string? transport) => transport is null
        ? Texts.Get("Divisions.Battlegroup.Transport.None.Tip")
        : Texts.Get("Divisions.Battlegroup.Transport.Tip", ("transport", transport));

    /// <summary>Where a card is in the battlegroup, and its row's type: what a drag carries, and what a drop is onto.</summary>
    private sealed class CardPlace(int place, string type, BattlegroupCard? card)
    {
        /// <summary>Its place in the battlegroup, which changes as cards before it come and go.</summary>
        public int Place { get; set; } = place;

        /// <summary>Whether it is the battlegroup's last card.</summary>
        public bool IsLast { get; set; }

        public string Type { get; } = type;

        /// <summary>The card shown there; null for the + at a row's end.</summary>
        public BattlegroupCard? Card { get; } = card;
    }

    /// <summary>The bar at a card's left that shows a card dropped there goes before it; hidden until a card is dragged over.</summary>
    private static Rectangle DropMark()
    {
        var mark = new Rectangle { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-5, 0, 0, 0), Visibility = Visibility.Collapsed };
        mark.SetResourceReference(Shape.FillProperty, "accent");
        return mark;
    }

    /// <summary>
    /// A card dragged within its row: pressed and moved a little, it is carried; over another card of the row, a bar
    /// shows it goes before that one; dropped, it is moved there. A card cannot leave its row, as its type is the row's.
    /// </summary>
    private static void MakeDraggable(Border outline, UnitTile tile, CardPlace place, IBattlegroupEditing editing)
    {
        Point? pressedAt = null;
        // not on the ×, the veterancy strip or the transport button, whose presses are clicks of their own
        tile.PreviewMouseLeftButtonDown += (_, e) => pressedAt = tile.IsOnButton(e.OriginalSource) ? null : e.GetPosition(outline);
        tile.PreviewMouseLeftButtonUp += (_, _) => pressedAt = null;
        tile.PreviewMouseMove += (_, e) =>
        {
            if (pressedAt is not Point start || e.LeftButton != MouseButtonState.Pressed) return;
            Vector moved = e.GetPosition(outline) - start;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            pressedAt = null;
            DragDrop.DoDragDrop(outline, new DataObject(typeof(CardPlace), new CardPlace(place.Place, place.Type, place.Card)), DragDropEffects.Move);
        };
        AcceptDrops(outline, place, editing);
    }

    /// <summary>
    /// Lets cards of a row be dropped on <paramref name="target"/>, which stands for a place in the battlegroup: a card
    /// dropped goes there, before the card that was there (the row's end, for its +).
    /// </summary>
    private static void AcceptDrops(Border target, CardPlace place, IBattlegroupEditing editing)
    {
        target.AllowDrop = true;
        Rectangle? mark = (target.Child as Grid)?.Children.OfType<Rectangle>().FirstOrDefault();
        CardPlace? Dragged(DragEventArgs e) => e.Data.GetData(typeof(CardPlace)) is CardPlace dragged && dragged.Type == place.Type ? dragged : null;
        target.DragOver += (_, e) =>
        {
            e.Effects = Dragged(e) is not null ? DragDropEffects.Move : DragDropEffects.None;
            if (mark is not null) mark.Visibility = e.Effects == DragDropEffects.Move ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        };
        target.DragLeave += (_, _) => { if (mark is not null) mark.Visibility = Visibility.Collapsed; };
        target.Drop += (_, e) =>
        {
            if (mark is not null) mark.Visibility = Visibility.Collapsed;
            if (Dragged(e) is not CardPlace dragged) return;
            e.Handled = true;
            // the cards after the one taken out move up one, so a place after it is one less
            int to = dragged.Place < place.Place ? place.Place - 1 : place.Place;
            if (to != dragged.Place) editing.MoveCard(dragged.Place, to);
        };
    }

    /// <summary>
    /// The + at a row's end, dashed as the division's cost buttons' +: a click opens Add a Card for the row's type, and
    /// a card dropped on it goes to the row's end. It is the size of a card: a card it holds unseen gives it its size,
    /// so a row with no card has a + as tall as the others' cards.
    /// </summary>
    /// <param name="sizedLike">A unit whose card, unseen, sizes the +; null for none, when it is 70 pixels high at least.</param>
    private static Border AddTile(string type, CardPlace end, Action<FrameworkElement, string> addClicked, IBattlegroupEditing editing, Unit? sizedLike)
    {
        var plus = new TextBlock { Text = "+", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        plus.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var dashes = new Rectangle { StrokeThickness = 1, StrokeDashArray = [4, 3] };
        dashes.SetResourceReference(Shape.StrokeProperty, "hi");
        var holder = new Grid { Children = { dashes, plus, DropMark() }, MinHeight = 70, Background = Brushes.Transparent };
        if (sizedLike is not null)
            holder.Children.Insert(0, new UnitTile(sizedLike, firstSide: true, new UnitSelection()) { Visibility = Visibility.Hidden, IsHitTestVisible = false, Focusable = false });
        var tile = new Border { Child = holder, Margin = new Thickness(CardRowView.Gap / 2), Cursor = Cursors.Hand, ToolTip = Texts.Get("Divisions.Battlegroup.AddCard.Tip") };
        tile.MouseEnter += (_, _) =>
        {
            plus.SetResourceReference(TextBlock.ForegroundProperty, "accent");
            dashes.SetResourceReference(Shape.StrokeProperty, "accent");
        };
        tile.MouseLeave += (_, _) =>
        {
            plus.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            dashes.SetResourceReference(Shape.StrokeProperty, "hi");
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            addClicked(tile, type);
        };
        AcceptDrops(tile, end, editing);
        return tile;
    }

    /// <summary>The units in a card, as its division gives them at its veterancy; "?" when the division does not have the unit.</summary>
    private static string UnitsInCard(BattlegroupCard card, Division division)
    {
        DivisionUnit? rule = division.Units.FirstOrDefault(each => each.Unit == card.Unit);
        if (rule?.UnitsPerCard is not int perCard || card.Veterancy < 0 || card.Veterancy >= rule.VeterancyMultipliers.Count) return "?";
        return Texts.Number(DivisionNames.UnitsAt(perCard, rule.VeterancyMultipliers[card.Veterancy]));
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return block;
    }
}
