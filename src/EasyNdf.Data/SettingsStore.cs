using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EasyNdf.Data;

/// <summary>
/// The Settings folder: <c>settings.json</c> holds what the Settings tab sets, <c>state.json</c> what the app remembers
/// between sessions (the open mod, column widths, folded sections...). Both are JSON objects with the HTML app's keys.
/// <c>session.json</c> holds the file list to reopen at the next start.
/// </summary>
public sealed class SettingsStore(string settingsFolder)
{
    /// <summary>
    /// The settings the app starts with, the same as the HTML app's <c>DEF</c>. Custom themes are not here: each is a file in
    /// the Themes folder.
    /// </summary>
    public static JsonObject DefaultSettings() => new()
    {
        ["autoFit"] = true,
        ["cols"] = new JsonObject
        {
            ["order"] = new JsonArray("on", "num", "file", "size", "lines", "modified", "preset", "dir", "status"),
            ["hidden"] = new JsonArray("lines", "modified", "dir"),
        },
        ["sort"] = new JsonObject { ["id"] = "file", ["dir"] = 1 },
        ["groupFolders"] = false,
        ["exportScope"] = "changed",
        ["folderMode"] = "all",
        ["keepComments"] = true,
        ["dlOnExport"] = true,
        ["wrapRows"] = false,
        ["folderTree"] = true,
        ["dupes"] = "ask",
        ["logCap"] = 500,
        ["decimals"] = 2,
        ["stamp"] = true,
        ["eol"] = "lf",
        ["multi"] = "zip",
        ["autoAssign"] = true,
        ["confirmDelete"] = true,
        // the desktop app's own: a double-click on the empty part of a rule's condition or action list adds one
        ["theme"] = "steam",
        // the desktop app's own: the file list comes back when the app starts again. Off by default: a list left
        // from last time can hold files that are not the Source's, and the Armory would show them under its name.
        // A new name, so that a list switched on before also starts empty; the empty list offers Reopen Last List.
        ["reopenLastFiles"] = false,
        // choosing a Source lists all its files, and takes out those of the source chosen before; off, the Source
        // bar's Add Its Files lists them, as before there was this setting
        ["addSourceFiles"] = true,
        // the File Editor's scope lines and closing pairs, as in Sublime Text
        ["indentGuides"] = true,
        ["autoPairs"] = true,
        ["lineNumbers"] = true,
        ["minimap"] = true,
        ["wordWrap"] = false,
        ["reopenFile"] = true,
        // the descriptor tree shows only how files connect, unless this is on
        ["treeShowsAll"] = false,
        // exporting: the Export window's options, set there or on the Settings tab
        ["keepFolderStructure"] = true,
        ["exportZip"] = false,
        ["holdBackFailing"] = true,
        // on, the watermark window opens before each export for every mod with a watermark; off, for those set to ask
        ["updateWatermarkFirst"] = false,
        ["rememberExportFolder"] = true,
        // the desktop app's own: each Run export asks where to write the files, rather than using the folders kept
        ["askExportFolder"] = true,
        // WARNO's "remove unmodified files?" while generating: "ask" shows it, "yes" and "no" answer it
        ["removeUnmodified"] = "ask",
        ["armoryMarks"] = true,
        // the desktop app's own: under each value's name in the Armory's panes, the property it is in, in the game's files
        ["armoryFileNames"] = true,
        // the desktop app's own: the Armory starts with the side, nations and other filters it had last
        ["rememberArmoryFilters"] = true,
        [Units.ModUnit.MoveClashingSetting] = true,
        // the Armory shows the values as the mods that are on make them; off, as the source has them
        ["armoryModChanges"] = true,
        // the desktop app's own: the app redraws itself for each monitor's scaling, rather than Windows stretching it
        ["perMonitorDpi"] = true,
        ["backupOverwritten"] = false,
        ["openAfterExport"] = false,
        // the window: its size in percent, tooltips, and whether it opens where it was left
        ["uiScale"] = "100",
        ["panesScale"] = false,
        ["uiFont"] = "",
        ["codeFont"] = "",
        ["tooltips"] = true,
        // whether an installed EasyNDF looks for a newer release at start
        ["checkUpdates"] = true,
        ["askBundledModUpdate"] = true,
        ["rememberWindow"] = true,
        // how many changes Ctrl+Z can take back
        ["undoSteps"] = "60",
        // the language of the app's texts: "en", or the code of an imported language pack
        ["lang"] = "en",
        // the desktop app's own: the usage readout along the bottom of the window (Settings, Debug), and how often it updates, in seconds
        ["usageReadout"] = false,
        ["usageEvery"] = "1",
        // the desktop app's own: a log file for each session (Settings, Debug), and how many sessions' files are kept
        ["logOn"] = false,
        ["logKeep"] = "10",
        // the desktop app's own: what every rule did on the last Preview or Export, zipped in ExportLog.zip (Settings, Debug)
        ["exportLog"] = false,
    };

