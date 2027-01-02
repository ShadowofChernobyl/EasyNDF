using EasyNdf.Data.Game;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// What a mod's divisions do to the game's: the divisions as the game will have them, and adding units to them or
/// taking units out. The mod keeps only its changes (<see cref="ModDivision"/>).
/// </summary>
public static class DivisionChanges
{
    /// <summary>
    /// The game's multiplayer divisions with the mod's changes made, then the mod's new divisions, each once. A new
    /// division whose starting division the source does not have is left out.
    /// </summary>
    /// <param name="game">The game's divisions.</param>
    /// <param name="mod">The mod.</param>
    /// <param name="rosters">The units of generated divisions; without it, a generated division has only the units the user added.</param>
    /// <param name="source">The divisions as the game has them, when <paramref name="game"/> is as other rules make them.</param>
    /// <param name="copies">The divisions as one made from each starts out (<see cref="DivisionCopies"/>), when rules for every division run after the mod's; null for as the game has them.</param>
    public static List<Division> Apply(IReadOnlyList<Division> game, Mod mod, DivisionRosters? rosters = null, IReadOnlyList<Division>? source = null, IReadOnlyList<Division>? copies = null)
    {
        Dictionary<string, Division> byDescriptor = game.GroupBy(division => division.Descriptor).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var divisions = new List<Division>();
        Dictionary<string, string> fronts = SteelDivisionDivisions.FrontsOf(game);
        // a new division of the mod that the divisions given already hold (read while the mod was on as another mod's)
        // is listed once, as the mod has it
        var madeNew = new HashSet<string>(mod.Divisions.Where(each => each.IsNew).Select(each => each.Descriptor), StringComparer.Ordinal);
        foreach (Division division in game.Where(division => division.IsForMultiplayer && !madeNew.Contains(division.Descriptor)))
            divisions.Add(WithChange(division, mod, fronts, source));
        foreach (ModDivision added in mod.Divisions.Where(each => each.IsNew))
            if (byDescriptor.TryGetValue(added.StartsFrom, out Division? made)) divisions.Add(NewOne(added, made, fronts, rosters, source, copies));
        return divisions;
    }

    /// <summary>One division as <see cref="Apply"/> shows it; null when it isn't shown. The parameters are those of <see cref="Apply"/>.</summary>
    public static Division? ApplyTo(string descriptor, IReadOnlyList<Division> game, Mod mod, DivisionRosters? rosters = null, IReadOnlyList<Division>? source = null, IReadOnlyList<Division>? copies = null)
    {
        Dictionary<string, string> fronts = SteelDivisionDivisions.FrontsOf(game);
        if (EntryOf(mod, descriptor) is { IsNew: true } added)
            return game.FirstOrDefault(each => each.Descriptor == added.StartsFrom) is Division made ? NewOne(added, made, fronts, rosters, source, copies) : null;
        return game.FirstOrDefault(each => each.IsForMultiplayer && each.Descriptor == descriptor) is Division division ? WithChange(division, mod, fronts, source) : null;
    }

    /// <summary>A division given with the mod's change to it, if any.</summary>
    private static Division WithChange(Division division, Mod mod, Dictionary<string, string> fronts, IReadOnlyList<Division>? source)
    {
        ModDivision? change = mod.Divisions.FirstOrDefault(each => !each.IsNew && each.Descriptor == division.Descriptor);
        return change is null ? division : change.Apply(division, fronts,
            change.AsGame.Count > 0 ? source?.FirstOrDefault(each => each.Descriptor == division.Descriptor) : null);
    }

    /// <summary>A new division of the mod, made from <paramref name="made"/>.</summary>
    private static Division NewOne(ModDivision added, Division made, Dictionary<string, string> fronts, DivisionRosters? rosters, IReadOnlyList<Division>? source, IReadOnlyList<Division>? copies)
    {
        // its rules write all of it from the game's division: what another rule gives that one is not in the new one
        Division start = (copies ?? source)?.FirstOrDefault(each => each.Descriptor == added.StartsFrom) ?? made;
        return WithGeneratedBattlegroup(added.Apply(StartOf(added, start, rosters), fronts), added, rosters, start);
    }

