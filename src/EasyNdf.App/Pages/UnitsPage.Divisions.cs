using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Divisions;
using EasyNdf.App.Mods;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Units tab's divisions: the list under the nations (All units, the open mod's new divisions, then the game's by
/// side and nation), the division chosen in it (its units in the centre, as cards by category with their slot costs or
/// as the table with its own columns), and the Division pane beside the Unit pane. What changes a division is in
/// UnitsPage.DivisionEditing.cs.
/// </summary>
public partial class UnitsPage
{
    /// <summary>The source's units by descriptor, to find each division's units.</summary>
    private Dictionary<string, Unit> unitsByDescriptor = new(StringComparer.Ordinal);

    /// <summary>The divisions listed: the game's multiplayer ones with the open mod's changes, then the mod's new ones.</summary>
    private List<Division> divisions = [];

    /// <summary>Set while a division is chosen in the list, which changes nothing else the list shows (see <see cref="FillDivisionList"/>).</summary>
    private bool onlyDivisionChosen;

    /// <summary>What the division list's rows were last made from: the divisions, the side and nations, the language and the open mod.</summary>
    private (IReadOnlyList<Division>, string, string, string, bool)? divisionListOf;

    /// <summary>The division chosen in the list, whose units the centre shows; null for All units.</summary>
    private Division? chosenDivision;

    /// <summary>Whether a division is chosen in the division list, for the tutorial.</summary>
    internal bool HasChosenDivision => chosenDivision is not null;

    /// <summary>The categories folded away in a division's Cards view, by code.</summary>
    private readonly HashSet<string> foldedCategories = [];

    /// <summary>How many tiles a row of a division's Cards view had when it was last filled.</summary>
    private int divisionCardColumns;

    /// <summary>
    /// The mod whose changes the Armory shows and makes: the one chosen under the Source ("Mod Being Edited") while it
    /// runs; with none chosen there, the one open on the Mods tab when it is on and for the source's game; otherwise the mod of that game that is on, the last to run when several are (it wins where they differ).
    /// Only with none on is it the open mod, so the Armory says why nothing can be changed. Opening a mod that is off
    /// only to look at its rules must not stop changes to the mod that is on.
    /// </summary>
    private Mod OpenMod => ArmoryModFor(Game);

    /// <summary>The mod the Armory shows and changes for a source of this game (<see cref="OpenMod"/>).</summary>
    internal static Mod ArmoryModFor(Data.Game.GameTitle game)
    {
        if (ModStack.ArmoryChoice(game) is Mod chosen) return chosen;
        Mod open = AppData.Current.ChosenMod;
        if (open.Game == game && ModStack.Runs(open)) return open;
        return ModStack.RunningFor(game).LastOrDefault() ?? open;
    }

    /// <summary>
    /// Whether the Armory shows the open mod's own changes: "Show mods' changes" is on, the mod is on on the Mods tab,
    /// and it is for the source's game. The Armory shows only the mods that are on, as export runs only those, and
    /// only those of the source's game, as only those run on its files.
    /// </summary>
    private bool ShowsOpenMod => ArmoryShowsModChanges && ModStack.Runs(OpenMod) && OpenMod.Game == Game;

    /// <summary>
    /// Why the Armory's changes cannot be saved in the open mod: it is for another game than the source's, and the
    /// changes are made to the source's units, divisions and weapons; null when it is for the source's game.
    /// </summary>
    private string? OtherGameReason => OpenMod.Game == Game ? null
        : !AppData.Current.Mods.Any(mod => mod.Game == Game && ModStack.Runs(mod)) ? Texts.Get("Units.NoModOfGame", ("game", Game.Name))
        : Texts.Get("Units.OtherGame", ("mod", OpenMod.Name), ("modGame", OpenMod.Game.Name), ("game", Game.Name));

    /// <summary>"Show mods' changes", under the Source: on, the Armory shows the values as the mods that are on make them; off, as the source has them.</summary>
    internal static bool ArmoryShowsModChanges => AppData.Current.Settings["armoryModChanges"]?.GetValue<bool>() != false;

    /// <summary>
    /// The divisions as shown: with the open mod's changes when the Armory shows them. Only those offered in skirmish
    /// and multiplayer either way; the game's campaign divisions have no units of their own to show.
    /// </summary>
    private List<Division> DivisionsShown() =>
        ShowsOpenMod ? DivisionChanges.Apply(DivisionsBeforeArmoryChanges, OpenMod, Rosters, GameDivisions, DivisionCopies) : [.. DivisionsBeforeArmoryChanges.Where(division => division.IsForMultiplayer)];

    /// <summary>The generated divisions' units, made from the units shown (<see cref="DivisionRosters"/>), and what they were made from.</summary>
    private (DivisionRosters Rosters, object? Units, object? Game)? rosters;

    /// <summary>
    /// The units of generated divisions, made from the units the Armory shows (the source with the mods that are on),
    /// as an export makes them from the files on the Files tab; made again when those units are read again.
    /// </summary>
    private DivisionRosters Rosters
    {
        get
        {
            object? units = loaded?.Catalog.Units;
            object? game = gameUnits?.Catalog.Divisions;
            if (rosters is not { } made || !ReferenceEquals(made.Units, units) || !ReferenceEquals(made.Game, game))
                rosters = made = (new DivisionRosters(loaded?.Catalog.Units ?? [], GameDivisions), units, game);
            return made.Rosters;
        }
    }

    /// <summary>The open mod's change to a division, when the Armory shows the open mod's changes; null otherwise.</summary>
    private ModDivision? EntryShown(string descriptor) => ShowsOpenMod ? DivisionChanges.EntryOf(OpenMod, descriptor) : null;

    /// <summary>
    /// Every division of the source, multiplayer or not, as the game has it: what the mod's division changes start from
    /// and are written as rules against. Not the divisions as the mod's other rules make them: the Armory presets made
    /// from those would change with whether the mod's values had been read yet.
    /// </summary>
    private IReadOnlyList<Division> GameDivisions => gameUnits?.Catalog.Divisions ?? [];

    /// <summary>
    /// Every division as the open mod's other rules make it (its own presets, and Divisions rules made editable), for the
    /// Armory to show the division changes on: the game's own until the mod's values are read.
    /// </summary>
    private IReadOnlyList<Division> DivisionsBeforeArmoryChanges => loaded?.Catalog.Divisions ?? [];

