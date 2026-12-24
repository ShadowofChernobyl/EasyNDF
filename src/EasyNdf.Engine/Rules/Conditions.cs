using System.Text.RegularExpressions;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Text;
using EasyNdf.Engine.Writing;

namespace EasyNdf.Engine.Rules;

/// <summary>Testing a descriptor against a rule's conditions.</summary>
public static partial class Conditions
{
    /// <summary>The operand that tests the whole descriptor's text.</summary>
    public const string EntireDescriptor = "Entire Descriptor";

    /// <summary>The operand, or target, that is the descriptor's name.</summary>
    public const string DescriptorTitle = "Descriptor Title";

    /// <summary>The operand, or target, that is the descriptor's type.</summary>
    public const string DescriptorType = "Descriptor Type";

    /// <summary>
    /// True when the descriptor passes the conditions: all of them with gate "All"; otherwise every one marked
    /// <see cref="Condition.MustBeTrue"/> and one of the others (when there are others).
    /// With no conditions the answer is <paramref name="whenNoConditions"/>.
    /// </summary>
    public static bool Pass(Declaration descriptor, List<Condition> conditions, bool gateIsAll, bool whenNoConditions)
    {
        if (conditions.Count == 0) return whenNoConditions;
        if (gateIsAll) return conditions.All(c => Test(descriptor, c));
        bool anyOther = false, otherPassed = false;
        foreach (Condition c in conditions)
        {
            if (c.MustBeTrue)
            {
                if (!Test(descriptor, c)) return false;
            }
            else
            {
                anyOther = true;
                otherPassed = otherPassed || Test(descriptor, c);
            }
        }
        return !anyOther || otherPassed;
    }

    /// <summary>Every value of a property, at any depth: in objects by name, in lists as Index0, Index1..., in pairs as Value1 and Value2.</summary>
    public static void Collect(NdfValue value, string? name, List<NdfValue> found)
    {
        switch (value)
        {
            case ObjectValue obj:
                foreach (var property in obj.Properties)
                {
                    if (property.Name == name) found.Add(property.Value);
                    Collect(property.Value, name, found);
                }
                break;
            case ListValue list:
                for (int i = 0; i < list.Items.Count; i++)
                {
                    if ("Index" + i == name) found.Add(list.Items[i]);
                    Collect(list.Items[i], name, found);
                }
                break;
            case PairValue { Kind: PairKind.Pair } pair:
                // In a pair (Key, Value) the key can be used as a name for the value.
                if (pair.First.IsPrimitive && CanonicalWriter.PrimitiveText(pair.First) == name) found.Add(pair.Second);
                if (name == "Value1") found.Add(pair.First);
                if (name == "Value2") found.Add(pair.Second);
                Collect(pair.First, name, found);
                Collect(pair.Second, name, found);
                break;
            case PairValue or:
                Collect(or.First, name, found);
                Collect(or.Second, name, found);
                break;
            case AssignValue assign:
                Collect(assign.Value, name, found);
                break;
        }
    }

    /// <summary>What a condition's operand starts with to test the descriptor an object is in (<see cref="Declaration.Parent"/>).</summary>
    public const string ParentPrefix = "Parent:";

    /// <summary>The rest of an operand that starts with "Parent:", trimmed; null for any other operand.</summary>
    private static string? ParentOperand(string? operand)
    {
        string trimmed = JsText.Trim(operand ?? "");
        return trimmed.StartsWith(ParentPrefix, StringComparison.Ordinal) ? JsText.Trim(trimmed[ParentPrefix.Length..]) : null;
    }

    /// <summary>
    /// An operand as a path: the parts above the last, whether it starts at the descriptor's own properties ("&gt; A"),
    /// and the last part. A plain name is a path of one part, found at any depth.
    /// </summary>
    private static (string[] Above, bool Anchored, string Last) PathOf(string operand)
    {
        string trimmed = JsText.Trim(operand);
        bool anchored = trimmed.StartsWith('>');
        if (!anchored && !trimmed.Contains(ActionApplier.PathSeparator)) return ([], false, operand);
        if (anchored) trimmed = JsText.Trim(trimmed[1..]);
        string[] parts = [.. trimmed.Split(ActionApplier.PathSeparator).Select(part => JsText.Trim(part))];
        return (parts[..^1], anchored, parts[^1]);
    }

    /// <summary>
    /// The values of a name found along a path, as an action's target path finds them (<see cref="ActionApplier"/>):
    /// each part above is a property name, or "[Key]" for one entry of a list; anchored, every part is one level below
    /// the one before, starting at the descriptor's own properties. With no parts above and not anchored, the same as
    /// <see cref="Collect"/>.
    /// </summary>
    private static void CollectAlong(NdfValue root, string[] above, bool anchored, string name, List<NdfValue> found)
    {
        if (above.Length == 0 && !anchored)
        {
            Collect(root, name, found);
            return;
        }
        WalkAlong(root, above, anchored, name, found);
    }

