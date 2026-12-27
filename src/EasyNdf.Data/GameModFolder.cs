using System.Text.RegularExpressions;

namespace EasyNdf.Data;

/// <summary>
/// A mod in a game's own Mods folder, which the game's scripts can generate and launch: the folder holding
/// GenerateMod.bat, two folders under the game's exe (as the scripts expect: ..\..\WARNO.exe). Steel Division 2's
/// script names no game: it runs ModGen.exe beside SteelDivision2.exe.
/// </summary>
/// <param name="Folder">The mod's folder, such as ...\WARNO\Mods\MyMod.</param>
/// <param name="Name">Its folder name, which the scripts pass to the game.</param>
/// <param name="Script">Its GenerateMod.bat.</param>
/// <param name="GameExe">The game's exe, such as ...\WARNO\WARNO.exe.</param>
/// <param name="GameName">The game's name as the script sets it (GAME_NAME), such as WARNO.</param>
public sealed record GameModFolder(string Folder, string Name, string Script, string GameExe, string GameName)
{
    /// <summary>The script that generates a mod, in the mod's folder.</summary>
    public const string ScriptName = "GenerateMod.bat";

    /// <summary>The line the game's generator prints once the mod and its assets are generated (WARNO's ends with "!").</summary>
    public const string SuccessLine = "Mod Generation Success";

    /// <summary>The games whose scripts name none, by their exe beside the Mods folder, and the name each is shown by.</summary>
    private static readonly (string Exe, string Game)[] UnnamedGames = [("WARNO.exe", "WARNO"), ("SteelDivision2.exe", "Steel Division 2")];

