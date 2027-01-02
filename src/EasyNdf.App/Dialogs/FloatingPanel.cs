using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// A panel shown beside a button, drawn in the app's own window as the ? buttons' popup is, rather than as a WPF Popup:
/// a Popup is a window of its own, and a large one with a search box and dropdowns was drawn for a moment at the
/// screen's corner, and closed when a choice was made in one of its dropdowns. A click anywhere outside the panel
/// closes it, as a popup's would; its own keys (Esc, Enter) are the panel's to handle. A panel with work in it to lose
/// is shown as the rule popup is (<see cref="ShowOverApp"/>): in the middle, over the app dimmed.
/// </summary>
public sealed class FloatingPanel : Grid
{
    /// <summary>How far the panel keeps from its button and from the window's edges.</summary>
    private const double Gap = 3, EdgeRoom = 8;

    private readonly Canvas layer = new();

    /// <summary>The panel shown (the first, with others nested in it); null while closed.</summary>
    private FrameworkElement? panel;

    /// <summary>What to do when the panel closes, whether by its own Done or a click outside it.</summary>
    private Action? closed;

    /// <summary>When the panel was shown (Environment.TickCount64): a click outside it in the first 0.4 s is ignored, as
    /// on a popup's backdrop (<see cref="Controls.BackdropClicks"/>), so the second click of a quick double click on its
    /// button does not close it at once.</summary>
    private long shownAt;

    /// <summary>
    /// When the first panel moved back to the middle (Environment.TickCount64), as the one beside it closed: a click in the next
    /// 0.4 s is ignored, on the panel too, so the second click of a quick double click on Done ticks nothing in what moved there.
    /// </summary>
    private long movedAt;

    /// <summary>Whether the click under way is one of those ignored: its release is too, as lists tick on that.</summary>
    private bool isIgnored;

    /// <summary>Builds the layer, closed: see-through, it takes the clicks outside the panel.</summary>
    public FloatingPanel()
    {
        Visibility = Visibility.Collapsed;
        Background = Brushes.Transparent;
        Children.Add(layer);
        PreviewMouseDown += (_, e) => e.Handled = isIgnored = Environment.TickCount64 - movedAt < 400;
        PreviewMouseUp += (_, e) =>
        {
            e.Handled = isIgnored;
            isIgnored = false;
        };
        MouseDown += (_, e) =>
        {
            if (panels.Any(each => each.IsMouseOver)) return;
            e.Handled = true;
            // the owner may take a click outside the panel for itself (another of its buttons)
            if (outside?.Invoke(e) == true) return;
            if (Environment.TickCount64 - shownAt < 400) return;
            // as the rule popup: the one on top is cancelled, which asks first when it has changes to lose
            if (cancels.LastOrDefault() is Action cancel) cancel();
            else Close();
        };
        SizeChanged += (_, _) => WindowResized();
    }

    /// <summary>What the owner does with a click outside the panel: true when it took it, so the panel is left to it.</summary>
    private Func<MouseButtonEventArgs, bool>? outside;

    /// <summary>For panels shown over the app dimmed (<see cref="ShowOverApp"/>, <see cref="ShowNested"/>): each one's own Cancel, the one on top last.</summary>
    private readonly List<Action> cancels = [];

    /// <summary>
    /// Shows a panel as the rule popup is shown: in the middle of the app's window, over the app dimmed; a click outside
    /// it does what its Cancel does.
    /// </summary>
    /// <param name="content">The panel.</param>
    /// <param name="cancel">Its Cancel, which may ask first.</param>
    public void ShowOverApp(FrameworkElement content, Action cancel)
    {
        ShowCentered(content);
        Background = Dimmed;
        cancels.Add(cancel);
        KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(content, KeyboardNavigationMode.Contained);
        StayInside(content);
    }