    /// <summary>The game's divisions as one the open mod makes from each starts out (<see cref="ModUnits.DivisionCopies"/>); null for as the game has them.</summary>
    private IReadOnlyList<Division>? DivisionCopies => unitsByRules?.DivisionCopies;

    /// <summary>A division as the rules other than the open mod's own Armory changes make it; null when there is none.</summary>
    private Division? MadeBefore(string descriptor) => DivisionsBeforeArmoryChanges.FirstOrDefault(division => division.Descriptor == descriptor);

    /// <summary>A division's tiles in sight, and a battlegroup's, kept as ready pictures while they scroll.</summary>
    private Controls.KeptTiles divisionTilesKept = null!, battlegroupTilesKept = null!;

    /// <summary>Sets up the parts of the tab that show divisions, once, as the tab is built.</summary>
    private void PrepareDivisions()
    {
        divisionTilesKept = new(DivisionCardsScroller, () => DivisionCardsContent.Content as Panel);
        battlegroupTilesKept = new(BattlegroupScroller, () => BattlegroupContent.Content as Panel);
        // another mod opened, or the open one changed: its divisions are shown
        AppData.Current.ModsChanged += ModChanged;
        DivisionCardsScroller.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(UnitListDoubleClicked), handledEventsToo: true);
        // the cards drawn while hidden, or laid out again without a scroll, make their tiles once laid out where they show
        DivisionCardsScroller.IsVisibleChanged += (_, _) => MakeDivisionTilesNow();
        DivisionCardsScroller.SizeChanged += (_, _) => MakeDivisionTilesSoon();
        PrepareSplits();
    }

    /// <summary>
    /// A source has just been read: its units by descriptor, and its divisions with the open mod's; on Divisions and
    /// Battlegroups, the division chosen last time is chosen again when the source has it, else the first listed. On
    /// Units, a division chosen to narrow the units stays chosen, and none is chosen for it otherwise.
    /// </summary>
    private void ReadDivisions()
    {
        unitsByDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in loaded?.Catalog.Units ?? []) unitsByDescriptor[unit.Descriptor] = unit;
        // Undo's message names units and weapons as the Armory shows them
        Dictionary<string, Unit> unitNames = unitsByDescriptor;
        UndoHistory.UnitNames = descriptor => unitNames.TryGetValue(descriptor, out Unit? unit) ? unit.Name : null;
        var weaponNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Data.Weapons.Weapon weapon in loaded?.Catalog.Weapons ?? []) weaponNames.TryAdd(weapon.Descriptor, weapon.Name);
        UndoHistory.WeaponNames = descriptor => weaponNames.GetValueOrDefault(descriptor);
        UndoHistory.DivisionNames = descriptor => GameDivisions.FirstOrDefault(division => division.Descriptor == descriptor)?.Name;
        foldedCategories.Clear();
        foldedBattlegroupCategories.Clear();
        divisions = DivisionsShown();
        drawWaitsForUnits = false;
        MakeArmoryPresetsIfMissing();
        string? remembered = part == ArmoryPart.Units ? chosenDivision?.Descriptor : (string?)AppData.Current.State["division"];
        chosenDivision = remembered is null ? null : divisions.FirstOrDefault(division => division.Descriptor == remembered);
        KeepADivisionChosen();
    }

    /// <summary>The open mod changed or another was opened: its divisions are shown, the one chosen kept when it is still there.</summary>
    /// <param name="change">What changed, when a mod did.</param>
    private void ModChanged(ModsChange? change = null)
    {
        if (loaded is null) return;
        // Undo of a card, as of the change itself: the view is brought up to date in place
        onlyCardsPutBack = change?.PutBack == true && ShowsBattlegroup && IsBattlegroupUpToDate && battlegroupDrawnOf is Mod drawn && !ReferenceEquals(drawn, OpenMod) && DifferOnlyInCards(drawn, OpenMod);
        ShownThingsChanged();
        string? costsOf = costsChangedOf;
        costsChangedOf = null;
        if ((onlyValuesChange || change?.PutBack == true) && IsDrawn && gameUnits is not null && ArmoryShowsModChanges)
        {
            drawWaitsForUnits = true;
            modValuesSoon.Ask();
        }
        else if (costsOf is not null && chosenDivision is not null) ShowCostsChanged(costsOf, chosenDivision.Descriptor);
        else ApplyMod(chosenDivision?.Descriptor);
    }

    /// <summary>
    /// A type's costs were changed in the chosen division: the divisions are read again with the mod's changes, but only
    /// that type's heading is drawn again, with the mod's note in the pane, and the division list when the division
    /// has just become changed (for its ✎). Drawing the whole tab again would make it jump.
    /// </summary>
    private void ShowCostsChanged(string factory, string descriptor)
    {
        bool wasChanged = FirstChangeShown(descriptor);
        divisions = DivisionsShown();
        chosenDivision = divisions.FirstOrDefault(division => division.Descriptor == descriptor);
        UseDivisionMarks();
        if (chosenDivision is null)
        {
            ApplyMod(null);
            return;
        }
        if (!wasChanged) FillDivisionList();
        ShowModNote(EntryShown(descriptor));
        if (!ShowsBattlegroup) ShowDivisionSummary(chosenDivision);
        if (DivisionCardsContent.Content is not StackPanel view) return;
        Dictionary<string, Unit> shownUnits = ByDescriptor(shown);
        DivisionGroup? group = DivisionGroups.Of(WithTabRows(chosenDivision), shownUnits, Game, factory, unitsByDescriptor, withEmpty: true, tabOrder: TabsShown()).FirstOrDefault();
        if (group is not null) DivisionCards.RedrawHeading(view, group, foldedCategories.Contains(factory), CategoryFoldClicked, this);
    }

    /// <summary>Whether the division list already shows the division as changed by the mod (its ✎).</summary>
    private bool FirstChangeShown(string descriptor) =>
        DivisionList.Children.OfType<DivisionListRow>().Any(row => row.Division.Descriptor == descriptor && row.IsChanged);

    /// <summary>
    /// The divisions again, with the open mod's changes; <paramref name="descriptor"/>'s division chosen when there is
    /// one, else (on Divisions and Battlegroups) the first listed.
    /// </summary>
    private void ApplyMod(string? descriptor)
    {
        drawWaitsForUnits = false;
        divisions = DivisionsShown();
        chosenDivision = descriptor is null ? null : divisions.FirstOrDefault(division => division.Descriptor == descriptor);
        KeepADivisionChosen();
        // every change on the Rules tab saves the mod: drawn while hidden, the tab was drawn again for each of them
        if (!IsDrawn)
        {
            redrawWhenShown = true;
            return;
        }
        ShowAll();
    }

    /// <summary>Whether the mod changed while the tab was hidden, so it is drawn again when shown.</summary>
    private bool redrawWhenShown;

    /// <summary>The descriptors of the chosen division's units, for the filter; null for All units.</summary>
    private HashSet<string>? ChosenDivisionUnits() =>
        chosenDivision is null ? null : new HashSet<string>(chosenDivision.Units.Select(rule => rule.Unit), StringComparer.Ordinal);

    /// <summary>
    /// The heading: "Units in WARNO" on the Units sub-tab; for a division, its name and size, or its battlegroup's name.
    /// </summary>
    private void ShowTitle()
    {
        ShowSource();
        ShowGeneratedLine();
        SummaryText.Text = "";
        // cleared, not set to nothing: a cut-short title then shows its whole text on hover (TrimmedTip)
        TitleText.ClearValue(ToolTipProperty);
        RevertBattlegroupButton.Visibility = Visibility.Collapsed;
        GenerationSettingsButton.Visibility = Visibility.Collapsed;
        if (chosenDivision is null) return;
        if (ShowsBattlegroup)
        {
            ShowBattlegroupTitle(chosenDivision);
            return;
        }
        TitleText.Inlines.Clear();
        TitleText.Inlines.Add(new System.Windows.Documents.Run(chosenDivision.Name));
        ShowDivisionSummary(chosenDivision);
    }

    /// <summary>
    /// "59 units · 50 points · 56 cards · 104 pts", then how many cards cost 1, 2 and 3 points, each in its cost's
    /// colour, and how many cost 4 or more when any do; each count names its cost on hover.
    /// </summary>
    private void ShowDivisionSummary(Division division)
    {
        SummaryText.Inlines.Clear();
        SummaryText.Inlines.Add(new System.Windows.Documents.Run(Texts.Get("Divisions.Summary",
            ("units", Texts.Count("Divisions.UnitCount", division.Units.Count)), ("points", UnitNumbers.Of(division.ActivationPoints)))));
        List<int> costs = WithTabRows(division).Costs.Values.SelectMany(row => row).ToList();
        if (costs.Count == 0) return;
        SummaryText.Inlines.Add(new System.Windows.Documents.Run(" · " + Texts.Count("Divisions.Heading.Cards", costs.Count)
            + " · " + Texts.Count("Divisions.Heading.Points", costs.Sum())));
        for (int cost = 1; cost <= 4; cost++)
        {
            int each = cost;
            int count = cost < 4 ? costs.Count(card => card == each) : costs.Count(card => card >= each);
            if (cost == 4 && count == 0) continue;
            string points = Texts.Count("Divisions.Summary.Points", cost);
            var number = new System.Windows.Documents.Run(Texts.Number(count))
            {
                FontWeight = FontWeights.Bold,
                ToolTip = Texts.Count(cost < 4 ? "Divisions.Summary.CostCount" : "Divisions.Summary.CostCount.More", count, ("points", points)),
            };
            number.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, CostButtons.CostColour(cost));
            SummaryText.Inlines.Add(new System.Windows.Documents.Run("  "));
            SummaryText.Inlines.Add(number);
        }
    }

    // ---- the list ----

    /// <summary>
    /// The divisions of the side chosen and, with nations ticked, of those: first the mod's new divisions, under the mod's name; then the
    /// game's, under a heading for each side (with its colour) and, within it, for each nation, A to Z, each nation's
    /// divisions in the game's order; while sorting, the side's divisions in one list in that order, with no nations. A game division the mod changes is marked.
    /// </summary>
    /// <param name="mayKeep">Whether the list may be left as it was drawn, when nothing it shows changed since (a sub-tab switch).</param>
    private void FillDivisionList(bool mayKeep = false)
    {
        // switched off, with the reason, for a game the Armory does not add divisions to yet
        string? noNewDivisions = DivisionChangeRules.Writes(Game, DivisionDetail.New)
            ? null : Texts.Get("Divisions.Off.NotForThisGame", ("game", Game.Name));
        // generated divisions are a kind of their own, written for the games DivisionChangeRules.Writes says
        string? noGeneratedDivisions = noNewDivisions ?? (DivisionChangeRules.Writes(Game, DivisionDetail.Generated)
            ? null : Texts.Get("Divisions.Off.NotForThisGame", ("game", Game.Name)));
        NewDivisionButton.IsEnabled = loaded is not null && divisions.Count > 0 && noNewDivisions is null;
        GenerateDivisionsButton.IsEnabled = NewDivisionButton.IsEnabled && noGeneratedDivisions is null;
        OffReason.SetText(NewDivisionButton, noNewDivisions);
        OffReason.SetText(GenerateDivisionsButton, noGeneratedDivisions);
        ShowSortToggle();
        // drawn for every sub-tab alike: they share it
        var now = new DrawnFor(changesShown, chosenDivision, ArmoryPart.Divisions);
        if (IsDrawnFor(divisionListDrawnFor, now, mayKeep)) return;
        (IReadOnlyList<Division>, string, string, string, bool) listOf = (divisions, filter.Side + "|" + string.Join(",", filter.Nations.Order(StringComparer.Ordinal)), Texts.Catalog.Culture.Name, OpenMod.Name, sortingDivisions);
        // Tuned for speed: a filter other than the side and the nations leaves the rows as they are (see ShowFiltered)
        if (divisionListOf == listOf && StillRightAfterFilter(ref divisionListDrawnFor, now)) return;
        // Tuned for speed: another sub-tab, which chooses no division on Units, changes only which row is chosen
        bool onlyChosenChanged = mayKeep && divisionListDrawnFor is { } drawn && drawn with { Division = chosenDivision } == now;
        divisionListDrawnFor = now;
        // only another division chosen: the rows are the same, so only the two that change are drawn again
        bool sameRows = (onlyDivisionChosen || onlyChosenChanged) && divisionListOf == listOf;
        onlyDivisionChosen = false;
        divisionListOf = listOf;
        if (sameRows)
        {
            foreach (DivisionListRow row in DivisionList.Children.OfType<DivisionListRow>())
                if (row.IsChosen != ReferenceEquals(row.Division, chosenDivision)) row.ShowChosen(!row.IsChosen);
            return;
        }
        // Tuned for speed: after a change to a battlegroup's cards the rows are as they were, unless the division is changed for the first time (its ✎)
        if (onlyCardsChange && chosenDivision is not null && (IsNewInMod(chosenDivision) || FirstChangeShown(chosenDivision.Descriptor)))
        {
            var asTheyAre = new Dictionary<string, Division>(StringComparer.Ordinal);
            foreach (Division division in divisions) asTheyAre.TryAdd(division.Descriptor, division);
            foreach (DivisionListRow row in DivisionList.Children.OfType<DivisionListRow>())
                if (asTheyAre.TryGetValue(row.Division.Descriptor, out Division? division)) row.Take(division);
            return;
        }
        DivisionList.Children.Clear();
        if (loaded is null) return;
        List<Division> shownDivisions = [.. divisions.Where(filter.Passes)];
        HashSet<string> madeByRuleSets = DivisionsMadeByRuleSets();
        // Tuned for speed: which mod is open, and whether its changes show, is found once for all the rows. Keep it that way when tidying.
        Mod open = OpenMod;
        bool showsOpen = ShowsOpenMod;
        bool ModsOwn(Division division) => IsNewIn(open, division) || madeByRuleSets.Contains(division.Descriptor);
        void AddDivisionRow(Division division) => this.AddDivisionRow(division, open, showsOpen);
        // in their place-in-list order, as the game's are within a nation (and as the sort mode moves them)
        List<Division> modsOwn = [.. shownDivisions.Where(ModsOwn).OrderBy(division => division.ListOrder ?? double.MaxValue)];
        // sorting lists the mod's own among the game's, by place in list, as the game does; otherwise under the mod's name
        if (modsOwn.Count > 0 && !sortingDivisions)
        {
            DivisionList.Children.Add(GroupHeading(OpenMod.Name, "accent"));
            foreach (Division division in modsOwn) AddDivisionRow(division);
        }
        IReadOnlyList<string> sides = UnitNames.SidesOf(Game);
        IEnumerable<IGrouping<string, Division>> bySide = shownDivisions.Where(division => sortingDivisions || !ModsOwn(division))
            .GroupBy(division => division.Side)
            .OrderBy(group => SideOrder(sides, group.Key));
        foreach (IGrouping<string, Division> sideGroup in bySide)
        {
            DivisionList.Children.Add(GroupHeading(UnitNames.Side(sideGroup.Key), sideGroup.Key == sides[0] ? "side-a" : "side-b"));
            // sorting: the side's divisions in one list, in their place-in-list order, as the game lists them by side
            if (sortingDivisions)
            {
                foreach (Division division in sideGroup.OrderBy(division => division.ListOrder ?? double.MaxValue)) AddDivisionRow(division);
                continue;
            }
            var byNation = sideGroup.GroupBy(division => division.Country)
                .OrderBy(group => UnitNames.Nation(group.Key), StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
            foreach (IGrouping<string, Division> nationGroup in byNation)
            {
                // Steel Division 2 gives its divisions no nation: they are listed under the side only
                if (nationGroup.Key != "") DivisionList.Children.Add(NationHeading(nationGroup.Key));
                foreach (Division division in nationGroup.OrderBy(division => division.ListOrder ?? double.MaxValue)) AddDivisionRow(division);
            }
        }
    }

    /// <summary>
    /// The division list's heading: "Divisions", or the chosen division's emblem and name in its place, with x to show
    /// every unit again; the full name as a tooltip, for when it is cut short.
    /// </summary>
    private void ShowChosenDivision()
    {
        bool chosen = chosenDivision is not null;
        DivisionsTitle.Visibility = chosen ? Visibility.Collapsed : Visibility.Visible;
        ChosenDivisionMark.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
        ChosenDivisionName.Text = chosenDivision?.Name ?? "";
        ChosenDivisionMark.ToolTip = chosen ? Texts.Get("Divisions.Chosen.Find.Tip", ("name", chosenDivision!.Name)) : null;
        ChosenDivisionEmblem.Content = chosen ? new DivisionEmblem(chosenDivision!.EmblemSource, 16, keepsRoom: true, chosenDivision.EmblemFile) : null;
        // with a division chosen, its units are all in a division, so the toggle has nothing to do
        OnlyInDivision.IsEnabled = !chosen;
        // Divisions and Battlegroups always show a division; Units can go back to every unit
        ClearDivisionButton.Visibility = UnitsShowOneDivision ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The heading's ✕, on the Units sub-tab: every unit again, as before a division was chosen.</summary>
    private void ClearChosenDivisionClicked(object sender, RoutedEventArgs e) => ChooseDivision(null, keepsPart: true);

    /// <summary>The chosen division in the heading is clicked: the list scrolls to its row.</summary>
    private void ChosenDivisionMarkClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ScrollToChosenDivision();
    }

    /// <summary>
    /// Scrolls the division list so the chosen division's row is a third of the way down, where the eye finds it, or as
    /// near as the list allows. Nothing happens when its row is not listed (the list shows another side, or other nations).
    /// </summary>
    private void ScrollToChosenDivision()
    {
        DivisionListRow? row = DivisionList.Children.OfType<DivisionListRow>().FirstOrDefault(each => ReferenceEquals(each.Division, chosenDivision));
        if (row is null) return;
        double rowTop = row.TranslatePoint(new Point(0, 0), DivisionList).Y;
        DivisionScroller.ScrollToVerticalOffset(Math.Max(0, rowTop - DivisionScroller.ViewportHeight / 3));
    }

    /// <summary>A division's row in the list, with its menu on a right-click.</summary>
    /// <param name="division">The division.</param>
    /// <param name="open">The open mod (<see cref="OpenMod"/>).</param>
    /// <param name="showsOpen">Whether its changes show (<see cref="ShowsOpenMod"/>).</param>
    private void AddDivisionRow(Division division, Mod open, bool showsOpen)
    {
        ModDivision? entryShown = showsOpen ? DivisionChanges.EntryOf(open, division.Descriptor) : null;
        bool isChanged = !IsNewIn(open, division) && entryShown is not null;
        bool isRemoved = showsOpen && DivisionChanges.IsRemoved(open, division.Descriptor);
        bool isGenerated = entryShown is { IsGenerated: true };
        var row = new DivisionListRow(division, ReferenceEquals(division, chosenDivision), isChanged, isRemoved, isGenerated);
        // a click keeps the sub-tab: on Units, it shows only the division's units
        row.Chosen += chosen => ChooseDivision(chosen, keepsPart: true);
        row.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenDivisionMenu(row.Division, row);
        };
        DivisionList.Children.Add(row);
    }

    /// <summary>Whether a division is one of the mod's new divisions, rather than the game's.</summary>
    private bool IsNewInMod(Division division) => IsNewIn(OpenMod, division);

    private static bool IsNewIn(Mod mod, Division division) => DivisionChanges.EntryOf(mod, division.Descriptor) is { IsNew: true };

    /// <summary>
    /// The new divisions the open mod's rule sets make (an Add rule that writes the division, or a Clone rule that
    /// names it), which the source does not have: listed under the mod with its Armory divisions. Not changed in
    /// the Armory: the rule sets own them.
    /// </summary>
    private HashSet<string> DivisionsMadeByRuleSets()
    {
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModPreset ruleSet in OpenMod.Presets.Where(each => each.ArmoryPart is null))
            made.UnionWith(ruleSet.FromRules(NamesMade, NamesMadeBy));
        if (made.Count > 0) made.ExceptWith(GameDivisions.Select(division => division.Descriptor));
        return made;
    }

    /// <summary>What <see cref="NamesMadeBy"/> works out, for <see cref="ModPreset.FromRules"/>.</summary>
    private static readonly object NamesMade = new();

    /// <summary>The names a rule set's rules make that may be divisions: each Clone rule's, and each division an Add rule's text declares.</summary>
    private static List<string> NamesMadeBy(System.Text.Json.Nodes.JsonArray rules)
    {
        var made = new List<string>();
        foreach (System.Text.Json.Nodes.JsonNode? rule in rules)
        {
            string kind = (string?)rule?["Kind"] ?? "";
            if (kind == "Clone" && (string?)rule?["Params"]?["NewName"] is { Length: > 0 } name) made.Add(name);
            else if (kind == "Add" && (string?)rule?["Params"]?["Text"] is string text
                // Tuned for speed: most texts name no division's type at all. Keep it that way when tidying.
                && text.Contains("TDeckDivisionDescriptor", StringComparison.Ordinal))
                foreach (System.Text.RegularExpressions.Match match in DivisionDeclaration.Matches(text)) made.Add(match.Groups[1].Value);
        }
        return made;
    }

    // "export Descriptor_Deck_Division_X is TDeckDivisionDescriptor" in an Add rule's text
    private static readonly System.Text.RegularExpressions.Regex DivisionDeclaration =
        new(@"^\s*(?:export\s+)?([A-Za-z_][A-Za-z0-9_]*)\s+is\s+TDeckDivisionDescriptor\b",
            System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>A side's place in the game's order; one the app does not know goes last.</summary>
    private static int SideOrder(IReadOnlyList<string> sides, string side)
    {
        int place = sides.ToList().IndexOf(side);
        return place < 0 ? sides.Count : place;
    }

    /// <summary>A nation's heading in the division list: its name, small and dim.</summary>
    private static TextBlock NationHeading(string nation)
    {
        var heading = new TextBlock { Text = UnitNames.Nation(nation), FontSize = 11, Margin = new Thickness(10, 3, 6, 1) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return heading;
    }

    /// <summary>
    /// A division clicked in the list, or none (null, the Units sub-tab): its units in the centre, on the ALL tab, or its
    /// battlegroup; remembered for next time. The unit selected stays selected when the division has it.
    /// </summary>
    /// <param name="division">The division; null for every unit.</param>
    /// <param name="keepsPart">
    /// Whether the sub-tab shown stays: a click in the division list, after which the Units sub-tab shows only the
    /// division's units. Otherwise (a link, a new division) the Divisions sub-tab shows it.
    /// </param>
    private void ChooseDivision(Division? division, bool keepsPart = false)
    {
        if (ReferenceEquals(division, chosenDivision)) return;
        // a box being typed in (the pane's, or the table's) saves into the division it belongs to first: left later,
        // it would save into the division chosen now. Saving reads the divisions again, so the one clicked is found anew.
        if (IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox)
        {
            Units.ClickToChange.GiveKeysToWindow(this);
            if (division is not null) division = divisions.FirstOrDefault(each => each.Descriptor == division.Descriptor) ?? division;
            if (ReferenceEquals(division, chosenDivision)) return;
        }
        chosenDivision = division;
        if (!keepsPart) ShowPartForDivision(division);
        filter.Factory = "";
        if (division is not null && selection.Selected is Unit unit && !division.Units.Any(rule => rule.Unit == unit.Descriptor)) selection.Selected = null;
        // the division is remembered for Divisions and Battlegroups even while Units shows
        if (division is not null) AppData.Current.State["division"] = division.Descriptor;
        AppData.Current.SaveState();
        onlyDivisionChosen = true;
        ShowAll();
        onlyDivisionChosen = false;
        DivisionCardsScroller.ScrollToTop();
        BattlegroupScroller.ScrollToTop();
        DivisionPaneScroller.ScrollToTop();
    }

    // ---- a division's Cards view ----

    /// <summary>Show Cost Slots: every type's line of card slots shown or hidden, kept for the next time.</summary>
    private void CostSlotsClicked(object sender, RoutedEventArgs e)
    {
        DivisionCards.SlotsShown = CostSlotsSwitch.IsChecked == true;
        if (DivisionCardsContent.Content is StackPanel cards) DivisionCards.ShowSlots(cards);
    }

    /// <summary>
    /// A division's Cards view: its units the filters leave, by type, each type's heading with its counts and cost
    /// buttons. Every one of the game's types is there, even with no units, so its costs can be changed; with a factory
    /// tab chosen, only that type.
    /// </summary>
    private void ShowDivisionCards()
    {
        if (chosenDivision is null) return;
        // with the cost rows the mod's spare tabs give it, which its cost buttons change
        Division division = WithTabRows(chosenDivision);
        Dictionary<string, Unit> shownUnits = ByDescriptor(shown);
        List<DivisionGroup> groups = DivisionGroups.Of(division, shownUnits, Game, filter.Factory, unitsByDescriptor, withEmpty: true, tabOrder: TabsShown());
        Dictionary<string, int> inDivision = DivisionGroups.CountsByFactory(division, unitsByDescriptor);
        divisionCardColumns = CardRowView.ColumnsFor(DivisionCardsRoom());
        SessionLog.Write("Armory", $"Division {division.Name} ({division.CfgName}): {division.Units.Count} units in it, {inDivision.Values.Sum()} known to the source,"
            + $" {groups.Sum(group => group.Entries.Count)} shown after the filters");
        MakeDivisionTilesSoon();
        DivisionCardsContent.Content = groups.Count == 0
            ? new TextBlock { Text = Texts.Get("Units.NoneMatch"), Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap }
            : DivisionCards.Build(groups, division.Name, factory => inDivision.GetValueOrDefault(factory), Game, selection, divisionCardColumns,
                foldedCategories, CategoryFoldClicked, this, unitsByDescriptor, divisionPhase, PhaseChosen);
        MakeDivisionTilesNow();
    }

    /// <summary>
    /// The division's cards scrolled, resized or drawn again: the tiles now in sight are made (see
    /// <see cref="DivisionCards.MakeTilesInView"/>).
    /// </summary>
    private void DivisionCardsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (DivisionCardsContent.Content is StackPanel cards) DivisionCards.MakeTilesInView(cards, DivisionCardsScroller);
    }

    /// <summary>
    /// Makes the tiles in sight before the screen is next drawn, not a frame later, so it never shows them as empty
    /// places: the cards are laid out first. Nothing when they are hidden; they are made as they are shown.
    /// </summary>
    private void MakeDivisionTilesNow()
    {
        if (!DivisionCardsScroller.IsVisible || DivisionCardsContent.Content is not StackPanel cards) return;
        DivisionCardsScroller.UpdateLayout();
        DivisionCards.MakeTilesInView(cards, DivisionCardsScroller);
        divisionTilesKept.Follow();
    }

    /// <summary>
    /// Makes the tiles in sight once the cards are laid out: a scroll is not always there to do it, as when the cards
    /// were drawn while the tab was hidden, and the tiles were left empty places but the first.
    /// </summary>
    private void MakeDivisionTilesSoon() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (DivisionCardsContent.Content is StackPanel cards) DivisionCards.MakeTilesInView(cards, DivisionCardsScroller);
        divisionTilesKept.Follow();
    });

    /// <summary>Keeps the battlegroup's tiles in sight as pictures, once they are laid out.</summary>
    private void KeepBattlegroupTilesSoon() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, battlegroupTilesKept.Follow);

    /// <summary>The phase chosen above a Steel Division 2 division's cards, 0 to 2 for A to C; -1 for every phase.</summary>
    private int divisionPhase = -1;

    /// <summary>A phase chosen above the cards: they show their units in it.</summary>
    private void PhaseChosen(int phase)
    {
        divisionPhase = phase;
        ShowDivisionCards();
    }

    /// <summary>The width a division's cards have across, beside the scrollbar, in their own units: less when zoomed in.</summary>
    private double DivisionCardsRoom() => RoomIn(DivisionCardsScroller);

    /// <summary>
    /// The view was resized: a division's cards are laid out again at once when a different number fits across, the
    /// tiles kept and only the number across changed (see <see cref="ShowDivisionColumns"/>).
    /// </summary>
    private void DivisionCardsResized(object sender, SizeChangedEventArgs e)
    {
        // while the window or a pane is resized, the tiles keep their width until the mouse pauses (see HoldCards)
        if (!ShowsDivisionUnits || view != UnitView.Cards || drawIsWaiting || Controls.LayoutDrag.IsUnderWay) return;
        if (CardRowView.ColumnsFor(DivisionCardsRoom()) == divisionCardColumns) return;
        if (e.PreviousSize.Width == 0) ShowDivisionCards();
        else ShowDivisionColumns();
    }

    /// <summary>
    /// A division's cards with as many tiles across as now fit, the tiles kept as they are: they follow a drag of the
    /// panes beside them at once, rather than stretching out of shape until it pauses.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: making a big division's tiles again took most of a second (144 units); changing how many sit
    /// across only lays them out again. Keep it that way when tidying.
    /// </remarks>
    private void ShowDivisionColumns()
    {
        divisionCardColumns = CardRowView.ColumnsFor(DivisionCardsRoom());
        if (DivisionCardsContent.Content is StackPanel cards) DivisionCards.SetColumns(cards, divisionCardColumns);
    }

    /// <summary>A category's heading clicked: its tiles fold away or come back. Of several selected, those folded away are let go of, as those a filter hides are.</summary>
    private void CategoryFoldClicked(string factory)
    {
        if (RulesPage.IsForEveryFolder)
        {
            FoldAllCards(!foldedCategories.Contains(factory));
            return;
        }
        if (!foldedCategories.Remove(factory)) foldedCategories.Add(factory);
        ShowDivisionCards();
        selection.KeepOnly(UnitsInOrder());
    }

    // ---- the Division pane ----

    /// <summary>The Division pane: what belongs to the whole division; on the Divisions sub-tab only.</summary>
    /// <param name="mayKeep">Whether the pane may be left as it was drawn, when nothing it shows changed since (a sub-tab switch).</param>
    private void ShowDivisionPane(bool mayKeep = false)
    {
        bool hasDivision = ShowsDivisionUnits && loaded is not null;
        ShowPanesSplit(hasDivision);
        ShowPaneButtons();
        if (!hasDivision) return;
        DrawnFor now = DrawnForNow();
        if (IsDrawnFor(divisionPaneDrawnFor, now, mayKeep)) return;
        // Tuned for speed: no filter changes the pane (see ShowFiltered)
        if (StillRightAfterFilter(ref divisionPaneDrawnFor, now)) return;
        divisionPaneDrawnFor = now;
        DivisionPaneContent.Content = DivisionPane.Build(chosenDivision!, unitsByDescriptor, Game, this);
        ShowModNote(EntryShown(chosenDivision!.Descriptor));
    }

    /// <summary>
    /// At the Division pane's foot, what the open mod does to the division (new in it, changed, or taken out of the
    /// game's list), its tooltip saying what that means; nothing for a division as the game has it.
    /// </summary>
    private void ShowModNote(ModDivision? inMod)
    {
        ModNote.Visibility = inMod is null ? Visibility.Collapsed : Visibility.Visible;
        if (inMod is null) return;
        string mod = OpenMod.Name;
        (ModNote.Text, ModNote.ToolTip) = inMod switch
        {
            { IsNew: true } => (Texts.Get("Divisions.Pane.NewInMod", ("mod", mod)), Texts.Get("Divisions.Pane.NewInMod.Tip", ("mod", mod), ("division", StartingName(inMod)))),
            { IsRemoved: true } => (Texts.Get("Divisions.Pane.RemovedInMod", ("mod", mod)), Texts.Get("Divisions.Pane.RemovedInMod.Tip", ("mod", mod))),
            _ => (Texts.Get("Divisions.Pane.ChangedInMod", ("mod", mod)), Texts.Get("Divisions.Pane.ChangedInMod.Tip", ("mod", mod))),
        };
    }

    /// <summary>The name of the game division a new division starts from.</summary>
    private string StartingName(ModDivision division) =>
        GameDivisions.FirstOrDefault(each => each.Descriptor == division.StartsFrom)?.Name ?? division.StartsFrom;

    // ---- the bars that share the room: the nations and the divisions, the Unit and Division panes ----

    /// <summary>The nations list's share of the left column's height; null for half.</summary>
    private double? listsShare;

    /// <summary>
    /// The Unit pane's width in pixels, as last dragged; null for half the panes' room. The Division pane at its left
    /// has the rest, so dragging the bar at the Division pane's left (the panes' own bar) changes the Division pane
    /// only, and the list gives or takes the room; the bar between the two panes shares the width between them.
    /// </summary>
    private double? unitPaneWidth;

    /// <summary>
    /// The Division pane's width in pixels beside the Unit pane, as last left; null for the Unit pane's width. When the
    /// Division pane comes back, the panes widen by this much, taking the room from the cards.
    /// </summary>
    private double? divisionPaneWidth;

    /// <summary>Whether both panes showed last time they were laid out, so the Division pane's coming back is seen.</summary>
    private bool showedBothPanes;

    /// <summary>The narrowest each pane is made while both show, so its boxes keep their room.</summary>
    private const double UnitPaneLeast = 200, DivisionPaneLeast = 240;

    /// <summary>The two bars: dragged, they share the room; double-clicked, evenly again; let go, the share is kept.</summary>
    private void PrepareSplits()
    {
        listsShare = (double?)AppData.Current.State["sizes"]?["unitsListsSplit"];
        unitPaneWidth = (double?)AppData.Current.State["sizes"]?["unitsUnitPaneWidth"];
        divisionPaneWidth = (double?)AppData.Current.State["sizes"]?["unitsDivisionPaneWidth"];
        ListsSplit.Moved += y =>
        {
            double height = ListsBox.ActualHeight - 9;
            if (height < 200) return;
            listsShare = Math.Clamp(Math.Round((y - 4) / height * 1000) / 1000, 0.15, 0.85);
            ShowListsSplit();
        };
        ListsSplit.Reset += () => { listsShare = null; ShowListsSplit(); };
        ListsSplit.Settled += () => FilesPage.RememberSize("unitsListsSplit", listsShare);
        PanesSplit.Moved += x =>
        {
            if (PanesBox.ActualWidth - 9 < UnitPaneLeast + DivisionPaneLeast) return;
            // the Division pane is at the left, so the Unit pane has the room right of the mouse; kept at the width it
            // shows: dragged past a pane's least width, the bar stops, and the mouse's place was kept, so the Unit pane
            // came back that much wider after a sub-tab change (a quick or remote mouse overshoots easily)
            unitPaneWidth = Math.Round(Math.Clamp(PanesBox.ActualWidth - x - 5, UnitPaneLeast, Math.Max(UnitPaneLeast, PanesBox.ActualWidth - 9 - DivisionPaneLeast)));
            ShowPanesSplit(ShowsDivisionUnits);
        };
        PanesSplit.Reset += () => { unitPaneWidth = null; ShowPanesSplit(ShowsDivisionUnits); };
        PanesSplit.Settled += () =>
        {
            FilesPage.RememberSize("unitsUnitPaneWidth", unitPaneWidth);
            KeepDivisionPaneWidth();
        };
        Panes.Resized += KeepUnitPaneWidth;
        ShowListsSplit();
        ShowPanesSplit(hasDivision: false);
    }

    /// <summary>The nations' and divisions' heights: shares of the room in whole thousandths.</summary>
    private void ShowListsSplit()
    {
        DivisionsRow.MinHeight = 90;
        int share = listsShare is double s && s > 0 && s < 1 ? (int)Math.Round(s * 1000) : 500;
        NationsRow.Height = new GridLength(share, GridUnitType.Star);
        DivisionsRow.Height = new GridLength(1000 - share, GridUnitType.Star);
    }

    /// <summary>
    /// The Unit and Division panes' widths: the Unit pane at its own width, the Division pane the rest. A pane folded
    /// away by its button, or the Division pane without a division chosen, is hidden with the bar, and the other keeps
    /// its width: the hidden pane's room goes to the cards, and a division chosen takes its room from them.
    /// </summary>
    private void ShowPanesSplit(bool hasDivision)
    {
        bool showsUnit = paneButtons.RightShows || !hasDivision;
        bool showsDivision = hasDivision && paneButtons.LeftShows;
        bool showsBoth = showsUnit && showsDivision;
        UnitPaneBox.Visibility = showsUnit ? Visibility.Visible : Visibility.Collapsed;
        DivisionPaneBox.Visibility = showsDivision ? Visibility.Visible : Visibility.Collapsed;
        PanesSplit.Visibility = showsBoth ? Visibility.Visible : Visibility.Collapsed;
        PanesSplitColumn.Width = new GridLength(showsBoth ? 9 : 0);
        DivisionPaneColumn.Width = showsDivision ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        // beside, the panes' whole width is the panes' own, part of it shown when one is hidden; below, they have the
        // window's width
        double whole = Panes.WholeSecondWidth > 0 ? Panes.WholeSecondWidth : PanesBox.ActualWidth;
        bool divisionComesBack = showsBoth && !showedBothPanes;
        showedBothPanes = showsBoth;
        if (showsBoth) Panes.SecondPart = 1;
        if (divisionComesBack && Panes.WholeSecondWidth > 0)
        {
            // the Unit pane keeps the width it had alone, and the Division pane's room comes from the cards
            double unitAlone = UnitPaneAloneIn(whole);
            Panes.SetWholeSecondWidth(unitAlone + 9 + (divisionPaneWidth ?? unitAlone));
            whole = Panes.WholeSecondWidth;
        }
        if (!showsBoth) ShowOnePane(showsUnit, whole);
        ShowUnitPaneWidth(showsBoth);
        ShowLeastPaneWidths();
    }

    /// <summary>
    /// The Unit pane's width when the panes have this much room together: as dragged, or half; with both showing,
    /// never so wide or narrow that a pane loses its least width.
    /// </summary>
    private double UnitPaneWidthIn(double whole)
    {
        double wanted = unitPaneWidth ?? (whole - 9) / 2;
        double widest = Math.Max(UnitPaneLeast, whole - 9 - DivisionPaneLeast);
        return Math.Clamp(wanted, UnitPaneLeast, widest);
    }

    /// <summary>One pane alone shows its own part of the panes' whole width: the Unit pane its width alone, the Division pane the rest.</summary>
    private void ShowOnePane(bool showsUnit, double whole)
    {
        if (whole <= 0) Panes.SecondPart = 0.5;
        else if (showsUnit) Panes.SecondPart = UnitPaneAloneIn(whole) / whole;
        else Panes.SecondPart = (whole - UnitPaneWidthIn(whole) - 9) / whole;
    }

    /// <summary>The Unit pane's width when it shows alone: as dragged, or half the panes' whole width, at least 300 until it is dragged; never narrower than its least.</summary>
    private double UnitPaneAloneIn(double whole) => Math.Max(UnitPaneLeast, unitPaneWidth ?? Math.Max(300, (whole - 9) / 2));

    /// <summary>With both panes showing, the Division pane's width is kept, for when it comes back after being hidden.</summary>
    private void KeepDivisionPaneWidth()
    {
        // the last step of the drag laid out first: a mouse let go at once after its last move (a remote desktop's)
        // read the width from a step before
        PanesBox.UpdateLayout();
        if (UnitPaneBox.Visibility != Visibility.Visible || DivisionPaneBox.Visibility != Visibility.Visible || DivisionPaneBox.ActualWidth <= 0) return;
        divisionPaneWidth = Math.Round(DivisionPaneBox.ActualWidth);
        FilesPage.RememberSize("unitsDivisionPaneWidth", divisionPaneWidth);
    }

    /// <summary>The Unit pane's column: its own width beside the Division pane; alone, all the room the panes have.</summary>
    private void ShowUnitPaneWidth(bool showsBoth)
    {
        bool showsUnit = UnitPaneBox.Visibility == Visibility.Visible;
        if (!showsUnit) UnitPaneColumn.Width = new GridLength(0);
        else if (!showsBoth) UnitPaneColumn.Width = new GridLength(1, GridUnitType.Star);
        else UnitPaneColumn.Width = new GridLength(UnitPaneWidthIn(PanesBox.ActualWidth > 0 ? PanesBox.ActualWidth : Panes.WholeSecondWidth));
    }

    /// <summary>
    /// The panes' bar was let go: with the Unit pane alone, the width it was dragged to is its own from now on; with
    /// both showing, the Division pane took the change, so nothing is kept.
    /// </summary>
    private void KeepUnitPaneWidth()
    {
        KeepDivisionPaneWidth();
        if (UnitPaneBox.Visibility != Visibility.Visible || DivisionPaneBox.Visibility == Visibility.Visible) return;
        double unit = Math.Round(UnitPaneBox.ActualWidth);
        unitPaneWidth = unit;
        FilesPage.RememberSize("unitsUnitPaneWidth", unitPaneWidth);
        // the panes' whole width is the Unit pane's, the bar's and the Division pane's own: dragged alone, the Unit pane
        // made the whole grow or shrink in step, and the Division pane came back on the Divisions sub-tab wider or
        // narrower than it was left (a whole of 3,162 pixels in a window 2,558 wide)
        Panes.SetWholeSecondWidth(unit + 9 + (divisionPaneWidth ?? unit));
        ShowPanesSplit(ShowsDivisionUnits);
    }

    /// <summary>
    /// The panes' room changed (their bar dragged, the window resized): the Division pane takes the change, the Unit
    /// pane keeping its width as long as the Division pane keeps its least width.
    /// </summary>
    private void PanesBoxResized(object sender, SizeChangedEventArgs e)
    {
        ShowUnitPaneWidth(UnitPaneBox.Visibility == Visibility.Visible && DivisionPaneBox.Visibility == Visibility.Visible);
        ShowLeastPaneWidths();
    }

    /// <summary>A hidden pane needs no room; with both showing, each keeps up to 30% of the width for its boxes.</summary>
    private void ShowLeastPaneWidths()
    {
        double width = PanesBox.ActualWidth;
        UnitPaneColumn.MinWidth = UnitPaneBox.Visibility == Visibility.Visible ? Math.Min(200, 0.3 * width) : 0;
        DivisionPaneColumn.MinWidth = DivisionPaneBox.Visibility == Visibility.Visible ? Math.Min(240, 0.3 * width) : 0;
    }

    /// <summary>
    /// Units by descriptor, the first of each: a mod source can declare a unit twice, and a dictionary made with
    /// ToDictionary threw then, on every division shown.
    /// </summary>
    private static Dictionary<string, Unit> ByDescriptor(IEnumerable<Unit> units)
    {
        var byDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in units) byDescriptor.TryAdd(unit.Descriptor, unit);
        return byDescriptor;
    }
}
