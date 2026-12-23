using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A unit given another weapon shows it as the game's units with it do (<see cref="WeaponLooks"/>): a squad holds,
/// fires and poses with it, an aircraft fires it and hangs it, each in a look of the unit's own, so no unit sharing the
/// look changes; a weapon no unit shows keeps the model its place had, and the Export log says so.
/// </summary>
public class WeaponLooksTests
{
    private const string Rifles = "Descriptor_Unit_Rifles_US", Gunners = "Descriptor_Unit_Gunners_US", Jet = "Descriptor_Unit_Jet_US", Bomber = "Descriptor_Unit_Bomber_US",
        Uaz = "Descriptor_Unit_UAZ_DDR";

    // two squads as the game lays them out: Rifles (M16, M60 with the 'mmg' pose), Gunners (M16, M249)
    private const string Infantry = """
        AllWeaponAlternatives_Rifles_US is [
          TDepictionVisual( SelectorId = ['WeaponAlternative_1'] MeshDescriptor = $/GFX/DepictionResources/Modele_M16A2 ),
          TDepictionVisual( SelectorId = ['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M60 ),
          TMeshlessDepictionDescriptor( SelectorId = ['none'] ReferenceMeshForSkeleton = $/GFX/DepictionResources/Modele_M60 ),
        ]
        AllWeaponSubDepiction_Rifles_US is TemplateAllSubWeaponDepiction
        (
          Alternatives = AllWeaponAlternatives_Rifles_US
          Operators = [
            DepictionOperator_WeaponInstantFireInfantry
            (
              FireEffectTag = "FireEffect_FM_M16"
              WeaponShootDataPropertyName = "WeaponShootData_0_1"
            ),
            DepictionOperator_WeaponInstantFireInfantry
            (
              FireEffectTag = "FireEffect_MMG_M60"
              WeaponShootDataPropertyName = "WeaponShootData_0_2"
            ),
          ]
        )
        AllWeaponSubDepictionBackpack_Rifles_US is TemplateAllSubBackpackWeaponDepiction
        (
          Alternatives = AllWeaponAlternatives_Rifles_US
        )
        TacticDepiction_Rifles_US_Alternatives is [
          TDepictionVisual( SelectorId = [LOD_High, '01'] MeshDescriptor = $/GFX/DepictionResources/Modele_Rifles_US ),
        ]
        TacticDepiction_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic
        (
          Selector = InfantrySelectorTactic_01_01
          Alternatives = TacticDepiction_Rifles_US_Alternatives
          SubDepictions = [AllWeaponSubDepiction_Rifles_US, AllWeaponSubDepictionBackpack_Rifles_US]
          Operators = [DepictionOperator_SkeletalAnimation2_Default( ConditionalTags = [ ('mmg', 'WeaponAlternative_2') ] )]
        )
        TacticDepiction_Rifles_US_Ghost is TemplateInfantryDepictionFactoryGhost
        (
          Selector = InfantrySelectorTactic_01_01
          Alternatives = TacticDepiction_Rifles_US_Alternatives
        )
        AllWeaponAlternatives_Gunners_US is [
          TDepictionVisual( SelectorId = ['WeaponAlternative_1'] MeshDescriptor = $/GFX/DepictionResources/Modele_M16A2 ),
          TDepictionVisual( SelectorId = ['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M249 ),
        ]
        AllWeaponSubDepiction_Gunners_US is TemplateAllSubWeaponDepiction
        (
          Alternatives = AllWeaponAlternatives_Gunners_US
          Operators = [
            DepictionOperator_WeaponInstantFireInfantry
            (
              FireEffectTag = "FireEffect_FM_M16"
              WeaponShootDataPropertyName = "WeaponShootData_0_1"
            ),
            DepictionOperator_WeaponInstantFireInfantry
            (
              FireEffectTag = "FireEffect_SAW_M249"
              WeaponShootDataPropertyName = "WeaponShootData_0_2"
            ),
          ]
        )
        TacticDepiction_Gunners_US_Alternatives is [
          TDepictionVisual( SelectorId = [LOD_High, '01'] MeshDescriptor = $/GFX/DepictionResources/Modele_Gunners_US ),
          TDepictionVisual( SelectorId = [LOD_High, '02'] MeshDescriptor = $/GFX/DepictionResources/Modele_Gunners_US_02 ),
        ]
        TacticDepiction_Gunners_US_Soldier is TemplateInfantryDepictionFactoryTactic
        (
          Selector = InfantrySelectorTactic_01_02
          Alternatives = TacticDepiction_Gunners_US_Alternatives
          SubDepictions = [AllWeaponSubDepiction_Gunners_US]
          Operators = [DepictionOperator_SkeletalAnimation2_Default()]
        )
        TacticDepiction_Gunners_US_Ghost is TemplateInfantryDepictionFactoryGhost
        (
          Selector = InfantrySelectorTactic_01_02
          Alternatives = TacticDepiction_Gunners_US_Alternatives
        )
        unnamed TTransportedInfantryCatalogEntries
        (
            Catalog = $/DepictionCore/TransportedInfantryCatalog
            Entries =
            [
                TTransportedInfantryEntry
                (
                    Count = 1
                    Identifier = "Rifles_US"
                    Meshes = [ $/GFX/DepictionResources/Modele_Rifles_US ]
                    UniqueCount = 1
                    UnitMimetic = TacticDepiction_Rifles_US_Soldier
                    UnitMimeticGhost = TacticDepiction_Rifles_US_Ghost
                ),
                TTransportedInfantryEntry
                (
                    Count = 2
                    Identifier = "Gunners_US"
                    Meshes = [ $/GFX/DepictionResources/Modele_Gunners_US, $/GFX/DepictionResources/Modele_Gunners_US_02 ]
                    UniqueCount = 1
                    UnitMimetic = TacticDepiction_Gunners_US_Soldier
                    UnitMimeticGhost = TacticDepiction_Gunners_US_Ghost
                ),
            ]
        )
        unnamed TUnitMimeticRegistration
        (
            GfxProperties = $/DepictionCore/GfxProperties
            UnitMimetics = MAP
            [
                ('squad_Gunners_US', TemplateInfantryDepictionSquad( SoundOperator = $/GFX/Sound/DepictionOperator_MovementSound_SM_Infanterie_US)),
                ('squad_Rifles_US', TemplateInfantryDepictionSquad( SoundOperator = $/GFX/Sound/DepictionOperator_MovementSound_SM_Infanterie_US)),
            ]
        )
        """;

