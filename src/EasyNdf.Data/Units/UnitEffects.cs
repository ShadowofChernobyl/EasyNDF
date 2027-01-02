using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Units;

/// <summary>
/// What a mod does to its units besides the values it gives them: its own specialties and its changes to the game's
/// (<see cref="SpecialtyEffects"/>), and the traits of the weapons they carry (<see cref="ModWeaponTrait"/>). A trait works on
/// a unit as a specialty the unit always has would, so it is worked out, shown and written with the unit's others.
/// </summary>
public sealed class UnitEffects
{
    /// <summary>What the name of such a specialty starts with, before the weapon trait's: no code name has a ":".</summary>
    public const string OfWeapon = "weapon:";

    private readonly Mod mod;
    private readonly IReadOnlyDictionary<string, int>? levels;
    private readonly IReadOnlyDictionary<string, Loadout> loadouts;
    private readonly Dictionary<string, Unit> game = new(StringComparer.Ordinal);
    private readonly TraitEffects? weapons;
    private readonly IReadOnlyList<ModWeapon> copies;

    /// <summary>The mod's specialties that change something, by code name; and what its weapon traits do to units, each as one.</summary>
    private readonly IReadOnlyDictionary<string, ModSpecialty> specialties, traits;
    private readonly HashSet<string> gameSpecialties;
    private readonly Dictionary<string, OnUnit> known = new(StringComparer.Ordinal);

    /// <summary>The game's weapons that fire smoke and that the mod puts on units, by descriptor: without an order to fire them, they have no button.</summary>
    private readonly HashSet<string> smoke;

    /// <summary>What the weapons of a unit bring it: their traits' values and abilities, and the workings of WARNO's own it needs.</summary>
    private sealed record OnUnit(IReadOnlyDictionary<string, ModSpecialty> Effects, IReadOnlyList<string> Needs)
    {
        public static readonly OnUnit Nothing = new(new Dictionary<string, ModSpecialty>(), []);
    }

    /// <param name="mod">The mod.</param>
    /// <param name="units">The game's units, before the mod's changes.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes; null leaves the weapons' traits out.</param>
    /// <param name="loadouts">The game's loadouts by descriptor, for the units whose weapons the mod changes.</param>
    /// <param name="levels">How many levels each armor family and kind of damage has.</param>
    public UnitEffects(Mod mod, IReadOnlyList<Unit> units, IReadOnlyList<Weapon>? weapons, IReadOnlyDictionary<string, Loadout>? loadouts, IReadOnlyDictionary<string, int>? levels)
    {
        this.mod = mod;
        this.levels = levels;
        this.loadouts = loadouts ?? new Dictionary<string, Loadout>();
        specialties = SpecialtyEffects.Of(mod);
        gameSpecialties = [.. mod.Specialties.Where(specialty => specialty.EditsGame && specialties.ContainsKey(specialty.Name)).Select(specialty => specialty.Name)];
        foreach (Unit unit in units) game.TryAdd(unit.Descriptor, unit);
        copies = WeaponChangeRules.WeaponsOf(mod);
        traits = mod.WeaponTraits.Where(trait => !trait.Removed && (trait.UnitValues.Count > 0 || trait.UnitAbilities.Count > 0)).GroupBy(trait => trait.Name)
            .Select(group => group.Last()).ToDictionary(trait => trait.Name, trait => new ModSpecialty
            {
                Name = OfWeapon + trait.Name, Values = trait.UnitValues, Abilities = [.. SpecialtyEffects.WithSecond(mod, trait.UnitAbilities)],
            }, StringComparer.Ordinal);
        smoke = weapons is null || mod.Game != Game.GameTitle.Warno ? [] : SmokePutOn(weapons);
        this.weapons = weapons is null || !(ReachesUnits(mod) || smoke.Count > 0) ? null : TraitEffects.For(mod, weapons, levels);
    }

    private HashSet<string> SmokePutOn(IReadOnlyList<Weapon> weapons)
    {
        HashSet<string> put = [.. mod.UnitEdits.Concat<UnitValues>(mod.Units).SelectMany(unit => unit.LoadoutChanges).Where(change => change.Ammunition != "").Select(change => RootOf(change.Ammunition))];
        return put.Count == 0 ? put : [.. weapons.Where(weapon => put.Contains(weapon.Descriptor) && TraitWorkings.FiresSmoke(weapon)).Select(weapon => weapon.Descriptor)];
    }

    /// <summary>The game's weapon that one of the mod's copies is made from in the end; any other weapon itself.</summary>
    private string RootOf(string weapon)
    {
        for (int steps = copies.Count; steps > 0 && copies.FirstOrDefault(copy => copy.Descriptor == weapon) is ModWeapon copy; steps--) weapon = copy.MadeFrom;
        return weapon;
    }

