using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.Engine.Editing;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace EasyNdf.App.Editor;

/// <summary>
/// The File Editor's minimap, as Sublime Text's: the text drawn very small in its colours at the editor's right, with a
/// box over the part in view. A click moves the view there; the box can be dragged; the wheel scrolls the text. A long
/// file's minimap scrolls with the text, so the box travels from its top to its bottom as the text does.
/// </summary>
public sealed class Minimap : FrameworkElement
{
    /// <summary>The minimap's width, and the height and width each line and letter takes in it.</summary>
    private const double MapWidth = 110, LineHeight = 3, LetterWidth = 1.2, StrokeHeight = 2;

    /// <summary>The space a tab takes, in letters, as the editor's.</summary>
    private const int TabWidth = 4;

    private readonly TextEditor editor;

    /// <summary>The colouring of the text shown, which gives each line's block; null colours every letter as plain text.</summary>
    private readonly Func<NdfColourizer?> colourizer;

    /// <summary>Lines coloured before, by their block and text, so scrolling over them again costs nothing.</summary>
    // Tuned for speed: the minimap is drawn again on each frame of a scroll, some hundred lines each time
    private readonly Dictionary<(int Block, string Text), List<ColouredPart>> coloured = [];

    /// <summary>A line as the minimap draws it: the block its colors were worked out in, and its strokes, from one place across to another.</summary>
    private sealed record DrawnLine(int Block, List<(string Colour, double Left, double Right)> Strokes);

    /// <summary>
    /// The lines drawn before, by their number from 0, until the text changes. Tuned for speed: a step of a scroll shows
    /// nearly the same lines again, and reading the text of each of them and cutting it into words took most of drawing
    /// the minimap. Keep it that way when tidying.
    /// </summary>
    private readonly Dictionary<int, DrawnLine> drawnLines = [];

    /// <summary>The coloring and the width in letters <see cref="drawnLines"/> are for.</summary>
    private (NdfColourizer? Colours, int Letters) drawnFor;

    /// <summary>Where the box was grabbed, from its top, while it is dragged; null otherwise.</summary>
    private double? grabbedAt;

    /// <summary>Follows an editor's text and scrolling.</summary>
    public Minimap(TextEditor editor, Func<NdfColourizer?> colourizer)
    {
        this.editor = editor;
        this.colourizer = colourizer;
        Width = MapWidth;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        editor.TextArea.TextView.ScrollOffsetChanged += (_, _) => Redraw();
        editor.TextArea.TextView.VisualLinesChanged += (_, _) => Redraw();
        editor.TextChanged += (_, _) =>
        {
            drawnLines.Clear();
            Redraw();
        };
        editor.DocumentChanged += (_, _) =>
        {
            coloured.Clear();
            drawnLines.Clear();
            Redraw();
        };
        IsVisibleChanged += (_, _) => Redraw();
        if (!PlaceBesideScrollBar()) editor.Loaded += (_, _) => PlaceBesideScrollBar();
    }

    /// <summary>
    /// Puts the minimap in the editor's scrolling box, in a column of its own just left of the scrollbar, as Sublime
    /// Text's; the horizontal scrollbar reaches under it. False while the box is not made yet.
    /// </summary>
    private bool PlaceBesideScrollBar()
    {
        if (Parent is not null) return true;
        editor.ApplyTemplate();
        if (editor.Template?.FindName("PART_ScrollViewer", editor) is not ScrollViewer scroller) return false;
        scroller.ApplyTemplate();
        if (scroller.Template?.FindName("PART_VerticalScrollBar", scroller) is not ScrollBar bar || bar.Parent is not Grid grid) return false;
        int column = Grid.GetColumn(bar);
        grid.ColumnDefinitions.Insert(column, new ColumnDefinition { Width = GridLength.Auto });
        foreach (UIElement part in grid.Children)
        {
            if (Grid.GetColumn(part) >= column) Grid.SetColumn(part, Grid.GetColumn(part) + 1);
            else if (part is ScrollBar { Orientation: Orientation.Horizontal }) Grid.SetColumnSpan(part, Grid.GetColumnSpan(part) + 1);
        }
        Grid.SetColumn(this, column);
        Grid.SetRow(this, Grid.GetRow(bar));
        grid.Children.Add(this);
        return true;
    }

    /// <summary>Draws again, only while shown.</summary>
    private void Redraw()
    {
        if (IsVisible) InvalidateVisual();
    }

