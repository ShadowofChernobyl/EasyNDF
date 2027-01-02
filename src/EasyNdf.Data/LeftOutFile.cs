using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;

namespace EasyNdf.Data;

/// <summary>
/// A file one of a mod's File rules puts into the mod that the app does not have, as the mod file it came in had none or a
/// damaged one. It names its mod, rule set and rule rather than holding them, as each can be made again meanwhile (Undo,
/// rules put away to save memory).
/// </summary>
/// <param name="Name">The file's name, as it was chosen.</param>
/// <param name="IsDamaged">Whether the mod file had it, but damaged.</param>
/// <param name="Mod">The mod's name.</param>
/// <param name="RuleSet">The rule set's name.</param>
/// <param name="Rule">The rule's name.</param>
/// <param name="Place">The rule's place in the rule set.</param>
/// <param name="IsPicture">Whether it is a picture or a model file of an Armory change, known by its name, and not a file the rule was given.</param>
public sealed record LeftOutFile(string Name, bool IsDamaged, string Mod, string RuleSet, string Rule, int Place, bool IsPicture = false)
{
    /// <summary>The files a mod's rules, on or off, name that the app does not have.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="hasFile">Whether the app has a File rule's file, by the name it is kept under.</param>
    /// <param name="hasPicture">Whether the app has a picture or a model file, by its name.</param>
    /// <param name="inModFile">The names of the files and pictures the mod file had: one of them that is not here was damaged.</param>
    public static List<LeftOutFile> In(Mod mod, Func<string, bool> hasFile, Func<string, bool> hasPicture, IReadOnlySet<string> inModFile)
    {
        var found = new List<LeftOutFile>();
        foreach (ModPreset ruleSet in mod.Presets)
        {
            JsonArray rules = ruleSet.RulesToRead();
            for (int place = 0; place < rules.Count; place++)
            {
                if (rules[place] is not JsonObject rule || (string?)rule["Kind"] != FileAndTextRules.FileKind) continue;
                if (FileAndTextRules.CarriedFileOf(rule) is { } file)
                {
                    if (hasFile(file.StoredName)) continue;
                    string chosen = JsonValues.AsText(rule["Params"]?[FileAndTextRules.ChosenNameKey]);
                    found.Add(new LeftOutFile(chosen != "" ? chosen : FileNameIn(file.Destination), inModFile.Contains(file.StoredName), mod.Name, ruleSet.Name, NameOf(rule), place));
                }
                else
                    foreach (string picture in PicturesOf(rule).Where(picture => !hasPicture(picture)))
                        found.Add(new LeftOutFile(picture, inModFile.Contains(picture), mod.Name, ruleSet.Name, NameOf(rule), place, IsPicture: true));
            }
        }
        return found;
    }

    /// <summary>Its mod and rule as they are now; null when either has gone.</summary>
    public (Mod Mod, JsonObject Rule)? RuleIn(IEnumerable<Mod> mods)
    {
        if (mods.FirstOrDefault(mod => mod.Name == Mod) is not Mod mod || mod.Presets.FirstOrDefault(ruleSet => ruleSet.Name == RuleSet)?.Rules is not JsonArray rules) return null;
        bool IsIt(JsonNode? rule) => rule is JsonObject its && (string?)its["Kind"] == FileAndTextRules.FileKind && NameOf(its) == Rule;
        return (IsIt(rules.ElementAtOrDefault(Place)) ? rules[Place] : rules.FirstOrDefault(IsIt)) is JsonObject now ? (mod, now) : null;
    }

    /// <summary>Whether it is still to be chosen again: its rule is there, and has no file or one the app does not have.</summary>
    public bool IsStillOut(IEnumerable<Mod> mods, Func<string, bool> hasFile, Func<string, bool> hasPicture)
    {
        if (RuleIn(mods) is not var (_, rule)) return false;
        string stored = JsonValues.AsText(rule["Params"]?[FileAndTextRules.StoredKey]);
        return stored != "" ? !hasFile(stored) : !IsPicture || PicturesOf(rule).Contains(Name, StringComparer.OrdinalIgnoreCase) && !hasPicture(Name);
    }

    /// <summary>The names of the pictures and model files an Armory change's File rule copies into the mod.</summary>
    private static IEnumerable<string> PicturesOf(JsonObject rule)
    {
        IEnumerable<string> files = DivisionExtras.CarriedFiles(rule).Select(file => file.File);
        return ((string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PictureFileKey] is string picture ? files.Prepend(picture) : files)
            .Select(FileNameIn).Where(name => name != "").Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string FileNameIn(string path) => path.Replace('/', '\\').Split('\\')[^1];

    private static string NameOf(JsonObject rule) => JsonValues.AsText(rule["Name"]);
}
