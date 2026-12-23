using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>
/// A list's own zoom, as the Armory's cards have: Ctrl and the wheel over the list step it larger or smaller, Ctrl and
/// the middle button put it back to 100%. Each list keeps its zoom, saved under its own name in the app's state.
/// </summary>
public static class ListZoom
{
    /// <summary>The zooms offered, in percent, as the Armory's.</summary>
    public static readonly int[] Steps = [50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200];

    /// <summary>The usual zoom, which Ctrl and the middle button go back to.</summary>
    public const int Usual = 100;

    /// <summary>A list's zoom in percent, as saved under <paramref name="key"/>; 100 when none is.</summary>
    public static int Saved(string key) =>
        AppData.Current.State[key]?.GetValue<int>() is int kept && kept >= Steps[0] && kept <= Steps[^1] ? kept : Usual;

    /// <summary>The zoom one step larger (<paramref name="direction"/> 1) or smaller (-1) than <paramref name="percent"/>.</summary>
    public static int Step(int percent, int direction)
    {
        int at = Array.FindIndex(Steps, step => step >= percent);
        if (at < 0) at = Steps.Length - 1;
        return Steps[Math.Clamp(at + direction, 0, Steps.Length - 1)];
    }

    /// <summary>Whether a press is Ctrl and the middle button: the zoom back to 100%.</summary>
    public static bool IsReset(MouseButtonEventArgs e) => e.ChangedButton == MouseButton.Middle && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

    /// <summary>A frozen scale of this size, for a layout transform.</summary>
    public static ScaleTransform Scale(double scale)
    {
        var transform = new ScaleTransform(scale, scale);
        transform.Freeze();
        return transform;
    }

    /// <summary>
    /// Gives <paramref name="over"/> its own zoom, saved under <paramref name="key"/>: <paramref name="apply"/> draws the
    /// list at a scale (1 at 100%), now and at each change. Heard before any scrolling box inside takes the wheel.
    /// </summary>
    public static void Attach(UIElement over, string key, Action<double> apply)
    {
        over.SetValue(ZoomsProperty, true);
        int percent = Saved(key);
        apply(percent / 100.0);
        over.PreviewMouseWheel += (_, e) =>
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            Set(Step(percent, e.Delta > 0 ? 1 : -1));
        };
        over.PreviewMouseDown += (_, e) =>
        {
            if (!IsReset(e)) return;
            e.Handled = true;
            Set(Usual);
        };

        void Set(int next)
        {
            if (next == percent) return;
            percent = next;
            AppData.Current.State[key] = percent;
            AppData.Current.SaveState();
            apply(percent / 100.0);
        }
    }

    /// <summary>Marks an element whose list has its own zoom, so smooth scrolling leaves Ctrl and the wheel to it.</summary>
    private static readonly DependencyProperty ZoomsProperty = DependencyProperty.RegisterAttached("Zooms", typeof(bool), typeof(ListZoom), new PropertyMetadata(false));

    /// <summary>Whether an element is in a list that has its own zoom (<see cref="Attach"/>).</summary>
    public static bool IsInZoomedList(DependencyObject? element)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at.GetValue(ZoomsProperty) is true) return true;
        return false;
    }

    /// <summary>The item style each list had before its first zoom, which the zoomed style is based on.</summary>
    private static readonly ConditionalWeakTable<ItemsControl, Style?> Originals = new();

    /// <summary>
    /// Draws each item of a list at a scale, keeping the list's own item style: a list box's rows are list box items,
    /// an items control's are content presenters.
    /// </summary>
    public static void ScaleItems(ItemsControl list, double scale)
    {
        Style? original = Originals.GetValue(list, each => each.ItemContainerStyle);
        Type container = list is ListBox ? typeof(ListBoxItem) : typeof(ContentPresenter);
        list.ItemContainerStyle = new Style(container, original) { Setters = { new Setter(FrameworkElement.LayoutTransformProperty, Scale(scale)) } };
    }
}
