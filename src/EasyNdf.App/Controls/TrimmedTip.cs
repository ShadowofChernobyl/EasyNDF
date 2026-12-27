using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>
/// Any text the app cuts short with "…" shows itself in full as a tooltip while the mouse is over it, everywhere at
/// once: a text block that trims, has no tooltip of its own and does not fit is given its whole text as its tooltip when
/// the mouse comes over it, and loses it again when it fits. Without it, a long mod, rule or file name cut short could
/// not be read anywhere. Of a text of many lines, such as a rule's long value, it shows the start: all of it filled the
/// screen from top to bottom.
/// </summary>
public static class TrimmedTip
{
    /// <summary>
    /// The tooltip this class gave, so it is taken away when the text fits again; one other code set since (a reused row's
    /// own tooltip) is not the same object, so it is never touched.
    /// </summary>
    private static readonly DependencyProperty GivenProperty =
        DependencyProperty.RegisterAttached("Given", typeof(string), typeof(TrimmedTip), new PropertyMetadata(null));

    /// <summary>
    /// Set on a text whose surroundings have a tooltip that says it whole when it is cut (<see cref="IsCut"/>): a tooltip
    /// of the text's own would cover that one, and what else it says.
    /// </summary>
    private static readonly DependencyProperty SaidAroundProperty =
        DependencyProperty.RegisterAttached("SaidAround", typeof(bool), typeof(TrimmedTip), new PropertyMetadata(false));

    /// <summary>Leaves a text to the tooltip of what it stands in.</summary>
    public static void LeaveToSurroundings(TextBlock text) => text.SetValue(SaidAroundProperty, true);

    /// <summary>Starts watching every text block of the app; called once at start-up.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(TextBlock), UIElement.MouseEnterEvent, new MouseEventHandler((sender, _) => Check((TextBlock)sender)));

    /// <summary>The mouse came over a text block: it gets its whole text as its tooltip if it is cut short, and loses it if not.</summary>
    private static void Check(TextBlock text)
    {
        if ((bool)text.GetValue(SaidAroundProperty)) return;
        bool given = text.GetValue(GivenProperty) is string tip && ReferenceEquals(text.ToolTip, tip);
        if (!given) text.ClearValue(GivenProperty);
        if (text.ToolTip is not null && !given) return;
        bool cut = text.TextTrimming != TextTrimming.None && text.Text.Length > 0 && IsCut(text);
        if (cut)
        {
            // a copy, so it is told apart from the same words set as a tooltip by other code
            string whole = text.Text.Length > MostShown ? text.Text[..MostShown] + "…" : new(text.Text.AsSpan());
            text.ToolTip = whole;
            text.SetValue(GivenProperty, whole);
        }
        else if (given)
        {
            text.ClearValue(FrameworkElement.ToolTipProperty);
            text.ClearValue(GivenProperty);
        }
    }

    /// <summary>The most of a text a tooltip shows: some 20 lines.</summary>
    private const int MostShown = 1_000;

    /// <summary>Whether the whole text needs more room than the block has: wider on one line, or taller when it wraps.</summary>
    public static bool IsCut(TextBlock text)
    {
        double width = text.ActualWidth - text.Padding.Left - text.Padding.Right;
        if (width <= 0) return true;
        var whole = new FormattedText(text.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(text).PixelsPerDip);
        if (text.TextWrapping == TextWrapping.NoWrap) return whole.WidthIncludingTrailingWhitespace > width + 0.5;
        whole.MaxTextWidth = width;
        return whole.Height > text.ActualHeight - text.Padding.Top - text.Padding.Bottom + 0.5;
    }
}
