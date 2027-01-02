namespace EasyNdf.Data;

/// <summary>A map mod that can start with the exported mod: its name (what -activatemods takes) and where it was found.</summary>
/// <param name="Name">The Name in its Config.ini.</param>
/// <param name="Folder">Its folder.</param>
/// <param name="Workshop">True when it came from the Steam Workshop downloads; false for the local mod folder.</param>
/// <param name="MapCount">How many maps it holds (see <see cref="MapMods.MapCount"/>).</param>
/// <param name="NeedsRegenerating">True when its maps were generated before game build 217301 (they have *_Definition.dat files): they must be generated again.</param>
/// <param name="Age">Whether it can start with this version of the game.</param>
/// <param name="ModGenVersion">The game build it was generated with; 0 when its Config.ini doesn't say.</param>
public sealed record MapMod(string Name, string Folder, bool Workshop, int MapCount, bool NeedsRegenerating = false, MapAge Age = MapAge.Current, int ModGenVersion = 0);

/// <summary>Whether a map mod can start with this version of the game.</summary>
public enum MapAge
{
    /// <summary>It can.</summary>
    Current,

    /// <summary>Made for an older version: the Mod Center grays it out.</summary>
    NotLoaded,

    /// <summary>Made for an older version: the game stops at start with it (<see cref="MapMods.StopsTheGame"/>).</summary>
    StopsTheGame,
}

/// <summary>
/// The map mods WARNO's Mod Center would let the user tick beside a mod, from the local mod folder (Saved Games) and the
/// Workshop downloads of the game's Steam library. A mod's Config.ini says what it is:
/// <list type="bullet">
/// <item>a map mod: TagList has Maps or Scenarios; with no tags at all, a Maps folder with map files (*_asset.dat, or
/// *_Definition.dat from before game build 217301; the Mod Center
/// shows map icons for those too);</item>
/// <item>up to date: every hash in its [Config] equals the game's own in ModRevisionList.ini; a mod with no hashes (most
/// map mods) is greyed out by the Mod Center when built with an older ModGen (see <see cref="OldestModGen"/>);</item>
/// <item>able to start on game build 217301 (see <see cref="StopsTheGame"/>);</item>
/// <item>compatible with the exported mod: no [Config] part in common with it (the game stops with "Mods ... are
/// incompatible" otherwise).</item>
/// </list>
/// </summary>
public static class MapMods
{
    /// <summary>
    /// The oldest ModGenVersion the Mod Center takes for a mod without hashes, on game build 212400: 193438 can be ticked,
    /// 178863 and older are greyed out.
    /// </summary>
    public const int OldestModGen = 193438;

    /// <summary>The game build that generates maps anew: a map's *_Definition.dat is merged into its *_asset.dat, and older mods with .ndf files no longer start.</summary>
    public const int FirstBuildWithMergedMaps = 217301;

    /// <summary>WARNO's Steam app id, the name of its Workshop downloads folder.</summary>
    public const string WarnoAppId = "1611600";

    /// <summary>The local mod folder the Mod Center reads (and generated mods are delivered to).</summary>
    public static string LocalFolder(string gameName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "EugenSystems", gameName, "mod");

