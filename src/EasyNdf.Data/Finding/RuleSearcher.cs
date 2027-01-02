using System.Collections.Concurrent;
using EasyNdf.Data.FileList;

namespace EasyNdf.Data.Finding;

/// <summary>A mod as the Mods tab lists it.</summary>
/// <param name="Mod">The mod.</param>
/// <param name="IsOn">Whether it is on, by its own switch and its group's.</param>
/// <param name="IsOpen">Whether it is the open one.</param>
public readonly record struct ListedMod(Mod Mod, bool IsOn, bool IsOpen);

/// <summary>
/// Searches every rule of every mod for the Mods tab. Tuned for speed: names, types and switches are read once and kept,
/// so a search by name over 50,000 rules takes a few milliseconds; what rules hold is read from their text on several
/// cores, about a tenth of a second for 130 MB of it, and only again for rule sets that changed. Keep it that way when
/// tidying.
/// </summary>
public sealed class RuleSearcher
{
    /// <summary>
    /// The text of the rule sets in use, with what is known of their rules: read on the thread they are changed on, and
    /// again after each change (<see cref="Changed"/>). Those put away never change and need none of this.
    /// </summary>
    private readonly Dictionary<ModPreset, (byte[] Text, RuleFacts Facts)> inUse = new(ReferenceEqualityComparer.Instance);

    /// <summary>The rules found to hold <see cref="heldWords"/>, by their rule set's text: packed, or as <see cref="inUse"/> has it.</summary>
    private ConcurrentDictionary<object, IReadOnlyDictionary<int, string>> held = new(ReferenceEqualityComparer.Instance);
    private string heldWords = "";

    /// <summary>The rules put away whose facts are kept, to let go of them.</summary>
    private readonly ConcurrentDictionary<PackedBytes, bool> kept = new(ReferenceEqualityComparer.Instance);

    /// <summary>Mods changed: the rule sets in use are read again at the next search.</summary>
    /// <param name="only">The one mod whose contents changed; null when any may have.</param>
    public void Changed(Mod? only = null)
    {
        if (only is null) inUse.Clear();
        else foreach (ModPreset ruleSet in only.Presets) inUse.Remove(ruleSet);
    }

    /// <summary>Nothing is searched for any more: what was kept for the next search goes.</summary>
    public void LetGo()
    {
        inUse.Clear();
        (held, heldWords) = (new(ReferenceEqualityComparer.Instance), "");
        foreach (PackedBytes rules in kept.Keys) RuleFacts.LetGoOf(rules);
        kept.Clear();
    }

    /// <summary>
    /// Gets a search ready, on the thread the mods are changed on; <see cref="Prepared.Run"/> then does it, on any thread.
    /// </summary>
    /// <param name="query">What to look for.</param>
    /// <param name="mods">The mods, in the order listed.</param>
    /// <param name="withCounts">Whether the counts beside the filter's choices are wanted.</param>
    /// <param name="files">The files whose last runs the filter asks about.</param>
    /// <param name="conflicts">The values more than one mod changes, as those runs found them.</param>
    public Prepared Prepare(RuleQuery query, IReadOnlyList<ListedMod> mods, bool withCounts, IEnumerable<FileEntry> files, IEnumerable<ConflictedValue> conflicts)
    {
        bool inContents = query.InContents && query.Words != "";
        if (inContents && !string.Equals(heldWords, query.Words, StringComparison.OrdinalIgnoreCase)) (held, heldWords) = (new(ReferenceEqualityComparer.Instance), query.Words);
        bool asksRuns = withCounts || query.LastRun != RunOutcomes.None;
        var prepared = new Prepared
        {
            Query = query, WithCounts = withCounts, Held = inContents ? held : null, Kept = kept,
            Files = asksRuns ? [.. files] : null, Conflicts = asksRuns ? [.. conflicts] : [],
        };
        foreach (ListedMod mod in mods)
        {
            var ruleSets = new List<Prepared.RuleSetToRead>();
            // the Armory's presets last, as they are listed apart
            foreach (ModPreset ruleSet in mod.Mod.PresetsInOrder().OrderBy(preset => preset.IsArmoryPreset))
            {
                PackedBytes? packed = ruleSet.PackedRules;
                if (packed is null && !inUse.ContainsKey(ruleSet) && ruleSet.RulesUtf8() is byte[] text) inUse[ruleSet] = (text, RuleFacts.Read(text));
                (byte[] Text, RuleFacts Facts)? used = packed is null ? inUse[ruleSet] : null;
                ruleSets.Add(new Prepared.RuleSetToRead(ruleSet, packed, used?.Text, used?.Facts, ruleSet.IsArmoryPreset ? "" : string.Join("\n", RuleSetFiles.Named(ruleSet))));
                long length = packed?.Length ?? used!.Value.Text.Length;
                if (packed is not null && !RuleFacts.AreKeptWith(packed)) prepared.BytesToRead += length;
                if (inContents && !held.ContainsKey((object?)packed ?? used!.Value.Text)) prepared.BytesToRead += length;
            }
            prepared.Mods.Add((mod, ruleSets));
        }
        return prepared;
    }

