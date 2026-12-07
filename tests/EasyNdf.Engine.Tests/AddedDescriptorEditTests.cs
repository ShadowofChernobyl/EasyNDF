using System.Text.Json.Nodes;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// A descriptor an Add rule added is changed by the rules after it, as the file's own are: an Edit rule whose
/// conditions match it changes it too. The Add rule's text is written as typed where no rule changed it.
/// </summary>
public class AddedDescriptorEditTests
{
    private const string File = "export Effect_Stunned is TEffect\n(\n    Power = 1\n)\n";

    private static Rule Add(string text) =>
        new() { Name = "add", Kind = "Add", Params = new(new Dictionary<string, JsonNode?> { ["Text"] = text, ["Position"] = "end" }) };

    private static Rule SetPower(string value, string titleContains = "Effect_") => new()
    {
        Name = "edit",
        Kind = "Edit",
        Conditions = [new() { Operand = Conditions.DescriptorTitle, Operator = "Contains", Value = titleContains }],
        Actions = [new() { Target = "Power", Operator = "Set To [int, float, string, boolean]", Value = value }],
    };

    private static RunResult Run(params Rule?[] rules)
    {
        var engine = new NdfEngine();
        engine.Load(File);
        return engine.Run([.. rules], new RunOptions());
    }

    [Fact]
    public void An_edit_rule_after_an_add_rule_changes_the_added_descriptor_too()
    {
        string text = Run(Add("export Effect_NoFire is TEffect\n(\n    Power = 9\n)"), SetPower("5")).Text;

        Assert.DoesNotContain("Power = 9", text);
        Assert.DoesNotContain("Power = 1", text);
        Assert.Equal(2, text.Split("Power = 5").Length - 1);
    }

    [Fact]
    public void An_edit_rule_before_the_add_rule_does_not_change_it()
    {
        string text = Run(SetPower("5"), Add("export Effect_NoFire is TEffect\n(\n    Power = 9\n)")).Text;

        Assert.Contains("Power = 9", text);
    }

    [Fact]
    public void Only_the_changed_descriptor_of_an_add_rule_is_rewritten_and_its_comments_stay()
    {
        string added = "// two new effects\nexport Effect_A is TEffect\n(\n    Power = 7 // keep me\n)\nexport Other_B is TEffect\n(\n    Power = 8\n)";
        string text = Run(Add(added), SetPower("5", "Other_")).Text;

        Assert.Contains("// two new effects", text);
        Assert.Contains("Power = 7 // keep me", text);
        Assert.Contains("Power = 5", text);
        Assert.DoesNotContain("Power = 8", text);
    }

    [Fact]
    public void An_add_rule_no_later_rule_changes_is_written_as_typed()
    {
        string added = "export Other_B is TEffect\n(\n    Power =   8   // spaced as typed\n)";

        Assert.Contains(added, Run(Add(added), SetPower("5", "Effect_")).Text);
    }

    [Fact]
    public void A_remove_rule_after_an_add_rule_removes_the_added_descriptor()
    {
        var remove = new Rule { Name = "remove", Kind = "Remove", Conditions = [new() { Operand = Conditions.DescriptorTitle, Operator = "Is Equal To", Value = "Other_B" }] };
        string text = Run(Add("export Other_B is TEffect\n(\n    Power = 8\n)"), remove).Text;

        Assert.DoesNotContain("Other_B", text);
        Assert.Contains("Effect_Stunned", text);
    }
}
