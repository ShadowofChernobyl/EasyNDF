using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Copies of a unit, weapon or division the mod changes, once the rules of that change are made editable: those run after
/// the Armory's from then on, and the copies stay as they were.
/// </summary>
public class CopiesKeptTests
{
    private const string Tank = "Descriptor_Unit_Tank_US", Copy = "Descriptor_Unit_EZ_Copy_US", TankLoadout = "WeaponDescriptor_Tank_US", Gun = "Ammo_Gun";

    private static Unit GameTank() => new()
    {
        Descriptor = Tank, Name = "TANK", File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO", Cost = 100, Strength = 10, Optics = 50, WeaponSet = TankLoadout, Specialties = [], Abilities = [],
    };

    private static Weapon GameGun(string descriptor = Gun, string picture = "Texture_Gun") => new()
    {
        Descriptor = descriptor, File = "Ammunition.ndf", Name = "Gun", PictureTexture = picture, Traits = ["STAT"], ShownOnMount = true,
    };

    private static Loadout GameLoadout() =>
        new(TankLoadout, [40], [new LoadoutTurret(0, "tourelle1", LoadoutRules.TurningTurret, [new LoadoutMount(0, 0, Gun, 0, 1, "", 1)])]);

    private static void Update(Mod mod, IReadOnlyList<Division>? divisions = null) => ArmoryPresets.Update(mod, divisions ?? [], new TextCatalog(), unit => unit, part => part.ToString(),
        gameUnits: [GameTank()], gameWeapons: [GameGun(), GameGun("Ammo_Other", "Texture_Other")], gameLoadouts: new Dictionary<string, Loadout> { [TankLoadout] = GameLoadout() });

    private static List<JsonNode> Rules(Mod mod) => [.. ArmoryPresets.RulesOf(mod).OfType<JsonNode>().Where(rule => (string?)rule["Kind"] != "Group")];

    private static JsonNode RuleOf(Mod mod, string key, string of) => Rules(mod).First(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[key] == of);

    /// <summary>What a rule sets a property to; null when it does not.</summary>
    private static string? SetTo(JsonNode rule, string property) =>
        (string?)(rule["Actions"] as JsonArray ?? []).FirstOrDefault(action => ((string?)action!["Target"])!.Split(" > ")[^1] == property)?["Value"];

