using System.Text.Json.Nodes;
using EasyNdf.App.Controls;
using EasyNdf.App.Mods;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Finding;

namespace EasyNdf.App.Rules;

/// <summary>
/// The Mods tab's search and filter (<see cref="RuleQuery"/>), which leave out of the three lists what was not found.
/// Something found is always open: when what was open is left out, the first mod and rule set with something found open
/// by themselves. With nothing asked for any more, what was open before opens again, unless the user picked a mod, a
/// rule set or a rule meanwhile.
/// </summary>
public sealed partial class RulesModel
{
    private readonly RuleSearcher searcher = new();

    /// <summary>What the search box and the filter ask for.</summary>
    public RuleQuery Query { get; private set; } = new();

    /// <summary>What was found; null while the lists show everything.</summary>
    public FoundRules? Found { get; private set; }

    /// <summary>The counts beside the filter's choices, while its popup asks for them (<see cref="WantsCounts"/>).</summary>
    public FilterCounts? Counts { get; private set; }

    /// <summary>The files whose last runs the filter can ask about (set by the main view, from the Files tab).</summary>
    public Func<IReadOnlyList<FileEntry>> ListedFiles { get; set; } = () => [];

    /// <summary>Something else was found or counted: the search bar says so.</summary>
    public event Action? FoundChanged;

    /// <summary>The search ended without the bar, to show something it left out: the bar empties its box and filter.</summary>
    public event Action? SearchEnded;

    /// <summary>What was open when the search began, by name, as Undo can put other objects in place of the mods.</summary>
    private sealed record OpenThen(string Mod, string? RuleSet, ArmoryPart? Part, int Rule);

    private OpenThen? openThen;

    /// <summary>Whether the user picked something since the search began: it stays open when the search ends.</summary>
    private bool isPicked;

    /// <summary>The searches asked for so far: a slow one overtaken by another is dropped.</summary>
    private int searches;

    /// <summary>Whether the search under way, or the last one, asked for something new: the first thing found then opens.</summary>
    private bool asksAnew;

    /// <summary>Whether another mod is being opened by the search itself, which changes no mod.</summary>
    private bool isOpeningFound;

    /// <summary>
    /// Groups folded while the search shows some of what they hold: they start open, and folding one then is for this
    /// search only, not kept in the mod. A rule group by its heading, the others by <see cref="ModGroupKey"/> and
    /// <see cref="RuleSetGroupKey"/>.
    /// </summary>
    private readonly HashSet<object> foldedFound = [];

    /// <summary>Rules and rule sets made or edited since the search was asked for: they show, whether it finds them or not.</summary>
    private readonly HashSet<object> alsoShown = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the counts beside the filter's choices are wanted: while its popup is open.</summary>
    public bool WantsCounts
    {
        get => wantsCounts;
        set
        {
            if (value == wantsCounts) return;
            wantsCounts = value;
            if (value) FindAgain();
        }
    }
    private bool wantsCounts;

    /// <summary>Asks for something else; an empty query shows everything again.</summary>
    public void Search(RuleQuery query)
    {
        Query = query;
        asksAnew = true;
        foldedFound.Clear();
        alsoShown.Clear();
        FindAgain();
    }

    /// <summary>
    /// The mods changed (<see cref="AppData.ModsChanged"/>): the lists are drawn again, after searching again when a
    /// search is on.
    /// </summary>
    public void ModsChanged(ModsChange change)
    {
        if (isOpeningFound) return;
        // opening a mod and moving or switching mods change no rule
        if (!change.OrderOnly && !(change.OpenModChanged && !change.PresetsAdded)) searcher.Changed(change.Only);
        if (Found is null && !WantsCounts) Refresh();
        else FindAgain();
    }

    /// <summary>The last run of a file changed, by a Preview or export: found again when the filter asks about it.</summary>
    public void LastRunsChanged()
    {
        if (WantsCounts || Query.LastRun != RunOutcomes.None) FindAgain();
    }

    /// <summary>How much of the rules' text (bytes) is read at once, in some 10 ms; more is read beside the window's work.</summary>
    private const long ReadAtOnce = 4 << 20;

    /// <summary>Searches as asked for last, and shows what was found.</summary>
    private void FindAgain()
    {
        int turn = ++searches;
        if (!Query.ShowsLess && !WantsCounts) { Take(null); return; }
        Mod open = OpenMod;
        ListedMod[] mods = [.. ModStack.Ordered.Select(mod => new ListedMod(mod, ModStack.Runs(mod), ReferenceEquals(mod, open)))];
        RuleSearcher.Prepared search = searcher.Prepare(Query, mods, WantsCounts, ListedFiles(), ModConflictList.All.Select(conflict => conflict.Value));
        if (search.BytesToRead <= ReadAtOnce) { Take(search.Run()); return; }
        // what changed in the mods shows meanwhile, with what was found before
        Refresh();
        FindBeside(turn, search);
    }