    /// <summary>
    /// Shows a panel in the middle of the app's window.
    /// </summary>
    /// <param name="content">The panel.</param>
    /// <param name="whenClosed">What to do when it closes.</param>
    /// <param name="clickOutside">What to do with a click outside the panel; true when it took the click (the panel is not closed).</param>
    public void ShowCentered(FrameworkElement content, Action? whenClosed = null, Func<MouseButtonEventArgs, bool>? clickOutside = null)
    {
        Close();
        hadKeyboard = Keyboard.FocusedElement as FrameworkElement;
        panel = content;
        panels.Add(content);
        closed = whenClosed;
        outside = clickOutside;
        layer.Children.Add(content);
        Visibility = Visibility.Visible;
        shownAt = Environment.TickCount64;
        UpdateLayout();
        Fit(content);
        PlaceInMiddle(content);
    }

    /// <summary>Puts a panel, measured, in the middle of the window.</summary>
    private void PlaceInMiddle(FrameworkElement content)
    {
        Canvas.SetLeft(content, Math.Round(Math.Max(EdgeRoom, (ActualWidth - content.DesiredSize.Width) / 2)));
        Canvas.SetTop(content, Math.Round(Math.Max(EdgeRoom, (ActualHeight - content.DesiredSize.Height) / 2)));
    }

    /// <summary>Whether a panel is shown.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>
    /// Shows a panel at the right of a button, its top level with the button's; at its left when there is no room at
    /// the right, and moved up when there is none below, never closer than 8 pixels to the window's edges.
    /// </summary>
    /// <param name="content">The panel.</param>
    /// <param name="button">The button it belongs to.</param>
    /// <param name="whenClosed">What to do when it closes.</param>
    public void Show(FrameworkElement content, FrameworkElement button, Action? whenClosed = null)
    {
        Close();
        hadKeyboard = Keyboard.FocusedElement as FrameworkElement;
        panel = content;
        panels.Add(content);
        closed = whenClosed;
        layer.Children.Add(content);
        Visibility = Visibility.Visible;
        shownAt = Environment.TickCount64;
        UpdateLayout();
        Fit(content);
        // opened in a tab's own window while a viewer keeps the app's popups in another: no button is beside it there
        if (button.FindCommonVisualAncestor(this) is null)
        {
            PlaceInMiddle(content);
            Window.GetWindow(this)?.Activate();
        }
        else Place(content, content.DesiredSize, button.TransformToVisual(this).TransformBounds(new Rect(button.RenderSize)));
        StayInside(content);
    }

    /// <summary>
    /// Shows a panel nested in the ones shown, as the rule popup's condition and action popups are: the first one beside
    /// the panel it is opened from, the two in the middle of the window over the app dimmed; one nested deeper in the
    /// middle, over those dimmed too. The panels under it stay as they are until it closes (<see cref="CloseNested"/>).
    /// </summary>
    /// <param name="content">The panel.</param>
    /// <param name="cancel">Its Cancel, which a click outside the panels does while it is on top.</param>
    public void ShowNested(FrameworkElement content, Action cancel)
    {
        if (panel is null) return;
        panels.Add(content);
        cancels.Add(cancel);
        shownAt = Environment.TickCount64;
        movedAt = 0;
        hadFocus.Push(Keyboard.FocusedElement as FrameworkElement);
        KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(content, KeyboardNavigationMode.Contained);
        if (panels.Count > 2) layer.Children.Add(new System.Windows.Shapes.Rectangle { Fill = Dimmed, Width = ActualWidth, Height = ActualHeight });
        else Background = Dimmed;
        layer.Children.Add(content);
        UpdateLayout();
        foreach (FrameworkElement each in panels) Fit(each);
        PlaceNested();
        StayInside(content);
    }

