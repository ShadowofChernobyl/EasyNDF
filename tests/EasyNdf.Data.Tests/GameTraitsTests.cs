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
/// What stands behind the game's traits (<see cref="GameTraits"/>): learned from the units that have them, given to a unit
/// and taken from one, and written by the rules as the Armory shows it. The game here is made up, with a few units of each
/// sort; its files are read again after the rules have run, and compared with the unit the Armory shows.
/// </summary>
public class GameTraitsTests
{
    private const string Tank = "Descriptor_Unit_Tank_SOV", Carrier = "Descriptor_Unit_Carrier_SOV", Squad = "Descriptor_Unit_Squad_SOV", Scouts = "Descriptor_Unit_Scouts_SOV",
        Tractor = "Descriptor_Unit_Tractor_SOV", Commandos = "Descriptor_Unit_Commandos_SOV", Bomber = "Descriptor_Unit_Bomber_SOV", Command = "Descriptor_Unit_Command_SOV", Hunter = "Descriptor_Unit_Hunter_SOV";

    private const string TransportModule = """
        TTransporterModuleDescriptor
        (
            TransportableTagSet = [
                "Crew",
            ]
            NbSeatsAvailable = 1
            LoadRadiusGRU = 70
        ),
        """;

    /// <summary>A unit of the made-up game.</summary>
    private static string Unit(string descriptor, string traits, string movement, string tags, string modules = "", string levels = "simple", string paths = "Vehicle", string terrain = "Track",
        string panel = "Default", string armor = "False", int strength = 10, string ways = "", string role = "armor") => $$"""
        export {{descriptor}} is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/PACT MotherCountry = 'SOV' ),
                TTagsModuleDescriptor( TagSet = [ {{tags}} ] ),
                TExperienceModuleDescriptor( ExperienceLevelsPackDescriptor = ~/Levels_{{levels}} ),
                {{movement}}( PathfindType = $/Pathfind/PathfindTypes/{{paths}} TerrainSpeedFactors = $/GFX/Terrains/{{terrain}} {{ways}} ),
                TBaseDamageModuleDescriptor( MaxPhysicalDamages = {{strength}} ),
                TDamageModuleDescriptor( ExplosiveReactiveArmor = {{armor}} ),
                {{modules}}
                TOrderableModuleDescriptor( ValidOrders = ~/Descriptor_OrderAvailability_{{descriptor["Descriptor_Unit_".Length..]}} ),
                TOrderConfigModuleDescriptor( UnlockableOrders = ~/Descriptor_OrderAvailability_{{descriptor["Descriptor_Unit_".Length..]}} ),
                TUnitUIModuleDescriptor( SpecialtiesList = [ {{traits}} ] UnitRole = '{{role}}' InfoPanelConfigurationToken = '{{panel}}' ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
            ]
        )

        """;

    private const string Land = "TLandMovementModuleDescriptor";

