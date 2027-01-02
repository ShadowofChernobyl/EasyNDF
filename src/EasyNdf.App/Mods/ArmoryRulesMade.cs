using System.Text.Json.Nodes;

namespace EasyNdf.App.Mods;

/// <summary>
/// Which version of the app last made each mod's Armory rules, kept in the app's state by the mod's name. A mod keeps
/// the rules it was saved with; what a newer version writes better reaches it when they are made again, once, the next
/// time the mod is open in the Armory. A mod with none kept (imported, or saved before this was) counts as an earlier
/// version's. The game the rules were made from is kept with it ("1.2.1 | …"): after a game update they are made again
/// too, as weapons may have moved (<see cref="EasyNdf.Data.Weapons.LoadoutPlaces"/>).
/// </summary>
public static class ArmoryRulesMade
{
    /// <summary>Where the state keeps the versions.</summary>
    public const string Key = "armoryRulesMade";

    /// <summary>Whether a mod's Armory rules were last made by a version before this one, or from another version of the game.</summary>
    /// <param name="mod">The mod's name.</param>
    /// <param name="version">This version of the app.</param>
    /// <param name="game">The game as it is now (<see cref="GameStamp"/>).</param>
    public static bool AreOlder(string mod, string version, string game)
    {
        string[] made = (Made(AppData.Current.State, mod) ?? "").Split(Between, 2);
        if (!Version.TryParse(made[0], out Version? by) || (Version.TryParse(version, out Version? now) && by < now)) return true;
        return made.Length < 2 || made[1] != game;
    }

    private const string Between = " | ";

    /// <summary>What tells one version of a game's base files from another: the size and date of its base.zip; "" when it can't be read.</summary>
    public static string GameStamp(string baseZip)
    {
        try
        {
            var file = new System.IO.FileInfo(baseZip);
            return file.Exists ? file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + file.LastWriteTimeUtc.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) : "";
        }
        catch (Exception problem) when (problem is System.IO.IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Keeps that a version made a mod's Armory rules, from this version of the game.</summary>
    public static void Remember(string mod, string version, string game)
    {
        JsonObject state = AppData.Current.State;
        string made = version + Between + game;
        if (Made(state, mod) == made) return;
        if (state[Key] is not JsonObject versions) state[Key] = versions = [];
        versions[mod] = made;
        AppData.Current.SaveState();
    }

    /// <summary>What is kept for a mod, for <see cref="PutBack"/>; null for none.</summary>
    internal static string? Of(string mod) => Made(AppData.Current.State, mod);

    /// <summary>Keeps for a mod what was kept as it was filed (<see cref="Of"/>): Undo and Redo put its rules back as they were then. The caller saves the state.</summary>
    internal static void PutBack(string mod, string? made)
    {
        JsonObject state = AppData.Current.State;
        if (Made(state, mod) == made) return;
        if (state[Key] is not JsonObject versions) state[Key] = versions = [];
        if (made is null) versions.Remove(mod);
        else versions[mod] = made;
    }

    /// <summary>Lets go of a mod's version: a mod of its name came in from a file.</summary>
    public static void Forget(string mod)
    {
        if ((AppData.Current.State[Key] as JsonObject)?.Remove(mod) == true) AppData.Current.SaveState();
    }

    private static string? Made(JsonObject state, string mod) => (state[Key] as JsonObject)?[mod] is JsonValue value && value.TryGetValue(out string? version) ? version : null;
}
