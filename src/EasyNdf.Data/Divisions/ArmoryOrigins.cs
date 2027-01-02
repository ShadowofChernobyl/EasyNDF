using System.Text.Json.Nodes;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Divisions;

/// <summary>What a change made in the Armory is made to.</summary>
public enum ArmoryChangeKind
{
    /// <summary>One of the game's units; a unit the mod adds; the number a unit of another mod has in deck codes.</summary>
    Unit, NewUnit, DeckNumber,

    /// <summary>One of the game's weapons; a weapon the mod adds; a trait ticked for a weapon.</summary>
    Weapon, NewWeapon, TraitOnWeapon,

    /// <summary>A weapon trait, a specialty or an ability: one of the mod's own, or one of the game's it changes or deletes.</summary>
    WeaponTrait, Specialty, Ability,

    /// <summary>The numbers changed in one of the game's packs of effects, by the pack.</summary>
    Effects,

    /// <summary>One of the values of a game division; a division the mod adds; the battlegroup of such a division.</summary>
    Division, NewDivision, Battlegroup,

    /// <summary>One of the Armory's tabs; the tabs' order; a nation the mod adds.</summary>
    Tab, TabOrder, Nation,
}

/// <summary>A change made in the Armory that rules of its presets come from.</summary>
/// <param name="Kind">What it is made to.</param>
/// <param name="Name">That one's descriptor for a unit, a weapon or a division, and its code name for the others.</param>
/// <param name="Part">The trait ticked for a weapon, or which of a division's values it is; empty for the others.</param>
public sealed record ArmoryChange(ArmoryChangeKind Kind, string Name, string Part = "");

/// <summary>
/// Which of a mod's Armory changes each locked rule comes from, and taking those changes back. A rule is often not of the
/// change made to the unit or weapon it is for: a trait ticked for a weapon changes the units that carry it, and a changed
/// specialty every unit that has it. Deleting such a rule takes that change back, as it would be made again at once
/// otherwise.
/// </summary>
public sealed class ArmoryOrigins
{
    private readonly Mod mod;
    private readonly IReadOnlyList<Division> divisions;
    private readonly IReadOnlyList<Weapon> weaponList;
    private readonly Dictionary<string, Unit> units = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Weapon> weapons = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, int>? levels;
    private readonly UnitEffects effects;
    private readonly TraitEffects? traits;
    private readonly HashSet<string> changedSpecialties;

    /// <param name="mod">The mod.</param>
    /// <param name="divisions">The game's divisions, before the mod's changes.</param>
    /// <param name="units">The game's units, before the mod's changes.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    /// <param name="loadouts">The game's loadouts by descriptor.</param>
    /// <param name="levels">How many levels each armor family and kind of damage has.</param>
    public ArmoryOrigins(Mod mod, IReadOnlyList<Division> divisions, IReadOnlyList<Unit> units, IReadOnlyList<Weapon> weapons,
        IReadOnlyDictionary<string, Loadout>? loadouts = null, IReadOnlyDictionary<string, int>? levels = null)
    {
        this.mod = mod;
        this.divisions = divisions;
        this.levels = levels;
        weaponList = weapons;
        foreach (Unit unit in units) this.units.TryAdd(unit.Descriptor, unit);
        foreach (Weapon weapon in weapons) this.weapons.TryAdd(weapon.Descriptor, weapon);
        effects = new UnitEffects(mod, units, weapons, loadouts, levels);
        traits = TraitEffects.For(mod, weapons, levels);
        // one made editable is no longer the Armory's to take back: its rule is the user's
        changedSpecialties = [.. SpecialtyEffects.Of(mod).Values.Where(specialty => specialty is { EditsGame: true, KeptByHand: false }).Select(specialty => specialty.Name)];
    }

    // ---- where a rule comes from ----

