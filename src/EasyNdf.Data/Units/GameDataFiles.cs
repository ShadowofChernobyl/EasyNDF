using System.IO.Compression;
using System.Text;

namespace EasyNdf.Data.Units;

/// <summary>
/// A file as an EasyNDF mod's rules make it: its path (on the Files tab) and its text after the rules.
/// </summary>
/// <param name="Path">Where the file is, such as "C:/Game/GameData/Generated/Gameplay/Gfx/UniteDescriptor.ndf".</param>
/// <param name="Text">Its text with the rules applied.</param>
public sealed record ChangedFile(string Path, string Text);

/// <summary>
/// A game's GameData files as text: the clean copies in the game's Mods\ModData\base.zip, or, for a mod, the mod's own
/// copy of a file where it has one (a mod holds only the files it changes; the game's unpacked base files in its base
/// folder are not read). Files an EasyNDF mod's rules change (<see cref="ChangedFile"/>) come before both.
/// </summary>
public sealed class GameDataFiles : IDisposable
{
    /// <summary>The game's base.zip; null for files on their own (<see cref="GameDataFiles(IReadOnlyList{ChangedFile})"/>).</summary>
    private readonly ZipArchive? baseZip;
    private readonly string? modFolder;
    private readonly IReadOnlyList<ChangedFile> changedFiles;

    /// <summary>
    /// Files as an EasyNDF mod's rules make them, kept on the disk rather than in memory, each read when asked for: its
    /// path (as <see cref="ChangedFile.Path"/>) and where its text is. Tuned for memory: the model viewer's changed
    /// files run to tens of megabytes. Keep it that way when tidying.
    /// </summary>
    private readonly IReadOnlyList<(string Path, string OnDisk)> changedOnDisk;

    /// <summary>
    /// base.zip's files by path (with forward slashes) and by file name, made once: looking through every entry for each
    /// file read made reading the units again, at each change of the mod, take seconds.
    /// </summary>
    private readonly Dictionary<string, ZipArchiveEntry> entryByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ZipArchiveEntry>> entriesByName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens a game's base.zip; with a mod's folder, that mod's files come first.</summary>
    /// <param name="baseZipPath">The game's base.zip.</param>
    /// <param name="modFolder">A game mod's folder, or null.</param>
    /// <param name="changedFiles">Files as an EasyNDF mod's rules make them, which come first of all; none by default.</param>
    /// <param name="changedOnDisk">Changed files kept on the disk, read when asked for (see <see cref="changedOnDisk"/>); none by default.</param>
    public GameDataFiles(string baseZipPath, string? modFolder = null, IReadOnlyList<ChangedFile>? changedFiles = null,
        IReadOnlyList<(string Path, string OnDisk)>? changedOnDisk = null)
    {
        baseZip = ZipFile.OpenRead(baseZipPath);
        this.modFolder = modFolder;
        this.changedFiles = changedFiles ?? [];
        this.changedOnDisk = changedOnDisk ?? [];
        foreach (ZipArchiveEntry entry in baseZip.Entries)
        {
            string path = entry.FullName.Replace('\\', '/');
            entryByPath.TryAdd(path, entry);
            string name = System.IO.Path.GetFileName(path);
            if (!entriesByName.TryGetValue(name, out List<ZipArchiveEntry>? named)) entriesByName[name] = named = [];
            named.Add(entry);
        }
    }

    /// <summary>
    /// Files on their own, with no game behind them: the files on the Files tab, as an export makes generated divisions
    /// from them (<see cref="Divisions.DivisionRosters"/>). A file not among them is not found.
    /// </summary>
    /// <param name="files">The files, each with its path and text.</param>
    public GameDataFiles(IReadOnlyList<ChangedFile> files)
    {
        baseZip = null;
        modFolder = null;
        changedFiles = files;
        changedOnDisk = [];
    }

