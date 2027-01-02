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
/// WARNO's planes have their speed twice: the MaxSpeedInKmph every unit has, and the SpeedInKmph they fly at, which their
/// card in the game shows (seen in the game with the two set apart). The Armory shows the second and changes both, for a
/// plane alone; a helicopter's second one has the first one's name.
/// </summary>
public class PlaneSpeedTests
{
    private const string Plane = "Descriptor_Unit_Jet_US", Helicopter = "Descriptor_Unit_Heli_US", Tank = "Descriptor_Unit_Tracks_US";

    private const string Units = """
        export Descriptor_Unit_Jet_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TAirplaneModuleDescriptor( EvacuationTime = 5 ),
                TGenericMovementModuleDescriptor
                (
                    MaxSpeedInKmph = 1100
                    PathfindType = $/Pathfind/PathfindTypes/Flying
                ),
                AirplaneMovementDescriptor
                (
                    AltitudeGRU = 1400
                    SpeedInKmph = 1100
                    AgilityRadiusGRU = 1050
                    RollSpeedDegreePerSecond = 95
                ),
                TProductionModuleDescriptor( FactoryType = Factory/Planes ),
            ]
        )
        export Descriptor_Unit_Heli_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TGenericMovementModuleDescriptor
                (
                    MaxSpeedInKmph = 270
                    PathfindType = $/Pathfind/PathfindTypes/Flying
                ),
                THelicopterMovementModuleDescriptor
                (
                    MaxSpeedInKmph    = 270
                    UpwardSpeedInKmph = 72
                ),
                TProductionModuleDescriptor( FactoryType = Factory/Helis ),
            ]
        )
        export Descriptor_Unit_Tracks_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 65 ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
                TUnitUIModuleDescriptor( DisplayRoadSpeedInKmph = 75 ),
            ]
        )
        """;

    private static Dictionary<string, string> Files()
    {
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] = Units;
        return files;
    }

    private static UnitCatalog Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return UnitReader.Read(files, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    /// <summary>The units' file as the mod's Armory rules make it, and those rules.</summary>
    private static (string Text, JsonArray Rules) Exported(Mod mod, UnitCatalog game)
    {
        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        var engine = new NdfEngine();
        engine.Load(Units);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, "UniteDescriptor.ndf")), new RunOptions { WantText = true });
        // an action that finds nothing would warn of a rule that changes nothing
        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        return (result.Text!, rules);
    }

    private static string UnitIn(string text, string descriptor)
    {
        int start = text.IndexOf("export " + descriptor + " ", StringComparison.Ordinal), end = text.IndexOf("\nexport ", start, StringComparison.Ordinal);
        return end < 0 ? text[start..] : text[start..end];
    }

    private static string[] SpeedTargets(JsonNode? rule) =>
        [.. rule!["Actions"]!.AsArray().Select(action => (string)action!["Target"]!).Where(target => target.Contains("Speed", StringComparison.Ordinal))];

    [Fact]
    public void Only_a_plane_has_a_speed_it_flies_at()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);

        Assert.Equal([(1100.0, true), (270.0, false), (65.0, false)],
            new[] { Plane, Helicopter, Tank }.Select(name => UnitOf(game, name)).Select(unit => (unit.Speed!.Value, unit.SpeedIsInFlight)));
        // the name in the files, as the Unit pane shows it under the value's
        Assert.Equal(["SpeedInKmph", "MaxSpeedInKmph", "MaxSpeedInKmph"],
            new[] { Plane, Helicopter, Tank }.Select(name => UnitChanges.FileNameOf(UnitField.Speed, GameTitle.Warno, UnitOf(game, name))));
    }

    private static Unit UnitOf(UnitCatalog units, string name) => units.Units.Single(unit => unit.Descriptor == name);

    [Fact]
    public void A_mod_that_sets_the_two_apart_shows_the_one_the_plane_flies_at_and_the_rule_that_set_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        static Rule Sets(string property, string value) => new()
        {
            Name = property + " " + value, Kind = "Edit", LogicGate = "All",
            Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Is Equal To", Value = Plane }],
            Actions = [new RuleAction { Target = property, Operator = "Set To", Value = value }],
        };
        UnitChanges Changes(out UnitCatalog changed, params Rule[] rules)
        {
            var engine = new NdfEngine();
            engine.Load(Units);
            RunResult result = engine.Run([.. rules], new RunOptions { LogLimit = int.MaxValue, WantText = true });
            changed = Read(zip, [new ChangedFile("C:/Mod/GameData/Generated/Gameplay/Gfx/UniteDescriptor.ndf", result.Text!)]);
            return UnitChanges.Between("My mod", game, changed, [.. RuleEdit.From(result)]);
        }

        UnitChanges both = Changes(out UnitCatalog apart, Sets("MaxSpeedInKmph", "2400"), Sets("SpeedInKmph", "900"));
        Assert.Equal(900, UnitOf(apart, Plane).Speed);
        Assert.Equal([new RuleOfMod("My mod", "SpeedInKmph 900")], both.Of(UnitOf(apart, Plane))!.RulesFor(UnitField.Speed));

        // the other one alone changes nothing a player sees
        UnitChanges none = Changes(out UnitCatalog asBefore, Sets("MaxSpeedInKmph", "2400"));
        Assert.Equal(1100, UnitOf(asBefore, Plane).Speed);
        Assert.Null(none.Of(UnitOf(asBefore, Plane)));
    }

    [Fact]
    public void A_change_to_a_planes_speed_goes_to_the_one_it_flies_at_too()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Plane, Speed = 1500 });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Helicopter, Speed = 330 });
        // below its road speed, which goes along above it (RoadSpeedTests)
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Speed = 70 });

        (string text, JsonArray rules) = Exported(mod, game);

        string plane = UnitIn(text, Plane), helicopter = UnitIn(text, Helicopter), tank = UnitIn(text, Tank);
        Assert.Contains("    MaxSpeedInKmph = 1500", plane);
        Assert.Contains("    SpeedInKmph = 1500", plane);
        Assert.Contains("RollSpeedDegreePerSecond = 95", plane);
        Assert.DoesNotContain("1100", plane);
        // both of a helicopter's go by one name, and its climb is its own
        Assert.Contains("MaxSpeedInKmph = 330", helicopter);
        Assert.Contains("MaxSpeedInKmph    = 330", helicopter);
        Assert.Contains("UpwardSpeedInKmph = 72", helicopter);
        Assert.Contains("MaxSpeedInKmph = 70", tank);
        Assert.Contains("DisplayRoadSpeedInKmph = 75", tank);
        Assert.Equal([["MaxSpeedInKmph", "SpeedInKmph"], ["MaxSpeedInKmph"], ["MaxSpeedInKmph"]], rules.Select(SpeedTargets).Where(targets => targets.Length > 0));
    }

    [Fact]
    public void A_new_plane_flies_at_the_speed_it_is_given()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var fast = new ModUnit { Descriptor = ModUnit.NewDescriptor("Fast jet", "US", []), MadeFrom = Plane, Name = "FAST JET", Speed = 2000 };
        mod.Units.Add(fast);

        string text = Exported(mod, game).Text;

        string made = UnitIn(text, fast.Descriptor);
        Assert.Contains("    MaxSpeedInKmph = 2000", made);
        Assert.Contains("    SpeedInKmph = 2000", made);
        // the plane it is made from keeps its own
        Assert.Contains("    SpeedInKmph = 1100", UnitIn(text, Plane));
    }
}
