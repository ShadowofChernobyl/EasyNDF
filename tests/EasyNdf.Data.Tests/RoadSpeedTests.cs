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
/// WARNO's cards show a unit's DisplayRoadSpeedInKmph, but on roads it drives at its speed times its SpeedBonusFactorOnRoad
/// (seen in the game with the two set apart): 1.25 times what the card says, in every ground unit of the game. A changed road
/// speed changes both; a changed speed alone changes the factor, so the unit still drives there what its card says.
/// </summary>
public class RoadSpeedTests
{
    private const string Tank = "Descriptor_Unit_Tracks_US", Boat = "Descriptor_Unit_NoRoads_US", Squad = "Descriptor_Unit_Squad_US";

    private const string Units = """
        export Descriptor_Unit_Tracks_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 65 ),
                TLandMovementModuleDescriptor( SpeedBonusFactorOnRoad = 1.45 ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
                TUnitUIModuleDescriptor( DisplayRoadSpeedInKmph = 75 ),
            ]
        )
        export Descriptor_Unit_NoRoads_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 40 ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
                TUnitUIModuleDescriptor( DisplayRoadSpeedInKmph = 50 ),
            ]
        )
        export Descriptor_Unit_Squad_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 18 ),
                TLandMovementModuleDescriptor( SpeedBonusFactorOnRoad = 1.11 ),
                TProductionModuleDescriptor( FactoryType = Factory/Infantry ),
                TUnitUIModuleDescriptor( DisplayRoadSpeedInKmph = 16 ),
            ]
        )
        """;

