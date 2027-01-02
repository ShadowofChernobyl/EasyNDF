using EasyNdf.App.Rules;
using EasyNdf.Data;

namespace EasyNdf.App.Tests;

/// <summary>Shift+click in the Rule Sets list selects what is between the two on screen, where a group's rule sets are under its heading, or folded away.</summary>
[Collection(AppModsTests.Name)]
public sealed class RuleSetSelectionTests : IDisposable
{
    private const string ModName = "Rule set selection test";

    public RuleSetSelectionTests() => AppData.Current.ModStore.Add(new Mod
    {
        Name = ModName,
        PresetGroups = [new PresetGroup { Name = "Group" }],
        Presets = [new ModPreset { Name = "One" }, new ModPreset { Name = "Grouped", Group = "Group" }, new ModPreset { Name = "Two" }, new ModPreset { Name = "Also Grouped", Group = "Group" }],
    });

    public void Dispose()
    {
        if (AppData.Current.ModStore.Find(ModName) is Mod mod) AppData.Current.ModStore.Delete(mod);
    }

    [Theory]
    [InlineData(false, "One", "Two", "One, Two")]
    [InlineData(false, "Two", "Grouped", "Two, Grouped")]
    [InlineData(false, "Also Grouped", "Two", "Two, Grouped, Also Grouped")]
    [InlineData(true, "One", "Two", "One, Two")]
    public void Those_between_the_two_on_screen_are_selected(bool folded, string from, string to, string selected)
    {
        var model = new RulesModel();
        model.OpenModNamed(ModName);
        model.OpenMod.PresetGroups[0] = new PresetGroup { Name = "Group", IsFolded = folded };
        ModPreset Named(string name) => model.Presets.Single(preset => preset.Name == name);
        model.ClickPreset(Named(from), control: false, shift: false);
        model.ClickPreset(Named(to), control: false, shift: true);
        Assert.Equal(selected.Split(", ").Order(), model.SelectedPresets.Select(preset => preset.Name).Order());
    }

    [Fact]
    public void Every_group_folds_and_opens_at_once()
    {
        var model = new RulesModel();
        model.OpenModNamed(ModName);
        model.OpenMod.PresetGroups.Add(new PresetGroup { Name = "Another", IsFolded = true });
        bool[] Folded() => [.. model.OpenMod.PresetGroups.Select(group => group.IsFolded)];
        model.FoldAllPresetGroups(folded: true);
        Assert.DoesNotContain(false, Folded());
        model.FoldAllPresetGroups(folded: false);
        Assert.DoesNotContain(true, Folded());
        // one alone
        model.FoldPresetGroup("Another", folded: true);
        Assert.Equal(1, Folded().Count(folded => folded));
    }

    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 2)]
    public void All_selected_are_those_on_screen(bool folded, int selected)
    {
        var model = new RulesModel();
        model.OpenModNamed(ModName);
        model.OpenMod.PresetGroups[0] = new PresetGroup { Name = "Group", IsFolded = folded };
        model.ClickPreset(model.Presets.Single(preset => preset.Name == "One"), control: false, shift: false);
        model.SelectAllPresets();
        Assert.Equal(selected, model.SelectedPresets.Count);
    }
}
