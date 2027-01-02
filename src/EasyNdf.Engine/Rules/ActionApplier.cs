using System.Text;
using System.Text.RegularExpressions;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Text;
using EasyNdf.Engine.Writing;

namespace EasyNdf.Engine.Rules;

/// <summary>What one action changed, as the Details list shows it.</summary>
/// <param name="Descriptor">The descriptor's name, or a stand-in's label.</param>
/// <param name="Target">The property or setting changed.</param>
/// <param name="Old">The value before, as <see cref="OfChange"/> keeps it.</param>
/// <param name="New">The value after, as <see cref="OfChange"/> keeps it.</param>
/// <param name="IsNote">
/// Whether it is a note rather than a change: "Not run", "Removed from the file.", a failed check and the like. The
/// conflicts between mods leave notes out; a descriptor a Clone or Add rule makes, or cannot make because its name is
/// taken, is not a note, so two mods making one name are found.
/// </param>
public sealed record EditLogEntry(string Descriptor, string Target, string Old, string New, bool IsNote = false)
{
    /// <summary>The mark in a kept value where text was left out.</summary>
    public const string LeftOutMark = "…";

    /// <summary>A value this long or shorter, on both sides of the edit, is kept whole.</summary>
    private const int KeptWholeUpTo = 160;

    /// <summary>How much of what stayed the same is kept on each side of what changed, in a longer value.</summary>
    private const int ContextKept = 60;

    /// <summary>How much further the context may reach, so a word it starts or ends in is kept whole.</summary>
    private const int ReachForAWord = 40;

    /// <summary>The most kept of what changed; hardly ever reached.</summary>
    private const int ChangeKept = 2000;

    /// <summary>How many characters of what changed in <see cref="Old"/> were left out past <see cref="ChangeKept"/>.</summary>
    public int OldLeftOut { get; init; }

    /// <summary>How many characters of what changed in <see cref="New"/> were left out past <see cref="ChangeKept"/>.</summary>
    public int NewLeftOut { get; init; }

    /// <summary>
    /// Whether the new value is made from the old one (Multiply, Add, Scale, Formula, Append and the like), so an
    /// earlier mod's change to it still counts; false when it is set whatever it was (Set To, removed).
    /// </summary>
    public bool BuildsOn { get; init; }

    /// <summary>
    /// Whether the edit only added an item to a list, leaving every item already there as it was, so another mod's
    /// additions to the same list are all kept too.
    /// </summary>
    public bool AddsOnly { get; init; }

    /// <summary>
    /// Tells the whole value after the edit from other values, for comparing what two mods leave when <see cref="New"/>
    /// holds only a part of it; 0 for an entry not made by <see cref="OfChange"/>.
    /// </summary>
    public long NewPrint { get; init; }

    /// <summary>
    /// The entry for a value changed. Tuned for memory: values reach half a million characters and a run can log tens
    /// of thousands of edits, while the part that changed is nearly always short, so a long value keeps only that part
    /// and a little around it, marked with <see cref="LeftOutMark"/>. Keep it that way when tidying.
    /// </summary>
    public static EditLogEntry OfChange(string descriptor, string target, string oldText, string newText)
    {
        if (oldText.Length <= KeptWholeUpTo && newText.Length <= KeptWholeUpTo)
            return new EditLogEntry(descriptor, target, oldText, newText) { NewPrint = PrintOf(newText) };
        return OfChange(descriptor, target, oldText.AsSpan(), newText.AsSpan());
    }

    /// <summary>
    /// <see cref="OfChange(string, string, string, string)"/> for values held in buffers. Tuned for speed: a list's
    /// whole text is not made into a string only to keep a little of it.
    /// </summary>
    /// <param name="descriptor">The descriptor's name.</param>
    /// <param name="target">The property changed.</param>
    /// <param name="oldText">The value before.</param>
    /// <param name="newText">The value after.</param>
    /// <param name="moreBefore">Whether both are only a part of the value, with more of it before: as much as is kept there at least.</param>
    /// <param name="moreAfter">The same, with more of it after.</param>
    public static EditLogEntry OfChange(string descriptor, string target, ReadOnlySpan<char> oldText, ReadOnlySpan<char> newText, bool moreBefore = false, bool moreAfter = false)
    {
        long print = PrintOf(newText);
        if (oldText.Length <= KeptWholeUpTo && newText.Length <= KeptWholeUpTo && !moreBefore && !moreAfter)
            return new EditLogEntry(descriptor, target, oldText.ToString(), newText.ToString()) { NewPrint = print };
        int same = oldText.CommonPrefixLength(newText);
        int sameAtEnd = CommonEndLength(oldText[same..], newText[same..]);
        int from = ContextStart(oldText, same);
        (string oldKept, int oldLeftOut) = Kept(oldText, from, same, sameAtEnd, moreBefore, moreAfter);
        (string newKept, int newLeftOut) = Kept(newText, from, same, sameAtEnd, moreBefore, moreAfter);
        return new EditLogEntry(descriptor, target, oldKept, newKept) { OldLeftOut = oldLeftOut, NewLeftOut = newLeftOut, NewPrint = print };
    }

    /// <summary>Tells a whole value from others (<see cref="NewPrint"/>): its length and its hash, the same for a string and a span of the same text.</summary>
    private static long PrintOf(ReadOnlySpan<char> text) => ((long)(text.Length + 1) << 32) | (uint)string.GetHashCode(text);

    /// <summary>What is kept of one side of the edit, and how much of what changed there was left out.</summary>
    private static (string Text, int LeftOut) Kept(ReadOnlySpan<char> text, int from, int same, int sameAtEnd, bool moreBefore, bool moreAfter)
    {
        int changedEnd = text.Length - sameAtEnd;
        int leftOut = Math.Max(0, changedEnd - same - ChangeKept);
        int to = leftOut > 0 ? same + ChangeKept : ContextEnd(text, changedEnd);
        return (string.Concat(from > 0 || moreBefore ? LeftOutMark : "", text.Slice(from, to - from), to < text.Length || moreAfter ? LeftOutMark : ""), leftOut);
    }

    /// <summary>Where the context before what changed starts: at the start of a word, when one is near enough.</summary>
    private static int ContextStart(ReadOnlySpan<char> text, int changeStart)
    {
        int from = Math.Max(0, changeStart - ContextKept), furthest = Math.Max(0, from - ReachForAWord);
        while (from > furthest && InAWord(text[from - 1]) && InAWord(text[from])) from--;
        return from;
    }

