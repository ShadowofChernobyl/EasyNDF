using EasyNdf.Engine.Rules;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// The Export log's steps (RunOptions.TraceSteps): each item a rule looks at, whether it passed the conditions, and every
/// edit made to it, past the edit log's limit too. None are kept unless asked for.
/// </summary>
public class TraceStepsTests
{
    private const string Units =
        "export Unit_A is TUnit\n(\n    Cost = 10\n    Speed = 1\n)\n" +
        "export Other_B is TUnit\n(\n    Cost = 20\n    Speed = 2\n)\n" +
        "export Unit_C is TUnit\n(\n    Cost = 30\n    Speed = 3\n)\n";

    private static RunResult Run(bool trace, int logLimit = 500)
    {
        var engine = new NdfEngine();
        engine.Load(Units);
        return engine.Run([new Rule
        {
            Name = "double", Kind = "Edit",
            Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Starts With", Value = "Unit_" }],
            Actions =
            [
                new RuleAction { Target = "Cost", Operator = "Set To [int, float, string, boolean]", Value = "99" },
                new RuleAction { Target = "Speed", Operator = "Set To [int, float, string, boolean]", Value = "99" },
            ],
        }], new RunOptions { WantText = false, TraceSteps = trace, LogLimit = logLimit });
    }

    [Fact]
    public void Each_descriptor_looked_at_is_a_step_with_its_edits()
    {
        List<ScopeStep> steps = Run(trace: true).Steps![0];
        Assert.Equal(["Unit_A", "Other_B", "Unit_C"], steps.Select(step => step.Item));
        Assert.Equal([true, false, true], steps.Select(step => step.Passed));
        Assert.Equal(2, steps[0].Edits.Count);
        Assert.Empty(steps[1].Edits);
        Assert.Contains(steps[2].Edits, edit => edit.Old == "30" && edit.New == "99");
    }

    [Fact]
    public void Each_step_says_why_it_passed_or_not()
    {
        List<ScopeStep> steps = Run(trace: true).Steps![0];
        Assert.Equal("Any: Descriptor Title: ✓ Starts With \"Unit_\"", steps[0].Reason);
        Assert.Equal("Any: Descriptor Title: ✗ Starts With \"Unit_\"", steps[1].Reason);
    }

    [Fact]
    public void Steps_keep_every_edit_past_the_log_limit()
    {
        RunResult result = Run(trace: true, logLimit: 1);
        Assert.Single(result.Logs[0]);
        Assert.Equal(4, result.Steps![0].Sum(step => step.Edits.Count));
    }

    [Fact]
    public void A_value_left_as_it_was_says_why()
    {
        // Cost 10 doubles to 20; 20 would be 40 but is held at the Maximum of 20; 30 is above it and is brought down
        var engine = new NdfEngine();
        engine.Load(Units);
        RunResult result = engine.Run([new Rule
        {
            Name = "scale", Kind = "Scale",
            Params = new() { ["Target"] = "Cost", ["Op"] = "Multiply", ["Value"] = "2", ["Max"] = "20" },
        }, new Rule
        {
            Name = "missing", Kind = "Edit", LogicGate = "All",
            Actions = [new RuleAction { Target = "Armor", Operator = "Set To [int, float, string, boolean]", Value = "1" }],
        }], new RunOptions { WantText = false, TraceSteps = true });
        List<ScopeStep> scaled = result.Steps![0];
        Assert.Single(scaled[0].Edits);
        Assert.Equal(["Cost stays 20: held at the Maximum"], scaled[1].Notes);
        Assert.Equal(["Armor not found"], result.Steps[1][0].Notes);
    }

    [Fact]
    public void A_lookup_says_what_it_matched_and_where_it_was_collected()
    {
        var engine = new NdfEngine();
        engine.Load("export Ammo_X is TAmmo\n(\n    Damage = 1\n)\nexport Ammo_Y is TAmmo\n(\n    Damage = 1\n)\n");
        RunResult result = engine.Run([new Rule
        {
            Name = "lookup", Kind = "Lookup",
            Params = new() { ["SourceFile"] = "Weapons.ndf", ["Collect"] = "Ammunition", ["MatchOn"] = "Descriptor Title" },
            Actions = [new RuleAction { Target = "Damage", Operator = "Set To [int, float, string, boolean]", Value = "2" }],
        }], new RunOptions
        {
            WantText = false, TraceSteps = true,
            OtherFiles = new Dictionary<string, string> { ["weapons.ndf"] = "export Weapon_A is TWeapon\n(\n    Ammunition = $/GFX/Weapon/Ammo_X\n)\n" },
        });
        List<ScopeStep> steps = result.Steps![0];
        Assert.True(steps[0].Passed);
        Assert.Equal("Lookup: Descriptor Title ✓ collected from Weapon_A in Weapons.ndf", steps[0].Reason);
        Assert.False(steps[1].Passed);
        Assert.Equal("Lookup: Descriptor Title ✗ not collected from Weapons.ndf", steps[1].Reason);
    }

