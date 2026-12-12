using System.Text.Json.Nodes;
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
/// A turret added to a Steel Division 2 vehicle: written as the game writes its own (its tag, index and the names its
/// aim is kept under all its number), its weapons numbered past the loadout's own, each firing its own flash and sound
/// from the turret's point through the unit's list of effects, and the turret aimed by its part of the model. A weapon
/// the game has no flash for fires unseen. Files laid out as the game's, with made-up names and values.
/// </summary>
public class SteelDivisionTurretTests
{
    private const string Tank = "Descriptor_Unit_Test_Tank_US", OwnLoadout = "WeaponDescriptor_EZ_Test_Tank_US";

    private const string Units = """
        export Descriptor_Unit_Test_Tank_US is TEntityDescriptor
        (
            DescriptorId      = GUID:{00000000-0000-0000-0000-000000000001}
            Modules           = [
                    TApparenceModelModuleDescriptor
                    (
                        Depiction = ~/Gfx_Test_Tank_US
                    ),
                WeaponManager is
                    TModuleSelector
                    (
                        Default        = $/GFX/Everything/WeaponDescriptor_Test_Tank_US
                        Selection      = [~/NilDescriptorIfGhostOrCadavre]
                    ),
            ]
        )
        """;

    private const string Loadouts = """
        export WeaponDescriptor_Test_Tank_US is TWeaponManagerModuleDescriptor
        (
            Salves               = [ 40, 600, -1, -1 ]
            HasMainSalvo = False
            SalvoIsMainSalvo = [ False, False, ]
            TurretDescriptorList = [
                TTurretTwoAxisDescriptor
                (
                    MountedWeaponDescriptorList = [
                        TMountedWeaponDescriptor
                        (
                            Ammunition                   = ~/Ammo_Test_Canon_75mm_AP
                            EffectTag                    = 'weapon_effet_tag1'
                            SalvoStockIndex              = 0
                            SalvoStockIndex_ForInterface = 0
                            WeaponNumber_ForInterface    = 1
                        ),
                    ]
                    NbFX = 1
                    Tag = 'tourelle1'
                    TagIndex = 1
                ),
                TTurretTwoAxisDescriptor
                (
                    MountedWeaponDescriptorList = [
                        TMountedWeaponDescriptor
                        (
                            Ammunition                   = ~/Ammo_Test_MG_30cal
                            EffectTag                    = 'weapon_effet_tag2'
                            SalvoStockIndex              = 1
                            SalvoStockIndex_ForInterface = -1
                            WeaponNumber_ForInterface    = 1
                        ),
                    ]
                    NbFX = 1
                    Tag = 'tourelle2'
                    TagIndex = 2
                ),
            ]
        )
        """;

    private const string Ammunition = """
        export Ammo_Test_Canon_75mm_AP is TAmmunitionDescriptor
        (
            Name = 'TEST75AP'
            Arme = EArmeType/AP_20
            PorteeMaximale = ((8000) * Metre)
            NbTirParSalves = 1
        )
        export Ammo_Test_MG_30cal is TAmmunitionDescriptor
        (
            Name = 'TESTMG'
            Arme = EArmeType/Balle
            PorteeMaximale = ((4000) * Metre)
            NbTirParSalves = 5
        )
        """;

    // the unit's list of effects, its weapons' blocks and its operators, as the generated files have them
    private const string Lists = """
        Weapons_Test_Tank_US is MAP
        [
            ( [ 'weapon_effet_tag1', 'tir', '1' ], Weapon_Test_Tank_US_weapon1_slot1 ),
            ( [ 'weapon_effet_tag2', 'tir_c', '1' ], Weapon_Test_Tank_US_weapon2_slot1 ),
        ]
        """;

    private const string Blocks = """
        private Weapon_Test_Tank_US_weapon1_slot1 is TCompositeHappening
        (
            SubHappenings =
            [
                FXWeapon_Test_Canon_75mm_AP
                (
                    Anchor = 'Fx_tourelle1_tir_01'
                    TurretIndexAsString = '1'
                ),
                SFXWeapon_Test_Canon_75mm_AP
            ]
        )
        private Weapon_Test_Tank_US_weapon2_slot1 is TCompositeHappening
        (
            SubHappenings =
            [
                FXWeapon_Test_MG_30cal
                (
                    Anchor = 'Fx_tourelle2_tir_01'
                    TurretIndexAsString = '2'
                ),
                SFXWeapon_Test_MG_30cal
            ]
        )
        """;

