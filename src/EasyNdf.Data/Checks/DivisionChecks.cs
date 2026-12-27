using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>A unit a division has (TDeckUniteRule), as DivisionRules.ndf writes it.</summary>
internal sealed record RuleFacts(string Unit, IReadOnlyList<string> Transports, bool WithoutTransport, int Cards, double PerCard, IReadOnlyList<double> Shares)
{
    /// <summary>The units a card gives at a veterancy, as the game rounds them; 0 when it is not offered.</summary>
    public int UnitsAt(int veterancy) => veterancy >= 0 && veterancy < Shares.Count ? (int)Math.Round(PerCard * Shares[veterancy], MidpointRounding.AwayFromZero) : 0;
}

/// <summary>A division (TDeckDivisionDescriptor).</summary>
internal sealed record DivisionFacts(string Name, string? Rule, string? Matrix, int Points, IReadOnlyList<string> Signature, string? Type);

/// <summary>A battlegroup's card (DeckPackDescriptor).</summary>
internal sealed record CardFacts(string Unit, string? Transport, int Veterancy, int Units);

/// <summary>A ready-made battlegroup (TDeckDescriptor): its division, and its cards by name or as it writes them.</summary>
internal sealed record DeckFacts(string Name, string Division, IReadOnlyList<string> Cards, IReadOnlyList<CardFacts> OwnCards);

/// <summary>The divisions and ready-made battlegroups, as WARNO goes through them when it makes a mod. Those of the game keep to all of it.</summary>
internal sealed class DivisionChecks
{
    public const string RulesFile = "DivisionRules.ndf", DivisionsFile = "Divisions.ndf", DecksFile = "Decks.ndf", CardsFile = "DeckPacks.ndf",
        NumbersFile = "DeckSerializer.ndf", CostsFile = "DivisionCostMatrix.ndf", TypesFile = "DivisionTypes.ndf";

    /// <summary>The files read; the units come beside them.</summary>
    public static IReadOnlyList<string> Files { get; } = [RulesFile, DivisionsFile, DecksFile, CardsFile, NumbersFile, CostsFile, TypesFile];

    /// <summary>Each division's units, by the name of its list; null when it is not known.</summary>
    public Dictionary<string, List<RuleFacts>>? Rules { get; init; }

    public Dictionary<string, DivisionFacts>? Divisions { get; init; }

    public List<DeckFacts>? Decks { get; init; }

    public Dictionary<string, CardFacts>? Cards { get; init; }

    /// <summary>The units, and the divisions, with a number for deck codes.</summary>
    public HashSet<string>? Numbered { get; init; }

    /// <summary>What a card of each Armory tab costs, by the name of the list of costs: the first card's cost, the second's…</summary>
    public Dictionary<string, Dictionary<string, List<int>>>? Costs { get; init; }

    /// <summary>The division types.</summary>
    public HashSet<string>? Types { get; init; }

    /// <summary>Reads the files; one there is no text of is not checked, nor what needs it.</summary>
    public static DivisionChecks From(Func<string, string?> textOf)
    {
        static Dictionary<string, T>? ByName<T>(string? text, Func<Declaration, T?> read) where T : class
        {
            if (text is null) return null;
            var made = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach ((string name, T value) in Reading.Of(text, declaration => declaration.IsUnnamed || read(declaration) is not T value ? null : Tuple.Create(declaration.Name, value)).Select(each => (each.Item1, each.Item2)))
                made[name] = value;
            return made;
        }
        return new DivisionChecks
        {
            Rules = ByName(textOf(RulesFile), declaration => declaration.Value is ObjectValue { TypeName: "TDeckDivisionRule" } rule
                ? rule.Of("UnitRuleList").Items().OfType<ObjectValue>().Select(ReadRule).OfType<RuleFacts>().ToList() : null),
            Divisions = ByName(textOf(DivisionsFile), declaration => declaration.Value is ObjectValue { TypeName: "TDeckDivisionDescriptor" } division
                ? new DivisionFacts(declaration.Name, division.Of("DivisionRule").Name(), division.Of("CostMatrix").Name(), division.Of("MaxActivationPoints").Whole() ?? 0,
                    [.. division.Of("StandoutUnits").Items().Select(Reading.Name).OfType<string>()], division.Of("TypeToken").Text()) : null),
            Decks = textOf(DecksFile) is string decks ? Reading.Of(decks, ReadDeck) : null,
            Cards = ByName(textOf(CardsFile), declaration => declaration.Value is ObjectValue card ? ReadCard(card) : null),
            Numbered = textOf(NumbersFile) is string numbers ? [.. Reading.Of(numbers, declaration => declaration.Value is ObjectValue entries
                ? new[] { "UnitIds", "DivisionIds" }.SelectMany(list => entries.Of(list).Items()).OfType<PairValue>().Select(pair => pair.First.Name()).OfType<string>().ToList() : null).SelectMany(names => names)] : null,
            Costs = ByName(textOf(CostsFile), declaration => declaration.Value is ListValue matrix ? ReadCosts(matrix) : null),
            Types = textOf(TypesFile) is string types ? [.. Reading.Of(types, declaration => (declaration.Value as ObjectValue)?.Of("DivisionTypes").Items().OfType<PairValue>().Select(pair => pair.First.Text()).OfType<string>().ToList()).SelectMany(names => names)] : null,
        };
    }

