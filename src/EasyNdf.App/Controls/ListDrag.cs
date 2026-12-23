using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>Where a row dragged over a list's line would go: above it, or below it.</summary>
public enum DropSpot
{
    /// <summary>Above the line.</summary>
    Before,

    /// <summary>Below the line (under a group's heading: into the group, as its first).</summary>
    After,
}

/// <summary>
/// Dragging a list's lines to move them: a line pressed and dragged a few pixels is highlighted, and as the pointer
/// moves it snaps from place to place in the list itself, each a place it can land, the lines around it stepping aside;
/// it steps in when it would land inside a group's box. Dropping it there moves it; Escape puts it back. Near the list's
/// top or bottom edge the list scrolls. Tuned for speed: the list follows the mouse itself (it holds the mouse while
/// dragging) rather than through Windows' drag and drop, whose steps came late, and only the lines drawn are looked
/// at, not every line of a long list. Keep it that way when tidying.
/// </summary>
public sealed class ListDrag
{
    /// <summary>How far a line inside a group's box sits in from one outside it, for the lifted line to step in.</summary>
    private const double GroupIndent = 18;

    private readonly ItemsControl list;
    private readonly Func<ScrollViewer?> scroller;
    private readonly Func<object, bool> canDrag;
    private readonly Action<object, object?, DropSpot> drop;
    private readonly Func<object, object?, DropSpot, bool> landsInGroup;
    private readonly Func<object, object?> keyOf;
    private readonly Func<object, object?> boxOf;
    private Point pressedAt;
    private object? pressed;

    // the drag under way
    private object? dragged;
    private FrameworkElement? source;
    private double grabbedAt;
    private readonly HashSet<FrameworkElement> slid = [];
    private readonly HashSet<FrameworkElement> held = [];
    private object? draggedBox;
    private (object? Item, DropSpot Spot) aim;
    private bool wasInGroup;
    private Panel? host;
    // the window whose keys are heard while dragging: the keyboard is seldom in the list itself
    private Window? keysFrom;
    // after Escape put the line back, the release that ends the press does nothing (no click on the line under it)
    private bool releaseSwallowed;

