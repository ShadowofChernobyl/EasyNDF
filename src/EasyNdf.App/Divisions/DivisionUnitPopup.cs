using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The pop-up for one unit in one division, opened from its tile's veterancy strip: its name and the division's, its
/// cards and units per card, and the multiplier of each veterancy level. Its transports have a pop-up of their own
/// (<see cref="DivisionTransportPopup"/>), from the button under the strip. Everything here is the unit's in this division only; the Division pane
/// shows what belongs to the whole division. For several units selected it is for them all: a number that is not the
/// same for all of them is an empty box, each unit keeping its own until one is given. Done or Enter keeps the changes,
/// Esc or a click outside leaves them.
/// </summary>
public sealed class DivisionUnitPopup
{
    /// <summary>The pop-up's width.</summary>
    private const double Width = 300;

    /// <summary>How wide the names of the Cards and Units per card rows are at least, so their boxes line up; all as wide as the widest, in languages with longer ones.</summary>
    private const double LabelWidth = 96;

    /// <summary>The layer of the app's window the pop-up is drawn on, beside the strip (see <see cref="FloatingPanel"/>).</summary>
    private readonly FloatingPanel floating;

    /// <summary>The pop-up's box, which takes the keyboard.</summary>
    private readonly Bevel box;

    /// <summary>The units, each with how the division has it: one, or those selected, the one clicked first.</summary>
    private readonly IReadOnlyList<DivisionEntry> entries;
    private readonly IDivisionEditing editing;

    // the values as they are being changed, kept only by Done or Enter; null where the units differ and each keeps its own
    private int? cards;
    private int? unitsPerCard;
    private readonly double?[] multipliers;

    /// <summary>Steel Division 2's units per card in phases A, B and C; empty for a game with one number per card.</summary>
    private readonly int?[] unitsByPhase;

    private readonly List<LevelRow> levels = [];

    /// <summary>How the division has the unit clicked: where − and + start from in an empty box.</summary>
    private DivisionUnit Clicked => entries[0].Rule;

    /// <summary>Opens the pop-up at the right of a tile's veterancy strip, or of a unit's card or row.</summary>
    /// <param name="strip">What was clicked.</param>
    /// <param name="entries">The units, each with how the division has it now: one, or those selected, the one clicked first.</param>
    /// <param name="divisionName">The division's name, for the pop-up's second line.</param>
    /// <param name="editing">What keeps the changes, in the open mod.</param>
    public static void Open(FrameworkElement strip, IReadOnlyList<DivisionEntry> entries, string divisionName, IDivisionEditing editing)
    {
        if (entries.Count > 0) _ = new DivisionUnitPopup(strip, entries, divisionName, editing);
    }

