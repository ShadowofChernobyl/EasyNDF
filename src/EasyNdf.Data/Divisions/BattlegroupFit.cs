namespace EasyNdf.Data.Divisions;

/// <summary>Why a card no longer fits its division.</summary>
public enum BattlegroupCardReason
{
    /// <summary>The division no longer has its unit.</summary>
    UnitGone,

    /// <summary>The division no longer lets its unit ride in its transport.</summary>
    TransportGone,

    /// <summary>It has no transport, and the division now has its unit only in one.</summary>
    NeedsTransport,

    /// <summary>The division no longer offers its veterancy.</summary>
    VeterancyGone,

    /// <summary>Too many cards of its unit or type, or more activation points than the division has.</summary>
    NoRoom,
}

/// <summary>A card a change to its division leaves no place for in the Official Battlegroup.</summary>
/// <param name="Place">Its place in the battlegroup.</param>
/// <param name="Unit">Its unit's descriptor.</param>
/// <param name="Reason">Why it does not fit any more.</param>
public sealed record BattlegroupCardGone(int Place, string Unit, BattlegroupCardReason Reason);

/// <summary>
/// The cards a change to a division, or to the tab units are in, leaves no place for in its Official Battlegroup: GenerateMod
/// stops on them, so the Armory takes them out with the change.
/// </summary>
public static class BattlegroupFit
{
    /// <summary>
    /// The cards that fitted the division before a change and no longer do, in the order of the cards: those whose unit,
    /// transport or veterancy the division no longer has; then, of a unit or type it allows fewer cards of, the last ones;
    /// then, when the cards cost more points than it has, the last card of the types that became dearer, the dearest first.
    /// Of units moved to another tab, their own cards go before any other unit's: their going makes room for the rest.
    /// What did not fit before the change is left as it is: it was put there by hand, and the battlegroup's view says it.
    /// </summary>
    /// <param name="before">The division before the change, as it is shown.</param>
    /// <param name="after">The division after it.</param>
    /// <param name="typeOf">A unit's type (its factory, "Tanks") after the change, by its descriptor; null when the unit is not known.</param>
    /// <param name="typeBefore">Its type before, when the change moves units to another tab; null for a change that moves none.</param>
    /// <returns>None when the change is to the cards themselves, or when the cards are chosen anew from the units (<see cref="Battlegroup.Generated"/>).</returns>
    public static IReadOnlyList<BattlegroupCardGone> NoLongerFitting(Division before, Division after, Func<string, string?> typeOf, Func<string, string?>? typeBefore = null)
    {
        Func<string, string?> typeWas = typeBefore ?? typeOf;
        if (before.Battlegroup is not { Cards: { Count: > 0 } cards } || after.Battlegroup is not { Generated: null } now || !cards.SequenceEqual(now.Cards)) return [];
        var left = new List<int>(Enumerable.Range(0, cards.Count));
        var gone = new SortedDictionary<int, BattlegroupCardReason>();
        void TakeOut(int place, BattlegroupCardReason reason = BattlegroupCardReason.NoRoom)
        {
            left.Remove(place);
            gone[place] = reason;
        }

        bool IsMoved(int place) => typeWas(cards[place].Unit) != typeOf(cards[place].Unit);

        HashSet<int> wrongBefore = [.. ProblemsOfOneCard(cards, before, typeWas).Select(problem => problem.Cards[0])];
        foreach (BattlegroupProblem problem in ProblemsOfOneCard(cards, after, typeOf))
            if (!wrongBefore.Contains(problem.Cards[0])) TakeOut(problem.Cards[0], ReasonOf(problem.Kind));

        TakeOutPast(card => card.Unit, card => card.Unit, CardsOfUnit);
        TakeOutPast(card => typeWas(card.Unit) ?? "", card => typeOf(card.Unit) ?? "", CardsOfType);

        if (after.ActivationPoints is int points && (before.ActivationPoints is not int had || BattlegroupCheck.Points(cards, before, typeWas) <= had))
            while (BattlegroupCheck.Points([.. left.Select(place => cards[place])], after, typeOf) > points
                && (LastOfDearest(IsMoved, _ => true) ?? LastOfDearest(_ => true, type => !CostsOf(before, type).SequenceEqual(CostsOf(after, type))) ?? LastOfDearest(_ => true, _ => true)) is int place)
                TakeOut(place);

        return [.. gone.Select(each => new BattlegroupCardGone(each.Key, cards[each.Key].Unit, each.Value))];

        // of each unit, or type, whose cards were not too many before the change: the last ones, past what it has room for now,
        // those of the units moved before the others
        void TakeOutPast(Func<BattlegroupCard, string> keyBefore, Func<BattlegroupCard, string> keyOf, Func<Division, string, int> roomFor)
        {
            foreach (string key in left.Select(place => keyOf(cards[place])).Distinct().ToList())
                if (key != "" && cards.Count(card => keyBefore(card) == key) <= roomFor(before, key))
                    foreach (int place in left.Where(place => keyOf(cards[place]) == key).OrderBy(IsMoved).Skip(roomFor(after, key)).ToList()) TakeOut(place);
        }

        // the last card that may go of the type whose last card costs the most, the later one of two that cost the same
        int? LastOfDearest(Func<int, bool> mayGo, Func<string, bool> isAmong) => left
            .GroupBy(place => typeOf(cards[place].Unit) ?? "")
            .Where(type => isAmong(type.Key) && type.Any(mayGo))
            .Select(type => (Place: type.Last(mayGo), Cost: CostsOf(after, type.Key).ElementAtOrDefault(type.Count() - 1)))
            .OrderByDescending(last => last.Cost).ThenByDescending(last => last.Place)
            .Select(last => (int?)last.Place)
            .FirstOrDefault();
    }

    private static BattlegroupCardReason ReasonOf(BattlegroupProblemKind kind) => kind switch
    {
        BattlegroupProblemKind.UnitNotInDivision => BattlegroupCardReason.UnitGone,
        BattlegroupProblemKind.TransportNotAllowed => BattlegroupCardReason.TransportGone,
        BattlegroupProblemKind.NeedsTransport => BattlegroupCardReason.NeedsTransport,
        BattlegroupProblemKind.VeterancyNotOffered => BattlegroupCardReason.VeterancyGone,
        _ => BattlegroupCardReason.NoRoom,
    };

    /// <summary>What is wrong with single cards: their unit, transport or veterancy.</summary>
    private static IEnumerable<BattlegroupProblem> ProblemsOfOneCard(IReadOnlyList<BattlegroupCard> cards, Division division, Func<string, string?> typeOf) =>
        BattlegroupCheck.Problems(cards, division, typeOf).Where(problem => problem.Kind
            is BattlegroupProblemKind.UnitNotInDivision or BattlegroupProblemKind.NeedsTransport or BattlegroupProblemKind.TransportNotAllowed or BattlegroupProblemKind.VeterancyNotOffered);

    /// <summary>How many cards of a unit a division allows.</summary>
    private static int CardsOfUnit(Division division, string unit) => division.Units.FirstOrDefault(each => each.Unit == unit)?.Cards ?? 0;

    /// <summary>How many cards of a type a division has room for.</summary>
    private static int CardsOfType(Division division, string type) => CostsOf(division, type).Count;

    private static IReadOnlyList<int> CostsOf(Division division, string type) => division.Costs.TryGetValue(type, out IReadOnlyList<int>? costs) ? costs : [];
}
