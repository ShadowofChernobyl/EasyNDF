using System.Text.Json.Nodes;
using EasyNdf.App.Rules;
using EasyNdf.Data;

namespace EasyNdf.App.Tests;

/// <summary>Rules cut move with a paste, and are only copied by one once Undo has put other mods in place of those they were cut from.</summary>
[Collection(AppModsTests.Name)]
public sealed class CutRulesTests : IDisposable
{
    private const string ModName = "Cut test";

    public CutRulesTests() => AppData.Current.ModStore.Add(new Mod
    {
        Name = ModName,
        Presets = [new ModPreset { Name = "From", Rules = [Rule("Stays"), Rule("Goes")] }, new ModPreset { Name = "To", Rules = [Rule("There")] }],
    });

    public void Dispose()
    {
        if (AppData.Current.ModStore.Find(ModName) is Mod mod) AppData.Current.ModStore.Delete(mod);
    }

    private static JsonObject Rule(string name) => new() { ["Name"] = name, ["Kind"] = "Edit", ["Enabled"] = true, ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray() };

    private static string Names(string ruleSet) =>
        string.Join(",", AppData.Current.ModStore.Find(ModName)!.Presets.Single(preset => preset.Name == ruleSet).Rules.Select(rule => (string?)rule?["Name"]));

    /// <summary>The second rule of the first rule set is cut; returns what the clipboard would hold.</summary>
    private static string Cut(RulesModel model)
    {
        model.OpenModNamed(ModName);
        model.ClickPreset(model.Presets.Single(preset => preset.Name == "From"), control: false, shift: false);
        model.ClickRule(1, control: false, shift: false);
        string text = new JsonArray(model.Rules[1]!.DeepClone()).ToJsonString();
        model.CutSelectedRules(text);
        return text;
    }

    private static void PasteInTheOther(RulesModel model, string text)
    {
        model.ClickPreset(model.Presets.Single(preset => preset.Name == "To"), control: false, shift: false);
        model.PasteOrMove(text);
    }

    [Fact]
    public void A_paste_moves_them_and_their_rule_set_is_told_so_it_stays_in_use()
    {
        var model = new RulesModel();
        string text = Cut(model);
        Assert.Equal("From", model.CutRulesFrom?.Name);
        PasteInTheOther(model, text);
        Assert.Equal("Stays", Names("From"));
        Assert.Equal("There,Goes", Names("To"));
        Assert.Null(model.CutRulesFrom);
    }

    /// <summary>A cut rule stays in its list, where it can still be opened and changed: the clipboard's text is then of an earlier one.</summary>
    [Fact]
    public void One_changed_since_it_was_cut_moves_as_it_is_now()
    {
        var model = new RulesModel();
        string text = Cut(model);
        model.Rules[1]!["Name"] = "Goes, Changed";
        PasteInTheOther(model, text);
        Assert.Equal("Stays", Names("From"));
        Assert.Equal("There,Goes, Changed", Names("To"));
    }

    /// <summary>A rule pasted in beside the open one became the open one, so Cancel wrote the other over it and kept what it was to take back.</summary>
    [Fact]
    public void While_a_rule_is_open_no_rule_or_rule_set_is_pasted()
    {
        var model = new RulesModel();
        string text = Cut(model), ruleSet = RulesModel.TextOf(model.OpenMod, [model.OpenPreset!]);
        model.ForgetCut();
        model.StartEditingRule();
        model.OpenRule!["Name"] = "Half Done";
        foreach (string pasted in new[] { text, ruleSet })
        {
            Assert.False(model.PasteOrMove(pasted));
            Assert.Equal(("Stays,Half Done", 2), (Names("From"), model.Presets.Count));
        }
        model.CancelEditingRule();
        Assert.Equal("Stays,Goes", Names("From"));
        // conditions and actions are for the open rule
        model.StartEditingRule();
        model.PasteOrMove("""[{ "DataTypeToString": "Action", "Target": "Any", "Operator": "Set To", "Value": "1" }]""");
        Assert.Single((JsonArray)model.OpenRule!["Actions"]!);
        model.CancelEditingRule();
    }

    /// <summary>"Close Anyway" says that the changes to the open rule go: a save on the way out kept them.</summary>
    [Fact]
    public void As_the_app_closes_the_open_rule_is_as_it_was_when_its_window_opened()
    {
        var model = new RulesModel();
        Cut(model);
        model.ForgetCut();
        model.NewRule("Edit");
        string made = model.RuleName(model.CurrentRule);
        model.StartEditingRule();
        model.OpenRule!["Name"] = "Half Done";
        model.GiveUpRuleChanges();
        Assert.Equal("Stays,Goes," + made, Names("From"));
    }

    [Fact]
    public void After_Undo_they_are_no_longer_cut_and_a_paste_copies_them()
    {
        var model = new RulesModel();
        string text = Cut(model);
        // as Undo does: every mod gives way to a copy
        AppData.Current.ModStore.Restore([.. AppData.Current.Mods.Select(mod => mod.DeepCopy())]);
        AppData.Current.TellModsChanged();
        model.Refresh();
        Assert.False(model.HasCut);
        PasteInTheOther(model, text);
        Assert.Equal("Stays,Goes", Names("From"));
        Assert.Equal("There,Goes", Names("To"));
    }
}
