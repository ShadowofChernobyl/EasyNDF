using EasyNdf.App.Mods;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// The check Run export makes of the divisions and units of the mods that are on before writing them: what the game may
/// refuse, or players may not expect, said before the export rather than found in the game.
/// </summary>
public partial class UnitsPage
{
    /// <summary>What may not work in the game in what one mod changes, one line each.</summary>
    /// <param name="Mod">The mod's name.</param>
    /// <param name="Warnings">Its warnings, those that stop the export first.</param>
    public sealed record ModWarnings(string Mod, WarningTexts Warnings);

    /// <summary>One mod's warnings, and which of them stop the export, as WARNO makes no mod with them or closes on it: those are errors, shown in red.</summary>
    public sealed class WarningTexts : List<string>
    {
        private readonly HashSet<string> stops = new(StringComparer.Ordinal);

        /// <summary>Whether any stops the export.</summary>
        public bool AnyStops => stops.Count > 0;

        /// <summary>Adds one that stops the export, after those before it that do.</summary>
        public void AddStop(string text)
        {
            Insert(this.Count(Stops), text);
            stops.Add(text);
        }

        /// <summary>Whether a warning stops the export.</summary>
        public bool Stops(string text) => stops.Contains(text);
    }

    /// <summary>
    /// What may not work in the game in the divisions and units the mods that are on change or add, by mod in the Mods
    /// tab's order; only mods with warnings. The divisions are checked as all those mods leave them, one after the other,
    /// as an export writes them, and a division's warnings go to the last mod that changes it. None when nothing is
    /// wrong, or when the Armory has not read the game's divisions (then nothing can be checked).
    /// </summary>
    public List<ModWarnings> DivisionWarnings()
    {
        if (GameDivisions.Count == 0 || loaded is null) return [];
        IReadOnlyList<Mod> mods = ModStack.RunningFor(Game);
        IReadOnlyList<Division> divisions = DivisionsBeforeArmoryChanges;
        // what rules for every division do to a copy is known for the open mod's alone
        foreach (Mod mod in mods) divisions = DivisionChanges.Apply(divisions, mod, Rosters, GameDivisions, ReferenceEquals(mod, OpenMod) ? DivisionCopies : null);
        // the divisions read already hold what the other mods' Armory changes made, so a new division is there twice: once each
        divisions = [.. divisions.GroupBy(division => division.Descriptor, StringComparer.Ordinal).Select(same => same.Last())
            .Select(division => AsReadWhenOfOtherMods(division, mods))
            // with the cost rows the export gives them for the tabs the mods bring in
            .Select(division => TabChangeRules.WithRows(division, mods.SelectMany(mod => mod.Tabs), unit => unitsByDescriptor.GetValueOrDefault(unit)?.Factory))];
        var lastToChange = new Dictionary<string, Mod>(StringComparer.Ordinal);
        foreach (Mod mod in mods)
            foreach (ModDivision entry in mod.Divisions.Where(entry => !entry.IsRemoved)) lastToChange[entry.Descriptor] = mod;
        var found = new List<ModWarnings>();
        var battlegroupsChecked = new HashSet<string>(lastToChange.Keys, StringComparer.Ordinal);
        foreach (Mod mod in mods)
        {
            var warnings = new WarningTexts();
            var notAccepted = new Dictionary<(string Unit, string Transport), List<string>>();
            WarnAboutArmor(mod, warnings);
            WarnAboutDeletedSpecialties(mod, warnings);
            foreach (Division division in divisions.Where(division => ReferenceEquals(lastToChange.GetValueOrDefault(division.Descriptor), mod)))
            {
                if (division.EmblemTexture == "" && division.EmblemFile is null)
                    warnings.Add(Texts.Get("Divisions.Check.NoEmblem", ("division", division.Name)));
                WarnAboutDlc(mod, division, warnings);
                WarnAboutCommandUnits(division, warnings);
                WarnAboutTexts(mod, division, warnings);
                WarnAboutCards(division, warnings);
                WarnAboutBattlegroup(division, warnings);
                WarnAboutLostStandouts(mod, division, warnings);
                bool generated = DivisionChanges.EntryOf(mod, division.Descriptor) is { IsGenerated: true };
                foreach (DivisionUnit rule in UnitsSetByHand(mod, division)) WarnAboutTransports(division, rule, warnings, generated ? null : notAccepted);
                WarnAboutUnitsOfModsOff(mod, division, mods, warnings);
            }
            WarnAboutTransportsNotAccepted(notAccepted, warnings);
            // a unit given another type takes that type's card slots in every division's battlegroup it is in, those no
            // mod changes too
            HashSet<string> retyped = [.. mod.UnitEdits.Where(edit => edit.Factory is not null).Select(edit => edit.Descriptor)];
            if (retyped.Count > 0)
                foreach (Division division in divisions.Where(division => division.IsForMultiplayer
                             && division.Battlegroup?.Cards.Any(card => retyped.Contains(card.Unit)) == true && battlegroupsChecked.Add(division.Descriptor)))
                    WarnAboutBattlegroup(division, warnings);
            if (warnings.Count > 0) found.Add(new ModWarnings(mod.Name, warnings));
        }
        return found;
    }

