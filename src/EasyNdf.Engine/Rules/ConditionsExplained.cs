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
    /// <param name="kept">The answers already given for the rule; null to keep none.</param>
    internal static string Explain(Declaration descriptor, List<Condition> conditions, bool gateIsAll, bool whenNoConditions, KeptAnswers? kept = null)
    {
        if (conditions.Count == 0) return whenNoConditions ? "no conditions" : "no conditions, gate Any: matches nothing";
        var tested = conditions.Select(condition => (Condition: condition, Passed: Test(descriptor, condition))).ToList();
        string? answer = kept?.For(conditions, gateIsAll, tested);
        if (answer is not null) return answer;
        answer = Explain(descriptor, conditions, gateIsAll, tested);
        kept?.Keep(tested, answer);
        return answer;
    }

    /// <summary>
    /// The answers given for one rule's conditions, by which of them passed. Tuned for speed and memory: a large mod's
    /// rules look at millions of items, most turned away by their title in the same words, and each had its own copy of
    /// them (gigabytes). Only for conditions whose answer names no value of the item. Keep it that way when tidying.
    /// </summary>
    internal sealed class KeptAnswers
    {
        private (string? Operand, string? Operator, string? Value, bool MustBeTrue, string? Variable)[] rule = [];
        private bool gateIsAll, canKeep;
        private readonly Dictionary<string, string> byPassed = new(StringComparer.Ordinal);

        /// <summary>The answer given before; null for none.</summary>
        public string? For(List<Condition> conditions, bool gate, List<(Condition Condition, bool Passed)> tested)
        {
            if (!IsSame(conditions, gate))
            {
                rule = [.. conditions.Select(each => (each.OperandInUse, each.Operator, each.Value, each.MustBeTrue, each.VariableValue))];
                gateIsAll = gate;
                canKeep = conditions.All(each => each.OperandInUse is EntireDescriptor or DescriptorTitle);
                byPassed.Clear();
            }
            return canKeep ? byPassed.GetValueOrDefault(Key(tested)) : null;
        }

        public void Keep(List<(Condition Condition, bool Passed)> tested, string answer)
        {
            if (canKeep) byPassed[Key(tested)] = answer;
        }

        private bool IsSame(List<Condition> conditions, bool gate)
        {
            if (gate != gateIsAll || conditions.Count != rule.Length) return false;
            for (int at = 0; at < rule.Length; at++)
            {
                Condition now = conditions[at];
                if (rule[at] != (now.OperandInUse, now.Operator, now.Value, now.MustBeTrue, now.VariableValue)) return false;
            }
            return true;
        }

        private static string Key(List<(Condition Condition, bool Passed)> tested) => string.Create(tested.Count, tested, (key, each) =>
        {
            for (int at = 0; at < key.Length; at++) key[at] = each[at].Passed ? '1' : '0';
        });
    }

    private static string Explain(Declaration descriptor, List<Condition> conditions, bool gateIsAll, List<(Condition Condition, bool Passed)> tested)
    {
        // as Pass answers, from the tests just made
        bool passed = gateIsAll ? tested.TrueForAll(each => each.Passed)
            : tested.TrueForAll(each => each.Passed || !each.Condition.MustBeTrue)
                && (tested.TrueForAll(each => each.Condition.MustBeTrue) || tested.Exists(each => each.Passed && !each.Condition.MustBeTrue));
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
