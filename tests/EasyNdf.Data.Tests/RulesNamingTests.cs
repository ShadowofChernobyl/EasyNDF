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
}
