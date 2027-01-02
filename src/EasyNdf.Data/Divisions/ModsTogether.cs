using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// Makes the Armory rules of several mods that run on one file fit together. Each mod's rules are made without knowing
/// the others', so two mods with one specialty, nation or picture of the same name (a mod and its duplicate) both added
/// it to the game's list, and generation stopped with "Duplicated key"; and two mods each giving a unit its first
/// ability gave it two abilities modules. The later mod's entry now takes the place of the earlier one's, and the unit
/// gets one module with the abilities of both. The same goes for what stands behind the game's traits
/// (<see cref="GameTraits"/>): a unit two mods make a transport has one transport module, for what both let it carry.
/// </summary>
public static partial class ModsTogether
{
    private const string Insert = "Insert [array]", Remove = "Remove [array]", ModuleStart = "TCapaciteModuleDescriptor(DefaultSkillList = [", ModuleEnd = "])", AtTheEnd = "LastIndex: ", List = "DefaultSkillList";

    /// <summary>Changes the later mods' rules where they add what an earlier one has added. No rule is added or left out, as Details finds each by its place.</summary>
    /// <param name="rulesOfMods">Each mod's rules for the file, in the order they run; copies, as they are changed.</param>
    /// <remarks>Tuned for speed: most files have the rules of one mod, and most rules of a large mod insert nothing; both are passed over without reading more.</remarks>
    public static void Join(IReadOnlyList<JsonArray> rulesOfMods)
    {
        if (rulesOfMods.Count < 2) return;
        // the keys added to lists, and the abilities module each unit has been given, by the mods before
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var modules = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        // the other modules each unit has been given, by the unit and the module's type, as they were written
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonArray rules in rulesOfMods)
        {
            var newParts = new Dictionary<string, string>(StringComparer.Ordinal);
            var newKeys = new List<string>();
            var newModules = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (JsonNode rule in DivisionExtras.RulesThatAreOn([.. rules]))
            {
                if (rule[DivisionChangeRules.ArmoryKey] is null || rule["Actions"] is not JsonArray { Count: > 0 } actions) continue;
                for (int at = 0; at < actions.Count; at++)
                {
                    if (actions[at] is not JsonObject action || (string?)action["Operator"] is not (Insert or Remove) || (string?)action["Value"] is not string value) continue;
                    string target = (string?)action["Target"] ?? "";
                    if (target == "ModulesDescriptors" && value.Contains(ModuleStart, StringComparison.Ordinal))
                    {
                        // a copy of a unit takes this mod's module of that unit out, and puts its own in
                        bool takesOut = (string?)action["Operator"] == Remove;
                        IReadOnlyList<string> had = takesOut ? AbilitiesIn(value) : [];
                        JsonNode? next = takesOut ? actions.ElementAtOrDefault(at + 1) : action;
                        bool putsIn = next is not null && (string?)next["Operator"] == Insert && ((string?)next["Value"])?.Contains(ModuleStart, StringComparison.Ordinal) == true;
                        IReadOnlyList<string> own = putsIn ? AbilitiesIn((string)next!["Value"]!) : [];
                        IReadOnlyList<string>? before = modules.GetValueOrDefault(SourceOf(rule));
                        newModules[UnitOf(rule)] = [.. (before ?? []).Union(own)];
                        if (before is null)
                        {
                            if (takesOut && putsIn) at++;
                            continue;
                        }
                        // the unit has an earlier mod's module: its list is added to
                        actions.RemoveAt(at);
                        if (takesOut && putsIn) actions.RemoveAt(at);
                        foreach (string ability in had.Except(before).Except(own)) actions.Insert(at++, ActionLike(action, List, Remove, ability));
                        foreach (string ability in own.Except(before).Except(had)) actions.Insert(at++, ActionLike(action, List, Insert, AtTheEnd + ability));
                        at--;
                        continue;
                    }
                    // one of the game's abilities both mods add to a unit's list is in it once
                    if (target == List && (string?)action["Operator"] == Insert && value.StartsWith(AtTheEnd, StringComparison.Ordinal))
                    {
                        string ability = SourceOf(rule) + " " + value;
                        newKeys.Add(UnitOf(rule) + " " + value);
                        if (keys.Contains(ability)) actions.Insert(at++, ActionLike(action, target, Remove, value[AtTheEnd.Length..]));
                        continue;
                    }
                    if ((string?)action["Operator"] == Insert && target == "ModulesDescriptors" && Module().Match(value) is { Success: true } module)
                    {
                        string text = value[AtTheEnd.Length..], type = " " + module.Groups[1].Value;
                        newParts[UnitOf(rule) + type] = text;
                        if (!parts.TryGetValue(SourceOf(rule) + type, out string? had)) continue;
                        // the unit has an earlier mod's module: what this one says besides is put in it
                        actions.RemoveAt(at);
                        foreach ((string property, string operation, string said) in GameTraits.SaidBesides(had, text)) actions.Insert(at++, ActionLike(action, property, operation, said));
                        at--;
                        continue;
                    }
                    // a tag of the unit, or an order in its list, that an earlier mod has put there
                    if ((string?)action["Operator"] == Insert && (target == "TagSet" || value.StartsWith(AtTheEnd + "EOrderType/", StringComparison.Ordinal)))
                    {
                        bool isTag = target == "TagSet";
                        newKeys.Add((isTag ? UnitOf(rule) + " " : "") + target + " " + value);
                        if (keys.Contains((isTag ? SourceOf(rule) + " " : "") + target + " " + value)) actions.RemoveAt(at--);
                        continue;
                    }
                    if ((string?)action["Operator"] != Insert || QuotedKey().Match(value) is not { Success: true } match) continue;
                    string key = target + " > [\"" + match.Groups[1].Value + "\"]";
                    newKeys.Add(key);
                    if (keys.Contains(key)) actions.Insert(at++, ActionLike(action, key, ActionApplier.RemovePropertyOperator, ""));
                }
            }
            keys.UnionWith(newKeys);
            foreach ((string unit, IReadOnlyList<string> abilities) in newModules) modules[unit] = abilities;
            foreach ((string part, string text) in newParts) parts[part] = text;
        }
    }

    /// <summary>The unit a rule changes, or the one it makes.</summary>
    private static string UnitOf(JsonNode rule) =>
        (string?)rule["Kind"] == "Clone" ? (string?)rule["Params"]?["NewName"] ?? "" : (string?)rule["Conditions"]?[0]?["Value"] ?? "";

    /// <summary>The unit a Clone rule copies; the unit changed, for another rule.</summary>
    private static string SourceOf(JsonNode rule) => (string?)rule["Kind"] == "Clone" ? (string?)rule["Params"]?["Source"] ?? "" : UnitOf(rule);

    /// <summary>The abilities, as the unit's list names them, in a module written by <see cref="SpecialtyAbilities.Module"/>.</summary>
    private static IReadOnlyList<string> AbilitiesIn(string value)
    {
        int start = value.IndexOf(ModuleStart, StringComparison.Ordinal) + ModuleStart.Length;
        int end = value.IndexOf(ModuleEnd, start, StringComparison.Ordinal);
        return end < 0 ? [] : value[start..end].Split(", ", StringSplitOptions.RemoveEmptyEntries);
    }

    private static JsonObject ActionLike(JsonObject action, string target, string operation, string value)
    {
        var made = (JsonObject)action.DeepClone();
        (made["Target"], made["Operator"], made["Value"]) = (target, operation, value);
        return made;
    }

    // a module put at the end of a unit's: LastIndex: TTransporterModuleDescriptor(...
    [GeneratedRegex(@"^LastIndex: (T\w+ModuleDescriptor)\(")]
    private static partial Regex Module();

    // a MAP entry with a quoted key put at the end: LastIndex: ("_choc", TUnitSpecialtyDescriptor(...
    [GeneratedRegex("""^LastIndex: \("([^"]+)",""")]
    private static partial Regex QuotedKey();
}