    private static void WalkAlong(NdfValue node, string[] above, bool anchored, string name, List<NdfValue> found)
    {
        switch (node)
        {
            case ObjectValue obj:
                foreach (var property in obj.Properties) VisitAlong(property.Name, property.Value, above, anchored, name, found);
                break;
            case ListValue list:
                for (int i = 0; i < list.Items.Count; i++) VisitAlong("Index" + i, list.Items[i], above, anchored, name, found);
                break;
            case PairValue { Kind: PairKind.Pair } pair:
                // (Key, Value) with the key as the name: the value
                if (above.Length == 0 && pair.First.IsPrimitive && CanonicalWriter.PrimitiveText(pair.First) == name) found.Add(pair.Second);
                VisitAlong("Value1", pair.First, above, anchored, name, found);
                VisitAlong("Value2", pair.Second, above, anchored, name, found);
                break;
            case PairValue or:
                VisitAlong(null, or.First, above, anchored, name, found);
                VisitAlong(null, or.Second, above, anchored, name, found);
                break;
            case AssignValue assign:
                VisitAlong(null, assign.Value, above, anchored, name, found);
                break;
        }
    }

    private static void VisitAlong(string? propertyName, NdfValue node, string[] above, bool anchored, string name, List<NdfValue> found)
    {
        if (above.Length > 0)
        {
            if (node.IsPrimitive) return;
            if (ActionApplier.EntryKeyOf(above[0]) is string key && ActionApplier.IsEntryOf(node, key))
                WalkAlong(node is PairValue entry ? entry.Second : node, above[1..], anchored, name, found);
            else if (propertyName == above[0]) WalkAlong(node, above[1..], anchored, name, found);
            // an anchored path only steps into the property its next part names
            else if (!anchored) WalkAlong(node, above, anchored, name, found);
            return;
        }
        if (propertyName == name) found.Add(node);
        // an anchored path goes no deeper than the level its last part names
        if (!node.IsPrimitive && !anchored) WalkAlong(node, above, anchored, name, found);
    }

    /// <summary>One candidate a condition tests: the texts it can match, and its number, or NaN when it is not a number.</summary>
    private readonly record struct Candidate(string[] Forms, double Number);

    /// <summary>Tests one condition.</summary>
    public static bool Test(Declaration descriptor, Condition condition)
    {
        string? operand = condition.OperandInUse;
        // "Parent: TagSet": with a rule that applies to each object of one type, the descriptor the object is in; with
        // any other rule, the descriptor itself, so the same condition reads the same way in either
        if (ParentOperand(operand) is string onParent)
        {
            (descriptor, operand) = (descriptor.Parent ?? descriptor, onParent);
        }
        string op = condition.Operator ?? "";
        string value = condition.Value ?? "";

        // Tuned for speed: a title, a type or the whole text is one text, never a number, and most conditions read one of
        // them: it is tested as it is, with nothing made for it. Keep it that way when tidying.
        if (condition.VariableValue is null && OneTextOf(descriptor, operand) is string one)
        {
            if (NumberTests.ContainsKey(op)) return false;
            bool isNegated = Negations.TryGetValue(op, out string? opposite);
            return TextTests.TryGetValue(isNegated ? opposite! : op, out var test) && test(one, value) != isNegated;
        }

        List<Candidate> candidates = CandidatesFor(descriptor, operand, condition.VariableValue);

        if (NumberTests.TryGetValue(op, out var numberTest))
        {
            double wanted = NumberText.ParseTyped(value);
            if (double.IsNaN(wanted)) return false;
            return candidates.Any(c => !double.IsNaN(c.Number) && numberTest(c.Number, wanted));
        }

        bool negated = Negations.TryGetValue(op, out string? positive);
        if (!TextTests.TryGetValue(negated ? positive! : op, out var textTest)) return false;
        bool any = candidates.Any(c => c.Forms.Any(t => textTest(t, value)));
        return negated ? !any : any;
    }

    /// <summary>The descriptor's whole text, its title or its type, for an operand that is one of those; null for any other.</summary>
    private static string? OneTextOf(Declaration descriptor, string? operand)
    {
        if (operand == DescriptorTitle) return descriptor.Name;
        if (operand == DescriptorType) return descriptor.TypeName;
        if (operand != EntireDescriptor) return null;
        // The text is kept on the descriptor until a rule changes it, so several rules testing it write it out once.
        string? text = descriptor.IsStandIn ? null : descriptor.CachedConditionText;
        if (text is null)
        {
            text = CanonicalWriter.Write(descriptor);
            if (!descriptor.IsStandIn) descriptor.CachedConditionText = text;
        }
        return text;
    }

