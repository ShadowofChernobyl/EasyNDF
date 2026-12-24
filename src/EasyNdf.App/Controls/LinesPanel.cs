using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>
/// A line of a <see cref="LinesPanel"/> list whose height is the same as every other line of its kind: a row of cards,
/// and a group's last row, which keeps a gap under it, are two kinds. A line that is not one is of its type's kind.
/// </summary>
public interface ILineKind
{
    /// <summary>What sets the line apart from the other lines of its type, such as being a group's last row.</summary>
    object Kind { get; }
}

/// <summary>
/// The panel of a long list of lines (the Armory's rows of cards under their headings): only the lines in sight, and
/// half a screen above and below, are made, as in WPF's VirtualizingStackPanel. That panel guesses the height of the
/// lines it has not made from those it has, and corrects the guess as more are made, so the scrollbar's thumb jumped
/// back and forth while new rows came into sight. Here one line of each kind is measured, and the lines of a kind are
/// all as tall (<see cref="ILineKind"/>), so the place of every line is known and the thumb moves evenly.
/// </summary>
/// <remarks>
/// Tuned for speed: a row of cards takes some milliseconds to make, most of the time a frame has. So only the lines in
/// sight are made at once; those half a screen above and below are made between frames, one at a time, before the
/// scroll gets to them. And a line that is out of reach shows another one without leaving the window: taken out and put
/// back, WPF went through everything in it for its styles and fonts, a third of what a row took. Keep it that way when
/// tidying.
/// </remarks>
public sealed class LinesPanel : VirtualizingPanel, IScrollInfo
{
    /// <summary>How far the arrow keys and the scrollbar's arrows scroll, as in WPF's own lists.</summary>
    private const double LineStep = 16;

    /// <summary>How far a notch of the wheel scrolls where SmoothScrolling does not take it, as in WPF's own lists.</summary>
    private const double WheelStep = 48;

    /// <summary>
    /// The lines made, in the list's order, as the generator counts them. The panel's children are the same lines, but in
    /// the order they were first made (see <see cref="GetVisualChild"/>).
    /// </summary>
    private readonly List<UIElement> lines = [];

    /// <summary>Whether a line near the ones in sight is to be made at the next measure, and whether that has been asked for.</summary>
    private bool makesOneAhead, aheadIsAsked;

    /// <summary>How many lines out of reach are kept for the next ones, past those there is a use for.</summary>
    private const int LinesToSpare = 6;

    /// <summary>The height of a line of each kind, measured on one of them.</summary>
    private readonly Dictionary<(Type, object?), double> kindHeights = [];

    /// <summary>The height of each line measured so far, by its place in the list, for a kind whose lines differ.</summary>
    private readonly Dictionary<int, double> madeHeights = [];

    /// <summary>Where each line starts; the last entry is where the last line ends, the height of the whole list.</summary>
    private double[] tops = [0];

    /// <summary>The width the heights were measured at; a line wider or narrower may be taller or shorter.</summary>
    private double measuredWidth = double.NaN;

    private Size viewport, extent;
    private double offset;

    /// <summary>How far the lines are scrolled sideways: only where the list may be, as a table wider than its place.</summary>
    private double offsetAcross;

    /// <summary>
    /// The lines laid out at the last measure, while a bar or the window's edge is dragged. Tuned for speed: during a drag only
    /// the lines in sight are laid out, as each step changes every line's width; those kept out of sight stay as they
    /// were, and nothing is let go of, until the drag ends. Keep it that way when tidying.
    /// </summary>
    private (int First, int Last)? laidOutInDrag;

    /// <summary>Where a line out of sight is put during a drag.</summary>
    private const double OutOfSight = -100000;

    /// <summary>The rows of cards (the lines that are an <see cref="ILineKind"/>) as ready pictures, while the list is shown and no bar is dragged.</summary>
    private readonly KeptPictures pictures = new();

