using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>A weapon swapped in brings the salvos the game's units carry of it, as one added does, and takes them along when it goes.</summary>
public class SwapSalvosTests
{
    private const string Charge = "Ammo_Grenade_Satchel_Charge", Launcher = "Ammo_Lance_grenade_Inf", Rifle = "Ammo_FM_M16", Machinegun = "Ammo_MMG_inf", Cannon = "Ammo_Canon_AP", Shell = "Ammo_Canon_HE";

    private static Loadout Of(string name, int[] boxes, params (string Weapon, int Box, int Count)[] places) =>
        new(name, boxes, [.. places.Select((place, at) => new LoadoutTurret(at, "tourelle" + at, LoadoutRules.SquadTurret, [new LoadoutMount(at, 0, place.Weapon, place.Box, place.Count, "", at + 1)]))]);

    private static readonly Loadout Squad = Of("WeaponDescriptor_Squad", [156, 5], (Rifle, 0, 6), (Charge, 1, 1));

    private static readonly Loadout Tank = new("WeaponDescriptor_Tank", [40], [new LoadoutTurret(0, "tourelle1", LoadoutRules.TurningTurret, [new LoadoutMount(0, 0, Cannon, 0, 1, "", 1), new LoadoutMount(0, 1, Shell, 0, 1, "", 2)])]);

    private static readonly Loadout[] Game =
    [
        Squad, Tank, Of("WeaponDescriptor_A", [5, 3], (Charge, 0, 1), (Launcher, 1, 1)), Of("WeaponDescriptor_B", [7, 182], (Charge, 0, 1), (Rifle, 1, 7)),
        Of("WeaponDescriptor_C", [276, 5], (Machinegun, 0, 3), (Charge, 1, 1)), Of("WeaponDescriptor_D", [276], (Machinegun, 0, 3)), Of("WeaponDescriptor_E", [90], (Machinegun, 0, 1)),
    ];

    private static int? Usual(string weapon, int count) => LoadoutRules.UsualSalvos(Game, weapon, count);

    private static List<LoadoutChange> Swapped(Loadout loadout, int turret, List<LoadoutChange> changes, params string[] weapons)
    {
        foreach (string weapon in weapons) LoadoutRules.Swap(loadout, changes, loadout.Turrets[turret].Mounts[0], weapon, Usual);
        return changes;
    }

    private static int BoxOf(Loadout loadout, List<LoadoutChange> changes, int box) => LoadoutRules.Changed(loadout, changes, "").AmmoBoxes[box];

    [Fact]
    public void The_usual_salvos_are_what_most_places_with_as_many_of_the_weapon_have_else_as_many_for_each()
    {
        Assert.Equal(5, Usual(Charge, 1));
        Assert.Equal(3, Usual(Launcher, 1));
        Assert.Equal(90, Usual(Machinegun, 1));
        Assert.Equal(276, Usual(Machinegun, 3));
        // no squad has two: 92 for each, as most of those with three
        Assert.Equal(184, Usual(Machinegun, 2));
        Assert.Equal(26 * 9, Usual(Rifle, 9));
        Assert.Equal(40, Usual(Shell, 1));
        Assert.Null(Usual("Ammo_Nobody_has", 1));
    }

    [Fact]
    public void A_weapon_swapped_in_brings_its_salvos_and_the_next_one_its_own()
    {
        List<LoadoutChange> changes = Swapped(Squad, 1, [], Launcher);
        Assert.Equal([new(LoadoutChange.Swap, 1, 0, Launcher), new(LoadoutChange.Salvos, 0, 1, Number: 3)], changes);
        Assert.Equal(3, BoxOf(Squad, changes, 1));

        Swapped(Squad, 1, changes, Machinegun);
        Assert.Equal(90, BoxOf(Squad, changes, 1));
        // one no unit of the game carries keeps what the box had
        Swapped(Squad, 1, changes, "Ammo_Nobody_has");
        Assert.Equal(5, BoxOf(Squad, changes, 1));
        // the weapon of the game's loadout there again: nothing is changed
        Assert.Empty(Swapped(Squad, 1, changes, Launcher, Charge));
    }

    [Fact]
    public void It_brings_as_many_as_its_place_has_weapons()
    {
        List<LoadoutChange> changes = [new(LoadoutChange.Count, 0, 0, Number: 3)];
        Assert.Equal(276, BoxOf(Squad, Swapped(Squad, 0, changes, Machinegun), 0));
        Assert.Equal(92 * 6, BoxOf(Squad, Swapped(Squad, 0, [], Machinegun), 0));
    }

    [Fact]
    public void Taken_back_the_swap_goes_with_the_salvos_it_brought()
    {
        List<LoadoutChange> changes = Swapped(Squad, 1, [], Launcher);
        LoadoutRules.TakeBack(changes, changes[0], Squad, Usual);
        Assert.Empty(changes);
    }

    [Fact]
    public void Salvos_typed_in_stay_through_a_swap_and_when_it_is_taken_back()
    {
        LoadoutChange typed = new(LoadoutChange.Salvos, 0, 1, Number: 12);
        List<LoadoutChange> changes = Swapped(Squad, 1, [typed], Launcher, Machinegun);
        Assert.Equal(12, BoxOf(Squad, changes, 1));
        LoadoutRules.TakeBack(changes, changes.Single(change => change.Kind == LoadoutChange.Swap), Squad, Usual);
        Assert.Equal([typed], changes);
    }

    [Fact]
    public void A_box_other_weapons_fire_from_keeps_its_salvos() =>
        Assert.Equal([new(LoadoutChange.Swap, 0, 0, Launcher)], Swapped(Tank, 0, [], Launcher));
}
