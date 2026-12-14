using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.Data.Models;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// One of the Add Turret window's two graphs, styled as the 3D viewer's Aim Turret pad: the unit's outline with its
/// firing point at the centre, and the turret's reach on it. From above (<see cref="View.Arc"/>), how far it fires to
/// each side of the front; from the side (<see cref="View.Elevation"/>), how far it aims up and down. A ring at each end
/// is dragged; a degree mark is clicked to jump to it; the number by a ring is clicked to type it (the window shows the
/// box); a dot, another firing point, is clicked to fire from it. A bomb bay shows where its bombs drop, with no reach.
/// </summary>
internal sealed class TurretGraph : FrameworkElement
{
    /// <summary>Which graph it is.</summary>
    public enum View { Arc, Elevation }

    /// <summary>The values the graphs show, by name: the arc (0 to 180), how far up and how far down (0 to 90).</summary>
    public const string ArcValue = "arc", UpValue = "up", DownValue = "down";

    /// <summary>A firing point shown as a dot: its place in the window's list, where it is and its name.</summary>
    public sealed record Point3(int Index, Vector3 Place, string Name);

    // the graph is laid out on a 340 by 300 board, as the mock was, and scaled to fit
    private const double BoardWidth = 340, BoardHeight = 300, Ring = 7, Handle = 11;

    private readonly View view;
    private readonly PixelSnapping snapping;
    private readonly List<(Rect Area, string Value, double Degrees)> marks = [];
    private readonly List<(Rect Area, string Value)> numbers = [];
    private readonly List<(Point At, string Value)> handles = [];
    private readonly List<(Point At, Point3 Point)> dots = [];
    private string? dragged;
    private ModelSketch? sketch;
    private Geometry? outline;

    public TurretGraph(View view)
    {
        this.view = view;
        snapping = new PixelSnapping(this);
        Focusable = true;
        FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(this, Texts.Get(view == View.Arc ? "Weapons.AddTurret.Arc" : "Weapons.AddTurret.Elevation"));
    }

    /// <summary>The turret's arc, and how far it aims up and down, in whole degrees.</summary>
    public double Arc { get; set; } = 30;

    /// <inheritdoc cref="Arc"/>
    public double Up { get; set; } = 20;

    /// <inheritdoc cref="Arc"/>
    public double Down { get; set; } = 10;

    /// <summary>Whether it is a bomb bay: bombs drop straight down, with no arc or aim.</summary>
    public bool Bombs { get; set; }

    /// <summary>The value being typed, whose number the window's box covers; its rings and marks stay still meanwhile.</summary>
    public string? Typing { get; set; }

    /// <summary>What the reach is drawn from, at the centre: the turret's pivot, or where it fires from when it has none.</summary>
    public Vector3 Centre { get; set; }


    /// <summary>The firing points shown as dots, and the one picked.</summary>
    public IReadOnlyList<Point3> Points { get; set; } = [];

    /// <inheritdoc cref="Points"/>
    public int Picked { get; set; } = -1;

    /// <summary>The unit's model drawn flat; null when it could not be read (the graph shows no outline).</summary>
    public ModelSketch? Sketch
    {
        get => sketch;
        set
        {
            sketch = value;
            outline = value is null ? null : OutlineOf(view == View.Arc ? value.Top : value.Side);
        }
    }

    /// <summary>A value dragged, or set by a click on a degree mark (or a key).</summary>
    public event Action<string, double>? ValueSet;

    /// <summary>A number clicked, to type it.</summary>
    public event Action<string>? TypeAsked;

    /// <summary>A dot clicked: the firing point's place in the list.</summary>
    public event Action<int>? PointPicked;

    /// <summary>Drawn again: its numbers may have moved.</summary>
    public event Action<TurretGraph>? Drawn;

    /// <summary>Where a value's number is on the graph, for the box it is typed in; empty when it shows none.</summary>
    public Rect NumberArea(string value) => numbers.FirstOrDefault(number => number.Value == value).Area;

