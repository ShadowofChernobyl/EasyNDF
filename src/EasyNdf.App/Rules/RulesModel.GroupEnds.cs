using System.Text.Json.Nodes;
using EasyNdf.Data;

namespace EasyNdf.App.Rules;

/// <summary>
/// Where a group of rules ends. A group is drawn as a box: its heading, then its rules. A rule below the box is in no
/// group, and is marked "OutOfGroup" (the engine ends the group above it there); a rule list made before groups had an
/// end has no such mark, and each group runs on to the next heading, as it always did.
/// </summary>
public sealed partial class RulesModel
{
    /// <summary>The key a rule below a group's box is marked with.</summary>
    public const string OutOfGroupKey = "OutOfGroup";

    private static bool IsHeading(JsonNode? rule) => (string?)rule?["Kind"] == "Group";

    private static bool IsMarkedOut(JsonNode? rule) => JsonValues.IsTruthy(rule?["OutOfGroup"]);

    /// <summary>
    /// The heading each rule is under, by place: the heading's own place for a group's rule, -1 for a rule in no group
    /// and for a heading. A rule marked out of its group ends the group above it, for it and every rule after it until
    /// the next heading.
    /// </summary>
    public static int[] GroupHeadOf(JsonArray rules)
    {
        var head = new int[rules.Count];
        int current = -1;
        for (int i = 0; i < rules.Count; i++)
        {
            if (IsHeading(rules[i])) { current = i; head[i] = -1; continue; }
            if (IsMarkedOut(rules[i])) current = -1;
            head[i] = current;
        }
        return head;
    }

    /// <summary>
    /// Marks every rule below a group's box, and only those, so a rule moved, added or deleted leaves each box as it
    /// shows: a rule in no group after a box stays out of it, whatever moves above it.
    /// </summary>
    private void TidyGroupEnds()
    {
        JsonArray rules = Rules;
        int[] head = GroupHeadOf(rules);
        bool headingAbove = false;
        for (int i = 0; i < rules.Count; i++)
        {
            if (rules[i] is not JsonObject rule) continue;
            if (IsHeading(rule)) { headingAbove = true; rule.Remove(OutOfGroupKey); continue; }
            bool isOut = head[i] < 0 && headingAbove;
            if (isOut) rule[OutOfGroupKey] = true;
            else rule.Remove(OutOfGroupKey);
        }
    }

    /// <summary>
    /// One selected rule moved a step: at its box's edge it crosses the edge instead of passing a rule. Down from a box's
    /// last rule takes it out of the box; up from just below a box puts it in as the box's last rule. Moving down onto
    /// a heading makes it the group's first rule; up past its own heading takes it out, above the box. Returns the place
    /// it is at after, or -1 when it was not at an edge (it then moves as any rule does).
    /// </summary>
    private int CrossGroupEdge(int place, int direction, int[] head)
    {
        JsonArray rules = Rules;
        if (rules[place] is not JsonObject rule) return -1;
        bool inGroup = head[place] >= 0;
        if (direction > 0)
        {
            bool lastOfBox = inGroup && (place + 1 >= rules.Count || head[place + 1] != head[place]);
            if (lastOfBox)
            {
                rule[OutOfGroupKey] = true;
                return place;
            }
            if (!inGroup && place + 1 < rules.Count && IsHeading(rules[place + 1]))
            {
                Swap(place, place + 1);
                rule.Remove(OutOfGroupKey);
                return place + 1;
            }
            return -1;
        }
        if (place == 0) return -1;
        if (inGroup && head[place] == place - 1)
        {
            Swap(place, place - 1);
            rule[OutOfGroupKey] = true;
            return place - 1;
        }
        if (!inGroup && (IsHeading(rules[place - 1]) || head[place - 1] >= 0))
        {
            rule.Remove(OutOfGroupKey);
            return place;
        }
        return -1;
    }

    /// <summary>
    /// The list as its parts: each group's box (its heading and its rules), and each rule in no group on its own, from
    /// the top; each as the place of its first and last line.
    /// </summary>
    private List<(int Start, int End)> ListParts()
    {
        int[] head = GroupHeadOf(Rules);
        var parts = new List<(int Start, int End)>();
        for (int place = 0; place < Rules.Count; place++)
        {
            int end = place;
            if (IsHeading(Rules[place])) while (end + 1 < Rules.Count && head[end + 1] == place) end++;
            parts.Add((place, end));
            place = end;
        }
        return parts;
    }
}
