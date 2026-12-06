using EasyNdf.Data.Game;

namespace EasyNdf.Data.Effects;

/// <summary>
/// Steel Division 2's compiled effect files: the building blocks (vfx_bank.ndfbin), then the effects made of them
/// (gamefx.ndfbin), in the newest of the game's NDF_Win.dat archives that has them.
/// </summary>
public static class FxCompiledFiles
{
    private static readonly string[] Names = ["vfx_bank", "gamefx"];

    /// <summary>The files, each with a name for it; those that cannot be read are left out.</summary>
    public static IEnumerable<(string Name, byte[] Bytes)> Of(string gameFolder)
    {
        string data = Path.Combine(gameFolder, "Data", "PC");
        if (!Directory.Exists(data)) yield break;
        List<string> archives = [.. Directory.EnumerateFiles(data, "NDF_Win.dat", SearchOption.AllDirectories).OrderByDescending(GameArchives.VersionOf, StringComparer.Ordinal)];
        foreach (string name in Names)
            if (archives.Select(archive => Read(archive, name)).FirstOrDefault(found => found is not null) is byte[] bytes) yield return (name, bytes);
    }

    private static byte[]? Read(string archive, string name)
    {
        try
        {
            return EdatArchive.FindFile(archive, "pc/ndf/patchable/" + name + ".ndfbin")?.Read();
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
