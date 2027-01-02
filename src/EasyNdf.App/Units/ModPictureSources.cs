using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Units;

/// <summary>
/// The pictures and flags EasyNDF mods bring, for the Armory: the pictures their File rules carry (a division's
/// emblem, a new unit's card picture, a nation's flag), those chosen for their Armory changes, and the flags of the nations they add or give a new flag. A
/// nation's flag is found as the game finds it: a TUISpecificCountryInfos names the nation's FlagTexture, and that
/// texture names its picture's file.
/// </summary>
public sealed partial class ModPictureSources
{
    /// <summary>No mod's pictures: the game's alone.</summary>
    public static readonly ModPictureSources None = new([], new Dictionary<string, string>());

    /// <summary>
    /// Each carried picture's kept file, by its path under GameData in lower case ("assets/2d/.../x.png"): by the name
    /// it is kept under, a File rule's or an Armory picture's. Where it is on the disk is looked up when it is drawn
    /// (<see cref="FileFor"/>). Tuned for speed: looked up for every file of the mods shown, some 900, it took a sixth of
    /// the time of each change in the Armory. Keep it that way when tidying.
    /// </summary>
    private readonly Dictionary<string, KeptAs> files;

    /// <summary>The name a file is kept under, and whether it is one of the Armory's pictures rather than a File rule's.</summary>
    private readonly record struct KeptAs(string Name, bool IsPicture);

    /// <summary>Where the File rules' files are kept; null when there are none.</summary>
    private readonly ModFileStore? store;

    /// <summary>The files looked for and found nowhere, kept as they are asked for on other threads too.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<KeptAs, bool> missed = new();

    /// <summary>The mods' flags, by nation code, as "GameData:/....png" sources.</summary>
    public IReadOnlyDictionary<string, string> Flags { get; }

    private ModPictureSources(Dictionary<string, KeptAs> files, IReadOnlyDictionary<string, string> flags, ModFileStore? store = null)
    {
        this.files = files;
        this.store = store;
        Flags = flags;
    }

    /// <summary>The kept file of a picture a mod carries, by its path under GameData; null when no mod carries it.</summary>
    public string? FileFor(string relative)
    {
        if (!files.TryGetValue(PlaceOf(relative), out KeptAs file)) return null;
        if (Find(file) is string found) return found;
        missed[file] = true;
        return file.IsPicture ? file.Name : Path.Combine(store!.Folder, file.Name);
    }

    private static string PlaceOf(string relative) => relative.Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    /// <summary>Where a kept file is now: one kept a moment ago moves into its mod's folder.</summary>
    private string? Find(KeptAs file) => file.IsPicture ? ModFolders.FindPicture(file.Name) : store!.PathOf(file.Name);

    /// <summary>Whether a picture comes from the same kept file here as in another's, or from none in both.</summary>
    public bool HasSameFileFor(string relative, ModPictureSources other)
    {
        string place = PlaceOf(relative);
        bool here = files.TryGetValue(place, out KeptAs mine), there = other.files.TryGetValue(place, out KeptAs theirs);
        return here == there && mine == theirs;
    }

    /// <summary>Whether a file that was missing when it was asked for is there now.</summary>
    public bool FindsOneMissed() => missed.Keys.Any(file => Find(file) is not null);

    /// <summary>Whether these are the same pictures and flags as another's.</summary>
    public bool SameAs(ModPictureSources other) =>
        files.Count == other.files.Count && files.All(pair => other.files.TryGetValue(pair.Key, out KeptAs theirs) && theirs == pair.Value)
        && Flags.Count == other.Flags.Count && Flags.All(pair => other.Flags.GetValueOrDefault(pair.Key) == pair.Value);