    // a plane with bombs (shoot 2, WeaponIndex 2), a bomber with rocket pods (shoot 1, WeaponIndex 1)
    private const string Aerial = """
        Op_Jet_US_Weapon2 is DepictionOperator_WeaponMissileCarriageFire
        (
            Connoisseur = MissileCarriage_Jet_US
            FireEffectTag = "weapon_effet_tag2"
            WeaponIndex = 2
            WeaponShootDataPropertyName = [ "WeaponShootData_0_2" ]
        )
        unnamed TacticAerialDepictionRegistration
        (
            BlackHoleKey = 'Jet_US'
            Alternatives = Alternatives_Jet_US
            Operators = [ $/GFX/Sound/DepictionOperator_MovementSound_Jet, DepictionOperator_SoundProbe, Op_Jet_US_Weapon2, DepictionOperator_Flares ]
            Actions = MAP[
                        ( "weapon_effet_tag2", Weapon_Bomb_Mk82 ),
                    ]
                    + DepictionAction_Flare_Double

            SubDepictions = [ TSubDepiction( Anchors = [ "pilot" ] Depiction = Pilot_Jet ) ]
            SubDepictionGenerators = [ SubGenerators_Jet_US ]
        )
        Op_Bomber_US_Weapon1 is DepictionOperator_WeaponMissileCarriageFire
        (
            Connoisseur = MissileCarriage_Bomber_US
            FireEffectTag = "weapon_effet_tag1"
            WeaponIndex = 1
            WeaponShootDataPropertyName = [ "WeaponShootData_0_1" ]
        )
        unnamed TacticAerialDepictionRegistration
        (
            BlackHoleKey = 'Bomber_US'
            Alternatives = Alternatives_Bomber_US
            Operators = [ $/GFX/Sound/DepictionOperator_MovementSound_Bomber, Op_Bomber_US_Weapon1, DepictionOperator_TurretCannonGatling_SlowRotation( XAxisRotationNode="canon_01" ) ]
            Actions = MAP[
                        ( "weapon_effet_tag1", Weapon_RocketAir_Hydra ),
                    ]
                    + DepictionAction_Flare_Simple
            SubDepictions = [ TSubDepiction( Anchors = [ "pilot", "pilot2" ] Depiction = Pilot_Bomber ) ]
            SubDepictionGenerators = [ SubGenerators_Bomber_US ]
        )
        """;

    private const string Carriages = """
        export MissileCarriage_Jet_US is TMissileCarriageConnoisseur
        (
            MeshDescriptor = $/GFX/DepictionResources/Modele_Jet_US
            PylonSet = ~/DepictionPylonSet_Airplane_Default
            WeaponInfos =
            [
                TMissileCarriageWeaponInfo( MissileCount=8 MissileType=eAGM MountingType=eMountingBomb WeaponIndex=2 ),
            ]
        )
        export MissileCarriage_Bomber_US is TMissileCarriageConnoisseur
        (
            PylonSet = ~/DepictionPylonSet_Airplane_Default
            WeaponInfos =
            [
                TMissileCarriageWeaponInfo( MissileCount=38 MissileType=eAGM MountingType=eMountingPod WeaponIndex=1 ),
            ]
        )
        """;

    private const string CarriageDepictions = """
        SubGenerators_Jet_US is TStaticMissileCarriageSubDepictionGenerator
        (
            MissileCarriageConnoisseur = MissileCarriage_Jet_US
            Missiles =
            [
                TStaticMissileCarriageSubDepictionMissileInfo
                (
                    Depiction = TemplateDepictionStaticMissiles
                    (
                        PhysicalProperty = "Tourelle2_MissileCount"
                        ProjectileModelResource = $/GFX/DepictionResources/Modele_Missile_Mk_82
                    )
                    MissileCount = 8
                    WeaponIndex = 2
                ),
            ]
            ReferenceMesh = $/GFX/DepictionResources/Modele_Jet_US
        )
        SubGenerators_Bomber_US is TStaticMissileCarriageSubDepictionGenerator
        (
            MissileCarriageConnoisseur = MissileCarriage_Bomber_US
            Missiles = []
        )
        """;

    private const string Showrooms = """
        unnamed ShowroomAerialDepictionRegistration
        (
            BlackHoleKey = "showroom_Jet_US"
            MeshDescriptor = $/GFX/DepictionResources/Modele_Jet_US
            Operators = [ DepictionOperator_Reset_Generic ]
        )
        """;

    private const string Ghosts = """
        unnamed GhostAerialDepictionRegistration
        (
            Alternatives = Alternatives_Jet_US
            BlackHoleKey = "Jet_US"
        )
        unnamed GhostVehicleDepictionRegistration
        (
            Alternatives = Alternatives_UAZ_DDR
            BlackHoleKey = "UAZ_DDR"
            Selector = SpecificMechanicalDepictionSelector
        )
        """;

    private const string Humans = """
        unnamed TTransportedInfantryCatalogEntries
        (
            Entries = [
                TTransportedInfantryEntry
                (
                    Count = 1
                    Identifier = "UAZ_DDR"
                    Meshes = [ $/GFX/DepictionResources/MeshDescriptor_Driver_DDR ]
                    UniqueCount = 1
                ),
            ]
        )
        """;

    // two vehicles as the game lays them out: the UAZ fires its recoilless gun from its turret's point, the BTR its PKT
    private const string Vehicles = """
        DepictionOperator_UAZ_DDR_Weapon1 is DepictionOperator_WeaponInstantFire
        (
            FireEffectTag = "weapon_effet_tag1"
            Anchors = ["fx_tourelle1_tir_01"]
            WeaponShootDataPropertyName = ['WeaponShootData_0_1']
            NbProj = 1
        )
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'UAZ_DDR'
            Alternatives = Alternatives_UAZ_DDR
            Operators = [
                DepictionOperator_Turret_1_Aim,
                DepictionOperator_UAZ_DDR_Weapon1,
            ]
            Actions = MAP[
                ("weapon_effet_tag1", Weapon_Canon_SPG9),
            ] + DepictionAction_Stress_And_Wrecked
        )
        DepictionOperator_BTR_SOV_Weapon2 is DepictionOperator_WeaponContinuousFire
        (
            FireEffectTag = "weapon_effet_tag2"
            Anchors = ["fx_tourelle2_tir_01", "fx_tourelle2_tir_02"]
            WeaponShootDataPropertyName = "WeaponShootData_0_2"
            WeaponActiveAndCanShootPropertyName = "WeaponActiveAndCanShoot_2"
            NbFX = 2
        )
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'BTR_SOV'
            Operators = [ DepictionOperator_BTR_SOV_Weapon2 ]
            Actions = MAP[ ("weapon_effet_tag2", Weapon_MMG_PKT) ]
        )
        """;

    private const string Units = """
        export Descriptor_Unit_Rifles_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TInfantrySquadModuleDescriptor
                (
                    SoldierBlackHoleKey = 'Rifles_US'
                    MimeticDescriptor = Descriptor_Unit_MimeticUnit( BlackHoleKey = 'Rifles_US' )
                ),
                TTransportableModuleDescriptor( TransportedSoldier = 'Rifles_US' ),
                TCameraShowroomModuleDescriptor( ShowRoomBlackHoleIdentifier = "squad_Rifles_US" ),
                $/GFX/Weapon/WeaponDescriptor_Rifles_US,
            ]
        )
        export Descriptor_Unit_UAZ_DDR is TEntityDescriptor
        (
            ModulesDescriptors = [
                VehicleApparenceModuleDescriptor( MimeticName = "UAZ_DDR" BlackHoleKey = "UAZ_DDR" ReferenceMesh = $/GFX/DepictionResources/Modele_UAZ_DDR ),
                TCameraShowroomModuleDescriptor( ShowRoomBlackHoleIdentifier = "showroom_UAZ_DDR" ),
                $/GFX/Weapon/WeaponDescriptor_UAZ_DDR,
            ]
        )
        export Descriptor_Unit_Jet_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TApparenceModelModuleDescriptor( MimeticName = "Jet_US" BlackHoleKey = "Jet_US" ReferenceMesh = $/GFX/DepictionResources/Modele_Jet_US ),
                TMissileCarriageModuleDescriptor(Connoisseur = $/GFX/Depiction/MissileCarriage_Jet_US),
                TCameraShowroomModuleDescriptor( ShowRoomBlackHoleIdentifier = "showroom_Jet_US" ),
                $/GFX/Weapon/WeaponDescriptor_Jet_US,
            ]
        )
        """;

