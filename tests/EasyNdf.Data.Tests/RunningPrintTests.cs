using System.Text.Json.Nodes;

namespace EasyNdf.Data.Tests;

public sealed class RunningPrintTests
{
    [Fact]
    public void The_same_values_give_the_same_print_and_any_change_another()
    {
        static string Print(params object[] values)
        {
            using var print = new RunningPrint();
            foreach (object value in values)
                if (value is JsonNode node) print.Add(node);
                else print.Add((string)value);
            return print.Finish();
        }
        JsonNode Rule(int cost) => new JsonObject { ["Name"] = "é \"x\"", ["Value"] = cost, ["List"] = new JsonArray(1, "a", null) };
        Assert.Equal(Print("a", Rule(1), Rule(2)), Print("a", Rule(1), JsonNode.Parse(Rule(2).ToJsonString())!));
        string[] others = [Print("a", Rule(1), Rule(3)), Print("a", Rule(2), Rule(1)), Print("a", Rule(1)), Print("b", Rule(1), Rule(2)), Print(Rule(1), Rule(2))];
        Assert.DoesNotContain(Print("a", Rule(1), Rule(2)), others);
        Assert.Equal(others.Length, others.Distinct().Count());
    }
}
