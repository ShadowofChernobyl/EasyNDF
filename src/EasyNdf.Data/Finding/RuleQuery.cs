namespace EasyNdf.Data.Finding;

/// <summary>Which mods the Mods tab's search looks in.</summary>
public enum ModScope
{
    /// <summary>All mods.</summary>
    All,
    /// <summary>Mods that are on, by their own switch and their group's.</summary>
    On,
    /// <summary>The open mod only: the mod list then keeps every mod, to open another.</summary>
    Open,
}

/// <summary>What a rule did in the last Preview or export; a rule can have done several of these.</summary>
[Flags]
public enum RunOutcomes
{
    /// <summary>It did not run, or nothing is known of it.</summary>
    None = 0,
    /// <summary>It changed something, in any of the files it ran on, or added a file or texts of its own.</summary>
    Changed = 1,
    /// <summary>It is on and ran, and changed nothing in any file.</summary>
    ChangedNothing = 2,
    /// <summary>It gave a warning, or wrote a value that would stop mod generation.</summary>
    ErrorsOrWarnings = 4,
    /// <summary>It changed a value another mod changes too.</summary>
    HasConflicts = 8,
}

/// <summary>
/// What the Mods tab's search box and filter ask for. In a section of the filter with several choices, a rule needs one
/// of them; it needs to pass every section. A section with no choice lets every rule through.
/// </summary>
public sealed record RuleQuery
{
    /// <summary>The words to find, without spaces around them; "" for none.</summary>
    public string Words { get; init; } = "";

    /// <summary>Whether the words are also looked for in what the rules hold, not in names alone.</summary>
    public bool InContents { get; init; }

    /// <summary>Which mods are looked in.</summary>
    public ModScope Scope { get; init; }

    /// <summary>A part of a file's name, such as "Ammunition": only rules for such files; "" for any.</summary>
    public string File { get; init; } = "";

    /// <summary>The rule types let through ("Edit", "Clone"); none for all.</summary>
    public IReadOnlySet<string> Kinds { get; init; } = new HashSet<string>();

    /// <summary>Whether rules that are on, or off, are let through; none for both.</summary>
    public IReadOnlySet<bool> Switches { get; init; } = new HashSet<bool>();

    /// <summary>Whether rules made in the Armory (true), or on the Mods tab (false), are let through; none for both.</summary>
    public IReadOnlySet<bool> MadeInArmory { get; init; } = new HashSet<bool>();

    /// <summary>What a rule did in the last run to be let through; None for whatever it did.</summary>
    public RunOutcomes LastRun { get; init; }

    /// <summary>Whether the filter leaves rules out, whatever their mod.</summary>
    public bool FiltersRules => Kinds.Count > 0 || Switches.Count > 0 || MadeInArmory.Count > 0 || LastRun != RunOutcomes.None || File != "";

    /// <summary>Whether the filter has any choice made.</summary>
    public bool IsFilterOn => FiltersRules || Scope != ModScope.All;

    /// <summary>Whether rule sets and rules are left out of the lists, by the words or the filter.</summary>
    public bool Narrows => Words != "" || FiltersRules;

    /// <summary>Whether anything is left out of the lists: rules, or the mods that are off.</summary>
    public bool ShowsLess => Narrows || Scope == ModScope.On;

    /// <summary>The same words with nothing chosen in the filter, looked for in names alone.</summary>
    public RuleQuery WithoutFilter() => new() { Words = Words };
}