    /// <summary>
    /// The decor sets in the player's Saved Games that hold saved patterns (Patterns\*.sav) but no
    /// DecorsSetDefinition.ndf: patterns saved under one of the game's own decor sets. From game build 217301 these stop
    /// the game's datapacking; they must go in a decor set of the player's own that includes the game's one.
    /// </summary>
    public static IReadOnlyList<string> PatternsUnderGameDecorSets(string gameName)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "EugenSystems", gameName, "DecorsSets");
        var found = new List<string>();
        try
        {
            if (!Directory.Exists(folder)) return found;
            foreach (string set in Directory.EnumerateDirectories(folder))
            {
                string patterns = Path.Combine(set, "Patterns");
                if (Directory.Exists(patterns) && Directory.EnumerateFiles(patterns, "*.sav", SearchOption.AllDirectories).Any()
                    && !Directory.EnumerateFiles(set, "DecorsSetDefinition.ndf", SearchOption.AllDirectories).Any())
                    found.Add(Path.GetFileName(set));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return found;
    }

    /// <summary>
    /// The game's Workshop downloads: the game sits in ...\steamapps\common\&lt;game&gt;, its downloads in
    /// ...\steamapps\workshop\content\&lt;app id&gt; (the app id from steam_appid.txt beside the exe, WARNO's when absent).
    /// </summary>
    public static string? WorkshopFolder(string gameExe)
    {
        string? gameFolder = Path.GetDirectoryName(gameExe);
        string? steamapps = Path.GetDirectoryName(Path.GetDirectoryName(gameFolder));
        if (gameFolder is null || steamapps is null) return null;
        string id = WarnoAppId;
        try
        {
            string file = Path.Combine(gameFolder, "steam_appid.txt");
            if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } read && read.All(char.IsAsciiDigit)) id = read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return Path.Combine(steamapps, "workshop", "content", id);
    }

    /// <summary>
    /// The map mods that can start with a mod, by name (local ones first; a name found twice is listed once).
    /// </summary>
    /// <param name="mod">The mod exported and launched.</param>
    public static List<MapMod> For(GameModFolder mod) => [.. WithOldFor(mod).Where(map => map.Age == MapAge.Current)];

    /// <summary>The map mods that can start with a mod, then those made for an older version of the game, which can't.</summary>
    public static List<MapMod> WithOldFor(GameModFolder mod) =>
        FindWithOld(GameHashes(mod.GameExe), [(LocalFolder(mod.GameName), false), (WorkshopFolder(mod.GameExe), true)], mod.Name,
            ModConfig.Read(Path.Combine(LocalFolder(mod.GameName), mod.Name, "Config.ini")));

    /// <summary>The game's own hashes: ModRevisionList.ini beside its exe; empty when it is missing.</summary>
    public static IReadOnlyDictionary<string, string> GameHashes(string gameExe) =>
        ModConfig.Read(Path.Combine(Path.GetDirectoryName(gameExe) ?? "", "ModRevisionList.ini"))?.Hashes ?? new Dictionary<string, string>();

    /// <summary>The map mods in the folders given that can start beside the mod named.</summary>
    /// <param name="gameHashes">The game's hashes (ModRevisionList.ini).</param>
    /// <param name="folders">The folders to look in, each with whether it is the Workshop's.</param>
    /// <param name="modName">The mod launched: not offered beside itself.</param>
    /// <param name="modConfig">Its Config.ini, for the parts it changes; null when not generated yet.</param>
    public static List<MapMod> Find(IReadOnlyDictionary<string, string> gameHashes, IEnumerable<(string? Folder, bool Workshop)> folders,
        string modName, ModConfig? modConfig) => [.. FindWithOld(gameHashes, folders, modName, modConfig).Where(map => map.Age == MapAge.Current)];

    /// <summary>
    /// As <see cref="Find"/>, and after them the map mods made for an older version of the game, by name: a mod that can't start
    /// for another reason (it changes what the mod launched changes) is left out.
    /// </summary>
    public static List<MapMod> FindWithOld(IReadOnlyDictionary<string, string> gameHashes, IEnumerable<(string? Folder, bool Workshop)> folders,
        string modName, ModConfig? modConfig)
    {
        List<MapMod> found = [], old = [];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { modName };
        foreach ((string? root, bool workshop) in folders)
        {
            if (root is null) continue;
            IEnumerable<string> subfolders;
            try { subfolders = Directory.Exists(root) ? Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase).ToList() : []; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            foreach (string folder in subfolders)
            {
                if (ModConfig.Read(Path.Combine(folder, "Config.ini")) is not ModConfig config || config.Name is not { Length: > 0 } name) continue;
                int maps = MapCount(folder);
                if (!IsMapMod(config, maps)) continue;
                MapAge age = StopsTheGame(folder, config) ? MapAge.StopsTheGame : IsUpToDate(config, gameHashes) ? MapAge.Current : MapAge.NotLoaded;
                if (age != MapAge.Current) old.Add(new MapMod(name, folder, workshop, maps, Age: age, ModGenVersion: config.ModGenVersion));
                else if (!Clashes(config, modConfig) && names.Add(name)) found.Add(new MapMod(name, folder, workshop, maps, IsBuiltBefore217301(folder), ModGenVersion: config.ModGenVersion));
            }
        }
        // one there twice, as a newer copy that can start, is not old
        return [.. found, .. old.Where(map => names.Add(map.Name)).OrderBy(map => map.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Tagged Maps or Scenarios; with no tags, holding map files.</summary>
    public static bool IsMapMod(ModConfig config, int mapCount) =>
        config.Tags.Count == 0 ? mapCount > 0
            : config.Tags.Any(tag => tag.Equals("Maps", StringComparison.OrdinalIgnoreCase) || tag.Equals("Scenarios", StringComparison.OrdinalIgnoreCase));

    /// <summary>Every hash the game's; with none, built with a ModGen the Mod Center still takes.</summary>
    public static bool IsUpToDate(ModConfig config, IReadOnlyDictionary<string, string> gameHashes) =>
        config.Hashes.Count == 0 ? config.ModGenVersion >= OldestModGen
            : config.Hashes.All(hash => gameHashes.TryGetValue(hash.Key, out string? game) && string.Equals(game, hash.Value, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the game stops at start with a map mod, alone or beside others: one generated before build 217301 that holds
    /// .ndf files, as Poland and Durango do ("No writable component found: ...DicoDef.txn"). Older ones without any .ndf
    /// file start (Urban Shores, Helbe_Alpha).
    /// </summary>
    public static bool StopsTheGame(string folder, ModConfig config) =>
        config.ModGenVersion < FirstBuildWithMergedMaps && (HoldsNdfFiles(Path.Combine(folder, "GameData")) || HoldsNdfFiles(Path.Combine(folder, "CommonData")));

    private static bool HoldsNdfFiles(string folder)
    {
        try { return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.ndf", SearchOption.AllDirectories).Any(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Whether two mods change a part in common, which the game refuses.</summary>
    public static bool Clashes(ModConfig config, ModConfig? other) =>
        other is not null && config.Hashes.Keys.Any(key => other.Hashes.ContainsKey(key));

    /// <summary>
    /// The maps in a mod's Maps folder, one per name: from game build 217301 a map is its *_asset.dat file (the
    /// *_Definition.dat is merged into it); maps generated before have a *_Definition.dat beside their *_Assets.dat.
    /// </summary>
    public static int MapCount(string folder) =>
        MapFiles(folder).Select(file => MapName(Path.GetFileName(file))).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count();

    /// <summary>Whether the mod's maps were generated before game build 217301: it has a *_Definition.dat in its Maps folder.</summary>
    public static bool IsBuiltBefore217301(string folder) =>
        MapFiles(folder).Any(file => Path.GetFileName(file).EndsWith(DefinitionEnd, StringComparison.OrdinalIgnoreCase));

    private const string DefinitionEnd = "_Definition.dat";
    private static readonly string[] MapEnds = [DefinitionEnd, "_asset.dat", "_assets.dat"];

    /// <summary>A map file's map name ("_1x1_Plains" for "_1x1_Plains_Definition.dat"); null for other files.</summary>
    private static string? MapName(string file) =>
        MapEnds.FirstOrDefault(end => file.EndsWith(end, StringComparison.OrdinalIgnoreCase)) is string end ? file[..^end.Length] : null;

    /// <summary>The .dat files in a mod's Maps folder; none when it is missing or can't be read.</summary>
    private static List<string> MapFiles(string folder)
    {
        try
        {
            string maps = Path.Combine(folder, "Maps");
            return Directory.Exists(maps) ? [.. Directory.EnumerateFiles(maps, "*.dat", SearchOption.AllDirectories)] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }
}

/// <summary>What a mod's Config.ini (or the game's ModRevisionList.ini) says: its name, Steam tags, ModGen and the hashes of the parts it changes.</summary>
public sealed record ModConfig(string Name, IReadOnlyList<string> Tags, int ModGenVersion, IReadOnlyDictionary<string, string> Hashes)
{
    /// <summary>Its Workshop ID; "0" for a mod that isn't there yet, "" when the file doesn't say.</summary>
    public string Id { get; init; } = "";

    /// <summary>Reads one; null when it is missing or can't be read.</summary>
    public static ModConfig? Read(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadLines(path)) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Reads the lines: "key = value" under [Properties] and [Config], with anything after ";" a comment.
    /// </summary>
    public static ModConfig Parse(IEnumerable<string> lines)
    {
        string section = "", name = "", id = "";
        var tags = new List<string>();
        int modGen = 0;
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in lines)
        {
            int comment = raw.IndexOf(';');
            string line = (comment < 0 ? raw : raw[..comment]).Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim(); continue; }
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            string key = line[..equals].Trim(), value = line[(equals + 1)..].Trim();
            if (section.Equals("Config", StringComparison.OrdinalIgnoreCase)) hashes[key] = value;
            else if (section.Equals("Properties", StringComparison.OrdinalIgnoreCase))
            {
                if (key.Equals("Name", StringComparison.OrdinalIgnoreCase)) name = value;
                else if (key.Equals("ID", StringComparison.OrdinalIgnoreCase)) id = value;
                else if (key.Equals("TagList", StringComparison.OrdinalIgnoreCase))
                    tags = [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                else if (key.Equals("ModGenVersion", StringComparison.OrdinalIgnoreCase)) _ = int.TryParse(value, out modGen);
            }
        }
        return new ModConfig(name, tags, modGen, hashes) { Id = id };
    }
}
