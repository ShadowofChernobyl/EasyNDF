using System.Text.Json.Nodes;
using EasyNdf.App.Rules;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Tests;

/// <summary>
/// The question before rules the Armory made are deleted: it says which change they come from and what goes with it, and a long
/// answer goes into its list, so the question itself stays as short for hundreds of units as for three.
/// </summary>
public class TakeBackQuestionTests
{
    private const string Amphibious = "_amphibie";

    private static UnitCatalog Game(int amphibious) => new(GameTitle.Warno,
        [.. Enumerable.Range(1, amphibious).Select(n => new Unit { Descriptor = $"Descriptor_Unit_Boat{n}_US", Name = $"Boat {n}", Nation = "US", Side = "NATO", Cost = 40 + n, Specialties = [Amphibious] }),
            new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "Tank", Nation = "US", Side = "NATO", Cost = 200, Strength = 10 }],
        new Dictionary<string, string>(), [], [], Weapons: []) { Specialties = [new UnitSpecialty(Amphibious, "Amphibious", "", "")] };

    private static Mod Changed(UnitCatalog game, params UnitEdit[] edits)
    {
        var mod = new Mod { Name = "My mod", Specialties = [new ModSpecialty { Name = Amphibious, Title = "Amphibious", EditsGame = true, KeepsTexts = true, Values = [new(UnitField.Cost, SpecialtyValue.Add, 5)] }] };
        mod.UnitEdits.AddRange(edits);
        Update(mod, game);
        return mod;
    }

    private static void Update(Mod mod, UnitCatalog game) => ArmoryPresets.Update(mod, [], Texts.Catalog, unit => unit, part => part.ToString(), gameUnits: game.Units, gameWeapons: [], gameLoadouts: game.Loadouts);

    private static TakeBackQuestion Ask(Mod mod, UnitCatalog game, int others, Func<JsonNode?, bool> picks)
    {
        List<JsonNode?> rules = [.. ArmoryPresets.RulesOf(mod).Where(ArmoryTakeBack.IsRule).Where(picks)];
        Assert.NotEmpty(rules);
        var plan = new ArmoryTakeBack(mod, rules, each => new ArmoryOrigins(each, [], game.Units, [], game.Loadouts), each => Update(each, game));
        return new TakeBackQuestion(plan, rules, others, mod, game);
    }

    private static Func<JsonNode?, bool> For(string unit) => rule => ArmoryTakeBack.SubjectOf(rule)?.Name == $"Descriptor_Unit_{unit}_US";

    [Fact]
    public void A_few_units_that_go_with_it_are_named_and_not_listed()
    {
        UnitCatalog game = Game(amphibious: 3);
        TakeBackQuestion asked = Ask(Changed(game), game, others: 0, For("Boat1"));

        Assert.Equal("Boat 1 has this rule because you changed the specialty Amphibious.", asked.Text);
        Assert.Equal("Delete puts Amphibious back as WARNO has it. 2 more units have it, so their rules go too: Boat 2 and Boat 3.", asked.Then);
        Assert.Empty(asked.Rows);
        Assert.True(asked.CanDelete);
        Assert.Equal(new ArmorySubject(ArmorySubjectKind.Unit, "Descriptor_Unit_Boat1_US"), asked.Shows);
    }

    [Fact]
    public void Many_units_are_listed_with_what_changes_and_the_question_stays_short()
    {
        UnitCatalog game = Game(amphibious: 300);
        TakeBackQuestion asked = Ask(Changed(game), game, others: 2, For("Boat7"));

        Assert.Equal("Boat 7 has this rule because you changed the specialty Amphibious.", asked.Text);
        // the list comes under the sentence that announces it
        Assert.Equal("The other 2 rules you selected are deleted too. Delete puts Amphibious back as WARNO has it. 299 other units have it, so their rules go too:", asked.Then);
        Assert.Equal(299, asked.Rows.Count);
        // by name as people count: Boat 2 before Boat 10
        Assert.Equal(["Boat 1", "Boat 2", "Boat 3"], asked.Rows.Take(3).Select(row => row.Name));
        Assert.Equal((UnitNames.Nation("US"), "Cost 46 → 41"), (asked.Rows[0].Kind, asked.Rows[0].What));
    }

    [Fact]
    public void Numbers_changed_in_one_of_the_games_abilities_go_back_by_the_abilitys_name()
    {
        UnitCatalog game = Game(amphibious: 1);
        var mod = new Mod { Name = "My mod", EffectEdits = [new("resolute", "UnitEffect_resolute", 0, "TUnitEffectIncreaseDamageTakenDescriptor", "BonusDamage", -40), new("resolute", "UnitEffect_resolute", 1, "TUnitEffectHealOverTimeDescriptor", "HealUnitsPerSecond", 1)] };
        Update(mod, game);

        TakeBackQuestion asked = Ask(mod, game, others: 0, _ => true);

        Assert.Equal(("Delete puts Resolute back as WARNO has it.", "", true), (asked.Text, asked.Then, asked.CanDelete));
        Assert.Empty(asked.Rows);
    }

    [Fact]
    public void Rules_of_several_changes_are_listed_by_change_the_largest_first()
    {
        UnitCatalog game = Game(amphibious: 5);
        TakeBackQuestion asked = Ask(Changed(game, new UnitEdit { Descriptor = "Descriptor_Unit_Tank_US", Cost = 260 }), game, others: 0, _ => true);

        Assert.StartsWith("These ", asked.Text);
        Assert.EndsWith("rules come from 2 changes in the Armory.", asked.Text);
        Assert.Equal("Delete takes both back:", asked.Then);
        Assert.Equal([("Amphibious", "Specialty", "5 units", 5), ("Tank", "Unit", "Cost 260 → 200", 0)], asked.Rows.Select(row => (row.Name, row.Kind, row.What, row.Under.Count)));
        // several changes are of several things: nothing to show in the Armory
        Assert.Null(asked.Shows);
    }

    [Fact]
    public void A_units_own_change_says_what_changes_back()
    {
        UnitCatalog game = Game(amphibious: 1);
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "Descriptor_Unit_Tank_US", Cost = 260 });
        Update(mod, game);
        TakeBackQuestion asked = Ask(mod, game, others: 0, For("Tank"));

        Assert.Equal(("Delete puts Tank back as WARNO has it.", "Its cost goes from 260 to 200."), (asked.Text, asked.Then));

        mod.UnitEdits[0].Strength = 12;
        Update(mod, game);
        asked = Ask(mod, game, others: 0, For("Tank"));

        Assert.Equal("This changes back: Cost 260 → 200, Strength 12 → 10.", asked.Then);
    }
}