    private static readonly string Units =
        Unit(Tank, "", Land, "\"Char\", \"UNITE_Tank_SOV\"")
        + Unit("Descriptor_Unit_Tank2_SOV", "", Land, "\"Char\"")
        + Unit("Descriptor_Unit_Tank3_SOV", "'_amphibie'", Land, "\"Char\"", paths: "Amphibious")
        + Unit("Descriptor_Unit_Tank4_SOV", "'_era'", Land, "\"Char\"", armor: "True", strength: 11)
        + Unit(Carrier, "'_transport1', '_ifv'", Land, "\"Vehicule\", \"Vehicule_Transport\"", TransportModule + "TCapaciteModuleDescriptor( DefaultSkillList = [ $/GFX/EffectCapacity/Capacite_IFV, ] ),", panel: "Transporter")
        + Unit("Descriptor_Unit_Carrier2_SOV", "'_transport1'", Land, "\"Vehicule\", \"Vehicule_Transport\"", TransportModule, panel: "Transporter")
        + Unit(Tractor, "'_transport2'", Land, "\"Vehicule\", \"Vehicule_Transport\"", TransportModule.Replace("\"Crew\",", "\"Crew\", \"Unite_transportable\",", StringComparison.Ordinal), panel: "Transporter")
        + Unit("Descriptor_Unit_Jeep_SOV", "'_transport1', '_canBeAirlifted'", Land, "\"Vehicule\", \"Vehicule_Transport\", \"CanBeAirlifted\"", TransportModule + SeatFor("Jeep_SOV", "APC"), panel: "Transporter", role: "transport")
        + Unit("Descriptor_Unit_JeepAT_SOV", "'_canBeAirlifted'", Land, "\"Vehicule\", \"CanBeAirlifted\"", SeatFor("JeepAT_SOV", "ATGun"), role: "AT")
        + Unit("Descriptor_Unit_JeepAT2_SOV", "'_canBeAirlifted'", Land, "\"Vehicule\", \"CanBeAirlifted\"", SeatFor("JeepAT2_SOV", "ATGun"), role: "AT")
        + Unit(Hunter, "", Land, "\"Char\"", role: "AT")
        + Unit(Command, "'_leader'", Land, "\"Vehicule\", \"Commandant\"", Commanding) + Unit("Descriptor_Unit_Command2_SOV", "'_leader'", Land, "\"Vehicule\", \"Commandant\"", Commanding)
        + Unit(Squad, "'_choc'", "TInfantrySquadModuleDescriptor( SoldierCount = 9 ), " + Land, "\"Infanterie\", \"Crew\"",
            "TTransportableModuleDescriptor( TransportedSoldier = 'Squad_SOV' NbSeatsOccupied = 1 ), TCapaciteModuleDescriptor( DefaultSkillList = [ $/GFX/EffectCapacity/Capacite_Choc, $/GFX/EffectCapacity/Capacite_Choc_feedback, ] ),", paths: "Infantry", terrain: "Infantry")
        + Unit(Scouts, "", "TInfantrySquadModuleDescriptor( SoldierCount = 4 ), " + Land, "\"Infanterie\", \"Crew\", \"Reco\"", "TTransportableModuleDescriptor( TransportedSoldier = 'Scouts_SOV' NbSeatsOccupied = 1 ), TDeploymentShiftModuleDescriptor( DeploymentShiftGRU = 2473.5 ),", paths: "Infantry", terrain: "Infantry")
        + Unit("Descriptor_Unit_Paras_SOV", "'_para'", "TInfantrySquadModuleDescriptor( SoldierCount = 9 ), " + Land, "\"Infanterie\", \"Crew\"", "TTransportableModuleDescriptor( TransportedSoldier = 'Paras_SOV' NbSeatsOccupied = 1 ), TDeploymentShiftModuleDescriptor( DeploymentShiftGRU = 3533.5 ),", paths: "Infantry", terrain: "Infantry")
        + Unit(Commandos, "'_sf', '_falseflag'", "TInfantrySquadModuleDescriptor( SoldierCount = 6 ), " + Land, "\"Infanterie\", \"Crew\", \"noSIGINT\"", "TTransportableModuleDescriptor( TransportedSoldier = 'Commandos_SOV' NbSeatsOccupied = 1 ),", levels: "SF", paths: "Infantry", terrain: "Infantry")
        + Unit("Descriptor_Unit_Commandos2_SOV", "'_sf'", "TInfantrySquadModuleDescriptor( SoldierCount = 6 ), " + Land, "\"Infanterie\", \"Crew\", \"noSIGINT\"", "TTransportableModuleDescriptor( TransportedSoldier = 'Commandos2_SOV' NbSeatsOccupied = 1 ),", levels: "SF", paths: "Infantry", terrain: "Infantry")
        + Unit(Bomber, "'_level_bomber'", "TAirplaneModuleDescriptor( ), AirplaneMovementDescriptor", "\"Avion\"", paths: "Flying", ways: "AttackStrategiesDescriptorsSortedByPriority = [ DogfightAttackStrategyDescriptor, BombAttackStrategyDescriptor, DiveAttackStrategyDescriptor ]")
        + Unit("Descriptor_Unit_Diver_SOV", "'_dive_bomber'", "TAirplaneModuleDescriptor( ), AirplaneMovementDescriptor", "\"Avion\"", paths: "Flying", ways: "AttackStrategiesDescriptorsSortedByPriority = [ DogfightAttackStrategyDescriptor, DiveBombAttackStrategyDescriptor, DiveAttackStrategyDescriptor ]");

    private static string SeatFor(string soldier, string picture) => $"TTransportableModuleDescriptor( TransportedTexture = \"Seat_{picture}\" TransportedSoldier = '{soldier}' NbSeatsOccupied = 1 ),";

    private const string Commanding = "TCommanderModuleDescriptor(), TInfluenceMapModuleDescriptor( InfluenceStrength = 1.0 ), TInfluenceScoutModuleDescriptor(),";

    private static string Orders => string.Join("\n", System.Text.RegularExpressions.Regex.Matches(Units, @"export Descriptor_Unit_(\w+)").Select(unit => unit.Groups[1].Value).Select(unit =>
        $"Descriptor_OrderAvailability_{unit} is [EOrderType/Stop, EOrderType/Move" + (unit is "Carrier_SOV" or "Carrier2_SOV" or "Tractor_SOV" or "Jeep_SOV" ? ", EOrderType/UnloadFromTransport, EOrderType/UnloadAtPosition, EOrderType/Load" : "")
        + (unit is "Carrier_SOV" or "Squad_SOV" ? ", EOrderType/UseCapacite" : "") + "]")) + "\n";

