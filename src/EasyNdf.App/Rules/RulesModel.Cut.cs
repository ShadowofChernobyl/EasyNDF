using System.Text.Json.Nodes;
using EasyNdf.Data;
using EasyNdf.App.Text;

namespace EasyNdf.App.Rules;

/// <summary>
/// Cut, as Windows Explorer cuts files: the rules or rule sets cut stay where they are, faded, and still run, until a
/// paste moves them there. Escape, or another Cut or Copy, leaves them where they were. A paste of anything else (the
/// clipboard changed since) is an ordinary paste. Moving is one step for Undo: the paste and the removal are made in
/// one go.
/// </summary>
public sealed partial class RulesModel
{
    /// <summary>The rules cut, by reference, and the rule set and mod they are in; empty while none is cut.</summary>
    private readonly HashSet<JsonNode> cutRules = new(ReferenceEqualityComparer.Instance);
    private ModPreset? cutRulesFrom;
    private Mod? cutRulesMod;

    /// <summary>The rule sets cut, and their mod; empty while none is cut.</summary>
    private readonly List<ModPreset> cutPresets = [];
    private Mod? cutPresetsMod;

    /// <summary>What the cut put on the clipboard: a paste of this text moves what was cut.</summary>
    private string? cutText;

    /// <summary>Whether rules or rule sets are cut and waiting for a paste.</summary>
    public bool HasCut => cutText is not null && (cutRulesMod ?? cutPresetsMod) is Mod mod && Data.Mods.Contains(mod)
        && (cutRulesFrom is null || mod.Presets.Contains(cutRulesFrom));

    /// <summary>The rule set the rules cut are in; null when none are. Its rules are held by reference, so it is not put away meanwhile.</summary>
    public ModPreset? CutRulesFrom => HasCut ? cutRulesFrom : null;

    /// <summary>Whether a rule is cut, so its line is drawn faded.</summary>
    public bool IsCut(JsonNode? rule) => rule is not null && cutRules.Contains(rule);

    /// <summary>Whether a rule set is cut, so its line is drawn faded.</summary>
    public bool IsCut(ModPreset preset) => cutPresets.Contains(preset);

    /// <summary>The selected rules are cut: they fade, and a paste of <paramref name="clipboardText"/> moves them.</summary>
    public void CutSelectedRules(string clipboardText)
    {
        ForgetCut();
        if (OpenPreset is null) return;
        foreach (int place in SelectedRules) if (Rules[place] is JsonNode rule) cutRules.Add(rule);
        if (cutRules.Count == 0) return;
        (cutRulesFrom, cutRulesMod, cutText) = (OpenPreset, OpenMod, clipboardText);
        Say(Texts.Get("Rules.CutFaded", ("what", CountRules(cutRules.Count))));
        Refresh();
    }

    /// <summary>The selected rule sets are cut: they fade, and a paste of <paramref name="clipboardText"/> in another mod moves them.</summary>
    public void CutSelectedPresets(string clipboardText)
    {
        ForgetCut();
        cutPresets.AddRange(SelectedPresets.Where(preset => !preset.IsArmoryPreset));
        if (cutPresets.Count == 0) return;
        (cutPresetsMod, cutText) = (OpenMod, clipboardText);
        Say(Texts.Get("Rules.CutFaded", ("what", Count(cutPresets.Count))));
        Refresh();
    }

    /// <summary>Escape: what was cut stays where it is, no longer faded. False when nothing was cut.</summary>
    public bool CancelCut()
    {
        if (!HasCut) return false;
        ForgetCut();
        Say(Texts.Get("Rules.CutCancelled"));
        Refresh();
        return true;
    }

    /// <summary>Forgets a cut without a word (a new Cut or Copy, or a move made).</summary>
    public void ForgetCut()
    {
        bool had = cutText is not null;
        cutRules.Clear();
        cutPresets.Clear();
        (cutRulesFrom, cutRulesMod, cutPresetsMod, cutText) = (null, null, null, null);
        if (had) Refresh();
    }

    /// <summary>
    /// A paste: when the text is what a cut put on the clipboard, what was cut moves here (pasted, then taken from where
    /// it was); otherwise an ordinary paste. Returns whether rule sets were added, as <see cref="PasteText"/> does.
    /// </summary>
    public bool PasteOrMove(string text)
    {
        // Undo puts copies in place of the mods: what was cut is then no longer faded, nor cut, and a paste is an ordinary one
        if (!HasCut) ForgetCut();
        // (while a rule is open nothing moves, which PasteText says)
        if (!HasCut || text != cutText || IsEditingRule) return PasteText(text);
        if (cutPresets.Count > 0) return MoveCutPresets(text);
        return MoveCutRules(text);
    }

