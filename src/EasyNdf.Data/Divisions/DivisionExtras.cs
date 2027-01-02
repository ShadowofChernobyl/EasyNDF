using System.Text.Json.Nodes;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// What the Armory presets' export writes besides NDF: the divisions' texts, into the mod's UNITS.csv (where the game
/// looks a division's name up), and pictures of the user's own, copied where the game keeps emblems. UNITS.csv is a file
/// on the Files tab like the others, and the export writes a new one with the texts; the pictures go into the export
/// folder's GameData folder, the one the exported Divisions.ndf is in.
/// </summary>
public static class DivisionExtras
{
    /// <summary>
    /// The mod's dictionary file the divisions' texts go into: the game stops with "No string found for token ... in
    /// dictionary list 'UNITS'" when a division's name is not in it.
    /// </summary>
    public const string NamesFile = "UNITS.csv";

    /// <summary>
    /// Steel Division 2's dictionary file for a mod's texts: one MODDING.csv, in GameData\Localisation itself, serves
    /// every dictionary of the game (see the Steel Division 2 notes, section 1.4).
    /// </summary>
    public const string SteelDivisionNamesFile = "MODDING.csv";

    /// <summary>The dictionary file the Armory's texts go into for a game: WARNO's UNITS.csv, Steel Division 2's MODDING.csv.</summary>
    public static string NamesFileOf(GameTitle game) => game == GameTitle.SteelDivision2 ? SteelDivisionNamesFile : NamesFile;

    /// <summary>
    /// WARNO's dictionaries for its screens' texts, outside a battle and in one: an Armory tab's name and tooltip are
    /// looked up in these, not in UNITS.csv (the game stops at its menu on a tab name it finds in neither).
    /// </summary>
    public static IReadOnlyList<string> InterfaceFiles { get; } = ["INTERFACE_OUTGAME.csv", "INTERFACE_INGAME.csv"];

    /// <summary>Whether a file is one of WARNO's two dictionaries for its screens' texts (<see cref="InterfaceFiles"/>).</summary>
    public static bool IsInterfaceFile(string fileName, GameTitle game) =>
        game == GameTitle.Warno && InterfaceFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a file is a dictionary the Armory's texts go into for a game: its names file (<see cref="NamesFileOf"/>)
    /// or, for the tabs' texts, one of WARNO's interface dictionaries.
    /// </summary>
    public static bool IsNamesFile(string fileName, GameTitle game) =>
        string.Equals(fileName, NamesFileOf(game), StringComparison.OrdinalIgnoreCase) || IsInterfaceFile(fileName, game);

    /// <summary>The dictionaries the Armory presets' rules give texts to: the names file, and the interface dictionaries for tab texts.</summary>
    public static List<string> NamesFilesNeeded(IEnumerable<JsonNode?> rules, GameTitle game)
    {
        var files = new List<string>();
        List<JsonNode?> all = [.. rules];
        if (all.Any(NeedsNamesFile)) files.Add(NamesFileOf(game));
        if (game == GameTitle.Warno && all.Any(GivesTabTexts)) files.AddRange(InterfaceFiles);
        return files;
    }