    /// <summary>
    /// A new division with its Official Battlegroup as its Generation Settings make it from its units, when it has
    /// them (<see cref="ModDivision.BattlegroupGeneration"/>) and the units are known; as it is otherwise.
    /// </summary>
    /// <param name="start">The division <paramref name="division"/> was made from, with only the entry's changes: the cards chosen last for the two are then taken again.</param>
    public static Division WithGeneratedBattlegroup(Division division, ModDivision entry, DivisionRosters? rosters, Division? start = null)
    {
        if (entry.BattlegroupOff || entry.BattlegroupGeneration is not BattlegroupGeneration settings || rosters is null) return division;
        IReadOnlyList<GeneratedCard> generated = start is null ? BattlegroupGenerator.Cards(division, rosters.UnitsByDescriptor, settings) : rosters.CardsFor(entry, start, division, settings);
        return division with
        {
            Battlegroup = new Battlegroup
            {
                Descriptor = ModDivision.DeckDescriptorOf(entry.Descriptor),
                Name = entry.BattlegroupName,
                Cards = [.. generated.Select(card => card.Card)],
                Generated = generated,
            },
        };
    }

    /// <summary>
    /// Saves a generated division's Generation Settings: its battlegroup is made from them from now on, in place of
    /// any cards it had.
    /// </summary>
    public static void SetBattlegroupGeneration(Mod mod, string descriptor, BattlegroupGeneration settings)
    {
        if (EntryOf(mod, descriptor) is not { IsGenerated: true } entry) return;
        entry.BattlegroupGeneration = settings;
        entry.BattlegroupCards = null;
    }

    /// <summary>
    /// "Make Fixed" in the Generation Settings window: a generated battlegroup keeps the cards it has now, as an
    /// ordinary battlegroup changed card by card.
    /// </summary>
    public static void MakeBattlegroupFixed(Mod mod, IReadOnlyList<Division> game, string descriptor, DivisionRosters rosters)
    {
        if (EntryOf(mod, descriptor) is not { BattlegroupGeneration: not null } entry) return;
        Division shown = WithGeneratedBattlegroup(entry.Apply(StartOf(entry, game, rosters)), entry, rosters);
        entry.BattlegroupCards = [.. shown.Battlegroup?.Cards ?? []];
        entry.BattlegroupGeneration = null;
    }

    /// <summary>
    /// Makes a battlegroup one whose cards are changed by hand: a generated one is made fixed with the cards it has now
    /// (<see cref="MakeBattlegroupFixed"/>); a disabled one, which shows no cards, is enabled with those put in it by
    /// hand, and no longer generated.
    /// </summary>
    public static void MakeBattlegroupByHand(Mod mod, IReadOnlyList<Division> game, string descriptor, DivisionRosters rosters)
    {
        if (EntryOf(mod, descriptor) is not ModDivision entry) return;
        if (!entry.BattlegroupOff)
        {
            MakeBattlegroupFixed(mod, game, descriptor, rosters);
            return;
        }
        entry.BattlegroupOff = false;
        entry.BattlegroupGeneration = null;
    }

    /// <summary>
    /// The division an entry's changes apply to: its starting division, with, for a generated division, the units its
    /// generation gives it in place of the starting division's (<see cref="DivisionRosters.StartOf"/>).
    /// </summary>
    private static Division StartOf(ModDivision entry, Division start, DivisionRosters? rosters) =>
        entry.IsGenerated ? rosters?.StartOf(entry, start) ?? start with { Units = [] } : start;

    /// <summary>The division an entry's changes apply to, found among the game's (<see cref="StartOf(ModDivision, Division, DivisionRosters?)"/>).</summary>
    private static Division StartOf(ModDivision entry, IReadOnlyList<Division> game, DivisionRosters? rosters) =>
        StartOf(entry, game.First(division => division.Descriptor == entry.StartsFrom), rosters);

    /// <summary>The mod's own entry for a division shown: the new division, or its change to the game's; null for none yet.</summary>
    public static ModDivision? EntryOf(Mod mod, string descriptor) =>
        mod.Divisions.FirstOrDefault(each => each.Descriptor == descriptor);