    /// <summary>Where the context after what changed ends: at the end of a word, when one is near enough.</summary>
    private static int ContextEnd(ReadOnlySpan<char> text, int changeEnd)
    {
        int to = Math.Min(text.Length, changeEnd + ContextKept), furthest = Math.Min(text.Length, to + ReachForAWord);
        while (to < furthest && InAWord(text[to - 1]) && InAWord(text[to])) to++;
        return to;
    }

    private static bool InAWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>How many characters two texts end alike in. Tuned for speed: compares in blocks, for values of half a million characters.</summary>
    private static int CommonEndLength(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        const int Block = 256;
        int most = Math.Min(a.Length, b.Length), same = 0;
        while (same + Block <= most && a.Slice(a.Length - same - Block, Block).SequenceEqual(b.Slice(b.Length - same - Block, Block))) same += Block;
        while (same < most && a[a.Length - 1 - same] == b[b.Length - 1 - same]) same++;
        return same;
    }
}

/// <summary>Counts and logs for the rule that is running.</summary>
public sealed class EditContext
{
    public int Edits { get; set; }
    public int Skipped { get; set; }

    /// <summary>The rule's edit log. Entries stop being added at <see cref="LogLimit"/>; counting goes on.</summary>
    public required List<EditLogEntry> Log { get; init; }
    public required int LogLimit { get; init; }

    /// <summary>The item the rule is editing, for the Export log; null when steps are not kept.</summary>
    public ScopeStep? Step { get; init; }

    /// <summary>Why an action left a value as it was, for the Export log; nothing when steps are not kept.</summary>
    public void Why(string note) => Step?.Notes.Add(note);

    /// <summary>The name of the rule that is running, for the renamed-descriptor check.</summary>
    public required string RuleName { get; init; }

    /// <summary>Each name a rule renamed a descriptor to, and the rule that did it.</summary>
    public required OrderedDictionary<string, string> Renamed { get; init; }

    /// <summary>Called when a value is left alone because it has too many digits to calculate with exactly.</summary>
    public required Action<Declaration, string> TooManyDigits { get; init; }

    /// <summary>The mod's name for "Edited by" comments.</summary>
    public required string ModName { get; init; }

    /// <summary>The "Decimal places" setting, or null for no limit.</summary>
    public required int? DecimalPlaces { get; init; }
}

/// <summary>
/// Applies one action to one descriptor: finds every value of the target property, at any depth, and changes it.
/// A target can be a path, "Outer > Inner": then only the Inner found inside a value named Outer is changed (one cost
/// matrix's key among a file's many, for one). "Add Property" adds a property the descriptor does not have.
/// </summary>
public sealed partial class ActionApplier
{
    /// <summary>What separates the parts of a target path, as the stand-ins' labels write a path.</summary>
    public const string PathSeparator = " > ";

    /// <summary>
    /// The operator that sets a list or an object to a value typed in full. It is its own operator, not plain Set To,
    /// because the HTML app's engine leaves lists and objects alone on Set To, and the two must give the same output.
    /// </summary>
    public const string SetWholeOperator = "Set To [list, object]";

    /// <summary>The operator that takes a property out of the descriptor, its line and all.</summary>
    public const string RemovePropertyOperator = "Remove Property";

    /// <summary>Whether Remove Property found the property anywhere.</summary>
    private bool removedAny;

    private readonly Declaration descriptor;
    private readonly RuleAction action;
    private readonly EditContext context;

    /// <summary>The target as written, for the edit log.</summary>
    private readonly string fullTarget;

    /// <summary>The name changed: the target, or the last part of a target path.</summary>
    private readonly string target;

    /// <summary>The parts of a target path still to be found above the target, outermost first; none for a plain target.</summary>
    private string[] pathAbove;

    private readonly string op;
    private readonly string value;

    /// <summary>
    /// Whether the target path starts with "&gt;": it then names the descriptor's own properties, each part one level
    /// below the one before, rather than a property found at any depth.
    /// </summary>
    private readonly bool isAnchored;
    private bool IsListOperation => op is "Insert" or "Replace";

    /// <summary>Whether the action sets lists and objects whole (<see cref="SetWholeOperator"/>).</summary>
    private bool SetsWholeValues => action.Operator == SetWholeOperator;

    /// <summary>Whether every part of a target path has been found, so the target itself may now be changed.</summary>
    private bool IsAtTarget => pathAbove.Length == 0;

    private ActionApplier(Declaration descriptor, RuleAction action, EditContext context, string target, string op)
    {
        this.descriptor = descriptor;
        this.action = action;
        this.context = context;
        fullTarget = target;
        // "> A > B": a path that starts at the descriptor's own properties and steps down one level per part
        string trimmed = JsText.Trim(target);
        isAnchored = trimmed.StartsWith('>');
        if (isAnchored) target = JsText.Trim(trimmed[1..]);
        string[] parts = [.. target.Split(PathSeparator).Select(part => JsText.Trim(part))];
        this.target = parts[^1];
        pathAbove = parts[..^1];
        this.op = op;
        value = action.Value ?? "";
    }

    /// <summary>Applies the action to the descriptor.</summary>
    public static void Apply(Declaration descriptor, RuleAction action, EditContext context)
    {
        string? target = action.TargetInUse;
        string op = EditComments.OperatorName(action.Operator);
        if (string.IsNullOrEmpty(target) || op == "" || op == "Add descriptor") return; // Add descriptor is a file-level action

        new ActionApplier(descriptor, action, context, target, op).Run();
    }

    private void Run()
    {
        // An object inside a descriptor has no title of its own, and the file's constants have neither title nor type.
        if (descriptor.IsStandIn && (target == Conditions.DescriptorTitle || (descriptor.IsConstantsStandIn && target == Conditions.DescriptorType)))
        {
            context.Skipped++;
            context.Why(target + ": " + (descriptor.IsConstantsStandIn ? "the constants have none" : "an object has no title of its own"));
            return;
        }
        // a constant on its own (Applies to: Each constant), such as a MAP: Insert and Replace aimed at its title change
        // its list, as no property names it
        if (target == Conditions.DescriptorTitle && IsListOperation && !descriptor.IsStandIn && descriptor.Value is ListValue)
        {
            descriptor.Value = Visit(target, descriptor.Value);
            return;
        }
        if (target == Conditions.DescriptorTitle || target == Conditions.DescriptorType)
        {
            EditNameOrType();
            return;
        }
        if (op == "Add Property")
        {
            AddProperty();
            return;
        }
        Walk(descriptor.Value);
        if (op == RemovePropertyOperator && !removedAny) context.Skipped++;
        if (!reached) context.Why(fullTarget + " not found");
    }