    private const string Effects = """
        template FXWeapon_Test_Canon_75mm_AP
        [
            Anchor : string = '',
            TurretIndexAsString : string = '',
        ] is TFireEffectHappening()
        template FXWeapon_Test_MG_30cal
        [
            Anchor : string = '',
            TurretIndexAsString : string = '',
        ] is TFireEffectHappening()
        """;

    private const string Operators = """
        Operators_Test_Tank_US is [
            DepictionOperatorNode_Reset_Generic,
            TCosmeticTurretOperatorDesc
            (
                OperatorId = 'tourelle1'
                ZAxisNode  = 'Tourelle_01'
            ),
        ]
        """;

    private const string Depictions = """
        Gfx_Test_Tank_US_Autogen is TTimelyReceiverFactoryCarrier
        (
            DepictionTemplate = TDepictionTemplate
            (
                DepictionAlternatives = [
                    DepictionDescriptor_LOD_High( MeshDescriptor = Modele_Test_Tank_US ),
                ]
                Operators = []
                          + Operators_Test_Tank_US
                Actions = MAP []
                        + Weapons_Test_Tank_US
            )
        )
        """;

    private static Dictionary<string, string> Files() => new()
    {
        ["Generated/Gameplay/Gfx/Depictions/GeneratedDepictionVehicles.ndf"] = Depictions,
        ["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] = Units,
        ["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"] = Loadouts,
        ["Generated/Gameplay/Gfx/Ammunition.ndf"] = Ammunition,
        ["Generated/Gameplay/Gfx/GeneratedDepictionUnitWeaponBlock.ndf"] = Lists,
        ["Generated/Gameplay/Gfx/GeneratedDepictionWeaponBlock.ndf"] = Blocks,
        ["Generated/Gameplay/Gfx/GeneratedDepictionFXWeapons.ndf"] = Effects,
        ["Generated/Gameplay/Gfx/GeneratedDepictionUnitOperatorBlock.ndf"] = Operators,
    };

    private static (UnitCatalog Catalog, SteelDivisionLooks Looks) Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return (UnitReader.Read(files, GameTitle.SteelDivision2, GameTexts.FromPairs([])), SteelDivisionLooks.Read(files));
    }