    /// <summary>Whether a mod's weapon traits can do something to a unit: only then are the units' weapons looked at.</summary>
    private static bool ReachesUnits(Mod mod)
    {
        static bool Needing(WeaponValues values) => values.EffectsGiven?.Any(GameTraits.OfWeapons.Contains) == true;
        return mod.WeaponTraits.Any(trait => !trait.Removed && (trait.UnitValues.Count > 0 || trait.UnitAbilities.Count > 0)) || mod.WeaponEdits.Any(Needing) || WeaponChangeRules.WeaponsOf(mod).Any(Needing)
            || WeaponChangeRules.TraitsInRulesByHand(mod).SelectMany(weapon => weapon).Any(GameTraits.OfWeapons.Contains);
    }

    /// <summary>Whether the mod's specialties, weapon traits or smoke weapons do anything to a unit.</summary>
    public bool Any => specialties.Count > 0 || weapons is not null || smoke.Count > 0;

    /// <summary>What the mod's weapon traits do to units, each as a specialty.</summary>
    public IEnumerable<ModSpecialty> OfWeapons => traits.Values;

    /// <summary>The names of those a unit's weapons bring it.</summary>
    public IReadOnlyCollection<string> NamesOfWeapons(string unit) => [.. BroughtTo(unit).Effects.Keys];

    /// <summary>The specialties that work on a unit, by name: the mod's, and one for each trait of the unit's weapons.</summary>
    /// <param name="unit">The unit, by its descriptor: one of the game's, or one the mod adds.</param>
    public IReadOnlyDictionary<string, ModSpecialty> On(string unit)
    {
        IReadOnlyDictionary<string, ModSpecialty> brought = BroughtTo(unit).Effects;
        return brought.Count == 0 ? specialties : specialties.Concat(brought).ToDictionary(each => each.Key, each => each.Value, StringComparer.Ordinal);
    }

    /// <summary>Whether a unit of the game changes though the mod does not change the unit itself: by a game specialty the mod changes, or by its weapons.</summary>
    public bool Reaches(Unit unit) =>
        (gameSpecialties.Count > 0 && unit.Specialties.Any(gameSpecialties.Contains)) || BroughtTo(unit.Descriptor) is { } brought && (brought.Effects.Count > 0 || brought.Needs.Count > 0);

    /// <summary>The mod's change to a unit of the game, or an empty one, with what its weapons' traits need of it: a tag, an order, optics.</summary>
    public UnitEdit WithNeeds(UnitEdit? edit, string unit)
    {
        edit ??= new UnitEdit { Descriptor = unit };
        IReadOnlyList<string> needs = BroughtTo(unit).Needs;
        if (needs.Count == 0) return edit;
        UnitEdit with = edit.Copy();
        with.EffectsGiven = [.. edit.EffectsGiven ?? [], .. needs];
        return with;
    }

    /// <summary>A unit the mod adds with what its weapons' traits need of it, and without what only those of the unit it is made from did.</summary>
    public ModUnit WithNeeds(ModUnit unit)
    {
        IReadOnlyList<string> needs = BroughtTo(unit.Descriptor).Needs, came = BroughtTo(unit.MadeFrom).Needs;
        if (needs.Count == 0 && came.Count == 0) return unit;
        ModUnit with = unit.Copy();
        with.EffectsGiven = [.. unit.EffectsGiven ?? [], .. needs];
        with.EffectsTaken = [.. unit.EffectsTaken ?? [], .. came.Except(needs)];
        return with;
    }

    /// <summary>The mod's change to a unit of the game, or an empty one, with everything its specialties and weapons do to it, as values given.</summary>
    public UnitEdit GivenToUnit(UnitEdit? edit, Unit unit) => SpecialtyEffects.GivenToUnit(WithNeeds(edit, unit.Descriptor), unit, On(unit.Descriptor), levels);

    /// <summary>A unit the mod adds with everything its specialties and weapons do to it, over the unit it is made from as those leave that one.</summary>
    /// <param name="unit">The unit the mod adds.</param>
    /// <param name="from">The game's unit it is made from.</param>
    /// <param name="change">The mod's change to that one; null for the one the mod has.</param>
    public ModUnit GivenToCopy(ModUnit unit, Unit from, UnitEdit? change = null)
    {
        UnitEdit own = WithNeeds(change ?? UnitEdit.Of(mod, from.Descriptor), from.Descriptor);
        return SpecialtyEffects.GivenToCopy(WithNeeds(unit), own.Apply(from), SpecialtyEffects.GivenToUnit(own, from, On(from.Descriptor), levels).Apply(from), On(unit.Descriptor), levels);
    }

