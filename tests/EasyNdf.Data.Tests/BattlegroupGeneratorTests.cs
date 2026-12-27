using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Generated battlegroups: the cards Generation Settings choose from a made-up division's units, the settings kept in
/// the mod, and the rules the export fills with the cards.
/// </summary>
public class BattlegroupGeneratorTests
{
    /// <summary>Only survivability counts: no value for points, no variety.</summary>
    private static readonly IReadOnlyList<int> SurvivabilityOnly = [0, 0, 0, 100, 0, 0, 0, 0];

    private static Unit Tank(string name, double strength, int front, double cost) => new()
    {
        Descriptor = "Descriptor_Unit_" + name,
        Name = name,
        Nation = "US",
        Side = "NATO",
        Factory = "Tanks",
        Role = "tank_A",
        HasDeckNumber = true,
        Strength = strength,
        Armor = new UnitArmor(front, null, null, null),
        Cost = cost,
    };

    /// <summary>Four tanks of one role: survivability 30, 16, 7.2 and 1, costing 200, 100, 40 and 10.</summary>
    private static Dictionary<string, Unit> Tanks() => new[]
    {
        Tank("Heavy", 10, 20, 200),
        Tank("Medium", 8, 10, 100),
        Tank("Light", 6, 2, 40),
        Tank("Weak", 1, 0, 10),
    }.ToDictionary(unit => unit.Descriptor);

    /// <summary>A division with every tank, four tank card slots at 1 point each, and 50 activation points.</summary>
    private static Division Division() => new()
    {
        Descriptor = "Descriptor_Deck_Division_Test_multi",
        Name = "TEST",
        Country = "US",
        Side = "NATO",
        ActivationPoints = 50,
        Costs = new Dictionary<string, IReadOnlyList<int>> { ["Tanks"] = [1, 1, 1, 1] },
        Units = [.. Tanks().Keys.Select(unit => new DivisionUnit { Unit = unit, Cards = 1, UnitsPerCard = 4, VeterancyMultipliers = [1, 0, 0, 0], AvailableWithoutTransport = true })],
    };

    private static List<string> Picked(BattlegroupGeneration settings) =>
        [.. BattlegroupGenerator.Cards(Division(), Tanks(), settings).Select(card => card.Card.Unit.Replace("Descriptor_Unit_", "") + " " + card.Pick)];

    [Fact]
    public void Each_role_gets_its_best_its_good_value_and_its_cheap_unit_highest_score_first()
    {
        // good value: Light gives the most score per point; cheap: Medium is the cheapest with half Heavy's score
        Assert.Equal(["Heavy Best", "Medium Cheap", "Light GoodValue"], Picked(new BattlegroupGeneration { Weights = SurvivabilityOnly }));
        Assert.Equal(["Heavy Best"], Picked(new BattlegroupGeneration { Weights = SurvivabilityOnly, TakesGoodValue = false, TakesCheap = false }));
    }

    [Fact]
    public void The_size_keeps_the_highest_ranked_cards()
    {
        Assert.Equal(["Heavy Best", "Medium Cheap"], Picked(new BattlegroupGeneration { Weights = SurvivabilityOnly, CardsPerCategory = 2 }));
        Assert.Equal(["Heavy Best"], Picked(new BattlegroupGeneration { Weights = SurvivabilityOnly, PointsAtMost = 1 }));
    }

    [Fact]
    public void Settings_are_kept_in_the_mod_file_and_custom_weights_are_named_Custom()
    {
        var settings = new BattlegroupGeneration { Weights = SurvivabilityOnly, ReadySetting = BattlegroupGeneration.ReadySettingOf(SurvivabilityOnly), TakesCheap = false, CardsPerCategory = 3, PointsAtMost = 40 };
        BattlegroupGeneration read = BattlegroupGeneration.FromJson(JsonNode.Parse(settings.ToJson().ToJsonString())!.AsObject());

        Assert.Equal(BattlegroupGeneration.Custom, read.ReadySetting);
        Assert.True(read.SameAs(settings));
        Assert.Equal("AntiTank", BattlegroupGeneration.ReadySettingOf(BattlegroupGeneration.ReadySettings["AntiTank"]));
    }