    /// <summary>Does a longer search beside the window's work; the lists show what it found unless something else was asked for since.</summary>
    private async void FindBeside(int turn, RuleSearcher.Prepared search)
    {
        FoundRules found = await Task.Run(search.Run);
        if (turn == searches) Take(found);
    }

    /// <summary>Takes what was found, opens the first of it for a new search, and draws the lists.</summary>
    private void Take(FoundRules? found)
    {
        Found = Query.ShowsLess ? found : null;
        Counts = found?.Counts;
        (foundIn, foundRules) = (null, null);
        if (asksAnew)
        {
            asksAnew = false;
            OpenFound();
        }
        Refresh();
        FoundChanged?.Invoke();
    }

    /// <summary>
    /// Ends the search without opening anything: something it left out is about to show. The bar empties itself.
    /// </summary>
    public void EndSearch()
    {
        if (!Query.ShowsLess && !Query.InContents && Query.Scope == ModScope.All) return;
        searches++;
        Query = new RuleQuery();
        (Found, Counts, foundIn, foundRules, openThen, asksAnew) = (null, null, null, null, null, false);
        foldedFound.Clear();
        alsoShown.Clear();
        if (CurrentRule >= Rules.Count) CurrentRule = 0;
        // the mod it found stays open
        Data.KeepOpen();
        SearchEnded?.Invoke();
        FoundChanged?.Invoke();
    }

    /// <summary>Lets go of what the search keeps to be quick, once it has been out of use for a while.</summary>
    public void LetGoOfSearch()
    {
        if (Found is null && !WantsCounts) searcher.LetGo();
    }

    // ---- what is open while something is searched for ----

    /// <summary>Opens the first thing found, or, once nothing is asked for, what was open before.</summary>
    private void OpenFound()
    {
        if (Found is null)
        {
            OpenThen? back = openThen;
            openThen = null;
            if (back is null) return;
            if (!isPicked) Open(ModNamed(back.Mod) ?? OpenMod, back);
            // a rule picked in a group kept folded stays in view, with its group open
            else if (CurrentRule < Rules.Count) Reveal(CurrentRule);
            else CurrentRule = 0;
            return;
        }
        if (openThen is null) (openThen, isPicked) = (Now(), false);
        // each change of the words starts from what was open at first, so typing on does not wander from mod to mod;
        // looking in the open mod only, that is the one open now, which was looked in
        OpenThen from = isPicked || (Query.Scope == ModScope.Open && OpenMod.Name != openThen.Mod) ? Now() : openThen;
        Mod mod = ModNamed(from.Mod) ?? OpenMod;
        if (!Shows(mod))
        {
            List<Mod> shown = [.. ModStack.Ordered.Where(Shows)];
            mod = shown.Find(each => Query.Words != "" && each.Name.Contains(Query.Words, StringComparison.OrdinalIgnoreCase)) ?? shown.Find(ModStack.Runs) ?? shown.FirstOrDefault() ?? mod;
        }
        ModPreset? ruleSet = mod.Name == from.Mod ? RuleSetOf(mod, from) : null;
        if (ruleSet is null || !Shows(ruleSet))
            ruleSet = mod.PresetsInOrder().Where(preset => !preset.IsArmoryPreset).Concat(ArmoryPresets.AllOf(mod)).FirstOrDefault(Shows) is ModPreset first ? first : null;
        Open(mod, ruleSet is null ? from : new OpenThen(mod.Name, ruleSet.Name, ruleSet.ArmoryPart, ruleSet.Name == from.RuleSet && mod.Name == from.Mod ? from.Rule : 0));
    }

    private OpenThen Now() => new(OpenMod.Name, OpenPreset?.Name, OpenPreset?.ArmoryPart ?? OpenEmptyArmoryPart, CurrentRule);

    private static Mod? ModNamed(string name) => Data.Mods.FirstOrDefault(mod => mod.Name == name);

    private static ModPreset? RuleSetOf(Mod mod, OpenThen then) =>
        then.Part is ArmoryPart part ? ArmoryPresets.Of(mod, part) : mod.Presets.Find(preset => preset.Name == then.RuleSet && !preset.IsArmoryPreset);

