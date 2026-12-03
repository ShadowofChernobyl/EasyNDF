using System.Text.Json.Nodes;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// Add's "Only add when" and Clone's "Copy": an Add rule can wait for a descriptor that passes its conditions, or for
/// none to pass; a Clone rule can copy each descriptor that passes, named by a pattern. Rules without the choice run
/// as before.
/// </summary>
public class AddCloneConditionTests
{
    private const string File =
        "export Effect_Stunned is TEffect\n(\n    Power = 1\n)\n" +
        "export Effect_Pinned is TEffect\n(\n    Power = 2\n)\n" +
        "export Other_Thing is TOther\n(\n    Power = 3\n)\n";

    private const string Added = "export Effect_NoFire is TEffect\n(\n    Power = 9\n)";

    private static Condition Title(string op, string value) => new() { Operand = Conditions.DescriptorTitle, Operator = op, Value = value };

    private static string Run(Rule rule)
    {
        var engine = new NdfEngine();
        engine.Load(File);
        return engine.Run([rule], new RunOptions()).Text;
    }

    private static Rule Add(string? when, params Condition[] conditions)
    {
        var p = new Dictionary<string, JsonNode?> { ["Name"] = "Effect_NoFire", ["Text"] = Added, ["Position"] = "end" };
        if (when is not null) p["When"] = when;
        return new Rule { Name = "add", Kind = "Add", Params = new(p), Conditions = [.. conditions] };
    }

    private static Rule Clone(Dictionary<string, JsonNode?> p, params Condition[] conditions) =>
        new() { Name = "clone", Kind = "Clone", Params = new(p), Conditions = [.. conditions] };

    [Fact]
    public void An_add_rule_without_the_choice_adds_whatever_its_conditions_say()
    {
        // rules made before the choice may carry conditions; they were never looked at, and still are not
        Assert.Contains("Effect_NoFire", Run(Add(null, Title("Is Equal To", "Nothing_Here"))));
    }

    [Fact]
    public void Only_when_a_descriptor_passes_adds_when_one_does_and_not_otherwise()
    {
        Assert.Contains("Effect_NoFire", Run(Add("pass", Title("Is Equal To", "Effect_Stunned"))));
        Assert.DoesNotContain("Effect_NoFire", Run(Add("pass", Title("Is Equal To", "Nothing_Here"))));
    }

    [Fact]
    public void Only_when_none_passes_adds_when_none_does_and_not_otherwise()
    {
        Assert.Contains("Effect_NoFire", Run(Add("none", Title("Is Equal To", "Nothing_Here"))));
        Assert.DoesNotContain("Effect_NoFire", Run(Add("none", Title("Is Equal To", "Effect_Stunned"))));
    }

    [Fact]
    public void Only_add_when_without_conditions_adds_nothing()
    {
        Assert.DoesNotContain("Effect_NoFire", Run(Add("pass")));
    }

    [Fact]
    public void A_clone_rule_without_the_choice_copies_the_one_descriptor_named()
    {
        string text = Run(Clone(new() { ["Source"] = "Effect_Stunned", ["NewName"] = "Effect_Copy", ["NewIds"] = true }));
        Assert.Contains("Effect_Copy is TEffect", text);
    }

    [Fact]
    public void Each_descriptor_that_passes_is_copied_with_its_title_in_the_new_name()
    {
        string text = Run(Clone(new() { ["CopyMode"] = "each", ["NewName"] = "{Title}_CMD", ["NewIds"] = true }, Title("Starts With", "Effect_")));
        Assert.Contains("Effect_Stunned_CMD is TEffect", text);
        Assert.Contains("Effect_Pinned_CMD is TEffect", text);
        Assert.DoesNotContain("Other_Thing_CMD", text);
        // each copy sits right after its source
        Assert.True(text.IndexOf("Effect_Stunned_CMD", StringComparison.Ordinal) < text.IndexOf("export Effect_Pinned ", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_descriptor_that_passes_with_no_title_in_the_name_makes_only_the_first_copy()
    {
        string text = Run(Clone(new() { ["CopyMode"] = "each", ["NewName"] = "Effect_Same", ["NewIds"] = true }, Title("Starts With", "Effect_")));
        Assert.Equal(1, text.Split("Effect_Same is").Length - 1);
    }

    [Fact]
    public void Each_descriptor_that_passes_without_conditions_copies_nothing()
    {
        string text = Run(Clone(new() { ["CopyMode"] = "each", ["NewName"] = "{Title}_CMD", ["NewIds"] = true }));
        Assert.DoesNotContain("_CMD", text);
    }
}

/// <summary>A group ends before a rule marked out of it: that rule, and those after it, run whatever the group's switch or conditions say.</summary>
public class GroupEndTests
{
    private const string File = "export A is T\n(\n    Power = 1\n)\n";

    private static string Run(bool markedOut)
    {
        var engine = new NdfEngine();
        engine.Load(File);
        var after = new Rule
        {
            Name = "after", Kind = "Edit", LogicGate = "All", OutOfGroup = markedOut,
            Actions = [new RuleAction { Target = "Power", Operator = "Set To [int, float, string, boolean]", Value = "5" }],
        };
        return engine.Run([new Rule { Name = "group", Kind = "Group", Enabled = false }, after], new RunOptions()).Text;
    }

    [Fact]
    public void A_rule_under_a_group_that_is_off_does_not_run() => Assert.Contains("Power = 1", Run(markedOut: false));

    [Fact]
    public void A_rule_below_the_groups_box_runs_though_the_group_is_off() => Assert.Contains("Power = 5", Run(markedOut: true));
}
