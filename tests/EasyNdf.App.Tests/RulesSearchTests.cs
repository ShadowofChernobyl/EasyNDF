using System.Text.Json.Nodes;
using EasyNdf.App.Mods;
using EasyNdf.App.Rules;
using EasyNdf.Data;
using EasyNdf.Data.Finding;

namespace EasyNdf.App.Tests;

/// <summary>
/// The Mods tab's search as its lists show it: what is left out, what opens by itself, what is selected and so can be
/// changed or deleted, and what is open once the search ends.
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class RulesSearchTests : IDisposable
{
    private const string First = "Search test one", Second = "Search test two";
    private readonly string openBefore = AppData.Current.OpenMod.Name;
    private readonly RulesModel model;

    public RulesSearchTests()
    {
        AppData.Current.ModStore.Add(new Mod
        {
            Name = First,
            PresetGroups = [new PresetGroup { Name = "Group", IsFolded = true }],
            Presets =
            [
                new ModPreset { Name = "Speeds", Rules = [Rule("Tanks"), Rule("Planes"), Rule("Boats")] },
                new ModPreset
                {
                    Name = "Weapons", Group = "Group",
                    Rules =
                    [
                        Rule("Air Defense", "Group", folded: true), Rule("Quokka Range"), Rule("Price"), Rule("Quokka Dispersion", value: "0.5"),
                        Rule("Artillery", "Group"), Rule("Shells"), Rule("Fuzes", value: "QuokkaFuze"),
                    ],
                },
            ],
        });
        AppData.Current.ModStore.Add(new Mod { Name = Second, Presets = [new ModPreset { Name = "Units", Rules = [Rule("Quokka Carrier"), Rule("Infantry")] }] });
        model = new RulesModel();
        AppData.Current.ModsChanged += model.ModsChanged;
        model.OpenModNamed(First);
        model.ClickPreset(model.Presets.Single(ruleSet => ruleSet.Name == "Speeds"), control: false, shift: false);
        model.ClickRule(1, control: false, shift: false);
    }

    public void Dispose()
    {
        AppData.Current.ModsChanged -= model.ModsChanged;
        foreach (string name in new[] { First, Second, First + " (Copy)" }) if (AppData.Current.ModStore.Find(name) is Mod mod) AppData.Current.ModStore.Delete(mod);
        if (AppData.Current.ModStore.Find(openBefore) is Mod before) AppData.Current.Open(before);
    }

    private static JsonObject Rule(string name, string kind = "Edit", bool folded = false, string value = "")
    {
        var rule = new JsonObject
        {
            ["Name"] = name, ["Kind"] = kind, ["Enabled"] = true, ["Conditions"] = new JsonArray(),
            ["Actions"] = value == "" ? new JsonArray() : new JsonArray(new JsonObject { ["Target"] = "Any", ["Operator"] = "Set To", ["Value"] = value }),
        };
        if (folded) rule["Collapsed"] = true;
        return rule;
    }

    private void Search(string words, bool inContents = false) => model.Search(new RuleQuery { Words = words, InContents = inContents });

    private string Lines => string.Join(", ", model.RuleRows.Select(row => row.IsGroup ? $"[{row.Name}{(row.FoundText == "" ? "" : " " + row.FoundText)}]" : row.Name + (row.Piece == "" ? "" : " (" + row.Piece + ")")));

    private string Selected => string.Join(", ", model.SelectedRules.Select(model.RuleName));

    private string Open => model.OpenMod.Name + " > " + model.OpenPreset?.Name;

    [Fact]
    public void The_first_rule_set_with_something_found_opens_and_what_was_open_comes_back()
    {
        Search("quokka");
        Assert.Equal(First + " > Weapons", Open);
        // groups open among what is found, though kept folded; those with nothing found are left out
        Assert.Equal("[Air Defense 2 of 3], Quokka Range, Quokka Dispersion", Lines);
        Assert.Equal("Quokka Range", Selected);
        Assert.Equal(["Weapons"], model.ShownPresets.Select(ruleSet => ruleSet.Name));
        Assert.Equal("2 of 5", model.FoundTextOf(model.OpenPreset!));

        Search("");
        Assert.Equal(First + " > Speeds", Open);
        Assert.Equal("Planes", Selected);
        Assert.Equal("Tanks, Planes, Boats", Lines);
        // the group is folded again, as it was
        Assert.True((bool)model.OpenMod.Presets.Single(ruleSet => ruleSet.Name == "Weapons").Rules[0]!["Collapsed"]!);
    }

    [Fact]
    public void Among_rules_found_the_first_is_selected_rather_than_a_heading()
    {
        model.ClickPreset(model.Presets.Single(ruleSet => ruleSet.Name == "Weapons"), control: false, shift: false);
        Assert.Equal("Air Defense", Selected);
        Search("quokka");
        Assert.Equal("Quokka Range", Selected);
        Search("quokka", inContents: true);
        Assert.Equal("Quokka Range", Selected);
        Search("");
        Assert.Equal("Air Defense", Selected);
        // a rule selected before that is found stays selected
        model.ClickRule(3, control: false, shift: false);
        Search("quokka");
        Assert.Equal("Quokka Dispersion", Selected);
    }

    [Fact]
    public void What_the_user_picks_stays_open_when_the_search_ends_and_shows()
    {
        Search("quokka");
        model.ClickRule(3, control: false, shift: false);
        Search("");
        Assert.Equal(First + " > Weapons", Open);
        Assert.Equal("Quokka Dispersion", Selected);
        // its group was kept folded: open now, or the rule picked would be out of sight
        Assert.Contains("Quokka Dispersion", Lines);
    }

    [Fact]
    public void Typing_on_starts_from_what_was_open_at_first()
    {
        Search("infantry");
        Assert.Equal(Second + " > Units", Open);
        // the first mod has it too: back there, where the search began
        Search("n");
        Assert.Equal(First + " > Speeds", Open);
        Search("");
        Assert.Equal(First + " > Speeds", Open);
    }

    [Fact]
    public void A_mod_opened_by_the_search_is_no_choice_of_the_users_until_picked()
    {
        ModStack.SetOn(AppData.Current.ModStore.Find(First)!, on: true);
        ModStack.SetOn(AppData.Current.ModStore.Find(Second)!, on: true);
        ModStack.ChooseForArmory(AppData.Current.ModStore.Find(First)!);
        Search("infantry");
        Assert.Equal(First, ModStack.ArmoryChoice(model.OpenMod.Game)?.Name);
        // closed now, the app would open the mod that was open before at the next start
        model.LeaveFoundMod();
        Assert.Equal(First, (string?)AppData.Current.State["openMod"]);
        AppData.Current.State["openMod"] = Second;
        model.ClickRule(1, control: false, shift: false);
        // as any mod opened that runs: the Armory changes that one
        Assert.Null(ModStack.ArmoryChoice(model.OpenMod.Game));
        Assert.Equal(Second, model.OpenMod.Name);
    }

    [Fact]
    public void Only_rules_that_show_are_selected_so_nothing_out_of_sight_is_deleted()
    {
        model.OpenModNamed(First);
        model.ClickPreset(model.Presets.Single(ruleSet => ruleSet.Name == "Weapons"), control: false, shift: false);
        model.SelectAllRules();
        Search("quokka");
        model.SelectAllRules();
        // nor the heading over them: deleted, it takes along every rule under it
        Assert.Equal(("Quokka Range, Quokka Dispersion", "Quokka Range"), (Selected, model.RuleName(model.CurrentRule)));
        // from the first to the last with Shift: not the one between them that does not show
        model.ClickRule(1, control: false, shift: false);
        model.ClickRule(3, control: false, shift: true);
        Assert.Equal("Quokka Range, Quokka Dispersion", Selected);
        model.DeleteRules(model.SelectedRules);
        Search("");
        Assert.Equal(["Air Defense", "Price", "Artillery", "Shells", "Fuzes"], model.Rules.Select(rule => (string?)rule!["Name"]));
    }

    /// <summary>With no mod chosen in the Armory it changes the open one, and a search opens the first mod it finds.</summary>
    [Fact]
    public void The_Armory_keeps_to_the_mod_the_user_opened_while_a_search_shows_another()
    {
        foreach (string name in new[] { First, Second }) ModStack.SetOn(AppData.Current.ModStore.Find(name)!, on: true);
        model.OpenModNamed(First);
        string Armory() => AppData.Current.ChosenMod.Name;
        Search("infantry");
        Assert.Equal((Second, First), (model.OpenMod.Name, Armory()));
        // picked, it is the one the user opened
        model.ClickRule(1, control: false, shift: false);
        Assert.Equal(Second, Armory());
        // other words that find another mod, and a pick there
        Search("quokka range");
        Assert.Equal((First, Second), (model.OpenMod.Name, Armory()));
        model.ClickRule(1, control: false, shift: false);
        Assert.Equal(First, Armory());
        Search("");
        Assert.Equal((First, First), (model.OpenMod.Name, Armory()));
        Search("infantry");
        Search("");
        Assert.Equal((First, First), (model.OpenMod.Name, Armory()));
        // ended by something else, as what it left out is about to show: the mod it found stays open
        Search("infantry");
        model.EndSearch();
        Assert.Equal((Second, Second), (model.OpenMod.Name, Armory()));
    }

    [Fact]
    public void A_paste_where_nothing_was_found_goes_at_the_end()
    {
        string rule = RulesModel.TextOf([Rule("Pasted")]);
        Search("no such thing");
        model.PasteText(rule);
        Search("");
        Assert.Equal(["Tanks", "Planes", "Boats", "Pasted"], AppData.Current.ModStore.Find(First)!.Presets[0].Rules.Select(each => (string?)each!["Name"]));
    }

    [Fact]
    public void Nothing_found_leaves_nothing_selected()
    {
        Search("no such thing");
        Assert.True(model.HasNoMod);
        Assert.Null(model.ShownPreset);
        Assert.Null(model.OpenRule);
        Assert.Empty(model.RuleRows);
        Assert.Empty(model.SelectedRules);
        Assert.Empty(model.ShownPresets);
        Search("");
        Assert.Equal((First + " > Speeds", "Planes"), (Open, Selected));
    }

    [Fact]
    public void Rules_found_by_what_they_hold_say_what()
    {
        Search("quokka", inContents: true);
        Assert.Equal("[Air Defense 2 of 3], Quokka Range, Quokka Dispersion, [Artillery 1 of 2], Fuzes (QuokkaFuze)", Lines);
    }

    [Fact]
    public void A_rule_made_or_edited_stays_in_the_list_until_something_else_is_searched_for()
    {
        Search("quokka");
        model.NewRule("Edit");
        string made = model.RuleName(model.CurrentRule);
        model.StartEditingRule();
        model.OpenRule!["Name"] = "Something Else";
        model.FinishEditingRule();
        Assert.NotEqual("Something Else", made);
        Assert.Equal("[Air Defense 3 of 4], Quokka Range, Something Else, Quokka Dispersion", Lines);
        Assert.Equal("Something Else", Selected);

        // one taken away again by Cancel leaves nothing behind
        model.NewRule("Edit");
        model.StartEditingRule();
        model.CancelEditingRule();
        Assert.Equal("[Air Defense 3 of 4], Quokka Range, Something Else, Quokka Dispersion", Lines);

        // Undo and Redo put a copy of the rule set in its place
        Mod mod = model.OpenMod;
        mod.Presets[mod.Presets.IndexOf(model.OpenPreset!)] = model.OpenPreset!.Copy(packed: false);
        model.ModsChanged(new ModsChange(PutBack: true));
        Assert.Equal("[Air Defense 3 of 4], Quokka Range, Something Else, Quokka Dispersion", Lines);

        Search("quokk");
        Assert.Equal("[Air Defense 2 of 4], Quokka Range, Quokka Dispersion", Lines);
    }

    [Fact]
    public void Folding_a_group_found_is_for_the_search_only()
    {
        Search("quokka");
        model.ToggleFold(0);
        Assert.Equal("[Air Defense 2 of 3]", Lines);
        model.ToggleFold(0);
        Assert.Equal("[Air Defense 2 of 3], Quokka Range, Quokka Dispersion", Lines);
        Assert.True((bool)model.Rules[0]!["Collapsed"]!);
    }

    [Fact]
    public void Moving_down_goes_past_the_next_rule_that_shows()
    {
        Search("quokka");
        model.ClickRule(1, control: false, shift: false);
        model.MoveSelectedAmongShown(+1);
        Assert.Equal("[Air Defense 2 of 3], Quokka Dispersion, Quokka Range", Lines);
        Assert.Equal("Quokka Range", Selected);
        Assert.Equal(["Air Defense", "Price", "Quokka Dispersion", "Quokka Range"], model.Rules.Take(4).Select(rule => (string?)rule!["Name"]));
        // at the end of what shows it stays
        model.MoveSelectedAmongShown(+1);
        Assert.Equal("Quokka Range", (string?)model.Rules[3]!["Name"]);
    }

    [Fact]
    public void Going_to_a_rule_left_out_ends_the_search()
    {
        bool ended = false;
        model.SearchEnded += () => ended = true;
        Search("infantry");
        model.OpenModNamed(First);
        model.ClickPreset(model.Presets.Single(ruleSet => ruleSet.Name == "Speeds"), control: false, shift: false);
        model.GoToRule(2);
        Assert.True(ended);
        Assert.Null(model.Found);
        Assert.Equal("Boats", Selected);
        Assert.Equal("Tanks, Planes, Boats", Lines);
    }

    [Fact]
    public void Looking_in_the_open_mod_only_keeps_every_mod_in_the_list()
    {
        model.Search(new RuleQuery { Words = "quokka", Scope = ModScope.Open });
        Assert.True(model.Shows(AppData.Current.ModStore.Find(Second)!));
        Assert.Equal(1, model.Found!.Mods);
        // another mod opened: the search is in that one now
        model.OpenModNamed(Second);
        Assert.Equal("Quokka Carrier", Lines);
    }

    [Fact]
    public void The_open_mod_is_the_one_seen_open_though_the_search_opened_it()
    {
        Search("infantry");
        Assert.Equal(Second, model.OpenMod.Name);
        model.Search(new RuleQuery { Words = "infantry", Scope = ModScope.Open });
        Assert.Equal(Second, model.OpenMod.Name);
        Assert.Equal("Infantry", Lines);
        Search("");
        Assert.Equal(First + " > Speeds", Open);
    }
}
