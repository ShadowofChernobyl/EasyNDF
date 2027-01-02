using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

public class BattlegroupTests
{
    // ---- made-up decks for the made-up divisions of DivisionReaderTests ----

    internal const string Decks = """
        // Ne pas éditer
        export Descriptor_Deck_US_Armored_multi is TDeckDescriptor
        (
            DeckDivision = $/GFX/Division/Descriptor_Deck_Division_US_Armored_multi
            DeckName = "DECKNAME"
            DeckPackList =
            [
                ~/Descriptor_Deck_Pack_Tank_US_1_1,
                ~/Descriptor_Deck_Pack_Rifles_US_Humvee_US_0_1,
                ~/Descriptor_Deck_Pack_Missing_US_0_1,
                ~/Descriptor_Deck_Pack_Tank_US_1_1,
            ]
        )
        export Descriptor_Deck_US_Armored_solo_Mission is TDeckDescriptor
        (
            DeckDivision = $/GFX/Division/Descriptor_Deck_Division_US_Armored_solo
            DeckName = "MISSION"
            DeckPackList = [ ~/Descriptor_Deck_Pack_Tank_US_1_1 ]
        )
        """;

    internal const string DeckPacks = """
        Descriptor_Deck_Pack_Tank_US_1_1 is DeckPackDescriptor
        (
            Xp = 1
            Unit = $/GFX/Unit/Descriptor_Unit_Tank_US
            Number = 1
        )

        Descriptor_Deck_Pack_Rifles_US_Humvee_US_0_1 is DeckPackDescriptor
        (
            Transport = $/GFX/Unit/Descriptor_Unit_Humvee_US
            Unit = $/GFX/Unit/Descriptor_Unit_Rifles_US
            Number = 1
        )
        """;

