namespace EasyNdf.Data.Finding;

/// <summary>A rule set to look in, with what is known of its rules.</summary>
/// <param name="RuleSet">The rule set.</param>
/// <param name="Facts">Its rules' names, types and switches.</param>
/// <param name="Files">The files it applies to, a line each; "" for an Armory preset, whose rules each name their own.</param>
public sealed record RuleSetToSearch(ModPreset RuleSet, RuleFacts Facts, string Files)
{
    /// <summary>The rules that hold the words, by place (<see cref="RuleContents"/>); null when only names are looked in.</summary>
    public IReadOnlyDictionary<int, string>? Holding { get; init; }

    /// <summary>What each rule did in the last run, by place; null when it is not known or not asked for.</summary>
    public RunOutcomes[]? LastRun { get; init; }
}

/// <summary>A mod to look in.</summary>
/// <param name="Mod">The mod.</param>
/// <param name="IsOn">Whether it is on, by its own switch and its group's.</param>
/// <param name="IsOpen">Whether it is the open one.</param>
/// <param name="RuleSets">Its rule sets in the order listed, its Armory presets after them.</param>
public sealed record ModToSearch(Mod Mod, bool IsOn, bool IsOpen, IReadOnlyList<RuleSetToSearch> RuleSets);

/// <summary>What was found in a rule set.</summary>
/// <param name="Places">The places of the rules found, in order; null when the whole rule set shows, found by its name or its mod's.</param>
/// <param name="Holding">For rules found by what they hold and not by name: the piece that holds the words, by place.</param>
public sealed record FoundInRuleSet(int[]? Places, IReadOnlyDictionary<int, string> Holding)
{
    /// <summary>Whether a rule was found; a heading is not asked about, it shows with its rules.</summary>
    public bool Has(int place) => Places is null || Array.BinarySearch(Places, place) >= 0;
}

/// <summary>How much was found in a mod: rules picked out, and rule sets.</summary>
public sealed record FoundInMod(int Rules, int RuleSets);

/// <summary>How many rules each choice of the filter would show, beside what the words and its other sections let through.</summary>
public sealed class FilterCounts
{
    /// <summary>For each rule type.</summary>
    public Dictionary<string, int> Kinds { get; } = [];

    /// <summary>For rules on and off.</summary>
    public Dictionary<bool, int> Switches { get; } = [];

    /// <summary>For rules made in the Armory and on the Mods tab.</summary>
    public Dictionary<bool, int> MadeInArmory { get; } = [];

    /// <summary>For each outcome of the last run.</summary>
    public Dictionary<RunOutcomes, int> LastRun { get; } = [];

    /// <summary>For all mods, those on, and the open one.</summary>
    public Dictionary<ModScope, int> Scopes { get; } = [];

    internal static void Add<T>(Dictionary<T, int> counts, T choice) where T : notnull => counts[choice] = counts.GetValueOrDefault(choice) + 1;
}

/// <summary>What the Mods tab's search found in all the mods.</summary>
public sealed class FoundRules
{
    private readonly Dictionary<Mod, FoundInMod> mods = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ModPreset, FoundInRuleSet> ruleSets = new(ReferenceEqualityComparer.Instance);

    /// <summary>What was asked.</summary>
    public RuleQuery Query { get; private init; } = new();

    /// <summary>How many rules were picked out, in how many rule sets and mods.</summary>
    public int Rules { get; private set; }

    /// <summary>How many rule sets were found.</summary>
    public int RuleSets { get; private set; }

    /// <summary>How many mods were found: those that show.</summary>
    public int Mods => mods.Count;

    /// <summary>The filter's counts; null when not asked for.</summary>
    public FilterCounts? Counts { get; private init; }

    /// <summary>What was found in a mod; null for nothing, when it is left out of the list.</summary>
    public FoundInMod? In(Mod mod) => mods.GetValueOrDefault(mod);

    /// <summary>What was found in a rule set; null for nothing, when it is left out of the list.</summary>
    public FoundInRuleSet? In(ModPreset ruleSet) => ruleSets.GetValueOrDefault(ruleSet);

    private static readonly Dictionary<int, string> NoPieces = [];

    /// <summary>
    /// Looks for rules. A rule is found by its name (or by what it holds, when that is looked in); a rule set by its
    /// name too, with all its rules, when none of them is found; a mod likewise, with all its rule sets, when nothing in
    /// it is. The filter then leaves out the rules it does not let through.
    /// </summary>
    /// <param name="query">What to look for.</param>
    /// <param name="mods">The mods, in the order listed.</param>
    /// <param name="withCounts">Whether the filter's counts are wanted too.</param>
    public static FoundRules Find(RuleQuery query, IReadOnlyList<ModToSearch> mods, bool withCounts = false)
    {
        var found = new FoundRules { Query = query, Counts = withCounts ? new FilterCounts() : null };
        foreach (ModToSearch mod in mods)
        {
            bool isLookedIn = query.Scope switch { ModScope.On => mod.IsOn, ModScope.Open => mod.IsOpen, _ => true };
            if (!isLookedIn && !withCounts) continue;
            (List<(RuleSetToSearch In, List<int>? Places)> named, bool byModName) = ByWords(query, mod);
            if (withCounts) found.Count(mod, named, isLookedIn);
            if (!isLookedIn) continue;
            int rules = 0, ruleSets = 0, held = 0;
            foreach ((RuleSetToSearch ruleSet, List<int>? places) in named)
            {
                int[]? shown = places?.ToArray();
                if (query.FiltersRules)
                {
                    shown = [.. (places ?? RulesOf(ruleSet.Facts)).Where(place => Fails(query, ruleSet, place) == 0)];
                    if (shown.Length == 0) continue;
                }
                held++;
                if (shown is not null) rules += shown.Length;
                if (!byModName || query.FiltersRules) ruleSets++;
                found.ruleSets[ruleSet.RuleSet] = new FoundInRuleSet(shown, shown is null || ruleSet.Holding is null ? NoPieces : ruleSet.Holding);
            }
            // with no words and no filter on rules, every mod looked in shows as it is
            bool isFound = held > 0 || (!query.FiltersRules && (query.Words == "" || Holds(mod.Mod.Name, query.Words)));
            if (!isFound) continue;
            found.mods[mod.Mod] = new FoundInMod(rules, ruleSets);
            found.Rules += rules;
            found.RuleSets += ruleSets;
        }
        return found;
    }

