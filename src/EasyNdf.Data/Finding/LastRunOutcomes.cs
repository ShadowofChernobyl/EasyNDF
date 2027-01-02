using EasyNdf.Data.FileList;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Finding;

/// <summary>
/// What each rule did in the last Preview or export of the files, put together from every file it ran on, for the Mods
/// tab's filter. A run names its rules by the place they had then: a rule moved since is found by its name in the same
/// rule set, and one renamed is not found.
/// </summary>
public sealed class LastRunOutcomes
{
    private readonly Dictionary<ModPreset, RunOutcomes[]> outcomes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(ModPreset, string), int[]> placesByName = [];

    /// <summary>Whether any file has been run.</summary>
    public bool AnyRun { get; private set; }

    /// <summary>What a rule set's rules did, by place; null when none of them ran.</summary>
    public RunOutcomes[]? Of(ModPreset ruleSet) => outcomes.GetValueOrDefault(ruleSet);

    /// <summary>Goes through the files' last runs.</summary>
    /// <param name="files">The files.</param>
    /// <param name="mods">The mods, by name, each with its rule sets as they were when the search began (the lists can change under it).</param>
    /// <param name="factsOf">What is known of a rule set's rules.</param>
    /// <param name="conflicts">The values more than one mod changes, as the runs found them, each with its file's name.</param>
    public LastRunOutcomes(IEnumerable<FileEntry> files, IReadOnlyList<(string Mod, IReadOnlyList<ModPreset> RuleSets)> mods, Func<ModPreset, RuleFacts> factsOf, IEnumerable<ConflictedValue> conflicts)
    {
        Dictionary<string, IReadOnlyList<ModPreset>> byName = mods.GroupBy(mod => mod.Mod).ToDictionary(same => same.Key, same => same.First().RuleSets);
        var ofRun = new Dictionary<string, List<RuleSource>>();
        foreach (FileEntry file in files)
        {
            if (file.LastRun is not RunRecord run) continue;
            AnyRun = true;
            if (run.RuleSources.Count == 0) continue;
            ofRun[file.Name] = [.. run.RuleSources];
            // warnings and errors are few: a run with none needs no details worked out
            RunDetails? details = run.Result.Warnings.Count > 0 || run.ValueErrors.Count > 0 ? new RunDetails(run) : null;
            foreach (RuleSource source in run.RuleSources)
            {
                if (!byName.TryGetValue(source.Mod, out IReadOnlyList<ModPreset>? ruleSets)) continue;
                for (int at = 0; at < source.Count && source.First + at < run.Result.Stats.Count; at++)
                {
                    RuleStats rule = run.Result.Stats[source.First + at];
                    if (rule.Kind == "Group" || !RunDetails.IsOn(rule)) continue;
                    // a File or Texts rule edits nothing in the file it runs on: it adds a file or texts of its own
                    RunOutcomes did = rule.AllEdits > 0 || rule.Kind is "File" or "Text" ? RunOutcomes.Changed : RunRecord.IsIdle(rule) ? RunOutcomes.ChangedNothing : RunOutcomes.None;
                    if (details is not null && (details.WarningsOf(source.First + at).Count > 0 || details.ErrorsOf(source.First + at).Count > 0)) did |= RunOutcomes.ErrorsOrWarnings;
                    if (did != RunOutcomes.None) Add(ruleSets, source, at, rule.Name, file.Name, did, factsOf);
                }
            }
        }
        foreach (ConflictedValue value in conflicts)
            foreach (ModChange change in value.Changes)
                if (byName.TryGetValue(change.Mod, out IReadOnlyList<ModPreset>? ruleSets) && ofRun.TryGetValue(value.File, out List<RuleSource>? sources))
                {
                    // the place counts from the first of the mod's rules on the file
                    int first = sources.Where(source => source.Mod == change.Mod).Select(source => source.First).DefaultIfEmpty(0).Min();
                    foreach (RuleSource source in sources)
                        if (source.Mod == change.Mod && first + change.RuleIndex - source.First is int at && at >= 0 && at < source.Count)
                            Add(ruleSets, source, at, change.Rule, value.File, RunOutcomes.HasConflicts, factsOf);
                }
        // changed in one file and nothing in another: it changed something
        foreach (RunOutcomes[] ofSet in outcomes.Values)
            for (int place = 0; place < ofSet.Length; place++)
                if (ofSet[place].HasFlag(RunOutcomes.Changed)) ofSet[place] &= ~RunOutcomes.ChangedNothing;
    }

    private void Add(IReadOnlyList<ModPreset> ruleSets, RuleSource source, int at, string rule, string file, RunOutcomes did, Func<ModPreset, RuleFacts> factsOf)
    {
        if (source.RuleSet is string name)
        {
            if (ruleSets.FirstOrDefault(preset => preset.Name == name && !preset.IsArmoryPreset) is not ModPreset ruleSet) return;
            RuleFacts facts = factsOf(ruleSet);
            if (at < facts.Count && IsNamed(facts, at, rule)) Mark(ruleSet, facts, at, did);
            else foreach (int place in PlacesOf(ruleSet, facts, rule)) Mark(ruleSet, facts, place, did);
            return;
        }
        // the Armory's rules run picked by their file from all its presets: found again by name among those for the file
        foreach (ModPreset preset in ruleSets.Where(preset => preset.IsArmoryPreset))
        {
            RuleFacts facts = factsOf(preset);
            foreach (int place in PlacesOf(preset, facts, rule))
                if (facts.Files[place] is string files && files.Split('\n').Any(each => Units.UnitReader.SameFile(each, file))) Mark(preset, facts, place, did);
        }
    }

    private void Mark(ModPreset ruleSet, RuleFacts facts, int place, RunOutcomes did)
    {
        if (!outcomes.TryGetValue(ruleSet, out RunOutcomes[]? ofSet)) outcomes[ruleSet] = ofSet = new RunOutcomes[facts.Count];
        ofSet[place] |= did;
    }

    /// <summary>The name a run gives a rule without one.</summary>
    private const string Unnamed = "(unnamed)";

    private static bool IsNamed(RuleFacts facts, int place, string name) => facts.Names[place] == name || (facts.Names[place] == "" && name == Unnamed);

    private int[] PlacesOf(ModPreset ruleSet, RuleFacts facts, string name)
    {
        if (placesByName.TryGetValue((ruleSet, name), out int[]? known)) return known;
        return placesByName[(ruleSet, name)] = [.. Enumerable.Range(0, facts.Count).Where(place => IsNamed(facts, place, name) && !facts.IsHeading(place))];
    }
}
