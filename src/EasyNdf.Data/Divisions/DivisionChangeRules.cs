using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// The mod's division changes as ordinary rules, for its "Divisions" preset: one rule per change, named in plain words
/// ("16DE PANTSERDIVISION · PIONIERS: cards 2 → 3"), under a group for each division. The export runs them like any
/// rule, so nothing the Armory keeps is hidden. They are made again from the mod's divisions whenever these change, so
/// they always say what the Armory shows; each is locked (<see cref="ArmoryKey"/>) and is changed in the Armory.
/// </summary>
/// <remarks>
/// Each rule names the one file it is for (<see cref="FileKey"/>): a rule that adds or copies a descriptor must run on
/// that file only. Names are not rules of the game's files: a name rule sets the division's name text (its token), and
/// the export writes the name itself into a new UNITS.csv, made from the mod's on the Files tab (<see cref="NameTextKey"/>).
/// </remarks>
public sealed partial class DivisionChangeRules
{
    /// <summary>The key, in a rule, of what the Armory knows about it: which division and change it is for.</summary>
    public const string ArmoryKey = "Armory";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of the file the rule is for, such as "Divisions.ndf".</summary>
    public const string FileKey = "File";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of the division's descriptor.</summary>
    public const string DivisionKey = "Division";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of what the rule changes: "Name", "Picture", or the rule's own kind.</summary>
    public const string ShowsKey = "Shows";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of a name rule's name text, which the export writes into UNITS.csv.</summary>
    public const string NameTextKey = "NameText";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of the texts a rule gives tokens to, by token: a division's summary and
    /// history. The export writes them into UNITS.csv as it writes the names.
    /// </summary>
    public const string TextsKey = "Texts";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of the change the rule writes, such as "Points", "Costs:Logistic" or
    /// "Unit:Descriptor_Unit_X:Cards"; "New" for every rule of a new division. A change can take several rules.
    /// </summary>
    public const string ChangeKey = "Change";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of whether the rule is locked: made from the Armory and changed there.
    /// Make Editable unlocks it; it is then kept as it is, and no longer follows the Armory.
    /// </summary>
    public const string LockedKey = "Locked";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of a generated division's entry (<see cref="ModDivision.ToJson"/>), on the
    /// rule that sets its unit list: the export makes the list from it each time (<see cref="GeneratedUnitLists"/>).
    /// </summary>
    public const string GeneratedDivisionKey = "GeneratedDivision";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of which part of a Steel Division 2 generated division a rule writes, its
    /// units filled in by the export (<see cref="GeneratedUnitLists.Fill"/>): its entry of DivisionRules.ndf, its
    /// PackList, its units' packs, or their numbers for deck codes (<see cref="GeneratedParts"/>). WARNO's one rule has none.
    /// </summary>
    public const string GeneratedPartKey = "GeneratedPart";

    /// <summary>
    /// The key, under <see cref="ArmoryKey"/>, of the caps the game gives transports, the highest in any of its divisions,
    /// on a generated division's entry: its transports' caps are written once its units are made.
    /// </summary>
    public const string TransportCapsKey = "TransportCaps";

    /// <summary>The parts of a Steel Division 2 generated division the export fills in (<see cref="GeneratedPartKey"/>).</summary>
    public static class GeneratedParts
    {
        public const string Entry = "Entry", PackList = "PackList", Packs = "Packs", PackIds = "PackIds";
    }

    /// <summary>
    /// The key, among a rule's Armory details, of a generated battlegroup's part: its deck (Decks.ndf) or its cards
    /// (DeckPacks.ndf), each written by the export once it has made the cards (<see cref="GeneratedBattlegroups"/>).
    /// </summary>
    public const string GeneratedBattlegroupKey = "GeneratedBattlegroup";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of a picture rule's picture file on this computer, which the export copies into the mod.</summary>
    public const string PictureFileKey = "PictureFile";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of a game emblem's picture as the game names it, for the Rules tab to show.</summary>
    public const string PictureSourceKey = "PictureSource";

    /// <summary>The key, under <see cref="ArmoryKey"/>, of where the export puts the picture, under GameData.</summary>
    public const string PicturePathKey = "PicturePath";

    /// <summary>The files division changes are written into, by what they hold.</summary>
    public const string DivisionsFile = "Divisions.ndf", RulesFile = "DivisionRules.ndf", CostsFile = "DivisionCostMatrix.ndf",
        DeckNumbersFile = "DeckSerializer.ndf", TexturesFile = "DivisionTextures.ndf", DecksFile = "Decks.ndf", CardsFile = "DeckPacks.ndf";

    /// <summary>Every file division changes can be written into.</summary>
    public static IReadOnlyList<string> AllFiles { get; } = [DivisionsFile, RulesFile, CostsFile, DeckNumbersFile, TexturesFile, DecksFile, CardsFile];

    /// <summary>Where a picture of the user's own goes in the mod, under GameData, as the game keeps its emblems.</summary>
    public const string EmblemFolder = "Assets/2D/Interface/UseOutGame/Division/Emblem/";

    /// <summary>
    /// The games whose every Armory change to divisions is written as rules: new divisions, and a game division's
    /// name, texts, units, battlegroup and details. The other games get only the details <see cref="Writes"/> allows.
    /// </summary>
    private static readonly IReadOnlyList<GameTitle> GamesWrittenInFull = [GameTitle.Warno];

    /// <summary>
    /// Whether the Armory can write a change to one of a game division's details (<see cref="DivisionDetail"/>) for a
    /// game: any for WARNO; for Steel Division 2, those of <see cref="SteelDivisionDivisions.Written"/>.
    /// </summary>
    public static bool Writes(GameTitle game, string detail) =>
        GamesWrittenInFull.Contains(game) || (game == GameTitle.SteelDivision2 && SteelDivisionDivisions.Written.Contains(detail));

    /// <summary>
    /// Whether a game's divisions have a detail at all: Steel Division 2's have no type key, place in the list, history
    /// or standout units (<see cref="SteelDivisionDivisions.Lacks"/>).
    /// </summary>
    public static bool Has(GameTitle game, string detail) =>
        game == GameTitle.SteelDivision2 ? !SteelDivisionDivisions.Lacks.Contains(detail) : !SteelDivisionDivisions.Only.Contains(detail);

    /// <summary>
    /// Whether the Armory can write a change to a division's costs for a game: always for WARNO; for a game written in
    /// part, only costs in a matrix of the division's own, as a change to costs other divisions share would change
    /// theirs too.
    /// </summary>
    public static bool WritesCosts(GameTitle game, Division division) =>
        GamesWrittenInFull.Contains(game)
        || (Writes(game, DivisionDetail.Costs) && division.CostMatrixName != "" && division.CostsSharedWith == 0);

    /// <summary>
    /// Whether the Armory can write every change of a mod's division entry as rules for a game: for WARNO, always; for
    /// a game written in part, only an entry that changes a game division's details it writes (<see cref="Writes"/>).
    /// </summary>
    public static bool WritesEverythingOf(ModDivision entry, GameTitle game) =>
        GamesWrittenInFull.Contains(game) || DetailsOf(entry).All(detail => Writes(game, detail));

    /// <summary>The details a mod's division entry changes (<see cref="DivisionDetail"/>).</summary>
    public static IEnumerable<string> DetailsOf(ModDivision entry)
    {
        if (entry.IsNew || entry.Generation is not null) yield return DivisionDetail.New;
        if (entry.Generation is not null) yield return DivisionDetail.Generated;
        if (entry.Name != "") yield return DivisionDetail.Name;
        if (entry.IsRemoved) yield return DivisionDetail.TakenOut;
        if (entry.Country is not null || entry.Side is not null) yield return DivisionDetail.Nation;
        if (entry.TypeToken is not null) yield return DivisionDetail.Type;
        if (entry.Tags is not null) yield return DivisionDetail.Tags;
        if (entry.ActivationPoints is not null) yield return DivisionDetail.Points;
        if (entry.ListOrder is not null) yield return DivisionDetail.ListOrder;
        if (entry.Summary is not null) yield return DivisionDetail.Summary;
        if (entry.History is not null) yield return DivisionDetail.History;
        if (entry.StandoutUnits is not null) yield return DivisionDetail.Standout;
        if (entry.EmblemFile is not null) yield return DivisionDetail.EmblemPicture;
        else if (entry.EmblemTexture is not null || entry.EmblemSource is not null) yield return DivisionDetail.Emblem;
        if (entry.Costs is not null) yield return DivisionDetail.Costs;
        if (entry.Phases is not null) yield return DivisionDetail.Phases;
        if (entry.Economy is not null) yield return DivisionDetail.Economy;
        if (entry.Added.Count > 0 || entry.Removed.Count > 0 || entry.AsGame.Contains("Units")) yield return DivisionDetail.Units;
        if (entry.BattlegroupCards is not null || entry.BattlegroupName != "" || entry.BattlegroupGeneration is not null) yield return DivisionDetail.Battlegroup;
    }