    private static RuleFacts? ReadRule(ObjectValue rule) => rule.Of("UnitDescriptor").Name() is not string unit ? null
        : new RuleFacts(unit, [.. rule.Of("AvailableTransportList").Items().Select(Reading.Name).OfType<string>()], rule.Of("AvailableWithoutTransport").IsTrue(),
            rule.Of("MaxPackNumber").Whole() ?? 0, rule.Of("NumberOfUnitInPack").Number() ?? 0, [.. rule.Of("NumberOfUnitInPackXPMultiplier").Items().Select(share => share.Number() ?? 0)]);

    private static CardFacts? ReadCard(ObjectValue card) => card.Of("Unit").Name() is not string unit ? null
        : new CardFacts(unit, card.Of("Transport").Name(), card.Of("Xp").Whole() ?? 0, card.Of("Number").Whole() ?? 1);

    private static DeckFacts? ReadDeck(Declaration declaration)
    {
        if (declaration.Value is not ObjectValue { TypeName: "TDeckDescriptor" } deck || deck.Of("DeckDivision").Name() is not string division) return null;
        IReadOnlyList<NdfValue> cards = deck.Of("DeckPackList").Items();
        return new DeckFacts(declaration.Name, division, [.. cards.Select(Reading.Name).OfType<string>()], [.. cards.OfType<ObjectValue>().Select(ReadCard).OfType<CardFacts>()]);
    }

    private static Dictionary<string, List<int>> ReadCosts(ListValue matrix)
    {
        var costs = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (PairValue pair in matrix.Items.OfType<PairValue>())
            if (pair.First.Name() is string tab) costs[tab] = [.. pair.Second.Items().Select(cost => cost.Whole() ?? 0)];
        return costs;
    }

    /// <summary>What is wrong with them. A unit no file makes is left to the check of missing names.</summary>
    /// <param name="units">Every unit, by name; null when they are not known.</param>
    public IEnumerable<LoadProblem> Find(IReadOnlyDictionary<string, UnitFacts>? units)
    {
        if (Divisions is null) yield break;
        foreach (DivisionFacts division in Divisions.Values)
        {
            List<RuleFacts>? rules = division.Rule is string name ? Rules?.GetValueOrDefault(name) : null;
            if (Types is not null && division.Rule is not null && !Types.Contains(division.Type ?? ""))
                yield return new LoadProblem(LoadFault.UnknownDivisionType, DivisionsFile, division.Name, division.Type ?? "");
            if (division.Signature.Count > 0 && (division.Rule is null || rules is not null))
            {
                HashSet<string> has = [.. (rules ?? []).SelectMany(rule => rule.Transports.Prepend(rule.Unit))];
                foreach (string lost in division.Signature.Where(unit => !has.Contains(unit) && units?.ContainsKey(unit) != false).Distinct())
                    yield return new LoadProblem(LoadFault.LostSignatureUnit, DivisionsFile, division.Name, lost);
            }
            foreach (RuleFacts rule in rules ?? [])
                foreach (string transport in rule.Transports.Distinct())
                    if (CannotCarry(units, rule.Unit, transport, asksUnit: false)) yield return new LoadProblem(LoadFault.TransportCannotCarry, RulesFile, division.Name, rule.Unit, transport);
        }
        var said = new HashSet<LoadProblem>();
        foreach (DeckFacts deck in Decks ?? [])
            foreach (LoadProblem problem in FindIn(deck, units).Concat(WithoutNumber(deck)))
                if (said.Add(problem)) yield return problem;
    }

    /// <summary>Whether a unit surely can't ride in another: that one carries no units, or none with its tags.</summary>
    private static bool CannotCarry(IReadOnlyDictionary<string, UnitFacts>? units, string unit, string transport, bool asksUnit)
    {
        if (units is null || !units.TryGetValue(unit, out UnitFacts? rider) || !units.TryGetValue(transport, out UnitFacts? carrier)) return false;
        if (carrier.Carries is null) return !carrier.HasUnknownModule;
        if (asksUnit && !rider.Modules.Contains("TTransportableModuleDescriptor")) return !rider.HasUnknownModule;
        return rider.Tags.Count > 0 && !carrier.Carries.Intersect(rider.Tags).Any();
    }

