using System.Text.Json.Nodes;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// What an Armory change writes besides NDF, as rules of its own on the Mods tab: each rule that gives texts (a
/// division's or a unit's name, a summary, a battlegroup's name, a tab's name and tooltip) is followed by a Text rule
/// with its lines, and each that gives pictures or a 3D model of the user's own by a File rule that copies them. The
/// export writes those from the Text and File rules, so switching one off leaves its texts or files out; the rule that
/// gave them is marked (<see cref="TextsInRuleKey"/>, <see cref="FilesInRuleKey"/>) so they are not written twice.
/// A mod saved before has no such rules until the Armory makes its rules again: its texts and files are written from
/// the rules that keep them, as before.
/// </summary>
public static class ArmoryFileAndTextRules
{
    /// <summary>The key, under the Armory's, of a rule whose texts its own Text rule writes.</summary>
    public const string TextsInRuleKey = "TextsInRule";

    /// <summary>The key, under the Armory's, of a rule whose pictures or model files its own File rule copies.</summary>
    public const string FilesInRuleKey = "FilesInRule";

    /// <summary>The key, under the Armory's, of the dictionary files an Armory Text rule writes.</summary>
    public const string WritesKey = "Writes";

    /// <summary>The Armory's keys a Text or File rule takes from the rule it follows: which change it belongs to.</summary>
    private static readonly string[] ChangeKeys =
        [DivisionChangeRules.FileKey, DivisionChangeRules.DivisionKey, DivisionChangeRules.ChangeKey, DivisionChangeRules.LockedKey,
         Units.UnitChangeRules.UnitKey, Weapons.WeaponChangeRules.WeaponKey];

    /// <summary>
    /// What a Text or File rule the Armory made stands for, the same each time it is made again: its kind, and the
    /// change it belongs to (file, division, change, unit, weapon, and whether it shows texts or files).
    /// </summary>
    public static string Identity(JsonNode? rule)
    {
        var parts = new List<string> { (string?)rule?["Kind"] ?? "" };
        JsonNode? armory = rule?[DivisionChangeRules.ArmoryKey];
        foreach (string key in ChangeKeys.Where(key => key != DivisionChangeRules.LockedKey).Append(DivisionChangeRules.ShowsKey))
            parts.Add(armory?[key]?.ToJsonString() ?? "");
        return string.Join("", parts);
    }

