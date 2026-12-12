using System.IO;
using EasyNdf.Data.Models;

namespace EasyNdf.App.Models;

/// <summary>
/// The 3D models of the user's own that the mods that run copy into their folders (a unit's own .fbx, chosen in the New
/// Unit or Change 3D Model window, or brought by a File rule), read straight from the files the app keeps, with their
/// pictures. The game draws a model only once its mod tools have built it into the mod's mesh pack (Export, then
/// GenerateMod.bat); until then, or when the file is newer than that build, the viewer shows it from here.
/// </summary>
internal sealed class OwnModelPack : IModelPack
{
    /// <summary>The model files (.fbx), by their path in the game, such as "Assets/3D/Units/US/Char/EZ_Marshall/Marshall.fbx".</summary>
    private readonly Dictionary<string, string> models = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The pictures, by their file name, as the models' materials name them.</summary>
    private readonly Dictionary<string, string> pictures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each model read, with its materials' pictures, by its path in the game.</summary>
    private readonly Dictionary<string, PickedModel> read = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="files">The files: each its place under GameData and the file on this computer.</param>
    /// <param name="others">The packs the game's mod tools built; a model one of them has is shown from here only when its file is newer than that build.</param>
    public OwnModelPack(IEnumerable<(string Path, string OnDisk)> files, IReadOnlyList<IModelPack> others)
    {
        foreach ((string place, string onDisk) in files)
        {
            if (place.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) models[Normal(place)] = onDisk;
            else pictures[Path.GetFileName(place)] = onDisk;
        }
        foreach (string path in models.Keys.ToList())
            if (others.FirstOrDefault(pack => pack.Has(path)) is IModelPack built && (built is not MeshPack pack || KeptAt(models[path]) <= pack.BuiltUtc))
                models.Remove(path);
    }

    /// <summary>
    /// When a file was put where it is kept: the later of its written and made times, as a copy keeps the time the
    /// original was written but is made when it is copied.
    /// </summary>
    private static DateTime KeptAt(string file)
    {
        try
        {
            DateTime written = File.GetLastWriteTimeUtc(file), made = File.GetCreationTimeUtc(file);
            return written > made ? written : made;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>Whether it has any model.</summary>
    public bool IsEmpty => models.Count == 0;

    public bool Has(string path) => models.ContainsKey(Normal(path));

    public int ModelCount => models.Count;

    public ModelMesh? Read(string path)
    {
        string key = Normal(path);
        if (!models.TryGetValue(key, out string? onDisk)) return null;
        try
        {
            if (!read.TryGetValue(key, out PickedModel? model)) read[key] = model = PickedModel.Read(onDisk, pictures);
            return model.Mesh with { Path = key };
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A model's parts' pictures, when it was read from here; null for another pack's model.</summary>
    public List<MaterialPictures>? PicturesOf(ModelMesh model) =>
        read.TryGetValue(Normal(model.Path), out PickedModel? picked)
            ? [.. model.Parts.Select(part => picked.Pictures.GetValueOrDefault(part.Material.Colour ?? "") ?? new MaterialPictures(null, null, null))]
            : null;

    /// <summary>A path as the packs are asked for it: forward slashes, under GameData.</summary>
    private static string Normal(string path)
    {
        string normal = path.Replace('\\', '/').TrimStart('/');
        return normal.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase) ? normal["GameData/".Length..] : normal;
    }

    /// <summary>The places of a mod's files as the packs are asked for them (see <see cref="Normal"/>).</summary>
    public static string PlaceOf(string destination) => Normal(destination);

    public void Dispose() => read.Clear();
}
