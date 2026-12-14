using EasyNdf.Engine.Export;

namespace EasyNdf.Data.FileList;

/// <summary>
/// One row of the Files tab's list (the HTML app's "job"): a file the rules can run on, the preset chosen for it, where its
/// export goes, and what its last run did.
/// </summary>
public sealed class FileEntry
{
    /// <summary>A number that tells rows apart, even when two rows hold files of the same name.</summary>
    public int Id { get; init; }

    /// <summary>The file's name, such as "Ammunition.ndf".</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The folders the file sat in, inside the folder or archive it was added from, such as "Generated/Gameplay/Gfx";
    /// "" for a file added on its own. Exports keep these folders under the export folder.
    /// </summary>
    public string Folder { get; set; } = "";

    /// <summary>
    /// The game the file is from: only the mods of that game run on it. Given when the file is added (by the Source it
    /// came from, by where it is, or by the user); WARNO for a row kept by a version before files had a game.
    /// </summary>
    public Game.GameTitle Game { get; set; } = Data.Game.GameTitle.Warno;

    /// <summary>Where the file is on disk (or inside an archive), or null when the row's file is not loaded.</summary>
    public string? Source { get; set; }

    /// <summary>
    /// The file's bytes, packed, when it came out of a .zip or .rar, which is not unpacked to disk; null for a file on
    /// disk. <see cref="Source"/> then names the archive and the path inside it.
    /// </summary>
    public PackedBytes? ArchivedContent { get; set; }

    /// <summary>
    /// The file as it was first loaded, once the File Editor's "Use in file list" has given the row edited text (kept in
    /// <see cref="ArchivedContent"/>); null while the row has its own file.
    /// </summary>
    public PackedBytes? FirstContent { get; set; }

    /// <summary>The file's size in bytes, when it is loaded.</summary>
    public long? Size { get; set; }

    /// <summary>When the file was last changed, when it is loaded.</summary>
    public DateTime? Modified { get; set; }

    /// <summary>Whether the file takes part in Preview and Run export (the "On" checkbox).</summary>
    public bool On { get; set; } = true;

    /// <summary>The folder its export is written to, or null when none is chosen yet.</summary>
    public string? ExportFolder { get; set; }

    /// <summary>How many lines the file has, once it has been read.</summary>
    public int? Lines { get; set; }

    /// <summary>What the file holds, once it has been read, such as "952 descriptors" (see <see cref="FileStatus.Holds"/>).</summary>
    public string Info
    {
        get => info;
        set { info = value; remakeInfo = null; }
    }

    private string info = "";

    /// <summary>How <see cref="Info"/> was made, when it was made with <see cref="Holds"/>: made again in another language.</summary>
    private Func<string>? remakeInfo;

    /// <summary>Sets <see cref="Info"/> from texts that can be made again, so it follows a change of language (<see cref="SayAgain"/>).</summary>
    public void Holds(Func<string> make)
    {
        info = make();
        remakeInfo = make;
    }

    /// <summary>Whether the file has been read.</summary>
    public bool Scanned { get; set; }

    /// <summary>
    /// The comment lines a file starts with when EasyNDF exported it before ("// Edited with EasyNDF 1.0.0", and the
    /// mod's watermark line when there is one), found when the file is read; null for a file EasyNDF has not exported.
    /// </summary>
    public string? ExportStamp { get; set; }

    /// <summary>What the last action on the row said, such as "Preview: 120 edits"; "" for none.</summary>
    public string Message
    {
        get => message;
        set { message = value; remake = null; }
    }

    private string message = "";

    /// <summary>How <see cref="Message"/> was made, when it was made with <see cref="Say"/>: made again in another language.</summary>
    private Func<string>? remake;

    /// <summary>Sets <see cref="Message"/> from texts that can be made again, so it follows a change of language (<see cref="SayAgain"/>).</summary>
    public void Say(Func<string> make)
    {
        message = make();
        remake = make;
    }