    private static List<Candidate> CandidatesFor(Declaration descriptor, string? operand, string? variableValue = null)
    {
        // "{Name}": the variable's value, the same for every descriptor
        if (variableValue is not null) return [new Candidate([variableValue], NumberText.ParseTyped(variableValue))];
        if (OneTextOf(descriptor, operand) is string one) return [new Candidate([one], double.NaN)];

        var values = new List<NdfValue>();
        // "Outer > Inner" or "> A > B": the last part found only along the path, as an action's target path finds it
        (string[] above, bool anchored, string last) = PathOf(operand ?? "");
        Match index = IndexedOperand().Match(last);
        if (index.Success)
        {
            // Name[LastIndex], Name[FirstIndex], Name[2], Name[LastIndex-1]: one item of a list, counted as the list actions count.
            var lists = new List<NdfValue>();
            CollectAlong(descriptor.Value, above, anchored, index.Groups[1].Value, lists);
            foreach (var found in lists)
            {
                if (found is not ListValue list) continue;
                int length = list.Items.Count;
                string which = index.Groups[2].Value.ToLowerInvariant();
                double i = which == "lastindex" ? length - 1 : which == "firstindex" ? 0 : double.Parse(which, System.Globalization.CultureInfo.InvariantCulture);
                if (index.Groups[3].Success) i += double.Parse(Regex.Replace(index.Groups[3].Value, @"\s+", ""), System.Globalization.CultureInfo.InvariantCulture);
                if (i >= 0 && i < length) values.Add(list.Items[(int)i]);
            }
        }
        else
        {
            CollectAlong(descriptor.Value, above, anchored, last, values);
        }

        return values.Select(v =>
        {
            string text = v.IsPrimitive ? CanonicalWriter.PrimitiveText(v) : CanonicalWriter.Write(v);
            // A quoted text matches with or without its quotes.
            string[] forms = v is ScalarValue { Kind: ScalarKind.String } ? [text, text[1..^1]] : [text];
            double number = v.IsPrimitive && NumberText.IsPlainNumber(text) ? JsNumber.ParsePlain(text) : double.NaN;
            return new Candidate(forms, number);
        }).ToList();
    }

    /// <summary>Splits a comma-separated list typed into a condition, leaving out empty parts.</summary>
    /// <remarks>
    /// Tuned for speed: the last few lists are kept, as a rule tests the same one on every descriptor of a file. Keep it
    /// that way when tidying.
    /// </remarks>
    private static List<string> SplitList(string text)
    {
        (string Text, List<string> Parts)[] last = lastLists ??= new (string, List<string>)[4];
        foreach (var (kept, its) in last)
            if (ReferenceEquals(kept, text)) return its;
        List<string> parts = text.Split(',').Select(JsText.Trim).Where(p => p != "").ToList();
        last[nextList] = (text, parts);
        nextList = (nextList + 1) % last.Length;
        return parts;
    }

    [ThreadStatic] private static (string Text, List<string> Parts)[]? lastLists;
    [ThreadStatic] private static int nextList;

    private static readonly Dictionary<string, Func<string, string, bool>> TextTests = new()
    {
        ["Starts With"] = (t, v) => t.StartsWith(v, StringComparison.Ordinal),
        ["Ends With"] = (t, v) => t.EndsWith(v, StringComparison.Ordinal),
        ["Contains"] = (t, v) => t.Contains(v, StringComparison.Ordinal),
        ["Is Equal To"] = (t, v) => t == v,
        ["Contains Any Of"] = (t, v) => SplitList(v).Any(p => t.Contains(p, StringComparison.Ordinal)),
        ["Contains All Of"] = (t, v) =>
        {
            var parts = SplitList(v);
            return parts.Count > 0 && parts.All(p => t.Contains(p, StringComparison.Ordinal));
        },
    };

    /// <summary>The operators that are the opposite of a text test.</summary>
    private static readonly Dictionary<string, string> Negations = new()
    {
        ["Does Not Contain"] = "Contains",
        ["Is Not Equal To"] = "Is Equal To",
    };

    private static readonly Dictionary<string, Func<double, double, bool>> NumberTests = new()
    {
        ["Is Less Than"] = (a, b) => a < b,
        ["Is Less Than Or Equal To"] = (a, b) => a <= b,
        ["Is Greater Than"] = (a, b) => a > b,
        ["Is Greater Than Or Equal To"] = (a, b) => a >= b,
    };

    /// <summary>True when the operator compares numbers.</summary>
    public static bool IsNumberTest(string? op) => op is not null && NumberTests.ContainsKey(op);

    // JavaScript: /^(.*\S)\s*\[\s*(lastindex|firstindex|\d+)\s*([+-]\s*\d+)?\s*\]$/i  (its "." stops at line breaks)
    [GeneratedRegex(@"\A([^\n\r\u2028\u2029]*\S)\s*\[\s*(lastindex|firstindex|[0-9]+)\s*([+-]\s*[0-9]+)?\s*\]\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IndexedOperand();
}
