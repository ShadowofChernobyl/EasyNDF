using System.Text.Json.Nodes;
using EasyNdf.App.Controls;
using EasyNdf.Data;

namespace EasyNdf.App.Rules;

/// <summary>
/// Rules and rule sets dragged to a new place on the Mods tab (<see cref="ListDrag"/>). A rule dropped on a group's rule
/// joins that group; on a rule in no group, or above a heading, it is in no group; below a heading, it is the group's
/// first. A heading dragged moves its whole box, which never goes into another. Every other rule keeps its group.
/// </summary>
public sealed partial class RulesModel
{
    /// <summary>
    /// Rules dropped: the one dragged, alone (the only line highlighted while dragging); or a group's whole box when a
    /// heading is dragged. <paramref name="target"/> is the rule dropped on, -1 for the empty part under the list.
    /// </summary>
    public void DropRules(int dragged, int target, DropSpot spot)
    {
        JsonArray rules = Rules;
        if (dragged < 0 || dragged >= rules.Count || target >= rules.Count) return;
        int[] head = GroupHeadOf(rules);
        // each rule's group as it is, by the heading's node, so each can be kept where it goes
        var groupOf = new Dictionary<JsonNode, JsonNode?>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < rules.Count; i++)
            if (rules[i] is JsonNode rule && !IsHeading(rule)) groupOf[rule] = head[i] >= 0 ? rules[head[i]] : null;

        List<int> moving;
        if (IsHeading(rules[dragged]))
        {
            moving = [dragged, .. Enumerable.Range(0, rules.Count).Where(i => head[i] == dragged)];
            // a box never goes into itself, nor into another box: it lands before or after the target's whole box
            if (target >= 0 && moving.Contains(target)) return;
            if (target >= 0 && !IsHeading(rules[target]) && head[target] >= 0) target = spot == DropSpot.Before ? head[target] : LastOfBox(head, head[target]);
            else if (target >= 0 && IsHeading(rules[target]) && spot == DropSpot.After) target = LastOfBox(head, target);
        }
        else
        {
            moving = [dragged];
            if (target >= 0 && moving.Contains(target)) return;
        }
        if (RefusedForLocked(moving.Concat(target >= 0 ? [target] : []))) return;

        // where the dragged rules belong: a group's rule's group; none for a rule in no group, above a heading or at the
        // end; below a heading, its group (after its last rule when it is folded)
        JsonNode? targetNode = target >= 0 ? rules[target] : null;
        JsonNode? joins = null;
        bool after = spot == DropSpot.After || target < 0;
        if (targetNode is not null && !IsHeading(rules[dragged]))
        {
            if (IsHeading(targetNode))
            {
                if (after)
                {
                    joins = targetNode;
                    // among rules a search found, a heading shows open though it is kept folded
                    if (RulesFound() is null && JsonValues.IsTruthy(targetNode["Collapsed"])) targetNode = rules[LastOfBox(head, target)];
                }
            }
            else joins = groupOf.GetValueOrDefault(targetNode);
        }

        List<JsonNode?> taken = [.. moving.Select(i => rules[i])];
        List<JsonNode?> order = [.. rules.Where(rule => !taken.Contains(rule))];
        int at = targetNode is null ? order.Count : order.IndexOf(targetNode) + (after ? 1 : 0);
        order.InsertRange(at, taken);
        if (!IsHeading(rules[dragged])) foreach (JsonNode? rule in taken) if (rule is not null) groupOf[rule] = joins;

        for (int i = 0; i < order.Count; i++) rules[i] = null;
        for (int i = 0; i < order.Count; i++) rules[i] = order[i];
        // every rule keeps the group worked out above: in a group, unmarked; in none, marked (TidyGroupEnds then takes
        // the mark off those above every heading)
        foreach (JsonNode? rule in order)
            if (rule is JsonObject each && !IsHeading(each))
            {
                if (groupOf.GetValueOrDefault(each) is null) each[OutOfGroupKey] = true;
                else each.Remove(OutOfGroupKey);
            }

        selectedRules.Clear();
        foreach (JsonNode? rule in taken) selectedRules.Add(order.IndexOf(rule));
        CurrentRule = order.IndexOf(taken[0]);
        ruleAnchor = CurrentRule;
        Reveal(CurrentRule);
        SaveRules();
    }

    /// <summary>The place of a group's last rule, or of its heading when it has none.</summary>
    private static int LastOfBox(int[] head, int heading)
    {
        int last = heading;
        for (int i = heading + 1; i < head.Length && head[i] == heading; i++) last = i;
        return last;
    }

    /// <summary>
    /// A rule set dropped (the one dragged, alone), where the list showed it: on a group's rule set, it joins that group
    /// beside it; below a heading, it is the group's first; above a heading, the last of the box above it (or of the rule
    /// sets in no group, above the first box); on a rule set in no group, it is in no group; under the list, the last of
    /// the last box. Rule sets in no group are listed, and run, before every group, so they can be nowhere else.
    /// </summary>
    public void DropPresets(ModPreset dragged, ModPreset? target, string? targetHeading, DropSpot spot)
    {
        if (ReferenceEquals(dragged, target)) return;
        HashSet<string> groups = [.. OpenMod.PresetGroups.Select(each => each.Name)];
        string? GroupOf(ModPreset preset) => preset.Group is string name && groups.Contains(name) ? name : null;
        List<ModPreset> moving = [dragged];
        if (target is not null && moving.Contains(target)) return;
        List<string> order = [.. OpenMod.PresetGroups.Select(each => each.Name)];
        string? joins;
        bool asFirst = false;
        if (target is not null) joins = GroupOf(target);
        else if (targetHeading is not null && spot == DropSpot.After) (joins, asFirst) = (targetHeading, true);
        else if (targetHeading is not null) joins = order.IndexOf(targetHeading) is int at0 and > 0 ? order[at0 - 1] : null;
        else joins = order.Count > 0 ? order[^1] : null;
        foreach (ModPreset preset in moving) OpenMod.Presets.Remove(preset);
        List<ModPreset> section = [.. Presets.Where(preset => GroupOf(preset) == joins)];
        int at;
        if (target is not null) at = OpenMod.Presets.IndexOf(target) + (spot == DropSpot.After ? 1 : 0);
        else if (section.Count == 0) at = OpenMod.Presets.Count(preset => !preset.IsArmoryPreset);
        else at = asFirst ? OpenMod.Presets.IndexOf(section[0]) : OpenMod.Presets.IndexOf(section[^1]) + 1;
        foreach (ModPreset preset in moving) preset.Group = joins;
        OpenMod.Presets.InsertRange(Math.Clamp(at, 0, OpenMod.Presets.Count), moving);
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>A group of rule sets dropped: its box moves above or below another group's box (or first, dropped on a rule set in no group).</summary>
    public void DropPresetGroup(string dragged, string? targetGroup, DropSpot spot)
    {
        if (dragged == targetGroup) return;
        int from = OpenMod.PresetGroups.FindIndex(group => group.Name == dragged);
        if (from < 0) return;
        PresetGroup moved = OpenMod.PresetGroups[from];
        OpenMod.PresetGroups.RemoveAt(from);
        int to = targetGroup is null ? 0 : OpenMod.PresetGroups.FindIndex(group => group.Name == targetGroup) + (spot == DropSpot.After ? 1 : 0);
        OpenMod.PresetGroups.Insert(Math.Clamp(to, 0, OpenMod.PresetGroups.Count), moved);
        Data.Save(OpenMod);
        Refresh();
    }
}
