using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The pop-up for units' specialties, opened from the Unit pane's Specialties… button and a unit card's menu: every
/// specialty the game and the mods that are on describe, each with its picture, name, file name and where it is from,
/// in folding groups (traits, roles, grades), with a search box, a source filter, an order and Ticked Only. A click
/// on a row ticks or unticks it. For several units (the units shown), a specialty only some of them have shows a
/// part tick and how many have it: a click gives it to all, a second takes it from all, and the specialties not
/// clicked stay as each unit has them. Done or Enter keeps the changes; Cancel, Esc or a click outside leaves them.
/// </summary>
public sealed class SpecialtiesPopup
{
    /// <summary>The pop-up's width, and the most its list grows to before it scrolls, as the Transports pop-up's.</summary>
    private const double Width = 360, ListHeight = 330;

    /// <summary>Whether the units have a specialty: all of them, none, or some (as they had it when the pop-up opened).</summary>
    private enum Held { All, None, Some }

    private readonly FloatingPanel floating;
    private readonly IReadOnlyList<Unit> units;
    private readonly Func<string, string> sourceOf;
    private readonly Action<IReadOnlyList<string>, IReadOnlyList<string>> keep;

    /// <summary>Every specialty offered: those described, then any the units have that are not.</summary>
    private readonly List<UnitSpecialty> offered;

    /// <summary>How many of the units have each specialty, as they had it when the pop-up opened.</summary>
    private readonly Dictionary<string, int> haveIt = new(StringComparer.Ordinal);

