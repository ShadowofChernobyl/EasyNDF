using System.Text.Json.Nodes;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Finding;
using EasyNdf.Engine;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>The Mods tab's search and filter: what they find in the mods' names, rules and what the rules hold.</summary>
public class RuleSearchTests
{
    private static JsonObject Rule(string name, string kind = "Edit", bool on = true, bool outOfGroup = false, JsonArray? conditions = null, JsonArray? actions = null, JsonObject? settings = null, JsonObject? armory = null)
    {
        var rule = new JsonObject { ["Name"] = name, ["Kind"] = kind, ["Conditions"] = conditions ?? [], ["Actions"] = actions ?? [], ["Params"] = settings ?? [], ["Enabled"] = on };
        if (outOfGroup) rule["OutOfGroup"] = true;
        if (armory is not null) rule["Armory"] = armory;
        return rule;
    }

    private static JsonObject Condition(string operand, string value, string typed = "") =>
        new() { ["Name"] = "", ["Operand"] = operand, ["Operator"] = "Contains", ["Value"] = value, ["ManualOverride"] = typed != "", ["CustomOperand"] = typed };

    private static JsonObject Action(string target, string value) => new() { ["Name"] = "", ["Target"] = target, ["Operator"] = "Multiply [int, float]", ["Value"] = value };

    /// <summary>Two mods. Alpha: a rule set of weapons with a group and a rule after it, one of pictures, and the Armory's divisions. Beta, off: one rule set.</summary>
    private static (Mod Alpha, Mod Beta) Mods() => (
        new Mod
        {
            Name = "Alpha",
            Presets =
            [
                new ModPreset
                {
                    Name = "Weapons (Ammunition.ndf)",
                    Rules =
                    [
                        Rule("Anti-Air", "Group"),
                        Rule("Raise the Range", conditions: [Condition("Descriptor Title", "Ammo_SAM_Radar_US")], actions: [Action("MaximumRangeGRU", "1.5")]),
                        Rule("Cheaper", on: false, actions: [Action("Price", "0.5")]),
                        Rule("Copy of the Missile", "Clone", outOfGroup: true, settings: new() { ["Source"] = "Ammo_A", ["NewName"] = "Ammo_\"Quoted\"", ["Seed"] = "radar" }),
                        Rule("Off With Its Group", "Group", on: false),
                        Rule("Left Out", "Scale", settings: new() { ["Target"] = "Speed", ["Op"] = "Multiply", ["Value"] = "2" }),
                    ],
                },
                new ModPreset { Name = "Pictures", AppliesTo = ["UI/Textures.ndf"], Rules = [Rule("Radar Icon", "File", settings: new() { ["Destination"] = "GameData/Assets/Radar_Icon.png", ["Stored"] = "12ab.png" })] },
                new ModPreset { Name = "Divisions", ArmoryPart = ArmoryPart.Divisions, Rules = [Rule("1st Division", "Group"), Rule("Adds the Radar", armory: new() { ["File"] = "DivisionRules.ndf" })] },
            ],
        },
        new Mod { Name = "Beta Radar", Presets = [new ModPreset { Name = "Speeds (TacticalUnits.ndf)", Rules = [Rule("Faster", actions: [Action("MaxSpeedInKmph", "1.2")])] }] });

    private static FoundRules Find(RuleQuery query, (Mod Alpha, Mod Beta) mods, bool withCounts = false, IEnumerable<FileEntry>? files = null, IEnumerable<ConflictedValue>? conflicts = null) =>
        new RuleSearcher().Prepare(query, [new ListedMod(mods.Alpha, IsOn: true, IsOpen: true), new ListedMod(mods.Beta, IsOn: false, IsOpen: false)], withCounts, files ?? [], conflicts ?? []).Run();