    /// <summary>The pictures and flags of these mods, in the order they run: a later mod's take the place of an earlier one's.</summary>
    /// <param name="mods">The mods shown.</param>
    /// <param name="store">Where the files mods carry are kept.</param>
    public static ModPictureSources Of(IEnumerable<Mod> mods, ModFileStore store)
    {
        var files = new Dictionary<string, KeptAs>(StringComparer.Ordinal);
        var textures = new Dictionary<string, string>(StringComparer.Ordinal);
        var countries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Mod mod in mods)
        {
            Found found = FoundIn(mod);
            foreach ((string place, string file) in found.Files) files[place] = new KeptAs(file, IsPicture: false);
            // chosen in the Armory, kept with the app's pictures: put where the export puts them
            foreach ((string place, string picture) in found.Pictures) files[place] = new KeptAs(picture, IsPicture: true);
            foreach ((string name, string file) in found.Textures) textures[name] = file;
            foreach ((string code, string texture) in found.Countries) countries[code] = texture;
        }
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string code, string texture) in countries)
            if (textures.TryGetValue(texture, out string? file)) flags[code] = GamePictures.Normalised(file);
        // the nations the mods add in the Armory: a flag of their own where the export puts it, or a game nation's
        foreach (ModNation nation in mods.SelectMany(mod => mod.Nations))
        {
            if (nation.FlagFile is string own)
            {
                files[NationChangeRules.FlagPath(nation.Code).ToLowerInvariant()] = new KeptAs(own, IsPicture: true);
                flags[nation.Code] = GamePictures.Normalised(NationChangeRules.FlagPath(nation.Code));
            }
            else if (nation.GameFlag is string game) flags[nation.Code] = GamePictures.Normalised(NationChangeRules.FlagPath(game));
        }
        return files.Count == 0 && flags.Count == 0 ? None : new ModPictureSources(files, flags, store);
    }

    /// <summary>What a mod's rules carry and name, in their order: a later one takes the place of an earlier one.</summary>
    private sealed record Found(List<(string, string)> Files, List<(string, string)> Pictures, List<(string, string)> Textures, List<(string, string)> Countries);

    /// <summary>What one rule set's rules carry and name, and whether its last group is on, which the rule set after it goes by.</summary>
    private sealed record FoundInSet(List<FileAndTextRules.CarriedFile> Files, Found Named, bool LastGroupIsOn);

    /// <summary>What <see cref="FoundInRules"/> works out, for <see cref="ModPreset.FromRules"/>: after a group that is on, and one that is off.</summary>
    private static readonly object AfterGroupOn = new(), AfterGroupOff = new();

    /// <summary>Works out what a rule set put away carries, ahead of <see cref="Of"/>: after a group that is on, as nearly all are.</summary>
    internal static void Prepare(ModPreset ruleSet) => ruleSet.PrepareFromRules(AfterGroupOn, rules => FoundInRules(rules, groupIsOn: true));

    /// <summary>
    /// Tuned for memory and speed: what a mod's rules carry and name, read without unpacking its rule sets put away
    /// (each Armory visit unpacked every rule set of the mods shown, some 200, only for the idle clean-up to put them
    /// away again), and kept for each while it stays put away, as packed rules never change: after a change, only the
    /// rule sets in use are looked at again. Keep it that way when tidying.
    /// </summary>
    private static Found FoundIn(Mod mod)
    {
        var found = new Found([], [], [], []);
        var carried = new List<FileAndTextRules.CarriedFile>();
        bool groupIsOn = true;
        // the rule sets are gone through as one list: a group switched off goes on into the next
        foreach (ModPreset ruleSet in mod.Presets)
        {
            bool before = groupIsOn;
            FoundInSet inSet = ruleSet.FromRules(before ? AfterGroupOn : AfterGroupOff, rules => FoundInRules(rules, before));
            groupIsOn = inSet.LastGroupIsOn;
            carried.AddRange(inSet.Files);
            found.Pictures.AddRange(inSet.Named.Pictures);
            found.Textures.AddRange(inSet.Named.Textures);
            found.Countries.AddRange(inSet.Named.Countries);
        }
        foreach (FileAndTextRules.CarriedFile file in FileAndTextRules.LastOfEachPlace(carried))
        {
            if (!ModFileStore.IsStoredName(file.StoredName)) continue;
            string place = file.Destination.Replace('\\', '/').TrimStart('/');
            if (!place.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase)) continue;
            found.Files.Add((place["GameData/".Length..].ToLowerInvariant(), file.StoredName));
        }
        return found;
    }

    /// <summary>What a rule set's rules carry and name.</summary>
    /// <param name="all">Its rules.</param>
    /// <param name="groupIsOn">Whether the last group of the rule sets before it is on.</param>
    private static FoundInSet FoundInRules(JsonArray all, bool groupIsOn)
    {
        var found = new Found([], [], [], []);
        List<JsonNode> rules = DivisionExtras.RulesThatAreOn(all, groupIsOn, out bool lastGroupIsOn);
        foreach (JsonNode rule in rules)
            if (rule[DivisionChangeRules.ArmoryKey] is JsonObject armory && (string?)armory[DivisionChangeRules.PictureFileKey] is string picture
                && (string?)armory[DivisionChangeRules.PicturePathKey] is string path)
                found.Pictures.Add((path.Replace('\\', '/').TrimStart('/').ToLowerInvariant(), picture));
        foreach (string text in TextsOf(rules))
        {
            foreach (Match texture in TextureFile().Matches(text)) found.Textures.Add((texture.Groups[1].Value, texture.Groups[2].Value));
            foreach (Match country in CountryInfos().Matches(text))
            {
                Match flag = FlagTexture().Match(country.Value), code = CountryCode().Match(country.Value);
                if (flag.Success && code.Success) found.Countries.Add((code.Groups[1].Value, flag.Groups[1].Value));
            }
        }
        return new FoundInSet([.. rules.Select(FileAndTextRules.CarriedFileOf).OfType<FileAndTextRules.CarriedFile>()], found, lastGroupIsOn);
    }

    /// <summary>
    /// The NDF the rules write that can name a texture or a nation: Add rules' text and actions' values, only those that
    /// mention one, so a large mod's thousands of other rules cost a quick look each.
    /// </summary>
    /// <param name="rules">The rules that are on.</param>
    private static IEnumerable<string> TextsOf(IEnumerable<JsonNode> rules)
    {
        foreach (JsonNode rule in rules)
        {
            if (rule["Params"]?["Text"] is JsonValue text && text.TryGetValue(out string? added) && Names(added)) yield return added;
            if (rule["Actions"] is not JsonArray actions) continue;
            foreach (JsonNode? action in actions)
                if (action?["Value"] is JsonValue value && value.TryGetValue(out string? written) && Names(written)) yield return written;
        }
    }

    private static bool Names(string text) => text.Contains("TUI", StringComparison.Ordinal) &&
        (text.Contains("TUIResourceTexture", StringComparison.Ordinal) || text.Contains("TUISpecificCountryInfos", StringComparison.Ordinal));

    // X is TUIResourceTexture_Common ( FileName = 'GameData:/....png' )
    [GeneratedRegex(@"(\w+)\s+is\s+TUIResourceTexture\w*\s*\(\s*FileName\s*=\s*[""']([^""']+)[""']")]
    private static partial Regex TextureFile();

    // TUISpecificCountryInfos ( FlagTexture = "X" Country = "YSM" ... )
    [GeneratedRegex(@"TUISpecificCountryInfos\s*\([^()]*\)")]
    private static partial Regex CountryInfos();

    [GeneratedRegex(@"FlagTexture\s*=\s*[""']?(\w+)")]
    private static partial Regex FlagTexture();

    [GeneratedRegex(@"\bCountry\s*=\s*[""']?(\w+)")]
    private static partial Regex CountryCode();
}
