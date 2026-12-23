using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EasyNdf.App.Pages;

/// <summary>
/// Dragging a file's tab left or right puts it in another place among the tabs. The tab stays under the pointer as it
/// moves; when its leading edge passes the middle of a tab beside it, that tab slides over into the place it left. Let go of,
/// it glides into its own place; Escape glides every tab back where it was. Files side by side follow the tabs' new
/// order. A press that does not move is a click as before.
/// </summary>
public partial class EditorPage
{
    /// <summary>How long a tab takes to slide into its place.</summary>
    private static readonly Duration TabGlide = new(TimeSpan.FromMilliseconds(160));

    /// <summary>The tab pressed, and where the mouse was pressed on it; null when no tab is pressed.</summary>
    private FileView? tabPressed;

    private Point tabPressedAt;

    /// <summary>Where the tab dragged was, across the tabs, when the drag started.</summary>
    private double tabStartLeft;

    /// <summary>Whether the tab pressed is being dragged (the mouse moved far enough).</summary>
    private bool tabDragging;

    /// <summary>The tabs' order when the drag started, for Escape.</summary>
    private List<FileView> tabOrderBefore = [];

    /// <summary>After Escape put the tab back, the release that ends the press does nothing (no click on the tab).</summary>
    private bool tabReleaseSwallowed;

    /// <summary>The window whose keys the drag listens to for Escape.</summary>
    private Window? tabDragKeysFrom;