    private const string UnitsFile = "UniteDescriptor.ndf";

    private static UnitCatalog Read(string units, string orders)
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Gfx/" + UnitsFile] = units;
        files["Generated/Gameplay/Gfx/" + OnOrder.OrdersFile] = orders;
        GameFileWriters.BaseZip(zip, files);
        using var data = new GameDataFiles(zip, null, null);
        return UnitReader.Read(data, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    private static readonly Lazy<UnitCatalog> game = new(() => Read(Units, Orders));

    private static Unit Of(string descriptor) => game.Value.Units.Single(unit => unit.Descriptor == descriptor);

    private static GameTraits Traits => Of(Tank).Build!.Traits;

    private static UnitEdit Edit(string descriptor, string[] shown, string[]? given = null, string[]? taken = null) => new() { Descriptor = descriptor, Specialties = shown, EffectsGiven = given, EffectsTaken = taken };

    /// <summary>A file with the rules run on it; no rule skips anything or changes nothing.</summary>
    private static string Run(JsonArray rules, string file, string text)
    {
        var engine = new NdfEngine();
        engine.Load(text);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, file)), new RunOptions { WantText = true, CheckOutput = true });
        Assert.Equal("", result.ParseError);
        Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule is { Skipped: 0, Edits: > 0 }, rule.Name + " skipped " + rule.Skipped + ", edits " + rule.Edits));
        return result.Text!;
    }

    /// <summary>What a unit is, as one text to compare.</summary>
    private static string Text(Unit unit) => string.Join(" | ", string.Join(",", unit.Specialties), string.Join(",", (unit.Abilities ?? ["-"]).Order()), string.Join(",", unit.Tags.Order()),
        string.Join(",", (unit.CarriesTags ?? ["-"]).Order()), unit.Seats, unit.SeatsTaken, unit.Strength, unit.ForwardDeploy, string.Join(",", unit.AttackStrategies ?? []), unit.Build!.Levels, unit.Build.Terrain,
        unit.Build.Paths, unit.Build.InfoPanel, unit.Build.ReactiveArmor, string.Join(",", unit.Build.Modules.Keys.Order()), string.Join(",", unit.Build.Orders.Order()));

    /// <summary>The units after the mod's rules have run on the game's files, each as the Armory shows it.</summary>
    private static UnitCatalog Written(Mod mod)
    {
        JsonArray rules = UnitChangeRules.For(mod, game.Value.Units, new TextCatalog());
        UnitCatalog written = Read(Run(rules, UnitsFile, Units), Run(rules, OnOrder.OrdersFile, Orders));
        foreach (UnitEdit edit in mod.UnitEdits) Assert.Equal(Text(edit.Apply(Of(edit.Descriptor))), Text(written.Units.Single(unit => unit.Descriptor == edit.Descriptor)));
        foreach (ModUnit added in mod.Units)
            Assert.Equal(Text(added.Apply(UnitEdit.Of(mod, added.MadeFrom)?.Apply(Of(added.MadeFrom)) ?? Of(added.MadeFrom))), Text(written.Units.Single(unit => unit.Descriptor == added.Descriptor)));
        HashSet<string> changed = [.. mod.UnitEdits.Select(edit => edit.Descriptor)];
        foreach (Unit unit in game.Value.Units.Where(unit => !changed.Contains(unit.Descriptor))) Assert.Equal(Text(unit), Text(written.Units.Single(each => each.Descriptor == unit.Descriptor)));
        return written;
    }

    [Fact]
    public void Every_trait_is_on_the_units_the_game_gives_it_and_on_no_other()
    {
        foreach (string name in Traits.Names)
            foreach (Unit unit in game.Value.Units.Where(unit => unit.Build is not null))
                // SIGINT does not notice the Special Forces either, which is all a false flag is
                if (!(name == "_falseflag" && unit.Specialties.Contains("_sf")) && !(name == "_transport1" && unit.Specialties.Contains("_transport2")))
                    Assert.True(unit.Specialties.Contains(name) == Traits.IsOn(name, unit), name + " on " + unit.Descriptor);
        Assert.Equal(["_amphibie", "_canBeAirlifted", "_choc", "_dive_bomber", "_era", "_falseflag", "_ifv", "_leader", "_level_bomber", "_para", "_sf", "_transport1", "_transport2"], Traits.Names.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Transport_lets_a_tank_carry_squads()
    {
        Assert.False(Transports.CanCarry(Numbered(Of(Tank)), Of(Squad)));
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Tank, ["_transport1"], given: ["_transport1"]));
        Unit tank = Written(mod).Units.Single(unit => unit.Descriptor == Tank);
        Assert.True(Transports.CanCarry(Numbered(tank), Of(Squad)));
        Assert.Equal(["Load", "UnloadAtPosition", "UnloadFromTransport"], tank.Build!.Orders.Except(["Stop", "Move"]).Order());
        Assert.Equal("Transporter", tank.Build.InfoPanel);
        Assert.Contains("Vehicule_Transport", tank.Tags);
    }

    /// <summary>The unit with a number for deck codes, which the made-up game does not give it.</summary>
    private static Unit Numbered(Unit unit) => new() { Descriptor = unit.Descriptor, Name = unit.Name, Side = unit.Side, Tags = unit.Tags, CarriesTags = unit.CarriesTags, Seats = unit.Seats, HasDeckNumber = true };

    [Fact]
    public void Airlift_gives_the_seat_picture_of_the_units_role()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Tank, ["_canBeAirlifted"], given: ["_canBeAirlifted"]));
        mod.UnitEdits.Add(Edit(Hunter, ["_canBeAirlifted"], given: ["_canBeAirlifted"]));
        string text = Run(UnitChangeRules.For(mod, game.Value.Units, new TextCatalog()), UnitsFile, Units);
        // the tank's role is on no airlifted unit: the picture of a plain vehicle
        Assert.Contains("TTransportableModuleDescriptor(TransportedTexture = \"Seat_APC\" TransportedSoldier = 'Tank_SOV' NbSeatsOccupied = 1)", text);
        Assert.Contains("TTransportableModuleDescriptor(TransportedTexture = \"Seat_ATGun\" TransportedSoldier = 'Hunter_SOV' NbSeatsOccupied = 1)", text);
    }

    [Fact]
    public void A_tick_without_its_effect_only_shows_the_icon()
    {
        var mod = new Mod { Name = "Made before 1.3.3" };
        mod.UnitEdits.Add(Edit(Tank, ["_transport1", "_leader"]));
        JsonObject rule = UnitChangeRules.For(mod, game.Value.Units, new TextCatalog()).OfType<JsonObject>().Single(each => (string?)each["Kind"] != "Group");
        Assert.Equal("SpecialtiesList", (string?)Assert.Single((JsonArray)rule["Actions"]!)!["Target"]);
        Assert.False(Traits.IsOn("_transport1", mod.UnitEdits[0].Apply(Of(Tank))));
    }

    [Theory]
    [InlineData(Tank, "_transport2")]
    [InlineData(Tank, "_leader")]
    [InlineData(Tank, "_ifv")]
    [InlineData(Tank, "_choc")]
    [InlineData(Tank, "_amphibie")]
    [InlineData(Tank, "_era")]
    [InlineData(Tank, "_para")]
    [InlineData(Tank, "_sf")]
    [InlineData(Tank, "_falseflag")]
    [InlineData(Squad, "_para")]
    [InlineData(Scouts, "_para")]
    [InlineData(Squad, "_ifv")]
    [InlineData(Carrier, "_transport2")]
    [InlineData(Bomber, "_dive_bomber")]
    public void A_trait_is_given_as_the_rules_write_it(string unit, string trait)
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(unit, [.. Of(unit).Specialties, trait], given: [trait]));
        // some need nothing in the list of orders
        JsonArray rules = UnitChangeRules.For(mod, game.Value.Units, new TextCatalog());
        string orders = DivisionChangeRules.ForFile(rules, OnOrder.OrdersFile).Count == 0 ? Orders : Run(rules, OnOrder.OrdersFile, Orders);
        Unit written = Read(Run(rules, UnitsFile, Units), orders).Units.Single(each => each.Descriptor == unit);
        Assert.True(Traits.IsOn(trait, written));
        Assert.Equal(Text(mod.UnitEdits[0].Apply(Of(unit))), Text(written));
        // what it was before stays: its own traits, and scouts' other parts
        Assert.All(Of(unit).Specialties.Where(name => trait != "_dive_bomber"), name => Assert.True(Traits.IsOn(name, written)));
    }

    [Fact]
    public void A_trait_taken_takes_what_stands_behind_it()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Carrier, [], taken: ["_transport1", "_ifv"]));
        mod.UnitEdits.Add(Edit(Command, [], taken: ["_leader"]));
        UnitCatalog written = Written(mod);
        Unit carrier = written.Units.Single(unit => unit.Descriptor == Carrier);
        Assert.Null(carrier.CarriesTags);
        // its last ability went, and with it the module and the order WARNO asks to go together
        Assert.Null(carrier.Abilities);
        Assert.Equal(["Move", "Stop"], carrier.Build!.Orders.Order());
        Assert.Equal("Default", carrier.Build.InfoPanel);
        Assert.False(written.Units.Single(unit => unit.Descriptor == Command).IsCommandUnit);
    }

    [Fact]
    public void What_two_traits_share_stays_for_the_one_that_stays()
    {
        Unit commandos = Edit(Commandos, ["_falseflag"], taken: ["_sf"]).Apply(Of(Commandos));
        Assert.Contains("noSIGINT", commandos.Tags);
        Assert.Equal("~/Levels_simple", commandos.Build!.Levels);
        Assert.DoesNotContain("noSIGINT", Edit(Commandos, [], taken: ["_sf", "_falseflag"]).Apply(Of(Commandos)).Tags);
    }

    [Fact]
    public void An_effect_can_come_without_its_icon_and_an_icon_lose_its_effect()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, EffectsGiven = ["_ifv"] });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Squad, EffectsTaken = ["_choc"] });
        UnitCatalog written = Written(mod);
        Unit tank = written.Units.Single(unit => unit.Descriptor == Tank), squad = written.Units.Single(unit => unit.Descriptor == Squad);
        Assert.Empty(tank.Specialties);
        Assert.Equal(["IFV"], tank.Abilities);
        Assert.Contains("UseCapacite", tank.Build!.Orders);
        Assert.Equal(["_choc"], squad.Specialties);
        Assert.Null(squad.Abilities);
    }

    [Fact]
    public void Scouts_keep_their_own_forward_deployment_without_Airborne()
    {
        Unit airborne = Edit(Scouts, ["_para"], given: ["_para"]).Apply(Of(Scouts));
        Assert.Equal(3533.5, airborne.ForwardDeploy);
        Assert.Equal(2473.5, Edit(Scouts, [], taken: ["_para"]).Apply(airborne).ForwardDeploy);
        Assert.Null(Edit("Descriptor_Unit_Paras_SOV", [], taken: ["_para"]).Apply(Of("Descriptor_Unit_Paras_SOV")).ForwardDeploy);
    }

    [Fact]
    public void A_value_the_mod_gives_the_unit_stays()
    {
        var mod = new Mod { Name = "My mod" };
        UnitEdit edit = Edit(Tank, ["_era", "_para"], given: ["_era", "_para"]);
        (edit.Strength, edit.ForwardDeploy) = (20, 1200);
        mod.UnitEdits.Add(edit);
        JsonArray rules = UnitChangeRules.For(mod, game.Value.Units, new TextCatalog());
        Unit written = Read(Run(rules, UnitsFile, Units), Orders).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal((20, 1200), (written.Strength, written.ForwardDeploy));
        Assert.True(written.Build!.ReactiveArmor);
        // without them, the trait's own
        (edit.Strength, edit.ForwardDeploy) = (null, null);
        Assert.Equal((11, 3533.5), (edit.Apply(Of(Tank)).Strength, edit.Apply(Of(Tank)).ForwardDeploy));
    }

    [Fact]
    public void A_bomber_swaps_how_it_drops_its_bombs()
    {
        Unit diving = Edit(Bomber, ["_dive_bomber"], given: ["_dive_bomber"], taken: ["_level_bomber"]).Apply(Of(Bomber));
        Assert.Equal(["DogfightAttackStrategyDescriptor", "DiveBombAttackStrategyDescriptor", "DiveAttackStrategyDescriptor"], diving.AttackStrategies!);
        // one with no bombs to drop has neither way, and is not given one: WARNO's generation stops on it
        Unit fighter = Of(Bomber).With(UnitParts.Of(Of(Bomber))! with { Ways = ["DogfightAttackStrategyDescriptor"] });
        Assert.False(Traits.Fits("_level_bomber", fighter));
        Assert.Equal(fighter.AttackStrategies!, Edit(Bomber, ["_level_bomber"], given: ["_level_bomber"]).Apply(fighter).AttackStrategies!);
        // with neither ticked, it drops them as it did: with no way to, it never would
        Assert.Contains("BombAttackStrategyDescriptor", Edit(Bomber, [], taken: ["_level_bomber"]).Apply(Of(Bomber)).AttackStrategies!);
    }

    [Fact]
    public void A_copy_of_a_changed_unit_has_its_own_traits()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Tank, ["_transport1", "_ifv", "_leader", "_para"], given: ["_transport1", "_ifv", "_leader", "_para"]));
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Same_SOV", Name = "Same", MadeFrom = Tank });
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Plain_SOV", Name = "Plain", MadeFrom = Tank, Specialties = [], EffectsTaken = ["_transport1", "_ifv", "_leader", "_para"] });
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Tows_SOV", Name = "Tows", MadeFrom = Tank, Specialties = ["_transport2", "_choc"], EffectsGiven = ["_transport2", "_choc"], EffectsTaken = ["_ifv", "_leader"], ForwardDeploy = 900 });
        UnitCatalog written = Written(mod);
        Unit same = written.Units.Single(unit => unit.Name == "EZ Same" || unit.Descriptor == "Descriptor_Unit_EZ_Same_SOV"), plain = written.Units.Single(unit => unit.Descriptor == "Descriptor_Unit_EZ_Plain_SOV"),
            tows = written.Units.Single(unit => unit.Descriptor == "Descriptor_Unit_EZ_Tows_SOV");
        // the one that keeps them shares the list of orders of the unit it is made from; the others have their own
        Assert.Equal("Descriptor_OrderAvailability_Tank_SOV", same.OrderList);
        Assert.Equal("Descriptor_OrderAvailability_EZ_Plain_SOV", plain.OrderList);
        Assert.Null(plain.CarriesTags);
        Assert.Null(plain.Abilities);
        Assert.Equal(["Move", "Stop"], plain.Build!.Orders.Order());
        Assert.Equal(["Choc", "Choc_feedback"], tows.Abilities!.Order());
        Assert.Equal(["Crew", "Unite_transportable"], tows.CarriesTags!.Order());
        Assert.Equal(900, tows.ForwardDeploy);
    }

    [Fact]
    public void A_copy_of_a_unit_whose_abilities_are_taken_has_none_to_take_out()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Squad, [], taken: ["_choc"]));
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Copy_SOV", Name = "Copy", MadeFrom = Squad });
        Assert.Null(Written(mod).Units.Single(unit => unit.Descriptor == "Descriptor_Unit_EZ_Copy_SOV").Abilities);
    }

    [Fact]
    public void A_buttons_automatic_place_leaves_the_orders_a_tick_gives_in_sight()
    {
        var mod = new Mod
        {
            Name = "My mod", Specialties = [new ModSpecialty { Name = "_mine", Title = "Mine", Abilities = ["EZ_rally"] }],
            Abilities = [new ModAbility { Name = "rally", Title = "Rally", Starts = ModAbility.Order, SelfEffects = [new("Speed", AbilityEffect.AddPercent, 10)] }],
        };
        mod.UnitEdits.Add(Edit(Tank, ["_mine"]));
        Assert.Equal(2, OnOrder.SpotsOf(mod, game.Value.Units)["rally"]);
        // a transport has the orders to unload in the 2nd and the 3rd place
        mod.UnitEdits[0] = Edit(Tank, ["_mine", "_transport1"], given: ["_transport1"]);
        Assert.Equal(4, OnOrder.SpotsOf(mod, game.Value.Units)["rally"]);
        // and so has a unit made from one
        mod.UnitEdits[0] = Edit(Tank, ["_transport1"], given: ["_transport1"]);
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Copy_SOV", Name = "Copy", MadeFrom = Tank, Specialties = ["_mine", "_transport1"] });
        Assert.Equal(4, OnOrder.SpotsOf(mod, game.Value.Units)["rally"]);
    }

    [Fact]
    public void The_games_traits_and_the_mods_own_specialties_share_one_abilities_module()
    {
        var mod = new Mod { Name = "My mod" };
        mod.Specialties.Add(new ModSpecialty { Name = "_mine", Title = "Mine", GameTexture = "Texture_Speciality_Icon_AA", Abilities = ["resolute"], Values = [new SpecialtyValue(UnitField.Strength, SpecialtyValue.Add, 5)] });
        mod.UnitEdits.Add(Edit(Tank, ["_choc", "_mine", "_era"], given: ["_choc", "_era"]));
        mod.UnitEdits.Add(Edit(Squad, ["_mine"], taken: ["_choc"]));
        JsonArray rules = UnitChangeRules.For(mod, game.Value.Units, new TextCatalog());
        UnitCatalog written = Read(Run(rules, UnitsFile, Units), Run(rules, OnOrder.OrdersFile, Orders));
        Unit tank = written.Units.Single(unit => unit.Descriptor == Tank), squad = written.Units.Single(unit => unit.Descriptor == Squad);
        Assert.Equal(["Choc", "Choc_feedback", "resolute"], tank.Abilities!.Order(StringComparer.Ordinal));
        // the tank's 10, one more for its reactive armor, and the mod's 5
        Assert.Equal(16, tank.Strength);
        Assert.Contains("UseCapacite", tank.Build!.Orders);
        Assert.Equal(["resolute"], squad.Abilities);
        Assert.Contains("UseCapacite", squad.Build!.Orders);
    }

    [Fact]
    public void Two_mods_that_make_a_unit_a_transport_give_it_one_module()
    {
        Mod first = new() { Name = "First" }, second = new() { Name = "Second" };
        first.UnitEdits.Add(Edit(Tank, ["_transport1", "_ifv"], given: ["_transport1", "_ifv"]));
        second.UnitEdits.Add(Edit(Tank, ["_transport2", "_choc"], given: ["_transport2", "_choc"]));
        JsonArray[] InOrder(string file) => [.. new[] { first, second }.Select(mod => (JsonArray)DivisionChangeRules.ForFile(UnitChangeRules.For(mod, game.Value.Units, new TextCatalog()), file).DeepClone())];
        string Both(string file, string text)
        {
            JsonArray[] rules = InOrder(file);
            ModsTogether.Join(rules);
            foreach (JsonArray each in rules)
            {
                var engine = new NdfEngine();
                engine.Load(text);
                text = engine.Run(RuleLoading.LoadForEngine(each), new RunOptions { WantText = true, CheckOutput = true }).Text!;
            }
            return text;
        }
        string units = Both(UnitsFile, Units), orders = Both(OnOrder.OrdersFile, Orders);
        string tankText = units[units.IndexOf("export " + Tank, StringComparison.Ordinal)..units.IndexOf("export Descriptor_Unit_Tank2", StringComparison.Ordinal)];
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(tankText, "TTransporterModuleDescriptor"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(tankText, "TCapaciteModuleDescriptor"));
        Unit tank = Read(units, orders).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal(["Crew", "Unite_transportable"], tank.CarriesTags!.Order());
        Assert.Equal(["Choc", "Choc_feedback", "IFV"], tank.Abilities!.Order(StringComparer.Ordinal));
        Assert.Equal(tank.Tags.Distinct(), tank.Tags);
        Assert.Equal(tank.Build!.Orders.Distinct(), tank.Build.Orders);
    }

    [Fact]
    public void A_mod_with_effects_needs_the_games_file_of_orders()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(Edit(Tank, ["_transport1"]));
        Assert.DoesNotContain(OnOrder.OrdersFile, ArmoryFiles.NeededBy(mod));
        mod.UnitEdits[0].EffectsGiven = ["_transport1"];
        Assert.Contains(OnOrder.OrdersFile, ArmoryFiles.NeededBy(mod));
        // the game has it here; with it gone, the unit pane says so and takes no change
        Assert.DoesNotContain(OnOrder.OrdersFile, game.Value.MissingFiles);
    }

    [Fact]
    public void The_effects_survive_the_mod_file()
    {
        UnitEdit edit = UnitEdit.FromJson(JsonNode.Parse(Edit(Tank, ["_ifv"], given: ["_ifv"], taken: ["_choc"]).ToJson().ToJsonString())!.AsObject());
        Assert.Equal((["_ifv"], ["_choc"]), (edit.EffectsGiven!, edit.EffectsTaken!), new PairComparer());
        Assert.False(edit.ChangesNothing);
        // a mod made before has none, and an effect alone is a change
        Assert.Null(UnitEdit.FromJson(JsonNode.Parse("""{ "Descriptor": "X", "Specialties": ["_ifv"] }""")!.AsObject()).EffectsGiven);
        Assert.False(new UnitEdit { Descriptor = Tank, EffectsGiven = ["_ifv"] }.ChangesNothing);
    }

    private sealed class PairComparer : IEqualityComparer<(IReadOnlyList<string>, IReadOnlyList<string>)>
    {
        public bool Equals((IReadOnlyList<string>, IReadOnlyList<string>) one, (IReadOnlyList<string>, IReadOnlyList<string>) other) => one.Item1.SequenceEqual(other.Item1) && one.Item2.SequenceEqual(other.Item2);

        public int GetHashCode((IReadOnlyList<string>, IReadOnlyList<string>) pair) => 0;
    }

    [Fact]
    public void Smoke_launchers_bring_the_order_that_fires_them_and_take_it_along()
    {
        // the gun only the two tanks have stands for the launchers
        const string char_ = "TTagsModuleDescriptor( TagSet = [\"Char\"] ),", units = "Generated/Gameplay/TacticalUnits.ndf", orders = "Generated/Gameplay/Gfx/" + OnOrder.OrdersFile;
        Dictionary<string, string> files = WeaponTraitTests.Files();
        files[units] = files[units].Replace(char_, char_ + " TUnitUIModuleDescriptor( SpecialtiesList = ['_smoke_launcher'] UnitRole = 'tank_A' ),", StringComparison.Ordinal);
        foreach (string tank in new[] { "Tank_US", "Other_US" })
            files[orders] = files[orders].Replace($"_{tank} is [EOrderType/Stop,", $"_{tank} is [EOrderType/Stop, EOrderType/ShootDefensiveSmoke,", StringComparison.Ordinal);
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files);
        using var data = new GameDataFiles(zip, null, null);
        UnitCatalog smoking = UnitReader.Read(data, GameTitle.Warno, WeaponTraitTests.Words);
        SpecialOrders After(string unit, string[]? given, string[]? taken) =>
            Edit(unit, [], given, taken).Apply(smoking.Units.Single(each => each.Descriptor == unit)).SpecialOrders;

        Assert.Equal(WeaponTraitTests.Gun, smoking.Units[0].Build!.Traits.SmokeWeapon);
        Assert.Equal(SpecialOrders.Smoke, smoking.Units.Single(unit => unit.Descriptor == WeaponTraitTests.Tank).SpecialOrders);
        Assert.Equal(SpecialOrders.None, After(WeaponTraitTests.Tank, null, ["_smoke_launcher"]));
        Assert.Equal(SpecialOrders.Smoke, After("Descriptor_Unit_Radar_US", ["_smoke_launcher"], null));
        // put on a vehicle as a weapon, without the specialty, they bring it too; a gun that fires no smoke brings none
        string[] OrdersWith(bool isSmoke)
        {
            Unit radar = smoking.Units.Single(each => each.Descriptor == "Descriptor_Unit_Radar_US");
            List<Weapon> weapons = [.. smoking.Weapons!.Select(weapon => weapon.Descriptor == WeaponTraitTests.Gun && isSmoke ? weapon.WithFileValue("SmokeDescriptor", "~/Descriptor_Smoke_Test") : weapon)];
            var mod = new Mod { Name = "My mod", UnitEdits = [new UnitEdit { Descriptor = radar.Descriptor, LoadoutFrom = radar.WeaponSet, LoadoutChanges = [new(LoadoutChange.Swap, 0, 0, WeaponTraitTests.Gun)] }] };
            return [.. new UnitEffects(mod, smoking.Units, weapons, smoking.Loadouts, smoking.ArmorLevels).GivenToUnit(mod.UnitEdits[0], radar).Apply(radar).Build!.Orders];
        }
        Assert.Equal(["Stop", "Move", "ShootDefensiveSmoke"], OrdersWith(isSmoke: true));
        Assert.Equal(["Stop", "Move"], OrdersWith(isSmoke: false));
        // guns that fire smoke shells keep the order of theirs, alone
        Assert.Equal(["Stop", "ShootOnPositionSmoke"], Edit(WeaponTraitTests.Howitzer, [], ["_smoke_launcher"]).Apply(smoking.Units.Single(each => each.Descriptor == WeaponTraitTests.Howitzer)).Build!.Orders);
    }

    [Fact]
    public void Smoke_launchers_are_a_turret_of_their_own_and_go_whole()
    {
        var gun = new LoadoutMount(0, 0, "Ammo_Gun", 0, 1, "FireEffect_Gun", 1);
        var bare = new Loadout("WeaponDescriptor_Tank_SOV", [40], [new LoadoutTurret(0, "tourelle1", LoadoutRules.TurningTurret, [gun])]);
        List<LoadoutChange> with = LoadoutRules.WithSmoke(bare, [], "Ammo_Smoke", 1, "FireEffect_Smoke");
        Loadout changed = LoadoutRules.Changed(bare, with, "Own");
        Assert.Equal(("tourelle2", LoadoutRules.FixedTurret, "Ammo_Smoke"), (changed.Turrets[1].Tag, changed.Turrets[1].Type, Assert.Single(changed.Turrets[1].Mounts).Ammunition));
        Assert.Contains("HideInInterface = True", LoadoutRules.ActionsFor(bare, with).Single(action => action.Target == "TurretDescriptorList").Value);
        Assert.Empty(LoadoutRules.WithoutSmoke(bare, with, ammunition => ammunition == "Ammo_Smoke"));
        // the unit's own: off, and back
        Loadout own = bare with { Turrets = [.. bare.Turrets, new LoadoutTurret(1, "tourelle2", LoadoutRules.FixedTurret, [new LoadoutMount(1, 0, "Ammo_Smoke", 1, 1, "FireEffect_Smoke", 2)])], AmmoBoxes = [40, 1] };
        List<LoadoutChange> without = LoadoutRules.WithoutSmoke(own, [], ammunition => ammunition == "Ammo_Smoke");
        Assert.Equal("Ammo_Gun", Assert.Single(LoadoutRules.Changed(own, without, "Own").Mounts).Ammunition);
        Assert.Empty(LoadoutRules.WithSmoke(own, without, "Ammo_Smoke", 1, "FireEffect_Smoke"));
        // a weapon added to their turret keeps it, so they are taken out of it by their text
        without = LoadoutRules.WithoutSmoke(own, [new(LoadoutChange.Add, 1, 1, "Ammo_Gun", LoadoutRules.NewMountText("Ammo_Gun", "FireEffect_Gun"), 4)], ammunition => ammunition == "Ammo_Smoke", mount => "mount " + mount.Turret);
        Assert.Equal(["Ammo_Gun", "Ammo_Gun"], LoadoutRules.Changed(own, without, "Own").Mounts.Select(mount => mount.Ammunition));
        Assert.Contains(LoadoutRules.ActionsFor(own, without), action => action is { Operator: "Remove [array]", Value: "mount 1" });
    }
}