    /// <summary>Opens a mod for now, with a rule set and a rule of it, without drawing the lists.</summary>
    private void Open(Mod mod, OpenThen then)
    {
        if (!ReferenceEquals(mod, OpenMod))
        {
            isOpeningFound = true;
            try { Data.OpenForNow(mod); }
            finally { isOpeningFound = false; }
        }
        (shownMod, shownModName) = (mod, mod.Name);
        ModPreset? was = OpenPreset;
        OpenPreset = RuleSetOf(mod, then);
        OpenEmptyArmoryPart = OpenPreset is null ? then.Part : null;
        selectedPresets.Clear();
        if (OpenPreset is not null) selectedPresets.Add(OpenPreset);
        presetAnchor = OpenPreset;
        int rule = Math.Clamp(then.Rule, 0, Math.Max(0, Rules.Count - 1));
        // among rules found, the first of them is selected rather than a heading, which is selected when a rule set opens
        bool isRule = rule < Rules.Count && !(IsHeading(Rules[rule]) && RulesFound() is not null);
        if (ReferenceEquals(was, OpenPreset) && CurrentRule == rule && isRule) return;
        CurrentRule = ruleAnchor = rule;
        selectedRules.Clear();
        if (isRule) selectedRules.Add(rule);
    }

    /// <summary>The app closes: a mod only the search opened is not the one to open at the next start, but the one that was open before.</summary>
    public void LeaveFoundMod()
    {
        if (openThen is not null && !isPicked && ModNamed(openThen.Mod) is not null) Data.State["openMod"] = openThen.Mod;
    }

    /// <summary>The user picked a mod, rule set or rule: it stays open when the search ends, as any mod they open.</summary>
    private void Picked()
    {
        if (Found is null) return;
        isPicked = true;
        // also when other words found another mod after the first pick
        if (!ReferenceEquals(Data.ChosenMod, OpenMod)) Data.Open(OpenMod);
    }

    // ---- what the lists show ----

    /// <summary>Whether the search leaves mods out of their list; looking in the open mod only, it keeps them all, to open another.</summary>
    public bool NarrowsMods => Found is not null && Query.Scope != ModScope.Open;

    /// <summary>Whether the search leaves rule sets out of their list.</summary>
    public bool NarrowsRuleSets => Found is not null && (Query.Narrows || HasNoMod);

    /// <summary>Whether the search found no mod at all: nothing shows, and what is open is not shown as such.</summary>
    public bool HasNoMod => NarrowsMods && Found!.Mods == 0 && alsoShown.Count == 0;

    /// <summary>Whether a mod shows in the list.</summary>
    public bool Shows(Mod mod) => !NarrowsMods || Found!.In(mod) is not null || (alsoShown.Count > 0 && ReferenceEquals(mod, OpenMod));

    /// <summary>Whether a rule set shows in the list, or a part of the Armory has something found.</summary>
    public bool Shows(ModPreset ruleSet) => !NarrowsRuleSets || Found!.In(ruleSet) is not null || alsoShown.Contains(ruleSet);

    /// <summary>The open mod's rule sets that show, in the order listed.</summary>
    public IReadOnlyList<ModPreset> ShownPresets => NarrowsRuleSets ? [.. Presets.Where(Shows)] : Presets;

    /// <summary>
    /// The open rule set as far as it shows: null when the search found nothing in it. A part of the Armory the user
    /// opened stays, with nothing found in it.
    /// </summary>
    public ModPreset? ShownPreset => OpenPreset is ModPreset open && !HasNoMod && (open.IsArmoryPreset || Shows(open)) ? open : null;

    /// <summary>"3 of 12" for a rule set the search found some rules of; null when all of it shows.</summary>
    public string? FoundTextOf(ModPreset ruleSet)
    {
        if (Found?.In(ruleSet)?.Places is not int[] places) return null;
        int all = ruleSet.RuleCountWithoutGroups;
        return places.Length < all ? FoundText(places.Length, all) : null;
    }

    /// <summary>"12 rules in 3 rule sets" for a mod's tooltip; null when nothing was picked out in it.</summary>
    public string? FoundTextOf(Mod mod) =>
        NarrowsMods && Found!.In(mod) is { Rules: > 0 } found ? Texts.Get("Rules.Search.InMod", ("rules", CountRules(found.Rules)), ("inRuleSets", Texts.CountWide("Rules.Search.InRuleSets", found.RuleSets))) : null;

    private static string FoundText(int found, int all) => Texts.Get("Rules.Search.Of", ("count", Texts.Number(found)), ("all", Texts.Number(all)));

    /// <summary>What was found in the open rule set, and the rules themselves: rules moved or added since keep or miss their mark whatever their place.</summary>
    private FoundInRuleSet? foundIn;
    private Dictionary<JsonNode, string>? foundRules;

