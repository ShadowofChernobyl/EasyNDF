using EasyNdf.App.Divisions;
using EasyNdf.Data.Divisions;

namespace EasyNdf.App.Tests;

/// <summary>What the pop-ups of a division's cards give each of several units selected.</summary>
public class SeveralUnitsTests
{
    private static DivisionUnit Unit(string name, int cards, int perCard, double[] shares, params string[] transports) => new()
    {
        Unit = name, Cards = cards, UnitsPerCard = perCard, VeterancyMultipliers = shares, Transports = transports, AvailableWithoutTransport = transports.Length == 0,
    };

    private static readonly DivisionUnit Squad = Unit("Squad", 2, 8, [0, 1, 0.64, 0], "Truck", "Helicopter"), Gun = Unit("Gun", 1, 1, [1, 0.5, 0, 0], "Lifter");

    private static IReadOnlySet<string> Set(params string[] names) => new HashSet<string>(names);

    private static readonly string[] Offered = ["APC", "Truck", "Helicopter", "Lifter"];

    [Fact]
    public void A_number_given_goes_to_each_unit_and_the_others_keep_their_own()
    {
        DivisionUnit squad = DivisionUnitPopup.WithGiven(Squad, cards: 3, unitsPerCard: null, [], [null, null, null, null]);
        DivisionUnit gun = DivisionUnitPopup.WithGiven(Gun, cards: 3, unitsPerCard: null, [], [null, null, null, null]);

        Assert.Equal((3, 8), (squad.Cards, squad.UnitsPerCard));
        Assert.Equal((3, 1), (gun.Cards, gun.UnitsPerCard));
        Assert.Equal([0, 1, 0.64, 0], squad.VeterancyMultipliers);
        Assert.Equal([1, 0.5, 0, 0], gun.VeterancyMultipliers);
        Assert.Equal(["Lifter"], gun.Transports);
        // nothing given changes nothing
        Assert.True(ModDivision.IsSameRule(Squad, DivisionUnitPopup.WithGiven(Squad, null, null, [], [null, null, null, null])));
    }

    [Fact]
    public void A_multiplier_that_leaves_a_units_card_empty_is_raised_for_that_unit_alone()
    {
        double?[] given = [null, null, null, 0.1];

        // 8 units per card: 0.1 makes one; 1 unit per card: it needs half
        Assert.Equal(0.1, DivisionUnitPopup.WithGiven(Squad, null, null, [], given).VeterancyMultipliers[3]);
        Assert.Equal(0.5, DivisionUnitPopup.WithGiven(Gun, null, null, [], given).VeterancyMultipliers[3]);
        // fewer units per card, its multipliers kept: the same
        Assert.Equal([0, 1, 0.64, 0], DivisionUnitPopup.WithGiven(Squad, null, 1, [], [null, null, null, null]).VeterancyMultipliers);
        Assert.Equal(0.25, DivisionUnitPopup.WithGiven(Unit("Team", 1, 8, [1, 0.1]), null, 2, [], [null, null]).VeterancyMultipliers[1]);
    }

    [Fact]
    public void Steel_Division_2s_units_per_card_are_given_phase_by_phase()
    {
        var tank = new DivisionUnit { Unit = "Tank", Cards = 1, UnitsPerCardByPhase = [2, 4, 6], VeterancyMultipliers = [1, 0.1] };

        DivisionUnit changed = DivisionUnitPopup.WithGiven(tank, null, null, [null, 5, null], [null, 0.2]);

        Assert.Null(changed.UnitsPerCard);
        Assert.Equal([2, 5, 6], changed.UnitsPerCardByPhase);
        Assert.Equal([1, 0.2], changed.VeterancyMultipliers);
    }

    [Fact]
    public void A_transport_ticked_goes_to_the_units_that_can_ride_in_it_and_those_not_clicked_stay()
    {
        var given = new Dictionary<string, bool> { ["APC"] = true, ["Truck"] = false };

        DivisionUnit squad = DivisionTransportPopup.WithGiven(Squad, Set("APC", "Truck", "Helicopter"), given, Offered, null);
        DivisionUnit gun = DivisionTransportPopup.WithGiven(Gun, Set("Lifter"), given, Offered, null);

        // what it had keeps its order, what is given comes after it
        Assert.Equal(["Helicopter", "APC"], squad.Transports);
        Assert.Equal(["Lifter"], gun.Transports);
        Assert.False(squad.AvailableWithoutTransport);
        Assert.True(ModDivision.IsSameRule(Gun, gun));
        Assert.True(DivisionTransportPopup.WithGiven(Gun, Set("Lifter"), given, Offered, true).AvailableWithoutTransport);
    }

    [Fact]
    public void A_transport_ticked_again_changes_nothing_for_a_unit_that_has_it()
    {
        var given = new Dictionary<string, bool> { ["Truck"] = true, ["Helicopter"] = true };

        Assert.True(ModDivision.IsSameRule(Squad, DivisionTransportPopup.WithGiven(Squad, Set("APC", "Truck", "Helicopter"), given, Offered, false)));
    }
}
