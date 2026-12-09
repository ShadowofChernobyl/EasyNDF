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
    private const string Rifles = "Descriptor_Unit_Rifles_US", Gunners = "Descriptor_Unit_Gunners_US", Jet = "Descriptor_Unit_Jet_US", Bomber = "Descriptor_Unit_Bomber_US";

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
        TacticDepiction_Gunners_US_Soldier is TemplateInfantryDepictionFactoryTactic
        (
          Selector = InfantrySelectorTactic_01_01
          Alternatives = TacticDepiction_Rifles_US_Alternatives
          SubDepictions = [AllWeaponSubDepiction_Gunners_US]
          Operators = [DepictionOperator_SkeletalAnimation2_Default()]
        )
        TacticDepiction_Gunners_US_Ghost is TemplateInfantryDepictionFactoryGhost
        (
          Selector = InfantrySelectorTactic_01_01
          Alternatives = TacticDepiction_Rifles_US_Alternatives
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
                    Count = 1
                    Identifier = "Gunners_US"
                    Meshes = [ $/GFX/DepictionResources/Modele_Rifles_US ]
                    UniqueCount = 1
                    UnitMimetic = TacticDepiction_Gunners_US_Soldier
                    UnitMimeticGhost = TacticDepiction_Gunners_US_Ghost
                ),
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
            Operators = [ DepictionOperator_SoundProbe, Op_Jet_US_Weapon2 ]
            Actions = MAP[
                        ( "weapon_effet_tag2", Weapon_Bomb_Mk82 ),
                    ]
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
            Operators = [ Op_Bomber_US_Weapon1 ]
            Actions = MAP[
                        ( "weapon_effet_tag1", Weapon_RocketAir_Hydra ),
                    ]
            SubDepictionGenerators = [ SubGenerators_Bomber_US ]
        )
        """;

    private const string Carriages = """
        export MissileCarriage_Jet_US is TMissileCarriageConnoisseur
        (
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
        )
        SubGenerators_Bomber_US is TStaticMissileCarriageSubDepictionGenerator
        (
            MissileCarriageConnoisseur = MissileCarriage_Bomber_US
            Missiles =
            [
            ]
        )
        """;

    private const string Ghosts = """
        unnamed GhostAerialDepictionRegistration
        (
            Alternatives = Alternatives_Jet_US
            BlackHoleKey = "Jet_US"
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
        export Descriptor_Unit_Jet_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TApparenceModelModuleDescriptor( MimeticName = "Jet_US" BlackHoleKey = "Jet_US" ),
                TMissileCarriageModuleDescriptor(Connoisseur = $/GFX/Depiction/MissileCarriage_Jet_US),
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
    };

    private static readonly List<Unit> GameUnits =
    [
        new Unit { Descriptor = Rifles, Name = "RIFLES", WeaponSet = "WeaponDescriptor_Rifles_US", Look = new UnitLook(null, "squad_Rifles_US", "Rifles_US"), File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Gunners, Name = "GUNNERS", WeaponSet = "WeaponDescriptor_Gunners_US", Look = new UnitLook(null, "squad_Gunners_US", "Gunners_US"), File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Jet, Name = "JET", WeaponSet = "WeaponDescriptor_Jet_US", Look = new UnitLook("Modele_Jet_US", "Jet_US", "Jet_US"), Flies = true, File = "TacticalUnits.ndf" },
        new Unit { Descriptor = Bomber, Name = "BOMBER", WeaponSet = "WeaponDescriptor_Bomber_US", Look = new UnitLook("Modele_Bomber_US", "Bomber_US", "Bomber_US"), Flies = true, File = "TacticalUnits.ndf" },
    ];

    private static readonly Dictionary<string, string> Files = new()
    {
        ["DepictionInfantry.ndf"] = Infantry,
        ["DepictionAerialUnits.ndf"] = Aerial,
        ["MissileCarriage.ndf"] = Carriages,
        ["MissileCarriageDepiction.ndf"] = CarriageDepictions,
        ["DepictionGhosts.ndf"] = Ghosts,
        ["TacticalUnits.ndf"] = Units,
    };

    private static WeaponLooks Looks()
    {
        using var files = new GameDataFiles([
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf", Infantry),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionAerialUnits.ndf", Aerial),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/Depictions/DepictionGhosts.ndf", Ghosts),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/MissileCarriage.ndf", Carriages),
            new ChangedFile("GameData/Generated/Gameplay/Gfx/MissileCarriageDepiction.ndf", CarriageDepictions),
        ]);
        return WeaponLooks.Read(files, GameUnits, Loadouts);
    }

    private static JsonArray RulesFor(string unit, params LoadoutChange[] changes)
    {
        var mod = new Mod();
        mod.UnitEdits.Add(new UnitEdit { Descriptor = unit, LoadoutChanges = [.. changes] });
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
    public void Each_weapon_a_squad_carries_is_held_fired_and_posed_as_that_squad_does()
    {
        WeaponLooks looks = Looks();
        Assert.Equal(new WeaponLooks.Held("$/GFX/DepictionResources/Modele_M60", "FireEffect_MMG_M60", "mmg"), looks.HeldOf("Ammo_M60"));
        Assert.Equal(new WeaponLooks.Held("$/GFX/DepictionResources/Modele_M249", "FireEffect_SAW_M249", null), looks.HeldOf("Ammo_M249"));
        Assert.Null(looks.HeldOf("Ammo_Mk82"));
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
        Assert.Contains("MimeticName = \"Jet_US\"", units);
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