    /// <summary>
    /// WARNO writes every ready-made battlegroup as a deck code when it makes a mod, so its division, units and transports
    /// each need a number for it. A unit in no battlegroup can do without: only players' own deck codes need its number.
    /// </summary>
    private IEnumerable<LoadProblem> WithoutNumber(DeckFacts deck)
    {
        if (Numbered is null || Divisions?.ContainsKey(deck.Division) != true) yield break;
        if (!Numbered.Contains(deck.Division)) yield return new LoadProblem(LoadFault.NoDeckNumber, NumbersFile, deck.Division);
        foreach (string unit in CardsOf(deck).SelectMany(card => new[] { card.Unit, card.Transport }).OfType<string>().Distinct())
            if (!Numbered.Contains(unit)) yield return new LoadProblem(LoadFault.NoDeckNumber, NumbersFile, deck.Division, unit);
    }

    /// <summary>A battlegroup's cards. One no file makes is a missing name, and the others are still judged.</summary>
    private List<CardFacts> CardsOf(DeckFacts deck) => [.. deck.Cards.Select(card => Cards?.GetValueOrDefault(card)).OfType<CardFacts>(), .. deck.OwnCards];

    private IEnumerable<LoadProblem> FindIn(DeckFacts deck, IReadOnlyDictionary<string, UnitFacts>? units)
    {
        if (Cards is null || !Divisions!.TryGetValue(deck.Division, out DivisionFacts? division)) yield break;
        List<CardFacts> cards = CardsOf(deck);
        List<RuleFacts>? rules = division.Rule is string name ? Rules?.GetValueOrDefault(name) : null;
        LoadProblem Problem(LoadFault fault, string about = "", string other = "", int number = 0, int limit = 0) => new(fault, DecksFile, division.Name, about, other, number, limit);
        var said = new HashSet<LoadProblem>();
        foreach (CardFacts card in cards)
        {
            LoadProblem? problem = null;
            if (rules is not null)
            {
                RuleFacts? rule = rules.Find(each => each.Unit == card.Unit);
                if (rule is null || card.Units == 0) problem = Problem(rule is null ? LoadFault.CardNotInDivision : LoadFault.CardUnits, card.Unit, number: card.Units, limit: rule?.UnitsAt(card.Veterancy) ?? 0);
                else if (card.Transport is null ? !rule.WithoutTransport : !rule.Transports.Contains(card.Transport)) problem = Problem(LoadFault.CardTransport, card.Unit, card.Transport ?? "");
                else if (rule.UnitsAt(card.Veterancy) == 0) problem = Problem(LoadFault.CardVeterancy, card.Unit, number: card.Veterancy + 1);
                else if (card.Units != 1 && card.Units != rule.UnitsAt(card.Veterancy)) problem = Problem(LoadFault.CardUnits, card.Unit, number: card.Units, limit: rule.UnitsAt(card.Veterancy));
            }
            if (problem is null && card.Transport is string transport && CannotCarry(units, card.Unit, transport, asksUnit: true)) problem = Problem(LoadFault.CardTransport, card.Unit, transport);
            if (problem is not null && said.Add(problem)) yield return problem;
        }
        if (rules is not null)
            foreach (IGrouping<string, CardFacts> unit in cards.GroupBy(card => card.Unit))
                if (rules.Where(rule => rule.Unit == unit.Key).Sum(rule => rule.Cards) is int allowed and > 0 && unit.Count() > allowed)
                    yield return Problem(LoadFault.TooManyCards, unit.Key, number: unit.Count(), limit: allowed);
        // each card costs what its tab's next slot says, in the order of the battlegroup; a tab short of slots is the tab rows' check's to report
        if (units is null || division.Matrix is null || Costs?.GetValueOrDefault(division.Matrix) is not { } costs) yield break;
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        int spent = 0;
        foreach (CardFacts card in cards)
        {
            if (units.GetValueOrDefault(card.Unit)?.Factory is not string tab || costs.GetValueOrDefault(tab) is not { } slots) continue;
            int slot = used[tab] = used.GetValueOrDefault(tab) + 1;
            if (slot <= slots.Count) spent += slots[slot - 1];
        }
        if (spent > division.Points) yield return Problem(LoadFault.TooManyPoints, number: spent, limit: division.Points);
    }
}