    [Fact]
    public void A_generated_division_s_battlegroup_rules_are_filled_with_its_cards_at_export()
    {
        Division frame = Division() with { IsForMultiplayer = true };
        List<Division> game = [frame];
        var rosters = new DivisionRosters([.. Tanks().Values], game);
        var mod = new Mod { Name = "Test" };
        var generation = new DivisionGeneration { Units = GeneratedUnits.Nation, Nation = "US", Side = "NATO", Slots = 4 };
        string added = DivisionChanges.AddGenerated(mod, game, "US Tanks", frame, generation, ("US", "NATO"), GameTitle.Warno);
        Assert.NotNull(mod.Divisions[0].BattlegroupGeneration);

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        Assert.True(GeneratedBattlegroups.AnyIn(rules));
        Dictionary<string, IReadOnlyList<BattlegroupCard>> battlegroups = GeneratedBattlegroups.CardsOf(rules, rosters);
        GeneratedBattlegroups.Fill(rules, battlegroups, new HashSet<string>());

        Division shown = DivisionChanges.Apply(game, mod, rosters).First(division => division.Descriptor == added);
        Assert.Equal(shown.Battlegroup!.Cards, battlegroups[added]);
        Assert.NotEmpty(battlegroups[added]);
        List<JsonNode?> filled = [.. rules.Where(GeneratedBattlegroups.IsGeneratedBattlegroupRule)];
        Assert.Equal(2, filled.Count);
        Assert.All(filled, rule => Assert.True(rule!["Enabled"]!.GetValue<bool>()));
        Assert.Contains(ModDivision.DeckDescriptorOf(added), filled[0]!["Params"]!["Text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("DeckPackDescriptor", filled[1]!["Params"]!["Text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_generated_battlegroup_changed_by_hand_keeps_its_cards_and_a_disabled_one_starts_with_those_added_by_hand()
    {
        Division frame = Division() with { IsForMultiplayer = true };
        List<Division> game = [frame];
        var rosters = new DivisionRosters([.. Tanks().Values], game);
        var generation = new DivisionGeneration { Units = GeneratedUnits.Nation, Nation = "US", Side = "NATO", Slots = 4 };
        Battlegroup? Shown(Mod mod, string division) => DivisionChanges.Apply(game, mod, rosters).First(each => each.Descriptor == division).Battlegroup;

        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddGenerated(mod, game, "US Tanks", frame, generation, ("US", "NATO"), GameTitle.Warno);
        IReadOnlyList<BattlegroupCard> generated = Shown(mod, added)!.Cards;
        DivisionChanges.MakeBattlegroupByHand(mod, game, added, rosters);
        Assert.Null(Shown(mod, added)!.Generated);
        Assert.Equal(generated, Shown(mod, added)!.Cards);

        var disabled = new Mod { Name = "Test" };
        DivisionChanges.AddGenerated(disabled, game, "US Tanks", frame, generation, ("US", "NATO"), GameTitle.Warno);
        DivisionChanges.SetBattlegroupOff(disabled, added, true);
        var card = new BattlegroupCard("Descriptor_Unit_Light", 0, null);
        disabled.Divisions[0].BattlegroupCards = [card];
        DivisionChanges.MakeBattlegroupByHand(disabled, game, added, rosters);
        Assert.Equal([card], Shown(disabled, added)!.Cards);
        Assert.Null(Shown(disabled, added)!.Generated);
    }

    [Fact]
    public void A_generated_battlegroups_rule_made_editable_is_filled_in_only_while_it_is_empty()
    {
        static JsonObject Rule(string text, bool on = true) => new()
        {
            ["Kind"] = "Add", ["Enabled"] = on, ["Params"] = new JsonObject { ["Text"] = text },
            [DivisionChangeRules.ArmoryKey] = new JsonObject
            {
                [DivisionChangeRules.LockedKey] = false,
                [DivisionChangeRules.GeneratedBattlegroupKey] = new JsonObject { ["Entry"] = new JsonObject { ["Descriptor"] = "Descriptor_Deck_Test" }, ["Part"] = "Deck", ["Token"] = "ABCDEFGHIJ" },
            },
        };
        JsonObject empty = Rule(""), typed = Rule("typed by hand"), off = Rule("", on: false);
        var cards = new Dictionary<string, IReadOnlyList<BattlegroupCard>> { ["Descriptor_Deck_Test"] = [new BattlegroupCard("Descriptor_Unit_Light", 0, null)] };

        GeneratedBattlegroups.Fill([empty, typed, off], cards, new HashSet<string>());

        Assert.NotEqual("", (string?)empty["Params"]!["Text"]);
        Assert.Equal("typed by hand", (string?)typed["Params"]!["Text"]);
        Assert.False((bool)off["Enabled"]!);
    }

    [Fact]
    public void A_generated_battlegroup_made_editable_or_deleted_is_let_go_of_and_not_made_again()
    {
        foreach (bool delete in new[] { false, true })
        {
            Division frame = Division() with { IsForMultiplayer = true };
            List<Division> game = [frame];
            var mod = new Mod { Name = "Test" };
            var generation = new DivisionGeneration { Units = GeneratedUnits.Nation, Nation = "US", Side = "NATO", Slots = 4 };
            DivisionChanges.AddGenerated(mod, game, "US Tanks", frame, generation, ("US", "NATO"), GameTitle.Warno);
            ArmoryPresets.Update(mod, game, new TextCatalog(), unit => unit, part => part.ToString());
            JsonNode deck = ArmoryPresets.Of(mod, ArmoryPart.Battlegroups)!.Rules.First(GeneratedBattlegroups.IsGeneratedBattlegroupRule)!;

            if (delete) ArmoryPresets.TakeBack(mod, game, [deck]);
            else ArmoryPresets.MakeEditable(mod, game, deck);
            ArmoryPresets.Update(mod, game, new TextCatalog(), unit => unit, part => part.ToString());

            Assert.Null(mod.Divisions[0].BattlegroupGeneration);
            List<JsonNode?> left = [.. ArmoryPresets.Of(mod, ArmoryPart.Battlegroups)?.Rules ?? []];
            Assert.DoesNotContain(left, ArmoryPresets.IsLocked);
            Assert.Equal(delete ? 0 : 2, left.Count(GeneratedBattlegroups.IsGeneratedBattlegroupRule));
        }
    }
}
