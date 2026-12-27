using System.Text.Json.Nodes;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Files;

/// <summary>
/// The Armory's rules that stay empty in the mod until an export makes what they write (<see cref="MakeAtExport"/>): the
/// Mods tab shows them with it, made now, so no change of the Armory's is written that its rules do not show.
/// </summary>
public sealed partial class FileRunner
{
    /// <summary>Whether a rule is one the export makes: a generated division's units, a generated battlegroup's deck or cards, or what the buttons of abilities on order need.</summary>
    internal static bool IsMadeAtExport(JsonNode? rule) => GeneratedUnitLists.IsGeneratedListRule(rule) || IsTextMadeAtExport(rule);

    /// <summary>
    /// Whether a rule's whole text is made by the export, short enough to be kept in the mod: all but the generated
    /// divisions' lists, which take some 20 MB each.
    /// </summary>
    internal static bool IsTextMadeAtExport(JsonNode? rule) => GeneratedBattlegroups.IsGeneratedBattlegroupRule(rule) || OnOrder.IsMadeAtExport(rule);

    /// <summary>
    /// Copies of some of a mod's Armory rules with what the export would write in them now; the rules themselves stay as
    /// they are. Called on the app's own thread, which gathers what they are made from; they are made in the background.
    /// </summary>
    /// <param name="mod">The mod; its rules alone are made, as another mod's may share its order panel at export.</param>
    /// <param name="wanted">The rules, among <see cref="ArmoryPresets.RulesOf"/>.</param>
    /// <returns>The copies, by their rule, and why the export could not make them; null when it can.</returns>
    internal async Task<(IReadOnlyDictionary<JsonNode, JsonObject> Made, string? Cannot)> MadeNow(Mod mod, IReadOnlyCollection<JsonNode> wanted)
    {
        HashSet<string> files = DivisionChangeRules.FilesOf(wanted);
        var copies = new Dictionary<JsonNode, JsonObject>(ReferenceEqualityComparer.Instance);
        var rules = new JsonArray();
        foreach (JsonNode? rule in ArmoryPresets.RulesOf(mod))
        {
            if (rule is null) continue;
            bool isWanted = wanted.Contains(rule, ReferenceEqualityComparer.Instance);
            // with the others on its file, as at export (an ability's button is in its own rule), but no other division's list
            if (!isWanted && (GeneratedUnitLists.IsGeneratedListRule(rule) || (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] is not string file || !files.Contains(file))) continue;
            var copy = (JsonObject)rule.DeepClone();
            // one switched off is shown with what it would write
            copy["Enabled"] = true;
            rules.Add(copy);
            if (isWanted) copies[rule] = copy;
        }
        List<ModRules> stack = [new ModRules(mod, [], rules)];
        List<ModToRun> mods = ModsToRun();
        if (!mods.Any(run => ReferenceEquals(run.Mod, mod))) mods.Add(new ModToRun(mod));
        List<Data.FileList.FileEntry> sameGame = [.. model.Entries.Where(entry => entry.Game == mod.Game)];
        List<GeneratedListsMaker.Input>? generated = HasGeneratedRules(stack) ? GeneratedListsMaker.InputsFrom(sameGame, mod.Game, mods) ?? [] : null;
        OrderInputs? order = OrderInputsFor(stack, sameGame, mods);
        string? cannot = await Task.Run(() => MakeAtExport(stack, generated, order, keep: false));
        foreach ((JsonNode rule, JsonObject copy) in copies) copy["Enabled"] = rule["Enabled"]?.DeepClone();
        return (copies, cannot);
    }

    /// <summary>
    /// The texts the export would write into the rules that go with one made editable, by their rule, so that they are
    /// there to be edited; none when it needs none, or they cannot be made now. Their rules are still filled in at export
    /// then, as long as they are empty.
    /// </summary>
    internal async Task<IReadOnlyDictionary<JsonNode, string>> TextsMadeWith(Mod mod, JsonNode rule)
    {
        JsonNode? armory = rule[DivisionChangeRules.ArmoryKey];
        bool isHeading = (string?)rule["Kind"] == "Group";
        List<JsonNode> wanted = [.. ArmoryPresets.RulesOf(mod).OfType<JsonNode>().Where(each => ArmoryPresets.IsLocked(each) && IsTextMadeAtExport(each)
            // a group heading stands for the rules under it; a division's battlegroup goes with it
            && (isHeading || ((string?)each[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == (string?)armory?[DivisionChangeRules.DivisionKey]
                && (GeneratedBattlegroups.IsGeneratedBattlegroupRule(each) || (string?)each[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == (string?)armory?[DivisionChangeRules.ChangeKey]))))];
        var texts = new Dictionary<JsonNode, string>(ReferenceEqualityComparer.Instance);
        if (wanted.Count == 0) return texts;
        (IReadOnlyDictionary<JsonNode, JsonObject> made, string? cannot) = await MadeNow(mod, wanted);
        if (cannot is null)
            foreach ((JsonNode each, JsonObject copy) in made)
                if (JsonValues.AsText(copy["Params"]?["Text"]) is { Length: > 0 } text) texts[each] = text;
        return texts;
    }
}
