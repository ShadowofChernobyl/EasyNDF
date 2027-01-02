using System.Text.Json;
using System.Text.Json.Nodes;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Text;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;

namespace EasyNdf.Data;

/// <summary>
/// The mod file format (<c>FormatVersion: 1</c>), shared with the HTML app: "Export mod", "Back up all mods", and reading
/// either kind back in.
/// </summary>
public static partial class ModFiles
{
    /// <summary>
    /// The text "Export mod" saves: <c>{ModName, FormatVersion, Game, Watermark?, Presets: [{PresetName, Rules}], Divisions?, Units?, UnitEdits?, WeaponEdits?, Weapons?}</c>.
    /// The HTML app reads such a file but leaves out its Divisions, Units, UnitEdits, WeaponEdits and Weapons.
    /// Conditions and actions without a name get one made from what they do, as in the HTML app.
    /// </summary>
    public static string ExportText(Mod mod) => JsonFiles.ToText(ToJson(mod, nameRows: true));

    /// <summary>The text "Export mod" saves, saying too whether the mod is switched on, so an import keeps its switch.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="isOn">Whether it is switched on on the Mods tab.</param>
    /// <param name="store">Where the files of the mod's File rules are kept: the mod file carries them, so it can be shared whole. Null leaves them out.</param>
    /// <param name="picture">
    /// The bytes of a picture the mod's Armory changes name (an emblem, a unit's card picture), by the path the mod
    /// names it by; null when it is not found. Null leaves the pictures out. Versions before 1.1.5 ignore them.
    /// </param>
    public static string ExportText(Mod mod, bool isOn, ModFileStore? store = null, Func<string, byte[]?>? picture = null)
    {
        JsonObject json = ToJson(mod, nameRows: true);
        json["On"] = isOn;
        if (store is not null && CarriedFilesToJson([mod], store) is JsonObject files) json["Files"] = files;
        if (picture is not null && CarriedPicturesToJson(PicturesOf(json, picture)) is JsonObject pictures) json[PicturesKey] = pictures;
        NameWithoutFolders(json);
        return JsonFiles.ToText(json);
    }

    /// <summary>
    /// The files the mods' File rules carry, by the name they are kept under, each as base64 text; null when they
    /// carry none. A file the store no longer has is left out: the rule then says so on export.
    /// </summary>
    private static JsonObject? CarriedFilesToJson(IEnumerable<Mod> mods, ModFileStore store)
    {
        var files = new JsonObject();
        foreach (string name in mods.SelectMany(mod => FileAndTextRules.StoredNamesOf(mod.Presets.SelectMany(preset => preset.Rules))).Distinct(StringComparer.Ordinal))
            if (store.Read(name) is byte[] content) files[name] = Convert.ToBase64String(content);
        return files.Count > 0 ? files : null;
    }

    /// <summary>
    /// The bytes a JSON value holds as base64 text; null when it is not that. Read straight from the file's JSON: a
    /// carried file made into text first needed five times its size in memory.
    /// </summary>
    private static byte[]? BytesIn(JsonNode? node)
    {
        if (node is JsonValue value && value.TryGetValue(out JsonElement element) && element.ValueKind == JsonValueKind.String)
            return element.TryGetBytesFromBase64(out byte[]? read) ? read : null;
        try { return Convert.FromBase64String(JsonValues.AsText(node)); }
        catch (FormatException) { return null; }
    }