    /// <summary>The settings: what was saved, over the defaults (a setting added in a later version gets its default).</summary>
    public JsonObject LoadSettings() => WithDefaults(Read("settings.json"), DefaultSettings());

    /// <summary>Saves the settings.</summary>
    public void SaveSettings(JsonObject settings) => JsonFiles.Write(PathOf("settings.json"), settings);

    /// <summary>What the app remembered last time, or an empty object the first time.</summary>
    public JsonObject LoadState() => Read("state.json") ?? [];

    /// <summary>Saves what the app remembers between sessions.</summary>
    public void SaveState(JsonObject state) => JsonFiles.Write(PathOf("state.json"), state);

    /// <summary>The file list kept for the next start ("Reopen the last files"); null when none is.</summary>
    public JsonNode? LoadSession() => JsonFiles.TryRead(PathOf("session.json"));

    /// <summary>
    /// Keeps the file list for the next start, or forgets it (null). It has a file of its own, written as the app
    /// closes: kept in state.json, its thousands of rows were written again with every small thing the app remembers.
    /// </summary>
    public void SaveSession(JsonNode? session)
    {
        if (session is null) File.Delete(PathOf("session.json"));
        else JsonFiles.Write(PathOf("session.json"), session);
    }

    /// <summary>"Reset settings": the settings go back to the defaults. Mods and the rest are kept.</summary>
    public void ResetSettings() => SaveSettings(DefaultSettings());

    private JsonObject? Read(string fileName) => JsonFiles.TryRead(PathOf(fileName)) as JsonObject;

    private string PathOf(string fileName) => Path.Combine(settingsFolder, fileName);

    /// <summary>Like JavaScript's <c>Object.assign({}, defaults, saved)</c>: saved values win, one level deep.</summary>
    private static JsonObject WithDefaults(JsonObject? saved, JsonObject defaults)
    {
        if (saved is null) return defaults;
        foreach (var (key, value) in saved)
            if (KindsWithoutDefault.TryGetValue(key, out JsonValueKind kind) && InKindOf(null, value, kind) is not JsonNode) defaults.Remove(key);
            else defaults[key] = KindsWithoutDefault.ContainsKey(key) ? InKindOf(null, value, kind) : InKindOf(defaults[key], value);
        return defaults;
    }

    /// <summary>The settings that are kept only once the user has changed them, and the kind each is read as.</summary>
    private static readonly Dictionary<string, JsonValueKind> KindsWithoutDefault = new()
    {
        ["panesAuto"] = JsonValueKind.True, ["bevel"] = JsonValueKind.True, ["treadScrollbars"] = JsonValueKind.True, ["usageReadout"] = JsonValueKind.True, ["logOn"] = JsonValueKind.True,
        ["edZoom"] = JsonValueKind.Number, ["divisionListZoom"] = JsonValueKind.Number,
        ["usageEvery"] = JsonValueKind.String, ["panesSide"] = JsonValueKind.String, ["logKeep"] = JsonValueKind.String,
    };

    /// <summary>
    /// A saved value as the kind its default is, as the app reads it: a number kept as text, or the other way round, is
    /// taken over; one of another kind gives the default. Changed by hand, or kept by another version, it stopped the start.
    /// </summary>
    /// <param name="standard">The default; null for none.</param>
    /// <param name="saved">The value saved.</param>
    /// <param name="kind">The kind it is read as, where there is no default.</param>
    private static JsonNode? InKindOf(JsonNode? standard, JsonNode? saved, JsonValueKind? kind = null)
    {
        if (saved is null || (standard is null && kind is null)) return saved?.DeepClone();
        static JsonValueKind KindOf(JsonNode node) => node.GetValueKind() is JsonValueKind.False ? JsonValueKind.True : node.GetValueKind();
        JsonValueKind wanted = kind ?? KindOf(standard!), has = KindOf(saved);
        if (wanted == has) return saved.DeepClone();
        if (wanted == JsonValueKind.String && has == JsonValueKind.Number) return JsonValue.Create(saved.ToJsonString());
        if (wanted == JsonValueKind.Number && has == JsonValueKind.String && int.TryParse((string?)saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return JsonNode.Parse(number.ToString(CultureInfo.InvariantCulture)); // read, so the app can take it as a whole number or not
        if (wanted == JsonValueKind.True && has == JsonValueKind.String && bool.TryParse((string?)saved, out bool on)) return JsonValue.Create(on);
        return standard?.DeepClone();
    }
}
