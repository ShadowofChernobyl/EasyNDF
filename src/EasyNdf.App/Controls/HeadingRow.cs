using System.Windows;
using System.Windows.Controls;

namespace EasyNdf.App.Controls;

/// <summary>
/// A heading's line: its title (the first child) at the left, the other children side by side at the right. When they
/// don't all fit, as with a longer language or a narrow column, the right-hand children go on a second line under the
/// title, still at the right, so the title is never cut.
/// </summary>
public sealed class HeadingRow : Panel
{
    /// <summary>The space between the title and the children at its right, and between those children.</summary>
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(HeadingRow), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <inheritdoc cref="GapProperty"/>
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private bool twoLines;

    private UIElement? Title => InternalChildren.Count > 0 ? InternalChildren[0] : null;

    private IEnumerable<UIElement> Right => InternalChildren.Cast<UIElement>().Skip(1).Where(child => child.Visibility != Visibility.Collapsed);

    /// <summary>How wide and high the right-hand children are, side by side.</summary>
    private Size RightSize()
    {
        double width = 0, height = 0;
        int count = 0;
        foreach (UIElement child in Right)
        {
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
            count++;
        }
        return new Size(width + Math.Max(0, count - 1) * Gap, height);
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size available)
    {
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (UIElement child in InternalChildren) child.Measure(unbounded);
        Size title = Title?.DesiredSize ?? default, right = RightSize();
        twoLines = right.Width > 0 && title.Width + Gap + right.Width > available.Width;
        if (!twoLines) return new Size(Math.Min(available.Width, title.Width + (right.Width > 0 ? Gap + right.Width : 0)), Math.Max(title.Height, right.Height));
        Title?.Measure(new Size(available.Width, double.PositiveInfinity));
        // on their own line the children may still be too wide together: measured within the width, a wrapping row wraps
        foreach (UIElement child in Right) child.Measure(new Size(available.Width, double.PositiveInfinity));
        right = RightSize();
        double width = double.IsInfinity(available.Width) ? Math.Max(title.Width, right.Width) : available.Width;
        return new Size(width, (Title?.DesiredSize.Height ?? 0) + 2 + right.Height);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size final)
    {
        Size right = RightSize();
        double titleHeight = Title?.DesiredSize.Height ?? 0;
        double lineHeight = twoLines ? right.Height : Math.Max(titleHeight, right.Height);
        double top = twoLines ? titleHeight + 2 : 0;
        if (twoLines) Title?.Arrange(new Rect(0, 0, final.Width, titleHeight));
        else Title?.Arrange(new Rect(0, (lineHeight - titleHeight) / 2, Math.Max(0, final.Width - (right.Width > 0 ? right.Width + Gap : 0)), titleHeight));
        double x = Math.Max(0, final.Width - right.Width);
        foreach (UIElement child in Right)
        {
            double height = child.DesiredSize.Height;
            child.Arrange(new Rect(x, top + (lineHeight - height) / 2, child.DesiredSize.Width, height));
            x += child.DesiredSize.Width + Gap;
        }
        return final;
    }
}
