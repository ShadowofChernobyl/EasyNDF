using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Settings › Armory › First deck number for new units: the first free number from it on (10000 when it is empty), so
/// the game's own new units in an update never take it. New divisions start at 1000.
/// </summary>
public class FirstDeckNumberTests
{
    private static readonly int[] Game = [1, 2, 3, 2140];

    [Fact]
    public void Without_a_first_number_counting_goes_on_from_the_highest_in_use() =>
        Assert.Equal(2140, ModUnit.CountFrom(Game, 0, 65535));

    [Fact]
    public void A_far_off_number_a_mod_took_is_left_out() =>
        Assert.Equal(2140, ModUnit.CountFrom([.. Game, 99999], 0, 65535));

    [Fact]
    public void With_a_first_number_counting_starts_there() =>
        Assert.Equal(49999, ModUnit.CountFrom(Game, 50000, 65535));

    [Fact]
    public void With_a_first_number_the_numbers_already_given_from_it_on_are_skipped() =>
        Assert.Equal(50001, ModUnit.CountFrom([.. Game, 50000, 50001], 50000, 65535));

    [Fact]
    public void A_new_unit_made_in_the_Armory_gets_the_first_free_number_from_the_setting()
    {
        var mod = new Mod { Name = "My mod" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_A", DeckNumber = 50000 });
        Unit[] game = [new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", DeckNumber = 2140 }];
        Assert.Equal(50001, ModUnit.NextDeckNumber(game, mod, 50000));
        Assert.Equal(50001, ModUnit.NextDeckNumber(game, mod));
        Assert.Equal(10000, ModUnit.NextDeckNumber(game, new Mod { Name = "Other" }));
    }

    [Fact]
    public void A_new_division_starts_at_1000_and_skips_the_mods_own()
    {
        Division[] game = [new Division { Descriptor = "Descriptor_Deck_Division_A", Name = "A", DeckNumber = 452 }];
        var mod = new Mod { Name = "My mod" };
        Assert.Equal(1000, NewDivisionStart.NextDeckNumber(game, mod));
        mod.Divisions.Add(new ModDivision { Descriptor = "Descriptor_Deck_Division_EZ_B", DeckNumber = 1000 });
        Assert.Equal(1001, NewDivisionStart.NextDeckNumber(game, mod));
    }
    [Fact]
    public void A_new_unit_given_another_number_at_export_keeps_it_and_its_rule_writes_it()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", Side = "NATO", Nation = "US" };
        var hunter = new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = tank.Descriptor, Name = "HUNTER", DeckNumber = 5022 };
        mod.Units.Add(hunter);
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        ArmoryPresets.MoveNewUnitDeckNumber(mod, hunter, 5026, new TextCatalog());

        Assert.Equal(5026, hunter.DeckNumber);
        List<string> values = [.. ArmoryPresets.RulesOf(mod).SelectMany(Actions).Where(action => (string?)action["Target"] == "UnitIds").Select(action => (string)action["Value"]!)];
        Assert.Equal(["LastIndex: ($/GFX/Unit/Descriptor_Unit_EZ_Hunter_US, 5026)"], values);
        // the Armory makes the same rule again
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        Assert.Contains(ArmoryPresets.RulesOf(mod).SelectMany(Actions), action => (string?)action["Value"] == "LastIndex: ($/GFX/Unit/Descriptor_Unit_EZ_Hunter_US, 5026)");
    }

    private static IEnumerable<JsonObject> Actions(JsonNode? rule) =>
        (rule?["Actions"] as JsonArray ?? []).OfType<JsonObject>().Concat((rule?["Rules"] as JsonArray ?? []).SelectMany(Actions));
}
