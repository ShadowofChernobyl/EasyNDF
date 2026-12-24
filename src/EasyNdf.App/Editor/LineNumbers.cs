using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace EasyNdf.App.Editor;

/// <summary>
/// The line numbers at the left of the File Editor, as the HTML app's editor draws them: in the dim colour, at the right
/// of a column at least three digits wide with 4 pixels before the numbers, each on the baseline of its line's text.
/// A read-only view (an export, or its changed lines) may number its lines its own way, in a column as wide as its digits.
/// </summary>
public sealed class LineNumbers : AbstractMargin
{
    /// <summary>The space before the numbers.</summary>
    private const double PaddingLeft = 4;

    /// <summary>A number ready to draw: its letters, their width, and how far down they stand on their line.</summary>
    private sealed record DrawnNumber(Drawing Letters, double Width, double Baseline);

    /// <summary>What the numbers' look depends on: their font, size and color, and the screen's scaling.</summary>
    private sealed record Look(Typeface Face, double Size, Brush Color, double PixelsPerDip);

    /// <summary>
    /// The numbers drawn so far, by their text, for <see cref="drawnFor"/>. Tuned for speed: a scroll by some lines shows
    /// nearly the same numbers again, and laying out each one's text at every step took a third of the step. Keep it
    /// that way when tidying.
    /// </summary>
    private readonly Dictionary<string, DrawnNumber> drawn = [];

    private Look? drawnFor;

    /// <summary>The most numbers kept, some thirty screens' worth; past it they are all let go of.</summary>
    private const int MostKept = 2000;

    /// <summary>Each line's number as shown, from its number counting from 1; null to show that number itself.</summary>
    public Func<int, string>? NumberOf { get; set; }

    /// <summary>
    /// How many digits wide the column is in a read-only view (the HTML app's <c>--gut</c>), with no three-digit minimum;
    /// null for the editable text's column.
    /// </summary>
    public int? Digits { get; set; }

    protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
    {
        if (oldTextView is not null) oldTextView.VisualLinesChanged -= Redraw;
        base.OnTextViewChanged(oldTextView, newTextView);
        if (newTextView is not null) newTextView.VisualLinesChanged += Redraw;
        InvalidateMeasure();
    }

    private void Redraw(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>The numbers' look now: the text's own typeface and size, in the dim color.</summary>
    private Look LookNow() => new(new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        (double)GetValue(TextElement.FontSizeProperty), (Brush)Application.Current.Resources["muted"], VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>A number in a look, made the first time and kept.</summary>
    private DrawnNumber Number(string text, Look look)
    {
        if (look != drawnFor || drawn.Count >= MostKept) drawn.Clear();
        drawnFor = look;
        if (drawn.TryGetValue(text, out DrawnNumber? kept)) return kept;
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, look.Face, look.Size, look.Color, look.PixelsPerDip);
        var letters = new DrawingGroup();
        using (DrawingContext context = letters.Open()) context.DrawText(formatted, new Point(0, 0));
        letters.Freeze();
        return drawn[text] = new DrawnNumber(letters, formatted.WidthIncludingTrailingWhitespace, formatted.Baseline);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double digitWidth = Number("0", LookNow()).Width;
        if (Digits is int viewDigits) return new Size(PaddingLeft + viewDigits * digitWidth, 0);
        int digits = (Document?.LineCount ?? 1).ToString(CultureInfo.InvariantCulture).Length;
        // min-width:3ch, with the padding inside it
        return new Size(Math.Max(3 * digitWidth, PaddingLeft + digits * digitWidth), 0);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        TextView? view = TextView;
        if (view is null || !view.VisualLinesValid) return;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        Look look = LookNow();
        foreach (VisualLine line in view.VisualLines)
        {
            int lineNumber = line.FirstDocumentLine.LineNumber;
            string shown = NumberOf?.Invoke(lineNumber) ?? lineNumber.ToString(CultureInfo.InvariantCulture);
            if (shown == "") continue;
            DrawnNumber number = Number(shown, look);
            double top = line.VisualTop - view.VerticalOffset;
            double baseline = line.TextLines.Count > 0 ? line.TextLines[0].Baseline : number.Baseline;
            var place = new TranslateTransform(RenderSize.Width - number.Width, top + baseline - number.Baseline);
            place.Freeze();
            drawing.PushTransform(place);
            drawing.DrawDrawing(number.Letters);
            drawing.Pop();
        }
    }
}