    /// <summary>
    /// A division that other mods change and the open one does not, with the units, costs and battlegroup those mods' rules
    /// gave it as they ran one after the other, rules for every division too, once they are read: what the export writes.
    /// Worked out again from the mod's Armory changes alone it was checked with numbers it does not have.
    /// </summary>
    private Division AsReadWhenOfOtherMods(Division division, IReadOnlyList<Mod> mods)
    {
        if (unitsByRules is not ModUnits read || ReferenceEquals(read.Catalog, gameUnits?.Catalog)
            || (mods.Contains(OpenMod) && DivisionChanges.EntryOf(OpenMod, division.Descriptor) is not null)
            || !mods.Any(mod => DivisionChanges.EntryOf(mod, division.Descriptor) is not null)
            || MadeBefore(division.Descriptor) is not Division made) return division;
        return division with { Units = made.Units, Costs = made.Costs, Battlegroup = made.Battlegroup ?? division.Battlegroup };
    }

    /// <summary>
    /// A generated division's standout unit that its generation no longer puts in it: GenerateMod stops on it. An
    /// ordinary division's go with the unit (<see cref="ModDivision.Apply"/>); a generated one's units are made only by
    /// the export, after its rules.
    /// </summary>
    private void WarnAboutLostStandouts(Mod mod, Division division, WarningTexts warnings)
    {
        if (DivisionChanges.EntryOf(mod, division.Descriptor) is not { IsGenerated: true, StandoutUnits: { } chosen }) return;
        foreach (string unit in chosen.Except(division.StandoutUnits))
            warnings.AddStop(Texts.Get("Divisions.Check.LostStandout", ("division", division.Name), ("unit", unitsByDescriptor.GetValueOrDefault(unit)?.Name ?? unit)));
    }

    /// <summary>
    /// A unit the mod put in the division that another mod makes in the Armory, while that mod is off: the division
    /// names a unit nothing makes, and mod generation stops on it.
    /// </summary>
    private void WarnAboutUnitsOfModsOff(Mod mod, Division division, IReadOnlyList<Mod> running, WarningTexts warnings)
    {
        if (DivisionChanges.EntryOf(mod, division.Descriptor) is not ModDivision entry) return;
        foreach (string unit in entry.Added.Select(rule => rule.Unit).Distinct(StringComparer.Ordinal))
        {
            if (GameUnits.Any(game => game.Descriptor == unit) || running.Any(other => other.Units.Any(made => made.Descriptor == unit))) continue;
            if (ModStack.Ordered.FirstOrDefault(other => !running.Contains(other) && other.Units.Any(made => made.Descriptor == unit)) is not Mod maker) continue;
            string name = maker.Units.First(made => made.Descriptor == unit).Name;
            warnings.AddStop(Texts.Get("Divisions.Check.UnitOfModOff", ("division", division.Name), ("unit", name), ("mod", maker.Name)));
        }
    }