    /// <summary>
    /// The changes a locked rule comes from; none for one that only follows from other rules (the panel with room for a fourth
    /// trait icon), and for a rule that is not the Armory's.
    /// </summary>
    public IReadOnlyList<ArmoryChange> Of(JsonNode? rule)
    {
        if (!ArmoryPresets.IsLocked(rule) || rule![DivisionChangeRules.ArmoryKey] is not JsonObject armory) return [];
        string change = (string?)armory[DivisionChangeRules.ChangeKey] ?? "", name = change[(change.IndexOf(':') + 1)..];
        if ((string?)armory[UnitChangeRules.UnitKey] is string unit)
            return change == UnitChangeRules.EditChange ? OfUnit(unit) : [new(change == UnitChangeRules.DeckNumberChange ? ArmoryChangeKind.DeckNumber : ArmoryChangeKind.NewUnit, unit)];
        if ((string?)armory[WeaponChangeRules.WeaponKey] is string weapon)
            return change == WeaponChangeRules.EditChange ? OfWeapon(weapon) : [new(ArmoryChangeKind.NewWeapon, weapon)];
        bool Is(string prefix) => change.StartsWith(prefix, StringComparison.Ordinal);
        if (change == WeaponTraitChangeRules.RoomChange) return [];
        if (Is(SpecialtyChangeRules.ChangePrefix)) return [new(ArmoryChangeKind.Specialty, name)];
        // what the abilities with a button need together is there while one of them is
        if (OnOrder.SharedPartOf(rule) is not null)
            return [.. mod.Abilities.Where(ability => OnOrder.Is(ability) && !ability.KeptByHand).Select(ability => new ArmoryChange(ArmoryChangeKind.Ability, ability.Name))];
        if (Is(AbilityChangeRules.ChangePrefix)) return [new(ArmoryChangeKind.Ability, name)];
        if (Is(AbilityChangeRules.EffectsPrefix)) return [new(ArmoryChangeKind.Effects, name)];
        if (Is(WeaponTraitChangeRules.ChangePrefix)) return [new(ArmoryChangeKind.WeaponTrait, name)];
        if (change == "Order") return mod.TabOrder is null ? [] : [new(ArmoryChangeKind.TabOrder, "")];
        if (Is("Tab:") || Is("TabRow:")) return [new(ArmoryChangeKind.Tab, name)];
        if (Is(NationChangeRules.ChangePrefix)) return [new(ArmoryChangeKind.Nation, name)];
        if ((string?)armory[DivisionChangeRules.DivisionKey] is not string division || DivisionChanges.EntryOf(mod, division) is not ModDivision entry) return [];
        if (entry.IsNew) return [new(DivisionChangeRules.PartOf(rule) == ArmoryPart.Battlegroups ? ArmoryChangeKind.Battlegroup : ArmoryChangeKind.NewDivision, division)];
        // the signature units change with the units taken out, without a change of their own
        if (change == "Standout" && entry.StandoutUnits is null) return [];
        return [new(ArmoryChangeKind.Division, division, DivisionChangeRules.ChangeWith(change, divisions.FirstOrDefault(each => each.Descriptor == entry.StartsFrom)))];
    }

    /// <summary>The changes that make a rule for one of the game's units: the unit's own, the game's specialties it has that the mod changes or deletes, and the traits of its weapons.</summary>
    private IReadOnlyList<ArmoryChange> OfUnit(string descriptor)
    {
        var from = new List<ArmoryChange>();
        Unit? unit = units.GetValueOrDefault(descriptor);
        List<string> deleted = [.. DeletedSpecialtiesOf(descriptor)];
        if (UnitEdit.Of(mod, descriptor) is UnitEdit edit && !IsOnlyWithout(edit, unit, deleted)) from.Add(new(ArmoryChangeKind.Unit, descriptor));
        from.AddRange(deleted.Concat((unit?.Specialties ?? []).Where(changedSpecialties.Contains)).Select(specialty => new ArmoryChange(ArmoryChangeKind.Specialty, specialty)));
        from.AddRange(effects.BroughtBy(descriptor).Select(brought => OfTrait(brought.Weapon, brought.Trait)).OfType<ArmoryChange>());
        return [.. from.Distinct()];
    }

    /// <summary>The changes that make a rule for one of the game's weapons: the weapon's own, and the game's traits it has that the mod changes or deletes.</summary>
    private IReadOnlyList<ArmoryChange> OfWeapon(string descriptor)
    {
        var from = new List<ArmoryChange>();
        Weapon? weapon = weapons.GetValueOrDefault(descriptor);
        WeaponEdit? edit = WeaponEdit.Of(mod, descriptor);
        List<string> deleted = [.. DeletedTraitsOf(descriptor)];
        if (edit is not null && !IsOnlyWithout(edit, weapon, deleted)) from.Add(new(ArmoryChangeKind.Weapon, descriptor));
        IEnumerable<string> changed = (traits?.On(descriptor) ?? []).Where(trait => trait is { EditsGame: true, KeptByHand: false } && edit?.EffectsGiven?.Contains(trait.Name) != true).Select(trait => trait.Name);
        from.AddRange(deleted.Concat(changed).Select(trait => new ArmoryChange(ArmoryChangeKind.WeaponTrait, trait)));
        return [.. from.Distinct()];
    }

    /// <summary>
    /// The change that gives a weapon a trait's effect: the trait ticked for it, or for the weapon it is copied from, else the
    /// mod's change to one of the game's traits it has. Null when only a rule kept by hand gives it.
    /// </summary>
    private ArmoryChange? OfTrait(string weapon, string trait)
    {
        for (int step = 0; step <= mod.Weapons.Count; step++)
        {
            ModWeapon? copy = mod.Weapons.FirstOrDefault(each => each.Descriptor == weapon);
            WeaponValues? values = copy is not null ? copy : WeaponEdit.Of(mod, weapon);
            if (values?.EffectsGiven?.Contains(trait) == true) return new(ArmoryChangeKind.TraitOnWeapon, weapon, trait);
            if (copy is null) break;
            weapon = copy.MadeFrom;
        }
        return ModWeaponTrait.Of(mod, trait) is { EditsGame: true, KeptByHand: false } && weapons.GetValueOrDefault(weapon)?.Traits.Contains(trait) == true
            ? new(ArmoryChangeKind.WeaponTrait, trait) : null;
    }

