using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

public class DivisionCopiesTests
{
    private const string Rules = """
        Descriptor_Deck_Division_US_3rd_Arm_multi_Rule is TDeckDivisionRule
        (
            UnitRuleList =
            [
                TDeckUniteRule( UnitDescriptor = Descriptor_Unit_Tank_US AvailableWithoutTransport = True MaxPackNumber = 2 NumberOfUnitInPack = 4 NumberOfUnitInPackXPMultiplier = [1.0, 0.6, 0.0, 0.0] )
            ]
        )
        Descriptor_Deck_Division_US_3rd_Arm_2_multi_Rule is TDeckDivisionRule
        (
            UnitRuleList =
            [
                TDeckUniteRule( UnitDescriptor = Descriptor_Unit_Tank_US AvailableWithoutTransport = True MaxPackNumber = 2 NumberOfUnitInPack = 4 NumberOfUnitInPackXPMultiplier = [1.0, 0.6, 0.0, 0.0] )
            ]
        )
        """;

    private static List<Division> Game() =>
    [
        new() { Descriptor = "Descriptor_Deck_Division_US_3rd_Arm_multi", CfgName = "US_3rd_Arm_multi", RuleName = "Descriptor_Deck_Division_US_3rd_Arm_multi_Rule", CostMatrixName = "MatrixCostName_US_3rd_Arm_multi", Name = "3rd Armored" },
        new() { Descriptor = "Descriptor_Deck_Division_US_3rd_Arm_2_multi", CfgName = "US_3rd_Arm_2_multi", RuleName = "Descriptor_Deck_Division_US_3rd_Arm_2_multi_Rule", CostMatrixName = "MatrixCostName_US_3rd_Arm_multi", Name = "3rd Armored II" },
    ];

    /// <summary>A rule that puts a unit into each division whose rule's name passes, run on the text.</summary>
    private static string Run(string text, string comparison, string name)
    {
        JsonArray rules = JsonNode.Parse($$"""
            [{ "Name": "r", "Kind": "Edit", "LogicGate": "Any", "Params": { "Scope": "" },
               "Conditions": [{ "Name": "", "Operand": "Descriptor Title", "Operator": "{{comparison}}", "Value": "{{name}}" }],
               "Actions": [{ "Name": "", "Target": "UnitRuleList", "Operator": "Insert [array]", "Value": "LastIndex:TDeckUniteRule( UnitDescriptor = Descriptor_Unit_Sniper_US MaxPackNumber = 1 )" }] }]
            """)!.AsArray();
        var engine = new NdfEngine();
        engine.Load(text);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(rules), new RunOptions { WantText = true });
        Assert.Equal("", result.ParseError);
        return result.Text!;
    }

    [Theory]
    // a rule for every division reaches one made from it, one that names the division does not
    [InlineData("Contains", "Descriptor_Deck_Division", 2)]
    [InlineData("Is Equal To", "Descriptor_Deck_Division_US_3rd_Arm_multi_Rule", 0)]
    [InlineData("Contains", "US_3rd_Arm", 0)]
    [InlineData("Contains", "_multi_Rule", 2)]
    public void Only_rules_for_every_division_change_one_made_from_it(string comparison, string name, int changed)
    {
        var names = new DivisionCopies(Game());

        string after = names.NamedBack(Run(names.Renamed(Rules), comparison, name));

        Assert.Equal(changed, after.Split("Descriptor_Unit_Sniper_US").Length - 1);
        // each is under its own name again
        Assert.Contains("Descriptor_Deck_Division_US_3rd_Arm_multi_Rule is", after);
        Assert.Contains("Descriptor_Deck_Division_US_3rd_Arm_2_multi_Rule is", after);
    }

    [Fact]
    public void Every_name_of_a_division_is_another_while_the_rules_run()
    {
        const string text = "export Descriptor_Deck_Division_US_3rd_Arm_multi is TDeckDivisionDescriptor ( CfgName = 'US_3rd_Arm_multi' DivisionRule = Descriptor_Deck_Division_US_3rd_Arm_multi_Rule CostMatrix = MatrixCostName_US_3rd_Arm_multi )"
            + " export Descriptor_Deck_Division_Added_multi is TDeckDivisionDescriptor ( CfgName = \"Added_multi\" )";
        var names = new DivisionCopies(Game());

        string renamed = names.Renamed(text);

        Assert.DoesNotContain("3rd_Arm", renamed);
        // one a rule has added keeps its name
        Assert.Contains("Descriptor_Deck_Division_Added_multi is", renamed);
        Assert.Equal(text, names.NamedBack(renamed));
    }

    [Fact]
    public void Each_division_starts_as_it_was_read_with_the_games_battlegroup()
    {
        List<Division> game = Game();
        var deck = new Battlegroup { Descriptor = "Descriptor_Deck_US", Name = "Spearhead", Cards = [] };
        game[0] = game[0] with { Battlegroup = deck };

        IReadOnlyList<Division> copies = DivisionCopies.Of(game, [game[0] with { ActivationPoints = 60, Battlegroup = null }]);

        Assert.Equal((60, deck), (copies[0].ActivationPoints, copies[0].Battlegroup));
        Assert.Same(game[1], copies[1]);
    }
}