    // whether the target was found, for the Export log's "not found"
    private bool reached;

    // the Scale rule's Minimum or Maximum that held the value, for the Export log
    private string? heldBy;

    // ---- helpers ----

    /// <summary>"\n" typed into a rule's value box means a line break.</summary>
    private static string WithLineBreaks(string text) => text.Replace("\\n", "\n");

    private void Note(string oldText, string newText)
    {
        context.Edits++;
        if (context.Log.Count >= context.LogLimit && context.Step is null) return;
        AddToLog(EditLogEntry.OfChange(descriptor.LogName, fullTarget, oldText, newText));
    }

    /// <summary>An edit's entry, counted already, into the rule's log while it has room, and into the Export log's step.</summary>
    /// <param name="change">The edit.</param>
    /// <param name="replaced">Whether it put something in the place of what was there, as a value set does.</param>
    private void AddToLog(EditLogEntry change, bool replaced = false)
    {
        var entry = change with { BuildsOn = !replaced && op is not ("Set To" or SetWholeOperator or RemovePropertyOperator) };
        if (context.Log.Count < context.LogLimit) context.Log.Add(entry);
        context.Step?.Edits.Add(entry);
    }

    /// <summary>The text actions: Append, Prepend and Remove. Null when the operation does not apply to text.</summary>
    private string? TextOperation(string text)
    {
        string typed = WithLineBreaks(value);
        return op switch
        {
            "Append" => text + typed,
            "Prepend" => typed + text,
            "Remove" => typed == "" ? null : text.Replace(typed, ""),
            _ => null,
        };
    }

    private string CommentFor(string oldValue) => EditComments.For(action, oldValue, context.ModName);

    // ---- the descriptor's name and type ----

    private void EditNameOrType()
    {
        bool isTitle = target == Conditions.DescriptorTitle;
        var obj = descriptor.Value as ObjectValue;
        string current = isTitle ? descriptor.Name : obj?.TypeName ?? "";
        string? changed = TextOperation(current);
        if (changed == current)
        {
            context.Why(target + " is already " + current);
            return;
        }
        if (changed is null)
        {
            context.Skipped++;
            context.Why(target + ": " + op + " does not apply to it, or its text is empty");
            return;
        }

        // A comment written after the name or type is kept beside it, not inside it.
        var (name, comment) = CommentText.SplitTrailingComment(changed);
        if (isTitle)
        {
            descriptor.Name = name;
            if (comment != "") descriptor.NameComment = (descriptor.NameComment ?? "") + comment;
            context.Renamed[name] = context.RuleName;
        }
        else if (obj is not null)
        {
            obj.TypeName = name;
            if (comment != "") obj.TypeNameComment = (obj.TypeNameComment ?? "") + comment;
        }
        Note(current, changed);
    }

    // ---- walking the descriptor ----

    private void Walk(NdfValue node)
    {
        switch (node)
        {
            case ObjectValue obj:
                if (op == RemovePropertyOperator && IsAtTarget && RemoveFrom(obj)) break;
                foreach (var property in obj.Properties) property.Value = Visit(property.Name, property.Value);
                break;

            case ListValue list:
                if (op == RemovePropertyOperator && IsAtTarget && EntryKeyOf(target) is string key && RemoveEntries(list, key)) break;
                for (int i = 0; i < list.Items.Count; i++) list.Items[i] = Visit("Index" + i, list.Items[i]);
                break;

            case PairValue { Kind: PairKind.Pair } pair:
                // (Key, Value) with the key as the target: the value is changed, for actions that set or calculate.
                bool keyIsTarget = IsAtTarget && pair.First.IsPrimitive && CanonicalWriter.PrimitiveText(pair.First) == target;
                bool setsOrCalculates = Arithmetic.Operations.ContainsKey(op) || op is "Set To" or "Scale" or "Formula";
                if (keyIsTarget && pair.Second.IsPrimitive && setsOrCalculates)
                {
                    reached = true;
                    pair.Second = EditPrimitive(pair.Second);
                    break;
                }
                // a key whose value is a list or an object, such as a cost matrix's (Factory/Tanks, [1, 1, 2]): Set To
                // writes the whole value
                if (keyIsTarget && SetsWholeValues && pair.Second is ListValue or ObjectValue)
                {
                    reached = true;
                    pair.Second = SetWhole(pair.Second);
                    break;
                }
                pair.First = Visit("Value1", pair.First);
                pair.Second = Visit("Value2", pair.Second);
                break;

            case PairValue or:
                or.First = Visit(null, or.First);
                or.Second = Visit(null, or.Second);
                break;

            case AssignValue assign:
                assign.Value = Visit(null, assign.Value);
                break;
        }
    }

    /// <summary>Visits one value found under a name. Returns the value to keep in its place.</summary>
    private NdfValue Visit(string? name, NdfValue node)
    {
        if (!IsAtTarget)
        {
            VisitOnPath(name, node);
            return node;
        }
        if (name == target)
        {
            reached = true;
            // a single value under the name is set as plain Set To sets it; flags (A | B) and pairs ((1, 2)) are set whole
            if (SetsWholeValues && node is ListValue or ObjectValue or PairValue) return SetWhole(node);
            // a list an earlier action wrote in full (Set To [list, object]) is read back, so it can be added to
            if ((IsListOperation || op == "Remove") && node is ScalarValue { Start: null, Kind: ScalarKind.Raw } written && ListWrittenAs(written.Text) is ListValue writtenList)
                return EditWrittenList(writtenList, written);
            // a sum starting with a list, as a depiction's Actions (MAP[...] + DepictionAction_X): the list is edited
            if ((IsListOperation || op == "Remove") && FirstListOfSum(node) is ListValue summed)
            {
                EditList(summed);
                return node;
            }
            if (node is ListValue list)
            {
                if (IsListOperation || op == "Remove")
                {
                    EditList(list);
                    return node;
                }
                if (op == "Append")
                {
                    string typed = WithLineBreaks(value);
                    list.AddedComment = (list.AddedComment ?? "") + typed + CommentFor("");
                    Note("", JsText.Trim(typed));
                    return node;
                }
            }
            else if (node.IsPrimitive && !IsListOperation)
            {
                return EditPrimitive(node);
            }
        }
        // an anchored path goes no deeper than the level its last part names
        if (!node.IsPrimitive && !isAnchored) Walk(node);
        return node;
    }