    private static string Names(FoundRules found, ModPreset ruleSet) =>
        found.In(ruleSet) is not FoundInRuleSet there ? "-" : there.Places is null ? "all" : string.Join(", ", there.Places.Select(place => (string?)ruleSet.Rules[place]!["Name"]));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_knows_each_rule_as_its_rule_set_has_it_put_away_or_in_use(bool putAway)
    {
        ModPreset weapons = Mods().Alpha.Presets[0];
        if (putAway) weapons.PackRules();
        RuleFacts facts = putAway ? RuleFacts.Of(weapons.PackedRules!) : RuleFacts.Read(weapons.RulesUtf8());

        Assert.Equal(["Anti-Air", "Raise the Range", "Cheaper", "Copy of the Missile", "Off With Its Group", "Left Out"], facts.Names);
        Assert.Equal(["Group", "Edit", "Edit", "Clone", "Group", "Scale"], facts.Kinds);
        // a rule in a group that is off is off
        Assert.Equal([true, true, false, true, false, false], facts.AreOn);
        // the third rule was marked out of the group above it
        Assert.Equal([-1, 0, 0, -1, -1, 4], facts.Headings);
        Assert.Equal(putAway, weapons.IsPacked);
    }

    [Fact]
    public void Words_find_rules_by_name_else_a_rule_set_by_its_name_else_a_mod_by_its_name()
    {
        (Mod Alpha, Mod Beta) mods = Mods();

        FoundRules radar = Find(new RuleQuery { Words = "RADAR" }, mods);
        Assert.Equal(["-", "Radar Icon", "Adds the Radar"], mods.Alpha.Presets.Select(ruleSet => Names(radar, ruleSet)));
        // nothing in Beta holds it but its own name: all of it shows, and none of its rules counts as picked out
        Assert.Equal("all", Names(radar, mods.Beta.Presets[0]));
        Assert.Equal((2, 2, 2), (radar.Rules, radar.RuleSets, radar.Mods));

        FoundRules pictures = Find(new RuleQuery { Words = "picture" }, mods);
        Assert.Equal("all", Names(pictures, mods.Alpha.Presets[1]));
        Assert.Null(pictures.In(mods.Beta));
        Assert.Equal((0, 1, 1), (pictures.Rules, pictures.RuleSets, pictures.Mods));

        // the Armory's own rule sets go by the names of its parts on screen: theirs find nothing
        Assert.Equal(0, Find(new RuleQuery { Words = "Divisions" }, mods).Mods);
    }

    [Fact]
    public void What_rules_hold_is_only_looked_in_when_asked_for()
    {
        (Mod Alpha, Mod Beta) mods = Mods();

        Assert.Equal(0, Find(new RuleQuery { Words = "maximumrange" }, mods).Rules);
        FoundRules found = Find(new RuleQuery { Words = "maximumrange", InContents = true }, mods);
        Assert.Equal("Raise the Range", Names(found, mods.Alpha.Presets[0]));
        // the whole name that holds the words, to show beside the rule
        Assert.Equal("MaximumRangeGRU", found.In(mods.Alpha.Presets[0])!.Holding[1]);
        Assert.Null(found.In(mods.Beta));
    }

    [Theory]
    [InlineData("Ammo_A", "Ammo_A")]                       // a setting
    [InlineData("ammo_\"quoted\"", "Ammo_\"Quoted\"")]     // quotation marks, which the text writes as two characters
    [InlineData("éclair", "Éclair")]                       // letters beyond English ones, in either case
    [InlineData("two lines", "two lines")]
    [InlineData("typed by hand", "Typed by Hand")]
    [InlineData("From The List", null)]                    // left in the dropdown under an operand typed by hand
    [InlineData("Contains", null)]                         // choices from fixed lists, and names of the format itself
    [InlineData("Multiply", null)]
    [InlineData("Operand", null)]
    [InlineData("the words of a comment", null)]
    public void It_finds_what_a_rule_is_about_and_not_how_it_is_written(string words, string? piece)
    {
        JsonArray rules =
        [
            Rule("One", "Clone", settings: new() { ["Source"] = "Ammo_A", ["NewName"] = "Ammo_\"Quoted\"", ["CommentText"] = "the words of a comment" }),
            Rule("Two", conditions: [Condition("From The List", "Éclair", typed: "Typed by Hand")], actions: [Action("Text", "of\ntwo lines")]),
        ];
        Dictionary<int, string> found = RuleContents.Holding(new ModPreset { Rules = rules }.RulesUtf8(), words);

        if (piece is null) Assert.Empty(found);
        else Assert.Equal(piece, Assert.Single(found).Value);
    }