    /// <summary>Lets a file's tab be dragged to another place among the tabs.</summary>
    private void LetTabBeDragged(FileView v)
    {
        v.Tab.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // × keeps its own click
            if (e.OriginalSource is DependencyObject source && IsInside(source, v.TabClose)) return;
            tabPressed = v;
            tabPressedAt = e.GetPosition(FileTabs);
            tabDragging = false;
            tabReleaseSwallowed = false;
        };
        v.Tab.PreviewMouseMove += (_, e) => TabMouseMoved(v, e);
        v.Tab.PreviewMouseLeftButtonUp += (_, e) => TabReleased(e);
        v.Tab.LostMouseCapture += (_, _) =>
        {
            if (!tabDragging || tabPressed != v) return;
            // Escape can take the mouse away before its key reaches the window: it still puts the tab back
            if (Keyboard.IsKeyDown(Key.Escape)) PutTabsBack();
            EndTabDrag();
        };
    }

    private static bool IsInside(DependencyObject element, DependencyObject container)
    {
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at == container) return true;
        return false;
    }

    /// <summary>
    /// The mouse moved with a tab pressed: past the system's drag distance the drag starts. The tab follows the pointer
    /// (kept within the row of tabs), and takes the place of a tab beside it once its leading edge passes that tab's middle.
    /// </summary>
    private void TabMouseMoved(FileView v, MouseEventArgs e)
    {
        // after Escape the press is over until the mouse is let go
        if (tabPressed != v || tabReleaseSwallowed || e.LeftButton != MouseButtonState.Pressed || openViews.Count < 2) return;
        Point at = e.GetPosition(FileTabs);
        if (!tabDragging)
        {
            if (Math.Abs(at.X - tabPressedAt.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            tabDragging = true;
            tabOrderBefore = [.. openViews];
            tabStartLeft = SlotLeft(v);
            // drawn over the tabs it passes
            Panel.SetZIndex(v.Tab, 1);
            v.Tab.CaptureMouse();
            tabDragKeysFrom = Window.GetWindow(this);
            // heard even when the window's own keys took Escape first
            tabDragKeysFrom?.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(TabDragEscape), handledEventsToo: true);
        }
        e.Handled = true;
        double left = Math.Clamp(tabStartLeft + at.X - tabPressedAt.X, 0, Math.Max(0, FileTabs.ActualWidth - v.Tab.ActualWidth));
        // its leading edge passing a tab's middle swaps them, as browsers' tabs do: a wide tab held at the row's end
        // still reaches the first or last place, and a swap never undoes itself while the pointer stays put
        double right = left + v.Tab.ActualWidth;
        int from = openViews.IndexOf(v);
        int to = from;
        while (to + 1 < openViews.Count && right > SlotMiddle(openViews[to + 1])) to++;
        while (to > 0 && left < SlotMiddle(openViews[to - 1])) to--;
        if (to != from)
        {
            // the tabs passed slide from where they are drawn now to their new places
            Dictionary<FileView, double> drawnAt = openViews.Where(other => other != v).ToDictionary(other => other, DrawnLeft);
            openViews.RemoveAt(from);
            openViews.Insert(to, v);
            PlaceTabsAround(v);
            FileTabs.UpdateLayout();
            foreach ((FileView other, double was) in drawnAt) Glide(other.Tab, was - SlotLeft(other));
        }
        // under the pointer, wherever its place is now
        Hold(v.Tab, left - SlotLeft(v));
    }

    /// <summary>Where a tab's place is across the tabs, without any slide it is making.</summary>
    private static double SlotLeft(FileView v) => VisualTreeHelper.GetOffset(v.Tab).X;

    private static double SlotMiddle(FileView v) => SlotLeft(v) + v.Tab.ActualWidth / 2;

    /// <summary>Where a tab is drawn across the tabs now: its place, and how far it is from it while it slides.</summary>
    private static double DrawnLeft(FileView v) => SlotLeft(v) + ShiftOf(v.Tab).X;

    /// <summary>The shift a tab is drawn with, away from its place.</summary>
    private static TranslateTransform ShiftOf(FrameworkElement tab)
    {
        if (tab.RenderTransform is TranslateTransform shift && !shift.IsFrozen) return shift;
        var made = new TranslateTransform();
        tab.RenderTransform = made;
        return made;
    }

    /// <summary>A tab drawn this far from its place, with no slide.</summary>
    private static void Hold(FrameworkElement tab, double x)
    {
        TranslateTransform shift = ShiftOf(tab);
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.X = x;
    }

    /// <summary>A tab sliding into its place from this far away, slowing as it arrives.</summary>
    private static void Glide(FrameworkElement tab, double from, Action? done = null)
    {
        if (Math.Abs(from) < 0.5)
        {
            Hold(tab, 0);
            done?.Invoke();
            return;
        }
        var slide = new DoubleAnimation(from, 0, TabGlide) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done is not null) slide.Completed += (_, _) => done();
        ShiftOf(tab).BeginAnimation(TranslateTransform.XProperty, slide);
    }

    /// <summary>
    /// The tabs put in their new order by moving the others around the one dragged: taking it out of the row would let
    /// go of the mouse and end the drag.
    /// </summary>
    private void PlaceTabsAround(FileView dragged)
    {
        for (int i = FileTabs.Children.Count - 1; i >= 0; i--)
            if (FileTabs.Children[i] != dragged.Tab) FileTabs.Children.RemoveAt(i);
        for (int i = 0; i < openViews.Count; i++)
            if (openViews[i] != dragged) FileTabs.Children.Insert(i, openViews[i].Tab);
    }

    /// <summary>The tab let go of: after a drag it glides into its place and the files side by side follow; no click.</summary>
    private void TabReleased(MouseButtonEventArgs e)
    {
        if (tabReleaseSwallowed)
        {
            tabReleaseSwallowed = false;
            tabPressed = null;
            e.Handled = true;
            return;
        }
        if (!tabDragging)
        {
            tabPressed = null;
            return;
        }
        e.Handled = true;
        EndTabDrag();
    }

    /// <summary>Escape while dragging: the tabs glide back to their order before the drag.</summary>
    private void TabDragEscape(object sender, KeyEventArgs e)
    {
        if (!tabDragging || e.Key != Key.Escape) return;
        e.Handled = true;
        PutTabsBack();
        EndTabDrag();
    }

    /// <summary>The tabs back in their order before the drag, each sliding from where it is drawn; the release that follows does nothing.</summary>
    private void PutTabsBack()
    {
        Dictionary<FileView, double> drawnAt = openViews.ToDictionary(v => v, DrawnLeft);
        openViews.Clear();
        openViews.AddRange(tabOrderBefore);
        if (tabPressed is not null) PlaceTabsAround(tabPressed);
        FileTabs.UpdateLayout();
        foreach ((FileView v, double was) in drawnAt)
            if (v != tabPressed) Glide(v.Tab, was - SlotLeft(v));
        if (tabPressed is not null) Hold(tabPressed.Tab, drawnAt[tabPressed] - SlotLeft(tabPressed));
        tabReleaseSwallowed = Mouse.LeftButton == MouseButtonState.Pressed;
    }

    /// <summary>
    /// The drag ends: the mouse let go, the tab dragged glides into its place (drawn over the others till it is there),
    /// and the files side by side are laid out in the tabs' order.
    /// </summary>
    private void EndTabDrag()
    {
        FileView? dragged = tabPressed;
        tabDragging = false;
        if (!tabReleaseSwallowed) tabPressed = null;
        tabDragKeysFrom?.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(TabDragEscape));
        tabDragKeysFrom = null;
        if (dragged?.Tab.IsMouseCaptured == true) dragged.Tab.ReleaseMouseCapture();
        ShowTabs();
        if (dragged is not null)
        {
            FileTabs.UpdateLayout();
            Glide(dragged.Tab, ShiftOf(dragged.Tab).X, () => Panel.SetZIndex(dragged.Tab, 0));
        }
        ShowSideBySide();
    }
}
