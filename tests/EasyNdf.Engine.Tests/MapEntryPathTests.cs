using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// A path part in square brackets reaches one entry of a list: a MAP entry by its key, or an object by a value it holds.
/// Steel Division 2 keeps every division's units in one MAP of DivisionRules.ndf, keyed by the division, so a change to
/// one division's units must reach that entry only. Made-up text laid out as the game's file.
/// </summary>
public class MapEntryPathTests
{
    private static readonly string DivisionRules = """
        private DivisionRules is TDeckDivisionRules
        (
            DivisionRules = MAP
            [
                (
                    ~/Descriptor_Deck_Division_Alpha_multi,
                    TDeckDivisionRule
                    (
                        UnitRuleList =
                        [
                            TDeckUniteRule
                            (
                                UnitDescriptor = ~/Descriptor_Unit_Tank
                                MaxPackNumber = 2
                                NumberOfUnitInPackByPhase = [4, 8, 0]
                            ),
                            TDeckUniteRule
                            (
                                UnitDescriptor = ~/Descriptor_Unit_Squad
                                MaxPackNumber = 3
                                NumberOfUnitInPackByPhase = [6, 12, 0]
                            ),
                        ]
                    )
                ),
                (
                    ~/Descriptor_Deck_Division_Beta_multi,
                    TDeckDivisionRule
                    (
                        UnitRuleList =
                        [
                            TDeckUniteRule
                            (
                                UnitDescriptor = ~/Descriptor_Unit_Tank
                                MaxPackNumber = 2
                                NumberOfUnitInPackByPhase = [4, 8, 0]
                            ),
                        ]
                    )
                ),
            ]
        )

        """.ReplaceLineEndings("\n");

    private static Rule Edit(params RuleAction[] actions) => new()
    {
        Name = "test",
        Kind = "Edit",
        LogicGate = "All",
        Conditions = [new Condition { Operand = Conditions.DescriptorTitle, Operator = "Is Equal To", Value = "DivisionRules" }],
        Actions = [.. actions],
    };

    private static RunResult Run(string text, params Rule[] rules)
    {
        var engine = new NdfEngine();
        engine.Load(text);
        RunResult result = engine.Run([.. rules], new RunOptions());
        Assert.Equal("", result.ParseError);
        return result;
    }

    private const string Alpha = "> DivisionRules > [~/Descriptor_Deck_Division_Alpha_multi]";

    /// <summary>The text of one division's entry, from its key to the next division's.</summary>
    private static string EntryOf(string text, string division)
    {
        int start = text.IndexOf("~/Descriptor_Deck_Division_" + division, StringComparison.Ordinal);
        int next = text.IndexOf("~/Descriptor_Deck_Division_", start + 1, StringComparison.Ordinal);
        return next < 0 ? text[start..] : text[start..next];
    }

    [Theory]
    [InlineData("UnitIds", "($/GFX/Unit/Descriptor_Unit_A, 5022)", 0)] // there already, as an earlier export left it
    [InlineData("UnitIds", "($/GFX/Unit/Descriptor_Unit_A,5022)", 0)]
    [InlineData("UnitIds", "($/GFX/Unit/Descriptor_Unit_B, 5023)", 1)]
    [InlineData("UnitIds", "($/GFX/Unit/Descriptor_Unit_A, 5024)", 1)] // another number: takes the place of the one there
    [InlineData("DivisionIds", "(Descriptor_Deck_Division_X_multi, 453)", 0)]
    [InlineData("DivisionIds", "(Descriptor_Deck_Division_Y_multi, 454)", 1)]
    [InlineData("Others", "(A, 1)", 0)]
    [InlineData("Others", "(A, 2)", 1)]
    [InlineData("Others", "(B, 1)", 1)]
    public void A_deck_number_already_in_the_file_is_not_added_again(string map, string entry, int edits)
    {
        const string decks = "unnamed TDeckSerializerEntries\n(\n    DivisionIds = MAP\n    [\n        (Descriptor_Deck_Division_X_multi, 453),\n    ]\n    UnitIds = MAP\n    [\n        ($/GFX/Unit/Descriptor_Unit_A, 5022),\n    ]\n    Others = MAP\n    [\n        (A, 1),\n    ]\n)\n";
        var rule = new Rule
        {
            Name = "deck number",
            Kind = "Edit",
            LogicGate = "All",
            Params = new() { ["Scope"] = "type", ["ScopeType"] = "TDeckSerializerEntries" },
            Actions = [new RuleAction { Target = map, Operator = "Insert [array]", Value = "LastIndex: " + entry }],
        };

        RunResult result = Run(decks, rule);

        Assert.Equal(edits, result.Edits);
        Assert.All(result.Stats, stats => Assert.Equal(0, stats.Skipped));
        if (edits == 0) Assert.Equal(decks, result.Text);
        else Assert.Contains(entry, result.Text!, StringComparison.Ordinal);
    }