    /// <summary>Whether a rule gives texts to a dictionary of this name: the interface dictionaries take the tab rules', the names file the others'.</summary>
    public static bool NeedsNamesFile(JsonNode? rule, string fileName) =>
        InterfaceFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase) ? GivesTabTexts(rule) : NeedsNamesFile(rule);

    /// <summary>The texts the rules give a dictionary of this name (see <see cref="NeedsNamesFile(JsonNode?, string)"/>).</summary>
    public static List<DictionaryText> ArmoryTextsOf(IEnumerable<JsonNode?> rules, string fileName)
    {
        if (!InterfaceFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase)) return ArmoryTextsOf(rules);
        var texts = new List<DictionaryText>();
        foreach (JsonNode? rule in RulesThatAreOn(rules))
        {
            if (JsonValues.IsFalse(rule["Enabled"])) continue;
            // an Armory Text rule for this dictionary: its lines, as the Mods tab shows them
            if (ArmoryFileAndTextRules.FilesWrittenBy(rule).Contains(fileName, StringComparer.OrdinalIgnoreCase))
            {
                foreach (DictionaryText line in FileAndTextRules.LinesOf(JsonValues.AsText(rule["Params"]?[FileAndTextRules.LinesKey])))
                    if (texts.All(each => each.Token != line.Token)) texts.Add(line);
                continue;
            }
            if (!GivesTabTexts(rule) || ArmoryFileAndTextRules.TextsInRule(rule)) continue;
            foreach ((string token, JsonNode? text) in (JsonObject)rule[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey]!)
                if (texts.All(each => each.Token != token)) texts.Add(new DictionaryText(token, (string?)text ?? ""));
        }
        return texts;
    }

    /// <summary>
    /// Whether a rule is for an Armory tab's name and tooltip (<see cref="TabChangeRules"/>), a nation's or an ability's
    /// button (<see cref="Units.OnOrder"/>), and keeps texts for them.
    /// </summary>
    private static bool GivesTabTexts(JsonNode? rule) =>
        ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey]) is string change && (change.StartsWith("Tab:", StringComparison.Ordinal) || change.StartsWith(NationChangeRules.ChangePrefix, StringComparison.Ordinal)
            || change.StartsWith(Units.AbilityChangeRules.ChangePrefix, StringComparison.Ordinal) || change.StartsWith(Weapons.WeaponTraitChangeRules.ChangePrefix, StringComparison.Ordinal))
        && rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.TextsKey] is JsonObject { Count: > 0 }
        || ArmoryFileAndTextRules.FilesWrittenBy(rule).Any(file => InterfaceFiles.Contains(file, StringComparer.OrdinalIgnoreCase));

    /// <summary>What was copied, or why not.</summary>
    /// <param name="Pictures">How many pictures were copied.</param>
    /// <param name="Problem">What stopped some of it; "" when nothing did.</param>
    /// <param name="Emblems">How many of them are division emblems; the others are units' card pictures.</param>
    public sealed record Outcome(int Pictures, string Problem, int Emblems = 0, int ModelFiles = 0)
    {
        /// <summary>WARNO division emblems written, each its full path: the app makes them square (its emblems all are).</summary>
        public IReadOnlyList<string> WarnoEmblems { get; init; } = [];

        /// <summary>How many of the pictures are icons: a specialty's or a weapon trait's.</summary>
        public int Icons { get; init; }
    }

    /// <summary>
    /// Copies the pictures of the Armory presets' rules that are on into the GameData folder of a file of theirs just
    /// exported, where the game looks for them.
    /// </summary>
    /// <param name="rules">The Armory presets' rules.</param>
    /// <param name="exportedFile">Where the file was exported, such as ".../Export/GameData/Generated/Gameplay/Decks/Divisions.ndf".</param>
    /// <param name="pictureFolders">The folders the app keeps chosen pictures in (<see cref="AppFolders.PictureFoldersOf"/>); a picture anywhere else is not copied.</param>
    /// <param name="noGameData">The problem to give when no GameData folder holds it, with {path} for where it was written.</param>
    /// <param name="pictureMissing">The problem to give for a picture that is no longer where it was chosen, with {path} for it.</param>
    public static Outcome CopyPictures(IEnumerable<JsonNode?> rules, string exportedFile, IReadOnlyList<string> pictureFolders, string noGameData, string pictureMissing)
    {
        if (!rules.Any(HasPicture)) return new Outcome(0, "");
        string? gameData = GameDataFolderOf(exportedFile);
        if (gameData is null) return new Outcome(0, noGameData.Replace("{path}", exportedFile, StringComparison.Ordinal));
        var missing = new List<string>();
        var warnoEmblems = new List<string>();
        int pictures = CopyPicturesInto(gameData, rules, pictureFolders, missing, warnoEmblems, out int emblems, out int modelFiles, out int icons);
        if (modelFiles > 0) DeclareMeshPack(gameData, rules);
        return new Outcome(pictures, string.Join(" ", missing.Select(path => pictureMissing.Replace("{path}", path, StringComparison.Ordinal))), emblems, modelFiles)
        {
            WarnoEmblems = warnoEmblems, Icons = icons,
        };
    }

    /// <summary>
    /// Makes sure a mod with models of its own loads them: the game's mod tools build a mod's models into its own mesh
    /// pack (Gen/MeshPack/&lt;mod&gt;/Mesh_All.spk), which the game loads only when the mod declares it in
    /// GameData/ResourcePacks/&lt;mod&gt;/ResourcePacks.ndf, as the tools' CreateAssetDefinitionFiles writes it. Written
    /// when the mod has none; one the mod has is left as it is, unless the rule for it (<see cref="PackFileKey"/>) was made
    /// editable: the text is the user's then.
    /// </summary>
    /// <param name="rules">The Armory presets' rules, whose rule for it gives its text; none for a mod saved before it had one.</param>
    public static void DeclareMeshPack(string gameData, IEnumerable<JsonNode?>? rules = null)
    {
        string? modName = Path.GetFileName(Path.GetDirectoryName(gameData));
        if (string.IsNullOrEmpty(modName)) return;
        string folder = Path.Combine(gameData, "ResourcePacks", modName);
        string file = Path.Combine(folder, PackFile);
        if (!WritesMeshPack(file, [.. rules ?? []], out JsonNode? rule)) return;
        Directory.CreateDirectory(folder);
        string text = rule is null ? MeshPackText : JsonValues.AsText(rule["Params"]?["Text"]);
        File.WriteAllText(file, "\n" + text.Trim().Replace(ModFolderBlank, modName, StringComparison.Ordinal) + "\n");
    }

    /// <summary>Whether the export writes a mod's mesh pack declaration to a file, and the rule that gives its text; null for a mod saved before it had one.</summary>
    private static bool WritesMeshPack(string file, IReadOnlyList<JsonNode?> rules, out JsonNode? rule)
    {
        rule = RulesThatAreOn(rules).LastOrDefault(DeclaresMeshPack);
        // switched off, it is left out
        if (rule is null && rules.Any(DeclaresMeshPack)) return false;
        return !File.Exists(file) || (rule is not null && !ArmoryPresets.IsLocked(rule));
    }

    /// <summary>The file a mod with 3D models of its own declares its mesh pack in.</summary>
    public const string PackFile = "ResourcePacks.ndf";

    /// <summary>
    /// The key, under the Armory's, of the rule for that file: where the export makes it. The game's files have none for the
    /// mod, so the rule runs on no file of the Files tab and has no <see cref="DivisionChangeRules.FileKey"/>.
    /// </summary>
    public const string PackFileKey = "MakesFile";

    /// <summary>What stands for the mod's folder in the rule's text: it is known at export.</summary>
    public const string ModFolderBlank = "{mod}";

    /// <summary>The declaration of a mod's mesh pack, as the game's mod tools write it.</summary>
    public const string MeshPackText = """
        unnamed TResourcePackLoader
        (
            Packs =
            [
                TResourceDescriptorMeshPack
                (
                    PackName = "Base"
                    PackRelativePath = "MeshPack/{mod}/Mesh_All.spk"
                ),
                TResourceDescriptorProxyPack
                (
                    PackName = "Base"
                    PackRelativePath = "TextureProxy/{mod}/Mesh_All.ndfbin"
                ),
            ]
        )
        """;

    /// <summary>Whether a rule is the one for a mod's mesh pack.</summary>
    public static bool DeclaresMeshPack(JsonNode? rule) => rule?[DivisionChangeRules.ArmoryKey]?[PackFileKey] is not null;

    /// <summary>
    /// Whether a rule of the Armory presets gives texts that go into the game's dictionary (<see cref="NamesFileOf"/>):
    /// a division's or a unit's name, a new division's summary and history, or an Official Battlegroup's name.
    /// </summary>
    public static bool NeedsNamesFile(JsonNode? rule) =>
        (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ShowsKey] == "Name"
        || (rule?["Actions"] as JsonArray ?? []).Any(action => IsTextTarget((string?)action?["Target"]) || SetsKeptToken(rule, action))
        || (KeepsItsTexts(rule) && rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.TextsKey] is JsonObject { Count: > 0 })
        || ArmoryFileAndTextRules.FilesWrittenBy(rule).Any(file => !InterfaceFiles.Contains(file, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Whether a rule's target is a text token whose text goes into the dictionary: a unit's name is one too, and Steel
    /// Division 2's division description (DivisionDescription, its SummaryTextToken).
    /// </summary>
    private static bool IsTextTarget(string? target) => target is "SummaryTextToken" or "HistoryTextToken" or "DeckName" or "NameToken" or SteelDivisionDivisions.SummaryProperty;

    /// <summary>
    /// Whether an action sets a token the rule keeps a text for, whatever it targets: a Steel Division 2 defense's name
    /// is its interface module's Name.
    /// </summary>
    private static bool SetsKeptToken(JsonNode? rule, JsonNode? action) =>
        rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.TextsKey] is JsonObject kept
        && ((string?)action?["Value"] ?? "").Trim('\'', '"', ' ') is { Length: > 0 } token && kept.ContainsKey(token);

    /// <summary>Whether a rule adds a descriptor: its texts are kept by token, as it has no action to name them.</summary>
    private static bool IsAddRule(JsonNode? rule) => (string?)rule?["Kind"] == "Add";

    /// <summary>
    /// Whether every text a rule keeps by token goes into the names file: a rule that adds a descriptor, and a
    /// specialty's entry (its tokens are inside the value it inserts, not an action's whole value).
    /// </summary>
    private static bool KeepsItsTexts(JsonNode? rule) => (IsAddRule(rule) && !Units.AbilityChangeRules.IsAbilityRule(rule) && !Weapons.WeaponTraitChangeRules.IsTraitRule(rule)) || Units.SpecialtyChangeRules.IsSpecialtyRule(rule);

    /// <summary>
    /// A UNITS.csv with the texts of the Armory presets' rules that are on: a line "TOKEN";"Text" for each, as the
    /// game writes them, in place of a line of the same token, after the file's other lines. The file's own line
    /// endings are kept; an empty file gets the game's heading line.
    /// </summary>
    /// <param name="csvText">The UNITS.csv on the Files tab, as it is.</param>
    /// <param name="rules">The Armory presets' rules.</param>
    /// <returns>The new file's text, and how many texts it was given.</returns>
    public static (string Text, int Count) WithNames(string csvText, IEnumerable<JsonNode?> rules) => WithTexts(csvText, ArmoryTextsOf(rules));

    /// <summary>
    /// A dictionary file (UNITS.csv, INTERFACE_OUTGAME.csv...) with the given texts: a line "TOKEN";"Text" for each, as
    /// the game writes them, in place of a line of the same token, after the file's other lines. A token given twice
    /// takes the later text, as a lower mod wins. The file's own line endings are kept; an empty file gets the game's
    /// heading line. A file whose heading line has more columns, as Steel Division 2's MODDING.csv, gets lines with as
    /// many (<see cref="TextLine"/>).
    /// </summary>
    /// <param name="csvText">The dictionary file on the Files tab, as it is.</param>
    /// <param name="texts">The texts, in the order the rules giving them run.</param>
    /// <param name="game">The game the file is for: an empty file gets its heading line; WARNO when not given.</param>
    /// <returns>The new file's text, and how many texts it was given.</returns>
    public static (string Text, int Count) WithTexts(string csvText, IReadOnlyList<DictionaryText> texts, GameTitle? game = null)
    {
        var byToken = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new List<DictionaryText>();
        foreach (DictionaryText text in texts)
        {
            if (byToken.TryGetValue(text.Token, out int at)) names[at] = text;
            else
            {
                byToken[text.Token] = names.Count;
                names.Add(text);
            }
        }
        string existing = csvText.Trim() == "" ? EmptyDictionaryOf(game) : csvText;
        string lineBreak = existing.Contains("\r\n", StringComparison.Ordinal) || !existing.Contains('\n') ? "\r\n" : "\n";
        List<string> lines = [.. existing.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line != "")];
        string[]? headings = lines.Count > 0 && lines[0].Split(';')[0].Trim('"') == "TOKEN" ? lines[0].Split(';') : null;
        lines.RemoveAll(line => byToken.ContainsKey(line.Split(';')[0].Trim('"')));
        lines.AddRange(names.Select(name => TextLine(name, headings)));
        return (string.Join(lineBreak, lines) + lineBreak, names.Count);
    }

    /// <summary>
    /// A new dictionary file's heading line, as the game's own: WARNO's UNITS.csv has two columns, with Windows line
    /// endings; Steel Division 2's MODDING.csv has seven, with a line feed alone, as its CreateNewMod makes it.
    /// </summary>
    private static string EmptyDictionaryOf(GameTitle? game) => game == GameTitle.SteelDivision2
        ? "\"TOKEN\";\"COMMENT\";\"DO NOT TRANSLATE\";CONSTRAINT;\"REFTEXT\";\"CLASSEMENT\";\"ExisteDansSlayer\"\n"
        : "\"TOKEN\";\"REFTEXT\"\r\n";

    /// <summary>
    /// A text's line: "TOKEN";"Text" for a file of two columns, or with no heading line. A file with more columns gets
    /// the token under TOKEN, the text under REFTEXT and the other columns left empty, each quoted when its heading is:
    /// "TOKEN";"";"";;"Text";"";"" in Steel Division 2's MODDING.csv.
    /// </summary>
    /// <param name="text">The token and its text.</param>
    /// <param name="headings">The file's heading line, split into its columns; null when it has none.</param>
    private static string TextLine(DictionaryText text, string[]? headings)
    {
        int textColumn = headings is null ? -1 : Array.FindIndex(headings, heading => heading.Trim('"') == "REFTEXT");
        if (headings is null || headings.Length <= 2 || textColumn < 1) return "\"" + text.Token + "\";\"" + CsvText(text.Text) + "\"";
        var columns = new List<string>();
        for (int column = 0; column < headings.Length; column++)
        {
            if (column == 0) columns.Add("\"" + text.Token + "\"");
            else if (column == textColumn) columns.Add("\"" + CsvText(text.Text) + "\"");
            // an empty column, written as its heading is: quoted or not
            else columns.Add(headings[column].StartsWith('"') ? "\"\"" : "");
        }
        return string.Join(";", columns);
    }

    /// <summary>
    /// The WARNO mod a folder is in, by the mod's folder name: the folder right under a "Mods" folder, as the game's
    /// CreateNewMod makes them ("…\WARNO\Mods\MyMod\GameData\…" is "MyMod"); null when the folder is in no mod.
    /// </summary>
    public static string? GameModOf(string folder)
    {
        string? child = null;
        for (string? at = Path.GetFullPath(folder).TrimEnd('\\', '/'); at is not null; at = Path.GetDirectoryName(at))
        {
            if (string.Equals(Path.GetFileName(at), "Mods", StringComparison.OrdinalIgnoreCase) && child is not null) return child;
            child = Path.GetFileName(at);
        }
        return null;
    }

    /// <summary>
    /// Where UNITS.csv must be written for the game to read it: in GameData\Localisation\&lt;the mod's folder name&gt;.
    /// The export keeps the folders a file was added from, which name the mod it was added from ("Test"), not the one
    /// it is for. A path with a Localisation folder has the folder under it renamed; one with only a GameData folder
    /// gets Localisation\&lt;mod&gt; under that; any other path is left as it is.
    /// </summary>
    /// <param name="path">Where the export would write the file, keeping its folders.</param>
    /// <param name="gameMod">The mod's folder name.</param>
    public static string NamesFilePathFor(string path, string gameMod)
    {
        string name = Path.GetFileName(path);
        List<string> folders = [.. Path.GetDirectoryName(path)!.Split(['\\', '/'])];
        int localisation = folders.FindLastIndex(folder => string.Equals(folder, "Localisation", StringComparison.OrdinalIgnoreCase));
        if (localisation >= 0)
        {
            folders = [.. folders.Take(localisation + 1), gameMod];
            return string.Join(Path.DirectorySeparatorChar, [.. folders, name]);
        }
        int gameData = folders.FindLastIndex(folder => string.Equals(folder, "GameData", StringComparison.OrdinalIgnoreCase));
        if (gameData >= 0) return string.Join(Path.DirectorySeparatorChar, [.. folders.Take(gameData + 1), "Localisation", gameMod, name]);
        return path;
    }

    /// <summary>The GameData folder a file sits in, at any depth; null when it is not in one.</summary>
    public static string? GameDataFolderOf(string file)
    {
        for (string? folder = Path.GetDirectoryName(file); folder is not null; folder = Path.GetDirectoryName(folder))
            if (string.Equals(Path.GetFileName(folder), "GameData", StringComparison.OrdinalIgnoreCase)) return folder;
        return null;
    }

    /// <summary>
    /// The texts the Armory presets' rules that are on give UNITS.csv: each division's token and its name, a division's
    /// summary and history, and an Official Battlegroup's name.
    /// </summary>
    public static List<DictionaryText> ArmoryTextsOf(IEnumerable<JsonNode?> rules)
    {
        var names = new List<DictionaryText>();
        foreach (JsonNode? rule in RulesThatAreOn(rules))
        {
            if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || (string?)armory[DivisionChangeRules.ShowsKey] != "Name") continue;
            if (JsonValues.IsFalse(rule["Enabled"]) || ArmoryFileAndTextRules.TextsInRule(rule)) continue;
            // the token as the rule sets it, so a rule made editable and changed by hand is followed
            string? token = (rule["Actions"] as JsonArray ?? [])
                .Where(action => (string?)action?["Target"] == "DivisionName")
                .Select(action => ((string?)action?["Value"] ?? "").Trim('\'', '"', ' '))
                .FirstOrDefault(value => value != "");
            string text = (string?)armory[DivisionChangeRules.NameTextKey] ?? "";
            if (token is not null && text != "") names.Add(new DictionaryText(token, text));
        }
        // a division's summary and history, and an Official Battlegroup's name: the texts the rule keeps by token; a
        // token a rule sets with no text kept (one made before texts were kept) gets an empty line, so the game still
        // finds it. A rule that adds a descriptor (a new division's deck) sets no token by an action: its own are kept.
        foreach (JsonNode? rule in RulesThatAreOn(rules))
        {
            if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || JsonValues.IsFalse(rule["Enabled"])) continue;
            // an Armory Text rule (ArmoryFileAndTextRules): its lines, in place of the texts of the rule before it
            if (ArmoryFileAndTextRules.FilesWrittenBy(rule).Any(file => !InterfaceFiles.Contains(file, StringComparer.OrdinalIgnoreCase)))
            {
                foreach (DictionaryText line in FileAndTextRules.LinesOf(JsonValues.AsText(rule["Params"]?[FileAndTextRules.LinesKey])))
                    if (names.All(name => name.Token != line.Token)) names.Add(line);
                continue;
            }
            if (ArmoryFileAndTextRules.TextsInRule(rule)) continue;
            JsonObject kept = armory[DivisionChangeRules.TextsKey] as JsonObject ?? [];
            if (KeepsItsTexts(rule))
                foreach ((string token, JsonNode? text) in kept)
                    if (names.All(name => name.Token != token)) names.Add(new DictionaryText(token, (string?)text ?? ""));
            foreach (JsonNode? action in rule["Actions"] as JsonArray ?? [])
            {
                if (!IsTextTarget((string?)action?["Target"]) && !SetsKeptToken(rule, action)) continue;
                string token = ((string?)action?["Value"] ?? "").Trim('\'', '"', ' ');
                if (token != "" && names.All(name => name.Token != token)) names.Add(new DictionaryText(token, (string?)kept[token] ?? ""));
            }
        }
        return names;
    }

    /// <summary>
    /// The texts a dictionary file gives, each token with its text: "TOKEN";"Text" lines, or with more columns the one
    /// under REFTEXT (Steel Division 2's MODDING.csv). The heading line and lines with no text are left out.
    /// </summary>
    /// <param name="csvText">A dictionary file such as a mod's UNITS.csv.</param>
    public static IEnumerable<(string Token, string Text)> TextsIn(string csvText)
    {
        int textColumn = 1;
        foreach (string raw in csvText.Split('\n'))
        {
            string[] columns = raw.TrimEnd('\r').Split(';');
            string token = columns[0].Trim().Trim('"');
            if (token == "TOKEN")
            {
                int found = Array.FindIndex(columns, heading => heading.Trim().Trim('"') == "REFTEXT");
                if (found > 0) textColumn = found;
                continue;
            }
            if (token == "" || columns.Length <= textColumn) continue;
            string text = columns[textColumn].Trim();
            if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
            if (text.Trim() != "") yield return (token, text);
        }
    }

    /// <summary>
    /// A text as a dictionary line holds it: its own ";", quotes and line breaks would break the file's columns, so
    /// ";" becomes ",", a double quote two single ones, and a line break a space.
    /// </summary>
    internal static string CsvText(string text) =>
        text.Replace(';', ',').Replace("\"", "''", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' ').Trim();

    /// <summary>The pictures of the user's own the rules copy into the mod, each once, of those in the app's picture folders.</summary>
    /// <param name="rules">The Armory presets' rules.</param>
    /// <param name="pictureFolders">The folders the app keeps chosen pictures in (<see cref="AppFolders.PictureFoldersOf"/>).</param>
    public static IEnumerable<string> PictureFiles(IEnumerable<JsonNode?> rules, IReadOnlyList<string> pictureFolders) =>
        RulesThatAreOn(rules).Where(rule => !ArmoryFileAndTextRules.FilesInRule(rule)).Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PictureFileKey]).OfType<string>()
            .Select(picture => Located(picture, pictureFolders)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Where a picture a rule names is on this computer: at its path, in one of the app's picture folders, or, once moved
    /// into a mod's folder (or for a mod made on another computer), found there by its name; null when it is in none.
    /// </summary>
    internal static string? Located(string picture, IReadOnlyList<string> pictureFolders)
    {
        try
        {
            if (IsInsideOneOf(picture, pictureFolders) && File.Exists(picture)) return picture;
            return ModFileViews.PictureFinder?.Invoke(Path.GetFileName(picture));
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>
    /// The rules that are on, as the engine runs them: switched on themselves, and not under a group heading that is
    /// switched off. A division's names and pictures were written even with its group switched off.
    /// </summary>
    public static IEnumerable<JsonNode> RulesThatAreOn(IEnumerable<JsonNode?> rules)
    {
        bool groupIsOn = true;
        foreach (JsonNode? rule in rules)
            if (IsOn(rule, ref groupIsOn)) yield return rule!;
    }

    /// <summary>Whether a rule is on, the rules before it gone through in turn; a group heading, which is not a rule, starts its group.</summary>
    private static bool IsOn(JsonNode? rule, ref bool groupIsOn)
    {
        if (rule is null) return false;
        if ((string?)rule["Kind"] == "Group")
        {
            groupIsOn = !JsonValues.IsFalse(rule["Enabled"]);
            return false;
        }
        // a rule after a group's box: the group ended above it
        if (JsonValues.IsTruthy(rule["OutOfGroup"])) groupIsOn = true;
        return groupIsOn && !JsonValues.IsFalse(rule["Enabled"]);
    }

    /// <summary><see cref="RulesThatAreOn(IEnumerable{JsonNode?})"/>, for one rule set of several read one after the other as one list.</summary>
    /// <param name="rules">The rule set's rules.</param>
    /// <param name="groupIsOn">Whether the last group of the rule sets before is on; true for the first.</param>
    /// <param name="lastGroupIsOn">Whether its last group is on, for the rule set after.</param>
    public static List<JsonNode> RulesThatAreOn(IEnumerable<JsonNode?> rules, bool groupIsOn, out bool lastGroupIsOn)
    {
        var on = new List<JsonNode>();
        foreach (JsonNode? rule in rules)
            if (IsOn(rule, ref groupIsOn)) on.Add(rule!);
        lastGroupIsOn = groupIsOn;
        return on;
    }

    /// <summary>The files the rules that give pictures of the user's own are for, such as Divisions.ndf; the pictures go into the GameData folder their export is in.</summary>
    public static HashSet<string> FilesWithPictures(IEnumerable<JsonNode?> rules) =>
        new(RulesThatAreOn(rules).Where(HasPicture).Select(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey]).OfType<string>(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a rule gives a picture of the user's own to copy.</summary>
    private static bool HasPicture(JsonNode? rule) => !ArmoryFileAndTextRules.FilesInRule(rule) &&
        (rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PictureFileKey] is not null || rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.CarriedFilesKey] is JsonArray);

    /// <summary>
    /// The files a rule copies into the mod besides a picture (a unit's own 3D model and its pictures, see
    /// <see cref="Units.OwnModel"/>): each the file the app keeps, and its place under GameData.
    /// </summary>
    public static IEnumerable<(string File, string Path)> CarriedFiles(JsonNode? rule) =>
        (rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.CarriedFilesKey] as JsonArray ?? [])
            .Select(file => ((string?)file?["File"], (string?)file?["Path"])).Where(file => file.Item1 is not null && file.Item2 is not null).Select(file => (file.Item1!, file.Item2!));


    /// <summary>
    /// The 3D model files of the user's own the rules that are on copy without a File rule of their own (see
    /// <see cref="CarriedFiles"/>): each its place under GameData, and the file on this computer; those missing are left out.
    /// </summary>
    public static IEnumerable<(string Path, string OnDisk)> CarriedFilesOnDisk(IEnumerable<JsonNode?> rules, IReadOnlyList<string> pictureFolders)
    {
        foreach (JsonNode rule in RulesThatAreOn(rules))
        {
            if (ArmoryFileAndTextRules.FilesInRule(rule)) continue;
            foreach ((string file, string place) in CarriedFiles(rule))
                if (Located(file, pictureFolders) is string onDisk) yield return (place, onDisk);
        }
    }

    /// <summary>
    /// Copies the pictures of the user's own that the rules that are on give, where they say. Returns how many, and
    /// how many of them are division emblems.
    /// </summary>
    /// <summary>
    /// The files <see cref="CopyPictures"/> would write into a GameData folder, without copying: each its place, and
    /// the file it is copied from (null when it is missing). For the Export window's list of what will be written.
    /// </summary>
    public static List<(string Target, string? From)> PlannedPictures(IEnumerable<JsonNode?> rules, string gameData, IReadOnlyList<string> pictureFolders)
    {
        var planned = new List<(string, string?)>();
        bool models = false;
        List<JsonNode?> all = [.. rules];
        foreach (JsonNode? rule in RulesThatAreOn(all))
        {
            if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || JsonValues.IsFalse(rule["Enabled"]) || ArmoryFileAndTextRules.FilesInRule(rule)) continue;
            foreach ((string file, string place) in CarriedFiles(rule))
                if (TargetUnder(gameData, place) is string to)
                {
                    planned.Add((to, Located(file, pictureFolders)));
                    models = true;
                }
            if ((string?)armory[DivisionChangeRules.PictureFileKey] is string picture && (string?)armory[DivisionChangeRules.PicturePathKey] is string path
                && PictureTargetOf(gameData, path) is string target)
                planned.Add((target, Located(picture, pictureFolders)));
        }
        // the mesh pack's declaration, written when the mod has none (DeclareMeshPack)
        if (models && Path.GetFileName(Path.GetDirectoryName(gameData)) is { Length: > 0 } modName
            && Path.Combine(gameData, "ResourcePacks", modName, PackFile) is var declared && WritesMeshPack(declared, all, out _))
            planned.Add((declared, null));
        return planned;
    }

    private static int CopyPicturesInto(string gameData, IEnumerable<JsonNode?> rules, IReadOnlyList<string> pictureFolders, List<string> missing, List<string> warnoEmblems, out int emblems, out int modelFiles, out int icons)
    {
        int copied = 0;
        emblems = 0;
        icons = 0;
        modelFiles = 0;
        foreach (JsonNode? rule in RulesThatAreOn(rules))
        {
            if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory || JsonValues.IsFalse(rule["Enabled"])) continue;
            // copied by its own File rule, which follows it (ArmoryFileAndTextRules)
            if (ArmoryFileAndTextRules.FilesInRule(rule)) continue;
            // a unit's own model and its pictures, copied as they are: they are not card pictures to make ready
            foreach ((string file, string place) in CarriedFiles(rule))
            {
                if (Located(file, pictureFolders) is not string foundFile)
                {
                    missing.Add(file);
                    continue;
                }
                if (TargetUnder(gameData, place) is not string to) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                WritableCopies.Copy(foundFile, to);
                modelFiles++;
            }
            if ((string?)armory[DivisionChangeRules.PictureFileKey] is not string picture || (string?)armory[DivisionChangeRules.PicturePathKey] is not string path) continue;
            // a mod file shared by someone else names pictures on their computer: one outside the app's own picture
            // folders is never copied, so a mod file cannot put any file the user can read into the mod
            if (Located(picture, pictureFolders) is not string found)
            {
                missing.Add(picture);
                continue;
            }
            if (PictureTargetOf(gameData, path) is not string target) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            WritableCopies.Copy(found, target);
            copied++;
            bool warnoEmblem = path.StartsWith(DivisionChangeRules.EmblemFolder, StringComparison.OrdinalIgnoreCase);
            if (warnoEmblem) warnoEmblems.Add(target);
            if (path.StartsWith(Units.SpecialtyChangeRules.IconFolder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Weapons.WeaponTraitChangeRules.IconFolder, StringComparison.OrdinalIgnoreCase)) icons++;
            if (warnoEmblem || path.StartsWith(DivisionChangeRules.SteelDivisionEmblemFolder, StringComparison.OrdinalIgnoreCase)) emblems++;
        }
        return copied;
    }

    /// <summary>
    /// Where a picture a rule gives goes: under GameData (WARNO's "Assets/2D/..."), or, for a path that starts with
    /// AssetsModding (Steel Division 2's pictures of a mod's own, <see cref="Units.UnitChangeRules.AssetsModdingFolder"/>),
    /// in the mod's AssetsModding folder beside GameData. Null for a path that is not a plain relative one.
    /// </summary>
    internal static string? PictureTargetOf(string gameData, string picturePath)
    {
        string first = picturePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (string.Equals(first, Units.UnitChangeRules.AssetsModdingFolder, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(gameData) is string modFolder)
            return TargetUnder(modFolder, picturePath);
        return TargetUnder(gameData, picturePath);
    }

    /// <summary>
    /// Where a picture goes under GameData, from the path a rule gives it ("Assets/2D/..."); null when the path is not a
    /// plain relative one, such as "../x.png" or "C:/x.png", which a mod file could give to write or delete files
    /// elsewhere.
    /// </summary>
    internal static string? TargetUnder(string gameData, string picturePath)
    {
        string[] folders = picturePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (folders.Length == 0 || picturePath.Contains(':', StringComparison.Ordinal)) return null;
        if (folders.Any(folder => folder == ".." || folder == ".")) return null;
        string target = Path.Combine([gameData, .. folders]);
        return IsInsideOneOf(target, [gameData]) ? target : null;
    }

    /// <summary>Whether a file lies inside one of the folders, once ".." and the like are worked out.</summary>
    internal static bool IsInsideOneOf(string file, IReadOnlyList<string> folders)
    {
        string fullFile = Path.GetFullPath(file);
        foreach (string folder in folders)
        {
            string fullFolder = Path.GetFullPath(folder);
            if (!Path.EndsInDirectorySeparator(fullFolder)) fullFolder += Path.DirectorySeparatorChar;
            if (fullFile.StartsWith(fullFolder, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

/// <summary>A text for a dictionary file such as UNITS.csv: its token, and the text the game shows.</summary>
/// <param name="Token">The token NDF files name it by, such as "YSM_UNIT_NAME".</param>
/// <param name="Text">The text.</param>
public sealed record DictionaryText(string Token, string Text);
