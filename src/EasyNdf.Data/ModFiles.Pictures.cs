using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;

namespace EasyNdf.Data;

/// <summary>
/// The pictures a mod's Armory changes name (a division's emblem, a unit's card picture, a 3D model of the user's own
/// with its textures): a mod names each by the
/// path it had on the computer it was made on, and the app finds it by its file name (ModFileViews.FindPicture). A
/// mod file and a backup carry them under "Pictures", by file name, so the mod arrives whole on another computer.
/// </summary>
public static partial class ModFiles
{
    /// <summary>The key the pictures ride under in a mod file or a backup's first entry.</summary>
    public const string PicturesKey = "Pictures";

    /// <summary>The properties that name a picture, wherever they are in a mod: divisions, unit changes, new units, their rules.</summary>
    private static readonly string[] PictureProperties = ["EmblemFile", "FlagFile", DivisionChangeRules.PictureFileKey];

    /// <summary>The properties that name a file of a 3D model of the user's own: in the unit's model, and in the rule that carries it (whose others are .ndf names).</summary>
    private static readonly string[] ModelProperties = ["Kept", DivisionChangeRules.FileKey];

    /// <summary>The largest picture or model carried, in bytes: an emblem or a card picture is far smaller, a model's file or texture can be large.</summary>
    public const int MostPictureBytes = 256 * 1024 * 1024;

    /// <summary>The folder a shared mod names its pictures in: they are found by their names, and the folder they are kept in has the user's name in it.</summary>
    private const string SharedFolder = @"C:\EasyNDF\Pictures\";

