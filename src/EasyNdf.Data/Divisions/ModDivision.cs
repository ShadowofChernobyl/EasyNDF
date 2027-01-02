using System.Text.Json.Nodes;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// A division as a mod keeps it: either a change to one of the game's divisions (its details, its units, or taken out
/// of the game's list), or a new division that starts as a copy of a game division's details (points, costs, emblem,
/// type). Only the changes are
/// kept, not the whole division, so they apply again to the game's files after a game update. In the mod file it is
/// one entry of <c>Divisions</c>.
/// </summary>
public sealed class ModDivision
{
    /// <summary>
    /// The division's descriptor: the game division's own for a change; a new one for a new division
    /// ("Descriptor_Deck_Division_My_Division_multi").
    /// </summary>
    public string Descriptor { get; set; } = "";

    /// <summary>Whether it is a new division, rather than a change to a game division.</summary>
    public bool IsNew { get; set; }

    /// <summary>
    /// The name prefix (Settings › Armory) when it was made, which the names made for it take (its units' packs, its
    /// emblem); null for "EZ", and for anything made before the prefix was kept.
    /// </summary>
    public string? Prefix { get; set; }

    /// <summary>The prefix its names take: <see cref="Prefix"/>, else "EZ".</summary>
    public string NamePrefix => Prefix ?? Units.ModUnit.DefaultNamePrefix;

    /// <summary>The game division a new division's details are copied from; for a change, the division itself.</summary>
    public string StartsFrom { get; set; } = "";

    /// <summary>A new division's name; for a change, the name it is renamed to, or empty to keep the game's.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// Whether a game division is taken out of the game's list of divisions, so players can no longer pick it; never
    /// for a new division, which is deleted from the mod instead.
    /// </summary>
    public bool IsRemoved { get; set; }

    // ---- its details, each null where it keeps the starting division's ----

    /// <summary>Its nation's code ("US"), and the side that nation is on ("NATO").</summary>
    public string? Country { get; set; }

    /// <inheritdoc cref="Country"/>
    public string? Side { get; set; }

    /// <summary>Its type's key: "ARMORED".</summary>
    public string? TypeToken { get; set; }

    /// <summary>Its summary, the few lines the game's armory shows about it.</summary>
    public string? Summary { get; set; }

    /// <summary>Its history, the longer text the game's armory shows about it.</summary>
    public string? History { get; set; }

    /// <summary>The activation points a deck of it has.</summary>
    public int? ActivationPoints { get; set; }

    /// <summary>Its phases (Steel Division 2: when each starts, its income and bonus); null to keep its starting division's.</summary>
    public List<DivisionPhase>? Phases { get; set; }

    /// <summary>Its income choices (Steel Division 2: a DivisionEconomy list's name); null to keep its starting division's.</summary>
    public string? Economy { get; set; }

    /// <summary>Its place in the game's list of divisions.</summary>
    public double? ListOrder { get; set; }

    /// <summary>
    /// Another of the game's emblems: its texture's name, and its picture as the game names it. Both "" for no emblem
    /// (an empty placeholder), as a new division starts.
    /// </summary>
    public string? EmblemTexture { get; set; }

    /// <inheritdoc cref="EmblemTexture"/>
    public string? EmblemSource { get; set; }

    /// <summary>A picture of the user's own for its emblem, on this computer; it takes the place of the game's.</summary>
    public string? EmblemFile { get; set; }

    /// <summary>
    /// A new division's number in deck codes, given once when it is made and kept, so the decks players save with it
    /// stay valid from one export to the next. Null for a game division, which keeps its own.
    /// </summary>
    public int? DeckNumber { get; set; }

    /// <summary>The units shown on its card in the game, by descriptor.</summary>
    public List<string>? StandoutUnits { get; set; }

    /// <summary>
    /// Its tags (DivisionTags) as set by hand, in their order, such as "DEFAULT", "YSM", "NATO", "BEL", "SANDBOX"; null
    /// for those its nation, side and type give it.
    /// </summary>
    public List<string>? Tags { get; set; }

    /// <summary>Its activation-point costs, by category: the cost of each card in turn.</summary>
    public Dictionary<string, List<int>>? Costs { get; set; }

    /// <summary>Whether a new division keeps the units of the division it starts from; a change always does.</summary>
    public bool KeepsUnits { get; set; } = true;

    /// <summary>
    /// The units added, with how the division has each; a unit the starting division has already is listed here when
    /// the mod changes how the division has it (its cards, units per card or veterancy).
    /// </summary>
    public List<DivisionUnit> Added { get; set; } = [];

    /// <summary>The units taken out of the division it starts from, by descriptor.</summary>
    public List<string> Removed { get; set; } = [];

    /// <summary>
    /// The cards of its Official Battlegroup, in order; null to keep the game's (a new division then has none).
    /// </summary>
    public List<BattlegroupCard>? BattlegroupCards { get; set; }

    /// <summary>Its Official Battlegroup's name; empty to keep the game's (a new division's is then made from its own).</summary>
    public string BattlegroupName { get; set; } = "";

    /// <summary>
    /// Whether its Official Battlegroup is switched off ("Disable"): kept in the mod as it is, cards and name, but left
    /// out of the game; a game division's deck is taken out of the game's Decks.ndf.
    /// </summary>
    public bool BattlegroupOff { get; set; }

    /// <summary>
    /// For a generated division, how it is made (<see cref="DivisionGeneration"/>); null for any other. Its units are
    /// then not kept: they are made each time (<see cref="DivisionRosters.StartOf"/>), and <see cref="Added"/> and
    /// <see cref="Removed"/> hold only the user's own changes to them.
    /// </summary>
    public DivisionGeneration? Generation { get; set; }

