using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// Steel Division 2 keeps each unit's weapon effects and turret operators in lists of their own (Weapons_X is MAP [...],
/// Operators_X is [...]): a rule adds to one by its name and leaves the others. Made-up text laid out as the game's files.
/// </summary>
public class SteelDivisionDepictionListTests
{
    private static readonly string Lists = """
        Operators_Tank is [
            DepictionOperatorNode_Reset_Generic,
            TCosmeticTurretOperatorDesc
            (
                OperatorId = 'tourelle1'
                ZAxisNode  = 'Tourelle_01'
            ),
        ]

        Weapons_Tank is MAP
        [
            ( [ 'weapon_effet_tag1', 'tir', '1' ], Weapon_Tank_weapon1_slot1 ),
        ]

        Weapons_Jeep is MAP
        [
            ( [ 'weapon_effet_tag1', 'tir', '1' ], Weapon_Jeep_weapon1_slot1 ),
        ]

        """.ReplaceLineEndings("\n");

    private static RunResult Run(string target, string value)
    {
        var rule = new Rule
        {
            Name = "test",
            Kind = "Edit",
            LogicGate = "All",
            Params = new() { ["Scope"] = "constants" },
            Actions = [new RuleAction { Target = target, Operator = "Insert [array]", Value = value }],
        };
        var engine = new NdfEngine();
        engine.Load(Lists);
        RunResult result = engine.Run([rule], new RunOptions());
        Assert.Equal("", result.ParseError);
        return result;
    }

    [Fact]
    public void A_weapon_effect_is_added_to_one_units_list()
    {
        RunResult result = Run("Weapons_Tank", "LastIndex: ( [ 'weapon_effet_tag2', 'tir_c', '1' ], Weapon_EZ_Tank_weapon2 )");

        Assert.Equal(1, result.Edits);
        string tank = result.Text[result.Text.IndexOf("Weapons_Tank", StringComparison.Ordinal)..result.Text.IndexOf("Weapons_Jeep", StringComparison.Ordinal)];
        Assert.Contains("'weapon_effet_tag2'", tank);
        Assert.DoesNotContain("weapon_effet_tag2", result.Text[result.Text.IndexOf("Weapons_Jeep", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void A_turret_operator_is_added_to_a_units_operators()
    {
        RunResult result = Run("Operators_Tank", "LastIndex: TCosmeticTurretOperatorDesc\n(\n    OperatorId = 'tourelle2'\n    ZAxisNode = 'Tourelle_02'\n)");

        Assert.Equal(1, result.Edits);
        Assert.Contains("OperatorId = 'tourelle2'", result.Text);
    }
}