    private static List<Division> ReadMadeUp(TemporaryFolder temp, List<string> problems)
    {
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, new Dictionary<string, string>
        {
            ["Generated/Gameplay/Decks/Divisions.ndf"] = DivisionReaderTests.WarnoDivisions,
            ["Generated/Gameplay/Decks/DivisionRules.ndf"] = DivisionReaderTests.WarnoDivisionRules,
            ["Generated/Gameplay/Decks/DivisionCostMatrix.ndf"] = DivisionReaderTests.WarnoCosts,
            ["Generated/Gameplay/Decks/Decks.ndf"] = Decks,
            ["Generated/Gameplay/Decks/DeckPacks.ndf"] = DeckPacks,
        });
        using var gameData = new GameDataFiles(zip, null);
        return DivisionReader.Read(gameData, GameTexts.FromPairs([("DECKNAME", "1ST ARMORED OFFICIAL BATTLEGROUP")]), problems);
    }

    [Fact]
    public void A_division_players_can_pick_has_its_official_battlegroup_with_its_cards_in_order()
    {
        using var temp = new TemporaryFolder();
        var problems = new List<string>();
        List<Division> divisions = ReadMadeUp(temp, problems);

        Battlegroup? battlegroup = divisions[0].Battlegroup;
        Assert.NotNull(battlegroup);
        Assert.Equal(("Descriptor_Deck_US_Armored_multi", "DECKNAME", "1ST ARMORED OFFICIAL BATTLEGROUP"),
            (battlegroup.Descriptor, battlegroup.NameToken, battlegroup.Name));
        // a card without Xp is at the lowest level, and one without Transport has none
        Assert.Equal(
            [
                new BattlegroupCard("Descriptor_Unit_Tank_US", 1, null),
                new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, "Descriptor_Unit_Humvee_US"),
                new BattlegroupCard("Descriptor_Unit_Tank_US", 1, null),
            ],
            battlegroup.Cards);
        // a card DeckPacks.ndf does not have is left out, and said
        Assert.Equal(["Decks.ndf, Descriptor_Deck_US_Armored_multi: Descriptor_Deck_Pack_Missing_US_0_1 is not in DeckPacks.ndf"], problems);
        // a scripted mission's deck names a division no player can pick: it is no Official Battlegroup
        Assert.Null(divisions[1].Battlegroup);
    }

    // ---- the checks ----

    private static readonly Dictionary<string, string> Types = new()
    {
        ["Descriptor_Unit_Tank_US"] = "Tanks", ["Descriptor_Unit_Rifles_US"] = "Infantry", ["Descriptor_Unit_Leopard_BEL"] = "Tanks",
    };

    /// <summary>The made-up armored division, with infantry costs added: 1, 1, 2.</summary>
    private static Division MadeUpDivision()
    {
        using var temp = new TemporaryFolder();
        Division division = ReadMadeUp(temp, []).First();
        var costs = division.Costs.ToDictionary(cost => cost.Key, cost => cost.Value);
        costs["Infantry"] = [1, 1, 2];
        return division with { Costs = costs };
    }

    private static List<BattlegroupProblem> Check(params BattlegroupCard[] cards) =>
        BattlegroupCheck.Problems(cards, MadeUpDivision(), unit => Types.GetValueOrDefault(unit));

    [Fact]
    public void Cards_that_fit_the_division_have_no_problem()
    {
        Assert.Empty(Check(
            new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null),
            new BattlegroupCard("Descriptor_Unit_Rifles_US", 2, "Descriptor_Unit_Bradley_US")));
    }

    [Fact]
    public void A_card_the_division_does_not_allow_is_a_problem_of_that_card()
    {
        List<BattlegroupProblem> problems = Check(
            new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null),
            new BattlegroupCard("Descriptor_Unit_Leopard_BEL", 1, null),
            new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, null),
            new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, "Descriptor_Unit_Truck_US"),
            new BattlegroupCard("Descriptor_Unit_Tank_US", 3, null));

        Assert.Equal(
            [
                new BattlegroupProblem(BattlegroupProblemKind.UnitNotInDivision, [1], "Descriptor_Unit_Leopard_BEL"),
                new BattlegroupProblem(BattlegroupProblemKind.NeedsTransport, [2], "Descriptor_Unit_Rifles_US"),
                new BattlegroupProblem(BattlegroupProblemKind.TransportNotAllowed, [3], "Descriptor_Unit_Rifles_US", Transport: "Descriptor_Unit_Truck_US"),
                // the tank's fourth level has a share of 0: not offered
                new BattlegroupProblem(BattlegroupProblemKind.VeterancyNotOffered, [4], "Descriptor_Unit_Tank_US", Count: 3),
            ],
            problems,
            new ProblemComparer());
    }

    [Fact]
    public void Too_many_cards_of_a_unit_or_a_type_and_too_many_points_are_problems()
    {
        // the division allows 6 tank cards, its tanks cost 1, 1, 1, 2 (4 cards), and it has 50 points
        var tank = new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null);
        List<BattlegroupProblem> problems = Check(tank, tank, tank, tank, tank, tank, tank);

        Assert.Equal(
            [
                new BattlegroupProblem(BattlegroupProblemKind.TooManyCardsOfUnit, [0, 1, 2, 3, 4, 5, 6], "Descriptor_Unit_Tank_US", 7, 6),
                new BattlegroupProblem(BattlegroupProblemKind.TooManyCardsOfType, [0, 1, 2, 3, 4, 5, 6], "Tanks", 7, 4),
            ],
            problems,
            new ProblemComparer());
    }

    [Fact]
    public void Points_are_each_type_s_costs_in_turn()
    {
        Division division = MadeUpDivision();
        var tank = new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null);
        var rifles = new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, "Descriptor_Unit_Humvee_US");

        // tanks: 1 + 1 + 1 + 2; infantry: 1 + 1
        Assert.Equal(7, BattlegroupCheck.Points([tank, rifles, tank, tank, rifles, tank], division, unit => Types.GetValueOrDefault(unit)));
        Assert.Equal(
            [new BattlegroupProblem(BattlegroupProblemKind.TooManyPoints, [], Count: 1, Allowed: 0)],
            BattlegroupCheck.Problems([tank], division with { ActivationPoints = 0 }, unit => Types.GetValueOrDefault(unit)),
            new ProblemComparer());
    }

    [Fact]
    public void Delete_takes_the_card_clicked_and_with_several_units_every_card_of_theirs()
    {
        var tank = new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null);
        var rifles = new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, "Descriptor_Unit_Humvee_US");
        IReadOnlyList<BattlegroupCard> cards = [tank, rifles, tank, tank, rifles];
        HashSet<string> tanks = [tank.Unit], both = [tank.Unit, rifles.Unit];

        Assert.Equal([2], Battlegroup.PlacesSelected(cards, tanks, clicked: 2));
        // the card clicked last is another unit's, or was none: its unit's last card
        Assert.Equal([3], Battlegroup.PlacesSelected(cards, tanks, clicked: 1));
        Assert.Equal([3], Battlegroup.PlacesSelected(cards, tanks, clicked: null));
        Assert.Equal([0, 1, 2, 3, 4], Battlegroup.PlacesSelected(cards, both, clicked: 2));
        // a unit selected in the Unit pane that has no card here
        Assert.Empty(Battlegroup.PlacesSelected(cards, new HashSet<string> { "Descriptor_Unit_Humvee_US" }, clicked: 2));
    }

    // ---- the cards a change to the division leaves no place for ----

    private const string Tank = "Descriptor_Unit_Tank_US", Rifles = "Descriptor_Unit_Rifles_US", Humvee = "Descriptor_Unit_Humvee_US", Bradley = "Descriptor_Unit_Bradley_US";

    /// <summary>The cards of the battlegroup below: tanks at 0, 2 and 3, infantry at 1 (in a Humvee) and 4 (in a Bradley). They cost 1 + 1 + 1 and 1 + 1 points.</summary>
    private static readonly BattlegroupCard[] Five = [new(Tank, 0, null), new(Rifles, 0, Humvee), new(Tank, 1, null), new(Tank, 2, null), new(Rifles, 1, Bradley)];

    private static Division With(Division division, params BattlegroupCard[] cards) => division with { Battlegroup = division.Battlegroup! with { Cards = cards } };

    /// <summary>The places of the cards that go as the division changes, and why.</summary>
    private static List<(int Place, BattlegroupCardReason Reason)> Going(Func<Division, Division> change, params BattlegroupCard[] cards)
    {
        Division before = With(MadeUpDivision(), cards.Length == 0 ? Five : cards);
        return [.. BattlegroupFit.NoLongerFitting(before, change(before), unit => Types.GetValueOrDefault(unit)).Select(card => (card.Place, card.Reason))];
    }

    private static Division Changed(Division division, string unit, Func<DivisionUnit, DivisionUnit> change) =>
        division with { Units = [.. division.Units.Select(each => each.Unit == unit ? change(each) : each)] };

    private static Division Costing(Division division, string type, params int[] costs) =>
        division with { Costs = new Dictionary<string, IReadOnlyList<int>>(division.Costs) { [type] = costs } };

    [Fact]
    public void Cards_of_a_unit_taken_out_of_the_division_go()
    {
        Assert.Equal([(1, BattlegroupCardReason.UnitGone), (4, BattlegroupCardReason.UnitGone)], Going(division => division with { Units = [.. division.Units.Where(unit => unit.Unit != Rifles)] }));
        Assert.Empty(Going(division => division with { Name = "Another Name" }));
    }

    [Fact]
    public void A_card_whose_transport_or_veterancy_the_division_no_longer_offers_goes()
    {
        Assert.Equal([(1, BattlegroupCardReason.TransportGone)], Going(division => Changed(division, Rifles, rule => rule with { Transports = [Bradley] })));
        Assert.Equal([(3, BattlegroupCardReason.VeterancyGone)], Going(division => Changed(division, Tank, rule => rule with { VeterancyMultipliers = [1.0, 0.6, 0, 0] })));
        // taken away, with the unit allowed on foot, as Take Every Unit's Transports Away does
        Assert.Equal([(1, BattlegroupCardReason.TransportGone), (4, BattlegroupCardReason.TransportGone)], Going(division => Changed(division, Rifles, rule => rule with { Transports = [], AvailableWithoutTransport = true })));
        // on foot before, and now only in a transport
        Division onFoot = Changed(With(MadeUpDivision(), new BattlegroupCard(Rifles, 0, null)), Rifles, rule => rule with { AvailableWithoutTransport = true });
        Assert.Equal([new BattlegroupCardGone(0, Rifles, BattlegroupCardReason.NeedsTransport)],
            BattlegroupFit.NoLongerFitting(onFoot, Changed(onFoot, Rifles, rule => rule with { AvailableWithoutTransport = false }), unit => Types.GetValueOrDefault(unit)));
    }

    [Fact]
    public void With_fewer_cards_of_a_unit_or_a_type_its_last_ones_go()
    {
        Assert.Equal([(3, BattlegroupCardReason.NoRoom)], Going(division => Changed(division, Tank, rule => rule with { Cards = 2 })));
        Assert.Equal([(2, BattlegroupCardReason.NoRoom), (3, BattlegroupCardReason.NoRoom)], Going(division => Costing(division, "Tanks", 1)));
        // both at once: the one that goes for its unit makes room in its type
        Assert.Equal([(3, BattlegroupCardReason.NoRoom)], Going(division => Costing(Changed(division, Tank, rule => rule with { Cards = 2 }), "Tanks", 1, 1)));
    }

    [Fact]
    public void Past_the_points_the_last_card_of_the_type_that_became_dearer_goes_until_the_rest_fits()
    {
        Division Short(Division division) => division with { ActivationPoints = 5 };
        // five points for five cards: tanks at 2, 2, 3 cost 9 with the infantry, 6 without the last one, 4 without the last two
        Assert.Equal([(2, BattlegroupCardReason.NoRoom), (3, BattlegroupCardReason.NoRoom)], [.. BattlegroupFit.NoLongerFitting(With(Short(MadeUpDivision()), Five), Costing(With(Short(MadeUpDivision()), Five), "Tanks", 2, 2, 3),
            unit => Types.GetValueOrDefault(unit)).Select(card => (card.Place, card.Reason))]);
        // fewer points with the costs as they were: the dearest last card of any type, the later one when two cost the same
        Assert.Equal([(4, BattlegroupCardReason.NoRoom)], Going(division => division with { ActivationPoints = 4 }));
        Assert.Equal([(3, BattlegroupCardReason.NoRoom), (4, BattlegroupCardReason.NoRoom)], Going(division => division with { ActivationPoints = 3 }));
    }

    /// <summary>The places of the cards that go as a unit moves to another tab, in a division changed with it or not.</summary>
    private static List<int> GoingAsItMoves(string unit, string tab, Func<Division, Division>? change = null, params BattlegroupCard[] cards)
    {
        Division before = With(MadeUpDivision(), cards.Length == 0 ? Five : cards), after = change?.Invoke(before) ?? before;
        IReadOnlyList<BattlegroupCardGone> gone = BattlegroupFit.NoLongerFitting(before, after, each => each == unit ? tab : Types.GetValueOrDefault(each), each => Types.GetValueOrDefault(each));
        Assert.All(gone, card => Assert.Equal(BattlegroupCardReason.NoRoom, card.Reason));
        // what is left fits
        Assert.Empty(BattlegroupCheck.Problems([.. before.Battlegroup!.Cards.Where((_, place) => gone.All(card => card.Place != place))], after, each => each == unit ? tab : Types.GetValueOrDefault(each)));
        return [.. gone.Select(card => card.Place)];
    }

    [Fact]
    public void Of_a_unit_moved_to_another_tab_its_own_cards_go_as_many_as_its_new_tab_has_no_room_for()
    {
        // infantry has room for three cards: with its own two, one of the three tank cards fits
        Assert.Equal([2, 3], GoingAsItMoves(Tank, "Infantry"));
        // a tab without a row has room for none, and one with enough for all takes none out
        Assert.Equal([0, 2, 3], GoingAsItMoves(Tank, "AT"));
        Assert.Empty(GoingAsItMoves(Tank, "AT", division => Costing(division, "AT", 1, 1, 1)));
        Assert.Equal([3], GoingAsItMoves(Tank, "AT", division => Costing(division, "AT", 1, 1)));
    }

    [Fact]
    public void Past_the_points_a_moved_units_own_card_goes_and_no_other_units()
    {
        // the infantry comes first and stays, though its tab is the one that is too dear
        Division Dear(Division division) => Costing(division, "Infantry", 1, 1, 9, 9, 9) with { ActivationPoints = 6 };
        List<int> gone = [.. BattlegroupFit.NoLongerFitting(Dear(With(MadeUpDivision(), Five)), Dear(With(MadeUpDivision(), Five)), each => each == Tank ? "Infantry" : Types.GetValueOrDefault(each), each => Types.GetValueOrDefault(each))
            .Select(card => card.Place)];
        Assert.Equal([0, 2, 3], gone);
        // moved back, nothing is too much
        Assert.Empty(BattlegroupFit.NoLongerFitting(With(MadeUpDivision(), Five), With(MadeUpDivision(), Five), each => Types.GetValueOrDefault(each), each => Types.GetValueOrDefault(each)));
    }

    [Fact]
    public void What_did_not_fit_before_the_change_stays()
    {
        // put there by hand: five tank cards for four places, one in a transport it never had
        BattlegroupCard[] cards = [new(Tank, 0, null), new(Tank, 0, null), new(Tank, 0, null), new(Tank, 0, null), new(Tank, 0, null), new(Rifles, 0, "Descriptor_Unit_Truck_US")];
        Assert.Empty(Going(division => Costing(division, "Tanks", 1, 1), cards));
        Assert.Empty(Going(division => Changed(division, Rifles, rule => rule with { Transports = [Bradley] }), cards));
        // and what does goes all the same
        Assert.Equal([(0, BattlegroupCardReason.UnitGone), (1, BattlegroupCardReason.UnitGone), (2, BattlegroupCardReason.UnitGone), (3, BattlegroupCardReason.UnitGone), (4, BattlegroupCardReason.UnitGone)], Going(division => division with { Units = [.. division.Units.Where(unit => unit.Unit != Tank)] }, cards));
    }

    [Fact]
    public void A_change_to_the_cards_themselves_takes_none_out()
    {
        Division NoRifles(Division division) => division with { Units = [.. division.Units.Where(unit => unit.Unit != Rifles)] };
        Assert.Empty(Going(division => NoRifles(With(division, [.. Five, new BattlegroupCard(Rifles, 0, Humvee)]))));
        // disabled, or chosen anew from the units at each change
        Assert.Empty(Going(division => NoRifles(division) with { Battlegroup = null }));
        Assert.Empty(Going(division => NoRifles(division) with { Battlegroup = division.Battlegroup! with { Generated = [] } }));
    }

    /// <summary>Compares problems by value, their lists of cards included.</summary>
    private sealed class ProblemComparer : IEqualityComparer<BattlegroupProblem>
    {
        public bool Equals(BattlegroupProblem? one, BattlegroupProblem? other) =>
            one is not null && other is not null && one.Cards.SequenceEqual(other.Cards)
            && (one.Kind, one.Subject, one.Count, one.Allowed, one.Transport) == (other.Kind, other.Subject, other.Count, other.Allowed, other.Transport);

        public int GetHashCode(BattlegroupProblem problem) => problem.Kind.GetHashCode();
    }
}