    /// <summary>
    /// Whether a name is one a carried picture may have: a plain file name (no folder), a .png or a .fbx, nothing hidden. Only
    /// such names are read or written, so a mod file cannot put a picture anywhere else.
    /// </summary>
    public static bool IsPictureName(string name) =>
        name.Length is > 4 and < 200 && name == Path.GetFileName(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.StartsWith('.') && IsPictureEnd(name);

    private static bool IsPictureEnd(string name) => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a property names a picture or a model's file.</summary>
    private static bool NamesPicture(string key, string value) =>
        PictureProperties.Contains(key) ? value.Trim() != "" : ModelProperties.Contains(key) && IsPictureEnd(value) && value.IndexOfAny(['\\', '/']) >= 0;

    /// <summary>Whether bytes are what a carried file's name says: a PNG, or an FBX model (binary or text).</summary>
    public static bool IsCarried(string name, byte[] bytes) =>
        name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ? bytes.AsSpan().StartsWith("Kaydara FBX Binary"u8) || bytes.AsSpan(0, Math.Min(bytes.Length, 1024)).IndexOf("FBX"u8) >= 0 : IsPng(bytes);

    /// <summary>
    /// Names each picture by its file name in one folder that is the same for everyone (<see cref="SharedFolder"/>), for
    /// a mod file that leaves this computer.
    /// </summary>
    private static void NameWithoutFolders(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string key in obj.Select(pair => pair.Key).ToList())
                {
                    if (obj[key] is JsonValue text && text.TryGetValue(out string? path))
                    {
                        if (NamesPicture(key, path)) obj[key] = SharedFolder + path.Replace('/', '\\').Split('\\')[^1];
                    }
                    else NameWithoutFolders(obj[key]);
                }
                break;
            case JsonArray list:
                foreach (JsonNode? item in list) NameWithoutFolders(item);
                break;
        }
    }

    /// <summary>Whether bytes start as a PNG does.</summary>
    public static bool IsPng(byte[] bytes) =>
        bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    /// <summary>Every picture path a mod's JSON names, once each, in order.</summary>
    public static List<string> PicturePathsOf(JsonNode? json)
    {
        var found = new List<string>();
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach ((string key, JsonNode? value) in obj)
                    {
                        if (value is JsonValue text && text.TryGetValue(out string? path) && NamesPicture(key, path) && !found.Contains(path))
                            found.Add(path);
                        else Walk(value);
                    }
                    break;
                case JsonArray list:
                    foreach (JsonNode? item in list) Walk(item);
                    break;
            }
        }
        Walk(json);
        return found;
    }

    /// <summary>The pictures and model files a mod names that can be found, by file name.</summary>
    public static Dictionary<string, byte[]> PicturesOf(Mod mod, Func<string, byte[]?> picture) => PicturesOf(ToJson(mod, nameRows: true), picture);

    /// <summary>The file names of the pictures and model files a mod names.</summary>
    public static HashSet<string> PictureNamesOf(Mod mod) =>
        new(PicturePathsOf(ToJson(mod, nameRows: false)).Select(path => path.Replace('/', '\\').Split('\\')[^1]), StringComparer.OrdinalIgnoreCase);

    /// <summary>The pictures a mod's JSON names that can be found, by file name; the first of two with one name is kept.</summary>
    public static Dictionary<string, byte[]> PicturesOf(JsonNode? json, Func<string, byte[]?> picture)
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in PicturePathsOf(json))
        {
            string name = Path.GetFileName(path.Replace('/', '\\').Split('\\')[^1]);
            if (!IsPictureName(name) || pictures.ContainsKey(name)) continue;
            if (picture(path) is byte[] bytes && IsCarried(name, bytes) && bytes.Length <= MostPictureBytes) pictures[name] = bytes;
        }
        return pictures;
    }

    private static JsonObject? CarriedPicturesToJson(Dictionary<string, byte[]> pictures)
    {
        if (pictures.Count == 0) return null;
        var json = new JsonObject();
        foreach ((string name, byte[] bytes) in pictures) json[name] = Convert.ToBase64String(bytes);
        return json;
    }

    /// <summary>The pictures a mod file or backup carries; one with a name it may not have, or that is not what its name says, is left out.</summary>
    /// <param name="damaged">Takes the names of those that can't be read, for the import to say.</param>
    private static Dictionary<string, byte[]> CarriedPicturesFromJson(JsonNode? pictures, HashSet<string> damaged)
    {
        var carried = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, JsonNode? text) in pictures as JsonObject ?? [])
        {
            if (!IsPictureName(name)) continue;
            // a damaged picture is left out; its unit or division shows none
            if (BytesIn(text) is not byte[] bytes || !IsCarried(name, bytes)) damaged.Add(name);
            else if (bytes.Length <= MostPictureBytes) carried[name] = bytes;
        }
        return carried;
    }

    /// <summary>
    /// Points a mod's pictures at their new places: each picture path whose file name is a key becomes the value. For
    /// a picture an import had to keep under another name, as one of its name was already here and different.
    /// </summary>
    public static void RepointPictures(Mod mod, IReadOnlyDictionary<string, string> byFileName)
    {
        if (byFileName.Count == 0) return;
        string? Moved(string? path) =>
            path is not null && byFileName.TryGetValue(Path.GetFileName(path.Replace('/', '\\').Split('\\')[^1]), out string? now) ? now : path;
        foreach (ModDivision division in mod.Divisions) division.EmblemFile = Moved(division.EmblemFile);
        foreach (Units.UnitEdit edit in mod.UnitEdits) edit.PictureFile = Moved(edit.PictureFile);
        foreach (Units.ModUnit unit in mod.Units) unit.PictureFile = Moved(unit.PictureFile);
        foreach (Units.OwnModel model in mod.Units.Cast<Units.UnitValues>().Concat(mod.UnitEdits).Select(values => values.OwnModel).OfType<Units.OwnModel>())
            model.Files = [.. model.Files.Select(file => file with { Kept = Moved(file.Kept)! })];
        foreach (ModNation nation in mod.Nations) nation.FlagFile = Moved(nation.FlagFile);
        foreach (Units.ModSpecialty specialty in mod.Specialties) specialty.PictureFile = Moved(specialty.PictureFile);
        foreach (Weapons.ModWeaponTrait trait in mod.WeaponTraits) trait.PictureFile = Moved(trait.PictureFile);
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (string key in obj.Select(pair => pair.Key).ToList())
                    {
                        if (obj[key] is JsonValue text && text.TryGetValue(out string? path) && NamesPicture(key, path)) obj[key] = Moved(path);
                        else Walk(obj[key]);
                    }
                    break;
                case JsonArray list:
                    foreach (JsonNode? item in list) Walk(item);
                    break;
            }
        }
        foreach (ModPreset ruleSet in mod.Presets) Walk(ruleSet.Rules);
    }
}