    /// <summary>Runs the rules on each file, as the export does, and gives back the files they changed; every rule must change something.</summary>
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
            Assert.True(result.Stats.All(rule => rule.Skipped == 0), string.Join(" | ", result.Warnings.Select(warning => warning.Message)));
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.Edits > 0 || rule.Kind == "Clone", rule.Name + " changed nothing"));
            changed.Add(new ChangedFile("C:/Mod/GameData/" + path, result.Text!));
        }
        return changed;
    }

    [Fact]
    public void A_turret_is_written_as_the_game_writes_its_own()
    {
        string turning = LoadoutRules.NewTurretText(LoadoutRules.TurningTurret, 3, 0.7854, 0.3, 0.1, 0.5, GameTitle.SteelDivision2);
        string fixedOne = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, 4, 0.5236, 0.2, 0.1, game: GameTitle.SteelDivision2);

        foreach (string line in (string[])["AngleRotationBase = 0.0", "AngleRotationMax = 0.7854", "AngleRotationMinPitch = -0.1", "NbFX = 1",
                     "Tag = 'tourelle3'", "TagIndex = 3", "TagIndexForMissileStart = 3", "TargetPositionPhysicalPropertyName = 'TargetPositionTurret3'",
                     "FlyingTimeAndHitPhysicalPropertyName = 'FlyingTimeAndHit3'", "VitesseRotation = 0.5"])
            Assert.Contains(line, turning, StringComparison.Ordinal);
        Assert.Contains("OwnerTurnHisChassisVerticallyToAttack = True", fixedOne, StringComparison.Ordinal);
        Assert.DoesNotContain("VitesseRotation", fixedOne, StringComparison.Ordinal);
        // nothing WARNO's own
        Assert.DoesNotContain("YulBoneOrdinal", turning + fixedOne, StringComparison.Ordinal);
        Assert.DoesNotContain("OutOfRangeTrackingDuration", turning, StringComparison.Ordinal);
        Assert.Equal("tourelle3", LoadoutRules.TurretOf(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: turning)).Tag);
    }

    [Fact]
    public void Its_weapons_fire_their_own_flash_from_its_point_and_its_part_aims_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        (UnitCatalog game, SteelDivisionLooks looks) = Read(zip);
        Assert.True(LoadoutRules.Writes(GameTitle.SteelDivision2, LoadoutChange.NewTurret));
        Assert.True(looks.HasList("Gfx_Test_Tank_US_Autogen"));
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        var edit = new UnitEdit { Descriptor = Tank };
        // a turning turret on the model's third turret part, with the machine gun and the cannon on it
        string turret = LoadoutRules.NewTurretText(LoadoutRules.TurningTurret, 3, 0.7854, 0.3, 0.1, 0.5, GameTitle.SteelDivision2);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: turret, Number: 3, FiresFrom: "fx_tourelle3_tir_01"));
        foreach (string ammunition in (string[])["Ammo_Test_MG_30cal", "Ammo_Test_Canon_75mm_AP"])
            edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 2, 0, ammunition,
                LoadoutRules.SteelDivisionMountText(null, ammunition, "weapon_effet_tag" + LoadoutRules.NumberBlank), Number: 100));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks);
        List<ChangedFile> changed = RunOnEachFile(rules, Files());
        string Changed(string file) => changed.Single(each => each.Path.EndsWith(file, StringComparison.Ordinal)).Text;

        // the turret and its weapons, numbered after the loadout's own (1 and 2)
        Loadout own = Read(zip, changed).Catalog.Loadouts![OwnLoadout];
        Assert.Equal(["tourelle1", "tourelle2", "tourelle3"], own.Turrets.Select(each => each.Tag));
        Assert.Equal([("Ammo_Test_MG_30cal", "weapon_effet_tag3"), ("Ammo_Test_Canon_75mm_AP", "weapon_effet_tag4")],
            own.Turrets[2].Mounts.Select(mount => (mount.Ammunition, mount.EffectTag)));
        // each fires its own flash and sound from the turret's point, a stream or a shot as the game's vehicles fire it
        string blocks = Changed("GeneratedDepictionWeaponBlock.ndf");
        Assert.Contains("Weapon_EZ_Test_Tank_US_weapon3", blocks, StringComparison.Ordinal);
        Assert.Matches(@"FXWeapon_Test_MG_30cal\s*\(\s*Anchor = 'Fx_tourelle3_tir_01'\s*TurretIndexAsString = '3'", blocks);
        Assert.Contains("SFXWeapon_Test_Canon_75mm_AP", blocks[blocks.IndexOf("Weapon_EZ_Test_Tank_US_weapon4", StringComparison.Ordinal)..], StringComparison.Ordinal);
        string lists = Changed("GeneratedDepictionUnitWeaponBlock.ndf");
        Assert.Matches(@"'weapon_effet_tag3',\s*'tir_c',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon3", lists);
        Assert.Matches(@"'weapon_effet_tag4',\s*'tir',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon4", lists);
        // its part of the model turns within its arc, its gun part within its aim
        string operators = Changed("GeneratedDepictionUnitOperatorBlock.ndf");
        foreach (string line in (string[])["OperatorId = 'tourelle3'", "ZAxisNode = 'Tourelle_03'", "MinZAngle = -0.7854", "YAxisNode = 'Axe_Canon_03'", "MaxYAngle = 0.3", "MinYAngle = -0.1"])
            Assert.Contains(line, operators, StringComparison.Ordinal);
    }

    [Fact]
    public void A_swapped_weapon_fires_its_own_flash_and_sound_from_the_old_ones_point()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        (UnitCatalog game, SteelDivisionLooks looks) = Read(zip);
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        var edit = new UnitEdit { Descriptor = Tank };
        // the cannon swapped for the machine gun, and a turret added with the cannon on it
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_Test_MG_30cal"));
        string turret = LoadoutRules.NewTurretText(LoadoutRules.TurningTurret, 3, 0.7854, 0.3, 0.1, 0.5, GameTitle.SteelDivision2);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: turret, Number: 3, FiresFrom: "fx_tourelle3_tir_01"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 2, 0, "Ammo_Test_Canon_75mm_AP",
            LoadoutRules.SteelDivisionMountText(null, "Ammo_Test_Canon_75mm_AP", "weapon_effet_tag" + LoadoutRules.NumberBlank), Number: 100));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks);
        List<ChangedFile> changed = RunOnEachFile(rules, Files());
        string Changed(string file) => changed.Single(each => each.Path.EndsWith(file, StringComparison.Ordinal)).Text;

        // the unit is drawn with a copy of its depiction, firing a list of its own
        Assert.Contains("Depiction = ~/Gfx_EZ_Test_Tank_US", Changed("UniteDescriptor.ndf"), StringComparison.Ordinal);
        Assert.Matches(@"(?s)Gfx_EZ_Test_Tank_US is TTimelyReceiverFactoryCarrier.*Operators_Test_Tank_US.*\+ Weapons_EZ_Test_Tank_US", Changed("GeneratedDepictionVehicles.ndf"));
        // weapon 1 fires the machine gun's flash and sound, as a stream, from the cannon's point; weapon 2 as it was
        string lists = Changed("GeneratedDepictionUnitWeaponBlock.ndf");
        string own = lists[lists.IndexOf("Weapons_EZ_Test_Tank_US", StringComparison.Ordinal)..];
        Assert.Matches(@"'weapon_effet_tag1',\s*'tir_c',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon1\b", own);
        Assert.Matches(@"'weapon_effet_tag2',\s*'tir_c',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon2\b", own);
        string blocks = Changed("GeneratedDepictionWeaponBlock.ndf");
        string weapon1 = blocks[blocks.IndexOf("private Weapon_EZ_Test_Tank_US_weapon1 is", StringComparison.Ordinal)..];
        Assert.Matches(@"^private Weapon_EZ_Test_Tank_US_weapon1 is TCompositeHappening\s*\(\s*SubHappenings\s*=\s*\[\s*FXWeapon_Test_MG_30cal\s*\(\s*Anchor = 'Fx_tourelle1_tir_01'\s*TurretIndexAsString = '1'\s*\),\s*SFXWeapon_Test_MG_30cal\s*\]", weapon1);
        // the turret added goes in the unit's own list
        Assert.Matches(@"'weapon_effet_tag3',\s*'tir',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_added3", own);
        Assert.Contains("private Weapon_EZ_Test_Tank_US_added3 is TCompositeHappening", blocks, StringComparison.Ordinal);
        // the game's own list stays as it was
        string game0 = lists[..lists.IndexOf("Weapons_EZ_Test_Tank_US", StringComparison.Ordinal)];
        Assert.Contains("Weapon_Test_Tank_US_weapon1_slot1", game0, StringComparison.Ordinal);
        Assert.DoesNotContain("weapon_effet_tag3", game0, StringComparison.Ordinal);
    }

    [Fact]
    public void A_units_own_turret_takes_another_arc_and_aim()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        // the second turret says how far it turns; the first says nothing of its arc or aim
        Dictionary<string, string> files = Files();
        files["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"] = Loadouts.Replace("""
                    Tag = 'tourelle2'
            """, """
                    AngleRotationMax = 3.1416
                    AngleRotationMaxPitch = 0.2
                    Tag = 'tourelle2'
            """, StringComparison.Ordinal);
        GameFileWriters.BaseZip(zip, files);
        (UnitCatalog game, _) = Read(zip);
        Assert.Equal(3.1416, game.Loadouts!["WeaponDescriptor_Test_Tank_US"].Turrets[1].Motion?.TurnLimit);
        Assert.True(LoadoutRules.Writes(GameTitle.SteelDivision2, LoadoutChange.Aim));
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        var edit = new UnitEdit { Descriptor = Tank };
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Aim, 0, 0, MountText: LoadoutRules.AimText(0.5236, 0.3, 0.1)));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Aim, 1, 0, MountText: LoadoutRules.AimText(1.5708, null, 0.05)));
        mod.UnitEdits.Add(edit);
        // the preview shows the turrets as the rules make them
        Loadout shown = LoadoutRules.Changed(game.Loadouts["WeaponDescriptor_Test_Tank_US"], edit.LoadoutChanges, OwnLoadout);
        Assert.Equal((0.5236, 0.3, -0.1), (shown.Turrets[0].Motion!.TurnLimit, shown.Turrets[0].Motion!.HighestPitch, shown.Turrets[0].Motion!.LowestPitch));

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts);
        Loadout own = Read(zip, RunOnEachFile(rules, files)).Catalog.Loadouts![OwnLoadout];
        Assert.Equal((0.5236, 0.3, -0.1), (own.Turrets[0].Motion!.TurnLimit, own.Turrets[0].Motion!.HighestPitch, own.Turrets[0].Motion!.LowestPitch));
        Assert.Equal((1.5708, 0.2, -0.05), (own.Turrets[1].Motion!.TurnLimit, own.Turrets[1].Motion!.HighestPitch, own.Turrets[1].Motion!.LowestPitch));
        Assert.Equal(["Ammo_Test_Canon_75mm_AP", "Ammo_Test_MG_30cal"], own.Mounts.Select(mount => mount.Ammunition));
    }

    /// <summary>The Steel Division 2 mod made with the game's CreateNewMod on the test computer; the test passes without looking where it is not.</summary>
    private const string InstalledGfx = @"E:\Steel Division 2\Mods\Test Mod\GameData\Generated\Gameplay\Gfx";

    [Fact]
    public void A_real_units_turret_added_fires_and_aims_through_the_games_own_files()
    {
        string[] names = ["GeneratedDepictionUnitWeaponBlock.ndf", "GeneratedDepictionWeaponBlock.ndf", "GeneratedDepictionFXWeapons.ndf", "GeneratedDepictionUnitOperatorBlock.ndf"];
        if (!names.All(name => File.Exists(Path.Combine(InstalledGfx, name)))) return;
        Dictionary<string, string> texts = names.ToDictionary(name => name, name => File.ReadAllText(Path.Combine(InstalledGfx, name)));
        var files = new GameDataFiles([.. texts.Select(pair => new ChangedFile("C:/Mod/GameData/Generated/Gameplay/Gfx/" + pair.Key, pair.Value))]);
        SteelDivisionLooks looks = SteelDivisionLooks.Read(files);

        // the Sherman's fifth turret, turning, its gun firing from the main gun's point
        SteelDivisionLooks.Look? look = looks.LookFor("Gfx_M4A1_76_US_Autogen",
            [new SteelDivisionLooks.Added(8, "Ammo_M2HB_12_7mm_vehicule", 5, "fx_tourelle1_tir_01")], [new SteelDivisionLooks.Aimed(5, true, 0.7854, 0.3, 0.1)]);

        Assert.NotNull(look);
        Assert.Empty(look.Unseen);
        // the game's machine guns fire a stream
        Assert.Equal(["( [ 'weapon_effet_tag8', 'tir_c', '1' ], Weapon_EZ_M4A1_76_US_weapon8 )"], look.Entries);
        var rules = new List<Rule>
        {
            new() { Name = "blocks", Kind = "Add", Params = new() { ["Text"] = look.Blocks, ["Name"] = "" } },
            new()
            {
                Name = "list", Kind = "Edit", LogicGate = "All", Params = new() { ["Scope"] = "constants" },
                Actions = [new RuleAction { Target = "Weapons_M4A1_76_US", Operator = "Insert [array]", Value = "LastIndex: " + look.Entries[0] }],
            },
            new()
            {
                Name = "operators", Kind = "Edit", LogicGate = "All", Params = new() { ["Scope"] = "constants" },
                Actions = [new RuleAction { Target = "Operators_M4A1_76_US", Operator = "Insert [array]", Value = "LastIndex: " + look.Operators.Single() }],
            },
        };
        foreach ((string file, Rule rule) in new[] { (names[1], rules[0]), (names[0], rules[1]), (names[3], rules[2]) })
        {
            var engine = new NdfEngine();
            engine.Load(texts[file]);
            RunResult result = engine.Run([rule], new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.True(result.Edits > 0, rule.Name + " changed nothing in " + file);
        }
    }

    [Fact]
    public void A_weapon_with_no_flash_fires_unseen_and_the_others_are_shown()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        files["Generated/Gameplay/Gfx/GeneratedDepictionFXWeapons.ndf"] = Effects[..Effects.IndexOf("template FXWeapon_Test_MG_30cal", StringComparison.Ordinal)];
        GameFileWriters.BaseZip(zip, files);
        (UnitCatalog game, SteelDivisionLooks looks) = Read(zip);
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        var edit = new UnitEdit { Descriptor = Tank };
        string turret = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, 3, 0.5, 0.2, 0.1, game: GameTitle.SteelDivision2);
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.NewTurret, 2, 0, MountText: turret, FiresFrom: "fx_tourelle1_tir_01"));
        edit.LoadoutChanges.Add(new LoadoutChange(LoadoutChange.Add, 2, 0, "Ammo_Test_MG_30cal",
            LoadoutRules.SteelDivisionMountText(null, "Ammo_Test_MG_30cal", "weapon_effet_tag" + LoadoutRules.NumberBlank), Number: 100));
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks);

        // no block or entry for it, and no operator for a fixed turret: only the loadout's rules and the note
        Assert.DoesNotContain(rules, rule => rule?["Name"]?.ToString().Contains("Units.Rule.TurretLook", StringComparison.Ordinal) == true);
        Assert.Contains(rules, rule => rule?["Params"]?[UnitChangeRules.NoteKey] is not null);
        RunOnEachFile(rules, files);
    }
}
