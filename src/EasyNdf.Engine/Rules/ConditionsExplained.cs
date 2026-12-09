using EasyNdf.Engine.Ndf;

namespace EasyNdf.Engine.Rules;

public static partial class Conditions
{
    /// <summary>
    /// Why a descriptor passes the conditions or not, for the Export log: the gate, then the conditions that decided it,
    /// each with ✓ or ✗, under the value they read ("Any: Descriptor Title (is Ammo_DCA_1): ✓ Starts With "Ammo_DCA"").
    /// Passed: with All, every condition; with Any, those that matched and those that must be true. Not passed: those
    /// that did not match (with Any and a must-be-true one failing, only those). Asked for only while the log is kept: it
    /// tests the conditions again, and reads their values out.
    /// </summary>
    public static string Explain(Declaration descriptor, List<Condition> conditions, bool gateIsAll, bool whenNoConditions)
    {
        if (conditions.Count == 0) return whenNoConditions ? "no conditions" : "no conditions, gate Any: matches nothing";
        var tested = conditions.Select(condition => (Condition: condition, Passed: Test(descriptor, condition))).ToList();
        bool passed = Pass(descriptor, conditions, gateIsAll, whenNoConditions);
        bool anyMust = !gateIsAll && conditions.Any(condition => condition.MustBeTrue);
        IEnumerable<(Condition Condition, bool Passed)> shown = passed
            ? gateIsAll ? tested : tested.Where(each => each.Passed || each.Condition.MustBeTrue)
            : anyMust && tested.Any(each => each.Condition.MustBeTrue && !each.Passed)
                ? tested.Where(each => each.Condition.MustBeTrue && !each.Passed)
                : tested.Where(each => !each.Passed);
        string gate = gateIsAll ? "All" : "Any";
        // conditions reading the same value are written under it once
        var parts = shown.GroupBy(each => each.Condition.OperandInUse ?? "").Select(byOperand =>
            byOperand.Key + Found(descriptor, byOperand.First().Condition) + ": " + string.Join(", ", byOperand.Select(each =>
                (each.Passed ? "✓ " : "✗ ") + $"{each.Condition.Operator} \"{each.Condition.Value}\"" + (anyMust && each.Condition.MustBeTrue ? " (must)" : ""))));
        return gate + ": " + string.Join("; ", parts);
    }

    /// <summary>The values the condition read, as " (is 3)" or " (not found)"; nothing for the whole descriptor's text.</summary>
    private static string Found(Declaration descriptor, Condition condition)
    {
        string? operand = condition.OperandInUse;
        if (ParentOperand(operand) is string onParent) (descriptor, operand) = (descriptor.Parent ?? descriptor, onParent);
        // the whole text is too long to show; the descriptor's own title starts the log's line already
        if (operand == EntireDescriptor || (operand == DescriptorTitle && condition.OperandInUse == DescriptorTitle)) return "";
        List<Candidate> candidates = CandidatesFor(descriptor, operand, condition.VariableValue);
        if (candidates.Count == 0) return " (not found)";
        IEnumerable<string> shown = candidates.Take(3).Select(candidate => Short(candidate.Forms.FirstOrDefault() ?? ""));
        return " (is " + string.Join(", ", shown) + (candidates.Count > 3 ? $", and {candidates.Count - 3} more" : "") + ")";
    }

    private static string Short(string value)
    {
        string one = string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()));
        return one.Length > 60 ? one[..57] + "..." : one;
    }
}
