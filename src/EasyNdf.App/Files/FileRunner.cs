using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.App.Rules;
using EasyNdf.Data;
using EasyNdf.Data.Checks;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Engine;
using EasyNdf.Engine.Editing;
using EasyNdf.Engine.Export;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;
using EasyNdf.App.Editor;
using EasyNdf.App.Mods;
using EasyNdf.App.Text;

namespace EasyNdf.App.Files;

/// <summary>
/// Preview and Run export (the HTML app's <c>runJobs</c>): runs each file's preset on it, one file at a time, and says
/// on each row what happened. Run export writes each edited file into its export folder, keeping the folders it sat in.
/// </summary>
public sealed partial class FileRunner(FileListModel model, RunSettings settings)
{
    /// <summary>
    /// Asks which WARNO mod an export of UNITS.csv is for, by the mod's folder name, when its export folder is in no
    /// mod (see <see cref="GameModFor"/>); null when the user cancels, which stops the export.
    /// </summary>
    public Func<string, Task<string?>>? AskGameMod { get; init; }

    /// <summary>"Show Them" on the notice of files with values that would stop mod generation: shows them, the first one given.</summary>
    public Action<FileEntry>? ShowFilesWithErrors { get; init; }

    /// <summary>Something an export found that stops the game's mod generation, or closes the game later on.</summary>
    /// <param name="About">What it is about, by descriptor, or its file.</param>
    /// <param name="Problem">What is wrong, in a few words that follow the name of that, with no full stop.</param>
    /// <param name="Row">The file it is in; null for none.</param>
    /// <param name="Name">For a name no file makes: what it is and what names it; null for any other problem.</param>
    public sealed record Stop(string About, string Problem, FileEntry? Row = null, Data.Units.MissingName? Name = null)
    {
        /// <summary>What is wrong, said of so many things at once: "Need …" for "Needs …"; null where the words are the same.</summary>
        public Func<int, string>? OfSeveral { get; init; }

        /// <summary>What it does; null where that is that mod generation fails.</summary>
        public string? Effect { get; init; }

        /// <summary>The wrong name a rule that caused it has in its text ("" for none).</summary>
        public string Wrong { get; init; } = "";

        /// <summary>For a value: the error, with the rule that wrote it.</summary>
        public RunValueError? Value { get; init; }

        /// <summary>
        /// For a unit's look, made without a name of its own: the name the look goes by in its file, and its class, which is what
        /// the run's log calls it. Null for anything else.
        /// </summary>
        public (string Name, string Class)? Look { get; init; }

        /// <summary>All of it in a line, for a file's row, a notice and the Export log.</summary>
        public string Line => About == "" ? Problem : Texts.WithColon(About) + " " + Problem;
    }

    /// <summary>
    /// What an export found that stops the game's mod generation (too few weapons for a squad's soldiers, weapons sharing
    /// an ammo box with different shots a salvo, a unit the game no longer has). It is found before any file is written,
    /// and nothing is (<see cref="Stopped"/>); with "Hold back files that fail the safety check" off, the files are
    /// written all the same, and only the mod is not generated.
    /// </summary>
    public List<Stop> StopsGeneration { get; } = [];

    /// <summary>Shows what would stop an export in a list, for the notice of a run that did not stop.</summary>
    public Action<IReadOnlyList<Stop>>? ShowStops { get; init; }

    /// <summary>Whether the export was stopped by what it found, before any file was written.</summary>
    public bool Stopped { get; private set; }

    /// <summary>What an export writes once its checks have passed, in the order the files ran; null while nothing is held.</summary>
    private List<(FileEntry Entry, Action Write)>? held;

    /// <summary>Where the texts held are kept meanwhile, so hundreds of megabytes do not wait in memory.</summary>
    private string? heldFolder;

    /// <summary>Does something that writes: at once, or once the checks have passed when the export holds its files.</summary>
    private void Write(FileEntry entry, Action write)
    {
        if (held is null) write();
        else held.Add((entry, write));
    }