    /// <summary>Whether it is a generated division (<see cref="Generation"/>).</summary>
    public bool IsGenerated => Generation is not null;

    /// <summary>
    /// For a generated division whose Official Battlegroup is generated too, how it is made (its Generation Settings,
    /// <see cref="BattlegroupGenerator"/>); null for a battlegroup of fixed cards (<see cref="BattlegroupCards"/>). Its
    /// cards are made again each time, from the division's units.
    /// </summary>
    public BattlegroupGeneration? BattlegroupGeneration { get; set; }

    /// <summary>
    /// "Make Fixed": a generated division becomes an ordinary new division, with the units it has now (those made, with
    /// the user's changes); it then no longer follows the files.
    /// </summary>
    /// <param name="generatedStart">Its start with the units its generation gives it (<see cref="DivisionRosters.StartOf"/>).</param>
    public void MakeFixed(Division generatedStart)
    {
        if (Generation is null) return;
        Added = [.. Apply(generatedStart).Units];
        Removed = [];
        KeepsUnits = false;
        Generation = null;
    }

    /// <summary>
    /// The division as the game will have it: the division it starts from, with this one's name and descriptor for a
    /// new division, the units removed taken out, the units it changes changed in their place, and the units added put
    /// in (after those kept, in the order added).
    /// </summary>
    /// <param name="start">The division it starts from.</param>
    /// <param name="fronts">
    /// Each nation's front, where the game's divisions of it are all on one (<see cref="SteelDivisionDivisions.FrontsOf"/>):
    /// a new nation takes its front tag with it. None in WARNO.
    /// </param>
    /// <param name="game">The division as the game has it, when <paramref name="start"/> is as other rules make it.</param>
    public Division Apply(Division start, IReadOnlyDictionary<string, string>? fronts = null, Division? game = null)
    {
        IReadOnlyList<DivisionUnit> startUnits = !IsNew && game is not null && AsGame.Contains("Units") ? game.Units : start.Units;
        IEnumerable<DivisionUnit> kept = KeepsUnits ? startUnits.Where(unit => !Removed.Contains(unit.Unit)) : [];
        List<DivisionUnit> units = [.. kept.Select(unit => Added.FirstOrDefault(added => added.Unit == unit.Unit) ?? unit)];
        units.AddRange(Added.Where(added => !units.Any(unit => unit.Unit == added.Unit)));
        Division applied = !IsNew
            ? start with { Units = units, Name = Name != "" ? Name : start.Name }
            : start with
            {
                Descriptor = Descriptor,
                CfgName = CfgNameOf(Descriptor),
                NameToken = "",
                Name = Name,
                IsForMultiplayer = true,
                RuleName = Descriptor + "_Rule",
                Units = units,
            };
        Division detailed = WithDetails(applied, fronts);
        // a generated division's units are not always made yet: which of its standout units it has isn't known then
        bool unitsKnown = !IsGenerated || start.Units.Count > 0;
        return detailed with { Battlegroup = BattlegroupOf(start), StandoutUnits = unitsKnown ? StandoutsIn(detailed) : detailed.StandoutUnits };
    }

    /// <summary>
    /// The standout units a division still has, among its units or the transports they ride in: WARNO's generation stops
    /// on one it doesn't have, as when that unit is taken out of the division.
    /// </summary>
    private static IReadOnlyList<string> StandoutsIn(Division division)
    {
        if (division.StandoutUnits.Count == 0) return division.StandoutUnits;
        var has = new HashSet<string>(division.Units.SelectMany(unit => unit.Transports.Append(unit.Unit)), StringComparer.Ordinal);
        return division.StandoutUnits.All(has.Contains) ? division.StandoutUnits : [.. division.StandoutUnits.Where(has.Contains)];
    }

    /// <summary>
    /// The deck of a new division, in Decks.ndf: "Descriptor_Deck_" and its internal name, as the game names its own
    /// ("Descriptor_Deck_My_Division_multi").
    /// </summary>
    public static string DeckDescriptorOf(string division) => "Descriptor_Deck_" + CfgNameOf(division);

    /// <summary>
    /// The Official Battlegroup as the game will have it: the starting division's with this one's cards and name; a new
    /// division's own, once it has cards; none when there is neither.
    /// </summary>
    private Battlegroup? BattlegroupOf(Division start)
    {
        if (BattlegroupOff) return null;
        if (IsNew)
        {
            if (BattlegroupCards is not { Count: > 0 } cards) return null;
            return new Battlegroup { Descriptor = DeckDescriptorOf(Descriptor), Name = BattlegroupName, Cards = [.. cards] };
        }
        if (start.Battlegroup is not Battlegroup game) return null;
        return game with
        {
            Cards = BattlegroupCards is null ? game.Cards : [.. BattlegroupCards],
            Name = BattlegroupName != "" ? BattlegroupName : game.Name,
        };
    }