    /// <summary>A key given twice stops mod generation: two mods that each add it, such as to fill the same spare tab, left no mod at all.</summary>
    [Theory]
    [InlineData("(EFactory/Support, 5)", "(EFactory/Support, 7)", "EFactory/Support")]
    [InlineData("(\"Smoke\", [1, 2])", "('Smoke', [3])", "Smoke")]
    [InlineData("(12, (1, 2))", "(12, (3, 4))", "12")]
    [InlineData("(EDefaultFactories/tank, [1])", "(EDefaultFactories/tank, [2])", "EDefaultFactories/tank")]
    public void A_key_two_rules_add_to_a_MAP_is_in_it_once_as_the_later_one_has_it(string first, string second, string key)
    {
        const string text = "Costs is TCosts\n(\n    Matrix = MAP\n    [\n        (EFactory/Tanks, 1),\n        (\"Smoke_Other\", [9]),\n    ]\n)\n";
        Rule Adding(string pair) => new()
        {
            Name = "add " + pair, Kind = "Edit", LogicGate = "All", Params = new() { ["Scope"] = "type", ["ScopeType"] = "TCosts" },
            Actions = [new RuleAction { Target = "Matrix", Operator = "Insert [array]", Value = "LastIndex: " + pair }],
        };

        // in one run, and in the next on what that one wrote
        string together = Run(text, Adding(first), Adding(second)).Text!, after = Run(Run(text, Adding(first)).Text!, Adding(second)).Text!;

        Assert.All([together, after], written =>
        {
            Assert.Contains(second, written, StringComparison.Ordinal);
            Assert.DoesNotContain(first, written, StringComparison.Ordinal);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(written, @"(?<!\w)" + key + @"(?!\w)"));
            Assert.Contains("(EFactory/Tanks, 1)", written, StringComparison.Ordinal);
            Assert.Contains("(\"Smoke_Other\", [9])", written, StringComparison.Ordinal);
        });
    }

    /// <summary>A look registered twice under one key stops mod generation: two mods that each give one unit a look of its own did that.</summary>
    [Fact]
    public void A_look_added_takes_the_place_of_the_one_registered_under_its_key()
    {
        const string text = "unnamed GhostVehicleDepictionRegistration\n(\n    BlackHoleKey = \"EZ_Tank\"\n    Alternatives = First\n)\nunnamed GhostVehicleDepictionRegistration\n(\n    BlackHoleKey = \"Tank\"\n    Alternatives = Kept\n)\n";
        Rule Adding(string type, string alternatives) => new()
        {
            Name = "add", Kind = "Add",
            Params = new() { ["Text"] = $"unnamed {type}\n(\n    BlackHoleKey = 'EZ_Tank'\n    Alternatives = {alternatives}\n)" },
        };

        string written = Run(text, Adding("GhostVehicleDepictionRegistration", "Second"), Adding("GhostVehicleDepictionRegistration", "Third"), Adding("TacticVehicleDepictionRegistration", "Other")).Text!;

        Assert.DoesNotContain("First", written, StringComparison.Ordinal);
        Assert.DoesNotContain("Second", written, StringComparison.Ordinal);
        Assert.All(["Kept", "Third", "Other"], name => Assert.Contains("Alternatives = " + name, written, StringComparison.Ordinal));
    }

    /// <summary>Two mods that each give a unit a 3D model: the later one's whole look, not its depiction on the earlier one's model.</summary>
    [Fact]
    public void What_an_Add_rule_says_replaces_takes_the_place_of_the_earlier_ones_names()
    {
        const string text = "Model_Other is TModel\n(\n    Mesh = Kept\n)\n";
        static Rule Adding(string mesh, bool replaces) => new()
        {
            Name = "add", Kind = "Add",
            Params = new() { ["Text"] = $"Model_EZ_Tank is TModel\n(\n    Mesh = {mesh}\n)", [RuleRunner.ReplacesKey] = replaces },
        };

        string together = Run(text, Adding("First", true), Adding("Second", true)).Text!, after = Run(Run(text, Adding("First", true)).Text!, Adding("Second", true)).Text!;
        Assert.All([together, after], written =>
        {
            Assert.DoesNotContain("First", written, StringComparison.Ordinal);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(written, "Model_EZ_Tank is"));
            Assert.Contains("Mesh = Second", written, StringComparison.Ordinal);
            Assert.Contains("Mesh = Kept", written, StringComparison.Ordinal);
        });
        // any other Add rule is left out for a name that is there
        Assert.Contains("Mesh = First", Run(text, Adding("First", false), Adding("Second", false)).Text!, StringComparison.Ordinal);
    }

    /// <summary>The later mod's unit is a change to the earlier one's for Mod Conflicts, as a value set is; one only added builds on what is there.</summary>
    [Theory]
    [InlineData("(A, 2)", false)]
    [InlineData("(B, 2)", true)]
    public void A_pair_that_replaces_another_does_not_build_on_it(string pair, bool buildsOn)
    {
        var rule = new Rule
        {
            Name = "pair", Kind = "Edit", LogicGate = "All", Params = new() { ["Scope"] = "type", ["ScopeType"] = "TCosts" },
            Actions = [new RuleAction { Target = "Matrix", Operator = "Insert [array]", Value = "LastIndex: " + pair }],
        };
        EditLogEntry edit = Assert.Single(Run("Costs is TCosts\n(\n    Matrix = MAP\n    [\n        (A, 1),\n    ]\n)\n", rule).Logs.SelectMany(log => log), entry => !entry.IsNote);
        Assert.Equal(buildsOn, edit.BuildsOn);
    }

    [Theory]
    [InlineData("UnitMimetics", "('squad_EZ_Alfa_SOV', ~/Depiction_EZ_Alfa_SOV)", 0)] // there already, as an earlier export left it
    [InlineData("UnitMimetics", "('squad_EZ_Beta_SOV', ~/Depiction_EZ_Beta_SOV)", 1)]
    [InlineData("Entries", "TTransportedInfantryEntry ( Identifier = 'EZ_Alfa_SOV' Count = 5 )", 0)]
    [InlineData("Entries", "TTransportedInfantryEntry ( Identifier = 'EZ_Beta_SOV' Count = 5 )", 1)]
    public void A_squad_look_already_in_the_file_is_not_added_again(string list, string entry, int edits)
    {
        const string infantry = "unnamed TTransportedInfantryCatalogEntries\n(\n    Entries =\n    [\n        TTransportedInfantryEntry ( Identifier = 'EZ_Alfa_SOV' Count = 5 ),\n    ]\n)\n"
            + "unnamed TUnitMimeticRegistration\n(\n    UnitMimetics = MAP\n    [\n        ('squad_EZ_Alfa_SOV', ~/Depiction_EZ_Alfa_SOV),\n    ]\n)\n";
        var rule = new Rule
        {
            Name = "squad look",
            Kind = "Edit",
            LogicGate = "All",
            Params = new() { ["Scope"] = "type", ["ScopeType"] = list == "Entries" ? "TTransportedInfantryCatalogEntries" : "TUnitMimeticRegistration" },
            Actions = [new RuleAction { Target = list, Operator = "Insert [array]", Value = "LastIndex: " + entry }],
        };

        RunResult result = Run(infantry, rule);

        Assert.Equal(edits, result.Edits);
        if (edits == 0) Assert.Equal(infantry, result.Text);
    }

    [Fact]
    public void A_later_mods_look_for_a_squad_takes_the_place_of_the_earlier_one()
    {
        const string infantry = "unnamed TTransportedInfantryCatalogEntries\n(\n    Entries =\n    [\n        TTransportedInfantryEntry ( Identifier = 'EZ_Alfa_SOV' Count = 5 ),\n        TTransportedInfantryEntry ( Identifier = 'EZ_Beta_SOV' Count = 5 ),\n    ]\n)\n";
        var rule = new Rule
        {
            Name = "squad look",
            Kind = "Edit",
            LogicGate = "All",
            Params = new() { ["Scope"] = "type", ["ScopeType"] = "TTransportedInfantryCatalogEntries" },
            Actions = [new RuleAction { Target = "Entries", Operator = "Insert [array]", Value = "LastIndex: TTransportedInfantryEntry ( Identifier = 'EZ_Alfa_SOV' Count = 3 )" }],
        };

        RunResult result = Run(infantry, rule);

        Assert.Equal(1, result.Edits);
        Assert.Contains("Identifier = 'EZ_Alfa_SOV' Count = 3", result.Text!, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(result.Text!, "EZ_Alfa_SOV"));
        Assert.True(result.Text!.IndexOf("EZ_Alfa_SOV", StringComparison.Ordinal) < result.Text!.IndexOf("EZ_Beta_SOV", StringComparison.Ordinal));
    }

    [Theory]
    // a unit another mod, or a rule before in the same run, has put in; each game names the unit in its own way
    [InlineData("UnitRuleList", "TDeckUniteRule(UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Tank_US MaxPackNumber = 7)", "Descriptor_Unit_Tank_US", "MaxPackNumber = 7")]
    [InlineData("UnitRuleList", "TDeckUniteRule ( UnitDescriptor = ~/Descriptor_Unit_Tank_US MaxPackNumber = 7 )", "Descriptor_Unit_Tank_US", "MaxPackNumber = 7")]
    [InlineData("TransportRuleList", "TDeckTransportRule ( TransportDescriptor = ~/Descriptor_Unit_Truck_US MaxNumber = 7 )", "Descriptor_Unit_Truck_US", "MaxNumber = 7")]
    [InlineData("PackList", "(~/Descriptor_Deck_Pack_EZ_Tank_US, 7)", "Descriptor_Deck_Pack_EZ_Tank_US", ", 7)")]
    [InlineData("PackIds", "(~/Descriptor_Deck_Pack_EZ_Tank_US, 7)", "Descriptor_Deck_Pack_EZ_Tank_US", ", 7)")]
    public void A_division_has_a_unit_once_as_the_later_rule_has_it(string list, string entry, string unit, string value)
    {
        string division = "Division_X_Rule is TDeckDivisionRule\n(\n    UnitRuleList =\n    [\n        TDeckUniteRule(UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Tank_US MaxPackNumber = 2),\n"
            + "        TDeckUniteRule(UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Tank_US_late MaxPackNumber = 2),\n    ]\n"
            + "    TransportRuleList =\n    [\n        TDeckTransportRule(TransportDescriptor = ~/Descriptor_Unit_Truck_US MaxNumber = 2),\n    ]\n"
            + $"    {(list == "PackIds" ? list : "PackList")} = MAP\n    [\n        (~/Descriptor_Deck_Pack_EZ_Tank_US, 2),\n    ]\n)\n";
        RuleAction Insert(string item) => new() { Target = list, Operator = "Insert [array]", Value = "LastIndex: " + item };
        var rule = new Rule
        {
            Name = "unit", Kind = "Edit", LogicGate = "All", Params = new() { ["Scope"] = "type", ["ScopeType"] = "TDeckDivisionRule" },
            Actions = [Insert(entry.Replace("7", "5", StringComparison.Ordinal)), Insert(entry)],
        };

        RunResult result = Run(division, rule);

        Assert.Equal(2, result.Edits);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(result.Text!, unit + @"\b"));
        Assert.Contains(value, result.Text!, StringComparison.Ordinal);
        // another unit whose name starts alike stays
        Assert.Contains("Descriptor_Unit_Tank_US_late", result.Text!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_unit_is_added_to_one_division_of_the_map_only()
    {
        var add = new RuleAction { Target = Alpha + " > UnitRuleList", Operator = "Insert [array]", Value = "LastIndex: TDeckUniteRule ( UnitDescriptor = ~/Descriptor_Unit_Jeep MaxPackNumber = 1 )" };

        RunResult result = Run(DivisionRules, Edit(add));

        Assert.Contains("Descriptor_Unit_Jeep", EntryOf(result.Text!, "Alpha"), StringComparison.Ordinal);
        Assert.DoesNotContain("Descriptor_Unit_Jeep", EntryOf(result.Text!, "Beta"), StringComparison.Ordinal);
        Assert.Equal(1, result.Edits);
    }

    [Fact]
    public void A_unit_of_one_division_is_changed_and_taken_out_and_the_same_unit_elsewhere_is_left_alone()
    {
        var cards = new RuleAction { Target = Alpha + " > UnitRuleList > [~/Descriptor_Unit_Tank] > MaxPackNumber", Operator = "Set To [int, float, string, boolean]", Value = "5" };
        var phases = new RuleAction { Target = Alpha + " > UnitRuleList > [~/Descriptor_Unit_Tank] > NumberOfUnitInPackByPhase", Operator = "Set To [list, object]", Value = "[2, 4, 6]" };
        var remove = new RuleAction { Target = Alpha + " > UnitRuleList > [~/Descriptor_Unit_Squad]", Operator = ActionApplier.RemovePropertyOperator, Value = "" };

        RunResult result = Run(DivisionRules, Edit(cards, phases, remove));

        string alpha = EntryOf(result.Text!, "Alpha"), beta = EntryOf(result.Text!, "Beta");
        Assert.Contains("MaxPackNumber = 5", alpha, StringComparison.Ordinal);
        Assert.Contains("NumberOfUnitInPackByPhase = [2, 4, 6]", alpha, StringComparison.Ordinal);
        Assert.DoesNotContain("Descriptor_Unit_Squad", alpha, StringComparison.Ordinal);
        Assert.Contains("MaxPackNumber = 2", beta, StringComparison.Ordinal);
        Assert.Contains("NumberOfUnitInPackByPhase = [4, 8, 0]", beta, StringComparison.Ordinal);
        Assert.Equal(3, result.Edits);
        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        // still NDF the engine reads
        Assert.Single(Ndf.Parser.Parse(result.Text!).Declarations);
    }

    [Fact]
    public void Two_mods_changing_different_units_of_the_same_division_both_take()
    {
        var first = new RuleAction { Target = Alpha + " > UnitRuleList > [~/Descriptor_Unit_Tank] > MaxPackNumber", Operator = "Set To [int, float, string, boolean]", Value = "7" };
        var second = new RuleAction { Target = Alpha + " > UnitRuleList > [~/Descriptor_Unit_Squad]", Operator = ActionApplier.RemovePropertyOperator, Value = "" };

        // as the export runs mods: the second on what the first gave
        string afterFirst = Run(DivisionRules, Edit(first)).Text!;
        string afterSecond = Run(afterFirst, Edit(second)).Text!;

        string alpha = EntryOf(afterSecond, "Alpha");
        Assert.Contains("MaxPackNumber = 7", alpha, StringComparison.Ordinal);
        Assert.DoesNotContain("Descriptor_Unit_Squad", alpha, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_matches_a_reference_by_its_last_part_and_a_missing_key_changes_nothing()
    {
        var byLastPart = new RuleAction { Target = "> DivisionRules > [Descriptor_Deck_Division_Beta_multi] > UnitRuleList > [$/GFX/Everything/Descriptor_Unit_Tank] > MaxPackNumber", Operator = "Set To [int, float, string, boolean]", Value = "9" };
        var missing = new RuleAction { Target = "> DivisionRules > [~/Descriptor_Deck_Division_Gamma_multi] > UnitRuleList > [~/Descriptor_Unit_Tank]", Operator = ActionApplier.RemovePropertyOperator, Value = "" };

        RunResult result = Run(DivisionRules, Edit(byLastPart, missing));

        Assert.Contains("MaxPackNumber = 9", EntryOf(result.Text!, "Beta"), StringComparison.Ordinal);
        Assert.Contains("MaxPackNumber = 2", EntryOf(result.Text!, "Alpha"), StringComparison.Ordinal);
        Assert.Equal(1, result.Edits);
        // the key no entry has is said, as any action that finds nothing
        Assert.Equal(1, result.Stats.Single().Skipped);
    }

    /// <summary>An item with no name of its own, such as a squad's turret: by its place in the list the path names, and only there.</summary>
    [Theory]
    [InlineData("UnitRuleList > Index1", 1, 0)]
    [InlineData("> DivisionRules > [~/Descriptor_Deck_Division_Alpha_multi] > UnitRuleList > Index1", 1, 0)]
    [InlineData("> DivisionRules > [~/Descriptor_Deck_Division_Beta_multi] > UnitRuleList > Index1", 0, 1)] // Beta has one unit only
    [InlineData("Index1", 0, 1)] // no list named: every list would lose its second item
    public void A_list_item_is_taken_out_by_its_place(string target, int edits, int skipped)
    {
        RunResult result = Run(DivisionRules, Edit(new RuleAction { Target = target, Operator = ActionApplier.RemovePropertyOperator, Value = "" }));

        Assert.Equal((edits, skipped), (result.Edits, result.Stats.Single().Skipped));
        Assert.Equal(edits == 0, result.Text!.Contains("Descriptor_Unit_Squad", StringComparison.Ordinal));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(result.Text!, "Descriptor_Unit_Tank").Count);
        Assert.Equal(edits == 0 ? 3 : 2, System.Text.RegularExpressions.Regex.Matches(result.Text!, @"\[\d+, \d+, 0\]").Count);
        Assert.Single(Ndf.Parser.Parse(result.Text!).Declarations);
    }

    [Fact]
    public void A_map_entry_is_taken_out_by_its_key()
    {
        var packs = """
            export Descriptor_Deck_Division_Alpha_multi is TDeckDivisionDescriptor
            (
                PackList = MAP [
                    (~/Descriptor_Deck_Pack_TOE_Alpha_multi_Tank, 2),
                    (~/Descriptor_Deck_Pack_TOE_Alpha_multi_Squad, 3),
                ]
            )

            """.ReplaceLineEndings("\n");
        var remove = new RuleAction { Target = "PackList > [~/Descriptor_Deck_Pack_TOE_Alpha_multi_Squad]", Operator = ActionApplier.RemovePropertyOperator, Value = "" };
        var rule = new Rule
        {
            Name = "test", Kind = "Edit", LogicGate = "All", Actions = [remove],
            Conditions = [new Condition { Operand = Conditions.DescriptorTitle, Operator = "Is Equal To", Value = "Descriptor_Deck_Division_Alpha_multi" }],
        };

        RunResult result = Run(packs, rule);

        Assert.DoesNotContain("Squad", result.Text!, StringComparison.Ordinal);
        Assert.Contains("(~/Descriptor_Deck_Pack_TOE_Alpha_multi_Tank, 2),", result.Text!, StringComparison.Ordinal);
    }
}