    /// <summary>Makes <see cref="Message"/> and <see cref="Info"/> again, in the language now chosen, when they were made with <see cref="Say"/> and <see cref="Holds"/>.</summary>
    public void SayAgain()
    {
        if (remake is not null) message = remake();
        if (remakeInfo is not null) info = remakeInfo();
    }

    /// <summary>Whether <see cref="Message"/> reports a failure.</summary>
    public bool IsError { get; set; }

    /// <summary>Whether the last export of the file finished.</summary>
    public bool Done { get; set; }

    /// <summary>How many warnings the last run gave.</summary>
    public int WarningCount { get; set; }

    /// <summary>How many rules changed nothing in the last run (counted only when some rule changed something).</summary>
    public int IdleRuleCount { get; set; }

    /// <summary>
    /// How many values in the file more than one mod changes, or descriptors more than one mod makes, as the last run of
    /// it found them (the Mod Conflicts window's). The app sets it, as it keeps the conflicts.
    /// </summary>
    public int ConflictCount { get; set; }

    /// <summary>
    /// What the file declares and what each declaration refers to, once the file has been read; null before. The File
    /// Editor's descriptor viewer follows references from one file to another with it.
    /// </summary>
    public IReadOnlyList<EasyNdf.Engine.DeclarationReferences>? References { get; set; }

    /// <summary>How many edits the last run made, or null when the file has not been run.</summary>
    public int? Edits { get; set; }

    /// <summary>What the last Preview or Run export did, or null before the file has been run.</summary>
    public RunRecord? LastRun { get; set; }

    /// <summary>Where the last Run export wrote the file, or null when it was not written.</summary>
    public string? ExportedPath { get; set; }

    /// <summary>
    /// What the rules made when it is not valid NDF, so it was held back on export; "Save anyway" saves it so it can be
    /// looked at. Null otherwise.
    /// </summary>
    public string? HeldOutput { get; set; }

    /// <summary>
    /// The row's key: its folder and name in small letters, such as "generated/gameplay/gfx/ammunition.ndf". Two rows with
    /// the same key hold the same file; the search box matches against it.
    /// </summary>
    public string Key => FileReferences.Key(Folder, Name);

    /// <summary>
    /// Whether the Armory presets of the mods that are on (the Armory's changes) have rules for the file. The app sets
    /// it, as it knows the mods.
    /// </summary>
    public bool HasDivisionRules { get; set; }

    /// <summary>
    /// The mods that run on the file, in the order they run, each with its rule sets for it: what the Files tab's Mods
    /// column shows. The app sets it, as it knows the mods; empty until then.
    /// </summary>
    public IReadOnlyList<ModOnFile> ModsOnFile { get; set; } = [];

    /// <summary>Whether any rules run on the file: a mod that is on has rule sets or Armory changes for it. "Has rules" and "No rules" on the Files tab go by this.</summary>
    public bool HasRules => ModsOnFile.Count > 0;

    /// <summary>
    /// The names the game no longer has that the last WARNO run found the file writing (Fix for This WARNO Version);
    /// null when it found none.
    /// </summary>
    public IReadOnlyList<EasyNdf.Engine.Editing.RemovedName>? RemovedNames { get; set; }

    /// <summary>Forgets what the last action said (the HTML app's <c>clearMsg</c>).</summary>
    public void ClearMessage()
    {
        RemovedNames = null;
        Message = "";
        IsError = false;
        Done = false;
        WarningCount = 0;
        IdleRuleCount = 0;
        ExportedPath = null;
        HeldOutput = null;
    }
}

/// <summary>A mod that runs on a file, as the Files tab's Mods column lists it.</summary>
/// <param name="Mod">The mod's name.</param>
/// <param name="RuleSets">Its rule sets that apply to the file, in its list order; none when only its Armory changes run on it.</param>
/// <param name="HasArmoryChanges">Whether its Armory changes run on the file too.</param>
public sealed record ModOnFile(string Mod, IReadOnlyList<string> RuleSets, bool HasArmoryChanges);