    /// <summary>Rules as Copy puts them on the clipboard: each marked as a rule.</summary>
    public static string TextOf(IEnumerable<JsonNode?> rules)
    {
        var list = new JsonArray();
        foreach (JsonNode? each in rules)
        {
            var rule = (JsonObject)each!.DeepClone();
            rule["DataTypeToString"] = "Rule";
            list.Add(rule);
        }
        return list.ToJsonString();
    }

    /// <summary>Rule sets as Copy puts them on the clipboard: as a mod file writes them, with every condition and action named, each marked as a rule set.</summary>
    public static string TextOf(Mod mod, IEnumerable<ModPreset> ruleSets)
    {
        var asMod = new Mod { Name = mod.Name, Presets = [.. ruleSets] };
        var presets = (JsonArray)JsonNode.Parse(ModFiles.ExportText(asMod))!["Presets"]!;
        foreach (JsonNode? preset in presets) preset!["DataTypeToString"] = "Preset";
        return presets.ToJsonString();
    }

    private bool MoveCutRules(string text)
    {
        // a mod with no rule sets gets one made by the paste: the rules move there too (they were only copied)
        List<JsonNode> moving = [.. cutRules];
        ModPreset from = cutRulesFrom!;
        Mod fromMod = cutRulesMod!;
        int count = moving.Count;
        // they move as they are now, not as they were when they were cut: a change made since was lost
        if (moving.All(rule => IndexOf(from.Rules, rule) >= 0)) text = TextOf(from.Rules.Where(IsCut));
        // a rule set made for them is named in the one message, as a paste names it
        string madeNote = OpenPreset is null && NeedsPresetForNewRules ? " " + MadePresetNoteForOpen() : "";
        (bool presetsAdded, var said) = PasteQuietly(text);
        // the pasted copies, to select them again once the originals are gone from the same list
        List<JsonNode?> pasted = [.. SelectedRules.Select(place => Rules[place])];
        // nothing pasted (no rule set to paste into): what was cut stays where it was, still cut
        if (OpenPreset is null || pasted.Count == 0)
        {
            if (said is var (message, kind)) Say(message, kind);
            return presetsAdded;
        }
        foreach (JsonNode rule in moving)
        {
            int at = IndexOf(from.Rules, rule);
            if (at >= 0) from.Rules.RemoveAt(at);
        }
        ForgetCut();
        if (!ReferenceEquals(fromMod, OpenMod)) Data.Save(fromMod);
        selectedRules.Clear();
        foreach (JsonNode? rule in pasted) if (IndexOf(Rules, rule) is int place and >= 0) selectedRules.Add(place);
        if (selectedRules.Count > 0) CurrentRule = ruleAnchor = selectedRules.Max();
        SaveRules();
        Say(Texts.Get("Rules.Moved", ("what", CountRules(count))) + madeNote);
        return presetsAdded;
    }

    private bool MoveCutPresets(string text)
    {
        if (ReferenceEquals(cutPresetsMod, OpenMod))
        {
            // pasting rule sets into their own mod would only copy them: they stay cut for a paste in another mod
            Say(Texts.Get("Rules.CutSameMod", ("mod", OpenMod.Name)), NoticeKind.Caution);
            return false;
        }
        List<ModPreset> moving = [.. cutPresets];
        Mod fromMod = cutPresetsMod!;
        if (moving.All(fromMod.Presets.Contains)) text = TextOf(fromMod, moving);
        (bool presetsAdded, _) = PasteQuietly(text);
        foreach (ModPreset preset in moving) fromMod.Presets.Remove(preset);
        ForgetCut();
        Data.Save(fromMod);
        Say(Texts.Get("Rules.MovedPresets", ("what", Count(moving.Count)), ("from", fromMod.Name), ("mod", OpenMod.Name)));
        return presetsAdded;
    }

    /// <summary>A rule's place in a list, by reference (rules equal in content are different rules).</summary>
    private static int IndexOf(JsonArray rules, JsonNode? rule)
    {
        for (int i = 0; i < rules.Count; i++) if (ReferenceEquals(rules[i], rule)) return i;
        return -1;
    }
}
