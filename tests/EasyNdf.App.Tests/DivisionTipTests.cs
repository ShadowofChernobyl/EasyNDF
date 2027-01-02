using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Tests;

/// <summary>
/// The tooltip of a division in the Unit pane that a mod puts the unit in names that mod, and for one of the game's divisions the
/// unit's own rules there: every division's had all the rules of every division, which filled the screen.
/// </summary>
public class DivisionTipTests
{
    private const string Old = "2-YA GV. MOTOSTRELK. DIV.", New = "1. GEBIRGSDIVISION", OldName = "Descriptor_Deck_Division_SOV_2_multi", NewName = "Descriptor_Deck_Division_RFA_1_multi";

    private static Division Named(string descriptor, string name) => new() { Descriptor = descriptor, Name = name };

    private static Unit Of(string descriptor, string name, params string[] divisions) => new() { Descriptor = descriptor, Name = name, Divisions = divisions };

    /// <summary>What the tooltips say once a mod adds a division and puts three units in one of the game's, with 60 rules more on each.</summary>
    private static Dictionary<string, string> Tips(Func<string, string>? ruleName = null)
    {
        Unit[] before = [Of("Descriptor_Unit_A", "POTOK-2"), Of("Descriptor_Unit_B", "GV. KONKURS")];
        var game = new UnitCatalog(GameTitle.Warno, before, new Dictionary<string, string>(), [], [Named(OldName, Old)]);
        UnitCatalog changed = game with
        {
            Units = [Of("Descriptor_Unit_A", "POTOK-2", Old, New), Of("Descriptor_Unit_B", "GV. KONKURS", Old), Of("Descriptor_Unit_C", "NEW UNIT", Old)], Divisions = [Named(OldName, Old), Named(NewName, New)],
        };
        ruleName ??= unit => $"{Old} · {unit}: added, 1 × 4";
        List<RuleEdit> edits = [new(New + ": new division", NewName, "", "Vanilla Divisions Plus"), new("New unit", "Descriptor_Unit_C", "Add", "More Units")];
        foreach (string unit in new[] { "POTOK-2", "GV. KONKURS", "NEW UNIT" }.Concat(Enumerable.Range(1, 60).Select(number => "UNIT " + number)))
        {
            edits.Add(new(ruleName(unit), OldName + "_Rule > TDeckUniteRule", "UnitRuleList", "Support Tab"));
            edits.Add(new($"{New} · {unit}: added, 2 × 4", NewName + "_Rule", "UnitRuleList", "Vanilla Divisions Plus"));
        }
        ModMarks.Changes = UnitChanges.Between("My Mod", game, changed, edits);
        try { return changed.Units.SelectMany(unit => unit.Divisions.Select(division => (unit, division))).ToDictionary(each => each.unit.Name + " in " + each.division, each => ModMarks.DivisionTip(ModMarks.Changes.Of(each.unit)!, each.unit, each.division)); }
        finally { ModMarks.Changes = UnitChanges.None; }
    }

    [Fact]
    public void It_names_the_mod_that_adds_the_division_and_the_units_own_rule_in_one_of_the_games()
    {
        Dictionary<string, string> tips = Tips();
        Assert.Equal("Added by Vanilla Divisions Plus", tips["POTOK-2 in " + New]);
        Assert.Equal($"Changed by Support Tab: {Old} · POTOK-2: added, 1 × 4\nGame value: –", tips["POTOK-2 in " + Old]);
        Assert.Equal($"Changed by Support Tab: {Old} · GV. KONKURS: added, 1 × 4\nGame value: –", tips["GV. KONKURS in " + Old]);
        // a unit of a mod's own: by that mod, not by the open one
        Assert.Equal("Added by More Units", tips["NEW UNIT in " + Old]);
    }

    [Fact]
    public void Rules_that_do_not_say_whose_they_are_are_named_up_to_three()
    {
        string tip = Tips(unit => "Rule for " + unit)["POTOK-2 in " + Old];
        Assert.Equal("Changed by Support Tab: Rule for POTOK-2, Rule for GV. KONKURS, Rule for NEW UNIT and 60 more\nGame value: –", tip);
    }
}
