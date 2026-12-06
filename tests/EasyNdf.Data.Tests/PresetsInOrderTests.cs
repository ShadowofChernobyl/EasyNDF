using Xunit;

namespace EasyNdf.Data.Tests;

/// <summary>The order a mod's rule sets are listed and run in: no group first, as kept; then group by group, in the order the groups are kept; the Armory's presets first or last, as the mod says.</summary>
public class PresetsInOrderTests
{
    private static ModPreset Set(string name, string? group = null) => new() { Name = name, Group = group };

    [Fact]
    public void RuleSetsOfNoGroupKeepTheOrderTheyAreKeptIn()
    {
        var mod = new Mod { Presets = [Set("Zulu"), Set("Alpha"), Set("Mike")] };
        Assert.Equal(["Zulu", "Alpha", "Mike"], mod.PresetsInOrder().Select(set => set.Name));
    }

    [Fact]
    public void GroupsComeAfterInTheOrderGivenThemEachInItsOwnOrder()
    {
        var mod = new Mod
        {
            Presets = [Set("in B 2", "B"), Set("loose 1"), Set("in A", "A"), Set("in B 1", "B"), Set("loose 2")],
            PresetGroups = [new PresetGroup { Name = "B" }, new PresetGroup { Name = "A" }],
        };
        Assert.Equal(["loose 1", "loose 2", "in B 2", "in B 1", "in A"], mod.PresetsInOrder().Select(set => set.Name));
    }

    [Fact]
    public void ARuleSetWhoseGroupIsGoneCountsAsInNoGroup()
    {
        var mod = new Mod { Presets = [Set("one", "Gone"), Set("two")] };
        Assert.Equal(["one", "two"], mod.PresetsInOrder().Select(set => set.Name));
    }

    private static ModPreset Armory(string name) => new() { Name = name, ArmoryPart = ArmoryPart.Units };

    [Fact]
    public void ArmoryPresetsRunFirstWhenTheModSaysSo()
    {
        var mod = new Mod { ArmoryFirst = true, Presets = [Set("own"), Armory("Units")] };
        Assert.Equal(["Units", "own"], mod.PresetsInOrder().Select(set => set.Name));
    }

    [Fact]
    public void ArmoryPresetsRunLastInAModSavedBeforeTheOrderWasChosen()
    {
        Mod read = ModFiles.Read(ModFiles.ExportText(new Mod { Name = "Old", Presets = [Set("own"), Armory("Units")] }), "mod.json").Single();
        Assert.False(read.ArmoryFirst);
        Assert.Equal(["own", "Units"], read.PresetsInOrder().Select(set => set.Name));
    }

    [Fact]
    public void TheOrderIsKeptInTheModFileAndInABackup()
    {
        var mod = new Mod { Name = "New", ArmoryFirst = true, Presets = [Set("own"), Armory("Units")] };
        Assert.True(ModFiles.Read(ModFiles.ExportText(mod), "mod.json").Single().ArmoryFirst);
        Assert.True(ModFiles.Read(ModFiles.BackupText([mod]), "backup.json").Single().ArmoryFirst);
        Assert.True(mod.DeepCopy().ArmoryFirst);
    }
}
