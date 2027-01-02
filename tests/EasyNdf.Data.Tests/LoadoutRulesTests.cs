using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A unit's changes to its weapons (swap, take off, add), as rules: run on a made-up loadout laid out as the game's,
/// the unit must get a loadout of its own with the changes, as the Armory shows it, and every other unit keep its own.
/// </summary>
public class LoadoutRulesTests
{
    private const string Tank = "Descriptor_Unit_Tank_US", OtherTank = "Descriptor_Unit_Other_Tank_US";
    private const string Loadout = "WeaponDescriptor_Tank_US";

    // a second tank with the same loadout, as a few of the game's units share one
    private const string OtherTankText = """

        export Descriptor_Unit_Other_Tank_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                $/GFX/Weapon/WeaponDescriptor_Tank_US,
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
            ]
        )
        """;

    // two turrets, the main gun's two rounds sharing an ammo box, as the game's tanks have them
    private const string Loadouts = """
        export WeaponDescriptor_Tank_US is TWeaponManagerModuleDescriptor
        (
            Salves = [ 40, 65 ]
            TurretDescriptorList = [
                TTurretTwoAxisDescriptor
                (
                    MountedWeaponDescriptorList = [
                        TMountedWeaponDescriptor
                        (
                            AmmoBoxIndex = 0
                            Ammunition = $/GFX/Weapon/Ammo_Canon_AP_120mm
                            EffectTag = "FireEffect_Canon_AP_120mm"
                            HandheldEquipmentKey = "WeaponAlternative_1"
                            NbWeapons = 1
                            WeaponShootDataPropertyName = [ "WeaponShootData_0_1" ]
                        ),
                        TMountedWeaponDescriptor
                        (
                            AmmoBoxIndex = 0
                            Ammunition = $/GFX/Weapon/Ammo_Canon_HE_120mm
                            EffectTag = "FireEffect_Canon_HE_120mm"
                            HandheldEquipmentKey = "WeaponAlternative_2"
                            NbWeapons = 1
                            WeaponShootDataPropertyName = [ "WeaponShootData_0_2" ]
                        ),
                    ]
                    Tag = "tourelle1"
                ),
                TTurretTwoAxisDescriptor
                (
                    MountedWeaponDescriptorList = [
                        TMountedWeaponDescriptor
                        (
                            AmmoBoxIndex = 1
                            Ammunition = $/GFX/Weapon/Ammo_HMG_M2HB
                            EffectTag = "FireEffect_HMG_M2HB"
                            HandheldEquipmentKey = "WeaponAlternative_3"
                            NbWeapons = 1
                            WeaponShootDataPropertyName = [ "WeaponShootData_0_3" ]
                        ),
                    ]
                    Tag = "tourelle2"
                ),
            ]
        )
        """;

    private const string Ammunition = """
        Ammo_Canon_AP_120mm is TAmmunitionDescriptor
        (
            Arme = TDamageTypeRTTI(Family=DamageFamily_ap Index=32)
            MaximumRangeGRU = 2275
            ShotsCountPerSalvo = 1
        )
        Ammo_Canon_HE_120mm is TAmmunitionDescriptor
        (
            Arme = TDamageTypeRTTI(Family=DamageFamily_he Index=1)
            MaximumRangeGRU = 2275
            ShotsCountPerSalvo = 1
        )
        Ammo_HMG_M2HB is TAmmunitionDescriptor
        (
            Arme = TDamageTypeRTTI(Family=DamageFamily_mmgballe Index=1)
            MaximumRangeGRU = 1400
            ShotsCountPerSalvo = 5
        )
        Ammo_Autocanon_M230 is TAmmunitionDescriptor
        (
            Arme = TDamageTypeRTTI(Family=DamageFamily_he_autocanon Index=1)
            MaximumRangeGRU = 1750
            ShotsCountPerSalvo = 5
        )
        """;