    /// <summary>The rules with a Text or File rule after each that writes texts or carries files.</summary>
    public static JsonArray With(JsonArray rules, GameTitle game)
    {
        var all = new JsonArray();
        List<JsonNode?> each = [.. rules];
        rules.Clear();
        bool packHasRule = each.Any(DivisionExtras.DeclaresMeshPack);
        foreach (JsonNode? rule in each)
        {
            all.Add(rule);
            // a Text or File rule already made is not given one of its own
            if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || (string?)rule["Kind"] == "Group" || FileAndTextRules.IsTextOrFileRule(rule)) continue;
            if (TextRule(rule, armory, game) is JsonObject texts) all.Add(texts);
            if (FileRule(rule, armory, packHasRule) is JsonObject files) all.Add(files);
        }
        return all;
    }

    /// <summary>
    /// Gives a mod read from its file the Text and File rules its Armory presets lack: a mod saved before they were made,
    /// rules made editable then too, whose texts and files the Mods tab did not show. Each preset is left as it is when
    /// nothing is missing. Returns whether any was added.
    /// </summary>
    public static bool AddMissing(Mod mod)
    {
        bool added = false;
        foreach (ModPreset preset in mod.Presets.Where(preset => preset.IsArmoryPreset))
        {
            int before = preset.Rules.Count;
            JsonArray rules = WithoutRepeatedFileRules(With(preset.Rules, mod.Game));
            preset.Rules = rules;
            added |= rules.Count != before;
        }
        return added;
    }

    /// <summary>
    /// The rules without a File rule that only repeats the one before it: reading a mod once added a second File rule
    /// for a rule that had one already, on every read, so a mod saved then has it more than once.
    /// </summary>
    private static JsonArray WithoutRepeatedFileRules(JsonArray rules)
    {
        List<JsonNode?> each = [.. rules];
        rules.Clear();
        var kept = new JsonArray();
        JsonNode? last = null;
        foreach (JsonNode? rule in each)
        {
            bool repeat = last is not null && (string?)rule?["Kind"] == FileAndTextRules.FileKind && rule?[DivisionChangeRules.ArmoryKey] is not null
                && JsonNode.DeepEquals(rule, last);
            if (!repeat) kept.Add(rule);
            last = rule;
        }
        return kept;
    }

    /// <summary>The Text rule for a rule's texts; null for a rule that gives none or whose Text rule is made.</summary>
    private static JsonObject? TextRule(JsonNode rule, JsonObject armory, GameTitle game)
    {
        if (TextsInRule(rule)) return null;
        List<DictionaryText> texts;
        List<string> files;
        if (game == GameTitle.Warno && DivisionExtras.ArmoryTextsOf([rule], DivisionExtras.InterfaceFiles[0]) is { Count: > 0 } tab)
        {
            texts = tab;
            files = [.. DivisionExtras.InterfaceFiles];
        }
        else
        {
            texts = DivisionExtras.ArmoryTextsOf([rule]);
            files = [DivisionExtras.NamesFileOf(game)];
        }
        if (texts.Count == 0) return null;
        armory[TextsInRuleKey] = true;
        string lines = string.Join("\n", texts.Select(text => text.Token + ";" + DivisionExtras.CsvText(text.Text)));
        string shown = string.Join(", ", texts.Select(text => text.Token + " = " + Short(DivisionExtras.CsvText(text.Text))));
        JsonObject made = Rule(string.Join(", ", files) + ": " + shown, FileAndTextRules.TextKind,
            new JsonObject { [FileAndTextRules.LinesKey] = lines }, armory, "Texts");
        ((JsonObject)made[DivisionChangeRules.ArmoryKey]!)[WritesKey] = new JsonArray([.. files.Select(file => (JsonNode?)file)]);
        return made;
    }

    /// <summary>The File rule for a rule's picture or model files; null for a rule that carries none or whose File rule is made.</summary>
    /// <param name="packHasRule">Whether the mesh pack the models are in has a rule of its own (<see cref="DivisionExtras.PackFileKey"/>).</param>
    private static JsonObject? FileRule(JsonNode rule, JsonObject armory, bool packHasRule)
    {
        if (FilesInRule(rule)) return null;
        var carried = DivisionExtras.CarriedFiles(rule).ToList();
        string? picture = (string?)armory[DivisionChangeRules.PictureFileKey];
        string? path = (string?)armory[DivisionChangeRules.PicturePathKey];
        if (carried.Count == 0 && (picture is null || path is null)) return null;
        armory[FilesInRuleKey] = true;
        var names = new List<string>();
        var places = new List<string>();
        if (picture is not null && path is not null)
        {
            names.Add(Path.GetFileName(picture));
            places.Add(Destination(path));
        }
        foreach ((string file, string place) in carried)
        {
            names.Add(Path.GetFileName(file));
            places.Add(Destination(place));
        }
        // a 3D model of the user's own is loaded from the mod's mesh pack, which ResourcePacks.ndf declares: said here for a
        // mod saved before that file had a rule of its own
        bool namesPack = carried.Count > 0 && !packHasRule;
        string folder = places.Count == 1 && carried.Count == 0 ? places[0] : CommonFolder(places);
        string shownNames = names.Count <= 2 ? string.Join(", ", names) : names[0] + ", " + names[1] + " +" + (names.Count - 2);
        string name = shownNames + " → " + folder + (namesPack ? ", " + DivisionExtras.PackFile : "");
        JsonObject made = Rule(name, FileAndTextRules.FileKind, new JsonObject
        {
            [FileAndTextRules.DestinationKey] = folder,
            [FileAndTextRules.StoredKey] = "",
            ["ChosenName"] = shownNames,
            [FileAndTextRules.SizeKey] = 0,
        }, armory, "Files");
        var madeArmory = (JsonObject)made[DivisionChangeRules.ArmoryKey]!;
        if (picture is not null && path is not null)
        {
            madeArmory[DivisionChangeRules.PictureFileKey] = picture;
            madeArmory[DivisionChangeRules.PicturePathKey] = path;
        }
        if (armory[Units.UnitChangeRules.CarriedFilesKey] is JsonArray files) madeArmory[Units.UnitChangeRules.CarriedFilesKey] = files.DeepClone();
        return made;
    }

    /// <summary>A rule with what every rule has, and the Armory keys of the change it belongs to.</summary>
    private static JsonObject Rule(string name, string kind, JsonObject parameters, JsonObject armory, string shows)
    {
        var made = new JsonObject { [DivisionChangeRules.ShowsKey] = shows };
        foreach (string key in ChangeKeys)
            if (armory[key] is JsonNode value) made[key] = value.DeepClone();
        return new JsonObject
        {
            ["Name"] = name,
            ["Kind"] = kind,
            ["Enabled"] = true,
            ["LogicGate"] = "All",
            ["Conditions"] = new JsonArray(),
            ["Actions"] = new JsonArray(),
            ["Params"] = parameters,
            [DivisionChangeRules.ArmoryKey] = made,
        };
    }

    /// <summary>Where a picture goes under the mod's folder: under GameData, or Steel Division 2's AssetsModding beside it.</summary>
    private static string Destination(string path)
    {
        string clean = path.Replace('\\', '/').TrimStart('/');
        return clean.StartsWith(Units.UnitChangeRules.AssetsModdingFolder + "/", StringComparison.OrdinalIgnoreCase) ? clean : "GameData/" + clean;
    }

    /// <summary>The folder the places share, such as "GameData/Assets/3D/Units/US/APC/Marshall".</summary>
    private static string CommonFolder(List<string> places)
    {
        string[] first = places[0].Split('/');
        int shared = first.Length - 1;
        foreach (string place in places.Skip(1))
        {
            string[] parts = place.Split('/');
            int same = 0;
            while (same < Math.Min(shared, parts.Length - 1) && string.Equals(parts[same], first[same], StringComparison.OrdinalIgnoreCase)) same++;
            shared = same;
        }
        return string.Join("/", first.Take(shared));
    }

    /// <summary>A text cut to fit a rule's name.</summary>
    private static string Short(string text) => text.Length <= 60 ? text : text[..57].TrimEnd() + "…";

    /// <summary>Whether a rule is an Armory Text rule, and the dictionary files it writes.</summary>
    public static IReadOnlyList<string> FilesWrittenBy(JsonNode? rule) =>
        (string?)rule?["Kind"] == FileAndTextRules.TextKind && rule?[DivisionChangeRules.ArmoryKey]?[WritesKey] is JsonArray files
            ? [.. files.Select(file => (string?)file).OfType<string>()]
            : [];

    /// <summary>
    /// The files a rule of an Armory preset writes, the one it is for by its name alone and those it makes or copies by
    /// their place in the mod: what the rule's popup says it writes. None for a group heading.
    /// </summary>
    public static IReadOnlyList<string> PathsWrittenBy(JsonNode? rule)
    {
        if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || (string?)rule["Kind"] == "Group") return [];
        if (FilesWrittenBy(rule) is { Count: > 0 } texts) return texts;
        if ((string?)rule["Kind"] == FileAndTextRules.FileKind)
        {
            // one made editable and given a file of its own copies that one
            if (JsonValues.AsText(rule["Params"]?[FileAndTextRules.StoredKey]) != "") return [JsonValues.AsText(rule["Params"]?[FileAndTextRules.DestinationKey])];
            List<string> places = [.. DivisionExtras.CarriedFiles(rule).Select(file => Destination(file.Item2))];
            if ((string?)armory[DivisionChangeRules.PicturePathKey] is string picture) places.Insert(0, Destination(picture));
            return places;
        }
        return ((string?)armory[DivisionExtras.PackFileKey] ?? (string?)armory[DivisionChangeRules.FileKey]) is string file ? [file] : [];
    }

    /// <summary>Whether a rule's texts are written by its own Text rule.</summary>
    public static bool TextsInRule(JsonNode? rule) => JsonValues.IsTruthy(rule?[DivisionChangeRules.ArmoryKey]?[TextsInRuleKey]);

    /// <summary>Whether a rule's pictures or model files are copied by its own File rule.</summary>
    public static bool FilesInRule(JsonNode? rule) => JsonValues.IsTruthy(rule?[DivisionChangeRules.ArmoryKey]?[FilesInRuleKey]);
}