    /// <summary>
    /// The tags a division has with another nation, side or type: those it had in place of the old ones, the rest
    /// kept, as ['DEFAULT', 'US', 'NATO', 'ARMORED']. A type of none leaves no type tag; DEFAULT (multiplayer) is kept.
    /// A division without DEFAULT is given none: Steel Division 2 lists the divisions it offers in DivisionList.ndf,
    /// and many of them have no DEFAULT tag. Steel Division 2's front tag (East or West) becomes the new nation's,
    /// when the game's divisions of that nation are all on one front, so the game lists the division with them.
    /// </summary>
    /// <param name="fronts">Each nation's one front (<see cref="SteelDivisionDivisions.FrontsOf"/>); none in WARNO.</param>
    public static List<string> TagsWith(Division before, string country, string side, string type, IReadOnlyDictionary<string, string>? fronts = null)
    {
        string? front = country != before.Country ? fronts?.GetValueOrDefault(country) : null;
        List<string> tags = [.. before.Tags
            .Select(tag => tag == before.Country ? country : tag == before.Side ? side : tag == before.TypeToken && before.TypeToken != "" ? type : tag)
            .Select(tag => front is not null && SteelDivisionDivisions.Fronts.Contains(tag) ? front : tag)
            .Where(tag => tag != "")];
        if (!tags.Contains("DEFAULT") && before.Tags.Contains("DEFAULT")) tags.Insert(0, "DEFAULT");
        return tags;
    }

    /// <summary>
    /// A new division's tags, its own and none of the division it was made from: DEFAULT (multiplayer), its nation, its
    /// side, and its type when it has one.
    /// </summary>
    public static List<string> TagsOfNew(string country, string side, string type) =>
        [.. new[] { "DEFAULT", country, side, type }.Where(tag => tag != "")];

    /// <summary>
    /// A new division's tags: in WARNO its own only (<see cref="TagsOfNew"/>); in Steel Division 2, whose divisions have
    /// front tags (<paramref name="fronts"/> has some), those of the division it starts from with its own nation and
    /// side, as it keeps that division's power class and type picture, and the game lists its divisions by front.
    /// </summary>
    private List<string> NewTags(Division start, IReadOnlyDictionary<string, string>? fronts) =>
        fronts is { Count: > 0 }
            ? TagsWith(start, Country ?? start.Country, Side ?? start.Side, TypeToken ?? start.TypeToken, fronts)
            : TagsOfNew(Country ?? start.Country, Side ?? start.Side, TypeToken ?? start.TypeToken);

    /// <summary>A division with the details this one changes, and the rest as it has them.</summary>
    private Division WithDetails(Division division, IReadOnlyDictionary<string, string>? fronts) => division with
    {
        Tags = Tags is not null ? [.. Tags]
            : IsNew ? NewTags(division, fronts)
            : TagsWith(division, Country ?? division.Country, Side ?? division.Side, TypeToken ?? division.TypeToken, fronts),
        Country = Country ?? division.Country,
        Side = Side ?? division.Side,
        TypeToken = TypeToken ?? division.TypeToken,
        // a new division's texts are its own: never those of the division it was made from
        Summary = Summary ?? (IsNew ? "" : division.Summary),
        History = History ?? (IsNew ? "" : division.History),
        ActivationPoints = ActivationPoints ?? division.ActivationPoints,
        Phases = Phases is not null ? [.. Phases] : division.Phases,
        Economy = Economy ?? division.Economy,
        ListOrder = ListOrder ?? division.ListOrder,
        EmblemTexture = EmblemFile is not null ? "" : EmblemTexture ?? division.EmblemTexture,
        EmblemSource = EmblemFile is not null ? null : EmblemSource ?? division.EmblemSource,
        EmblemFile = EmblemFile,
        StandoutUnits = StandoutUnits ?? division.StandoutUnits,
        Costs = WithCosts(division.Costs),
    };

    /// <summary>
    /// The division's costs with the categories this one changes in place of its own, the rest kept, as the
    /// division's file will have them.
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<int>> WithCosts(IReadOnlyDictionary<string, IReadOnlyList<int>> costs)
    {
        if (Costs is null) return costs;
        var merged = costs.ToDictionary(cost => cost.Key, cost => cost.Value, StringComparer.Ordinal);
        foreach ((string category, List<int> each) in Costs) merged[category] = each;
        return merged;
    }