    /// <summary>Each specialty's state now; changed by clicks, kept only by Done or Enter.</summary>
    private readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);

    private readonly TextBox search = new() { Margin = new Thickness(0, 0, 0, 5) };
    private readonly ComboBox sourceChoice = new();
    private readonly ComboBox orderChoice = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly ToggleButton tickedOnly = new();
    private readonly TextBlock summary = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel list = new();

    /// <summary>The groups folded, the order and Ticked Only as the pop-up was last left, while the app runs.</summary>
    private static readonly HashSet<SpecialtyGroup> folded = [];
    private static bool byName;
    private static bool onlyTicked;

    /// <summary>Opens the pop-up beside an element.</summary>
    /// <param name="at">The element clicked: the pop-up opens at its right.</param>
    /// <param name="units">The units whose specialties are ticked: one, or the units shown.</param>
    /// <param name="subtitle">The second line: the unit's name, or how many units, and the mod being edited.</param>
    /// <param name="described">The specialties the game and the mods that are on describe, in the game's order.</param>
    /// <param name="sourceOf">Where a specialty is from: "Game", or the mod's name.</param>
    /// <param name="keep">Done: the specialties given to all the units, then those taken from all.</param>
    public static void Open(FrameworkElement at, IReadOnlyList<Unit> units, string subtitle, IReadOnlyList<UnitSpecialty> described,
        Func<string, string> sourceOf, Action<IReadOnlyList<string>, IReadOnlyList<string>> keep) =>
        _ = new SpecialtiesPopup(at, units, subtitle, described, sourceOf, keep);

    private SpecialtiesPopup(FrameworkElement at, IReadOnlyList<Unit> units, string subtitle, IReadOnlyList<UnitSpecialty> described,
        Func<string, string> sourceOf, Action<IReadOnlyList<string>, IReadOnlyList<string>> keep)
    {
        this.units = units;
        this.sourceOf = sourceOf;
        this.keep = keep;
        floating = MainView.Of(at).Floating;
        foreach (Unit unit in units)
            foreach (string name in unit.Specialties.Distinct())
                haveIt[name] = haveIt.GetValueOrDefault(name) + 1;
        // a specialty a unit has that no file describes is still offered, so it can be taken away
        HashSet<string> describedNames = [.. described.Select(specialty => specialty.Name)];
        offered = [.. described, .. haveIt.Keys.Where(name => !describedNames.Contains(name)).Select(name => new UnitSpecialty(name, UnitSpecialtyReader.Readable(name), "", null))];
        foreach (UnitSpecialty specialty in offered) held[specialty.Name] = Before(specialty.Name);

        var parts = new StackPanel();
        parts.Children.Add(Title(subtitle));
        search.Tag = Texts.Get("Units.Specialties.Search.Hint");
        search.ToolTip = Texts.Get("Units.Specialties.Search.Tip");
        search.TextChanged += (_, _) => ShowList();
        parts.Children.Add(search);
        parts.Children.Add(Filters());
        parts.Children.Add(Tools());
        var scroller = new ScrollViewer { Content = list, Height = ListHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ListZoom.Attach(scroller, "specialtiesZoom", scale => list.LayoutTransform = ListZoom.Scale(scale));
        var well = new Bevel { Child = scroller };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        parts.Children.Add(well);
        parts.Children.Add(Foot());

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        ShowList();
        floating.Show(box, at);
        // the keyboard goes to the search box, so typing finds a specialty at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => search.Focus());
    }

    /// <summary>Whether the units had a specialty when the pop-up opened.</summary>
    private Held Before(string name) => haveIt.GetValueOrDefault(name) switch
    {
        0 => Held.None,
        int count when count >= units.Count => Held.All,
        _ => Held.Some,
    };

    /// <summary>"Specialties" in bold, and the unit (or units) and the mod dim under it.</summary>
    private static StackPanel Title(string subtitle)
    {
        var title = new TextBlock { Text = Texts.Get("Units.Pane.Specialties"), FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = subtitle, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { title, sub } };
    }

    /// <summary>The source filter (all, the game, then each mod with specialties of its own) and the order, side by side.</summary>
    private Grid Filters()
    {
        sourceChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.AllSources"), Tag = "" });
        foreach (string source in offered.Select(specialty => sourceOf(specialty.Name)).Distinct())
            sourceChoice.Items.Add(new ComboBoxItem { Content = source, Tag = source });
        sourceChoice.SelectedIndex = 0;
        sourceChoice.ToolTip = Texts.Get("Units.Specialties.Sources.Tip");
        orderChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.Order.Game") });
        orderChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.Order.Name") });
        orderChoice.SelectedIndex = byName ? 1 : 0;
        orderChoice.ToolTip = Texts.Get("Units.Specialties.Order.Tip");
        sourceChoice.SelectionChanged += (_, _) => ShowList();
        orderChoice.SelectionChanged += (_, _) =>
        {
            byName = orderChoice.SelectedIndex == 1;
            ShowList();
        };
        var filters = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(orderChoice, 1);
        filters.Children.Add(sourceChoice);
        filters.Children.Add(orderChoice);
        return filters;
    }

    /// <summary>How many are ticked, then Ticked Only, which hides the rest.</summary>
    private DockPanel Tools()
    {
        summary.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        tickedOnly.Style = (Style)Application.Current.FindResource("PressedToggle");
        tickedOnly.Content = Texts.Get("Units.Specialties.TickedOnly");
        tickedOnly.ToolTip = Texts.Get("Units.Specialties.TickedOnly.Tip");
        tickedOnly.IsChecked = onlyTicked;
        tickedOnly.Click += (_, _) =>
        {
            onlyTicked = tickedOnly.IsChecked == true;
            ShowList();
        };
        DockPanel.SetDock(tickedOnly, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 5), Children = { tickedOnly, summary } };
    }

    /// <summary>For several units, what a part tick means; then Done and Cancel.</summary>
    private DockPanel Foot()
    {
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done"), Margin = new Thickness(8, 0, 0, 0) };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, its changes left
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => floating.Close();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(done, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false, Children = { cancel, done } };
        if (units.Count > 1)
        {
            var some = new CheckBox { IsThreeState = true, IsChecked = null, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
            some.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
            var words = new TextBlock { Text = Texts.Get("Units.Specialties.SomeHave"), VerticalAlignment = VerticalAlignment.Center };
            words.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            foot.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, ToolTip = Texts.Get("Units.Specialties.SomeHave.Tip"), Background = Brushes.Transparent, Children = { words, some } });
        }
        return foot;
    }

    /// <summary>The specialties the search, the source filter and Ticked Only let through, in the order chosen.</summary>
    private List<UnitSpecialty> Shown()
    {
        string wanted = search.Text.Trim();
        string source = (sourceChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        IEnumerable<UnitSpecialty> shown = offered.Where(specialty =>
            (wanted == "" || specialty.Title.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) || specialty.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            && (source == "" || sourceOf(specialty.Name) == source)
            && (!onlyTicked || held[specialty.Name] != Held.None));
        if (byName) shown = shown.OrderBy(specialty => specialty.Title, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
        return [.. shown];
    }

    /// <summary>The list again: each group's heading, then its specialties unless it is folded away.</summary>
    private void ShowList()
    {
        list.Children.Clear();
        List<UnitSpecialty> shown = Shown();
        foreach (IGrouping<SpecialtyGroup, UnitSpecialty> group in shown.GroupBy(specialty => specialty.Group).OrderBy(group => group.Key))
        {
            list.Children.Add(GroupHeading(group.Key));
            if (folded.Contains(group.Key)) continue;
            foreach (UnitSpecialty specialty in group) list.Children.Add(Row(specialty));
        }
        if (shown.Count == 0)
        {
            var note = new TextBlock { Text = Texts.Get("Units.Specialties.NoneFound"), Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
            note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            list.Children.Add(note);
        }
        summary.Text = Ticked(offered);
    }

    /// <summary>"4 of 80 ticked": those all the units have, of some specialties.</summary>
    private string Ticked(IEnumerable<UnitSpecialty> specialties)
    {
        List<UnitSpecialty> all = [.. specialties];
        return Texts.Get("Divisions.Transports.Popup.Ticked", ("ticked", Texts.Number(all.Count(specialty => held[specialty.Name] == Held.All))), ("total", Texts.Number(all.Count)));
    }

    /// <summary>A group's heading: the fold button, its name in bold and how many of it are ticked. A click folds it.</summary>
    private Bevel GroupHeading(SpecialtyGroup group)
    {
        bool isFolded = folded.Contains(group);
        void Fold()
        {
            if (!folded.Remove(group)) folded.Add(group);
            ShowList();
        }
        var fold = new Button
        {
            Content = isFolded ? "▸" : "▾", Style = (Style)Application.Current.FindResource("IconButton"),
            ToolTip = Texts.Get(isFolded ? "Divisions.Heading.Unfold.Tip" : "Divisions.Heading.Fold.Tip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(fold, (string)fold.ToolTip);
        fold.Click += (_, _) => Fold();
        string heading = Texts.Get(group switch
        {
            SpecialtyGroup.Trait => "Units.Specialties.Group.Trait",
            SpecialtyGroup.Role => "Units.Specialties.Group.Role",
            _ => "Units.Specialties.Group.Grade",
        });
        var name = new TextBlock { Text = heading, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var count = new TextBlock { Text = Ticked(offered.Where(specialty => specialty.Group == group)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var words = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { name, count }, ToolTip = fold.ToolTip };
        words.MouseLeftButtonUp += (_, _) => Fold();
        var bar = new Bevel { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { fold, words } }, Padding = new Thickness(2, 2, 6, 2), Edges = new Thickness(0, 1, 0, 1) };
        bar.SetResourceReference(Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return bar;
    }

    /// <summary>
    /// A specialty's row: its tick, picture, name and file name (dim), and where it is from; for several units, how
    /// many have it while only some do. Its tooltip is its name and the game's hint. A click ticks or unticks it.
    /// </summary>
    private Bevel Row(UnitSpecialty specialty)
    {
        Held state = held[specialty.Name];
        var tick = new CheckBox { IsThreeState = true, IsChecked = state switch { Held.All => true, Held.None => false, _ => null }, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        name.Inlines.Add(new Run(specialty.Title));
        var code = new Run(" " + specialty.Name) { FontSize = 11 };
        code.SetResourceReference(TextElement.FontFamilyProperty, "mono");
        code.SetResourceReference(TextElement.ForegroundProperty, "muted");
        name.Inlines.Add(code);
        if (state == Held.None) name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        string where = state == Held.Some
            ? Texts.Get("Units.Specialties.HaveIt", ("count", Texts.Number(haveIt.GetValueOrDefault(specialty.Name))), ("total", Texts.Number(units.Count)))
            : sourceOf(specialty.Name);
        var source = new TextBlock { Text = where, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), MaxWidth = 110, TextTrimming = TextTrimming.CharacterEllipsis };
        source.SetResourceReference(TextBlock.ForegroundProperty, "muted");

        var cells = new Grid();
        foreach (GridLength width in new[] { new GridLength(18), new GridLength(24), new GridLength(1, GridUnitType.Star), GridLength.Auto })
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Place(cells, tick, 0, 0);
        if (specialty.PictureSource is string picture) Place(cells, new SpecialtyIcon(picture, 24), 1, 2);
        Place(cells, name, 2, 6);
        Place(cells, source, 3, 0);

        var row = new Bevel { Child = cells, Padding = new Thickness(4, 2, 4, 2), MinHeight = 30, Edges = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.ToolTip = Tip(specialty);
        ToolTipService.SetInitialShowDelay(row, 300);
        // ticked rows on the hover colour, as the Transports pop-up's; the selection colour under the mouse
        void ShowState()
        {
            if (state == Held.All) row.SetResourceReference(Bevel.BackgroundProperty, "hover");
            else if (row.IsMouseOver) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else row.Background = Brushes.Transparent;
        }
        row.MouseEnter += (_, _) => ShowState();
        row.MouseLeave += (_, _) => ShowState();
        row.MouseLeftButtonUp += (_, _) => Flip(specialty.Name);
        // Tab and the arrows reach the specialties, Space ticks one as a click does; Enter keeps the pop-up's changes (see KeyPressed)
        KeyPick.Make(row, () => Flip(specialty.Name), "specialty:" + specialty.Name);
        System.Windows.Automation.AutomationProperties.SetName(row, specialty.Title);
        ShowState();
        return row;
    }

    /// <summary>A row's tooltip: the specialty's name in bold, and the game's hint under it.</summary>
    private static ToolTip Tip(UnitSpecialty specialty)
    {
        var text = new TextBlock { MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
        text.Inlines.Add(new Run(specialty.Title) { FontWeight = FontWeights.Bold });
        if (specialty.Description != "") text.Inlines.Add(new Run("\n" + specialty.Description));
        return new ToolTip { Content = text };
    }

    /// <summary>Puts a cell in its column, with a gap before it.</summary>
    private static void Place(Grid cells, FrameworkElement cell, int column, double gapBefore)
    {
        cell.Margin = new Thickness(gapBefore, cell.Margin.Top, cell.Margin.Right, cell.Margin.Bottom);
        Grid.SetColumn(cell, column);
        cells.Children.Add(cell);
    }

    /// <summary>A click on a specialty: ticked for all of the units, or untick it from all once all have it.</summary>
    private void Flip(string name)
    {
        held[name] = held[name] == Held.All ? Held.None : Held.All;
        ShowList();
    }

    /// <summary>Esc leaves the changes; Enter keeps them.</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            floating.Close();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>
    /// Done: the specialties clicked kept in the mod, when they changed: those ticked are given to every unit that lacks
    /// them, those unticked taken from every unit that has them. The others stay as each unit has them.
    /// </summary>
    private void Keep()
    {
        floating.Close();
        List<string> given = [.. offered.Select(specialty => specialty.Name).Where(name => held[name] == Held.All && Before(name) != Held.All)];
        List<string> taken = [.. offered.Select(specialty => specialty.Name).Where(name => held[name] == Held.None && Before(name) != Held.None)];
        if (given.Count > 0 || taken.Count > 0) keep(given, taken);
    }
}
