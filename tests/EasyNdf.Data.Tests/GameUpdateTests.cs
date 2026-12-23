using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>A mod's Armory changes after a game update that took out, renamed or moved what they change.</summary>
public class GameUpdateTests
{
    private const string Tank = "Descriptor_Unit_Tank_US", Jeep = "Descriptor_Unit_Jeep_US", Armored = "Descriptor_Deck_Division_US_Armored_multi";

    private static Unit UnitOf(string descriptor, string? loadout = null) => new() { Descriptor = descriptor, Name = descriptor["Descriptor_Unit_".Length..], Side = "NATO", Nation = "US", Cost = 100, WeaponSet = loadout };

    private static Division DivisionOf() => new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T", ActivationPoints = 50, Summary = "The game's" };

    private static void Update(Mod mod, List<Division> divisions, params Unit[] units) =>
        ArmoryPresets.Update(mod, divisions, new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: units);

    private static List<string> RulesOf(Mod mod) => [.. ArmoryPresets.RulesOf(mod).Select(rule => rule!.ToJsonString())];

    [Fact]
    public void A_unit_the_game_no_longer_has_keeps_its_rules_and_the_rest_can_still_be_changed()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Cost = 150 });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Jeep, Cost = 20 });
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        Update(mod, [], UnitOf(Tank), UnitOf(Jeep));
        List<string> before = RulesOf(mod);

        UnitEdit.For(mod, Jeep).Cost = 30;
        Update(mod, [], UnitOf(Jeep));
        UnitEdit.For(mod, Jeep).Cost = 20;
        Update(mod, [], UnitOf(Jeep));

        Assert.Equal(before.Order(), RulesOf(mod).Order());
        LostChanges lost = LostChanges.Of(mod, [], [UnitOf(Jeep)], [], null);
        Assert.Equal((Tank, LostKind.Unit), (Assert.Single(lost.Missing).Descriptor, lost.Missing[0].Kind));
        Assert.Equal([Tank, "Descriptor_Unit_EZ_Hunter_US"], lost.Missing[0].Own.Order(StringComparer.Ordinal).Reverse());
        // the game has it again (another source chosen): made from it, nothing twice
        Update(mod, [], UnitOf(Tank), UnitOf(Jeep));
        Assert.Equal(before, RulesOf(mod));
    }

    [Fact]
    public void A_change_to_a_unit_the_game_no_longer_has_can_be_deleted_or_made_editable()
    {
        foreach (bool delete in new[] { true, false })
        {
            var mod = new Mod { Name = "My mod" };
            mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Cost = 150 });
            Update(mod, [], UnitOf(Tank));
            JsonNode rule = ArmoryPresets.RulesOf(mod).First(each => (string?)each?["Kind"] == "Edit")!;

            if (delete) ArmoryPresets.TakeBack(mod, [], [rule]);
            else ArmoryPresets.MakeEditable(mod, [], rule);
            Update(mod, [], UnitOf(Jeep));

            Assert.Empty(mod.UnitEdits);
            Assert.Equal(!delete, ArmoryPresets.RulesOf(mod).Any(each => (string?)each?["Kind"] == "Edit"));
            Assert.DoesNotContain(ArmoryPresets.RulesOf(mod), ArmoryPresets.IsLocked);
        }
    }

    [Fact]
    public void A_division_the_game_no_longer_has_keeps_its_rules_until_one_is_deleted()
    {
        List<Division> game = [DivisionOf()];
        var mod = new Mod { Name = "My mod" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = 70);
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.Summary = "Mine");
        Update(mod, game);
        List<string> before = RulesOf(mod);

        Update(mod, []);
        Assert.Equal(before, RulesOf(mod));

        ArmoryPresets.TakeBack(mod, [], [ArmoryPresets.RulesOf(mod).First(rule => (string?)rule?["Kind"] != "Group")]);
        Update(mod, []);
        Assert.Empty(RulesOf(mod));
        Assert.Empty(mod.Divisions);
    }

    [Fact]
    public void A_division_change_to_a_unit_the_game_no_longer_has_keeps_its_rule_and_does_not_put_the_unit_in()
    {
        Division division = DivisionOf() with { Units = [new DivisionUnit { Unit = Tank, Cards = 1, UnitsPerCard = 4 }, new DivisionUnit { Unit = Jeep, Cards = 1, UnitsPerCard = 4 }] };
        var mod = new Mod { Name = "My mod" };
        mod.Divisions.Add(new ModDivision { Descriptor = Armored, StartsFrom = Armored, ActivationPoints = 70, Added = [new DivisionUnit { Unit = Tank, Cards = 4, UnitsPerCard = 4 }] });
        Update(mod, [division], UnitOf(Tank), UnitOf(Jeep));
        List<string> before = RulesOf(mod);

        Update(mod, [division with { Units = [division.Units[1]] }], UnitOf(Jeep));

        Assert.Equal(before, RulesOf(mod));
        Assert.DoesNotContain(before, rule => rule.Contains("UnitIn:", StringComparison.Ordinal));
        // one the mod put in itself is still put in: the export says it is gone
        mod.Divisions[0].Added.Add(new DivisionUnit { Unit = "Descriptor_Unit_Gone_US", Cards = 1, UnitsPerCard = 1 });
        Update(mod, [division with { Units = [division.Units[1]] }], UnitOf(Jeep));
        Assert.Contains(RulesOf(mod), rule => rule.Contains("UnitIn:Descriptor_Unit_Gone_US", StringComparison.Ordinal));
    }

    [Fact]
    public void Names_no_file_makes_are_found_with_what_names_them()
    {
        var texts = new Dictionary<string, string>
        {
            ["DivisionRules.ndf"] = "Division_A_Rule is TRule\n(\n  // $/GFX/Unit/Descriptor_Unit_Old\n  UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Gone\n  UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Tank\n)",
            ["TacticalUnits.ndf"] = "export Descriptor_Unit_Tank is TEntity\n(\n  Default = $/GFX/Weapon/WeaponDescriptor_Tank\n  Skill = $/GFX/EffectCapacity/Capacite_Choc\n)",
            ["WeaponDescriptor.ndf"] = "export WeaponDescriptor_Tank is TWeapon\n(\n  Ammunition = $/GFX/Weapon/Ammo_Gone\n)",
            ["Ammunition.ndf"] = "export Ammo_Gun is TAmmo()", ["AmmunitionMissiles.ndf"] = "", ["CapaciteList.ndf"] = "export Capacite_Choc is TCapacite()",
        };
        Assert.Equal([new MissingName("DivisionRules.ndf", "Division_A_Rule", MissingKind.Unit, "Descriptor_Unit_Gone"), new MissingName("WeaponDescriptor.ndf", "WeaponDescriptor_Tank", MissingKind.Weapon, "Ammo_Gone")],
            MissingNames.Find(texts.GetValueOrDefault, _ => true));
        // a file whose rules did not run may make it
        Assert.Equal([MissingKind.Unit], MissingNames.Find(texts.GetValueOrDefault, file => file != "Ammunition.ndf").Select(name => name.Kind));
    }

    private static Loadout LoadoutOf(string name, params string[][] turrets)
    {
        int box = 0;
        return new Loadout(name, [.. turrets.SelectMany(turret => turret).Select(_ => 10)],
            [.. turrets.Select((turret, at) => new LoadoutTurret(at, "tourelle" + (at + 1), LoadoutRules.SquadTurret, [.. turret.Select((weapon, place) => new LoadoutMount(at, place, weapon, box++, 1, "", box))]) { Bone = at + 1 })]);
    }

    private static Mod Changing(Loadout loadout, params LoadoutChange[] changes)
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, LoadoutChanges = [.. changes], LoadoutFrom = loadout.Descriptor });
        LoadoutPlaces.Remember(mod, new Dictionary<string, Loadout> { [loadout.Descriptor] = loadout });
        return mod;
    }

    private static List<LoadoutPlaces.Followed> Follow(Mod mod, Loadout now) =>
        LoadoutPlaces.Follow(mod, [UnitOf(Tank, now.Descriptor)], new Dictionary<string, Loadout> { [now.Descriptor] = now }, (turret, mount, _) => "text " + turret + mount);

    [Fact]
    public void Weapon_changes_follow_their_weapons_when_an_update_swaps_them()
    {
        Loadout was = LoadoutOf("L", ["HE", "AP"]), now = LoadoutOf("L", ["AP", "HE"]);
        Mod mod = Changing(was, new(LoadoutChange.Swap, 0, 0, "New_HE"), new(LoadoutChange.Count, 0, 1, Number: 3), new(LoadoutChange.Salvos, 0, 0, Number: 40));

        LoadoutPlaces.Followed followed = Assert.Single(Follow(mod, now));

        Assert.Equal([("HE", 0, 1), ("AP", 1, 0)], followed.Weapons.Select(move => (move.Weapon, move.Place, move.NowPlace)));
        Assert.Equal(["New_HE", "AP"], LoadoutRules.Changed(now, mod.UnitEdits[0].LoadoutChanges, "x").Mounts.Select(mount => mount.Ammunition).Order(StringComparer.Ordinal).Reverse());
        Loadout changed = LoadoutRules.Changed(now, mod.UnitEdits[0].LoadoutChanges, "x");
        Assert.Equal(["AP", "New_HE"], changed.Mounts.Select(mount => mount.Ammunition));
        Assert.Equal([3, 1], changed.Mounts.Select(mount => mount.Count));
        Assert.Equal(40, changed.AmmoBoxes[1]);
        // and stay there
        Assert.Empty(Follow(mod, now));
    }

    [Fact]
    public void A_weapon_renamed_in_its_place_keeps_its_change_and_one_taken_off_the_unit_loses_it()
    {
        Mod renamed = Changing(LoadoutOf("L", ["Kokon"]), new LoadoutChange(LoadoutChange.Swap, 0, 0, "Mine"));
        Assert.Empty(Follow(renamed, LoadoutOf("L", ["Kokon_x12"])));
        Assert.Equal("Mine", renamed.UnitEdits[0].LoadoutChanges[0].Ammunition);

        Mod gone = Changing(LoadoutOf("L", ["Gun"], ["Missile"]), new(LoadoutChange.Swap, 1, 0, "Mine"), new(LoadoutChange.Count, 0, 0, Number: 2));
        Assert.True(Assert.Single(Assert.Single(Follow(gone, LoadoutOf("L", ["Gun"]))).Weapons) is { Weapon: "Missile", IsGone: true });
        Assert.Equal(LoadoutChange.Count, Assert.Single(gone.UnitEdits[0].LoadoutChanges).Kind);
    }

    [Fact]
    public void A_turret_the_mod_adds_stays_after_the_units_own_when_an_update_gives_it_another()
    {
        Mod mod = Changing(LoadoutOf("L", ["Rifle"]),
            new(LoadoutChange.NewTurret, 1, 0, MountText: LoadoutRules.NewTurretText(LoadoutRules.SquadTurret, 2)),
            new(LoadoutChange.Add, 1, 0, "Mine", LoadoutRules.NewMountText("Mine", "E", 1), 4));
        Loadout now = LoadoutOf("L", ["Rifle"], ["Flash"]);

        Follow(mod, now);

        Loadout changed = LoadoutRules.Changed(now, mod.UnitEdits[0].LoadoutChanges, "x");
        Assert.Equal(["Rifle", "Flash", "Mine"], changed.Mounts.Select(mount => mount.Ammunition));
        Assert.Contains("YulBoneOrdinal = 4", mod.UnitEdits[0].LoadoutChanges[0].MountText);
    }

    [Fact]
    public void Changes_go_to_the_units_loadout_when_an_update_renames_it()
    {
        Mod mod = Changing(LoadoutOf("Old", ["Rifle", "Rocket"]), new LoadoutChange(LoadoutChange.Remove, 0, 1, MountText: "old text"));

        Follow(mod, LoadoutOf("New", ["Rocket", "Rifle"]));

        UnitEdit edit = mod.UnitEdits[0];
        Assert.Equal("New", edit.LoadoutFrom);
        Assert.Equal((0, 0), (edit.LoadoutChanges[0].Turret, edit.LoadoutChanges[0].Mount));
        Assert.Equal("text New0", edit.LoadoutChanges[0].MountText);
    }
}