    private static Loadout Squad(string name, params string[] weapons) => new(name, [.. weapons.Select(_ => 1)],
        [.. weapons.Select((weapon, at) => new LoadoutTurret(at, "", "TTurretInfanterieDescriptor",
            [new LoadoutMount(at, 0, weapon, at, 1, "FireEffect_" + weapon, at + 1) { ShootNumber = at + 1 }]))]);

    private static Loadout Plane(string name, int shoot, string weapon) => new(name, [1],
        [new LoadoutTurret(0, "tourelle" + shoot, "TTurretBombardierDescriptor", [new LoadoutMount(0, 0, weapon, 0, 1, "FireEffect_" + weapon, 0) { ShootNumber = shoot }])]);

    private static readonly Dictionary<string, Loadout> Loadouts = new()
    {
        ["WeaponDescriptor_Rifles_US"] = Squad("WeaponDescriptor_Rifles_US", "Ammo_M16", "Ammo_M60"),
        ["WeaponDescriptor_Gunners_US"] = Squad("WeaponDescriptor_Gunners_US", "Ammo_M16", "Ammo_M249"),
        ["WeaponDescriptor_Jet_US"] = Plane("WeaponDescriptor_Jet_US", 2, "Ammo_Mk82"),
        ["WeaponDescriptor_Bomber_US"] = Plane("WeaponDescriptor_Bomber_US", 1, "Ammo_Hydra"),
        ["WeaponDescriptor_UAZ_DDR"] = new("WeaponDescriptor_UAZ_DDR", [10],
            [new LoadoutTurret(0, "tourelle1", "TTurretTwoAxisDescriptor", [new LoadoutMount(0, 0, "Ammo_SPG9", 0, 1, "", 1) { ShootNumber = 1 }])]),
        ["WeaponDescriptor_BTR_SOV"] = new("WeaponDescriptor_BTR_SOV", [10, 1000],
            [new LoadoutTurret(0, "tourelle1", "TTurretTwoAxisDescriptor", [new LoadoutMount(0, 0, "Ammo_KPVT", 0, 1, "", 1) { ShootNumber = 1 }, new LoadoutMount(0, 1, "Ammo_PKT", 1, 1, "", 2) { ShootNumber = 2 }])]),
    };

    private static readonly List<Unit> GameUnits =
    [
        new Unit { Descriptor = Rifles, Name = "RIFLES", WeaponSet = "WeaponDescriptor_Rifles_US", Look = new UnitLook(null, "squad_Rifles_US", "Rifles_US"), File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Gunners, Name = "GUNNERS", WeaponSet = "WeaponDescriptor_Gunners_US", Look = new UnitLook(null, "squad_Gunners_US", "Gunners_US"), File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Jet, Name = "JET", WeaponSet = "WeaponDescriptor_Jet_US", Look = new UnitLook("Modele_Jet_US", "Jet_US", "Jet_US"), Flies = true, File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Bomber, Name = "BOMBER", WeaponSet = "WeaponDescriptor_Bomber_US", Look = new UnitLook("Modele_Bomber_US", "Bomber_US", "Bomber_US"), Flies = true, File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Uaz, Name = "UAZ", WeaponSet = "WeaponDescriptor_UAZ_DDR", Look = new UnitLook("Modele_UAZ_DDR", "UAZ_DDR", "UAZ_DDR"), File = "TacticalUnits.ndf" },
        new Unit { Descriptor = "Descriptor_Unit_BTR_SOV", Name = "BTR", WeaponSet = "WeaponDescriptor_BTR_SOV", Look = new UnitLook("Modele_BTR_SOV", "BTR_SOV", "BTR_SOV"), File = "TacticalUnits.ndf" },
    ];

    private static readonly Dictionary<string, string> Files = new()
    {
        ["DepictionInfantry.ndf"] = Infantry,
        ["DepictionAerialUnits.ndf"] = Aerial,
        ["MissileCarriage.ndf"] = Carriages,
        ["MissileCarriageDepiction.ndf"] = CarriageDepictions,
        ["DepictionGhosts.ndf"] = Ghosts,
        ["DepictionVehicles.ndf"] = Vehicles,
        ["DepictionHumans.ndf"] = Humans,
        ["DepictionAerialUnitsShowroom.ndf"] = Showrooms,
        ["TacticalUnits.ndf"] = Units,
    };

