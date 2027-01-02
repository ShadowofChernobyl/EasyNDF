using System.Globalization;
using System.Text.RegularExpressions;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Text;
using EasyNdf.Engine.Writing;

namespace EasyNdf.Engine.Rules;

/// <summary>
/// Runs a list of rules over one loaded file, in list order, and writes the result.
/// </summary>
/// <remarks>
/// <para>Each rule type has its own method below. They share a few things, set up in <see cref="Run"/>:</para>
/// <list type="bullet">
/// <item>Variables: {Name} in any value is replaced by the value of a Variable rule.</item>
/// <item>Groups: a Group rule's conditions apply to the rules under it, up to the next group; a switched-off group switches them off.</item>
/// <item>Scope: some rule types can work on every object of one type, or on the file's constants, instead of on each descriptor.</item>
/// </list>
/// </remarks>
public sealed partial class RuleRunner
{
    private readonly NdfDocument document;
    private readonly List<Rule?> rules;
    private readonly RunOptions options;
    private readonly string modName;
    private readonly int? decimalPlaces;
    private readonly string lineBreak; // the file's: "\r\n" or "\n"

    private readonly List<WorkItem> work;
    private readonly Dictionary<string, string> variables = [];
    private readonly List<RuleStats> stats;
    private readonly List<List<EditLogEntry>> logs;
    // the Export log's: each item each rule looked at (RunOptions.TraceSteps), and what it says of each rule as a
    // whole; null when not asked for
    private readonly List<List<ScopeStep>>? steps;
    private readonly List<List<string>>? ruleNotes;
    private readonly List<RunWarning> warnings = [];
    private readonly OrderedDictionary<string, string> renamed = new();
    private readonly Dictionary<string, NdfDocument> otherFilesRead = [];

    // the rule that is running
    private List<EditLogEntry> log = [];
    private RuleStats current = null!;

    /// <summary>The note when Each descriptor runs on a file that holds only constants, such as DivisionCostMatrix.ndf.</summary>
    public const string OnlyConstantsNote = "This file has only constants, no descriptors. For them, choose Applies to: Each constant.";
    // the rule's items looked at, the one it is editing now, and what is said of the rule, for the Export log
    private List<ScopeStep>? currentSteps;
    private List<string>? currentRuleNotes;
    private ScopeStep? step;
    private Group? group;

    private sealed record Group(bool On, List<Condition> Conditions, bool GateIsAll, string Name = "");

    private RuleRunner(NdfDocument document, List<Rule?> rules, RunOptions options)
    {
        this.rules = rules;
        this.options = options;
        modName = options.ModName.Replace("*/", "* /");
        decimalPlaces = options.DecimalPlaces is int d && d >= 0 ? Math.Min(12, d) : null;

        // With "Keep source comments" off, the rules run on the file as it reads without its comments.
        this.document = document;
        if (!options.KeepSourceComments && (options.WantText || options.CheckOutput))
        {
            string bare = CommentText.RemoveComments(document.Source, startsAtLineStart: true);
            if (bare != document.Source) this.document = Parser.Parse(bare);
        }
        lineBreak = document.Source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        work = this.document.Declarations.Select(d => new WorkItem { Declaration = d }).ToList();
        stats = rules.Select(r => new RuleStats
        {
            Name = r?.DisplayName ?? "(unnamed)",
            Kind = r?.KindOrEdit ?? "Edit",
            Enabled = r is null || r.Enabled,
            OutOfGroup = r?.OutOfGroup == true,
        }).ToList();
        logs = rules.Select(_ => new List<EditLogEntry>()).ToList();
        if (options.TraceSteps)
        {
            steps = rules.Select(_ => new List<ScopeStep>()).ToList();
            ruleNotes = rules.Select(_ => new List<string>()).ToList();
        }
    }

    /// <summary>Runs the rules over a loaded file.</summary>
    public static RunResult Run(NdfDocument document, List<Rule?> rules, RunOptions options) =>
        new RuleRunner(document, rules, options).RunAll();

    private RunResult RunAll()
    {
        IReadOnlyList<RuleSegment> segments = options.Segments;
        int nextSegment = 0;
        if (segments.Count == 0) CollectVariables(0, rules.Count, null);

        for (int ri = 0; ri < rules.Count; ri++)
        {
            // a rule set begins: its own variables, the shared ones as they stand now, and no group carried over
            while (nextSegment < segments.Count && segments[nextSegment].Start <= ri)
            {
                RuleSegment segment = segments[nextSegment++];
                variables.Clear();
                foreach (var shared in segment.Shared) variables[shared.Key] = shared.Value;
                CollectVariables(segment.Start, nextSegment < segments.Count ? segments[nextSegment].Start : rules.Count, segment.Shared);
                group = null;
            }
            Rule rule = rules[ri] ?? new Rule();
            string kind = rule.KindOrEdit;
            current = stats[ri];
            log = logs[ri];
            currentSteps = steps?[ri];
            currentRuleNotes = ruleNotes?[ri];
            step = null;
            tooManyDigitsWarned = false;

            // a rule after a group's box: the group ended above it
            if (rule.OutOfGroup && kind != "Group") group = null;
            if (kind == "Group")
            {
                group = new Group(rule.Enabled, Prepare(rule.Conditions), rule.LogicGate == "All", current.Name);
                if (group.On) WarnAboutNumberConditions(group.Conditions, current.Name);
                continue;
            }
            // Text and File rules write a dictionary file and a file of the mod's own, outside the engine, on export
            if (kind is "Variable" or "Text" or "File" || !rule.Enabled) continue;
            if (group is { On: false })
            {
                current.OffByGroup = true;
                continue;
            }

            var conditions = Prepare(rule.Conditions);
            bool gateIsAll = rule.LogicGate == "All";
            WarnAboutNumberConditions(conditions, current.Name);

            var scope = new Scope(this, rule, kind, conditions, gateIsAll);
            if (scope.IsType && scope.TypeName == "")
            {
                current.Skipped++;
                FileNote(current.Name, kind, "Not run. The rule needs an object type.");
                continue;
            }

            switch (kind)
            {
                case "Edit": RunEdit(rule, scope, gateIsAll); break;
                case "Remove": RunRemove(scope, conditions); break;
                case "Add": RunAdd(rule, conditions, gateIsAll); break;
                case "Clone": RunClone(rule, conditions, gateIsAll); break;
                case "Replace": RunReplace(rule, scope); break;
                case "Scale": RunScale(rule, scope); break;
                case "Formula": RunFormula(rule, scope); break;
                case "Table": RunTable(rule, conditions, gateIsAll); break;
                case "Lookup": RunLookup(rule, scope); break;
                case "Check": RunCheck(rule, scope); break;
            }
            // an Armory rule's note for the Export log, such as a weapon that keeps the model it had
            if (JsText.Trim(rule.P.TextOr(NoteKey, "")) is { Length: > 0 } note) FileNote(current.Name, kind, note);
        }

        WarnAboutDuplicateNames();
        ForgetConditionTexts();
        return Finish();
    }

    // ---- shared helpers ----

    /// <summary>
    /// A rule set's variables are collected before any of its rules runs, so a variable applies to the whole rule set
    /// wherever it sits. A switched-off group switches off the variables in it too. A Variable rule shared with other
    /// rule sets ("This Mod", "All Mods") whose value is given (<paramref name="shared"/>) is left as given: an earlier
    /// rule set may have changed it.
    /// </summary>
    private void CollectVariables(int from, int until, IReadOnlyDictionary<string, string>? shared)
    {
        bool groupOn = true;
        for (int at = from; at < until && at < rules.Count; at++)
        {
            Rule? rule = rules[at];
            if (rule is null) continue;
            if (rule.Kind == "Group") { groupOn = rule.Enabled; continue; }
            if (rule.OutOfGroup) groupOn = true;
            if (rule.Kind == "Variable" && rule.Enabled && !groupOn) ruleNotes?[at].Add("not set: its group is off");
            if (!groupOn || rule.Kind != "Variable" || !rule.Enabled || rule.Params is null) continue;
            bool sharedScope = rule.P.TextOr("VarScope", "RuleSet") != "RuleSet";
            // "Read from a file": each row of the file is one variable, its name and its value
            if (DataFileRows(rule, "Variable") is List<List<string>> rows)
            {
                foreach ((string rowName, string rowValue) in VariableRows(rows))
                {
                    bool given = shared is not null && sharedScope && shared.ContainsKey(rowName);
                    if (!given) variables[rowName] = rowValue;
                    ruleNotes?[at].Add("{" + rowName + "} = " + (given ? shared![rowName] + " (as an earlier rule set left it)" : rowValue));
                }
                continue;
            }
            string name = JsText.Trim(rule.P.TextOr("VarName", ""));
            if (name == "")
            {
                ruleNotes?[at].Add("not set: it has no name");
                continue;
            }
            if (shared is not null && rule.P.TextOr("VarScope", "RuleSet") != "RuleSet" && shared.ContainsKey(name))
            {
                ruleNotes?[at].Add("{" + name + "} = " + shared[name] + " (as an earlier rule set left it)");
                continue;
            }
            variables[name] = JsText.Trim(rule.P.Text("Value"));
            ruleNotes?[at].Add("{" + name + "} = " + variables[name]);
        }
    }