    // ---- where things are ----
    // Everything is worked out from line numbers rather than the editor's height in pixels: a long file's height is an
    // estimate that changes as lines are drawn, which made the box jump.

    /// <summary>The height of all the lines in the minimap.</summary>
    private double ContentHeight => LineCount * LineHeight;

    private int LineCount => editor.Document?.LineCount ?? 0;

    /// <summary>
    /// The line at a height in the editor's text, from 0, with how far into it that height is: worked out from the
    /// rows the editor has drawn, so a folded block (one row, many lines) counts as all its lines, as on screen.
    /// </summary>
    private double LineAt(double y)
    {
        var view = editor.TextArea.TextView;
        if (editor.Document is null || LineCount == 0) return 0;
        if (view.VisualLinesValid)
        {
            foreach (VisualLine row in view.VisualLines)
            {
                if (y >= row.VisualTop + row.Height) continue;
                int first = row.FirstDocumentLine.LineNumber - 1, lines = row.LastDocumentLine.LineNumber - first;
                double part = row.Height > 0 ? Math.Clamp((y - row.VisualTop) / row.Height, 0, 1) : 0;
                if (y >= row.VisualTop || row == view.VisualLines[0]) return first + part * lines;
            }
            // below the last row drawn: the end of the text when that row is the last line
            if (view.VisualLines.Count > 0 && view.VisualLines[^1].LastDocumentLine.LineNumber == LineCount
                && y >= view.VisualLines[^1].VisualTop + view.VisualLines[^1].Height) return LineCount;
        }
        // a height not drawn now (the end of a long file): from the editor's line places
        if (y >= view.DocumentHeight) return LineCount;
        DocumentLine? line = view.GetDocumentLineByVisualTop(Math.Max(0, y));
        if (line is null) return 0;
        double top = view.GetVisualTopByDocumentLine(line.LineNumber);
        double height = LineHeightAt(line.LineNumber);
        return line.LineNumber - 1 + (height > 0 ? Math.Clamp((y - top) / height, 0, 1) : 0);
    }

    /// <summary>The line at the top of the editor, from 0, with how far into it the view is scrolled.</summary>
    // The text view's own scroll place and height, not the editor's scroll box's: the box's lag behind a scroll, so
    // the minimap was drawn for where the text had just been
    private double ScrollTop => editor.TextArea.TextView.VerticalOffset;

    private double ViewHeight => editor.TextArea.TextView.ActualHeight;

    private double TopLine => LineAt(ScrollTop);

    /// <summary>The line at the bottom of the editor's view, with how much of it shows: the box ends exactly there.</summary>
    private double BottomLine => Math.Max(TopLine, LineAt(ScrollTop + ViewHeight));

    /// <summary>A line's height in the editor (line numbers from 1).</summary>
    private double LineHeightAt(int number)
    {
        var view = editor.TextArea.TextView;
        double top = view.GetVisualTopByDocumentLine(number);
        return number < LineCount ? view.GetVisualTopByDocumentLine(number + 1) - top : view.DefaultLineHeight;
    }

    /// <summary>The furthest line the top of the editor can reach.</summary>
    private double LastTopLine => LineAt(Math.Max(0, editor.TextArea.TextView.DocumentHeight - ViewHeight));

    /// <summary>How far down the text is scrolled, from 0 at the top to 1 at the bottom.</summary>
    private double ScrolledPart => LastTopLine <= 0 ? 0 : Math.Clamp(TopLine / LastTopLine, 0, 1);

    /// <summary>The box's height: exactly the lines in view, folded ones too, at the minimap's scale.</summary>
    private double BoxHeight => Math.Max(2, (BottomLine - TopLine) * LineHeight);

    /// <summary>How far the box's top travels down the minimap as the text scrolls from its top to its bottom.</summary>
    private double Track => LastTopLine * LineHeight - Math.Max(0, ContentHeight - ActualHeight);

    /// <summary>The box's top, as seen: the top line's place on the minimap.</summary>
    private double BoxTop => TopLine * LineHeight - MapOffset;

    /// <summary>How far the minimap's own lines are scrolled: a file taller than the minimap scrolls with the text.</summary>
    private double MapOffset => Math.Max(0, ContentHeight - ActualHeight) * ScrolledPart;

