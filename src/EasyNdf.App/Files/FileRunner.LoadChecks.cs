using System.Collections.Concurrent;
using System.IO;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.Checks;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Files;

/// <summary>After a WARNO run: what the game asks of its files together (<see cref="LoadChecks"/>, <see cref="NameChecks"/>), looked for in what the run made, and said.</summary>
public sealed partial class FileRunner
{
    /// <summary>The texts this run made of the files the checks read, by their place under GameData.</summary>
    private readonly Dictionary<string, string> madeByPlace = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ids and names in each file this run changed.</summary>
    private readonly Dictionary<FileEntry, NameChecks> namesMade = [];

    /// <summary>The files on the list with rules to run, whether this run took them or not.</summary>
    private IReadOnlySet<FileEntry> filesWithRules = new HashSet<FileEntry>();

    /// <summary>Keeps what a file became for the checks after the run.</summary>
    /// <param name="changed">Whether the rules changed it.</param>
    private void KeepForLoadChecks(FileEntry entry, string text, bool changed)
    {
        if (entry.Game != Data.Game.GameTitle.Warno || TutorialSample.Is(entry)) return;
        if (LoadChecks.PlaceOf(entry.Folder, entry.Name) is string place) lock (madeByPlace) madeByPlace[place] = text;
        if (changed && entry.Name.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase))
        {
            NameChecks names = NameChecks.Of(entry.Name, text);
            lock (namesMade) namesMade[entry] = names;
        }
    }

    /// <summary>
    /// Looks for them. A file not in this run is read as the game will: as the list has it when no rule changes it, else
    /// the copy in the mod exported into, else the game's own; what needs one that is on the list with rules but was not
    /// run (a Preview of one file) is not judged.
    /// </summary>
    private async Task<List<(LoadProblem Problem, FileEntry? Row)>> FindLoadProblems(List<FileEntry> finished)
    {
        List<NameChecks> names;
        lock (namesMade) names = [.. finished.Where(namesMade.ContainsKey).Select(entry => namesMade[entry])];
        lock (namesMade) namesMade.Clear();
        List<FileEntry> made = [.. finished.Where(entry => entry.Game == Data.Game.GameTitle.Warno && !TutorialSample.Is(entry))];
        if (made.Count == 0) return [];
        FileEntry near = made[0];
        var listed = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (FileEntry entry in model.Entries.Where(entry => entry.On && entry.Game == Data.Game.GameTitle.Warno && !TutorialSample.Is(entry)))
            if (LoadChecks.PlaceOf(entry.Folder, entry.Name) is string place) listed.TryAdd(place, entry);
        List<LoadProblem> found = await Task.Run(() =>
        {
            List<LoadProblem> all = [.. names.SelectMany(file => file.Twice), .. NameChecks.Between(names)];
            Dictionary<string, string> texts;
            lock (madeByPlace) texts = new Dictionary<string, string>(madeByPlace, StringComparer.OrdinalIgnoreCase);
            if (texts.Count > 0) all.AddRange(FindBetweenFiles(texts, listed, near));
            return all;
        });
        FileEntry? RowOf(LoadProblem problem) => made.FirstOrDefault(entry => entry.Name.Equals(problem.File, StringComparison.OrdinalIgnoreCase));
        return [.. found.Select(problem => (problem, RowOf(problem)))];
    }

    /// <summary>Says them: on the row of each file they are in, and in the popup of an export that stops, else in a notice.</summary>
    private void SayLoadProblems(List<(LoadProblem Problem, FileEntry? Row)> found, List<FileEntry> finished, bool write)
    {
        if (found.Count == 0) return;
        List<Stop> stops = [.. found.Select(each => new Stop(LoadProblemTexts.About(each.Problem), LoadProblemTexts.Of(each.Problem), each.Row)
            { OfSeveral = count => LoadProblemTexts.Of(each.Problem, count), Effect = LoadProblemTexts.EffectOf(each.Problem), Wrong = LoadProblemTexts.WrongName(each.Problem), Look = LoadProblemTexts.LookOf(each.Problem) })];
        // what is in a file this run did not make comes of one it did: said on the first the checks read
        FileEntry? near = finished.FirstOrDefault(entry => entry.Game == Data.Game.GameTitle.Warno && LoadChecks.PlaceOf(entry.Folder, entry.Name) is not null);
        foreach (IGrouping<FileEntry, Stop> inFile in stops.Where(stop => (stop.Row ?? near) is not null).GroupBy(stop => (stop.Row ?? near)!))
        {
            FileEntry row = inFile.Key;
            string said = FirstOf([.. inFile]);
            // what another check found of the file stays before it
            row.Message = row.IsError && row.Message != "" ? row.Message.TrimEnd('.', '。') + "; " + said : said;
            row.IsError = true;
            model.RowChanged(row);
        }
        if (write) StopsGeneration.AddRange(stops);
        if (!IsSaidInPopup(write))
            model.Say(Texts.Get("Files.Run.Stop.WontRun", ("game", (near ?? finished[0]).Game.Name)), NoticeKind.Problem,
                ShowStops is { } show ? new NoticeAction(Texts.Get("Armory.Update.Show"), () => show(stops)) : null);
    }

    private List<LoadProblem> FindBetweenFiles(Dictionary<string, string> made, Dictionary<string, FileEntry> listed, FileEntry near)
    {
        string? baseZip = BaseZipFor(near);
        using GameDataFiles? game = baseZip is null ? null : new GameDataFiles(baseZip), mod = baseZip is null || ModFolderWrittenTo(near) is not string folder ? null : new GameDataFiles(baseZip, folder);
        var kept = new ConcurrentDictionary<string, Lazy<string?>>(StringComparer.OrdinalIgnoreCase);
        var keptGame = new ConcurrentDictionary<string, Lazy<string?>>(StringComparer.OrdinalIgnoreCase);
        // the zip is read by one at a time; what is asked again is at hand
        string? ReadFrom(GameDataFiles? files, string place)
        {
            if (files is null) return null;
            try { lock (files) return files.ReadPath("GameData/" + place); }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
        }
        string? GameText(string place) => keptGame.GetOrAdd(place, _ => new Lazy<string?>(() => ReadFrom(game, place))).Value;
        // a file a mod carries takes that place in the mod; which of the two the game reads is not judged when this run made one too
        Dictionary<string, string> carried = CarriedFiles(near).GroupBy(file => file.Place, StringComparer.OrdinalIgnoreCase).ToDictionary(same => same.Key, same => same.Last().Kept, StringComparer.OrdinalIgnoreCase);
        string? TextOf(string place) => kept.GetOrAdd(place, _ => new Lazy<string?>(() =>
            carried.TryGetValue(place, out string? own) ? made.ContainsKey(place) ? null : TextIn(own)
            : made.TryGetValue(place, out string? text) ? text
            : listed.TryGetValue(place, out FileEntry? entry) ? filesWithRules.Contains(entry) ? null : TextAsItIs(entry)
            : mod is null ? GameText(place) : ReadFrom(mod, place))).Value;
        List<LoadProblem> found = LoadChecks.FindNew(TextOf, GameText, made.ContainsKey);
        // a name none of the files read has may still be given in another: one of a mod's own, say
        HashSet<string> sought = [.. found.Where(problem => IsSoughtByName(problem.Fault) && problem.About != "").Select(problem => problem.About)];
        if (sought.Count == 0) return found;
        HashSet<string> elsewhere = QuotedElsewhere(sought, near);
        return [.. found.Where(problem => !IsSoughtByName(problem.Fault) || !elsewhere.Contains(problem.About))];
    }

    /// <summary>The .ndf files the mods that run carry (their File rules): the place of each under GameData, and where it is kept.</summary>
    private static List<(string Place, string Kept)> CarriedFiles(FileEntry near) =>
        [.. Mods.ModStack.RunningFor(near.Game).SelectMany(running => running.Presets).SelectMany(preset => FileAndTextRules.FilesOf(preset.Rules))
            .Select(file => (Place: file.Destination.Replace('\\', '/'), Kept: AppData.Current.ModFileStore.PathOf(file.StoredName)))
            .Where(file => file.Kept is not null && file.Place.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase) && file.Place.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase))
            .Select(file => (file.Place["GameData/".Length..], file.Kept!))];

    private static string? TextIn(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsSoughtByName(LoadFault fault) =>
        fault is LoadFault.NoLook or LoadFault.NoPicture or LoadFault.UnknownTrait or LoadFault.UnknownSpecialty or LoadFault.UnknownDivisionType;

    /// <summary>Of these names, those another .ndf file gives in quotes: one on the list, one the mods' File rules carry, or one in the mod exported into.</summary>
    private HashSet<string> QuotedElsewhere(IReadOnlySet<string> names, FileEntry near)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        void Look(string? text)
        {
            if (text is null) return;
            foreach (string name in names)
                if (!found.Contains(name) && (text.Contains('"' + name + '"', StringComparison.Ordinal) || text.Contains('\'' + name + '\'', StringComparison.Ordinal))) found.Add(name);
        }
        HashSet<string> read = new(LoadChecks.Files.Select(Path.GetFileName).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (FileEntry entry in model.Entries.Where(entry => entry.On && entry.Game == near.Game && entry.Name.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase) && !read.Contains(entry.Name)).ToList())
            Look(TextAsItIs(entry));
        try
        {
            foreach ((_, string kept) in CarriedFiles(near)) Look(TextIn(kept));
            if (ModFolderWrittenTo(near) is string modFolder)
                foreach (string file in Directory.EnumerateFiles(Path.Combine(modFolder, "GameData"), "*.ndf", SearchOption.AllDirectories))
                    if (!read.Contains(Path.GetFileName(file))) Look(File.ReadAllText(file));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        return found;
    }

    /// <summary>The game's base.zip for a file; null when the game is not found.</summary>
    private static string? BaseZipFor(FileEntry near)
    {
        try
        {
            return Editor.ImpactNames.GameFolder([near.ExportFolder is null ? null : ExportPathOf(near), near.Source]) is string gameFolder
                && Data.Game.GameInstall.BaseZipOf(gameFolder) is string baseZip && File.Exists(baseZip) ? baseZip : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>The WARNO mod's folder a file is exported into; null for any other folder.</summary>
    private static string? ModFolderWrittenTo(FileEntry near) =>
        near.ExportFolder is not null && FileAndTextRules.ModFolderOf(ExportPathOf(near)) is string folder && Directory.Exists(Path.Combine(folder, "GameData")) ? folder : null;
}