    private static Dictionary<string, string> Files()
    {
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] += OtherTankText;
        files["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"] = Loadouts;
        files["Generated/Gameplay/Gfx/Ammunition.ndf"] = Ammunition;
        return files;
    }

    private static UnitCatalog Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return UnitReader.Read(files, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    /// <summary>Runs the rules on each file, as the export does, and gives back the files they changed.</summary>
    private static List<ChangedFile> RunOnEachFile(JsonArray rules, Dictionary<string, string> files)
    {
        var changed = new List<ChangedFile>();
        foreach ((string path, string text) in files)
        {
            JsonArray forFile = DivisionChangeRules.ForFile(rules, Path.GetFileName(path));
            if (forFile.Count == 0) continue;
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(forFile), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.Edits > 0 || rule.Kind == "Clone", rule.Name + " changed nothing"));
            changed.Add(new ChangedFile("C:/Mod/GameData/" + path, result.Text!));
        }
        return changed;
    }

    /// <summary>A unit's weapons, as the Armory lists them.</summary>
    private static string WeaponsOf(UnitCatalog catalog, string unit) =>
        string.Join(", ", catalog.Units.Single(each => each.Descriptor == unit).Weapons.Select(weapon => weapon.Ammunition + "×" + weapon.Count));

    private static Dictionary<string, Weapon> WeaponsByDescriptor(UnitCatalog catalog) => catalog.Weapons!.ToDictionary(weapon => weapon.Descriptor);

    private static string? MountText(int turret, int mount) => LoadoutRules.MountText(new StringReader(Loadouts), Loadout, turret, mount);

    [Fact]
    public void A_loadout_given_its_first_bombs_says_how_they_fall_and_one_that_says_it_already_is_left_alone()
    {
        var turret = new LoadoutTurret(0, "tourelle1", "TTurretTwoAxisDescriptor", [new LoadoutMount(0, 0, "Ammo_Gun", 0, 1, "", 1)]);
        LoadoutChange[] changes = [new(LoadoutChange.Add, 0, 1, "Ammo_Bomb_Mk82", LoadoutRules.NewMountText("Ammo_Bomb_Mk82", "FireEffect_Bomb"), Number: 1)];
        static bool IsBomb(string descriptor) => descriptor.StartsWith("Ammo_Bomb", StringComparison.Ordinal);

        List<LoadoutRules.LoadoutAction> without = LoadoutRules.ActionsFor(new Loadout("L", [10], [turret]), changes, isBomb: IsBomb);
        List<LoadoutRules.LoadoutAction> with = LoadoutRules.ActionsFor(new Loadout("L", [10], [turret]) { HasBombTrajectory = true }, changes, isBomb: IsBomb);
        List<LoadoutRules.LoadoutAction> gun = LoadoutRules.ActionsFor(new Loadout("L", [10], [turret]), [changes[0] with { Ammunition = "Ammo_Gun" }], isBomb: IsBomb);

        Assert.Contains(new LoadoutRules.LoadoutAction(LoadoutRules.BombTrajectoryProperty, "Add Property", LoadoutRules.DefaultBombTrajectory), without);
        Assert.DoesNotContain(with, action => action.Target == LoadoutRules.BombTrajectoryProperty);
        Assert.DoesNotContain(gun, action => action.Target == LoadoutRules.BombTrajectoryProperty);
    }

    [Fact]
    public void A_plane_given_weapons_it_has_no_way_to_attack_with_gets_those_ways_where_the_games_planes_have_them()
    {
        const string Plane = "Descriptor_Unit_Plane_US", Weapons = "WeaponDescriptor_Plane_US";
        const string PlaneFile = """
            export Descriptor_Unit_Plane_US is TEntityDescriptor
            (
                ModulesDescriptors =
                [
                    AirplaneMovementDescriptor
                    (
                        AttackStrategiesDescriptorsSortedByPriority =
                        [
                            DogfightAttackStrategyDescriptor,
                            DiveAttackStrategyDescriptor,
                        ]
                    ),
                ]
            )
            """;
        static Weapon Made(string descriptor, string type, double range, double planeRange = 0) => new()
        {
            Descriptor = descriptor, File = "Ammunition.ndf", Name = descriptor, Range = range, PlaneRange = planeRange,
            FileValues = new Dictionary<string, string> { ["ProjectileType"] = "EProjectileType/" + type },
        };
        Weapon[] weapons = [Made("Ammo_Gun", "Obus", 1000), Made("Ammo_Bomb_Mk82", "Bombe", 150), Made("Ammo_AGM_Maverick", "GuidedMissile", 3000),
            Made("Ammo_AA_Sidewinder", "GuidedMissile", 0, 3800)];
        var turret = new LoadoutTurret(0, "tourelle1", "TTurretUnitDescriptor", [new LoadoutMount(0, 0, "Ammo_Gun", 0, 1, "", 1)]);
        var loadouts = new Dictionary<string, Loadout> { [Weapons] = new Loadout(Weapons, [10], [turret]) };
        Unit plane = new() { Descriptor = Plane, File = UnitReader.TacticalUnitsFile, Name = "PLANE", WeaponSet = Weapons,
            AttackStrategies = ["DogfightAttackStrategyDescriptor", "DiveAttackStrategyDescriptor"] };
        LoadoutChange Add(string ammunition) => new(LoadoutChange.Add, 0, 1, ammunition, LoadoutRules.NewMountText(ammunition, "FireEffect_X"), Number: 1);
        string[] StrategiesAfter(Unit unit, params string[] added)
        {
            var mod = new Mod { Game = GameTitle.Warno };
            mod.UnitEdits.Add(new UnitEdit { Descriptor = Plane, LoadoutChanges = [.. added.Select(Add)] });
            JsonArray rules = DivisionChangeRules.ForFile(UnitChangeRules.For(mod, [unit], new TextCatalog(), loadouts, null, weapons), UnitReader.TacticalUnitsFile);
            var engine = new Engine.NdfEngine();
            engine.Load(PlaneFile);
            Engine.Rules.RunResult result = engine.Run(Engine.Mods.RuleLoading.LoadForEngine(rules), new Engine.Rules.RunOptions());
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            string list = Regex.Match(result.Text ?? PlaneFile, @"SortedByPriority\s*=\s*\[([^\]]*)\]").Groups[1].Value;
            return [.. Regex.Matches(list, @"\w+AttackStrategyDescriptor").Select(match => match.Value.Replace("AttackStrategyDescriptor", "", StringComparison.Ordinal))];
        }

        // bombs are dropped by bombing, before diving; ground missiles fired last; what it can do already, and a second bomb, add nothing
        Assert.Equal(["Dogfight", "Bomb", "Dive", "AirGroundMissile"], StrategiesAfter(plane, "Ammo_Bomb_Mk82", "Ammo_AGM_Maverick", "Ammo_Bomb_Mk82", "Ammo_AA_Sidewinder", "Ammo_Gun"));
        // a plane that dive bombs drops them that way
        Unit diveBomber = new() { Descriptor = Plane, File = UnitReader.TacticalUnitsFile, Name = "PLANE", WeaponSet = Weapons,
            AttackStrategies = ["DogfightAttackStrategyDescriptor", "DiveBombAttackStrategyDescriptor", "DiveAttackStrategyDescriptor"] };
        Assert.Equal(["Dogfight", "Dive"], StrategiesAfter(diveBomber, "Ammo_Bomb_Mk82"));
    }

    [Theory]
    [InlineData("BombAttackStrategyDescriptor", "EProjectileType/Bombe", true)]
    [InlineData("DiveBombAttackStrategyDescriptor", "EProjectileType/Obus", false)]
    [InlineData("AirGroundMissileAttackStrategyDescriptor", "EProjectileType/GuidedMissile", true)]
    [InlineData("AirGroundMissileAttackStrategyDescriptor", "EProjectileType/Obus", false)]
    [InlineData("DogfightAttackStrategyDescriptor", "EProjectileType/Obus", true)]
    public void Bombing_needs_a_bomb_and_firing_missiles_a_missile(string way, string projectile, bool can) =>
        Assert.Equal(can, LoadoutRules.CanAttack(way, [projectile]));

    [Fact]
    public void A_turret_aiming_90_degrees_up_is_written_no_higher_than_a_right_angle()
    {
        var turret = new LoadoutTurret(0, "tourelle1", LoadoutRules.TurningTurret, [new LoadoutMount(0, 0, "Ammo_Gun", 0, 1, "", 1)])
            { Motion = new TurretMotion(Math.PI, -0.1, 1, 1) };
        // as a mod made before has it, rounded to 4 decimals
        LoadoutChange[] aimed = [new(LoadoutChange.Aim, 0, 0, MountText: LoadoutRules.AimText(null, 1.5708, 1.5708))];
        Assert.Equal([("TurretDescriptorList > Index0 > AngleRotationMaxPitch", "1.5707963267948966"), ("TurretDescriptorList > Index0 > AngleRotationMinPitch", "-1.5707963267948966")],
            LoadoutRules.ActionsFor(new Loadout("L", [10], [turret]), aimed).Select(action => (action.Target, action.Value)));

        LoadoutChange[] added = [new(LoadoutChange.NewTurret, 1, 0, MountText: LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, 2, 1, 1, 0.1).Replace("AngleRotationMaxPitch = 1", "AngleRotationMaxPitch = 1.5708", StringComparison.Ordinal)),
            new(LoadoutChange.Add, 1, 0, "Ammo_Gun", LoadoutRules.NewMountText("Ammo_Gun", "FireEffect_Gun"), 1)];
        Assert.Contains(LoadoutRules.ActionsFor(new Loadout("L", [10], [turret]), added), action => action.Value.Contains("AngleRotationMaxPitch = 1.5707963267948966\n", StringComparison.Ordinal));
    }

    [Fact]
    public void A_planes_ways_to_attack_are_read_with_one_written_as_an_object()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        files["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] += """

            export Descriptor_Unit_Gunship_US is TEntityDescriptor
            (
                ClassNameForDebug = 'Unit_Gunship_US'
                ModulesDescriptors =
                [
                    AirplaneMovementDescriptor
                    (
                        AttackStrategiesDescriptorsSortedByPriority =
                        [
                            TRotateAroundAttackStrategyDescriptor
                            (
                                Policy = EAirplaneRotateAroundPolicy/TurnLeft
                            ),
                            DiveAttackStrategyDescriptor,
                        ]
                    ),
                ]
            )
            """;
        GameFileWriters.BaseZip(zip, files);

        Assert.Equal(["TRotateAroundAttackStrategyDescriptor", "DiveAttackStrategyDescriptor"],
            Read(zip).Units.Single(unit => unit.Descriptor == "Descriptor_Unit_Gunship_US").AttackStrategies);
    }

    [Fact]
    public void A_plane_whose_last_bomb_is_swapped_no_longer_bombs()
    {
        const string Plane = "Descriptor_Unit_Plane_US", Weapons = "WeaponDescriptor_Plane_US";
        static Weapon Made(string descriptor, string type) => new()
        {
            Descriptor = descriptor, File = "Ammunition.ndf", Name = descriptor, Range = 1000,
            FileValues = new Dictionary<string, string> { ["ProjectileType"] = "EProjectileType/" + type },
        };
        Weapon[] weapons = [Made("Ammo_Gun", "Obus"), Made("Ammo_Bomb_Mk82", "Bombe"), Made("Ammo_Bomb_Mk84", "Bombe")];
        var turret = new LoadoutTurret(0, "tourelle1", "TTurretUnitDescriptor", [new LoadoutMount(0, 0, "Ammo_Bomb_Mk82", 0, 1, "", 1)]);
        var loadouts = new Dictionary<string, Loadout> { [Weapons] = new Loadout(Weapons, [10], [turret]) };
        Unit plane = new() { Descriptor = Plane, File = UnitReader.TacticalUnitsFile, Name = "PLANE", WeaponSet = Weapons,
            AttackStrategies = ["DogfightAttackStrategyDescriptor", "DiveBombAttackStrategyDescriptor", "DiveAttackStrategyDescriptor"] };
        string Rules(string swapped)
        {
            var mod = new Mod { Game = GameTitle.Warno };
            mod.UnitEdits.Add(new UnitEdit { Descriptor = Plane, LoadoutChanges = [new LoadoutChange(LoadoutChange.Swap, 0, 0, swapped)] });
            return DivisionChangeRules.ForFile(UnitChangeRules.For(mod, [plane], new TextCatalog(), loadouts, null, weapons), UnitReader.TacticalUnitsFile).ToJsonString();
        }

        Assert.Contains("\"Remove [array]\",\"Value\":\"DiveBombAttackStrategyDescriptor\"", Rules("Ammo_Gun"), StringComparison.Ordinal);
        Assert.DoesNotContain("AttackStrategies", Rules("Ammo_Bomb_Mk84"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_loadout_is_read_turret_by_turret_with_its_ammo_boxes()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        Loadout loadout = Read(zip).Loadouts![Loadout];

        Assert.Equal([40, 65], loadout.AmmoBoxes);
        Assert.Equal(["tourelle1", "tourelle2"], loadout.Turrets.Select(turret => turret.Tag));
        Assert.Equal(["Ammo_Canon_AP_120mm", "Ammo_Canon_HE_120mm", "Ammo_HMG_M2HB"], loadout.Mounts.Select(mount => mount.Ammunition));
        Assert.Equal(3, loadout.HighestWeaponNumber);
        Assert.Equal((0, 1), (loadout.Turrets[0].Mounts[1].AmmoBox, loadout.Turrets[1].Mounts[0].AmmoBox));
    }

    [Fact]
    public void A_game_units_weapon_changes_go_into_a_loadout_of_its_own_as_the_Armory_shows_them_and_the_other_unit_keeps_the_games()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        // the HE round taken off, the machine gun swapped for the autocannon, and an autocannon added to the main turret
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Remove, 0, 1, MountText: MountText(0, 1)!));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Swap, 1, 0, "Ammo_Autocanon_M230"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 0, 2, "Ammo_Autocanon_M230", LoadoutRules.NewMountText("Ammo_Autocanon_M230", "FireEffect_Autocanon_M230"), Number: 300));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit tank = game.Units.Single(unit => unit.Descriptor == Tank);
        Unit shown = edit.WithLoadoutChanges(edit.Apply(tank), Tank, game.Loadouts, WeaponsByDescriptor(game));
        Assert.Equal("WeaponDescriptor_EZ_Tank_US", shown.WeaponSet);
        Assert.Equal(shown.WeaponSet, exported.Units.Single(unit => unit.Descriptor == Tank).WeaponSet);
        Assert.Equal("Ammo_Canon_AP_120mm×1, Ammo_Autocanon_M230×1, Ammo_Autocanon_M230×1", WeaponsOf(exported, Tank));
        Assert.Equal(WeaponsOf(exported, Tank), string.Join(", ", shown.Weapons.Select(weapon => weapon.Ammunition + "×" + weapon.Count)));
        // the added weapon has an ammo box of its own and the next weapon number
        Loadout own = exported.Loadouts!["WeaponDescriptor_EZ_Tank_US"];
        Assert.Equal([40, 65, 300], own.AmmoBoxes);
        Assert.Equal((2, 4), (own.Turrets[0].Mounts[1].AmmoBox, own.Turrets[0].Mounts[1].WeaponNumber));
        // the game's loadout, and the other tank that shares it, are as they were
        Assert.Equal(WeaponsOf(game, OtherTank), WeaponsOf(exported, OtherTank));
        Assert.Equal(game.Loadouts![Loadout].Mounts.Select(mount => mount.Ammunition), exported.Loadouts[Loadout].Mounts.Select(mount => mount.Ammunition));
    }

    [Fact]
    public void A_new_unit_with_changed_weapons_gets_its_own_loadout_and_its_model_keeps_the_games()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var hunter = new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 };
        hunter.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_Canon_HE_120mm"));
        mod.Units.Add(hunter);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Assert.Equal("WeaponDescriptor_EZ_Hunter_US", exported.Units.Single(unit => unit.Descriptor == hunter.Descriptor).WeaponSet);
        Assert.Equal("Ammo_Canon_HE_120mm×1, Ammo_Canon_HE_120mm×1, Ammo_HMG_M2HB×1", WeaponsOf(exported, hunter.Descriptor));
        Assert.Equal(WeaponsOf(game, Tank), WeaponsOf(exported, Tank));
    }

    [Fact]
    public void A_copy_of_a_unit_the_mod_gives_its_own_weapons_gets_a_loadout_of_its_own_too()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_Canon_HE_120mm"));
        mod.UnitEdits.Add(edit);
        // Duplicate Unit... on the changed tank: the copy starts with the tank's changes
        ModUnit copy = ModUnit.FromJson(edit.ToJson());
        (copy.Descriptor, copy.MadeFrom, copy.IsDuplicate, copy.Name, copy.DeckNumber) = ("Descriptor_Unit_EZ_Hunter_US", Tank, true, "HUNTER", 5);
        mod.Units.Add(copy);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Assert.Equal("WeaponDescriptor_EZ_Tank_US", exported.Units.Single(unit => unit.Descriptor == Tank).WeaponSet);
        Assert.Equal("WeaponDescriptor_EZ_Hunter_US", exported.Units.Single(unit => unit.Descriptor == copy.Descriptor).WeaponSet);
        Assert.Equal(WeaponsOf(exported, Tank), WeaponsOf(exported, copy.Descriptor));
    }

    [Fact]
    public void A_boxs_salvos_and_a_weapons_number_are_changed_in_the_units_own_loadout_after_a_weapon_taken_off_before_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        // the AP round taken off, so the HE round is the turret's first in the unit's own loadout
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Remove, 0, 0, MountText: MountText(0, 0)!));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Count, 0, 1, Number: 2));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Salvos, 0, 1, Number: 90));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 1, 1, "Ammo_Autocanon_M230", LoadoutRules.NewMountText("Ammo_Autocanon_M230", "FireEffect_Autocanon_M230", 3), Number: 150));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Loadout own = exported.Loadouts!["WeaponDescriptor_EZ_Tank_US"];
        Assert.Equal([40, 90, 150], own.AmmoBoxes);
        Assert.Equal("Ammo_Canon_HE_120mm×2, Ammo_HMG_M2HB×1, Ammo_Autocanon_M230×3", WeaponsOf(exported, Tank));
        // the Armory shows the same as the export makes
        Loadout shown = LoadoutRules.Changed(game.Loadouts![Loadout], edit.LoadoutChanges, own.Descriptor);
        Assert.Equal(own.AmmoBoxes, shown.AmmoBoxes);
        Assert.Equal(own.Mounts.Select(mount => (mount.Ammunition, mount.Count)), shown.Mounts.Select(mount => (mount.Ammunition, mount.Count)));
        Assert.Equal(WeaponsOf(game, OtherTank), WeaponsOf(exported, OtherTank));
    }

    [Fact]
    public void The_Armory_presets_carry_a_new_units_weapon_rules_and_the_export_gives_it_its_own_loadout()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var hunter = new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5, LoadoutFrom = Loadout };
        hunter.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Salvos, 0, 0, Number: 90));
        mod.Units.Add(hunter);

        // as the Armory makes its presets, with the game's loadouts: without them, no weapon rule was made at all
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: game.Units, gameWeapons: game.Weapons, gameLoadouts: game.Loadouts);
        JsonArray rules = ArmoryPresets.RulesOf(mod) is var all ? new JsonArray([.. all.Select(rule => rule?.DeepClone())]) : [];
        Assert.Contains(UnitChangeRules.LoadoutsFile, DivisionChangeRules.FilesOf(rules));
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Assert.Equal("WeaponDescriptor_EZ_Hunter_US", exported.Units.Single(unit => unit.Descriptor == hunter.Descriptor).WeaponSet);
        Assert.Equal([90, 65], exported.Loadouts!["WeaponDescriptor_EZ_Hunter_US"].AmmoBoxes);
    }

    [Fact]
    public void A_change_put_in_the_place_of_another_keeps_its_place_in_the_list()
    {
        var first = new LoadoutChange(LoadoutChange.Add, 0, 2, "Ammo_A", Number: 10);
        var second = new LoadoutChange(LoadoutChange.Add, 0, 3, "Ammo_B", Number: 20);
        var changes = new List<LoadoutChange> { first, second };

        LoadoutRules.Replace(changes, first, first with { Number = 30 });
        LoadoutRules.Replace(changes, null, new LoadoutChange(LoadoutChange.Count, 0, 0, Number: 2));
        LoadoutRules.Replace(changes, second, null);

        Assert.Equal(["Ammo_A", ""], changes.Select(change => change.Ammunition));
        Assert.Equal([30, 2], changes.Select(change => change.Number));
        Assert.Equal(3, LoadoutRules.AddedCount(new LoadoutChange(LoadoutChange.Add, 0, 0, "Ammo_A", LoadoutRules.NewMountText("Ammo_A", "Fire", 3))));
    }

    [Fact]
    public void A_swap_is_refused_where_the_game_could_not_take_it()
    {
        var weapons = new Dictionary<string, Weapon>
        {
            ["Ammo_Canon_AP_120mm"] = new() { Descriptor = "Ammo_Canon_AP_120mm", File = "Ammunition.ndf", Name = "AP", Kind = WeaponKind.AntiArmor, ShotsPerSalvo = 1 },
            ["Ammo_Canon_HE_120mm"] = new() { Descriptor = "Ammo_Canon_HE_120mm", File = "Ammunition.ndf", Name = "HE", Kind = WeaponKind.HighExplosive, ShotsPerSalvo = 1 },
            ["Ammo_HMG_M2HB"] = new() { Descriptor = "Ammo_HMG_M2HB", File = "Ammunition.ndf", Name = "HMG", Kind = WeaponKind.SmallArms, ShotsPerSalvo = 5 },
            ["Ammo_TOW"] = new() { Descriptor = "Ammo_TOW", File = "AmmunitionMissiles.ndf", Name = "TOW", Kind = WeaponKind.Missile, ShotsPerSalvo = 1, Missile = "Descriptor_Missile_TOW" },
            ["Ammo_Howitzer"] = new() { Descriptor = "Ammo_Howitzer", File = "Ammunition.ndf", Name = "Howitzer", Kind = WeaponKind.HighExplosive, ShotsPerSalvo = 1, MustDeploy = true },
        };
        var mounts = new List<LoadoutMount>
        {
            new(0, 0, "Ammo_Canon_AP_120mm", 0, 1, "", 1),
            new(0, 1, "Ammo_Canon_HE_120mm", 0, 1, "", 2),
        };
        var loadout = new Loadout(Loadout, [40], [new LoadoutTurret(0, "tourelle1", "TTurretTwoAxisDescriptor", mounts)]);

        Assert.Equal(LoadoutRules.Fit.Fits, LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_Canon_AP_120mm"], weapons).Fit);
        Assert.Equal(LoadoutRules.Fit.OtherKind, LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_Canon_HE_120mm"], weapons).Fit);
        Assert.Equal("Weapons.Swap.NeedsLauncher", LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_TOW"], weapons).Reason);
        Assert.Equal("Weapons.Swap.MustDeploy", LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_Howitzer"], weapons).Reason);
        // the HE round shares box 0 and fires 1 a salvo: a machine gun firing 5 cannot go there
        Assert.Equal(("Weapons.Swap.SharedBox", "HE"), LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_HMG_M2HB"], weapons) is var fit ? (fit.Reason, fit.Other) : default);
        // Steel Division 2's own units share boxes between weapons firing different numbers a salvo: no refusal there
        Assert.Equal(LoadoutRules.Fit.OtherKind, LoadoutRules.FitOf(loadout, mounts[0], weapons["Ammo_HMG_M2HB"], weapons, sharedBoxesMayDiffer: true).Fit);
        Assert.Equal("Weapons.Add.NeedsLauncher", LoadoutRules.WhyNotAdd(loadout.Turrets[0], weapons["Ammo_TOW"], weapons));
        Assert.Null(LoadoutRules.WhyNotAdd(loadout.Turrets[0], weapons["Ammo_HMG_M2HB"], weapons));
    }

    [Fact]
    public void A_bomb_turret_takes_only_bombs()
    {
        Weapon Of(string name, string type) => new()
        {
            Descriptor = name, File = "Ammunition.ndf", Name = name, Kind = WeaponKind.HighExplosive, ShotsPerSalvo = 1,
            FileValues = new Dictionary<string, string> { ["ProjectileType"] = type },
        };
        var weapons = new Dictionary<string, Weapon>
        {
            ["Ammo_Bomb_Mk82"] = Of("Ammo_Bomb_Mk82", "EProjectileType/Bombe"),
            ["Ammo_Bomb_Mk84"] = Of("Ammo_Bomb_Mk84", "EProjectileType/Bombe"),
            ["Ammo_RocketAir_Hydra"] = Of("Ammo_RocketAir_Hydra", "EProjectileType/Obus"),
        };
        LoadoutMount bombs = new(0, 0, "Ammo_Bomb_Mk82", 0, 1, "", 1);
        var bay = new LoadoutTurret(0, "tourelle1", "TTurretBombardierDescriptor", [bombs]);
        var loadout = new Loadout(Loadout, [1], [bay]);

        Assert.Equal(LoadoutRules.Fit.Fits, LoadoutRules.FitOf(loadout, bombs, weapons["Ammo_Bomb_Mk84"], weapons).Fit);
        Assert.Equal("Weapons.Swap.BombsOnly", LoadoutRules.FitOf(loadout, bombs, weapons["Ammo_RocketAir_Hydra"], weapons).Reason);
        Assert.Equal("Weapons.Add.BombsOnly", LoadoutRules.WhyNotAdd(bay, weapons["Ammo_RocketAir_Hydra"], weapons));
        // one weapon in a bomb bay
        Assert.Equal("Weapons.Add.OneBomb", LoadoutRules.WhyNotAdd(bay, weapons["Ammo_Bomb_Mk84"], weapons));
        Assert.Null(LoadoutRules.WhyNotAdd(bay with { Mounts = [] }, weapons["Ammo_Bomb_Mk84"], weapons));
    }

    [Fact]
    public void A_turret_added_goes_after_the_units_own_with_the_weapons_added_to_it_as_the_Armory_shows_them()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        Loadout start = game.Loadouts![Loadout];
        int number = LoadoutRules.NextTurretNumber(start, edit.LoadoutChanges);
        string turret = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, number, Math.PI / 6, Math.PI / 9, Math.PI / 18);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: turret, FiresFrom: "fx_tourelle1_tir_01"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 2, 0, "Ammo_HMG_M2HB", LoadoutRules.NewMountText("Ammo_HMG_M2HB", "FireEffect_HMG_M2HB"), Number: 20));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Assert.Equal(3, number);
        Loadout own = exported.Loadouts!["WeaponDescriptor_EZ_Tank_US"];
        Assert.Equal(["tourelle1", "tourelle2", "tourelle3"], own.Turrets.Select(each => each.Tag));
        Assert.Equal(LoadoutRules.FixedTurret, own.Turrets[2].Type);
        Assert.Equal(("Ammo_HMG_M2HB", 2, 4), (own.Turrets[2].Mounts.Single().Ammunition, own.Turrets[2].Mounts[0].AmmoBox, own.Turrets[2].Mounts[0].WeaponNumber));
        Assert.Equal([40, 65, 20], own.AmmoBoxes);
        Assert.Equal(Math.PI / 6, own.Turrets[2].Motion!.TurnLimit!.Value, 9);
        // the Armory shows the same as the export makes
        Loadout shown = LoadoutRules.Changed(start, edit.LoadoutChanges, own.Descriptor);
        Assert.Equal(own.Turrets.Select(each => (each.Tag, each.Type)), shown.Turrets.Select(each => (each.Tag, each.Type)));
        Assert.Equal(own.Mounts.Select(mount => (mount.Turret, mount.Ammunition, mount.AmmoBox, mount.WeaponNumber)), shown.Mounts.Select(mount => (mount.Turret, mount.Ammunition, mount.AmmoBox, mount.WeaponNumber)));
        Assert.Equal(WeaponsOf(game, OtherTank), WeaponsOf(exported, OtherTank));
    }

    [Fact]
    public void A_turret_added_with_no_weapons_is_not_written_as_mod_generation_crashes_on_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        Loadout start = game.Loadouts![Loadout];
        string empty = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, LoadoutRules.NextTurretNumber(start, edit.LoadoutChanges), Math.PI / 6);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: empty));
        string armed = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, LoadoutRules.NextTurretNumber(start, edit.LoadoutChanges), Math.PI / 6);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 3, 0, MountText: armed, FiresFrom: "fx_tourelle1_tir_01"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 3, 0, "Ammo_HMG_M2HB", LoadoutRules.NewMountText("Ammo_HMG_M2HB", "FireEffect_HMG_M2HB"), Number: 20));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Loadout own = exported.Loadouts!["WeaponDescriptor_EZ_Tank_US"];
        Assert.Equal(["tourelle1", "tourelle2", "tourelle4"], own.Turrets.Select(each => each.Tag));
        Assert.Equal("Ammo_HMG_M2HB", own.Turrets[2].Mounts.Single().Ammunition);
        Assert.DoesNotContain(LoadoutRules.ActionsFor(start, [edit.LoadoutChanges[0]]), action => action.Target == "TurretDescriptorList");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_turret_whose_last_weapon_is_taken_off_is_taken_out_as_mod_generation_crashes_on_it(bool tagged)
    {
        // untagged, as a squad's turrets: found by their part of the model instead
        Dictionary<string, string> files = Files();
        if (!tagged)
            files["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"] = Loadouts.Replace("Tag = \"tourelle1\"", "YulBoneOrdinal = 1").Replace("Tag = \"tourelle2\"", "YulBoneOrdinal = 2");
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Loadout start = game.Loadouts![Loadout];
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        string hmg = LoadoutRules.MountText(new StringReader(files["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"]), Loadout, 1, 0)!;
        Assert.False(LoadoutRules.EmptiesTurret(start, edit.LoadoutChanges, start.Turrets[0].Mounts[0]));
        Assert.True(LoadoutRules.EmptiesTurret(start, edit.LoadoutChanges, start.Turrets[1].Mounts[0]));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Remove, 1, 0, MountText: hmg));
        // a weapon added to the turret before it, and a turret added after, keep their places
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 0, 2, "Ammo_Autocanon_M230", LoadoutRules.NewMountText("Ammo_Autocanon_M230", "FireEffect_Autocanon_M230"), Number: 150));
        string added = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, LoadoutRules.NextTurretNumber(start, edit.LoadoutChanges), Math.PI / 6);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: added, FiresFrom: "fx_tourelle1_tir_01"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 2, 0, "Ammo_HMG_M2HB", LoadoutRules.NewMountText("Ammo_HMG_M2HB", "FireEffect_HMG_M2HB"), Number: 20));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, files));

        Loadout own = exported.Loadouts!["WeaponDescriptor_EZ_Tank_US"];
        Assert.Equal(2, own.Turrets.Count);
        Assert.Equal(["Ammo_Canon_AP_120mm", "Ammo_Canon_HE_120mm", "Ammo_Autocanon_M230"], own.Turrets[0].Mounts.Select(mount => mount.Ammunition));
        Assert.Equal("tourelle3", own.Turrets[1].Tag);
        Assert.Equal("Ammo_HMG_M2HB", own.Turrets[1].Mounts.Single().Ammunition);
        Assert.Equal(WeaponsOf(game, OtherTank), WeaponsOf(exported, OtherTank));
    }

    [Fact]
    public void Taking_away_the_last_weapon_added_to_a_turret_added_takes_the_turret_away_too()
    {
        string turret = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, 3);
        LoadoutChange first = new(LoadoutChange.Add, 2, 0, "Ammo_HMG_M2HB", "", Number: 20), second = first with { Mount = 1, Ammunition = "Ammo_Autocanon_M230" };
        List<LoadoutChange> changes = [new(LoadoutChange.NewTurret, 2, 0, MountText: turret), first, second];

        var tank = new Loadout("WeaponDescriptor_Tank_US", [], []);
        LoadoutRules.TakeBack(changes, first, tank, (_, _) => null);
        Assert.Equal([LoadoutChange.NewTurret, LoadoutChange.Add], changes.Select(change => change.Kind));
        LoadoutRules.TakeBack(changes, second, tank, (_, _) => null);
        Assert.Empty(changes);
    }

    [Fact]
    public void A_turret_added_is_written_for_each_kind()
    {
        string turning = LoadoutRules.NewTurretText(LoadoutRules.TurningTurret, 2, Math.PI, 0.5, 0.25, 1);
        string squad = LoadoutRules.NewTurretText(LoadoutRules.SquadTurret, 4);

        Assert.StartsWith("TTurretTwoAxisDescriptor\n(\n    AngleRotationBase = 0\n", turning, StringComparison.Ordinal);
        Assert.Contains("AngleRotationMinPitch = -0.25\n", turning, StringComparison.Ordinal);
        Assert.Contains("Tag = \"tourelle2\"\n    VitesseRotation = 1\n    YulBoneOrdinal = 2\n)", turning, StringComparison.Ordinal);
        Assert.Equal("TTurretInfanterieDescriptor\n(\n    MountedWeaponDescriptorList = []\n    YulBoneOrdinal = 4\n)", squad);
        LoadoutTurret read = LoadoutRules.TurretOf(new LoadoutChange(LoadoutChange.NewTurret, 1, 0, MountText: turning));
        Assert.Equal(("tourelle2", LoadoutRules.TurningTurret, 1.0), (read.Tag, read.Type, read.Motion!.Speed!.Value));
    }

    [Fact]
    public void Taking_out_a_turret_added_takes_its_weapons_and_moves_the_later_ones_up()
    {
        var changes = new List<LoadoutChange>
        {
            new(LoadoutChange.NewTurret, 2, 0, MountText: "T2"),
            new(LoadoutChange.NewTurret, 3, 0, MountText: "T3"),
            new(LoadoutChange.Add, 2, 0, "Ammo_A"),
            new(LoadoutChange.Add, 3, 0, "Ammo_B"),
            new(LoadoutChange.Add, 1, 1, "Ammo_C"),
        };

        LoadoutRules.RemoveAddedTurret(changes, 2);

        Assert.Equal([(LoadoutChange.NewTurret, 2, "T3"), (LoadoutChange.Add, 2, "Ammo_B"), (LoadoutChange.Add, 1, "Ammo_C")],
            changes.Select(change => (change.Kind, change.Turret, change.Kind == LoadoutChange.NewTurret ? change.MountText : change.Ammunition)));
    }

    [Fact]
    public void A_units_weapon_changes_are_kept_in_the_mod_file()
    {
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank };
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Remove, 0, 1, MountText: "TMountedWeaponDescriptor(X = 1)"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 1, 1, "Ammo_X", "TMountedWeaponDescriptor()", Number: 12));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Salvos, 0, 1, Number: 90));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Count, 0, 0, Number: 2));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: "TTurretUnitDescriptor()", FiresFrom: "fx_tourelle1_tir_01"));
        mod.UnitEdits.Add(edit);

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "My mod.json").Single();

        Assert.Equal(edit.LoadoutChanges, read.UnitEdits.Single().LoadoutChanges);
        Assert.False(read.UnitEdits.Single().ChangesNothing);
    }
}
