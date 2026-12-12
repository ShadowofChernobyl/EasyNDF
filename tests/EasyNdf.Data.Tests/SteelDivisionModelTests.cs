using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A Steel Division 2 vehicle given another game unit's model: a depiction of its own, a copy of the model's, which
/// fires the unit's own weapons' flashes and sounds from the model's points; the unit, its showroom unit and its wreck
/// name it. Files laid out as the game's, with made-up names.
/// </summary>
public class SteelDivisionModelTests
{
    private const string Tank = "Descriptor_Unit_Test_Tank_US", Heavy = "Descriptor_Unit_Test_Heavy_GR";

    private const string Units = """
        export Descriptor_Unit_Test_Tank_US is TEntityDescriptor
        (
            DescriptorId      = GUID:{00000000-0000-0000-0000-000000000001}
            Modules           = [
                    TApparenceModelModuleDescriptor
                    (
                        Depiction = ~/Gfx_Test_Tank_US
                    ),
            ]
        )
        export Descriptor_Unit_Test_Heavy_GR is TEntityDescriptor
        (
            DescriptorId      = GUID:{00000000-0000-0000-0000-000000000002}
            Modules           = [
                    TApparenceModelModuleDescriptor
                    (
                        Depiction = ~/Gfx_Test_Heavy_GR
                    ),
            ]
        )
        """;

    private const string Lists = """
        Weapons_Test_Tank_US is MAP
        [
            ( [ 'weapon_effet_tag1', 'tir', '1' ], Weapon_Test_Tank_US_weapon1_slot1 ),
            ( [ 'weapon_effet_tag2', 'tir_c', '1' ], Weapon_Test_Tank_US_weapon2_slot1 ),
        ]

        Weapons_Test_Heavy_GR is MAP
        [
            ( [ 'weapon_effet_tag1', 'tir', '1' ], Weapon_Test_Heavy_GR_weapon1_slot1 ),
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
        private Weapon_Test_Heavy_GR_weapon1_slot1 is TCompositeHappening
        (
            SubHappenings =
            [
                FXWeapon_Test_Canon_88mm
                (
                    Anchor = 'Fx_tourelle1_tir_02'
                    TurretIndexAsString = '1'
                ),
                SFXWeapon_Test_Canon_88mm
            ]
        )
        """;

    private const string Depictions = """
        // Dépiction de l'unité Test_Heavy_GR
        Gfx_Test_Heavy_GR_Autogen is TTimelyReceiverFactoryCarrier
        (
            DepictionTemplate = TDepictionTemplate
            (
                DepictionAlternatives = [
                    DepictionDescriptor_LOD_High( MeshDescriptor = Modele_Test_Heavy_GR ),
                ]
                Operators = []
                          + Operators_Test_Heavy_GR
                Actions = MAP []
                        + Weapons_Test_Heavy_GR
                        + DepictionAction_MovementFX_Tracked
            )
        )
        """;

    private static string Shown(string kind, string name) => $$"""
        export Descriptor_{{kind}}_Test_Tank_US is TEntityDescriptor
        (
            Modules = [
                TApparenceModelModuleDescriptor
                (
                    Depiction = ~/Gfx_Test_Tank_US
                ),
            ]
        )
        // {{name}}
        """;

    private static Dictionary<string, string> Files() => new()
    {
        ["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] = Units,
        ["Generated/Gameplay/Gfx/GeneratedDepictionUnitWeaponBlock.ndf"] = Lists,
        ["Generated/Gameplay/Gfx/GeneratedDepictionWeaponBlock.ndf"] = Blocks,
        ["Generated/Gameplay/Gfx/Depictions/GeneratedDepictionVehicles.ndf"] = Depictions,
        ["Generated/Gameplay/Gfx/ShowRoomUnits.ndf"] = Shown("ShowRoomUnit", "showroom"),
        ["Generated/Gameplay/Gfx/UniteCadavreDescriptor.ndf"] = Shown("UnitCadavre", "wreck"),
    };

    [Fact]
    public void A_vehicle_takes_another_units_model_and_fires_its_own_weapons_from_its_points()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game;
        SteelDivisionLooks looks;
        using (var files = new GameDataFiles(zip, null, null))
            (game, looks) = (UnitReader.Read(files, GameTitle.SteelDivision2, GameTexts.FromPairs([])), SteelDivisionLooks.Read(files));
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        mod.UnitEdits.Add(new UnitEdit
        {
            Descriptor = Tank,
            OwnModel = new OwnModel { Key = "EZ_Test_Tank_US", ModelOf = Heavy, ModelOfName = "Heavy" },
        });

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks);
        Dictionary<string, string> changed = RunOnEachFile(rules, Files());

