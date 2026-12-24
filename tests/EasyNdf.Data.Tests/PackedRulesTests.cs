using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Tests;

/// <summary>Rules written out, packed and compared by their fingerprints give what writing them out in one go gives.</summary>
public class PackedRulesTests
{
    /// <summary>A rule set with a text far longer than a piece, letters outside English, and a File rule.</summary>
    private static ModPreset RuleSet(string name, int rules = 50)
    {
        var list = new JsonArray();
        for (int i = 0; i < rules; i++)
        {
            JsonObject rule = RuleLoading.NewRule(i % 7 == 0 ? "File" : "Edit");
            rule["Name"] = "Règle 中 " + i;
            rule["Note"] = new string((char)('a' + i % 26), i * 997);
            list.Add(rule);
        }
        return new ModPreset { Name = name, Rules = list };
    }

    [Fact]
    public void Text_written_in_pieces_is_the_text_JSON_writes()
    {
        JsonArray rules = RuleSet("A").Rules;
        Assert.Equal(rules.ToJsonString(), JsonFiles.TextOf(rules));
        Assert.Equal(Encoding.UTF8.GetBytes(rules.ToJsonString()), JsonFiles.Utf8Of(rules));
        Assert.Equal("[]", JsonFiles.TextOf(new JsonArray()));
    }

