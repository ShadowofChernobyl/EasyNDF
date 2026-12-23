using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Text;
using EasyNdf.Data.Models;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// The Armory's Add Turret window (see the XAML): a ground vehicle's or an aircraft's new turret, where on the model it
/// fires from, how far it fires and aims, on two graphs of the unit's outline (<see cref="TurretGraph"/>). The model is
/// read while it is open: until it is, Add waits. The point picked decides the kind: one on a turret part no turret uses
/// (tourelle_0N, up to the fifth, the last the game aims by name) turns with it; any other is fixed; a plane's bomb bay
/// drops bombs, with no arc or aim. An aircraft's can also fire from the model's next free mounts for hung weapons.
/// </summary>
public partial class AddTurretWindow : UserControl
{
    /// <summary>
    /// The turret chosen: its text as the loadout writes it, where it fires from (a point of the model, or "as" / "aa"
    /// for the next free mounts), and the turret part of the model that turns it (the N of tourelle_0N); 0 when none does;
    /// and how far it fires or turns each way, aims up and down, in degrees.
    /// </summary>
    public sealed record Choice(string Text, string FiresFrom, int AimedPart, double Arc = 0, double Up = 0, double Down = 0);

    /// <summary>
    /// A turret being edited: its place in the loadout; where it fires from (a turret added's point, or for one of the
    /// unit's own the start of its points' names, "fx_tourelle1_tir_"); whether it turns; whether only its arc and aim
    /// can change (one of the unit's own: its point and kind are its model's); its arc and aim; and how far up its gun
    /// rests, in degrees.
    /// </summary>
    public sealed record Editing(int Turret, string? Point, bool Turns, bool Locked, double Arc, double Up, double Down, double Rest = 0);

    /// <summary>
    /// An aircraft's own: whether it is a helicopter, and how many weapons its carriage hangs already, besides air-to-air
    /// ones (on the model's mounts as_1_*, as_2_*...) and air-to-air (aa_1_*...), the turrets added before counted in.
    /// </summary>
    public sealed record Aircraft(bool Helicopter, int Hung, int AirToAir);

    /// <summary>A place in the Fires From list: what the turret fires from, whether it turns or is a bomb bay, and where it is on the model.</summary>
    private sealed record Spot(string FiresFrom, bool Turns, bool Bombs, Vector3? Place);

    /// <summary>The highest turret part the game's depictions aim (DepictionOperator_Turret_5_Aim).</summary>
    private const int HighestAimedPart = 5;
    private Data.Game.GameTitle game = Data.Game.GameTitle.Warno;

    private readonly TurretGraph arcGraph = new(TurretGraph.View.Arc), elevationGraph = new(TurretGraph.View.Elevation);
    private Action<Choice> added = _ => { };
    private IReadOnlySet<int> used = new HashSet<int>();
    private int fixedNumber;
    private double speed;
    private int? freePart;
    private Aircraft? air;
    private ModelSketch? sketch;
    private bool reading;
    private int opened;
    private double arc, up, down;
    private Spot? before;
    private Editing? editing;

    /// <summary>Whether the graphs turn round the turret's center rather than its firing point: as last chosen, while the app runs.</summary>
    private static bool onCenters;

    /// <summary>The number being typed: which, its value before, and the box it is typed in; null when none is.</summary>
    private (string Value, double Was, TextBox Box)? typing;

    public AddTurretWindow()
    {
        InitializeComponent();
        ArcRoom.Children.Insert(0, arcGraph);
        ElevationRoom.Children.Insert(0, elevationGraph);
        foreach (TurretGraph graph in (TurretGraph[])[arcGraph, elevationGraph])
        {
            graph.ValueSet += Set;
            graph.TypeAsked += Type;
            graph.PointPicked += index => FiresFromBox.SelectedIndex = index;
            graph.Drawn += PlaceBox;
        }
        foreach (TextBox box in (TextBox[])[ArcBox, UpBox, DownBox])
        {
            box.TextChanged += Typed;
            box.LostKeyboardFocus += (_, _) => { if (typing?.Box == box) Finish(keep: true); };
        }
        PreviewKeyDown += KeyPressed;
        Backdrop.SizeChanged += (_, _) => DialogFit.Keep(Box, Backdrop, 740);
    }