    /// <summary>
    /// A game specialty the mod deletes that units still have, the game's or a mod's: WARNO closes with "Specialty …
    /// not defined in TUnitSpecialtiesContainer" when its Armory is opened (battles and generation go on without it).
    /// </summary>
    private void WarnAboutDeletedSpecialties(Mod mod, WarningTexts warnings)
    {
        foreach (ModSpecialty specialty in mod.Specialties.Where(specialty => specialty.Removed))
        {
            List<string> units = [.. loaded!.Catalog.Units.Where(unit => unit.Specialties.Contains(specialty.Name)).Select(unit => unit.Name)];
            if (units.Count == 0) continue;
            string named = string.Join(", ", units.Take(5)) + (units.Count > 5 ? ", …" : "");
            warnings.AddStop(Texts.Count("Units.Check.DeletedSpecialty", units.Count, ("specialty", specialty.Title), ("units", named)));
        }
    }

    /// <summary>
    /// A unit the mod adds or changes with an armour level its armour family does not have: GenerateMod stops on it
    /// ("Index must be between 1 and 4 for this family").
    /// </summary>
    private void WarnAboutArmor(Mod mod, WarningTexts warnings)
    {
        foreach (ModUnit added in mod.Units)
            if (GameUnits.FirstOrDefault(unit => unit.Descriptor == added.MadeFrom) is Unit madeFrom)
                WarnAboutArmor(added, madeFrom, added.Name, warnings);
        foreach (UnitEdit edit in mod.UnitEdits)
            if (GameUnits.FirstOrDefault(unit => unit.Descriptor == edit.Descriptor) is Unit gameUnit)
                WarnAboutArmor(edit, gameUnit, edit.Name ?? gameUnit.Name, warnings);
    }

    /// <summary>The armour levels a unit is given that its armour families do not have, each as a warning.</summary>
    private void WarnAboutArmor(UnitValues values, Unit unit, string unitName, WarningTexts warnings)
    {
        foreach ((string side, int level, string family) in values.ArmorOutOfRange(unit, gameUnits?.Catalog.ArmorLevels))
        {
            (int lowest, int highest) = ArmorLevels.RangeOf(gameUnits?.Catalog.ArmorLevels, family)!.Value;
            warnings.AddStop(Texts.Get("Units.Check.Armor", ("unit", unitName), ("side", SideName(side)), ("level", level),
                ("family", UnitNames.ArmorFamily(family)), ("lowest", lowest), ("highest", highest)));
        }
    }

    /// <summary>A side's name, as the Unit pane's armour table names it.</summary>
    private static string SideName(string side) => side switch
    {
        "Front" => Texts.Get("Units.Pane.Front"),
        "Sides" => Texts.Get("Units.Pane.Sides"),
        "Rear" => Texts.Get("Units.Pane.Rear"),
        _ => Texts.Get("Units.Pane.Top"),
    };

    /// <summary>
    /// The division's units this mod set by hand: all of them in a division it made or whose units it all gives, but in a
    /// generated division, or one the game or an earlier mod made, only those it adds or changes. A generated division's
    /// own transports follow the rules it was made by (nations in every division and "Everything" divisions take any
    /// side's transports, as a large mod's generator does), which the game accepts though they fall outside the rules a
    /// transport chosen by hand is checked by; a unit the user changed keeps them (a change of its cards keeps its
    /// transports), so there only whether it can be taken at all is checked. The units of another mod's division are
    /// that mod's to get right: one unit added to a division of thousands is checked alone, not with all of them.
    /// </summary>
    private static IEnumerable<DivisionUnit> UnitsSetByHand(Mod mod, Division division)
    {
        ModDivision? entry = DivisionChanges.EntryOf(mod, division.Descriptor);
        if (entry is null || (!entry.IsGenerated && (entry.IsNew || !entry.KeepsUnits))) return division.Units;
        HashSet<string> changed = [.. entry.Added.Select(rule => rule.Unit)];
        return division.Units.Where(rule => changed.Contains(rule.Unit));
    }