    [Fact]
    public void Rules_have_the_same_fingerprint_in_use_put_away_and_copied()
    {
        ModPreset ruleSet = RuleSet("A");
        byte[] print = ruleSet.RulesPrint();
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(ruleSet.RulesText())), print);
        ModPreset copy = ruleSet.Copy(packed: true);
        Assert.Equal(print, copy.RulesPrint());
        ruleSet.PackRules();
        Assert.Equal(print, ruleSet.RulesPrint());
        // in use again
        ruleSet.Rules[0]!["Name"] = "Changed";
        Assert.NotEqual(print, ruleSet.RulesPrint());
        Assert.Equal(print, copy.RulesPrint());
    }

    [Fact]
    public void A_packed_copy_shares_the_rule_sets_given_and_packs_the_rest()
    {
        var mod = new Mod { Name = "WTO", Presets = [RuleSet("A"), RuleSet("B"), RuleSet("C")] };
        Mod first = mod.DeepCopy(packRules: true);
        mod.Presets[1].Rules.RemoveAt(0);
        Mod second = mod.DeepCopy(packRules: true, [first.Presets[0], null, first.Presets[2]]);
        Assert.Same(first.Presets[0].PackedRules, second.Presets[0].PackedRules);
        Assert.Same(first.Presets[2].PackedRules, second.Presets[2].PackedRules);
        Assert.Equal(["A", "B", "C"], second.Presets.Select(ruleSet => ruleSet.Name));
        Assert.Equal((50, 49), (first.Presets[1].RuleCount, second.Presets[1].RuleCount));
        Assert.Equal(mod.Presets.Select(ruleSet => ruleSet.RulesText()), second.Presets.Select(ruleSet => ruleSet.RulesText()));
        Assert.Equal(mod.Presets.Select(ruleSet => ruleSet.RulesText()), second.DeepCopy().Presets.Select(ruleSet => ruleSet.RulesText()));
        Assert.All(second.Presets, ruleSet => Assert.True(ruleSet.IsPacked));
    }

    [Fact]
    public void A_mod_file_of_many_rule_sets_is_read_in_order()
    {
        var mod = new Mod { Name = "WTO", Presets = [.. Enumerable.Range(0, 40).Select(i => RuleSet("Set " + i, i))] };
        Mod read = ModFiles.Read(Encoding.UTF8.GetBytes(ModFiles.StoredText(mod)), "WTO.mod.json")[0];
        Assert.Equal(ModFiles.StoredText(mod), ModFiles.StoredText(read));
    }

    [Fact]
    public void The_files_a_mod_wants_are_the_same_from_its_packed_copy_as_from_its_text()
    {
        const string stored = "0123456789abcdef0123456789abcdef.png";
        JsonObject File(string destination, string name)
        {
            JsonObject rule = RuleLoading.NewRule("File");
            rule["Params"]!["Destination"] = destination;
            rule["Params"]!["Stored"] = name;
            return rule;
        }
        JsonObject nested = RuleLoading.NewRule("Group");
        nested["Inside"] = new JsonArray(File(@"GameData\Nested é.PNG", stored));
        nested["Kind2"] = new JsonArray(@"C:\Users\A\Pictures\Tank ""1"".png", @"C:\Users\A\Pictures\Tank é.PNG", @"C:\Other\No.png", ".png", @"D:\X\Armory Pictures\Model.fbx");
        var mod = new Mod
        {
            Name = "WTO",
            Presets =
            [
                new ModPreset { Name = @"C:\Data\Pictures\Named.png", Rules = new JsonArray(File(@"GameData\A.png", stored), nested, File(@"..\Out.png", stored), File(@"GameData\B.png", "not stored")) },
                // a later rule for the same place wins
                new ModPreset { Name = "Second", Rules = new JsonArray(File(@"gamedata\a.png", "fedcba9876543210fedcba9876543210.png")) },
            ],
        };
        Dictionary<string, string> fromText = ModFileViews.WantedIn(ModFiles.StoredText(mod));
        Mod copy = mod.DeepCopy(packRules: true);
        Assert.Equal(fromText.OrderBy(pair => pair.Key), ModFileViews.WantedIn(copy).OrderBy(pair => pair.Key));
        Assert.Equal(5, fromText.Count);
        Assert.All(copy.Presets, ruleSet => Assert.True(ruleSet.IsPacked));
    }

    [Fact]
    public void Rules_only_read_serve_packed_again_and_changed_ones_do_not()
    {
        ModPreset ruleSet = RuleSet("A");
        ruleSet.PackRules();
        PackedBytes first = ruleSet.PackedRules!;
        _ = ruleSet.Rules[3]!["Name"];
        Assert.False(ruleSet.IsPacked);
        ruleSet.PackRules();
        Assert.Same(first, ruleSet.PackedRules);
        ruleSet.Rules[3]!["Name"] = "Changed";
        string text = ruleSet.RulesText();
        ruleSet.PackRules();
        Assert.NotSame(first, ruleSet.PackedRules);
        Assert.Equal(text, ruleSet.RulesText());
        ruleSet.Rules = [];
        ruleSet.PackRules();
        Assert.Equal("[]", ruleSet.RulesText());
    }

    [Fact]
    public void A_copy_of_rules_put_away_is_changed_without_the_first()
    {
        var mod = new Mod { Name = "WTO", Presets = [RuleSet("A"), RuleSet("B")] };
        mod.Presets[0].PackRules();
        string before = ModFiles.StoredText(mod);
        Mod copy = mod.DeepCopy();
        Assert.True(copy.Presets[0].IsPacked);
        Assert.Equal((mod.Presets[0].RuleCount, mod.Presets[0].RuleCountWithoutGroups), (copy.Presets[0].RuleCount, copy.Presets[0].RuleCountWithoutGroups));
        foreach (ModPreset ruleSet in copy.Presets) ruleSet.Rules[0]!["Name"] = "Changed";
        Assert.NotEqual(before, ModFiles.StoredText(copy));
        Assert.Equal(before, ModFiles.StoredText(mod));
        // writing a mod out leaves its rules put away
        Assert.True(mod.Presets[0].IsPacked);
        Assert.False(mod.Presets[1].IsPacked);
    }

    [Fact]
    public void What_is_worked_out_from_rules_is_kept_only_while_they_are_put_away()
    {
        ModPreset ruleSet = RuleSet("A");
        object names = new();
        int read = 0;
        string First() => ruleSet.FromRules(names, rules => { read++; return (string)rules[0]!["Name"]!; });
        Assert.Equal((First(), 1), ("Règle 中 0", read));
        First();
        Assert.Equal(2, read);
        ruleSet.PackRules();
        First();
        First();
        Assert.Equal(3, read);
        Assert.True(ruleSet.IsPacked);
        ruleSet.Rules[0]!["Name"] = "Changed";
        Assert.Equal("Changed", First());
        ruleSet.PackRules();
        Assert.Equal("Changed", First());
        Assert.Equal("Changed", ruleSet.Copy(packed: false).FromRules(names, rules => (string)rules[0]!["Name"]!));
    }

    [Fact]
    public void Files_of_rule_sets_taken_one_by_one_are_those_of_all_together()
    {
        var random = new Random(7);
        for (int round = 0; round < 300; round++)
        {
            List<JsonArray> sets = [.. Enumerable.Range(0, 4).Select(_ => new JsonArray([.. Enumerable.Range(0, random.Next(6)).Select(_ =>
            {
                JsonObject rule = RuleLoading.NewRule(random.Next(4) == 0 ? "Group" : "File");
                rule["Enabled"] = random.Next(4) > 0;
                if (random.Next(5) == 0) rule["OutOfGroup"] = true;
                if ((string?)rule["Kind"] == "File") (rule["Params"]!["Destination"], rule["Params"]!["Stored"]) = ("GameData/" + "aAbB\\/"[random.Next(6)] + random.Next(3), "f" + random.Next(100));
                return (JsonNode?)rule;
            })]))];
            // as one list, a group going on into the next set
            List<FileAndTextRules.CarriedFile> together = FileAndTextRules.FilesOf(sets.SelectMany(set => set));
            bool on = true;
            var oneByOne = new List<FileAndTextRules.CarriedFile>();
            foreach (JsonArray set in sets) oneByOne.AddRange(DivisionExtras.RulesThatAreOn(set, on, out on).Select(FileAndTextRules.CarriedFileOf).OfType<FileAndTextRules.CarriedFile>());
            Assert.Equal(together, FileAndTextRules.LastOfEachPlace(oneByOne));
            // each judged on its own
            Assert.Equal(FileAndTextRules.FilesOf(FileAndTextRules.EachInItsOwnRuleSet(sets)),
                FileAndTextRules.LastOfEachPlace(sets.SelectMany(set => FileAndTextRules.FilesOf(FileAndTextRules.EachInItsOwnRuleSet([set])))));
        }
    }

    [Fact]
    public void Rules_put_away_as_a_copy_has_them_come_back_the_same()
    {
        var mod = new Mod { Name = "Two", Presets = [new ModPreset { Name = "A", Rules = [new JsonObject { ["Name"] = "é", ["Kind"] = "Edit" }, new JsonObject { ["Kind"] = "Group" }] }] };
        string before = ModFiles.StoredText(mod);
        mod.Presets[0].PackRulesAs(mod.DeepCopy(packRules: true).Presets[0]);
        Assert.True(mod.Presets[0].IsPacked);
        Assert.Equal((2, 1), (mod.Presets[0].RuleCount, mod.Presets[0].RuleCountWithoutGroups));
        Assert.Equal(before, ModFiles.StoredText(mod));
        // changed afterwards, it is its own
        mod.Presets[0].Rules.Add(new JsonObject { ["Name"] = "New" });
        mod.Presets[0].PackRules();
        Assert.Equal(3, mod.Presets[0].Rules.Count);
    }
}