    /// <summary>
    /// Adds units to a division shown: to the mod's new division, or to its change to the game's, made when there is
    /// none yet. Each unit comes as another division of the game has it (<see cref="RuleFor"/>).
    /// </summary>
    /// <param name="madeBefore">The division as the other rules that run make it; null when not known.</param>
    /// <returns>How many units were added: those already in the division are not added again.</returns>
    public static int AddUnits(Mod mod, IReadOnlyList<Division> game, string descriptor, IEnumerable<string> units, DivisionRosters? rosters = null, Division? madeBefore = null)
    {
        // a unit put in a DLC division stops the game (SteelDivisionDivisions.IsInDlc)
        if (SteelDivisionDivisions.IsInDlc(descriptor)) return 0;
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        Division start = StartOf(entry, game, rosters);
        int added = 0;
        foreach (string unit in units)
            if (entry.AddUnit(RuleFor(unit, game, mod), start, madeBefore)) added++;
        // one taken out before and put back is no change
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
        return added;
    }

    /// <summary>
    /// Changes how a division shown has a unit (its cards, units per card or veterancy), in the mod's new division or in
    /// its change to the game's; a change that is left changing nothing is let go of.
    /// </summary>
    public static void SetRule(Mod mod, IReadOnlyList<Division> game, string descriptor, DivisionUnit rule, DivisionRosters? rosters = null)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        entry.SetRule(rule, StartOf(entry, game, rosters));
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>Takes a unit out of a division shown; a change that is left changing nothing is let go of.</summary>
    /// <param name="madeBefore">The division as the other rules that run make it, which may have units the game's has not; null when not known.</param>
    public static void RemoveUnit(Mod mod, IReadOnlyList<Division> game, string descriptor, string unit, DivisionRosters? rosters = null, Division? madeBefore = null)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        entry.RemoveUnit(unit, StartOf(entry, game, rosters), madeBefore);
        KeepStandoutsOfOthers(mod, game, entry, madeBefore);
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>
    /// After a unit is taken out of a game division whose signature units another mod changes: those left are the mod's own
    /// change, when its rules would leave others. Made without knowing the other mod's, they left a unit in the list that the
    /// division no longer has, which generation stops on, or wrote the list without those of the other mod.
    /// </summary>
    private static void KeepStandoutsOfOthers(Mod mod, IReadOnlyList<Division> game, ModDivision entry, Division? madeBefore)
    {
        if (entry.IsNew || madeBefore is null || game.FirstOrDefault(division => division.Descriptor == entry.StartsFrom) is not Division start
            || madeBefore.StandoutUnits.SequenceEqual(start.StandoutUnits)) return;
        IReadOnlyList<string> shown = entry.Apply(madeBefore, null, start).StandoutUnits, written = entry.Apply(start).StandoutUnits;
        // a list that comes out as the game's is written only when it is said to be the game's: a second unit taken out can leave it so
        bool isWritten = !written.SequenceEqual(start.StandoutUnits) || (entry.StandoutUnits is not null && entry.AsGame.Contains("Standout"));
        if (shown.SequenceEqual(isWritten ? written : madeBefore.StandoutUnits)) return;
        ChangeDetails(mod, game, entry.Descriptor, change => change.StandoutUnits = [.. shown], madeBefore);
    }

    /// <summary>
    /// A signature unit that only another mod's rules put in the division is taken over with it, as the division has it: the
    /// mod's rules are made without knowing the other's, and leave out of the list a unit the division does not have as far as
    /// they know.
    /// </summary>
    private static void TakeOverStandouts(ModDivision entry, Division start, Division? madeBefore)
    {
        if (entry.IsNew || entry.StandoutUnits is not { Count: > 0 } chosen || madeBefore is null) return;
        HashSet<string> known = [.. entry.Apply(start).Units.SelectMany(unit => unit.Transports.Append(unit.Unit))];
        foreach (string standout in chosen.Where(unit => !known.Contains(unit)).ToList())
            if (madeBefore.Units.FirstOrDefault(unit => (unit.Unit == standout || unit.Transports.Contains(standout)) && !entry.Removed.Contains(unit.Unit)) is DivisionUnit others)
                entry.SetRule(others, start);
    }