    /// <summary>
    /// Units the mod put in a Steel Division 2 DLC division, from before the Armory refused them: the export leaves
    /// them out, as the game stops on a card a mod adds to a DLC division (SteelDivisionDivisions.IsInDlc). Not the
    /// division's own units the mod changes, which it writes.
    /// </summary>
    private void WarnAboutDlc(Mod mod, Division division, WarningTexts warnings)
    {
        if (!SteelDivisionDivisions.IsInDlc(division.Descriptor) || DivisionChanges.EntryOf(mod, division.Descriptor) is not { IsNew: false } entry) return;
        HashSet<string> games = [.. GameDivisions.Where(each => each.Descriptor == division.Descriptor).SelectMany(each => each.Units).Select(unit => unit.Unit)];
        foreach (DivisionUnit rule in entry.Added.Where(rule => !games.Contains(rule.Unit)))
            warnings.Add(Texts.Get("Divisions.Check.DlcUnitLeftOut", ("division", division.Name),
                ("unit", unitsByDescriptor.GetValueOrDefault(rule.Unit)?.Name ?? rule.Unit)));
    }

    /// <summary>A division with no command unit: the game does not accept a deck without one.</summary>
    private void WarnAboutCommandUnits(Division division, WarningTexts warnings)
    {
        bool hasOne = division.Units.Any(rule => unitsByDescriptor.TryGetValue(rule.Unit, out Unit? unit) && unit.IsCommandUnit);
        if (!hasOne) warnings.Add(Texts.Get("Divisions.Check.NoCommandUnit", ("division", division.Name)));
    }

    /// <summary>
    /// An empty summary or history the mod gave the division: a new division's, or a game division's the mod emptied. A
    /// game division's own texts are the game's to give (the app may not have found them in its dictionaries).
    /// </summary>
    private void WarnAboutTexts(Mod mod, Division division, WarningTexts warnings)
    {
        if (DivisionChanges.EntryOf(mod, division.Descriptor) is not ModDivision entry) return;
        if (IsEmpty(entry.IsNew ? division.Summary : entry.Summary))
            warnings.Add(Texts.Get("Divisions.Check.NoSummary", ("division", division.Name)));
        // a generated division's history is left empty unless the user writes one (a large mod's give none): not a slip
        // a game whose divisions have no history (Steel Division 2) is not asked for one
        if (!entry.IsGenerated && DivisionChangeRules.Has(Game, DivisionDetail.History) && IsEmpty(entry.IsNew ? division.History : entry.History))
            warnings.Add(Texts.Get("Divisions.Check.NoHistory", ("division", division.Name)));
    }

    /// <summary>Whether a text is there but empty; null is no text set by the mod.</summary>
    private static bool IsEmpty(string? text) => text is not null && text.Trim() == "";

    /// <summary>
    /// What is wrong with the division's Official Battlegroup by its rules, the mod's changes to either included:
    /// GenerateMod stops on a battlegroup whose card the division does not allow.
    /// </summary>
    private void WarnAboutBattlegroup(Division division, WarningTexts warnings)
    {
        if (division.Battlegroup is not Battlegroup battlegroup) return;
        string? TypeOf(string unit) => unitsByDescriptor.GetValueOrDefault(unit)?.Factory;
        List<BattlegroupProblem> problems = BattlegroupCheck.Problems(battlegroup.Cards, division, TypeOf);
        // cards of units the source does not have are said once for the battlegroup, as its view says them
        List<string> unknown = [.. problems.Where(problem => problem.Kind == BattlegroupProblemKind.UnitNotInDivision && !unitsByDescriptor.ContainsKey(problem.Subject))
            .Select(problem => problem.Subject).Distinct()];
        if (unknown.Count > 1)
            warnings.AddStop(Texts.Get("Divisions.Check.Battlegroup", ("division", division.Name), ("problem", Divisions.BattlegroupView.UnknownUnitsText(unknown, unitsByDescriptor))));
        foreach (BattlegroupProblem problem in problems.Where(problem => unknown.Count <= 1 || !unknown.Contains(problem.Subject) || problem.Kind != BattlegroupProblemKind.UnitNotInDivision))
            warnings.AddStop(Texts.Get("Divisions.Check.Battlegroup", ("division", division.Name), ("problem", Divisions.BattlegroupView.ProblemText(problem, unitsByDescriptor))));
    }