    /// <summary>What this export wrote besides the list's files, by full path: the dictionaries it made, the Armory's pictures, and the files the File rules carry.</summary>
    public HashSet<string> AlsoWritten { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The popup about names the game no longer has, opened once a run finds some, given whether the export stopped on them (<see cref="RemovedNamesFix.AskAfterRun"/>).</summary>
    public Func<bool, Task>? AskRemovedNames { get; init; }

    /// <summary>The Export window's "overwrite my source files" was ticked: a file may be written over the one it was added from.</summary>
    public bool OverwriteSource { get; init; }

    /// <summary>Every file goes into the folder chosen, whatever folder it has (the .zip's files, gathered first in a folder of their own).</summary>
    public bool EveryFileToChosenFolder { get; init; }

    /// <summary>The WARNO mod this export's UNITS.csv goes into, by its folder name; null when it writes none.</summary>
    private string? namesFileMod;

    /// <summary>The values' types and limits, for the check of what the rules write; null when no WARNO file runs.</summary>
    private ValueGuide? valueGuide;

    /// <summary>
    /// Runs the rules on every file that is on and has rules to run (<see cref="FilesThatRun"/>).
    /// </summary>
    /// <param name="write">True for Run export, false for Preview.</param>
    /// <param name="chooseExportFolder">
    /// Asks for an export folder, for every file when "Ask for the export folder each time" is on, else for the files
    /// that have none; null when the user cancels, which stops the export.
    /// </param>
    /// <param name="skipped">Files left out of this run, such as files EasyNDF exported before that the user chose to skip.</param>
    public async Task Run(bool write, Func<Task<string?>> chooseExportFolder, IReadOnlySet<FileEntry>? skipped = null)
    {
        if (model.IsBusy) return;
        runStartedUtc = DateTime.UtcNow;
        lock (dictionariesWritten) dictionariesWritten.Clear();
        bool everyFile = write && settings.ExportEveryFile;
        List<FileEntry> withRules = FilesThatRun(model.Entries, everyFile), list = [.. withRules.Where(e => skipped?.Contains(e) != true)];
        filesWithRules = withRules.ToHashSet();
        // MimeticImpactMapping.ndf first: the ammunition is checked against the impacts this run gives it, as a mod adds
        // its own impacts there (YSM's nukes)
        list = [.. list.OrderBy(entry => entry.Name.Equals(FxImpactsFile, StringComparison.OrdinalIgnoreCase) ? 0 : 1)];
        if (list.Count == 0)
        {
            model.Warn(model.Entries.Any(e => e.On && e.Source is null)
                ? Texts.Get("Files.Run.NotLoaded")
                : Texts.Get("Files.Run.NothingToRun"));
            return;
        }
        // two variables of one name where both can be seen: nothing runs until one is renamed
        if (VariableClashOf(SharedVariables.Build(ModStack.Running, [], (_, _) => [], (_, _, _, _, _) => throw new InvalidOperationException())) is string clash)
        {
            model.Warn(clash);
            return;
        }

        if (write)
        {
            // Every file gets the folder chosen now, when the user wants to be asked each time; otherwise the files with
            // no export folder get one, chosen once for all of them.
            List<FileEntry> withoutFolder = settings.AskExportFolder || EveryFileToChosenFolder ? list : list.Where(e => e.ExportFolder is null).ToList();
            if (withoutFolder.Count > 0)
            {
                string? folder = await chooseExportFolder();
                if (folder is null) return;
                model.SetExportFolder(withoutFolder, folder);
                // files added from other folders of the same GameData (its Generated folder, and GameData itself for
                // MODDING.csv) each go into their own folder beside the others, as in the game's mod, not all into one
                if (settings.KeepFolderStructure && withoutFolder.Select(ExportGameDataOf).FirstOrDefault(found => found is not null) is string gameData)
                    foreach (FileEntry entry in withoutFolder)
                        if (AddedFromInGameData(entry) is string added && Path.Combine(gameData, added) is string own
                            && !string.Equals(Path.TrimEndingDirectorySeparator(own), Path.TrimEndingDirectorySeparator(entry.ExportFolder!), StringComparison.OrdinalIgnoreCase))
                            model.SetExportFolder([entry], own);
            }
            // (Asking about the mod's watermark first, when it says to ask, comes with the watermark window.)
            FileEntry? namesFile = list.FirstOrDefault(entry => WritesDictionary(entry) && GoesIntoGameModFolder(entry));
            dictionariesToMake = DictionariesToMake(list);
            // a dictionary on the Files tab, or one the export makes, goes into the WARNO mod's Localisation folder;
            // Steel Division 2's goes into GameData\Localisation itself, so no mod folder is asked for it
            bool makesWarnoDictionary = dictionariesToMake.Any(dictionary => dictionary.Game == Data.Game.GameTitle.Warno);
            string? dictionaryExportFolder = namesFile?.ExportFolder ?? (makesWarnoDictionary ? list.Select(entry => entry.ExportFolder).FirstOrDefault(folder => folder is not null) : null);
            if (dictionaryExportFolder is not null)
            {
                namesFileMod = await GameModFor(dictionaryExportFolder);
                if (namesFileMod is null) return;
            }
        }

        valueGuide = list.Any(ChecksValues) ? await ValueGuideOrNone() : null;
        model.StartProgress(write);
        var finished = new List<FileEntry>();
        model.IsBusy = true;
        // the window stays smooth while the files run, and what running them left behind is given back at the end
        using IDisposable longWork = Memory.DuringLongWork();
        RunsAhead? ahead = null;
        PrepareFilesNotOnList();
        try
        {
            // the Export log (Settings, Debug), when it is on: what every rule did, written when the run ends
            exportLog = ExportLog.Start(write);
            if (write)
            {
                // Check rules set to stop the export run first, on their own: one that fails stops it before any file is written
                if (await FailedStoppingChecks(list) is { Count: > 0 } failed)
                {
                    SayStopped(failed);
                    foreach ((FileEntry stoppedIn, RunWarning warning) in failed)
                        exportLog?.Note($"Export stopped before any file was written: {stoppedIn.Name}, Check rule \"{warning.Rule}\": {warning.Message}");
                    exportLog?.Stopped();
                    return;
                }
                await GiveDeckNumbers(list);
                // DeckSerializer.ndf may run now only for the rules just added: it goes where the other files go
                foreach (FileEntry entry in FilesThatRun(model.Entries, everyFile).Where(e => skipped?.Contains(e) != true).Except(list).ToList())
                {
                    if (entry.ExportFolder is null && list.Select(each => each.ExportFolder).FirstOrDefault(folder => folder is not null) is string folder)
                        model.SetExportFolder([entry], folder);
                    list.Add(entry);
                }
            }
            model.Say("");
            // Every file's work is taken now, before the first one runs: its rules and where its text is. A rule or a
            // file changed meanwhile (on the Mods tab, in the Armory or the File Editor) then reaches the next export
            // whole, not just the files this one has not reached yet.
            var works = new Dictionary<FileEntry, FileWork>();
            // the files generated divisions are made from are worked out once for each game, for every file that makes them
            var generatedInputs = new Dictionary<Data.Game.GameTitle, List<GeneratedListsMaker.Input>>();
            List<ModToRun> modsToRun = ModsToRun();
            foreach (FileEntry entry in list) works[entry] = WorkFor(entry, model.Entries, generatedInputs, modsToRun);
            LeaveOutCardsOfMissingUnits(works);
            await LeaveOutDeckNumbersOfMissingUnits(list, works, write);
            foreach (FileEntry entry in list) entry.ClearMessage();
            // A row with no rules that is not part of this run drops the message left by an earlier "every file" export.
            foreach (FileEntry entry in model.Entries.Except(list))
                if (entry.Message != "" && !entry.IsError && !entry.HasRules) entry.ClearMessage();

            // Every row says where it is in the run: waiting, working, then what happened.
            foreach (FileEntry entry in list)
            {
                entry.Message = Texts.Get("Files.Run.Waiting");
                entry.RemovedNames = null;
                model.RowChanged(entry);
            }
            using Work.Job job = Work.Start("");
            // nothing is written until every file has run and what stops mod generation has been looked for
            if (write && settings.HoldBackFailing) held = [];
            ahead = new RunsAhead(list, works, (entry, work) => model.IsCancelRequested ? null : RunRules(entry, work, write));
            foreach (FileEntry entry in list)
            {
                if (model.IsCancelRequested) break;
                job.Rename(Texts.Get(write ? "Main.Usage.Job.Exporting" : "Main.Usage.Job.Previewing", ("done", finished.Count + 1), ("count", list.Count)));
                model.ShowProgress(entry.Name, finished.Count, list.Count);
                entry.Message = Texts.Get("Files.Run.Working");
                model.RowChanged(entry);
                FileWork work = works[entry];
                Task<RulesRun?>? started = ahead.Take(entry);
                await Task.Run(() => RunOne(entry, write, everyFile, work, started));
                finished.Add(entry);
                // its rules' copies are done with
                works.Remove(entry);
                model.DetailsRow ??= entry;
                // a file held back, or with nothing to write, has said so: its message stays
                if (held is { Count: > 0 } && ReferenceEquals(held[^1].Entry, entry) && !entry.IsError && !ReferenceEquals(saidUnchanged, entry)) entry.Message = Texts.Get("Files.Run.Waiting");
                model.RowChanged(entry);
            }
            if (held is not null) await WriteWhatWasHeld(finished, list);
        }
        finally
        {
            held = null;
            if (ahead is not null) await ahead.LeftOver();
            DeleteHeldFolder();
            // written before the buttons come back, so a new run does not start while it is zipped
            if (exportLog is not null) await exportLog.Finish(list.Count, finished.Count < list.Count);
            exportLog = null;
            model.IsBusy = false;
        }
        // the Files tab says why, in a popup
        if (Stopped)
        {
            // before the popup: what the run left behind would otherwise stay for as long as it is open
            longWork.Dispose();
            model.Say("");
            if (AskRemovedNames is { } askOfNames && finished.Any(entry => entry.RemovedNames is { Count: > 0 })) await askOfNames(true);
            return;
        }
        // after the buttons come back, which clears the note
        if (finished.Count < list.Count) SayCancelled(list.Except(finished), finished.Count, list.Count);
        // Tuned for speed: the names the game no longer has are asked about as soon as the files are done, while the
        // slower checks below (seconds on a full list) go on behind the popup
        if (!wasChecked) SayRemovedNames(finished);
        Task? asking = AskRemovedNames is { } ask && finished.Any(entry => entry.RemovedNames is { Count: > 0 }) ? ask(false) : null;
        lock (conflictsFound)
        {
            ModConflictList.Found(conflictsFound);
            conflictsFound.Clear();
        }
        if (write)
        {
            // first, so what the export writes itself below (pictures, dictionaries) comes after and wins
            int sourceFilesCopied = await Task.Run(() => CopySourceModFiles(finished));
            if (sourceFilesCopied > 0) model.Say(Texts.Count("Files.Run.SourceFiles.Copied", sourceFilesCopied));
            WriteDivisionExtras(finished);
            SayModFilesWritten();
            MakeDictionaries(dictionariesToMake, finished);
            WarnOfDictionariesNotDeclared(finished);
            if (deckNumbersGiven.Count > 0)
                model.Say(Texts.Get("Files.Run.DeckNumbersGiven", ("units", string.Join(", ", deckNumbersGiven))));
            if (cardsLeftOut.Count > 0)
                model.Say(Texts.Get("Files.Run.CardsLeftOut", ("units", string.Join(", ", cardsLeftOut.Order(StringComparer.Ordinal).Select(unit => Divisions.BattlegroupView.ShortName(unit))))), NoticeKind.Caution);
            if (deckNumbersMoved.Count > 0)
                model.Say(Texts.Get("Files.Run.DeckNumbersMoved", ("units", string.Join("; ", deckNumbersMoved))));
            if (divisionNumbersMoved.Count > 0)
                model.Say(Texts.Get("Files.Run.DivisionNumbersMoved", ("divisions", string.Join("; ", divisionNumbersMoved))));
        }
        // files with rules that are not on the list: those rules ran nowhere, and other rules may need what they make
        if (finished.Count == list.Count) SayFilesNotOnList();
        // last, so the export's other notices do not push it out of sight
        if (!wasChecked) await Check(finished, write);
        longWork.Dispose();
        if (asking is not null) await asking;
    }

    /// <summary>Whether the checks for what stops mod generation were made before the files were written.</summary>
    private bool wasChecked;

    /// <summary>
    /// The files have all run: what stops mod generation is looked for in what they made. With any, nothing is written and
    /// the export is <see cref="Stopped"/>; else each file held is written, in the order they ran. Cancel stops it before
    /// the next file, the files left taken out of <paramref name="finished"/>.
    /// </summary>
    private async Task WriteWhatWasHeld(List<FileEntry> finished, List<FileEntry> list)
    {
        List<(FileEntry Entry, Action Write)> all = held!;
        held = null;
        if (!model.IsCancelRequested && finished.Count == list.Count)
        {
            // a file that failed, is not valid or has values the game stops on: red already, with why on its row
            StopsGeneration.AddRange(finished.Where(entry => entry.IsError).SelectMany(FailedFile));
            SayRemovedNames(finished);
            await Check(finished, write: true);
            wasChecked = true;
            Stopped = StopsGeneration.Count > 0 || finished.Any(entry => entry.RemovedNames is { Count: > 0 });
        }
        if (Stopped)
        {
            // a file's values are in its own part of the log: here only how many
            exportLog?.Note("Export stopped before any file was written: mod generation would stop.",
                [.. StopsGeneration.Where(stop => stop.Value is not null).GroupBy(stop => stop.Row).Select(file => file.Key?.Name + ": " + file.Key?.Message),
                 .. StopsGeneration.Where(stop => stop.Value is null).Select(stop => stop.Line)]);
            exportLog?.Stopped();
            foreach (FileEntry entry in all.Select(each => each.Entry).Distinct().Where(entry => !entry.IsError))
            {
                entry.Message = Texts.Get("Files.Run.NotExported");
                model.RowChanged(entry);
            }
            return;
        }
        for (int at = 0; at < all.Count; at++)
        {
            Action write = all[at].Write;
            if (model.IsCancelRequested)
            {
                finished.RemoveAll(all.Skip(at).Select(each => each.Entry).ToHashSet().Contains);
                return;
            }
            // Tuned for speed: files are written some at a time, each row said after them: going back to the window's
            // thread between thousands of small files took longer than writing them. Keep it that way when tidying.
            int first = at;
            at = await Task.Run(() =>
            {
                long started = Environment.TickCount64;
                write();
                int last = first;
                while (last + 1 < all.Count && !model.IsCancelRequested && Environment.TickCount64 - started < 40) all[++last].Write();
                return last;
            });
            for (int row = first; row <= at; row++) model.RowChanged(all[row].Entry);
        }
    }

    /// <summary>The files of this run whose rows say that they have values the game stops on.</summary>
    private readonly HashSet<FileEntry> heldForValues = [];

    /// <summary>What is wrong with a file that failed: each value the game stops on, or else what its row says.</summary>
    private IEnumerable<Stop> FailedFile(FileEntry entry) =>
        heldForValues.Contains(entry) && entry.LastRun is { } run
            ? run.ValueErrors.Select(error => new Stop(error.Error.Descriptor == "" ? entry.Name : error.Error.Descriptor, ValueMessages.LineOf(error.Error.Problem, error.Error.FirstLine), entry)
                { Value = error, OfSeveral = count => ValueMessages.LineOf(error.Error.Problem, error.Error.FirstLine, count), Effect = error.Error.Problem.CrashesGame ? ValueMessages.WhyOf(error.Error.Problem) : null })
            : [new Stop(entry.Name, entry.Message, entry)];

    /// <summary>What a file's text is written with: at once, or read back from a file of its own it is kept in until the checks have passed.</summary>
    private Func<byte[]> Made(string text)
    {
        byte[] content = System.Text.Encoding.UTF8.GetBytes(text);
        if (held is null) return InMemory(content);
        heldFolder ??= Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "EasyNDF", "held-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        string file = Path.Combine(heldFolder, held!.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllBytes(file, content);
        return FromDisk(file);

        // apart, so what is read back later does not keep the bytes it was written from
        static Func<byte[]> InMemory(byte[] content) => () => content;
        static Func<byte[]> FromDisk(string file) => () => File.ReadAllBytes(file);
    }

    private void DeleteHeldFolder()
    {
        if (heldFolder is null) return;
        try { Directory.Delete(heldFolder, recursive: true); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        heldFolder = null;
    }

    /// <summary>
    /// Looks for what stops the game's mod generation in what a run made, on each file's row and in
    /// <see cref="StopsGeneration"/>. An export that stops on it says it in a popup, a Preview (or an export that writes
    /// the files all the same) in notices.
    /// </summary>
    private async Task Check(List<FileEntry> finished, bool write)
    {
        try { await CheckMade(finished, write); }
        // the texts the run made were kept for these checks only
        finally
        {
            lock (madeTexts) madeTexts.Clear();
            lock (madeByPlace) madeByPlace.Clear();
        }
    }

    private async Task CheckMade(List<FileEntry> finished, bool write)
    {
        SayValueErrors(finished, write);
        // Tuned for speed: the longest of the looks (half a second on the units' file) goes on beside the others
        Task<List<(LoadProblem Problem, FileEntry? Row)>> betweenFiles = FindLoadProblems(finished);
        await SayTabRowProblems(finished, write);
        // Tuned for speed: these read whole game files (about a second on a plain list, more with big mods), so they run
        // off the window's thread while the removed-names popup above is open; only their notices come back to it
        HashSet<string> onList = new(model.Entries.Where(entry => entry.On).Select(entry => entry.Name), StringComparer.OrdinalIgnoreCase);
        // the files these read that are on the list but no rule changes, which this run passed over: they stay as they are
        Dictionary<string, FileEntry> unchanged = new(StringComparer.OrdinalIgnoreCase);
        if (finished.Any(entry => entry.Game == Data.Game.GameTitle.Warno && DeckNameFiles.Contains(entry.Name)))
            foreach (FileEntry entry in model.Entries.Where(entry => entry.On && entry.Game == Data.Game.GameTitle.Warno && DeckNameFiles.Contains(entry.Name)))
                if (StackFor(entry).Count == 0) unchanged.TryAdd(entry.Name, entry);
        await CheckDeckNames(finished, write, onList, unchanged);
        await CheckMissingNames(finished, write, onList, unchanged);
        await CheckWeaponFiles(finished, write, onList, unchanged);
        await CheckDamageTable(finished, write, onList, unchanged);
        await CheckOwnModels(finished, write);
        SayLoadProblems(await betweenFiles, finished, write);
    }

    /// <summary>Whether what is found is said in the popup of an export that stops, so in no notice too.</summary>
    private bool IsSaidInPopup(bool write) => write && settings.HoldBackFailing;

    /// <summary>
    /// After a WARNO run: a unit, weapon, loadout or ability one of its files names that no file makes, as after a game
    /// update that took it out (<see cref="Data.Units.MissingNames"/>). One another file on the list, a file the mods
    /// carry or the mod exported into makes is not missing.
    /// </summary>
    private async Task CheckMissingNames(List<FileEntry> finished, bool write, IReadOnlySet<string> onList, IReadOnlyDictionary<string, FileEntry> unchanged)
    {
        List<FileEntry> made = [.. finished.Where(entry => entry.Game == Data.Game.GameTitle.Warno && Data.Units.MissingNames.Files.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))];
        if (made.Count == 0) return;
        string? TextOf(string file)
        {
            lock (madeTexts) if (madeTexts.TryGetValue(file, out string? text)) return text;
            return unchanged.TryGetValue(file, out FileEntry? asItIs) ? TextAsItIs(asItIs) : GameFileText(file, made[0]);
        }
        bool Known(string file)
        {
            lock (madeTexts) if (madeTexts.ContainsKey(file)) return true;
            return !onList.Contains(file) || unchanged.ContainsKey(file);
        }
        List<Data.Units.MissingName> missing = await Task.Run(() =>
        {
            List<Data.Units.MissingName> found = Data.Units.MissingNames.Find(TextOf, Known);
            if (found.Count == 0) return found;
            HashSet<string> elsewhere = MadeElsewhere(found.Select(name => name.Name).ToHashSet(StringComparer.Ordinal), made[0]);
            return [.. found.Where(name => !elsewhere.Contains(name.Name))];
        });
        if (missing.Count == 0) return;
        var stops = new List<Stop>();
        foreach (IGrouping<string, Data.Units.MissingName> inFile in missing.GroupBy(name => name.File))
        {
            FileEntry? row = made.FirstOrDefault(entry => entry.Name.Equals(inFile.Key, StringComparison.OrdinalIgnoreCase));
            List<string> names = [.. inFile.Select(name => name.Name).Distinct()];
            string line = Texts.Count("Files.Run.DeckNames.Row", names.Count, ("count", FileStatus.Count(names.Count)),
                ("names", string.Join(", ", names.Take(5)) + (names.Count > 5 ? " " + Texts.Get("Files.Run.DeckNames.More", ("count", names.Count - 5)) : "")));
            stops.AddRange(inFile.Select(name => new Stop(name.In, name.Name, row, name)));
            FileEntry said = row ?? made[0];
            said.IsError = true;
            said.Message = line;
            model.RowChanged(said);
        }
        if (write) StopsGeneration.AddRange(stops);
        if (!IsSaidInPopup(write))
            model.Say(Texts.Count("Files.Run.MissingNames", stops.Count, ("game", made[0].Game.Name)), NoticeKind.Problem,
                ShowStops is { } show ? new NoticeAction(Texts.Get("Armory.Update.Show"), () => show(stops)) : null);
    }

    /// <summary>Of these names, those another .ndf file makes: one on the list, one the mods' File rules carry, or one of the mod exported into that is not on the list.</summary>
    private HashSet<string> MadeElsewhere(IReadOnlySet<string> names, FileEntry near)
    {
        var made = new HashSet<string>(StringComparer.Ordinal);
        void Look(string? text)
        {
            if (text is null || !names.Any(name => !made.Contains(name) && text.Contains(name, StringComparison.Ordinal))) return;
            made.UnionWith(DeckNames.Declared(text).Where(names.Contains));
        }
        foreach (FileEntry entry in model.Entries.Where(entry => entry.On && entry.Game == near.Game && entry.Name.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase)
                     && !Data.Units.MissingNames.Files.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)).ToList())
            Look(TextAsItIs(entry));
        // rules can add one to any file: what they write is looked through as text
        foreach (Mod mod in ModStack.RunningFor(near.Game))
            foreach (JsonNode? rule in mod.Presets.SelectMany(preset => preset.Rules).Where(rule => (string?)rule?["Kind"] == "Add"))
                Look((string?)rule!["Params"]?["Text"]);
        HashSet<string> listed = new(model.Entries.Select(entry => entry.Name), StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (FileAndTextRules.CarriedFile file in ModStack.RunningFor(near.Game).SelectMany(mod => mod.Presets).SelectMany(preset => FileAndTextRules.FilesOf(preset.Rules)))
                if (file.Destination.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase) && AppData.Current.ModFileStore.PathOf(file.StoredName) is string kept && File.Exists(kept)) Look(File.ReadAllText(kept));
            if (near.ExportFolder is not null && FileAndTextRules.ModFolderOf(ExportPathOf(near)) is string modFolder && Directory.Exists(Path.Combine(modFolder, "GameData")))
                foreach (string file in Directory.EnumerateFiles(Path.Combine(modFolder, "GameData"), "*.ndf", SearchOption.AllDirectories))
                    if (!listed.Contains(Path.GetFileName(file))) Look(File.ReadAllText(file));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        return made;
    }

    /// <summary>
    /// After a WARNO export: each unit's 3D model of the user's own must still have the effect points the game won't
    /// load it without (<see cref="Data.Models.Fbx.ModelFit.NeededPoints"/>, which the unit's Done Anyway kept it
    /// without), or mod generation stops. Said in a notice, and Generate is not run.
    /// </summary>
    private async Task CheckOwnModels(List<FileEntry> finished, bool write)
    {
        if (!write || !finished.Any(entry => entry.Game == Data.Game.GameTitle.Warno)) return;
        List<(string Unit, Data.Units.OwnModel Model)> models = [.. ModStack.RunningFor(Data.Game.GameTitle.Warno).SelectMany(mod =>
            mod.Units.Select(unit => (unit.Name, unit.OwnModel)).Concat(mod.UnitEdits.Select(edit => (edit.Name ?? edit.Descriptor, edit.OwnModel))))
            .Where(each => each.OwnModel is { NeededPoints.Count: > 0 } own && own.Model("High") is not null).Select(each => (each.Item1, each.OwnModel!))];
        if (models.Count == 0) return;
        List<Stop> stops = await Task.Run(() =>
        {
            var found = new List<Stop>();
            foreach ((string unit, Data.Units.OwnModel own) in models)
            {
                string kept = own.Model("High")!.Kept;
                string? file = File.Exists(kept) ? kept : ModFolders.FindPicture(Path.GetFileName(kept));
                if (file is null) continue;
                try
                {
                    foreach (string point in Data.Models.Fbx.ModelFit.MissingIn(Data.Models.Fbx.FbxScene.Read(File.ReadAllBytes(file)), own.NeededPoints))
                        found.Add(new Stop(unit, Texts.Get("Files.Run.OwnModel.NoPoint", ("name", point))));
                }
                catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException) { }
            }
            return found;
        });
        if (stops.Count == 0) return;
        StopsGeneration.AddRange(stops);
        if (!IsSaidInPopup(write)) model.Say(string.Join("; ", stops.Select(stop => stop.Line)), NoticeKind.Problem);
    }

    /// <summary>The names the game no longer has that each file of the run writes (<see cref="RemovedNames"/>).</summary>
    private readonly Dictionary<FileEntry, List<RemovedName>> removedFound = [];

    /// <summary>
    /// The rule sets of the mods that are on that apply to none of these files, though they name a file and have rules
    /// to run: one for Ravitaillement.ndf when it is not on the list. Only mods of a game the files are
    /// of count, and rule sets whose rules are all headings or switched off are left out.
    /// </summary>
    /// <param name="onList">The files on the list that are on.</param>
    public static List<(string RuleSet, string File)> RuleSetsWithoutFile(IEnumerable<FileEntry> onList)
    {
        List<FileEntry> files = [.. onList];
        bool byName = RuleSetsApplyByName;
        var unmatched = new List<(string, string)>();
        foreach (Mod mod in ModStack.Running.Where(mod => files.Any(file => file.Game == mod.Game)))
        {
            List<ModPreset> ruleSets = mod.PresetsInOrder();
            var matched = new HashSet<ModPreset>();
            foreach (FileEntry file in files.Where(file => file.Game == mod.Game))
                matched.UnionWith(RuleSetFiles.For(file.Name, file.Folder, ruleSets, byName));
            foreach (ModPreset ruleSet in ruleSets)
            {
                if (ruleSet.IsArmoryPreset || matched.Contains(ruleSet) || RuleSetFiles.Named(ruleSet) is not { Count: > 0 } named) continue;
                // rule sets that apply by name apply to nothing while that setting is off: not a missing file
                if (ruleSet.AppliesTo is null && !byName) continue;
                if (!ruleSet.RulesToRead().Any(rule => (string?)rule?["Kind"] != "Group" && rule?["Enabled"]?.GetValue<bool>() != false)) continue;
                unmatched.AddRange(named.Select(file => (ruleSet.Name, file)));
            }
        }
        return unmatched;
    }

    /// <summary>
    /// After a run of every file: the files the mods that are on have rules for, in rule sets or the Armory, that are not
    /// on the list, with what did not run for it. Said in a notice, a line for each file.
    /// </summary>
    private void SayFilesNotOnList()
    {
        List<(string File, string What)> missing = FilesNotOnList(model.Entries.Where(entry => entry.On));
        if (missing.Count == 0) return;
        const int most = 4;
        IEnumerable<string> lines = missing.Take(missing.Count > most ? most - 1 : most).Select(each => each.File + ": " + each.What);
        if (missing.Count > most) lines = lines.Append(Texts.Get("Files.Run.DeckNames.More", ("count", missing.Count - most + 1)));
        model.Say(Texts.Count("Files.Run.NotOnList", missing.Count), NoticeKind.Problem, details: string.Join("\n", lines));
    }

    /// <summary>
    /// The files rules of the mods that are on are for that are not among these, by name, each with what did not run:
    /// "Supply rule set", "Armory weapon changes". Only mods of a game the files are of count.
    /// </summary>
    /// <param name="onList">The files on the list that are on.</param>
    public static List<(string File, string What)> FilesNotOnList(IEnumerable<FileEntry> onList)
    {
        List<FileEntry> files = [.. onList];
        var missing = new List<(string File, string What)>();
        // a dictionary is made by the export when the list has none
        foreach (IGrouping<string, string> file in RuleSetsWithoutFile(files).Where(each => !FileAndTextRules.IsDictionaryFile(each.File)).GroupBy(each => each.File, each => each.RuleSet, StringComparer.OrdinalIgnoreCase))
        {
            // a rule set named after its file, "Supply (Ravitaillement.ndf)", is "Supply" beside it
            List<string> ruleSets = [.. file.Select(name => name.Replace("(" + file.Key + ")", "", StringComparison.OrdinalIgnoreCase).Replace(file.Key, "", StringComparison.OrdinalIgnoreCase).Trim(' ', '—', '-', ':') is { Length: > 0 } rest ? rest : name).Distinct()];
            missing.Add((file.Key, ruleSets.Count > 2 ? Rules.RulesModel.Count(ruleSets.Count) : Texts.Count("Files.Run.NotOnList.RuleSets", ruleSets.Count, ("names", string.Join(", ", ruleSets)))));
        }
        foreach (Mod mod in ModStack.Running.Where(mod => files.Any(file => file.Game == mod.Game)))
        {
            HashSet<string> listed = Data.Units.UnitReader.WithUnitsFileUnderBothNames(new HashSet<string>(files.Where(file => file.Game == mod.Game).Select(file => file.Name), StringComparer.OrdinalIgnoreCase));
            foreach (ModPreset preset in ArmoryPresets.AllOf(mod))
                foreach (string file in preset.FromRules(FilesWithRulesOn, FilesOfRulesOn).Where(file => !listed.Contains(file) && !DivisionExtras.IsNamesFile(file, mod.Game)))
                {
                    string what = Texts.Get(preset.ArmoryPart switch
                    {
                        ArmoryPart.Units => "Files.Run.NotOnList.Armory.Units",
                        ArmoryPart.Weapons => "Files.Run.NotOnList.Armory.Weapons",
                        ArmoryPart.Battlegroups => "Files.Run.NotOnList.Armory.Battlegroups",
                        _ => "Files.Run.NotOnList.Armory.Divisions",
                    });
                    // one line for each file, with all that did not run for it
                    int at = missing.FindIndex(each => string.Equals(each.File, file, StringComparison.OrdinalIgnoreCase));
                    if (at < 0) missing.Add((file, what));
                    else if (!missing[at].What.Split(", ").Contains(what)) missing[at] = (missing[at].File, missing[at].What + ", " + what);
                }
        }
        return missing;
    }

    /// <summary>What <see cref="FilesOfRulesOn"/> works out, for <see cref="ModPreset.FromRules"/>.</summary>
    private static readonly object FilesWithRulesOn = new();

    private static HashSet<string> FilesOfRulesOn(JsonArray rules) => DivisionChangeRules.FilesOf(DivisionExtras.RulesThatAreOn(rules));

    /// <summary>
    /// Tuned for speed: what <see cref="FilesNotOnList"/> asks of the Armory's rules at the end of a run, worked out in the
    /// background as it starts; unpacking large mods' rules for it held the window half a second. Keep it that way when tidying.
    /// </summary>
    private static void PrepareFilesNotOnList()
    {
        List<ModPreset> presets = [.. ModStack.Running.SelectMany(ArmoryPresets.AllOf)];
        _ = Task.Run(() =>
        {
            foreach (ModPreset preset in presets) preset.PrepareFromRules(FilesWithRulesOn, FilesOfRulesOn);
        });
    }

    /// <summary>
    /// After a WARNO run: the files that still write a value name or class the game took out, which stops mod generation.
    /// Each such file's row says how many, in short (its tooltip lists them); the Files tab then asks about them in a
    /// popup (<see cref="RemovedNamesFix.AskAfterRun"/>).
    /// </summary>
    private void SayRemovedNames(List<FileEntry> finished)
    {
        List<(FileEntry Entry, List<RemovedName> Names)> found;
        lock (removedFound)
        {
            found = [.. finished.Where(removedFound.ContainsKey).Select(entry => (entry, removedFound[entry]))];
            removedFound.Clear();
        }
        foreach ((FileEntry entry, List<RemovedName> names) in found)
        {
            string said = Texts.Count("Files.Run.RemovedNames.Row", names.Count, ("count", FileStatus.Count(names.Count)));
            // after a problem the weapon check put on the row, else in place of the run's status
            entry.Message = entry.IsError && entry.Message != "" ? entry.Message + " " + said : said;
            entry.IsError = true;
            entry.RemovedNames = names;
            model.RowChanged(entry);
        }
    }

    /// <summary>One name the game no longer has, as the row's tooltip and the popup say it.</summary>
    public static string RemovedLine(RemovedName name) => name.Descriptor + ": " + name.Name;

    /// <summary>
    /// The Check rules set to stop the export ("Stop the export") that fail, with their files: each file holding one is
    /// run once without writing, before the export writes anything. None when no file holds one.
    /// </summary>
    private async Task<List<(FileEntry Entry, RunWarning Warning)>> FailedStoppingChecks(List<FileEntry> list)
    {
        var failed = new List<(FileEntry, RunWarning)>();
        // Tuned for speed: with no such rule in any mod that can run, each file's rules are not copied to look for one.
        // Keep it that way when tidying.
        if (!ModStack.Running.Append(AppData.Current.OpenMod).Any(mod => mod.Presets.Any(ruleSet => ruleSet.FromRules(HasStopping, HasOneStopping) == "yes"))) return failed;
        List<FileEntry> holding = [.. list.Where(entry => !WritesDictionary(entry) && StackFor(entry).SelectMany(part => part.Rules).Any(StopsExport))];
        if (holding.Count == 0) return failed;
        var generatedInputs = new Dictionary<Data.Game.GameTitle, List<GeneratedListsMaker.Input>>();
        foreach (FileEntry entry in holding)
        {
            if (model.IsCancelRequested) break;
            model.ShowProgress(entry.Name, failed.Count, holding.Count);
            FileWork work = WorkFor(entry, model.Entries, generatedInputs);
            if (MakeAtExport(work.Stack, work.GeneratedInputs, work.OrderInputs) is not null) continue;
            (RunResult result, _) = await Task.Run(() => RunStack(entry, work.Stack, work.Content.Text(), wantText: false, logLimit: 0, work.OtherFiles));
            failed.AddRange(result.Warnings.Where(warning => warning.Type == RuleRunner.StopsExport).Select(warning => (entry, warning)));
        }
        return failed;
    }

    /// <summary>What <see cref="HasOneStopping"/> works out, for <see cref="ModPreset.FromRules"/>.</summary>
    private static readonly object HasStopping = new();

    private static string HasOneStopping(JsonArray rules) => rules.Any(StopsExport) ? "yes" : "no";

    /// <summary>Whether a rule is a Check rule, switched on, set to stop the export when it fails.</summary>
    private static bool StopsExport(JsonNode? rule) =>
        (string?)rule?["Kind"] == "Check" && !JsonValues.IsFalse(rule["Enabled"]) && JsonValues.IsTruthy(rule["Params"]?["StopExport"]);

    /// <summary>The export stopped by failed Check rules: each file says which of its rules stopped it, and the note names the first.</summary>
    private void SayStopped(List<(FileEntry Entry, RunWarning Warning)> failed)
    {
        foreach (var group in failed.GroupBy(each => each.Entry))
        {
            group.Key.Message = Texts.Get("Files.Run.Stopped.Row", ("rule", group.First().Warning.Rule));
            group.Key.IsError = true;
            model.RowChanged(group.Key);
        }
        (FileEntry entry, RunWarning warning) = failed[0];
        model.Warn(Texts.Get("Files.Run.Stopped", ("rule", warning.Rule), ("file", entry.Name), ("message", warning.Message)));
    }

    /// <summary>Whether a file's export is checked for values that would stop mod generation: WARNO's files are, as the guide is WARNO's.</summary>
    private static bool ChecksValues(FileEntry entry) => entry.Game == Data.Game.GameTitle.Warno;

    /// <summary>The guide to the values' types and limits; null if it cannot be read, and the files then run unchecked.</summary>
    private static async Task<ValueGuide?> ValueGuideOrNone()
    {
        try { return await EditorGuide.Get(); }
        catch (Exception error) when (error is InvalidOperationException or IOException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// After a run of WARNO's units, divisions or decks files: says when a unit is in an Armory tab a division that
    /// offers it has no cost row for, which crashes the game as it generates the mod with no word of why, or when a
    /// ready-made deck holds more packs of a tab than the row has slots (<see cref="TabRows"/>). The six files are read
    /// as the rules leave them; with one of them not on the Files tab, nothing is checked.
    /// </summary>
    private async Task SayTabRowProblems(List<FileEntry> finished, bool write)
    {
        // Tuned for speed: the texts this run made are read as they are; running the rules on the files again took
        // seconds with a large mod. Only a file not run, or a run that left cards out of its copies of the rules, is
        // made again. Keep it that way when tidying.
        Dictionary<FileEntry, string> madeNow;
        lock (madeForTabRows)
        {
            madeNow = cardsLeftOut.Count == 0 ? new(madeForTabRows) : [];
            madeForTabRows.Clear();
        }
        FileEntry? Listed(string name) => model.Entries
            .Where(entry => entry.Game == Data.Game.GameTitle.Warno && entry.Source is not null && !TutorialSample.Is(entry) && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(entry => entry.Folder.Contains("Generated", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        FileEntry? units = Listed(Data.Units.UnitReader.TacticalUnitsFile) ?? Listed("UniteDescriptor.ndf");
        List<FileEntry?> others = [.. TabRows.Files.Select(Listed)];
        if (units is null || others.Any(entry => entry is null)) return;
        List<FileEntry> all = [units, .. others.OfType<FileEntry>()];
        // only a run whose rules reached one of them can have moved a unit or changed a row
        if (!finished.Any(all.Contains)) return;
        List<TabRowProblem> problems;
        try
        {
            problems = await Task.Run(() =>
            {
                List<string> texts = [.. all.Select(entry => madeNow.TryGetValue(entry, out string? text) ? text : WouldExport(entry, FileContent.Text(entry)).Text)];
                return TabRows.Find(texts[0], texts[1], texts[2], texts[3], texts[4], texts[5]);
            });
        }
        catch (Exception notRead) when (notRead is IOException or UnauthorizedAccessException) { return; }

        static string Names(IEnumerable<TabRowProblem> found)
        {
            List<string> names = [.. found.Select(problem => UndoHistory.DivisionNames?.Invoke(problem.Division) ?? Data.Units.UnitReader.DivisionNameFromDescriptor(problem.Division)).Distinct()];
            return string.Join(", ", names.Take(3)) + (names.Count > 3 ? ", …" : "");
        }
        static string Tab(string tab) => tab[(tab.LastIndexOf('/') + 1)..];
        if (write) StopsGeneration.AddRange(problems.Select(problem => new Stop(problem.Division, problem.Fault == TabRowFault.NoRow
            ? Texts.Get("Files.Run.Stop.NoTabRow", ("tab", Tab(problem.Tab)))
            : Texts.Get("Files.Run.Stop.TooFewSlots", ("tab", Tab(problem.Tab)), ("cards", problem.Count), ("slots", problem.Slots)), all[^1])));
        if (IsSaidInPopup(write)) return;
        void Say(string line) => model.Say(line, NoticeKind.Problem);
        foreach (var sameTab in problems.Where(problem => problem.Fault == TabRowFault.NoRow).GroupBy(problem => problem.Tab))
            Say(Texts.Count("Files.Run.TabRows.NoRow", sameTab.Count(), ("tab", Tab(sameTab.Key)), ("names", Names(sameTab))));
        foreach (var sameTab in problems.Where(problem => problem.Fault == TabRowFault.TooFewSlots).GroupBy(problem => problem.Tab))
        {
            TabRowProblem first = sameTab.First();
            Say(Texts.Count("Files.Run.TabRows.TooFewSlots", sameTab.Count(), ("tab", Tab(sameTab.Key)), ("names", Names(sameTab)),
                ("packs", first.Count), ("slots", first.Slots)));
        }
    }

    /// <summary>
    /// After a run: the files with values that would stop mod generation (or crash the game) are named in one notice,
    /// which stays in the recent list, with a button to see them. It says the game would crash only when that is all
    /// they would do.
    /// </summary>
    private void SayValueErrors(List<FileEntry> finished, bool write)
    {
        if (IsSaidInPopup(write)) return;
        List<FileEntry> withErrors = [.. finished.Where(entry => entry.LastRun?.ValueErrors.Count > 0)];
        if (withErrors.Count == 0) return;
        bool crashOnly = withErrors.All(entry => entry.LastRun!.ValueErrors.All(error => error.Error.Problem.CrashesGame));
        string message = withErrors.Count == 1
            ? Texts.Get((write, crashOnly) switch
            {
                (true, false) => "Files.Run.ValueErrors.NotExportedOne",
                (true, true) => "Files.Run.ValueErrors.NotExportedOne.Crash",
                (false, false) => "Files.Run.ValueErrors.WouldNotExportOne",
                (false, true) => "Files.Run.ValueErrors.WouldNotExportOne.Crash",
            }, ("file", withErrors[0].Name))
            : Texts.Get((write, crashOnly) switch
            {
                (true, false) => "Files.Run.ValueErrors.NotExported",
                (true, true) => "Files.Run.ValueErrors.NotExported.Crash",
                (false, false) => "Files.Run.ValueErrors.WouldNotExport",
                (false, true) => "Files.Run.ValueErrors.WouldNotExport.Crash",
            }, ("files", FileListModel.Files(withErrors.Count)));
        NoticeAction? showThem = ShowFilesWithErrors is { } show ? new NoticeAction(Texts.Get(withErrors.Count == 1 ? "Files.Run.ValueErrors.ShowIt" : "Files.Run.ValueErrors.ShowThem"), () => show(withErrors[0])) : null;
        model.Say(message, NoticeKind.Problem, showThem);
    }

    /// <summary>The file that maps the impacts, whose name is all the run needs of its place.</summary>
    private static readonly string FxImpactsFile = Path.GetFileName(Data.Effects.FxImpacts.ImpactsFile);

    /// <summary>DeckSerializer.ndf, the files the divisions and units it names are made in, the impacts' file, which this run makes before the ammunition is checked, and the weapon and damage table files the checks after a run read.</summary>
    private static readonly HashSet<string> DeckNameFiles = new(StringComparer.OrdinalIgnoreCase)
        { "DeckSerializer.ndf", "Divisions.ndf", "TacticalUnits.ndf", "UniteDescriptor.ndf", "BuildingDescriptors.ndf", "DefenseProductionsDescriptors.ndf", "Packs.ndf", FxImpactsFile,
          WeaponsFile, "Ammunition.ndf", "AmmunitionMissiles.ndf", Data.Weapons.MissileSpeeds.File,
          Data.Weapons.DamageTableChecks.FamiliesFile, Data.Weapons.DamageTableChecks.ListsFile, Data.Weapons.DamageTableChecks.TableFile, "DivisionRules.ndf", "CapaciteList.ndf" };

    /// <summary>WARNO's weapon sets, which <see cref="CheckWeaponFiles"/> reads with the ammunition and units files.</summary>
    private const string WeaponsFile = "WeaponDescriptor.ndf";

    /// <summary>
    /// After a WARNO run that made WeaponDescriptor.ndf, Ammunition.ndf, AmmunitionMissiles.ndf or TacticalUnits.ndf:
    /// weapons on one ammo box must fire the same shots a salvo, a squad needs a weapon for each soldier, and each weapon's
    /// values keep the game's limits (<see cref="Data.Weapons.WeaponLimits"/>), or mod generation stops
    /// (<see cref="Data.Weapons.GenerationChecks"/>). The files not in this run are read as the game has
    /// them, or as the list has them when no rule changes them; another on the list but not in this run (a Preview of one file, a run cancelled before it) leaves out the
    /// checks that need it, as the game's own text would be judged with the mods' others. Said on the row of the file
    /// to change and in a notice. After a Steel Division 2 run that made its Ammunition.ndf: the limits that game has too
    /// (<see cref="Data.Weapons.WeaponLimits.FindInSteelDivision"/>).
    /// </summary>
    private async Task CheckWeaponFiles(List<FileEntry> finished, bool write, IReadOnlySet<string> onList, IReadOnlyDictionary<string, FileEntry> unchanged)
    {
        // Steel Division 2's weapons have some of these limits too
        if (finished.FirstOrDefault(entry => entry.Game == Data.Game.GameTitle.SteelDivision2 && entry.Name.Equals("Ammunition.ndf", StringComparison.OrdinalIgnoreCase)) is FileEntry ammunition)
        {
            string? text;
            lock (madeTexts) madeTexts.TryGetValue(ammunition.Name, out text);
            if (text is not null)
                TellWeaponProblems([ammunition], await Task.Run(() => Data.Weapons.WeaponLimits.FindInSteelDivision(text)
                    .Select(broken => new WeaponFileProblem(ammunition.Name, broken.Weapon, _ => Weapons.WeaponPane.LimitText(broken))).ToList()), write);
        }
        string[] files = [WeaponsFile, "Ammunition.ndf", "AmmunitionMissiles.ndf", "TacticalUnits.ndf", Data.Weapons.MissileSpeeds.File];
        List<FileEntry> made = [.. finished.Where(entry => entry.Game == Data.Game.GameTitle.Warno && files.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))];
        if (made.Count == 0) return;
        // a loadout with values the game stops on: its boxes and turrets are judged once those are right
        HashSet<string> withErrors = [.. finished.SelectMany(entry => heldForValues.Contains(entry) ? entry.LastRun!.ValueErrors : []).Select(error => error.Error.Descriptor)];
        TellWeaponProblems(made, await Task.Run(() => WeaponFileProblems(made[0], onList, unchanged, withErrors)), write);
    }

    /// <summary>What <see cref="CheckWeaponFiles"/> found, said on the row of the file to change and in a notice.</summary>
    /// <param name="made">The files of this run it read.</param>
    /// <param name="problems">What is wrong in them.</param>
    /// <param name="write">Whether the run is an export.</param>
    private void TellWeaponProblems(List<FileEntry> made, List<WeaponFileProblem> problems, bool write)
    {
        if (problems.Count == 0) return;
        List<Stop> stops = [.. problems.Select(problem => new Stop(problem.About, problem.Problem(1), made.FirstOrDefault(entry => entry.Name.Equals(problem.File, StringComparison.OrdinalIgnoreCase))) { OfSeveral = problem.Problem })];
        if (write) StopsGeneration.AddRange(stops);
        // the row of the file the first problem is in when it was run, else the weapons file's, else the first of the others
        FileEntry row = made.FirstOrDefault(entry => entry.Name.Equals(problems[0].File, StringComparison.OrdinalIgnoreCase))
            ?? made.FirstOrDefault(entry => entry.Name.Equals(WeaponsFile, StringComparison.OrdinalIgnoreCase)) ?? made[0];
        row.IsError = true;
        row.Message = FirstOf(stops);
        model.RowChanged(row);
        if (IsSaidInPopup(write)) return;
        model.Say(Texts.Count(write ? "Files.Run.WeaponChecks.Exported" : "Files.Run.WeaponChecks.Preview", problems.Count, ("count", FileStatus.Count(problems.Count)),
            ("first", stops[0].Line)), NoticeKind.Problem,
            ShowFilesWithErrors is { } show ? new NoticeAction(Texts.Get("Files.Run.ValueErrors.ShowIt"), () => show(row)) : null);
    }

    /// <summary>The first few of what was found, and how many more there are, for the row of the file they are in.</summary>
    private static string FirstOf(IReadOnlyList<Stop> stops) =>
        string.Join("; ", stops.Take(3).Select(stop => stop.Line)) + (stops.Count > 3 ? " " + Texts.Get("Files.Run.DeckNames.More", ("count", stops.Count - 3)) : "");

    /// <summary>The text of a file on the list that no rule changes; null when it cannot be read.</summary>
    private static string? TextAsItIs(FileEntry entry)
    {
        try { return FileContent.Text(entry); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>What <see cref="CheckWeaponFiles"/> finds: the file to change, the unit, loadout or weapon it is about, and what is wrong, said of so many at once.</summary>
    private sealed record WeaponFileProblem(string File, string About, Func<int, string> Problem);

    /// <summary>The part of <see cref="CheckWeaponFiles"/> that reads the files, off the window's thread.</summary>
    /// <param name="withErrors">What has values the game stops on, by descriptor.</param>
    private List<WeaponFileProblem> WeaponFileProblems(FileEntry near, IReadOnlySet<string> onList, IReadOnlyDictionary<string, FileEntry> unchanged, IReadOnlySet<string> withErrors)
    {
        string? TextOf(string file)
        {
            lock (madeTexts) if (madeTexts.TryGetValue(file, out string? text)) return text;
            if (unchanged.TryGetValue(file, out FileEntry? asItIs)) return TextAsItIs(asItIs);
            // on the list but not run: what it would make isn't known
            if (onList.Contains(file)) return null;
            return GameFileText(file, near);
        }
        var problems = new List<WeaponFileProblem>();
        void Add(string file, string about, string name, params (string, object?)[] blanks) => problems.Add(new WeaponFileProblem(file, about, count => Texts.Count(name, count, blanks)));
        if (TextOf(WeaponsFile) is not string weapons) return problems;
        List<string?> ammunition = [.. new[] { "Ammunition.ndf", "AmmunitionMissiles.ndf" }.Select(TextOf)];
        // the shots a salvo of each ammunition need both its files
        if (ammunition.All(text => text is not null))
        {
            Dictionary<string, double> shots = Data.Weapons.GenerationChecks.ShotsPerSalvo(ammunition.OfType<string>());
            foreach (Data.Weapons.MixedShotsBox box in Data.Weapons.GenerationChecks.MixedShots(weapons, shots).Where(box => !withErrors.Contains(box.Loadout)))
                Add(WeaponsFile, box.Loadout, "Files.Run.WeaponChecks.MixedShots", ("box", box.Box + 1),
                    ("shots", string.Join(", ", box.Shots.Select(each => StopNames.Of(each.Ammunition) + " (" + Units.UnitNumbers.Of(each.Shots) + ")"))));
        }
        if (TextOf("TacticalUnits.ndf") is string units)
        {
            Dictionary<string, IReadOnlyList<int>> counts = Data.Weapons.GenerationChecks.WeaponCounts(weapons);
            foreach (Data.Weapons.ShortSquad squad in Data.Weapons.GenerationChecks.TooManyWeapons(units, counts))
                Add(WeaponsFile, squad.Unit, "Files.Run.WeaponChecks.TooManyWeapons", ("weapons", squad.Weapons), ("soldiers", squad.Soldiers), ("most", Data.Weapons.GenerationChecks.MostWeaponsASoldier));
            foreach (Data.Weapons.UnitAtZero unit in Data.Weapons.WeaponLimits.FindUnitsAtZero(units))
                Add("TacticalUnits.ndf", unit.Unit, "Files.Run.WeaponLimits.AboveZero", ("name", Texts.Get(unit.Property == "SupplyCapacity" ? "Units.Pane.Supply" : "Units.Stat.Stealth")));
            foreach (Data.Weapons.ShortSquad squad in Data.Weapons.GenerationChecks.TooFewWeapons(units, counts))
                Add(WeaponsFile, squad.Unit, "Files.Run.WeaponChecks.TooFewWeapons", ("weapons", squad.Weapons), ("soldiers", squad.Soldiers));
        }
        foreach ((string file, string? text) in new[] { "Ammunition.ndf", "AmmunitionMissiles.ndf" }.Zip(ammunition))
            foreach (Data.Weapons.BrokenWeaponLimit broken in text is null ? [] : Data.Weapons.WeaponLimits.Find(text))
                problems.Add(new WeaponFileProblem(file, broken.Weapon, _ => Weapons.WeaponPane.LimitText(broken)));
        if (TextOf(Data.Weapons.MissileSpeeds.File) is string missiles)
            foreach (Data.Weapons.BrokenWeaponLimit broken in Data.Weapons.WeaponLimits.FindInMissiles(missiles))
                problems.Add(new WeaponFileProblem(Data.Weapons.MissileSpeeds.File, broken.Weapon, _ => Weapons.WeaponPane.LimitText(broken)));
        foreach ((string loadout, int turret) in Data.Weapons.UnitWeaponChecks.BadAims(weapons))
            Add(WeaponsFile, loadout, "Files.Run.WeaponLimits.TurretAim", ("turret", turret));
        foreach (Data.Weapons.LostMasterTurret lost in Data.Weapons.UnitWeaponChecks.LostMasters(weapons).Where(lost => !withErrors.Contains(lost.Loadout)))
            Add(WeaponsFile, lost.Loadout, "Files.Run.WeaponLimits.LostMaster", ("turret", lost.Turret), ("master", lost.Master));
        if (ammunition.All(text => text is not null) && TextOf("TacticalUnits.ndf") is string carriers)
            foreach (Data.Weapons.UnitWeaponProblem problem in Data.Weapons.UnitWeaponChecks.Find(carriers, weapons, ammunition.OfType<string>(), TextOf("OrderAvailability_Tactic.ndf")))
            {
                (string, object?) weapon = ("weapon", string.Join(", ", (problem.About ?? "").Split(", ").Select(StopNames.Of)));
                (string name, (string, object?)[] blanks) = problem.Fault switch
                {
                    Data.Weapons.UnitWeaponFault.CannotDeploy => ("Files.Run.WeaponLimits.CannotDeploy", new[] { weapon }),
                    Data.Weapons.UnitWeaponFault.NothingToDeploy => ("Files.Run.WeaponLimits.NothingToDeploy", []),
                    Data.Weapons.UnitWeaponFault.CannotAttack => ("Files.Run.WeaponLimits.CannotAttack", [("way", problem.About)]),
                    Data.Weapons.UnitWeaponFault.NoBombTrajectory => ("Files.Run.WeaponLimits.NoBombTrajectory", [weapon]),
                    Data.Weapons.UnitWeaponFault.BombTurret => ("Files.Run.WeaponLimits.BombTurret", [weapon]),
                    Data.Weapons.UnitWeaponFault.RangeInsideCircle => ("Files.Run.WeaponLimits.RangeInsideCircle", [weapon, ("range", Units.UnitNumbers.Of(problem.Range)), ("radius", Units.UnitNumbers.Of(problem.Radius))]),
                    Data.Weapons.UnitWeaponFault.ArcOnAircraft => ("Files.Run.WeaponLimits.ArcOnAircraft", [weapon]),
                    _ => ("Files.Run.WeaponLimits.NoArtillery", [("order", Data.Weapons.UnitWeaponChecks.ArtilleryOrder)]),
                };
                Add(problem.Fault is Data.Weapons.UnitWeaponFault.BombTurret or Data.Weapons.UnitWeaponFault.NoBombTrajectory ? WeaponsFile : "TacticalUnits.ndf", problem.Unit, name, blanks);
            }
        return problems;
    }

    /// <summary>
    /// After a WARNO run that made one of the damage table's files: each resistance and damage family's number must be
    /// its own and its place in its list, and DamageResistance.ndf needs one row per damage family level with one value
    /// per resistance family level, or mod generation stops (<see cref="Data.Weapons.DamageTableChecks"/>), as when two
    /// mods each add a resistance family. A file not in this run is read as the game has it; one on the list but not in
    /// this run (a Preview of one file) leaves out the checks that need it. Said on the row of the file to change and in
    /// a notice.
    /// </summary>
    private async Task CheckDamageTable(List<FileEntry> finished, bool write, IReadOnlySet<string> onList, IReadOnlyDictionary<string, FileEntry> unchanged)
    {
        string[] files = [Data.Weapons.DamageTableChecks.FamiliesFile, Data.Weapons.DamageTableChecks.ListsFile, Data.Weapons.DamageTableChecks.TableFile];
        List<FileEntry> made = [.. finished.Where(entry => entry.Game == Data.Game.GameTitle.Warno && files.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))];
        if (made.Count == 0) return;
        string? TextOf(string file)
        {
            lock (madeTexts) if (madeTexts.TryGetValue(file, out string? text)) return text;
            if (unchanged.TryGetValue(file, out FileEntry? asItIs)) return TextAsItIs(asItIs);
            // on the list but not run: what it would make isn't known
            if (onList.Contains(file)) return null;
            return GameFileText(file, made[0]);
        }
        List<Data.Weapons.DamageTableProblem> found = await Task.Run(() => Data.Weapons.DamageTableChecks.Find(TextOf(files[0]), TextOf(files[1]), TextOf(files[2])));
        if (found.Count == 0) return;
        List<string> lines = [.. found.Select(problem => problem.Kind switch
        {
            Data.Weapons.DamageTableProblemKind.SameNumber => Texts.Get("Files.Run.DamageTable.SameNumber", ("first", problem.First), ("second", problem.Second), ("number", problem.Number)),
            Data.Weapons.DamageTableProblemKind.NotItsPlace => Texts.Get("Files.Run.DamageTable.NotItsPlace", ("name", problem.First), ("number", problem.Number), ("place", problem.Place)),
            Data.Weapons.DamageTableProblemKind.RowLength => Texts.Get("Files.Run.DamageTable.RowLength", ("row", problem.First), ("has", problem.Has), ("need", problem.Need)),
            _ => Texts.Get("Files.Run.DamageTable.RowCount", ("has", problem.Has), ("need", problem.Need)),
        })];
        // the row of the file the first problem is in when it was run, else the first of the others
        string firstFile = found[0].Kind is Data.Weapons.DamageTableProblemKind.SameNumber or Data.Weapons.DamageTableProblemKind.NotItsPlace ? files[0] : files[2];
        FileEntry row = made.FirstOrDefault(entry => entry.Name.Equals(firstFile, StringComparison.OrdinalIgnoreCase)) ?? made[0];
        row.IsError = true;
        row.Message = string.Join("; ", lines.Take(3)) + (lines.Count > 3 ? " " + Texts.Get("Files.Run.DeckNames.More", ("count", lines.Count - 3)) : "");
        model.RowChanged(row);
        if (write) StopsGeneration.AddRange(lines.Select(line => new Stop(firstFile, line, row)));
        if (IsSaidInPopup(write)) return;
        model.Say(Texts.Count(write ? "Files.Run.DamageTable.Exported" : "Files.Run.DamageTable.Preview", lines.Count, ("count", FileStatus.Count(lines.Count)),
            ("first", lines[0])), NoticeKind.Problem,
            ShowFilesWithErrors is { } show ? new NoticeAction(Texts.Get("Files.Run.ValueErrors.ShowIt"), () => show(row)) : null);
    }

    /// <summary>The impact names of the MimeticImpactMapping.ndf this run made (run first, see <see cref="Run"/>); null when it made none.</summary>
    private IReadOnlySet<string>? ImpactsMade()
    {
        lock (madeTexts)
            return madeTexts.TryGetValue(FxImpactsFile, out string? mapping) && Data.Effects.FxImpacts.NamesIn(mapping) is { Count: > 0 } names ? names : null;
    }

    /// <summary>The texts this run made of <see cref="DeckNameFiles"/>, by file name.</summary>
    private readonly Dictionary<string, string> madeTexts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The texts this run made of the files <see cref="SayTabRowProblems"/> reads, until it has.</summary>
    private readonly Dictionary<FileEntry, string> madeForTabRows = [];

    private static bool IsReadForTabRows(string file) => TabRows.Files.Contains(file, StringComparer.OrdinalIgnoreCase)
        || file.Equals(Data.Units.UnitReader.TacticalUnitsFile, StringComparison.OrdinalIgnoreCase) || file.Equals("UniteDescriptor.ndf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// After a run: every division and unit DeckSerializer.ndf names (its DivisionIds and UnitIds; Steel Division 2's
    /// PackIds too) must be made in Divisions.ndf and the unit files (Steel Division 2's defences' too; Packs.ndf), or
    /// mod generation stops ("object not found"), as when a mod's divisions copy one an earlier mod removed. The files
    /// not in this run are read as the game has them (Steel Division 2's, as its mod has them). Said on
    /// DeckSerializer's row and in a notice; on Export the files are written already.
    /// </summary>
    private async Task CheckDeckNames(List<FileEntry> finished, bool write, IReadOnlySet<string> onList, IReadOnlyDictionary<string, FileEntry> unchanged)
    {
        FileEntry? deck = finished.FirstOrDefault(entry => entry.Name.Equals("DeckSerializer.ndf", StringComparison.OrdinalIgnoreCase));
        string? deckText;
        lock (madeTexts) madeTexts.TryGetValue("DeckSerializer.ndf", out deckText);
        if (deck is null || deckText is null) return;
        // a file on the list but not in this run (a Preview of one file): what it would make isn't known
        bool Unknown(string file)
        {
            lock (madeTexts) if (madeTexts.ContainsKey(file)) return false;
            return onList.Contains(file) && !unchanged.ContainsKey(file);
        }
        bool steelDivision = deck.Game == Data.Game.GameTitle.SteelDivision2;
        string? TextOf(string file)
        {
            lock (madeTexts) if (madeTexts.TryGetValue(file, out string? made)) return made;
            if (unchanged.TryGetValue(file, out FileEntry? asItIs)) return TextAsItIs(asItIs);
            return steelDivision ? SteelDivisionFileText(file, deck) : GameFileText(file, deck);
        }
        List<string> missing = await Task.Run(() => MissingDeckNames(deckText, steelDivision, Unknown, TextOf));
        if (missing.Count == 0) return;
        string names = string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? " " + Texts.Get("Files.Run.DeckNames.More", ("count", missing.Count - 5)) : "");
        deck.IsError = true;
        deck.Message = Texts.Count("Files.Run.DeckNames.Row", missing.Count, ("count", FileStatus.Count(missing.Count)), ("names", names));
        model.RowChanged(deck);
        if (write) StopsGeneration.AddRange(missing.Select(name => new Stop("DeckSerializer.ndf", name, deck,
            new Data.Units.MissingName(deck.Name, name, name.StartsWith("Descriptor_Deck_Division_", StringComparison.Ordinal) ? Data.Units.MissingKind.Division : Data.Units.MissingKind.Unit, name))));
        if (IsSaidInPopup(write)) return;
        model.Say(Texts.Count(write ? "Files.Run.DeckNames.Exported" : "Files.Run.DeckNames.Preview", missing.Count, ("count", FileStatus.Count(missing.Count))), NoticeKind.Problem,
            ShowFilesWithErrors is { } show ? new NoticeAction(Texts.Get("Files.Run.ValueErrors.ShowIt"), () => show(deck)) : null);
    }

    /// <summary>The part of <see cref="CheckDeckNames"/> that reads the files, off the window's thread.</summary>
    private static List<string> MissingDeckNames(string deckText, bool steelDivision, Func<string, bool> unknown, Func<string, string?> textOf)
    {
        var missing = new List<string>();
        (string, string[])[] lists = steelDivision
            ? [("DivisionIds", ["Divisions.ndf"]), ("PackIds", ["Packs.ndf"]), ("UnitIds", ["UniteDescriptor.ndf", "DefenseProductionsDescriptors.ndf"])]
            : [("DivisionIds", ["Divisions.ndf"]), ("UnitIds", ["TacticalUnits.ndf", "UniteDescriptor.ndf", "BuildingDescriptors.ndf"])];
        foreach ((string list, string[] files) in lists)
        {
            List<string> named = DeckNames.Keys(deckText, list);
            // a list whose files can't all be known is not checked, rather than judged on some of them
            if (named.Count == 0 || files.Any(unknown)) continue;
            List<string?> texts = [.. files.Select(textOf)];
            if (texts.All(text => text is null)) continue;
            var made = new HashSet<string>(texts.OfType<string>().SelectMany(DeckNames.Declared), StringComparer.Ordinal);
            missing.AddRange(named.Where(name => !made.Contains(name)));
        }
        return missing;
    }

    /// <summary>
    /// A file as the game has it (its base.zip, by the folders it was added with, else by its name alone), for a Clone
    /// whose source an earlier mod removed; null when not found, and for Steel Division 2.
    /// </summary>
    private static string? GameFileText(FileEntry entry)
    {
        if (entry.Game != Data.Game.GameTitle.Warno) return null;
        string inGameData = entry.Folder == "" ? entry.Name : entry.Folder + "/" + entry.Name;
        return GameFileText(inGameData, entry);
    }

    /// <summary>
    /// A Steel Division 2 file the run did not make, as the mod written to has it (a Steel Division 2 mod's GameData
    /// holds every file), else as the GameData the run's file came from has it; null when not found.
    /// </summary>
    private static string? SteelDivisionFileText(string fileName, FileEntry near)
    {
        foreach (string? path in new[] { near.ExportFolder is null ? null : ExportPathOf(near), near.Source })
        {
            int at = path?.Replace('\\', '/').LastIndexOf("/GameData/", StringComparison.OrdinalIgnoreCase) ?? -1;
            if (at < 0) continue;
            try
            {
                string generated = Path.Combine(path![..at], "GameData", "Generated");
                if (!Directory.Exists(generated)) continue;
                if (Directory.EnumerateFiles(generated, fileName, SearchOption.AllDirectories).FirstOrDefault() is string found) return File.ReadAllText(found);
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>A WARNO file as the game has it (its base.zip), for a file the run did not make; null when not found.</summary>
    private static string? GameFileText(string fileName, FileEntry near)
    {
        try
        {
            if (Editor.ImpactNames.GameFolder([near.ExportFolder is null ? null : ExportPathOf(near), near.Source]) is not string gameFolder
                || Data.Game.GameInstall.BaseZipOf(gameFolder) is not string baseZip || !File.Exists(baseZip)) return null;
            using var files = new Data.Units.GameDataFiles(baseZip);
            // by the folders it was added with ("Generated/Gameplay/Decks/Divisions.ndf"), else by its name alone
            List<string> paths = [.. files.PathsWhere(path => path.EndsWith("/" + Path.GetFileName(fileName), StringComparison.OrdinalIgnoreCase))];
            string? path = paths.FirstOrDefault(each => ("/" + each).EndsWith("/" + fileName.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) ?? (paths.Count == 1 ? paths[0] : null);
            return path is null ? null : files.ReadPath(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Every unit the files make after the mods' rules, read for the deck numbers; null when they were not read (Preview, or no mod with divisions).</summary>
    private HashSet<string>? knownUnits;

    /// <summary>The units whose battlegroup cards this export left out, as no file makes them.</summary>
    private HashSet<string> cardsLeftOut = [];

    /// <summary>
    /// A battlegroup card (a DeckPackDescriptor an Armory rule adds to DeckPacks.ndf) for a unit, or with a transport,
    /// that no file makes stops mod generation ("object not found"): a mod's battlegroups saved before a game update
    /// renamed or removed the unit (YSM's Mi_8MT_POL, now Mi_8T_POL). This export leaves such cards out, and their
    /// places in the battlegroups (Decks.ndf's DeckPackList); the mod itself keeps them. Only the rules' copies for this
    /// run are changed.
    /// </summary>
    private void LeaveOutCardsOfMissingUnits(Dictionary<FileEntry, FileWork> works)
    {
        if (knownUnits is not { Count: > 0 } known) return;
        var packsLeftOut = new HashSet<string>(StringComparer.Ordinal);
        foreach ((FileEntry entry, FileWork work) in works)
            if (entry.Name.Equals("DeckPacks.ndf", StringComparison.OrdinalIgnoreCase))
                for (int at = 0; at < work.Stack.Count; at++)
                {
                    // the cards taken out are mostly the Armory's: its count follows, so the run still finds where its rules begin
                    ModRules part = work.Stack[at];
                    int fromArmory = LeaveOutCards(part.Rules, known, packsLeftOut, part.ArmoryStart, part.ArmoryStart + part.ArmoryRules);
                    if (fromArmory > 0) work.Stack[at] = part with { ArmoryRules = part.ArmoryRules - fromArmory };
                }
        if (packsLeftOut.Count == 0) return;
        foreach ((FileEntry entry, FileWork work) in works)
            if (entry.Name.Equals("Decks.ndf", StringComparison.OrdinalIgnoreCase))
                foreach (ModRules part in work.Stack) LeaveOutPlaces(part.Rules, packsLeftOut);
    }

    /// <summary>
    /// Takes out the Add rules whose card's unit or transport no file makes; their cards' names go into
    /// <paramref name="packsLeftOut"/>. Answers how many of those taken out were at <paramref name="from"/> or after and
    /// before <paramref name="until"/> in the list (the Armory's rules).
    /// </summary>
    private int LeaveOutCards(JsonArray rules, HashSet<string> known, HashSet<string> packsLeftOut, int from = 0, int until = 0)
    {
        int inRange = 0;
        for (int at = rules.Count - 1; at >= 0; at--)
        {
            JsonNode? rule = rules[at];
            if (rule?["Rules"] is JsonArray inside)
            {
                LeaveOutCards(inside, known, packsLeftOut);
                continue;
            }
            if ((string?)rule?["Kind"] != "Add" || (string?)rule?["Params"]?["Text"] is not string text
                || !text.Contains("DeckPackDescriptor", StringComparison.Ordinal)) continue;
            List<string> missing = [.. DeckNames.UnitsIn(text).Where(unit => !known.Contains(unit))];
            if (missing.Count == 0) continue;
            packsLeftOut.UnionWith(DeckNames.Declared(text));
            cardsLeftOut.UnionWith(missing);
            rules.RemoveAt(at);
            if (at >= from && at < until) inRange++;
        }
        return inRange;
    }

    /// <summary>Takes the cards left out of the battlegroups the Add rules write: their lines in each DeckPackList.</summary>
    private static void LeaveOutPlaces(JsonArray rules, HashSet<string> packsLeftOut)
    {
        foreach (JsonNode? rule in rules)
        {
            if (rule?["Rules"] is JsonArray inside)
            {
                LeaveOutPlaces(inside, packsLeftOut);
                continue;
            }
            if ((string?)rule?["Kind"] != "Add" || rule["Params"] is not JsonObject parameters || (string?)parameters["Text"] is not string text
                || !text.Contains("DeckPackList", StringComparison.Ordinal)) continue;
            string kept = DeckNames.WithoutPacks(text, packsLeftOut);
            if (kept != text) parameters["Text"] = kept;
        }
    }

    /// <summary>
    /// The numbers for deck codes a mod keeps for units no file makes now, such as another mod's that is off, are left
    /// out of this run (<see cref="ArmoryPresets.LeaveOutDeckNumbers"/>). An export has read the units for the numbers
    /// already; Preview reads them here, only when a mod keeps such numbers, so both say the same.
    /// </summary>
    private async Task LeaveOutDeckNumbersOfMissingUnits(List<FileEntry> run, Dictionary<FileEntry, FileWork> works, bool write)
    {
        foreach (IGrouping<Data.Game.GameTitle, Mod> ofGame in ModStack.RunningOn(run).Where(mod => mod.UnitDeckNumbers.Count > 0).GroupBy(mod => mod.Game).ToList())
        {
            List<FileWork> numbered = [.. works.Where(work => work.Key.Game == ofGame.Key && work.Key.Name.Equals("DeckSerializer.ndf", StringComparison.OrdinalIgnoreCase)).Select(work => work.Value)];
            if (numbered.Count == 0) continue;
            HashSet<string>? known = write ? knownUnits : (await ReadUnits([.. ofGame], ofGame.Key))?.Units.Keys.ToHashSet(StringComparer.Ordinal);
            if (known is not { Count: > 0 }) continue;
            foreach (FileWork work in numbered)
                for (int at = 0; at < work.Stack.Count; at++)
                {
                    ModRules part = work.Stack[at];
                    // taken before any rule goes: the start is counted from the list's end when the Armory runs last
                    int start = part.ArmoryStart, until = start + part.ArmoryRules;
                    int fromArmory = ArmoryPresets.LeaveOutDeckNumbers(part.Rules, known).Count(place => place >= start && place < until);
                    if (fromArmory > 0) work.Stack[at] = part with { ArmoryRules = part.ArmoryRules - fromArmory };
                }
        }
    }

    /// <summary>The highest number for deck codes given, as deck codes keep them in 16 bits.</summary>
    private const int MostDeckNumber = Data.Units.ModUnit.MostDeckNumber;

    /// <summary>The mods' units this export gave another number, as another unit had theirs: "YN Nuke: 4679 → 5022 (F5E Tiger II CLU has 4679)".</summary>
    private List<string> deckNumbersMoved = [];

    /// <summary>The units this export gave a number for deck codes (<see cref="GiveDeckNumbers"/>), by name, for the note after it.</summary>
    private List<string> deckNumbersGiven = [];

    /// <summary>
    /// Before Run export writes anything: each unit a mod that is on uses in its divisions (set by hand, or in the lists
    /// of its generated divisions) that has no number for deck codes is given the next free one, kept in the mod
    /// (<see cref="Mod.UnitDeckNumbers"/>) so it stays the same at every export, with its rule in the mod's Units
    /// preset. The game refuses a deck with a unit missing from DeckSerializer.ndf; units the Armory makes have a
    /// number from the start, but units a mod's rules add (Clone rules) have none. The units are read from the files
    /// on the Files tab as the mods' rules make them, as the generated divisions' lists are, so no source needs to be
    /// read in the Armory; nothing is given when UniteDescriptor.ndf is not on the Files tab. Only the mods of the
    /// games of the files exported take part, and the units are read from those games' files.
    /// </summary>
    /// <param name="run">The files the export runs.</param>
    private async Task GiveDeckNumbers(List<FileEntry> run)
    {
        model.ShowStep(Texts.Get("Files.Run.Card.DeckNumbers"));
        deckNumbersGiven = [];
        deckNumbersMoved = [];
        divisionNumbersMoved = [];
        knownUnits = null;
        cardsLeftOut = [];
        bool movesClashing = AppData.Current.Settings[Data.Units.ModUnit.MoveClashingSetting]?.GetValue<bool>() != false;
        List<Mod> mods = [.. ModStack.RunningOn(run).Where(mod => mod.Divisions.Count > 0 || mod.UnitDeckNumbers.Count > 0 || (movesClashing && mod.Units.Count > 0))];
        if (mods.Count == 0) return;
        // numbers a mod file carries without their rules get them first, so the units are read with those numbers
        foreach (Mod mod in mods.Where(mod => mod.UnitDeckNumbers.Count > 0)) AddDeckNumberRules(mod, Divisions.BattlegroupView.ShortName);
        // each game's units are read from its own files, and numbered among its own mods' units
        foreach (IGrouping<Data.Game.GameTitle, Mod> ofGame in mods.GroupBy(mod => mod.Game))
            await GiveDeckNumbers([.. ofGame], ofGame.Key, movesClashing);
        if (movesClashing) MoveClashingDivisionNumbers(run, mods);
    }

    /// <summary>The mods' new divisions this export gave another number, as another division had theirs.</summary>
    private List<string> divisionNumbersMoved = [];

    /// <summary>
    /// A number a mod's new division keeps that a division of the game has too stops mod generation: a game update
    /// gives its new divisions numbers a mod took before (453 in v217301). The mod's division gets a free number, as a
    /// unit's does (<see cref="Data.Units.ModUnit.MoveClashingSetting"/>); decks with the old number no longer open. The
    /// game's numbers are read from its DeckSerializer.ndf when that file is in the run (WARNO only).
    /// </summary>
    private void MoveClashingDivisionNumbers(List<FileEntry> run, List<Mod> mods)
    {
        divisionNumbersMoved = [];
        foreach (IGrouping<Data.Game.GameTitle, Mod> ofGame in mods.Where(mod => mod.Divisions.Any(division => division.IsNew)).GroupBy(mod => mod.Game))
        {
            FileEntry? deck = run.FirstOrDefault(entry => entry.Game == ofGame.Key && entry.Name.Equals("DeckSerializer.ndf", StringComparison.OrdinalIgnoreCase));
            if (deck is null || GameFileText(deck) is not string gameText) continue;
            var gameNumbers = new Dictionary<int, string>();
            foreach (System.Text.RegularExpressions.Match match in DivisionNumberLine.Matches(gameText))
                if (int.TryParse(match.Groups[2].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number))
                    gameNumbers.TryAdd(number, match.Groups[1].Value);
            List<ArmoryPresets.DivisionNumberMoved> moves = ArmoryPresets.MoveClashingDivisionNumbers(gameNumbers, ofGame, Texts.Catalog);
            foreach (ArmoryPresets.DivisionNumberMoved moved in moves)
                divisionNumbersMoved.Add(Texts.Get("Files.Run.DeckNumberMoved", ("unit", moved.Division.Name != "" ? moved.Division.Name : moved.Division.Descriptor),
                    ("was", moved.Was), ("now", moved.Now), ("other", moved.Other.Replace("Descriptor_Deck_Division_", ""))));
            foreach (Mod mod in moves.Select(moved => moved.Mod).Distinct()) AppData.Current.Save(mod);
        }
    }

    // "(Descriptor_Deck_Division_US_26th_Inf_multi, 453)" in DeckSerializer.ndf's DivisionIds
    private static readonly System.Text.RegularExpressions.Regex DivisionNumberLine =
        new(@"\([ \t]*[~/]*(Descriptor_Deck_Division_[A-Za-z0-9_]+)[ \t]*,[ \t]*([0-9]+)[ \t]*\)", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>The units one game's files make after the mods' rules, with the mods' generated lists; null when the unit files are not on the Files tab.</summary>
    private async Task<GeneratedListsMaker.Results?> ReadUnits(List<Mod> mods, Data.Game.GameTitle game)
    {
        List<GeneratedListsMaker.Input>? inputs = GeneratedListsMaker.InputsFrom(model.Entries, game);
        if (inputs is null) return null;
        var rules = new JsonArray([.. mods.SelectMany(mod => ArmoryPresets.RulesOf(mod)).Select(rule => rule?.DeepClone())]);
        string? cache = AppData.Current.Folders?.Cache;
        // the units come with the generated lists, so when nothing has changed since the last export both are read
        // from the cache instead of running the rules on every unit file again
        using (Work.Start(Texts.Get("Main.Usage.Job.Generating")))
            return await Task.Run(() => GeneratedListsMaker.ResultsFor(rules, inputs, TextAfterRules, cache));
    }

    /// <summary>The numbers for deck codes the units of one game's mods need (see <see cref="GiveDeckNumbers(List{FileEntry})"/>).</summary>
    /// <param name="mods">The game's mods that are on, with divisions or numbers of their own.</param>
    /// <param name="game">The game.</param>
    /// <param name="movesClashing">Whether a unit the mod adds gets a free number when another unit has its number (Settings).</param>
    private async Task GiveDeckNumbers(List<Mod> mods, Data.Game.GameTitle game, bool movesClashing)
    {
        if (await ReadUnits(mods, game) is not GeneratedListsMaker.Results made) return;
        Dictionary<string, GeneratedListsMaker.KnownUnit> units = made.Units;
        (knownUnits ??= new HashSet<string>(StringComparer.Ordinal)).UnionWith(units.Keys);
        List<Mod> gameMods = [.. AppData.Current.Mods.Where(mod => mod.Game == game)];
        bool Numbered(string unit) => gameMods.Any(mod => mod.UnitDeckNumbers.ContainsKey(unit) || mod.Units.Any(own => own.Descriptor == unit));
        // above the highest number in use, leaving out a mod's far-off one (WiF's Stinger NG has 99999): the numbers go
        // into deck codes, so they stay within 16 bits; each one given is skipped over by the next
        HashSet<int> inUse = [.. units.Values.Select(unit => unit.DeckNumber ?? 0)
            .Concat(gameMods.SelectMany(mod => mod.Units.Select(unit => unit.DeckNumber ?? 0).Concat(mod.UnitDeckNumbers.Values)))];
        int firstNumber = Data.Units.ModUnit.FirstDeckNumber(AppData.Current.Settings[Data.Units.ModUnit.FirstDeckNumberSetting]?.GetValue<int>() ?? 0);
        int nextFree = Data.Units.ModUnit.CountFrom(inUse, firstNumber, MostDeckNumber);
        int TakeNext()
        {
            do nextFree++; while (inUse.Contains(nextFree));
            inUse.Add(nextFree);
            return nextFree;
        }
        string NameOf(string unit) => units.TryGetValue(unit, out GeneratedListsMaker.KnownUnit? known) && known.Name != "" ? known.Name : Divisions.BattlegroupView.ShortName(unit);
        // A number a mod keeps for its unit that another unit has too stops mod generation ("Unit ID conflict in
        // DeckSerializer"): a game update gives its new units numbers a mod took before (YSM's nukes, 4679 and 4681).
        // The mod's unit gets a free number; decks with the old number lose that unit.
        // A unit the mod adds can have a number another unit has too: the Armory numbered it without the numbers the
        // mod's own rules give (WTO's Arma vehicles, 5021 to 5025). With the setting on it gets a free number, as a
        // kept number does below, and its rule writes that one.
        Dictionary<string, int> renumbered = new(StringComparer.Ordinal);
        if (movesClashing)
        {
            var holders = new Dictionary<int, List<string>>();
            foreach ((string unit, GeneratedListsMaker.KnownUnit known) in units)
                if (known.DeckNumber is int number)
                {
                    if (!holders.TryGetValue(number, out List<string>? holding)) holders[number] = holding = [];
                    holding.Add(unit);
                }
            foreach (Mod mod in mods)
            {
                bool moved = false;
                foreach (Data.Units.ModUnit own in mod.Units.OrderBy(unit => unit.Descriptor, StringComparer.Ordinal))
                {
                    if (own.DeckNumber is not int was || !holders.TryGetValue(was, out List<string>? holding)
                        || holding.FirstOrDefault(unit => unit != own.Descriptor) is not string other) continue;
                    int now = TakeNext();
                    ArmoryPresets.MoveNewUnitDeckNumber(mod, own, now, Texts.Catalog);
                    holding.Remove(own.Descriptor);
                    holders[now] = [own.Descriptor];
                    renumbered[own.Descriptor] = now;
                    deckNumbersMoved.Add(Texts.Get("Files.Run.DeckNumberMoved", ("unit", NameOf(own.Descriptor)), ("was", was), ("now", now), ("other", NameOf(other))));
                    moved = true;
                }
                if (moved) AppData.Current.Save(mod);
            }
        }
        var takenBy = new Dictionary<int, string>();
        foreach ((string unit, GeneratedListsMaker.KnownUnit known) in units)
            if ((renumbered.TryGetValue(unit, out int now) ? now : known.DeckNumber) is int number && !gameMods.Any(mod => mod.UnitDeckNumbers.ContainsKey(unit))) takenBy.TryAdd(number, unit);
        foreach (Mod mod in mods)
        {
            List<string> clashing = [.. mod.UnitDeckNumbers.Where(pair => takenBy.TryGetValue(pair.Value, out string? other) && other != pair.Key)
                .Select(pair => pair.Key).Order(StringComparer.Ordinal)];
            foreach (string unit in clashing)
            {
                int was = mod.UnitDeckNumbers[unit];
                mod.UnitDeckNumbers[unit] = TakeNext();
                ArmoryPresets.RemoveDeckNumberRules(mod, unit);
                deckNumbersMoved.Add(Texts.Get("Files.Run.DeckNumberMoved", ("unit", NameOf(unit)), ("was", was), ("now", mod.UnitDeckNumbers[unit]), ("other", NameOf(takenBy[was]))));
            }
            // numbers kept by two mods' units: the later mod's moves
            foreach ((string unit, int number) in mod.UnitDeckNumbers) takenBy.TryAdd(number, unit);
            if (clashing.Count == 0) continue;
            AddDeckNumberRules(mod, NameOf);
            AppData.Current.Save(mod);
        }
        foreach (Mod mod in mods)
        {
            // the units and their transports; in name order, so the numbers given do not depend on the divisions' order
            List<string> needing = [.. mod.Divisions.Where(entry => !entry.IsRemoved)
                .SelectMany(entry => entry.Added.Concat(made.Lists.GetValueOrDefault(entry.Descriptor) ?? []))
                .SelectMany(rule => rule.Transports.Prepend(rule.Unit))
                .Distinct(StringComparer.Ordinal)
                .Where(unit => units.TryGetValue(unit, out GeneratedListsMaker.KnownUnit? known) && known.DeckNumber is null && !Numbered(unit))
                .Order(StringComparer.Ordinal)];
            if (needing.Count == 0) continue;
            foreach (string unit in needing) mod.UnitDeckNumbers[unit] = TakeNext();
            AddDeckNumberRules(mod, NameOf);
            deckNumbersGiven.AddRange(needing.Select(NameOf));
        }
    }

    /// <summary>The mod's numbers for deck codes that have no rule yet get one, at the end of its Units preset; the mod is saved when one is added.</summary>
    private static void AddDeckNumberRules(Mod mod, Func<string, string> unitName)
    {
        int before = ArmoryPresets.RulesOf(mod).Count;
        ArmoryPresets.AddDeckNumberRules(mod, Texts.Catalog, unitName, EasyNdf.App.Rules.ArmoryPartTexts.Name(ArmoryPart.Units));
        if (ArmoryPresets.RulesOf(mod).Count != before) AppData.Current.Save(mod);
    }

    /// <summary>The dictionaries this export makes, as the Files tab has none of them (see <see cref="DictionariesToMake"/>).</summary>
    private List<DictionaryToMake> dictionariesToMake = [];

    /// <summary>
    /// After Cancel: the files the run did not reach say so, and the note says how many were done. Files already
    /// exported stay as they are.
    /// </summary>
    private void SayCancelled(IEnumerable<FileEntry> notReached, int finished, int total)
    {
        foreach (FileEntry entry in notReached)
        {
            entry.Message = Texts.Get("Files.Run.Cancelled");
            model.RowChanged(entry);
        }
        model.Warn(Texts.Get("Files.Run.CancelledNote", ("done", finished), ("total", total)));
    }

    /// <summary>
    /// The files a run takes: those that are on and read, with rules to run. That is a preset of the open mod's, rules
    /// of the Armory presets of the mods that are on, or a preset of another mod that is on; with "every file" exports,
    /// every file that is on. Run export's questions beforehand ask about these same files.
    /// </summary>
    internal static List<FileEntry> FilesThatRun(IEnumerable<FileEntry> entries, bool everyFile)
    {
        // worked out once for the whole list, which can hold thousands of files
        List<RunningMod> armoryFiles = ArmoryFilesByMod();
        return [.. entries.Where(entry => entry.On && entry.Source is not null && (everyFile || ModsOn(entry, armoryFiles).Count > 0))];
    }

    /// <summary>
    /// What one file's run needs, worked out on the app's own thread before the run goes to the background, so that a
    /// rule changed or a mod switched during an export cannot change a file half way through its run.
    /// </summary>
    /// <param name="Stack">What each mod runs on the file (<see cref="StackFor"/>).</param>
    /// <param name="IsNamesFile">Whether it is a dictionary file (UNITS.csv...) with texts from Text rules or the Armory presets (<see cref="RunNamesFile"/>).</param>
    /// <param name="Texts">For a dictionary file, the texts it is given, in the order they run; otherwise none.</param>
    /// <param name="ModFiles">The files the File rules that run on it write into the mod on export (<see cref="FileAndTextRules"/>).</param>
    /// <param name="GeneratedInputs">
    /// For a file with generated divisions' unit lists to make (DivisionRules.ndf), the files they are made from
    /// (<see cref="GeneratedListsMaker"/>); empty when UniteDescriptor.ndf is not on the Files tab; null for any other file.
    /// </param>
    /// <param name="RuleSets">The rule sets Details names for the run, joined with commas.</param>
    /// <param name="HeaderMod">The mod the export's header names (<see cref="HeaderModOf"/>); null when no mod runs.</param>
    /// <param name="OpenModName">The open mod's name, for the message when no mod that is on has rules for the file.</param>
    /// <param name="OtherFiles">The other files the Lookup rules read (<see cref="OtherFilesFor(IEnumerable{JsonNode?}, IEnumerable{FileEntry})"/>).</param>
    private sealed record FileWork(FileContent.Snapshot Content, List<ModRules> Stack, bool IsNamesFile, IReadOnlyList<DictionaryText> Texts, string RuleSets, Mod? HeaderMod,
        string OpenModName, Dictionary<string, string> OtherFiles, IReadOnlyList<FileAndTextRules.CarriedFile> ModFiles,
        List<GeneratedListsMaker.Input>? GeneratedInputs = null, OrderInputs? OrderInputs = null);

    /// <summary>What a file's run needs (<see cref="FileWork"/>), with its own copies of the rules.</summary>
    /// <param name="generatedInputs">
    /// The files generated divisions are made from, by game, worked out for an earlier file of the same run: they are
    /// only read, and working them out again for each file that makes generated divisions held the window up. Tuned for
    /// speed: Keep it that way when tidying.
    /// </param>
    private static FileWork WorkFor(FileEntry entry, IEnumerable<FileEntry> entries, Dictionary<Data.Game.GameTitle, List<GeneratedListsMaker.Input>> generatedInputs,
        IReadOnlyList<ModToRun>? mods = null)
    {
        string openModName = AppData.Current.OpenMod.Name;
        List<ModRules> stack = StackFor(entry, mods);
        // each rule set's File rules judged on their own: a group switched off in one does not reach into the next
        List<FileAndTextRules.CarriedFile> modFiles = FileAndTextRules.FilesOf(
            FileAndTextRules.EachInItsOwnRuleSet(stack.SelectMany(part => part.RuleSets.Select(ruleSet => ruleSet.Rules))));
        FileContent.Snapshot content = FileContent.SnapshotOf(entry);
        if (WritesDictionary(entry))
            return new FileWork(content, [], IsNamesFile: true, DictionaryTextsFor(entry), "", null, openModName, [], modFiles);
        if (stack.Count == 0) return new FileWork(content, stack, IsNamesFile: false, [], "", null, openModName, [], []);
        // the other files a file's rules read, and its generated lists, come from files of its own game. Tuned for speed:
        // looked for only for a file with rules, as going through the whole list for each of its files held the window.
        // Keep it that way when tidying.
        List<FileEntry> sameGame = [.. entries.Where(each => each.Game == entry.Game)];
        Dictionary<string, string> otherFiles = OtherFilesFor(stack.SelectMany(part => part.Rules), sameGame);
        List<GeneratedListsMaker.Input>? generated = null;
        if (HasGeneratedRules(stack) && !generatedInputs.TryGetValue(entry.Game, out generated))
            generatedInputs[entry.Game] = generated = GeneratedListsMaker.InputsFrom(sameGame, entry.Game) ?? [];
        return new FileWork(content, stack, IsNamesFile: false, [], RuleSetNames(stack), HeaderModOf(stack), openModName, otherFiles, modFiles, generated, OrderInputsFor(stack, sameGame));
    }

    /// <summary>Whether a file's rules include those a generated division or battlegroup fills at export.</summary>
    private static bool HasGeneratedRules(List<ModRules> stack)
    {
        List<JsonNode> rules = [.. stack.SelectMany(part => part.Rules)];
        return GeneratedUnitLists.AnyIn(rules) || GeneratedBattlegroups.AnyIn(rules);
    }

    /// <summary>
    /// The files the buttons of abilities on order are made from (<see cref="Data.Units.OnOrder"/>), for a file with
    /// rules for them, each with the mods' other rules on it: the in-battle interface's resources, the battles' order
    /// menu and the messages. Those not on the Files tab, or off when they must be written, are left out. Null for a file with no such rules.
    /// </summary>
    /// <param name="mods">The mods that run; null for those that are on.</param>
    private static OrderInputs? OrderInputsFor(List<ModRules> stack, IEnumerable<FileEntry> entries, IReadOnlyList<ModToRun>? mods = null)
    {
        if (!Data.Units.OnOrder.AnyIn(stack.SelectMany(part => part.Rules))) return null;
        var inputs = new List<GeneratedListsMaker.Input>();
        foreach (string name in Data.Units.OnOrder.FilesRead)
        {
            FileEntry? found = entries.Where(each => each.Source is not null && each.Game == Data.Game.GameTitle.Warno && string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase)
                    && (name != Data.Units.OnOrder.MenusFile || !each.Folder.EndsWith("Use/Strategic", StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(each => each.On).FirstOrDefault();
            // the menu's file is only read; the other two are written too, and the game stops with one left as it was
            if (found is null || (!found.On && name != Data.Units.OnOrder.MenusFile)) continue;
            List<ModRules> others = [.. StackFor(found, mods).Select(part => part with { Rules = Data.Units.OnOrder.WithoutShared(part.Rules) }).Where(part => part.Rules.Count > 0)];
            inputs.Add(new GeneratedListsMaker.Input(found, others, OtherFilesFor(others.SelectMany(part => part.Rules), entries)));
        }
        return new OrderInputs(inputs, [.. entries.Where(each => each.Source is not null && each.Folder.Contains("UserInterface", StringComparison.OrdinalIgnoreCase)).Select(FileContent.SnapshotOf)]);
    }

    /// <summary>What the buttons of abilities on order are made from.</summary>
    /// <param name="Files">The files they are made from (<see cref="Data.Units.OnOrder.FilesRead"/>).</param>
    /// <param name="Interface">The interface's files, for the names they have for other files already.</param>
    private sealed record OrderInputs(List<GeneratedListsMaker.Input> Files, List<FileContent.Snapshot> Interface);

    /// <summary>What the export makes for a file's rules: generated divisions' lists, then the buttons of abilities on order. Why it cannot, or null.</summary>
    /// <param name="keep">Whether generated lists are kept in the cache folder for later exports; not those made only to be shown, which would push an export's out.</param>
    private string? MakeAtExport(List<ModRules> stack, List<GeneratedListsMaker.Input>? generated, OrderInputs? order, bool keep = true)
    {
        if (FillGeneratedLists(stack, generated, keep) is string cannot) return cannot;
        if (order is null) return null;
        string? TextOf(string name) => order.Files.FirstOrDefault(input => string.Equals(input.Entry.Name, name, StringComparison.OrdinalIgnoreCase)) is { } input ? TextAfterRules(input) : null;
        Dictionary<string, string?> texts = Data.Units.OnOrder.FilesRead.ToDictionary(name => name, TextOf);
        if (texts.FirstOrDefault(file => file.Value is null) is { Key: string missing }) return Texts.Get("Files.Run.OrderButtons.Missing", ("file", missing));
        IReadOnlySet<string> exported = Data.Units.OnOrder.ExportedNames(order.Interface.Select(file => file.Text()));
        return Data.Units.OnOrder.Fill([.. stack.Select(part => part.Rules)], exported, texts[Data.Units.OnOrder.ResourcesFile]!, texts[Data.Units.OnOrder.MenusFile]!, texts[Data.Units.OnOrder.MessagesFile]!) is string unlike
            ? Texts.Get("Files.Run.OrderButtons.Unlike", ("file", unlike)) : null;
    }

    /// <summary>
    /// Gives the rules that set generated divisions' unit lists, and those that add generated battlegroups, what is
    /// made from the files on the Files tab (<see cref="GeneratedListsMaker"/>). The rules are the run's own copies.
    /// Returns why it cannot, or null.
    /// </summary>
    private string? FillGeneratedLists(List<ModRules> stack, List<GeneratedListsMaker.Input>? inputs, bool keep)
    {
        if (inputs is null) return null;
        if (inputs.Count == 0) return Texts.Get("Files.Run.Generated.NoUnits", ("file", GeneratedListsMaker.UnitsFileNames));
        var rules = new JsonArray([.. stack.SelectMany(part => part.Rules).Select(rule => rule?.DeepClone())]);
        if (GeneratedBattlegroups.AnyIn(rules) && MissingWeaponFile(inputs) is string missing)
            return Texts.Get("Files.Run.Generated.NoWeapons", ("file", missing));
        GeneratedListsMaker.Results made = GeneratedListsMaker.ResultsFor(rules, inputs, TextAfterRules, keep ? AppData.Current.Folders?.Cache : null);
        foreach (ModRules part in stack)
        {
            GeneratedUnitLists.Fill(part.Rules, made.Lists);
            GeneratedBattlegroups.Fill(part.Rules, made.Battlegroups, made.PacksInFile);
        }
        return null;
    }

    /// <summary>
    /// The first file a generated battlegroup's units are marked from (their weapons) that is not on the Files tab;
    /// null when all are. Without them, the battlegroup would be chosen otherwise than the Armory shows it.
    /// </summary>
    private static string? MissingWeaponFile(List<GeneratedListsMaker.Input> inputs) =>
        new[] { "WeaponDescriptor.ndf", "Ammunition.ndf", "AmmunitionMissiles.ndf" }
            .FirstOrDefault(file => !inputs.Any(input => string.Equals(input.Entry.Name, file, StringComparison.OrdinalIgnoreCase)));

    /// <summary>A file's text as the mods' rules make it, for the generated divisions' lists to be made from.</summary>
    private string TextAfterRules(GeneratedListsMaker.Input input)
    {
        string text = FileContent.Text(input.Entry);
        if (input.Stack.Count == 0) return text;
        (RunResult result, _) = RunStack(input.Entry, input.Stack, text, wantText: true, logLimit: 0, input.OtherFiles);
        return result.ParseError == "" && result.Text is not null ? result.Text : text;
    }

    // ---- dictionary files and the mod's own files ----

    /// <summary>
    /// Whether a file is a dictionary file (a .csv, such as UNITS.csv) that gets texts: from the Text rules of rule sets
    /// that apply to it, or, for UNITS.csv, from the Armory presets. It is then written with the texts added, not run by
    /// the NDF engine.
    /// </summary>
    internal static bool WritesDictionary(FileEntry entry) =>
        FileAndTextRules.IsDictionaryFile(entry.Name) && (HasDivisionRules(entry) || HasRuleSetsFor(entry.Name, entry.Folder, entry.Game));

    /// <summary>
    /// Whether a dictionary file goes into the mod's Localisation folder (GameData\Localisation\&lt;mod&gt;), the only
    /// place the game reads it from: UNITS.csv, and any .csv added from a Localisation folder. Another .csv is
    /// exported in the folders it was added with.
    /// </summary>
    internal static bool GoesIntoLocalisation(FileEntry entry) =>
        DivisionExtras.IsNamesFile(entry.Name, entry.Game) || entry.Folder.Split('/').Contains("Localisation", StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a dictionary file is exported into the WARNO mod's own folder under Localisation (<see cref="GoesIntoLocalisation"/>):
    /// a WARNO file only. Steel Division 2 reads its mod's MODDING.csv from GameData\Localisation itself, so its
    /// dictionaries keep the folders they were added with.
    /// </summary>
    internal static bool GoesIntoGameModFolder(FileEntry entry) => entry.Game == Data.Game.GameTitle.Warno && GoesIntoLocalisation(entry);

    /// <summary>
    /// The texts a dictionary file is given, mod by mod in the order they run: for the game's dictionary (UNITS.csv,
    /// MODDING.csv), each mod's Armory presets' texts (division and unit names and the like), then its Text rules for
    /// it. A token given twice takes the later text, so a Text rule can change a name the Armory gave.
    /// </summary>
    private static List<DictionaryText> DictionaryTextsFor(FileEntry entry) => DictionaryTextsFor(entry.Name, entry.Folder, ModStack.RunningFor(entry.Game));

    /// <summary>The texts these mods give a dictionary file of this name and folder (see <see cref="DictionaryTextsFor(FileEntry)"/>).</summary>
    internal static List<DictionaryText> DictionaryTextsFor(string fileName, string folder, IReadOnlyList<Mod> mods)
    {
        var texts = new List<DictionaryText>();
        bool byName = RuleSetsApplyByName;
        foreach (Mod mod in mods)
        {
            if (DivisionExtras.IsNamesFile(fileName, mod.Game)) texts.AddRange(DivisionExtras.ArmoryTextsOf(ArmoryPresets.RulesOf(mod), fileName));
            texts.AddRange(FileAndTextRules.TextsOf(RuleSetFiles.For(fileName, folder, mod.PresetsInOrder(), byName).SelectMany(ruleSet => ruleSet.Rules)));
        }
        return texts;
    }

    // ---- dictionaries the export makes ----

    /// <summary>A dictionary file the export makes, as the Files tab has none: its name, the texts the mods give it, and the game it is for.</summary>
    internal sealed record DictionaryToMake(string Name, IReadOnlyList<DictionaryText> Texts, Data.Game.GameTitle Game);

    /// <summary>
    /// The dictionaries (.csv) the mods that are on give texts to that are not on the Files tab: those their Text rules
    /// are for, and UNITS.csv for their divisions' names. A dictionary is the mod's own, not a game file (the game has
    /// none of the mod's), so the export makes it rather than leave the texts out, which the game refuses to start with.
    /// Only the mods of the games of the files exported give texts.
    /// </summary>
    /// <param name="run">The files the export runs.</param>
    private List<DictionaryToMake> DictionariesToMake(List<FileEntry> run) => DictionariesToMake(run, model.Entries);

    /// <summary>As <see cref="DictionariesToMake(List{FileEntry})"/>, with the Files tab's rows given (<paramref name="listed"/>).</summary>
    internal static List<DictionaryToMake> DictionariesToMake(IReadOnlyList<FileEntry> run, IEnumerable<FileEntry> listed)
    {
        IReadOnlyList<Mod> mods = ModStack.RunningOn(run);
        var names = new List<(string Name, string Folder, Data.Game.GameTitle Game)>();
        void Note(string name, string folder, Data.Game.GameTitle game)
        {
            if (!names.Any(each => each.Game == game && string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase))) names.Add((name, folder, game));
        }
        foreach (Mod mod in mods)
        {
            foreach (ModPreset ruleSet in mod.Presets.Where(ruleSet => !ruleSet.IsArmoryPreset && FileAndTextRules.TextsOf(ruleSet.Rules).Count > 0))
                foreach (string file in RuleSetFiles.Named(ruleSet).Where(FileAndTextRules.IsDictionaryFile))
                    Note(Path.GetFileName(file), Path.GetDirectoryName(file)?.Replace('\\', '/') ?? "", mod.Game);
            foreach (string dictionary in DivisionExtras.NamesFilesNeeded(ArmoryPresets.RulesOf(mod), mod.Game)) Note(dictionary, "", mod.Game);
        }
        // each game's dictionaries get the texts of its own mods, and are made when no file of that game has the name
        return [.. names
            .Where(file => !listed.Any(entry => entry.Game == file.Game && string.Equals(entry.Name, file.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(file => new DictionaryToMake(file.Name, DictionaryTextsFor(file.Name, file.Folder, [.. mods.Where(mod => mod.Game == file.Game)]), file.Game))
            .Where(file => file.Texts.Count > 0)];
    }

    /// <summary>
    /// Writes the dictionaries the export makes into the mod's Localisation folder (GameData\Localisation\&lt;mod&gt;),
    /// beside the GameData folder of the files just exported. A file already there, from an earlier export or put there
    /// by hand, keeps its lines and is given the texts, as one on the Files tab would be. The Files tab says which were
    /// made, so none is made unseen. Each game's go beside its own files.
    /// </summary>
    private void MakeDictionaries(List<DictionaryToMake> toMake, List<FileEntry> run)
    {
        foreach (IGrouping<Data.Game.GameTitle, DictionaryToMake> ofGame in toMake.GroupBy(dictionary => dictionary.Game))
            MakeDictionaries([.. ofGame], [.. run.Where(entry => entry.Game == ofGame.Key)], ofGame.Key);
    }

    /// <summary>
    /// Writes one game's dictionaries the export makes: WARNO's into its mod's own folder under Localisation, Steel
    /// Division 2's (its MODDING.csv) into GameData\Localisation itself, where each game reads them.
    /// </summary>
    private void MakeDictionaries(List<DictionaryToMake> toMake, List<FileEntry> run, Data.Game.GameTitle game)
    {
        bool intoGameModFolder = game == Data.Game.GameTitle.Warno;
        if (toMake.Count == 0 || (intoGameModFolder && namesFileMod is null)) return;
        string? gameData = run.Select(ExportGameDataOf).FirstOrDefault(folder => folder is not null);
        string? exportFolder = run.Select(entry => entry.ExportFolder).FirstOrDefault(folder => folder is not null);
        gameData ??= exportFolder is null ? null
            : string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(exportFolder)), "GameData", StringComparison.OrdinalIgnoreCase) ? exportFolder
            : Path.Combine(exportFolder, "GameData");
        if (gameData is null) return;
        string shownFolder = intoGameModFolder ? "Localisation\\" + namesFileMod : "Localisation";
        string folder = intoGameModFolder ? Path.Combine(gameData, "Localisation", namesFileMod!) : Path.Combine(gameData, "Localisation");
        try
        {
            Directory.CreateDirectory(folder);
            foreach (DictionaryToMake dictionary in toMake)
            {
                string path = Path.Combine(folder, dictionary.Name);
                byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : [];
                // as a dictionary on the Files tab is written: its byte order mark kept (or left out when it had none),
                // and kept beside it first with "Back up overwritten files"
                bool hasMark = old.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]);
                string oldText = System.Text.Encoding.UTF8.GetString(old, hasMark ? 3 : 0, old.Length - (hasMark ? 3 : 0));
                (string text, _) = DivisionExtras.WithTexts(oldText, dictionary.Texts, game);
                if (old.Length > 0 && AppData.Current.Settings["backupOverwritten"]?.GetValue<bool>() == true) File.Copy(path, path + ".bak", overwrite: true);
                byte[] mark = hasMark ? [0xEF, 0xBB, 0xBF] : [];
                WriteWhole(path, [.. mark, .. System.Text.Encoding.UTF8.GetBytes(text)]);
                AlsoWritten.Add(Path.GetFullPath(path));
            }
            if (intoGameModFolder) dictionaryFolders.Add(folder);
            model.Say(Texts.Get("Files.Run.DictionariesMade", ("files", string.Join(", ", toMake.Select(each => each.Name))),
                ("folder", shownFolder), ("texts", toMake.Sum(each => each.Texts.Count))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            model.Warn(Texts.Get("Files.Run.DictionariesNotMade", ("reason", error.Message)));
        }
    }

    /// <summary>The Localisation folders this export made dictionaries in (WARNO's GameData\Localisation\&lt;mod&gt;).</summary>
    private readonly HashSet<string> dictionaryFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A WARNO mod's dictionaries are read only when its Localisation\&lt;mod&gt; folder has a LocalisationDicos.ndf that
    /// names them (a mod made with the game's CreateNewMod.bat has it): without it the game stops at the first text it
    /// looks up. Warns for each folder this export wrote a dictionary into, made or listed on the Files tab, that has none.
    /// </summary>
    private void WarnOfDictionariesNotDeclared(List<FileEntry> finished)
    {
        foreach (FileEntry entry in finished.Where(entry => entry.Game == Data.Game.GameTitle.Warno))
            if (entry.ExportedPath is string path && path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(path) is string folder && string.Equals(Path.GetFileName(Path.GetDirectoryName(folder)), "Localisation", StringComparison.OrdinalIgnoreCase)
                && IsGameDictionary(path))
                dictionaryFolders.Add(folder);
        foreach (string folder in dictionaryFolders)
            if (!File.Exists(Path.Combine(folder, "LocalisationDicos.ndf")))
                model.Warn(Texts.Get("Files.Run.DictionariesNotDeclared", ("folder", "Localisation\\" + Path.GetFileName(folder))));
        dictionaryFolders.Clear();
    }

    /// <summary>
    /// Whether a .csv is one of the game's dictionaries, not a table with a heading line of other columns: another .csv in a
    /// Localisation folder, such as a mod's own translation table (WiF's Localisation\Database\Translations.csv, with
    /// more columns), is not read by the game and needs no LocalisationDicos.ndf.
    /// </summary>
    private static bool IsGameDictionary(string path)
    {
        try
        {
            using var reader = new StreamReader(path);
            string? heading = reader.ReadLine()?.TrimStart('\uFEFF');
            // a file with no heading line, or another one, is taken as a dictionary: only a table of other columns is not
            string columns = (heading ?? "").Replace("\"", "").Replace(" ", "");
            return !columns.StartsWith("TOKEN;", StringComparison.OrdinalIgnoreCase) || columns.Equals("TOKEN;REFTEXT", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>The places this export's File rules wrote, under each mod folder, so a file several exported files name is written once.</summary>
    private readonly HashSet<string> modFilesWritten = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What stopped File rules in this export, said once the export ends.</summary>
    private readonly List<string> modFileProblems = [];

    /// <summary>
    /// Writes the files the File rules that ran on an exported file carry, into the mod's folder: the folder that holds
    /// the GameData folder the file was exported into. Runs in the background, after the file itself.
    /// </summary>
    private void WriteModFiles(FileEntry entry, IReadOnlyList<FileAndTextRules.CarriedFile> files, string? gameMod)
    {
        if (files.Count == 0 || entry.IsError || entry.ExportFolder is null) return;
        string exportPath = ExportPathOf(entry, gameMod);
        if (FileAndTextRules.ModFolderOf(exportPath) is not string modFolder)
        {
            lock (modFileProblems) modFileProblems.Add(Texts.Get("Files.Run.ModFiles.NoGameData", ("path", exportPath)));
            return;
        }
        // the game reads a WARNO mod's dictionaries only from GameData\Localisation\&lt;the mod's folder&gt;: a carried one goes
        // there whatever folder its rule names, which is the folder of the mod it came from
        if (entry.Game == Data.Game.GameTitle.Warno)
            files = [.. files.Select(file => InTheModsLocalisation(file, Path.GetFileName(modFolder)))];
        List<FileAndTextRules.CarriedFile> notYetWritten;
        lock (modFilesWritten)
            notYetWritten = [.. files.Where(file => modFilesWritten.Add(Path.Combine(modFolder, file.Destination.Replace('\\', '/'))))];
        try
        {
            FileAndTextRules.Outcome outcome = FileAndTextRules.WriteFiles(notYetWritten, modFolder, AppData.Current.ModFileStore,
                Texts.Get("Files.Run.ModFiles.BadPlace"), Texts.Get("Files.Run.ModFiles.Missing"));
            lock (modFileProblems) modFileProblems.AddRange(outcome.Problems);
            // a WARNO division emblem is made square, as the pictures' own copying does (DivisionExtras.Outcome.WarnoEmblems)
            if (entry.Game == Data.Game.GameTitle.Warno)
                foreach (FileAndTextRules.CarriedFile file in notYetWritten)
                    if (file.Destination.Replace('\\', '/').StartsWith("GameData/" + DivisionChangeRules.EmblemFolder, StringComparison.OrdinalIgnoreCase)
                        && file.Destination.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        && Path.Combine(modFolder, file.Destination) is var emblem && File.Exists(emblem)
                        && !Divisions.GameReadyPicture.MakeSquare(emblem))
                        lock (modFileProblems) modFileProblems.Add(Texts.Get("Files.Run.Divisions.PictureNotReady", ("file", emblem)));
            if (outcome.Problems.Count > 0)
                lock (modFilesWritten) modFilesWritten.ExceptWith(notYetWritten.Select(file => Path.Combine(modFolder, file.Destination.Replace('\\', '/'))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            lock (modFileProblems) modFileProblems.Add(Texts.Get("Files.Run.ModFiles.Failed", ("problem", error.Message)));
        }
    }

    /// <summary>
    /// A carried file bound for a folder under GameData\Localisation, moved to the mod's own folder there (see
    /// <see cref="DivisionExtras.NamesFilePathFor"/>); any other file as it is.
    /// </summary>
    public static FileAndTextRules.CarriedFile InTheModsLocalisation(FileAndTextRules.CarriedFile file, string gameMod)
    {
        string[] folders = file.Destination.Split('/', '\\');
        int localisation = Array.FindIndex(folders, folder => string.Equals(folder, "Localisation", StringComparison.OrdinalIgnoreCase));
        if (localisation < 1 || localisation + 2 >= folders.Length || !string.Equals(folders[localisation - 1], "GameData", StringComparison.OrdinalIgnoreCase))
            return file;
        return file with { Destination = DivisionExtras.NamesFilePathFor(file.Destination, gameMod).Replace('\\', '/') };
    }

    /// <summary>When this run started: a file in the mod written since then is one the export wrote itself.</summary>
    private DateTime runStartedUtc;

    /// <summary>
    /// A mod chosen as the Source has files besides its .ndf ones under GameData and CommonData (YSM's unit pictures,
    /// models and video), and the .ndf files exported from it name them: GenerateMod.bat stops on any it cannot find.
    /// So the mod each file was exported into gets the other files of the mod folder it came from, at the same places.
    /// One this export wrote itself (a File rule's) is left as it is, and so is one already the same. Problems go with
    /// the File rules' (<see cref="SayModFilesWritten"/>). Returns how many files it copied.
    /// </summary>
    private int CopySourceModFiles(IEnumerable<FileEntry> finished)
    {
        var pairs = new HashSet<(string From, string To)>();
        foreach (FileEntry entry in finished)
            if (!entry.IsError && entry.ExportFolder is not null && entry.Source is string source && File.Exists(source)
                && FileAndTextRules.ModFolderOf(source) is string from && FileAndTextRules.ModFolderOf(ExportPathOf(entry)) is string to)
            {
                string fromFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
                string toFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(to));
                if (!string.Equals(fromFull, toFull, StringComparison.OrdinalIgnoreCase)) pairs.Add((fromFull, toFull));
            }
        // the files on the list that ran are written by the run itself, a dictionary perhaps into another folder (the
        // mod's own Localisation folder): the source's own copy would give its texts a second time, and win
        HashSet<string> ran = new(finished.Where(entry => entry.Source is not null && !entry.Source.Contains(" > ", StringComparison.Ordinal))
            .Select(entry => Path.GetFullPath(entry.Source!)), StringComparer.OrdinalIgnoreCase);
        int copied = 0;
        foreach ((string from, string to) in pairs)
            foreach (string part in new[] { "GameData", "CommonData" })
            {
                string folder = Path.Combine(from, part);
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || ran.Contains(file)) continue;
                    string target = Path.Combine(to, part, Path.GetRelativePath(folder, file));
                    try
                    {
                        if (File.Exists(target) && (File.GetLastWriteTimeUtc(target) >= runStartedUtc || SameBytes(file, target))) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        WritableCopies.Copy(file, target);
                        copied++;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        lock (modFileProblems) modFileProblems.Add(Texts.Get("Files.Run.SourceFiles.Failed", ("path", target), ("problem", error.Message)));
                    }
                }
            }
        return copied;
    }

    /// <summary>Whether two files hold the same bytes.</summary>
    private static bool SameBytes(string one, string other)
    {
        if (new FileInfo(one).Length != new FileInfo(other).Length) return false;
        return File.ReadAllBytes(one).AsSpan().SequenceEqual(File.ReadAllBytes(other));
    }

    /// <summary>After an export: how many files the File rules wrote, or what stopped them. The counts start again for the next export.</summary>
    private void SayModFilesWritten()
    {
        int written;
        lock (modFilesWritten)
        {
            written = modFilesWritten.Count;
            AlsoWritten.UnionWith(modFilesWritten.Select(Path.GetFullPath));
        }
        List<string> problems;
        lock (modFileProblems) problems = [.. modFileProblems.Distinct()];
        if (problems.Count > 0) model.Warn(string.Join(" ", problems));
        else if (written > 0) model.Say(Texts.Count("Files.Run.ModFiles.Written", written));
        lock (modFilesWritten) modFilesWritten.Clear();
        lock (modFileProblems) modFileProblems.Clear();
    }


    // ---- the Armory presets ----

    /// <summary>The rules of the Armory presets of these mods, in the order they run; none when they have none.</summary>
    /// <summary>
    /// What an export writes besides the files and their File rules' files, for the Export window's list: the
    /// dictionaries it makes (UNITS.csv for the Armory's names and the like) and the Armory's pictures of the user's
    /// own (card pictures, emblems, own models). Each its place, and the file it comes from (null for one made).
    /// Dictionaries for a WARNO mod whose folder is not known yet (asked on export) are left out.
    /// </summary>
    internal static List<(string Path, string? From)> PlannedExtras(IReadOnlyList<(FileEntry Entry, string? Path)> planned, IEnumerable<FileEntry> listed)
    {
        var extras = new List<(string, string?)>();
        List<FileEntry> run = [.. planned.Where(each => each.Path is not null).Select(each => each.Entry)];
        if (run.Count == 0) return extras;
        string? GameDataOf(Data.Game.GameTitle game) => planned.Where(each => each.Path is not null && each.Entry.Game == game)
            .Select(each => DivisionExtras.GameDataFolderOf(Path.GetFullPath(each.Path!))).FirstOrDefault(folder => folder is not null);
        foreach (IGrouping<Data.Game.GameTitle, DictionaryToMake> ofGame in DictionariesToMake(run, listed).GroupBy(dictionary => dictionary.Game))
        {
            if (GameDataOf(ofGame.Key) is not string gameData) continue;
            string folder = Path.Combine(gameData, "Localisation");
            if (ofGame.Key == Data.Game.GameTitle.Warno)
            {
                string? gameMod = DivisionExtras.GameModOf(gameData) ?? KeptGameMod(AppData.Current.OpenMod.Name);
                if (gameMod is null || !IsFolderName(gameMod)) continue;
                folder = Path.Combine(folder, gameMod);
            }
            foreach (DictionaryToMake dictionary in ofGame) extras.Add((Path.Combine(folder, dictionary.Name), null));
        }
        IReadOnlyList<JsonNode?> armoryRules = ArmoryRulesOf(ModStack.RunningOn(run));
        HashSet<string> filesWithPictures = DivisionExtras.FilesWithPictures(armoryRules);
        if (planned.FirstOrDefault(each => each.Path is not null && filesWithPictures.Contains(each.Entry.Name)).Path is string withPictures
            && DivisionExtras.GameDataFolderOf(Path.GetFullPath(withPictures)) is string pictureGameData)
            extras.AddRange(DivisionExtras.PlannedPictures(armoryRules, pictureGameData, PictureFolders));
        return extras;
    }

    private static IReadOnlyList<JsonNode?> ArmoryRulesOf(IEnumerable<Mod> mods) => [.. mods.SelectMany(ArmoryPresets.RulesOf)];

    /// <summary>Whether the Armory presets of the mods of its game have rules for a file: it is then run, with or without a preset of its own.</summary>
    internal static bool HasDivisionRules(FileEntry entry) => HasDivisionRules(entry.Name, entry.Game);

    /// <summary>Whether the Armory presets of a game's mods have rules for a file of this name, such as "Divisions.ndf" or "UNITS.csv".</summary>
    internal static bool HasDivisionRules(string fileName, Data.Game.GameTitle game)
    {
        IReadOnlyList<JsonNode?> rules = ArmoryRulesOf(ModStack.RunningFor(game));
        return rules.Count > 0 && HasRulesFor(rules, fileName, game);
    }

    /// <summary>
    /// The names of the files the Armory presets of a game's mods that are on have rules for, UNITS.csv among them when
    /// they give texts: worked out once for a whole file list, as <see cref="HasDivisionRules(string, Data.Game.GameTitle)"/>
    /// for each of thousands of files was slow.
    /// </summary>
    internal static IReadOnlySet<string> FilesWithArmoryRules(Data.Game.GameTitle game)
    {
        IReadOnlyList<JsonNode?> rules = ArmoryRulesOf(ModStack.RunningFor(game));
        HashSet<string> files = Data.Units.UnitReader.WithUnitsFileUnderBothNames(DivisionChangeRules.FilesOf(rules));
        files.UnionWith(DivisionExtras.NamesFilesNeeded(rules, game));
        return files;
    }

    /// <summary>
    /// The names of the files the export reads a game's generated divisions and battlegroups from, when a mod that is
    /// on has any (<see cref="GeneratedListsMaker.InputFilesOf"/>): none have rules of their own, but a generated
    /// division made without one lacks its units, as Steel Division 2's lacked its defences without
    /// DefenseProductionsDescriptors.ndf. Empty when there are none.
    /// </summary>
    internal static IReadOnlySet<string> FilesGeneratedListsRead(Data.Game.GameTitle game)
    {
        IReadOnlyList<JsonNode?> rules = ArmoryRulesOf(ModStack.RunningFor(game));
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (GeneratedUnitLists.AnyIn(rules)) files.UnionWith(GeneratedListsMaker.InputFilesOf(game));
        if (GeneratedBattlegroups.AnyIn(rules)) files.UnionWith(GeneratedListsMaker.BattlegroupFiles);
        // and those the buttons of abilities on order are made from
        if (Data.Units.OnOrder.AnyIn(rules)) files.UnionWith(Data.Units.OnOrder.FilesRead);
        return files;
    }

    /// <summary>
    /// One mod's part of what runs on a file: the mod, its rule sets for the file (none when only its Armory presets
    /// have rules for it), and the rules: its Armory rules, as many as <paramref name="ArmoryRules"/>, and its rule
    /// sets', the Armory's first when <paramref name="ArmoryFirst"/>, else last (<see cref="Mod.ArmoryFirst"/>).
    /// </summary>
    internal sealed record ModRules(Mod Mod, IReadOnlyList<ModPreset> RuleSets, JsonArray Rules, int ArmoryRules = 0, bool ArmoryFirst = true)
    {
        /// <summary>Where the mod's first rule set rule is among <see cref="Rules"/>.</summary>
        public int RuleSetsStart => ArmoryFirst ? ArmoryRules : 0;

        /// <summary>Where the mod's first Armory rule is among <see cref="Rules"/>.</summary>
        public int ArmoryStart => ArmoryFirst ? 0 : Math.Max(0, Rules.Count - ArmoryRules);
    }

    /// <summary>
    /// The setting "Apply rule sets by file name": whether a rule set with no files of its own applies to the files its
    /// name holds (see <see cref="RuleSetFiles"/>). On unless turned off.
    /// </summary>
    internal static bool RuleSetsApplyByName => AppData.Current.Settings["autoAssign"]?.GetValue<bool>() != false;

    /// <summary>
    /// The rule sets that run on a file, by name, for Details' heading: each mod's in turn; the Armory presets' when
    /// they alone run.
    /// </summary>
    private static string RuleSetNames(List<ModRules> stack)
    {
        List<string> names = [.. stack.SelectMany(part => part.RuleSets).Select(ruleSet => ruleSet.Name)];
        if (names.Count == 0) names = [.. stack.SelectMany(part => ArmoryPresets.AllOf(part.Mod)).Select(ArmoryPartTexts.NameOf).Distinct()];
        return string.Join(", ", names);
    }

    /// <summary>
    /// What runs on a file, mod by mod, for each mod of the file's game that is on, in the Mods tab's order
    /// (<see cref="ModStack"/>): a mod for another game never runs on it. Its Armory presets' rules for the file and the
    /// rules of its rule sets that apply to the file (<see cref="RuleSetFiles"/>), in its list order: with
    /// <see cref="Mod.ArmoryFirst"/> the Armory's first, so the rules made by hand can change what the Armory made,
    /// else last, as mods saved before 1.1.8 ran. Mods with no rules for the file are left out. Every rule shows in Details.
    /// </summary>
    /// <param name="mods">The mods that run, for many files in a row (<see cref="ModsToRun"/>); null to look them up.</param>
    internal static List<ModRules> StackFor(FileEntry entry, IReadOnlyList<ModToRun>? mods = null)
    {
        var stack = new List<ModRules>();
        bool byName = RuleSetsApplyByName;
        IEnumerable<ModToRun> runs = TutorialSample.Is(entry) ? [new ModToRun(AppData.Current.OpenMod)]
            : mods?.Where(each => each.Mod.Game == entry.Game) ?? ModStack.RunningFor(entry.Game).Select(mod => new ModToRun(mod));
        foreach (ModToRun run in runs)
        {
            Mod mod = run.Mod;
            List<ModPreset> ruleSets = RuleSetFiles.For(entry.Name, entry.Folder, run.InOrder, byName);
            var rules = new JsonArray();
            List<JsonNode?> armory = [.. run.ArmoryFiles.Contains(entry.Name) ? DivisionChangeRules.ForFile(run.Armory, entry) : []];
            if (mod.ArmoryFirst) foreach (JsonNode? rule in armory) rules.Add(rule!.DeepClone());
            foreach (ModPreset ruleSet in ruleSets)
                foreach (JsonNode? rule in ruleSet.Rules) rules.Add(rule?.DeepClone());
            if (!mod.ArmoryFirst) foreach (JsonNode? rule in armory) rules.Add(rule!.DeepClone());
            if (mod.ArmoryFirst) EndArmoryGroup(rules, armory.Count);
            if (rules.Count > 0) stack.Add(new ModRules(mod, ruleSets, rules, armory.Count, mod.ArmoryFirst));
        }
        ModsTogether.Join([.. stack.Select(part => part.Rules)]);
        return stack;
    }

    /// <summary>
    /// A mod that runs, with its rule sets in order and its Armory rules. Tuned for speed: looked up once for all of a
    /// run's files rather than for each of its thousands. Keep it that way when tidying. To be made again once the mods may
    /// have changed.
    /// </summary>
    internal sealed record ModToRun(Mod Mod)
    {
        public List<ModPreset> InOrder { get; } = Mod.PresetsInOrder();

        public IReadOnlyList<JsonNode?> Armory { get; } = ArmoryPresets.RulesOf(Mod);

        /// <summary>The files its Armory rules are for: most files of a run are none of them, and the rules need not be gone through.</summary>
        public HashSet<string> ArmoryFiles => armoryFiles ??= Data.Units.UnitReader.WithUnitsFileUnderBothNames(DivisionChangeRules.FilesOf(Armory));

        private HashSet<string>? armoryFiles;
    }

    /// <summary>The mods that run, in the order they run, for <see cref="StackFor"/>.</summary>
    internal static List<ModToRun> ModsToRun() => [.. ModStack.Running.Select(mod => new ModToRun(mod))];

    /// <summary>
    /// The first rule after a mod's Armory rules, a copy, marked as outside any group: the Armory's last group ends
    /// there, so its conditions do not reach the rules made by hand. Runs with rule sets marked (<see cref="SegmentsOf"/>)
    /// end it anyway; the Armory's other runs of the rules have no such marks.
    /// </summary>
    /// <param name="rules">A mod's rules for a file: its Armory rules, then its rule sets' (copies).</param>
    /// <param name="armoryRules">How many of them are its Armory rules.</param>
    internal static void EndArmoryGroup(System.Collections.Generic.IList<JsonNode?> rules, int armoryRules)
    {
        if (armoryRules == 0 || armoryRules >= rules.Count || rules[armoryRules] is not JsonObject first) return;
        if ((string?)first["Kind"] != "Group") first["OutOfGroup"] = true;
    }

    /// <summary>
    /// The mods that run on a file, in the order they run, each with its rule sets for it: what the Files tab's Mods
    /// column shows. Mods for another game than the file's are left out. Cheaper than <see cref="StackFor"/>, which
    /// copies the rules, for a list of thousands.
    /// </summary>
    /// <param name="armoryFiles">The files the Armory presets of each mod that is on have rules for, by mod (see <see cref="ArmoryFilesByMod"/>).</param>
    /// <remarks>
    /// Tuned for speed: each mod's rule sets are put in order once for the whole list (<see cref="RunningMod"/>), not
    /// again for each of its thousands of files. Keep it that way when tidying.
    /// </remarks>
    internal static List<ModOnFile> ModsOn(FileEntry entry, IReadOnlyList<RunningMod> armoryFiles)
    {
        var mods = new List<ModOnFile>();
        bool byName = RuleSetsApplyByName;
        foreach ((Mod mod, IReadOnlySet<string> files, IReadOnlyList<ModPreset> inOrder, IReadOnlySet<string> names) in armoryFiles)
        {
            if (mod.Game != entry.Game) continue;
            // nearly every file: no rule set names it, and the Armory writes nothing into it
            bool mayApply = RuleSetFiles.MayApply(names, entry.Name);
            if (!mayApply && !files.Contains(entry.Name)) continue;
            if (TutorialSample.Is(entry) && !ReferenceEquals(mod, AppData.Current.OpenMod)) continue;
            List<string> ruleSets = mayApply ? [.. RuleSetFiles.For(entry.Name, entry.Folder, inOrder, byName).Select(ruleSet => ruleSet.Name)] : [];
            bool hasArmoryChanges = files.Contains(entry.Name) && (DivisionExtras.IsNamesFile(entry.Name, entry.Game) || DivisionChangeRules.WritesTo(entry));
            if (ruleSets.Count > 0 || hasArmoryChanges) mods.Add(new ModOnFile(mod.Name, ruleSets, hasArmoryChanges));
        }
        return mods;
    }

    /// <summary>A mod that is on, as <see cref="ModsOn"/> looks at it for each file of a list: to be made again once the mods may have changed.</summary>
    /// <param name="Mod">The mod.</param>
    /// <param name="Files">The files its Armory presets have rules for.</param>
    /// <param name="RuleSets">Its rule sets in the order they run (<see cref="Data.Mod.PresetsInOrder"/>).</param>
    /// <param name="NamesHeld">The file names those rule sets could apply to (<see cref="RuleSetFiles.NamesHeld"/>).</param>
    internal sealed record RunningMod(Mod Mod, IReadOnlySet<string> Files, IReadOnlyList<ModPreset> RuleSets, IReadOnlySet<string> NamesHeld);

    /// <summary>Each mod that is on, in the order they run, with the files its Armory presets have rules for (UNITS.csv among them when they give texts).</summary>
    internal static List<RunningMod> ArmoryFilesByMod()
    {
        var byMod = new List<RunningMod>();
        foreach (Mod mod in ModStack.Running)
        {
            IReadOnlyList<JsonNode?> rules = ArmoryPresets.RulesOf(mod);
            HashSet<string> files = Data.Units.UnitReader.WithUnitsFileUnderBothNames(DivisionChangeRules.FilesOf(rules));
            files.UnionWith(DivisionExtras.NamesFilesNeeded(rules, mod.Game));
            List<ModPreset> inOrder = mod.PresetsInOrder();
            byMod.Add(new RunningMod(mod, files, inOrder, RuleSetFiles.NamesHeld(inOrder)));
        }
        return byMod;
    }

    /// <summary>A mod's rule sets that apply to a file, in the mod's list order (<see cref="RuleSetFiles"/>).</summary>
    internal static List<ModPreset> RuleSetsFor(FileEntry entry, Mod mod) => RuleSetFiles.For(entry.Name, entry.Folder, mod.PresetsInOrder(), RuleSetsApplyByName);

    /// <summary>Whether a rule set applies to a file: never to a file of another game than its mod's.</summary>
    internal static bool AppliesTo(ModPreset ruleSet, FileEntry entry) =>
        AppData.Current.ModOf(ruleSet) is Mod mod && mod.Game == entry.Game && RuleSetsFor(entry, mod).Contains(ruleSet);

    /// <summary>Whether a mod of a game that is on has rule sets that apply to a file of this name and folder.</summary>
    internal static bool HasRuleSetsFor(string fileName, string folder, Data.Game.GameTitle game)
    {
        bool byName = RuleSetsApplyByName;
        return ModStack.RunningFor(game).Any(mod => RuleSetFiles.For(fileName, folder, mod.PresetsInOrder(), byName).Count > 0);
    }

    /// <summary>Every rule run on a file, the mods' one after the other (<see cref="StackFor"/>).</summary>
    internal static JsonArray RulesToRun(FileEntry entry)
    {
        var rules = new JsonArray();
        foreach (ModRules part in StackFor(entry))
            foreach (JsonNode? rule in part.Rules) rules.Add(rule!.DeepClone());
        return rules;
    }

    /// <summary>
    /// How many rules each part of the Armory runs on a file of this name and game, its headings left out; the parts
    /// with none are left out.
    /// </summary>
    internal static IReadOnlyDictionary<ArmoryPart, int> ArmoryRuleCountsFor(string fileName, Data.Game.GameTitle game)
    {
        var counts = new Dictionary<ArmoryPart, int>();
        foreach (ModPreset preset in ModStack.RunningFor(game).SelectMany(ArmoryPresets.AllOf))
        {
            int count = DivisionExtras.IsNamesFile(fileName, game)
                ? preset.Rules.Count(rule => DivisionExtras.NeedsNamesFile(rule, fileName))
                : DivisionChangeRules.ForFile(preset.Rules, fileName).Count(rule => (string?)rule?["Kind"] != "Group");
            if (count > 0 && preset.ArmoryPart is ArmoryPart part) counts[part] = counts.GetValueOrDefault(part) + count;
        }
        return counts;
    }

    /// <summary>How many rules each part of the Armory runs on a file of the list: none on one it never writes to (<see cref="DivisionChangeRules.WritesTo"/>).</summary>
    internal static IReadOnlyDictionary<ArmoryPart, int> ArmoryRuleCountsFor(FileEntry entry) =>
        DivisionExtras.IsNamesFile(entry.Name, entry.Game) || DivisionChangeRules.WritesTo(entry)
            ? ArmoryRuleCountsFor(entry.Name, entry.Game) : new Dictionary<ArmoryPart, int>();

    /// <summary>What a file is sorted by in the Armory column: the letters of the parts with rules for it, such as "DU".</summary>
    internal static string ArmorySortKey(FileEntry entry) =>
        string.Concat(ArmoryRuleCountsFor(entry).Keys.OrderBy(part => part).Select(Rules.ArmoryLetterTexts.Letter));

    /// <summary>The parts of the Armory whose presets, of a game's mods, have rules for a file of this name, in the order they run.</summary>
    internal static IReadOnlyList<ArmoryPart> ArmoryPartsFor(string fileName, Data.Game.GameTitle game) =>
        [.. ModStack.RunningFor(game).SelectMany(ArmoryPresets.AllOf).Where(preset => HasRulesFor(preset.Rules, fileName, game)).Select(preset => preset.ArmoryPart!.Value).Distinct()];

    /// <summary>Whether rules of the Armory are for a file of this name; for the game's dictionary (UNITS.csv, MODDING.csv), whether they give it texts.</summary>
    private static bool HasRulesFor(IEnumerable<JsonNode?> rules, string fileName, Data.Game.GameTitle game) =>
        DivisionExtras.IsNamesFile(fileName, game) ? rules.Any(rule => DivisionExtras.NeedsNamesFile(rule, fileName))
            : Data.Units.UnitReader.WithUnitsFileUnderBothNames(DivisionChangeRules.FilesOf(rules)).Contains(fileName);

    /// <summary>
    /// After an export: the Armory's pictures of the user's own (division emblems, unit card pictures) copied into the
    /// GameData folder of a file with picture rules just exported, such as Divisions.ndf. The Files tab says how many,
    /// or what stopped it.
    /// </summary>
    private void WriteDivisionExtras(List<FileEntry> run)
    {
        IReadOnlyList<JsonNode?> armoryRules = ArmoryRulesOf(ModStack.RunningOn(run));
        if (armoryRules.Count == 0) return;
        HashSet<string> filesWithPictures = DivisionExtras.FilesWithPictures(armoryRules);
        FileEntry? exported = run.FirstOrDefault(entry => entry.Done && entry.ExportedPath is not null && filesWithPictures.Contains(entry.Name));
        if (exported is null) return;
        // a picture kept before the app made every picture a plain .png may be one the game's tools refuse
        foreach (string picture in DivisionExtras.PictureFiles(armoryRules, PictureFolders).Where(File.Exists))
            if (!Divisions.GameReadyPicture.MakeReady(picture)) model.Warn(Texts.Get("Files.Run.Divisions.PictureNotReady", ("file", picture)));
        try
        {
            DivisionExtras.Outcome outcome = DivisionExtras.CopyPictures(armoryRules, exported.ExportedPath!, PictureFolders,
                Texts.Get("Files.Run.Divisions.NoGameData"), Texts.Get("Files.Run.Divisions.PictureMissing"));
            if (DivisionExtras.GameDataFolderOf(Path.GetFullPath(exported.ExportedPath!)) is string gameData)
                AlsoWritten.UnionWith(DivisionExtras.PlannedPictures(armoryRules, gameData, PictureFolders).Select(picture => Path.GetFullPath(picture.Target)).Where(File.Exists));
            foreach (string emblem in outcome.WarnoEmblems)
                if (!Divisions.GameReadyPicture.MakeSquare(emblem)) model.Warn(Texts.Get("Files.Run.Divisions.PictureNotReady", ("file", emblem)));
            if (outcome.Problem != "") model.Warn(outcome.Problem);
            else if (outcome.Pictures > 0 || outcome.ModelFiles > 0) model.Say(PicturesCopied(outcome.Emblems, outcome.Pictures - outcome.Emblems - outcome.Icons, outcome.ModelFiles, outcome.Icons));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            model.Warn(Texts.Get("Files.Run.Divisions.Failed", ("problem", error.Message)));
        }
    }

    /// <summary>What the Files tab says of the pictures an export copied: "2 emblems and 1 unit picture copied."</summary>
    private static string PicturesCopied(int emblems, int unitPictures, int modelFiles, int icons)
    {
        var kinds = new List<string>();
        if (emblems > 0) kinds.Add(Texts.Count("Files.Run.Pictures.Emblems", emblems, ("count", FileStatus.Count(emblems))));
        if (unitPictures > 0) kinds.Add(Texts.Count("Files.Run.Pictures.UnitPictures", unitPictures, ("count", FileStatus.Count(unitPictures))));
        if (icons > 0) kinds.Add(Texts.Count("Files.Run.Pictures.Icons", icons, ("count", FileStatus.Count(icons))));
        if (modelFiles > 0) kinds.Add(Texts.Count("Files.Run.Pictures.ModelFiles", modelFiles, ("count", FileStatus.Count(modelFiles))));
        // three kinds or more: all but the last joined with commas
        if (kinds.Count > 2) kinds = [string.Join(", ", kinds.SkipLast(1)), kinds[^1]];
        string what = kinds.Count == 2 ? Texts.Get("Files.Run.Pictures.Both", ("first", kinds[0]), ("second", kinds[1])) : kinds[0];
        return Texts.Get("Files.Run.Pictures.Copied", ("what", what));
    }

    /// <summary>The folders the app keeps chosen pictures in: the only ones a mod's pictures are copied from.</summary>
    private static IReadOnlyList<string> PictureFolders =>
        AppFolders.PictureFoldersOf(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>
    /// The WARNO mod UNITS.csv is exported for, by its folder name: the game reads it only from
    /// GameData\Localisation\&lt;that name&gt;. Found from the export folder when it is in a mod's folder (…\Mods\WTO\…);
    /// otherwise the name kept for the open mod, asked for (and kept) the first time. Null when the user cancels.
    /// </summary>
    private async Task<string?> GameModFor(string exportFolder)
    {
        if (DivisionExtras.GameModOf(exportFolder) is string found) return found;
        string modName = AppData.Current.OpenMod.Name;
        // one kept before names were checked (a whole path, say) is asked again: it is joined to the Localisation folder
        if (KeptGameMod(modName) is string kept && IsFolderName(kept)) return kept;
        if (AskGameMod is null || await AskGameMod(modName) is not string typed || typed == "") return null;
        KeepGameMod(modName, typed);
        return typed;
    }

    /// <summary>Whether a text is one folder's name, which joined to a folder stays inside it: no path, no "..".</summary>
    public static bool IsFolderName(string name) =>
        name is not ("" or "." or "..") && name.Trim() == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>The WARNO mod folder kept for an EasyNDF mod's UNITS.csv; null when none is.</summary>
    public static string? KeptGameMod(string modName) => (string?)AppData.Current.State["gameMods"]?[modName];

    /// <summary>Keeps the WARNO mod folder an EasyNDF mod's UNITS.csv goes into, for its next exports.</summary>
    public static void KeepGameMod(string modName, string gameMod)
    {
        if (AppData.Current.State["gameMods"] is not JsonObject kept) AppData.Current.State["gameMods"] = kept = [];
        kept[modName] = gameMod;
        AppData.Current.SaveState();
        AppData.Current.TellModFoldersChanged();
    }

    /// <summary>Runs one file's preset, and writes the result when exporting. It runs in the background.</summary>
    /// <param name="started">The rules' run on the file, when it was started ahead of its turn (<see cref="RunsAhead"/>).</param>
    private void RunOne(FileEntry entry, bool write, bool everyFile, FileWork work, Task<RulesRun?>? started = null)
    {
        // the export check's findings, for the Export log
        List<RunValueError> valueErrorsFound = [];
        try
        {
            if (work.IsNamesFile)
            {
                RunNamesFileInTurn(entry, work, write);
                return;
            }
            List<ModRules> stack = work.Stack;
            if (stack.Count == 0)
            {
                RunWithModsOff(entry, work.Content, write, everyFile, work.OpenModName);
                return;
            }
            Mod? mod = work.HeaderMod;
            Watermark? watermark = WatermarkOf(mod);
            RulesRun run = started?.GetAwaiter().GetResult() ?? RunRules(entry, work, write);
            if (run.Cannot is string cannot)
            {
                entry.Message = cannot;
                entry.IsError = true;
                return;
            }
            var clock = Stopwatch.StartNew();
            (RunResult result, LoadSummary info, List<string>? stages, List<int> ruleCounts) = (run.Result!, run.Info!, run.Stages, run.RuleCounts);
            bool checksValues = valueGuide is not null && ChecksValues(entry);
            // the impact names of the MimeticImpactMapping.ndf the game will load: the export folder's mod's, or else the source's
            List<RunValueError> valueErrors = checksValues && result.ParseError == "" && result.Edits > 0 && result.Text is string made
                ? RunValueError.Place(result.Logs, ExportValueCheck.Find(work.Content.Text(), made, valueGuide!,
                    ImpactsMade() ?? ImpactNames.For(entry.Game, entry.ExportFolder is null ? null : ExportPathOf(entry), entry.Source),
                    Editor.GameClasses.For(entry.Game, entry.ExportFolder is null ? null : ExportPathOf(entry), entry.Source)))
                : [];
            valueErrorsFound = valueErrors;
            // names the game no longer has, said after the run; the file is written as it is
            if (result.Text is string exported && result.ParseError == ""
                && Editor.GameClasses.RemovedFor(entry.Game, entry.ExportFolder is null ? null : ExportPathOf(entry), entry.Source) is { IsEmpty: false } removed
                && RemovedNames.Find(exported, removed) is { Count: > 0 } removedNames)
            {
                lock (removedFound) removedFound[entry] = removedNames;
                RemovedNamesFix.Remember(entry, removed);
            }
            // the files DeckSerializer.ndf's names are looked up in, as this run makes them, for the check after it
            if (DeckNameFiles.Contains(entry.Name)) lock (madeTexts) madeTexts[entry.Name] = result.Text ?? work.Content.Text();
            KeepForLoadChecks(entry, result.Text ?? work.Content.Text(), changed: result.Edits > 0);
            if (result.Text is string ofTabRows && IsReadForTabRows(entry.Name)) lock (madeForTabRows) madeForTabRows[entry] = ofTabRows;
            long milliseconds = run.Milliseconds + clock.ElapsedMilliseconds;
            exportLog?.Add(entry, result, SourcesOf(stack), milliseconds);
            lock (conflictsFound) conflictsFound[entry.Key] = ConflictsIn(entry.Name, stack, result, stages ?? [], ruleCounts);

            string? text = result.Text;
            if (write && text is not null)
            {
                // The export comes back with the source's line endings; the setting decides what is saved.
                text = ExportFinishing.WithLineEndings(text, settings.LineEndings);
                if (result.Edits > 0 && result.ParseError == "")
                {
                    string rulesMade = text;
                    text = ExportFinishing.AddHeader(text, MainView.AppVersion, settings.EditedWithLine, mod?.Name, watermark);
                    // the errors' lines are the lines of the file saved, which starts with the header
                    if (valueErrors.Count > 0 && LinesAdded(rulesMade, text) is > 0 and int header)
                        valueErrors = [.. valueErrors.Select(error => error.Below(header))];
                }
            }

            entry.Scanned = true;
            entry.Lines = info.Lines;
            entry.Holds(HoldsSaid(info.Descriptors, info.Constants, info.Unnamed));
            entry.LastRun = new RunRecord
            {
                Result = ForDetails(result, settings.LogLimit),
                // Details shows only the counts; the names the file declares are not kept with every file run
                Info = info with { Names = [], Titles = [], Types = [], References = [] },
                Milliseconds = milliseconds,
                RuleSets = work.RuleSets,
                RuleSources = SourcesOf(stack),
                Held = write && settings.HoldBackFailing && (result.ParseError != "" || valueErrors.Count > 0),
                ValueErrors = valueErrors,
                Unchanged = write && result.ParseError == "" && result.Edits == 0,
            };
            // a changed variable counts as an edit in what is shown; whether the file's text changed is result.Edits
            entry.Edits = result.AllEdits;
            entry.WarningCount = result.Warnings.Count;
            // counted when nothing at all changed too: "no edits" alone does not say a rule found nothing, nor point to it
            entry.IdleRuleCount = result.Stats.Count(RunRecord.IsIdle);

            // Tuned for memory: what a row says is made again after a change of language, so it is kept for good, and what
            // is written waits until every file has run. Each is made by a method of its own, given only what it needs: made
            // here, they would share one closure and keep the file's texts and its whole log (gigabytes with large mods).
            // Keep it that way when tidying.
            Func<string> edits = EditsSaid(result.AllEdits), errors = ErrorsSaid(valueErrors.Count);
            // "Hold back files that fail the safety check" off: written anyway, the row still red with what is wrong
            if (write && !settings.HoldBackFailing && text is not null && (result.ParseError != "" || valueErrors.Count > 0))
            {
                entry.IsError = true;
                Deliver(entry, Made(text), result.ParseError != ""
                    ? Said("Files.Run.ExportedInvalid", "problem", result.ParseError)
                    : Said("Files.Run.ExportedWithErrors", "edits", edits, "errors", errors));
            }
            else if (result.ParseError != "")
            {
                // held back: not written to the export folder
                entry.IsError = true;
                if (write) entry.HeldOutput = text;
                entry.Say(Said(write ? "Files.Run.InvalidNotExported" : "Files.Run.InvalidPreview", "problem", result.ParseError));
            }
            else if (valueErrors.Count > 0)
            {
                // held back too: mod generation would stop on these values, or the game would crash on them
                entry.IsError = true;
                heldForValues.Add(entry);
                if (write) entry.HeldOutput = text;
                entry.Say(write ? Said("Files.Run.ValueErrors.Held", "errors", errors) : Said("Files.Run.ValueErrors.Preview", "edits", edits, "errors", errors));
            }
            else if (!write) entry.Say(Said("Files.Run.Preview", "edits", edits));
            else if (result.Edits == 0 && !everyFile && HoldsEarlierExport(entry))
                Deliver(entry, work.Content.Bytes, () => Texts.Get("Files.Run.Restored"));
            else if (result.Edits == 0 && !everyFile)
            {
                entry.Say(() => Texts.Get("Files.Run.NoChanges"));
                saidUnchanged = entry;
            }
            else if (result.Edits == 0) Deliver(entry, work.Content.Bytes, () => Texts.Get("Files.Run.UnchangedCopyNoChanges"));
            else Deliver(entry, Made(text!), edits);
            if (write) WriteModFilesInTurn(entry, work.ModFiles);
        }
        catch (Exception error)
        {
            // Whatever goes wrong with one file is said on its row, and the run goes on with the next, as in the HTML app.
            entry.Message = Texts.Get("Files.Run.Failed", ("problem", error.Message));
            entry.IsError = true;
        }
        finally
        {
            exportLog?.Result(entry, valueErrorsFound);
        }
    }

    /// <summary>The file run last whose rules changed nothing, so nothing of it is written and its row says that.</summary>
    private FileEntry? saidUnchanged;

    private static Func<string> EditsSaid(int count) => () => Texts.Count("Files.Run.Edits", count, ("count", FileStatus.Count(count)));

    private static Func<string> ErrorsSaid(int count) => () => Texts.Count("Files.Run.ValueErrors.Count", count, ("count", FileStatus.Count(count)));

    private static Func<string> HoldsSaid(int descriptors, int constants, int unnamed) => () => FileStatus.Holds(descriptors, constants, unnamed);

    private static Func<string> Said(string key, string name, string value) => () => Texts.Get(key, (name, value));

    private static Func<string> Said(string key, string name, Func<string> value) => () => Texts.Get(key, (name, value()));

    private static Func<string> Said(string key, string name, Func<string> value, string second, Func<string> its) => () => Texts.Get(key, (name, value()), (second, its()));

    /// <summary>Writes the files the mods carry beside a file, in its turn (<see cref="Write"/>).</summary>
    private void WriteModFilesInTurn(FileEntry entry, IReadOnlyList<FileAndTextRules.CarriedFile> modFiles)
    {
        if (modFiles.Count > 0) Write(entry, () => WriteModFiles(entry, modFiles, null));
    }

    /// <summary>Runs a dictionary's file, and writes it in its turn (<see cref="Write"/>).</summary>
    private void RunNamesFileInTurn(FileEntry entry, FileWork work, bool write)
    {
        string? gameMod = GoesIntoGameModFolder(entry) ? namesFileMod : null;
        if (!write) RunNamesFile(entry, work.Content, write, gameMod, work.Texts);
        else Write(entry, () =>
        {
            RunNamesFile(entry, work.Content, write, gameMod, work.Texts);
            WriteModFiles(entry, work.ModFiles, gameMod);
        });
    }

    /// <summary>How many lines longer a text became: the export's header, put before what the rules made.</summary>
    private static int LinesAdded(string before, string after) => after.AsSpan().Count('\n') - before.AsSpan().Count('\n');

    /// <summary>
    /// A file no mod that is on has rules for: its preset's mod is off on the Mods tab. With every file exported, it is
    /// copied as it is. Otherwise a copy an earlier export edited would stay in the mod, its changes unseen, so the
    /// file as it is goes over it, as when a mod's rules are all switched off (<see cref="HoldsEarlierExport"/>).
    /// </summary>
    /// <param name="content">The file, as it was when the run started.</param>
    private void RunWithModsOff(FileEntry entry, FileContent.Snapshot content, bool write, bool everyFile, string openModName)
    {
        if (DeckNameFiles.Contains(entry.Name)) lock (madeTexts) madeTexts[entry.Name] = content.Text();
        KeepForLoadChecks(entry, content.Text(), changed: false);
        if (write && everyFile) Deliver(entry, content.Bytes, () => Texts.Get("Files.Run.UnchangedCopy"));
        else if (write && HoldsEarlierExport(entry)) Deliver(entry, content.Bytes, () => Texts.Get("Files.Run.Restored"));
        else entry.Say(() => Texts.Get("Files.Run.ModOff", ("mod", openModName)));
    }

    /// <summary>What a file's rules gave: why they can't run (<see cref="MakeAtExport"/>), or their result.</summary>
    /// <param name="Stages">With more than one mod, the text before the first and after each, for the Mod Conflicts window.</param>
    private sealed record RulesRun(string? Cannot, RunResult? Result, LoadSummary? Info, List<string>? Stages, List<int> RuleCounts, long Milliseconds);

    /// <summary>What the export makes for rules is made for one file at a time: the files share what it is made from.</summary>
    private readonly object makingAtExport = new();

    /// <summary>Runs a file's rules: nothing but the run's own copies of them is changed, and nothing is said or written.</summary>
    private RulesRun RunRules(FileEntry entry, FileWork work, bool write)
    {
        List<ModRules> stack = work.Stack;
        Stopwatch clock;
        lock (makingAtExport)
        {
            clock = Stopwatch.StartNew();
            if (MakeAtExport(stack, work.GeneratedInputs, work.OrderInputs) is string cannot) return new RulesRun(cannot, null, null, null, [], clock.ElapsedMilliseconds);
        }
        // with more than one mod, each mod's text is kept for the Mod Conflicts window's panels, and every change is
        // logged so no conflict is missed; Details keeps its usual number of them (ForDetails)
        List<string>? stages = stack.Count > 1 ? [] : null;
        int logLimit = stack.Count > 1 ? int.MaxValue : settings.LogLimit;
        var ruleCounts = new List<int>();
        // the check of the values needs the text a Preview would otherwise leave unkept
        bool checksValues = valueGuide is not null && ChecksValues(entry);
        (RunResult result, LoadSummary info) = RunStack(entry, stack, work.Content.Text(), write || checksValues, logLimit, work.OtherFiles, stages, ruleCounts,
            () => GameFileText(entry));
        return new RulesRun(null, result, info, stages, ruleCounts, clock.ElapsedMilliseconds);
    }

    /// <summary>
    /// Tuned for speed: the rules of a run's files, started ahead of each file's turn: the few files that take longest
    /// first, then those next in line. A file's run changes nothing outside it, so what each gives is the same as in turn;
    /// all that is said, checked and written still goes file by file, in order. Only a few are held at a time, for memory.
    /// Keep it that way when tidying.
    /// </summary>
    private sealed class RunsAhead
    {
        private const int Largest = 3, NextInLine = 2;

        private readonly Dictionary<FileEntry, Task<RulesRun?>> started = [];
        private readonly Queue<FileEntry> waiting;
        private readonly Dictionary<FileEntry, FileWork> works;
        private readonly Func<FileEntry, FileWork, RulesRun?> run;
        private readonly HashSet<FileEntry> early;

        /// <param name="run">Runs a file's rules; null when the run was canceled meanwhile.</param>
        public RunsAhead(IEnumerable<FileEntry> list, Dictionary<FileEntry, FileWork> works, Func<FileEntry, FileWork, RulesRun?> run)
        {
            this.works = works;
            this.run = run;
            List<FileEntry> withRules = [.. list.Where(entry => !works[entry].IsNamesFile && works[entry].Stack.Count > 0)];
            // what takes long: large files, many rules, and unit lists the export makes, worked out for a whole file
            long Weight(FileEntry entry) => (entry.Size ?? 0) + 5_000L * works[entry].Stack.Sum(part => part.Rules.Count) + (works[entry].GeneratedInputs is null ? 0 : 5_000_000);
            early = [.. withRules.OrderByDescending(Weight).Take(Largest)];
            foreach (FileEntry entry in early) Start(entry);
            waiting = new(withRules.Where(entry => !early.Contains(entry)));
            StartNext();
        }

        private void Start(FileEntry entry)
        {
            FileWork work = works[entry];
            started[entry] = Task.Run(() => run(entry, work));
        }

        private void StartNext()
        {
            while (waiting.Count > 0 && started.Keys.Count(entry => !early.Contains(entry)) < NextInLine) Start(waiting.Dequeue());
        }

        /// <summary>The run of a file whose turn it is; null for one with no rules. The next one is started.</summary>
        public Task<RulesRun?>? Take(FileEntry entry)
        {
            if (!started.Remove(entry, out Task<RulesRun?>? its)) return null;
            StartNext();
            return its;
        }

        /// <summary>Waits for the runs no file took, after Cancel.</summary>
        public async Task LeftOver()
        {
            foreach (Task<RulesRun?> its in started.Values)
                try { await its; }
                catch (Exception) { /* its file was not reached: nothing to say of it */ }
            started.Clear();
        }
    }

    // ---- the variables rule sets share ----

    private SharedVariables? sharedVariables;

    /// <summary>
    /// The variables the rule sets share, for the files on the Files tab and the mods that run, worked out the first
    /// time a file's run asks (<see cref="SharedVariables.Build"/>): with an action that changes one, that runs the
    /// rule sets concerned once more, in the order they run.
    /// </summary>
    private SharedVariables Shared
    {
        get
        {
            if (sharedVariables is not null) return sharedVariables;
            lock (sharedLock) return sharedVariables ??= BuildShared();
        }
    }

    private readonly object sharedLock = new();

    private SharedVariables BuildShared()
    {
        List<FileEntry> listed = [.. model.Entries.Where(entry => entry.Source is not null && !TutorialSample.Is(entry)
            && entry.Name.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase))];
        bool byName = RuleSetsApplyByName;
        return SharedVariables.Build(ModStack.Running, [.. listed.Select(entry => new SharedVariables.SharedFile(entry, () => FileContent.Text(entry)))],
            (file, mod) => file.Key is FileEntry entry && entry.Game == mod.Game ? RuleSetFiles.For(entry.Name, entry.Folder, mod.PresetsInOrder(), byName) : [],
            (mod, ruleSet, file, text, shared) =>
            {
                var engine = new NdfEngine();
                engine.LoadForRun(text);
                return engine.Run(RuleLoading.LoadForEngine(ruleSet.Rules.DeepClone()), new RunOptions
                {
                    WantText = true,
                    LogLimit = 0,
                    OtherFiles = OtherFilesFor(ruleSet.Rules, listed.Where(each => each.Game == mod.Game)),
                    KeepSourceComments = settings.KeepSourceComments,
                    CheckOutput = false,
                    ModName = mod.Name,
                    DecimalPlaces = settings.DecimalPlaces,
                    Segments = [new RuleSegment(0, shared)],
                });
            });
    }

    /// <summary>
    /// Why nothing can run: two variables of one name where both can be seen (<see cref="SharedVariables.Clashes"/>),
    /// with where each is, so one can be renamed. Null when the names are all apart.
    /// </summary>
    internal static string? VariableClashOf(SharedVariables shared)
    {
        if (shared.Clashes.Count == 0) return null;
        SharedVariables.Clash clash = shared.Clashes[0];
        static string Where(SharedVariables.Definition variable) => Texts.Get("Files.Run.Variables.Where", ("mod", variable.Mod.Name), ("ruleSet", variable.RuleSet.Name));
        return Texts.Get("Files.Run.Variables.Clash", ("name", clash.First.Name), ("first", Where(clash.First)), ("second", Where(clash.Second)));
    }

    /// <summary>Where each rule set begins among a mod's rules for a file, with the shared variables it starts with (<see cref="RunOptions.Segments"/>).</summary>
    private List<RuleSegment> SegmentsOf(ModRules part, FileEntry entry)
    {
        SharedVariables shared = Shared;
        var segments = new List<RuleSegment>();
        // the mod's Armory changes, before its rule sets or after them
        if (part.ArmoryRules > 0 && part.ArmoryFirst) segments.Add(new RuleSegment(0, shared.At(part.Mod, null, entry)));
        int first = part.RuleSetsStart;
        foreach (ModPreset ruleSet in part.RuleSets)
        {
            segments.Add(new RuleSegment(first, shared.At(part.Mod, ruleSet, entry)));
            first += ruleSet.Rules.Count;
        }
        if (part.ArmoryRules > 0 && !part.ArmoryFirst) segments.Add(new RuleSegment(part.ArmoryStart, shared.At(part.Mod, null, entry)));
        return segments;
    }

    // ---- running the mods one after the other ----

    /// <summary>The Export log of the run going on, when the setting is on; null otherwise.</summary>
    private ExportLog? exportLog;

    /// <summary>What each file run found of mods changing the same values, by the file's key, given to the Mods tab when the run ends.</summary>
    private readonly Dictionary<string, List<ConflictedValue>> conflictsFound = new(StringComparer.Ordinal);

    /// <summary>
    /// Runs each mod's rules on a file, one mod after the other, each on what the one before gave (<see cref="StackFor"/>).
    /// A mod's own name goes into the comments its rules write. With one mod it is one run, as before mods could run
    /// together. Stops at a mod whose rules give a file that does not read back. The results are put together: every
    /// rule's counts and edits, in the order they ran, and the last text. Info counts what the file held before the first
    /// mod (its lists of names and the like are left empty: no caller shows them, and going through a large file for
    /// them took a good part of reading it).
    /// </summary>
    /// <param name="stages">
    /// When given, filled with the text before the first mod and after each mod that ran, for the Mod Conflicts window;
    /// the last mod then makes its text even for a Preview.
    /// </param>
    /// <param name="ruleCounts">When given, filled with how many rules the engine ran for each mod that ran, in order.</param>
    /// <param name="gameOriginal">The game's own version of the file, for a Clone whose source an earlier mod removed; null for none.</param>
    /// <param name="entry">The file, for each rule set to begin with its own variables and the shared ones (<see cref="SegmentsOf"/>).</param>
    private (RunResult Result, LoadSummary Info) RunStack(FileEntry entry, List<ModRules> stack, string text, bool wantText, int logLimit, Dictionary<string, string> otherFiles,
        List<string>? stages = null, List<int>? ruleCounts = null, Func<string?>? gameOriginal = null)
    {
        LoadSummary? info = null;
        var results = new List<RunResult>();
        stages?.Add(text);
        for (int at = 0; at < stack.Count; at++)
        {
            ModRules part = stack[at];
            var engine = new NdfEngine();
            LoadSummary loaded = engine.LoadForRun(text);
            info ??= loaded;
            List<Rule?> rules = RuleLoading.LoadForEngine(part.Rules);
            ruleCounts?.Add(rules.Count);
            RunResult result = engine.Run(rules, new RunOptions
            {
                // a mod before the last needs its text, for the next mod to run on
                WantText = wantText || at < stack.Count - 1 || stages is not null,
                LogLimit = logLimit,
                OtherFiles = otherFiles,
                KeepSourceComments = settings.KeepSourceComments,
                CheckOutput = true,
                ModName = ExportFinishing.ModNameForComments(part.Mod.Name, WatermarkOf(part.Mod)),
                DecimalPlaces = settings.DecimalPlaces,
                GameOriginal = gameOriginal,
                Segments = SegmentsOf(part, entry),
                TraceSteps = exportLog is not null && ruleCounts is not null,
            });
            results.Add(result);
            if (result.ParseError != "" || result.Text is null) break;
            text = result.Text;
            stages?.Add(text);
        }
        return (Together(results), info!);
    }

    /// <summary>Where the rules of a file's run come from, in the order they run (<see cref="StackFor"/>): each mod's Armory rules, then its rule sets'.</summary>
    private static List<RuleSource> SourcesOf(List<ModRules> stack)
    {
        var sources = new List<RuleSource>();
        int first = 0;
        foreach (ModRules part in stack)
        {
            if (part.ArmoryRules > 0 && part.ArmoryFirst) sources.Add(new RuleSource(part.Mod.Name, null, first, part.ArmoryRules));
            int at = first + part.RuleSetsStart;
            foreach (ModPreset ruleSet in part.RuleSets)
            {
                sources.Add(new RuleSource(part.Mod.Name, ruleSet.Name, at, ruleSet.Rules.Count));
                at += ruleSet.Rules.Count;
            }
            if (part.ArmoryRules > 0 && !part.ArmoryFirst) sources.Add(new RuleSource(part.Mod.Name, null, first + part.ArmoryStart, part.ArmoryRules));
            first += part.Rules.Count;
        }
        return sources;
    }

    /// <summary>Several runs as one result: their rules' counts, edits and warnings in order, and the last run's text and error.</summary>
    private static RunResult Together(List<RunResult> results)
    {
        if (results.Count == 1) return results[0];
        return new RunResult
        {
            Text = results[^1].Text,
            ParseError = results[^1].ParseError,
            Stats = [.. results.SelectMany(result => result.Stats)],
            Logs = [.. results.SelectMany(result => result.Logs)],
            Warnings = [.. results.SelectMany(result => result.Warnings)],
            Steps = results.All(result => result.Steps is not null) ? [.. results.SelectMany(result => result.Steps!)] : null,
            RuleNotes = results.All(result => result.RuleNotes is not null) ? [.. results.SelectMany(result => result.RuleNotes!)] : null,
        };
    }

    /// <summary>
    /// The mod a file's export header names, with its watermark: the open mod when it ran on the file, otherwise the
    /// last mod that did.
    /// </summary>
    private static Mod HeaderModOf(List<ModRules> stack) =>
        stack.FirstOrDefault(part => ReferenceEquals(part.Mod, AppData.Current.OpenMod))?.Mod ?? stack[^1].Mod;

    /// <summary>
    /// The values more than one mod changed in a file, from each rule's edit log (with more than one mod, every change is
    /// logged), each with the lines around it before the first mod and after each mod (<paramref name="stages"/>). The
    /// rules' logs follow the mods' order, as they ran.
    /// </summary>
    /// <param name="ruleCounts">
    /// How many rules the engine ran for each mod that ran (<see cref="RunStack"/>), which splits the logs between the
    /// mods: kept from the run, as loading the rules again only to count them took most of this for a large file. Tuned
    /// for speed: Keep it that way when tidying.
    /// </param>
    private static List<ConflictedValue> ConflictsIn(string fileName, List<ModRules> stack, RunResult result, List<string> stages, List<int> ruleCounts)
    {
        if (stack.Count < 2) return [];
        var runs = new List<(string Mod, IEnumerable<(string Rule, int RuleIndex, EditLogEntry Entry)> Logged)>();
        var stageOf = new Dictionary<string, int>(StringComparer.Ordinal);
        int rule = 0;
        for (int at = 0; at < stack.Count; at++)
        {
            ModRules part = stack[at];
            // a mod after one whose rules gave a file that does not read back did not run, and has no logs
            int ran = at < ruleCounts.Count ? ruleCounts[at] : 0;
            int first = rule, count = Math.Min(ran, result.Logs.Count - rule);
            var logged = new List<(string, int, EditLogEntry)>();
            for (int i = 0; i < count; i++)
                foreach (EditLogEntry entry in result.Logs[first + i]) logged.Add((result.Stats[first + i].Name, i, entry));
            runs.Add((part.Mod.Name, logged));
            stageOf[part.Mod.Name] = at + 1;
            rule += count;
        }
        List<ConflictedValue> found = ModConflictFinder.Find(fileName, runs);
        if (found.Count == 0 || stages.Count == 0) return found;
        // each text is read for its lines only when the file has conflicts, and once for all of them
        var texts = new ValueTexts?[stages.Count];
        ValueTexts TextAt(int stage) => texts[stage] ??= new ValueTexts(stages[stage]);
        ValueText? Lines(int stage, ConflictedValue value) => stage < stages.Count ? TextAt(stage).Find(value.Descriptor, value.Property) : null;
        return [.. found.Select(value => value with
        {
            GameText = value.IsNameClash ? null : Lines(0, value),
            // a mod refused a name it wanted shows its refusal, not the other mod's descriptor
            Changes = [.. value.Changes.Select(change => change with
            {
                Text = value.IsNameClash && !ReferenceEquals(change, value.Kept) ? null : Lines(stageOf[change.Mod], value),
            })],
        })];
    }

    /// <summary>
    /// A dictionary file such as UNITS.csv, with the texts of the Text rules and of the Armory presets (division names,
    /// a new division's summary and history...): a new one is written into the export folder, as an exported .ndf file
    /// is; the one on the Files tab is left as it is.
    /// </summary>
    /// <param name="gameMod">The WARNO mod it is for, by its folder name: it goes into Localisation\&lt;that name&gt;; null keeps its folders.</param>
    /// <param name="dictionaryTexts">The texts it is given (<see cref="DictionaryTextsFor"/>).</param>
    /// <param name="content">The file, as it was when the run started.</param>
    private void RunNamesFile(FileEntry entry, FileContent.Snapshot content, bool write, string? gameMod, IReadOnlyList<DictionaryText> dictionaryTexts)
    {
        byte[] source = content.Bytes();
        // two dictionaries of one name from different Localisation folders both go into the mod's own folder: the
        // later one is joined to what the earlier one wrote there, so neither's texts are lost
        string? target = write && gameMod is not null && entry.ExportFolder is not null ? Path.GetFullPath(ExportPathOf(entry, gameMod)) : null;
        string baseText = content.Text();
        lock (dictionariesWritten)
            if (target is not null && dictionariesWritten.TryGetValue(target, out string? earlier)) baseText = JoinDictionaries(earlier, baseText);
        (string text, int count) = DivisionExtras.WithTexts(baseText, dictionaryTexts, entry.Game);
        string Written() => Texts.Count("Files.Run.DivisionTexts", count, ("count", FileStatus.Count(count)));
        if (!write)
        {
            entry.Say(() => Texts.Get("Files.Run.Preview", ("edits", Written())));
            return;
        }
        // the file's own byte order mark is kept, or left out when it had none
        bool hasMark = source.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]);
        byte[] mark = hasMark ? [0xEF, 0xBB, 0xBF] : [];
        Deliver(entry, [.. mark, .. System.Text.Encoding.UTF8.GetBytes(text)], () => gameMod is null ? Written() : Texts.Get("Files.Run.NamesInto", ("texts", Written()), ("mod", gameMod)), gameMod);
        if (target is not null && entry.Done) lock (dictionariesWritten) dictionariesWritten[target] = text;
    }

    /// <summary>The dictionary files this export wrote into a mod's Localisation folder, by their full path, with their text.</summary>
    private readonly Dictionary<string, string> dictionariesWritten = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Two dictionary files as one: the first's lines, then the second's, a token in both taking the second's text. The
    /// first's heading line is kept and the second's left out; the first's line endings are kept.
    /// </summary>
    public static string JoinDictionaries(string first, string second)
    {
        static string TokenOf(string line) => line.Split(';')[0].Trim().Trim('"');
        string lineBreak = first.Contains("\r\n", StringComparison.Ordinal) || !first.Contains('\n') ? "\r\n" : "\n";
        List<string> firstLines = [.. first.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line != "")];
        List<string> secondLines = [.. second.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line != "" && TokenOf(line) != "TOKEN")];
        HashSet<string> later = [.. secondLines.Select(TokenOf)];
        firstLines.RemoveAll(line => TokenOf(line) != "TOKEN" && later.Contains(TokenOf(line)));
        return string.Join(lineBreak, [.. firstLines, .. secondLines]) + lineBreak;
    }

    /// <summary>
    /// What a file's preset would export now (the File Editor's "Show export"): the rules run on the given text, with
    /// the header lines added when they edit something. Nothing is written, and the file's row is left as it is.
    /// </summary>
    /// <param name="entry">The file, which has a preset, or rules of the Armory presets.</param>
    /// <param name="text">The text to run the rules on: the file's, or the edits typed in the editor.</param>
    /// <returns>What the engine gave back, and the text it would export.</returns>
    public (RunResult Result, string Text) WouldExport(FileEntry entry, string text)
    {
        List<ModRules> stack = StackFor(entry);
        if (stack.Count == 0) return (new RunResult { Text = text, Stats = [], Logs = [], Warnings = [] }, text);
        List<GeneratedListsMaker.Input>? generated = HasGeneratedRules(stack)
            ? GeneratedListsMaker.InputsFrom(model.Entries, entry.Game) ?? []
            : null;
        if (MakeAtExport(stack, generated, OrderInputsFor(stack, model.Entries)) is string cannot)
            return (new RunResult { Text = text, ParseError = cannot, Stats = [], Logs = [], Warnings = [] }, text);
        if (VariableClashOf(Shared) is string clash)
            return (new RunResult { Text = text, ParseError = clash, Stats = [], Logs = [], Warnings = [] }, text);
        Mod mod = HeaderModOf(stack);
        Watermark? watermark = WatermarkOf(mod);
        (RunResult result, _) = RunStack(entry, stack, text, wantText: true, logLimit: 0, OtherFilesFor(entry, model.Entries));
        string exported = result.Text ?? "";
        if (result.Edits > 0 && result.ParseError == "")
            exported = ExportFinishing.AddHeader(exported, MainView.AppVersion, settings.EditedWithLine, mod.Name, watermark);
        return (result, exported);
    }

    /// <summary>Writes one file's export, now or once the checks have passed (<see cref="Write"/>); what it writes is made or read then.</summary>
    private void Deliver(FileEntry entry, Func<byte[]> content, Func<string> what)
    {
        // the Export log's line for the file is written before the file is
        if (held is not null) entry.Message = Texts.Get("Files.Run.Exported", ("what", what()));
        Write(entry, () =>
        {
            // a file unreadable by now is said on its row, as any other that can't be written
            try { Deliver(entry, content(), what, gameMod: null); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                entry.Message = Texts.Get("Files.Run.Failed", ("problem", error.Message));
                entry.IsError = true;
            }
        });
    }

    /// <summary>
    /// Writes a finished file into its export folder, in the folders it sat in when it was added from a folder.
    /// </summary>
    /// <param name="what">What the status says was written, such as "12 edits" or "unchanged copy", made again after a change of language.</param>
    /// <param name="gameMod">For UNITS.csv, the WARNO mod it is for: it goes into Localisation\&lt;that name&gt;.</param>
    private void Deliver(FileEntry entry, byte[] content, Func<string> what, string? gameMod)
    {
        string exportFolder = entry.ExportFolder!;
        string path = ExportPathOf(entry, gameMod);
        string folder = Path.GetDirectoryName(path)!;
        string shownName = FileListView.FolderName(exportFolder);
        // a file in an archive has no file on disk to overwrite; one sent from the File Editor's "Use in file list" still does
        bool isOnDisk = !entry.Source!.Contains(" > ", StringComparison.Ordinal);
        if (isOnDisk && !OverwriteSource && string.Equals(Path.GetFullPath(path), Path.GetFullPath(entry.Source), StringComparison.OrdinalIgnoreCase))
        {
            entry.Message = Texts.Get("Files.Run.FolderHoldsSource");
            entry.IsError = true;
            return;
        }
        // the folders the file was added with, before UNITS.csv is moved to the mod's Localisation folder on purpose
        if (!IsInside(ExportPathOf(entry), exportFolder))
        {
            entry.Message = Texts.Get("Files.Run.OutsideFolder");
            entry.IsError = true;
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            // "Back up overwritten files": the file this export replaces is kept beside it first
            if (AppData.Current.Settings["backupOverwritten"]?.GetValue<bool>() == true && File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
            WriteWhole(path, content);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            entry.Message = Texts.Get("Files.Run.WriteFailed", ("folder", shownName), ("reason", error.Message));
            entry.IsError = true;
            return;
        }
        if (entry.LastRun is not null) entry.LastRun.Wrote = true;
        entry.Done = true;
        entry.ExportedPath = path;
        // the Export folder column says where: the status says only what happened
        entry.Say(() => Texts.Get("Files.Run.Exported", ("what", what())));
    }

    /// <summary>
    /// Writes a file whole or not at all: into a file beside it first, which then takes its place. A crash, a full disk
    /// or the app being closed half way then never leaves half a file in the mod.
    /// </summary>
    private static void WriteWhole(string path, byte[] content)
    {
        string partial = path + ".easyndf-partial";
        try
        {
            File.WriteAllBytes(partial, content);
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    /// <summary>
    /// Whether a path lies inside a folder, once ".." and the like are worked out. A file's folders come from where it
    /// was added, and must never take an export outside the export folder.
    /// </summary>
    private static bool IsInside(string path, string folder)
    {
        string fullFolder = Path.GetFullPath(folder);
        if (!Path.EndsInDirectorySeparator(fullFolder)) fullFolder += Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(fullFolder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The folder of the export that stands for the source's GameData folder: the GameData folder the file is exported
    /// into; else, when the export folder stands for a folder under GameData (its Generated folder, say, exported to
    /// "…\Generated"), the folder the same steps up from the exported file reach. Null when neither shows it.
    /// </summary>
    public static string? ExportGameDataOf(FileEntry entry) => entry.ExportFolder is null ? null : ExportGameDataOf(entry, entry.ExportFolder);

    /// <summary>As <see cref="ExportGameDataOf(FileEntry)"/>, for the file exported to a folder it does not have yet.</summary>
    private static string? ExportGameDataOf(FileEntry entry, string exportFolder)
    {
        string path = Path.GetFullPath(PathIn(entry, exportFolder));
        if (DivisionExtras.GameDataFolderOf(path) is string found) return found;
        if (InGameData(entry) is not string inside) return null;
        string end = Path.DirectorySeparatorChar + inside;
        return path.EndsWith(end, StringComparison.OrdinalIgnoreCase) ? path[..^end.Length] : null;
    }

    /// <summary>A file's place in its source's GameData folder, such as Generated\Gameplay\Decks\Divisions.ndf; null for one outside a GameData folder, or in an archive.</summary>
    private static string? InGameData(FileEntry entry) =>
        entry.Source is string source && entry.ArchivedContent is null && DivisionExtras.GameDataFolderOf(source) is string gameData
            ? Path.GetRelativePath(gameData, source) : null;

    /// <summary>The folder a file was added from, in its source's GameData folder: "Generated" for one added with the Generated folder, "" for GameData itself; null when unknown.</summary>
    public static string? AddedFromInGameData(FileEntry entry)
    {
        if (InGameData(entry) is not string inside) return null;
        string[] steps = inside.Split(Path.DirectorySeparatorChar);
        int own = (entry.Folder == "" ? 0 : entry.Folder.Split('/').Length) + 1;
        return steps.Length < own ? null : string.Join(Path.DirectorySeparatorChar, steps[..^own]);
    }

    /// <summary>Where a file is exported: its export folder, in the folders it sat in when it was added from a folder.</summary>
    /// <param name="gameMod">For UNITS.csv, the WARNO mod it is for: it goes into Localisation\&lt;that name&gt;.</param>
    internal static string ExportPathOf(FileEntry entry, string? gameMod = null)
    {
        string path = PathIn(entry, entry.ExportFolder!);
        return gameMod is null ? path : DivisionExtras.NamesFilePathFor(path, gameMod);
    }

    /// <summary>
    /// Where Run export will write each file, for the Export window, without changing any: the folder chosen for those
    /// that take it (every file when it asks each time, else those with none), in their GameData's own folders as the
    /// run puts them; the others where their own folder says. Null for a file with no folder yet.
    /// </summary>
    /// <param name="keepStructure">"Keep folder structure", as the window has it now.</param>
    internal static List<(FileEntry Entry, string? Path)> PlannedPaths(IReadOnlyList<FileEntry> list, string? chosen, bool asksEachTime, bool keepStructure)
    {
        var folders = list.ToDictionary(entry => entry, entry => asksEachTime ? null : entry.ExportFolder);
        List<FileEntry> without = [.. list.Where(entry => folders[entry] is null)];
        if (chosen is not null && without.Count > 0 && !keepStructure)
            foreach (FileEntry entry in without) folders[entry] = chosen;
        else if (chosen is not null && without.Count > 0)
        {
            foreach (FileEntry entry in without) folders[entry] = chosen;
            // as Run: files added from other folders of the same GameData each go into their own folder beside the others
            string? gameData = null;
            try { gameData = without.Select(entry => ExportGameDataOf(entry, chosen)).FirstOrDefault(found => found is not null); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { }
            if (gameData is not null)
                foreach (FileEntry entry in without)
                    if (AddedFromInGameData(entry) is string added) folders[entry] = Path.Combine(gameData, added);
        }
        return [.. list.Select(entry => (entry, folders[entry] is string folder ? PathIn(entry, folder, keepStructure) : null))];
    }

    /// <summary>
    /// The files the File rules of the files exported write, as the run writes them (<see cref="WriteModFiles"/>): into
    /// the mod folder holding the GameData each file goes into, a WARNO dictionary in the mod's own Localisation folder,
    /// each place once. For the Export window, before the run.
    /// </summary>
    /// <param name="planned">Each file exported, with where it goes.</param>
    /// <param name="known">Each file's carried files worked out before, kept between calls (they don't depend on the folder).</param>
    internal static List<(string Path, string StoredName)> PlannedModFiles(IEnumerable<(FileEntry Entry, string? Path)> planned, Dictionary<FileEntry, List<FileAndTextRules.CarriedFile>> known)
    {
        var places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((FileEntry entry, string? path) in planned)
        {
            if (path is null || FileAndTextRules.ModFolderOf(path) is not string modFolder) continue;
            if (!known.TryGetValue(entry, out List<FileAndTextRules.CarriedFile>? files))
            {
                List<ModRules> stack = StackFor(entry);
                known[entry] = files = FileAndTextRules.FilesOf(
                    FileAndTextRules.EachInItsOwnRuleSet(stack.SelectMany(part => part.RuleSets.Select(ruleSet => ruleSet.Rules))));
            }
            foreach (FileAndTextRules.CarriedFile carried in files)
            {
                FileAndTextRules.CarriedFile file = entry.Game == Data.Game.GameTitle.Warno ? InTheModsLocalisation(carried, Path.GetFileName(modFolder)) : carried;
                string place = Path.Combine([modFolder, .. file.Destination.Split('/', '\\')]);
                places.TryAdd(place, file.StoredName);
            }
        }
        return [.. places.Select(place => (place.Key, place.Value))];
    }

    /// <summary>
    /// The folder a .zip's paths start from, for files exported to a folder: the folder holding the mod when it is in
    /// a mod's GameData (the .zip then holds the mod's folder, with the File rules' files), else that folder itself.
    /// </summary>
    internal static string ZipRootFor(string chosen) =>
        FileAndTextRules.ModFolderOf(Path.Combine(chosen, "file")) is string modFolder && Path.GetDirectoryName(modFolder) is string above ? above : chosen;

    /// <summary>
    /// A file's place in an export folder, in the folders it sat in when it was added from a folder; straight in it
    /// when "Keep folder structure" is off.
    /// </summary>
    /// <param name="keepStructure">"Keep folder structure"; null for the setting.</param>
    private static string PathIn(FileEntry entry, string exportFolder, bool? keepStructure = null)
    {
        bool keep = keepStructure ?? AppData.Current.Settings["keepFolderStructure"]?.GetValue<bool>() != false;
        string folder = entry.Folder == "" || !keep ? exportFolder : Path.Combine([exportFolder, .. entry.Folder.Split('/')]);
        return Path.Combine(folder, entry.Name);
    }

    /// <summary>
    /// Whether the export folder holds a copy of the file that an earlier export edited (it starts with the "Edited with
    /// EasyNDF" line), when its rules now change nothing, as when they are all switched off. That copy would stay in
    /// the mod, its changes unseen: the export writes the file as it is over it instead. A copy without the line, or
    /// one the user wrote, is left alone.
    /// </summary>
    private static bool HoldsEarlierExport(FileEntry entry)
    {
        if (entry.ExportFolder is null) return false;
        string path = ExportPathOf(entry);
        if (!File.Exists(path)) return false;
        try
        {
            using var reader = new StreamReader(path);
            char[] start = new char[1000];
            int read = reader.ReadBlock(start, 0, start.Length);
            return ExportStamp.Of(new string(start, 0, read)) is not null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The other listed files the Lookup rules run on a file read, by the name the rule gives (the HTML app's <c>jobByRef</c>):
    /// a file of the same game whose folder and name are that name, or end with it.
    /// </summary>
    internal static Dictionary<string, string> OtherFilesFor(FileEntry entry, IEnumerable<FileEntry> entries) =>
        OtherFilesFor(RulesToRun(entry), entries.Where(each => each.Game == entry.Game));

    /// <summary>The other listed files these rules' Lookup rules read, by the name each rule gives.</summary>
    internal static Dictionary<string, string> OtherFilesFor(IEnumerable<JsonNode?> rules, IEnumerable<FileEntry> entries)
    {
        var found = new Dictionary<string, string>();
        List<FileEntry>? loaded = null;
        foreach (JsonNode? rule in rules)
        {
            if ((string?)rule?["Kind"] != "Lookup" || rule["Enabled"]?.GetValue<bool>() == false || rule["Params"] is not JsonObject parameters) continue;
            string key = ((string?)parameters["SourceFile"] ?? "").Trim().ToLowerInvariant();
            if (key == "" || found.ContainsKey(key)) continue;
            loaded ??= entries.Where(e => e.Source is not null).ToList();
            FileEntry? source = loaded.FirstOrDefault(e => e.Key == key) ?? loaded.FirstOrDefault(e => e.Key.EndsWith("/" + key, StringComparison.Ordinal));
            if (source is null) continue;
            try { found[key] = FileContent.Text(source); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    /// <summary>
    /// A run's result as a file's Details shows it: its counts, edits, warnings and any error, without the exported
    /// text, which is saved or held already and would otherwise stay in memory for every file run.
    /// </summary>
    /// <param name="logLimit">How many edits Details lists for each rule: a run with every change logged, for the conflicts, is cut back to it.</param>
    private static RunResult ForDetails(RunResult result, int logLimit) =>
        new()
        {
            Stats = result.Stats, Warnings = result.Warnings, ParseError = result.ParseError,
            Logs = [.. result.Logs.Select(log => log.Count > logLimit ? log.GetRange(0, logLimit) : log)],
        };

    /// <summary>A mod's watermark as the engine takes it, or null when it has none.</summary>
    private static Watermark? WatermarkOf(Mod? mod) =>
        mod?.Watermark is ModWatermark mark ? new Watermark(mark.On, mark.Author, mark.Version, mark.Game) : null;
}