    /// <summary>
    /// A new division in the mod, named <paramref name="name"/>, with <paramref name="units"/>. Its nation and side are
    /// those given (else <paramref name="startsFrom"/>'s); everything else starts as <see cref="NewDivisionStart"/>
    /// sets it. <paramref name="startsFrom"/> is only the frame its files are made from: none of its values are kept.
    /// </summary>
    /// <returns>The new division's descriptor.</returns>
    public static string AddNew(Mod mod, IReadOnlyList<Division> game, string name, Division startsFrom, IEnumerable<string> units, GameTitle title,
        (string Country, string Side)? nation = null)
    {
        HashSet<string> taken = [.. game.Select(division => division.Descriptor), .. mod.Divisions.Select(division => division.Descriptor)];
        var created = new ModDivision
        {
            Descriptor = ModDivision.NewDescriptor(name, taken),
            IsNew = true,
            Prefix = Units.UnitValues.Kept(Units.ModUnit.PrefixForNew()),
            StartsFrom = startsFrom.Descriptor,
            Name = name.Trim(),
            KeepsUnits = false,
            // never empty, so the game always finds a summary; the history is the user's to write, in a game that has one
            Summary = name.Trim(),
            History = DivisionChangeRules.Has(title, DivisionDetail.History) ? "" : null,
        };
        NewDivisionStart.Give(created, game, mod, title);
        if (nation is (string country, string side)) (created.Country, created.Side) = (SteelDivisionDivisions.CountryOf(country, game), side);
        mod.Divisions.Add(created);
        AddUnits(mod, game, created.Descriptor, units);
        return created.Descriptor;
    }

    /// <summary>
    /// A generated division in the mod (<see cref="DivisionGeneration"/>), named <paramref name="name"/>: no units of its
    /// own, as they are made each time; its points and costs as its generation gives them; its battlegroup generated
    /// with the ready setting Balanced; everything else as a new division starts (<see cref="NewDivisionStart"/>).
    /// </summary>
    /// <param name="startsFrom">The frame its files are made from: a game division (none of its values are kept).</param>
    /// <param name="nation">Its nation (<see cref="DivisionRosters.NationOf"/>) and side.</param>
    /// <returns>The new division's descriptor.</returns>
    public static string AddGenerated(Mod mod, IReadOnlyList<Division> game, string name, Division startsFrom, DivisionGeneration generation,
        (string Country, string Side) nation, GameTitle title)
    {
        string descriptor = AddNew(mod, game, name, startsFrom, [], title, nation);
        ModDivision created = EntryOf(mod, descriptor)!;
        created.Generation = generation;
        // its units are those generated, the user's own changes on top
        created.KeepsUnits = true;
        created.ActivationPoints = generation.ActivationPoints;
        created.Costs = generation.Costs();
        GiveIncome(created, generation, game);
        // its Official Battlegroup is made from its units too, as its Generation Settings choose (Steel Division 2's
        // divisions have none)
        if (!generation.ByPhase) created.BattlegroupGeneration = new BattlegroupGeneration();
        return descriptor;
    }

    /// <summary>
    /// A generated division by phase (Steel Division 2): its generation's income choices, and the phases of the game's
    /// divisions with them; nothing when its generation keeps those of the division it is made from.
    /// </summary>
    private static void GiveIncome(ModDivision entry, DivisionGeneration generation, IReadOnlyList<Division> game)
    {
        if (!generation.ByPhase || generation.Economy == "") return;
        entry.Economy = generation.Economy;
        if (SteelDivisionDivisions.PhasesOf(generation.Economy, game) is IReadOnlyList<DivisionPhase> phases) entry.Phases = [.. phases];
    }

