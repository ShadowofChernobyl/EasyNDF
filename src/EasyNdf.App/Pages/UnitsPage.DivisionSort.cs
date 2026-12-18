using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.Data.Divisions;

namespace EasyNdf.App.Pages;

/// <summary>
/// The division list's sort mode (⮃ in its heading) and zoom. While sorting, the list shows each side's divisions
/// without their nations, and a division is moved within its group (its side, or the open mod's own) by dragging it, by Ctrl+Up and Ctrl+Down on the division chosen, or by Move on its
/// menu; the group's "Place in list" values are traded among its divisions, so the others keep theirs. Ctrl and the
/// wheel over the list zoom it.
/// </summary>
public partial class UnitsPage
{
    /// <summary>Whether the ⮃ toggle is on.</summary>
    private bool sortingDivisions;

    private void SortDivisionsClicked(object sender, RoutedEventArgs e)
    {
        sortingDivisions = SortDivisionsButton.IsChecked == true;
        DivisionList.Cursor = sortingDivisions ? Cursors.SizeNS : null;
        // sorting lists each side's divisions without their nations, and back
        FillDivisionList();
    }

    /// <summary>Why the divisions cannot be sorted now; null when they can. The toggle is dim with it.</summary>
    private string? WhyNoSorting() =>
        loaded is null || divisions.Count == 0 ? Texts.Get("Divisions.NoDivisionsYet.Off")
            : WhyChangesCannotBeMade() ?? WhyDetailCannotChange(DivisionDetail.ListOrder);

    /// <summary>Shows the toggle on or dim, with the reason; turns sorting off when it cannot be done.</summary>
    private void ShowSortToggle()
    {
        string? why = WhyNoSorting();
        SortDivisionsButton.IsEnabled = why is null;
        OffReason.SetText(SortDivisionsButton, why);
        if (why is not null && sortingDivisions)
        {
            sortingDivisions = false;
            SortDivisionsButton.IsChecked = false;
            DivisionList.Cursor = null;
        }
    }

    /// <summary>Whether a division can be moved: one of the open mod's or the game's, not one another mod or a rule set makes.</summary>
    private bool CanSort(Division division) =>
        WhyNotThisModsDivision(division.Descriptor) is null && !DivisionsMadeByRuleSets().Contains(division.Descriptor);

    /// <summary>
    /// The rows a row can trade places with, itself among them, as the list shows them: those under the same heading
    /// (its side, or the open mod's name) that can be moved.
    /// </summary>
    private List<DivisionListRow> SortGroupOf(DivisionListRow row)
    {
        int at = DivisionList.Children.IndexOf(row);
        int first = at, last = at;
        while (first > 0 && DivisionList.Children[first - 1] is DivisionListRow) first--;
        while (last < DivisionList.Children.Count - 1 && DivisionList.Children[last + 1] is DivisionListRow) last++;
        var group = new List<DivisionListRow>();
        for (int i = first; i <= last; i++)
            if (DivisionList.Children[i] is DivisionListRow each && CanSort(each.Division)) group.Add(each);
        return group;
    }

    /// <summary>
    /// Saves a group's new order as one change: the "Place in list" values its divisions had, lowest first, go to them
    /// in their new order. Values missing or shared are numbered on from the group's lowest instead.
    /// </summary>
    /// <param name="before">The group's divisions in the order they were listed.</param>
    /// <param name="after">The same divisions in their new order.</param>
    private void SaveSortOrder(IReadOnlyList<Division> before, IReadOnlyList<Division> after)
    {
        if (before.SequenceEqual(after)) return;
        // only the divisions between the first and last that moved trade values: a side holds many divisions, and
        // those a move does not pass keep theirs
        int first = 0, last = before.Count - 1;
        while (ReferenceEquals(before[first], after[first])) first++;
        while (ReferenceEquals(before[last], after[last])) last--;
        before = [.. before.Skip(first).Take(last - first + 1)];
        after = [.. after.Skip(first).Take(last - first + 1)];
        List<double?> places = [.. before.Select(division => division.ListOrder)];
        bool distinct = places.All(place => place is not null) && places.Distinct().Count() == places.Count;
        List<double> given = distinct
            ? [.. places.Select(place => place!.Value).Order()]
            : [.. Enumerable.Range(0, after.Count).Select(i => (places.Where(place => place is not null).Min() ?? 1) + i)];
        var changes = new List<(string Descriptor, double Place)>();
        for (int i = 0; i < after.Count; i++)
            if (after[i].ListOrder != given[i]) changes.Add((after[i].Descriptor, given[i]));
        if (changes.Count == 0) return;
        ChangeDivisions(mod =>
        {
            foreach ((string descriptor, double place) in changes)
                DivisionChanges.ChangeDetails(mod, GameDivisions, descriptor, entry => entry.ListOrder = place, MadeBefore(descriptor));
        });
    }

