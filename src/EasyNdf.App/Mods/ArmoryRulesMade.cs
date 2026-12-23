using System.Text.Json.Nodes;

namespace EasyNdf.App.Mods;

/// <summary>
/// Which version of the app last made each mod's Armory rules, kept in the app's state by the mod's name. A mod keeps
/// the rules it was saved with; what a newer version writes better reaches it when they are made again, once, the next
/// time the mod is open in the Armory. A mod with none kept (imported, or saved before this was) counts as an earlier
/// version's.
/// </summary>
public static class ArmoryRulesMade
{
    /// <summary>Where the state keeps the versions.</summary>
    public const string Key = "armoryRulesMade";

    /// <summary>Whether a mod's Armory rules were last made by a version before this one.</summary>
    public static bool ByEarlierVersion(string mod, string version) =>
        !Version.TryParse(Made(AppData.Current.State, mod), out Version? made) || (Version.TryParse(version, out Version? now) && made < now);

    /// <summary>Keeps that a version made a mod's Armory rules.</summary>
    public static void Remember(string mod, string version)
    {
        JsonObject state = AppData.Current.State;
        if (Made(state, mod) == version) return;
        if (state[Key] is not JsonObject versions) state[Key] = versions = [];
        versions[mod] = version;
        AppData.Current.SaveState();
    }

    /// <summary>Lets go of a mod's version: a mod of its name came in from a file.</summary>
    public static void Forget(string mod)
    {
        if ((AppData.Current.State[Key] as JsonObject)?.Remove(mod) == true) AppData.Current.SaveState();
    }

    private static string? Made(JsonObject state, string mod) => (state[Key] as JsonObject)?[mod] is JsonValue value && value.TryGetValue(out string? version) ? version : null;
}