    private static WeaponLooks Looks(string infantry = Infantry)
    {
        using var files = new GameDataFiles([
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf", infantry),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionAerialUnits.ndf", Aerial),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionGhosts.ndf", Ghosts),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf", Vehicles),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionHumans.ndf", Humans),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionAerialUnitsShowroom.ndf", Showrooms),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/MissileCarriage.ndf", Carriages),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/MissileCarriageDepiction.ndf", CarriageDepictions),
        ]);
        return WeaponLooks.Read(files, GameUnits, Loadouts);
    }

    private static JsonArray RulesFor(string unit, params LoadoutChange[] changes) => RulesFor(unit, null, changes);

    private static JsonArray RulesFor(string unit, OwnModel? model, params LoadoutChange[] changes)
    {
        var mod = new Mod();
        mod.UnitEdits.Add(new UnitEdit { Descriptor = unit, LoadoutChanges = [.. changes], OwnModel = model });
        return UnitChangeRules.For(mod, GameUnits, new TextCatalog(), Loadouts, null, null, Looks());
    }

    /// <summary>The rules for a file run on its made-up text: the file they give, which must read back as NDF.</summary>
    private static string Run(JsonArray rules, string file)
    {
        var mine = new JsonArray([.. rules.Where(rule => rule!["Armory"]?["File"]?.ToString() == file).Select(rule => rule!.DeepClone())]);
        Assert.NotEmpty(mine);
        var engine = new NdfEngine();
        engine.LoadForRun(Files[file]);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(mine), new RunOptions { WantText = true, CheckOutput = true });
        Assert.Equal("", result.ParseError);
        Assert.All(result.Stats, stats => Assert.Equal(0, stats.Skipped));
        return result.Text!;
    }

    [Fact]
    public void A_squad_with_its_own_list_of_soldier_models_has_them_in_battle_riding_and_as_a_ghost()
    {
        var model = new OwnModel
        {
            Key = "EZ_Rifles_US", CopiedKey = "Rifles_US", Kind = OwnModel.SquadKind,
            SquadModels = ["Modele_Gunners_US_02", "Modele_Rifles_US", "Modele_Gunners_US"], SquadFrom = ["GUNNERS", null, "GUNNERS"],
            SquadLow = "Modele_Gunners_US", SquadUnique = 1,
        };
        JsonArray rules = RulesFor(Rifles, model);
        string depictions = Run(rules, "DepictionInfantry.ndf").Replace("\r", "", StringComparison.Ordinal);
        // its own list, in its order, with its far-away model, and a selector with its unique count
        Assert.Contains("TacticDepiction_EZ_Rifles_US_Alternatives is [\n"
            + "  TDepictionVisual( SelectorId = [LOD_High, '01'] MeshDescriptor = $/GFX/DepictionResources/Modele_Gunners_US_02 ),\n"
            + "  TDepictionVisual( SelectorId = [LOD_High, '02'] MeshDescriptor = $/GFX/DepictionResources/Modele_Rifles_US ),\n"
            + "  TDepictionVisual( SelectorId = [LOD_High, '03'] MeshDescriptor = $/GFX/DepictionResources/Modele_Gunners_US ),\n"
            + "  TDepictionVisual( SelectorId = [LOD_Low]  MeshDescriptor = $/GFX/DepictionResources/Modele_Gunners_US ),\n]", depictions);
        Assert.Contains("InfantrySelectorTactic_EZ_Rifles_US is TemplateInfantrySelectorTactic( Surrogates=TacticDepiction_03_Surrogates UniqueCount=1 )", depictions);
        string soldier = depictions[depictions.IndexOf("TacticDepiction_EZ_Rifles_US_Soldier is", StringComparison.Ordinal)..];
        Assert.StartsWith("TacticDepiction_EZ_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic\n(\n  Selector = InfantrySelectorTactic_EZ_Rifles_US\n  Alternatives = TacticDepiction_EZ_Rifles_US_Alternatives", soldier);
        // its weapons stay its own
        Assert.Contains("['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M60", depictions);
        // its ghost shows the same soldiers
        Assert.Contains("TacticDepiction_EZ_Rifles_US_Ghost is TemplateInfantryDepictionFactoryGhost\n(\n  Selector = InfantrySelectorTactic_EZ_Rifles_US\n  Alternatives = TacticDepiction_EZ_Rifles_US_Alternatives", depictions);
        // riding: the same models, count and unique count
        string entry = depictions[depictions.IndexOf("Identifier = \"EZ_Rifles_US\"", StringComparison.Ordinal)..];
        Assert.Matches("Count = 3\\s+Identifier = \"EZ_Rifles_US\"", depictions);
        Assert.Contains("$/GFX/DepictionResources/Modele_Gunners_US_02,\n                $/GFX/DepictionResources/Modele_Rifles_US,\n                $/GFX/DepictionResources/Modele_Gunners_US,", entry);
        Assert.Matches("^[^)]*UniqueCount = 1", entry);
        Assert.Contains("UnitMimeticGhost = TacticDepiction_EZ_Rifles_US_Ghost", entry);
        // the game's own squads are left as they are
        Assert.Contains("TacticDepiction_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic\n(\n  Selector = InfantrySelectorTactic_01_01", depictions);
        Assert.Contains("SoldierBlackHoleKey = 'EZ_Rifles_US'", Run(rules, "TacticalUnits.ndf"));
    }

    [Fact]
    public void A_squads_own_list_of_soldier_models_is_kept_in_the_mod_file()
    {
        var model = new OwnModel { Key = "EZ_Rifles_US", Kind = OwnModel.SquadKind, SquadModels = ["Modele_A", "Modele_B"], SquadFrom = [null, "GUNNERS"], SquadLow = "Modele_A_LOW", SquadLowFrom = "GUNNERS", SquadUnique = 2 };
        OwnModel back = OwnModel.FromJson(model.ToJson())!;
        Assert.Equal(["Modele_A", "Modele_B"], back.SquadModels);
        Assert.Equal([null, "GUNNERS"], back.SquadFrom);
        Assert.Equal("Modele_A_LOW", back.SquadLow);
        Assert.Equal("GUNNERS", back.SquadLowFrom);
        Assert.Equal(2, back.SquadUnique);
        Assert.True(back.IsSquadList);
        Assert.Null(new OwnModel().ToJson()["SquadModels"]);
    }

    [Fact]
    public void A_squad_given_another_squads_model_has_its_soldiers_and_keeps_its_own_weapons()
    {
        var model = new OwnModel { Key = "EZ_Rifles_US", CopiedKey = "Rifles_US", Kind = OwnModel.SquadKind, ModelOf = Gunners, ModelOfName = "GUNNERS", ModelOfKey = "Gunners_US" };
        JsonArray rules = RulesFor(Rifles, model);
        string depictions = Run(rules, "DepictionInfantry.ndf");
        // the copy's soldiers are the Gunners', picked as theirs are; its weapons are its own
        Assert.Contains("TacticDepiction_EZ_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic", depictions);
        string soldier = depictions[depictions.IndexOf("TacticDepiction_EZ_Rifles_US_Soldier is", StringComparison.Ordinal)..];
        Assert.StartsWith("TacticDepiction_EZ_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic\n(\n  Selector = InfantrySelectorTactic_01_02\n  Alternatives = TacticDepiction_Gunners_US_Alternatives",
            soldier.Replace("\r", "", StringComparison.Ordinal));
        Assert.Contains("['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M60", depictions);
        Assert.Contains("ConditionalTags = [ ('mmg', 'WeaponAlternative_2') ]", depictions);
        // riding and as a ghost, the Gunners' soldiers too
        Assert.Contains("Identifier = \"EZ_Rifles_US\"", depictions);
        string entry = depictions[depictions.IndexOf("Identifier = \"EZ_Rifles_US\"", StringComparison.Ordinal)..];
        Assert.Contains("Meshes = [ $/GFX/DepictionResources/Modele_Gunners_US, $/GFX/DepictionResources/Modele_Gunners_US_02 ]", entry);
        Assert.Contains("UnitMimeticGhost = TacticDepiction_Gunners_US_Ghost", entry);
        Assert.Matches(@"Count = 2\s+Identifier = ""EZ_Rifles_US""", depictions);
        // the deck builder's squad, under the key the unit's showroom names
        Assert.Contains("('squad_EZ_Rifles_US', TemplateInfantryDepictionSquad( SoundOperator = $/GFX/Sound/DepictionOperator_MovementSound_SM_Infanterie_US))", depictions);

        string units = Run(rules, "TacticalUnits.ndf");
        Assert.Contains("SoldierBlackHoleKey = 'EZ_Rifles_US'", units);
        Assert.Contains("TransportedSoldier = 'EZ_Rifles_US'", units);
        Assert.Contains("ShowRoomBlackHoleIdentifier = \"squad_EZ_Rifles_US\"", units);
        // no vehicle's files: a squad's model is its look's copy alone
        Assert.DoesNotContain(rules, rule => rule!["Armory"]?["File"]?.ToString() == UnitChangeRules.VehicleDepictionsFile);
    }

    [Fact]
    public void A_plane_given_another_planes_model_has_its_levels_and_hangs_its_own_weapons_on_it()
    {
        var model = new OwnModel
        {
            Key = "EZ_Jet_US", CopiedKey = "Jet_US", Kind = OwnModel.PlaneKind, ModelOf = Bomber, ModelOfName = "BOMBER", ModelOfKey = "Bomber_US",
            ModelOfMesh = "$/GFX/DepictionResources/Modele_Bomber_US",
        };
        JsonArray rules = RulesFor(Jet, model);
        string aerial = Run(rules, "DepictionAerialUnits.ndf");
        string copy = aerial[aerial.IndexOf("BlackHoleKey = 'EZ_Jet_US'", StringComparison.Ordinal)..];
        Assert.Contains("Alternatives = Alternatives_Bomber_US", copy);
        Assert.Contains("Weapon_Bomb_Mk82", copy);
        Assert.Contains("Op_EZ_Jet_US_Weapon2", copy);
        Assert.Contains("Connoisseur = MissileCarriage_EZ_Jet_US", aerial);
        // what hangs on the model's points is the other plane's (the game stops on a flare point the model lacks);
        // the weapons and the sound stay its own
        string registration = copy[..copy.IndexOf("SubDepictionGenerators", StringComparison.Ordinal)];
        Assert.Contains("DepictionAction_Flare_Simple", registration);
        Assert.DoesNotContain("DepictionAction_Flare_Double", registration);
        Assert.Contains("\"pilot2\"", registration);
        Assert.Contains("Pilot_Bomber", registration);
        Assert.DoesNotContain("Pilot_Jet", registration);
        Assert.Contains("XAxisRotationNode=\"canon_01\"", registration);
        Assert.DoesNotContain("DepictionOperator_Flares", registration);
        Assert.DoesNotContain("Op_Bomber_US_Weapon1", registration);
        Assert.DoesNotContain("Weapon_RocketAir_Hydra", registration);
        Assert.Contains("$/GFX/Sound/DepictionOperator_MovementSound_Jet", registration);
        Assert.DoesNotContain("MovementSound_Bomber", registration);
        // the carriage hangs the bombs on the other plane's model
        string carriages = Run(rules, "MissileCarriage.ndf");
        Assert.Matches(@"MissileCarriage_EZ_Jet_US is TMissileCarriageConnoisseur\s*\(\s*MeshDescriptor = \$/GFX/DepictionResources/Modele_Bomber_US", carriages);
        Assert.Contains("ReferenceMesh = $/GFX/DepictionResources/Modele_Bomber_US", Run(rules, "MissileCarriageDepiction.ndf"));
        string ghosts = Run(rules, "DepictionGhosts.ndf");
        Assert.Matches(@"Alternatives = Alternatives_Bomber_US\s+BlackHoleKey = ""EZ_Jet_US""", ghosts);
        string showroom = Run(rules, "DepictionAerialUnitsShowroom.ndf");
        Assert.Matches(@"BlackHoleKey = ""showroom_EZ_Jet_US""\s+MeshDescriptor = \$/GFX/DepictionResources/Modele_Bomber_US", showroom);

        string units = Run(rules, "TacticalUnits.ndf");
        Assert.Contains("BlackHoleKey = \"EZ_Jet_US\"", units);
        Assert.Contains("ReferenceMesh = $/GFX/DepictionResources/Modele_Bomber_US", units);
        Assert.Contains("Connoisseur = $/GFX/Depiction/MissileCarriage_EZ_Jet_US", units);
        Assert.Contains("ShowRoomBlackHoleIdentifier = \"showroom_EZ_Jet_US\"", units);
        Assert.Contains("MimeticName = \"EZ_Jet_US\"", units);
    }

    [Fact]
    public void A_backpack_depiction_of_a_mods_own_on_another_bone_still_hangs_the_squads_back_weapons()
    {
        WeaponLooks.Squad template = Looks().SquadOf("Rifles_US")!;
        Assert.Equal("arme_2", template.BackAnchor);
        Assert.Equal("$/GFX/DepictionResources/Modele_M60", WeaponLooks.BackBy(template, 2));

        string own = Regex.Replace(Infantry, @"is TemplateAllSubBackpackWeaponDepiction\s*\(\s*Alternatives = AllWeaponAlternatives_Rifles_US\s*\)",
            "is TSubDepiction( Anchors = ['bip01 spine1'] Depiction = TDepictionDescriptor( Selector = TInfantryBackpackWeaponSelector( "
            + "MeshAlternativeKey = 'mesh_alternative_backpack' PrincipalDepiction = ['WeaponAlternative_1'] ) "
            + "DepictionAlternatives = AllWeaponAlternatives_Rifles_US ) )");
        Assert.NotEqual(Infantry, own);
        WeaponLooks.Squad squad = Looks(own).SquadOf("Rifles_US")!;
        Assert.Equal("bip01 spine1", squad.BackAnchor);
        Assert.Equal("$/GFX/DepictionResources/Modele_M60", WeaponLooks.BackBy(squad, 2));
    }

    [Fact]
    public void Each_weapon_a_squad_carries_is_held_fired_and_posed_as_that_squad_does()
    {
        WeaponLooks looks = Looks();
        Assert.Equal(new WeaponLooks.Held("$/GFX/DepictionResources/Modele_M60", "FireEffect_MMG_M60", "mmg"), looks.HeldOf("Ammo_M60"));
        Assert.Equal(new WeaponLooks.Held("$/GFX/DepictionResources/Modele_M249", "FireEffect_SAW_M249", null), looks.HeldOf("Ammo_M249"));
        Assert.Null(looks.HeldOf("Ammo_Mk82"));
    }

    [Fact]
    public void A_squad_shows_a_weapon_as_itself_only_when_a_squad_carries_it_and_a_vehicle_does_not_say()
    {
        WeaponLooks looks = Looks();
        Unit rifles = GameUnits.First(unit => unit.Descriptor == Rifles), jet = GameUnits.First(unit => unit.Descriptor == Jet);
        Assert.True(looks.ShowsOwn(rifles, "Ammo_M249"));
        Assert.False(looks.ShowsOwn(rifles, "Ammo_Mk82"));
        Assert.Equal([WeaponLooks.InfantryFile], looks.FilesOf(rifles));
        Assert.Contains(WeaponLooks.AircraftFile, looks.FilesOf(jet));
        Assert.Null(looks.ShowsOwn(new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK" }, "Ammo_M249"));
    }

    [Fact]
    public void A_squad_given_another_weapon_gets_a_look_of_its_own_with_it()
    {
        JsonArray rules = RulesFor(Rifles, new LoadoutChange(LoadoutChange.Swap, 1, 0, "Ammo_M249"));
        string depictions = Run(rules, "DepictionInfantry.ndf");
        // the copy holds, fires and poses with the M249; the squad's own look is as it was
        Assert.Contains("AllWeaponAlternatives_EZ_Rifles_US is [", depictions);
        Assert.Contains("['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M249", depictions);
        Assert.Contains("['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M60", depictions);
        Assert.Contains("FireEffectTag = \"FireEffect_SAW_M249\"", depictions);
        Assert.Contains("TacticDepiction_EZ_Rifles_US_Soldier is TemplateInfantryDepictionFactoryTactic", depictions);
        Assert.Contains("SubDepictions = [AllWeaponSubDepiction_EZ_Rifles_US, AllWeaponSubDepictionBackpack_EZ_Rifles_US]", depictions);
        Assert.Contains("Operators = [DepictionOperator_SkeletalAnimation2_Default()]", depictions);
        Assert.Contains("ConditionalTags = [ ('mmg', 'WeaponAlternative_2') ]", depictions);
        // in the catalog under its key, with the squad's soldiers and ghost
        Assert.Contains("Identifier = \"EZ_Rifles_US\"", depictions);
        Assert.Contains("UnitMimetic = TacticDepiction_EZ_Rifles_US_Soldier", depictions);
        Assert.Equal(2, depictions.Split("UnitMimeticGhost = TacticDepiction_Rifles_US_Ghost").Length - 1);
        // placed after the squad's ghost, before the catalog
        Assert.True(depictions.IndexOf("AllWeaponAlternatives_EZ_Rifles_US", StringComparison.Ordinal) < depictions.IndexOf("unnamed TTransportedInfantryCatalogEntries", StringComparison.Ordinal));

        string units = Run(rules, "TacticalUnits.ndf");
        Assert.Contains("SoldierBlackHoleKey = 'EZ_Rifles_US'", units);
        Assert.Contains("BlackHoleKey = 'EZ_Rifles_US'", units);
        Assert.Contains("TransportedSoldier = 'EZ_Rifles_US'", units);
        Assert.Contains("ShowRoomBlackHoleIdentifier = \"squad_EZ_Rifles_US\"", units);

        // the mount fires with the M249's flash and sound too
        JsonObject weapons = (JsonObject)rules.First(rule => rule!["Kind"]!.ToString() == "Edit" && rule["Armory"]!["File"]!.ToString() == UnitChangeRules.LoadoutsFile)!;
        Assert.Contains(weapons["Actions"]!.AsArray(), action => action!["Target"]!.ToString().EndsWith("EffectTag", StringComparison.Ordinal) && action["Value"]!.ToString() == "\"FireEffect_SAW_M249\"");
        Assert.Null(weapons["Params"]![UnitChangeRules.NoteKey]);
    }

    [Fact]
    public void A_weapon_taken_off_a_squad_leaves_its_look_so_no_soldier_holds_or_fires_it()
    {
        JsonArray rules = RulesFor(Rifles, new LoadoutChange(LoadoutChange.Remove, 1, 0, "Ammo_M60"));
        string depictions = Run(rules, "DepictionInfantry.ndf");
        int copy = depictions.IndexOf("AllWeaponAlternatives_EZ_Rifles_US is [", StringComparison.Ordinal);
        Assert.True(copy > 0);
        int soldier = depictions.IndexOf("TacticDepiction_EZ_Rifles_US_Soldier is", copy, StringComparison.Ordinal);
        string own = depictions[copy..depictions.IndexOf("\n)", soldier, StringComparison.Ordinal)];
        // the copy has the M16 only: no M60 model, firing or pose; its list still closes with the meshless entry
        Assert.Contains("['WeaponAlternative_1'] MeshDescriptor = $/GFX/DepictionResources/Modele_M16A2", own);
        Assert.DoesNotContain("['WeaponAlternative_2']", own);
        Assert.DoesNotContain("FireEffect_MMG_M60", own);
        Assert.DoesNotContain("'mmg'", own);
        Assert.Contains("FireEffect_FM_M16", own);
        Assert.Matches(@"AllWeaponAlternatives_EZ_Rifles_US is \[\n\s*TDepictionVisual\( SelectorId = \['WeaponAlternative_1'\][^\n]*\),\n\s*TMeshlessDepictionDescriptor", own.Replace("\r", "", StringComparison.Ordinal));
        // the squad's own look, which other units share, is as it was
        Assert.Contains("['WeaponAlternative_2'] MeshDescriptor = $/GFX/DepictionResources/Modele_M60", depictions[..copy]);
        Assert.Contains("ConditionalTags = [ ('mmg', 'WeaponAlternative_2') ]", depictions[..copy]);
    }

    [Fact]
    public void A_change_made_with_another_prefix_names_its_loadout_and_look_with_it()
    {
        var mod = new Mod();
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Rifles, Prefix = "LION", LoadoutChanges = [new LoadoutChange(LoadoutChange.Remove, 1, 0, "Ammo_M60")] });
        JsonArray rules = UnitChangeRules.For(mod, GameUnits, new TextCatalog(), Loadouts, null, null, Looks());
        string all = rules.ToJsonString();
        Assert.Contains("WeaponDescriptor_LION_Rifles_US", all);
        Assert.Contains("AllWeaponAlternatives_LION_Rifles_US is [", Run(rules, "DepictionInfantry.ndf"));
        Assert.DoesNotContain("_EZ_", all);
        // kept in the mod file, and a change made with EZ (or before the prefix was kept) keeps no prefix there
        Assert.Equal("LION", UnitEdit.FromJson(mod.UnitEdits[0].ToJson()).Prefix);
        Assert.Null(new UnitEdit { Descriptor = Rifles, Prefix = UnitValues.Kept("EZ") }.ToJson()["Prefix"]);
        Assert.Equal("WeaponDescriptor_LION_Hunter_US", LoadoutRules.OwnLoadoutName("Descriptor_Unit_LION_Hunter_US", "LION"));
        Assert.Equal("WeaponDescriptor_LION2_Hunter_US", LoadoutRules.OwnLoadoutName("Descriptor_Unit_LION2_Hunter_US", "LION"));
    }

    [Fact]
    public void A_weapon_added_to_a_squad_gets_a_place_in_its_look()
    {
        JsonArray rules = RulesFor(Rifles, new LoadoutChange(LoadoutChange.Add, 1, 1, "Ammo_M249", LoadoutRules.NewMountText("Ammo_M249", "FireEffect_SAW_M249"), 1));
        string depictions = Run(rules, "DepictionInfantry.ndf");
        // the third weapon, before the squad's meshless entry, and fired as the Gunners fire it
        int added = depictions.IndexOf("['WeaponAlternative_3'] MeshDescriptor = $/GFX/DepictionResources/Modele_M249", StringComparison.Ordinal);
        Assert.True(added > 0);
        int copy = depictions.IndexOf("AllWeaponAlternatives_EZ_Rifles_US is [", StringComparison.Ordinal);
        Assert.True(copy < added && added < depictions.IndexOf("TMeshlessDepictionDescriptor", copy, StringComparison.Ordinal));
        Assert.Contains("WeaponShootDataPropertyName = \"WeaponShootData_0_3\"", depictions);
    }

    [Fact]
    public void A_weapon_no_squad_holds_keeps_its_model_and_the_Export_log_says_so()
    {
        JsonArray rules = RulesFor(Rifles, new LoadoutChange(LoadoutChange.Swap, 1, 0, "Ammo_Mk82"));
        // nothing would show differently: no look of its own
        Assert.DoesNotContain(rules, rule => rule!["Armory"]?["File"]?.ToString() == WeaponLooks.InfantryFile);
        JsonObject weapons = (JsonObject)rules.First(rule => rule!["Kind"]!.ToString() == "Edit" && rule["Armory"]!["File"]!.ToString() == UnitChangeRules.LoadoutsFile)!;
        Assert.Equal("Units.Rule.LookKept", weapons["Params"]![UnitChangeRules.NoteKey]!.ToString());

        var engine = new NdfEngine();
        engine.LoadForRun("""
            export WeaponDescriptor_Rifles_US is TWeaponManagerModuleDescriptor
            (
                Salves = [1, 1]
                TurretDescriptorList = [
                    TTurretInfanterieDescriptor( MountedWeaponDescriptorList = [ TMountedWeaponDescriptor( Ammunition = $/GFX/Weapon/Ammo_M16 ) ] ),
                    TTurretInfanterieDescriptor( MountedWeaponDescriptorList = [ TMountedWeaponDescriptor( Ammunition = $/GFX/Weapon/Ammo_M60 ) ] ),
                ]
            )
            """);
        var mine = new JsonArray([.. rules.Where(rule => rule!["Armory"]?["File"]?.ToString() == UnitChangeRules.LoadoutsFile).Select(rule => rule!.DeepClone())]);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(mine), new RunOptions { WantText = true, TraceSteps = true });
        Assert.Contains("Units.Rule.LookKept", result.RuleNotes![^1]);
    }

    [Fact]
    public void A_plane_given_another_weapon_hangs_and_fires_it_in_a_look_of_its_own()
    {
        WeaponLooks.Ordnance? pods = Looks().OrdnanceOf("Ammo_Hydra");
        Assert.Equal("Weapon_RocketAir_Hydra", pods?.Fire);
        Assert.Contains("MountingType=eMountingPod", pods?.Info);

        JsonArray rules = RulesFor(Jet, new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_Hydra"));
        string carriages = Run(rules, "MissileCarriage.ndf");
        // hung another way: the pods' count, sized as the bomber's
        Assert.Contains("export MissileCarriage_EZ_Jet_US is TMissileCarriageConnoisseur", carriages);
        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=38 MissileType=eAGM MountingType=eMountingPod WeaponIndex=2 )", carriages);
        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=8 MissileType=eAGM MountingType=eMountingBomb WeaponIndex=2 )", carriages);
        // rockets in pods are hung by the pylons: the copy hangs no bombs
        string generators = Run(rules, "MissileCarriageDepiction.ndf");
        string copy = generators[generators.IndexOf("SubGenerators_EZ_Jet_US", StringComparison.Ordinal)..];
        Assert.Contains("MissileCarriageConnoisseur = MissileCarriage_EZ_Jet_US", copy);
        Assert.DoesNotContain("Modele_Missile_Mk_82", copy);
        string aerial = Run(rules, "DepictionAerialUnits.ndf");
        Assert.Contains("Op_EZ_Jet_US_Weapon2 is DepictionOperator_WeaponMissileCarriageFire", aerial);
        Assert.Contains("BlackHoleKey = 'EZ_Jet_US'", aerial);
        Assert.Contains("( \"weapon_effet_tag2\", Weapon_RocketAir_Hydra )", aerial);
        Assert.Contains("( \"weapon_effet_tag2\", Weapon_Bomb_Mk82 )", aerial);
        Assert.Contains("SubDepictionGenerators = [ SubGenerators_EZ_Jet_US ]", aerial);
        Assert.Contains("BlackHoleKey = \"EZ_Jet_US\"", Run(rules, "DepictionGhosts.ndf"));

        string units = Run(rules, "TacticalUnits.ndf");
        Assert.Contains("BlackHoleKey = \"EZ_Jet_US\"", units);
        Assert.Contains("Connoisseur = $/GFX/Depiction/MissileCarriage_EZ_Jet_US", units);
        Assert.Contains("MimeticName = \"EZ_Jet_US\"", units);
    }

    [Fact]
    public void A_bomb_swapped_for_one_dropping_fewer_a_salvo_hangs_as_many_as_it_carries()
    {
        // the game's Mk 82 drops 8 a salvo, the copy 4: the plane hangs 4, not the 8 its carriage had
        var bomb = new Weapon
        {
            Descriptor = "Ammo_Mk82", File = "Ammunition.ndf", Name = "MK 82", ShotsPerSalvo = 8,
            FileValues = new Dictionary<string, string>(StringComparer.Ordinal) { ["ProjectileType"] = "EProjectileType/Bombe" },
        };
        var mod = new Mod();
        var copy = new ModWeapon { Descriptor = "Ammo_EZ_Mk82_x4", MadeFrom = "Ammo_Mk82", File = "Ammunition.ndf", Name = "MK 82 X4", Loadouts = ["WeaponDescriptor_Jet_US"] };
        copy.Give(WeaponField.ShotsPerSalvo, 4);
        mod.Weapons.Add(copy);
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Jet, LoadoutChanges = [new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_EZ_Mk82_x4")] });
        JsonArray rules = UnitChangeRules.For(mod, GameUnits, new TextCatalog(), Loadouts, null, [bomb], Looks());

        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=4 MissileType=eAGM MountingType=eMountingBomb WeaponIndex=2 )", Run(rules, "MissileCarriage.ndf"));
        string generators = Run(rules, "MissileCarriageDepiction.ndf");
        string mine = generators[generators.IndexOf("SubGenerators_EZ_Jet_US", StringComparison.Ordinal)..];
        Assert.Matches(@"MissileCount\s*=\s*4", mine);
    }

    [Fact]
    public void Rocket_pods_swapped_in_hang_as_many_rockets_as_the_plane_carries()
    {
        // every carriage of the game hangs salvos x shots a salvo: a copy of the Hydra pods firing 7 a salvo hangs 7, not the 38 of the plane it is shown as
        var rockets = new Weapon { Descriptor = "Ammo_Hydra", File = "Ammunition.ndf", Name = "HYDRA", ShotsPerSalvo = 19 };
        var mod = new Mod();
        var copy = new ModWeapon { Descriptor = "Ammo_EZ_Hydra_x7", MadeFrom = "Ammo_Hydra", File = "Ammunition.ndf", Name = "HYDRA X7", Loadouts = ["WeaponDescriptor_Jet_US"] };
        copy.Give(WeaponField.ShotsPerSalvo, 7);
        mod.Weapons.Add(copy);
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Jet, LoadoutChanges = [new LoadoutChange(LoadoutChange.Swap, 0, 0, "Ammo_EZ_Hydra_x7")] });
        JsonArray rules = UnitChangeRules.For(mod, GameUnits, new TextCatalog(), Loadouts, null, [rockets], Looks());

        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=7 MissileType=eAGM MountingType=eMountingPod WeaponIndex=2 )", Run(rules, "MissileCarriage.ndf"));
    }

    [Fact]
    public void More_salvos_of_the_same_bomb_hang_more_bombs()
    {
        // the Mk 82 drops 8 a salvo; two salvos instead of one: the plane hangs 16
        var bomb = new Weapon
        {
            Descriptor = "Ammo_Mk82", File = "Ammunition.ndf", Name = "MK 82", ShotsPerSalvo = 8,
            FileValues = new Dictionary<string, string>(StringComparer.Ordinal) { ["ProjectileType"] = "EProjectileType/Bombe" },
        };
        var mod = new Mod();
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Jet, LoadoutChanges = [new LoadoutChange(LoadoutChange.Salvos, 0, 0, Number: 2)] });
        JsonArray rules = UnitChangeRules.For(mod, GameUnits, new TextCatalog(), Loadouts, null, [bomb], Looks());

        Assert.Contains("MissileCount=16", Run(rules, "MissileCarriage.ndf"));
    }

    [Fact]
    public void A_weapon_added_to_a_vehicle_fires_from_its_turret_with_its_own_flash_in_a_look_of_its_own()
    {
        Assert.Equal("Weapon_MMG_PKT", Looks().GunfireOf("Ammo_PKT")?.Effect);
        Assert.Equal([WeaponLooks.VehicleFile, WeaponLooks.GhostsFile, WeaponLooks.HumansFile], Looks().FilesOf(GameUnits.First(unit => unit.Descriptor == Uaz)));

        JsonArray rules = RulesFor(Uaz, new LoadoutChange(LoadoutChange.Add, 0, 1, "Ammo_PKT", LoadoutRules.NewMountText("Ammo_PKT", ""), 500));
        string vehicles = Run(rules, "DepictionVehicles.ndf");
        // the BTR's operator, as weapon 2 of the copy, from the UAZ's turret point
        Assert.Contains("DepictionOperator_EZ_UAZ_DDR_Weapon2 is DepictionOperator_WeaponContinuousFire", vehicles);
        Assert.Contains("Anchors = [\"fx_tourelle1_tir_01\"]", vehicles);
        Assert.Contains("NbFX = 1", vehicles);
        Assert.Contains("WeaponActiveAndCanShoot_2", vehicles);
        Assert.Contains("FireEffectTag = \"weapon_effet_tag2\"", vehicles);
        Assert.Contains("BlackHoleKey = 'EZ_UAZ_DDR'", vehicles);
        Assert.Contains("DepictionOperator_EZ_UAZ_DDR_Weapon2,", vehicles);
        Assert.Contains("(\"weapon_effet_tag2\", Weapon_MMG_PKT),", vehicles);
        // the UAZ's own look is as it was
        Assert.Contains("BlackHoleKey = 'UAZ_DDR'", vehicles);
        Assert.Equal(1, vehicles.Split("Weapon_MMG_PKT),").Length - 1);
        Assert.Contains("BlackHoleKey = \"EZ_UAZ_DDR\"", Run(rules, "DepictionGhosts.ndf"));
        string crews = Run(rules, "DepictionHumans.ndf");
        Assert.Contains("Identifier = \"EZ_UAZ_DDR\"", crews);
        Assert.Contains("Identifier = \"UAZ_DDR\"", crews);
        string units = Run(rules, "TacticalUnits.ndf");
        Assert.Contains("BlackHoleKey = \"EZ_UAZ_DDR\"", units);
        Assert.Contains("MimeticName = \"EZ_UAZ_DDR\"", units);
    }

    [Fact]
    public void A_turning_turret_added_to_a_vehicle_is_aimed_and_fires_from_the_point_picked()
    {
        string turret = LoadoutRules.NewTurretText(LoadoutRules.TurningTurret, 2, Math.PI, 0.5, 0.25, 1);
        JsonArray rules = RulesFor(Uaz,
            new LoadoutChange(LoadoutChange.NewTurret, 1, 0, MountText: turret, FiresFrom: "fx_tourelle2_tir_01"),
            new LoadoutChange(LoadoutChange.Add, 1, 0, "Ammo_PKT", LoadoutRules.NewMountText("Ammo_PKT", ""), 500));
        string vehicles = Run(rules, "DepictionVehicles.ndf");
        Assert.Contains("Anchors = [\"fx_tourelle2_tir_01\"]", vehicles);
        Assert.Contains("DepictionOperator_Turret_2_Aim,", vehicles);
    }

    [Fact]
    public void A_turret_added_to_a_plane_hangs_its_rockets_on_the_next_free_pylons_and_fires_them()
    {
        Assert.Equal((1, 0), Looks().AircraftOf("Jet_US")!.Hung);
        string turret = LoadoutRules.NewTurretText(LoadoutRules.FixedTurret, 3, 0.5, 0.3, 0.2, 1);
        JsonArray rules = RulesFor(Jet,
            new LoadoutChange(LoadoutChange.NewTurret, 1, 0, MountText: turret, FiresFrom: "as"),
            new LoadoutChange(LoadoutChange.Add, 1, 0, "Ammo_Hydra", LoadoutRules.NewMountText("Ammo_Hydra", ""), 38));
        string carriages = Run(rules, "MissileCarriage.ndf");
        // hung as the bomber hangs it, on the third turret's place
        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=38 MissileType=eAGM MountingType=eMountingPod WeaponIndex=3 )", carriages);
        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=8 MissileType=eAGM MountingType=eMountingBomb WeaponIndex=2 )", carriages);
        string aerial = Run(rules, "DepictionAerialUnits.ndf");
        Assert.Contains("Op_EZ_Jet_US_Weapon1 is DepictionOperator_WeaponMissileCarriageFire", aerial);
        Assert.Contains("Connoisseur = MissileCarriage_EZ_Jet_US", aerial);
        Assert.Contains("WeaponIndex = 3", aerial);
        Assert.Contains("\"WeaponShootData_0_1\"", aerial);
        Assert.Contains("( \"weapon_effet_tag1\", Weapon_RocketAir_Hydra )", aerial);
        string generators = Run(rules, "MissileCarriageDepiction.ndf");
        Assert.Contains("SubGenerators_EZ_Jet_US", generators);
    }

    [Fact]
    public void A_bomb_hung_anew_on_a_plane_whose_list_is_on_one_line_opens_the_list()
    {
        string bay = LoadoutRules.NewTurretText(LoadoutRules.BombTurret, 2);
        JsonArray rules = RulesFor(Bomber,
            new LoadoutChange(LoadoutChange.NewTurret, 1, 0, MountText: bay, FiresFrom: "as"),
            new LoadoutChange(LoadoutChange.Add, 1, 0, "Ammo_Mk82", LoadoutRules.NewMountText("Ammo_Mk82", ""), 8));
        string generators = Run(rules, "MissileCarriageDepiction.ndf");
        string copy = generators[generators.IndexOf("SubGenerators_EZ_Bomber_US", StringComparison.Ordinal)..];
        Assert.Contains("Modele_Missile_Mk_82", copy);
        Assert.Contains("\"Tourelle2_MissileCount\"", copy);
        Assert.Contains("TMissileCarriageWeaponInfo( MissileCount=8 MissileType=eAGM MountingType=eMountingBomb WeaponIndex=2 )", Run(rules, "MissileCarriage.ndf"));
    }

    [Fact]
    public void A_bomb_bay_added_to_a_plane_is_written_with_no_arc_or_aim()
    {
        string bay = LoadoutRules.NewTurretText(LoadoutRules.BombTurret, 4);
        Assert.Contains("TTurretBombardierDescriptor", bay);
        Assert.Contains("Tag = \"tourelle4\"", bay);
        Assert.Contains("YulBoneOrdinal = 4", bay);
        Assert.DoesNotContain("AngleRotationMax", bay);
    }

    [Fact]
    public void A_weapon_no_vehicle_fires_is_added_without_a_flash_and_the_Export_log_says_so()
    {
        JsonArray rules = RulesFor(Uaz, new LoadoutChange(LoadoutChange.Add, 0, 1, "Ammo_M249", LoadoutRules.NewMountText("Ammo_M249", ""), 500));
        Assert.DoesNotContain(rules, rule => rule!["Armory"]?["File"]?.ToString() == WeaponLooks.VehicleFile);
        JsonObject weapons = (JsonObject)rules.First(rule => rule!["Kind"]!.ToString() == "Edit" && rule["Armory"]!["File"]!.ToString() == UnitChangeRules.LoadoutsFile)!;
        Assert.Equal("Units.Rule.FireUnseen", weapons["Params"]![UnitChangeRules.NoteKey]!.ToString());
    }

    [Fact]
    public void A_unit_whose_weapons_look_the_same_gets_no_look_of_its_own()
    {
        // only the number of weapons changes
        JsonArray rules = RulesFor(Rifles, new LoadoutChange(LoadoutChange.Count, 1, 0, Number: 2));
        Assert.DoesNotContain(rules, rule => rule!["Armory"]?["File"]?.ToString() == WeaponLooks.InfantryFile);
        Assert.DoesNotContain(rules, rule => rule!["Name"]!.ToString().Contains("UsesOwnLook", StringComparison.Ordinal));
    }
}