    // ---- the board ----

    private double Scale => Math.Min(ActualWidth / BoardWidth, ActualHeight / BoardHeight);

    private Point Board(double x, double y)
    {
        double scale = Scale;
        return new Point((ActualWidth - BoardWidth * scale) / 2 + x * scale, (ActualHeight - BoardHeight * scale) / 2 + y * scale);
    }

    private Point BoardAt(Point at)
    {
        double scale = Scale;
        return new Point((at.X - (ActualWidth - BoardWidth * scale) / 2) / scale, (at.Y - (ActualHeight - BoardHeight * scale) / 2) / scale);
    }

    private (double X, double Y, double Radius) Middle => view == View.Arc ? (170, 158, 118) : (165, 150, 130);

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>The outline's closed lines, in the model's units, even-odd so its holes stay open.</summary>
    private static Geometry? OutlineOf(ModelOutline flat)
    {
        if (flat.Loops.Count == 0) return null;
        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (StreamGeometryContext context = geometry.Open())
            foreach (Vector2[] loop in flat.Loops)
            {
                context.BeginFigure(new Point(loop[0].X, loop[0].Y), true, true);
                context.PolyLineTo([.. loop.Skip(1).Select(at => new Point(at.X, at.Y))], true, true);
            }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// Model units to board units: the model at a size that fills about the graph's ring (its longer side 1.1 times
    /// the ring's radius from above, 1.15 from the side), the same whichever point is picked.
    /// </summary>
    private double ModelScale
    {
        get
        {
            if (sketch is null) return 1;
            ModelOutline flat = view == View.Arc ? sketch.Top : sketch.Side;
            float size = Math.Max(flat.High.X - flat.Low.X, flat.High.Y - flat.Low.Y);
            return size <= 0 ? 1 : (view == View.Arc ? 1.1 : 1.15) * Middle.Radius / size;
        }
    }

    /// <summary>Where a place on the model is on the board: from above the front is up, from the side it is to the right.</summary>
    private Point Placed(Vector3 place)
    {
        (double x, double y, _) = Middle;
        double scale = ModelScale;
        return view == View.Arc
            ? new Point(x + (place.Y - Centre.Y) * scale, y - (place.X - Centre.X) * scale)
            : new Point(x + (place.X - Centre.X) * scale, y - (place.Z - Centre.Z) * scale);
    }

    // ---- the mouse and keys ----

    /// <inheritdoc/>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        Point at = e.GetPosition(this);
        if (Typing is null && !Bombs && handles.FirstOrDefault(handle => (handle.At - at).Length <= Handle).Value is string value)
        {
            dragged = value;
            CaptureMouse();
        }
        else if (!Bombs && numbers.FirstOrDefault(number => number.Area.Contains(at)).Value is string typed) TypeAsked?.Invoke(typed);
        else if (!Bombs && marks.FirstOrDefault(mark => mark.Area.Contains(at)) is { Value: not null } mark) ValueSet?.Invoke(mark.Value, mark.Degrees);
        else if (dots.FirstOrDefault(dot => (dot.At - at).Length <= 7).Point is Point3 point) PointPicked?.Invoke(point.Index);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point at = e.GetPosition(this);
        if (dragged is not null && IsMouseCaptured)
        {
            Point board = BoardAt(at);
            (double x, double y, _) = Middle;
            if (dragged == ArcValue)
            {
                double degrees = Math.Abs(Math.Atan2(board.X - x, -(board.Y - y)) * 180 / Math.PI);
                ValueSet?.Invoke(ArcValue, Math.Round(degrees / 5) * 5);
            }
            else
            {
                double degrees = Math.Atan2(-(board.Y - y), board.X - x) * 180 / Math.PI;
                ValueSet?.Invoke(dragged, Math.Round(Math.Clamp(dragged == UpValue ? degrees : -degrees, 0, 90)));
            }
            return;
        }
        Point3? over = dots.FirstOrDefault(dot => (dot.At - at).Length <= 7).Point;
        Cursor = Bombs ? (over is null ? null : Cursors.Hand)
            : Typing is null && handles.Any(handle => (handle.At - at).Length <= Handle) ? Cursors.SizeAll
            : numbers.Any(number => number.Area.Contains(at)) ? Cursors.IBeam
            : over is not null || marks.Any(mark => mark.Area.Contains(at)) ? Cursors.Hand : null;
        object? tip = over?.Name;
        if (!Equals(ToolTip, tip)) ToolTip = tip;
    }

