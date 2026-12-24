using System.Text.Json.Nodes;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

public sealed class LongValueTests
{
    [Theory]
    [InlineData("[\n  \"é\\u0041\" /* // */ ~/Unit_1, \t<&'>]")]
    [InlineData("\ud83d\ude00 ends")]
    [InlineData("{Name}, 12.50 ")]
    public void A_very_long_value_reaches_the_engine_as_a_short_one_does(string piece)
    {
        string value = string.Concat(Enumerable.Repeat(piece, 3_000));
        Assert.True(value.Length > 20_000);
        JsonArray rules = new(
            new JsonObject { ["Name"] = "One", ["Actions"] = new JsonArray(new JsonObject { ["Target"] = "A", ["Value"] = "short" }, new JsonObject { ["Target"] = "UnitRuleList", ["Value"] = value, ["Operator"] = "Set To" }) },
            new JsonObject { ["Kind"] = "Group", ["Name"] = "Two" },
            new JsonObject { ["Name"] = "Three", ["Actions"] = new JsonArray(new JsonObject { ["Value"] = 12 }, new JsonObject { ["Value"] = value + "." }) });
        string before = rules.ToJsonString();

        List<Rule?> read = RuleLoading.LoadForEngine(rules);
        // from the same rules as a mod file has them, read whole
        List<Rule?> whole = System.Text.Json.JsonSerializer.Deserialize<List<Rule?>>(RuleLoading.LoadRules(JsonNode.Parse(before)), RuleJson.Options)!;

        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(whole, RuleJson.Options), System.Text.Json.JsonSerializer.Serialize(read, RuleJson.Options));
        Assert.Equal(value, read[0]!.Actions![1]!.Value);
        Assert.Equal("12", read[2]!.Actions![0]!.Value);
        // the rules given are left as they are
        Assert.Equal(before, rules.ToJsonString());
    }
}