    /// <summary>A unit the mod adds as the game gets it: the game's unit with the mod's change to it, then with its own values.</summary>
    /// <inheritdoc cref="GivenToCopy"/>
    public Unit CopyMade(ModUnit unit, Unit from, UnitEdit? change = null) =>
        GivenToCopy(unit, from, change).Apply(GivenToUnit(change ?? UnitEdit.Of(mod, from.Descriptor), from).Apply(from));

    // ---- the weapons a unit carries ----

    /// <summary>The traits a unit's weapons change it by, each with the weapon that has it.</summary>
    public IEnumerable<(string Weapon, string Trait)> BroughtBy(string unit)
    {
        OnUnit brought = BroughtTo(unit);
        if (weapons is null || (brought.Effects.Count == 0 && brought.Needs.Count == 0)) yield break;
        foreach (string weapon in WeaponsOn(unit).Distinct(StringComparer.Ordinal))
        {
            foreach (ModWeaponTrait trait in weapons.On(weapon).Where(trait => traits.ContainsKey(trait.Name))) yield return (weapon, trait.Name);
            foreach (string trait in GameTraits.OfWeapons.Where(trait => brought.Needs.Contains(OfWeapon + trait) && weapons.IsGivenByMod(trait, weapon))) yield return (weapon, trait);
        }
    }

    private OnUnit BroughtTo(string unit)
    {
        if (weapons is null && smoke.Count == 0) return OnUnit.Nothing;
        if (known.TryGetValue(unit, out OnUnit? found)) return found;
        List<string> carried = [.. WeaponsOn(unit).Distinct(StringComparer.Ordinal)];
        Dictionary<string, ModSpecialty> effects = carried.SelectMany(weapon => weapons?.On(weapon) ?? []).Select(trait => traits.GetValueOrDefault(trait.Name)).OfType<ModSpecialty>()
            .DistinctBy(specialty => specialty.Name).ToDictionary(specialty => specialty.Name, StringComparer.Ordinal);
        Unit? own = GameUnitOf(unit);
        // the game's smoke weapons the unit has only from the mod; a copy may have had its smoke taken off
        List<string> smokes = [.. carried.Where(weapon => smoke.Contains(RootOf(weapon)) && weapons?.IsOn(TraitWorkings.SmokeShells, weapon) != false).Select(RootOf).Where(root => own?.Weapons.All(weapon => weapon.Ammunition != root) == true)];
        string? launchers = own?.Build?.Traits.SmokeWeapon;
        bool IsNeeded(string trait) => carried.Any(weapon => weapons?.IsGivenByMod(trait, weapon) == true) || (trait == TraitWorkings.SmokeShells && smokes.Any(root => root != launchers));
        // only what the unit does not have already
        List<string> needs = [.. GameTraits.OfWeapons.Where(IsNeeded).Concat(smokes.Any(root => root == launchers) ? [GameTraits.SmokeLaunchers] : [])
            .Select(trait => OfWeapon + trait).Where(name => own?.Build is UnitBuild build && build.Traits.Fits(name, own) && !build.Traits.IsOn(name, own))];
        return known[unit] = effects.Count == 0 && needs.Count == 0 ? OnUnit.Nothing : new OnUnit(effects, needs);
    }

    private Unit? GameUnitOf(string unit) =>
        game.GetValueOrDefault(unit) ?? (mod.Units.FirstOrDefault(each => each.Descriptor == unit) is ModUnit added ? game.GetValueOrDefault(added.MadeFrom) : null);

    /// <summary>The weapons a unit carries with the mod's changes, by their ammunition's descriptor: the mod's copy where its loadout is given one.</summary>
    private IEnumerable<string> WeaponsOn(string unit)
    {
        (string? set, IEnumerable<string> weapons) = LoadoutOn(unit);
        return set is null ? weapons : weapons.Select(weapon => ModWeapon.CarriedIn(copies, weapon, set));
    }

    private (string? Set, IEnumerable<string> Weapons) LoadoutOn(string unit)
    {
        (string? Set, IEnumerable<string> Weapons) Changed(UnitValues? values, (string? Set, IEnumerable<string> Weapons) before) =>
            values is not { LoadoutChanges.Count: > 0 } || (values.LoadoutFrom ?? before.Set) is not string set || !loadouts.TryGetValue(set, out Loadout? loadout) ? before
                : (LoadoutRules.OwnLoadoutName(unit, values.NamePrefix), LoadoutRules.Changed(loadout, values.LoadoutChanges, "").Mounts.Select(mount => mount.Ammunition));
        if (game.TryGetValue(unit, out Unit? own)) return Changed(UnitEdit.Of(mod, unit), (own.WeaponSet, own.Weapons.Select(weapon => weapon.Ammunition)));
        return mod.Units.FirstOrDefault(each => each.Descriptor == unit) is ModUnit added && game.ContainsKey(added.MadeFrom) ? Changed(added, LoadoutOn(added.MadeFrom)) : (null, []);
    }
}