    /// <inheritdoc/>
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        dragged = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    /// <inheritdoc/>
    protected override void OnLostMouseCapture(MouseEventArgs e) => dragged = null;

    /// <summary>
    /// Left and right narrow and widen the arc, up and down move how far up it aims, 1 degree (10 with Shift); Enter or
    /// F2 types the graph's first number.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Bombs || Typing is not null) return;
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        if (view == View.Arc && e.Key is Key.Left or Key.Right) ValueSet?.Invoke(ArcValue, Math.Clamp(Arc + (e.Key == Key.Right ? step : -step), 0, 180));
        else if (view == View.Elevation && e.Key is Key.Up or Key.Down) ValueSet?.Invoke(UpValue, Math.Clamp(Up + (e.Key == Key.Up ? step : -step), 0, 90));
        else if (e.Key is Key.Enter or Key.F2) TypeAsked?.Invoke(view == View.Arc ? ArcValue : UpValue);
        else return;
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    /// <inheritdoc/>
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    // ---- drawing ----

    private Brush? Brush(string name) => TryFindResource(name) as Brush;

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext drawing)
    {
        marks.Clear();
        numbers.Clear();
        handles.Clear();
        dots.Clear();
        double width = ActualWidth, height = ActualHeight;
        if (width < 40 || height < 40) return;
        // sunken, as the app's wells; the accent round it while it has the keyboard
        if (Brush("well") is Brush well) drawing.DrawRectangle(well, null, new Rect(0, 0, width, height));
        string top = IsKeyboardFocused ? "accent" : "lo", bottom = IsKeyboardFocused ? "accent" : "hi";
        Fill(drawing, top, 0, 0, width, 1);
        Fill(drawing, top, 0, 0, 1, height);
        Fill(drawing, bottom, 0, height - 1, width, 1);
        Fill(drawing, bottom, width - 1, 0, 1, height);
        drawing.PushClip(new RectangleGeometry(new Rect(1, 1, width - 2, height - 2)));
        if (view == View.Arc) DrawArc(drawing);
        else DrawElevation(drawing);
        drawing.Pop();
        Drawn?.Invoke(this);
    }

    private void DrawArc(DrawingContext drawing)
    {
        (double x, double y, double radius) = Middle;
        Point centre = Board(x, y);
        double scale = Scale, reach = radius * scale;
        // the grid: rings, and a spoke every 30 degrees, straight ahead brighter
        foreach (double ring in (double[])[radius / 3, 2 * radius / 3, radius])
            drawing.DrawEllipse(null, Pen("line", 1, ring == radius ? 0.9 : 0.6), centre, ring * scale, ring * scale);
        for (int angle = 0; angle < 360; angle += 30)
        {
            drawing.DrawLine(Pen("line", angle == 0 ? 1.5 : 1, angle == 0 ? 1 : 0.6), centre, Board(x + Math.Sin(Radians(angle)) * radius, y - Math.Cos(Radians(angle)) * radius));
            int degrees = angle > 180 ? 360 - angle : angle;
            Point at = Board(x + Math.Sin(Radians(angle)) * (radius + 13), y - Math.Cos(Radians(angle)) * (radius + 13));
            Mark(drawing, degrees + "°", at, angle is 0 or 180 ? 0 : angle < 180 ? 1 : -1, ArcValue, degrees);
        }
        Label(drawing, Texts.Get("Weapons.AddTurret.Front"), Board(x, 12), 0, "muted", 0.85);
        DrawOutline(drawing);
        Brush? accent = Brush("accent");
        if (Bombs)
        {
            if (accent is not null)
            {
                var dashed = new Pen(accent, 1) { DashStyle = new DashStyle([3, 3], 0) };
                dashed.Freeze();
                drawing.PushOpacity(0.14);
                drawing.DrawEllipse(accent, null, centre, 16 * scale, 16 * scale);
                drawing.Pop();
                drawing.DrawEllipse(null, dashed, centre, 16 * scale, 16 * scale);
            }
        }
        else if (accent is not null)
        {
            double arc = Math.Clamp(Arc, 0, 180);
            Point Edge(double degrees) => Board(x + Math.Sin(Radians(degrees)) * radius, y - Math.Cos(Radians(degrees)) * radius);
            Geometry reachShape;
            if (arc >= 180) reachShape = new EllipseGeometry(centre, reach, reach);
            else
            {
                var shape = new StreamGeometry();
                using (StreamGeometryContext context = shape.Open())
                {
                    context.BeginFigure(centre, true, true);
                    context.LineTo(Edge(-arc), true, true);
                    if (arc > 0) context.ArcTo(Edge(arc), new Size(reach, reach), 0, arc > 90, SweepDirection.Clockwise, true, true);
                }
                reachShape = shape;
            }
            DrawReach(drawing, reachShape, accent);
            if (arc < 180)
                foreach (double side in (double[])[-1, 1]) DrawHandle(drawing, Edge(side * arc), ArcValue);
            // the number sits by the right-hand ring, just inside it, and moves with it
            double inside = radius - 28;
            Number(drawing, "±" + Whole(arc) + "°", Board(x + Math.Sin(Radians(arc)) * inside + Math.Cos(Radians(arc)) * 16, y - Math.Cos(Radians(arc)) * inside + Math.Sin(Radians(arc)) * 16), ArcValue);
        }
        DrawDots(drawing);
    }

    private void DrawElevation(DrawingContext drawing)
    {
        (double x, double y, double radius) = Middle;
        Point centre = Board(x, y);
        double scale = Scale;
        // the grid: half rings ahead, a spoke every 15 degrees, level brighter
        foreach (double ring in (double[])[radius / 2, radius])
        {
            var half = new StreamGeometry();
            using (StreamGeometryContext context = half.Open())
            {
                context.BeginFigure(Board(x, y - ring), false, false);
                context.ArcTo(Board(x, y + ring), new Size(ring * scale, ring * scale), 0, false, SweepDirection.Clockwise, true, false);
            }
            drawing.DrawGeometry(null, Pen("line", 1, ring == radius ? 0.9 : 0.6), half);
        }
        drawing.DrawLine(Pen("line", 1.5, 1), Board(6, y), Board(x + radius + 4, y));
        for (int angle = -90; angle <= 90; angle += 15)
        {
            if (angle == 0) continue;
            drawing.DrawLine(Pen("line", 1, 0.6), centre, Board(x + Math.Cos(Radians(angle)) * radius, y - Math.Sin(Radians(angle)) * radius));
            if (angle % 30 == 0)
                Mark(drawing, (angle > 0 ? "+" : "−") + Math.Abs(angle) + "°", Board(x + Math.Cos(Radians(angle)) * (radius + 8), y - Math.Sin(Radians(angle)) * (radius + 8)),
                    Math.Abs(angle) == 90 ? 0 : 1, angle > 0 ? UpValue : DownValue, Math.Abs(angle));
        }
        Label(drawing, "0°", Board(x + radius + 8, y), 1, "muted", 0.85);
        // in the bottom right corner, clear of the rings, which can sit anywhere along the right edge
        Label(drawing, Texts.Get("Weapons.AddTurret.Front") + " →", Board(BoardWidth - 6, y + radius - 4), -1, "muted", 0.85);
        DrawOutline(drawing);
        Brush? accent = Brush("accent");
        if (Bombs)
        {
            if (accent is not null)
            {
                var dashed = new Pen(accent, 1.5) { DashStyle = new DashStyle([2.7, 2], 0) };
                dashed.Freeze();
                drawing.DrawLine(dashed, Board(x, y + 8), Board(x, y + 86));
                var head = new StreamGeometry();
                using (StreamGeometryContext context = head.Open())
                {
                    context.BeginFigure(Board(x - 6, y + 80), true, true);
                    context.LineTo(Board(x, y + 92), true, true);
                    context.LineTo(Board(x + 6, y + 80), true, true);
                }
                drawing.DrawGeometry(accent, null, head);
            }
        }
        else if (accent is not null)
        {
            double up = Math.Clamp(Up, 0, 90), down = Math.Clamp(Down, 0, 90);
            Point upEdge = Board(x + Math.Cos(Radians(up)) * radius, y - Math.Sin(Radians(up)) * radius);
            Point downEdge = Board(x + Math.Cos(Radians(down)) * radius, y + Math.Sin(Radians(down)) * radius);
            var shape = new StreamGeometry();
            using (StreamGeometryContext context = shape.Open())
            {
                context.BeginFigure(centre, true, true);
                context.LineTo(upEdge, true, true);
                context.ArcTo(downEdge, new Size(radius * scale, radius * scale), 0, false, SweepDirection.Clockwise, true, true);
            }
            DrawReach(drawing, shape, accent);
            DrawHandle(drawing, upEdge, UpValue);
            DrawHandle(drawing, downEdge, DownValue);
            // each number sits by its ring, just inside it (up above its line, down below), and moves with it
            double inside = radius - 30;
            Number(drawing, "+" + Whole(up) + "°", Board(x + Math.Cos(Radians(up)) * inside - Math.Sin(Radians(up)) * 13, y - Math.Sin(Radians(up)) * inside - Math.Cos(Radians(up)) * 13), UpValue);
            Number(drawing, "−" + Whole(down) + "°", Board(x + Math.Cos(Radians(down)) * inside - Math.Sin(Radians(down)) * 13, y + Math.Sin(Radians(down)) * inside + Math.Cos(Radians(down)) * 13), DownValue);
        }
        DrawDots(drawing);
    }

    private static string Whole(double degrees) => Math.Round(degrees).ToString(CultureInfo.InvariantCulture);

    /// <summary>The unit's outline, faintly filled, its line the same width at any size.</summary>
    private void DrawOutline(DrawingContext drawing)
    {
        if (outline is null || Brush("ink") is not Brush ink) return;
        double model = ModelScale, scale = Scale;
        Point origin = Placed(Vector3.Zero);
        // model units to the screen: x right, y up (so turned over); the board's own scale on top
        Point screen = Board(origin.X, origin.Y);
        var placed = new MatrixTransform(model * scale, 0, 0, -model * scale, screen.X, screen.Y);
        placed.Freeze();
        var line = new Pen(ink, 1.2 / (model * scale)) { LineJoin = PenLineJoin.Round };
        line.Freeze();
        drawing.PushTransform(placed);
        drawing.PushOpacity(0.05);
        drawing.DrawGeometry(ink, null, outline);
        drawing.Pop();
        drawing.PushOpacity(0.8);
        drawing.DrawGeometry(null, line, outline);
        drawing.Pop();
        drawing.Pop();
    }

    private void DrawReach(DrawingContext drawing, Geometry shape, Brush accent)
    {
        drawing.PushOpacity(0.14);
        drawing.DrawGeometry(accent, null, shape);
        drawing.Pop();
        var edge = new Pen(accent, 1.5) { LineJoin = PenLineJoin.Round };
        edge.Freeze();
        drawing.DrawGeometry(null, edge, shape);
    }

    private void DrawHandle(DrawingContext drawing, Point at, string value)
    {
        if (Brush("accent") is not Brush accent) return;
        var ring = new Pen(accent, 1.5);
        ring.Freeze();
        drawing.PushOpacity(Typing is null ? 1 : 0.45);
        drawing.DrawEllipse(Brush("well"), ring, at, Ring, Ring);
        drawing.Pop();
        handles.Add((at, value));
    }

    /// <summary>The nodes (firing points, or the turrets' centers): the one picked filled, the others hollow.</summary>
    private void DrawDots(DrawingContext drawing)
    {
        if (sketch is null) return;
        Brush? ink = Brush("ink"), muted = Brush("muted"), well = Brush("well");
        foreach (Point3 point in Points)
        {
            Point board = Placed(point.Place), at = Board(board.X, board.Y);
            if (point.Index == Picked) drawing.DrawEllipse(ink, null, at, 3.6, 3.6);
            else if (muted is not null)
            {
                var ring = new Pen(muted, 1.2);
                ring.Freeze();
                drawing.DrawEllipse(well, ring, at, 3.5, 3.5);
            }
            dots.Add((at, point));
        }
    }

    /// <summary>A degree mark: muted, the click area its text.</summary>
    private void Mark(DrawingContext drawing, string text, Point at, int align, string value, double degrees)
    {
        Rect area = Label(drawing, text, at, align, "muted", Bombs ? 0.5 : 0.85);
        marks.Add((Rect.Inflate(area, 3, 2), value, degrees));
    }

    /// <summary>A value's number on the graph, in a small box; none while its box is being typed in.</summary>
    private void Number(DrawingContext drawing, string text, Point middle, string value)
    {
        FormattedText shown = Shown(text, 12, FontWeights.Bold, "ink");
        double width = shown.Width + 10, height = 19;
        var area = new Rect(Math.Round(middle.X - width / 2), Math.Round(middle.Y - height / 2), Math.Round(width), height);
        numbers.Add((area, value));
        if (Typing == value) return;
        var edge = new Pen(Brush("hi") ?? Brushes.Gray, 1);
        edge.Freeze();
        drawing.DrawRectangle(Brush("well"), edge, new Rect(area.X + 0.5, area.Y + 0.5, area.Width - 1, area.Height - 1));
        drawing.DrawText(shown, new Point(area.X + (area.Width - shown.Width) / 2, area.Y + (area.Height - shown.Height) / 2));
    }

    /// <summary>A small label, its middle (align 0), left end (1) or right end (-1) at a place, its middle on that height.</summary>
    private Rect Label(DrawingContext drawing, string text, Point at, int align, string colour, double opacity)
    {
        FormattedText shown = Shown(text, 10, FontWeights.Normal, colour);
        var place = new Point(Math.Round(align == 0 ? at.X - shown.Width / 2 : align > 0 ? at.X : at.X - shown.Width), Math.Round(at.Y - shown.Height / 2));
        drawing.PushOpacity(opacity);
        drawing.DrawText(shown, place);
        drawing.Pop();
        return new Rect(place, new Size(shown.Width, shown.Height));
    }

    private FormattedText Shown(string text, double size, FontWeight weight, string colour)
    {
        var font = (FontFamily)(TryFindResource("ui-font") ?? new FontFamily("Segoe UI"));
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal),
            size, Brush(colour) ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private Pen Pen(string colour, double thickness, double opacity)
    {
        Brush brush = Brush(colour) ?? Brushes.Gray;
        if (opacity < 1)
        {
            brush = brush.Clone();
            brush.Opacity = opacity;
        }
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private void Fill(DrawingContext drawing, string colour, double left, double top, double width, double height)
    {
        if (Brush(colour) is Brush brush) drawing.DrawRectangle(brush, null, snapping.Snap(left, top, width, height));
    }
}
