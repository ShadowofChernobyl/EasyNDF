namespace EasyNdf.Data;

/// <summary>
/// The generated mods in the player's Saved Games that share ID 0. A mod has ID 0 in its Config.ini until it is on the Steam
/// Workshop. With two or more of them there, WARNO restarts when Skirmish is opened and can come back with the wrong one.
/// </summary>
public static class SameIdMods
{
    /// <summary>The ID of a mod that isn't on the Workshop.</summary>
    private const string NoId = "0";

    /// <summary>
    /// The other generated mods with ID 0, by folder name; none when the mod itself has an ID of its own, as it is then the
    /// one the game finds.
    /// </summary>
    /// <param name="folder">Where the generated mods are (<see cref="MapMods.LocalFolder"/>).</param>
    /// <param name="modName">The mod just generated, by its folder's name.</param>
    public static List<string> Beside(string folder, string modName)
    {
        try
        {
            if (!HasNoId(Path.Combine(folder, modName))) return [];
            return [.. Directory.EnumerateDirectories(folder).Where(HasNoId).Select(other => Path.GetFileName(other))
                .Where(name => !name.Equals(modName, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private static bool HasNoId(string mod) => ModConfig.Read(Path.Combine(mod, "Config.ini"))?.Id == NoId;
}
