namespace EasyNdf.Engine.Rules;

/// <summary>What one rule did in one run.</summary>
public sealed class RuleStats
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required bool Enabled { get; init; }

    /// <summary>Whether the rule sits after a group's box: the group above it ended before it (<see cref="Rule.OutOfGroup"/>).</summary>
    public bool OutOfGroup { get; init; }

    /// <summary>How many descriptors the rule applied to.</summary>
    public int Matched { get; set; }

    /// <summary>How many values it changed (or descriptors it added, cloned or removed).</summary>
    public int Edits { get; set; }

    /// <summary>How many times the rule's actions changed a variable: it wrote nothing for those, but did something.</summary>
    public int VariableChanges { get; set; }

    /// <summary>Its edits as shown to the user: the values it changed and the variables it changed.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int AllEdits => Edits + VariableChanges;

    /// <summary>How many times it could not do what it was asked, for any reason.</summary>
    public int Skipped { get; set; }

    /// <summary>True when the rule did not run because its group is switched off.</summary>
    public bool OffByGroup { get; set; }
}

/// <summary>
/// One item a rule looked at, for the Export log (<see cref="RunOptions.TraceSteps"/>): a descriptor, or whatever its
/// Applies to walks (an object of one type, the file's constants), whether it passed the rule's conditions, and the edits
/// the rule made to it. Every edit is kept, however many the rule makes.
/// </summary>
public sealed class ScopeStep(string item, bool passed, string reason)
{
    public string Item { get; } = item;

    /// <summary>Whether the rule went on to edit it: its conditions passed (and, for a Lookup, it matched a collected value).</summary>
    public bool Passed { get; internal set; } = passed;

    /// <summary>
    /// Why it passed or not: the rule's conditions, each with ✓ or ✗ and the value found, or the group's when the group
    /// left it out.
    /// </summary>
    public string Reason { get; internal set; } = reason;
    public List<EditLogEntry> Edits { get; } = [];

    /// <summary>Why the rule's actions left a value as it was: the target not found, already that value, held at the Maximum.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>What the rule did to it that is not a value changed: removed, added, cloned, a variable changed.</summary>
    public List<string> Done { get; } = [];
}

/// <summary>A warning shown on the Files tab after a run.</summary>
/// <param name="Rule">The rule's name.</param>
/// <param name="Message">What went wrong, for the user.</param>
/// <param name="Type">"number" for warnings about numbers that could not be used; null otherwise.</param>
public sealed record RunWarning(string Rule, string Message, string? Type = null);

/// <summary>Everything a run produces.</summary>
public sealed class RunResult
{
    /// <summary>The exported file, or null when the text was not asked for.</summary>
    public string? Text { get; init; }

    /// <summary>
    /// Empty when everything the rules wrote reads back as valid NDF; otherwise the error, with the line number in the
    /// exported file.
    /// </summary>
    public string ParseError { get; init; } = "";

    /// <summary>One entry per rule, in the order of the rules.</summary>
    public required List<RuleStats> Stats { get; init; }

    /// <summary>One edit log per rule, in the order of the rules.</summary>
    public required List<List<EditLogEntry>> Logs { get; init; }

    public required List<RunWarning> Warnings { get; init; }

    /// <summary>
    /// One list per rule, in the order of the rules, of each item it looked at (<see cref="RunOptions.TraceSteps"/>); null
    /// when not asked for.
    /// </summary>
    public List<List<ScopeStep>>? Steps { get; init; }

    /// <summary>
    /// One list per rule, in the order of the rules, of what the Export log says of the rule as a whole: why it did not
    /// run, a Check's result, a Lookup's values collected, a variable's value; null when steps are not kept.
    /// </summary>
    public List<List<string>>? RuleNotes { get; init; }

    /// <summary>The variables as the last rule left them, by name: a rule's action may change one.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();

    /// <summary>The total of all rules' edits.</summary>
    public int Edits => Stats.Sum(s => s.Edits);

    /// <summary>The edits as shown to the user: <see cref="Edits"/> and the variables the rules changed.</summary>
    public int AllEdits => Stats.Sum(s => s.AllEdits);
}

/// <summary>Settings for a run.</summary>
public sealed class RunOptions
{
    /// <summary>Produce the exported text. Without it, only counts and logs are made (for Preview).</summary>
    public bool WantText { get; init; } = true;

    /// <summary>
    /// Keep each item every rule looks at, with whether it passed and every edit made to it (<see cref="RunResult.Steps"/>),
    /// for the Export log. Off unless asked for: a large mod's rules look at a great many items.
    /// </summary>
    public bool TraceSteps { get; init; }

    /// <summary>How many edit log entries each rule keeps. Counting goes on past it.</summary>
    public int LogLimit { get; init; } = 500;

    /// <summary>
    /// Other loaded files a Lookup rule can read, by lower-case file name.
    /// </summary>
    public IReadOnlyDictionary<string, string> OtherFiles { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// The game's own version of the file, asked for only when a Clone's source is not in the file (an earlier mod
    /// removed it): the copy is then made from the game's. Null, or giving null, for none.
    /// </summary>
    public Func<string?>? GameOriginal { get; init; }

    /// <summary>
    /// Reads the data file a Table or Variable rule names ("Read from a file"), as the app finds it; null when it
    /// cannot be read. Null for none: such rules then use their own text.
    /// </summary>
    public Func<string, string?>? ReadDataFile { get; init; }

    /// <summary>The reader every run uses when it is given none (<see cref="ReadDataFile"/>): the app sets it at start.</summary>
    public static Func<string, string?>? DataFileReader { get; set; }

    /// <summary>"Keep source comments". When false, rules run on the file as it reads without its comments.</summary>
    public bool KeepSourceComments { get; init; } = true;

    /// <summary>Read back what the rules wrote, to catch text that is not valid NDF before it is saved.</summary>
    public bool CheckOutput { get; init; } = true;

    /// <summary>The mod's name, for "Edited by" comments. Empty for none.</summary>
    public string ModName { get; init; } = "";

    /// <summary>The "Decimal places" setting, or null for no limit.</summary>
    public int? DecimalPlaces { get; init; }

    /// <summary>
    /// Where each rule set begins among the rules, in order, with the shared variables (those of a mod, or of all mods)
    /// as they stand when it begins. With none, the rules are one rule set and every Variable rule is its own.
    /// </summary>
    public IReadOnlyList<RuleSegment> Segments { get; init; } = [];
}

/// <summary>A rule set among the rules of a run (<see cref="RunOptions.Segments"/>).</summary>
/// <param name="Start">The index of its first rule.</param>
/// <param name="Shared">The shared variables it can use, by name, with their values as it begins.</param>
public sealed record RuleSegment(int Start, IReadOnlyDictionary<string, string> Shared);