    /// <summary>A search ready to be done.</summary>
    public sealed class Prepared
    {
        internal sealed record RuleSetToRead(ModPreset RuleSet, PackedBytes? Packed, byte[]? Text, RuleFacts? Facts, string Files);

        internal RuleQuery Query { get; init; } = new();
        internal bool WithCounts { get; init; }
        internal List<(ListedMod Mod, List<RuleSetToRead> RuleSets)> Mods { get; } = [];
        internal ConcurrentDictionary<object, IReadOnlyDictionary<int, string>>? Held { get; init; }
        internal ConcurrentDictionary<PackedBytes, bool> Kept { get; init; } = new();
        internal FileEntry[]? Files { get; init; }
        internal ConflictedValue[] Conflicts { get; init; } = [];

        /// <summary>How much of the rules' text must be read for it: little is read at once, much is better read on other threads than the window's.</summary>
        public long BytesToRead { get; internal set; }

        /// <summary>Does the search.</summary>
        public FoundRules Run()
        {
            RuleSetToRead[] all = [.. Mods.SelectMany(mod => mod.RuleSets)];
            var facts = new RuleFacts[all.Length];
            var holding = new IReadOnlyDictionary<int, string>?[all.Length];
            void Read(int at)
            {
                RuleSetToRead ruleSet = all[at];
                facts[at] = ruleSet.Facts ?? RuleFacts.Of(ruleSet.Packed!);
                if (ruleSet.Packed is not null) Kept.TryAdd(ruleSet.Packed, true);
                if (Held is not null) holding[at] = Held.GetOrAdd((object?)ruleSet.Packed ?? ruleSet.Text!, _ => RuleContents.Holding(ruleSet.Text ?? ruleSet.Packed!.Unpack(), Query.Words));
            }
            if (BytesToRead > WorthThreads) OwnThreads.For(all.Length, Read);
            else for (int at = 0; at < all.Length; at++) Read(at);

            LastRunOutcomes? lastRun = null;
            if (Files is not null)
            {
                var factsOf = new Dictionary<ModPreset, RuleFacts>(ReferenceEqualityComparer.Instance);
                for (int at = 0; at < all.Length; at++) factsOf[all[at].RuleSet] = facts[at];
                lastRun = new LastRunOutcomes(Files, [.. Mods.Select(mod => (mod.Mod.Mod.Name, (IReadOnlyList<ModPreset>)[.. mod.RuleSets.Select(each => each.RuleSet)]))], ruleSet => factsOf[ruleSet], Conflicts);
            }
            int place = 0;
            var toSearch = new List<ModToSearch>();
            foreach ((ListedMod mod, List<RuleSetToRead> ruleSets) in Mods)
            {
                var ready = new List<RuleSetToSearch>(ruleSets.Count);
                foreach (RuleSetToRead ruleSet in ruleSets)
                {
                    ready.Add(new RuleSetToSearch(ruleSet.RuleSet, facts[place], ruleSet.Files) { Holding = holding[place], LastRun = lastRun?.Of(ruleSet.RuleSet) });
                    place++;
                }
                toSearch.Add(new ModToSearch(mod.Mod, mod.IsOn, mod.IsOpen, ready));
            }
            return FoundRules.Find(Query, toSearch, WithCounts);
        }

        /// <summary>The bytes to read that are worth threads of their own: fewer are read sooner than the threads start.</summary>
        private const long WorthThreads = 1 << 20;
    }
}