    private static bool Holds(string name, string words) => name.Contains(words, StringComparison.OrdinalIgnoreCase);

    /// <summary>The places of a rule set's rules, group headings left out.</summary>
    private static IEnumerable<int> RulesOf(RuleFacts facts)
    {
        for (int place = 0; place < facts.Count; place++) if (!facts.IsHeading(place)) yield return place;
    }

    /// <summary>
    /// What the words alone find in a mod: each rule set with the rules found, or null for all of them; and whether
    /// nothing but the mod's own name holds the words.
    /// </summary>
    private static (List<(RuleSetToSearch In, List<int>? Places)> Found, bool ByModName) ByWords(RuleQuery query, ModToSearch mod)
    {
        if (query.Words == "") return ([.. mod.RuleSets.Select(ruleSet => (ruleSet, (List<int>?)null))], false);
        var found = new List<(RuleSetToSearch, List<int>?)>();
        foreach (RuleSetToSearch ruleSet in mod.RuleSets)
        {
            List<int>? places = null;
            for (int place = 0; place < ruleSet.Facts.Count; place++)
                if (!ruleSet.Facts.IsHeading(place) && (Holds(ruleSet.Facts.Names[place], query.Words) || ruleSet.Holding?.ContainsKey(place) == true)) (places ??= []).Add(place);
            // the Armory's presets are named after its parts, on screen in the user's language: their names find nothing
            if (places is not null || (!ruleSet.RuleSet.IsArmoryPreset && Holds(ruleSet.RuleSet.Name, query.Words))) found.Add((ruleSet, places));
        }
        if (found.Count > 0 || !Holds(mod.Mod.Name, query.Words)) return (found, false);
        return ([.. mod.RuleSets.Select(ruleSet => (ruleSet, (List<int>?)null))], true);
    }

    /// <summary>The filter's sections a rule fails, as bits: 1 its type, 2 its switch, 4 where it was made, 8 the last run, 16 its file.</summary>
    private static int Fails(RuleQuery query, RuleSetToSearch ruleSet, int place)
    {
        RuleFacts facts = ruleSet.Facts;
        int fails = 0;
        if (query.Kinds.Count > 0 && !query.Kinds.Contains(facts.Kinds[place])) fails |= 1;
        if (query.Switches.Count > 0 && !query.Switches.Contains(facts.AreOn[place])) fails |= 2;
        if (query.MadeInArmory.Count > 0 && !query.MadeInArmory.Contains(ruleSet.RuleSet.IsArmoryPreset)) fails |= 4;
        if (query.LastRun != RunOutcomes.None && (query.LastRun & OutcomeOf(ruleSet, place)) == 0) fails |= 8;
        if (query.File != "" && !Holds(ruleSet.Files, query.File) && !(facts.Files[place] is string files && Holds(files, query.File))) fails |= 16;
        return fails;
    }

    private static RunOutcomes OutcomeOf(RuleSetToSearch ruleSet, int place) =>
        ruleSet.LastRun is RunOutcomes[] outcomes && place < outcomes.Length ? outcomes[place] : RunOutcomes.None;

    private static readonly RunOutcomes[] Outcomes = [RunOutcomes.Changed, RunOutcomes.ChangedNothing, RunOutcomes.ErrorsOrWarnings, RunOutcomes.HasConflicts];

    /// <summary>
    /// Counts a mod's rules for the filter's choices: a rule counts for a choice when only that choice's own section
    /// could leave it out, so each number is what the list would hold with that choice alone in its section.
    /// </summary>
    private void Count(ModToSearch mod, List<(RuleSetToSearch In, List<int>? Places)> named, bool isLookedIn)
    {
        foreach ((RuleSetToSearch ruleSet, List<int>? places) in named)
            foreach (int place in places ?? RulesOf(ruleSet.Facts))
            {
                int fails = Fails(Query, ruleSet, place);
                if (fails == 0)
                {
                    FilterCounts.Add(Counts!.Scopes, ModScope.All);
                    if (mod.IsOn) FilterCounts.Add(Counts.Scopes, ModScope.On);
                    if (mod.IsOpen) FilterCounts.Add(Counts.Scopes, ModScope.Open);
                }
                if (!isLookedIn) continue;
                if ((fails & ~1) == 0) FilterCounts.Add(Counts!.Kinds, ruleSet.Facts.Kinds[place]);
                if ((fails & ~2) == 0) FilterCounts.Add(Counts!.Switches, ruleSet.Facts.AreOn[place]);
                if ((fails & ~4) == 0) FilterCounts.Add(Counts!.MadeInArmory, ruleSet.RuleSet.IsArmoryPreset);
                if ((fails & ~8) != 0) continue;
                RunOutcomes outcome = OutcomeOf(ruleSet, place);
                foreach (RunOutcomes each in Outcomes) if (outcome.HasFlag(each)) FilterCounts.Add(Counts!.LastRun, each);
            }
    }
}
