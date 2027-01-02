using System.Windows;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Armory's sub-tabs: Units (every unit of the source), Divisions (a division's units, card slots and details),
/// Battlegroups (a division's Official Battlegroup) and Weapons (every weapon the units carry). Units, Divisions and
/// Battlegroups share the division list and the division chosen in it; on Units, a division chosen narrows the units
/// to its own, and ✕ shows every unit again.
/// </summary>
public partial class UnitsPage
{
    /// <summary>The sub-tab shown.</summary>
    private ArmoryPart part = ArmoryPart.Units;

    /// <summary>The sub-tab shown, for the tutorial.</summary>
    internal ArmoryPart Part => part;

    /// <summary>The name of the sub-tab shown, as its button says it, for the usage readout's slow moments.</summary>
    internal string ShownPartName => (part switch
    {
        ArmoryPart.Divisions => DivisionsPartButton,
        ArmoryPart.Battlegroups => BattlegroupsPartButton,
        ArmoryPart.Weapons => WeaponsPartButton,
        _ => UnitsPartButton,
    }).Content as string ?? "";

    /// <summary>Whether the centre shows a division's units: the Divisions sub-tab, with a division chosen.</summary>
    private bool ShowsDivisionUnits => part == ArmoryPart.Divisions && chosenDivision is not null;

    /// <summary>Whether the Units sub-tab shows only a division's units: one is chosen in its division list.</summary>
    private bool UnitsShowOneDivision => part == ArmoryPart.Units && chosenDivision is not null;

    /// <summary>Whether the centre shows a division's Official Battlegroup: the Battlegroups sub-tab, with a division chosen.</summary>
    private bool ShowsBattlegroup => part == ArmoryPart.Battlegroups && chosenDivision is not null;

    /// <summary>The sub-tab shown last time; Units the first time.</summary>
    private void PrepareParts()
    {
        part = Enum.TryParse((string?)AppData.Current.State["armoryPart"], out ArmoryPart remembered) ? remembered : ArmoryPart.Units;
        BattlegroupScroller.SizeChanged += BattlegroupResized;
        HoldCardsDuringResizes();
        // Tab reaches the weapon's name in the heading, Enter or Space follows it as a click does
        Units.KeyPick.Make(UsedWeaponName, ShowUsedWeapon);
        ShowPartButtons();
    }

    private void PartClicked(object sender, RoutedEventArgs e)
    {
        ArmoryPart clicked = sender == DivisionsPartButton ? ArmoryPart.Divisions
            : sender == BattlegroupsPartButton ? ArmoryPart.Battlegroups
            : sender == WeaponsPartButton ? ArmoryPart.Weapons
            : ArmoryPart.Units;
        ShowPart(clicked);
    }

    /// <summary>
    /// Shows a sub-tab, remembered for next time. Units shows every unit; Divisions and Battlegroups the division chosen
    /// last, or the first listed when none was; Weapons every weapon, in the units' place.
    /// </summary>
    private void ShowPart(ArmoryPart shown)
    {
        part = shown;
        AppData.Current.State["armoryPart"] = shown.ToString();
        AppData.Current.SaveState();
        if (shown == ArmoryPart.Weapons)
        {
            ShowPartButtons();
            ShowWeapons();
            return;
        }
        if (shown == ArmoryPart.Units) chosenDivision = null;
        else if (chosenDivision is null)
        {
            string? remembered = (string?)AppData.Current.State["division"];
            chosenDivision = divisions.FirstOrDefault(division => division.Descriptor == remembered) ?? FirstListedDivision();
            filter.Factory = "";
        }
        ShowPartButtons();
        ShowAll(onlyPartChanged: true);
    }

    /// <summary>
    /// The division Divisions and Battlegroups show when none is chosen (the one chosen was deleted, or none was ever
    /// chosen): the first one the list shows; null when there is none.
    /// </summary>
    private Division? FirstListedDivision() =>
        divisions.Where(filter.Passes).OrderBy(division => IsNewInMod(division) ? 0 : 1).FirstOrDefault()
        ?? divisions.FirstOrDefault();