    private readonly TextCatalog texts;
    private readonly Func<string, string> unitName;
    private readonly GameTitle game;

    /// <summary>
    /// A new division with a cost row for each tab the mod brings in: the game crashes as it generates a mod whose division offers a
    /// unit of a tab it has no row for, and no rule can put one into costs that are added (<see cref="NewDivision"/>).
    /// </summary>
    private Func<Division, Division> withTabRows = division => division;

    /// <summary>The name prefix of the division being written (<see cref="ModDivision.NamePrefix"/>), which its own names take.</summary>
    private string prefix = Units.ModUnit.DefaultNamePrefix;

    /// <summary>The game's divisions, before the mod's changes: a new nation's flag is found among them.</summary>
    private readonly IReadOnlyList<Division> gameDivisions;

    private readonly JsonArray rules = [];

    /// <summary>The battlegroup cards DeckPacks.ndf has, by descriptor, and those a rule made now adds: each is added once.</summary>
    private readonly HashSet<string> cardsInFile;

    /// <summary>The change the rules made now are for (<see cref="ChangeKey"/>).</summary>
    private string changeBeingWritten = "";

    private DivisionChangeRules(TextCatalog texts, Func<string, string> unitName, HashSet<string> cardsInFile, GameTitle game, IReadOnlyList<Division> gameDivisions)
    {
        this.texts = texts;
        this.unitName = unitName;
        this.cardsInFile = cardsInFile;
        this.game = game;
        this.gameDivisions = gameDivisions;
    }

    /// <summary>Whether the rules are for a game whose every division change is written (<see cref="GamesWrittenInFull"/>).</summary>
    private bool WritesInFull => GamesWrittenInFull.Contains(game);

    /// <summary>
    /// Whether a new division is written for the game: always for a game written in full; for Steel Division 2, in its
    /// own way (<see cref="SteelDivisionNewDivision"/>), generated ones too.
    /// </summary>
    private bool WritesNew(ModDivision change) => WritesInFull || game == GameTitle.SteelDivision2;

    /// <summary>The property of a division's summary, a text token: WARNO's SummaryTextToken, Steel Division 2's DivisionDescription.</summary>
    private string SummaryProperty => game == GameTitle.SteelDivision2 ? SteelDivisionDivisions.SummaryProperty : "SummaryTextToken";

    /// <summary>
    /// The rules for a mod's division changes, in the order the Armory lists the divisions. A new division without a
    /// deck number (made before numbers were kept) is given one, so the caller saves the mod after.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's divisions, before the mod's changes.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="unitName">A unit's name as the Armory shows it, by its descriptor.</param>
    /// <param name="gameCards">
    /// The battlegroup cards the game's DeckPacks.ndf has (<see cref="Units.UnitCatalog.BattlegroupCards"/>); when not
    /// given, those of the game's Official Battlegroups.
    /// </param>
    /// <param name="tabOf">A unit's tab of the Armory with the mod's changes, for a mod that brings in a tab: its new divisions get a cost row for it.</param>
    public static JsonArray For(Mod mod, IReadOnlyList<Division> game, TextCatalog texts, Func<string, string> unitName, IReadOnlySet<string>? gameCards = null,
        Func<string, string?>? tabOf = null)
    {
        HashSet<string> cards = gameCards is not null
            ? new HashSet<string>(gameCards, StringComparer.Ordinal)
            : new HashSet<string>(game.SelectMany(division => division.Battlegroup?.Cards ?? []).Select(card => card.PackName), StringComparer.Ordinal);
        var writer = new DivisionChangeRules(texts, unitName, cards, mod.Game, game);
        if (mod.Game == GameTitle.SteelDivision2) writer.cappedByHand = CappedByHand(mod);
        else if (tabOf is not null)
            // for the tabs of the units it offers, as the Armory shows it and the game's divisions get them; those of a generated division are not known here
            writer.withTabRows = division => TabChangeRules.WithRows(division, mod.Tabs.Where(tab => DivisionChanges.EntryOf(mod, division.Descriptor) is { IsGenerated: true }
                || division.Units.Any(unit => tabOf(unit.Unit) == tab.Factory)), tabOf);
        // New divisions first: each copies its starting division's unit list as the game has it, before the changes
        // to that division (a unit put in is written as text, and could not be taken out of the copy again).
        foreach (ModDivision change in mod.Divisions.OrderBy(change => change.IsNew ? 0 : 1))
        {
            Division? start = game.FirstOrDefault(division => division.Descriptor == change.StartsFrom);
            if (start is null) continue;
            // a new division is written for the games written in full, and Steel Division 2 in its own way (but for a
            // generated one), never another game's way
            if (change.IsNew && !writer.WritesNew(change)) continue;
            if (change.IsNew && change.DeckNumber is null) change.DeckNumber = NewDivisionStart.NextDeckNumber(game, mod);
            // Germany in Steel Division 2 as its units name it, which 1.3.2 and before gave a division: the game has no flag of that name
            if (change.Country is string country) change.Country = SteelDivisionDivisions.CountryOf(country, game);
            // a generated division's units are made by the export: none are shown here, so none are written one by one
            Division shown = change.Apply(change.IsGenerated ? start with { Units = [] } : start, writer.Fronts);
            int before = writer.rules.Count;
            writer.prefix = change.NamePrefix;
            writer.Group(shown.Name);
            if (change.IsNew) writer.NewDivision(change, start, shown);
            else writer.ChangedDivision(change, start, shown);
            // a division whose change adds nothing to its files gets no group
            if (writer.rules.Count == before + 1) writer.rules.RemoveAt(before);
        }
        return writer.rules;
    }

    /// <summary>
    /// The rules of the Armory presets for one file, by its name: those for it, and the group headings with any of them
    /// under, so the rules that add or copy descriptors run only on their own file. Empty when none is for it.
    /// </summary>
    public static JsonArray ForFile(IEnumerable<JsonNode?> rules, string fileName)
    {
        List<JsonNode?> all = [.. rules];
        var found = new JsonArray();
        foreach (int index in PickedFor(all, fileName)) found.Add(all[index]!.DeepClone());
        // headings alone change nothing
        if (!found.Any(rule => (string?)rule?["Kind"] != "Group")) return [];
        // they start with a group of their own: rules made editable, with no division heading left above them, would
        // otherwise fall under a group run before them (another mod's Armory rules in a run without rule set marks)
        if ((string?)found[0]?["Kind"] != "Group")
            found.Insert(0, new JsonObject
            {
                ["Name"] = "Divisions", ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All",
                ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(), ["Params"] = new JsonObject(),
            });
        return found;
    }