    private static RunResult RunRules(params Rule[] rules)
    {
        var engine = new NdfEngine();
        engine.Load(Units);
        return engine.Run([.. rules], new RunOptions { WantText = false, TraceSteps = true });
    }

    [Fact]
    public void A_table_has_a_line_for_each_row()
    {
        RunResult result = RunRules(new Rule
        {
            Name = "table", Kind = "Table",
            Params = new() { ["Op"] = "Set To", ["Text"] = "Name,Cost,Armor\nUnit_A,5,\nUnit_Z,9," },
        });
        List<ScopeStep> steps = result.Steps![0];
        Assert.Equal(["Unit_A", "Unit_Z"], steps.Select(step => step.Item));
        Assert.Equal("its row in the table", steps[0].Reason);
        Assert.Single(steps[0].Edits);
        Assert.False(steps[1].Passed);
        Assert.Contains("no descriptor with this name", steps[1].Reason);
    }

    [Fact]
    public void A_removed_descriptor_says_so()
    {
        RunResult result = RunRules(new Rule
        {
            Name = "remove", Kind = "Remove",
            Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Starts With", Value = "Other_" }],
        });
        Assert.Equal(["removed from the file"], result.Steps![0][1].Done);
        Assert.Empty(result.Steps[0][0].Done);
    }

    [Fact]
    public void A_check_says_its_result_and_a_variable_its_value()
    {
        RunResult result = RunRules(
            new Rule { Name = "var", Kind = "Variable", Params = new() { ["VarName"] = "Gain", ["Value"] = "3" } },
            new Rule
            {
                Name = "check", Kind = "Check", Params = new() { ["Expect"] = "atLeast", ["Count"] = "2" },
                Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Starts With", Value = "Unit_" }],
            });
        Assert.Equal(["{Gain} = 3"], result.RuleNotes![0]);
        Assert.Equal(["Passed. Expected at least 2, found 2."], result.RuleNotes[1]);
    }

    [Fact]
    public void Add_and_clone_say_why_they_made_their_descriptor_or_not()
    {
        RunResult result = RunRules(
            new Rule
            {
                Name = "add", Kind = "Add",
                Params = new() { ["Text"] = "export Unit_New is TUnit\n(\n    Cost = 1\n)", ["When"] = "pass" },
                Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Is Equal To", Value = "Unit_C" }],
            },
            new Rule
            {
                Name = "clone", Kind = "Clone", Params = new() { ["Source"] = "Unit_A", ["NewName"] = "Unit_A2" },
                Actions = [new RuleAction { Target = "Cost", Operator = "Set To [int, float, string, boolean]", Value = "7" }],
            });
        ScopeStep added = Assert.Single(result.Steps![0]);
        Assert.True(added.Passed);
        Assert.Equal("Only add when a descriptor passes: 1 pass (Unit_C)", added.Reason);
        ScopeStep cloned = Assert.Single(result.Steps[1]);
        Assert.Equal("copy of Unit_A", cloned.Reason);
        Assert.Contains("cloned", cloned.Done);
        Assert.Contains(cloned.Edits, edit => edit.New == "7");
    }

    [Fact]
    public void A_descriptor_whose_title_rules_out_its_objects_says_so()
    {
        var engine = new NdfEngine();
        engine.Load("export Div_A is TDiv\n(\n    Units = [ TUnitLine( Count = 1 ) ]\n)\nexport Div_B is TDiv\n(\n    Units = [ TUnitLine( Count = 1 ) ]\n)\n");
        RunResult result = engine.Run([new Rule
        {
            Name = "lines", Kind = "Edit", LogicGate = "All",
            Params = new() { ["Scope"] = "type", ["ScopeType"] = "TUnitLine" },
            Conditions = [new Condition { Operand = "Descriptor Title", Operator = "Is Equal To", Value = "Div_A" }],
            Actions = [new RuleAction { Target = "Count", Operator = "Set To [int, float, string, boolean]", Value = "2" }],
        }], new RunOptions { WantText = false, TraceSteps = true });
        List<ScopeStep> steps = result.Steps![0];
        Assert.Equal(2, steps.Count);
        Assert.True(steps[0].Passed);
        Assert.Equal("Div_B", steps[1].Item);
        Assert.Equal("its TUnitLine objects not looked at: All: Descriptor Title: ✗ Is Equal To \"Div_A\"", steps[1].Reason);
    }

    [Fact]
    public void No_steps_unless_asked_for() => Assert.Null(Run(trace: false).Steps);
}