    /// <summary>Divisions and Battlegroups always show a division: one chosen anew when the one shown went.</summary>
    private void KeepADivisionChosen()
    {
        if (part is ArmoryPart.Divisions or ArmoryPart.Battlegroups && chosenDivision is null) chosenDivision = FirstListedDivision();
    }

    /// <summary>
    /// The sub-tab shown stays pressed; the left column has the division list on Units, Divisions and Battlegroups,
    /// the "in a division" filter on Units only (a division's units are all in one), and "Only modded units" on all but Battlegroups.
    /// </summary>
    private void ShowPartButtons()
    {
        UnitsPartButton.IsChecked = part == ArmoryPart.Units;
        DivisionsPartButton.IsChecked = part == ArmoryPart.Divisions;
        BattlegroupsPartButton.IsChecked = part == ArmoryPart.Battlegroups;
        // off, its name dimmed, for a game with no battlegroups in its files (Steel Division 2), the reason as its tooltip
        BattlegroupsPartButton.IsEnabled = Game.HasBattlegroups;
        Controls.OffReason.SetText(BattlegroupsPartButton, Game.HasBattlegroups ? null : Text.Texts.Get("Divisions.Battlegroup.NotForThisGame", ("game", Game.Name)));
        WeaponsPartButton.IsChecked = part == ArmoryPart.Weapons;
        // the Weapons sub-tab has a left column and a pane of its own, in the units' place
        UnitsView.Visibility = part == ArmoryPart.Weapons ? Visibility.Collapsed : Visibility.Visible;
        WeaponsView.Visibility = part == ArmoryPart.Weapons ? Visibility.Visible : Visibility.Collapsed;
        OnlyInDivision.Visibility = part == ArmoryPart.Units ? Visibility.Visible : Visibility.Collapsed;
        // a battlegroup shows its cards whatever the filters
        OnlyModded.Visibility = part == ArmoryPart.Battlegroups ? Visibility.Collapsed : Visibility.Visible;
        // "+" makes a new division from any sub-tab that shows the division list, beside the generator's ⚙; the new
        // division is then shown on Divisions (or Battlegroups, when that is open)
        NewDivisionButton.Visibility = Visibility.Visible;
        ShowListsSplit();
    }

    /// <summary>A division is chosen from elsewhere (a link, a new division): the Divisions sub-tab shows it, unless Battlegroups does.</summary>
    private void ShowPartForDivision(Division? division)
    {
        ArmoryPart wanted = division is null ? ArmoryPart.Units : part == ArmoryPart.Battlegroups ? ArmoryPart.Battlegroups : ArmoryPart.Divisions;
        if (wanted == part) return;
        part = wanted;
        AppData.Current.State["armoryPart"] = wanted.ToString();
        ShowPartButtons();
    }

    // ---- the links between the sub-tabs ----

    /// <summary>The Unit pane's divisions are links on this tab.</summary>
    public bool CanShowDivisions => true;

    /// <summary>
    /// The divisions each unit is in, as the Divisions sub-tab shows them: with the open mod's when Show Mods' Changes
    /// is on, else the source's. Generated decks (every unit of a side) and the divisions offering a unit only as a
    /// transport are kept apart. Tuned for speed: worked out once for each list of divisions shown, not on every pane
    /// draw or filter pass (the divisions are a new list whenever the mod or the switch changes them).
    /// </summary>
    private sealed record UnitDivisions(
        Dictionary<string, List<string>> Cards,
        Dictionary<string, List<string>> Generated,
        Dictionary<string, List<(string Division, List<string> Carries)>> Transports,
        HashSet<string> InADivision,
        Dictionary<string, List<string>> InTheGame);

