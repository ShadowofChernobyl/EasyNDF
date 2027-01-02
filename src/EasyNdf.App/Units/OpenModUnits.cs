using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.App.Units;

/// <summary>The units as the open mod makes them, and how they differ from the game's.</summary>
/// <param name="Catalog">The units, read from the files as the mod's rules make them.</param>
/// <param name="Changes">What differs from the game's units, and which rules changed it.</param>
public sealed record ModUnits(UnitCatalog Catalog, UnitChanges Changes)
{
    /// <summary>What differs from the game's weapons, and which rules changed it.</summary>
    public WeaponChanges WeaponChanges { get; init; } = WeaponChanges.None;

    /// <summary>
    /// The files on the Files tab with the open mod's rules whose changes are not shown: with a game mod as the
    /// source, files that are not that mod's own copies (see <see cref="OpenModUnits"/>).
    /// </summary>
    public IReadOnlyList<string> FilesNotShown { get; init; } = [];

    /// <summary>The mods whose rules changed the specialties the game describes (UnitSpecialties.ndf), in the order they ran; none when none did.</summary>
    public IReadOnlyList<string> SpecialtyMods { get; init; } = [];

    /// <summary>The mods whose rules changed the weapon traits the game describes (WeaponTraits.ndf), in the order they ran; none when none did.</summary>
    public IReadOnlyList<string> TraitMods { get; init; } = [];

    /// <summary>The mods whose rules changed the effects of the game's abilities (EffetsSurUnite.ndf), by pack of effects, in the order they ran.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> EffectMods { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// The units files the open mod's Armory changes were run on as rules, before its rules kept by hand, as export
    /// runs them (<see cref="OpenModUnits.RunsArmoryRules"/>): its units there are as the game gets them, so the
    /// Armory does not make its changes to them again.
    /// </summary>
    public IReadOnlySet<string> RunWithArmoryRules { get; init; } = new HashSet<string>();

    /// <summary>
    /// The units the open mod changes in those files (<see cref="RunWithArmoryRules"/>) as the rules that run before its Armory
    /// changes make them: what another change to them is measured against. None where its changes are laid over the units read.
    /// </summary>
    public IReadOnlyDictionary<string, Unit> BeforeArmory { get; init; } = new Dictionary<string, Unit>();

    /// <summary>The game's divisions as one the open mod makes from each starts out (<see cref="DivisionCopies"/>); null for as the game has them, as no rule for every division runs after the mod's.</summary>
    public IReadOnlyList<Division>? DivisionCopies { get; init; }
}

/// <summary>
/// The Armory shows the open mod's values: the open mod's rules are run on the files on the Files tab that the units
/// are read from (each with the preset it has there, as Preview runs them), the units are read again from what the
/// rules give, and compared with the game's. Only files on the Files tab are run; nothing is written.
/// </summary>
/// <remarks>
/// With a game mod as the source, a file the game mod has its own copy of is run only when the Files tab's copy is
/// that one: the Files tab's copy of another (vanilla WARNO's, say) would hide the game mod's units. Such files are
/// listed, so the Armory can say their changes are not shown.
/// </remarks>
public static class OpenModUnits
{
    /// <summary>One file to run: the file, and each mod's rules for it as the engine takes them, in the order they run.</summary>
    private sealed record FileToRun(FileEntry Entry, List<ModRun> Mods, Dictionary<string, string> OtherFiles)
    {
        public ArmoryStart? Armory { get; init; }
    }

    /// <summary>Where in a file's runs the open mod's own Armory changes start: which of the mods it is, and which of its rules is the first of them.</summary>
    private readonly record struct ArmoryStart(int Mod, int Rule);

    /// <summary>One mod's rules for a file, as the engine takes them.</summary>
    private sealed record ModRun(string ModName, List<Rule?> Rules);

    /// <summary>One file to run, as taken down on the screen's thread: each mod's rules for it are copies of the mod's own.</summary>
    private sealed record FileTaken(FileEntry Entry, List<(string ModName, JsonArray Rules)> Mods, Dictionary<string, string> OtherFiles)
    {
        /// <summary>Null where the Armory makes those changes itself.</summary>
        public ArmoryStart? Armory { get; init; }
    }