    /// <summary>Scrolls the editor so a line (from 0, with a part of a line) is at its top.</summary>
    private void ScrollToLine(double line)
    {
        if (LineCount == 0) return;
        line = Math.Clamp(line, 0, LastTopLine);
        int number = Math.Min(LineCount, (int)line + 1);
        double offset = editor.TextArea.TextView.GetVisualTopByDocumentLine(number) + (line - (number - 1)) * LineHeightAt(number);
        editor.ScrollToVerticalOffset(offset);
    }

    // ---- drawing ----

    protected override void OnRender(DrawingContext context)
    {
        if (editor.Document is not TextDocument document || ActualHeight <= 0) return;
        // the background takes clicks over empty space too
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        NdfColourizer? colours = colourizer();
        double offset = MapOffset;
        int first = Math.Max(0, (int)(offset / LineHeight));
        int last = Math.Min(document.LineCount - 1, (int)((offset + ActualHeight) / LineHeight));
        int letters = (int)(ActualWidth / LetterWidth) + 1;
        if (drawnFor != (colours, letters)) drawnLines.Clear();
        drawnFor = (colours, letters);
        IReadOnlyList<int>? blocks = colours?.Blocks;
        // one shape per colour, so the hundreds of strokes are a handful of drawings
        // Tuned for speed: drawn on each frame of a scroll
        var shapes = new Dictionary<string, StreamGeometryContext>();
        var geometries = new Dictionary<string, StreamGeometry>();
        for (int index = first; index <= last; index++)
        {
            double y = Math.Round(index * LineHeight - offset);
            foreach ((string colour, double left, double right) in LineOf(index, document, colours, blocks, letters).Strokes) Stroke(Shape(colour), left, right, y);
        }
        foreach (StreamGeometryContext shape in shapes.Values) shape.Close();
        foreach ((string colour, StreamGeometry geometry) in geometries)
        {
            geometry.Freeze();
            // see-through in the brush itself: drawn see-through as a whole (PushOpacity), each color took a drawing surface of its own
            Brush brush = BrushOf(colour).CloneCurrentValue();
            brush.Opacity *= 0.7;
            brush.Freeze();
            context.DrawGeometry(brush, null, geometry);
        }
        DrawBox(context);

        StreamGeometryContext Shape(string colour)
        {
            if (shapes.TryGetValue(colour, out StreamGeometryContext? shape)) return shape;
            var geometry = new StreamGeometry();
            geometries[colour] = geometry;
            return shapes[colour] = geometry.Open();
        }
    }

    /// <summary>A line's strokes, worked out the first time and kept until its text or its block changes.</summary>
    private DrawnLine LineOf(int index, TextDocument document, NdfColourizer? colours, IReadOnlyList<int>? blocks, int letters)
    {
        int block = blocks is not null && index < blocks.Count ? blocks[index] : -1;
        if (drawnLines.TryGetValue(index, out DrawnLine? kept) && kept.Block == block) return kept;
        if (drawnLines.Count > 20000) drawnLines.Clear();
        var strokes = new List<(string, double, double)>();
        string text = document.GetText(document.GetLineByNumber(index + 1));
        if (text.Length > 0)
            foreach ((int start, int end, string colour) in PartsOf(text, colours, index)) AddStrokes(text, start, end, letters, colour, strokes);
        return drawnLines[index] = new DrawnLine(block, strokes);
    }

    /// <summary>A line's coloured parts; the whole line as plain text when there is no colouring or no part.</summary>
    private IEnumerable<(int Start, int End, string Colour)> PartsOf(string text, NdfColourizer? colours, int index)
    {
        if (colours is null || index >= colours.Blocks.Count)
        {
            yield return (0, text.Length, "");
            yield break;
        }
        var key = (colours.BlockOf(index), text);
        if (!coloured.TryGetValue(key, out List<ColouredPart>? parts))
        {
            if (coloured.Count > 20000) coloured.Clear();
            parts = NdfColouring.ColourLine(text, key.Item1).Parts;
            coloured[key] = parts;
        }
        // the text between the coloured parts is plain
        int at = 0;
        foreach (ColouredPart part in parts)
        {
            if (part.Start > at) yield return (at, part.Start, "");
            yield return (part.Start, part.End, part.Colour);
            at = part.End;
        }
        if (at < text.Length) yield return (at, text.Length, "");
    }