    /// <summary>Moves a division one place up or down in its group; nothing at the group's end.</summary>
    private void MoveDivision(Division division, bool up)
    {
        DivisionListRow? row = DivisionList.Children.OfType<DivisionListRow>().FirstOrDefault(each => ReferenceEquals(each.Division, division));
        if (row is null || !CanSort(division)) return;
        List<Division> group = [.. SortGroupOf(row).Select(each => each.Division)];
        int at = group.IndexOf(division), to = at + (up ? -1 : 1);
        if (to < 0 || to >= group.Count) return;
        List<Division> after = [.. group];
        (after[at], after[to]) = (after[to], after[at]);
        SaveSortOrder(group, after);
        Dispatcher.BeginInvoke(ScrollToChosenRowIfHidden, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Whether a division is the first (up) or last (down) of its group, which Move cannot take further.</summary>
    private bool AtSortEnd(Division division, bool up)
    {
        DivisionListRow? row = DivisionList.Children.OfType<DivisionListRow>().FirstOrDefault(each => ReferenceEquals(each.Division, division));
        if (row is null) return true;
        List<DivisionListRow> group = SortGroupOf(row);
        return up ? ReferenceEquals(group.FirstOrDefault(), row) : ReferenceEquals(group.LastOrDefault(), row);
    }

    /// <summary>"Move", on a division's menu while sorting: Up and Down, each dim at the group's end.</summary>
    private MenuChoice? MoveDivisionMenu(Division division)
    {
        if (!sortingDivisions || !CanSort(division)) return null;
        return MenuChoice.Submenu(Texts.Get("Divisions.Menu.Move"),
        [
            new MenuChoice(Texts.Get("Divisions.Menu.Move.Up"), () => MoveDivision(division, up: true), IsEnabled: !AtSortEnd(division, up: true), Key: "Ctrl+Up"),
            new MenuChoice(Texts.Get("Divisions.Menu.Move.Down"), () => MoveDivision(division, up: false), IsEnabled: !AtSortEnd(division, up: false), Key: "Ctrl+Down"),
        ]);
    }

    /// <summary>Ctrl+Up and Ctrl+Down while sorting: the division chosen moves a place up or down.</summary>
    private void SortKeys(object sender, KeyEventArgs e)
    {
        // the page sees the key wherever focus is (the list itself never has it), so Escape is caught here
        if (sortDragged is not null && e.Key == Key.Escape)
        {
            CancelSortDrag(e);
            return;
        }
        if (!sortingDivisions || chosenDivision is null || Keyboard.Modifiers != ModifierKeys.Control || e.Key is not (Key.Up or Key.Down)) return;
        if (Keyboard.FocusedElement is TextBox) return;
        e.Handled = true;
        MoveDivision(chosenDivision, up: e.Key == Key.Up);
    }

    /// <summary>The chosen division's row brought into view when a move took it out of sight.</summary>
    private void ScrollToChosenRowIfHidden()
    {
        DivisionListRow? row = DivisionList.Children.OfType<DivisionListRow>().FirstOrDefault(each => ReferenceEquals(each.Division, chosenDivision));
        row?.BringIntoView();
    }

    // ---- dragging ----

    private DivisionListRow? sortPressed;
    private Point sortPressedAt;
    private DivisionListRow? sortDragged;
    private List<DivisionListRow>? sortGroupBefore;
    private List<DivisionListRow>? sortGroup;
    private List<int>? sortSlots;
    // after Escape put a dragged row back, the release that ends the press chooses nothing
    private bool sortReleaseSwallowed;

    /// <summary>A row pressed while sorting: dragged once the mouse moves a few pixels; a plain click still chooses it.</summary>
    private void DivisionListPressed(object sender, MouseButtonEventArgs e)
    {
        sortReleaseSwallowed = false;
        if (!sortingDivisions || FindRow(e.OriginalSource as DependencyObject) is not DivisionListRow row || !CanSort(row.Division)) return;
        sortPressed = row;
        sortPressedAt = e.GetPosition(DivisionList);
    }

    private static DivisionListRow? FindRow(DependencyObject? element)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is DivisionListRow row) return row;
        return null;
    }