    /// <summary>Follows the drags: when one ends, every line is laid out at the width there is now.</summary>
    public LinesPanel()
    {
        Action dragEnded = () =>
        {
            laidOutInDrag = null;
            InvalidateMeasure();
        };
        Loaded += (_, _) => LayoutDrag.Ended += dragEnded;
        Unloaded += (_, _) => LayoutDrag.Ended -= dragEnded;
        // a list put away holds no pictures of its rows
        IsVisibleChanged += (_, _) => KeepPictures();
    }

    /// <summary>Keeps every row of cards made as a picture, or lets go of them: a hidden list's, and those whose width changes at each step of a drag.</summary>
    private void KeepPictures()
    {
        bool keep = IsVisible && !LayoutDrag.IsUnderWay && pictures.CanKeep(viewport.Width);
        IItemContainerGenerator generator = ItemContainerGenerator;
        IList items = ItemsControl.GetItemsOwner(this)?.Items ?? (IList)Array.Empty<object>();
        for (int at = 0; at < lines.Count; at++)
        {
            int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(at, 0));
            pictures.Keep(lines[at], keep && index >= 0 && index < items.Count && items[index] is ILineKind);
        }
    }

    /// <summary>The lines in the list's order, whatever order they were made in: the order Tab and screen readers go through them.</summary>
    protected override Visual GetVisualChild(int index) => lines.Count == VisualChildrenCount ? lines[index] : base.GetVisualChild(index);

    /// <summary>
    /// Shows lines in a list. Tuned for speed: when they are laid out as the ones there are, as after a change to one
    /// unit, the lines on screen are given the new ones, as when the list scrolls, rather than all made again. Keep it
    /// that way when tidying.
    /// </summary>
    /// <param name="list">The list, with a panel of this kind.</param>
    /// <param name="lines">The lines.</param>
    /// <param name="sameHeight">Whether two lines are as tall as each other, at the same width.</param>
    public static void Show<T>(ItemsControl list, IReadOnlyList<T> lines, Func<T, T, bool> sameHeight) where T : class
    {
        if (list.ItemsSource is ObservableCollection<T> now && now.Count == lines.Count && now.Zip(lines).All(pair => sameHeight(pair.First, pair.Second)))
            for (int at = 0; at < lines.Count; at++) now[at] = lines[at];
        else list.ItemsSource = new ObservableCollection<T>(lines);
    }

    protected override Size MeasureOverride(Size available)
    {
        // the generator is ready only once the children have been asked for
        _ = InternalChildren;
        IItemContainerGenerator generator = ItemContainerGenerator;
        IList items = ItemsControl.GetItemsOwner(this)?.Items ?? (IList)Array.Empty<object>();
        double width = double.IsInfinity(available.Width) ? 0 : available.Width;
        // a table's rows are as wide as their columns, whatever the width in sight; any other line is as wide as the list
        var room = new Size(CanHorizontallyScroll ? double.PositiveInfinity : width, double.PositiveInfinity);
        double widest = 0;
        if (width != measuredWidth)
        {
            kindHeights.Clear();
            madeHeights.Clear();
            measuredWidth = width;
        }

        // a line of each kind whose height is not known yet is made and measured
        foreach (int index in FirstOfEachUnknownKind(items))
        {
            UIElement line = Make(index, generator, items, null);
            line.Measure(room);
            kindHeights[KindOf(items[index])] = line.DesiredSize.Height;
        }
        LayOut(items);

        double viewportHeight = double.IsInfinity(available.Height) ? tops[^1] : available.Height;
        offset = Math.Clamp(offset, 0, Math.Max(0, tops[^1] - viewportHeight));
        // the lines in sight, and half a screen above and below, so a short scroll shows lines already made
        bool dragging = LayoutDrag.IsUnderWay;
        double spare = dragging ? 0 : viewportHeight / 2;
        int first = LineAt(offset - spare, items.Count);
        int last = LineAt(offset + viewportHeight + spare, items.Count);
        laidOutInDrag = dragging ? (first, last) : null;
        (int First, int Last)? reach = dragging ? null : (first, last);
        int firstInSight = LineAt(offset, items.Count), lastInSight = LineAt(offset + viewportHeight, items.Count);
        // the lines in sight now; of those near them, one, when this layout is for that (MakeAheadSoon)
        int ahead = makesOneAhead ? NextAhead(first, last, firstInSight, lastInSight, generator, items.Count) : -1;
        makesOneAhead = false;
        bool heightsChanged = false, isOneMissing = false;
        for (int index = first; index <= last && index < items.Count; index++)
        {
            if (index != ahead && (index < firstInSight || index > lastInSight) && !IsMade(index, generator))
            {
                isOneMissing = true;
                continue;
            }
            UIElement line = Make(index, generator, items, reach);
            line.Measure(room);
            widest = Math.Max(widest, line.DesiredSize.Width);
            double height = line.DesiredSize.Height;
            if (madeHeights.TryGetValue(index, out double before) && before == height) continue;
            madeHeights[index] = height;
            if (height != kindHeights.GetValueOrDefault(KindOf(items[index]))) heightsChanged = true;
        }
        // a line of a kind whose lines differ in height moves the lines under it
        if (heightsChanged) LayOut(items);
        if (isOneMissing) MakeAheadSoon();
        else if (reach is not null) LetGoOfSpareLines(first, last, generator);

        viewport = new Size(width, viewportHeight);
        extent = new Size(CanHorizontallyScroll ? widest : width, tops[^1]);
        offset = Math.Clamp(offset, 0, Math.Max(0, extent.Height - viewport.Height));
        offsetAcross = Math.Clamp(offsetAcross, 0, Math.Max(0, extent.Width - viewport.Width));
        ScrollOwner?.InvalidateScrollInfo();
        return new Size(width, Math.Min(viewportHeight, extent.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        IItemContainerGenerator generator = ItemContainerGenerator;
        for (int at = 0; at < lines.Count; at++)
        {
            int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(at, 0));
            if (index < 0 || index + 1 >= tops.Length) continue;
            if (laidOutInDrag is var (first, last) && (index < first || index > last))
            {
                lines[at].Arrange(new Rect(new Point(0, OutOfSight), lines[at].RenderSize));
                continue;
            }
            lines[at].Arrange(new Rect(-offsetAcross, tops[index] - offset, Math.Max(finalSize.Width, extent.Width), tops[index + 1] - tops[index]));
        }
        if (lines.Count > 0) pictures.FitTo(lines[0]);
        KeepPictures();
        return finalSize;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Move:
                int from = (args.Action == NotifyCollectionChangedAction.Move ? args.OldPosition : args.Position).Index;
                for (int gone = 0; gone < args.ItemUICount; gone++) TakeOut(from);
                break;
            case NotifyCollectionChangedAction.Reset:
                // a new list: none of the lines made belong to it
                lines.Clear();
                if (InternalChildren.Count > 0) RemoveInternalChildRange(0, InternalChildren.Count);
                break;
        }
        // the lines are new, or have moved: their heights are measured again, and their kinds' (a zoom changes them)
        kindHeights.Clear();
        madeHeights.Clear();
        base.OnItemsChanged(sender, args);
    }

    /// <summary>A line's kind: its type, and what sets it apart from others of its type (<see cref="ILineKind"/>).</summary>
    private static (Type, object?) KindOf(object item) => (item.GetType(), (item as ILineKind)?.Kind);

    /// <summary>The place of the first line of each kind whose height is not known yet.</summary>
    private List<int> FirstOfEachUnknownKind(IList items)
    {
        var found = new List<int>();
        var seen = new HashSet<(Type, object?)>();
        for (int index = 0; index < items.Count; index++)
        {
            (Type, object?) kind = KindOf(items[index]!);
            if (!kindHeights.ContainsKey(kind) && seen.Add(kind)) found.Add(index);
        }
        return found;
    }

    /// <summary>Where every line starts: from its own height once measured, else its kind's.</summary>
    private void LayOut(IList items)
    {
        if (tops.Length != items.Count + 1) tops = new double[items.Count + 1];
        double y = 0;
        for (int index = 0; index < items.Count; index++)
        {
            tops[index] = y;
            y += madeHeights.TryGetValue(index, out double made) ? made : kindHeights.GetValueOrDefault(KindOf(items[index]!));
        }
        tops[items.Count] = y;
    }

    /// <summary>The line at a height in the list: the first or the last when above or below it.</summary>
    private int LineAt(double y, int count)
    {
        if (count == 0) return 0;
        // the last line starting at or above y
        int found = Array.BinarySearch(tops, 0, count, y);
        if (found < 0) found = ~found - 1;
        return Math.Clamp(found, 0, count - 1);
    }

    private static bool IsMade(int index, IItemContainerGenerator generator) => generator.GeneratorPositionFromIndex(index) is { Offset: 0, Index: >= 0 };

    /// <summary>The line to make ahead: the nearest to those in sight that is not made, below them first; -1 when all are.</summary>
    private static int NextAhead(int first, int last, int firstInSight, int lastInSight, IItemContainerGenerator generator, int count)
    {
        for (int away = 1; lastInSight + away <= last || firstInSight - away >= first; away++)
        {
            if (lastInSight + away <= last && lastInSight + away < count && !IsMade(lastInSight + away, generator)) return lastInSight + away;
            if (firstInSight - away >= first && !IsMade(firstInSight - away, generator)) return firstInSight - away;
        }
        return -1;
    }

    /// <summary>Makes the next line ahead once the screen has been drawn and no key or click waits.</summary>
    private void MakeAheadSoon()
    {
        if (aheadIsAsked) return;
        aheadIsAsked = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            aheadIsAsked = false;
            makesOneAhead = true;
            InvalidateMeasure();
        });
    }

    /// <summary>
    /// The line's container, made now unless it is already: a line out of <paramref name="reach"/> is used for it when
    /// there is one, else a new one is made.
    /// </summary>
    private UIElement Make(int index, IItemContainerGenerator generator, IList items, (int First, int Last)? reach)
    {
        GeneratorPosition position = generator.GeneratorPositionFromIndex(index);
        if (position.Offset == 0 && position.Index >= 0) return lines[position.Index];
        UIElement? used = null;
        if (reach is var (first, last) && OneOutOfReach(items[index]!, first, last, generator, items) is int at and >= 0)
        {
            used = lines[at];
            ((IRecyclingItemContainerGenerator)generator).Recycle(new GeneratorPosition(at, 0), 1);
            lines.RemoveAt(at);
            position = generator.GeneratorPositionFromIndex(index);
        }
        using (generator.StartAt(position, GeneratorDirection.Forward, allowStartAtRealizedItem: true))
        {
            var line = (UIElement)generator.GenerateNext(out _);
            lines.Insert(position.Index + 1, line);
            // the generator gives the lines let go of in turn: the one just let go of, unless others wait there
            if (used is not null && !ReferenceEquals(used, line)) RemoveInternalChildRange(InternalChildren.IndexOf(used), 1);
            if (VisualTreeHelper.GetParent(line) is null) AddInternalChild(line);
            generator.PrepareItemContainer(line);
            return line;
        }
    }

    /// <summary>Among the lines made, one out of reach to show another line in: one of the same type, as it is made of the same parts; -1 for none.</summary>
    private int OneOutOfReach(object item, int first, int last, IItemContainerGenerator generator, IList items)
    {
        for (int at = 0; at < lines.Count; at++)
        {
            // from both ends: the lines in reach are in the middle
            foreach (int place in (ReadOnlySpan<int>)[at, lines.Count - 1 - at])
            {
                int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(place, 0));
                // a line whose box is being typed in stays that line
                if ((index < first || index > last) && index >= 0 && index < items.Count && items[index]!.GetType() == item.GetType() && !lines[place].IsKeyboardFocusWithin) return place;
            }
        }
        return -1;
    }

    /// <summary>With every line in reach made, those out of it are let go of, but a few for the lines that come next.</summary>
    private void LetGoOfSpareLines(int first, int last, IItemContainerGenerator generator)
    {
        int spare = 0;
        for (int at = lines.Count - 1; at >= 0; at--)
        {
            var position = new GeneratorPosition(at, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            if (index >= first && index <= last || ++spare <= LinesToSpare || lines[at].IsKeyboardFocusWithin) continue;
            generator.Remove(position, 1);
            TakeOut(at);
        }
    }

    /// <summary>Takes a line made out of the panel, by its place among them.</summary>
    private void TakeOut(int at)
    {
        UIElement gone = lines[at];
        lines.RemoveAt(at);
        RemoveInternalChildRange(InternalChildren.IndexOf(gone), 1);
    }

    /// <summary>Scrolls just enough for a line to be in sight, as for the unit chosen with the arrow keys.</summary>
    protected override void BringIndexIntoView(int index)
    {
        if (index < 0 || index + 1 >= tops.Length) return;
        if (tops[index] < offset) SetVerticalOffset(tops[index]);
        else if (tops[index + 1] > offset + viewport.Height) SetVerticalOffset(tops[index + 1] - viewport.Height);
    }

    // ---- scrolling ----

    public bool CanVerticallyScroll { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => extent.Width;
    public double ExtentHeight => extent.Height;
    public double ViewportWidth => viewport.Width;
    public double ViewportHeight => viewport.Height;
    public double HorizontalOffset => offsetAcross;
    public double VerticalOffset => offset;
    public ScrollViewer? ScrollOwner { get; set; }

    public void SetVerticalOffset(double value)
    {
        value = Math.Clamp(value, 0, Math.Max(0, extent.Height - viewport.Height));
        if (value == offset) return;
        offset = value;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    public void LineUp() => SetVerticalOffset(offset - LineStep);
    public void LineDown() => SetVerticalOffset(offset + LineStep);
    public void PageUp() => SetVerticalOffset(offset - viewport.Height);
    public void PageDown() => SetVerticalOffset(offset + viewport.Height);
    public void MouseWheelUp() => SetVerticalOffset(offset - WheelStep);
    public void MouseWheelDown() => SetVerticalOffset(offset + WheelStep);

    public void SetHorizontalOffset(double value)
    {
        value = Math.Clamp(value, 0, Math.Max(0, extent.Width - viewport.Width));
        if (!CanHorizontallyScroll || value == offsetAcross) return;
        offsetAcross = value;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateArrange();
    }

    public void LineLeft() => SetHorizontalOffset(offsetAcross - LineStep);
    public void LineRight() => SetHorizontalOffset(offsetAcross + LineStep);
    public void PageLeft() => SetHorizontalOffset(offsetAcross - viewport.Width);
    public void PageRight() => SetHorizontalOffset(offsetAcross + viewport.Width);
    public void MouseWheelLeft() => SetHorizontalOffset(offsetAcross - WheelStep);
    public void MouseWheelRight() => SetHorizontalOffset(offsetAcross + WheelStep);

    /// <summary>Scrolls just enough for part of a line to be in sight, as when a tile or a box in it takes the focus.</summary>
    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        for (int at = 0; at < lines.Count; at++)
        {
            UIElement line = lines[at];
            if (line != visual && !line.IsAncestorOf(visual)) continue;
            int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(at, 0));
            if (index < 0 || index + 1 >= tops.Length) break;
            Rect inLine = visual.TransformToAncestor(line).TransformBounds(rectangle);
            // the list's zoom is on the line itself
            if (line is FrameworkElement { LayoutTransform: Transform zoom }) inLine = zoom.TransformBounds(inLine);
            double top = tops[index] + inLine.Top, bottom = tops[index] + inLine.Bottom;
            if (top < offset) SetVerticalOffset(top);
            else if (bottom > offset + viewport.Height) SetVerticalOffset(Math.Min(top, bottom - viewport.Height));
            // a part that is across the whole view already stays where it is
            if (inLine.Left > offsetAcross && inLine.Right > offsetAcross + viewport.Width) SetHorizontalOffset(Math.Min(inLine.Left, inLine.Right - viewport.Width));
            else if (inLine.Left < offsetAcross && inLine.Right < offsetAcross + viewport.Width) SetHorizontalOffset(inLine.Left);
            break;
        }
        return rectangle;
    }
}
