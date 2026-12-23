namespace EasyNdf.Data.Units;

/// <summary>
/// What a specialty the mod adds does to the values of the units that have it (<see cref="ModSpecialty.Values"/>):
/// each value is set first, then added to, then multiplied, by every such specialty the unit has. A unit without the
/// value (soldiers on a tank) is left alone, and a value the mod gives the unit itself keeps the mod's own.
/// </summary>
public static class SpecialtyEffects
{
    /// <summary>The mod's specialties that change values or give abilities, by code name; empty when none does.</summary>
    public static IReadOnlyDictionary<string, ModSpecialty> Of(Mod mod)
    {
        // an ability written as two (effects on targets, and on the unit itself) is given as both
        var second = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ModAbility ability in mod.Abilities)
            if (ability.SelfAbilityName is string self) second[ability.AbilityName] = self;
        ModSpecialty WithSecond(ModSpecialty specialty)
        {
            if (!specialty.Abilities.Any(second.ContainsKey)) return specialty;
            ModSpecialty copy = specialty.Copy();
            copy.Abilities = [.. specialty.Abilities.SelectMany(name => second.TryGetValue(name, out string? self) ? [name, self] : (string[])[name])];
            return copy;
        }
        return mod.Specialties.Where(specialty => !specialty.Removed && (specialty.Values.Count > 0 || specialty.Abilities.Count > 0))
            .GroupBy(specialty => specialty.Name).ToDictionary(group => group.Key, group => WithSecond(group.Last()), StringComparer.Ordinal);
    }

    /// <summary>A value with the changes applied: those that set it first (the last wins), then those that add, then those that multiply.</summary>
    public static double Apply(double start, IEnumerable<SpecialtyValue> changes)
    {
        List<SpecialtyValue> all = [.. changes];
        double value = start;
        foreach (SpecialtyValue change in all.Where(change => change.How == SpecialtyValue.Set)) value = change.Amount;
        foreach (SpecialtyValue change in all.Where(change => change.How == SpecialtyValue.Add)) value += change.Amount;
        foreach (SpecialtyValue change in all.Where(change => change.How == SpecialtyValue.Multiply)) value *= change.Amount;
        return value;
    }

    /// <summary>
    /// A unit's values with what its specialties do: a copy with those values given, or the values themselves when
    /// none of its specialties changes a value it has and the mod does not give.
    /// </summary>
    /// <param name="values">The mod's values for the unit (an edit of a game unit, or a unit the mod adds).</param>
    /// <param name="start">The game unit the values start from (the unit itself, or the one it was made from).</param>
    /// <param name="effects">The mod's specialties that change values (<see cref="Of"/>).</param>
    /// <param name="copy">Copies the values.</param>
    /// <param name="armorLevels">How many levels each armour family has: generation stops on a level the unit's family does not have.</param>
    public static T Given<T>(T values, Unit start, IReadOnlyDictionary<string, ModSpecialty> effects, Func<T, T> copy,
        IReadOnlyDictionary<string, int>? armorLevels = null) where T : UnitValues
    {
        if (effects.Count == 0) return values;
        List<SpecialtyValue> changes = [.. (values.Specialties ?? start.Specialties).Distinct().Where(effects.ContainsKey).SelectMany(name => effects[name].Values)];
        T? given = null;
        foreach (IGrouping<string, SpecialtyValue> field in changes.GroupBy(change => change.Field))
        {
            // the unit's own value, given in the Armory, wins
            if (values.Given(field.Key) is not null || EditableStat.Of(field.Key) is not EditableStat stat || stat.Read(start) is not double now) continue;
            double value = Apply(now, field);
            (double lowest, double highest) = stat.Range ?? (0, double.MaxValue);
            if (ArmorLevels.RangeOf(armorLevels, stat.FamilyOf(start)) is (int least, int most)) (lowest, highest) = (least, most);
            // a value WARNO takes only above 0 is left as it is rather than taken down to it
            if (stat.NeverZeroInWarno && value <= 0) continue;
            given ??= copy(values);
            value = Math.Clamp(value, lowest, highest);
            given.Give(field.Key, stat.IsWholeIn(Game.GameTitle.Warno) ? Math.Round(value) : value);
        }
        return given ?? values;
    }

    /// <summary>
    /// The values of a unit made from another, with what its own specialties do. The rules copy the unit as the mod
    /// leaves it, so what that unit's specialties did to it comes along: a value is given wherever the copy's own
    /// specialties make another one.
    /// </summary>
    /// <param name="values">The mod's values for the unit it adds.</param>
    /// <param name="plain">The unit it is made from with the mod's change to it, without what its specialties do.</param>
    /// <param name="inherited">The same unit with what its specialties do, as it is copied.</param>
    /// <param name="effects">The mod's specialties that change values (<see cref="Of"/>).</param>
    /// <param name="armorLevels">How many levels each armour family has.</param>
    public static ModUnit GivenToCopy(ModUnit values, Unit plain, Unit inherited, IReadOnlyDictionary<string, ModSpecialty> effects,
        IReadOnlyDictionary<string, int>? armorLevels = null)
    {
        ModUnit given = Given(values, plain, effects, each => each.Copy(), armorLevels);
        foreach (EditableStat stat in EditableStat.All)
        {
            if (given.Given(stat.Field) is not null || stat.Read(plain) is not double own || stat.Read(inherited) == own) continue;
            if (ReferenceEquals(given, values)) given = values.Copy();
            given.Give(stat.Field, own);
        }
        return given;
    }

    /// <summary>
    /// The mod's change to a unit, or an empty one, with what its specialties do: one of the mod's own given to it, or
    /// one of the game's the mod changes.
    /// </summary>
    public static UnitEdit GivenToUnit(UnitEdit? edit, Unit unit, IReadOnlyDictionary<string, ModSpecialty> effects, IReadOnlyDictionary<string, int>? armorLevels = null) =>
        Given(edit ?? new UnitEdit { Descriptor = unit.Descriptor }, unit, effects, each => each.Copy(), armorLevels);
}