    /// <summary>
    /// "Change…": gives a generated division another way of being made. Its points and costs follow; the user's own
    /// changes to its units are kept.
    /// </summary>
    /// <param name="game">The game's divisions, for the phases of a Steel Division 2 division's income choices.</param>
    public static void ChangeGeneration(Mod mod, string descriptor, DivisionGeneration generation, (string Country, string Side) nation, IReadOnlyList<Division>? game = null)
    {
        if (EntryOf(mod, descriptor) is not { IsGenerated: true } entry) return;
        entry.Generation = generation;
        (entry.Country, entry.Side) = (SteelDivisionDivisions.CountryOf(nation.Country, game ?? []), nation.Side);
        entry.ActivationPoints = generation.ActivationPoints;
        entry.Costs = generation.Costs();
        GiveIncome(entry, generation, game ?? []);
    }

    /// <summary>"Make Fixed": a generated division keeps the units it has now, as an ordinary new division (<see cref="ModDivision.MakeFixed"/>).</summary>
    public static void MakeFixed(Mod mod, IReadOnlyList<Division> game, string descriptor, DivisionRosters rosters)
    {
        if (EntryOf(mod, descriptor) is not { IsGenerated: true } entry) return;
        // its battlegroup is made from its units: fixed with them, as it is now
        if (entry.BattlegroupGeneration is not null) MakeBattlegroupFixed(mod, game, descriptor, rosters);
        entry.MakeFixed(StartOf(entry, game, rosters));
    }

    /// <summary>
    /// The division of the game a new division for a unit starts from: the first multiplayer division that has the
    /// unit, else the first of its nation, else the first of its side; null when the game has none.
    /// </summary>
    public static Division? StartFor(IReadOnlyList<Division> game, string unit, string nation, string side)
    {
        IEnumerable<Division> multiplayer = game.Where(division => division.IsForMultiplayer);
        return multiplayer.FirstOrDefault(division => division.Units.Any(each => each.Unit == unit))
            ?? multiplayer.FirstOrDefault(division => division.Country == SteelDivisionDivisions.CountryOf(nation, game) && nation != "")
            ?? multiplayer.FirstOrDefault(division => division.Side == side)
            ?? multiplayer.FirstOrDefault();
    }

    /// <summary>
    /// How a division is to have a unit added to it: as the game's multiplayer divisions with the unit most often have
    /// it (cards, units per card, veterancy, transports), the one with the fewest transports among those as common; a
    /// unit the mod made (a copy) as its model is had. For a unit in none, one card of one unit, at the lowest veterancy
    /// only, needing no transport: in a game whose divisions give units per card by phase (Steel Division 2), one unit
    /// in the first phase only, its commonest form there.
    /// </summary>
    public static DivisionUnit RuleFor(string unit, IReadOnlyList<Division> game, Mod? mod = null)
    {
        DivisionUnit? found = game.Where(division => division.IsForMultiplayer)
            .SelectMany(division => division.Units)
            .Where(each => each.Unit == unit)
            .GroupBy(Shape)
            .OrderByDescending(same => same.Count()).ThenBy(same => same.First().Transports.Count)
            .FirstOrDefault()?.First();
        if (found is not null) return found;
        if (mod?.Units.FirstOrDefault(each => each.Descriptor == unit) is { MadeFrom: { Length: > 0 } model } && model != unit
            && game.Any(division => division.Units.Any(each => each.Unit == model)))
            return RuleFor(model, game) with { Unit = unit };
        bool byPhase = game.Any(division => division.Units.Any(each => each.UnitsPerCardByPhase.Count > 0));
        return byPhase
            ? new DivisionUnit { Unit = unit, Cards = 1, UnitsPerCardByPhase = [1, 0, 0], VeterancyMultipliers = [1.0, 0, 0], AvailableWithoutTransport = true }
            : new DivisionUnit { Unit = unit, Cards = 1, UnitsPerCard = 1, VeterancyMultipliers = [1.0, 0, 0, 0], AvailableWithoutTransport = true };
    }

    /// <summary>How a division has a unit, as one text, so the divisions that have it alike are counted together.</summary>
    private static string Shape(DivisionUnit rule) =>
        string.Join("|", rule.Cards, rule.UnitsPerCard, string.Join(",", rule.UnitsPerCardByPhase), string.Join(",", rule.VeterancyMultipliers),
            rule.AvailableWithoutTransport, string.Join(",", rule.Transports));