    /// <summary>
    /// The files to run, read on the screen's thread (the rules may change while the run goes on): those on the
    /// Files tab that are on, loaded, have one of the open mod's presets, and are files the units are read from.
    /// </summary>
    /// <remarks>
    /// Tuned for speed, as this holds the window each time the mods' values are read: each file's rules are found once
    /// (<see cref="WithRules"/>), and the other files its Lookup rules read are found from those rules
    /// (<see cref="OtherFilesFor"/>) rather than from a fresh copy of every rule. Only the copying is done here: making
    /// the copies into the engine's rules, and the generated divisions' lists, took most of a second and is done in the
    /// background (<see cref="ReadyToRun"/>). Keep it that way when tidying.
    /// </remarks>
    private static List<FileTaken> FilesToRun(IReadOnlyList<FileEntry> entries, Mod openMod, UnitSource source, List<string> notShown)
    {
        var files = new List<FileTaken>();
        foreach ((FileEntry entry, List<(Mod Mod, List<JsonNode> Rules)> parts) in WithRules(entries, openMod, source.Game))
        {
            if (!IsStandIn(entry) && !IsTheSourcesCopy(entry, source))
            {
                notShown.Add(entry.Name);
                continue;
            }
            List<(string, JsonArray)> mods = [.. parts.Select(part => (part.Mod.Name, new JsonArray([.. part.Rules.Select(rule => rule.DeepClone())])))];
            int open = parts.FindIndex(part => ReferenceEquals(part.Mod, openMod));
            files.Add(new FileTaken(entry, mods, OtherFilesFor(entry, parts, entries))
            {
                Armory = open < 0 || !RunsArmoryRules(entry, openMod) ? null
                    : new ArmoryStart(open, openMod.ArmoryFirst ? 0 : FileRunner.RuleSetsFor(entry, openMod).SelectMany(ruleSet => ruleSet.Rules).OfType<JsonNode>().Count()),
            });
        }
        return files;
    }

    /// <summary>
    /// The files divisions are read from that rules kept by hand change after the open mod's Armory has added its divisions,
    /// with those rules: of its own rule sets (with the Armory first), and of the mods after it. A rule among them for
    /// every division changes those too (<see cref="DivisionCopies"/>). None for most mods: the Armory's own rules each
    /// name their division. Read on the screen's thread, as <see cref="FilesToRun"/>.
    /// </summary>
    private static List<FileTaken> FilesForCopies(IReadOnlyList<FileEntry> entries, Mod openMod, UnitSource source)
    {
        var files = new List<FileTaken>();
        List<Mod> running = [.. ModStack.RunningFor(source.Game)];
        int open = running.IndexOf(openMod);
        if (open < 0) return files;
        foreach ((FileEntry entry, List<(Mod Mod, List<JsonNode> Rules)> parts) in WithRules(entries, openMod, source.Game))
        {
            if (!DivisionCopies.Files.Contains(entry.Name, StringComparer.OrdinalIgnoreCase) || (!IsStandIn(entry) && !IsTheSourcesCopy(entry, source))) continue;
            List<(Mod Mod, List<JsonNode> Rules)> after = [.. parts
                .Where(part => running.IndexOf(part.Mod) is int at && (at > open || (at == open && openMod.ArmoryFirst)))
                .Select(part => (part.Mod, part.Rules.Where(rule => !DivisionChangeRules.IsFromArmory(rule)).ToList()))
                .Where(part => part.Item2.Any(rule => (string?)rule["Kind"] != "Group"))];
            if (after.Count == 0) continue;
            files.Add(new FileTaken(entry, [.. after.Select(part => (part.Mod.Name, new JsonArray([.. part.Rules.Select(rule => rule.DeepClone())])))], OtherFilesFor(entry, after, entries)));
        }
        return files;
    }

