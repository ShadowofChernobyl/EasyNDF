using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// Steel Division 2 writes some list items in brackets of their own, "( TPositionModuleDescriptor ( ... ) ),": a rule
/// that changes the list or anything in it keeps those brackets with their item, so the file still reads back.
/// </summary>
public class BracketedListItemTests
{
    private static readonly string Unit = """
        export Descriptor_ShowRoomUnit_Tank is TEntityDescriptor
        (
            Modules = [
                // Position
                (
                    TPositionModuleDescriptor
                    (
                        StickToGround = True
                    )
                ),

                // ApparenceModel
                    TApparenceModelModuleDescriptor
                    (
                        Depiction = ~/Gfx_Tank
                    )
                    ,
                (
                    ~/LinkTeamModuleDescriptor
                )
            ]
        )

        """.ReplaceLineEndings("\n");

    private static RunResult Run(RuleAction action)
    {
        var rule = new Rule
        {
            Name = "test",
            Kind = "Edit",
            LogicGate = "All",
            Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Is Equal To", Value = "Descriptor_ShowRoomUnit_Tank" }],
            Actions = [action],
        };
        var engine = new NdfEngine();
        engine.Load(Unit);
        RunResult result = engine.Run([rule], new RunOptions());
        Assert.Equal("", result.ParseError);
        Assert.Equal(1, result.Edits);
        new NdfEngine().Load(result.Text!); // reads back
        return result;
    }

    [Fact]
    public void A_change_inside_the_list_keeps_each_items_brackets_where_they_were()
    {
        RunResult result = Run(new RuleAction { Target = "Depiction", Operator = "Set To [int, float, string, boolean]", Value = "~/Gfx_EZ_Tank" });

        Assert.Equal(Unit.Replace("~/Gfx_Tank", "~/Gfx_EZ_Tank", StringComparison.Ordinal), result.Text);
    }

    [Fact]
    public void An_item_added_after_a_bracketed_last_item_gets_its_comma_after_the_brackets()
    {
        RunResult result = Run(new RuleAction { Target = "Modules", Operator = "Insert [array]", Value = "LastIndex: ~/EffectApplierModuleSelector" });

        Assert.Contains("~/LinkTeamModuleDescriptor\n        ),", result.Text, StringComparison.Ordinal);
        Assert.Contains("~/EffectApplierModuleSelector", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bracketed_item_taken_out_takes_its_brackets_with_it()
    {
        RunResult result = Run(new RuleAction { Target = "Modules", Operator = "Remove [array]", Value = "~/LinkTeamModuleDescriptor" });

        Assert.DoesNotContain("LinkTeam", result.Text, StringComparison.Ordinal);
        Assert.Equal(Unit.Count(ch => ch == '(') - 1, result.Text!.Count(ch => ch == '('));
        Assert.Equal(Unit.Count(ch => ch == ')') - 1, result.Text.Count(ch => ch == ')'));
    }
}