    /// <summary>
    /// The rows of the data file a Table or Variable rule reads ("Read from a file"), read again at every run; null
    /// when the rule names none, so it uses its own text. A file that cannot be read gives no rows, and says so.
    /// </summary>
    private List<List<string>>? DataFileRows(Rule rule, string kind)
    {
        string path = JsText.Trim(rule.P.TextOr("DataFile", ""));
        if (path == "") return null;
        string? text = (options.ReadDataFile ?? RunOptions.DataFileReader)?.Invoke(path);
        if (text is null)
        {
            FileNote(rule.Name ?? kind, kind, "The file \"" + path + "\" could not be read. Nothing was read from it.");
            warnings.Add(new RunWarning(rule.Name ?? kind, "The file \"" + path + "\" could not be read."));
            return [];
        }
        return TableText.Read(text);
    }

    /// <summary>
    /// A data file's variables: each row's first two cells, the name and the value; a first row naming "Name" is a
    /// heading. Rows without a name are left out.
    /// </summary>
    public static IEnumerable<(string Name, string Value)> VariableRows(List<List<string>> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            List<string> row = rows[i];
            if (row.Count == 0) continue;
            string name = JsText.Trim(row[0]);
            if (name == "" || (i == 0 && string.Equals(name, "Name", StringComparison.OrdinalIgnoreCase))) continue;
            yield return (name, row.Count > 1 ? JsText.Trim(row[1]) : "");
        }
    }

    /// <summary>The variable an action is aimed at, when its target is "{Name}" and Name is a variable; null otherwise.</summary>
    private string? VariableAimedAt(RuleAction action)
    {
        string target = JsText.Trim(action.TargetInUse ?? "");
        if (target.Length < 3 || target[0] != '{' || target[^1] != '}') return null;
        string name = target[1..^1];
        return variables.ContainsKey(name) ? name : null;
    }

    /// <summary>
    /// An action aimed at a variable: Set To gives it the value; Add, Subtract, Multiply and Divide work on the number
    /// it holds. The rules after this one see the new value. Nothing is written into the file, so the change is noted
    /// in the rule's log, with the action's comment.
    /// </summary>
    private void ChangeVariable(RuleAction action, string name)
    {
        string op = EditComments.OperatorName(action.Operator);
        string old = variables[name], value = JsText.Trim(action.Value ?? "");
        string changed;
        if (op == "Set To") changed = value;
        else if (Arithmetic.Operations.TryGetValue(op, out var operation))
        {
            double number = NumberText.ParseTyped(value);
            if (!NumberText.IsPlainNumber(old) || double.IsNaN(number))
            {
                current.Skipped++;
                string why = NumberText.IsPlainNumber(old) ? "The action needs a number." : "Its value, " + old + ", is not a number.";
                FileNote(current.Name, "Variable", op + " was not applied to the variable " + name + ". " + why);
                return;
            }
            changed = JsNumber.ToText(operation(JsNumber.ParsePlain(old), number));
        }
        else
        {
            current.Skipped++;
            FileNote(current.Name, "Variable", op + " cannot change a variable. " + name + " is left as it is.");
            return;
        }
        variables[name] = changed;
        current.VariableChanges++;
        // the Export log: on the item it was changed for, or on the rule when it is changed once
        string changeSaid = "{" + name + "}: " + old + " → " + changed;
        if (step is not null) step.Done.Add(changeSaid);
        else currentRuleNotes?.Add(changeSaid);
        string comment = action.Comment is { Enabled: true } said && JsText.Trim(said.Text ?? "") != "" ? " (" + Substitute(said.Text) + ")" : "";
        if (log.Count < options.LogLimit) log.Add(new EditLogEntry("{" + name + "}", "Variable", old, changed + comment, IsNote: false));
    }

    /// <summary>Replaces {Name} with the value of the variable called Name. Unknown names are left as they are.</summary>
    private string Substitute(string? text) =>
        VariableReference().Replace(text ?? "", m => variables.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    /// <summary>The conditions that have an operator, with variables filled in: in the value, and a "{Name}" operand's value.</summary>
    private List<Condition> Prepare(List<Condition?>? conditions) =>
        (conditions ?? []).Where(c => c is not null && !string.IsNullOrEmpty(c.Operator))
            .Select(c => c!.With(Substitute(c!.Value), VariableOperandValue(c!.OperandInUse))).ToList();

    /// <summary>The value of the variable a condition's operand names ("{Name}", a variable in reach); null for anything else.</summary>
    private string? VariableOperandValue(string? operand)
    {
        string name = JsText.Trim(operand ?? "");
        return name.Length >= 3 && name[0] == '{' && name[^1] == '}' && variables.TryGetValue(name[1..^1], out string? value) ? value : null;
    }

    /// <summary>The actions, with variables filled in.</summary>
    private List<RuleAction> PrepareActions(Rule rule) =>
        (rule.Actions ?? []).Where(a => a is not null).Select(a => a!.With(Substitute(a!.Value))).ToList();

    /// <summary>The comment the rule types other than Edit write, from their "Comment on each edit" box.</summary>
    private ActionComment? CommentSetting(RuleParams p) =>
        p.TextOr("CommentText", "") != ""
            ? new ActionComment { Enabled = true, Text = Substitute(p.Text("CommentText")), IncludeOriginalValue = p.IsOn("CommentOriginal") }
            : null;

    /// <summary>A note in the rule's edit log that is not an edit, such as "Not run".</summary>
    private void FileNote(string label, string target, string message)
    {
        if (log.Count < options.LogLimit) log.Add(new EditLogEntry(label, target, "", message, IsNote: true));
        // the Export log: what is said of the rule as a whole (Not run, a Check's result, a Lookup's values collected)
        if (currentRuleNotes is not null && label == current?.Name) currentRuleNotes.Add(message);
    }

    /// <summary>
    /// A descriptor a Clone or Add rule made, or could not make because its name is in the file already: logged as a
    /// change, not a note, so two mods making the same name are found as a conflict.
    /// </summary>
    private void NameLog(string name, string target, string message)
    {
        if (log.Count < options.LogLimit) log.Add(new EditLogEntry(name, target, "", message));
    }

    /// <summary>A number typed into a setting: null when empty, NaN when it is not a number.</summary>
    private double? NumberSetting(string text)
    {
        string t = JsText.Trim(Substitute(text));
        return t == "" ? null : NumberText.ParseTyped(t);
    }

    private bool IsBadNumber(string text)
    {
        string t = JsText.Trim(Substitute(text));
        return t != "" && double.IsNaN(NumberText.ParseTyped(t));
    }

    private void Warn(string message, string? type = null) => warnings.Add(new RunWarning(current.Name, message, type));

    /// <summary>A number condition with a value that is not a number can never match: say so.</summary>
    private void WarnAboutNumberConditions(List<Condition> conditions, string label)
    {
        foreach (var c in conditions)
        {
            if (!Conditions.IsNumberTest(c.Operator) || !double.IsNaN(NumberText.ParseTyped(c.Value))) continue;
            string message = "Condition \"" + (c.OperandInUse ?? "undefined") + " " + c.Operator + " " + c.Value +
                "\" can never match. " + NumberText.NotANumberMessage(c.Value);
            FileNote(label, "Condition", message);
            warnings.Add(new RunWarning(label, message, "number"));
        }
    }

    private bool HasName(string name) => work.Any(w => !w.IsRemoved && NamesOf(w).Contains(name));

    /// <summary>
    /// The names an item declares now. An Add rule's item gives only the name in the rule's name box when its text
    /// declares no such name; the declarations of its text are items of their own, with the names later rules gave them.
    /// </summary>
    private static IEnumerable<string> NamesOf(WorkItem w)
    {
        if (w.IsAdded) return w.AddedNames.Where(name => !w.AddedDeclarations.Any(d => !d.IsUnnamed && d.Name == name));
        return w.Declaration!.IsUnnamed ? [] : [w.Declaration.Name];
    }

    private bool InGroup(Declaration d) => group is null || Conditions.Pass(d, group.Conditions, group.GateIsAll, whenNoConditions: true);

    private EditContext NewContext()
    {
        string ruleName = current.Name;
        return new EditContext
        {
            Log = log,
            LogLimit = options.LogLimit,
            Step = step,
            RuleName = ruleName,
            Renamed = renamed,
            ModName = modName,
            DecimalPlaces = decimalPlaces,
            TooManyDigits = (d, old) =>
            {
                string message = "\"" + Shorten(old) + "\" was left alone: it has more digits than this calculation can keep exactly. " +
                    "Adding, subtracting and multiplying whole numbers works at any length.";
                FileNote(d.LogName, "Number", message);
                step?.Notes.Add(old.Length > 40 ? old[..37] + "... was left alone: too many digits" : old + " was left alone: too many digits");
                if (!tooManyDigitsWarned)
                {
                    tooManyDigitsWarned = true;
                    warnings.Add(new RunWarning(ruleName, "Some values were left alone, starting with " + d.LogName + ": " + message, "number"));
                }
            },
        };
    }

    // the Export log's reasons, the same words given once for the items they are the same for
    private (object? Group, string? Answer, string Why) lastGroupAnswer = (null, null, "");
    private readonly Conditions.KeptAnswers answers = new(), groupAnswers = new(), titleAnswers = new();

    // the "too many digits" warning is given once per rule
    private bool tooManyDigitsWarned;

    private static string Shorten(string text) => text.Length > 120 ? text[..117] + "..." : text;

    /// <summary>An item the rule looked at, with why it passed or not, kept for the Export log; null when steps are not kept.</summary>
    private ScopeStep? Look(Declaration item, bool passed, List<Condition> conditions, bool gateIsAll, bool whenNoConditions)
    {
        if (currentSteps is null) return null;
        var looked = new ScopeStep(item.LogName, passed, Conditions.Explain(item, conditions, gateIsAll, whenNoConditions, answers));
        currentSteps.Add(looked);
        return looked;
    }

    /// <summary>An item the rule's group left out, with the group's conditions, for the Export log.</summary>
    private void LookOutOfGroup(Declaration item)
    {
        if (currentSteps is null || group is null) return;
        string answer = Conditions.Explain(item, group.Conditions, group.GateIsAll, whenNoConditions: true, groupAnswers);
        if (!ReferenceEquals(answer, lastGroupAnswer.Answer) || !ReferenceEquals(group, lastGroupAnswer.Group)) lastGroupAnswer = (group, answer, "left out by group [" + group.Name + "]: " + answer);
        string why = lastGroupAnswer.Why;
        currentSteps.Add(new ScopeStep(item.LogName, passed: false, why));
    }

    /// <summary>Applies the rule to an item, its edits kept on the item last looked at (or the one given) for the Export log.</summary>
    private void Apply(Action<WorkItem> apply, WorkItem w, ScopeStep? on = null)
    {
        step = on ?? currentSteps?.LastOrDefault();
        try { apply(w); }
        finally { step = null; }
    }

    private void Tally(EditContext c)
    {
        current.Edits += c.Edits;
        current.Skipped += c.Skipped;
    }

    // ---- what a rule works on ----

    /// <summary>
    /// What a rule works on: usually each named descriptor. Some rule types can instead be pointed at every object of one
    /// type, wherever it sits (a terrain inside a list, a module inside a unit), at the constants written at the top
    /// level of the file ("Name is 5") all together, or at each of those constants on its own ("constant"), as
    /// DivisionCostMatrix.ndf's MAPs are tested one at a time.
    /// </summary>
    private sealed class Scope
    {
        private static readonly HashSet<string> ScopedKinds = ["Edit", "Replace", "Scale", "Formula", "Check", "Remove", "Lookup"];

        private readonly RuleRunner runner;
        private readonly List<Condition> conditions;
        private readonly bool gateIsAll;
        private readonly string kind;

        public bool IsType { get; }
        public bool IsConstants { get; }
        public bool IsEachConstant { get; }
        public string TypeName { get; } = "";

        public Scope(RuleRunner runner, Rule rule, string kind, List<Condition> conditions, bool gateIsAll)
        {
            this.runner = runner;
            this.conditions = conditions;
            this.gateIsAll = gateIsAll;
            string scope = ScopedKinds.Contains(kind) ? rule.P.TextOr("Scope", "") : "";
            IsType = scope == "type";
            IsConstants = scope == "constants";
            IsEachConstant = scope == "constant";
            this.kind = kind;
            if (IsType) TypeName = JsText.Trim(runner.Substitute(rule.P.Text("ScopeType")));
        }

        /// <summary>
        /// Calls <paramref name="apply"/> for everything the rule works on that passes its conditions.
        /// </summary>
        /// <param name="whenNoConditions">Whether a rule with no conditions applies to everything.</param>
        /// <param name="apply">What to do with each one.</param>
        public void ForEach(bool whenNoConditions, Action<WorkItem> apply)
        {
            if (IsType) ForEachObjectOfType(whenNoConditions, apply);
            else if (IsConstants) ForConstants(whenNoConditions, apply);
            else
            {
                // a file of constants only, such as DivisionCostMatrix.ndf's MAPs: Each descriptor finds nothing there
                if (!IsEachConstant && !runner.work.Any(w => w.IsLiveDescriptor) && runner.work.Any(w => w.IsLiveConstant))
                    runner.FileNote(runner.current.Name, kind, OnlyConstantsNote);
                foreach (var w in runner.work.ToList())
                {
                    if (IsEachConstant ? !w.IsLiveConstant : !w.IsLiveDescriptor) continue;
                    if (!runner.InGroup(w.Declaration!))
                    {
                        runner.LookOutOfGroup(w.Declaration!);
                        continue;
                    }
                    bool passed = Conditions.Pass(w.Declaration!, conditions, gateIsAll, whenNoConditions);
                    runner.Look(w.Declaration!, passed, conditions, gateIsAll, whenNoConditions);
                    if (!passed) continue;
                    runner.Apply(apply, w);
                }
            }
        }

        private List<ObjectValue> ObjectsOfType(NdfValue value, List<ObjectValue> found) => ObjectsOfType(value, TypeName, found);

        /// <summary>The objects of one type in a value, at any depth, in the order they are written.</summary>
        public static List<ObjectValue> ObjectsOfType(NdfValue value, string typeName, List<ObjectValue> found)
        {
            switch (value)
            {
                case ObjectValue obj:
                    if (obj.TypeName == typeName) found.Add(obj);
                    foreach (var p in obj.Properties) ObjectsOfType(p.Value, typeName, found);
                    break;
                case ListValue list:
                    foreach (var item in list.Items) ObjectsOfType(item, typeName, found);
                    break;
                case PairValue pair:
                    ObjectsOfType(pair.First, typeName, found);
                    ObjectsOfType(pair.Second, typeName, found);
                    break;
                case AssignValue assign:
                    ObjectsOfType(assign.Value, typeName, found);
                    break;
            }
            return found;
        }

        /// <summary>
        /// Whether a condition on the descriptor's title rules out every object inside it. An object standing in for its
        /// descriptor has the descriptor's title, so when every condition must pass and one on the title fails, none of
        /// its objects can pass, and they are not looked for. The result is the same; the Armory's rules (one for each
        /// unit value changed, each naming one division's rule) no longer walk every unit line of DivisionRules.ndf.
        /// </summary>
        private bool TitleRulesOut(Declaration descriptor) =>
            conditions.Any(c => (gateIsAll || c.MustBeTrue) && c.OperandInUse == Conditions.DescriptorTitle && !Conditions.Test(descriptor, c));

        /// <summary>An object inside a descriptor, standing in for one: its title is the descriptor's, its type its own.</summary>
        public static Declaration StandIn(Declaration top, ObjectValue obj)
        {
            string name = "";
            foreach (var p in obj.Properties)
            {
                if (p.Name == "Name" && p.Value.IsPrimitive)
                {
                    name = " " + CanonicalWriter.PrimitiveText(p.Value);
                    break;
                }
            }
            return new Declaration
            {
                Name = top.Name,
                Value = obj,
                IsStandIn = true,
                Parent = top,
                Label = (top.Name != "" ? top.Name + " > " : "") + obj.TypeName + name,
            };
        }

        private void ForEachObjectOfType(bool whenNoConditions, Action<WorkItem> apply)
        {
            foreach (var w in runner.work.ToList())
            {
                if (w.IsRemoved || w.IsAdded || !runner.InGroup(w.Declaration!)) continue;
                if (TitleRulesOut(w.Declaration!))
                {
                    // the Export log: none of its objects can pass, so none is looked at
                    runner.Trace(w.Declaration!.LogName, false, "its " + TypeName + " objects not looked at: " +
                        Conditions.Explain(w.Declaration!, conditions.Where(c => c.OperandInUse == Conditions.DescriptorTitle).ToList(), gateIsAll: true, whenNoConditions: true, runner.titleAnswers));
                    continue;
                }
                var found = ObjectsOfType(w.Declaration!.Value, []);
                if (found.Count == 0) continue;

                var hits = new List<int>();
                var looked = new List<ScopeStep?>();
                for (int k = 0; k < found.Count; k++)
                {
                    var standIn = StandIn(w.Declaration, found[k]);
                    bool passed = Conditions.Pass(standIn, conditions, gateIsAll, whenNoConditions);
                    looked.Add(runner.Look(standIn, passed, conditions, gateIsAll, whenNoConditions));
                    if (passed) hits.Add(k);
                }
                if (hits.Count == 0) continue;

                // Conditions were read before anything changed; the edits go into the rule's own copy.
                Declaration own = w.Own();
                var mine = ObjectsOfType(own.Value, []);
                foreach (int k in hits)
                    runner.Apply(apply, new WorkItem { Declaration = StandIn(own, mine[k]), IsOwnCopy = true }, looked[k]);
            }
        }

        /// <summary>All the file's constants together stand in for one descriptor, each constant a property of it.</summary>
        private void ForConstants(bool whenNoConditions, Action<WorkItem> apply)
        {
            var constants = runner.work.Where(w => !w.IsRemoved && !w.IsAdded && !w.Declaration!.IsUnnamed && w.Declaration.Value is not ObjectValue).ToList();
            if (constants.Count == 0) return;

            Declaration AllConstants() => new()
            {
                Name = "",
                IsStandIn = true,
                IsConstantsStandIn = true,
                Label = "(constants)",
                Value = new ObjectValue("", constants.Select(w => new Property(w.Declaration!.Name, w.Declaration.Value)).ToList()),
            };

            var probe = AllConstants();
            if (!runner.InGroup(probe))
            {
                runner.LookOutOfGroup(probe);
                return;
            }
            bool passed = Conditions.Pass(probe, conditions, gateIsAll, whenNoConditions);
            ScopeStep? looked = runner.Look(probe, passed, conditions, gateIsAll, whenNoConditions);
            if (!passed) return;

            foreach (var w in constants) w.Own();
            var standIn = AllConstants();
            // each constant's property, kept before the actions run: Remove Property takes some out of the list
            List<Property> before = [.. ((ObjectValue)standIn.Value).Properties];
            runner.Apply(apply, new WorkItem { Declaration = standIn, IsOwnCopy = true }, looked);
            var properties = ((ObjectValue)standIn.Value).Properties;
            for (int k = 0; k < before.Count; k++)
            {
                // a constant whose property was removed is taken out of the file, as a Remove rule takes a descriptor
                if (!properties.Contains(before[k])) constants[k].IsRemoved = true;
                else constants[k].Declaration!.Value = before[k].Value;
            }
        }
    }

    // ---- the rule types ----

    /// <summary>Edit: changes values in each descriptor that passes the conditions.</summary>
    private void RunEdit(Rule rule, Scope scope, bool gateIsAll)
    {
        var actions = PrepareActions(rule).Where(a =>
        {
            string op = EditComments.OperatorName(a.Operator);
            if (!Arithmetic.Operations.ContainsKey(op) || !double.IsNaN(NumberText.ParseTyped(a.Value))) return true;
            current.Skipped++;
            string message = op + " was not applied to \"" + (a.TargetInUse ?? "") + "\". " +
                (JsText.Trim(a.Value ?? "") == "" ? "The action needs a number." : NumberText.NotANumberMessage(a.Value));
            FileNote(current.Name, op, message);
            Warn(message, "number");
            return false;
        }).ToList();

        // actions aimed at a variable change it and write nothing into the file: once for the rule, or for each match
        var onVariables = actions.Select(a => (Action: a, Name: VariableAimedAt(a))).Where(a => a.Name is not null).ToList();
        if (onVariables.Count > 0) actions = [.. actions.Where(a => VariableAimedAt(a) is null)];
        int matchedBefore = current.Matched;

        // An Edit rule with no conditions applies to everything only when its gate is "All".
        scope.ForEach(whenNoConditions: gateIsAll, w =>
        {
            if (actions.Count > 0)
            {
                var d = w.Own();
                var c = NewContext();
                foreach (var a in actions) ActionApplier.Apply(d, a, c);
                Tally(c);
            }
            current.Matched++;
            foreach (var (action, name) in onVariables)
                if (action.PerMatch) ChangeVariable(action, name!);
        });

        // once for the rule: when it matched something, or has no conditions to match by
        bool noConditions = !(rule.Conditions ?? []).Any(c => c is not null && !string.IsNullOrEmpty(c.Operator));
        if (noConditions || current.Matched > matchedBefore)
            foreach (var (action, name) in onVariables)
                if (!action.PerMatch) ChangeVariable(action, name!);
    }

    /// <summary>
    /// Remove: takes out every descriptor that passes the conditions, or, pointed at a type, every object of that type
    /// that passes them from the list it is in. It needs at least one condition.
    /// </summary>
    private void RunRemove(Scope scope, List<Condition> conditions)
    {
        if (conditions.Count == 0)
        {
            current.Skipped++;
            FileNote(current.Name, "Remove", "Nothing removed. A Remove rule needs at least one condition.");
            return;
        }
        if (scope.IsType)
        {
            RemoveObjectsFromLists(scope);
            return;
        }
        scope.ForEach(whenNoConditions: false, w =>
        {
            w.IsRemoved = true;
            current.Matched++;
            current.Edits++;
            step?.Done.Add("removed from the file");
            FileNote(w.Declaration!.Name, "Remove", "Removed from the file.");
        });
    }

    /// <summary>
    /// A Remove rule pointed at a type: each object that passes the conditions is taken out of the list it is in,
    /// such as one unit's line in a division's list of units. An object that is not in a list (a property's value)
    /// cannot be taken out without breaking its descriptor, so it is left with a note.
    /// </summary>
    private void RemoveObjectsFromLists(Scope scope)
    {
        var toRemove = new Dictionary<NdfValue, string>(ReferenceEqualityComparer.Instance);
        removing = steps is null ? null : new Dictionary<NdfValue, ScopeStep>(ReferenceEqualityComparer.Instance);
        scope.ForEach(whenNoConditions: false, w =>
        {
            toRemove[w.Declaration!.Value] = w.Declaration.LogName;
            if (removing is not null && step is not null) removing[w.Declaration.Value] = step;
        });
        if (toRemove.Count == 0) return;

        // the matching objects are in the descriptors' own copies, which ForEach has just made
        foreach (var w in work.Where(w => w.IsOwnCopy && !w.IsRemoved))
            RemoveFromLists(w.Declaration!.Value, toRemove);

        foreach (var (value, label) in toRemove)
        {
            current.Skipped++;
            if (removing?.GetValueOrDefault(value) is ScopeStep left) left.Notes.Add("not removed: it is not in a list");
            FileNote(label, "Remove", "Not removed. It is not in a list.");
        }
        removing = null;
    }

    // the Export log: the item each object a Remove rule takes out of its list was looked at as
    private Dictionary<NdfValue, ScopeStep>? removing;

    /// <summary>
    /// Looks through a value for lists holding objects to remove, takes them out, and crosses them off
    /// <paramref name="toRemove"/>.
    /// </summary>
    private void RemoveFromLists(NdfValue value, Dictionary<NdfValue, string> toRemove)
    {
        switch (value)
        {
            case ObjectValue obj:
                foreach (var property in obj.Properties) RemoveFromLists(property.Value, toRemove);
                break;
            case ListValue list:
                for (int index = list.Items.Count - 1; index >= 0; index--)
                {
                    NdfValue item = list.Items[index];
                    if (toRemove.Remove(item, out string? label))
                    {
                        if (removing?.GetValueOrDefault(item) is ScopeStep taken) taken.Done.Add("removed from its list");
                        list.RemoveItemAt(index);
                        current.Matched++;
                        current.Edits++;
                        FileNote(label, "Remove", "Removed from its list.");
                    }
                    else RemoveFromLists(item, toRemove);
                }
                break;
            case PairValue pair:
                RemoveFromLists(pair.First, toRemove);
                RemoveFromLists(pair.Second, toRemove);
                break;
            case AssignValue assign:
                RemoveFromLists(assign.Value, toRemove);
                break;
        }
    }

    /// <summary>
    /// The descriptors in the file that pass a rule's conditions (and its group's), without touching them: what Add's
    /// "Only add when" and Clone's "Each descriptor that passes" look at.
    /// </summary>
    private List<Declaration> DescriptorsPassing(List<Condition> conditions, bool gateIsAll) =>
        [.. work.Where(w => w.IsLiveDescriptor && InGroup(w.Declaration!) && Conditions.Pass(w.Declaration!, conditions, gateIsAll, whenNoConditions: false))
            .Select(w => w.Declaration!)];

    /// <summary>What the logs name a Clone or Add that makes an object with no name: no one thing, so never a name two mods share.</summary>
    public const string NoName = "(no name)";

    /// <summary>
    /// Add: adds a descriptor written in full, at the end of the file or after a named descriptor. "Only add when"
    /// (When) can make it wait for a descriptor that passes the conditions ("pass"), or for none to pass ("none");
    /// "always", the default, adds it whatever the file holds, as rules made before the choice did.
    /// </summary>
    private void RunAdd(Rule rule, List<Condition> conditions, bool gateIsAll)
    {
        var p = rule.P;
        string when = p.TextOr("When", "always");
        string text = JsText.Trim(p.Text("Text").Replace("\\n", "\n"));
        string target = JsText.Trim(p.TextOr("Name", ""));
        List<Declaration> declarations = [];
        string error = "";
        try { declarations = Parser.Parse(text).Declarations; }
        catch (NdfParseException e) { error = e.Message; }

        var names = declarations.Where(d => !d.IsUnnamed).Select(d => d.Name).ToList();
        string label = target != "" ? target : names.FirstOrDefault() is { Length: > 0 } n ? n : NoName;
        // the Export log: "Only add when", with the descriptors that pass
        string whenSaid = when == "always" ? "Only add when: Always" : "";
        void NotAdded(string message)
        {
            current.Skipped++;
            FileNote(label, "Add", "Not added. " + message);
            Trace(label, false, (whenSaid != "" ? whenSaid + "; " : "") + "not added: " + message);
        }

        if (text == "") { NotAdded("The descriptor text is empty."); return; }
        if (error != "") { NotAdded("The descriptor text is not valid NDF. " + error); return; }
        if (declarations.Count == 0) { NotAdded("The text holds no descriptor."); return; }
        if (when is "pass" or "none")
        {
            if (conditions.Count == 0) { NotAdded("\"Only add when\" needs at least one condition."); return; }
            List<Declaration> passingNow = DescriptorsPassing(conditions, gateIsAll);
            int passing = passingNow.Count;
            if (currentSteps is not null)
                whenSaid = "Only add when " + (when == "pass" ? "a descriptor passes" : "no descriptor passes") + ": " +
                    (passing == 0 ? "none passes" : passing + " pass (" + string.Join(", ", passingNow.Take(5).Select(d => d.LogName)) + (passing > 5 ? ", ..." : "") + ")");
            if (when == "pass" && passing == 0) { NotAdded("No descriptor passes the conditions."); return; }
            if (when == "none" && passing > 0) { NotAdded(passing + (passing == 1 ? " descriptor passes" : " descriptors pass") + " the conditions."); return; }
        }
        // one that says so takes the place of what has its names, such as an earlier mod's look for the same unit
        if (p.IsOn(ReplacesKey))
            foreach (WorkItem there in work.Where(w => !w.IsRemoved && w.Declaration is { IsUnnamed: false } each && names.Contains(each.Name))) there.IsRemoved = true;
        // Tuned for speed: for a text with many names, such as the packs of Steel Division 2's generated divisions, the file's are
        // gathered once; looking each of some thousand up among the file's 26,000 took minutes. Keep it that way when tidying.
        HashSet<string>? inFile = names.Count > 3 ? [.. work.Where(w => !w.IsRemoved).SelectMany(NamesOf)] : null;
        string? clash = new[] { target }.Concat(names).FirstOrDefault(x => x != "" && (inFile?.Contains(x) ?? HasName(x)));
        if (clash is not null)
        {
            current.Skipped++;
            NameLog(label, "Add", "Not added. \"" + clash + "\" is already in the file.");
            Trace(label, false, (whenSaid != "" ? whenSaid + "; " : "") + "not added: \"" + clash + "\" is already in the file");
            return;
        }

        // a look is registered once under its key (a second time, mod generation stops): this one takes the place of one there, as
        // when two mods each give one unit a look of its own, or the file is from an earlier export
        foreach (string look in declarations.Select(LookRegistered).OfType<string>())
            foreach (WorkItem there in work.Where(w => !w.IsRemoved && w.Declaration is Declaration each && LookRegistered(each) == look)) there.IsRemoved = true;

        var item = new WorkItem
        {
            AddedText = text,
            AddedNames = target != "" && !names.Contains(target) ? [.. names, target] : names,
            AddedDeclarations = declarations,
        };
        string after = JsText.Trim(p.TextOr("After", ""));
        bool wantsAfter = p.Is("Position", "after") && after != "";
        int at = wantsAfter
            ? work.FindIndex(w => !w.IsRemoved && w.IsFromFile && !w.Declaration!.IsUnnamed && w.Declaration.Name == after)
            : -1;
        // each declaration of the text is also an item of its own, which later rules change as they do the file's own
        foreach (Declaration declaration in declarations)
            item.AddedParts.Add(new WorkItem { Declaration = declaration, AddedBy = item, AddedAs = declaration });
        if (at >= 0) work.InsertRange(at + 1, [item, .. item.AddedParts]);
        else work.AddRange([item, .. item.AddedParts]);
        current.Edits++;

        string where = at >= 0
            ? "Added after \"" + after + "\"."
            : "Added at the end of the file." + (wantsAfter ? " \"" + after + "\" was not found." : "");
        string mismatch = target != "" && names.Count > 0 && !names.Contains(target)
            ? " Note: the name field does not match the name in the text (\"" + names[0] + "\")."
            : "";
        NameLog(label, "Add", where + mismatch);
        Trace(label, true, whenSaid)?.Done.Add(where.TrimEnd('.') + mismatch);
    }

    /// <summary>What an unnamed look registers, such as "GhostVehicleDepictionRegistration M1A1_Abrams_US": its type and its BlackHoleKey. Null for anything else.</summary>
    private static string? LookRegistered(Declaration declaration) =>
        declaration is { IsUnnamed: true, Value: ObjectValue made } && made.TypeName.EndsWith("DepictionRegistration", StringComparison.Ordinal)
            && made.Properties.FirstOrDefault(property => property.Name == "BlackHoleKey")?.Value is ScalarValue { Kind: ScalarKind.String } key
            ? made.TypeName + " " + key.Text.Trim('"', '\'') : null;

    /// <summary>An item a rule worked on outside its Applies to (an Add's, a Clone's, a Table's row), for the Export log; null when steps are not kept.</summary>
    private ScopeStep? Trace(string item, bool passed, string reason)
    {
        if (currentSteps is null) return null;
        var traced = new ScopeStep(item, passed, reason);
        currentSteps.Add(traced);
        return traced;
    }

    /// <summary>Set on an Add rule (its Params' "Replaces") whose declarations take the place of those with their names, rather than being left out for them.</summary>
    public const string ReplacesKey = "Replaces";

    /// <summary>What a Clone rule's new name writes for the source's name, with "Each descriptor that passes".</summary>
    public const string TitleToken = "{Title}";

    /// <summary>A rule's note (its Params' "Note"), written in the Export log when the rule runs: the Armory's word on what its rule could not do.</summary>
    public const string NoteKey = "Note";

    /// <summary>
    /// Clone: copies a descriptor under a new name, with new GUIDs, and applies the rule's actions to the copy. "Copy"
    /// (CopyMode) "one", the default, copies the Source named; "each" copies every descriptor that passes the
    /// conditions, each named by the new name with {Title} standing for the source's name.
    /// </summary>
    private void RunClone(Rule rule, List<Condition> conditions, bool gateIsAll)
    {
        var p = rule.P;
        string pattern = JsText.Trim(p.TextOr("NewName", ""));
        if (!p.Is("CopyMode", "each"))
        {
            CloneOne(rule, JsText.Trim(p.TextOr("Source", "")), pattern);
            return;
        }
        if (pattern == "" || conditions.Count == 0)
        {
            current.Skipped++;
            string message = "Not cloned. " + (pattern == ""
                ? "The rule needs a new name."
                : "\"Each descriptor that passes\" needs at least one condition.");
            FileNote(pattern != "" ? pattern : NoName, "Clone", message);
            currentRuleNotes?.Add(message);
            return;
        }
        List<Declaration> passing = DescriptorsPassing(conditions, gateIsAll);
        List<string> sources = [.. passing.Select(d => d.Name).Distinct()];
        if (sources.Count == 0)
        {
            current.Skipped++;
            FileNote(pattern, "Clone", "Not cloned. No descriptor passes the conditions.");
            currentRuleNotes?.Add("Not cloned. No descriptor passes the conditions.");
            return;
        }
        if (!pattern.Contains(TitleToken, StringComparison.Ordinal) && sources.Count > 1)
        {
            FileNote(pattern, "Clone", "The new name has no " + TitleToken + ", so every copy would get the same name: only the first is made.");
            currentRuleNotes?.Add("The new name has no " + TitleToken + ", so every copy would get the same name: only the first is made.");
        }
        foreach (string source in sources)
            CloneOne(rule, source, pattern.Replace(TitleToken, source, StringComparison.Ordinal),
                currentSteps is null ? "" : Conditions.Explain(passing.First(d => d.Name == source), conditions, gateIsAll, whenNoConditions: false));
    }

    /// <summary>Copies one descriptor, <paramref name="from"/>, as <paramref name="to"/>.</summary>
    /// <param name="why">For the Export log: why the source was copied (the conditions it passes); empty for the Source named.</param>
    private void CloneOne(Rule rule, string from, string to, string why = "")
    {
        var p = rule.P;
        string copyOf = "copy of " + (from != "" ? from : "(no source)") + (why != "" ? "; " + why : "");
        void NotCloned(string message)
        {
            current.Skipped++;
            FileNote(to != "" ? to : NoName, "Clone", "Not cloned. " + message);
            Trace(to != "" ? to : NoName, false, copyOf + "; not cloned: " + message);
        }

        if (from == "" || to == "") { NotCloned("The rule needs a source name and a new name."); return; }
        if (!DescriptorName().IsMatch(to)) { NotCloned("\"" + to + "\" is not a valid descriptor name."); return; }
        if (HasName(to))
        {
            current.Skipped++;
            NameLog(to, "Clone", "Not cloned. \"" + to + "\" is already in the file.");
            Trace(to, false, copyOf + "; not cloned: \"" + to + "\" is already in the file");
            return;
        }

        // it can also be a descriptor an Add rule added, as later rules left it (each is an item of its own)
        int sourceAt = work.FindIndex(w => !w.IsRemoved && !w.IsAdded && !w.Declaration!.IsUnnamed && w.Declaration.Name == from);
        Declaration? source = sourceAt >= 0 ? work[sourceAt].Declaration : null;
        // removed by an earlier mod (or never in this file's version): copied from the game's own version of the file,
        // as a tool that writes the descriptor whole would make it; placed at the end of the file
        bool fromGame = false;
        if (source is null && GameOriginalDeclaration(from) is Declaration original)
        {
            source = original;
            sourceAt = work.Count - 1;
            fromGame = true;
        }
        if (source is null) { NotCloned("\"" + from + "\" was not found."); return; }

        // The copy keeps only these parts of the source declaration, as in the HTML app.
        var copy = new Declaration
        {
            IsExported = source.IsExported,
            Name = to,
            Value = source.Value.CopyForEdit(),
            Start = source.Start,
            End = source.End,
            NameStart = source.NameStart,
            NameLength = source.NameLength,
            Source = source.Source,
        };

        if (p.IsNotFalse("NewIds"))
        {
            string seed = p.IsOn("Seed") ? p.Text("Seed") + "|" : "";
            int n = 0;
            void NewIds(NdfValue v)
            {
                switch (v)
                {
                    case ScalarValue { Kind: ScalarKind.Guid } guid:
                        guid.Text = StableGuid.From(seed + to + "#" + n++);
                        if (guid.Start is not null)
                        {
                            guid.ReplacedStart = guid.Start;
                            guid.ReplacedEnd = guid.End;
                            guid.Start = guid.End = null;
                        }
                        break;
                    case ObjectValue obj: foreach (var prop in obj.Properties) NewIds(prop.Value); break;
                    case ListValue list: foreach (var item in list.Items) NewIds(item); break;
                    case PairValue pair: NewIds(pair.First); NewIds(pair.Second); break;
                    case AssignValue assign: NewIds(assign.Value); break;
                }
            }
            NewIds(copy.Value);
        }

        NameLog(to, "Clone", fromGame
            ? "Cloned from the game's \"" + from + "\": it is not in the file, as an earlier mod removed it."
            : "Cloned from \"" + from + "\".");
        // the Export log: the copy is the item, its actions' edits on it
        step = Trace(to, true, fromGame ? copyOf + " (the game's: an earlier mod removed it)" : copyOf);
        step?.Done.Add("cloned");
        var c = NewContext();
        if (copy.Value is ObjectValue)
            foreach (var a in PrepareActions(rule)) ActionApplier.Apply(copy, a, c);
        step = null;
        work.Insert(sourceAt + 1, new WorkItem { Declaration = copy, IsOwnCopy = true, IsClone = true });
        current.Matched++;
        current.Edits += 1 + c.Edits;
        current.Skipped += c.Skipped;
    }

    /// <summary>The game's version of the file, read once if a Clone needs it; null when there is none or it doesn't read.</summary>
    private NdfDocument? gameOriginal;
    private bool gameOriginalRead;

    /// <summary>A named declaration of the game's own version of the file (<see cref="RunOptions.GameOriginal"/>); null when it has none.</summary>
    private Declaration? GameOriginalDeclaration(string name)
    {
        if (!gameOriginalRead)
        {
            gameOriginalRead = true;
            if (options.GameOriginal?.Invoke() is string text)
            {
                try { gameOriginal = Parser.Parse(text); }
                catch (NdfParseException) { gameOriginal = null; }
            }
        }
        return gameOriginal?.Declarations.FirstOrDefault(declaration => !declaration.IsUnnamed && declaration.Name == name);
    }

    /// <summary>Find and replace: replaces a value everywhere in the descriptor, whole values or any part of them.</summary>
    private void RunReplace(Rule rule, Scope scope)
    {
        var p = rule.P;
        string find = Substitute(p.Text("Find"));
        string replacement = Substitute(p.Text("Replace"));
        bool anyPart = p.Is("Mode", "part");
        var comment = new RuleAction { Comment = CommentSetting(p) };

        if (find == "")
        {
            current.Skipped++;
            FileNote(current.Name, "Replace", "Nothing replaced. The text to find is empty.");
            return;
        }

        bool Hit(NdfValue v)
        {
            string t = CanonicalWriter.PrimitiveText(v);
            return anyPart
                ? t.Contains(find, StringComparison.Ordinal)
                : t == find || (v is ScalarValue { Kind: ScalarKind.String } && JsText.Slice(t, 1, -1) == find);
        }

        bool AnyHit(NdfValue v) => v switch
        {
            ObjectValue obj => obj.Properties.Any(pr => AnyHit(pr.Value)),
            ListValue list => list.Items.Any(AnyHit),
            PairValue pair => AnyHit(pair.First) || AnyHit(pair.Second),
            AssignValue assign => AnyHit(assign.Value),
            _ => Hit(v),
        };

        scope.ForEach(whenNoConditions: true, w =>
        {
            if (!AnyHit(w.Declaration!.Value))
            {
                step?.Notes.Add("\"" + find + "\" not found" + (anyPart ? "" : " as a whole value"));
                return;
            }
            var d = w.Own();
            int replaced = 0;

            NdfValue Fix(NdfValue v)
            {
                if (!v.IsPrimitive) { Deep(v); return v; }
                if (!Hit(v)) return v;
                string old = CanonicalWriter.PrimitiveText(v);
                string changed = anyPart
                    ? old.Replace(find, replacement)
                    : (v is ScalarValue { Kind: ScalarKind.String } && old != find ? old[0] + replacement + old[0] : replacement);
                if (changed == old) return v;
                replaced++;
                if (log.Count < options.LogLimit || step is not null)
                {
                    var entry = EditLogEntry.OfChange(d.LogName, "Replace", old, changed);
                    if (log.Count < options.LogLimit) log.Add(entry);
                    step?.Edits.Add(entry);
                }

                var (text, trailing) = CommentText.SplitTrailingComment(changed);
                var kind = IsQuoted(text) ? ScalarKind.String : NumberText.IsPlainNumber(text) ? ScalarKind.Number : ScalarKind.Raw;
                var written = new ScalarValue(kind, text)
                {
                    AddedComment = CommentText.JoinComments(trailing, (v.AddedComment ?? "") + EditComments.For(comment, old, modName)),
                    LeadingComments = v.LeadingComments,
                };
                return written.TakesPlaceOf(v);
            }

            void Deep(NdfValue v)
            {
                switch (v)
                {
                    case ObjectValue obj: foreach (var pr in obj.Properties) pr.Value = Fix(pr.Value); break;
                    case ListValue list: for (int i = 0; i < list.Items.Count; i++) list.Items[i] = Fix(list.Items[i]); break;
                    case PairValue pair: pair.First = Fix(pair.First); pair.Second = Fix(pair.Second); break;
                    case AssignValue assign: assign.Value = Fix(assign.Value); break;
                }
            }

            Deep(d.Value);
            current.Matched++;
            current.Edits += replaced;
        });
    }

    /// <summary>True for a quoted text on one line: /^(['"]).*\1$/.</summary>
    private static bool IsQuoted(string text) =>
        text.Length >= 2 && text[0] is '\'' or '"' && text[^1] == text[0] && text.IndexOfAny(['\n', '\r', '\u2028', '\u2029']) < 0;

    /// <summary>Scale: calculates on one property, then rounds it to a step and keeps it within limits.</summary>
    private void RunScale(Rule rule, Scope scope)
    {
        var p = rule.P;
        string target = JsText.Trim(Substitute(p.Text("Target")));
        double? value = NumberSetting(p.Text("Value"));
        Arithmetic.Operations.TryGetValue(p.Text("Op"), out var operation);

        var settings = new[]
        {
            ("Value", operation is not null ? p.Text("Value") : ""),
            ("Round to a step of", p.Text("Step")),
            ("Minimum", p.Text("Min")),
            ("Maximum", p.Text("Max")),
        };
        foreach (var (label, text) in settings)
        {
            if (!IsBadNumber(text)) continue;
            current.Skipped++;
            string message = "Not run. In \"" + label + "\", " + NumberText.NotANumberMessage(Substitute(text));
            FileNote(current.Name, "Scale", message);
            Warn(message, "number");
            return;
        }
        if (target == "" || (operation is not null && value is null))
        {
            current.Skipped++;
            FileNote(current.Name, "Scale", "Not run. The rule needs a target" + (operation is not null ? " and a number." : "."));
            return;
        }

        double? step = NumberSetting(p.Text("Step"));
        string? roundMode = p.Is("RoundMode", "down") ? "down" : p.Is("RoundMode", "up") ? "up" : null;
        var action = new RuleAction
        {
            Target = target,
            Operator = "Scale",
            Comment = CommentSetting(p),
            Scale = new ScaleSettings(operation, value, step > 0 ? step.Value : 0, roundMode, NumberSetting(p.Text("Min")), NumberSetting(p.Text("Max"))),
        };
        scope.ForEach(whenNoConditions: true, w =>
        {
            var d = w.Own();
            var c = NewContext();
            ActionApplier.Apply(d, action, c);
            current.Matched++;
            Tally(c);
        });
    }

    /// <summary>Formula: sets one property from a formula over the descriptor's other properties.</summary>
    private void RunFormula(Rule rule, Scope scope)
    {
        var p = rule.P;
        string target = JsText.Trim(Substitute(p.Text("Target")));
        Formula formula;
        try
        {
            if (target == "") throw new FormatException("The rule needs a target.");
            formula = Formula.Compile(Substitute(p.Text("Expression")));
        }
        catch (FormatException e)
        {
            current.Skipped++;
            FileNote(current.Name, "Formula", "Not run. " + e.Message);
            return;
        }

        scope.ForEach(whenNoConditions: true, w =>
        {
            var d = w.Own();
            var c = NewContext();
            var seen = new Dictionary<string, double?>();

            // A name is a variable holding a number, or the first plain number found under that property name.
            double? Look(string name)
            {
                if (seen.TryGetValue(name, out var known)) return known;
                double? v;
                if (variables.TryGetValue(name, out var text) && NumberText.IsPlainNumber(text)) v = JsNumber.ParsePlain(text);
                else
                {
                    var found = new List<NdfValue>();
                    Conditions.Collect(d.Value, name, found);
                    var first = found.FirstOrDefault(x => x.IsPrimitive && NumberText.IsPlainNumber(CanonicalWriter.PrimitiveText(x)));
                    v = first is null ? null : JsNumber.ParsePlain(CanonicalWriter.PrimitiveText(first));
                }
                seen[name] = v;
                return v;
            }

            // Everything is read before the first edit.
            foreach (string name in formula.Names)
                if (name != "value") Look(name);

            var action = new RuleAction
            {
                Target = target,
                Operator = "Formula",
                Comment = CommentSetting(p),
                Formula = old =>
                {
                    try
                    {
                        return formula.Evaluate(name =>
                        {
                            double? v = name == "value" ? old : Look(name);
                            if (v is null || double.IsNaN(v.Value)) throw new Formula.MissingValueException();
                            return v.Value;
                        });
                    }
                    catch (Formula.MissingValueException) { return null; }
                },
            };
            ActionApplier.Apply(d, action, c);
            current.Matched++;
            Tally(c);
        });
    }

    /// <summary>Table: sets, multiplies or adds values from a table with one row per descriptor and one column per property.</summary>
    private void RunTable(Rule rule, List<Condition> conditions, bool gateIsAll)
    {
        var p = rule.P;
        var rows = DataFileRows(rule, "Table") ?? TableText.Read(p.Text("Text"));
        if (rows.Count < 2 || rows[0].Count < 2)
        {
            current.Skipped++;
            FileNote(current.Name, "Table", "Not run. The table needs a header row, a name column and at least one property column.");
            return;
        }

        var header = rows[0];
        var byName = new OrderedDictionary<string, List<string>>();
        var twice = new List<string>();
        foreach (var row in rows.Skip(1))
        {
            if (byName.ContainsKey(row[0]) && !twice.Contains(row[0])) twice.Add(row[0]);
            byName[row[0]] = row;
        }
        if (twice.Count > 0)
        {
            string message = "The table has more than one row for " + string.Join(", ", twice.Take(5).Select(n => "\"" + n + "\"")) +
                (twice.Count > 5 ? " and " + (twice.Count - 5) + " more" : "") + ". The last row is used.";
            FileNote(current.Name, "Table", message);
            Warn(message);
        }

        string op = p.Is("Op", "Multiply") ? "Multiply" : p.Is("Op", "Add") ? "Add" : "Set To";
        var comment = CommentSetting(p);
        var seenRows = new HashSet<string>();
        bool warned = false;

        foreach (var w in work.ToList())
        {
            if (!w.IsLiveDescriptor || !byName.TryGetValue(w.Declaration!.Name, out var row)) continue;
            seenRows.Add(w.Declaration.Name);
            if (!InGroup(w.Declaration))
            {
                LookOutOfGroup(w.Declaration);
                continue;
            }
            // the rule's own conditions, when it has any: a row is applied only to a descriptor that also meets them
            bool passed = Conditions.Pass(w.Declaration, conditions, gateIsAll, whenNoConditions: true);
            if (Look(w.Declaration, passed, conditions, gateIsAll, whenNoConditions: true) is ScopeStep looked)
                looked.Reason = "its row in the table" + (looked.Reason == "no conditions" ? "" : "; " + looked.Reason);
            if (!passed) continue;

            var d = w.Own();
            step = currentSteps?.LastOrDefault();
            var c = NewContext();
            for (int k = 1; k < header.Count; k++)
            {
                string? cell = k < row.Count ? row[k] : null;
                if (string.IsNullOrEmpty(cell) || header[k] == "") continue;
                int editsBefore = c.Edits, skippedBefore = c.Skipped;
                if (op != "Set To" && IsBadNumber(cell))
                {
                    c.Skipped++;
                    string message = "\"" + header[k] + "\" was left alone. " + NumberText.NotANumberMessage(Substitute(cell));
                    FileNote(d.Name, "Table", message);
                    step?.Notes.Add(message);
                    if (!warned)
                    {
                        warned = true;
                        Warn("Some cells were skipped, starting with " + d.Name + ": " + message, "number");
                    }
                    continue;
                }
                ActionApplier.Apply(d, new RuleAction { Target = header[k], Operator = op, Value = Substitute(cell), Comment = comment }, c);
                if (c.Edits == editsBefore && c.Skipped == skippedBefore)
                {
                    c.Skipped++;
                    FileNote(d.Name, "Table", "No property named \"" + header[k] + "\" in this descriptor.");
                }
            }
            step = null;
            current.Matched++;
            Tally(c);
        }
        foreach (string name in byName.Keys)
        {
            if (seenRows.Contains(name)) continue;
            current.Skipped++;
            FileNote(name, "Table", "No descriptor with this name in the file.");
            Trace(name, false, "its row in the table; no descriptor with this name in the file");
        }
    }

    /// <summary>
    /// What a Lookup rule reads in the other file, as its Applies to there says: each named descriptor (""), each object
    /// of one type at any depth, standing in for a descriptor as an Edit rule's do ("type"), or the top-level constants
    /// together, as one descriptor whose properties they are ("constants"), or each of those constants on its own
    /// ("constant").
    /// </summary>
    private static IEnumerable<Declaration> LookupSources(NdfDocument other, string sourceScope, string typeName)
    {
        if (sourceScope == "constant")
        {
            foreach (var d in other.Declarations)
                if (!d.IsUnnamed && d.Value is not ObjectValue) yield return d;
            yield break;
        }
        if (sourceScope == "constants")
        {
            var constants = other.Declarations.Where(d => !d.IsUnnamed && d.Value is not ObjectValue).ToList();
            if (constants.Count > 0)
                yield return new Declaration
                {
                    Name = "",
                    IsStandIn = true,
                    IsConstantsStandIn = true,
                    Label = "(constants)",
                    Value = new ObjectValue("", constants.Select(d => new Property(d.Name, d.Value)).ToList()),
                };
            yield break;
        }
        foreach (var sd in other.Declarations)
        {
            if (sd.IsUnnamed) continue;
            if (sourceScope == "type")
                foreach (var obj in Scope.ObjectsOfType(sd.Value, typeName, [])) yield return Scope.StandIn(sd, obj);
            else if (sd.Value is ObjectValue) yield return sd;
        }
    }

    /// <summary>
    /// Lookup: collects values from descriptors in another loaded file, then edits the descriptors here that match one.
    /// </summary>
    private void RunLookup(Rule rule, Scope scope)
    {
        var p = rule.P;
        string file = JsText.Trim(p.TextOr("SourceFile", ""));
        string key = file.ToLowerInvariant();
        if (file == "" || !options.OtherFiles.TryGetValue(key, out string? otherText))
        {
            current.Skipped++;
            FileNote(current.Name, "Lookup", "Not run. " + (file != "" ? "\"" + file + "\" is not on the Files tab." : "The rule needs a source file."));
            return;
        }
        if (!otherFilesRead.TryGetValue(key, out var other))
        {
            try
            {
                other = otherFilesRead[key] = Parser.Parse(otherText.Length > 0 && otherText[0] == '﻿' ? otherText[1..] : otherText);
            }
            catch (NdfParseException e)
            {
                current.Skipped++;
                FileNote(current.Name, "Lookup", "Not run. \"" + file + "\" could not be parsed. " + e.Message);
                return;
            }
        }

        var sourceConditions = Prepare(p.Conditions("SourceConditions"));
        var wanted = new HashSet<string>();
        // for the Export log: the source descriptor each collected value came from (the first one)
        Dictionary<string, string>? origin = steps is null ? null : new(StringComparer.Ordinal);
        string collect = p.TextOr("Collect", Conditions.DescriptorTitle);
        int sourceCount = 0, valueCount = 0;

        // A quoted value matches without its quotes; a reference such as $/GFX/Weapon/X also matches by its last part.
        static string[] Forms(string text)
        {
            string unquoted = IsQuoted(text) ? text[1..^1] : text;
            int slash = unquoted.LastIndexOf('/');
            return slash >= 0 ? [unquoted, unquoted[(slash + 1)..]] : [unquoted];
        }
        static List<NdfValue> Flatten(List<NdfValue> found)
        {
            var output = new List<NdfValue>();
            foreach (var x in found)
            {
                if (x.IsPrimitive) output.Add(x);
                else if (x is ListValue list) output.AddRange(list.Items.Where(i => i.IsPrimitive));
            }
            return output;
        }

        foreach (var sd in LookupSources(other, p.TextOr("SourceScope", ""), JsText.Trim(Substitute(p.TextOr("SourceScopeType", "")))))
        {
            if (!Conditions.Pass(sd, sourceConditions, p.Is("SourceGate", "All"), true)) continue;
            sourceCount++;
            if (collect == Conditions.DescriptorTitle)
            {
                // the constants together stand in for one descriptor: each constant's name is a title
                foreach (string title in sd.IsConstantsStandIn ? ((ObjectValue)sd.Value).Properties.Select(c => c.Name) : [sd.Name])
                {
                    wanted.Add(title);
                    origin?.TryAdd(title, sd.LogName);
                    valueCount++;
                }
            }
            else
            {
                var found = new List<NdfValue>();
                Conditions.Collect(sd.Value, collect, found);
                foreach (var x in Flatten(found))
                {
                    valueCount++;
                    foreach (string f in Forms(CanonicalWriter.PrimitiveText(x)))
                    {
                        wanted.Add(f);
                        origin?.TryAdd(f, sd.LogName);
                    }
                }
            }
        }

        string matchOn = p.TextOr("MatchOn", Conditions.DescriptorTitle);
        var actions = PrepareActions(rule);
        scope.ForEach(whenNoConditions: true, w =>
        {
            bool matches;
            List<string> mine;
            if (matchOn == Conditions.DescriptorTitle)
            {
                mine = [w.Declaration!.Name];
                matches = wanted.Contains(w.Declaration!.Name);
            }
            else
            {
                var found = new List<NdfValue>();
                Conditions.Collect(w.Declaration!.Value, matchOn, found);
                mine = [.. Flatten(found).SelectMany(x => Forms(CanonicalWriter.PrimitiveText(x)))];
                matches = mine.Any(wanted.Contains);
            }
            // the Export log: the match decides, after the conditions
            if (step is not null && origin is not null) LookupReason(step, matches, matchOn, mine, origin, file);
            if (!matches) return;
            var d = w.Own();
            var c = NewContext();
            foreach (var a in actions) ActionApplier.Apply(d, a, c);
            current.Matched++;
            Tally(c);
        });

        static string Count(int n, string one, string many) => n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        FileNote(current.Name, "Lookup", Count(valueCount, "value", "values") + " collected from " + Count(sourceCount, "descriptor", "descriptors") + " in \"" + file + "\"; " +
            Count(current.Matched, "descriptor", "descriptors") + " matched here.");
    }

    /// <summary>
    /// What a Lookup's match said of an item, added to its reason in the Export log: the value that matched and the
    /// source descriptor it was collected from, or the values it has that none collected matched.
    /// </summary>
    private static void LookupReason(ScopeStep looked, bool matches, string matchOn, List<string> mine, Dictionary<string, string> origin, string file)
    {
        string on = matchOn == Conditions.DescriptorTitle ? "Descriptor Title" : matchOn;
        string match;
        if (matches)
        {
            string value = mine.First(origin.ContainsKey);
            // the descriptor's own title starts the log's line already
            match = $"Lookup: {on}{(matchOn == Conditions.DescriptorTitle ? "" : " " + value)} ✓ collected from {origin[value]} in {file}";
        }
        else
        {
            looked.Passed = false;
            string had = matchOn == Conditions.DescriptorTitle ? "" : mine.Count == 0 ? " (not found)"
                : " (is " + string.Join(", ", mine.Distinct().Take(3)) + (mine.Distinct().Count() > 3 ? ", ..." : "") + ")";
            match = $"Lookup: {on}{had} ✗ not collected from {file}";
        }
        looked.Reason = looked.Reason == "no conditions" ? match : looked.Reason + "; " + match;
    }

    /// <summary>Check: changes nothing; warns when the number of matching descriptors is not as expected.</summary>
    /// <summary>The type of a failed Check rule's warning when the rule stops the export.</summary>
    public const string StopsExport = "stop";

    private void RunCheck(Rule rule, Scope scope)
    {
        var p = rule.P;
        int n = 0;
        scope.ForEach(whenNoConditions: true, _ => n++);
        current.Matched = n;

        string count = JsText.Trim(Substitute(p.Text("Count")));
        string mode = p.TextOr("Expect", "atLeast");
        if (mode != "none" && count != "" && !WholeNumber().IsMatch(count))
        {
            current.Skipped++;
            string message = "Not run. \"" + count + "\" is not a whole number.";
            FileNote(current.Name, "Check", message);
            Warn(message, "number");
            return;
        }

        double want = count == "" ? 1 : (WholeNumber().IsMatch(count) ? double.Parse(count, CultureInfo.InvariantCulture) : double.NaN);
        bool ok = mode switch
        {
            "none" => n == 0,
            "atMost" => n <= want,
            "exactly" => n == want,
            _ => n >= want,
        };
        string expected = mode == "none"
            ? "no matching descriptors"
            : (mode == "atMost" ? "at most " : mode == "exactly" ? "exactly " : "at least ") + JsNumber.ToText(want);
        if (ok)
        {
            currentRuleNotes?.Add("Passed. Expected " + expected + ", found " + n + ".");
            return;
        }
        string note = JsText.Trim(p.TextOr("Message", "")) != "" ? JsText.Trim(Substitute(p.Text("Message"))) + " " : "";
        string text = note + "Expected " + expected + ", found " + n + ".";
        // "Stop the export": the app stops the export before any file is written (FileRunner.FailedStoppingChecks)
        Warn(text, p.IsOn("StopExport") ? StopsExport : null);
        FileNote(current.Name, "Check", "Failed. " + text);
    }

    // ---- after the rules ----

    /// <summary>A rule that renamed a descriptor to a name another descriptor already has is warned about.</summary>
    private void WarnAboutDuplicateNames()
    {
        if (renamed.Count == 0) return;
        var counts = new Dictionary<string, int>();
        foreach (var w in work)
        {
            if (w.IsRemoved) continue;
            foreach (string name in NamesOf(w)) counts[name] = counts.GetValueOrDefault(name) + 1;
        }
        foreach (var (name, by) in renamed)
            if (counts.GetValueOrDefault(name) > 1)
                warnings.Add(new RunWarning(by, "A descriptor was renamed to \"" + name + "\", a name another descriptor already has."));
    }

    /// <summary>
    /// Drops the descriptors' whole text kept for "Entire Descriptor" conditions, now that the rules are done: in a large
    /// file it is as large as the file itself (83 MB for UniteDescriptor.ndf), and writing the export needs that room.
    /// </summary>
    private void ForgetConditionTexts()
    {
        foreach (WorkItem item in work)
            if (item.Declaration is not null) item.Declaration.CachedConditionText = null;
        foreach (Declaration declaration in document.Declarations) declaration.CachedConditionText = null;
    }

    private RunResult Finish()
    {
        string? text = null;
        string parseError = "";
        if (options.WantText || options.CheckOutput)
        {
            var written = ExportWriter.Write(work, document.Source, lineBreak);
            text = written.Text;
            // Safety net: what the rules wrote is read back, so text with unbalanced brackets or quotes is caught before
            // the file is saved. Only the declarations a rule changed or added are read: the rest is the file's own text.
            if (options.CheckOutput) parseError = CheckWrittenParts(written);
        }
        return new RunResult
        {
            Text = options.WantText ? text : null,
            ParseError = parseError,
            Stats = stats,
            Logs = logs,
            Warnings = warnings,
            Variables = new Dictionary<string, string>(variables),
            Steps = steps,
            RuleNotes = ruleNotes,
        };
    }

    private static string CheckWrittenParts(ExportWriter.Result written)
    {
        // The parts are read on several processor cores at once, as each is read on its own: in a large file with many
        // changes (UniteDescriptor.ndf) this check takes a third of an export's time. The first part that fails, in
        // file order, is the one reported, as when they were read one after another.
        List<(int Start, int End)> parts = written.ChangedSegments;
        var failures = new Exception?[parts.Count];
        Parallel.For(0, parts.Count, k =>
        {
            (int start, int end) = parts[k];
            try
            {
                Parser.Parse(string.Concat(ExportWriter.PiecesBetween(written.Pieces, start, end)));
            }
            catch (Exception e)
            {
                failures[k] = e;
            }
        });

        for (int k = 0; k < parts.Count; k++)
        {
            if (failures[k] is null) continue;
            // anything but a parse error goes on to the caller as it would have without the cores
            if (failures[k] is not NdfParseException e) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failures[k]!);
            else return WithFileLineNumber(e, written, parts[k].Start);
        }
        return "";
    }

    /// <summary>A parse error's message with its line counted from the start of the exported file, not of the part read.</summary>
    private static string WithFileLineNumber(NdfParseException e, ExportWriter.Result written, int start)
    {
        int line = 1;
        for (int q = 0; q < start; q++)
            foreach (char ch in written.Pieces[q])
                if (ch == '\n') line++;
        string message = LineNumberAtStart().Replace(e.Message, m => "Line " + (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + line - 1), 1);
        int endOfFile = message.IndexOf("(end of file)", StringComparison.Ordinal);
        return endOfFile < 0 ? message : message[..endOfFile] + "(end of the descriptor)" + message[(endOfFile + "(end of file)".Length)..];
    }

    [GeneratedRegex(@"\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex VariableReference();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z")]
    private static partial Regex DescriptorName();

    [GeneratedRegex(@"\A[0-9]+\z")]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"\ALine ([0-9]+)")]
    private static partial Regex LineNumberAtStart();
}