        // the unit, its showroom unit and its wreck are drawn with its own depiction
        foreach (string file in (string[])["UniteDescriptor.ndf", "ShowRoomUnits.ndf", "UniteCadavreDescriptor.ndf"])
            Assert.Contains("Depiction = ~/Gfx_EZ_Test_Tank_US", changed[file], StringComparison.Ordinal);
        Assert.Contains("Depiction = ~/Gfx_Test_Heavy_GR", changed["UniteDescriptor.ndf"], StringComparison.Ordinal);
        // a copy of the model's, firing the unit's own list
        string depiction = changed["GeneratedDepictionVehicles.ndf"];
        Assert.Matches(@"Gfx_EZ_Test_Tank_US is TTimelyReceiverFactoryCarrier\s*\(\s*DepictionTemplate", depiction);
        Assert.Matches(@"(?s)Gfx_EZ_Test_Tank_US is .*Modele_Test_Heavy_GR.*Operators_Test_Heavy_GR.*\+ Weapons_EZ_Test_Tank_US", depiction);
        // the unit's weapons, each with its own effect, from the model's point on the same turret, or its first
        Assert.Matches(@"'weapon_effet_tag1',\s*'tir',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon1", changed["GeneratedDepictionUnitWeaponBlock.ndf"]);
        Assert.Matches(@"'weapon_effet_tag2',\s*'tir_c',\s*'1'\s*\],\s*Weapon_EZ_Test_Tank_US_weapon2", changed["GeneratedDepictionUnitWeaponBlock.ndf"]);
        string blocks = changed["GeneratedDepictionWeaponBlock.ndf"];
        Assert.Matches(@"Weapon_EZ_Test_Tank_US_weapon1 is TCompositeHappening\s*\(\s*SubHappenings\s*=\s*\[\s*FXWeapon_Test_Canon_75mm_AP\s*\(\s*Anchor = 'Fx_tourelle1_tir_02'\s*TurretIndexAsString = '1'", blocks);
        Assert.Matches(@"Weapon_EZ_Test_Tank_US_weapon2 is TCompositeHappening\s*\(\s*SubHappenings\s*=\s*\[\s*FXWeapon_Test_MG_30cal\s*\(\s*Anchor = 'Fx_tourelle1_tir_02'\s*TurretIndexAsString = '1'", blocks);
        // the game's own stay as they were
        Assert.Contains("Anchor = 'Fx_tourelle2_tir_01'", blocks, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_vehicle_with_another_units_model_has_its_own_showroom_unit_and_wreck()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game;
        SteelDivisionLooks looks;
        using (var files = new GameDataFiles(zip, null, null))
            (game, looks) = (UnitReader.Read(files, GameTitle.SteelDivision2, GameTexts.FromPairs([])), SteelDivisionLooks.Read(files));
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        const string hunter = "Descriptor_Unit_EZ_Hunter_US";
        mod.Units.Add(new ModUnit
        {
            Descriptor = hunter, MadeFrom = Tank, Name = "Hunter",
            OwnModel = new OwnModel { Key = "EZ_Hunter_US", ModelOf = Heavy, ModelOfName = "Heavy" },
        });

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks);
        Dictionary<string, string> changed = RunOnEachFile(rules, Files());