    /// <summary>
    /// On the way to a path's target: a value named as the path's next part is looked inside for the rest of the path;
    /// any other value is looked inside for that part.
    /// </summary>
    private void VisitOnPath(string? name, NdfValue node)
    {
        if (node.IsPrimitive) return;
        // "[Key]": one entry of a list, the MAP entry with that key or the object holding that value, is looked inside
        if (EntryKeyOf(pathAbove[0]) is string key && IsEntryOf(node, key))
        {
            string[] before = pathAbove;
            pathAbove = pathAbove[1..];
            Walk(node is PairValue entry ? entry.Second : node);
            pathAbove = before;
            return;
        }
        if (name == pathAbove[0])
        {
            string[] before = pathAbove;
            pathAbove = pathAbove[1..];
            if (op != RemovePropertyOperator || !IsAtTarget || node is not ListValue list || !RemoveItem(list)) Walk(node);
            pathAbove = before;
            return;
        }
        // an anchored path only steps into the property its next part names
        if (!isAnchored) Walk(node);
    }

    // ---- a property removed ----

    /// <summary>
    /// "Remove Property": takes the target out of an object that has it. The writer leaves out its line, and the
    /// comments above it stay. True when the object had it.
    /// </summary>
    private bool RemoveFrom(ObjectValue obj)
    {
        int index = obj.Properties.FindIndex(property => property.Name == target);
        if (index < 0) return false;
        Property removed = obj.Properties[index];
        obj.Properties.RemoveAt(index);
        // one an earlier rule added has no line in the file to leave out: it is simply not written
        if (!removed.IsAddedByRule) (obj.RemovedProperties ??= []).Add(removed);
        removedAny = true;
        Note(CanonicalWriter.Write(removed.Value), "(removed)");
        return true;
    }