    private static UnitCatalog Game(string zip)
    {
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] = Units;
        GameFileWriters.BaseZip(zip, files);
        using var game = new GameDataFiles(zip);
        return UnitReader.Read(game, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    /// <summary>The road speed and the factor a unit has in the files the mod's Armory rules make.</summary>
    private static (string RoadSpeed, string? Factor) Exported(Mod mod, string descriptor)
    {
        using var temp = new TemporaryFolder();
        JsonArray rules = UnitChangeRules.For(mod, Game(Path.Combine(temp.Path, "base.zip")).Units, new TextCatalog());
        var engine = new NdfEngine();
        engine.Load(Units);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, "UniteDescriptor.ndf")), new RunOptions { WantText = true });
        // an action that finds nothing would warn of a rule that changes nothing
        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        string text = result.Text!;
        int start = text.IndexOf("export " + descriptor + " ", StringComparison.Ordinal), end = text.IndexOf("\nexport ", start, StringComparison.Ordinal);
        string unit = end < 0 ? text[start..] : text[start..end];
        string? Value(string property) => unit.Split(property + " = ") is [_, string rest, ..] ? rest.Split(' ')[0] : null;
        return (Value("DisplayRoadSpeedInKmph")!, Value("SpeedBonusFactorOnRoad"));
    }

    private static (string RoadSpeed, string? Factor) Changed(string descriptor, double? speed = null, int? roadSpeed = null)
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = descriptor, Speed = speed, RoadSpeed = roadSpeed });
        return Exported(mod, descriptor);
    }

    [Theory]
    // twice as fast on roads
    [InlineData(null, 150, "150", "2.885")]
    // with a new speed too, the road speed asked for is still the one it drives
    [InlineData(130.0, 150, "150", "1.442")]
    // the game stops at a factor below 1: no slower on roads than off them
    [InlineData(null, 40, "40", "1.0")]
    // the speed alone: the unit drives on roads what it did, 93.75 km/h
    [InlineData(70.0, null, "75", "1.339")]
    [InlineData(75.0, null, "75", "1.25")]
    [InlineData(30.0, null, "75", "3.125")]
    // until it passes the road speed, which then goes along
    [InlineData(76.0, null, "76", "1.25")]
    [InlineData(130.0, null, "130", "1.25")]
    // a road speed given stays as it is, below the speed too
    [InlineData(90.0, 80, "80", "1.111")]
    public void A_unit_drives_on_roads_what_its_card_says(double? speed, int? roadSpeed, string shown, string factor) =>
        Assert.Equal((shown, factor), Changed(Tank, speed, roadSpeed));

    [Fact]
    public void A_unit_without_the_factor_only_gets_the_number_on_its_card()
    {
        Assert.Equal(("90", null), Changed(Boat, roadSpeed: 90));
        Assert.Equal(("50", null), Changed(Boat, speed: 45));
        Assert.Equal(("60", null), Changed(Boat, speed: 60));
    }

    [Theory]
    // 16 beside 18 stays that share of a higher speed, and the squad's own number otherwise
    [InlineData(27.0, "24", "1.111")]
    [InlineData(17.0, "16", "1.176")]
    [InlineData(9.0, "16", "2.222")]
    public void A_squad_slower_on_roads_stays_as_much_slower(double speed, string shown, string factor) => Assert.Equal((shown, factor), Changed(Squad, speed));

    [Theory]
    [InlineData(null, null, 75.0)]
    [InlineData(70.0, null, 75.0)]
    [InlineData(90.4, null, 90.0)]
    [InlineData(90.0, 80, 80.0)]
    public void The_armory_shows_the_road_speed_the_files_get(double? speed, int? roadSpeed, double shown)
    {
        using var temp = new TemporaryFolder();
        Unit tank = Game(Path.Combine(temp.Path, "base.zip")).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal(shown, new UnitEdit { Descriptor = Tank, Speed = speed, RoadSpeed = roadSpeed }.Apply(tank).RoadSpeed);
    }

    [Theory]
    [InlineData(70.0, null)]
    [InlineData(130.0, null)]
    [InlineData(null, 150)]
    [InlineData(90.0, 80)]
    [InlineData(null, 40)]
    public void The_armory_knows_the_factor_the_files_get(double? speed, int? roadSpeed)
    {
        using var temp = new TemporaryFolder();
        Unit tank = Game(Path.Combine(temp.Path, "base.zip")).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal(1.45, tank.RoadFactor);
        double? shown = new UnitEdit { Descriptor = Tank, Speed = speed, RoadSpeed = roadSpeed }.Apply(tank).RoadFactor;
        Assert.Equal(Changed(Tank, speed, roadSpeed).Factor, shown?.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    // as the game's cards show them: an M1A1, the same twice as fast, and with twice the factor
    [InlineData(65, 1.45, 575, 30, 43)]
    [InlineData(130, 1.45, 575, 60, 87)]
    [InlineData(65, 2.9, 575, 30, 87)]
    // a UH-60A with ten times its fuel duration has the one distance
    [InlineData(245, null, 6000, 1193, null)]
    public void A_full_tank_takes_a_unit_as_far_as_its_card_says(double speed, double? factor, double seconds, int offRoads, int? onRoads)
    {
        var unit = new Unit { Descriptor = Tank, Name = "UNIT", Speed = speed, RoadFactor = factor, Autonomy = seconds };
        Assert.Equal((offRoads, onRoads), unit.KilometersIn(seconds));
    }

    [Fact]
    public void A_changed_unit_gets_as_far_as_its_changed_speeds_take_it()
    {
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Speed = 65, RoadSpeed = 75, RoadFactor = 1.45, Autonomy = 575 };
        (int, int?)? After(UnitEdit edit) => edit.Apply(tank) is { Autonomy: double seconds } changed ? changed.KilometersIn(seconds) : null;
        Assert.Equal((60, 87), After(new UnitEdit { Descriptor = Tank, Autonomy = 1150 }));
        // the road speed kept: farther off roads only
        Assert.Equal((37, 43), After(new UnitEdit { Descriptor = Tank, Speed = 80, RoadSpeed = 75 }));
        Assert.Equal((23, 43), After(new UnitEdit { Descriptor = Tank, Speed = 50 }));
        Assert.Equal((30, 87), After(new UnitEdit { Descriptor = Tank, RoadSpeed = 150 }));
    }

    [Fact]
    public void A_plane_and_Steel_Division_2_have_no_distance()
    {
        Assert.Null(new Unit { Descriptor = "Descriptor_Unit_F16C_US", Name = "F-16C", Speed = 1000, SpeedIsInFlight = true, Autonomy = 240 }.KilometersIn(240));
        Assert.Null(new Unit { Descriptor = "Descriptor_Unit_X", Name = "X", Speed = 34, SpeedScale = 2, Autonomy = 150 }.KilometersIn(150));
        Assert.Null(new Unit { Descriptor = "Descriptor_Unit_X", Name = "X", Speed = 34, SpeedScale = null, Autonomy = 150 }.KilometersIn(150));
    }

    [Fact]
    public void A_unit_without_road_speed_is_given_none()
    {
        var plane = new Unit { Descriptor = "Descriptor_Unit_Plane_US", Name = "PLANE", Speed = 800, SpeedIsInFlight = true };
        Assert.Null(new UnitEdit { Descriptor = plane.Descriptor, Speed = 900 }.Apply(plane).RoadSpeed);
    }

    [Fact]
    public void A_new_unit_drives_on_roads_what_its_card_says_and_its_model_as_before()
    {
        var mod = new Mod { Name = "My mod" };
        var fast = new ModUnit { Descriptor = ModUnit.NewDescriptor("Fast tank", "US", []), MadeFrom = Tank, Name = "FAST TANK", Speed = 80, RoadSpeed = 120 };
        mod.Units.Add(fast);

        Assert.Equal(("120", "1.875"), Exported(mod, fast.Descriptor));
        Assert.Equal(("75", "1.45"), Exported(mod, Tank));
    }

    [Fact]
    public void A_copy_of_a_unit_the_mod_changes_starts_from_the_speeds_it_has_there()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Speed = 130 });
        ModUnit Copy(string name, double? speed, int? roadSpeed)
        {
            var copy = new ModUnit { Descriptor = ModUnit.NewDescriptor(name, "US", []), MadeFrom = Tank, Name = name, Speed = speed, RoadSpeed = roadSpeed };
            mod.Units.Add(copy);
            return copy;
        }
        ModUnit same = Copy("Same", null, null), onRoads = Copy("On roads", null, 150), slower = Copy("Slower", 100, null);

        Assert.Equal(("130", "1.25"), Exported(mod, Tank));
        Assert.Equal(("130", "1.25"), Exported(mod, same.Descriptor));
        // 1.25 times 150 at the 130 km/h it is copied with, not at the 65 of the game's tank
        Assert.Equal(("150", "1.442"), Exported(mod, onRoads.Descriptor));
        Assert.Equal(("130", "1.625"), Exported(mod, slower.Descriptor));
    }

    [Fact]
    public void A_specialty_that_changes_the_speed_leaves_the_road_speed_too()
    {
        var mod = new Mod { Name = "My mod" };
        mod.Specialties.Add(new ModSpecialty { Name = "_ez_fast", Title = "Fast", Values = [new SpecialtyValue(UnitField.Speed, SpecialtyValue.Multiply, 1.4)] });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Specialties = ["_ez_fast"] });
        // a copy with the specialty is as fast, one without it as the game's tank
        var fast = new ModUnit { Descriptor = ModUnit.NewDescriptor("Fast", "US", []), MadeFrom = Tank, Name = "FAST" };
        var plain = new ModUnit { Descriptor = ModUnit.NewDescriptor("Plain", "US", []), MadeFrom = Tank, Name = "PLAIN", Specialties = [] };
        mod.Units.AddRange([fast, plain]);

        Assert.Equal(("91", "1.25"), Exported(mod, Tank));
        Assert.Equal(("91", "1.25"), Exported(mod, fast.Descriptor));
        Assert.Equal(("75", "1.442"), Exported(mod, plain.Descriptor));
    }

    [Fact]
    public void The_factor_is_the_games_own_for_its_own_units()
    {
        // the road speed, speed and factor of units of the game, as its files have them
        (double Road, double Speed, double Factor)[] game = [(75, 65, 1.45), (80, 70, 1.43), (100, 85, 1.47), (90, 50, 2.26), (75, 35, 2.69), (16, 9, 2.22)];
        Assert.All(game, unit => Assert.InRange(Unit.RoadFactorFor(unit.Road, unit.Speed, GameTitle.Warno) / unit.Factor, 0.99, 1.01));
        // Steel Division 2's have the speed in the files' own unit, and 1 + SpeedBonusOnRoad
        (double Road, double Speed, double Factor)[] steelDivision = [(37, 67, 120 / 67.0), (80, 89, 258 / 89.0), (18, 40, 58 / 40.0), (90, 100, 2.87), (14, 30, 1.5)];
        Assert.All(steelDivision, unit => Assert.InRange(Unit.RoadFactorFor(unit.Road, unit.Speed, GameTitle.SteelDivision2) / unit.Factor, 0.98, 1.02));
    }
}