    /// <summary>
    /// Set on a list while one of its lines is dragged, and passed down to its lines: their selection colour is hidden
    /// then, so the only line highlighted is the one dragged.
    /// </summary>
    public static readonly DependencyProperty DraggingProperty = DependencyProperty.RegisterAttached(
        "Dragging", typeof(bool), typeof(ListDrag), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <inheritdoc cref="DraggingProperty"/>
    public static bool GetDragging(DependencyObject element) => (bool)element.GetValue(DraggingProperty);

    /// <inheritdoc cref="DraggingProperty"/>
    public static void SetDragging(DependencyObject element, bool value) => element.SetValue(DraggingProperty, value);

    /// <summary>
    /// Set on the line being dragged, and passed down to what it holds: it is drawn in the selection colour, so the
    /// highlight is part of the line and moves with it.
    /// </summary>
    public static readonly DependencyProperty IsDraggedLineProperty = DependencyProperty.RegisterAttached(
        "IsDraggedLine", typeof(bool), typeof(ListDrag), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <inheritdoc cref="IsDraggedLineProperty"/>
    public static bool GetIsDraggedLine(DependencyObject element) => (bool)element.GetValue(IsDraggedLineProperty);

    /// <inheritdoc cref="IsDraggedLineProperty"/>
    public static void SetIsDraggedLine(DependencyObject element, bool value) => element.SetValue(IsDraggedLineProperty, value);

    /// <summary>Lets a list's lines be dragged.</summary>
    /// <param name="list">The list.</param>
    /// <param name="scroller">The list's scroller, scrolled near its edges.</param>
    /// <param name="canDrag">Whether a line may be dragged (a locked rule may not).</param>
    /// <param name="drop">The line dragged, the line dropped on (null for the empty part under the lines), and where.</param>
    /// <param name="landsInGroup">Whether the line dragged would land in a group's box, dropped there: it then steps in.</param>
    /// <param name="keyOf">
    /// What a line shows (a rule, a mod, a rule set): the line dragged is found by it at each step, as a list that
    /// draws its lines again, or reuses them while scrolling, may show it in another of its line holders.
    /// </param>
    /// <param name="boxOf">
    /// The group box a line is in, the same for a heading and its lines (null for a line in no group). A heading
    /// dragged takes its whole box along, which lands only before or after another box, never inside it.
    /// </param>
    public ListDrag(ItemsControl list, Func<ScrollViewer?> scroller, Func<object, bool> canDrag, Action<object, object?, DropSpot> drop,
        Func<object, object?, DropSpot, bool> landsInGroup, Func<object, object?> keyOf, Func<object, object?> boxOf)
    {
        this.keyOf = keyOf;
        this.boxOf = boxOf;
        this.list = list;
        this.scroller = scroller;
        this.canDrag = canDrag;
        this.drop = drop;
        this.landsInGroup = landsInGroup;
        list.PreviewMouseLeftButtonDown += Pressed;
        list.PreviewMouseMove += Moved;
        list.PreviewMouseLeftButtonUp += Released;
        list.LostMouseCapture += (_, _) => { if (dragged is not null) PutDown(); };
        list.PreviewKeyDown += EscapePressed;
    }

    /// <summary>Escape while dragging: the line goes back where it was (letting go of the mouse puts it down undropped).</summary>
    private void EscapePressed(object sender, KeyEventArgs e)
    {
        if (dragged is null || e.Key != Key.Escape) return;
        e.Handled = true;
        releaseSwallowed = Mouse.LeftButton == MouseButtonState.Pressed;
        list.ReleaseMouseCapture();
    }

    /// <summary>The line under a point of the list, and its container; null for none.</summary>
    private (object? Item, FrameworkElement? Container) LineAt(DependencyObject? at)
    {
        if (at is null || ItemsControl.ContainerFromElement(list, at) is not FrameworkElement container) return (null, null);
        object item = list.ItemContainerGenerator.ItemFromContainer(container);
        return item == DependencyProperty.UnsetValue ? (null, null) : (item, container);
    }

    private void Pressed(object sender, MouseButtonEventArgs e)
    {
        releaseSwallowed = false;
        // buttons and switches on a line keep their clicks
        if (e.OriginalSource is DependencyObject at && IsInButton(at)) { pressed = null; return; }
        (pressed, source) = LineAt(e.OriginalSource as DependencyObject);
        pressedAt = e.GetPosition(list);
        if (source is not null) grabbedAt = e.GetPosition(source).Y;
    }

    private static bool IsInButton(DependencyObject at)
    {
        for (DependencyObject? each = at; each is not null and not ItemsControl; each = VisualTreeHelper.GetParent(each) ?? LogicalTreeHelper.GetParent(each))
            if (each is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private void Moved(object sender, MouseEventArgs e)
    {
        if (dragged is not null)
        {
            e.Handled = true;
            Follow(e.GetPosition(list).Y);
            return;
        }
        if (pressed is null || source is null || e.LeftButton != MouseButtonState.Pressed) return;
        Vector moved = e.GetPosition(list) - pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        object line = pressed;
        pressed = null;
        if (!canDrag(line)) return;
        // the press may have drawn the list again (a rule clicked is selected): the line's holder is found anew
        host = VisualTreeHelper.GetParent(source) as Panel;
        if (LinesInView().FirstOrDefault(each => Equals(keyOf(each.Item), keyOf(line))) is { Container: not null } now) (line, source) = (now.Item, now.Container);
        Lift(line, source);
        list.CaptureMouse();
        keysFrom = Window.GetWindow(list);
        if (keysFrom is not null) keysFrom.PreviewKeyDown += EscapePressed;
        Follow(e.GetPosition(list).Y);
    }

    /// <summary>The button let go: during a drag, the line is dropped where it shows; the click it ends does nothing else.</summary>
    private void Released(object sender, MouseButtonEventArgs e)
    {
        pressed = null;
        if (dragged is null)
        {
            if (releaseSwallowed) e.Handled = true;
            releaseSwallowed = false;
            return;
        }
        e.Handled = true;
        object line = LinesInView().FirstOrDefault(each => Equals(keyOf(each.Item), keyOf(dragged))).Item ?? dragged;
        (object? item, DropSpot spot) = aim;
        PutDown();
        list.ReleaseMouseCapture();
        if (item is null || !IsDraggedItem(item, line)) drop(line, item, spot);
    }

    /// <summary>The line is taken: highlighted, and drawn above the lines it passes; a heading takes its box along.</summary>
    private void Lift(object line, FrameworkElement container)
    {
        dragged = line;
        // a heading is its box's key too: the lines with the same box move with it
        draggedBox = Equals(boxOf(line), null) || !IsHeadingOfItsBox(line) ? null : boxOf(line);
        host = VisualTreeHelper.GetParent(container) as Panel;
        SetDragging(list, true);
        aim = (line, DropSpot.Before);
        // it is drawn as it sits: in a box or not; it steps in or out from there
        wasInGroup = landsInGroup(line, line, DropSpot.Before);
    }

    /// <summary>Whether a line was part of what was dragged (after the drag ended): it then lands where it was.</summary>
    private bool IsDraggedItem(object item, object line) =>
        Equals(keyOf(item), keyOf(line)) || (IsHeadingOfItsBox(line) && boxOf(line) is object box && Equals(boxOf(item), box));

    /// <summary>Whether a line is its box's heading: dragged, it takes the box along (the lines' own say, by their key).</summary>
    private bool IsHeadingOfItsBox(object line) => keyOf(line) is string key ? key.StartsWith("group:", StringComparison.Ordinal) : keyOf(line) is not null && ReferenceEquals(keyOf(line), boxOf(line));

    /// <summary>Whether a line shows what is being dragged: the line itself, or a line of the box dragged.</summary>
    private bool IsDragged(object item) => dragged is not null && (Equals(keyOf(item), keyOf(dragged)) || (draggedBox is not null && Equals(boxOf(item), draggedBox)));

    /// <summary>The holders showing what is dragged: highlighted, and drawn above the lines they pass; the others plain again.</summary>
    private void Hold(IReadOnlyCollection<FrameworkElement> containers)
    {
        foreach (FrameworkElement old in held.Where(each => !containers.Contains(each)).ToList()) LetGo(old);
        foreach (FrameworkElement container in containers)
        {
            if (!held.Add(container)) continue;
            Panel.SetZIndex(container, 1);
            SetIsDraggedLine(container, true);
        }
    }

    /// <summary>A holder that showed what is dragged no longer does: plain again, in its place.</summary>
    private void LetGo(FrameworkElement container)
    {
        held.Remove(container);
        container.ClearValue(IsDraggedLineProperty);
        Panel.SetZIndex(container, 0);
        if (container.RenderTransform is TranslateTransform own && !own.IsFrozen) own.X = own.Y = 0;
    }

    /// <summary>The drag ended: the lines go back to their places (the list is drawn again after a drop), the highlight goes.</summary>
    private void PutDown()
    {
        if (keysFrom is not null) keysFrom.PreviewKeyDown -= EscapePressed;
        keysFrom = null;
        list.ClearValue(DraggingProperty);
        foreach (FrameworkElement each in held.ToList()) LetGo(each);
        foreach (FrameworkElement each in slid) each.RenderTransform = Transform.Identity;
        slid.Clear();
        dragged = null;
        draggedBox = null;
        source = null;
        host = null;
    }

    /// <summary>
    /// The lines drawn now (the list's panel holds only those of a long, virtualized list), from the top, each with where
    /// it sits when not slid aside.
    /// </summary>
    private List<(object Item, FrameworkElement Container, double Top)> LinesInView()
    {
        var lines = new List<(object Item, FrameworkElement Container, double Top)>();
        if (host is null) return lines;
        foreach (UIElement child in host.Children)
        {
            if (child is not FrameworkElement container || !container.IsVisible) continue;
            object item = list.ItemContainerGenerator.ItemFromContainer(container);
            if (item == DependencyProperty.UnsetValue) continue;
            double shift = container.RenderTransform is TranslateTransform slide ? slide.Y : 0;
            lines.Add((item, container, container.TranslatePoint(default, list).Y - shift));
        }
        lines.Sort((one, other) => one.Top.CompareTo(other.Top));
        return lines;
    }

    /// <summary>The pointer moved during a drag: what is dragged snaps to the place nearest it, the other lines step aside.</summary>
    private void Follow(double y)
    {
        if (dragged is null) return;
        ScrollNearEdges(y);
        List<(object Item, FrameworkElement Container, double Top)> lines = LinesInView();
        // what is dragged, wherever it is drawn now (a line, or a box's lines); scrolled out of view, nothing is
        int from = lines.FindIndex(line => IsDragged(line.Item));
        int last = lines.FindLastIndex(line => IsDragged(line.Item));
        Hold([.. lines.Where(line => IsDragged(line.Item)).Select(line => line.Container)]);
        if (from < 0) return;
        double height = lines[last].Top + lines[last].Container.ActualHeight - lines[from].Top;

        // the line under the pointer, as the lines sit unmoved, and which half of it
        int over = lines.FindIndex(line => !IsDragged(line.Item) && y >= line.Top && y < line.Top + line.Container.ActualHeight);
        int slot;
        if (over >= 0)
        {
            DropSpot spot = y < lines[over].Top + lines[over].Container.ActualHeight / 2 ? DropSpot.Before : DropSpot.After;
            // a box dragged lands only before or after another box: over a box's line, it goes to the near edge
            if (draggedBox is not null && boxOf(lines[over].Item) is object box)
            {
                int first = lines.FindIndex(line => Equals(boxOf(line.Item), box));
                int end = lines.FindLastIndex(line => Equals(boxOf(line.Item), box));
                (over, spot) = over < from ? (first, DropSpot.Before) : (end, DropSpot.After);
            }
            aim = (lines[over].Item, spot);
            slot = over + (spot == DropSpot.After ? 1 : 0);
        }
        else if (y < lines[0].Top)
        {
            aim = (lines[0].Item, DropSpot.Before);
            slot = 0;
        }
        else if (y >= lines[^1].Top + lines[^1].Container.ActualHeight)
        {
            aim = (null, DropSpot.After);
            slot = lines.Count;
        }
        else
        {
            // on the gap it left: where it was
            aim = (dragged, DropSpot.Before);
            slot = from;
        }
        // just below itself is where it is (a line last in its box can still step out of the box there)
        if (slot > from && slot <= last + 1) slot = from;

        // the lines between where it was and where it would go slide over by its height, opening the gap there
        for (int i = 0; i < lines.Count; i++)
        {
            if (i >= from && i <= last) continue;
            double to = i > last && i < slot ? -height : i >= slot && i < from ? height : 0;
            Slide(lines[i].Container, to);
        }
        bool lands = draggedBox is null && landsInGroup(dragged, aim.Item, aim.Spot);
        // it sits in the gap, not under the pointer: it snaps from one place it can land to the next
        double gapTop = slot == from ? lines[from].Top
            : slot < from ? lines[slot].Top
            : lines[slot - 1].Top + lines[slot - 1].Container.ActualHeight - height;
        for (int i = from; i <= last; i++)
        {
            FrameworkElement container = lines[i].Container;
            if (container.RenderTransform is not TranslateTransform own || own.IsFrozen) container.RenderTransform = own = new TranslateTransform();
            slid.Add(container);
            own.X = ((lands ? 1 : 0) - (wasInGroup && draggedBox is null ? 1 : 0)) * GroupIndent;
            own.Y = gapTop - lines[from].Top;
        }
    }

    /// <summary>A line steps to its place beside the gap at once: no gliding, the list snaps.</summary>
    private void Slide(FrameworkElement container, double to)
    {
        if (container.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
        {
            if (to == 0) return;
            container.RenderTransform = slide = new TranslateTransform();
        }
        slid.Add(container);
        slide.Y = to;
    }

    /// <summary>Near the list's top or bottom edge, or past it, it scrolls a little at each step of the drag.</summary>
    private void ScrollNearEdges(double yInList)
    {
        if (scroller() is not ScrollViewer view) return;
        double y = list.TranslatePoint(new Point(0, yInList), view).Y;
        if (y < 24) view.ScrollToVerticalOffset(view.VerticalOffset - 8);
        else if (y > view.ActualHeight - 24) view.ScrollToVerticalOffset(view.VerticalOffset + 8);
    }
}
