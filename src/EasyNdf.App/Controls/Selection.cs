namespace EasyNdf.App.Controls;

/// <summary>
/// Which of the cards or rows a view shows are selected. A click selects one; Ctrl+Click adds one or takes it away;
/// Shift+Click selects every one from the one clicked last to the one clicked; Ctrl+A selects every one shown. The one
/// clicked last is the one the pane beside the view shows.
/// </summary>
/// <param name="comparer">What makes two the same one.</param>
public class Selection<T>(IEqualityComparer<T> comparer) where T : class
{
    /// <summary>Those selected, in the order they were selected.</summary>
    private readonly List<T> chosen = [];

    /// <summary>The same, to tell quickly whether one is among them: the list asks for every card it shows.</summary>
    private readonly HashSet<T> lookup = new(comparer);

    /// <summary>What a Shift+Click selects from: the one clicked last without Shift.</summary>
    private T? rangeStart;

    /// <summary>The one clicked last, which the pane shows; null for none. Setting it selects that one alone, as a plain click does.</summary>
    public T? Selected
    {
        get => chosen.Count == 0 ? null : chosen[^1];
        set
        {
            if (chosen.Count <= 1 && (value is null ? Selected is null : Selected is T now && comparer.Equals(now, value))) return;
            chosen.Clear();
            lookup.Clear();
            if (value is not null) Add(value);
            rangeStart = value;
            Changed?.Invoke();
        }
    }

    /// <summary>All those selected, the one clicked last at the end.</summary>
    public IReadOnlyList<T> All => chosen;

    /// <summary>Whether one is among those selected.</summary>
    public bool IsSelected(T one) => lookup.Contains(one);

    /// <summary>Ctrl+Click: adds one to those selected, or takes it away when it is among them already.</summary>
    public void Toggle(T one)
    {
        if (lookup.Remove(one)) chosen.RemoveAll(each => comparer.Equals(each, one));
        else Add(one);
        rangeStart = one;
        Changed?.Invoke();
    }

    /// <summary>
    /// Shift+Click: selects every one from the one clicked last to this one, in the order they are shown, and only
    /// those. With none clicked before, or that one no longer shown, it selects this one alone.
    /// </summary>
    /// <param name="shown">Those shown, in the order they are on screen.</param>
    /// <param name="one">The one clicked.</param>
    public void SelectRange(IReadOnlyList<T> shown, T one)
    {
        int from = rangeStart is null ? -1 : IndexOf(shown, rangeStart);
        int to = IndexOf(shown, one);
        if (from < 0 || to < 0)
        {
            Selected = one;
            return;
        }
        T start = rangeStart!;
        chosen.Clear();
        lookup.Clear();
        int step = from <= to ? 1 : -1;
        for (int at = from; at != to + step; at += step) Add(shown[at]);
        // the next Shift+Click selects from the same one again, as in a file list
        rangeStart = start;
        Changed?.Invoke();
    }

    /// <summary>Ctrl+A: selects every one shown; the one clicked last stays the one the pane shows.</summary>
    /// <param name="shown">Those shown, in the order they are on screen.</param>
    public void SelectAll(IReadOnlyList<T> shown)
    {
        T? last = Selected;
        chosen.Clear();
        lookup.Clear();
        foreach (T one in shown)
            if (last is null || !comparer.Equals(one, last)) Add(one);
        if (last is not null && IndexOf(shown, last) >= 0) Add(last);
        Changed?.Invoke();
    }

    /// <summary>Selects these and only these, the last of them the one the pane would show.</summary>
    public void SetAll(IEnumerable<T> these)
    {
        chosen.Clear();
        lookup.Clear();
        foreach (T one in these) Add(one);
        rangeStart = Selected;
        Changed?.Invoke();
    }

    /// <summary>
    /// Those selected after all were read again (when the open mod changed): each is replaced by its new copy, and one
    /// no longer there is let go.
    /// </summary>
    /// <param name="now">One's new copy; null when it is no longer there.</param>
    public void Renew(Func<T, T?> now)
    {
        List<T> renewed = [.. chosen.Select(now).OfType<T>()];
        T? start = rangeStart is null ? null : now(rangeStart);
        chosen.Clear();
        lookup.Clear();
        foreach (T one in renewed) Add(one);
        rangeStart = start;
        Changed?.Invoke();
    }

    /// <summary>
    /// With several selected, lets go of those the filters no longer show, so a menu for those selected never acts on
    /// any out of sight. A single one stays selected, for the pane to keep showing it.
    /// </summary>
    /// <param name="shown">Those the filters leave.</param>
    public void KeepOnly(IReadOnlyList<T> shown)
    {
        if (chosen.Count <= 1) return;
        var stillShown = new HashSet<T>(shown, comparer);
        if (chosen.All(stillShown.Contains)) return;
        List<T> kept = [.. chosen.Where(stillShown.Contains)];
        chosen.Clear();
        lookup.Clear();
        foreach (T one in kept) Add(one);
        Changed?.Invoke();
    }

    /// <summary>Raised when those selected change.</summary>
    public event Action? Changed;

    private void Add(T one)
    {
        if (lookup.Add(one)) chosen.Add(one);
    }

    private int IndexOf(IReadOnlyList<T> shown, T one)
    {
        for (int at = 0; at < shown.Count; at++)
            if (comparer.Equals(shown[at], one)) return at;
        return -1;
    }
}