    /// <summary>
    /// The open rule set's rules that show, each with the piece of it that holds the words when its name does not (else
    /// ""); null when all of them show.
    /// </summary>
    private Dictionary<JsonNode, string>? RulesFound()
    {
        if (!NarrowsRuleSets || OpenPreset is not ModPreset open || alsoShown.Contains(open)) return null;
        FoundInRuleSet? here = HasNoMod ? null : Found!.In(open);
        if (here is { Places: null }) return null;
        if (foundRules is null || !ReferenceEquals(here, foundIn))
        {
            foundIn = here;
            foundRules = new(ReferenceEqualityComparer.Instance);
            foreach (int place in here?.Places ?? [])
                if (place < Rules.Count && Rules[place] is JsonNode rule)
                    foundRules[rule] = here!.Holding.TryGetValue(place, out string? piece) && !((string?)rule["Name"] ?? "").Contains(Query.Words, StringComparison.OrdinalIgnoreCase) ? piece : "";
        }
        if (alsoShown.Count > 0)
            foreach (JsonNode? rule in Rules) if (rule is not null && alsoShown.Contains(rule)) foundRules.TryAdd(rule, "");
        return foundRules;
    }

    /// <summary>
    /// Keeps rules or rule sets just made in the lists while a search is on that may not find them; where nothing of the
    /// open rule set shows, the search ends instead.
    /// </summary>
    private void KeepShown(IEnumerable<object> made)
    {
        if (Found is null) return;
        if (ShownPreset is null) EndSearch();
        else alsoShown.UnionWith(made);
    }

    /// <summary>
    /// Undo and Redo put copies of rule sets in place of those there were: what was made or edited since the search was
    /// asked for is found again by its name, and goes on showing.
    /// </summary>
    private void FindShownAgain()
    {
        if (alsoShown.Count == 0) return;
        HashSet<string> ruleSets = [.. alsoShown.OfType<ModPreset>().Select(ruleSet => ruleSet.Name)];
        HashSet<(string?, string?)> rules = [.. alsoShown.OfType<JsonNode>().Select(NamedBy)];
        alsoShown.Clear();
        alsoShown.UnionWith(OpenMod.Presets.Where(ruleSet => ruleSets.Contains(ruleSet.Name)));
        alsoShown.UnionWith(Rules.OfType<JsonNode>().Where(rule => rules.Contains(NamedBy(rule))));
        (foundIn, foundRules) = (null, null);

        static (string?, string?) NamedBy(JsonNode rule) => ((string?)rule["Kind"], (string?)rule["Name"]);
    }

    // ---- folding while something is searched for ----

    /// <summary>What <see cref="FoldFound"/> knows a group of mods by.</summary>
    public static string ModGroupKey(string name) => "mods:" + name;

    /// <summary>What <see cref="FoldFound"/> knows a group of rule sets by.</summary>
    public static string RuleSetGroupKey(string name) => "rule sets:" + name;

    /// <summary>Whether a group is folded in what the search found.</summary>
    public bool IsFoldedFound(object group) => foldedFound.Contains(group);

    /// <summary>Folds a group of what the search found, or unfolds it, until something else is searched for.</summary>
    public void FoldFound(object group, bool folded)
    {
        if (folded) foldedFound.Add(group);
        else foldedFound.Remove(group);
    }

    // ---- moving while something is searched for ----

    /// <summary>
    /// Ctrl+Up and Ctrl+Down while the search shows some of the rules: each selected rule, or group's box, goes past the
    /// next line shown, as if dragged there: past the next rule of all, nothing would be seen to move.
    /// </summary>
    public void MoveSelectedAmongShown(int direction)
    {
        List<JsonNode?> picked = [.. SelectedRules.Select(place => Rules[place])];
        JsonNode? current = CurrentRule < Rules.Count ? Rules[CurrentRule] : null;
        var held = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (JsonNode? rule in direction < 0 ? picked : Enumerable.Reverse(picked))
        {
            int at = RuleRows.ToList().FindIndex(row => ReferenceEquals(row.Rule, rule));
            if (at < 0) continue;
            int to = at + direction;
            // a box passes what is after its own rules
            while (RuleRows[at].IsGroup && to < RuleRows.Count && to > at && ReferenceEquals(RuleRows[to].Heading, rule)) to++;
            if (to >= 0 && to < RuleRows.Count && !held.Contains(RuleRows[to].Rule))
                DropRules(RuleRows[at].Index, RuleRows[to].Index, direction < 0 ? DropSpot.Before : DropSpot.After);
            held.Add(rule!);
        }
        selectedRules.Clear();
        foreach (JsonNode? rule in picked) if (Rules.IndexOf(rule) is int place and >= 0) selectedRules.Add(place);
        if (current is not null && Rules.IndexOf(current) is int now and >= 0) CurrentRule = ruleAnchor = now;
        Refresh();
    }
}
