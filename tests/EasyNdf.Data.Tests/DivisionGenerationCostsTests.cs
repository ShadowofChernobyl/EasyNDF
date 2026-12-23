using EasyNdf.Data.Divisions;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Tests;

public class DivisionGenerationCostsTests
{
    [Fact]
    public void WarnoGenerationGivesDefenseNoSlots()
    {
        var generation = new DivisionGeneration { Slots = 80 };
        Dictionary<string, List<int>> costs = generation.Costs();
        Assert.Empty(costs["Defense"]);
        Assert.Equal(80, costs["Tanks"].Count);
        // points stay slots times nine categories
        Assert.Equal(720, generation.ActivationPoints);
    }

    [Fact]
    public void SavedGenerationLosesItsDefenseSlots()
    {
        var generation = new DivisionGeneration { Slots = 80 };
        Dictionary<string, List<int>> costs = generation.Costs();
        costs["Defense"] = [.. Enumerable.Repeat(1, 80)];
        var mod = new Mod { Name = "Test" };
        mod.Divisions.Add(new ModDivision { Descriptor = "D", IsNew = true, Generation = generation, Costs = costs });
        Assert.True(DivisionGeneration.ClearEmptyCategories(mod));
        Assert.Empty(mod.Divisions[0].Costs!["Defense"]);
        Assert.Equal(80, mod.Divisions[0].Costs!["Tanks"].Count);
        Assert.False(DivisionGeneration.ClearEmptyCategories(mod));
    }
}