    /// <summary>The files a mod file or backup carries, by name; none when it carries none.</summary>
    /// <param name="damaged">Takes the names of those that can't be read, for the import to say.</param>
    private static Dictionary<string, byte[]> CarriedFilesFromJson(JsonNode? files, HashSet<string> damaged)
    {
        var carried = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string name, JsonNode? text) in files as JsonObject ?? [])
        {
            // a damaged file is left out; its rule says so on export too
            if (BytesIn(text) is byte[] bytes) carried[name] = bytes;
            else damaged.Add(name);
        }
        return carried;
    }

    /// <summary>
    /// The mod as stored in the Mods folder: the same format as "Export mod", but rows without a name stay without one,
    /// so the Rules tab keeps showing them as they are.
    /// </summary>
    public static string StoredText(Mod mod) => JsonFiles.ToText(ToJson(mod, nameRows: false));

    /// <summary>
    /// <see cref="StoredText"/> in UTF-8. Tuned for speed: every change saves the mod, and a large one's rules are written
    /// out by several threads, each rule set's as it stands in the whole, then put together. Keep it that way when tidying.
    /// </summary>
    internal static byte[] StoredUtf8(Mod mod)
    {
        // fewer rules are written sooner than the threads start
        if (mod.Presets.Sum(preset => preset.RuleCount) < 1000) return JsonFiles.PiecesOf(ToJson(mod, nameRows: false), asText: true).ToArray();
        var rules = new byte[mod.Presets.Count][];
        OwnThreads.For(rules.Length, at => rules[at] = RulesInPlace(mod.Presets[at]));
        var written = new PiecedBytes();
        using (Utf8JsonWriter writer = JsonFiles.WriterAsText(written))
        {
            writer.WriteStartObject();
            foreach ((string key, JsonNode? value) in StoredJsonWithoutRules(mod))
            {
                writer.WritePropertyName(key);
                if (key != "Presets")
                {
                    value.WriteAsText(writer);
                    continue;
                }
                writer.WriteStartArray();
                int at = 0;
                foreach (JsonNode? preset in (JsonArray)value!)
                {
                    writer.WriteStartObject();
                    foreach ((string part, JsonNode? its) in (JsonObject)preset!)
                    {
                        writer.WritePropertyName(part);
                        if (part == "Rules") writer.WriteRawValue(rules[at++], skipInputValidation: true);
                        else its.WriteAsText(writer);
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        return written.ToArray();
    }

    /// <summary>A rule set's rules as they are written in a stored mod: as deep, and indented as far, as they are there.</summary>
    private static byte[] RulesInPlace(ModPreset preset)
    {
        var written = new PiecedBytes();
        int before = 0;
        using (Utf8JsonWriter writer = JsonFiles.WriterAsText(written))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("Presets");
            writer.WriteStartObject();
            writer.WritePropertyName("Rules");
            writer.Flush();
            before = (int)writer.BytesCommitted;
            preset.ReadRules(rules => rules.WriteAsText(writer));
            writer.Flush();
            int end = (int)writer.BytesCommitted;
            // the space after the name is written with it or with the value: the value starts at its bracket
            byte[] all = written.ToArray();
            while (all[before] != (byte)'[') before++;
            return all[before..end];
        }
    }

    /// <summary>
    /// Whether two mods have the same <see cref="StoredText"/>. Tuned for speed: the rules, nearly all of it, are
    /// compared by their fingerprints, which rules put away keep, rather than written out. Keep it that way when tidying.
    /// </summary>
    internal static bool StoredTheSame(Mod one, Mod other) =>
        one.Presets.Count == other.Presets.Count
        && JsonFiles.ToText(StoredJsonWithoutRules(one)) == JsonFiles.ToText(StoredJsonWithoutRules(other))
        && one.Presets.Zip(other.Presets).All(pair => pair.First.RulesPrint().AsSpan().SequenceEqual(pair.Second.RulesPrint()));

    /// <summary>
    /// The text "Back up all mods" saves: a list of every preset, each naming its mod. The first preset of each mod also
    /// carries the mod's game and watermark; versions before 0.71.0 ignore them. Mods without presets are not in it, as in the HTML app.
    /// </summary>
    /// <param name="mods">Every mod.</param>
    /// <param name="store">Where the files of the mods' File rules are kept: the first entry carries them all. Null leaves them out.</param>
    /// <param name="picture">The bytes of a picture the mods name, as for <see cref="ExportText(Mod, bool, ModFileStore?, Func{string, byte[]?}?)"/>; the first entry carries them all.</param>
    /// <param name="isOn">Whether a mod is switched on, so a restore keeps its switch; null leaves that out. Earlier versions ignore it.</param>
    public static string BackupText(IEnumerable<Mod> mods, ModFileStore? store = null, Func<string, byte[]?>? picture = null, Func<Mod, bool>? isOn = null)
    {
        var all = new JsonArray();
        foreach (Mod mod in mods)
        {
            for (int i = 0; i < mod.Presets.Count; i++)
            {
                JsonObject entry = PresetToJson(mod.Presets[i], mod.Presets[i].Rules.DeepClone());
                entry["Mod"] = mod.Name;
                if (i == 0) entry["Game"] = mod.Game.Id;
                if (i == 0 && isOn is not null) entry["On"] = isOn(mod);
                if (i == 0 && mod.Watermark is not null) entry["Watermark"] = mod.Watermark.ToJson();
                if (i == 0 && mod.ArmoryFirst) entry["ArmoryFirst"] = true;
                // the divisions ride with the first preset, as the watermark does
                if (i == 0 && mod.PresetGroups.Count > 0) entry["PresetGroups"] = PresetGroupsToJson(mod);
                if (i == 0 && mod.Divisions.Count > 0) entry["Divisions"] = DivisionsToJson(mod);
                if (i == 0 && mod.Units.Count > 0) entry["Units"] = UnitsToJson(mod);
                if (i == 0 && mod.UnitEdits.Count > 0) entry["UnitEdits"] = UnitEditsToJson(mod);
                if (i == 0 && mod.Tabs.Count > 0) entry["Tabs"] = TabsToJson(mod);
                if (i == 0 && mod.TabOrder is { Count: > 0 }) entry["TabOrder"] = TabOrderToJson(mod);
                if (i == 0 && mod.Nations.Count > 0) entry["Nations"] = NationsToJson(mod);
                if (i == 0 && mod.Specialties.Count > 0) entry["Specialties"] = SpecialtiesToJson(mod);
                if (i == 0 && mod.Abilities.Count > 0) entry["Abilities"] = AbilitiesToJson(mod);
                if (i == 0 && mod.EffectEdits.Count > 0) entry["EffectEdits"] = EffectEditsToJson(mod);
                if (i == 0 && mod.WeaponTraits.Count > 0) entry["WeaponTraits"] = WeaponTraitsToJson(mod);
                if (i == 0 && mod.WeaponEdits.Count > 0) entry["WeaponEdits"] = WeaponEditsToJson(mod);
                if (i == 0 && mod.Weapons.Count > 0) entry["Weapons"] = WeaponsToJson(mod);
                if (i == 0 && mod.UnitDeckNumbers.Count > 0) entry["DeckNumbers"] = DeckNumbersToJson(mod);
                all.Add(entry);
            }
        }
        if (store is not null && all.Count > 0 && CarriedFilesToJson(mods, store) is JsonObject files) all[0]!["Files"] = files;
        if (picture is not null && all.Count > 0 && CarriedPicturesToJson(PicturesOf(all, picture)) is JsonObject pictures) all[0]![PicturesKey] = pictures;
        NameWithoutFolders(all);
        return JsonFiles.ToText(all);
    }

    /// <summary>
    /// Reads a mod file or a backup. Returns its mods, with their rules tidied as they load.
    /// Throws <see cref="ModFileException"/>, with the reason the HTML app gives, for anything else.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="fileName">The file's name: a mod file without a ModName is named after it.</param>
    public static List<Mod> Read(string text, string fileName)
    {
        JsonNode? json;
        try { json = JsonFiles.Parse(text); }
        catch (JsonException error) { throw new ModFileException(DataTexts.Get("Rules.ModFile.NotJson", ("problem", error.Message)), error); }
        return FromJson(json, fileName, text.Length);
    }

    /// <summary>
    /// Reads a mod file from its bytes as they are on disk (UTF-8, with or without its mark), as
    /// <see cref="Read(string, string)"/> reads its text.
    /// </summary>
    /// <remarks>
    /// Tuned for speed, for the app's start: a large mod file took longer to turn into text than to read as JSON, and
    /// the bytes are read as JSON as they are. On a 430 MB mod, 2 seconds in place of 4.8. Keep it that way when tidying.
    /// </remarks>
    public static List<Mod> Read(byte[] utf8, string fileName)
    {
        ReadOnlySpan<byte> bytes = utf8;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) bytes = bytes[3..];
        JsonNode? json;
        try { json = JsonFiles.Parse(bytes); }
        catch (JsonException error) { throw new ModFileException(DataTexts.Get("Rules.ModFile.NotJson", ("problem", error.Message)), error); }
        // the file's length stands in for its text's: the same but for letters outside English, and only an estimate is made of it
        return FromJson(json, fileName, utf8.Length);
    }

    /// <summary>
    /// The mods a mod file or a backup read as JSON holds. One with a value of another kind than its place takes (a list
    /// for a name, say, in a file changed by hand) is refused as any damaged file is.
    /// </summary>
    private static List<Mod> FromJson(JsonNode? json, string fileName, long length)
    {
        try { return ModsIn(json, fileName, length); }
        catch (Exception problem) when (problem is InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {
            throw new ModFileException(DataTexts.Get("Rules.ModFile.NotJson", ("problem", problem.Message)), problem);
        }
    }

    private static List<Mod> ModsIn(JsonNode? json, string fileName, long length)
    {
        List<Mod>? mods = null;
        if (json is JsonObject modFile && modFile["Presets"] is JsonArray presets)
        {
            mods = [ReadModFile(modFile, presets, NameFromFileName(fileName))];
            mods[0].ReadFromCharacters = length;
        }
        else if (json is JsonArray list && IsBackup(list))
            mods = ReadBackup(list);
        if (mods is not null)
        {
            // a new division saved without a type would shut the game down
            foreach (Mod mod in mods) Divisions.NewDivisionStart.GivePlaceholderTypes(mod);
            // a generated WARNO division saved with Defense slots shows a Defenses section WARNO has no units for
            foreach (Mod mod in mods) Divisions.DivisionGeneration.ClearEmptyCategories(mod);
            // a mod saved before the Armory's texts and files were rules of their own gets them, so none is unseen
            foreach (Mod mod in mods) Divisions.ArmoryFileAndTextRules.AddMissing(mod);
            return mods;
        }
        if (LooksLikePresets(json))
            throw new ModFileException(DataTexts.Get("Rules.ModFile.IsPreset"));
        throw new ModFileException(DataTexts.Get("Rules.ModFile.NotAMod"));
    }

    private static Mod ReadModFile(JsonObject modFile, JsonArray presets, string fileBaseName)
    {
        string name = JsonValues.IsTruthy(modFile["ModName"]) ? JsText.Trim(JsonValues.AsText(modFile["ModName"])) : "";
        if (name == "") name = fileBaseName;
        Mod mod = ModWithPresets(name, presets);
        mod.Game = GameFromJson(modFile["Game"]);
        if (modFile["Watermark"] is JsonObject watermark) mod.Watermark = ModWatermark.FromJson(watermark);
        mod.ArmoryFirst = JsonValues.IsTruthy(modFile["ArmoryFirst"]);
        mod.PresetGroups = PresetGroupsFromJson(modFile["PresetGroups"], mod);
        mod.Divisions = DivisionsFromJson(modFile["Divisions"]);
        mod.Units = UnitsFromJson(modFile["Units"]);
        mod.UnitEdits = UnitEditsFromJson(modFile["UnitEdits"]);
        mod.Tabs = TabsFromJson(modFile["Tabs"]);
        mod.TabOrder = TabOrderFromJson(modFile["TabOrder"]);
        mod.Nations = NationsFromJson(modFile["Nations"]);
        mod.Specialties = SpecialtiesFromJson(modFile["Specialties"]);
        mod.Abilities = AbilitiesFromJson(modFile["Abilities"]);
        mod.EffectEdits = EffectEditsFromJson(modFile["EffectEdits"]);
        mod.WeaponTraits = WeaponTraitsFromJson(modFile["WeaponTraits"]);
        mod.WeaponEdits = WeaponEditsFromJson(modFile["WeaponEdits"]);
        mod.Weapons = WeaponsFromJson(modFile["Weapons"]);
        mod.UnitDeckNumbers = DeckNumbersFromJson(modFile["DeckNumbers"]);
        mod.WasOn = modFile["On"] is JsonValue on && on.TryGetValue(out bool isOn) ? isOn : null;
        var damaged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        mod.CarriedFiles = CarriedFilesFromJson(modFile["Files"], damaged);
        mod.CarriedPictures = CarriedPicturesFromJson(modFile[PicturesKey], damaged);
        mod.DamagedFiles = damaged;
        return mod;
    }

    /// <summary>A backup's presets, grouped into their mods in the order the mods first appear.</summary>
    private static List<Mod> ReadBackup(JsonArray list)
    {
        // a backup's files and pictures ride with its first entry, for every mod: read once and shared, and taken out
        // of the entry, which is copied below. Read again for each mod, a backup of 40 mods with 500 MB of files ran out of memory.
        Dictionary<string, byte[]> files = [], pictures = [];
        var damaged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (list.OfType<JsonObject>().FirstOrDefault() is JsonObject first)
        {
            (files, pictures) = (CarriedFilesFromJson(first["Files"], damaged), CarriedPicturesFromJson(first[PicturesKey], damaged));
            first.Remove("Files");
            first.Remove(PicturesKey);
        }
        var byMod = new Dictionary<string, List<JsonObject>>();
        var order = new List<string>();
        foreach (JsonObject entry in list.Cast<JsonObject>())
        {
            string name = JsText.Trim(JsonValues.AsText(entry["Mod"]));
            if (!byMod.ContainsKey(name)) { byMod[name] = []; order.Add(name); }
            byMod[name].Add(entry);
        }

        var mods = new List<Mod>();
        foreach (string name in order)
        {
            Mod mod = ModWithPresets(name, new JsonArray(byMod[name].Select(e => (JsonNode)e.DeepClone()).ToArray()));
            mod.Game = GameFromJson(byMod[name].Select(e => e["Game"]).FirstOrDefault(game => game is not null));
            JsonObject? withWatermark = byMod[name].FirstOrDefault(e => e["Watermark"] is JsonObject);
            if (withWatermark is not null) mod.Watermark = ModWatermark.FromJson((JsonObject)withWatermark["Watermark"]!);
            mod.ArmoryFirst = byMod[name].Any(e => JsonValues.IsTruthy(e["ArmoryFirst"]));
            mod.PresetGroups = PresetGroupsFromJson(byMod[name].Select(e => e["PresetGroups"]).FirstOrDefault(groups => groups is JsonArray), mod);
            JsonObject? withDivisions = byMod[name].FirstOrDefault(e => e["Divisions"] is JsonArray);
            if (withDivisions is not null) mod.Divisions = DivisionsFromJson(withDivisions["Divisions"]);
            JsonObject? withUnits = byMod[name].FirstOrDefault(e => e["Units"] is JsonArray);
            if (withUnits is not null) mod.Units = UnitsFromJson(withUnits["Units"]);
            JsonObject? withUnitEdits = byMod[name].FirstOrDefault(e => e["UnitEdits"] is JsonArray);
            if (withUnitEdits is not null) mod.UnitEdits = UnitEditsFromJson(withUnitEdits["UnitEdits"]);
            JsonObject? withTabs = byMod[name].FirstOrDefault(e => e["Tabs"] is JsonArray);
            if (withTabs is not null) mod.Tabs = TabsFromJson(withTabs["Tabs"]);
            JsonObject? withTabOrder = byMod[name].FirstOrDefault(e => e["TabOrder"] is JsonArray);
            if (withTabOrder is not null) mod.TabOrder = TabOrderFromJson(withTabOrder["TabOrder"]);
            JsonObject? withNations = byMod[name].FirstOrDefault(e => e["Nations"] is JsonArray);
            if (withNations is not null) mod.Nations = NationsFromJson(withNations["Nations"]);
            JsonObject? withSpecialties = byMod[name].FirstOrDefault(e => e["Specialties"] is JsonArray);
            if (withSpecialties is not null) mod.Specialties = SpecialtiesFromJson(withSpecialties["Specialties"]);
            JsonObject? withAbilities = byMod[name].FirstOrDefault(e => e["Abilities"] is JsonArray);
            if (withAbilities is not null) mod.Abilities = AbilitiesFromJson(withAbilities["Abilities"]);
            JsonObject? withEffectEdits = byMod[name].FirstOrDefault(e => e["EffectEdits"] is JsonArray);
            if (withEffectEdits is not null) mod.EffectEdits = EffectEditsFromJson(withEffectEdits["EffectEdits"]);
            JsonObject? withWeaponTraits = byMod[name].FirstOrDefault(e => e["WeaponTraits"] is JsonArray);
            if (withWeaponTraits is not null) mod.WeaponTraits = WeaponTraitsFromJson(withWeaponTraits["WeaponTraits"]);
            JsonObject? withWeaponEdits = byMod[name].FirstOrDefault(e => e["WeaponEdits"] is JsonArray);
            if (withWeaponEdits is not null) mod.WeaponEdits = WeaponEditsFromJson(withWeaponEdits["WeaponEdits"]);
            JsonObject? withWeapons = byMod[name].FirstOrDefault(e => e["Weapons"] is JsonArray);
            if (withWeapons is not null) mod.Weapons = WeaponsFromJson(withWeapons["Weapons"]);
            JsonObject? withDeckNumbers = byMod[name].FirstOrDefault(e => e["DeckNumbers"] is JsonObject);
            if (withDeckNumbers is not null) mod.UnitDeckNumbers = DeckNumbersFromJson(withDeckNumbers["DeckNumbers"]);
            mod.WasOn = byMod[name].Select(e => e["On"]).OfType<JsonValue>().FirstOrDefault() is JsonValue on && on.TryGetValue(out bool wasOn) ? wasOn : null;
            mod.CarriedFiles = files;
            mod.CarriedPictures = pictures;
            mod.DamagedFiles = damaged;
            mods.Add(mod);
        }
        return mods;
    }

    /// <summary>
    /// A list of rules as the app keeps them (<see cref="RuleLoading.LoadRules"/>), each value of the kind its place takes: in a
    /// file made by hand or by a script a switch can be "true" or 1, and a value a number. The engine runs them so, but the app reads
    /// a switch as a switch, and a mod with such a rule kept it from starting.
    /// </summary>
    public static JsonArray LoadRules(JsonNode? list)
    {
        JsonArray rules = RuleLoading.LoadRules(list);
        foreach (JsonNode? each in rules)
        {
            if (each is not JsonObject rule) continue;
            foreach (string name in RuleSwitches) AsSwitch(rule, name);
            foreach (string name in RuleTexts) AsText(rule, name);
            // a rule type's own settings are texts too, but for the switches and a file's size; the Armory's rules have them as it made them
            if (rule["Params"] is JsonObject settings && rule[Divisions.DivisionChangeRules.ArmoryKey] is null)
                foreach (string name in settings.Where(each => each.Key != "Size" && each.Value?.GetValueKind() == JsonValueKind.Number).Select(each => each.Key).ToList()) AsText(settings, name);
            foreach (string part in RuleParts)
                foreach (JsonNode? row in rule[part] as JsonArray ?? [])
                {
                    if (row is not JsonObject its) continue;
                    AsSwitch(its, "ManualOverride");
                    foreach (string name in RowTexts) AsText(its, name);
                }
        }
        return rules;
    }

    private static readonly string[] RuleSwitches = ["Enabled", "Collapsed", "OutOfGroup"], RuleTexts = ["Name", "Kind", "LogicGate"], RuleParts = ["Conditions", "Actions"],
        RowTexts = ["Name", "Operand", "Operator", "Value", "CustomOperand", "Target", "CustomTarget"];

    private static void AsSwitch(JsonObject of, string name)
    {
        if (of[name] is not JsonNode value || value.GetValueKind() is JsonValueKind.True or JsonValueKind.False) return;
        of[name] = value.GetValueKind() == JsonValueKind.String && bool.TryParse((string?)value, out bool said) ? said : JsonValues.IsTruthy(value);
    }

    private static void AsText(JsonObject of, string name)
    {
        if (of[name] is not JsonNode value || value.GetValueKind() == JsonValueKind.String) return;
        string text = JsonValues.AsText(value);
        // 1e-05, as some programs write 0.00001: in a text the engine reads no number in it
        of[name] = text.Contains('e', StringComparison.OrdinalIgnoreCase) && JsonValues.Number(value) is double number ? JsNumber.ToText(number) : text;
    }

    /// <summary>
    /// A mod holding the given presets. Every preset must have a "Rules" list. A preset without a name is called
    /// "Mod 1", "Mod 2"... by its place, and a name used twice gets " (2)".
    /// </summary>
    private static Mod ModWithPresets(string modName, JsonArray presets)
    {
        for (int i = 0; i < presets.Count; i++)
            if (presets[i] is not JsonObject preset || preset["Rules"] is not JsonArray)
                throw new ModFileException(DataTexts.Get("Rules.ModFile.PresetWithoutRules", ("number", i + 1)));

        // Tuned for speed, as the app's window waits for the mods: the rule sets' rules are tidied on all cores, each
        // on its own (taken out of the file one by one first, as looking one up in the file changes it). Keep it that
        // way when tidying.
        JsonNode?[] rules = [.. presets.Select(preset => preset!["Rules"])];
        var tidied = new JsonArray[rules.Length];
        OwnThreads.For(rules.Length, i => tidied[i] = LoadRules(rules[i]));

        var mod = new Mod { Name = modName };
        for (int i = 0; i < presets.Count; i++)
        {
            var preset = (JsonObject)presets[i]!;
            string presetName = JsText.Trim(JsonValues.AsText(preset["PresetName"]));
            if (presetName == "") presetName = modName + " " + (i + 1);
            mod.Presets.Add(new ModPreset
            {
                Name = mod.FreePresetName(presetName),
                Rules = tidied[i],
                ArmoryPart = ArmoryPartOf(preset),
                AppliesTo = AppliesToOf(preset),
                Group = JsText.Trim(JsonValues.AsText(preset["Group"])) is { Length: > 0 } group ? group : null,
            });
        }
        return mod;
    }

    /// <summary>A backup is a list of presets that each name their mod.</summary>
    private static bool IsBackup(JsonArray list) =>
        list.Count > 0 && list.All(x => x is JsonObject entry && entry["Rules"] is JsonArray && JsText.Trim(JsonValues.AsText(entry["Mod"])) != "");

    /// <summary>Whether the file holds a preset or rules instead of a mod: a common mistake, with its own message.</summary>
    private static bool LooksLikePresets(JsonNode? json)
    {
        if (json is JsonObject single && single["Rules"] is JsonArray) return true;
        return json is JsonArray list && list.Count > 0 && list.All(x =>
            x is JsonObject entry && (entry["Rules"] is JsonArray || JsonValues.IsTruthy(entry["Conditions"]) || JsonValues.IsTruthy(entry["Actions"])));
    }

    /// <summary>"WTO.mod.json", "WTO.json" and "WTO.mod.zip" all give "WTO".</summary>
    public static string NameFromFileName(string fileName)
    {
        string name = Path.GetFileName(fileName);
        foreach (string ending in new[] { ".mod.json", ".json", ModPackage.Extension })
            if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return name[..^ending.Length];
        return name;
    }

    private static JsonObject ToJson(Mod mod, bool nameRows) =>
        ToJson(mod, preset => nameRows ? RulesWithRowNames(preset.RulesToRead()) : preset.RulesCopy());

    /// <summary>
    /// What <see cref="StoredText"/> is the text of, but with every rule set empty.
    /// </summary>
    internal static JsonObject StoredJsonWithoutRules(Mod mod) => ToJson(mod, _ => new JsonArray());

    private static JsonObject ToJson(Mod mod, Func<ModPreset, JsonNode> rulesOf)
    {
        var json = new JsonObject { ["ModName"] = mod.Name, ["FormatVersion"] = 1, ["Game"] = mod.Game.Id };
        if (mod.Watermark is not null) json["Watermark"] = mod.Watermark.ToJson();
        if (mod.ArmoryFirst) json["ArmoryFirst"] = true;
        json["Presets"] = new JsonArray(mod.Presets.Select(p => (JsonNode)PresetToJson(p, rulesOf(p))).ToArray());
        if (mod.PresetGroups.Count > 0) json["PresetGroups"] = PresetGroupsToJson(mod);
        if (mod.Divisions.Count > 0) json["Divisions"] = DivisionsToJson(mod);
        if (mod.Units.Count > 0) json["Units"] = UnitsToJson(mod);
        if (mod.UnitEdits.Count > 0) json["UnitEdits"] = UnitEditsToJson(mod);
        if (mod.Tabs.Count > 0) json["Tabs"] = TabsToJson(mod);
        if (mod.TabOrder is { Count: > 0 }) json["TabOrder"] = TabOrderToJson(mod);
        if (mod.Nations.Count > 0) json["Nations"] = NationsToJson(mod);
        if (mod.Specialties.Count > 0) json["Specialties"] = SpecialtiesToJson(mod);
        if (mod.Abilities.Count > 0) json["Abilities"] = AbilitiesToJson(mod);
        if (mod.EffectEdits.Count > 0) json["EffectEdits"] = EffectEditsToJson(mod);
        if (mod.WeaponTraits.Count > 0) json["WeaponTraits"] = WeaponTraitsToJson(mod);
        if (mod.WeaponEdits.Count > 0) json["WeaponEdits"] = WeaponEditsToJson(mod);
        if (mod.Weapons.Count > 0) json["Weapons"] = WeaponsToJson(mod);
        if (mod.UnitDeckNumbers.Count > 0) json["DeckNumbers"] = DeckNumbersToJson(mod);
        return json;
    }

    /// <summary>The groups of a mod's rule sets as the mod file keeps them: <c>[{Name, Folded?}]</c>.</summary>
    private static JsonArray PresetGroupsToJson(Mod mod) =>
        new([.. mod.PresetGroups.Select(group =>
        {
            var json = new JsonObject { ["Name"] = group.Name };
            if (group.IsFolded) json["Folded"] = true;
            return (JsonNode?)json;
        })]);

    /// <summary>
    /// The groups of a mod's rule sets from its file, each named once; a group a rule set names that the list leaves out
    /// is added, so no rule set is left in a group that is not shown.
    /// </summary>
    private static List<PresetGroup> PresetGroupsFromJson(JsonNode? json, Mod mod)
    {
        var groups = new List<PresetGroup>();
        if (json is JsonArray list)
            foreach (JsonObject entry in list.OfType<JsonObject>())
            {
                string name = JsText.Trim(JsonValues.AsText(entry["Name"]));
                if (name != "" && groups.All(group => group.Name != name)) groups.Add(new PresetGroup { Name = name, IsFolded = JsonValues.IsTruthy(entry["Folded"]) });
            }
        foreach (string name in mod.Presets.Select(preset => preset.Group).OfType<string>().Distinct())
            if (groups.All(group => group.Name != name)) groups.Add(new PresetGroup { Name = name });
        return groups;
    }

    /// <summary>
    /// A preset as the mod file keeps it; an Armory preset says so (FromArmory) and which part's changes it keeps
    /// (ArmoryPart), and a rule set with files of its own lists them (AppliesTo). Other apps ignore both.
    /// </summary>
    private static JsonObject PresetToJson(ModPreset preset, JsonNode rules)
    {
        var json = new JsonObject { ["PresetName"] = preset.Name, ["Rules"] = rules };
        if (preset.ArmoryPart is ArmoryPart part)
        {
            json["FromArmory"] = true;
            json["ArmoryPart"] = part.ToString();
        }
        if (preset.AppliesTo is List<string> files) json["AppliesTo"] = new JsonArray([.. files.Select(file => (JsonNode?)file)]);
        if (preset.Group is string group) json["Group"] = group;
        return json;
    }

    /// <summary>The files a rule set in a mod file lists in "AppliesTo"; null when it has none, and applies to the files its name holds.</summary>
    public static List<string>? AppliesToOf(JsonObject preset)
    {
        if (preset["AppliesTo"] is not JsonArray files) return null;
        return [.. files.Select(file => JsText.Trim(JsonValues.AsText(file))).Where(file => file != "").Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The Armory part a preset in a mod file keeps the changes of; null for a preset of the user's own. Files from
    /// before the Armory had parts have one Armory preset, for Divisions.
    /// </summary>
    private static ArmoryPart? ArmoryPartOf(JsonObject preset)
    {
        if (!JsonValues.IsTruthy(preset["FromArmory"])) return null;
        return Enum.TryParse(JsonValues.AsText(preset["ArmoryPart"]), out ArmoryPart part) ? part : ArmoryPart.Divisions;
    }

    /// <summary>
    /// The game a mod file names by its id ("WARNO", "SD2"); WARNO when it names none, as every mod made before mods had
    /// a game, and those of the HTML app, were made for WARNO, or names a game this version does not know.
    /// </summary>
    private static Game.GameTitle GameFromJson(JsonNode? game) => Game.GameTitle.WithId(JsonValues.AsText(game)) ?? Game.GameTitle.Warno;

    /// <summary>A mod's divisions as the mod file keeps them.</summary>
    private static JsonArray DivisionsToJson(Mod mod) => new([.. mod.Divisions.Select(division => (JsonNode)division.ToJson())]);

    /// <summary>The divisions a mod file keeps; none when it has none.</summary>
    private static List<Divisions.ModDivision> DivisionsFromJson(JsonNode? divisions) =>
        [.. (divisions as JsonArray ?? []).OfType<JsonObject>().Select(Divisions.ModDivision.FromJson)];

    /// <summary>The units a mod adds, as the mod file keeps them.</summary>
    private static JsonArray UnitsToJson(Mod mod) => new([.. mod.Units.Select(unit => (JsonNode)unit.ToJson())]);

    /// <summary>The units a mod file adds; none when it adds none. One without a unit's descriptor is left out, as a nameless ability is: no rule can be made for it.</summary>
    private static List<Units.ModUnit> UnitsFromJson(JsonNode? units) =>
        [.. (units as JsonArray ?? []).OfType<JsonObject>().Select(Units.ModUnit.FromJson)
            .Where(unit => unit.Descriptor.StartsWith("Descriptor_Unit_", StringComparison.Ordinal) || Units.UnitChangeRules.IsSteelDivisionDefence(unit.Descriptor))];

    /// <summary>A mod's changes to the game's units, as the mod file keeps them.</summary>
    private static JsonArray TabsToJson(Mod mod) => new([.. mod.Tabs.Select(tab => (JsonNode)tab.ToJson())]);

    private static List<Divisions.ModTab> TabsFromJson(JsonNode? tabs) =>
        [.. (tabs as JsonArray ?? []).OfType<JsonObject>().Select(Divisions.ModTab.FromJson).Where(tab => tab.Factory != "")];

    private static JsonArray NationsToJson(Mod mod) => new([.. mod.Nations.Select(nation => (JsonNode)nation.ToJson())]);

    private static List<Divisions.ModNation> NationsFromJson(JsonNode? nations) =>
        [.. (nations as JsonArray ?? []).OfType<JsonObject>().Select(Divisions.ModNation.FromJson).Where(nation => Divisions.ModNation.IsCode(nation.Code))];

    private static JsonArray AbilitiesToJson(Mod mod) => new([.. mod.Abilities.Select(ability => (JsonNode)ability.ToJson())]);

    private static List<Units.ModAbility> AbilitiesFromJson(JsonNode? abilities) =>
        [.. (abilities as JsonArray ?? []).OfType<JsonObject>().Select(Units.ModAbility.FromJson).Where(ability => ability.Name != "")];

    private static JsonArray EffectEditsToJson(Mod mod) => new([.. mod.EffectEdits.Select(edit => (JsonNode)edit.ToJson())]);

    private static List<Units.EffectEdit> EffectEditsFromJson(JsonNode? edits) =>
        [.. (edits as JsonArray ?? []).OfType<JsonObject>().Select(Units.EffectEdit.FromJson).OfType<Units.EffectEdit>()];

    private static JsonArray WeaponTraitsToJson(Mod mod) => new([.. mod.WeaponTraits.Select(trait => (JsonNode)trait.ToJson())]);

    private static List<Weapons.ModWeaponTrait> WeaponTraitsFromJson(JsonNode? traits) =>
        [.. (traits as JsonArray ?? []).OfType<JsonObject>().Select(Weapons.ModWeaponTrait.FromJson).Where(trait => trait.Name != "")];

    private static JsonArray SpecialtiesToJson(Mod mod) => new([.. mod.Specialties.Select(specialty => (JsonNode)specialty.ToJson())]);

    private static List<Units.ModSpecialty> SpecialtiesFromJson(JsonNode? specialties) =>
        [.. (specialties as JsonArray ?? []).OfType<JsonObject>().Select(Units.ModSpecialty.FromJson).Where(specialty => Units.ModSpecialty.IsName(specialty.Name))];

    private static JsonArray TabOrderToJson(Mod mod) => new([.. (mod.TabOrder ?? []).Select(tab => (JsonNode)tab)]);

    private static List<string>? TabOrderFromJson(JsonNode? order) =>
        order is JsonArray { Count: > 0 } list ? [.. list.Select(tab => tab is JsonValue value && value.TryGetValue(out string? name) ? name : "").Where(name => name != "")] : null;

    private static JsonArray UnitEditsToJson(Mod mod) => new([.. mod.UnitEdits.Select(edit => (JsonNode)edit.ToJson())]);

    /// <summary>The changes to the game's units a mod file keeps; none when it has none.</summary>
    private static List<Units.UnitEdit> UnitEditsFromJson(JsonNode? edits) =>
        [.. (edits as JsonArray ?? []).OfType<JsonObject>().Select(Units.UnitEdit.FromJson)];

    /// <summary>A mod's changes to the game's weapons, as the mod file keeps them.</summary>
    private static JsonArray WeaponEditsToJson(Mod mod) => new([.. mod.WeaponEdits.Select(edit => (JsonNode)edit.ToJson())]);

    /// <summary>The changes to the game's weapons a mod file keeps; none when it has none.</summary>
    private static List<Weapons.WeaponEdit> WeaponEditsFromJson(JsonNode? edits) =>
        [.. (edits as JsonArray ?? []).OfType<JsonObject>().Select(Weapons.WeaponEdit.FromJson)];

    /// <summary>The weapons a mod adds, as the mod file keeps them.</summary>
    private static JsonArray WeaponsToJson(Mod mod) => new([.. mod.Weapons.Select(weapon => (JsonNode)weapon.ToJson())]);

    /// <summary>The weapons a mod file adds; none when it adds none.</summary>
    private static List<Weapons.ModWeapon> WeaponsFromJson(JsonNode? weapons) =>
        [.. (weapons as JsonArray ?? []).OfType<JsonObject>().Select(Weapons.ModWeapon.FromJson)];

    /// <summary>The numbers for deck codes a mod gives units, as the mod file keeps them: { "Descriptor_Unit_X": 4701 }.</summary>
    private static JsonObject DeckNumbersToJson(Mod mod) => new(mod.UnitDeckNumbers.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value)));

    /// <summary>The numbers for deck codes a mod file gives units; none when it gives none, or for an entry that is not a whole number.</summary>
    private static SortedDictionary<string, int> DeckNumbersFromJson(JsonNode? numbers)
    {
        var read = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach ((string unit, JsonNode? value) in numbers as JsonObject ?? [])
            if (value is JsonValue number && number.TryGetValue(out int whole) && unit.Trim() != "") read[unit.Trim()] = whole;
        return read;
    }

    /// <summary>
    /// A copy of the rules in which every condition and action has a name: an unnamed one is named from what it does,
    /// such as "MaximumRangeGRU is greater than 1000" or "Damage Multiply 2", as the HTML app's export does.
    /// </summary>
    private static JsonArray RulesWithRowNames(JsonArray rules)
    {
        var copy = (JsonArray)rules.DeepClone();
        foreach (JsonObject rule in copy.OfType<JsonObject>())
        {
            foreach (JsonObject condition in (rule["Conditions"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (JsonValues.IsTruthy(condition["Name"])) continue;
                string operand = JsonValues.AsText(JsonValues.IsTruthy(condition["ManualOverride"]) ? condition["CustomOperand"] : condition["Operand"]);
                condition["Name"] = operand + " " + JsonValues.AsText(condition["Operator"]) + " " + JsonValues.AsText(condition["Value"]);
            }
            foreach (JsonObject action in (rule["Actions"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (JsonValues.IsTruthy(action["Name"])) continue;
                string target = JsonValues.AsText(JsonValues.IsTruthy(action["ManualOverride"]) ? action["CustomTarget"] : action["Target"]);
                action["Name"] = target + " " + WithoutTypeHint(JsonValues.AsText(action["Operator"])) + " " + JsonValues.AsText(action["Value"]);
            }
        }
        return copy;
    }

    /// <summary>"Multiply [int, float]" gives "Multiply": the part in brackets is a hint for the user, not part of the name.</summary>
    private static string WithoutTypeHint(string operatorName)
    {
        int bracket = operatorName.IndexOf('[', StringComparison.Ordinal);
        return bracket < 0 ? operatorName : operatorName[..bracket].TrimEnd(' ', '\t', '\r', '\n');
    }
}

/// <summary>A file that is not a mod or a backup. The message says why, in the HTML app's words.</summary>
/// <param name="message">Why.</param>
/// <param name="problem">What .NET found wrong with its text; null for a text that is fine and no mod.</param>
public sealed class ModFileException(string message, Exception? problem = null) : Exception(message, problem);