    /// <summary>The first of base.zip's files whose path ends with <paramref name="endOfPath"/>; null when there is none.</summary>
    private ZipArchiveEntry? EntryEndingWith(string endOfPath)
    {
        string wanted = "/" + endOfPath.Replace('\\', '/').TrimStart('/');
        if (!entriesByName.TryGetValue(System.IO.Path.GetFileName(wanted), out List<ZipArchiveEntry>? named)) return null;
        return named.FirstOrDefault(e => ("/" + e.FullName.Replace('\\', '/')).EndsWith(wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// One of the game's Generated files a game update moved to another folder (as WARNO v210942 moved its units): the
    /// only file of base.zip with its name. Asked last, when no file is at the path. Null when there is none, or several.
    /// </summary>
    private ZipArchiveEntry? MovedEntry(string endOfPath)
    {
        string wanted = endOfPath.Replace('\\', '/').TrimStart('/');
        return wanted.StartsWith("Generated/", StringComparison.OrdinalIgnoreCase)
            && entriesByName.TryGetValue(System.IO.Path.GetFileName(wanted), out List<ZipArchiveEntry>? named) && named.Count == 1 ? named[0] : null;
    }

    /// <summary>
    /// The changed file standing for the game's file whose path ends with <paramref name="endOfPath"/>: one whose path
    /// ends the same way, or else the only one with the same file name (a file added to the Files tab on its own,
    /// outside its game folders). Null when there is none.
    /// </summary>
    private ChangedFile? ChangedFileFor(string endOfPath)
    {
        if (changedFiles.Count == 0 && changedOnDisk.Count == 0) return null;
        string wanted = "/" + endOfPath.Replace('\\', '/').TrimStart('/');
        static string Slashed(string path) => "/" + path.Replace('\\', '/').TrimStart('/');
        ChangedFile? samePath = changedFiles.FirstOrDefault(file => Slashed(file.Path).EndsWith(wanted, StringComparison.OrdinalIgnoreCase));
        if (samePath is not null) return samePath;
        // one kept on the disk is read now, and let go once read
        (string Path, string OnDisk) onDisk = changedOnDisk.FirstOrDefault(file => Slashed(file.Path).EndsWith(wanted, StringComparison.OrdinalIgnoreCase));
        if (onDisk.Path is not null && File.Exists(onDisk.OnDisk)) return new ChangedFile(onDisk.Path, File.ReadAllText(onDisk.OnDisk, Encoding.UTF8));
        string name = System.IO.Path.GetFileName(wanted);
        var sameName = changedFiles.Where(file => string.Equals(System.IO.Path.GetFileName(file.Path), name, StringComparison.OrdinalIgnoreCase)).ToList();
        return sameName.Count == 1 ? sameName[0] : null;
    }

    /// <summary>
    /// The mod's own file whose path ends with <paramref name="endOfPath"/>, among the files base.zip doesn't have, in
    /// base.zip's form ("GameData/..."): a mod made for an older version of the game keeps files where that version had
    /// them (WARNO's units in Generated/Gameplay/Gfx/UniteDescriptor.ndf before v210942). Null when there is none.
    /// </summary>
    private string? ModOnlyPathEndingWith(string endOfPath)
    {
        if (modFolder is null) return null;
        string wanted = "/" + endOfPath.Replace('\\', '/').TrimStart('/');
        return ModOnlyPaths().FirstOrDefault(path => ("/" + path).EndsWith(wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether there is a file whose path ends with <paramref name="endOfPath"/>, without reading it.</summary>
    public bool Has(string endOfPath) =>
        ChangedFileFor(endOfPath) is not null || EntryEndingWith(endOfPath) is not null || ModOnlyPathEndingWith(endOfPath) is not null || MovedEntry(endOfPath) is not null;

    /// <summary>
    /// Whether the mod has its own copy of the file whose path ends with <paramref name="endOfPath"/> (or an EasyNDF
    /// mod's rules make it), rather than only the game's: what tells a mod made for an older version of the game.
    /// </summary>
    public bool HasOwn(string endOfPath) =>
        ChangedFileFor(endOfPath) is not null
        || (EntryEndingWith(endOfPath) is ZipArchiveEntry entry && ModPathOf(entry.FullName) is string own && File.Exists(own))
        || ModOnlyPathEndingWith(endOfPath) is not null;

    /// <summary>
    /// The text of the file whose path ends with <paramref name="endOfPath"/>, such as
    /// "Generated/Gameplay/Gfx/UniteDescriptor.ndf"; null when there is none.
    /// </summary>
    public string? Read(string endOfPath)
    {
        if (ChangedFileFor(endOfPath) is ChangedFile changed) return changed.Text;
        ZipArchiveEntry? entry = EntryEndingWith(endOfPath);
        if (entry is not null) return TextOf(entry);
        if (ModOnlyPathEndingWith(endOfPath) is string modOnly && ModPathOf(modOnly) is string path) return File.ReadAllText(path, Encoding.UTF8);
        return MovedEntry(endOfPath) is ZipArchiveEntry moved ? TextOf(moved) : null;
    }

    /// <summary>
    /// The file whose path ends with <paramref name="endOfPath"/>, opened to be read line by line (the mod's copy when it
    /// has one); null when there is none. The caller closes it.
    /// </summary>
    public TextReader? Open(string endOfPath)
    {
        if (ChangedFileFor(endOfPath) is ChangedFile changed) return new StringReader(changed.Text);
        ZipArchiveEntry? entry = EntryEndingWith(endOfPath);
        if (entry is null && ModOnlyPathEndingWith(endOfPath) is string modOnly && ModPathOf(modOnly) is string path) return new StreamReader(path, Encoding.UTF8);
        entry ??= MovedEntry(endOfPath);
        if (entry is null) return null;
        if (ModPathOf(entry.FullName) is string own && File.Exists(own)) return new StreamReader(own, Encoding.UTF8);
        return new StreamReader(entry.Open(), Encoding.UTF8);
    }

    /// <summary>The paths (inside base.zip, with forward slashes) of the files a test picks, such as all the .ndf files under UserInterface.</summary>
    public IEnumerable<string> PathsWhere(Func<string, bool> picked) =>
        (baseZip?.Entries ?? []).Select(e => e.FullName.Replace('\\', '/')).Where(path => !path.EndsWith('/') && picked(path));

    /// <summary>
    /// <see cref="PathsWhere"/>, with the files the mod adds of its own (under its GameData folder, not in base.zip)
    /// after the game's, in base.zip's form ("GameData/Gameplay/..."). A mod's new unit names its model in a file the
    /// game does not have.
    /// </summary>
    /// <remarks>The new files an EasyNDF mod's File rules bring (changed files on the disk that base.zip lacks) are listed too.</remarks>
    public IEnumerable<string> PathsWithModWhere(Func<string, bool> picked) =>
        PathsWhere(picked).Concat(ModOnlyPaths().Where(picked)).Concat(NewChangedPaths().Where(picked));

    /// <summary>The changed files on the disk that base.zip does not have, in base.zip's form ("GameData/...").</summary>
    private IEnumerable<string> NewChangedPaths()
    {
        foreach ((string path, _) in changedOnDisk)
        {
            string slashed = path.Replace('\\', '/');
            int at = slashed.IndexOf("GameData/", StringComparison.OrdinalIgnoreCase);
            string inZip = at < 0 ? slashed : slashed[at..];
            if (!entryByPath.ContainsKey(inZip)) yield return inZip;
        }
    }

    private List<string>? modOnlyPaths;

    /// <summary>The paths of the mod's files that base.zip does not have, listed once.</summary>
    private List<string> ModOnlyPaths()
    {
        if (modOnlyPaths is not null) return modOnlyPaths;
        modOnlyPaths = [];
        string? gameData = modFolder is null ? null : Path.Combine(modFolder, "GameData");
        if (gameData is null || !Directory.Exists(gameData)) return modOnlyPaths;
        try
        {
            foreach (string file in Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories))
            {
                string path = Path.GetRelativePath(modFolder!, file).Replace(Path.DirectorySeparatorChar, '/');
                if (!entryByPath.ContainsKey(path)) modOnlyPaths.Add(path);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // a folder that cannot be listed adds nothing
        }
        return modOnlyPaths;
    }

    /// <summary>
    /// The text of a file by its full path inside base.zip (as <see cref="PathsWhere"/> gives it), or a file the mod adds
    /// of its own (as <see cref="PathsWithModWhere"/> gives it).
    /// </summary>
    public string? ReadPath(string path)
    {
        if (ChangedFileFor(path) is ChangedFile changed) return changed.Text;
        ZipArchiveEntry? entry = entryByPath.GetValueOrDefault(path.Replace('\\', '/'));
        if (entry is not null) return TextOf(entry);
        return ModPathOf(path) is string own && File.Exists(own) ? File.ReadAllText(own, Encoding.UTF8) : null;
    }

    /// <summary>
    /// Where a file of the mod would be: base.zip's "GameData/Generated/..." is the mod folder's
    /// "GameData\Generated\...". Null when no mod is open.
    /// </summary>
    public string? ModPathOf(string zipPath) =>
        modFolder is null ? null : Path.Combine([modFolder, .. zipPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)]);

    /// <summary>A file's text: the mod's copy when it has one, else base.zip's.</summary>
    private string TextOf(ZipArchiveEntry entry)
    {
        if (ModPathOf(entry.FullName) is string own && File.Exists(own)) return File.ReadAllText(own, Encoding.UTF8);
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Closes base.zip.</summary>
    public void Dispose() => baseZip?.Dispose();
}