    /// <summary>
    /// Whether it is a Steel Division 2 mod: the game takes no mod option, so the mod is switched on in its mod list's
    /// Config.ini before it starts (<see cref="SwitchOnInGame"/>).
    /// </summary>
    public bool IsSteelDivision2 => string.Equals(Path.GetFileName(GameExe), "SteelDivision2.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The mod a path is in (a file written, or a folder): the nearest folder above it, or itself, that holds
    /// GenerateMod.bat with the game's exe two folders up; null when there is none.
    /// </summary>
    public static GameModFolder? Of(string path)
    {
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        for (string? folder = Directory.Exists(full) ? full : Path.GetDirectoryName(full); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            string script = Path.Combine(folder, ScriptName);
            if (!File.Exists(script)) continue;
            string? gameFolder = Path.GetDirectoryName(Path.GetDirectoryName(folder));
            if (gameFolder is null) return null;
            if (NamedGameIn(script) is string game)
            {
                string exe = Path.Combine(gameFolder, game + ".exe");
                return File.Exists(exe) ? new GameModFolder(folder, Path.GetFileName(folder), script, exe, game) : null;
            }
            foreach ((string exe, string name) in UnnamedGames)
                if (File.Exists(Path.Combine(gameFolder, exe))) return new GameModFolder(folder, Path.GetFileName(folder), script, Path.Combine(gameFolder, exe), name);
            return null;
        }
        return null;
    }

    /// <summary>The game the script is for: its "set GAME_NAME=..." line; WARNO when it has none.</summary>
    public static string GameNameIn(string script) => NamedGameIn(script) ?? "WARNO";

    /// <summary>The game the script names in its "set GAME_NAME=..." line; null when it names none.</summary>
    private static string? NamedGameIn(string script)
    {
        try
        {
            foreach (string line in File.ReadLines(script))
                if (Regex.Match(line, @"^\s*set\s+GAME_NAME\s*=\s*(\S+)", RegexOptions.IgnoreCase) is { Success: true } found)
                    return found.Groups[1].Value.Trim('"');
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>
    /// Whether a run of the script went well, from its output: it said it succeeded, and nothing after says an error.
    /// (The script ends with PAUSE, so its exit code is PAUSE's, not the generation's.)
    /// </summary>
    public static bool Succeeded(IEnumerable<string> output)
    {
        bool succeeded = false;
        foreach (string line in output)
        {
            string text = line.TrimStart();
            if (text.StartsWith(SuccessLine, StringComparison.Ordinal)) succeeded = true;
            else if (IsError(text)) return false;
        }
        return succeeded;
    }

    /// <summary>Whether a line of the script's output reports an error: shown in the warning colour.</summary>
    public static bool IsError(string line)
    {
        string text = line.TrimStart();
        return text.StartsWith("Error", StringComparison.Ordinal) || text.StartsWith("Fatal", StringComparison.Ordinal)
            || text.StartsWith("Traceback", StringComparison.Ordinal);
    }

    /// <summary>
    /// The game's command line to start it with the mod on, as the mod's launch scripts do; "Skip Intro" leaves out the
    /// intro films. Map mods ticked to start with it follow its name, each after a "|", as the game's own mod list writes
    /// them ("WTOArma|Helbe").
    /// </summary>
    /// <param name="with">The map mods to start with it, by name.</param>
    public string LaunchArguments(bool devMode, bool skipIntro = false, IEnumerable<string>? with = null)
    {
        if (IsSteelDivision2) return skipIntro ? "-skipintro" : "";
        List<string> mods = [Name, .. with ?? []];
        return "-activatemods \"" + string.Join("|", mods) + "\"" + (devMode ? DevModeArguments(alone: mods.Count == 1) : "") + (skipIntro ? " -skipintro" : "");
    }

    /// <summary>
    /// Dev mode's part of the command line. The mod alone starts as its LaunchGameDevMode.bat does: -rootdata switches hot
    /// reload on, which the game allows with one mod only ("Can't activate more than one mod when hot reload feature is
    /// enabled"). Beside map mods it is therefore left out, and -uselocaldata (the option of the game's
    /// LaunchGameWithLocalData.bat) takes its place: with -devmode alone a mod that adds an armor or damage family stops
    /// the start ("No writable component found: ...DevTools.txn").
    /// </summary>
    private string DevModeArguments(bool alone) => " -devmode " + (alone ? "-rootdata \"Mods/" + Name + "\"" : "-uselocaldata");

    /// <summary>The line of Steel Division 2's mod list (Saved Games\EugenSystems\SteelDivision2\mod\Config.ini) that says which mods start with it.</summary>
    private const string ActivatedModsKey = "ActivatedMods";

    /// <summary>
    /// Switches the mod on for Steel Division 2's next start, as the game's own mod list does: its Config.ini's
    /// "ActivatedMods = A|B ;..." line names it (and the other mods given, after a "|"), keeping the line's note. The
    /// game takes no -activatemods option. Null when done; else why not.
    /// </summary>
    /// <param name="with">Other mods to start with it.</param>
    public string? SwitchOnInGame(IEnumerable<string>? with = null)
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "EugenSystems",
            Path.GetFileNameWithoutExtension(GameExe), "mod", "Config.ini");
        try
        {
            string? text = File.Exists(file) ? File.ReadAllText(file) : null;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, WithActivatedMods(text, [Name, .. with ?? []]));
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return error.Message; }
    }

    /// <summary>
    /// A mod list's Config.ini with its ActivatedMods line naming the mods given, its note after ";" kept; the line is
    /// added under [Config] when there is none, and the file made when there is no text.
    /// </summary>
    public static string WithActivatedMods(string? text, IReadOnlyList<string> mods)
    {
        string names = string.Join("|", mods.Distinct(StringComparer.OrdinalIgnoreCase));
        string newLine = text?.Contains("\r\n") == true ? "\r\n" : "\n";
        string added = ActivatedModsKey + " = " + names + " ;" + newLine;
        if (string.IsNullOrEmpty(text)) return "[Config]" + newLine + added;
        var line = new Regex(@"(?m)^([ \t]*" + ActivatedModsKey + @"[ \t]*=)[^;\r\n]*(;[^\r\n]*)?");
        if (line.IsMatch(text))
            return line.Replace(text, found => found.Groups[1].Value + " " + names + " " + (found.Groups[2].Success ? found.Groups[2].Value : ";"), 1);
        Match header = Regex.Match(text, @"(?m)^[ \t]*\[Config\][ \t]*\r?$");
        if (!header.Success) return "[Config]" + newLine + added + text;
        int end = text.IndexOf('\n', header.Index);
        return end < 0 ? text + newLine + added : text[..(end + 1)] + added + text[(end + 1)..];
    }
}