    /// <summary>
    /// Renames a division shown: the mod's new division, or a game division (kept as a change; the game's own name
    /// given again lets the change go when it changes nothing else, and no other rule renames it).
    /// </summary>
    /// <param name="madeBefore">The division as the other rules that run make it; null when not known.</param>
    public static void Rename(Mod mod, IReadOnlyList<Division> game, string descriptor, string name, Division? madeBefore = null)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        entry.Name = name.Trim();
        if (game.FirstOrDefault(division => division.Descriptor == descriptor) is Division start) entry.ForgetUnchangedDetails(start, madeBefore);
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>
    /// A new division in the mod that is a copy of a division shown, named <paramref name="name"/>: the same details,
    /// the same units, the same changes the mod makes to them.
    /// </summary>
    /// <param name="shown">The division as it is shown, with what other rules make of it, which the copy then has as its own; null for the game's.</param>
    /// <param name="copies">As for <see cref="Apply"/>.</param>
    /// <returns>The copy's descriptor.</returns>
    public static string Duplicate(Mod mod, IReadOnlyList<Division> game, string descriptor, string name, Division? shown = null, IReadOnlyList<Division>? copies = null)
    {
        ModDivision? entry = EntryOf(mod, descriptor);
        HashSet<string> taken = [.. game.Select(division => division.Descriptor), .. mod.Divisions.Select(division => division.Descriptor)];
        ModDivision copy = entry?.Copy() ?? new ModDivision { StartsFrom = descriptor };
        copy.Descriptor = ModDivision.NewDescriptor(name, taken);
        copy.IsNew = true;
        copy.Prefix = Units.UnitValues.Kept(Units.ModUnit.PrefixForNew());
        copy.IsRemoved = false;
        copy.AsGame.Clear();
        // a deck number of its own, as two divisions cannot share one in deck codes
        copy.DeckNumber = NewDivisionStart.NextDeckNumber(game, mod);
        copy.Name = name.Trim();
        // a copy of a game division keeps its texts, as its other details
        Division? start = game.FirstOrDefault(division => division.Descriptor == descriptor);
        copy.Summary ??= start?.Summary ?? "";
        if (DivisionChangeRules.Has(mod.Game, DivisionDetail.History)) copy.History ??= start?.History ?? "";
        // the same battlegroup, under a name made from its own (the game's name is the other division's)
        copy.BattlegroupCards ??= start?.Battlegroup?.Cards.ToList();
        copy.BattlegroupName = "";
        if (shown is not null && (copies ?? game).FirstOrDefault(division => division.Descriptor == copy.StartsFrom) is Division from) copy.TakeWhatIsShown(shown, from);
        mod.Divisions.Add(copy);
        return copy.Descriptor;
    }