    /// <summary>
    /// "Remove Property" on a place of the list a path names ("TurretDescriptorList &gt; Index2"): takes that item out, lines and
    /// all, such as a squad's turret, which has no name to find it by. True when the list has it.
    /// </summary>
    private bool RemoveItem(ListValue list)
    {
        if (!target.StartsWith("Index", StringComparison.Ordinal) || !int.TryParse(target["Index".Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index)
            || index >= list.Items.Count) return false;
        string old = CanonicalWriter.Write(list.Items[index]);
        list.RemoveItemAt(index);
        removedAny = true;
        Note(old, "(removed)");
        return true;
    }

    // ---- one entry of a list, by its key ----

    /// <summary>
    /// The key a path part names in square brackets, "[~/Descriptor_Deck_Division_X]": one entry of a list, such as one
    /// division's rule in Steel Division 2's DivisionRules MAP, where every division's sits. Null for any other part.
    /// </summary>
    internal static string? EntryKeyOf(string part) =>
        part.Length > 2 && part[0] == '[' && part[^1] == ']' ? JsText.Trim(part[1..^1]) : null;

    /// <summary>
    /// Whether a list's item is the entry a key names: a MAP entry (Key, Value) whose key is it, or an object with a
    /// property whose value is it (a division's unit rule, by its UnitDescriptor). A reference matches by its last part
    /// too, so "~/X" finds "$/GFX/Unit/X".
    /// </summary>
    internal static bool IsEntryOf(NdfValue node, string key)
    {
        if (node is PairValue { Kind: PairKind.Pair } entry) return entry.First.IsPrimitive && IsKey(CanonicalWriter.PrimitiveText(entry.First), key);
        return node is ObjectValue holder && holder.Properties.Any(property => property.Value.IsPrimitive && IsKey(CanonicalWriter.PrimitiveText(property.Value), key));
    }

    /// <summary>Whether a value's text is a key: the same text, or for references, the same last part.</summary>
    private static bool IsKey(string text, string key)
    {
        if (text == key) return true;
        int textSlash = text.LastIndexOf('/'), keySlash = key.LastIndexOf('/');
        return (textSlash >= 0 || keySlash >= 0) && text[(textSlash + 1)..] == key[(keySlash + 1)..];
    }

    /// <summary>
    /// "Remove Property" on a key ("… &gt; UnitRuleList &gt; [~/Descriptor_Unit_X]"): takes the entries of the list that
    /// it names out, lines and all. True when the list had one.
    /// </summary>
    private bool RemoveEntries(ListValue list, string key)
    {
        bool removed = false;
        for (int index = list.Items.Count - 1; index >= 0; index--)
        {
            if (!IsEntryOf(list.Items[index], key)) continue;
            string old = CanonicalWriter.Write(list.Items[index]);
            list.RemoveItemAt(index);
            removed = removedAny = true;
            Note(old, "(removed)");
        }
        return removed;
    }

    /// <summary>The list a sum starts with (MAP[...] + A + B); null for a value that is not such a sum.</summary>
    private static ListValue? FirstListOfSum(NdfValue node)
    {
        if (node is not BinaryValue { Operator: "+" }) return null;
        while (node is BinaryValue { Operator: "+" } sum) node = sum.Left;
        return node as ListValue;
    }

    // ---- a list an action wrote in full ----

    /// <summary>The list a rule wrote as text, read back; null when the text is not one list.</summary>
    private static ListValue? ListWrittenAs(string text)
    {
        try
        {
            var document = Parser.Parse("ListWrittenByARule is " + text + "\n");
            return document.Declarations.Count == 1 ? document.Declarations[0].Value as ListValue : null;
        }
        catch (NdfParseException)
        {
            return null;
        }
    }

    /// <summary>Applies a list action to a list an earlier action wrote, and writes the list again.</summary>
    private NdfValue EditWrittenList(ListValue list, ScalarValue written)
    {
        int edits = context.Edits;
        EditList(list);
        if (context.Edits == edits) return written;
        var rewritten = ScalarValue.Written(CanonicalWriter.Write(new ListValue(list.TypeName, list.Items)));
        rewritten.FitsIndentation = true;
        rewritten.AddedComment = (written.AddedComment ?? "") + (list.AddedComment ?? "");
        if (written.LeadingComments is not null) rewritten.LeadingComments = written.LeadingComments;
        return rewritten.TakesPlaceOf(written);
    }

    /// <summary>
    /// Set To on a list, an object or a MAP: the whole value is replaced by the text typed, written as typed. It is
    /// the way to give a cost matrix's key a new list of costs.
    /// </summary>
    private NdfValue SetWhole(NdfValue node)
    {
        string old = CanonicalWriter.Write(node);
        var (text, comment) = CommentText.SplitTrailingComment(JsText.Trim(WithLineBreaks(value)));
        if (text == "" || text == JsText.Trim(old)) return node;
        ScalarValue written = ScalarValue.Written(text);
        written.FitsIndentation = true;
        written.AddedComment = CommentText.JoinComments(comment, (node.AddedComment ?? "") + CommentFor(old));
        if (node.LeadingComments is not null) written.LeadingComments = node.LeadingComments;
        Note(old, text + comment);
        return written.TakesPlaceOf(node);
    }

    // ---- a property added ----

    /// <summary>
    /// "Add Property": the descriptor (or the object a type scope found) gets a property it does not have, named as
    /// the target, with the value typed; one it has already is left alone, as Set To changes that. A unit's line in a
    /// division that needed no transport, for one, has no AvailableTransportList to insert into until one is added.
    /// </summary>
    private void AddProperty()
    {
        if (ObjectAtPath() is not ObjectValue obj || target == "")
        {
            context.Skipped++;
            context.Why(fullTarget + " not added: the object it goes in was not found");
            return;
        }
        var (text, comment) = CommentText.SplitTrailingComment(JsText.Trim(WithLineBreaks(value)));
        if (obj.Properties.FirstOrDefault(property => property.Name == target) is Property there)
        {
            // it has this very value, as from a Set To before it in the same rule: nothing was left to do, as for a Set To on it
            if (text != "" && JsText.Trim(CanonicalWriter.Write(there.Value)) == text)
            {
                context.Why(fullTarget + " is already " + text);
                return;
            }
            context.Skipped++;
            context.Why(fullTarget + " not added: it is there already");
            return;
        }
        if (text == "")
        {
            context.Skipped++;
            context.Why(fullTarget + " not added: the value is empty");
            return;
        }
        ScalarValue written = ScalarValue.Written(text);
        written.FitsIndentation = true;
        written.AddedComment = CommentText.JoinComments(comment, CommentFor(""));
        obj.Properties.Add(new Property(target, written) { IsAddedByRule = true });
        Note("", text + comment);
    }

    /// <summary>
    /// The object Add Property adds to: the descriptor itself, or, for a path such as "ComponentFrame &gt; Width", the
    /// object each part leads to in turn, one level at a time from the descriptor's own properties. Null when a part
    /// is missing or does not hold an object. A part in square brackets steps into the entry of a list it names
    /// (<see cref="EntryKeyOf"/>), a MAP entry's value or the object holding the key; "Index2" into a list's third item.
    /// </summary>
    private ObjectValue? ObjectAtPath()
    {
        NdfValue current = descriptor.Value;
        foreach (string part in pathAbove)
        {
            NdfValue? next;
            if (EntryKeyOf(part) is string key)
            {
                NdfValue? entry = (current as ListValue)?.Items.FirstOrDefault(item => IsEntryOf(item, key));
                next = entry is PairValue pair ? pair.Second : entry;
            }
            else if (current is ListValue list && part.StartsWith("Index", StringComparison.Ordinal)
                     && int.TryParse(part.AsSpan(5), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index))
                next = index < list.Items.Count ? list.Items[index] : null;
            else next = (current as ObjectValue)?.Properties.LastOrDefault(property => property.Name == part)?.Value;
            if (next is null) return null;
            current = next;
        }
        return current as ObjectValue;
    }

    // ---- single values ----

    /// <summary>Changes one single value. Returns the new value, or the same one when nothing changed.</summary>
    private NdfValue EditPrimitive(NdfValue node)
    {
        string old = CanonicalWriter.PrimitiveText(node);
        ScalarValue written;
        string extraComment = "";

        if (Arithmetic.Operations.TryGetValue(op, out var calculate))
        {
            double number = NumberText.ParseTyped(value);
            if (!NumberText.IsPlainNumber(old) || double.IsNaN(number))
            {
                context.Skipped++;
                context.Why(fullTarget + " " + old + " is not a number");
                return node;
            }
            string typed = JsText.Trim(value);
            double result = calculate(JsNumber.ParsePlain(old), number);

            bool longWholeNumbers = Arithmetic.IsWholeNumberText(old) && Arithmetic.IsWholeNumberText(typed) &&
                (Arithmetic.HasTooManyDigits(old) || Arithmetic.HasTooManyDigits(typed) || Arithmetic.IsUnsafe(result));
            if (longWholeNumbers)
            {
                string? exact = Arithmetic.Exact(op, old, typed);
                if (exact is null) { context.Skipped++; context.TooManyDigits(descriptor, old); return node; }
                written = new ScalarValue(ScalarKind.Number, exact);
            }
            else
            {
                if (!double.IsFinite(result)) { context.Skipped++; return node; }
                if (Arithmetic.HasTooManyDigits(old) || Arithmetic.HasTooManyDigits(typed) || Arithmetic.IsUnsafe(result))
                {
                    context.Skipped++;
                    context.TooManyDigits(descriptor, old);
                    return node;
                }
                written = new ScalarValue(ScalarKind.Number,
                    Arithmetic.Format(Arithmetic.LimitDecimals(result, context.DecimalPlaces), old.Contains('.')));
            }
        }
        else if (op == "Set To")
        {
            var (text, comment) = CommentText.SplitTrailingComment(WithLineBreaks(value));
            extraComment = comment;
            written = ScalarValue.Written(text);
            // a list or an object typed in place of a single value fits where it lands, as Set To a list does
            written.FitsIndentation = SetsWholeValues;
        }
        else if (op is "Append" or "Prepend" or "Remove")
        {
            if (node is ScalarValue { Kind: ScalarKind.String })
            {
                // Edit inside the quotes, and keep the quotes.
                char quote = old[0];
                string? changed = TextOperation(old[1..^1]);
                if (changed is null) { context.Skipped++; return node; }
                written = new ScalarValue(ScalarKind.String, quote + changed + quote);
            }
            else
            {
                string? changed = TextOperation(old);
                if (changed is null) { context.Skipped++; return node; }
                var (text, comment) = CommentText.SplitTrailingComment(changed);
                extraComment = comment;
                written = ScalarValue.Written(text);
            }
        }
        else if (op is "Scale" or "Formula")
        {
            double? result = op == "Scale" ? ScaleResult(old) : FormulaResult(old);
            if (result is null)
            {
                context.Skipped++;
                context.Why(fullTarget + " " + old + (op == "Scale" ? " is not a number" : ": a value the formula needs is missing"));
                return node;
            }
            if (!double.IsFinite(result.Value)) { context.Skipped++; return node; }
            if (Arithmetic.HasTooManyDigits(old) || Arithmetic.IsUnsafe(result.Value))
            {
                context.Skipped++;
                context.TooManyDigits(descriptor, old);
                return node;
            }
            written = new ScalarValue(ScalarKind.Number, Arithmetic.Format(result.Value, old.Contains('.')));
            if (written.Text == old)
            {
                context.Why(fullTarget + " stays " + old + (heldBy is not null ? ": held at the " + heldBy : ": already the result"));
                return node;
            }
        }
        else
        {
            return node;
        }

        // The value is already what the rule would make it: nothing is written, counted or commented.
        if (written.Text == old && extraComment == "")
        {
            context.Why(fullTarget + " is already " + old);
            return node;
        }

        written.AddedComment = CommentText.JoinComments(extraComment, (node.AddedComment ?? "") + CommentFor(old));
        if (node.LeadingComments is not null) written.LeadingComments = node.LeadingComments;
        Note(old, written.Text + extraComment);
        return written.TakesPlaceOf(node);
    }

    /// <summary>The Scale rule's result: calculate, then round to a step or to the decimal places, then limit.</summary>
    private double? ScaleResult(string old)
    {
        if (!NumberText.IsPlainNumber(old)) return null;
        double x = JsNumber.ParsePlain(old);
        var s = action.Scale!;
        double r = s.Operation is not null ? s.Operation(x, s.Value ?? double.NaN) : x;
        if (s.Step > 0)
        {
            double q = r / s.Step;
            double steps = s.RoundMode == "down" ? Math.Floor(q + 1e-9) : s.RoundMode == "up" ? Math.Ceiling(q - 1e-9) : JsNumber.Round(q);
            r = steps * s.Step;
        }
        else
        {
            r = Arithmetic.LimitDecimals(r, context.DecimalPlaces);
        }
        heldBy = null;
        if (s.Min is not null && r < s.Min) (r, heldBy) = (s.Min.Value, "Minimum");
        if (s.Max is not null && r > s.Max) (r, heldBy) = (s.Max.Value, "Maximum");
        return r;
    }

    private double? FormulaResult(string old)
    {
        double x = NumberText.IsPlainNumber(old) ? JsNumber.ParsePlain(old) : double.NaN;
        return action.Formula!(x);
    }

    // ---- lists ----

    // a list goes into the edit log as its items on one line with no spaces (CanonicalWriter.WriteCompact)

    // Tuned for speed: a list's text before and after an edit, written into buffers kept for the next edit. A rule set
    // inserting thousands of units into a division's list made two new strings of the whole list per insert.
    [ThreadStatic] private static StringBuilder? listBefore, listAfter;
    [ThreadStatic] private static char[]? spareBefore, spareAfter;

    /// <summary>A buffer's text as one span: its own chunk when it has one, else copied into <paramref name="spare"/>.</summary>
    private static ReadOnlySpan<char> Contents(StringBuilder text, ref char[]? spare)
    {
        foreach (ReadOnlyMemory<char> chunk in text.GetChunks())
            if (chunk.Length == text.Length) return chunk.Span;
        if (spare is null || spare.Length < text.Length) spare = new char[Math.Max(text.Length, (spare?.Length ?? 0) * 2)];
        text.CopyTo(0, spare, text.Length);
        return spare.AsSpan(0, text.Length);
    }

    /// <summary>Remove takes out one item; Insert and Replace take "index: value", where the index can be a number, FirstIndex or LastIndex, plus or minus a number.</summary>
    private void EditList(ListValue list)
    {
        StringBuilder listText = listBefore ??= new StringBuilder();
        listText.Clear();
        // Tuned for speed: the list is only written out where its text is needed, and for an item put into a long one only the
        // part around it. A mod with Steel Division 2 divisions generated puts some thousand numbers into a list of 26,000,
        // which was written out twice for each: minutes. Keep it that way when tidying.
        bool isLogged = context.Log.Count < context.LogLimit || context.Step is not null;
        bool keepsOriginal = action.Comment is { Enabled: true, IncludeOriginalValue: true };
        bool inPart = op == "Insert" && !keepsOriginal && list.Items.Count > LongList, isPart = false;
        int first = 0, last = 0;
        if (!inPart && (isLogged || keepsOriginal)) CanonicalWriter.WriteCompact(list, listText);
        bool addedOnly = false, replaced = false;

        if (op == "Remove")
        {
            string wanted = TrailingCommas().Replace(JsText.Trim(WithLineBreaks(value)), "");
            int index = list.Items.FindIndex(item =>
            {
                string text = JsText.Trim(CanonicalWriter.Write(item));
                return text == wanted || (item is ScalarValue { Kind: ScalarKind.String } && JsText.Slice(text, 1, -1) == wanted);
            });
            if (index < 0)
            {
                context.Skipped++;
                context.Why(fullTarget + ": no item " + wanted + " to remove");
                return;
            }
            list.RemoveItemAt(index);
        }
        else
        {
            int colon = value.IndexOf(':');
            if (colon < 0)
            {
                context.Skipped++;
                context.Why(fullTarget + ": " + op + " needs \"index: value\"");
                return;
            }
            string indexText = JsText.Trim(value[..colon]);
            string itemText = JsText.Trim(WithLineBreaks(value[(colon + 1)..]));
            int length = list.Items.Count;
            bool insert = op == "Insert";

            double index;
            Match named = NamedIndex().Match(indexText);
            Match beside = BesideEntry().Match(indexText);
            if (insert && beside.Success)
            {
                // "Before X" or "After X": beside the first item whose text holds X, or at the end when none does
                int found = IndexOfEntryHolding(list, beside.Groups[2].Value);
                bool before = beside.Groups[1].Value.Equals("before", StringComparison.OrdinalIgnoreCase);
                index = found < 0 ? length : before ? found : found + 1;
            }
            else if (named.Success)
            {
                double start = named.Groups[1].Value.Equals("firstindex", StringComparison.OrdinalIgnoreCase) ? 0 : (insert ? length : length - 1);
                index = start + (named.Groups[2].Success ? ParseWhole(named.Groups[2].Value) : 0);
            }
            else if (NumberIndex().IsMatch(indexText))
            {
                index = ParseWhole(indexText);
            }
            else
            {
                context.Skipped++;
                context.Why(fullTarget + ": \"" + indexText + "\" is not an index");
                return;
            }
            if (index < 0 || index > (insert ? length : length - 1))
            {
                context.Skipped++;
                context.Why(fullTarget + ": index " + index + " is outside the list (" + length + " items)");
                return;
            }

            var (body, trailingComment) = SplitItemComment(itemText);
            var item = ScalarValue.Written(body);
            item.TrailingLineComment = trailingComment;
            int at = (int)index;

            if (op == "Replace" && trailingComment is null && JsText.Trim(CanonicalWriter.Write(list.Items[at])) == body)
            {
                context.Why(fullTarget + " item " + at + " is already " + body);
                return; // already that value
            }

            // a source that is an earlier export already has the Armory's entries: DeckSerializer.ndf's numbers for deck codes,
            // and a squad's own look (its showroom key, whose second copy stops the game loading, and its catalog entry)
            bool squadEntry = target == "Entries" && body.StartsWith("TTransportedInfantryEntry", StringComparison.Ordinal);
            if (insert && ((target is "UnitIds" or "DivisionIds" or "UnitMimetics" && list.TypeName == "MAP") || squadEntry) && HasItem(list, body))
            {
                context.Why(fullTarget + " already has " + body);
                return;
            }

            // a second entry for one squad stops the game loading: a later mod's look for the squad takes the earlier one's place,
            // as later mods win every other clash
            int sameSquad = insert && squadEntry ? IndexOfIdentifier(list, body) : -1;
            if (sameSquad >= 0)
            {
                insert = false;
                replaced = true;
                at = sameSquad;
                context.Why(fullTarget + " already has an entry for this squad: replaced");
            }

            // so does a second rule for a unit a division has ("Several rules for unit"), its pack a second time too: two mods
            // that put one unit in the same division, or a mod that changes a unit another one put in. And a key a MAP has
            // already stops mod generation ("Duplicated key"), as when two mods each fill the same spare tab
            int same = !insert ? -1
                : target is "UnitRuleList" or "TransportRuleList" or "PackList" or "PackIds" ? IndexOfDivisionUnit(list, body)
                : list.TypeName == "MAP" ? IndexOfMapKey(list, body) : -1;
            if (same >= 0)
            {
                if (JsText.Trim(CanonicalWriter.Write(list.Items[same])) == body)
                {
                    context.Why(fullTarget + " already has " + body);
                    return;
                }
                insert = false;
                replaced = true;
                at = same;
                context.Why(fullTarget + " already has one for this " + (list.TypeName == "MAP" ? "key" : "unit") + ": replaced");
            }

            if (insert)
            {
                if (inPart && isLogged)
                {
                    isPart = true;
                    (first, last) = Around(list, at);
                    WritePart(list, first, last, listText);
                    last++;
                }
                list.Items.Insert(at, item);
                addedOnly = true;
            }
            else
            {
                if (inPart && isLogged) CanonicalWriter.WriteCompact(list, listText);
                if (list.Items[at].LeadingComments is not null) item.LeadingComments = list.Items[at].LeadingComments;
                list.Items[at] = item.TakesPlaceOf(list.Items[at]);
            }
        }
        // the value before goes into the comment only when the comment asks for it
        list.AddedComment = (list.AddedComment ?? "") + CommentFor(keepsOriginal ? listText.ToString() : "");
        context.Edits++;
        if (!isLogged) return;
        StringBuilder after = listAfter ??= new StringBuilder();
        after.Clear();
        if (isPart) WritePart(list, first, last, after);
        else CanonicalWriter.WriteCompact(list, after);
        AddToLog(EditLogEntry.OfChange(descriptor.LogName, fullTarget, Contents(listText, ref spareBefore), Contents(after, ref spareAfter), moreBefore: isPart && first > 0, moreAfter: isPart && last < list.Items.Count)
            with { AddsOnly = addedOnly }, replaced);
    }

    /// <summary>More items than this make a long list, of which the log gets only the part around an item put in.</summary>
    private const int LongList = 100;

    /// <summary>How much of a long list's text is written on each side of an item put in: more than an entry of the log keeps (<see cref="EditLogEntry.OfChange(string, string, string, string)"/>).</summary>
    private const int TextAround = 300;

    /// <summary>The items around a place of a list, from the first up to (not with) the last, whose text is enough for the log.</summary>
    private static (int First, int Last) Around(ListValue list, int at)
    {
        var text = new StringBuilder();
        int first = at, last = at;
        while (first > 0 && text.Length < TextAround) CanonicalWriter.WriteCompact(list.Items[--first], text);
        text.Clear();
        while (last < list.Items.Count && text.Length < TextAround) CanonicalWriter.WriteCompact(list.Items[last++], text);
        return (first, last);
    }

    /// <summary>A part of a list as <see cref="CanonicalWriter.WriteCompact(NdfValue, StringBuilder)"/> writes the whole of it, with its start and end where it reaches them.</summary>
    private static void WritePart(ListValue list, int first, int last, StringBuilder output)
    {
        if (first == 0) output.Append(CanonicalWriter.WriteCompact(new ListValue(list.TypeName, []))[..^1]);
        for (int i = first; i < last; i++)
        {
            CanonicalWriter.WriteCompact(list.Items[i], output);
            output.Append(',');
        }
        if (last == list.Items.Count) output.Append(']');
    }

    /// <summary>A whole number that may have spaces after its sign, such as "+ 2".</summary>
    private static double ParseWhole(string text) =>
        double.Parse(Regex.Replace(text, @"\s+", ""), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Splits a value typed for Insert or Replace into the value and a // comment on its last line.
    /// A // comment on an earlier line stays part of the value.
    /// </summary>
    private static (string Body, string? Comment) SplitItemComment(string text)
    {
        int lastBreak = text.LastIndexOf('\n');
        char quote = '\0';
        for (int j = 0; j < text.Length; j++)
        {
            char ch = text[j];
            if (ch == '\n') quote = '\0';
            else if (quote != '\0') { if (ch == quote) quote = '\0'; }
            else if (ch is '"' or '\'') quote = ch;
            else if (ch == '/' && JsText.At(text, j + 1) == '/')
            {
                if (j > lastBreak) return (JsText.TrimEnd(text[..j]), text[j..]);
                j = text.IndexOf('\n', j) - 1;
            }
        }
        return (text, null);
    }

    [GeneratedRegex(@",+\z")]
    private static partial Regex TrailingCommas();

    [GeneratedRegex(@"\A(before|after)\s+(.+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex BesideEntry();

    /// <summary>The first item whose text holds the given text, spaces and line breaks aside; -1 when none does.</summary>
    private static int IndexOfEntryHolding(ListValue list, string wanted)
    {
        string bare = WithoutWhiteSpace(wanted);
        return bare == "" ? -1 : list.Items.FindIndex(item => WithoutWhiteSpace(CanonicalWriter.Write(item)).Contains(bare, StringComparison.Ordinal));
    }

    /// <summary>Whether an item is the same as the given text, spaces and line breaks aside.</summary>
    private static bool HasItem(ListValue list, string text)
    {
        string bare = WithoutWhiteSpace(text);
        return list.Items.Any(item => WithoutWhiteSpace(CanonicalWriter.Write(item)) == bare);
    }

    /// <summary>
    /// Where a division's list already has the unit, transport or pack an item is for: TDeckUniteRule(UnitDescriptor = X ...), by the
    /// property it starts with, or a MAP entry (X, 2), by its key. -1 when it has none, or the item is neither.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: only names are compared, and first by their ends, which tells nearly all apart: generated divisions put
    /// thousands of packs' numbers into a list of 26,000. Keep it that way when tidying.
    /// </remarks>
    private static int IndexOfDivisionUnit(ListValue list, string text)
    {
        if (DivisionUnit().Match(text) is not { Success: true } own) return -1;
        string key = own.Groups["key"].Value, property = own.Groups["property"].Value, name = key[(key.LastIndexOf('/') + 1)..];
        for (int index = 0; index < list.Items.Count; index++)
        {
            string? each = list.Items[index] switch
            {
                PairValue { Kind: PairKind.Pair } entry when property == "" && entry.First.IsPrimitive => CanonicalWriter.PrimitiveText(entry.First),
                ObjectValue rule when property != "" && rule.Properties.FirstOrDefault(each => each.Name == property)?.Value is { IsPrimitive: true } named => CanonicalWriter.PrimitiveText(named),
                // one a rule of this run has put in
                ScalarValue { Kind: ScalarKind.Raw } written when written.Text.Contains(name, StringComparison.Ordinal)
                    && DivisionUnit().Match(written.Text) is { Success: true } other && other.Groups["property"].Value == property => other.Groups["key"].Value,
                _ => null,
            };
            if (each is not null && each.EndsWith(name, StringComparison.Ordinal) && IsKey(each, key)) return index;
        }
        return -1;
    }

    /// <summary>Where a MAP already has the key of a pair, written (key, value): -1 when it has none, or the key is no single value.</summary>
    /// <remarks>Tuned for speed: only keys are written out and compared, as the numbers of all units are one MAP of thousands. Keep it that way when tidying.</remarks>
    private static int IndexOfMapKey(ListValue map, string text)
    {
        if (MapKey().Match(text) is not { Success: true } own) return -1;
        ReadOnlySpan<char> key = WithoutQuotes(own.Groups["key"].ValueSpan);
        for (int index = 0; index < map.Items.Count; index++)
        {
            string? each = map.Items[index] switch
            {
                // Steel Division 2's EDefaultFactories/tank reads as a calculation with two names, and is written with spaces
                PairValue { Kind: PairKind.Pair, First: BinaryValue name } => WithoutWhiteSpace(CanonicalWriter.PrimitiveText(name)),
                PairValue { Kind: PairKind.Pair } pair when pair.First.IsPrimitive => CanonicalWriter.PrimitiveText(pair.First),
                // one a rule of this run has put in
                ScalarValue { Kind: ScalarKind.Raw } written when written.Text.AsSpan().Contains(key, StringComparison.Ordinal) && MapKey().Match(written.Text) is { Success: true } other => other.Groups["key"].Value,
                _ => null,
            };
            if (each is not null && WithoutQuotes(each).SequenceEqual(key)) return index;
        }
        return -1;
    }

    private static ReadOnlySpan<char> WithoutQuotes(ReadOnlySpan<char> text) => text.Length >= 2 && text[0] is '"' or '\'' && text[^1] == text[0] ? text[1..^1] : text;

    [GeneratedRegex("""\A\(\s*(?<key>"[^"]*"|'[^']*'|[^\s,()\[\]"']+)\s*,""")]
    private static partial Regex MapKey();

    [GeneratedRegex(@"\A(?:TDeck(?:Unite|Transport)Rule\s*\(\s*(?<property>UnitDescriptor|TransportDescriptor)\s*=\s*|\(\s*)(?<key>[^\s,()]+)")]
    private static partial Regex DivisionUnit();

    /// <summary>
    /// Where the catalog already has an entry for the squad the item names (Identifier = "..."), -1 when it has none: two mods
    /// that each give one squad a look of its own write it twice, and a second entry for one squad stops the game loading.
    /// </summary>
    private static int IndexOfIdentifier(ListValue list, string text)
    {
        if (InfantryIdentifier().Match(text) is not { Success: true } own) return -1;
        return list.Items.FindIndex(item => InfantryIdentifier().Match(CanonicalWriter.Write(item)) is { Success: true } other && other.Groups[1].Value == own.Groups[1].Value);
    }

    [GeneratedRegex(@"Identifier\s*=\s*[""']([^""']*)[""']")]
    private static partial Regex InfantryIdentifier();

    private static string WithoutWhiteSpace(string text)
    {
        var output = new StringBuilder(text.Length);
        foreach (char c in text)
            if (!JsText.IsWhiteSpace(c)) output.Append(c);
        return output.ToString();
    }

    [GeneratedRegex(@"\A(lastindex|firstindex)\s*([+-]?\s*[0-9]+)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedIndex();

    [GeneratedRegex(@"\A-?[0-9]+\z")]
    private static partial Regex NumberIndex();
}
