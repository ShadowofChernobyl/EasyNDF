using System.Text.Json.Nodes;

namespace EasyNdf.Data.Tests;

public sealed class RulesNamingTests
{
    [Fact]
    public void Each_name_gives_the_rule_that_going_through_them_one_by_one_gives()
    {
        string[] pieces = ["Ammo_X", "Ammo_X_HE", "X_HE", "Unit_é", "aaa", "aa", " ", "\"", "Descriptor_1", "_"];
        string[] names = ["Ammo_X", "Ammo_X_HE", "X_HE", "aa", "aaa", "Descriptor_1", "Descriptor_12", "Nowhere"];
        var random = new Random(20261223);
        for (int round = 0; round < 300; round++)
        {
            var mod = new Mod { Name = "Names" };
            for (int set = 0; set < 4; set++)
            {
                JsonArray rules = [];
                for (int rule = 0; rule < random.Next(5); rule++)
                {
                    string text = string.Concat(Enumerable.Range(0, random.Next(4)).Select(_ => pieces[random.Next(pieces.Length)]));
                    var made = new JsonObject { ["Name"] = "Rule " + rule, ["Kind"] = random.Next(5) == 0 ? "Group" : "Add", ["Params"] = new JsonObject { ["Text"] = text } };
                    if (random.Next(3) > 0) made["Enabled"] = random.Next(4) > 0;
                    rules.Add(random.Next(12) == 0 ? null : made);
                }
                mod.Presets.Add(new ModPreset { Name = "Set " + set, Rules = rules });
                if (random.Next(2) == 0) mod.Presets[^1].PackRules();
            }
            Dictionary<string, JsonNode> found = RulesNaming.LastWith(mod, names);
            foreach (string name in names)
                Assert.Same(mod.Presets.SelectMany(preset => preset.Rules).LastOrDefault(rule => (string?)rule?["Kind"] != "Group" && rule?["Enabled"]?.GetValue<bool>() != false
                    && rule?.ToJsonString().Contains(name, StringComparison.Ordinal) == true), found.GetValueOrDefault(name));
        }
    }

    [Theory]
    [InlineData("unnamed Look( BlackHoleKey = 'V44X_US' )", true)]
    [InlineData("V44X_US", true)]
    [InlineData("V44X_US_2 V44X_US", true)]
    // a part of a longer name is another name
    [InlineData("unnamed Look( BlackHoleKey = 'V44X_US_2' )", false)]
    [InlineData("EZ_V44X_US", false)]
    [InlineData("", false)]
    public void A_rule_names_only_what_stands_in_it_as_a_word(string text, bool names)
    {
        Assert.Equal(names, RulesNaming.Names(new JsonObject { ["Name"] = "Rule", ["Params"] = new JsonObject { ["NdfText"] = text } }, "V44X_US"));
        Assert.Equal(names, RulesNaming.Names(new JsonObject { ["Conditions"] = new JsonArray(null, new JsonObject { ["Value"] = text, ["Number"] = 3 }) }, "V44X_US"));
    }
}
