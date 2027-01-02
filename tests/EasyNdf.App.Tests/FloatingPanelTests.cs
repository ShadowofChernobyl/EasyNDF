using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Dialogs;
using Xunit;

namespace EasyNdf.App.Tests;

/// <summary>Where the app's panels are as one opens beside another and closes again (Specialties and Edit Specialty).</summary>
public class FloatingPanelTests
{
    private const double Width = 1360, Height = 800;

    private static void WithPanels(Action<FloatingPanel, FrameworkElement, FrameworkElement> check) => WindowThread.Run(() =>
    {
        var floating = new FloatingPanel();
        var window = new Border { Width = Width, Height = Height, Child = floating };
        window.Measure(new Size(Width, Height));
        window.Arrange(new Rect(0, 0, Width, Height));
        FrameworkElement list = new Border { Width = 420, Height = 680 }, edit = new Border { Width = 420, Height = 780 };
        floating.ShowOverApp(list, () => { });
        floating.ShowNested(edit, () => { });
        check(floating, list, edit);
    });

    private static MouseButtonEventArgs Click(FrameworkElement on, RoutedEvent what)
    {
        var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what, Source = on };
        on.RaiseEvent(click);
        return click;
    }

    [Fact]
    public void A_popup_goes_back_to_the_middle_once_the_one_beside_it_closes() => WithPanels((floating, list, edit) =>
    {
        Assert.Equal((Width - 420 - 32 - 420) / 2, Canvas.GetLeft(list));

        floating.CloseNested(edit);

        Assert.Equal((Width - 420) / 2, Canvas.GetLeft(list));
        Assert.Equal((Height - 680) / 2, Canvas.GetTop(list));
    });

    /// <summary>The second click of a double click on Done would otherwise tick what has moved under the mouse.</summary>
    [Fact]
    public void What_moves_back_under_the_mouse_takes_no_click_at_first() => WithPanels((floating, list, edit) =>
    {
        Assert.False(Click(list, UIElement.PreviewMouseDownEvent).Handled);
        Assert.False(Click(list, UIElement.PreviewMouseUpEvent).Handled);

        floating.CloseNested(edit);

        Assert.True(Click(list, UIElement.PreviewMouseDownEvent).Handled);
        Assert.True(Click(list, UIElement.PreviewMouseUpEvent).Handled);

        // another popup opened beside it at once can be used right away
        floating.ShowNested(edit, () => { });
        Assert.False(Click(edit, UIElement.PreviewMouseDownEvent).Handled);
    });
}
