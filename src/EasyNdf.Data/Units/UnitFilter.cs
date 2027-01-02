using EasyNdf.Data.Divisions;

namespace EasyNdf.Data.Units;

/// <summary>
/// The Units tab's filters: the search text, the side, the nations ticked, the role, the division chosen in the
/// division list, the weapon chosen from the Weapons sub-tab, "Only units in a division", "Only modded units" and the factory (the row of tabs above the list). A unit is shown when it
/// passes all of them.
/// </summary>
public sealed class UnitFilter
{
    /// <summary>The filters <see cref="Matches"/> can leave out, to count what the list would show without them.</summary>
    public enum Ignoring
    {
        /// <summary>None: all the filters count.</summary>
        Nothing,
        /// <summary>The factory, to count the units each factory tab would show.</summary>
        Factory,
        /// <summary>The nations and the factory, to count each nation's units in the nation list.</summary>
        NationAndFactory,
    }

    /// <summary>Text the unit's name or descriptor must contain, in any capitals; empty for any.</summary>
    public string Text { get; set; } = "";

    /// <summary>The side, as units give it ("NATO", "Axis"...); empty for both.</summary>
    public string Side { get; set; } = "";

    /// <summary>The nations ticked; none ticked means every nation.</summary>
    public HashSet<string> Nations { get; } = new(StringComparer.Ordinal);

    /// <summary>The role; empty for any.</summary>
    public string Role { get; set; } = "";

    /// <summary>
    /// The units of the division chosen in the division list, by descriptor; null for all units. With a division chosen,
    /// "Only units in a division" does not count: its units are in it.
    /// </summary>
    public IReadOnlySet<string>? InDivision { get; set; }

    /// <summary>The units that carry the weapon chosen from the Weapons sub-tab, by descriptor; null for all units.</summary>
    public IReadOnlySet<string>? Carrying { get; set; }

    /// <summary>Only units that are in at least one multiplayer division.</summary>
    public bool OnlyInDivision { get; set; }

    /// <summary>
    /// With <see cref="OnlyInDivision"/>: the units counted as in a division, when the tab knows better than the units'
    /// own (the open mod's divisions, units offered only as transports); null to use the units' own divisions.
    /// </summary>
    public IReadOnlySet<string>? InADivision { get; set; }

    /// <summary>Only modded units: those not in <see cref="VanillaUnits"/>.</summary>
    public bool OnlyModded { get; set; }

    /// <summary>The descriptors of vanilla WARNO's (or Steel Division 2's) units, before any mod; a unit not among them is modded.</summary>
    public IReadOnlySet<string> VanillaUnits { get; set; } = new HashSet<string>();

    /// <summary>The factory; empty for all of them (the ALL tab).</summary>
    public string Factory { get; set; } = "";

    /// <summary>Whether a unit passes the filters, leaving out the ones <paramref name="ignoring"/> names.</summary>
    public bool Matches(Unit unit, Ignoring ignoring = Ignoring.Nothing)
    {
        if (Side != "" && unit.Side != Side) return false;
        if (ignoring != Ignoring.NationAndFactory && Nations.Count > 0 && !Nations.Contains(unit.Nation)) return false;
        if (Role != "" && unit.Role != Role) return false;
        if (InDivision is not null && !InDivision.Contains(unit.Descriptor)) return false;
        if (InDivision is null && OnlyInDivision && (InADivision is null ? unit.Divisions.Count == 0 : !InADivision.Contains(unit.Descriptor))) return false;
        if (Carrying is not null && !Carrying.Contains(unit.Descriptor)) return false;
        if (OnlyModded && VanillaUnits.Contains(unit.Descriptor)) return false;
        if (ignoring == Ignoring.Nothing && Factory != "" && unit.Factory != Factory) return false;
        if (!Typed.IsIn(unit.Name, Text) && !Typed.IsIn(unit.Descriptor, Text)) return false;
        return true;
    }

    /// <summary>
    /// Whether the division list shows a division: one of the side chosen and, with nations ticked, of one of them. The ticks
    /// are the units' nations, which Steel Division 2's German divisions name otherwise. One with no nation goes by its side alone.
    /// </summary>
    public bool Passes(Division division) =>
        (Side == "" || division.Side == Side) && (Nations.Count == 0 || division.Country == "" || Nations.Contains(division.Country)
            || (division.Country == SteelDivisionDivisions.GermanDivisions && Nations.Contains(SteelDivisionDivisions.GermanUnits)));

    /// <summary>The units that pass, in their order.</summary>
    public List<Unit> Apply(IEnumerable<Unit> units) => units.Where(unit => Matches(unit)).ToList();

    /// <summary>How many units each factory tab would show (the other filters still count), by factory.</summary>
    public Dictionary<string, int> FactoryCounts(IEnumerable<Unit> units) =>
        units.Where(unit => Matches(unit, Ignoring.Factory)).GroupBy(unit => unit.Factory).ToDictionary(group => group.Key, group => group.Count());

    /// <summary>
    /// How many units each nation has on a side, with the other filters (but not the nations and the factory), by
    /// nation. A nation can fight on both sides (Romania in Steel Division 2), so each side is counted on its own.
    /// </summary>
    public Dictionary<string, int> NationCounts(IEnumerable<Unit> units, string side) =>
        units.Where(unit => unit.Side == side && Matches(unit, Ignoring.NationAndFactory)).GroupBy(unit => unit.Nation).ToDictionary(group => group.Key, group => group.Count());
}