    /// <summary>The game's divisions as one made from each starts out, from the rules of <see cref="FilesForCopies"/>; null when they change nothing. In the background.</summary>
    private static IReadOnlyList<Division>? RunForCopies(LoadedUnits loaded, List<FileToRun> files, RunSettings settings)
    {
        if (files.Count == 0) return null;
        var names = new DivisionCopies(loaded.Catalog.Divisions);
        Dictionary<FileEntry, ChangedFile> standIns = StandInTexts(loaded.Source, files);
        var changed = new List<ChangedFile>();
        foreach (FileToRun file in files)
        {
            ChangedFile? standIn = standIns.GetValueOrDefault(file.Entry);
            if (IsStandIn(file.Entry) && standIn is null) continue;
            string given;
            try { given = standIn?.Text ?? FileContent.Text(file.Entry); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            (string? text, List<RuleEdit> edits, _) = RunMods(file, names.Renamed(given), settings);
            if (text is not null && edits.Count > 0) changed.Add(new ChangedFile(standIn?.Path ?? Path.Combine(file.Entry.Folder, file.Entry.Name), names.NamedBack(text)));
        }
        return changed.Count == 0 ? null : DivisionCopies.Read(loaded, changed);
    }

    /// <summary>The files taken down, with each mod's rules as the engine takes them. In the background: the rules are copies nothing else has.</summary>
    /// <param name="files">The files, with their rules.</param>
    /// <param name="game">The units as the source has them: another mod's generated divisions are made from them.</param>
    private static List<FileToRun> ReadyToRun(List<FileTaken> files, UnitCatalog game)
    {
        DivisionRosters? rosters = null;
        // the lists are made one after the other, as they share the units they are made from
        List<FileTaken> filled = [.. files.Select(file => file with { Mods = [.. file.Mods.Select(mod => (mod.ModName, WithGeneratedLists(mod.Rules, game, ref rosters)))] })];
        var ready = new FileToRun[filled.Count];
        OwnThreads.For(filled.Count, at => ready[at] = new FileToRun(filled[at].Entry,
            [.. filled[at].Mods.Select(mod => new ModRun(mod.ModName, RuleLoading.LoadForEngine(mod.Rules)))], filled[at].OtherFiles) { Armory = filled[at].Armory }, FilesAtOnce);
        return [.. ready];
    }

    /// <summary>
    /// The other listed files the Lookup rules run on a file read (<see cref="FileRunner.OtherFilesFor(FileEntry, IEnumerable{FileEntry})"/>),
    /// found from the rules the Armory runs on it. Those are an export's rules for the file without the open mod's
    /// locked ones, which are not run, so every file a rule run here looks up is found as an export finds it.
    /// </summary>
    private static Dictionary<string, string> OtherFilesFor(FileEntry entry, List<(Mod Mod, List<JsonNode> Rules)> parts, IReadOnlyList<FileEntry> entries) =>
        FileRunner.OtherFilesFor(parts.SelectMany(part => part.Rules), entries.Where(each => each.Game == entry.Game));

    /// <summary>
    /// A mod's rules for a file, copies changed in place, with its generated divisions' unit lists made (another mod's:
    /// the open mod's are shown by the Armory itself), from the source's units, as the export makes them from the files.
    /// </summary>
    private static JsonArray WithGeneratedLists(JsonArray copies, UnitCatalog game, ref DivisionRosters? rosters)
    {
        if (!GeneratedUnitLists.AnyIn(copies) && !GeneratedBattlegroups.AnyIn(copies)) return copies;
        rosters ??= new DivisionRosters(game.Units, game.Divisions, game.BattlegroupCards);
        GeneratedUnitLists.Fill(copies, GeneratedUnitLists.UnitsOf(copies, rosters));
        GeneratedBattlegroups.Fill(copies, GeneratedBattlegroups.CardsOf(copies, rosters), rosters.PacksInFile);
        return copies;
    }

    /// <summary>
    /// The Files tab's files of the source's game that are on, loaded, units are read from, and have rules of a mod
    /// that is on, each with those rules (<see cref="PartsFor"/>). Another game's files are left out: their mods are
    /// not for the source's units.
    /// </summary>
    private static IEnumerable<(FileEntry Entry, List<(Mod Mod, List<JsonNode> Rules)> Parts)> WithRules(IReadOnlyList<FileEntry> entries, Mod openMod, GameTitle game)
    {
        foreach (FileEntry entry in entries)
        {
            if (!entry.On || entry.Source is null || entry.Game != game || !UnitReader.FilesWithValues.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)) continue;
            List<(Mod Mod, List<JsonNode> Rules)> parts = PartsFor(entry, openMod);
            if (parts.Count > 0) yield return (entry, parts);
        }
        foreach (FileEntry standIn in StandInsFor(entries, game))
        {
            List<(Mod Mod, List<JsonNode> Rules)> parts = PartsFor(standIn, openMod);
            if (parts.Count > 0) yield return (standIn, parts);
        }
    }

    /// <summary>What a stand-in has for its place on the disk: it has none, its text is the source's own.</summary>
    private const string StandInSource = "(the source's own file)";

    /// <summary>Whether a file to run stands in for one the Files tab does not list (<see cref="StandInsFor"/>).</summary>
    private static bool IsStandIn(FileEntry entry) => ReferenceEquals(entry.Source, StandInSource);