    /// <summary>
    /// Closes the nested panel on top. The first panel, left alone, goes back to the middle of the window; what moves under the
    /// mouse then takes no click for a moment (<see cref="movedAt"/>). The rule popup stays where its condition popup moved it.
    /// </summary>
    /// <param name="content">The panel: nothing is closed when another is on top.</param>
    public void CloseNested(FrameworkElement content)
    {
        if (panels.Count < 2 || !ReferenceEquals(panels[^1], content)) return;
        panels.RemoveAt(panels.Count - 1);
        cancels.RemoveAt(cancels.Count - 1);
        int at = layer.Children.IndexOf(content);
        layer.Children.RemoveAt(at);
        if (layer.Children[at - 1] is System.Windows.Shapes.Rectangle) layer.Children.RemoveAt(at - 1);
        if (panels.Count == 1)
        {
            PlaceInMiddle(panels[0]);
            movedAt = Environment.TickCount64;
        }
        // the keyboard goes back to what opened it, so Esc and Tab work in the panel under it
        FrameworkElement under = hadFocus.Pop() is { IsVisible: true } had && had.IsDescendantOf(panels[^1]) ? had : panels[^1];
        under.Focus();
    }

    /// <summary>Asks a question over the panels; the box or button that had the keyboard has it again after, while it is still there.</summary>
    public async Task<DialogAnswer> Ask(string message, DialogOptions options)
    {
        var had = Keyboard.FocusedElement as FrameworkElement;
        DialogAnswer answer = await MainView.Of(this).Messages.Ask(message, options);
        if (had?.IsVisible == true && had.IsDescendantOf(this)) had.Focus();
        return answer;
    }

    /// <summary>"Discard your changes?", as the rule popup asks: whether they may go.</summary>
    public async Task<bool> MayDiscard() =>
        (await Ask(Texts.Get("Rules.DiscardChanges"), new DialogOptions { Icon = DialogIcon.Warning, Ok = Texts.Get("Rules.Discard") })).Choice == DialogChoice.Ok;

    /// <summary>What had the keyboard when the first panel opened.</summary>
    private FrameworkElement? hadKeyboard;

    /// <summary>What had the keyboard when each nested panel opened.</summary>
    private readonly Stack<FrameworkElement?> hadFocus = [];