    /// <summary>
    /// Deletes a division shown: the mod's new division goes from the mod; a game division is taken out of the game's
    /// list (kept as a change, so it can be put back).
    /// </summary>
    public static void Delete(Mod mod, string descriptor)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        if (entry.IsNew) mod.Divisions.Remove(entry);
        else entry.IsRemoved = true;
    }

    /// <summary>
    /// "Official Battlegroup > Disable" and "Enable": the division's Official Battlegroup is left out of the game, or
    /// put back, kept in the mod as it is meanwhile.
    /// </summary>
    public static void SetBattlegroupOff(Mod mod, string descriptor, bool off)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        entry.BattlegroupOff = off;
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>
    /// "Official Battlegroup > Delete": a new division's battlegroup goes for good, its cards, name and Generation
    /// Settings with it; a game division's deck is left out of the game, the mod's changes to it gone (Enable gives the
    /// game's back).
    /// </summary>
    public static void DeleteBattlegroup(Mod mod, string descriptor)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        entry.BattlegroupCards = null;
        entry.BattlegroupName = "";
        entry.BattlegroupGeneration = null;
        entry.BattlegroupOff = !entry.IsNew;
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>Puts a game division the mod took out back in the game's list.</summary>
    public static void Restore(Mod mod, string descriptor)
    {
        if (EntryOf(mod, descriptor) is not ModDivision entry) return;
        entry.IsRemoved = false;
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>
    /// "Reset to Default": the mod's own changes to a game division go, and what the other rules that run make of it is
    /// set back to the game's, as the mod's change to it.
    /// </summary>
    /// <param name="madeBefore">The division as the other rules that run make it; null when not known.</param>
    public static void Reset(Mod mod, IReadOnlyList<Division> game, string descriptor, Division? madeBefore)
    {
        mod.Divisions.RemoveAll(each => !each.IsNew && each.Descriptor == descriptor);
        if (madeBefore is null || game.FirstOrDefault(division => division.Descriptor == descriptor) is not Division start) return;
        ModDivision entry = AddChange(mod, descriptor);
        foreach (string change in ModDivision.Differences(start, madeBefore).Where(change => CanReset(change, start, mod.Game))) entry.SetAsGame(change, start);
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>Whether a detail other rules change can be set back to the game's in a game.</summary>
    private static bool CanReset(string change, Division start, GameTitle game) => change.Split(':')[0] switch
    {
        "Units" => DivisionChangeRules.Writes(game, DivisionDetail.Units),
        "Battlegroup" or "BattlegroupName" => start.Battlegroup is not null && DivisionChangeRules.Writes(game, DivisionDetail.Battlegroup),
        "Name" => DivisionChangeRules.Writes(game, DivisionDetail.Name),
        "Nation" => DivisionChangeRules.Writes(game, DivisionDetail.Nation),
        "Type" => DivisionChangeRules.Writes(game, DivisionDetail.Type),
        "Tags" => DivisionChangeRules.Writes(game, DivisionDetail.Tags),
        "Summary" => DivisionChangeRules.Writes(game, DivisionDetail.Summary),
        "History" => DivisionChangeRules.Writes(game, DivisionDetail.History),
        "Points" => DivisionChangeRules.Writes(game, DivisionDetail.Points),
        "Phases" => DivisionChangeRules.Writes(game, DivisionDetail.Phases),
        "Economy" => DivisionChangeRules.Writes(game, DivisionDetail.Economy),
        "ListOrder" => DivisionChangeRules.Writes(game, DivisionDetail.ListOrder),
        "Emblem" => DivisionChangeRules.Writes(game, DivisionDetail.Emblem),
        "Standout" => DivisionChangeRules.Writes(game, DivisionDetail.Standout),
        "Costs" => DivisionChangeRules.Writes(game, DivisionDetail.Costs),
        _ => false,
    };

    /// <summary>Whether the mod takes a game division out of the game's list.</summary>
    public static bool IsRemoved(Mod mod, string descriptor) => EntryOf(mod, descriptor) is { IsRemoved: true };

    /// <summary>
    /// Changes a division shown's details (its nation, type, points, place in the list, emblem, standout units or
    /// costs), in the mod's new division or in its change to the game's. Details set back as the starting division has
    /// them are let go of, unless other rules change them, and so is a change left changing nothing.
    /// </summary>
    /// <param name="madeBefore">The division as the other rules that run make it; null when not known.</param>
    public static void ChangeDetails(Mod mod, IReadOnlyList<Division> game, string descriptor, Action<ModDivision> change, Division? madeBefore = null)
    {
        ModDivision entry = EntryOf(mod, descriptor) ?? AddChange(mod, descriptor);
        change(entry);
        Division start = game.First(division => division.Descriptor == entry.StartsFrom);
        TakeOverStandouts(entry, start, madeBefore);
        entry.ForgetUnchangedDetails(start, madeBefore);
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>The mod's change to a game division, made empty and added to the mod.</summary>
    private static ModDivision AddChange(Mod mod, string descriptor)
    {
        var change = new ModDivision { Descriptor = descriptor, StartsFrom = descriptor, Prefix = Units.UnitValues.Kept(Units.ModUnit.PrefixForNew()) };
        mod.Divisions.Add(change);
        return change;
    }
}