    /// <summary>The game's specialties the mod deletes that a unit had, and no longer has.</summary>
    private IEnumerable<string> DeletedSpecialtiesOf(string unit) =>
        UnitEdit.Of(mod, unit)?.Specialties is not { } now || units.GetValueOrDefault(unit) is not Unit game ? []
            : mod.Specialties.Where(specialty => specialty is { EditsGame: true, Removed: true, KeptByHand: false } && game.Specialties.Contains(specialty.Name) && !now.Contains(specialty.Name)).Select(specialty => specialty.Name);

    /// <summary>The game's traits the mod deletes that a weapon showed, and no longer shows.</summary>
    private IEnumerable<string> DeletedTraitsOf(string weapon) =>
        WeaponEdit.Of(mod, weapon)?.Traits is not { } now || weapons.GetValueOrDefault(weapon) is not Weapon game ? []
            : mod.WeaponTraits.Where(trait => trait is { EditsGame: true, Removed: true, KeptByHand: false } && game.Traits.Contains(trait.Name) && !now.Contains(trait.Name)).Select(trait => trait.Name);

    /// <summary>Whether a change to a unit only leaves out specialties deleted from the game's list.</summary>
    private static bool IsOnlyWithout(UnitEdit edit, Unit? unit, IReadOnlyCollection<string> deleted)
    {
        if (deleted.Count == 0 || unit is null || !edit.Specialties!.SequenceEqual(unit.Specialties.Except(deleted), StringComparer.Ordinal)) return false;
        UnitEdit rest = edit.Copy();
        rest.Specialties = null;
        return rest.ChangesNothing;
    }

    /// <inheritdoc cref="IsOnlyWithout(UnitEdit, Unit, IReadOnlyCollection{string})"/>
    private static bool IsOnlyWithout(WeaponEdit edit, Weapon? weapon, IReadOnlyCollection<string> deleted)
    {
        if (deleted.Count == 0 || weapon is null || !edit.Traits!.SequenceEqual(weapon.Traits.Except(deleted), StringComparer.Ordinal)) return false;
        WeaponEdit rest = edit.Copy();
        rest.Traits = null;
        return rest.ChangesNothing;
    }

    // ---- taking changes back ----

    /// <summary>Takes changes back in a mod: the one these origins are of, or a copy of it. Its presets are the caller's to make again.</summary>
    public void TakeBack(Mod from, IEnumerable<ArmoryChange> changes)
    {
        TraitWorkings? workings = traits?.Workings;
        foreach (ArmoryChange change in changes)
            switch (change.Kind)
            {
                case ArmoryChangeKind.Specialty:
                    ModSpecialty.TakeBack(from, change.Name, units);
                    break;
                case ArmoryChangeKind.WeaponTrait:
                    ModWeaponTrait.TakeBack(from, change.Name, weaponList);
                    break;
                case ArmoryChangeKind.TraitOnWeapon:
                    var now = new TraitEffects(from, weaponList, levels, workings ??= new TraitWorkings(weaponList, levels));
                    if (TraitTicks.Of(from, change.Name, now) is not TraitTicks ticks) break;
                    ticks.TakeBack(change.Part, now);
                    ticks.WriteTo(from);
                    break;
                default:
                    ArmoryPresets.TakeBack(from, divisions, change);
                    break;
            }
    }

    // ---- units and weapons as the mod makes them ----

    /// <summary>One of the game's units, or one the mod adds, with everything the mod does to it; null for one neither has.</summary>
    public Unit? UnitMade(string descriptor)
    {
        if (units.TryGetValue(descriptor, out Unit? unit)) return effects.GivenToUnit(UnitEdit.Of(mod, descriptor), unit).Apply(unit);
        return mod.Units.FirstOrDefault(each => each.Descriptor == descriptor) is ModUnit added && units.TryGetValue(added.MadeFrom, out Unit? from) ? effects.CopyMade(added, from) : null;
    }

    /// <summary>One of the game's weapons, or one the mod adds, with everything the mod does to it; null for one neither has.</summary>
    public Weapon? WeaponMade(string descriptor)
    {
        Weapon? made = traits?.With(descriptor);
        if (made is null && weapons.TryGetValue(descriptor, out Weapon? weapon)) made = WeaponEdit.Of(mod, descriptor)?.Over(weapon) ?? weapon;
        // the traits it shows are apart from their effects
        return made is null ? null : WeaponEdit.Of(mod, descriptor)?.Traits is { } shown ? made with { Traits = shown } : made;
    }
}