    /// <summary>A stroke for each word in a stretch of a line; spaces and tabs are left empty.</summary>
    private static void AddStrokes(string text, int start, int end, int letters, string colour, List<(string, double, double)> strokes)
    {
        int column = ColumnOf(text, start);
        int wordStart = -1;
        for (int i = start; i <= end && column <= letters; i++)
        {
            bool blank = i == end || char.IsWhiteSpace(text[i]);
            if (!blank && wordStart < 0) wordStart = column;
            if (blank && wordStart >= 0)
            {
                Add(wordStart, column);
                wordStart = -1;
            }
            if (i < end) column += text[i] == '\t' ? TabWidth - column % TabWidth : 1;
        }
        if (wordStart >= 0) Add(wordStart, column);

        void Add(int from, int to)
        {
            double left = Math.Round(from * LetterWidth);
            strokes.Add((colour, left, Math.Max(left + 1, Math.Round(to * LetterWidth))));
        }
    }

    /// <summary>The column a letter of a line is drawn at, tabs counted to their width.</summary>
    private static int ColumnOf(string text, int index)
    {
        int column = 0;
        for (int i = 0; i < index; i++) column += text[i] == '\t' ? TabWidth - column % TabWidth : 1;
        return column;
    }

    private static void Stroke(StreamGeometryContext shape, double left, double right, double y)
    {
        shape.BeginFigure(new Point(left, y), isFilled: true, isClosed: true);
        shape.LineTo(new Point(right, y), false, false);
        shape.LineTo(new Point(right, y + StrokeHeight), false, false);
        shape.LineTo(new Point(left, y + StrokeHeight), false, false);
    }

    /// <summary>The theme's colour for a kind of text ("s-" colours); plain text in the ink colour.</summary>
    private Brush BrushOf(string colour) =>
        (colour.Length > 0 ? TryFindResource("s-" + colour) as Brush : null) ?? TryFindResource("ink") as Brush ?? Brushes.Gray;

    /// <summary>The box over the part in view: lighter while the pointer is over the minimap or the box is dragged.</summary>
    private void DrawBox(DrawingContext context)
    {
        if (ContentHeight <= 0) return;
        bool strong = IsMouseOver || grabbedAt is not null;
        var fill = (TryFindResource("ink") as SolidColorBrush)?.Color ?? Colors.White;
        var brush = new SolidColorBrush(Color.FromArgb((byte)(strong ? 40 : 22), fill.R, fill.G, fill.B));
        brush.Freeze();
        // its top and bottom each on the pixel nearest the lines they stand for
        double top = Math.Round(BoxTop), bottom = Math.Max(top + 2, Math.Round(BoxTop + BoxHeight));
        context.DrawRectangle(brush, null, new Rect(0, top, ActualWidth, bottom - top));
    }

    // ---- the pointer ----

    protected override void OnMouseEnter(MouseEventArgs e) => InvalidateVisual();

    protected override void OnMouseLeave(MouseEventArgs e) => InvalidateVisual();

    /// <summary>
    /// A press on the box grabs it; elsewhere, the line pressed comes to the middle of the view and the box is grabbed
    /// there. While the button is held the box stays under the pointer, as a scrollbar's thumb.
    /// </summary>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        double y = e.GetPosition(this).Y;
        if (y < BoxTop || y > BoxTop + BoxHeight)
        {
            ScrollToLine((y + MapOffset) / LineHeight - (BottomLine - TopLine) / 2);
            editor.TextArea.TextView.UpdateLayout();
            grabbedAt = BoxHeight / 2;
            MoveBoxTo(y);
        }
        else grabbedAt = y - BoxTop;
        CaptureMouse();
        InvalidateVisual();
    }

    /// <summary>The box dragged: it stays under the pointer, and the text follows it.</summary>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (grabbedAt is null || !IsMouseCaptured) return;
        MoveBoxTo(e.GetPosition(this).Y);
    }

    /// <summary>Scrolls so the box's grabbed point is at <paramref name="y"/>.</summary>
    private void MoveBoxTo(double y)
    {
        if (grabbedAt is not double grabbed) return;
        double track = Track;
        double part = track <= 0 ? 0 : Math.Clamp((y - grabbed) / track, 0, 1);
        ScrollToLine(part * LastTopLine);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (grabbedAt is null) return;
        grabbedAt = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        grabbedAt = null;
        InvalidateVisual();
    }

    /// <summary>The wheel over the minimap scrolls the text, three lines a notch.</summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        double lineHeight = editor.TextArea.TextView.DefaultLineHeight;
        editor.ScrollToVerticalOffset(ScrollTop - e.Delta / 120.0 * 3 * lineHeight);
    }
}
