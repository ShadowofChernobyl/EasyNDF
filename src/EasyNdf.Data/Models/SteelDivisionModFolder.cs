namespace EasyNdf.Data.Models;

/// <summary>
/// The models a Steel Division 2 game mod keeps in its own folder, before they are generated: each .Ase2NdfBin (see
/// <see cref="AseModel"/>) under GameData, at its path in the game ("GameData\Assets\3D\Units\GER\Char\X\X.Ase2NdfBin"),
/// with its pictures beside it: the mod tools look for them there, whatever folder its materials name. A model may
/// have the path of one of the game's.
/// </summary>
/// <param name="modFolder">The mod's folder.</param>
/// <param name="changedSince">Only models that, or whose pictures, were changed after this are given (the generated ones are up to date otherwise); null for all.</param>
public sealed class SteelDivisionModFolder(string modFolder, DateTime? changedSince = null) : IModelPack
{
    private const string AssetsFolder = "Assets/";

    /// <summary>Whether the mod's folder has the model at a path in the game.</summary>
    public bool Has(string path)
    {
        if (!path.EndsWith(".Ase2NdfBin", StringComparison.OrdinalIgnoreCase) || OnDisk(path) is not string file) return false;
        if (changedSince is not DateTime since) return true;
        try
        {
            return Directory.EnumerateFiles(Path.GetDirectoryName(file)!).Any(each => File.GetLastWriteTimeUtc(each) > since);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The model at a path in the game, its pictures those beside it; null when the mod's folder has none, or it cannot be read.</summary>
    public ModelMesh? Read(string path)
    {
        if (!Has(path) || ReadFile(path) is not byte[] file) return null;
        try
        {
            string normalised = ModdingAssets.Normalised(path);
            string folder = normalised[..(normalised.LastIndexOf('/') + 1)];
            string? Beside(string? picture) => picture is null ? null : folder + picture[(picture.LastIndexOf('/') + 1)..];
            ModelMesh mesh = AseModel.Read(file, normalised);
            return mesh with
            {
                Parts = [.. mesh.Parts.Select(part => part with
                {
                    Material = part.Material with { Colour = Beside(part.Material.Colour), Normal = Beside(part.Material.Normal), OpacityPicture = Beside(part.Material.OpacityPicture) },
                })],
            };
        }
        catch (Exception problem) when (problem is InvalidDataException or IOException)
        {
            return null;
        }
    }

    /// <summary>A file's bytes, such as a picture's, by its path in the game; null when the mod's folder has none, or it cannot be read.</summary>
    public byte[]? ReadFile(string path)
    {
        if (OnDisk(path) is not string file) return null;
        try
        {
            return File.ReadAllBytes(file);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The models are found by path, not listed up front.</summary>
    public int ModelCount => 0;

    private string? OnDisk(string path)
    {
        string normalised = ModdingAssets.Normalised(path);
        if (!normalised.StartsWith(AssetsFolder, StringComparison.OrdinalIgnoreCase)) return null;
        string file = Path.Combine(modFolder, "GameData", normalised.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(file) ? file : null;
    }

    /// <summary>Nothing is kept open.</summary>
    public void Dispose()
    {
    }
}