    /// <summary>
    /// Where the rules <see cref="ForFile(IEnumerable{JsonNode?}, string)"/> keeps for a file are among the rules given.
    /// A group heading with none of them under it is left out: a division's heading is in each part that has rules for
    /// it, so a file none of them is for listed the same empty group once per part.
    /// </summary>
    private static List<int> PickedFor(IReadOnlyList<JsonNode?> rules, string fileName)
    {
        var picked = new List<int>();
        for (int index = 0; index < rules.Count; index++)
        {
            JsonNode? rule = rules[index];
            // a change's Text and File rules (ArmoryFileAndTextRules) are written by the export apart from the file
            if (FileAndTextRules.IsTextOrFileRule(rule)) continue;
            // the units file under either name (UnitReader.SameFile): WARNO v210942 renamed it TacticalUnits.ndf
            if (IsGroup(rule) || Units.UnitReader.SameFile((string?)rule?[ArmoryKey]?[FileKey], fileName)) picked.Add(index);
        }
        var kept = new List<int>(picked.Count);
        for (int at = 0; at < picked.Count; at++)
        {
            // a heading's rules are those right after it, up to the next heading or a rule outside every group
            JsonNode? next = at + 1 < picked.Count ? rules[picked[at + 1]] : null;
            if (IsGroup(rules[picked[at]]) && (next is null || IsGroup(next) || JsonValues.IsTruthy(next["OutOfGroup"]))) continue;
            kept.Add(picked[at]);
        }
        return kept;
    }

    private static bool IsGroup(JsonNode? rule) => (string?)rule?["Kind"] == "Group";

    /// <summary>
    /// Where a rule of what <see cref="ForFile(IEnumerable{JsonNode?}, FileList.FileEntry)"/> gives comes from: the Armory
    /// preset that holds it, and its place there. Null when that place holds no rule of a preset.
    /// </summary>
    public static (ModPreset? Preset, int Index) SourceOf(Mod mod, FileList.FileEntry entry, int place)
    {
        var places = new List<(ModPreset Preset, int Index)>();
        foreach (ModPreset preset in ArmoryPresets.AllOf(mod))
            for (int index = 0; index < preset.Rules.Count; index++) places.Add((preset, index));
        List<(ModPreset Preset, int Index)> found = [.. PickedFor([.. places.Select(each => each.Preset.Rules[each.Index])], entry.Name).Select(at => places[at])];
        // the heading ForFile puts first when the rules start without one is in no preset
        if (found.Count > 0 && !IsGroup(found[0].Preset.Rules[found[0].Index])) place--;
        return place >= 0 && place < found.Count ? found[place] : (null, -1);
    }

    /// <summary>The rules of the Armory presets for a file of the list (<see cref="ForFile(IEnumerable{JsonNode?}, string)"/>); none for one it never writes to (<see cref="WritesTo"/>).</summary>
    public static JsonArray ForFile(IEnumerable<JsonNode?> rules, FileList.FileEntry entry) => WritesTo(entry) ? ForFile(rules, entry.Name) : [];