    [Fact]
    public void Each_section_of_the_filter_leaves_rules_out_and_its_choices_add_up()
    {
        (Mod Alpha, Mod Beta) mods = Mods();
        string Shown(RuleQuery query) => string.Join(" | ", mods.Alpha.Presets.Concat(mods.Beta.Presets).Select(ruleSet => Names(Find(query, mods), ruleSet)));

        Assert.Equal("Copy of the Missile | Radar Icon | - | -", Shown(new RuleQuery { Kinds = new HashSet<string> { "Clone", "File" } }));
        Assert.Equal("Cheaper, Left Out | - | - | -", Shown(new RuleQuery { Switches = new HashSet<bool> { false } }));
        Assert.Equal("- | - | Adds the Radar | -", Shown(new RuleQuery { MadeInArmory = new HashSet<bool> { true } }));
        // a rule set's own files, the file a File rule writes, and the one an Armory rule is for
        Assert.Equal("Raise the Range, Cheaper, Copy of the Missile, Left Out | - | - | -", Shown(new RuleQuery { File = "ammunition" }));
        Assert.Equal("- | Radar Icon | - | -", Shown(new RuleQuery { File = "Icon.png" }));
        Assert.Equal("- | - | Adds the Radar | -", Shown(new RuleQuery { File = "DivisionRules" }));
        Assert.Equal("Raise the Range | - | - | -", Shown(new RuleQuery { File = "ammunition", Kinds = new HashSet<string> { "Edit" }, Switches = new HashSet<bool> { true } }));
        // a rule set found by its name shows the rules the filter lets through
        Assert.Equal("Cheaper | - | - | -", Shown(new RuleQuery { Words = "weapons", Kinds = new HashSet<string> { "Edit" }, Switches = new HashSet<bool> { false } }));
        Assert.Equal("- | - | - | Faster", Shown(new RuleQuery { Words = "beta", Kinds = new HashSet<string> { "Edit" } }));
    }

    [Fact]
    public void The_mods_looked_in_are_all_those_on_or_the_open_one()
    {
        (Mod Alpha, Mod Beta) mods = Mods();
        FoundRules on = Find(new RuleQuery { Scope = ModScope.On }, mods);
        Assert.Equal((true, false), (on.In(mods.Alpha) is not null, on.In(mods.Beta) is not null));
        Assert.Equal(0, Find(new RuleQuery { Words = "Faster", Scope = ModScope.Open }, mods).Rules);
        Assert.Equal(1, Find(new RuleQuery { Words = "Faster" }, mods).Rules);
    }

    [Fact]
    public void The_count_beside_a_choice_is_what_the_list_holds_with_it()
    {
        (Mod Alpha, Mod Beta) mods = Mods();
        var query = new RuleQuery { Kinds = new HashSet<string> { "Clone" }, Switches = new HashSet<bool> { true } };
        FilterCounts counts = Find(query, mods, withCounts: true).Counts!;

        foreach (string kind in new[] { "Edit", "Clone", "File", "Scale" })
            Assert.Equal(Find(query with { Kinds = new HashSet<string> { kind } }, mods).Rules, counts.Kinds.GetValueOrDefault(kind));
        foreach (bool isOn in new[] { true, false })
            Assert.Equal(Find(query with { Switches = new HashSet<bool> { isOn } }, mods).Rules, counts.Switches.GetValueOrDefault(isOn));
        foreach (ModScope scope in Enum.GetValues<ModScope>())
            Assert.Equal(Find(query with { Scope = scope }, mods).Rules, counts.Scopes.GetValueOrDefault(scope));
        // a group's heading is no rule, and has no type to choose
        Assert.False(counts.Kinds.ContainsKey("Group"));
    }

