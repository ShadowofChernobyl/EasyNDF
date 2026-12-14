using System.Windows;
using System.Windows.Input;

namespace EasyNdf.App.Controls;

/// <summary>
/// A popup's dimmed backdrop takes no click in the first 0.4 s after the popup shows: the second click of a quick double
/// click on the button that opened it would otherwise land on the backdrop and close it at once.
/// Set <c>controls:BackdropClicks.Guard="True"</c> on the backdrop.
/// </summary>
public static class BackdropClicks
{
    /// <summary>How long after showing a click on the backdrop is ignored.</summary>
    private const long QuietMilliseconds = 400;

    public static readonly DependencyProperty GuardProperty = DependencyProperty.RegisterAttached(
        "Guard", typeof(bool), typeof(BackdropClicks), new PropertyMetadata(false, GuardChanged));

    /// <summary>When the backdrop last became visible (Environment.TickCount64).</summary>
    private static readonly DependencyProperty ShownAtProperty = DependencyProperty.RegisterAttached(
        "ShownAt", typeof(long), typeof(BackdropClicks), new PropertyMetadata(0L));

    public static bool GetGuard(DependencyObject element) => (bool)element.GetValue(GuardProperty);

    public static void SetGuard(DependencyObject element, bool value) => element.SetValue(GuardProperty, value);

    private static void GuardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement backdrop || e.NewValue is not true) return;
        backdrop.IsVisibleChanged += (_, shown) =>
        {
            if (shown.NewValue is true) backdrop.SetValue(ShownAtProperty, Environment.TickCount64);
        };
        backdrop.PreviewMouseLeftButtonDown += (_, click) =>
        {
            if (!ReferenceEquals(click.OriginalSource, backdrop)) return;
            if (Environment.TickCount64 - (long)backdrop.GetValue(ShownAtProperty) < QuietMilliseconds) click.Handled = true;
        };
    }
}