    /// <summary>
    /// A type with units in the division but no card to take them with; and a WARNO unit with 0 cards, which its
    /// generation stops on (typed before the box refused it).
    /// </summary>
    private void WarnAboutCards(Division division, WarningTexts warnings)
    {
        foreach (DivisionUnit rule in division.Units.Where(rule => rule.UnitsPerCard is not null && rule.Cards < 1))
            warnings.AddStop(Texts.Get("Divisions.Check.ZeroCards", ("division", division.Name), ("unit", unitsByDescriptor.GetValueOrDefault(rule.Unit)?.Name ?? rule.Unit)));
        IEnumerable<string> types = division.Units
            .Select(rule => unitsByDescriptor.GetValueOrDefault(rule.Unit)?.Factory)
            .OfType<string>()
            .Distinct();
        foreach (string type in types)
            if (!division.Costs.TryGetValue(type, out IReadOnlyList<int>? costs) || costs.Count == 0)
                warnings.Add(Texts.Get("Divisions.Check.NoCards", ("division", division.Name), ("type", UnitNames.Factory(type))));
    }

    /// <summary>
    /// A unit that can ride in a transport but has none and cannot be taken without one, so it cannot be taken at all;
    /// and a transport the game does not accept for the unit.
    /// </summary>
    /// <param name="notAccepted">
    /// Where a transport the game does not accept is noted, with the divisions it is in, to be said once for all of them
    /// (<see cref="WarnAboutTransportsNotAccepted"/>); null when they are not checked: in a generated division.
    /// </param>
    private void WarnAboutTransports(Division division, DivisionUnit rule, WarningTexts warnings, Dictionary<(string Unit, string Transport), List<string>>? notAccepted)
    {
        if (!unitsByDescriptor.TryGetValue(rule.Unit, out Unit? unit) || unit.SeatsTaken is null) return;
        if (rule.Transports.Count == 0 && !rule.AvailableWithoutTransport)
            warnings.Add(Texts.Get("Divisions.Check.NoWayToTake", ("division", division.Name), ("unit", unit.Name)));
        // one that carries no units at all, or none with a tag of this one, stops generation ("is not a transporter", "tag list is incompatible with transport")
        List<Unit> cannotCarry = Game == Data.Game.GameTitle.SteelDivision2 ? [] : [.. rule.Transports.Select(unitsByDescriptor.GetValueOrDefault).OfType<Unit>()
            .Where(transport => transport.CarriesTags is not { } carries || (unit.Tags.Count > 0 && !carries.Any(tag => unit.Tags.Contains(tag))))];
        foreach (Unit wrong in cannotCarry)
            warnings.AddStop(Texts.Get("Divisions.Check.TransportNotAccepted", ("division", division.Name), ("unit", unit.Name), ("transport", wrong.Name)));
        if (notAccepted is null) return;
        HashSet<string> accepted = [.. TransportsFor(unit).Select(transport => transport.Descriptor)];
        foreach (string transport in rule.Transports.Where(transport => !accepted.Contains(transport) && !cannotCarry.Exists(wrong => wrong.Descriptor == transport)))
        {
            (string, string) key = (unit.Name, unitsByDescriptor.GetValueOrDefault(transport)?.Name ?? transport);
            if (!notAccepted.TryGetValue(key, out List<string>? inDivisions)) notAccepted[key] = inDivisions = [];
            inDivisions.Add(division.Name);
        }
    }

    /// <summary>The most divisions named in a transport's warning; the rest are counted ("and 10 more").</summary>
    private const int DivisionsNamed = 3;

    /// <summary>
    /// A transport the game does not accept for a unit, said once for every division it is in: a unit added to many
    /// divisions with the same transports would otherwise fill the list with the same line, once per division.
    /// </summary>
    public static void WarnAboutTransportsNotAccepted(Dictionary<(string Unit, string Transport), List<string>> notAccepted, List<string> warnings)
    {
        foreach (((string unit, string transport), List<string> inDivisions) in notAccepted)
        {
            string divisions = string.Join(", ", inDivisions.Take(DivisionsNamed));
            if (inDivisions.Count > DivisionsNamed)
                divisions = Texts.Get("Files.Conflicts.NamesAndMore", ("names", divisions), ("count", Texts.Number(inDivisions.Count - DivisionsNamed)));
            warnings.Add(Texts.Get("Divisions.Check.TransportNotAccepted", ("division", divisions), ("unit", unit), ("transport", transport)));
        }
    }
}