    /// <summary>
    /// The mouse moves: past a few pixels the pressed row is lifted, then it snaps from place to place in its group as
    /// the mouse goes, the rows around it stepping aside. Only it is highlighted while it moves.
    /// </summary>
    private void DivisionListMoved(object sender, MouseEventArgs e)
    {
        if (sortPressed is null || e.LeftButton != MouseButtonState.Pressed)
        {
            if (sortDragged is null) sortPressed = null;
            return;
        }
        Point at = e.GetPosition(DivisionList);
        if (sortDragged is null)
        {
            if (Math.Abs(at.Y - sortPressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            StartSortDrag(sortPressed);
        }
        List<DivisionListRow> group = sortGroup!;
        List<DivisionListRow> others = [.. group.Where(row => !ReferenceEquals(row, sortDragged))];
        // the place it lands: after every other row whose middle the mouse is below
        int place = others.Count(row => row.TranslatePoint(new Point(0, row.ActualHeight / 2), DivisionList).Y < at.Y);
        others.Insert(place, sortDragged!);
        if (!others.SequenceEqual(group)) PlaceSortGroup(others);
        // near the list's top or bottom edge, the list scrolls
        double inView = e.GetPosition(DivisionScroller).Y;
        if (inView < 20) DivisionScroller.ScrollToVerticalOffset(DivisionScroller.VerticalOffset - 12);
        else if (inView > DivisionScroller.ViewportHeight - 20) DivisionScroller.ScrollToVerticalOffset(DivisionScroller.VerticalOffset + 12);
    }

    private void StartSortDrag(DivisionListRow row)
    {
        sortDragged = row;
        sortGroup = SortGroupOf(row);
        sortGroupBefore = [.. sortGroup];
        sortSlots = [.. sortGroup.Select(each => DivisionList.Children.IndexOf(each)).Order()];
        DivisionList.CaptureMouse();
        // only the dragged row is highlighted while it moves
        foreach (DivisionListRow each in DivisionList.Children.OfType<DivisionListRow>())
            if (each.IsChosen && !ReferenceEquals(each, row)) each.Background = Brushes.Transparent;
        row.SetResourceReference(DivisionListRow.BackgroundProperty, "sel");
    }

    /// <summary>Puts a group's rows in the list in this order, in the places the group's rows take. Tuned for speed: only the group's rows are moved.</summary>
    private void PlaceSortGroup(List<DivisionListRow> order)
    {
        foreach (int slot in sortSlots!.OrderDescending()) DivisionList.Children.RemoveAt(slot);
        for (int i = 0; i < order.Count; i++) DivisionList.Children.Insert(sortSlots[i], order[i]);
        sortGroup = order;
    }

    /// <summary>Released: the new order is saved (the list is drawn again from it); a click that never moved chooses the row as usual.</summary>
    private void DivisionListReleased(object sender, MouseButtonEventArgs e)
    {
        if (sortDragged is null)
        {
            sortPressed = null;
            if (sortReleaseSwallowed)
            {
                sortReleaseSwallowed = false;
                e.Handled = true;
            }
            return;
        }
        e.Handled = true;
        List<Division> before = [.. sortGroupBefore!.Select(row => row.Division)];
        List<Division> after = [.. sortGroup!.Select(row => row.Division)];
        EndSortDrag();
        if (before.SequenceEqual(after)) return;
        SaveSortOrder(before, after);
    }

    /// <summary>Escape while dragging puts the row back where it was.</summary>
    private void CancelSortDrag(KeyEventArgs e)
    {
        e.Handled = true;
        PlaceSortGroup(sortGroupBefore!);
        EndSortDrag();
        sortReleaseSwallowed = Mouse.LeftButton == MouseButtonState.Pressed;
    }

    private void EndSortDrag()
    {
        sortDragged = null;
        sortPressed = null;
        if (DivisionList.IsMouseCaptured) DivisionList.ReleaseMouseCapture();
        foreach (DivisionListRow each in DivisionList.Children.OfType<DivisionListRow>()) each.ShowChosen(each.IsChosen);
    }

    /// <summary>The mouse let go of the list some other way (another window took it): the drag ends where the row is.</summary>
    private void DivisionListLostCapture(object sender, MouseEventArgs e)
    {
        if (sortDragged is null) return;
        PlaceSortGroup(sortGroupBefore!);
        EndSortDrag();
    }

    // ---- zoom ----

    /// <summary>The setting that keeps the division list's zoom, in percent.</summary>
    private const string DivisionZoomSetting = "divisionListZoom";

    private static int DivisionZoom => Math.Clamp(AppData.Current.Settings[DivisionZoomSetting]?.GetValue<int>() ?? UsualZoom, ZoomSteps[0], ZoomSteps[^1]);

    /// <summary>Draws the division list at its zoom.</summary>
    private void ApplyDivisionZoom()
    {
        var scale = new ScaleTransform(DivisionZoom / 100.0, DivisionZoom / 100.0);
        scale.Freeze();
        DivisionList.LayoutTransform = scale;
    }

    /// <summary>Whether an element is in the division list.</summary>
    private bool IsOverDivisionList(DependencyObject? element)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at == DivisionScroller) return true;
        return false;
    }

    /// <summary>
    /// Ctrl and the wheel over the division list: one zoom step larger or smaller, as Cards and Table; or, given
    /// <paramref name="to"/>, that zoom (Ctrl and the middle button: 100%).
    /// </summary>
    private void StepDivisionZoom(int direction, int? to = null)
    {
        int at = Array.IndexOf(ZoomSteps, DivisionZoom);
        if (at < 0) at = Array.FindIndex(ZoomSteps, step => step >= DivisionZoom);
        int next = to ?? ZoomSteps[Math.Clamp(at + direction, 0, ZoomSteps.Length - 1)];
        if (next == DivisionZoom) return;
        AppData.Current.Settings[DivisionZoomSetting] = next;
        AppData.Current.SaveSettings();
        ApplyDivisionZoom();
    }
}