    /// <summary>Opens the window for a unit.</summary>
    /// <param name="unitName">The unit's name, for the title.</param>
    /// <param name="model">Its model drawn flat, read in the background; null when the model can't be read.</param>
    /// <param name="usedParts">The turret numbers its turrets have (the N of their tourelleN), which a turning turret can't take.</param>
    /// <param name="nextNumber">The number a fixed turret takes: the next after the unit's turrets.</param>
    /// <param name="turnSpeed">How fast a turning turret turns: as the unit's first turret does.</param>
    /// <param name="aircraft">The aircraft's own (<see cref="Aircraft"/>); null for a ground vehicle.</param>
    /// <param name="onAdd">Adds the turret chosen.</param>
    /// <param name="forGame">
    /// The game the turret is written for: in Steel Division 2 a turret part turns only with its gun part (axe_canon_0N),
    /// as the game's turning turrets all have one, and any of its turret parts can turn.
    /// </param>
    /// <param name="edit">The turret being edited (<see cref="Editing"/>); null to add one. Done keeps the changes.</param>
    public void Open(string unitName, Task<ModelSketch?> model, IReadOnlySet<int> usedParts, int nextNumber, double turnSpeed, Aircraft? aircraft, Action<Choice> onAdd,
        Data.Game.GameTitle? forGame = null, Editing? edit = null)
    {
        int now = ++opened;
        game = forGame ?? Data.Game.GameTitle.Warno;
        added = onAdd;
        used = usedParts;
        fixedNumber = nextNumber;
        speed = turnSpeed;
        air = aircraft;
        freePart = null;
        sketch = null;
        typing = null;
        before = null;
        foreach (TextBox box in (TextBox[])[ArcBox, UpBox, DownBox]) box.Visibility = Visibility.Collapsed;
        editing = edit;
        (arc, up, down) = edit is null ? (30, 20, 10) : (edit.Arc, edit.Up, edit.Down);
        Title.Text = edit is null ? Texts.Get("Weapons.AddTurret.Title", ("unit", unitName))
            : Texts.Get("Weapons.AddTurret.EditTitle", ("number", edit.Turret + 1), ("unit", unitName));
        AddButton.Content = Texts.Get(edit is null ? "Weapons.AddTurret.Add" : "Weapons.AddTurret.Done");
        AddButton.ToolTip = Texts.Get(edit is null ? "Weapons.AddTurret.Add.Tip" : "Weapons.AddTurret.Done.Tip");
        (AddButton.Parent as UIElement)?.InvalidateMeasure();
        FiresFromBox.IsEnabled = edit is not { Locked: true };
        CenterSwitch.IsChecked = onCenters;
        FiresFromBox.Items.Clear();
        reading = true;
        Note.Text = Texts.Get("Weapons.AddTurret.Reading");
        Visibility = Visibility.Visible;
        DialogFit.Keep(Box, Backdrop, 740);
        Refresh();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => FiresFromBox.Focus());
        _ = ShowModel(model, now);
    }

    /// <summary>
    /// The model on the graphs, and its points in the list: its firing points, an aircraft's next free mounts for hung
    /// weapons after them, and a plane's bomb bay. Nothing when the window was opened again meanwhile.
    /// </summary>
    private async Task ShowModel(Task<ModelSketch?> model, int now)
    {
        ModelSketch? read;
        try { read = await model; }
        catch (Exception problem) when (problem is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException) { read = null; }
        if (now != opened || Visibility != Visibility.Visible) return;
        reading = false;
        sketch = read;
        IReadOnlyDictionary<string, Vector3> places = read?.Places ?? new Dictionary<string, Vector3>();
        freePart = places.Keys.Select(name => TurretPart().Match(name)).Where(match => match.Success)
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .Where(number => number >= 1 && !used.Contains(number) && (game == Data.Game.GameTitle.SteelDivision2
                ? places.ContainsKey("axe_canon_" + number.ToString("00", CultureInfo.InvariantCulture)) : number <= HighestAimedPart))
            .Order().Cast<int?>().FirstOrDefault();
        string? turning = freePart is int part ? "fx_tourelle" + part.ToString(CultureInfo.InvariantCulture) + "_tir_" : null;
        // its firing points, then the nodes part models hang on (the M998's M2HB on base_tourelle_01): a part's own
        // points can't be fired from, the game finds only the model's own
        IEnumerable<string> listed = places.Keys.Where(name => FiringPoint().IsMatch(name)).Order(StringComparer.Ordinal)
            .Concat((read?.Hangs ?? []).Order(StringComparer.Ordinal)).Distinct(StringComparer.Ordinal);
        foreach (string point in listed)
        {
            bool turns = turning is not null && point.StartsWith(turning, StringComparison.Ordinal);
            FiresFromBox.Items.Add(new ComboBoxItem
            {
                Content = turns ? Texts.Get("Weapons.AddTurret.TurningPoint", ("point", point)) : point,
                Tag = new Spot(point, turns, false, places[point]),
            });
        }
        Vector3? hung = null;
        if (air is not null)
            foreach ((string way, int next) in new[] { ("as", air.Hung + 1), ("aa", air.AirToAir + 1) })
            {
                // the k-th weapon hung a way goes on the model's mounts way_k_1, way_k_2...
                string name = way + "_" + next.ToString(CultureInfo.InvariantCulture);
                List<Vector3> mounts = [.. places.Where(each => each.Key.StartsWith(name + "_", StringComparison.Ordinal)).Select(each => each.Value)];
                if (mounts.Count == 0) continue;
                Vector3 middle = mounts.Aggregate(Vector3.Zero, (sum, each) => sum + each) / mounts.Count;
                if (way == "as") hung = middle;
                FiresFromBox.Items.Add(new ComboBoxItem
                {
                    Content = Texts.Get(way == "aa" ? "Weapons.AddTurret.AirMounts" : "Weapons.AddTurret.Mounts", ("name", name), ("count", mounts.Count)),
                    Tag = new Spot(way, false, false, middle),
                });
            }
        if (air is { Helicopter: false })
        {
            // bombs drop from the next free mounts for hung weapons when the model has them, else from where it fires;
            // the graphs centre on those mounts, or the middle of the plane
            string from = hung is not null ? "as" : Spots.FirstOrDefault()?.FiresFrom ?? "";
            Vector3? middle = hung ?? (read is null ? null
                : new Vector3((read.Side.Low.X + read.Side.High.X) / 2, (read.Top.Low.X + read.Top.High.X) / 2, (read.Side.Low.Y + read.Side.High.Y) / 2));
            FiresFromBox.Items.Add(new ComboBoxItem { Content = Texts.Get("Weapons.AddTurret.Bombs"), ToolTip = Texts.Get("Weapons.AddTurret.Bombs.Tip"), Tag = new Spot(from, false, true, middle) });
        }
        Note.Text = read is null ? Texts.Get(air is null ? "Weapons.AddTurret.NoModel" : "Weapons.AddTurret.NoModelAir") : Texts.Get("Weapons.AddTurret.Hint");
        if (editing is { Locked: true } locked)
        {
            // one of the unit's own fires from its own points, as the kind it is: only its arc and aim change
            ComboBoxItem? kept = Items.FirstOrDefault(item => item.Tag is Spot { Bombs: false } spot && locked.Point is { Length: > 0 } start && spot.FiresFrom.StartsWith(start, StringComparison.Ordinal));
            string shown = kept?.Content is string name ? name.Split(' ')[0] : locked.Point?.TrimEnd('_') ?? "";
            Vector3? place = (kept?.Tag as Spot)?.Place;
            FiresFromBox.Items.Clear();
            FiresFromBox.Items.Add(new ComboBoxItem { Content = shown, Tag = new Spot((kept?.Tag as Spot)?.FiresFrom ?? "", locked.Turns, false, place) });
            FiresFromBox.SelectedIndex = 0;
            Refresh();
            return;
        }
        // the turret's own point (fx_tourelleN_tir_...) when the model has one, else the first fixed one, else the first
        string own = "fx_tourelle" + fixedNumber.ToString(CultureInfo.InvariantCulture) + "_tir_";
        // a turret added being edited: the place it was given
        FiresFromBox.SelectedItem = Items.FirstOrDefault(item => editing is not null && item.Tag is Spot spot && spot.FiresFrom == editing.Point
                && spot.Turns == editing.Turns)
            ?? Items.FirstOrDefault(item => editing is not null && item.Tag is Spot spot && spot.FiresFrom == editing.Point)
            ?? Items.FirstOrDefault(item => item.Tag is Spot { Bombs: false } spot && spot.FiresFrom.StartsWith(own, StringComparison.Ordinal))
            ?? Items.FirstOrDefault(item => item.Tag is Spot { Turns: false, Bombs: false })
            ?? Items.FirstOrDefault();
        Refresh();
    }

    private IEnumerable<ComboBoxItem> Items => FiresFromBox.Items.OfType<ComboBoxItem>();

    private IEnumerable<Spot> Spots => Items.Select(item => item.Tag).OfType<Spot>();

    /// <summary>The place picked; a fixed turret firing from no point when the list is empty.</summary>
    private Spot Picked => (FiresFromBox.SelectedItem as ComboBoxItem)?.Tag as Spot ?? new Spot("", false, false, null);

    /// <summary>A place picked: a turning turret fires all round (180°) when the arc was left at its 30, and back.</summary>
    private void PointChanged(object sender, SelectionChangedEventArgs e)
    {
        Spot now = Picked;
        if (before is not null && now.Turns != before.Turns)
        {
            if (now.Turns && arc == 30) arc = 180;
            else if (!now.Turns && arc == 180) arc = 30;
        }
        before = now;
        KeepWithinLimits();
        if (typing is not null) Finish(keep: true);
        Refresh();
    }

    /// <summary>The turret's number: a turning one takes the free part's, a fixed one the next.</summary>
    private int Number => Picked.Turns && freePart is int part ? part : fixedNumber;

    private void Set(string value, double degrees)
    {
        switch (value)
        {
            case TurretGraph.ArcValue: arc = Math.Clamp(degrees, 0, 180); break;
            case TurretGraph.UpValue: up = Math.Clamp(degrees, 0, 90); break;
            default: down = Math.Clamp(degrees, 0, 90); break;
        }
        KeepWithinLimits();
        Refresh();
    }

    /// <summary>
    /// The least WARNO's generation takes: a turning turret aims at least a degree above and below where its gun rests;
    /// a fixed one has an arc, and aims up or down.
    /// </summary>
    private void KeepWithinLimits()
    {
        if (game == Data.Game.GameTitle.SteelDivision2 || Picked.Bombs) return;
        if (Picked.Turns)
        {
            double rest = Math.Round(editing?.Rest ?? 0, 2);
            up = Math.Max(up, Math.Floor(rest) + 1);
            if (rest <= 0) down = Math.Max(down, Math.Floor(-rest) + 1);
            return;
        }
        arc = Math.Max(arc, 1);
        if (up == 0 && down == 0) up = 1;
    }

    private double Get(string value) => value switch { TurretGraph.ArcValue => arc, TurretGraph.UpValue => up, _ => down };

    /// <summary>The graphs drawn again; Add waits for the model.</summary>
    private void Refresh()
    {
        Spot spot = Picked;
        List<TurretGraph.Point3> points = [.. Items.Select((item, index) => (Spot: item.Tag as Spot, Name: item.Content as string ?? "", index))
            .Where(each => each.Spot is { Bombs: false, Place: not null })
            .Select(each => new TurretGraph.Point3(each.index, each.Spot!.Place!.Value, each.Name))];
        foreach (TurretGraph graph in (TurretGraph[])[arcGraph, elevationGraph])
        {
            graph.Sketch = sketch;
            bool fromAbove = graph == arcGraph;
            Vector3? pivot = onCenters ? Pivot(spot, fromAbove) : null;
            graph.Centre = pivot ?? spot.Place ?? Vector3.Zero;
            // turning round the centers, the nodes are the turrets' centers, each picking its turret's first firing point
            graph.Points = pivot is null ? points : Centers(fromAbove);
            graph.Picked = pivot is null ? FiresFromBox.SelectedIndex : FirstOfTurret(spot);
            graph.Bombs = spot.Bombs;
            (graph.Arc, graph.Up, graph.Down) = (arc, up, down);
            graph.Typing = typing is { } now && (graph == arcGraph) == (now.Value == TurretGraph.ArcValue) ? now.Value : null;
            graph.InvalidateVisual();
        }
        AddButton.IsEnabled = !reading;
        // only a point on a turret part has a center to turn round
        CenterSwitch.IsEnabled = Pivot(spot, fromAbove: true) is not null || Pivot(spot, fromAbove: false) is not null;
    }

    /// <summary>The graphs turn round the turret's center, or the point it fires from; kept for the next turret.</summary>
    private void CenterSwitched(object sender, RoutedEventArgs e)
    {
        onCenters = CenterSwitch.IsChecked == true;
        Refresh();
    }

    /// <summary>
    /// The arc and aim put back as a new turret has them: 30° each side (180° for one that turns), 20° up, 10° down;
    /// Turret Center goes off too, as a new turret starts.
    /// </summary>
    private void ResetClicked(object sender, RoutedEventArgs e)
    {
        if (typing is not null) Finish(keep: true);
        (arc, up, down) = (Picked.Turns ? 180 : 30, 20, 10);
        onCenters = false;
        CenterSwitch.IsChecked = false;
        Refresh();
    }

    // ---- typing a number ----

    /// <summary>A number clicked on a graph: a box over it to type in, its graph following as it is typed.</summary>
    private void Type(string value)
    {
        if (typing is not null) Finish(keep: true);
        TextBox box = value switch { TurretGraph.ArcValue => ArcBox, TurretGraph.UpValue => UpBox, _ => DownBox };
        typing = (value, Get(value), box);
        box.Text = Get(value).ToString(CultureInfo.CurrentCulture);
        box.Visibility = Visibility.Visible;
        Refresh();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (typing?.Box != box) return;
            box.Focus();
            box.SelectAll();
        });
    }

    private void Typed(object sender, TextChangedEventArgs e)
    {
        if (typing is not { } now || now.Box != sender) return;
        // the depression is drawn as "−15°" and the arc as "±30°", so "-45" typed there means 45°, as "45" does
        string text = now.Box.Text.Trim().TrimEnd('°').TrimStart('±').Replace('−', '-');
        if (Data.TypedNumber.Read(text, Texts.Catalog.Culture) is double degrees)
            Set(now.Value, Math.Round(now.Value == TurretGraph.UpValue ? degrees : Math.Abs(degrees)));
    }

    /// <summary>The box over its number, wherever the number is drawn now.</summary>
    private void PlaceBox(TurretGraph graph)
    {
        if (typing is not { } now || graph.Typing != now.Value) return;
        Rect area = graph.NumberArea(now.Value);
        if (area.Width == 0) return;
        Canvas.SetLeft(now.Box, Math.Round(area.X + area.Width / 2 - now.Box.Width / 2));
        Canvas.SetTop(now.Box, Math.Round(area.Y + area.Height / 2 - now.Box.Height / 2));
    }

    /// <summary>Typing ends: the number kept (Enter, a click elsewhere) or put back (Esc).</summary>
    private void Finish(bool keep)
    {
        if (typing is not { } now) return;
        typing = null;
        bool hadFocus = now.Box.IsKeyboardFocusWithin;
        now.Box.Visibility = Visibility.Collapsed;
        if (!keep) Set(now.Value, now.Was);
        Refresh();
        if (hadFocus) (now.Value == TurretGraph.ArcValue ? arcGraph : elevationGraph).Focus();
    }

    // ---- adding and closing ----

    private void AddClicked(object sender, RoutedEventArgs e)
    {
        if (!AddButton.IsEnabled) return;
        if (typing is not null) Finish(keep: true);
        static double Radians(double degrees) => Math.Round(degrees * Math.PI / 180, 4);
        Spot spot = Picked;
        string text = spot.Bombs ? LoadoutRules.NewTurretText(LoadoutRules.BombTurret, Number)
            : LoadoutRules.NewTurretText(spot.Turns ? LoadoutRules.TurningTurret : LoadoutRules.FixedTurret, Number, Radians(arc), Radians(up), Radians(down), speed, game);
        int aimed = spot.Turns && freePart is int part ? part : 0;
        Close();
        added(new Choice(text, spot.FiresFrom, aimed, arc, up, down));
    }

    private void CancelClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    private void Close()
    {
        opened++;
        typing = null;
        before = null;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Esc puts a number being typed back, else closes; Enter keeps it, else adds; Tab from how far up goes on to how far
    /// down. With the Fires From list open, both are the list's.
    /// </summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        // Esc or Enter with the Fires From list open closes only the list
        if (Visibility != Visibility.Visible || FiresFromBox.IsDropDownOpen) return;
        if (typing is { } now)
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                e.Handled = true;
                Finish(keep: e.Key == Key.Enter);
            }
            else if (e.Key == Key.Tab && now.Value == TurretGraph.UpValue && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                e.Handled = true;
                Type(TurretGraph.DownValue);
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is not Button and not ComboBox and not TurretGraph)
        {
            e.Handled = true;
            AddClicked(sender, e);
        }
    }

    /// <summary>While a number is typed, a click outside its box only ends the typing, keeping the number.</summary>
    private void BoxPreviewPressed(object sender, MouseButtonEventArgs e)
    {
        if (typing is not { } now || now.Box.IsMouseOver) return;
        Finish(keep: true);
        e.Handled = true;
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e) => Close();

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    /// <summary>
    /// What the graph turns round for a firing point of turret part N (fx_tourelleN_tir_...): from above, the part
    /// itself (tourelle_N); from the side, its gun's axle (axe_canon_N) when the model has one, else the part. Null when
    /// the model has neither, or the spot is no turret's: the graph then centres on the firing point.
    /// </summary>
    private Vector3? Pivot(Spot spot, bool fromAbove) =>
        !spot.Bombs && TurretPart(spot) is int part ? PivotOf(part, fromAbove)?.Value : null;

    /// <summary>The turret part N a firing point fx_tourelleN_tir_... belongs to; null for any other point.</summary>
    private static int? TurretPart(Spot spot) => TurretOfPoint().Match(spot.FiresFrom) is { Success: true } match
        ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>The place a turret part turns round, with its name on the model: see <see cref="Pivot"/>.</summary>
    private KeyValuePair<string, Vector3>? PivotOf(int part, bool fromAbove)
    {
        if (sketch is null) return null;
        KeyValuePair<string, Vector3>? Named(string stem) => sketch.Places.FirstOrDefault(each => each.Key.StartsWith(stem, StringComparison.Ordinal)
            && int.TryParse(each.Key.AsSpan(stem.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number == part) is { Key: not null } found ? found : null;
        KeyValuePair<string, Vector3>? turret = Named("tourelle_");
        return fromAbove ? turret : Named("axe_canon_") ?? turret;
    }

    /// <summary>Each turret's center as a node, standing for its first firing point in Fires From.</summary>
    private List<TurretGraph.Point3> Centers(bool fromAbove)
    {
        var centers = new List<TurretGraph.Point3>();
        var seen = new HashSet<int>();
        List<ComboBoxItem> items = [.. Items];
        for (int index = 0; index < items.Count; index++)
            if (items[index].Tag is Spot { Bombs: false } spot && TurretPart(spot) is int part && seen.Add(part)
                && PivotOf(part, fromAbove) is { } pivot)
                centers.Add(new TurretGraph.Point3(index, pivot.Value, pivot.Key));
        return centers;
    }

    /// <summary>Where in Fires From the picked point's turret first shows: its center node's index.</summary>
    private int FirstOfTurret(Spot spot)
    {
        int? part = TurretPart(spot);
        List<ComboBoxItem> items = [.. Items];
        for (int index = 0; index < items.Count; index++)
            if (items[index].Tag is Spot each && TurretPart(each) == part) return index;
        return FiresFromBox.SelectedIndex;
    }

    [GeneratedRegex(@"^fx_tourelle(\d+)_tir_")]
    private static partial Regex TurretOfPoint();

    [GeneratedRegex(@"^fx_tourelle\d+_tir_\d+$")]
    private static partial Regex FiringPoint();

    [GeneratedRegex(@"^tourelle_0*(\d+)$")]
    private static partial Regex TurretPart();
}
