using EasyNdf.App.Divisions;

namespace EasyNdf.App.Tests;

/// <summary>What − and + do at a veterancy level: to the nearest multiplier that makes another number of units.</summary>
public class VeterancyStepTests
{
    [Theory]
    [InlineData(9, 0.34, 0.39, 0.27)]
    [InlineData(9, 1, 1, 0.94)]
    [InlineData(9, 0.95, 1, 0.94)]
    [InlineData(9, 0, 0.06, 0)]
    [InlineData(9, 0.06, 0.17, 0)]
    [InlineData(1, 0, 0.5, 0)]
    [InlineData(1, 1, 1, 0)]
    // between two hundredths, as a mod can have it
    [InlineData(9, 0.345, 0.39, 0.27)]
    // a level whose card holds no unit: to the first that does, or not offered
    [InlineData(4, 0.05, 0.13, 0)]
    // not 0.35, which is exactly 3.5 units of 10
    [InlineData(10, 0.34, 0.36, 0.24)]
    public void Goes_to_the_nearest_multiplier_that_makes_another_number_of_units(int unitsPerCard, double share, double more, double less)
    {
        Assert.Equal(more, DivisionNames.NextShare([unitsPerCard], share, up: true));
        Assert.Equal(less, DivisionNames.NextShare([unitsPerCard], share, up: false));
    }

    [Fact]
    public void Every_press_changes_the_units_by_one()
    {
        for (int unitsPerCard = 1; unitsPerCard <= 48; unitsPerCard++)
        {
            double share = 0;
            for (int units = 1; units <= unitsPerCard; units++)
            {
                share = DivisionNames.NextShare([unitsPerCard], share, up: true);
                Assert.Equal(units, DivisionNames.UnitsAt(unitsPerCard, share));
                Assert.False(DivisionNames.IsEmptyPack(unitsPerCard, share));
            }
            share = 1;
            for (int units = unitsPerCard - 1; units >= 0; units--)
            {
                share = DivisionNames.NextShare([unitsPerCard], share, up: false);
                Assert.Equal(units, DivisionNames.UnitsAt(unitsPerCard, share));
                Assert.False(DivisionNames.IsEmptyPack(unitsPerCard, share));
            }
            Assert.Equal(0, share);
        }
    }

    [Fact]
    public void Steel_Division_2_goes_to_where_the_units_of_a_phase_change()
    {
        // 3 / 6 / 0 units at 0.5; 12 a card make 7 at 0.55 (6.6), 6 a card make 4 only at 0.59
        Assert.Equal(0.55, DivisionNames.NextShare([6, 12, 0], 0.5, up: true));
        Assert.Equal(0.45, DivisionNames.NextShare([6, 12, 0], 0.5, up: false));
        Assert.Equal(0, DivisionNames.NextShare([6, 12, 0], 0.05, up: false));
    }
}