    /// <summary>What dims the app under nested panels, as under the app's other windows.</summary>
    private static readonly Brush Dimmed = Frozen(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>The panels shown: the first, then those nested in it, the one on top last.</summary>
    private readonly List<FrameworkElement> panels = [];

    /// <summary>
    /// The first two panels side by side in the middle, 32 pixels apart as the rule popup and its condition popup are, one
    /// over the other only where the window is too narrow for both; those nested deeper in the middle.
    /// </summary>
    private void PlaceNested()
    {
        if (panels.Count < 2) return;
        double beside = Math.Max(10, (ActualWidth - panels[0].DesiredSize.Width - 32 - panels[1].DesiredSize.Width) / 2);
        for (int index = 0; index < panels.Count; index++)
        {
            Size size = panels[index].DesiredSize;
            double left = index == 0 ? beside : index == 1 ? ActualWidth - beside - size.Width : (ActualWidth - size.Width) / 2;
            Canvas.SetLeft(panels[index], Math.Round(Math.Max(EdgeRoom, left)));
            Canvas.SetTop(panels[index], Math.Round(Math.Max(EdgeRoom, (ActualHeight - size.Height) / 2)));
        }
    }

    /// <summary>
    /// The window took another size (dragged, or the panels came with their tab from one window to another): nested
    /// panels in the middle again, a panel alone kept inside.
    /// </summary>
    private void WindowResized()
    {
        // a panel being opened is placed once it is measured
        if (panel is null || double.IsNaN(Canvas.GetLeft(panel))) return;
        foreach (System.Windows.Shapes.Rectangle veil in layer.Children.OfType<System.Windows.Shapes.Rectangle>()) (veil.Width, veil.Height) = (ActualWidth, ActualHeight);
        foreach (FrameworkElement each in panels) Fit(each);
        if (panels.Count > 1)
        {
            PlaceNested();
            return;
        }
        Size size = panel.DesiredSize;
        if (cancels.Count > 0)
        {
            // one shown over the app dimmed is in the middle of the new size too
            PlaceInMiddle(panel);
            return;
        }
        Canvas.SetLeft(panel, Math.Round(Math.Max(EdgeRoom, Math.Min(Canvas.GetLeft(panel), ActualWidth - EdgeRoom - size.Width))));
        Canvas.SetTop(panel, Math.Round(Math.Max(EdgeRoom, Math.Min(Canvas.GetTop(panel), ActualHeight - EdgeRoom - size.Height))));
    }

    /// <summary>
    /// A panel whose list is made as it scrolls into view only knows its full size once drawn: moved up then, as far as it
    /// must to stay inside the window (never down, so it does not jump as its list shrinks and grows).
    /// </summary>
    private void StayInside(FrameworkElement content) => content.SizeChanged += (_, e) =>
    {
        if (!panels.Contains(content)) return;
        double top = Canvas.GetTop(content);
        double room = ActualHeight - EdgeRoom - e.NewSize.Height * Shrink(content, e.NewSize);
        if (top > room) Canvas.SetTop(content, Math.Round(Math.Max(EdgeRoom, room)));
    };

    /// <summary>Measures a panel at its full size, drawn smaller when the window has no room for that.</summary>
    private void Fit(FrameworkElement content)
    {
        content.LayoutTransform = Transform.Identity;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (Shrink(content, content.DesiredSize) < 1) content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    /// <summary>
    /// Draws a panel taller or wider than the window as much smaller as it needs, so its buttons at the bottom can be
    /// reached in a small window or at a large interface size; gives how much, 1 for not at all. While it is shown it
    /// is never drawn larger again, so its text does not change size as its list grows and shrinks.
    /// </summary>
    private double Shrink(FrameworkElement content, Size full)
    {
        double now = content.LayoutTransform is ScaleTransform scale ? scale.ScaleX : 1;
        if (full.Height <= 0 || full.Width <= 0 || ActualHeight <= 2 * EdgeRoom || ActualWidth <= 2 * EdgeRoom) return now;
        double fits = Math.Min((ActualHeight - 2 * EdgeRoom) / full.Height, (ActualWidth - 2 * EdgeRoom) / full.Width);
        if (fits >= now) return now;
        content.LayoutTransform = new ScaleTransform(fits, fits);
        return fits;
    }

    /// <summary>Puts the panel at the right of its button, or at its left when there is no room, inside the window.</summary>
    private void Place(FrameworkElement content, Size size, Rect at)
    {
        double x = at.Right + Gap;
        if (x + size.Width > ActualWidth - EdgeRoom) x = at.Left - Gap - size.Width;
        double y = Math.Min(at.Top, ActualHeight - EdgeRoom - size.Height);
        Canvas.SetLeft(content, Math.Round(Math.Max(EdgeRoom, x)));
        Canvas.SetTop(content, Math.Round(Math.Max(EdgeRoom, y)));
    }

    /// <summary>Closes the panel shown, if any.</summary>
    public void Close()
    {
        if (panel is null) return;
        bool hasKeyboard = IsKeyboardFocusWithin;
        layer.Children.Clear();
        panels.Clear();
        hadFocus.Clear();
        Background = Brushes.Transparent;
        panel = null;
        outside = null;
        cancels.Clear();
        Visibility = Visibility.Collapsed;
        if (hasKeyboard) GiveKeyboardBack();
        Action? whenClosed = closed;
        closed = null;
        whenClosed?.Invoke();
    }

    /// <summary>
    /// The keyboard goes back to what had it before the first panel, such as a list of cards, so Ctrl+A, Delete and the
    /// arrow keys work there again. Not to a box: Ctrl+Z would take back what was typed in it, not the panel's change.
    /// </summary>
    private void GiveKeyboardBack()
    {
        if (hadKeyboard is not { IsVisible: true } had || had is Window) return;
        if (had is TextBoxBase or ComboBox || !had.Focus()) Units.ClickToChange.GiveKeysToWindow(had);
    }

    /// <summary>Esc closes the panel when the panel itself did not take the key.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || !IsOpen) return;
        e.Handled = true;
        Close();
    }
}