    private DivisionUnitPopup(FrameworkElement strip, IReadOnlyList<DivisionEntry> entries, string divisionName, IDivisionEditing editing)
    {
        this.entries = entries;
        this.editing = editing;
        cards = OfAll(rule => rule.Cards);
        unitsPerCard = OfAll(rule => rule.UnitsPerCard ?? 0);
        multipliers = [.. Enumerable.Range(0, entries.Max(entry => entry.Rule.VeterancyMultipliers.Count)).Select(level => OfAll(rule => ShareAt(rule, level)))];
        unitsByPhase = Clicked.UnitsPerCard is null ? [.. Enumerable.Range(0, entries.Max(entry => entry.Rule.UnitsPerCardByPhase.Count)).Select(phase => OfAll(rule => UnitsIn(rule, phase)))] : [];
        floating = MainView.Of(strip).Floating;

        var parts = new StackPanel();
        Grid.SetIsSharedSizeScope(parts, true);
        bool isOne = entries.Count == 1;
        parts.Children.Add(Title(isOne ? entries[0].Unit.Name : Texts.Count("Units.Menu.Selected", entries.Count),
            Texts.Get(isOne ? "Divisions.UnitPopup.InDivision" : "Divisions.UnitPopup.InDivision.Many", ("division", divisionName))));
        string unitName = Clicked.Unit;
        // what the open mod changed is marked for one unit; several have marks of their own on their cards
        string[] Changes(string value) => isOne ? DivisionMarks.UnitChanges(unitName, value) : [];
        parts.Children.Add(NumberRow(Texts.Get("Divisions.Column.Cards"), cards, Clicked.Cards, DivisionTableColumns.FewestCards(Clicked), changed => cards = changed,
            Changes("Cards"), division => DivisionMarks.UnitIn(division, unitName)?.Cards.ToString(Texts.Catalog.Culture) ?? ""));
        if (unitsByPhase.Length == 0)
            parts.Children.Add(NumberRow(Texts.Get("Divisions.Column.PerCard"), unitsPerCard, Clicked.UnitsPerCard ?? 0, least: 1, changed =>
            {
                unitsPerCard = changed;
                // the units each level makes follow the units per card; a level they would leave with no unit is
                // raised to the least that holds one, for as long as they would
                foreach (LevelRow level in levels) level.Show(raise: true);
            }, Changes("UnitsPerCard"), division => DivisionMarks.UnitIn(division, unitName)?.UnitsPerCard?.ToString(Texts.Catalog.Culture) ?? ""));
        else
        {
            // Steel Division 2 gives the units per card for each phase: a row for each, 0 where the card can't be
            // taken in that phase
            parts.Children.Add(SectionHeading(Texts.Get("Divisions.Column.PerCard")));
            for (int phase = 0; phase < unitsByPhase.Length; phase++)
            {
                int at = phase;
                parts.Children.Add(NumberRow(Texts.Get("Divisions.Phase.Name", ("phase", PhaseLetter(at))), unitsByPhase[at], UnitsIn(Clicked, at), least: 0, changed =>
                {
                    unitsByPhase[at] = changed;
                    foreach (LevelRow level in levels) level.Show();
                }, Changes("UnitsPerCard"), division =>
                    DivisionMarks.UnitIn(division, unitName) is DivisionUnit each && at < each.UnitsPerCardByPhase.Count ? each.UnitsPerCardByPhase[at].ToString(Texts.Catalog.Culture) : ""));
            }
        }
        parts.Children.Add(SectionHeading(Texts.Get("Divisions.Column.Veterancy")));
        // the highest level at the top, as the tiles' strips and the game's cards stack them
        for (int level = multipliers.Length - 1; level >= 0; level--)
        {
            var row = new LevelRow(level, this);
            levels.Add(row);
            parts.Children.Add(row.Row);
        }
        parts.Children.Add(Muted(Texts.Get("Divisions.Veterancy.Popup.Note"), new Thickness(0, 4, 0, 0)));
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done") };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, its changes left
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => floating.Close();
        parts.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { done, cancel } });

        box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        // a click on the pop-up's empty space ends typing in a box, which takes the value typed
        box.MouseDown += (_, _) => { if (Keyboard.FocusedElement is TextBox) box.Focus(); };
        floating.Show(box, strip);
        // the keyboard goes to the pop-up itself, so Esc closes it at once, with no box picked out until one is clicked
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => box.Focus());
    }

    /// <summary>
    /// Esc first ends typing in a box (which takes the value typed), then leaves the changes. Enter likewise first ends
    /// typing in a box, keeping the value typed; a second Enter keeps the changes and closes the pop-up.
    /// </summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter)) return;
        e.Handled = true;
        // the box being typed in takes its value as it loses the keyboard
        if (Keyboard.FocusedElement is TextBox) box.Focus();
        else if (e.Key == Key.Escape) floating.Close();
        else Keep();
    }

    /// <summary>A number all the units have; null when they differ.</summary>
    private T? OfAll<T>(Func<DivisionUnit, T> of) where T : struct
    {
        T clicked = of(Clicked);
        return entries.All(entry => of(entry.Rule).Equals(clicked)) ? clicked : null;
    }

    /// <summary>A unit's multiplier at a veterancy level; 0 (not offered) for a level it has none for.</summary>
    private static double ShareAt(DivisionUnit rule, int level) => level < rule.VeterancyMultipliers.Count ? rule.VeterancyMultipliers[level] : 0;

    /// <summary>A Steel Division 2 unit's units per card in a phase.</summary>
    private static int UnitsIn(DivisionUnit rule, int phase) => phase < rule.UnitsPerCardByPhase.Count ? rule.UnitsPerCardByPhase[phase] : 0;

    /// <summary>A unit's rule with the changes made in the pop-up (<see cref="WithGiven"/>).</summary>
    private DivisionUnit Changed(DivisionUnit rule) => WithGiven(rule, cards, unitsPerCard, unitsByPhase, multipliers);

    /// <summary>
    /// A unit's rule with the numbers given, its own where none is. In WARNO, a multiplier given, or kept with other units
    /// per card, that would leave its card with no unit is raised to the least that holds one, as the pop-up shows it for
    /// one unit: for several, each unit's depends on its own units per card.
    /// </summary>
    public static DivisionUnit WithGiven(DivisionUnit rule, int? cards, int? unitsPerCard, IReadOnlyList<int?> unitsByPhase, IReadOnlyList<double?> multipliers)
    {
        int? perCard = rule.UnitsPerCard is int own ? unitsPerCard ?? own : null;
        double Share(double own, int level)
        {
            double share = (level < multipliers.Count ? multipliers[level] : null) ?? own;
            return perCard is int count && (share != own || count != rule.UnitsPerCard) ? DivisionNames.HoldingAUnit(count, share) : share;
        }
        return rule with
        {
            Cards = cards ?? rule.Cards,
            UnitsPerCard = perCard,
            UnitsPerCardByPhase = unitsByPhase.Count == 0 ? rule.UnitsPerCardByPhase : [.. rule.UnitsPerCardByPhase.Select((own, phase) => (phase < unitsByPhase.Count ? unitsByPhase[phase] : null) ?? own)],
            VeterancyMultipliers = [.. rule.VeterancyMultipliers.Select(Share)],
        };
    }

    /// <summary>A phase's letter, as the game names them: A, B, C.</summary>
    private static string PhaseLetter(int phase) => ((char)('A' + phase)).ToString();

    /// <summary>Done: the changes are kept, in the open mod, as one change, and the pop-up closes.</summary>
    private void Keep()
    {
        floating.Close();
        List<DivisionUnit> changed = [.. entries.Select(entry => (Was: entry.Rule, Now: Changed(entry.Rule))).Where(each => !ModDivision.IsSameRule(each.Was, each.Now)).Select(each => each.Now)];
        if (changed.Count > 0) editing.ChangeRules(changed);
    }

    // ---- the parts ----

    /// <summary>The unit's name, or how many are selected, in the accent colour, then the division and that the values are for this division only.</summary>
    private static StackPanel Title(string unitName, string inDivision)
    {
        var name = new TextBlock { Text = unitName, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        return new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 6),
            Children = { name, Muted(inDivision, new Thickness(0, 1, 0, 0)) },
        };
    }

    /// <summary>A small heading over a part of the pop-up, dim, with a faint line under it.</summary>
    private static Bevel SectionHeading(string text)
    {
        var heading = new Bevel { Child = Muted(text, new Thickness(0)), Edges = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 8, 0, 3), Padding = new Thickness(0, 0, 0, 1) };
        heading.SetResourceReference(Bevel.BottomRightProperty, "line");
        return heading;
    }

    private static TextBlock Muted(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = margin };
        block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return block;
    }

    /// <summary>A whole number's row: its name, −, the number in a box, +.</summary>
    /// <param name="value">The number; null, for an empty box, when the units differ.</param>
    /// <param name="start">What − and + start from while the box is empty: the number of the unit clicked.</param>
    /// <param name="changed">Told the number, or null when the box is emptied again, for each unit's own.</param>
    /// <param name="changes">The changes that set the value, for its mark when the open mod changed it.</param>
    /// <param name="write">The value in a division as the box shows it, to compare with the game's.</param>
    private static DockPanel NumberRow(string name, int? value, int start, int least, Action<int?> changed, string[] changes, Func<Division, string> write)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var label = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto, MinWidth = LabelWidth, SharedSizeGroup = "Names" } },
            Children = { new TextBlock { Text = name, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center } },
        };
        int? now = value;
        string Written() => now is int number ? Texts.Number(number) : "";
        var box = new TextBox { Text = Written(), Width = 46, TextAlignment = TextAlignment.Center, Margin = new Thickness(3, 0, 3, 0) };
        if (value is null) box.ToolTip = Texts.Get("Divisions.UnitPopup.Differs.Tip");
        void Set(int? number)
        {
            now = number is int given ? Math.Max(least, given) : null;
            box.Text = Written();
            changed(now);
        }
        // a number typed is taken when the box is left, and the least there is when it was emptied; anything else puts the
        // number back. Emptied where the units differ, each keeps its own again
        box.LostKeyboardFocus += (_, _) =>
        {
            string typedText = box.Text.Trim();
            if (typedText == Written()) return;
            if (value is null && typedText == "") Set(null);
            else if (DivisionTableColumns.ReadWholeNumber(box.Text.Trim(), least) is int typed) Set(typed);
            else box.Text = Written();
        };
        // the value marked when the open mod changed it: * after +, in the headings' colour
        FrameworkElement more = StarIfChanged(StepButton("+", () => Set((now ?? start) + 1)), box, changes, write);
        foreach (FrameworkElement part in new FrameworkElement[] { label, StepButton("−", () => Set((now ?? start) - 1)), box, more })
        {
            DockPanel.SetDock(part, Dock.Left);
            row.Children.Add(part);
        }
        row.Children.Add(new Border());
        return row;
    }

    /// <summary>
    /// When the open mod changed a value: its box with the tooltip saying what changed it, and "*" after the + button
    /// in the headings' colour. Gives back what to put in the + button's place.
    /// </summary>
    private static FrameworkElement StarIfChanged(Button more, TextBox box, string[] changes, Func<Division, string> write)
    {
        if (changes.Length == 0 || DivisionMarks.TipIfChanged(changes, write) is not string tip) return more;
        box.ToolTip = tip;
        if (!ModMarks.AreShown) return more;
        var star = new TextBlock { Text = "*", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), ToolTip = tip };
        star.SetResourceReference(TextBlock.ForegroundProperty, ModMarks.ChangedColour);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { more, star } };
    }

    private static Button StepButton(string text, Action clicked)
    {
        var button = new Button { Content = text, Width = 22, Padding = new Thickness(0) };
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>
    /// One veterancy level's row: its mark, −, its multiplier in a box, +, and the units per card it makes ("not
    /// offered" at 0). A level not offered is dimmed. The row changes in place, so a box being typed in keeps the
    /// keyboard.
    /// </summary>
    private sealed class LevelRow
    {
        private readonly int level;
        private readonly DivisionUnitPopup owner;

        /// <summary>Whether the units' multipliers differed as the pop-up opened: its box can then be emptied again, for each unit's own.</summary>
        private readonly bool differs;

        /// <summary>The multiplier the units have or are given, before it is raised for the units per card there are now: with more of them again it is back.</summary>
        private double? wanted;

        /// <summary>The multiplier as its box was last written: a box left as it was is no change, as it shows two decimals of a number that can have more.</summary>
        private string written = "";
        private readonly TextBox box = new() { Width = 46, TextAlignment = TextAlignment.Center, Margin = new Thickness(3, 0, 3, 0), ToolTip = Texts.Get("Divisions.Veterancy.Multiplier.Tip") };
        private readonly TextBlock units = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

        /// <summary>The row, to put in the pop-up.</summary>
        public DockPanel Row { get; } = new() { Margin = new Thickness(0, 2, 0, 2) };

        /// <summary>Builds a level's row.</summary>
        /// <param name="level">The level, from 0 for the lowest.</param>
        /// <param name="owner">The pop-up, which holds every level's multiplier and the units per card.</param>
        public LevelRow(int level, DivisionUnitPopup owner)
        {
            this.level = level;
            this.owner = owner;
            wanted = owner.multipliers[level];
            differs = wanted is null;
            if (differs) box.ToolTip = Texts.Get("Divisions.UnitPopup.Differs.Tip");
            var mark = VeterancyMarks.Mark(level);
            mark.Margin = new Thickness(0, 0, 6, 0);
            units.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            // a value typed is taken when the box is left
            box.LostKeyboardFocus += (_, _) => TakeTyped();
            // to the nearest multiplier that makes another number of units, those of the card clicked where the units differ
            void Step(bool up) => Set(DivisionNames.NextShare(
                owner.unitsByPhase.Length > 0 ? [.. owner.unitsByPhase.Select((count, phase) => count ?? UnitsIn(owner.Clicked, phase))] : [owner.unitsPerCard ?? owner.Clicked.UnitsPerCard ?? 0],
                owner.multipliers[level] ?? ShareAt(owner.Clicked, level), up));
            Button less = StepButton("−", () => Step(up: false));
            Button more = StepButton("+", () => Step(up: true));
            // the level's multiplier marked when the open mod changed it, its * after +
            string unit = owner.Clicked.Unit;
            string WriteLevel(Division division) =>
                DivisionMarks.UnitIn(division, unit) is DivisionUnit each && level < each.VeterancyMultipliers.Count
                    ? each.VeterancyMultipliers[level].ToString("0.##", Texts.Catalog.Culture) : "";
            FrameworkElement markedMore = StarIfChanged(more, box, owner.entries.Count == 1 ? DivisionMarks.UnitChanges(unit, "Veterancy") : [], WriteLevel);
            foreach (FrameworkElement part in new FrameworkElement[] { mark, less, box, markedMore })
            {
                DockPanel.SetDock(part, Dock.Left);
                Row.Children.Add(part);
            }
            Row.Children.Add(units);
            Show();
        }

        /// <summary>
        /// The multiplier set by −, + or typing: kept from 0 to 1, to two decimals, as the game writes them. In WARNO, never
        /// one that leaves the card with no unit: a value typed is raised to the least that holds one.
        /// </summary>
        private void Set(double value)
        {
            double share = Math.Round(Math.Clamp(value, 0, 1), 2);
            wanted = share;
            // several units with other units per card each: which share holds one is each unit's own (see WithGiven)
            if (owner.unitsByPhase.Length == 0 && owner.unitsPerCard is int perCard) share = DivisionNames.HoldingAUnit(perCard, share);
            owner.multipliers[level] = share;
            Show();
        }

        /// <summary>
        /// The value typed: taken from 0 to 1, with the language's decimal mark or a dot; anything else is put back. Emptied,
        /// it is 0, as in the table; where the units differ, each keeps its own again.
        /// </summary>
        private void TakeTyped()
        {
            if (box.Text == written) return;
            string typed = box.Text.Trim().Replace(',', '.');
            if (typed == "" && differs) owner.multipliers[level] = wanted = null;
            else if (typed == "") typed = "0";
            if (double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 0 && value <= 1) Set(value);
            else Show();
        }

        /// <summary>The row as its multiplier is now: the box, the units it makes, dimmed when the level is not offered.</summary>
        /// <param name="raise">Whether a multiplier that leaves a WARNO card with no unit is first raised to the least that holds one.</param>
        public void Show(bool raise = false)
        {
            if (raise && owner.unitsByPhase.Length == 0 && wanted is double own)
                owner.multipliers[level] = owner.unitsPerCard is int held ? DivisionNames.HoldingAUnit(held, own) : own;
            double? multiplier = owner.multipliers[level];
            box.Text = written = multiplier?.ToString("0.##", Texts.Catalog.Culture) ?? "";
            // the units it makes; in Steel Division 2, in each phase; in WARNO, a card left with no unit stops the game generating the mod
            bool byPhase = owner.unitsByPhase.Length > 0;
            bool empty = !byPhase && owner.unitsPerCard is int count && multiplier is double given && DivisionNames.IsEmptyPack(count, given);
            units.Text = multiplier is not double share ? ""
                : share == 0 ? Texts.Get("Divisions.Veterancy.NotOffered")
                // several units with other units per card each make other numbers of it
                : byPhase ? owner.unitsByPhase.All(each => each is not null) ? Texts.Get("Divisions.Veterancy.UnitsByPhase", ("units", DivisionNames.UnitsAtByPhase([.. owner.unitsByPhase.Select(each => each!.Value)], share))) : ""
                : owner.unitsPerCard is not int perCard ? ""
                : empty ? Texts.Get("Divisions.Veterancy.EmptyPack")
                : Texts.Count("Divisions.Veterancy.Units", DivisionNames.UnitsAt(perCard, share));
            if (empty) units.SetResourceReference(TextBlock.ForegroundProperty, "warn");
            else units.ClearValue(TextBlock.ForegroundProperty);
            units.ToolTip = empty ? Texts.Get("Divisions.Veterancy.EmptyPack.Why") : null;
            Row.Opacity = multiplier == 0 ? 0.55 : 1;
        }
    }
}
