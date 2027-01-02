using EasyNdf.App.Controls;
using EasyNdf.App.Models;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// "Show 3D Model…" on a unit's menu, a missile's menu and the New Unit window: the 3D model viewer, with the unit's
/// turrets as the open mod has them.
/// </summary>
public partial class UnitsPage
{
    /// <summary>
    /// "Show 3D Model…" for a unit; dim, with the reason on hover, for Steel Division 2 (whose models cannot be read yet)
    /// and for a unit whose files name no model.
    /// </summary>
    private MenuChoice ShowModelChoice(Unit unit)
    {
        string? why = WhyNoModel(unit);
        return new MenuChoice(Texts.Get("Units.Model.Menu.Show"), () => ShowModel(unit), IsEnabled: why is null, Tip: why ?? Texts.Get("Units.Model.Menu.Show.Tip"));
    }

    /// <summary>Why a unit's model cannot be shown; null when it can.</summary>
    private string? WhyNoModel(Unit unit)
    {
        if (!ModelViewer.CanShow(Game)) return Texts.Get("Units.Model.Menu.OtherGame.Tip");
        return unit.Look is null ? Texts.Get("Units.Model.Menu.NoModel.Tip") : null;
    }

    /// <summary>
    /// Opens the viewer on a unit: its turrets come from its loadout as the Armory shows it (the open mod's), so their
    /// limits and speeds are the mod's; the unit as the source's files have it goes with it, for the viewer's Mod
    /// Changes switch.
    /// </summary>
    public void ShowModel(Unit unit)
    {
        if (loaded is null || WhyNoModel(unit) is not null) return;
        Loadout? loadout = LoadoutShownOf(unit);
        Unit? original = gameUnits?.Catalog.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor);
        Loadout? originalLoadout = original is not null && WeaponSetShown(original) is string originalSet ? gameUnits?.Catalog.Loadouts?.GetValueOrDefault(originalSet) : null;
        var originalWeapons = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in gameUnits?.Catalog.Weapons ?? []) originalWeapons.TryAdd(weapon.Descriptor, weapon);
        MainView.Of(this).ModelViewer.OpenUnit(unit, original, loaded.Source, loadout, originalLoadout, WeaponsShown(), originalWeapons,
            HeldBySoldier(unit, loadout), original is null ? null : HeldBySoldier(original, originalLoadout),
            UnitValues.PrefixOf(OpenMod, unit.Descriptor, ModUnit.DefaultNamePrefix));
    }

    /// <summary>
    /// A unit's loadout as the Unit pane shows it: with weapons changed in the Armory, its own (the copy it gets, EZ_...,
    /// is not in the units read until the rules run again).
    /// </summary>
    private Loadout? LoadoutShownOf(Unit unit)
    {
        if (loaded is null) return null;
        return CanChangeUnit(unit) && LoadoutChangesOf(unit) is { Count: > 0 } changes && OriginalLoadoutOf(unit) is Loadout changedFrom
            ? LoadoutRules.Changed(changedFrom, changes, unit.WeaponSet ?? changedFrom.Descriptor)
            : WeaponSetShown(unit) is string set
                ? loaded.Catalog.Loadouts?.GetValueOrDefault(set) ?? gameUnits?.Catalog.Loadouts?.GetValueOrDefault(set)
                : null;
    }

    /// <summary>
    /// The model of the weapon each soldier of a squad holds ("Modele_M16A2"), turret by turret, a soldier for each
    /// weapon of the turret's largest mount (NbWeapons; its other mounts are held by the same soldiers), its first mount's: the squad's own for a weapon it has, else as the game's squads hold it, else as the
    /// weapon whose place it took (as the game shows a weapon no squad holds); null for a unit that is no squad. A squad
    /// has as many soldiers as its Soldiers row says: weapons past them (a launcher) are carried on the first soldiers' backs.
    /// </summary>
    private List<ModelViewer.HeldWeapon>? HeldBySoldier(Unit unit, Loadout? loadout)
    {
        Unit game = GameUnitOf(unit);
        if (loadout is null) return null;
        Data.Units.WeaponLooks? looks = gameUnits?.Catalog.Looks;
        Data.Units.WeaponLooks.Squad? squad = looks?.SquadOf(game.Look?.Depiction);
        Loadout? own = game.WeaponSet is string set ? gameUnits?.Catalog.Loadouts?.GetValueOrDefault(set) : null;
        // a squad a mod adds is only in the files the mod changes: its look and its own weapons are read there
        if (squad is null && loaded?.Catalog.Looks?.SquadOf(game.Look?.Depiction) is Data.Units.WeaponLooks.Squad added)
        {
            looks = loaded.Catalog.Looks;
            squad = added;
            own = game.WeaponSet is string addedSet ? loaded.Catalog.Loadouts?.GetValueOrDefault(addedSet) : null;
        }
        if (looks is null || squad is null) return null;
        var soldiers = new List<ModelViewer.HeldWeapon>();
        // what each soldier's weapon looks like on a back: the backpack's own model for it, else the one held
        var onBack = new List<string>();
        // soldiers come turret by turret, as the game gives them: a turret's mounts are held by the same soldiers (a
        // grenadier's carbine and its grenade launcher), so it has as many as its largest mount, not their sum
        foreach (LoadoutTurret turret in loadout.Turrets)
        {
            ModelViewer.HeldWeapon? weapon = null;
            string? backModel = null;
            foreach (LoadoutMount mount in turret.Mounts)
            {
                string ammunition = mount.Ammunition;
                for (int step = 0; step < 10 && WeaponChangeRules.WeaponsOf(OpenMod).FirstOrDefault(copy => copy.Descriptor == ammunition) is { MadeFrom.Length: > 0 } copy; step++) ammunition = copy.MadeFrom;
                bool itsOwn = own?.Mounts.Any(each => each.WeaponNumber == mount.WeaponNumber && each.Ammunition == ammunition) == true;
                Data.Units.WeaponLooks.Held? held = (itsOwn ? Data.Units.WeaponLooks.HeldBy(squad, mount.WeaponNumber) : null)
                    ?? looks.HeldOf(ammunition) ?? Data.Units.WeaponLooks.HeldBy(squad, mount.WeaponNumber);
                if (held is not null)
                {
                    weapon = new ModelViewer.HeldWeapon(held.Model[(held.Model.LastIndexOf('/') + 1)..], held.Pose);
                    string? back = itsOwn ? Data.Units.WeaponLooks.BackBy(squad, mount.WeaponNumber) : null;
                    backModel = back is null ? weapon.Model : back[(back.LastIndexOf('/') + 1)..];
                    break;
                }
            }
            if (weapon is null) continue;
            int holding = Math.Max(1, turret.Mounts.Max(mount => mount.Count));
            for (int soldier = 0; soldier < holding; soldier++) { soldiers.Add(weapon); onBack.Add(backModel!); }
        }
        // its soldiers (SoldierCount), else its strength for a unit read without them
        if ((unit.Soldiers is int given && given >= 1 ? given : unit.Strength is double strength && strength >= 1 ? (int)strength : (int?)null) is int count
            && soldiers.Count > count)
        {
            for (int extra = count; extra < soldiers.Count && extra - count < count; extra++)
                soldiers[extra - count] = soldiers[extra - count] with { Back = onBack[extra], BackAnchor = squad.BackAnchor };
            soldiers.RemoveRange(count, soldiers.Count - count);
        }
        return soldiers;
    }

    /// <summary>A unit's weapons (WeaponDescriptor_...): its own, or those of the unit a Steel Division 2 defence puts down, which has the same name.</summary>
    private static string? WeaponSetShown(Unit unit) =>
        unit.WeaponSet ?? (unit.Look?.Bunker?.StartsWith("Descriptor_Unit_", StringComparison.Ordinal) == true ? "WeaponDescriptor_" + unit.Look.Bunker["Descriptor_Unit_".Length..] : null);

    /// <summary>
    /// "Change 3D Model…" for a unit: a model of the user's own, or back to its own (see <see cref="OwnModel"/>);
    /// dim with the reason on hover for a unit a mod's own rules make (the Armory does not change it) and for one with no
    /// model.
    /// </summary>
    private MenuChoice? ChangeModelChoice(Unit unit)
    {
        if (!Models.ModelViewer.CanShow(Game) || loaded is null) return null;
        // a unit the mod adds has the look of the unit it is made from
        Unit? copied = CopiedOf(unit);
        // a unit another mod adds in the Armory changes its model there; one a mod's own rules make, in those rules
        string? why = copied is null
            ? Mods.ModStack.RunningFor(Game).LastOrDefault(mod => !ReferenceEquals(mod, OpenMod) && mod.Units.Any(each => each.Descriptor == unit.Descriptor)) is { } maker
                ? Texts.Get("Units.OwnModel.Menu.OtherMod.Tip", ("mod", maker.Name)) : Texts.Get("Units.OwnModel.Menu.ModRules.Tip")
            : (copied.Look?.Depiction ?? copied.Look?.SteelDivisionDepiction) is null ? Texts.Get("Units.OwnModel.Menu.NoModel.Tip") : null;
        return new MenuChoice(Texts.Get("Units.OwnModel.Menu"), () => ChangeModel(unit), IsEnabled: why is null, Tip: why ?? Texts.Get("Units.OwnModel.Menu.Tip"));
    }

    /// <summary>The unit whose look a unit has: for a unit the mod adds, the game's unit it is made from; else the game's own.</summary>
    private Unit? CopiedOf(Unit unit)
    {
        string descriptor = OpenMod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor)?.MadeFrom ?? unit.Descriptor;
        return GameUnits.FirstOrDefault(each => each.Descriptor == descriptor);
    }

    /// <summary>Opens the Change 3D Model window on a unit; Done gives the unit the model chosen, in the open mod.</summary>
    private void ChangeModel(Unit unit)
    {
        if (loaded is null || CopiedOf(unit) is not Unit copied) return;
        if (RefusedBeforeOpening()) return;
        OwnModel? current = OpenMod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor)?.OwnModel
            ?? OpenMod.UnitEdits.FirstOrDefault(each => each.Descriptor == unit.Descriptor)?.OwnModel;
        // a squad's soldiers hold their weapons in its 3D view, as in Show 3D Model
        MainView.Of(this).ChangeModel.Open(unit, copied, loaded.Source, current, KeepModelFile,
            chosen => ChangeUnitValues(unit, values => values.OwnModel = chosen), ModelPickUnits(), HeldBySoldier(unit, LoadoutShownOf(unit)), OwnSquadLists());
    }

    /// <summary>
    /// The units whose model a unit can take in Change 3D Model: the game's, then those the mods add (the source mod's,
    /// those the mods shown add, the open mod's own). A unit the open mod makes has its model as the Armory shows it: the
    /// model it is given, else that of the unit it is made from, as the game's files have no look of its own until the
    /// rules make it. So does a unit another mod that is on makes in its Armory: without it, such a unit was left out
    /// of the list, its look being in none of the files read.
    /// </summary>
    private List<Unit> ModelPickUnits()
    {
        var all = new List<Unit>(GameUnits);
        var known = new HashSet<string>(GameUnits.Select(each => each.Descriptor), StringComparer.Ordinal);
        Unit? GameUnit(string? descriptor) => descriptor is null ? null : GameUnits.FirstOrDefault(each => each.Descriptor == descriptor);
        Dictionary<string, ModUnit> madeByMods = UnitsMadeByMods();
        foreach (Unit each in loaded?.Catalog.Units ?? [])
        {
            if (!known.Add(each.Descriptor)) continue;
            ModUnit? made = madeByMods.GetValueOrDefault(each.Descriptor);
            Unit? lookFrom = made is null ? null : GameUnit(made.OwnModel?.ModelOf) ?? GameUnit(made.MadeFrom);
            all.Add(lookFrom is null ? each : each.WithLook(lookFrom.Look));
        }
        return all;
    }

    /// <summary>The units the mods shown and the open mod make in the Armory, by descriptor; the open mod's win.</summary>
    private Dictionary<string, ModUnit> UnitsMadeByMods()
    {
        var made = new Dictionary<string, ModUnit>(StringComparer.Ordinal);
        if (ArmoryShowsModChanges)
            foreach (Data.Mod mod in Mods.ModStack.RunningFor(Game).Where(mod => !ReferenceEquals(mod, OpenMod)))
                foreach (ModUnit unit in mod.Units) made[unit.Descriptor] = unit;
        foreach (ModUnit unit in OpenMod.Units) made[unit.Descriptor] = unit;
        return made;
    }

    /// <summary>
    /// The squads the mods make with a list of soldier models of their own, by descriptor: Change 3D Model's Game Units
    /// shows that list for them, not the list of the unit they are made from.
    /// </summary>
    private Dictionary<string, Data.Models.SquadModelList> OwnSquadLists() =>
        UnitsMadeByMods().Values.Where(unit => unit.OwnModel is { IsSquadList: true })
            .ToDictionary(unit => unit.Descriptor, unit => new Data.Models.SquadModelList(unit.OwnModel!.SquadModels, unit.OwnModel.SquadLow, unit.OwnModel.SquadUnique), StringComparer.Ordinal);

    /// <inheritdoc/>
    public string? WhyNoModel(Weapon weapon)
    {
        if (!ModelViewer.CanShow(Game)) return Texts.Get("Units.Model.Menu.OtherGame.Tip");
        return null;
    }

    /// <inheritdoc/>
    public void ShowModel(Weapon weapon)
    {
        if (loaded is null || WhyNoModel(weapon) is not null) return;
        MainView.Of(this).ModelViewer.OpenWeapon(weapon.Name, weapon.Descriptor, weapon.Missile, loaded.Source);
    }

    /// <summary>The weapons as the Armory shows them (the open mod's values), by their ammunition's descriptor.</summary>
    private Dictionary<string, Weapon> WeaponsShown()
    {
        var shown = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in loaded?.Catalog.Weapons ?? []) shown.TryAdd(weapon.Descriptor, weapon);
        return shown;
    }
}