    /// <summary>More units than any division of the games has: a deck made of every unit.</summary>
    private const int EveryUnitDeckSize = 100;

    /// <summary>Fewest units of a nation for a deck holding all of them to count as made of every unit: a real division never holds a whole nation's.</summary>
    private const int EveryUnitOfANation = 20;

    private (List<Division> From, UnitDivisions Made)? unitDivisions;

    private UnitDivisions DivisionsOfUnits()
    {
        if (unitDivisions is { } kept && (ReferenceEquals(kept.From, divisions) || onlyCardsChange))
        {
            // a battlegroup's cards change no division's units
            unitDivisions = (divisions, kept.Made);
            return kept.Made;
        }
        var generatedNames = new HashSet<string>(StringComparer.Ordinal);
        if (ShowsOpenMod)
            foreach (Data.Divisions.ModDivision deck in OpenMod.Divisions.Where(each => each.Generation is not null && !each.IsRemoved))
                if (divisions.FirstOrDefault(each => each.Descriptor == deck.Descriptor) is Division division) generatedNames.Add(division.Name);
        // a mod's deck of every unit made outside the app: more units than any division has, or every unit of a nation
        var unitsOfNation = new Dictionary<string, int>(StringComparer.Ordinal);
        var nationOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Data.Units.Unit unit in loaded?.Catalog.Units ?? [])
        {
            unitsOfNation[unit.Nation] = unitsOfNation.GetValueOrDefault(unit.Nation) + 1;
            nationOf[unit.Descriptor] = unit.Nation;
        }
        foreach (Division division in divisions.Where(each => each.IsForMultiplayer))
        {
            if (division.Units.Count > EveryUnitDeckSize) { generatedNames.Add(division.Name); continue; }
            var held = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string unit in division.Units.Select(each => each.Unit).Distinct())
                if (nationOf.GetValueOrDefault(unit) is string nation) held[nation] = held.GetValueOrDefault(nation) + 1;
            if (held.Any(each => each.Value >= EveryUnitOfANation && each.Value == unitsOfNation[each.Key])) generatedNames.Add(division.Name);
        }
        List<Division> real = [.. divisions.Where(each => !generatedNames.Contains(each.Name))];
        Dictionary<string, List<string>> cards = Data.Units.UnitReader.DivisionsOfEachUnit(real);
        Dictionary<string, List<string>> generated = Data.Units.UnitReader.DivisionsOfEachUnit(divisions.Where(each => generatedNames.Contains(each.Name)));
        Dictionary<string, List<(string Division, List<string> Carries)>> transports = Data.Units.UnitReader.TransportDivisionsOfEachUnit(real);
        var inADivision = new HashSet<string>(cards.Keys, StringComparer.Ordinal);
        inADivision.UnionWith(transports.Keys);
        var made = new UnitDivisions(cards, generated, transports, inADivision, Data.Units.UnitReader.DivisionsOfEachUnit(GameDivisions));
        unitDivisions = (divisions, made);
        return made;
    }

    /// <summary>The units counted as in a division by the "In a division" filter: a card in one, or a transport offered in one.</summary>
    private IReadOnlySet<string> UnitsInADivision() => DivisionsOfUnits().InADivision;

    public IReadOnlyList<string> DivisionsOf(Data.Units.Unit unit) => DivisionsOfUnits().Cards.GetValueOrDefault(unit.Descriptor) ?? [];

    public IReadOnlyList<string> GeneratedDecksOf(Data.Units.Unit unit) => DivisionsOfUnits().Generated.GetValueOrDefault(unit.Descriptor) ?? [];

    public IReadOnlyList<(string Division, IReadOnlyList<string> Carries)> TransportDivisionsOf(Data.Units.Unit unit) =>
        [.. (DivisionsOfUnits().Transports.GetValueOrDefault(unit.Descriptor) ?? []).Select(each =>
            (each.Division, (IReadOnlyList<string>)[.. each.Carries.Select(carried => unitsByDescriptor.GetValueOrDefault(carried)?.Name ?? carried)]))];

    public IReadOnlyDictionary<string, string> DivisionsByMod(Data.Units.Unit unit)
    {
        var added = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!ArmoryShowsModChanges || gameUnits is null) return added;
        List<string> game = DivisionsOfUnits().InTheGame.GetValueOrDefault(unit.Descriptor) ?? [];
        string tip = Text.Texts.Get("Units.Pane.Division.ByMod.Tip");
        foreach (string name in DivisionsOf(unit))
            if (!game.Contains(name)) added[name] = tip;
        return added;
    }

    /// <summary>
    /// A division named in the Unit pane is clicked: it is shown on the Divisions sub-tab. The pane names it as the
    /// source's files do, so a division the open mod renamed is found by the name it had.
    /// </summary>
    public void ShowDivisionCalled(string name)
    {
        string? descriptor = DivisionsBeforeArmoryChanges.FirstOrDefault(each => each.Name == name)?.Descriptor;
        Division? division = divisions.FirstOrDefault(each => each.Name == name) ?? divisions.FirstOrDefault(each => each.Descriptor == descriptor);
        if (division is null) return;
        part = ArmoryPart.Divisions;
        ChooseDivision(division);
        // chosen already, ChooseDivision did nothing: the sub-tab is shown all the same
        AppData.Current.State["armoryPart"] = part.ToString();
        ShowPartButtons();
        ShowAll();
    }

    /// <summary>The chosen division's Official Battlegroup, from the Division pane: shown on the Battlegroups sub-tab.</summary>
    public void ShowBattlegroup() => ShowPart(ArmoryPart.Battlegroups);

    /// <summary>The battlegroup's division, from its heading: shown on the Divisions sub-tab.</summary>
    private void ShowDivisionOfBattlegroup() => ShowPart(ArmoryPart.Divisions);

    /// <summary>
    /// Show in Units, from the Unit pane: the Units sub-tab, on the unit's type, the unit still selected. A filter that
    /// hides it (the search, a nation, a role) is left as it is: the user set it. A weapon it does not carry lets go,
    /// as that filter may have been set long before, on another sub-tab.
    /// </summary>
    public void ShowInUnits(Data.Units.Unit unit)
    {
        if (usedWeapon is not null && unit.Weapons.All(weapon => weapon.Ammunition != usedWeapon))
        {
            LetGoOfUsedWeapon();
            ShownThingsChanged();
        }
        // another type tab: the views kept for a sub-tab switch alone were drawn for the type shown before, so they are
        // drawn again (a new helicopter would otherwise be selected while the Tanks tab still shows)
        if (filter.Factory != unit.Factory) ShownThingsChanged();
        filter.Factory = unit.Factory;
        ShowPart(ArmoryPart.Units);
        selection.Selected = unit;
    }

    /// <summary>A weapon, by its descriptor, shown selected on the Weapons sub-tab, as Show in Armory from the Rules tab asks.</summary>
    private void ShowWeapon(string descriptor)
    {
        WeaponsView.SelectWhenShown(descriptor);
        ShowPart(ArmoryPart.Weapons);
    }

    /// <inheritdoc/>
    public bool CanShowWeaponInArmory(string ammunition) => loaded?.Catalog.Weapons?.Any(weapon => weapon.Descriptor == ammunition) == true;

    /// <inheritdoc/>
    public void ShowWeaponInArmory(string ammunition)
    {
        if (!CanShowWeaponInArmory(ammunition)) return;
        ShowPart(ArmoryPart.Weapons);
        WeaponsView.Reveal(ammunition);
    }

    /// <summary>Whether the Unit pane offers Show in Units: on Divisions and Battlegroups.</summary>
    public bool OffersShowInUnits => part != ArmoryPart.Units;
}