    [Fact]
    public void A_unit_made_from_a_changed_one_keeps_the_change_and_its_own_values()
    {
        var mod = new Mod { Name = "Test" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Cost = 300, Strength = 20 });
        // its cost is the game's again, which the change must not take from it
        mod.Units.Add(new ModUnit { Descriptor = Copy, MadeFrom = Tank, Name = "Copy", Cost = 100 });
        Update(mod);

        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, UnitChangeRules.UnitKey, Tank), [GameTank()]);
        Update(mod);

        Assert.Empty(mod.UnitEdits);
        Unit made = mod.Units.Single().Apply(GameTank());
        Assert.Equal((100.0, 20.0), (made.Cost, made.Strength));
        JsonNode clone = Rules(mod).Single(rule => (string?)rule["Kind"] == "Clone");
        Assert.True(ArmoryPresets.IsLocked(clone));
        Assert.Contains("20", clone["Actions"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_unit_made_from_a_changed_one_keeps_what_a_specialty_of_the_mod_adds_to_the_change()
    {
        var mod = new Mod { Name = "Test", Specialties = [new ModSpecialty { Name = "_mine", Title = "Mine", GameTexture = "Texture_Icon", Values = [new(UnitField.Cost, SpecialtyValue.Add, 10)] }] };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Cost = 300, Specialties = ["_mine"] });
        mod.Units.Add(new ModUnit { Descriptor = Copy, MadeFrom = Tank, Name = "Copy" });
        Update(mod);

        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, UnitChangeRules.UnitKey, Tank), [GameTank()]);

        Assert.Equal(310, mod.Units.Single().Cost);
        Assert.Equal(["_mine"], mod.Units.Single().Specialties!);
    }

    [Fact]
    public void A_unit_made_from_one_with_other_weapons_gets_them_in_a_loadout_of_its_own_with_the_mods_weapons_given_to_it()
    {
        var mod = new Mod { Name = "Test" };
        LoadoutChange[] changes = [new(LoadoutChange.Swap, 0, 0, "Ammo_Other")];
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, LoadoutFrom = TankLoadout, LoadoutChanges = [.. changes] });
        mod.Units.Add(new ModUnit { Descriptor = Copy, MadeFrom = Tank, Name = "Copy" });
        string tanksOwn = LoadoutRules.OwnLoadoutName(Tank, "EZ"), copysOwn = LoadoutRules.OwnLoadoutName(Copy, "EZ");
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Given", MadeFrom = "Ammo_Other", File = "Ammunition.ndf", Name = "Given", Loadouts = [tanksOwn] });
        Update(mod);

        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, UnitChangeRules.UnitKey, Tank), [GameTank()]);

        ModUnit copy = mod.Units.Single();
        Assert.Equal(TankLoadout, copy.LoadoutFrom);
        Assert.Equal(changes, copy.LoadoutChanges);
        Assert.Equal([tanksOwn, copysOwn], mod.Weapons.Single().Loadouts);
    }

    [Fact]
    public void A_copy_of_a_changed_weapon_keeps_the_change()
    {
        var mod = new Mod { Name = "Test" };
        WeaponEdit edit = WeaponEdit.For(mod, Gun);
        edit.Give(WeaponField.Damage, 3);
        edit.Give(WeaponField.AccuracyMoving, 55);
        edit.Picture = "Texture_Changed";
        var copy = new ModWeapon { Descriptor = "Ammo_EZ_First", MadeFrom = Gun, File = "Ammunition.ndf", Name = "First" };
        copy.Give(WeaponField.Damage, 9);
        mod.Weapons.Add(copy);
        // on a unit given the copy, it shows the changed picture before and after
        string? Shown() => WeaponChangeRules.MountValuesFor(mod, [GameGun()])("Ammo_EZ_First").Select(each => each.Value).FirstOrDefault(value => value.Contains("Texture_", StringComparison.Ordinal));
        Update(mod);
        Assert.Contains("Texture_Changed", Shown(), StringComparison.Ordinal);

        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, WeaponChangeRules.WeaponKey, Gun));

        Assert.Empty(mod.WeaponEdits);
        Assert.Equal((9.0, 55.0), (mod.Weapons.Single().Given(WeaponField.Damage), mod.Weapons.Single().Given(WeaponField.AccuracyMoving)));
        Assert.Contains("Texture_Changed", Shown(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_of_a_new_weapon_is_still_made_and_units_keep_the_new_weapons_name_and_picture()
    {
        var mod = new Mod { Name = "Test" };
        var first = new ModWeapon { Descriptor = "Ammo_EZ_First", MadeFrom = Gun, File = "Ammunition.ndf", Name = "First", Picture = "Texture_First" };
        first.Give(WeaponField.Damage, 9);
        mod.Weapons.Add(first);
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Second", MadeFrom = "Ammo_EZ_First", File = "Ammunition.ndf", Name = "Second" });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, LoadoutFrom = TankLoadout, LoadoutChanges = [new(LoadoutChange.Swap, 0, 0, "Ammo_EZ_First")] });
        Update(mod);
        string Weapons() => Rules(mod).Single(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == Tank && rule["Actions"]?.ToJsonString().Contains("Ammunition", StringComparison.Ordinal) == true)["Actions"]!.ToJsonString();
        string before = Weapons();
        Assert.Contains("Texture_First", before, StringComparison.Ordinal);

        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, WeaponChangeRules.WeaponKey, "Ammo_EZ_First"));
        Update(mod);

        ModWeapon second = Assert.Single(mod.Weapons);
        Assert.Equal((Gun, 9.0, "Texture_First"), (second.MadeFrom, second.Given(WeaponField.Damage), second.Picture));
        Assert.Contains(Rules(mod), rule => (string?)rule["Kind"] == "Clone" && (string?)rule["Params"]!["NewName"] == "Ammo_EZ_Second" && (string?)rule["Params"]!["Source"] == Gun && ArmoryPresets.IsLocked(rule));
        Assert.Equal(before, Weapons());

        // also in the mod as its file keeps it; and once its rules are deleted, no unit is given what no longer exists
        Mod read = ModFiles.Read(ModFiles.StoredText(mod), "Test.mod.json").Single();
        Assert.Contains(WeaponChangeRules.WeaponsOf(read), weapon => weapon.Descriptor == "Ammo_EZ_First");
        ModPreset weapons = ArmoryPresets.Of(mod, ArmoryPart.Weapons)!;
        foreach (JsonNode? rule in weapons.Rules.Where(rule => !ArmoryPresets.IsLocked(rule)).ToList()) weapons.Rules.Remove(rule);
        Assert.DoesNotContain(WeaponChangeRules.WeaponsOf(mod), weapon => weapon.Descriptor == "Ammo_EZ_First");
    }

    private static DivisionUnit Has(string unit) => new() { Unit = unit, Cards = 2, UnitsPerCard = 4, VeterancyMultipliers = [1.0, 0.6, 0, 0] };

    private static List<Division> Divisions() =>
    [
        new() { Descriptor = "Descriptor_Deck_Division_Armored_multi", Name = "Armored", RuleName = "Armored_Rule", Country = "US", Side = "NATO", IsForMultiplayer = true, Units = [Has("Tank"), Has("Rifles")], StandoutUnits = ["Tank", "Rifles"] },
        new() { Descriptor = "Descriptor_Deck_Division_Infantry_multi", Name = "Infantry", RuleName = "Infantry_Rule", Country = "US", Side = "NATO", IsForMultiplayer = true, Units = [Has("Truck")] },
    ];

    [Fact]
    public void A_new_divisions_rules_kept_by_hand_stay_before_the_changes_to_the_division_it_was_copied_from()
    {
        var mod = new Mod { Name = "Test" };
        List<Division> game = Divisions();
        string made = DivisionChanges.Duplicate(mod, game, game[0].Descriptor, "Copied");
        DivisionChanges.AddUnits(mod, game, game[0].Descriptor, ["Truck"]);
        Update(mod, game);

        ArmoryPresets.MakeEditable(mod, game, RuleOf(mod, DivisionChangeRules.DivisionKey, made));
        Update(mod, game);

        List<JsonNode> rules = [.. ArmoryPresets.Of(mod, ArmoryPart.Divisions)!.Rules.OfType<JsonNode>()];
        int lastOfNew = rules.FindLastIndex(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == made);
        int firstOfChange = rules.FindIndex(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == game[0].Descriptor);
        Assert.False(ArmoryPresets.IsLocked(rules[lastOfNew]));
        Assert.True(ArmoryPresets.IsLocked(rules[firstOfChange]));
        Assert.True(lastOfNew < firstOfChange);
        // the change's rules are not in the group of those before them
        Assert.Contains(rules.Skip(lastOfNew + 1).Take(firstOfChange - lastOfNew - 1), rule => (string?)rule["Kind"] == "Group");
    }

    [Fact]
    public void A_unit_taken_out_by_rules_kept_by_hand_stays_out_of_the_signature_units()
    {
        var mod = new Mod { Name = "Test" };
        List<Division> game = Divisions();
        DivisionChanges.RemoveUnit(mod, game, game[0].Descriptor, "Tank");
        Update(mod, game);
        JsonNode Standouts() => Rules(mod).Single(rule => SetTo(rule, "StandoutUnits") is not null);
        string? before = SetTo(Standouts(), "StandoutUnits");
        Assert.DoesNotContain("Tank", before, StringComparison.Ordinal);

        ArmoryPresets.MakeEditable(mod, game, Rules(mod).First(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == "UnitOut:Tank"));
        Update(mod, game);

        Assert.Equal(before, SetTo(Standouts(), "StandoutUnits"));
    }

    [Fact]
    public void A_unit_copied_from_one_with_a_3D_model_of_the_users_own_files_the_model_under_a_key_of_its_own()
    {
        var mod = new Mod { Name = "Test" };
        var model = new OwnModel { Key = "EZ_Tank_US", Folder = "Assets/3D/Units/US/EZ_Tank_US", CopiedKey = "Tank_US", Files = [new(@"C:\kept\Tank.fbx", "Tank.fbx", "High")] };
        var edit = new UnitEdit { Descriptor = Tank, OwnModel = model };
        mod.UnitEdits.Add(edit);
        var copy = new ModUnit { Descriptor = Copy, MadeFrom = Tank, Name = "Copy" };
        copy.TakeWhereKept(edit);
        mod.Units.Add(copy);

        Update(mod);
        Assert.Equal(("EZ_Tank_US", "EZ_Copy_US"), (mod.UnitEdits.Single().OwnModel!.Key, mod.Units.Single().OwnModel!.Key));
        // the files are the same ones, copied to the same place
        Assert.Equal((model.Folder, "Tank.fbx"), (mod.Units.Single().OwnModel!.Folder, mod.Units.Single().OwnModel!.Files.Single().Name));

        // a copy that takes the model only when the change's rules are made editable
        mod.Units.Single().OwnModel = null;
        ArmoryPresets.MakeEditable(mod, [], RuleOf(mod, UnitChangeRules.UnitKey, Tank), [GameTank()]);
        Assert.Equal("EZ_Copy_US", mod.Units.Single().OwnModel!.Key);
    }
}
