using System.IO.Compression;

namespace EasyNdf.Data;

/// <summary>
/// A backup of all mods: a .zip with each mod's own package in it ("WTO.mod.zip", <see cref="ModPackage"/>), in their
/// order. One mod is written and read at a time, so its size is only the disk's to limit; the backups before it, one
/// text with every file in it, could not go much over 1 GB. A package taken out of it by hand can be imported alone.
/// </summary>
public static class ModBackup
{
    /// <summary>The end of a backup's file name.</summary>
    public const string Extension = ".zip";

    /// <summary>The largest package taken out of a backup.</summary>
    private const long MostPackageBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>How often a mod is tried again when it was changed while it was written.</summary>
    private const int Tries = 5;

    /// <summary>
    /// Writes a backup: into a file beside it first, moved into its place once whole, so one cut short is never taken
    /// for a backup and an earlier one is not lost.
    /// </summary>
    /// <param name="path">Where to write it.</param>
    /// <param name="mods">Every mod, each with whether it is switched on.</param>
    /// <param name="store">Where the files of their File rules are kept.</param>
    /// <param name="picture">The bytes of a picture a mod names, by the path it names it by.</param>
    /// <param name="starting">Told each mod's place as it is started, from 0.</param>
    public static void Write(string path, IReadOnlyList<(Mod Mod, bool IsOn)> mods, ModFileStore? store, Func<string, byte[]?>? picture, Action<int>? starting = null)
    {
        string whole = path + ".part", one = path + ".mod.part";
        try
        {
            // one file for each package in turn, open all along: made anew for each, a virus scan still held the one before
            using (var package = new FileStream(one, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose))
            using (FileStream output = File.Create(whole))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                var names = new List<string>();
                for (int at = 0; at < mods.Count; at++)
                {
                    starting?.Invoke(at);
                    WritePackage(package, mods[at].Mod, mods[at].IsOn, store, picture);
                    string name = Path.GetFileName(FileNames.FreePath("", mods[at].Mod.Name, ModPackage.Extension, names));
                    names.Add(name);
                    // a package is packed already
                    using Stream entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                    package.Position = 0;
                    package.CopyTo(entry);
                }
            }
            File.Move(whole, path, overwrite: true);
        }
        finally
        {
            File.Delete(whole);
        }
    }

    /// <summary>One mod's package. The app stays in use meanwhile: a mod changed while it is read is read again.</summary>
    private static void WritePackage(FileStream package, Mod mod, bool isOn, ModFileStore? store, Func<string, byte[]?>? picture)
    {
        for (int tried = 1; ; tried++)
        {
            try
            {
                package.SetLength(0);
                ModPackage.Write(package, mod, isOn, store, picture);
                return;
            }
            catch (InvalidOperationException) when (tried < Tries)
            {
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>The packages in a backup, by their names, in its order; none for a file that is no backup.</summary>
    public static IReadOnlyList<string> PackagesIn(string path)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || ModPackage.IsPackage(path)) return [];
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);
            return [.. zip.Entries.Select(entry => entry.FullName).Where(name => ModPackage.IsPackage(name) && !name.Contains('/') && !name.Contains('\\'))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return []; }
    }

    /// <summary>
    /// The mod of one of a backup's packages, with the files and pictures it carries. Throws
    /// <see cref="ModFileException"/> as <see cref="ModPackage.Read"/> does.
    /// </summary>
    public static List<Mod> Read(string path, string package)
    {
        // a package is read from its end: taken out into a file first, which goes again once it is read
        string taken = Path.Combine(Path.GetTempPath(), "EasyNDF-" + Guid.NewGuid().ToString("N") + ".part");
        using var file = new FileStream(taken, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);
            ZipArchiveEntry entry = zip.GetEntry(package) ?? throw new ModFileException(Languages.DataTexts.Get("Rules.ModFile.NotPackage", ("problem", package)));
            using Stream packed = entry.Open();
            byte[] buffer = new byte[81920];
            int read;
            while ((read = packed.Read(buffer, 0, buffer.Length)) > 0)
            {
                // whatever its header says (a zip can lie about its sizes)
                if (file.Length + read > MostPackageBytes) throw new ModFileException(Languages.DataTexts.Get("Rules.ModFile.PackageTooLarge"));
                file.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException error) { throw new ModFileException(Languages.DataTexts.Get("Rules.ModFile.NotPackage", ("problem", error.Message))); }
        file.Position = 0;
        return ModPackage.Read(file, package);
    }
}
