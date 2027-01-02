using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Deleting the Armory's rules on the Mods tab: the change a rule comes from is taken back, wherever it was made, so the rule
/// is not made again at once; and what goes with it is known before. The game is the one of <see cref="WeaponTraitTests"/>,
/// its units with two specialties, in one division.
/// </summary>
public class ArmoryTakeBackTests
{
    private const string Gun = "Ammo_Canon_AP_1", Shell = "Ammo_Canon_HE_1", Tank = "Descriptor_Unit_Tank_US", OtherTank = "Descriptor_Unit_Other_US", Radar = "Descriptor_Unit_Radar_US", Howitzer = "Descriptor_Unit_Howitzer_US",
        Armored = "Descriptor_Deck_Division_US_Armored_multi";

    private static readonly List<Division> Divisions =
    [
        new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T", ActivationPoints = 50, Units = [new DivisionUnit { Unit = Tank, Cards = 2, UnitsPerCard = 1 }], StandoutUnits = [Tank] },
    ];

    private static UnitCatalog Game(TemporaryFolder temp)
    {
        Dictionary<string, string> texts = WeaponTraitTests.Files();
        const string units = "Generated/Gameplay/TacticalUnits.ndf";
        texts[units] = texts[units].Replace("TGenericMovementModuleDescriptor(", "TUnitUIModuleDescriptor( SpecialtiesList = ['_ifv', '_leader'] UnitRole = 'tank_A' ),\n        TGenericMovementModuleDescriptor(", StringComparison.Ordinal);
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, texts);
        using var files = new GameDataFiles(zip);
        return UnitReader.Read(files, GameTitle.Warno, WeaponTraitTests.Words);
    }

    private static void Update(Mod mod, UnitCatalog game) => ArmoryPresets.Update(mod, Divisions, new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: game.Units, gameWeapons: game.Weapons,
        gameLoadouts: game.Loadouts, armorLevels: game.ArmorLevels, gameTraits: game.Traits);

    private static ArmoryOrigins Origins(Mod mod, UnitCatalog game) => new(mod, Divisions, game.Units, game.Weapons!, game.Loadouts, game.ArmorLevels);

    private static ArmoryTakeBack Plan(Mod mod, UnitCatalog game, params JsonNode?[] rules) => new(mod, rules, each => Origins(each, game), each => Update(each, game));

    private static string? Of(JsonNode? rule, string key) => (string?)rule?[DivisionChangeRules.ArmoryKey]?[key];

    /// <summary>A rule by the unit or the weapon it is for, or by its change.</summary>
    private static JsonNode RuleFor(Mod mod, string name) =>
        ArmoryPresets.RulesOf(mod).First(rule => ArmoryTakeBack.IsRule(rule) && (Of(rule, UnitChangeRules.UnitKey) == name || Of(rule, WeaponChangeRules.WeaponKey) == name || Of(rule, DivisionChangeRules.ChangeKey) == name))!;

    private static List<string> With(ArmoryTakeBack plan) => [.. plan.Others().Select(other => other.Subject.Name + (other.Goes ? "" : " stays")).Order(StringComparer.Ordinal)];

    /// <summary>The changes taken back and the rules made again, as the Mods tab does; what was picked is then gone.</summary>
    private static void Apply(ArmoryTakeBack plan, Mod mod, UnitCatalog game)
    {
        plan.Apply();
        Update(mod, game);
        Assert.Empty(plan.Staying);
    }

    private static ModSpecialty Dearer(string specialty) => new() { Name = specialty, Title = specialty, EditsGame = true, KeepsTexts = true, Values = [new(UnitField.Cost, SpecialtyValue.Add, 5)] };

    [Fact]
    public void A_units_rule_from_a_weapons_trait_takes_the_trait_off_the_weapon()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()] };
        WeaponTraitTests.Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        Update(mod, game);
        string before = ModFiles.StoredText(mod);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Tank));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.TraitOnWeapon, Gun, "overcharged")], plan.Changes);
        // the other unit with the gun goes with it; the gun itself is what the change was made to
        Assert.Equal([OtherTank], With(plan));
        Assert.Equal([OtherTank, Tank], plan.Of(plan.Changes[0]).Where(each => each.Subject.Kind == ArmorySubjectKind.Unit).Select(each => each.Subject.Name).Order(StringComparer.Ordinal));
        Assert.Equal((210, 200), (plan.Before.UnitMade(Tank)!.Cost, plan.After.UnitMade(Tank)!.Cost));
        // asking changes nothing
        Assert.Equal(before, ModFiles.StoredText(mod));

        Apply(plan, mod, game);

        // the trait itself stays in the mod, to be used again
        Assert.Equal("overcharged", Assert.Single(mod.WeaponTraits).Name);
        Assert.Empty(mod.WeaponEdits);
        Assert.All(ArmoryPresets.RulesOf(mod).Where(ArmoryTakeBack.IsRule), rule => Assert.True(WeaponTraitChangeRules.IsTraitRule(rule)));
    }

    [Fact]
    public void A_unit_with_a_change_of_its_own_too_has_both_taken_back_and_one_that_is_not_picked_keeps_its_own()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()], UnitEdits = [new() { Descriptor = Tank, Speed = 50 }] };
        WeaponTraitTests.Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        Update(mod, game);

        Assert.Equal([new(ArmoryChangeKind.Unit, Tank), new(ArmoryChangeKind.TraitOnWeapon, Gun, "overcharged")], Plan(mod, game, RuleFor(mod, Tank)).Changes);
        ArmoryTakeBack other = Plan(mod, game, RuleFor(mod, OtherTank));
        Assert.Equal([new ArmoryChange(ArmoryChangeKind.TraitOnWeapon, Gun, "overcharged")], other.Changes);
        Assert.Equal([Tank + " stays"], With(other));

        Apply(other, mod, game);

        Assert.Equal(50, Assert.Single(mod.UnitEdits).Speed);
        Assert.Equal(Tank, Of(Assert.Single(ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules, ArmoryTakeBack.IsRule), UnitChangeRules.UnitKey));
    }

    [Fact]
    public void A_units_rule_from_a_changed_specialty_gives_the_specialty_back_as_the_game_has_it()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", Specialties = [Dearer("_ifv")] };
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Tank));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.Specialty, "_ifv")], plan.Changes);
        Assert.Equal([Howitzer, OtherTank, Radar], With(plan));
        Apply(plan, mod, game);
        Assert.Empty(mod.Specialties);
        Assert.Empty(ArmoryPresets.RulesOf(mod));
    }

    [Fact]
    public void A_deleted_specialty_comes_back_on_every_unit_it_was_taken_off()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        // as Delete Specialty leaves it: out of the game's list, and off its units; one of them has a change of its own too
        var mod = new Mod { Name = "My mod", Specialties = [new() { Name = "_ifv", Title = "IFV", EditsGame = true, KeepsTexts = true, Removed = true, TakenFrom = [.. game.Units.Select(unit => unit.Descriptor)] }] };
        mod.UnitEdits = [.. game.Units.Select(unit => new UnitEdit { Descriptor = unit.Descriptor, Specialties = ["_leader"], Cost = unit.Descriptor == OtherTank ? 300 : null })];
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Tank));

        // the unit's own change is nothing but the specialty deleted
        Assert.Equal([new ArmoryChange(ArmoryChangeKind.Specialty, "_ifv")], plan.Changes);
        Assert.Equal([Howitzer, OtherTank + " stays", Radar], With(plan));
        Apply(plan, mod, game);
        Assert.Empty(mod.Specialties);
        Assert.Equal((OtherTank, 300, null), (Assert.Single(mod.UnitEdits).Descriptor, mod.UnitEdits[0].Cost, mod.UnitEdits[0].Specialties));
    }

    [Fact]
    public void Deleting_a_specialty_of_the_mods_own_takes_it_off_its_units()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", Specialties = [new() { Name = "slat", Title = "Slat Armor", GameTexture = "T", Values = [new(UnitField.FrontArmor, SpecialtyValue.Add, 1)] }] };
        mod.UnitEdits = [new() { Descriptor = Tank, Specialties = ["_ifv", "_leader", "slat"] }, new() { Descriptor = OtherTank, Specialties = ["_leader", "slat"] }];
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Tank_US", Name = "EZ TANK", MadeFrom = Tank, Specialties = ["slat"] });
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, "Specialty:slat"));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.Specialty, "slat")], plan.Changes);
        Assert.Equal(["Descriptor_Unit_EZ_Tank_US stays", OtherTank + " stays", Tank], With(plan));
        Apply(plan, mod, game);
        // WARNO closes when its Armory opens while a unit has a specialty that is not in its list
        Assert.DoesNotContain(ArmoryPresets.RulesOf(mod), rule => rule!.ToJsonString().Contains("slat", StringComparison.Ordinal));
        Assert.Equal(OtherTank, Assert.Single(mod.UnitEdits).Descriptor);
    }

    [Fact]
    public void A_deleted_trait_comes_back_on_every_weapon_it_was_taken_off()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod" };
        ModWeaponTrait.Delete(mod, "MOTION", game.Traits!["MOTION"], game.Weapons!);
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Shell));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.WeaponTrait, "MOTION")], plan.Changes);
        Assert.Equal(["Ammo_Canon_AP_2"], With(plan));
        Apply(plan, mod, game);
        Assert.Empty(mod.WeaponTraits);
        Assert.Empty(mod.WeaponEdits);
        Assert.Empty(ArmoryPresets.RulesOf(mod));
    }

    [Fact]
    public void A_changed_trait_of_the_games_goes_with_the_rules_of_its_weapons_and_their_units()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        ModWeaponTrait motion = ModWeaponTrait.FromGame(game.Traits!["MOTION"]);
        (motion.IsAsGame, motion.Values, motion.UnitValues) = (false, [new(WeaponField.Damage, SpecialtyValue.Multiply, 2)], [new(UnitField.Cost, SpecialtyValue.Add, 10)]);
        var mod = new Mod { Name = "My mod", WeaponTraits = [motion] };
        Update(mod, game);

        foreach (string picked in new[] { Tank, Shell, "WeaponTrait:MOTION" })
        {
            ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, picked));

            Assert.Equal([new ArmoryChange(ArmoryChangeKind.WeaponTrait, "MOTION")], plan.Changes);
            Assert.Equal(new[] { "Ammo_Canon_AP_2", Shell, Radar, Tank }.Where(name => name != picked).Order(StringComparer.Ordinal), With(plan));
        }
        Apply(Plan(mod, game, RuleFor(mod, Shell)), mod, game);
        Assert.Empty(ArmoryPresets.RulesOf(mod));
    }

    [Fact]
    public void A_weapons_own_rule_takes_its_whole_change_back_and_its_units_go_with_it()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()] };
        WeaponTraitTests.Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]).Give(WeaponField.Range, 2500);
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Gun));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.Weapon, Gun)], plan.Changes);
        Assert.Equal([OtherTank, Tank], With(plan));
        Assert.Equal((2500, 2000), (plan.Before.WeaponMade(Gun)!.Range, plan.After.WeaponMade(Gun)!.Range));
        Assert.Contains("overcharged", plan.Before.WeaponMade(Gun)!.Traits);
        Apply(plan, mod, game);
        Assert.Empty(mod.WeaponEdits);
    }

    [Fact]
    public void A_units_weapon_changes_taken_back_leave_no_rule_for_the_loadout_it_had_of_its_own()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        string own = LoadoutRules.OwnLoadoutName(Tank);
        var mod = new Mod { Name = "My mod", Weapons = [new ModWeapon { Descriptor = "Ammo_EZ_Copy", MadeFrom = Gun, File = "Ammunition.ndf", Name = "Copy", Loadouts = ["WeaponDescriptor_Tank_US", own] }] };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, LoadoutFrom = "WeaponDescriptor_Tank_US", LoadoutChanges = [new(LoadoutChange.Salvos, 0, 0, Number: 5)] });
        Update(mod, game);

        Apply(Plan(mod, game, RuleFor(mod, Tank)), mod, game);

        Assert.Equal(["WeaponDescriptor_Tank_US"], mod.Weapons[0].Loadouts);
        Assert.DoesNotContain(ArmoryPresets.RulesOf(mod), rule => rule!.ToJsonString().Contains(own, StringComparison.Ordinal));
        // and so does a new unit that is deleted
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_New_US", MadeFrom = Tank, Name = "New", LoadoutFrom = "WeaponDescriptor_Tank_US", LoadoutChanges = [new(LoadoutChange.Salvos, 0, 0, Number: 5)] });
        mod.Weapons[0].Loadouts.Add(LoadoutRules.OwnLoadoutName("Descriptor_Unit_EZ_New_US"));
        ModUnit.RemoveFrom(mod, "Descriptor_Unit_EZ_New_US");
        Assert.Equal(["WeaponDescriptor_Tank_US"], mod.Weapons[0].Loadouts);
    }

    [Fact]
    public void A_trait_on_a_copy_of_a_weapon_is_taken_off_the_copy()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()] };
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Gun", Name = "EZ GUN", MadeFrom = Gun, Loadouts = ["WeaponDescriptor_Tank_US"], Traits = ["STAT", "KINETIC", "overcharged"], EffectsGiven = ["overcharged"] });
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, Tank));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.TraitOnWeapon, "Ammo_EZ_Gun", "overcharged")], plan.Changes);
        Apply(plan, mod, game);
        Assert.Equal((null, null), (Assert.Single(mod.Weapons).Traits, mod.Weapons[0].EffectsGiven));
    }

    [Fact]
    public void The_room_for_a_fourth_icon_can_not_go_alone()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()] };
        WeaponTraitTests.Ticked(mod, game, Gun, ["STAT", "KINETIC", "HEAT", "overcharged"]);
        Update(mod, game);
        JsonNode room = RuleFor(mod, WeaponTraitChangeRules.RoomChange);

        ArmoryTakeBack plan = Plan(mod, game, room);

        Assert.True(plan.IsNothing(1));
        Assert.Empty(plan.Changes);
        Assert.Equal([room], plan.Staying);
        Assert.Equal(Gun, Assert.Single(WeaponTraitChangeRules.NeedingRoom(mod, game.Weapons!, game.Traits)).Weapon);
        // with the weapon's own rule it goes
        Apply(Plan(mod, game, room, RuleFor(mod, Gun)), mod, game);
        Assert.DoesNotContain(ArmoryPresets.RulesOf(mod), rule => Of(rule, DivisionChangeRules.ChangeKey) == WeaponTraitChangeRules.RoomChange);
    }

    [Fact]
    public void What_the_abilities_with_a_button_share_goes_with_all_of_them()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        ModAbility Ability(string name, string starts) => new() { Name = name, Title = name, Starts = starts, SelfEffects = [new("Speed", AbilityEffect.AddPercent, 10)] };
        var mod = new Mod
        {
            Name = "My mod", Abilities = [Ability("rally", ModAbility.Order), Ability("aura", "Auto"), Ability("hold", ModAbility.Order)],
            Specialties = [new ModSpecialty { Name = "_mine", Title = "Mine", Abilities = ["EZ_rally", "EZ_aura", "EZ_hold"] }],
        };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Specialties = ["_ifv", "_leader", "_mine"] });
        Update(mod, game);
        List<JsonNode?> Shared() => [.. ArmoryPresets.RulesOf(mod).Where(rule => Of(rule, DivisionChangeRules.FileKey) is OnOrder.MessagesFile or OnOrder.ResourcesFile)];
        Assert.Equal(4, Shared().Count);

        // one of them gone, the other still needs the panel
        ArmoryTakeBack one = Plan(mod, game, RuleFor(mod, "Ability:rally"));
        Assert.Equal("rally", Assert.Single(one.Changes).Name);
        Apply(one, mod, game);
        Assert.Equal(4, Shared().Count);
        mod.Abilities.Insert(0, Ability("rally", ModAbility.Order));
        Update(mod, game);

        foreach (JsonNode? rule in Shared()) Assert.Equal(["rally", "hold"], Plan(mod, game, rule).Changes.Select(change => change.Name));
        Apply(Plan(mod, game, Shared()[^1]), mod, game);
        Assert.Equal(["aura"], mod.Abilities.Select(ability => ability.Name));
        Assert.Empty(Shared());
        // one made editable is the user's: the panel stays while it is there
        mod.Abilities.Add(Ability("kept", ModAbility.Order));
        mod.Abilities[^1].KeptByHand = true;
        mod.Abilities.Add(Ability("last", ModAbility.Order));
        Update(mod, game);
        Assert.Equal(["last"], Plan(mod, game, Shared()[0]).Changes.Select(change => change.Name));
    }

    [Fact]
    public void A_new_unit_goes_out_of_the_divisions_it_is_in()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        const string made = "Descriptor_Unit_EZ_Tank_US";
        var mod = new Mod { Name = "My mod", Units = [new() { Descriptor = made, Name = "EZ TANK", MadeFrom = Tank }] };
        DivisionChanges.ChangeDetails(mod, Divisions, Armored, change => change.Added = [new DivisionUnit { Unit = made, Cards = 1, UnitsPerCard = 1 }]);
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, RuleFor(mod, made));

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.NewUnit, made)], plan.Changes);
        Assert.Equal([Armored], With(plan));
        Assert.Contains(new ArmorySubject(ArmorySubjectKind.Division, Armored), plan.Of(plan.Changes[0]).Select(each => each.Subject));
        Apply(plan, mod, game);
        Assert.Empty(ArmoryPresets.RulesOf(mod));
    }

    [Fact]
    public void The_signature_units_that_only_follow_from_a_unit_taken_out_can_not_go_alone()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod" };
        DivisionChanges.ChangeDetails(mod, Divisions, Armored, change => change.Removed = [Tank]);
        Update(mod, game);

        Assert.True(Plan(mod, game, RuleFor(mod, "Standout")).IsNothing(1));
        Apply(Plan(mod, game, RuleFor(mod, "Standout"), RuleFor(mod, "UnitOut:" + Tank)), mod, game);
        Assert.Empty(ArmoryPresets.RulesOf(mod));
    }

    [Fact]
    public void Several_rules_name_each_change_once_with_the_units_it_changes()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [WeaponTraitTests.Overcharged()], Specialties = [Dearer("_ifv")], UnitEdits = [new() { Descriptor = Howitzer, Speed = 50 }] };
        WeaponTraitTests.Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        Update(mod, game);

        ArmoryTakeBack plan = Plan(mod, game, [.. ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules]);

        Assert.Equal([new(ArmoryChangeKind.Specialty, "_ifv"), new(ArmoryChangeKind.Unit, Howitzer), new(ArmoryChangeKind.TraitOnWeapon, Gun, "overcharged")], plan.Changes);
        Assert.Equal([4, 1, 2], plan.Changes.Select(change => plan.Of(change).Count(each => each.Subject.Kind == ArmorySubjectKind.Unit)));
        Apply(plan, mod, game);
        Assert.Null(ArmoryPresets.Of(mod, ArmoryPart.Units));
    }

    [Fact]
    public void A_tick_taken_back_gives_back_the_traits_that_gave_way_to_it()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp);
        var mod = new Mod { Name = "My mod" };
        WeaponTraitTests.Click(mod, game, Gun, (ticks, effects) => ticks.Tick("HEAT", effects));
        Assert.DoesNotContain("KINETIC", WeaponEdit.Of(mod, Gun)!.Traits!);

        WeaponTraitTests.Click(mod, game, Gun, (ticks, effects) => ticks.TakeBack("HEAT", effects));

        Assert.Empty(mod.WeaponEdits);
    }
}