        // copies of the tank's showroom unit and wreck, drawn with the new unit's depiction; the game's own stay as they were
        foreach ((string file, string kind) in new[] { ("ShowRoomUnits.ndf", "ShowRoomUnit"), ("UniteCadavreDescriptor.ndf", "UnitCadavre") })
        {
            Assert.Matches(@"(?s)Descriptor_" + kind + @"_EZ_Hunter_US is TEntityDescriptor.*Depiction = ~/Gfx_EZ_Hunter_US", changed[file]);
            Assert.Matches(@"(?s)Descriptor_" + kind + @"_Test_Tank_US is TEntityDescriptor\s*\(\s*Modules = \[\s*TApparenceModelModuleDescriptor\s*\(\s*Depiction = ~/Gfx_Test_Tank_US", changed[file]);
        }
        // the unit names its own wreck and depiction
        string unit = changed["UniteDescriptor.ndf"][changed["UniteDescriptor.ndf"].IndexOf(hunter + " is", StringComparison.Ordinal)..];
        Assert.Contains("Depiction = ~/Gfx_EZ_Hunter_US", unit, StringComparison.Ordinal);
    }

    [Fact]
    public void A_vehicle_given_a_model_of_the_users_own_is_left_as_the_game_has_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game;
        SteelDivisionLooks looks;
        using (var files = new GameDataFiles(zip, null, null))
            (game, looks) = (UnitReader.Read(files, GameTitle.SteelDivision2, GameTexts.FromPairs([])), SteelDivisionLooks.Read(files));
        var mod = new Mod { Name = "My mod", Game = GameTitle.SteelDivision2 };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, OwnModel = new OwnModel { Key = "EZ_Test_Tank_US", Folder = "Assets/3D/Units/US/EZ_Test_Tank_US" } });

        Assert.Empty(UnitChangeRules.For(mod, game.Units, new TextCatalog(), game.Loadouts, steelDivisionLooks: looks));
    }

    /// <summary>The Steel Division 2 mod made with the game's CreateNewMod on the test computer; the test passes without looking where it is not.</summary>
    private const string InstalledGfx = @"E:\Steel Division 2\Mods\Test Mod\GameData\Generated\Gameplay\Gfx";

    [Fact]
    public void A_real_vehicle_takes_another_ones_model_through_the_games_own_files()
    {
        string[] names = ["GeneratedDepictionUnitWeaponBlock.ndf", "GeneratedDepictionWeaponBlock.ndf", "Depictions/GeneratedDepictionVehicles.ndf", "GeneratedDepictionFXWeapons.ndf"];
        if (!names.All(name => File.Exists(Path.Combine(InstalledGfx, name)))) return;
        Dictionary<string, string> texts = names.ToDictionary(name => name, name => File.ReadAllText(Path.Combine(InstalledGfx, name)));
        var files = new GameDataFiles([.. texts.Select(pair => new ChangedFile("C:/Mod/GameData/Generated/Gameplay/Gfx/" + pair.Key, pair.Value))]);
        SteelDivisionLooks looks = SteelDivisionLooks.Read(files);

        // the Firefly's 17-pounder and hull machine gun, on the Sherman M4A1 (76)'s model
        SteelDivisionLooks.Model? model = looks.ModelFor("Gfx_Sherman_Firefly_CAN", "Gfx_M4A1_76_US", "EZ_Sherman_Firefly_CAN");

        Assert.NotNull(model);
        Assert.Equal("GeneratedDepictionVehicles.ndf", model.DepictionFile);
        Assert.Contains("Modele_M4A1_76_US", model.Depiction, StringComparison.Ordinal);
        Assert.Contains("FXWeapon_Canon_QF_17pdr_AP", model.Blocks, StringComparison.Ordinal);
        Assert.Contains("FXWeapon_M1919_7_62mm_vehicule", model.Blocks, StringComparison.Ordinal);
        foreach ((string file, string text) in new[] { (names[2], model.Depiction), (names[1], model.Blocks), (names[0], model.List) })
        {
            var engine = new NdfEngine();
            engine.Load(texts[file]);
            RunResult result = engine.Run([new Rule { Name = file, Kind = "Add", Params = new() { ["Text"] = text, ["Name"] = "" } }], new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.True(result.Edits > 0, file + " changed nothing");
        }
        // the Firefly's 17-pounder swapped for the 76 mm gun: its own depiction, the 76's flash from the 17-pounder's point
        SteelDivisionLooks.Model? swapped = looks.ModelFor("Gfx_Sherman_Firefly_CAN", "Gfx_Sherman_Firefly_CAN", "EZ_Sherman_Firefly_CAN",
            new Dictionary<int, string> { [1] = "Ammo_Canon_M1A1_76mmL_AP" });
        Assert.NotNull(swapped);
        Assert.Empty(swapped.Kept);
        Assert.Matches(@"Weapon_EZ_Sherman_Firefly_CAN_weapon1 is TCompositeHappening\s*\(\s*SubHappenings\s*=\s*\[\s*FXWeapon_Canon_M1A1_76mmL_AP\s*\(", swapped.Blocks);
        foreach ((string file, string text) in new[] { (names[2], swapped.Depiction), (names[1], swapped.Blocks), (names[0], swapped.List) })
        {
            var engine = new NdfEngine();
            engine.Load(texts[file]);
            RunResult result = engine.Run([new Rule { Name = file, Kind = "Add", Params = new() { ["Text"] = text, ["Name"] = "" } }], new RunOptions());
            Assert.Equal("", result.ParseError);
        }
    }

    /// <summary>Runs the rules on each file, as the export does, and gives back the files they changed by name; every rule must change something.</summary>
    private static Dictionary<string, string> RunOnEachFile(JsonArray rules, Dictionary<string, string> files)
    {
        var changed = new Dictionary<string, string>();
        foreach ((string path, string text) in files)
        {
            JsonArray forFile = DivisionChangeRules.ForFile(rules, Path.GetFileName(path));
            if (forFile.Count == 0) continue;
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(forFile), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.True(result.Stats.All(rule => rule.Skipped == 0), string.Join(" | ", result.Warnings.Select(warning => warning.Message)));
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.Edits > 0, rule.Name + " changed nothing in " + path));
            changed[Path.GetFileName(path)] = result.Text!;
        }
        return changed;
    }
}