    /// <summary>
    /// A stand-in for each file the units are read from that the Files tab does not list for the game, so the mods
    /// that are on run on it all the same: every mod that is on shows in the Armory, whatever the Files tab lists.
    /// Its text is the source's own file, read as the rules are run (<see cref="StandInTexts"/>); one the source does
    /// not have (the units file under its other name) is left out then. A file that is listed, even off, is the
    /// user's to run or not, and gets no stand-in. No folder is given, so rule sets apply to it by its name.
    /// </summary>
    private static IEnumerable<FileEntry> StandInsFor(IReadOnlyList<FileEntry> entries, GameTitle game)
    {
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FileEntry entry in entries)
            if (entry.Game == game) listed.Add(entry.Name);
        foreach (string name in UnitReader.FilesWithValues)
            if (!listed.Contains(name)) yield return new FileEntry { Id = -1, Name = name, Game = game, Source = StandInSource };
    }

    /// <summary>
    /// Where each stand-in's file is in the source, and its text: the mod's own copy for a game mod that has one, else
    /// the game's; where two files have the name, the one under Generated (where units and weapons are). A stand-in
    /// whose file the source lacks, or that cannot be read, has none.
    /// </summary>
    private static Dictionary<FileEntry, ChangedFile> StandInTexts(UnitSource source, List<FileToRun> files)
    {
        var texts = new Dictionary<FileEntry, ChangedFile>();
        if (!files.Any(file => IsStandIn(file.Entry))) return texts;
        try
        {
            using var sourceFiles = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
            foreach (FileToRun file in files.Where(file => IsStandIn(file.Entry)))
            {
                string end = "/" + file.Entry.Name;
                string? path = sourceFiles.PathsWithModWhere(each => ("/" + each).EndsWith(end, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(each => each.Contains("/Generated/", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
                if (path is not null && sourceFiles.ReadPath(path) is string text) texts[file.Entry] = new ChangedFile(path, text);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // the source's files cannot be opened: the stand-ins are left out, and the listed files still run
        }
        return texts;
    }

    /// <summary>
    /// Whether a file on the Files tab stands for the file the source reads: always for the game itself; for a game
    /// mod, when the mod has no copy of its own of the file (it reads the game's), or when the Files tab's file is
    /// that copy.
    /// </summary>
    private static bool IsTheSourcesCopy(FileEntry entry, UnitSource source)
    {
        if (source.Mod is null) return true;
        List<string> ownCopies = OwnCopiesOf(source.Mod.Folder, entry.Name);
        if (ownCopies.Count == 0) return true;
        if (entry.ArchivedContent is not null || entry.Source is null) return false;
        string onDisk = Path.GetFullPath(entry.Source);
        return ownCopies.Any(copy => string.Equals(Path.GetFullPath(copy), onDisk, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A game mod's own copies of a file, by name, anywhere in its GameData folder.</summary>
    private static List<string> OwnCopiesOf(string modFolder, string fileName)
    {
        string gameData = Path.Combine(modFolder, "GameData");
        if (!Directory.Exists(gameData)) return [];
        try
        {
            return [.. Directory.EnumerateFiles(gameData, fileName, SearchOption.AllDirectories)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The rules run on a file for the Armory, mod by mod in the Mods tab's order: the open mod's (its Armory presets'
    /// rules kept by hand, then its rule sets'; its locked rules are not run, as the Armory shows those changes itself, as it
    /// makes them, <see cref="DivisionChanges.Apply"/>), and those of the other mods that are on; a mod that is off,
    /// the open one too, or one for another game than the file's, does not run, as on export. Each mod runs on its
    /// own, on what the one before gave, as export runs them (<see cref="FileRunner"/>), so a mod's variables and
    /// groups do not reach into the next. Mods with no rules for the file are left out.
    /// </summary>
    private static List<(Mod Mod, List<JsonNode> Rules)> PartsFor(FileEntry entry, Mod openMod)
    {
        var parts = new List<(Mod, List<JsonNode>)>();
        // only the mods of the file's game that are on, as export runs them: the open mod too, only when it is on
        foreach (Mod mod in ModStack.RunningFor(entry.Game))
        {
            List<JsonNode> rules = ReferenceEquals(mod, openMod) ? OpenModRulesFor(entry, openMod) : OtherModRulesFor(entry, mod);
            if (rules.Count > 0) parts.Add((mod, rules));
        }
        return parts;
    }

    /// <summary>
    /// The open mod's rules for a file: its Armory presets' rules kept by hand, then those of its rule sets that apply to
    /// the file, as export runs them. Its locked rules are not run: the Armory shows those changes itself.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: the Armory presets' rules are copied for the file only when one of them for it is kept by hand
    /// (<see cref="HasRuleKeptByHand"/>). A mod's Armory rules are mostly locked, and a mod with thousands of them
    /// spent most of the window's time copying them only to leave them out. Keep it that way when tidying.
    /// </remarks>
    private static List<JsonNode> OpenModRulesFor(FileEntry entry, Mod openMod)
    {
        List<JsonNode> ruleSets = [.. FileRunner.RuleSetsFor(entry, openMod).SelectMany(ruleSet => ruleSet.Rules).OfType<JsonNode>()];
        IReadOnlyList<JsonNode?> armoryRules = ArmoryPresets.RulesOf(openMod);
        // rules kept by hand on a units file run after the Armory's changes, as on export: the Armory shows what the game gets
        if (RunsArmoryRules(entry, openMod, ruleSets, armoryRules)) return OtherModRulesFor(entry, openMod);
        if (!HasRuleKeptByHand(armoryRules, entry)) return ruleSets;
        List<JsonNode> byHand = [.. DivisionChangeRules.ForFile(armoryRules, entry)
            .Where(rule => (string?)rule?["Kind"] == "Group" || !ArmoryPresets.IsLocked(rule)).OfType<JsonNode>()];
        if (!byHand.Any(rule => (string?)rule["Kind"] != "Group")) return ruleSets;
        // a mod with the Armory after its rule sets (Mod.ArmoryFirst off) runs them first, as export does
        return openMod.ArmoryFirst ? ArmoryThenRuleSets(byHand, ruleSets) : [.. ruleSets, .. byHand];
    }

    /// <summary>The units files: those whose values a unit's change in the Armory makes.</summary>
    private static readonly string[] UnitsFiles = ["UniteDescriptor.ndf", "TacticalUnits.ndf"];

    /// <summary>
    /// Whether the open mod's locked rules are run on a file too, before its rules kept by hand, as export runs them:
    /// on a units file that the mod both changes in the Armory and has rules kept by hand for (its rule sets', or Armory
    /// rules made editable). Its units then show the values the game gets, such as a cost the Armory sets and a hand
    /// rule then halves.
    /// </summary>
    internal static bool RunsArmoryRules(FileEntry entry, Mod openMod) =>
        RunsArmoryRules(entry, openMod, [.. FileRunner.RuleSetsFor(entry, openMod).SelectMany(ruleSet => ruleSet.Rules).OfType<JsonNode>()], ArmoryPresets.RulesOf(openMod));

    private static bool RunsArmoryRules(FileEntry entry, Mod openMod, List<JsonNode> ruleSets, IReadOnlyList<JsonNode?> armoryRules)
    {
        // a unit is changed by what its specialties and the traits of its weapons do, too, with no change of its own
        if (!UnitsFiles.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
            || (openMod.UnitEdits.Count == 0 && openMod.Units.Count == 0 && openMod.Specialties.Count == 0 && openMod.WeaponTraits.Count == 0 && openMod.WeaponEdits.Count == 0 && openMod.Weapons.Count == 0)) return false;
        // a mod that runs after the open one changes the units as they are after the open mod's changes: a new unit is
        // copied at the open mod's turn, so a later mod's change to the unit it is made from does not reach it (export
        // gave 230 where the Armory showed 270)
        IReadOnlyList<Mod> running = ModStack.RunningFor(entry.Game);
        int at = -1;
        for (int i = 0; i < running.Count; i++) if (ReferenceEquals(running[i], openMod)) at = i;
        if (at < 0) return false;
        bool later = at < running.Count - 1;
        // with the Armory after the rule sets and no mod after, the Armory's own changes come last and it shows them as it makes them
        if (!openMod.ArmoryFirst && !later) return false;
        bool byHand = openMod.ArmoryFirst && (ruleSets.Any(rule => (string?)rule["Kind"] != "Group") || HasRuleKeptByHand(armoryRules, entry));
        return (byHand || later) && DivisionChangeRules.ForFile(armoryRules, entry).Any(rule => (string?)rule?["Kind"] != "Group" && ArmoryPresets.IsLocked(rule));
    }

    /// <summary>
    /// Whether an Armory preset's rule for a file is kept by hand (not locked), so that
    /// <see cref="DivisionChangeRules.ForFile(IEnumerable{JsonNode?}, FileEntry)"/> would give one to run; found without
    /// copying any rule. Each rule's file and kind are read as that method reads them.
    /// </summary>
    private static bool HasRuleKeptByHand(IReadOnlyList<JsonNode?> armoryRules, FileEntry entry)
    {
        if (!DivisionChangeRules.WritesTo(entry)) return false;
        foreach (JsonNode? rule in armoryRules)
        {
            string? file = (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey];
            bool isGroup = (string?)rule?["Kind"] == "Group";
            if (!isGroup && Data.Units.UnitReader.SameFile(file, entry.Name) && !ArmoryPresets.IsLocked(rule)) return true;
        }
        return false;
    }

    /// <summary>
    /// Another mod's rules for a file, as export runs them: all its Armory presets' rules for it, locked ones too, as
    /// the Armory makes only the open mod's changes itself, then those of its rule sets that apply to the file.
    /// </summary>
    private static List<JsonNode> OtherModRulesFor(FileEntry entry, Mod mod)
    {
        List<JsonNode> armory = [.. DivisionChangeRules.ForFile(ArmoryPresets.RulesOf(mod), entry).OfType<JsonNode>()];
        List<JsonNode> ruleSets = [.. FileRunner.RuleSetsFor(entry, mod).SelectMany(ruleSet => ruleSet.Rules).OfType<JsonNode>()];
        return mod.ArmoryFirst ? ArmoryThenRuleSets(armory, ruleSets) : [.. ruleSets, .. armory];
    }

    /// <summary>
    /// A mod's Armory rules for a file, then its rule sets' rules, as export runs them; the first rule set rule is a
    /// copy marked outside the Armory's last group (<see cref="FileRunner.EndArmoryGroup"/>), as this run has no rule
    /// set marks to end it.
    /// </summary>
    private static List<JsonNode> ArmoryThenRuleSets(List<JsonNode> armory, List<JsonNode> ruleSets)
    {
        if (armory.Count == 0) return ruleSets;
        List<JsonNode?> rules = [.. armory];
        if (ruleSets.Count > 0) rules.Add(ruleSets[0].DeepClone());
        rules.AddRange(ruleSets.Skip(1));
        FileRunner.EndArmoryGroup(rules, armory.Count);
        return [.. rules.OfType<JsonNode>()];
    }

    /// <summary>
    /// A fingerprint of what the units as the open mod makes them depend on: each file to run (where it is, when it changed)
    /// with its rules, and the settings. While it stays the same, the units need not be read again; a division changed
    /// by hand, for one, changes the mod but not this.
    /// </summary>
    /// <param name="entries">The Files tab's files.</param>
    /// <param name="openMod">The mod open on the Rules tab.</param>
    /// <param name="game">The source's game: only its files and mods count.</param>
    /// <param name="settings">The settings Preview follows.</param>
    /// <remarks>
    /// Tuned for speed, as this holds the window at every change: each file's rules are found once, and written as
    /// they are, one after the other, rather than copied into a list or one text first. Keep it that way when tidying.
    /// </remarks>
    public static string InputsOf(IReadOnlyList<FileEntry> entries, Mod openMod, GameTitle game, RunSettings settings)
    {
        using var print = new RunningPrint();
        TellInputs(entries, openMod, game, settings, text => print.Add(text), rule => print.Add(rule));
        return print.Finish();
    }

    /// <summary>What <see cref="InputsOf"/> is the fingerprint of, as one text.</summary>
    public static string InputsText(IReadOnlyList<FileEntry> entries, Mod openMod, GameTitle game, RunSettings settings)
    {
        var inputs = new System.Text.StringBuilder();
        TellInputs(entries, openMod, game, settings, text => inputs.Append(text), rule => inputs.Append(rule.ToJsonString()));
        return inputs.ToString();
    }

    private static void TellInputs(IReadOnlyList<FileEntry> entries, Mod openMod, GameTitle game, RunSettings settings, Action<string?> tell, Action<JsonNode> tellRule)
    {
        // its place among the mods too: rules for every division change the divisions it makes only when they run after it
        tell(openMod.Name + "\n" + ModStack.RunningFor(game).ToList().IndexOf(openMod) + "\n" + game.Id + "\n" + settings + "\n" + openMod.ArmoryFirst + "\n");
        foreach ((string key, string text) in NamesGiven(game)) tell(key + "=" + text + "\n");
        foreach ((FileEntry entry, List<(Mod Mod, List<JsonNode> Rules)> parts) in WithRules(entries, openMod, game))
        {
            tell(entry.Source + "|" + entry.Modified?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach ((Mod mod, List<JsonNode> rules) in parts)
            {
                // the same text as the rules in a JSON list: [rule,rule]
                tell("|" + mod.Name + "|[");
                for (int index = 0; index < rules.Count; index++)
                {
                    if (index > 0) tell(",");
                    tellRule(WithoutFold(rules[index]));
                }
                tell("]");
            }
            tell("\n");
        }
    }

    /// <summary>A rule as it runs: a Group without whether it is folded on the Mods tab, which changes nothing it does.</summary>
    private static JsonNode WithoutFold(JsonNode rule)
    {
        if (rule is not JsonObject group || !group.ContainsKey("Collapsed")) return rule;
        var copy = (JsonObject)group.DeepClone();
        copy.Remove("Collapsed");
        return copy;
    }

    /// <summary>
    /// Reads the units as the open mod makes them. When none of its presets is on a unit file on the Files tab, the
    /// game's units are given back, with no changes. Slow (seconds) when there are files to run: the running and
    /// reading are done in the background.
    /// </summary>
    /// <param name="loaded">The units as the game (or the game mod chosen) has them.</param>
    /// <param name="entries">The Files tab's files.</param>
    /// <param name="openMod">The mod open on the Rules tab.</param>
    /// <param name="settings">The settings Preview follows, such as the decimal places.</param>
    /// <param name="progress">Told as the rules start running and as the changed units start being read.</param>
    public static async Task<ModUnits> Read(LoadedUnits loaded, IReadOnlyList<FileEntry> entries, Mod openMod, RunSettings settings,
        IProgress<ModApplyStep>? progress = null)
    {
        var notShown = new List<string>();
        List<FileTaken> files = FilesToRun(entries, openMod, loaded.Source, notShown);
        if (files.Count == 0) return new ModUnits(loaded.Catalog, UnitChanges.None) { FilesNotShown = notShown };
        progress?.Report(ModApplyStep.RunningRules);
        List<(string Key, string Text)> texts = NamesGiven(loaded.Source.Game);
        string openModName = openMod.Name;
        List<FileTaken> forCopies = FilesForCopies(entries, openMod, loaded.Source);
        HashSet<string> changed = [.. openMod.UnitEdits.Select(edit => edit.Descriptor)];
        ModUnits read = await Task.Run(() => RunAndRead(loaded, ReadyToRun(files, loaded.Catalog), openModName, settings, progress, texts, changed) with
        {
            DivisionCopies = RunForCopies(loaded, ReadyToRun(forCopies, loaded.Catalog), settings),
        });
        HashSet<string> withArmory = new([.. files.Select(file => file.Entry)
            .Where(entry => RunsArmoryRules(entry, openMod)).Select(entry => entry.Name)], StringComparer.OrdinalIgnoreCase);
        return read with { FilesNotShown = notShown, RunWithArmoryRules = withArmory };
    }

    /// <summary>
    /// The texts the mods that are on give the game's dictionary (UNITS.csv), as the export writes them: their Text
    /// rules, those made editable too, so a unit renamed by a rule kept by hand shows its name.
    /// </summary>
    private static List<(string Key, string Text)> NamesGiven(GameTitle game) =>
        [.. FileRunner.DictionaryTextsFor(DivisionExtras.NamesFileOf(game), "", ModStack.RunningFor(game)).Select(text => (text.Token, text.Text))];

    /// <summary>How many files' rules run side by side: each holds its whole file while it runs.</summary>
    private const int FilesAtOnce = 4;

    private static ModUnits RunAndRead(LoadedUnits loaded, List<FileToRun> files, string modName, RunSettings settings, IProgress<ModApplyStep>? progress,
        IReadOnlyList<(string Key, string Text)> texts, IReadOnlySet<string> changed)
    {
        var changedFiles = new List<ChangedFile>();
        var edits = new List<RuleEdit>();
        Dictionary<FileEntry, ChangedFile> standIns = StandInTexts(loaded.Source, files);
        // Tuned for speed: the files' rules run side by side, as a file's run reads and changes nothing of another's; what
        // they give is put together in the files' order. Keep it that way when tidying.
        var runs = new (string? Text, List<RuleEdit> Edits, string? Before)[files.Count];
        OwnThreads.For(files.Count, at =>
        {
            ChangedFile? standIn = standIns.GetValueOrDefault(files[at].Entry);
            // a stand-in whose file the source does not have
            runs[at] = IsStandIn(files[at].Entry) && standIn is null ? (null, [], null) : RunMods(files[at], standIn?.Text, settings);
        }, FilesAtOnce);
        for (int at = 0; at < files.Count; at++)
        {
            FileToRun file = files[at];
            ChangedFile? standIn = standIns.GetValueOrDefault(file.Entry);
            (string? text, List<RuleEdit> fileEdits, _) = runs[at];
            // a file the rules leave unchanged, or make invalid, is read as the game has it
            if (text is null || fileEdits.Count == 0) continue;
            changedFiles.Add(new ChangedFile(standIn?.Path ?? Path.Combine(file.Entry.Folder, file.Entry.Name), text));
            edits.AddRange(fileEdits);
        }
        if (changedFiles.Count == 0) return new ModUnits(loaded.Catalog, UnitChanges.None);
        progress?.Report(ModApplyStep.ReadingUnits);
        UnitCatalog catalog = UnitLibrary.ReadChanged(loaded, changedFiles, texts);
        return new ModUnits(catalog, UnitChanges.Between(modName, loaded.Catalog, catalog, edits))
        {
            BeforeArmory = UnitsBefore(loaded, catalog, files, [.. runs.Select(run => run.Before)], standIns, texts, changed),
            SpecialtyMods = [.. edits.Where(edit => edit.Descriptor.StartsWith("UnitSpecialties", StringComparison.Ordinal)).Select(edit => edit.Mod).Where(mod => mod != "").Distinct()],
            TraitMods = [.. edits.Where(edit => edit.Descriptor.StartsWith("WeaponTraits", StringComparison.Ordinal)).Select(edit => edit.Mod).Where(mod => mod != "").Distinct()],
            EffectMods = edits.Where(edit => edit.Mod != "" && edit.Descriptor.StartsWith(GameAbilities.PackPrefix, StringComparison.Ordinal)).GroupBy(edit => edit.Descriptor.Split(' ')[0], StringComparer.Ordinal)
                .ToDictionary(pack => pack.Key, pack => (IReadOnlyList<string>)[.. pack.Select(edit => edit.Mod).Distinct()], StringComparer.Ordinal),
            WeaponChanges = WeaponChanges.Between(modName, loaded.Catalog.Weapons ?? [], catalog.Weapons ?? [], edits),
        };
    }

    /// <summary>The units the open mod changes as the rules before its own Armory changes make them (<see cref="ModUnits.BeforeArmory"/>).</summary>
    /// <param name="before">Each file's text then; null for one those changes are not run on.</param>
    private static Dictionary<string, Unit> UnitsBefore(LoadedUnits loaded, UnitCatalog made, List<FileToRun> files, IReadOnlyList<string?> before,
        Dictionary<FileEntry, ChangedFile> standIns, IReadOnlyList<(string Key, string Text)> texts, IReadOnlySet<string> changed)
    {
        var units = new Dictionary<string, Unit>(StringComparer.Ordinal);
        if (changed.Count == 0) return units;
        for (int at = 0; at < files.Count; at++)
        {
            if (before[at] is not string text) continue;
            string path = standIns.GetValueOrDefault(files[at].Entry)?.Path ?? Path.Combine(files[at].Entry.Folder, files[at].Entry.Name);
            // with no rule before them, the units are the source's, which are read already
            IEnumerable<Unit> there = files[at].Armory is { Mod: 0, Rule: 0 } ? loaded.Catalog.Units.Where(unit => changed.Contains(unit.Descriptor))
                : UnitLibrary.ReadSome(loaded, new ChangedFile(path, text), changed, made, texts);
            // a FOB or a defense is in another file, on which those changes are not run
            foreach (Unit unit in there)
                if (string.Equals(unit.File, files[at].Entry.Name, StringComparison.OrdinalIgnoreCase)) units.TryAdd(unit.Descriptor, unit);
        }
        return units;
    }

    /// <summary>
    /// Runs each mod's rules on a file, one mod after the other, each on what the one before gave, as Preview does,
    /// with every edit logged so each change can name its mod and rule. The text is null when the file cannot be read,
    /// or a mod's rules make it invalid.
    /// </summary>
    /// <param name="given">The file's text, for a stand-in; null to read the listed file.</param>
    /// <returns>The text, the edits, and the text as it was before the open mod's own Armory changes, where those are run.</returns>
    private static (string? Text, List<RuleEdit> Edits, string? Before) RunMods(FileToRun file, string? given, RunSettings settings)
    {
        string text;
        try { text = given ?? FileContent.Text(file.Entry); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (null, [], null); }
        var edits = new List<RuleEdit>();
        string? before = null;
        for (int at = 0; at < file.Mods.Count; at++)
        {
            ModRun mod = file.Mods[at];
            int? armory = file.Armory is ArmoryStart start && start.Mod == at ? start.Rule : null;
            // a mod whose Armory changes run after its rule sets is run in two parts, to have the text between them
            List<Rule?>[] parts = armory is int first and > 0 ? [mod.Rules[..first], [.. VariablesIn(mod.Rules[..first]), .. mod.Rules[first..]]] : [mod.Rules];
            for (int part = 0; part < parts.Length; part++)
            {
                if (armory is not null && part == parts.Length - 1) before = text;
                RunResult result = Run(text, parts[part], file.OtherFiles, settings);
                if (result.Text is null || result.ParseError != "") return (null, [], null);
                text = result.Text;
                edits.AddRange(RuleEdit.From(result, mod.ModName, parts[part]));
            }
        }
        return (text, edits, before);
    }

    /// <summary>The variables set among some rules, for those run after them on their own: an Armory rule kept by hand can use one of a rule set's.</summary>
    private static List<Rule?> VariablesIn(List<Rule?> rules)
    {
        var variables = new List<Rule?>();
        bool groupOn = true;
        foreach (Rule? rule in rules)
        {
            if (rule is null) continue;
            if (rule.Kind == "Group") { groupOn = rule.Enabled; continue; }
            if (rule.OutOfGroup) groupOn = true;
            if (groupOn && rule.Kind == "Variable") variables.Add(rule);
        }
        return variables;
    }

    /// <summary>Runs one mod's rules on a text, with every edit logged.</summary>
    private static RunResult Run(string text, List<Rule?> rules, Dictionary<string, string> otherFiles, RunSettings settings)
    {
        var engine = new NdfEngine();
        engine.LoadForRun(text);
        return engine.Run(rules, new RunOptions
        {
            WantText = true,
            LogLimit = int.MaxValue,
            OtherFiles = otherFiles,
            KeepSourceComments = settings.KeepSourceComments,
            // the units are read from the text, so whether it is valid is found there
            CheckOutput = false,
            DecimalPlaces = settings.DecimalPlaces,
        });
    }
}

/// <summary>A step of working out the units from the mods that are on.</summary>
public enum ModApplyStep
{
    /// <summary>Running the mods' rules on the unit files.</summary>
    RunningRules,
    /// <summary>Reading the units from the files the rules changed.</summary>
    ReadingUnits,
    /// <summary>Showing them in the Armory.</summary>
    Showing,
}