    /// <summary>
    /// Whether the Armory writes to a file of the list. Its rules name their file by name alone, and the Armory writes
    /// only the game's Generated files; Steel Division 2 has files of the same names outside them (a short
    /// Gameplay/Decks/DivisionCostMatrix.ndf beside Generated/Gameplay/Decks/DivisionCostMatrix.ndf), where a new
    /// division's costs, added to both, were declared twice. So a file in a GameData (or CommonData) folder but not
    /// under its Generated folder is left alone; a file whose place shows neither (added on its own from elsewhere) is
    /// written to.
    /// WARNO has no two files of one name so, and one its update moves out of Generated is still written to.
    /// </summary>
    public static bool WritesTo(FileList.FileEntry entry)
    {
        // the models of a unit's own are declared beside the game's shared models, which have no Generated copy
        if (string.Equals(entry.Name, Units.UnitChangeRules.ModelResourcesFile, StringComparison.OrdinalIgnoreCase)) return true;
        // the files that list the Armory's tabs are the game's own constants and screens, with no Generated copy either
        if (TabChangeRules.ListsTabs(entry.Name)) return true;
        // the interface's, for the buttons of abilities on order
        if (Units.OnOrder.Writes(entry.Name)) return true;
        if (entry.Game == GameTitle.Warno) return true;
        string[] folders = (entry.Source ?? entry.Folder).Split(['/', '\\', '>'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // CommonData likewise: Steel Division 2 has a short Gfx/UniteDescriptor.ndf there beside Generated's
        int gameData = Array.FindLastIndex(folders, folder => folder.Equals("GameData", StringComparison.OrdinalIgnoreCase) || folder.Equals("CommonData", StringComparison.OrdinalIgnoreCase));
        return gameData < 0 || folders.Skip(gameData + 1).Any(folder => folder.Equals("Generated", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The names of the files Armory rules are for (each rule names its own; group headings name none), as a set that
    /// ignores case. Looking each file up in it is quick, where <see cref="ForFile"/> copies the rules it finds.
    /// </summary>
    public static HashSet<string> FilesOf(IEnumerable<JsonNode?> rules)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonNode? rule in rules)
            if ((string?)rule?["Kind"] != "Group" && (string?)rule?[ArmoryKey]?[FileKey] is string file) files.Add(file);
        return files;
    }

    /// <summary>Whether a rule was made from the Armory, and is changed there.</summary>
    public static bool IsFromArmory(JsonNode? rule) => rule?[ArmoryKey] is JsonObject;

    /// <summary>
    /// The part of the Armory a rule made from it belongs to: Units for a rule of a unit the mod adds or changes, Weapons for
    /// one of a weapon; by the file it
    /// is for, Battlegroups for the battlegroups' files (Decks.ndf and DeckPacks.ndf), Divisions for the rest.
    /// </summary>
    public static ArmoryPart PartOf(JsonNode? rule)
    {
        if (rule?[ArmoryKey]?[Units.UnitChangeRules.UnitKey] is not null) return ArmoryPart.Units;
        if (rule?[ArmoryKey]?[Weapons.WeaponChangeRules.WeaponKey] is not null) return ArmoryPart.Weapons;
        if (Weapons.WeaponTraitChangeRules.IsTraitRule(rule)) return ArmoryPart.Weapons;
        if (Units.SpecialtyChangeRules.IsSpecialtyRule(rule) || Units.AbilityChangeRules.IsAbilityRule(rule)) return ArmoryPart.Units;
        string? file = (string?)rule?[ArmoryKey]?[FileKey];
        // a card taken out of a Steel Division 2 deck goes with the division's unit it is of
        bool isBattlegroups = (string.Equals(file, DecksFile, StringComparison.OrdinalIgnoreCase) || string.Equals(file, CardsFile, StringComparison.OrdinalIgnoreCase))
            && ((string?)rule![ArmoryKey]![ChangeKey])?.StartsWith("Unit", StringComparison.Ordinal) != true;
        return isBattlegroups ? ArmoryPart.Battlegroups : ArmoryPart.Divisions;
    }

    // ---- a game division changed ----

    private void ChangedDivision(ModDivision change, Division game, Division shown)
    {
        // a game written in part gets the details it has properties for, and nothing else
        if (!WritesInFull)
        {
            changeBeingWritten = "Name";
            if (change.Name != "" && Writes(this.game, DivisionDetail.Name))
                NameRule(game.Descriptor, shown.Name, Line(shown, "Divisions.Rule.Rename", ("from", game.Name), ("to", shown.Name)));
            DetailRules(change, game, shown);
            SteelDivisionUnitRules(game, shown, change.AsGame.Contains("Units"), TakenOutOfOthers(change, game));
            // Steel Division 2 offers the divisions its DivisionList.ndf lists: one taken out is taken out of the list
            changeBeingWritten = "TakenOut";
            if (change.IsRemoved && Writes(this.game, DivisionDetail.TakenOut))
                Edit(SteelDivisionDivisions.ListFile, SteelDivisionDivisions.ListDescriptor, Line(shown, "Divisions.Rule.TakenOutOfList"),
                    [Action(SteelDivisionDivisions.ListDescriptor, "Remove [array]", "~/" + game.Descriptor)], game.Descriptor);
            return;
        }
        string division = game.Descriptor;
        changeBeingWritten = "Name";
        if (change.Name != "") NameRule(division, shown.Name, Line(shown, "Divisions.Rule.Rename", ("from", game.Name), ("to", shown.Name)));
        DetailRules(change, game, shown);
        // after the details: a new nation or type sets the whole list of tags, DEFAULT with them, which would put a
        // division taken out back in the list
        changeBeingWritten = "TakenOut";
        if (change.IsRemoved)
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.TakenOutOfList"), Action("DivisionTags", "Remove [array]", "DEFAULT"));
        if (change.AsGame.Contains("Units"))
        {
            // the whole list in one rule: other rules may have put units in, taken them out or changed them
            changeBeingWritten = "Units";
            Edit(RulesFile, game.RuleName, Line(shown, "Divisions.Rule.UnitsAsGame"),
                Action("UnitRuleList", "Set To [list, object]", GeneratedUnitLists.ListText(shown.Units)), forDivision: division);
        }
        else UnitRules(game, shown, ruleName: game.RuleName, TakenOutOfOthers(change, game));
        BattlegroupRules(change, game, shown);
    }

    /// <summary>The division's details the change sets, each a rule on Divisions.ndf (costs on DivisionCostMatrix.ndf).</summary>
    private void DetailRules(ModDivision change, Division before, Division shown)
    {
        string division = shown.Descriptor;
        changeBeingWritten = "Points";
        if (change.ActivationPoints is int points && (points != before.ActivationPoints || change.AsGame.Contains("Points")) && Writes(game, DivisionDetail.Points))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Points", ("from", before.ActivationPoints), ("to", points)),
                Action("MaxActivationPoints", "Set To [int, float, string, boolean]", Whole(points)));
        changeBeingWritten = "ListOrder";
        if (change.ListOrder is double order && (order != before.ListOrder || change.AsGame.Contains("ListOrder")) && Writes(game, DivisionDetail.ListOrder))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.ListOrder", ("from", Decimal(before.ListOrder)), ("to", Decimal(order))),
                Action("InterfaceOrder", "Set To [int, float, string, boolean]", Decimal(order)));
        changeBeingWritten = "Type";
        // the type is one of the division's tags too, which the game may filter by: they change with it
        if (change.TypeToken is string type && (type != before.TypeToken || change.AsGame.Contains("Type")) && Writes(game, DivisionDetail.Type))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Type", ("from", before.TypeToken), ("to", type)),
                Action("TypeToken", "Set To [int, float, string, boolean]", Quoted(type)),
                Action("DivisionTags", "Set To [list, object]", TagsWithNation(before, shown)));
        changeBeingWritten = "Nation";
        bool nationChanged = (change.Country is not null && change.Country != before.Country) || (change.Side is not null && change.Side != before.Side)
            || change.AsGame.Contains("Nation");
        if (nationChanged && Writes(game, DivisionDetail.Nation))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Nation", ("from", before.Country), ("to", shown.Country)), NationActions(before, shown));
        changeBeingWritten = "Tags";
        // after the nation and type: tags set by hand take the place of those they give
        if (change.Tags is not null && (!change.Tags.SequenceEqual(before.Tags) || change.AsGame.Contains("Tags")) && Writes(game, DivisionDetail.Tags))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Tags", ("from", string.Join(", ", before.Tags)), ("to", string.Join(", ", shown.Tags))),
                Action("DivisionTags", "Set To [list, object]", TagsText(shown.Tags)));
        if (Writes(game, DivisionDetail.Summary)) TextRule(change.Summary, change.AsGame.Contains("Summary") ? null : before.Summary, division, shown, "summary", SummaryProperty, "Summary", "Divisions.Rule.Summary");
        if (Writes(game, DivisionDetail.History)) TextRule(change.History, change.AsGame.Contains("History") ? null : before.History, division, shown, "history", "HistoryTextToken", "History", "Divisions.Rule.History");
        changeBeingWritten = "Standout";
        // also without a change to them, when a unit taken out of the division was one
        if ((!shown.StandoutUnits.SequenceEqual(before.StandoutUnits) || (change.StandoutUnits is not null && change.AsGame.Contains("Standout"))) && Writes(game, DivisionDetail.Standout))
            Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Standout", ("units", string.Join(", ", shown.StandoutUnits.Select(unitName)))),
                Action("StandoutUnits", "Set To [list, object]", UnitList(shown.StandoutUnits)));
        EmblemRules(change, before, shown);
        PhaseAndEconomyRules(change, before, shown);
        // costs other divisions share are not written for a game written in part: theirs would change too
        if (change.Costs is not null && WritesCosts(game, before))
            foreach ((string category, List<int> costs) in change.Costs)
            {
                IReadOnlyList<int> was = before.Costs.GetValueOrDefault(category) ?? [];
                if ((was.SequenceEqual(costs) && !change.AsGame.Contains("Costs:" + category)) || CostKey(before, category) is not string key) continue;
                changeBeingWritten = "Costs:" + category;
                Rule(new JsonObject
                {
                    ["Name"] = Line(shown, "Divisions.Rule.Costs", ("category", category), ("from", Numbers(was)), ("to", Numbers(costs))),
                    ["Kind"] = "Edit",
                    ["Params"] = new JsonObject { ["Scope"] = "constants" },
                    ["Actions"] = new JsonArray(Action(before.CostMatrixName + ActionApplier.PathSeparator + key, "Set To [list, object]", "[" + Numbers(costs) + "]")),
                }, CostsFile, division, "Edit");
            }
    }

    /// <summary>
    /// A cost category's key in a division's costs, as a rule's target names it: WARNO's "Factory/Tanks"; Steel
    /// Division 2's the one its matrix has ("EDefaultFactories / tank"), null when it has none.
    /// </summary>
    private string? CostKey(Division division, string category) =>
        game == GameTitle.SteelDivision2 ? SteelDivisionDivisions.CostKey(division, category) : "Factory/" + category;

    /// <summary>
    /// A new nation, as the game writes it: its code, its side and the tags they give; the side in WARNO's
    /// DivisionCoalition, or in Steel Division 2's DivisionNationalite with the new nation's waving flag.
    /// </summary>
    private JsonObject[] NationActions(Division before, Division shown)
    {
        JsonObject country = Action("CountryId", "Set To [int, float, string, boolean]", Quoted(shown.Country));
        JsonObject tags = Action("DivisionTags", "Set To [list, object]", TagsWithNation(before, shown));
        if (game != GameTitle.SteelDivision2)
            return [country, Action("DivisionCoalition", "Set To [int, float, string, boolean]", "TWargameCoalition/" + shown.Side), tags];
        var actions = new List<JsonObject>
        {
            country,
            Action(SteelDivisionDivisions.SideProperty, "Set To [int, float, string, boolean]", SteelDivisionDivisions.SidePrefix + shown.Side),
            tags,
        };
        // the flag only when the nation changes: a side changed alone keeps the nation's flag
        if (shown.Country != before.Country && before.FlagTextures.Count > 0)
            actions.Add(Action(SteelDivisionDivisions.FlagProperty, "Set To [list, object]",
                SteelDivisionDivisions.FlagText(SteelDivisionDivisions.FlagOf(shown.Country, before, gameDivisions))));
        return [.. actions];
    }

    /// <summary>
    /// The emblem: another of the game's, a rule setting EmblemTexture; a picture of the user's own, that rule and two
    /// on DivisionTextures.ndf (the picture's texture, and its entry in the texture bank). The export copies the picture.
    /// </summary>
    private void EmblemRules(ModDivision change, Division before, Division shown)
    {
        string division = shown.Descriptor;
        if (!change.IsNew) changeBeingWritten = "Emblem";
        if (change.EmblemFile is string file && Writes(game, DivisionDetail.EmblemPicture))
        {
            if (game == GameTitle.SteelDivision2)
            {
                SteelDivisionEmblemRules(shown, file);
                return;
            }
            string texture = "Texture_Division_Emblem_" + CoreName(division);
            string path = EmblemFolder + CoreName(division) + ".png";
            Rule(new JsonObject
            {
                ["Name"] = Line(shown, "Divisions.Rule.EmblemTexture"),
                ["Kind"] = "Add",
                ["Params"] = new JsonObject
                {
                    // TUIResourceTexture itself: WARNO v210942 removed the TUIResourceTexture_Common template, which
                    // only passed its FileName on to a TUIResourceTexture, so older versions read it the same
                    ["Text"] = texture + " is TUIResourceTexture\n(\n    FileName = \"GameData:/" + path + "\"\n)",
                    ["Name"] = "",
                },
            }, TexturesFile, division, "Add");
            Rule(new JsonObject
            {
                ["Name"] = Line(shown, "Divisions.Rule.EmblemBank"),
                ["Kind"] = "Edit",
                ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TBUCKToolAdditionalTextureBank" },
                ["Actions"] = new JsonArray(Action("Textures", "Insert [array]", "LastIndex: (\"" + texture + "\", MAP [(~/ComponentState/Normal, ~/" + texture + ")])")),
            }, TexturesFile, division, "Edit");
            JsonObject picture = Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Emblem", ("picture", Path.GetFileName(file))),
                Action("EmblemTexture", "Set To [int, float, string, boolean]", Quoted(texture)));
            Shows(picture, "Picture");
            ((JsonObject)picture[ArmoryKey]!)[PictureFileKey] = file;
            ((JsonObject)picture[ArmoryKey]!)[PicturePathKey] = path;
            return;
        }
        if (change.EmblemFile is null && change.EmblemTexture is string other && (other != before.EmblemTexture || change.AsGame.Contains("Emblem")) && Writes(game, DivisionDetail.Emblem))
        {
            JsonObject picture = Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.GameEmblem", ("texture", other == "" ? "–" : other)),
                Action("EmblemTexture", "Set To [int, float, string, boolean]", Quoted(other)));
            Shows(picture, "Picture");
            if (shown.EmblemSource is { Length: > 0 } source) ((JsonObject)picture[ArmoryKey]!)[PictureSourceKey] = source;
        }
    }

    /// <summary>
    /// An emblem picture of the user's own in Steel Division 2, as its modding manual says to add one: a texture of its
    /// own of the Modded kind (TUIResourceTexture_CommonModded, as the game's emblems are TUIResourceTexture_Common),
    /// whose FileName is under the mod's AssetsModding folder; its entry in the game's bank of division pictures
    /// (DivisionAdditionalTextureBank); and the division's EmblemTexture naming it. The export copies the picture into
    /// AssetsModding, beside the mod's GameData folder.
    /// </summary>
    private void SteelDivisionEmblemRules(Division shown, string file)
    {
        string division = shown.Descriptor;
        // a name of its own: the game's emblem of the division is named after it already
        string texture = "Texture_Division_Emblem_" + prefix + "_" + CoreName(division);
        string path = SteelDivisionEmblemFolder + prefix + "_" + CoreName(division) + ".png";
        // relative to AssetsModding, with the backslashes the game's own FileNames have
        string fileName = path[(Units.UnitChangeRules.AssetsModdingFolder.Length + 1)..].Replace('/', '\\');
        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.EmblemTexture"),
            ["Kind"] = "Add",
            ["Params"] = new JsonObject
            {
                ["Text"] = "export " + texture + " is TUIResourceTexture_CommonModded\n(\n    FileName = '" + fileName + "'\n)",
                ["Name"] = "",
            },
        }, TexturesFile, division, "Add");
        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.EmblemBank"),
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, SteelDivisionEmblemBank)),
            ["Actions"] = new JsonArray(Action("Textures", "Insert [array]", "LastIndex: (\"" + texture + "\", MAP [(~/ComponentState/Normal, ~/" + texture + ")])")),
        }, TexturesFile, division, "Edit");
        JsonObject picture = Edit(DivisionsFile, division, Line(shown, "Divisions.Rule.Emblem", ("picture", Path.GetFileName(file))),
            Action("EmblemTexture", "Set To [int, float, string, boolean]", Quoted(texture)));
        Shows(picture, "Picture");
        ((JsonObject)picture[ArmoryKey]!)[PictureFileKey] = file;
        ((JsonObject)picture[ArmoryKey]!)[PicturePathKey] = path;
    }

    /// <summary>Steel Division 2's bank of division pictures, at the end of DivisionTextures.ndf, which names each texture a division's EmblemTexture may give.</summary>
    private const string SteelDivisionEmblemBank = "DivisionAdditionalTextureBank";

    /// <summary>Where the Armory puts Steel Division 2 emblems of the user's own, in the mod's AssetsModding folder.</summary>
    public const string SteelDivisionEmblemFolder = Units.UnitChangeRules.AssetsModdingFolder + "/Division/Emblem/";

    // ---- the units of a division ----

    /// <summary>
    /// The units the mod changes in a division: each unit taken out, added, or changed (a rule for each value that
    /// changed). <paramref name="before"/> is the division as its rule in the file has it.
    /// </summary>
    /// <param name="notTheGames">The units taken out that the game's division does not have (<see cref="TakenOutOfOthers"/>).</param>
    private void UnitRules(Division before, Division shown, string ruleName, IReadOnlyList<string> notTheGames)
    {
        string division = shown.Descriptor;
        foreach (string gone in before.Units.Select(unit => unit.Unit).Where(unit => !shown.Units.Any(each => each.Unit == unit)).Concat(notTheGames))
        {
            changeBeingWritten = "UnitOut:" + gone;
            Rule(new JsonObject
            {
                ["Name"] = Line(shown, gone, "Divisions.Rule.UnitTakenOut"),
                ["Kind"] = "Remove",
                ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, ruleName), Condition("UnitDescriptor", UnitReference(gone))),
                ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TDeckUniteRule" },
            }, RulesFile, division, "Remove");
        }
        foreach (DivisionUnit unit in shown.Units)
        {
            DivisionUnit? was = before.Units.FirstOrDefault(each => each.Unit == unit.Unit);
            changeBeingWritten = (was is null ? "UnitIn:" : "Unit:") + unit.Unit;
            if (was is null) AddedUnitRule(division, shown, ruleName, unit);
            else ChangedUnitRules(division, shown, ruleName, was, unit);
        }
    }

    /// <summary>
    /// The units a change takes out of a game division that only other rules put into it: taken out by a rule too, which does
    /// nothing where those do not run.
    /// </summary>
    private static List<string> TakenOutOfOthers(ModDivision change, Division game) =>
        !change.KeepsUnits ? [] : [.. change.Removed.Where(unit => !game.Units.Any(each => each.Unit == unit)).Distinct(StringComparer.Ordinal)];

    /// <summary>A unit put in a division: its whole line inserted at the end of the division's list.</summary>
    private void AddedUnitRule(string division, Division shown, string ruleName, DivisionUnit unit) =>
        Edit(RulesFile, ruleName, Line(shown, unit.Unit, "Divisions.Rule.UnitAdded", ("cards", unit.Cards), ("units", unit.UnitsPerCard ?? 0)),
            Action("UnitRuleList", "Insert [array]", "LastIndex: " + UnitLine(unit)), forDivision: division);

    /// <summary>A unit the division has already, changed: a rule for each of its values that changed.</summary>
    private void ChangedUnitRules(string division, Division shown, string ruleName, DivisionUnit was, DivisionUnit unit)
    {
        void Set(string textName, object? from, object? to, params JsonObject[] actions)
        {
            // the value's own change, named as its text is: "Unit:Descriptor_Unit_X:Cards"
            changeBeingWritten = "Unit:" + unit.Unit + ":" + textName.Split('.')[^1];
            Rule(new JsonObject
            {
                ["Name"] = Line(shown, unit.Unit, textName, ("from", from), ("to", to)),
                ["Kind"] = "Edit",
                ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, ruleName), Condition("UnitDescriptor", UnitReference(unit.Unit))),
                ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TDeckUniteRule" },
                ["Actions"] = new JsonArray(actions),
            }, RulesFile, division, "Edit");
        }
        if (unit.Cards != was.Cards)
            Set("Divisions.Rule.Cards", was.Cards, unit.Cards, Action("MaxPackNumber", "Set To [int, float, string, boolean]", Whole(unit.Cards)));
        if (unit.UnitsPerCard is int perCard && perCard != was.UnitsPerCard)
            Set("Divisions.Rule.UnitsPerCard", was.UnitsPerCard, perCard, Action("NumberOfUnitInPack", "Set To [int, float, string, boolean]", Whole(perCard)));
        if (!unit.VeterancyMultipliers.SequenceEqual(was.VeterancyMultipliers))
            Set("Divisions.Rule.Veterancy", Decimals(was.VeterancyMultipliers), Decimals(unit.VeterancyMultipliers),
                Action("NumberOfUnitInPackXPMultiplier", "Set To [list, object]", "[" + Decimals(unit.VeterancyMultipliers) + "]"));
        if (unit.AvailableWithoutTransport != was.AvailableWithoutTransport)
            Set("Divisions.Rule.NoTransport", YesOrNo(was.AvailableWithoutTransport), YesOrNo(unit.AvailableWithoutTransport),
                Action("AvailableWithoutTransport", "Set To [int, float, string, boolean]", unit.AvailableWithoutTransport ? "True" : "False"));
        if (!unit.Transports.SequenceEqual(was.Transports))
        {
            // the list is set where the unit has one, and added where it has none (a unit that needed no transport)
            string list = UnitList(unit.Transports);
            Set("Divisions.Rule.Transports", Names(was.Transports), Names(unit.Transports),
                Action("AvailableTransportList", "Set To [list, object]", list), Action("AvailableTransportList", "Add Property", list));
        }
    }

    // ---- a new division ----

    /// <summary>
    /// A new division: its descriptor, its name, its emblem, its costs, its deck number, and its unit list, each unit put
    /// in. The descriptor and the unit list are made by copying another division's as a frame (a Clone rule), as the
    /// rules after them can only change a descriptor that is copied, not one added; every value of the copy is then
    /// set as the new division's own, so nothing of the other division is left: its texts are given tokens of their own
    /// and its list of units is emptied.
    /// </summary>
    private void NewDivision(ModDivision change, Division start, Division shown)
    {
        if (game == GameTitle.SteelDivision2)
        {
            SteelDivisionNewDivision(change, start, shown);
            return;
        }
        string division = shown.Descriptor;
        // a new division's rules go together: one alone would leave the division half made
        changeBeingWritten = "New";
        string ruleName = shown.RuleName;
        string costName = "MatrixCostName_" + shown.CfgName;
        var actions = new JsonArray(
                Action("CfgName", "Set To [int, float, string, boolean]", "'" + shown.CfgName + "'"),
                Action("InterfaceOrder", "Set To [int, float, string, boolean]", Decimal(shown.ListOrder)),
                Action("DivisionCoalition", "Set To [int, float, string, boolean]", "TWargameCoalition/" + shown.Side),
                Action("DivisionTags", "Set To [list, object]", TagsText(shown.Tags)),
                Action("MaxActivationPoints", "Set To [int, float, string, boolean]", Whole(shown.ActivationPoints ?? NewDivisionStart.WarnoActivationPoints)),
                Action("DivisionRule", "Set To [int, float, string, boolean]", ruleName),
                Action("CostMatrix", "Set To [int, float, string, boolean]", costName),
                Action("TypeToken", "Set To [int, float, string, boolean]", Quoted(shown.TypeToken)),
                Action("CountryId", "Set To [int, float, string, boolean]", Quoted(shown.Country)),
                Action("StandoutUnits", "Set To [list, object]", UnitList(shown.StandoutUnits)),
                // its summary and history, under tokens of its own (the export writes their texts into UNITS.csv)
                Action("SummaryTextToken", "Set To [int, float, string, boolean]", Quoted(TextToken(division, "summary"))),
                Action("HistoryTextToken", "Set To [int, float, string, boolean]", Quoted(TextToken(division, "history"))));
        // a picture of the user's own is set by its picture rule alone (EmblemRules): set here too, that rule changed
        // nothing and was listed as a rule that did not run
        if (change.EmblemFile is null) actions.Add(Action("EmblemTexture", "Set To [int, float, string, boolean]", Quoted(shown.EmblemTexture)));
        JsonObject clone = Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.NewDivision"),
            ["Kind"] = "Clone",
            ["Params"] = new JsonObject { ["Source"] = start.Descriptor, ["NewName"] = division },
            ["Actions"] = actions,
        }, DivisionsFile, division, "Clone");
        // its summary and history, for the export's UNITS.csv: never left to the game to find empty
        ((JsonObject)clone[ArmoryKey]!)[TextsKey] = new JsonObject
        {
            [TextToken(division, "summary")] = shown.Summary,
            [TextToken(division, "history")] = shown.History,
        };
        NameRule(division, shown.Name, Line(shown, "Divisions.Rule.Name", ("name", shown.Name)));
        if (change.EmblemFile is not null) EmblemRules(change, start, shown);

        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.NewCosts"),
            ["Kind"] = "Add",
            ["Params"] = new JsonObject { ["Text"] = CostMatrixText(costName, withTabRows(shown).Costs), ["Name"] = "" },
        }, CostsFile, division, "Add");
        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.DeckNumber", ("number", change.DeckNumber)),
            ["Kind"] = "Edit",
            ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TDeckSerializerEntries" },
            ["Actions"] = new JsonArray(Action("DivisionIds", "Insert [array]", "LastIndex: (" + division + ", " + Whole(change.DeckNumber ?? 0) + ")")),
        }, DeckNumbersFile, division, "Edit");

        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.NewUnitList"),
            ["Kind"] = "Clone",
            ["Params"] = new JsonObject { ["Source"] = start.RuleName, ["NewName"] = ruleName },
        }, RulesFile, division, "Clone");
        if (change.Generation is DivisionGeneration generation)
        {
            GeneratedUnitListRule(change, shown, ruleName, generation);
            if (change.BattlegroupGeneration is not null && !change.BattlegroupOff) GeneratedBattlegroupRules(change, shown);
            else if (shown.Battlegroup is Battlegroup fixedCards) NewBattlegroupRules(shown, fixedCards);
            return;
        }
        Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.EmptyUnitList"),
            ["Kind"] = "Remove",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, ruleName)),
            ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TDeckUniteRule" },
        }, RulesFile, division, "Remove");
        foreach (DivisionUnit unit in shown.Units) AddedUnitRule(division, shown, ruleName, unit);
        if (shown.Battlegroup is Battlegroup battlegroup) NewBattlegroupRules(shown, battlegroup);
    }

    /// <summary>
    /// A generated division's units: one rule that sets its whole unit list, made by the export each time from the files
    /// on the Files tab (<see cref="GeneratedUnitLists.Fill"/>), with the user's own changes on top. The rule keeps the
    /// division's entry for that; its value is left empty until then.
    /// </summary>
    private void GeneratedUnitListRule(ModDivision change, Division shown, string ruleName, DivisionGeneration generation)
    {
        JsonObject rule = Edit(RulesFile, ruleName, Line(shown, "Divisions.Rule.GeneratedUnits", ("how", generation.Describe(texts))),
            Action("UnitRuleList", "Set To [list, object]", GeneratedUnitLists.NotYetMade), forDivision: shown.Descriptor);
        ((JsonObject)rule[ArmoryKey]!)[GeneratedDivisionKey] = change.ToJson();
    }

    /// <summary>
    /// A generated battlegroup: its deck and its cards the game does not have, both added by the export once it has
    /// made the cards from the division's units (<see cref="GeneratedBattlegroups.Fill"/>); empty until then. Each rule
    /// keeps the division's entry for that, and the deck's name token, its text kept for the export's UNITS.csv.
    /// </summary>
    private void GeneratedBattlegroupRules(ModDivision change, Division shown)
    {
        string division = shown.Descriptor;
        string token = TextToken(division, "battlegroup");
        string name = change.BattlegroupName != "" ? change.BattlegroupName : texts.Get("Divisions.Battlegroup.DefaultName", ("division", shown.Name));
        string how = texts.Get(BattlegroupGeneration.TextNamesOf(change.BattlegroupGeneration!.ReadySetting).Name);
        JsonObject deck = Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.GeneratedBattlegroup", ("name", name), ("how", how)),
            ["Kind"] = "Add",
            ["Params"] = new JsonObject { ["Text"] = "", ["Name"] = "" },
        }, DecksFile, division, "Add");
        ((JsonObject)deck[ArmoryKey]!)[TextsKey] = new JsonObject { [token] = name };
        ((JsonObject)deck[ArmoryKey]!)[GeneratedBattlegroupKey] = GeneratedBattlegroups.PartJson(change, GeneratedBattlegroups.DeckPart, token);
        JsonObject cards = Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.GeneratedCards", ("name", name)),
            ["Kind"] = "Add",
            ["Params"] = new JsonObject { ["Text"] = "", ["Name"] = "" },
        }, CardsFile, division, "Add");
        ((JsonObject)cards[ArmoryKey]!)[GeneratedBattlegroupKey] = GeneratedBattlegroups.PartJson(change, GeneratedBattlegroups.CardsPart, token);
    }

    /// <summary>A new division's costs, written as the game writes them, its categories A to Z.</summary>
    private static string CostMatrixText(string name, IReadOnlyDictionary<string, IReadOnlyList<int>> costs) =>
        name + " is MAP\n[\n" + string.Concat(costs.OrderBy(cost => cost.Key, StringComparer.Ordinal)
            .Select(cost => "    (Factory/" + cost.Key + ", [" + Numbers(cost.Value) + "]),\n")) + "]";

    // ---- the Official Battlegroup ----

    /// <summary>
    /// A game division's Official Battlegroup changed: its name, a rule giving its deck a name token of its own (its
    /// text kept for the export's UNITS.csv); its cards, the cards the game does not have added to DeckPacks.ndf, and
    /// the deck's list of cards set whole, as their order is the battlegroup's.
    /// </summary>
    private void BattlegroupRules(ModDivision change, Division game, Division shown)
    {
        // switched off or deleted: the game's deck is taken out of Decks.ndf (nothing else in the game names it). The
        // deck is a descriptor of its own there, so the rule removes the descriptor: a Remove on a type only takes
        // objects out of lists, and matched nothing
        if (change.BattlegroupOff && game.Battlegroup is Battlegroup off)
        {
            changeBeingWritten = "BattlegroupOff";
            Rule(new JsonObject
            {
                ["Name"] = Line(shown, "Divisions.Rule.BattlegroupOff", ("name", off.Name)),
                ["Kind"] = "Remove",
                ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, off.Descriptor)),
            }, DecksFile, shown.Descriptor, "Remove");
            return;
        }
        if (game.Battlegroup is not Battlegroup before || shown.Battlegroup is not Battlegroup after) return;
        string division = shown.Descriptor;
        changeBeingWritten = "BattlegroupName";
        if (change.BattlegroupName != "" && (change.BattlegroupName != before.Name || change.AsGame.Contains("BattlegroupName")))
        {
            string token = TextToken(division, "battlegroup");
            JsonObject rule = Edit(DecksFile, before.Descriptor, Line(shown, "Divisions.Rule.BattlegroupName", ("from", before.Name), ("to", after.Name)),
                [Action("DeckName", "Set To [int, float, string, boolean]", Quoted(token))], forDivision: division);
            ((JsonObject)rule[ArmoryKey]!)[TextsKey] = new JsonObject { [token] = after.Name };
        }
        changeBeingWritten = "Battlegroup";
        if (change.BattlegroupCards is not null && (!change.BattlegroupCards.SequenceEqual(before.Cards) || change.AsGame.Contains("Battlegroup")))
        {
            NewCardRules(shown, after.Cards);
            Edit(DecksFile, before.Descriptor, Line(shown, "Divisions.Rule.Battlegroup", ("from", before.Cards.Count), ("to", after.Cards.Count)),
                [Action("DeckPackList", "Set To [list, object]", CardList(after.Cards))], forDivision: division);
        }
    }

    /// <summary>
    /// A new division's Official Battlegroup, once it has cards: the cards the game does not have, and the deck, added
    /// with a name token of its own (its text kept for the export's UNITS.csv).
    /// </summary>
    private void NewBattlegroupRules(Division shown, Battlegroup battlegroup)
    {
        string division = shown.Descriptor;
        NewCardRules(shown, battlegroup.Cards);
        string token = TextToken(division, "battlegroup");
        string name = battlegroup.Name != "" ? battlegroup.Name : texts.Get("Divisions.Battlegroup.DefaultName", ("division", shown.Name));
        JsonObject rule = Rule(new JsonObject
        {
            ["Name"] = Line(shown, "Divisions.Rule.NewBattlegroup", ("name", name), ("cards", battlegroup.Cards.Count)),
            ["Kind"] = "Add",
            ["Params"] = new JsonObject { ["Text"] = DeckText(battlegroup.Descriptor, division, token, battlegroup.Cards), ["Name"] = "" },
        }, DecksFile, division, "Add");
        ((JsonObject)rule[ArmoryKey]!)[TextsKey] = new JsonObject { [token] = name };
    }

    /// <summary>Each card the game's DeckPacks.ndf does not have, added to it once, written as the game writes its own.</summary>
    private void NewCardRules(Division shown, IEnumerable<BattlegroupCard> cards)
    {
        foreach (BattlegroupCard card in cards)
        {
            if (!cardsInFile.Add(card.PackName)) continue;
            string title = card.Transport is string transport
                ? Line(shown, card.Unit, "Divisions.Rule.NewCardInTransport", ("level", card.Veterancy), ("transport", unitName(transport)))
                : Line(shown, card.Unit, "Divisions.Rule.NewCard", ("level", card.Veterancy));
            Rule(new JsonObject
            {
                ["Name"] = title,
                ["Kind"] = "Add",
                ["Params"] = new JsonObject { ["Text"] = CardText(card), ["Name"] = "" },
            }, CardsFile, shown.Descriptor, "Add");
        }
    }

    /// <summary>A card of DeckPacks.ndf: its veterancy (left out at the lowest, as the game does), transport, unit and count.</summary>
    internal static string CardText(BattlegroupCard card)
    {
        var lines = new List<string> { card.PackName + " is DeckPackDescriptor", "(" };
        if (card.Veterancy > 0) lines.Add("    Xp = " + Whole(card.Veterancy));
        if (card.Transport is string transport) lines.Add("    Transport = " + UnitReference(transport));
        lines.Add("    Unit = " + UnitReference(card.Unit));
        lines.Add("    Number = " + Whole(card.Number));
        lines.Add(")");
        return string.Join("\n", lines);
    }

    /// <summary>A new division's deck in Decks.ndf, written as the game writes its own.</summary>
    internal static string DeckText(string deck, string division, string nameToken, IEnumerable<BattlegroupCard> cards) =>
        "export " + deck + " is TDeckDescriptor\n(\n    DeckDivision = $/GFX/Division/" + division + "\n    DeckName = " + Quoted(nameToken)
        + "\n    DeckPackList =\n    [\n" + string.Concat(cards.Select(card => "        ~/" + card.PackName + ",\n")) + "    ]\n)";

    /// <summary>A deck's list of cards: [~/Descriptor_Deck_Pack_A, ~/Descriptor_Deck_Pack_B].</summary>
    private static string CardList(IEnumerable<BattlegroupCard> cards) => "[" + string.Join(", ", cards.Select(card => "~/" + card.PackName)) + "]";

    // ---- names ----

    /// <summary>
    /// A name: a rule giving the division a name token of its own, its text kept for the export's UNITS.csv. The
    /// game's own token is not reused, so the game's text for it stays as it is.
    /// </summary>
    private void NameRule(string division, string name, string title)
    {
        string token = NameToken(division);
        JsonObject rule = Edit(DivisionsFile, division, title,
            Action("DivisionName", "Set To [int, float, string, boolean]", "'" + token + "'"),
            Action("DescriptionHintTitleToken", "Set To [int, float, string, boolean]", "'" + token + "'"));
        Shows(rule, "Name");
        ((JsonObject)rule[ArmoryKey]!)[NameTextKey] = name;
    }

    /// <summary>
    /// A text the change gives a game division (its summary or history): a rule giving it a token of its own, the text
    /// kept for the export's UNITS.csv. The game's token is not reused, so the game's text for it stays as it is.
    /// </summary>
    private void TextRule(string? text, string? was, string division, Division shown, string kind, string target, string change, string title)
    {
        if (text is null || text == was) return;
        changeBeingWritten = change;
        string token = TextToken(division, kind);
        JsonObject rule = Edit(DivisionsFile, division, Line(shown, title), Action(target, "Set To [int, float, string, boolean]", Quoted(token)));
        ((JsonObject)rule[ArmoryKey]!)[TextsKey] = new JsonObject { [token] = text };
    }

    /// <summary>
    /// A division's name token, as the game's are: ten capital letters, made from its descriptor, so it is the same
    /// at every export.
    /// </summary>
    public static string NameToken(string division) => TextToken(division, "name");

    /// <summary>A token for one of a division's texts ("name", "summary", "history"), made as <see cref="NameToken"/> is.</summary>
    public static string TextToken(string division, string text)
    {
        string hex = StableGuid.From(division + "|" + text).Replace("GUID:{", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        // each hexadecimal digit as a letter from A to P
        return "EZ" + string.Concat(hex.Take(8).Select(digit => (char)('A' + Convert.ToInt32(digit.ToString(), 16))));
    }

    // ---- making rules ----

    /// <summary>A group heading for a division's rules.</summary>
    private void Group(string divisionName) => rules.Add(new JsonObject
    {
        ["Name"] = divisionName,
        ["Kind"] = "Group",
        ["Enabled"] = true,
        ["LogicGate"] = "All",
        ["Conditions"] = new JsonArray(),
        ["Actions"] = new JsonArray(),
        ["Params"] = new JsonObject(),
        [ArmoryKey] = new JsonObject { [ShowsKey] = "Group" },
    });

    /// <summary>An Edit rule on one descriptor, by its title, for one file; it is returned to add to.</summary>
    private JsonObject Edit(string file, string descriptor, string name, params JsonObject[] actions) =>
        Edit(file, descriptor, name, actions, forDivision: null);

    private JsonObject Edit(string file, string descriptor, string name, JsonObject action, string forDivision) =>
        Edit(file, descriptor, name, [action], forDivision);

    private JsonObject Edit(string file, string descriptor, string name, JsonObject[] actions, string? forDivision) =>
        Rule(new JsonObject
        {
            ["Name"] = name,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
            ["Actions"] = new JsonArray(actions),
        }, file, forDivision ?? descriptor, "Edit");

    /// <summary>Adds a rule with what every rule has, and what the Armory knows of it; it is returned to add to.</summary>
    private JsonObject Rule(JsonObject rule, string file, string division, string shows)
    {
        rule["Enabled"] = true;
        rule["LogicGate"] = "All";
        rule["Conditions"] ??= new JsonArray();
        rule["Actions"] ??= new JsonArray();
        rule["Params"] ??= new JsonObject();
        rule[ArmoryKey] = new JsonObject { [FileKey] = file, [DivisionKey] = division, [ShowsKey] = shows, [ChangeKey] = changeBeingWritten, [LockedKey] = true };
        rules.Add(rule);
        return rule;
    }

    private static void Shows(JsonObject rule, string what) => ((JsonObject)rule[ArmoryKey]!)[ShowsKey] = what;

    /// <summary>A condition that a value is equal to another, as the mod file keeps it.</summary>
    internal static JsonObject Condition(string operand, string value) => new()
    {
        ["Name"] = "", ["Operand"] = operand, ["Operator"] = "Is Equal To", ["Value"] = value, ["ManualOverride"] = false, ["CustomOperand"] = "",
    };

    /// <summary>An action, without a comment, as the mod file keeps it.</summary>
    internal static JsonObject Action(string target, string op, string value) => new()
    {
        ["Name"] = "", ["Target"] = target, ["Operator"] = op, ["Value"] = value, ["ManualOverride"] = false, ["CustomTarget"] = "",
        ["Comment"] = new JsonObject { ["Enabled"] = false, ["Text"] = "", ["IncludeTimestamp"] = false, ["IncludeOriginalValue"] = false, ["IncludeMod"] = false },
    };

    // ---- writing values ----

    /// <summary>A unit's whole line in a division's list, on one line.</summary>
    internal static string UnitLine(DivisionUnit unit)
    {
        var parts = new List<string>
        {
            "UnitDescriptor = " + UnitReference(unit.Unit),
            "AvailableWithoutTransport = " + (unit.AvailableWithoutTransport ? "True" : "False"),
        };
        if (unit.Transports.Count > 0) parts.Add("AvailableTransportList = " + UnitList(unit.Transports));
        parts.Add("MaxPackNumber = " + Whole(unit.Cards));
        parts.Add("NumberOfUnitInPack = " + Whole(unit.UnitsPerCard ?? 1));
        parts.Add("NumberOfUnitInPackXPMultiplier = [" + Decimals(unit.VeterancyMultipliers) + "]");
        return "TDeckUniteRule ( " + string.Join(" ", parts) + " )";
    }

    /// <summary>A unit as the division files point at it: $/GFX/Unit/Descriptor_Unit_X.</summary>
    private static string UnitReference(string unit) => "$/GFX/Unit/" + unit[(unit.LastIndexOf('/') + 1)..];

    private static string UnitList(IEnumerable<string> units) => "[" + string.Join(", ", units.Select(UnitReference)) + "]";

    /// <summary>
    /// The division's tags with its nation, side and type in place of those it started from, the rest kept:
    /// ['DEFAULT', 'US', 'NATO', 'ARMORED']; Steel Division 2's front with the new nation. A type of none leaves no
    /// type tag.
    /// </summary>
    private string TagsWithNation(Division before, Division shown) =>
        TagsText(ModDivision.TagsWith(before, shown.Country, shown.Side, shown.TypeToken, Fronts));

    /// <summary>Each nation's one front in the game's divisions (<see cref="SteelDivisionDivisions.FrontsOf"/>).</summary>
    private IReadOnlyDictionary<string, string> Fronts => fronts ??= SteelDivisionDivisions.FrontsOf(gameDivisions);

    private Dictionary<string, string>? fronts;

    /// <summary>Tags as the game writes them: ['DEFAULT', 'US', 'NATO'].</summary>
    private static string TagsText(IEnumerable<string> tags) => "[" + string.Join(", ", tags.Select(tag => "'" + tag + "'")) + "]";

    private static string Quoted(string text) => "\"" + text + "\"";
    private static string Whole(int? number) => (number ?? 0).ToString(CultureInfo.InvariantCulture);
    private static string Numbers(IEnumerable<int> numbers) => string.Join(", ", numbers.Select(number => Whole(number)));

    /// <summary>A number as the game writes decimals: always with one decimal at least, "1.0", "0.34".</summary>
    private static string Decimal(double? number) => (number ?? 0).ToString("0.0##############", CultureInfo.InvariantCulture);
    private static string Decimals(IEnumerable<double> numbers) => string.Join(", ", numbers.Select(number => Decimal(number)));

    private string Names(IEnumerable<string> units) => units.Any() ? string.Join(", ", units.Select(unitName)) : "–";
    private string YesOrNo(bool value) => texts.Get(value ? "Divisions.Rule.Yes" : "Divisions.Rule.No");

    /// <summary>A division's descriptor without its "Descriptor_Deck_Division_" and "_multi": "US_3rd_Arm".</summary>
    private static string CoreName(string division)
    {
        string core = division.StartsWith("Descriptor_Deck_Division_", StringComparison.Ordinal) ? division["Descriptor_Deck_Division_".Length..] : division;
        return core.EndsWith("_multi", StringComparison.Ordinal) ? core[..^"_multi".Length] : core;
    }

    // ---- naming rules ----

    /// <summary>A rule's name for a change to a division: "16DE PANTSERDIVISION: activation points 45 → 50".</summary>
    private string Line(Division division, string what, params (string Name, object? Value)[] blanks) =>
        division.Name + ": " + texts.Get(what, blanks);

    /// <summary>A rule's name for a change to a unit in a division: "16DE PANTSERDIVISION · PIONIERS: cards 2 → 3".</summary>
    private string Line(Division division, string unit, string what, params (string Name, object? Value)[] blanks) =>
        division.Name + " · " + unitName(unit) + ": " + texts.Get(what, blanks);
}
