using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// A value that is a sum starting with a list, as a vehicle depiction's Actions (MAP[...] + DepictionAction_X): adding to
/// it and taking from it edit that list, and the rest of the sum stays. Made-up text laid out as the game's file.
/// </summary>
public class SumListTests
{
    private static readonly string Depictions = """
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'Jeep'
            Operators = 
            [
                Op_Jeep_Weapon1,
            ]
            Actions = MAP[
                        ( "weapon_effet_tag1", Weapon_Gun ),
                    ]
                    + DepictionAction_Stress_And_Wrecked
                    + DepictionAction_MovementFX_Wheeled
        )
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'Truck'
            Actions = MAP[
                        ( "weapon_effet_tag1", Weapon_Gun ),
                    ]
                    + DepictionAction_Stress_And_Wrecked
        )

        """.ReplaceLineEndings("\n");

    private static RunResult Run(params RuleAction[] actions)
    {
        var rule = new Rule
        {
            Name = "test",
            Kind = "Edit",
            LogicGate = "All",
            Params = new() { ["Scope"] = "type", ["ScopeType"] = "TacticVehicleDepictionRegistration" },
            Conditions = [new Condition { Operand = "BlackHoleKey", Operator = "Is Equal To", Value = "'Jeep'" }],
            Actions = [.. actions],
        };
        var engine = new NdfEngine();
        engine.Load(Depictions);
        RunResult result = engine.Run([rule], new RunOptions());
        Assert.Equal("", result.ParseError);
        return result;
    }

    private static string Jeep(string text) => text[..text.IndexOf("'Truck'", StringComparison.Ordinal)];

    [Fact]
    public void An_entry_is_added_to_the_list_a_sum_starts_with()
    {
        RunResult result = Run(new RuleAction { Target = "Actions", Operator = "Insert [array]", Value = "LastIndex: (\"weapon_effet_tag3\", Weapon_MG)" });

        string jeep = Jeep(result.Text!);
        Assert.Contains("(\"weapon_effet_tag3\", Weapon_MG),\n            ]", jeep, StringComparison.Ordinal);
        Assert.Contains("+ DepictionAction_MovementFX_Wheeled", jeep, StringComparison.Ordinal);
        Assert.DoesNotContain("Weapon_MG", result.Text![jeep.Length..], StringComparison.Ordinal);
        Assert.Equal(1, result.Edits);
    }

    [Fact]
    public void A_plain_list_beside_it_is_added_to_as_before()
    {
        RunResult result = Run(new RuleAction { Target = "Operators", Operator = "Insert [array]", Value = "LastIndex: Op_Jeep_Weapon3" });

        Assert.Contains("Op_Jeep_Weapon1,\n        Op_Jeep_Weapon3,", Jeep(result.Text!), StringComparison.Ordinal);
    }
}