    /// <summary>
    /// The details (as <see cref="DivisionChangeRules.ChangeKey"/> names the changes, such as "Emblem" or
    /// "Costs:Tanks") set to the game's own value over what another mod, or the mod's rule sets, make of them: kept,
    /// and written as rules, although they are as the game has them. "Units" is the whole list of units: the game's,
    /// with this one's own changes, whatever other rules make of it.
    /// </summary>
    public HashSet<string> AsGame { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Lets go of each detail set back as the starting division has it, so a change that changes nothing else can go
    /// (see <see cref="ChangesNothing"/>); one that other rules change is kept (<see cref="AsGame"/>).
    /// </summary>
    /// <param name="start">The division as the game has it.</param>
    /// <param name="madeBefore">The division as the other rules that run make it; null when not known.</param>
    public void ForgetUnchangedDetails(Division start, Division? madeBefore = null)
    {
        // a new division's details are its own: let go of, they would become those of the division it was made from
        if (IsNew) return;
        Division made = madeBefore ?? start;
        if (GoesBack("Nation", Country is not null || Side is not null, Country == start.Country && Side == start.Side, made.Country == start.Country && made.Side == start.Side)) (Country, Side) = (null, null);
        if (GoesBack("Type", TypeToken is not null, TypeToken == start.TypeToken, made.TypeToken == start.TypeToken)) TypeToken = null;
        if (GoesBack("Summary", Summary is not null, Summary == start.Summary, made.Summary == start.Summary)) Summary = null;
        if (GoesBack("History", History is not null, History == start.History, made.History == start.History)) History = null;
        if (GoesBack("Points", ActivationPoints is not null, ActivationPoints == start.ActivationPoints, made.ActivationPoints == start.ActivationPoints)) ActivationPoints = null;
        if (GoesBack("Phases", Phases is not null, Phases?.SequenceEqual(start.Phases) == true, made.Phases.SequenceEqual(start.Phases))) Phases = null;
        if (GoesBack("Economy", Economy is not null, Economy == start.Economy, made.Economy == start.Economy)) Economy = null;
        if (GoesBack("ListOrder", ListOrder is not null, ListOrder == start.ListOrder, made.ListOrder == start.ListOrder)) ListOrder = null;
        if (GoesBack("Emblem", EmblemTexture is not null, EmblemTexture == start.EmblemTexture, made.EmblemTexture == start.EmblemTexture)) (EmblemTexture, EmblemSource) = (null, null);
        if (GoesBack("Standout", StandoutUnits is not null, StandoutUnits?.SequenceEqual(start.StandoutUnits) == true, made.StandoutUnits.SequenceEqual(start.StandoutUnits))) StandoutUnits = null;
        if (GoesBack("Tags", Tags is not null, Tags?.SequenceEqual(start.Tags) == true, made.Tags.SequenceEqual(start.Tags))) Tags = null;
        foreach ((string category, List<int> costs) in Costs ?? [])
        {
            IReadOnlyList<int> game = start.Costs.GetValueOrDefault(category) ?? [];
            GoesBack("Costs:" + category, true, costs.SequenceEqual(game), game.SequenceEqual(made.Costs.GetValueOrDefault(category) ?? []));
        }
        AsGame.RemoveWhere(change => change.StartsWith("Costs:", StringComparison.Ordinal) && Costs?.ContainsKey(change["Costs:".Length..]) != true);
        if (Costs is not null && SameCosts(Costs, start.Costs) && !Costs.Keys.Any(category => AsGame.Contains("Costs:" + category))) Costs = null;
        if (GoesBack("Name", Name != "", Name == start.Name, made.Name == start.Name)) Name = "";
        if (GoesBack("Battlegroup", BattlegroupCards is not null, start.Battlegroup is not null && BattlegroupCards?.SequenceEqual(start.Battlegroup.Cards) == true,
            SameCards(start, made))) BattlegroupCards = null;
        if (GoesBack("BattlegroupName", BattlegroupName != "", BattlegroupName == start.Battlegroup?.Name, made.Battlegroup?.Name == start.Battlegroup?.Name)) BattlegroupName = "";
    }

    private static bool SameCards(Division one, Division other) =>
        one.Battlegroup is null ? other.Battlegroup is null : other.Battlegroup is not null && one.Battlegroup.Cards.SequenceEqual(other.Battlegroup.Cards);

    /// <summary>Which of a division's details, and its units and battlegroup, two forms of it have differently, named as <see cref="AsGame"/> names them.</summary>
    public static List<string> Differences(Division one, Division other)
    {
        var found = new List<string>();
        void Add(string change, bool same) { if (!same) found.Add(change); }
        Add("Name", one.Name == other.Name);
        Add("Nation", one.Country == other.Country && one.Side == other.Side);
        Add("Type", one.TypeToken == other.TypeToken);
        Add("Tags", one.Tags.SequenceEqual(other.Tags));
        Add("Summary", one.Summary == other.Summary);
        Add("History", one.History == other.History);
        Add("Points", one.ActivationPoints == other.ActivationPoints);
        Add("Phases", one.Phases.SequenceEqual(other.Phases));
        Add("Economy", one.Economy == other.Economy);
        Add("ListOrder", one.ListOrder == other.ListOrder);
        Add("Emblem", one.EmblemTexture == other.EmblemTexture && one.EmblemFile == other.EmblemFile);
        Add("Standout", one.StandoutUnits.SequenceEqual(other.StandoutUnits));
        foreach (string category in one.Costs.Keys.Union(other.Costs.Keys))
            Add("Costs:" + category, (one.Costs.GetValueOrDefault(category) ?? []).SequenceEqual(other.Costs.GetValueOrDefault(category) ?? []));
        Add("Units", one.Units.Count == other.Units.Count && one.Units.All(unit => other.Units.Any(each => IsSameRule(unit, each))));
        Add("Battlegroup", SameCards(one, other));
        Add("BattlegroupName", one.Battlegroup?.Name == other.Battlegroup?.Name);
        return found;
    }

    /// <summary>Sets one of those to the game's value, kept and written over what other rules make of it (<see cref="AsGame"/>).</summary>
    public void SetAsGame(string change, Division game)
    {
        AsGame.Add(change);
        switch (change)
        {
            case "Name": Name = game.Name; break;
            case "Nation": (Country, Side) = (game.Country, game.Side); break;
            case "Type": TypeToken = game.TypeToken; break;
            case "Tags": Tags = [.. game.Tags]; break;
            case "Summary": Summary = game.Summary; break;
            case "History": History = game.History; break;
            case "Points": ActivationPoints = game.ActivationPoints; break;
            case "Phases": Phases = [.. game.Phases]; break;
            case "Economy": Economy = game.Economy; break;
            case "ListOrder": ListOrder = game.ListOrder; break;
            case "Emblem": (EmblemTexture, EmblemSource, EmblemFile) = (game.EmblemTexture, game.EmblemSource ?? "", null); break;
            case "Standout": StandoutUnits = [.. game.StandoutUnits]; break;
            case "Battlegroup": BattlegroupCards = [.. game.Battlegroup!.Cards]; break;
            case "BattlegroupName": BattlegroupName = game.Battlegroup!.Name; break;
            default:
                if (change.StartsWith("Costs:", StringComparison.Ordinal))
                    (Costs ??= [])[change["Costs:".Length..]] = [.. game.Costs.GetValueOrDefault(change["Costs:".Length..]) ?? []];
                break;
        }
    }

    /// <summary>
    /// Whether a detail goes back to the game's: it is set, as the game has it, and nothing else changes it. One kept
    /// as the game's before stays so, as what changes it may be off for now.
    /// </summary>
    private bool GoesBack(string change, bool isSet, bool isGames, bool isMadeSo)
    {
        if (!isSet || !isGames)
        {
            AsGame.Remove(change);
            return false;
        }
        if (isMadeSo && !AsGame.Contains(change)) return true;
        AsGame.Add(change);
        return false;
    }

    /// <summary>Whether two divisions' costs are the same: the same categories, each with the same costs.</summary>
    private static bool SameCosts(Dictionary<string, List<int>> one, IReadOnlyDictionary<string, IReadOnlyList<int>> other) =>
        one.Count == other.Count && one.All(cost => other.TryGetValue(cost.Key, out IReadOnlyList<int>? costs) && costs.SequenceEqual(cost.Value));

    /// <summary>Whether it changes any of the division's details.</summary>
    private bool ChangesDetails =>
        Country is not null || Side is not null || TypeToken is not null || Summary is not null || History is not null || ActivationPoints is not null || ListOrder is not null
        || Phases is not null || Economy is not null
        || EmblemTexture is not null || EmblemSource is not null || EmblemFile is not null || StandoutUnits is not null || Tags is not null || Costs is not null;

    /// <summary>Puts a unit in the division: back in when it was removed, else added; nothing when it is already in.</summary>
    /// <param name="unit">How the division is to have the unit.</param>
    /// <param name="start">The division it starts from, to know which units it already has.</param>
    /// <param name="madeBefore">The game's division as the other rules that run make it; null when not known.</param>
    /// <returns>Whether the division changed.</returns>
    public bool AddUnit(DivisionUnit unit, Division start, Division? madeBefore = null)
    {
        bool inStart = KeepsUnits && start.Units.Any(each => each.Unit == unit.Unit);
        // one that other rules put in is back with them; with their mod off since, it is added as any other, as in a division of the mod's own
        if (Removed.Remove(unit.Unit) && (inStart || (madeBefore is null ? !IsNew : madeBefore.Units.Any(each => each.Unit == unit.Unit)))) return true;
        if (inStart || Added.Any(each => each.Unit == unit.Unit)) return false;
        Added.Add(unit);
        return true;
    }

    /// <summary>
    /// Changes how the division has a unit (its cards, units per card or veterancy): kept in place of the starting
    /// division's, or of the one added; when it is as the starting division has it, the change is let go of.
    /// </summary>
    public void SetRule(DivisionUnit rule, Division start)
    {
        int index = Added.FindIndex(each => each.Unit == rule.Unit);
        DivisionUnit? inStart = KeepsUnits ? start.Units.FirstOrDefault(each => each.Unit == rule.Unit) : null;
        if (inStart is not null && IsSameRule(inStart, rule))
        {
            if (index >= 0) Added.RemoveAt(index);
            return;
        }
        if (index >= 0) Added[index] = rule;
        else Added.Add(rule);
    }

    /// <summary>
    /// Lets go of one change, as Make Editable does when its rule is kept by hand instead
    /// (<see cref="DivisionChangeRules.ChangeKey"/>): the division has that value as its starting division has it again.
    /// A new division's changes cannot be let go of one by one; the caller deletes the division.
    /// </summary>
    /// <param name="change">The change, such as "Points", "Costs:Logistic" or "Unit:Descriptor_Unit_X:Cards".</param>
    /// <param name="start">The division it starts from.</param>
    public void LetGoOf(string change, Division start)
    {
        string[] parts = change.Split(':');
        AsGame.Remove(change);
        switch (parts[0])
        {
            case "Name": Name = ""; break;
            case "TakenOut": IsRemoved = false; break;
            case "Points": ActivationPoints = null; break;
            case "Phases": Phases = null; break;
            case "Economy": Economy = null; break;
            case "ListOrder": ListOrder = null; break;
            case "Type": TypeToken = null; break;
            case "Nation": (Country, Side) = (null, null); break;
            case "Standout": StandoutUnits = null; break;
            case "Tags": Tags = null; break;
            case "Summary": Summary = null; break;
            case "History": History = null; break;
            case "Emblem": (EmblemTexture, EmblemSource, EmblemFile) = (null, null, null); break;
            case "Costs":
                Costs?.Remove(parts[1]);
                if (Costs is { Count: 0 }) Costs = null;
                break;
            case "UnitOut": Removed.Remove(parts[1]); break;
            case "UnitIn": Added.RemoveAll(unit => unit.Unit == parts[1]); break;
            case "Unit": LetGoOfUnitValue(parts[1], parts[2], start); break;
            case "Battlegroup": BattlegroupCards = null; break;
            case "BattlegroupName": BattlegroupName = ""; break;
            case "BattlegroupOff": BattlegroupOff = false; break;
        }
    }

    /// <summary>Gives a unit one of its values back as the starting division has it, such as its cards.</summary>
    private void LetGoOfUnitValue(string unit, string value, Division start)
    {
        int index = Added.FindIndex(each => each.Unit == unit);
        DivisionUnit? before = start.Units.FirstOrDefault(each => each.Unit == unit);
        if (index < 0 || before is null) return;
        DivisionUnit now = Added[index];
        DivisionUnit back = value switch
        {
            "Cards" => now with { Cards = before.Cards },
            // Steel Division 2 has one for each phase
            "UnitsPerCard" => now with { UnitsPerCard = before.UnitsPerCard, UnitsPerCardByPhase = before.UnitsPerCardByPhase },
            "Veterancy" => now with { VeterancyMultipliers = before.VeterancyMultipliers },
            "NoTransport" => now with { AvailableWithoutTransport = before.AvailableWithoutTransport },
            "Transports" => now with { Transports = before.Transports },
            _ => now,
        };
        SetRule(back, start);
    }

    /// <summary>Whether two rules give a unit the same way: the same cards, units per card, veterancy and transports.</summary>
    public static bool IsSameRule(DivisionUnit one, DivisionUnit other) =>
        one.Unit == other.Unit && one.Cards == other.Cards && one.UnitsPerCard == other.UnitsPerCard
        && one.UnitsPerCardByPhase.SequenceEqual(other.UnitsPerCardByPhase) && one.VeterancyMultipliers.SequenceEqual(other.VeterancyMultipliers)
        && one.AvailableWithoutTransport == other.AvailableWithoutTransport && one.Transports.SequenceEqual(other.Transports);

    /// <summary>
    /// Takes a unit out of the division: out of those added (with any change to how it is had), and out of those it
    /// starts with when the starting division has it, or when other rules put it into the game's division this changes.
    /// </summary>
    /// <param name="madeBefore">The game's division as the other rules that run make it; null when not known.</param>
    public void RemoveUnit(string unit, Division start, Division? madeBefore = null)
    {
        Added.RemoveAll(each => each.Unit == unit);
        bool inStart = KeepsUnits && (start.Units.Any(each => each.Unit == unit) || (!IsNew && madeBefore?.Units.Any(each => each.Unit == unit) == true));
        if (inStart && !Removed.Contains(unit)) Removed.Add(unit);
    }

    /// <summary>
    /// Gives a copy what the division it is a copy of has as that one is shown, where it would not have it: what another
    /// rule gives that one by its name, as units, cards, card slots and points. It is the copy's own then, with that rule
    /// off too. Not the emblem, whose picture is the other mod's, nor its texts and tags, which a new division has of its own.
    /// </summary>
    /// <param name="shown">The division copied, as it is shown.</param>
    /// <param name="start">What a division made from the same one starts out with.</param>
    public void TakeWhatIsShown(Division shown, Division start)
    {
        // a generated division is the mod's own, and its units are made again each time
        if (IsGenerated) return;
        Division now = Apply(start);
        foreach (string change in Differences(now, shown))
            switch (change)
            {
                case "Nation": (Country, Side) = (shown.Country, shown.Side); break;
                case "Type": TypeToken = shown.TypeToken; break;
                case "Points": ActivationPoints = shown.ActivationPoints; break;
                case "Phases": Phases = [.. shown.Phases]; break;
                case "Economy": Economy = shown.Economy; break;
                case "ListOrder": ListOrder = shown.ListOrder; break;
                case "Units": TakeUnits(shown, now, start); break;
                case "Standout": StandoutUnits = [.. shown.StandoutUnits]; break;
                case "Battlegroup" when shown.Battlegroup is not null: BattlegroupCards = [.. shown.Battlegroup.Cards]; break;
                case string costs when costs.StartsWith("Costs:", StringComparison.Ordinal) && shown.Costs.TryGetValue(costs["Costs:".Length..], out IReadOnlyList<int>? each):
                    (Costs ??= new Dictionary<string, List<int>>(StringComparer.Ordinal))[costs["Costs:".Length..]] = [.. each];
                    break;
            }
    }

    /// <summary>Has the units of a division shown, each as that one has it: those this one has otherwise, or not, are its own; the rest go.</summary>
    private void TakeUnits(Division shown, Division now, Division start)
    {
        var mine = new Dictionary<string, DivisionUnit>(StringComparer.Ordinal);
        foreach (DivisionUnit unit in now.Units) mine.TryAdd(unit.Unit, unit);
        HashSet<string> has = [.. shown.Units.Select(unit => unit.Unit)];
        foreach (string unit in mine.Keys.Where(unit => !has.Contains(unit))) RemoveUnit(unit, start);
        foreach (DivisionUnit unit in shown.Units.Where(unit => !mine.TryGetValue(unit.Unit, out DivisionUnit? own) || !IsSameRule(own, unit)))
        {
            Added.RemoveAll(each => each.Unit == unit.Unit);
            Added.Add(unit);
        }
    }

    /// <summary>Whether it changes nothing: a change to a game division that keeps its name, its units and its place in the list.</summary>
    public bool ChangesNothing =>
        !IsNew && Name == "" && !IsRemoved && Added.Count == 0 && Removed.Count == 0 && !ChangesDetails && BattlegroupCards is null && BattlegroupName == ""
        && !BattlegroupOff && !AsGame.Contains("Units");

    /// <summary>A copy that shares nothing with this one, so changing one leaves the other as it was.</summary>
    public ModDivision Copy() => FromJson(ToJson());

    /// <summary>
    /// A descriptor for a new division named <paramref name="name"/>: its letters and digits, with "_" between words,
    /// as the game names its own, and "_2", "_3"... when <paramref name="taken"/> has it already.
    /// </summary>
    public static string NewDescriptor(string name, IReadOnlyCollection<string> taken)
    {
        var letters = new System.Text.StringBuilder();
        foreach (char letter in name.Trim())
            letters.Append(char.IsAsciiLetterOrDigit(letter) ? letter : '_');
        string words = string.Join("_", letters.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (words == "") words = "Division";
        string descriptor = "Descriptor_Deck_Division_" + words + "_multi";
        for (int number = 2; taken.Contains(descriptor); number++)
            descriptor = "Descriptor_Deck_Division_" + words + "_" + number + "_multi";
        return descriptor;
    }

    /// <summary>A descriptor's internal name: "Descriptor_Deck_Division_My_Division_multi" is "My_Division_multi".</summary>
    private static string CfgNameOf(string descriptor) =>
        descriptor.StartsWith("Descriptor_Deck_Division_", StringComparison.Ordinal) ? descriptor["Descriptor_Deck_Division_".Length..] : descriptor;

    // ---- the mod file ----

    /// <summary>The division as an entry of the mod file's <c>Divisions</c>.</summary>
    public JsonObject ToJson()
    {
        JsonObject json = BasicsToJson();
        if (Prefix is not null) json["Prefix"] = Prefix;
        return json;
    }

    private JsonObject BasicsToJson() => new()
    {
        ["Descriptor"] = Descriptor,
        ["IsNew"] = IsNew,
        ["StartsFrom"] = StartsFrom,
        ["Name"] = Name,
        ["IsRemoved"] = IsRemoved,
        ["KeepsUnits"] = KeepsUnits,
        ["DeckNumber"] = DeckNumber,
        ["Added"] = new JsonArray([.. Added.Select(UnitToJson)]),
        ["Removed"] = new JsonArray([.. Removed.Select(unit => (JsonNode)JsonValue.Create(unit))]),
        ["Details"] = DetailsToJson(),
        ["Battlegroup"] = BattlegroupToJson(),
        ["Generation"] = Generation?.ToJson(),
        ["BattlegroupGeneration"] = BattlegroupGeneration?.ToJson(),
    };

    /// <summary>The Official Battlegroup's changes: its name and cards, each only when it changes them; null for none.</summary>
    private JsonObject? BattlegroupToJson()
    {
        if (BattlegroupCards is null && BattlegroupName == "" && !BattlegroupOff) return null;
        var json = new JsonObject();
        if (BattlegroupOff) json["Off"] = true;
        if (BattlegroupName != "") json["Name"] = BattlegroupName;
        if (BattlegroupCards is not null)
            json["Cards"] = new JsonArray([.. BattlegroupCards.Select(CardToJson)]);
        return json;
    }

    /// <summary>A card of the Official Battlegroup, its Number only when it is not the game's usual 1.</summary>
    private static JsonNode CardToJson(BattlegroupCard card)
    {
        var json = new JsonObject { ["Unit"] = card.Unit, ["Veterancy"] = card.Veterancy, ["Transport"] = card.Transport };
        if (card.Number != 1) json["Number"] = card.Number;
        return json;
    }

    /// <summary>Reads the Official Battlegroup's changes into <paramref name="division"/>.</summary>
    private static void BattlegroupFromJson(JsonObject? json, ModDivision division)
    {
        if (json is null) return;
        division.BattlegroupName = Text(json["Name"]) ?? "";
        division.BattlegroupOff = JsonValues.IsTruthy(json["Off"]);
        if (json["Cards"] is JsonArray cards)
            division.BattlegroupCards = [.. cards.OfType<JsonObject>()
                .Select(card => new BattlegroupCard(JsonValues.AsText(card["Unit"]), WholeNumber(card["Veterancy"]) ?? 0, Text(card["Transport"]), WholeNumber(card["Number"]) ?? 1))
                .Where(card => card.Unit != "")];
    }

    /// <summary>The details it changes, each only when it changes it.</summary>
    private JsonObject DetailsToJson()
    {
        var json = new JsonObject();
        if (Country is not null) json["Country"] = Country;
        if (Side is not null) json["Side"] = Side;
        if (TypeToken is not null) json["TypeToken"] = TypeToken;
        if (Summary is not null) json["Summary"] = Summary;
        if (History is not null) json["History"] = History;
        if (ActivationPoints is int points) json["ActivationPoints"] = points;
        if (Phases is not null)
            json["Phases"] = new JsonArray([.. Phases.Select(phase => (JsonNode)new JsonObject { ["Start"] = phase.Start, ["Income"] = phase.Income, ["Bonus"] = phase.Bonus })]);
        if (Economy is not null) json["Economy"] = Economy;
        if (ListOrder is double order) json["ListOrder"] = order;
        if (EmblemTexture is not null) json["EmblemTexture"] = EmblemTexture;
        if (EmblemSource is not null) json["EmblemSource"] = EmblemSource;
        if (EmblemFile is not null) json["EmblemFile"] = EmblemFile;
        if (StandoutUnits is not null) json["StandoutUnits"] = new JsonArray([.. StandoutUnits.Select(unit => (JsonNode)JsonValue.Create(unit))]);
        if (Tags is not null) json["Tags"] = new JsonArray([.. Tags.Select(tag => (JsonNode)JsonValue.Create(tag))]);
        if (Costs is not null)
        {
            var costs = new JsonObject();
            foreach ((string category, List<int> each) in Costs) costs[category] = new JsonArray([.. each.Select(cost => (JsonNode)JsonValue.Create(cost))]);
            json["Costs"] = costs;
        }
        if (AsGame.Count > 0) json["AsGame"] = new JsonArray([.. AsGame.Order(StringComparer.Ordinal).Select(change => (JsonNode)JsonValue.Create(change))]);
        return json;
    }

    /// <summary>Reads the details an entry changes into <paramref name="division"/>.</summary>
    private static void DetailsFromJson(JsonObject? json, ModDivision division)
    {
        if (json is null) return;
        division.Country = Text(json["Country"]);
        division.Side = Text(json["Side"]);
        division.TypeToken = Text(json["TypeToken"]);
        division.Summary = Text(json["Summary"]);
        division.History = Text(json["History"]);
        division.ActivationPoints = WholeNumber(json["ActivationPoints"]);
        if (json["Phases"] is JsonArray phases)
            division.Phases = [.. phases.OfType<JsonObject>().Select(phase => new DivisionPhase(WholeNumber(phase["Start"]) ?? 0, WholeNumber(phase["Income"]) ?? 0, WholeNumber(phase["Bonus"]) ?? 0))];
        division.Economy = Text(json["Economy"]);
        division.ListOrder = Number(json["ListOrder"]);
        division.EmblemTexture = Text(json["EmblemTexture"]);
        division.EmblemSource = Text(json["EmblemSource"]);
        division.EmblemFile = Text(json["EmblemFile"]);
        if (json["StandoutUnits"] is JsonArray standouts) division.StandoutUnits = [.. standouts.Select(JsonValues.AsText).Where(unit => unit != "")];
        if (json["Tags"] is JsonArray tags) division.Tags = [.. tags.Select(JsonValues.AsText).Where(tag => tag != "")];
        if (json["Costs"] is JsonObject costs)
            division.Costs = costs.ToDictionary(cost => cost.Key, cost => (cost.Value as JsonArray ?? []).Select(each => WholeNumber(each) ?? 0).ToList());
        if (json["AsGame"] is JsonArray asGame) division.AsGame.UnionWith(asGame.Select(JsonValues.AsText).Where(change => change != ""));
    }

    /// <summary>A text of the mod file; null where it has none.</summary>
    private static string? Text(JsonNode? node) => node is null ? null : JsonValues.AsText(node);

    /// <summary>Reads an entry of the mod file's <c>Divisions</c>; what it does not have is left as at first.</summary>
    public static ModDivision FromJson(JsonObject json)
    {
        ModDivision division = BasicsFromJson(json);
        DetailsFromJson(json["Details"] as JsonObject, division);
        BattlegroupFromJson(json["Battlegroup"] as JsonObject, division);
        if (json["Generation"] is JsonObject generation) division.Generation = DivisionGeneration.FromJson(generation);
        if (json["BattlegroupGeneration"] is JsonObject battlegroup) division.BattlegroupGeneration = BattlegroupGeneration.FromJson(battlegroup);
        return division;
    }

    /// <summary>What an entry of the mod file keeps besides the details.</summary>
    private static ModDivision BasicsFromJson(JsonObject json) => new()
    {
        Descriptor = JsonValues.AsText(json["Descriptor"]),
        IsNew = JsonValues.IsTruthy(json["IsNew"]),
        StartsFrom = JsonValues.AsText(json["StartsFrom"]),
        Name = JsonValues.AsText(json["Name"]),
        IsRemoved = JsonValues.IsTruthy(json["IsRemoved"]),
        KeepsUnits = !JsonValues.IsFalse(json["KeepsUnits"]),
        DeckNumber = WholeNumber(json["DeckNumber"]),
        Added = [.. (json["Added"] as JsonArray ?? []).OfType<JsonObject>().Select(UnitFromJson)],
        Removed = [.. (json["Removed"] as JsonArray ?? []).Select(JsonValues.AsText).Where(unit => unit != "")],
        Prefix = json["Prefix"] is JsonNode prefix && JsonValues.AsText(prefix) is { Length: > 0 } kept ? kept : null,
    };

    private static JsonNode UnitToJson(DivisionUnit unit)
    {
        var json = new JsonObject { ["Unit"] = unit.Unit, ["Cards"] = unit.Cards };
        if (unit.UnitsPerCard is int perCard) json["UnitsPerCard"] = perCard;
        if (unit.UnitsPerCardByPhase.Count > 0) json["UnitsPerCardByPhase"] = new JsonArray([.. unit.UnitsPerCardByPhase.Select(count => (JsonNode)JsonValue.Create(count))]);
        json["VeterancyMultipliers"] = new JsonArray([.. unit.VeterancyMultipliers.Select(share => (JsonNode)JsonValue.Create(share))]);
        json["AvailableWithoutTransport"] = unit.AvailableWithoutTransport;
        json["Transports"] = new JsonArray([.. unit.Transports.Select(transport => (JsonNode)JsonValue.Create(transport))]);
        return json;
    }

    private static DivisionUnit UnitFromJson(JsonObject json) => new()
    {
        Unit = JsonValues.AsText(json["Unit"]),
        Cards = WholeNumber(json["Cards"]) ?? 1,
        UnitsPerCard = WholeNumber(json["UnitsPerCard"]),
        UnitsPerCardByPhase = [.. (json["UnitsPerCardByPhase"] as JsonArray ?? []).Select(count => WholeNumber(count) ?? 0)],
        VeterancyMultipliers = [.. (json["VeterancyMultipliers"] as JsonArray ?? []).Select(share => Number(share) ?? 0)],
        AvailableWithoutTransport = !JsonValues.IsFalse(json["AvailableWithoutTransport"]),
        Transports = [.. (json["Transports"] as JsonArray ?? []).Select(JsonValues.AsText).Where(transport => transport != "")],
    };

    private static int? WholeNumber(JsonNode? node) => Number(node) is double number ? (int)Math.Round(number) : null;

    /// <summary>
    /// A number, read from a file or made in code: a value made from a whole number in code is not read as a double,
    /// so it is tried as one first.
    /// </summary>
    private static double? Number(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        if (value.TryGetValue(out int whole)) return whole;
        return value.TryGetValue(out double number) ? number : null;
    }
}
