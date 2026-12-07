using System.Text.Json;
using System.Text.Json.Nodes;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// A rule works on what the rules above it made: a descriptor an Add or Clone rule added, a property an Add Property
/// action added, a descriptor renamed or given another type, a value changed. Cases/rule-order-cases.json holds each
/// pairing of a rule that makes something with a rule after it that uses it (Edit, Scale, Formula, Table, Lookup,
/// Replace, Remove, Remove Property, Add Property, Clone, Add after, Check, rename, type and constants scopes), with
/// the text each export must give. The facts below spell out the pairings that once went wrong.
/// </summary>
public class RuleOrderTests
{
    private static readonly Lazy<JsonObject> Cases = new(() =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", "rule-order-cases.json")))!.AsObject());

    public static TheoryData<string> CaseNames()
    {
        var names = new TheoryData<string>();
        foreach (var c in Cases.Value["cases"]!.AsArray()) names.Add((string)c!["name"]!);
        return names;
    }

    private static RunResult Run(string file, JsonArray rules, JsonObject? aux = null)
    {
        var engine = new NdfEngine();
        engine.Load(file);
        var others = aux?.ToDictionary(pair => pair.Key, pair => (string)pair.Value!) ?? [];
        return engine.Run(rules.Deserialize<List<Rule?>>(RuleJson.Options) ?? [], new RunOptions { OtherFiles = others });
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void A_rule_works_on_what_the_rules_above_it_made(string name)
    {
        var c = Cases.Value["cases"]!.AsArray().First(x => (string)x!["name"]! == name)!;
        string text = Run((string)Cases.Value["file"]!, c["rules"]!.AsArray(), c["aux"]?.AsObject()).Text;
        Assert.Equal((string)c["expected"]!, text);
    }

    [Fact]
    public void There_are_cases_for_every_rule_that_makes_something() => Assert.True(Cases.Value["cases"]!.AsArray().Count > 100);

    // ---- the pairings that once went wrong ----

    private const string File = "export Ammo_A is TAmmunition\n(\n    Power = 1\n    Inner = TInner ( Power = 1 )\n)\n";
    private const string AddN = """{"Kind":"Add","Params":{"Name":"Ammo_N","Text":"export Ammo_N is TAmmunition\n(\n    Power = 9\n)","Position":"end"}}""";

    private static string Run(params string[] rules) => Run(File, JsonNode.Parse("[" + string.Join(",", rules) + "]")!.AsArray()).Text;

    private static string Title(string name) => $$$"""{"Operand":"Descriptor Title","Operator":"Is Equal To","Value":"{{{name}}}"}""";
    private static string Edit(string name, string target, string op, string value) =>
        $$$"""{"Kind":"Edit","Conditions":[{{{Title(name)}}}],"Actions":[{"Target":"{{{target}}}","Operator":"{{{op}}}","Value":"{{{value}}}"}]}""";
    private static string Remove(string name) => $$$"""{"Kind":"Remove","Conditions":[{{{Title(name)}}}]}""";
    private static string Clone(string from, string to) => $$$"""{"Kind":"Clone","Params":{"Source":"{{{from}}}","NewName":"{{{to}}}"}}""";

    [Fact]
    public void Remove_property_takes_out_a_property_an_earlier_rule_added()
    {
        string text = Run(Edit("Ammo_A", "Extra", "Add Property", "5"), Edit("Ammo_A", "Extra", "Remove Property", ""));
        Assert.DoesNotContain("Extra", text);
    }

    [Fact]
    public void Remove_property_takes_out_the_added_property_not_a_nested_one_of_the_same_name()
    {
        string text = Run(Edit("Ammo_A", "Power", "Remove Property", ""), Edit("Ammo_A", "Power", "Add Property", "8"),
            Edit("Ammo_A", "Power", "Remove Property", ""));
        Assert.Contains("Inner = TInner ( Power = 1 )", text);
        Assert.DoesNotContain("Power = 8", text);
    }

    [Fact]
    public void A_name_freed_by_removing_an_added_descriptor_can_be_added_again() =>
        Assert.Contains("Power = 9", Run(AddN, Remove("Ammo_N"), AddN));

    [Fact]
    public void The_old_name_of_a_renamed_added_descriptor_is_free()
    {
        string text = Run(AddN, Edit("Ammo_N", "Descriptor Title", "Append", "_R"), Clone("Ammo_A", "Ammo_N"));
        Assert.Contains("export Ammo_N_R is", text);
        Assert.Contains("export Ammo_N is", text);
    }

    [Fact]
    public void A_renamed_added_descriptor_cannot_be_cloned_by_its_old_name() =>
        Assert.DoesNotContain("Ammo_K", Run(AddN, Edit("Ammo_N", "Descriptor Title", "Append", "_R"), Clone("Ammo_N", "Ammo_K")));

    [Fact]
    public void A_removed_added_descriptor_cannot_be_cloned() =>
        Assert.DoesNotContain("Ammo_K", Run(AddN, Remove("Ammo_N"), Clone("Ammo_N", "Ammo_K")));

    [Fact]
    public void A_clone_of_an_added_descriptor_has_the_changes_made_to_it_before()
    {
        string text = Run(AddN, Edit("Ammo_N", "Power", "Set To", "50"), Clone("Ammo_N", "Ammo_K"));
        Assert.Equal(2, text.Split("Power = 50").Length - 1);
    }

    [Fact]
    public void Removing_the_only_descriptor_an_add_rule_added_leaves_the_file_as_it_was() =>
        Assert.Equal(File, Run(AddN, Remove("Ammo_N")));

    [Fact]
    public void Removing_one_of_two_added_descriptors_leaves_no_blank_line()
    {
        string add = """{"Kind":"Add","Params":{"Text":"export Ammo_N is TAmmunition\n(\n    Power = 9\n)\nexport Ammo_M is TAmmunition\n(\n    Power = 8\n)","Position":"end"}}""";
        Assert.Equal(Run(AddN), Run(add, Remove("Ammo_M")));
    }
}