    [Fact]
    public void A_search_leaves_rules_put_away_and_sees_a_change_once_told()
    {
        (Mod Alpha, Mod Beta) mods = Mods();
        foreach (ModPreset ruleSet in mods.Alpha.Presets) ruleSet.PackRules();
        var searcher = new RuleSearcher();
        FoundRules Search(string words) => searcher.Prepare(new RuleQuery { Words = words, InContents = true }, [new ListedMod(mods.Alpha, true, true), new ListedMod(mods.Beta, false, false)], false, [], []).Run();

        Assert.Equal(1, Search("Price").Rules);
        Assert.All(mods.Alpha.Presets, ruleSet => Assert.True(ruleSet.IsPacked));

        JsonNode faster = mods.Beta.Presets[0].Rules[0]!;
        faster["Name"] = "Price of Speed";
        searcher.Changed(mods.Beta);
        Assert.Equal(2, Search("Price").Rules);
        // the same words again read nothing again
        Assert.Equal(0, searcher.Prepare(new RuleQuery { Words = "price", InContents = true }, [new ListedMod(mods.Alpha, true, true)], false, [], []).BytesToRead);
        searcher.LetGo();
        Assert.NotEqual(0, searcher.Prepare(new RuleQuery { Words = "price" }, [new ListedMod(mods.Alpha, true, true)], false, [], []).BytesToRead);
    }

    // ---- the last run ----

    private static RuleStats Ran(string name, int edits, string kind = "Edit", bool enabled = true) => new() { Name = name, Kind = kind, Enabled = enabled, Edits = edits };

    private static FileEntry File(string name, List<RuleStats> rules, List<RuleSource> sources, params RunWarning[] warnings) => new()
    {
        Name = name,
        LastRun = new RunRecord
        {
            Result = new RunResult { Stats = rules, Logs = [.. rules.Select(_ => new List<EditLogEntry>())], Warnings = [.. warnings] },
            Info = new LoadSummary(0, 0, 0, 0, 0, [], [], [], []), Milliseconds = 1, RuleSets = "", RuleSources = sources,
        },
    };

    [Fact]
    public void The_last_run_is_put_together_from_every_file_a_rule_ran_on()
    {
        (Mod Alpha, Mod Beta) mods = Mods();
        const string Weapons = "Weapons (Ammunition.ndf)";
        FileEntry[] files =
        [
            // the Armory's rules first, by their file; then the rule set, as it was at the run: Cheaper stood first in the group
            File("DivisionRules.ndf", [Ran("1st Division", 0, "Group"), Ran("Adds the Radar", 3)], [new RuleSource("Alpha", null, 0, 2)]),
            File("Ammunition.ndf",
                [Ran("Anti-Air", 0, "Group"), Ran("Cheaper", 0, enabled: false), Ran("Raise the Range", 0), Ran("Copy of the Missile", 1, "Clone")],
                [new RuleSource("Alpha", Weapons, 0, 4)], new RunWarning("Copy of the Missile", "Name taken")),
            File("AmmunitionMissiles.ndf",
                [Ran("Anti-Air", 0, "Group"), Ran("Raise the Range", 2), Ran("Cheaper", 0, enabled: false), Ran("Copy of the Missile", 0, "Clone"), Ran("Off With Its Group", 0, "Group"), Ran("Left Out", 0, "Scale")],
                [new RuleSource("Alpha", Weapons, 0, 6)]),
            // a File rule makes no edits: it adds its file
            File("Textures.ndf", [Ran("Radar Icon", 0, "File")], [new RuleSource("Alpha", "Pictures", 0, 1)]),
        ];
        var conflict = new ConflictedValue("Ammunition.ndf", "Ammo", "Range", false, [new ModChange("Alpha", "Copy of the Missile", 3, "1", "2"), new ModChange("Beta Radar", "Faster", 0, "2", "3")]);
        string Shown(RunOutcomes outcome) => string.Join(", ", mods.Alpha.Presets.Select(ruleSet => Names(Find(new RuleQuery { LastRun = outcome }, mods, files: files, conflicts: [conflict]), ruleSet)).Where(names => names != "-"));

        // changed in one file and nothing in the other: it changed something
        Assert.Equal("Raise the Range, Copy of the Missile, Radar Icon, Adds the Radar", Shown(RunOutcomes.Changed));
        Assert.Equal("Left Out", Shown(RunOutcomes.ChangedNothing));
        Assert.Equal("Copy of the Missile", Shown(RunOutcomes.ErrorsOrWarnings));
        Assert.Equal("Copy of the Missile", Shown(RunOutcomes.HasConflicts));
        Assert.Equal("", string.Join("", Find(new RuleQuery { LastRun = RunOutcomes.Changed }, mods).Rules == 0 ? "" : "found without a run"));
    }
}
