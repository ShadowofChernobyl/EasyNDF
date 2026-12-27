using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Engine.Rules;
using static EasyNdf.Data.Divisions.DivisionChangeRules;

namespace EasyNdf.Data.Units;

/// <summary>
/// The mod's units as ordinary rules, for its "Units" Armory preset, under a group for each unit. First its changes to
/// the game's own units: an Edit rule giving the unit the values the user changed. Then the units it adds: a Clone rule
/// that copies the unit it is made from in UniteDescriptor.ndf and gives the copy its own values, and a rule giving it a
/// deck number. A card picture of the user's own gets a rule adding it to the game's list of unit pictures. Like the
/// divisions' rules (<see cref="DivisionChangeRules"/>), they are made again whenever the mod's units change, are
/// locked, and are run by the export like any rule.
/// </summary>
public sealed class UnitChangeRules
{
    /// <summary>The key, under <see cref="DivisionChangeRules.ArmoryKey"/>, of the unit a rule is for, by its descriptor.</summary>
    public const string UnitKey = "Unit";

    /// <summary>The key, under <see cref="DivisionChangeRules.ArmoryKey"/>, of the mod's specialties whose changes to the unit a rule writes, by their code names.</summary>
    private const string SpecialtiesKey = "Specialties";

    /// <summary>
    /// The files a unit the mod adds is written into, by what they hold. The units file is TacticalUnits.ndf from WARNO
    /// v210942 on (<see cref="UnitsFileOf"/>).
    /// </summary>
    public const string UnitsFile = "UniteDescriptor.ndf", PicturesFile = "ButtonTexturesUnites.ndf", LoadoutsFile = "WeaponDescriptor.ndf";

    /// <summary>
    /// The file a game's units are in, and a unit the mod adds is written into: TacticalUnits.ndf when the game's units
    /// were read from it (WARNO v210942 on), else <see cref="UnitsFile"/>.
    /// </summary>
    /// <param name="game">The game's units.</param>
    public static string UnitsFileOf(IEnumerable<Unit> game) =>
        game.Any(unit => unit.File == UnitReader.TacticalUnitsFile) ? UnitReader.TacticalUnitsFile : UnitsFile;

    /// <summary>Where the game keeps its units' card pictures, under GameData; a picture of the user's own goes in its side's folder there.</summary>
    public const string PictureFolder = "Assets/2D/Interface/Common/UnitsIcons/";

    /// <summary>
    /// What the Armory keeps of a rule (its <see cref="DivisionChangeRules.ChangeKey"/>): "New" for the rules of a unit
    /// the mod adds, "Edit" for those of its changes to one of the game's units, "DeckNumber" for the number for deck
    /// codes it gives a unit its rules add (<see cref="Mod.UnitDeckNumbers"/>).
    /// </summary>
    public const string NewChange = "New", EditChange = "Edit", DeckNumberChange = "DeckNumber";

    /// <summary>The operator that sets a single value, such as a number or a text.</summary>
    private const string SetValue = "Set To [int, float, string, boolean]";

    /// <summary>
    /// The games whose every Armory change to units is written as rules: new units, and a unit's name, picture,
    /// weapons and values. The other games get only the values of their own units (<see cref="Writes"/>).
    /// </summary>
    private static readonly IReadOnlyList<GameTitle> GamesWrittenInFull = [GameTitle.Warno];

    /// <summary>
    /// What only <see cref="GamesWrittenInFull"/> get written: nothing now. Steel Division 2's names are written into
    /// its MODDING.csv (<see cref="DivisionExtras.NamesFileOf"/>), its loadouts in its own forms
    /// (<see cref="Weapons.LoadoutRules"/>), all but a number of a weapon at one place, which it does not have, and a
    /// picture of the user's own as a texture of the Modded kind with its file under the mod's AssetsModding folder
    /// (<see cref="SteelDivisionPictureRules"/>). Its new units need more files than WARNO's (see the Steel Division 2
    /// notes).
    /// </summary>
    private static readonly IReadOnlyList<string> FieldsWrittenInFullOnly = [];

    /// <summary>Whether the Armory can write a change to one of a unit's values (<see cref="UnitField"/>) for a game.</summary>
    public static bool Writes(GameTitle game, string field) => GamesWrittenInFull.Contains(game) || !FieldsWrittenInFullOnly.Contains(field);

    /// <summary>
    /// Whether the Armory can add units (new ones and duplicates) to a mod of a game: WARNO, and Steel Division 2, whose
    /// new units are written in the other files it keeps each unit in too (<see cref="SteelDivisionNewUnitRules"/>).
    /// </summary>
    public static bool AddsUnits(GameTitle game) => GamesWrittenInFull.Contains(game) || game == GameTitle.SteelDivision2;

    /// <summary>
    /// Whether the Armory can write every one of a mod's changes as rules for its game: for WARNO, always; for a game
    /// written in part, only when the mod changes nothing but its own units', weapons' and divisions' values, those the
    /// Armory writes for it (no new divisions, units or weapons, numbers for deck codes, names or pictures of units,
    /// nor units in divisions: see <see cref="DivisionChangeRules.WritesEverythingOf"/>).
    /// </summary>
    public static bool WritesEverythingOf(Mod mod)
    {
        if (GamesWrittenInFull.Contains(mod.Game)) return true;
        if (!AddsUnits(mod.Game) && (mod.Units.Count > 0 || mod.UnitDeckNumbers.Count > 0)) return false;
        if (mod.Weapons.Count > 0 && !Weapons.WeaponChangeRules.AddsWeapons(mod.Game)) return false;
        if (!mod.Weapons.All(copy => copy.FieldsGiven().All(field => Weapons.WeaponChangeRules.Writes(mod.Game, field)))) return false;
        if (!mod.Divisions.All(entry => DivisionChangeRules.WritesEverythingOf(entry, mod.Game))) return false;
        if (!mod.WeaponEdits.All(edit => edit.FieldsGiven().All(field => Weapons.WeaponChangeRules.Writes(mod.Game, field)))) return false;
        return mod.UnitEdits.All(edit => edit.FieldsChanged().All(field => Writes(mod.Game, field)) && (edit.PictureFile is null || Writes(mod.Game, UnitField.Picture))
            && edit.LoadoutChanges.All(change => Weapons.LoadoutRules.Writes(mod.Game, change.Kind)));
    }

    /// <summary>Whether the mod's mesh pack has its rule: the first unit with model files gives it.</summary>
    private bool packDeclared;

    private readonly TextCatalog texts;
    private readonly IReadOnlyDictionary<string, Weapons.Loadout> loadouts;
    private readonly GameTitle game;
    private readonly JsonArray rules = [];

    /// <summary>The file the units the mod adds are written into (<see cref="UnitsFileOf"/>).</summary>
    private string unitsFile = UnitsFile;

    /// <summary>What a mounted weapon of each weapon is given besides its ammunition (<see cref="Weapons.WeaponChangeRules.MountValuesFor"/>); null for nothing.</summary>
    private Func<string, IReadOnlyList<(string Property, string Value)>>? mountValues;

    /// <summary>Whether a weapon, by its descriptor, is a bomb (<see cref="Weapons.WeaponChangeRules.BombsFor"/>); null when the weapons are not given.</summary>
    private Func<string, bool>? isBomb;

    /// <summary>How many shots a weapon fires a salvo, by its descriptor, with the mod's changes to it; null when the weapons are not given or it is not known.</summary>
    private Func<string, double?>? shotsPerSalvo;

    /// <summary>The game's weapon a weapon is, by its descriptor (<see cref="Weapons.WeaponChangeRules.GameWeaponFor"/>); null when the weapons are not given.</summary>
    private Func<string, Weapons.Weapon?>? gameWeapon;

    /// <summary>How the game shows the weapons its squads and aircraft carry (<see cref="WeaponLooks"/>); null when not known, and nothing is written for them.</summary>
    private WeaponLooks? looks;
    private SteelDivisionLooks? steelDivisionLooks;

    /// <summary>The game's units by descriptor, for the unit whose model another takes.</summary>
    private IReadOnlyDictionary<string, Unit> units = new Dictionary<string, Unit>();

    /// <summary>The mod's specialties that change values or give abilities, by code name (<see cref="SpecialtyEffects.Of"/>).</summary>
    private IReadOnlyDictionary<string, ModSpecialty> specialties = new Dictionary<string, ModSpecialty>();

    /// <summary>The units that get a copy of their list of orders, with the order an ability's button gives, each with that list; and what the copy's name ends with (<see cref="OnOrder.ListsWithoutOrder"/>).</summary>
    private IReadOnlyDictionary<string, string> orderLists = new Dictionary<string, string>();
    private string ownListEnd = "";

    /// <summary>The mod's copies of weapons, each with the weapon it is a copy of, and its name.</summary>
    private IReadOnlyList<Weapons.ModWeapon> modWeapons = [];

    /// <summary>The game's weapons' names, by descriptor, for the rules' notes.</summary>
    private Dictionary<string, string> weaponNames = new(StringComparer.Ordinal);

    private UnitChangeRules(TextCatalog texts, IReadOnlyDictionary<string, Weapons.Loadout>? loadouts, GameTitle? game = null)
    {
        this.texts = texts;
        this.loadouts = loadouts ?? new Dictionary<string, Weapons.Loadout>();
        this.game = game ?? GameTitle.Warno;
    }

    /// <summary>
    /// The rules for the mod's changes to the game's units, then for the units it adds, in the order it keeps them. The
    /// changes come first, so a unit added as a copy of a changed one is copied with the changes, as the Armory shows
    /// it. A change to a unit the game does not have, and a unit made from one (another source chosen), get none; a
    /// unit without a deck number is given one, so the caller saves the mod after. Last come the numbers for deck codes
    /// the mod gives units its rules add (<see cref="Mod.UnitDeckNumbers"/>).
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's units, before the mod's changes.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="loadouts">The game's loadouts by descriptor, for the units whose weapons the mod changes.</param>
    /// <param name="unitName">A unit's name as the Armory shows it, by its descriptor, for the units the mod's rules add; their descriptor when not given.</param>
    /// <param name="weapons">
    /// The game's weapons, before the mod's changes: from WARNO v210942 on, a weapon put in a loadout is given its name,
    /// picture and traits there (<see cref="Weapons.WeaponChangeRules.MountValuesFor"/>). None when not given.
    /// </param>
    /// <param name="looks">
    /// How the game shows the weapons its squads and aircraft carry: a unit given another weapon gets a look of its own
    /// that shows it (<see cref="WeaponLooks"/>). None when not given.
    /// </param>
    /// <param name="steelDivisionLooks">
    /// How Steel Division 2 shows the weapons its vehicles and aircraft fire: a turret added fires and aims as the game's
    /// do (<see cref="SteelDivisionLooks"/>). None when not given.
    /// </param>
    public static JsonArray For(Mod mod, IReadOnlyList<Unit> game, TextCatalog texts, IReadOnlyDictionary<string, Weapons.Loadout>? loadouts = null,
        Func<string, string>? unitName = null, IReadOnlyList<Weapons.Weapon>? weapons = null, WeaponLooks? looks = null, SteelDivisionLooks? steelDivisionLooks = null,
        IReadOnlyDictionary<string, int>? armorLevels = null)
    {
        var byDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in game) byDescriptor.TryAdd(unit.Descriptor, unit);
        var writer = new UnitChangeRules(texts, loadouts, mod.Game)
        {
            unitsFile = UnitsFileOf(game), mountValues = weapons is null ? null : Weapons.WeaponChangeRules.MountValuesFor(mod, weapons),
            isBomb = weapons is null ? null : Weapons.WeaponChangeRules.BombsFor(mod, weapons),
            gameWeapon = weapons is null ? null : Weapons.WeaponChangeRules.GameWeaponFor(mod, weapons),
            looks = looks, steelDivisionLooks = steelDivisionLooks, modWeapons = mod.Weapons, units = byDescriptor,
            shotsPerSalvo = weapons is null ? null : descriptor => WeaponAsChanged(mod, weapons, descriptor)?.ShotsPerSalvo,
        };
        foreach (Weapons.Weapon weapon in weapons ?? []) writer.weaponNames.TryAdd(weapon.Descriptor, weapon.Name);
        var editsWeapons = new HashSet<string>(StringComparer.Ordinal);
        // what the mod's own specialties do to the values of the units that have them, written as their values
        IReadOnlyDictionary<string, ModSpecialty> effects = SpecialtyEffects.Of(mod);
        // a unit whose rule was made editable keeps in it what its specialties did to it then: that is not written a second time
        ILookup<string, string> inRulesByHand = ArmoryPresets.RulesOf(mod).Where(rule => !ArmoryPresets.IsLocked(rule)).Select(rule => rule?[ArmoryKey]).OfType<JsonObject>()
            .Where(armory => armory[SpecialtiesKey] is JsonArray && armory[UnitKey] is not null)
            .SelectMany(armory => ((JsonArray)armory[SpecialtiesKey]!).Select(name => (Unit: (string)armory[UnitKey]!, Name: (string?)name ?? ""))).ToLookup(each => each.Unit, each => each.Name);
        IReadOnlyDictionary<string, ModSpecialty> EffectsOn(string unit) =>
            inRulesByHand.Contains(unit) ? effects.Where(each => !inRulesByHand[unit].Contains(each.Key)).ToDictionary(each => each.Key, each => each.Value, StringComparer.Ordinal) : effects;
        writer.orderLists = OnOrder.ListsWithoutOrder(mod, game);
        if (writer.orderLists.Count > 0) writer.ownListEnd = OnOrder.OwnListEnd(mod);
        foreach (UnitEdit given in mod.UnitEdits)
        {
            writer.specialties = EffectsOn(given.Descriptor);
            // what the Armory cannot write for the mod's game is left out, never written WARNO's way
            UnitEdit edit = byDescriptor.TryGetValue(given.Descriptor, out Unit? startUnit)
                ? SpecialtyEffects.Given(WithoutUnwritten(given, mod.Game), startUnit, writer.specialties, each => each.Copy(), armorLevels)
                : WithoutUnwritten(given, mod.Game);
            if (edit.ChangesNothing || !byDescriptor.TryGetValue(edit.Descriptor, out Unit? gameUnit)) continue;
            writer.Group(edit.Name ?? gameUnit.Name);
            // a change to the unit's weapons alone has no values to write in the unit
            if (edit.Name is not null || edit.PictureFile is not null || edit.OwnModel is { Kind: null } || writer.ValueActions(edit, gameUnit).Count > 0
                || SpecialtyAbilities.ToAdd(edit, gameUnit, writer.specialties).Count > 0) writer.EditRule(edit, gameUnit);
            if (edit.OwnModel is OwnModel editModel) writer.OwnModelRules(edit.Descriptor, edit.Name ?? gameUnit.Name, editModel, EditChange, gameUnit, edit);
            if (edit.PictureFile is string pictureFile)
                writer.PictureRule(edit.Descriptor, edit.Name ?? gameUnit.Name, pictureFile, EditChange, EditedPictureTexture(edit.Descriptor, edit.NamePrefix), EditedPicturePath(edit, gameUnit),
                    edit.Side ?? gameUnit.Side);
            if (writer.LoadoutRules(edit, edit.Descriptor, edit.Name ?? gameUnit.Name, gameUnit.WeaponSet, gameUnit.File, EditChange, gameUnit)) editsWeapons.Add(edit.Descriptor);
        }
        // a game specialty the mod changes reaches every game unit that has it, not only the units the mod changes
        HashSet<string> gameEdits = [.. mod.Specialties.Where(specialty => specialty.EditsGame && effects.ContainsKey(specialty.Name)).Select(specialty => specialty.Name)];
        if (gameEdits.Count > 0)
        {
            HashSet<string> edited = [.. mod.UnitEdits.Select(edit => edit.Descriptor)];
            foreach (Unit unit in byDescriptor.Values.Where(unit => !edited.Contains(unit.Descriptor) && unit.Specialties.Any(gameEdits.Contains)))
            {
                writer.specialties = EffectsOn(unit.Descriptor);
                UnitEdit edit = SpecialtyEffects.Given(new UnitEdit { Descriptor = unit.Descriptor }, unit, writer.specialties, each => each.Copy(), armorLevels);
                if (writer.ValueActions(edit, unit).Count == 0 && SpecialtyAbilities.ToAdd(edit, unit, writer.specialties).Count == 0) continue;
                writer.Group(unit.Name);
                writer.EditRule(edit, unit);
            }
        }
        // new units, and their numbers for deck codes, are written for the games the Armory adds units to only
        if (!AddsUnits(mod.Game)) return writer.rules;
        foreach (ModUnit unit in mod.Units)
        {
            if (!byDescriptor.TryGetValue(unit.MadeFrom, out Unit? madeFrom)) continue;
            // a Steel Division 2 defence is made from another, in its own file; Steel Division 2's other units are all in UniteDescriptor.ndf
            if (mod.Game == GameTitle.SteelDivision2 && madeFrom.File != UnitsFile && !(IsSteelDivisionDefence(madeFrom.Descriptor) && IsSteelDivisionDefence(unit.Descriptor))) continue;
            unit.DeckNumber ??= ModUnit.NextDeckNumber(game, mod);
            writer.Group(unit.Name);
            // the copy is made of the unit as the mod's change leaves it: its values, and the abilities its specialties gave it
            UnitEdit change = WithoutUnwritten(UnitEdit.Of(mod, madeFrom.Descriptor) ?? new UnitEdit { Descriptor = madeFrom.Descriptor }, mod.Game);
            Unit plain = change.Apply(madeFrom);
            writer.specialties = effects;
            List<string> inherited = SpecialtyAbilities.ToAdd(change, madeFrom, EffectsOn(madeFrom.Descriptor));
            writer.CloneRule(SpecialtyEffects.GivenToCopy(unit, plain, SpecialtyEffects.GivenToUnit(change, madeFrom, EffectsOn(madeFrom.Descriptor), armorLevels).Apply(madeFrom), effects, armorLevels),
                madeFrom, plain, inherited);
            if (unit.OwnModel is OwnModel model) writer.OwnModelRules(unit.Descriptor, unit.Name, model, NewChange, madeFrom, unit);
            writer.DeckNumberRule(unit.Descriptor, unit.Name, unit.DeckNumber ?? 0, NewChange);
            if (mod.Game == GameTitle.SteelDivision2) writer.SteelDivisionNewUnitRules(unit, madeFrom);
            if (unit.PictureFile is string pictureFile)
                writer.PictureRule(unit.Descriptor, unit.Name, pictureFile, NewChange, PictureTexture(unit.Descriptor), PicturePath(unit, madeFrom), unit.Side ?? madeFrom.Side);
            // a unit this mod gives weapons of its own is copied with them, so its copy points at that loadout
            string? clonedPointsAt = editsWeapons.Contains(madeFrom.Descriptor) ? Weapons.LoadoutRules.OwnLoadoutName(madeFrom.Descriptor, UnitValues.PrefixOf(mod, madeFrom.Descriptor)) : null;
            writer.LoadoutRules(unit, unit.Descriptor, unit.Name, madeFrom.WeaponSet, writer.FileOfCopy(madeFrom), NewChange, madeFrom, clonedPointsAt);
        }
        foreach ((string descriptor, int number) in mod.UnitDeckNumbers)
        {
            string name = unitName?.Invoke(descriptor) ?? descriptor;
            writer.Group(name);
            writer.DeckNumberRule(descriptor, name, number, DeckNumberChange);
        }
        return writer.rules;
    }

    /// <summary>
    /// A change without the name, picture and weapon changes the Armory cannot write for a game: a copy, the change
    /// itself left as it is; the change itself for a game written in full.
    /// </summary>
    private static UnitEdit WithoutUnwritten(UnitEdit edit, GameTitle game)
    {
        if (GamesWrittenInFull.Contains(game)) return edit;
        UnitEdit kept = edit.Copy();
        if (!Writes(game, UnitField.Name)) kept.Name = null;
        if (!Writes(game, UnitField.Picture)) kept.PictureFile = null;
        if (!Writes(game, UnitField.Weapons)) kept.LoadoutChanges = [];
        // Steel Division 2's vehicles can take another game unit's model (SteelDivisionModelRules), not a model of the user's own
        if (game != GameTitle.SteelDivision2 || edit.OwnModel is not { Kind: null, ModelOf: not null }) kept.OwnModel = null;
        return kept;
    }

    /// <summary>
    /// The file a copy of a unit is written into: the units file, or the file of a unit kept elsewhere, such as WARNO's
    /// FOBs in BuildingDescriptors.ndf. A copy's rule only finds the unit it copies in that unit's own file.
    /// </summary>
    private string FileOfCopy(Unit madeFrom) =>
        madeFrom.File is string file && !UnitReader.SameFile(file, unitsFile) ? file : unitsFile;

    /// <summary>
    /// The unit's descriptor: a copy of the unit it is made from, with new GUIDs, given its own name, and the nation,
    /// role and values the user changed. Nothing else is touched: the copy keeps its weapons and everything its model
    /// expects.
    /// </summary>
    /// <param name="unit">The unit, with what its specialties do.</param>
    /// <param name="madeFrom">The game unit it is made from.</param>
    /// <param name="changed">That unit with the mod's change to it.</param>
    /// <param name="inherited">The abilities the mod's specialties gave that unit, which the copy comes with.</param>
    private void CloneRule(ModUnit unit, Unit madeFrom, Unit changed, IReadOnlyList<string> inherited)
    {
        string token = NameToken(unit.Descriptor);
        // a Steel Division 2 defence has its name and picture in its TDefenseUIModuleDescriptor (Name, Vignette)
        bool defence = IsSteelDivisionDefence(unit.Descriptor);
        var actions = new JsonArray(
            Action("ClassNameForDebug", SetValue, "'" + unit.Descriptor["Descriptor_".Length..] + "'"),
            Action(defence ? "Name" : "NameToken", SetValue, "'" + token + "'"));
        // Steel Division 2's label over the unit on the map names it by a token of its own, the same as the card's
        if (game == GameTitle.SteelDivision2 && !defence) actions.Add(Action("UnitName", SetValue, "'" + token + "'"));
        foreach (JsonObject action in ValueActions(unit, madeFrom)) actions.Add(action);
        foreach (JsonObject action in AbilityActions(unit, changed, inherited)) actions.Add(action);
        // a copy of a unit given the order's list, without the ability itself, has the game's list again
        if (orderLists.TryGetValue(unit.Descriptor, out string? orders)) foreach (JsonObject action in OrderListActions(orders + ownListEnd)) actions.Add(action);
        else if (orderLists.TryGetValue(madeFrom.Descriptor, out string? gameList)) foreach (JsonObject action in OrderListActions(gameList)) actions.Add(action);
        if (unit.PictureFile is not null) actions.Add(Action(defence ? "Vignette" : "ButtonTexture", SetValue, "'" + PictureTexture(unit.Descriptor) + "'"));
        if (unit.OwnModel is OwnModel own) foreach (JsonObject action in OwnModelActions(own, madeFrom)) actions.Add(action);
        if (HasOwnSteelDivisionModel(unit, madeFrom))
            actions.Add(Action("CadavreDescriptor", SetValue, "~/" + WreckPrefix + unit.Descriptor["Descriptor_Unit_".Length..]));
        string what = unit.IsDuplicate ? "Units.Rule.Duplicate" : "Units.Rule.New";
        JsonObject clone = Rule(new JsonObject
        {
            ["Name"] = Line(unit.Name, what, ("unit", madeFrom.Name)),
            ["Kind"] = "Clone",
            ["Params"] = new JsonObject { ["Source"] = unit.MadeFrom, ["NewName"] = unit.Descriptor },
            ["Actions"] = actions,
        }, defence ? madeFrom.File : FileOfCopy(madeFrom), unit.Descriptor, "Clone", NewChange);
        // its name, for the export's UNITS.csv
        ((JsonObject)clone[ArmoryKey]!)[TextsKey] = new JsonObject { [token] = unit.Name };
    }

    /// <summary>The files besides UniteDescriptor.ndf and DeckSerializer.ndf where Steel Division 2 keeps each unit (see <see cref="SteelDivisionNewUnitRules"/>).</summary>
    public const string SteelDivisionUnitListFile = "AllUnitsTactic.ndf", SteelDivisionShowRoomFile = "ShowRoomEquivalence.ndf",
        SteelDivisionProductionButtonsFile = "Generated_CubeActionsUnites.ndf", SteelDivisionUnitTagsFile = "UnitToUnitTag.ndf";

    /// <summary>
    /// A new Steel Division 2 unit in the other files the game keeps every one of its units in (see the format notes,
    /// section 2.4; each of the game's 3,810 units is in all of them): the list of the units a battle loads
    /// (AllUnitsTactic.ndf), the unit the showroom shows for it (ShowRoomEquivalence.ndf: its model's, as it has the
    /// same 3D model, or its own when it has another unit's model), its production button (a copy of its model's in Generated_CubeActionsUnites.ndf, pointed at it,
    /// with its name and picture), and its tag for the AI (UnitToUnitTag.ndf: its model's UNITE_ tag, which the copy
    /// keeps in its own TagSet, so the tag's TagWrapper in TagUnit.ndf is the game's). Its descriptor, number for deck
    /// codes, picture and loadout are written as for any unit.
    /// </summary>
    private void SteelDivisionNewUnitRules(ModUnit unit, Unit madeFrom)
    {
        string title = Line(unit.Name, unit.IsDuplicate ? "Units.Rule.Duplicate" : "Units.Rule.New", ("unit", madeFrom.Name));
        if (IsSteelDivisionDefence(unit.Descriptor))
        {
            SteelDivisionNewDefenceRules(unit, madeFrom, title);
            return;
        }
        string core = unit.Descriptor["Descriptor_Unit_".Length..], modelCore = madeFrom.Descriptor["Descriptor_Unit_".Length..];
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            // the file's one declaration is a list itself ("AllUnitsTactic is [ ... ]"): the rules reach it as a constant
            ["Params"] = new JsonObject { ["Scope"] = "constants" },
            ["Actions"] = new JsonArray(Action("AllUnitsTactic", "Insert [array]", "LastIndex: ~/" + unit.Descriptor)),
        }, SteelDivisionUnitListFile, unit.Descriptor, "Clone", NewChange);
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, "ShowRoomEquivalenceManager")),
            ["Actions"] = new JsonArray(Action("UnitToShowRoomEquivalent", "Insert [array]",
                "LastIndex: ( ~/" + unit.Descriptor + ", ~/" + ShowRoomUnitPrefix + (HasOwnSteelDivisionModel(unit, madeFrom) ? core : modelCore) + " )")),
        }, SteelDivisionShowRoomFile, unit.Descriptor, "Clone", NewChange);
        string token = NameToken(unit.Descriptor);
        var button = new JsonArray(
            Action("CubeActionName", SetValue, "\"CubeAction_ProductionUnit_" + core + "\""),
            Action("ButtonTextToken", SetValue, "\"" + token + "\""),
            Action("HintTitleToken", SetValue, "\"" + token + "\""),
            Action("Descriptor", SetValue, "~/" + unit.Descriptor));
        if (unit.PictureFile is not null) button.Add(Action("BackgroundTexture", SetValue, "\"" + PictureTexture(unit.Descriptor) + "\""));
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Clone",
            ["Params"] = new JsonObject { ["Source"] = "CubeAction_ProductionUnit_" + modelCore, ["NewName"] = "CubeAction_ProductionUnit_" + core },
            ["Actions"] = button,
        }, SteelDivisionProductionButtonsFile, unit.Descriptor, "Clone", NewChange);
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, "UnitToUnitTag")),
            ["Actions"] = new JsonArray(Action("UnitToUnitTag", "Insert [array]", "LastIndex: ( ~/" + unit.Descriptor + ", \"UNITE_" + modelCore + "\" )")),
        }, SteelDivisionUnitTagsFile, unit.Descriptor, "Clone", NewChange);
    }

    /// <summary>The file listing every Steel Division 2 defence a battle loads (AllPlayableDefenses).</summary>
    public const string SteelDivisionDefenceListFile = "AllDefenses.ndf";

    /// <summary>
    /// A new Steel Division 2 defence in the other files the game keeps every one of its defences in: the list of the
    /// defences a battle loads (AllDefenses.ndf) and the unit the showroom shows for it (ShowRoomEquivalence.ndf: its
    /// model's). It has no production button, AI tag or place in AllUnitsTactic.ndf, as the game's have none.
    /// </summary>
    private void SteelDivisionNewDefenceRules(ModUnit unit, Unit madeFrom, string title)
    {
        string modelCore = madeFrom.Descriptor[SteelDivisionDefencePrefix.Length..];
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, "AllDefenses")),
            ["Actions"] = new JsonArray(Action("AllPlayableDefenses", "Insert [array]", "LastIndex: ~/" + unit.Descriptor)),
        }, SteelDivisionDefenceListFile, unit.Descriptor, "Clone", NewChange);
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, "ShowRoomEquivalenceManager")),
            ["Actions"] = new JsonArray(Action("UnitToShowRoomEquivalent", "Insert [array]", "LastIndex: ( ~/" + unit.Descriptor + ", ~/" + ShowRoomUnitPrefix + modelCore + " )")),
        }, SteelDivisionShowRoomFile, unit.Descriptor, "Clone", NewChange);
    }

    /// <summary>
    /// A change to one of the game's units: an Edit rule on its descriptor giving it the name, nation, role, picture
    /// and values the user changed. Nothing else of the unit is touched.
    /// </summary>
    private void EditRule(UnitEdit edit, Unit gameUnit)
    {
        var actions = new JsonArray();
        bool defence = IsSteelDivisionDefence(edit.Descriptor);
        // a Steel Division 2 defence has its name and picture in its TDefenseUIModuleDescriptor (Name, Vignette)
        if (edit.Name is not null) actions.Add(Action(defence ? "Name" : "NameToken", SetValue, "'" + NameToken(edit.Descriptor) + "'"));
        // Steel Division 2's label over the unit on the map names it by a token of its own, the same as the card's
        if (edit.Name is not null && game == GameTitle.SteelDivision2 && !defence) actions.Add(Action("UnitName", SetValue, "'" + NameToken(edit.Descriptor) + "'"));
        foreach (JsonObject action in ValueActions(edit, gameUnit)) actions.Add(action);
        foreach (JsonObject action in AbilityActions(edit, gameUnit)) actions.Add(action);
        if (orderLists.TryGetValue(edit.Descriptor, out string? orders)) foreach (JsonObject action in OrderListActions(orders + ownListEnd)) actions.Add(action);
        if (edit.PictureFile is not null) actions.Add(Action(defence ? "Vignette" : "ButtonTexture", SetValue, "'" + EditedPictureTexture(edit.Descriptor, edit.NamePrefix) + "'"));
        if (edit.OwnModel is OwnModel own) foreach (JsonObject action in OwnModelActions(own, gameUnit)) actions.Add(action);
        JsonObject rule = Rule(new JsonObject
        {
            ["Name"] = EditRuleName(edit, gameUnit, texts),
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, edit.Descriptor)),
            ["Actions"] = actions,
        }, gameUnit.File, edit.Descriptor, "Edit", EditChange);
        var armory = (JsonObject)rule[ArmoryKey]!;
        // its new name, for the export's dictionary (WARNO's UNITS.csv, Steel Division 2's MODDING.csv)
        if (edit.Name is string name) armory[TextsKey] = new JsonObject { [NameToken(edit.Descriptor)] = name };
        // the mod's specialties whose changes it writes, known when it is made editable (EffectsOn)
        List<string> given = [.. (edit.Specialties ?? gameUnit.Specialties).Distinct().Where(specialties.ContainsKey)];
        if (given.Count > 0) armory[SpecialtiesKey] = new JsonArray([.. given.Select(each => (JsonNode)JsonValue.Create(each))]);
    }

    /// <summary>The list of orders a unit takes, set in both places it names it.</summary>
    private static IEnumerable<JsonObject> OrderListActions(string list) =>
        [Action("ValidOrders", SetValue, "~/" + list), Action("UnlockableOrders", SetValue, "~/" + list)];

    /// <summary>
    /// The abilities the mod's specialties give a unit, each added to its DefaultSkillList; for a unit with no abilities
    /// module, the module with them, added to its modules.
    /// </summary>
    /// <param name="values">The mod's values for the unit.</param>
    /// <param name="start">The unit they are given to.</param>
    /// <param name="inherited">For a copy, the abilities the mod's specialties gave the unit it is made of: those its own do not give are taken out.</param>
    private IEnumerable<JsonObject> AbilityActions(UnitValues values, Unit start, IReadOnlyList<string>? inherited = null)
    {
        List<string> added = SpecialtyAbilities.ToAdd(values, start, specialties);
        if (inherited is { Count: > 0 })
        {
            if (inherited.SequenceEqual(added)) yield break;
            if (start.Abilities is null)
            {
                // the module the unit was given comes along whole, so it is taken out whole and the copy's own put in
                yield return Action("ModulesDescriptors", "Remove [array]", SpecialtyAbilities.Module(inherited));
                if (added.Count > 0) yield return Action("ModulesDescriptors", "Insert [array]", "LastIndex: " + SpecialtyAbilities.Module(added));
                yield break;
            }
            foreach (string ability in inherited.Except(added)) yield return Action("DefaultSkillList", "Remove [array]", SpecialtyAbilities.Reference(ability));
            foreach (string ability in added.Except(inherited)) yield return Action("DefaultSkillList", "Insert [array]", "LastIndex: " + SpecialtyAbilities.Reference(ability));
            yield break;
        }
        if (added.Count == 0) yield break;
        if (start.Abilities is null)
        {
            yield return Action("ModulesDescriptors", "Insert [array]", "LastIndex: " + SpecialtyAbilities.Module(added));
            yield break;
        }
        foreach (string ability in added) yield return Action("DefaultSkillList", "Insert [array]", "LastIndex: " + SpecialtyAbilities.Reference(ability));
    }

    /// <summary>Whether a unit is a Steel Division 2 defence ("Descriptor_Production_Bunker"), in DefenseProductionsDescriptors.ndf.</summary>
    public static bool IsSteelDivisionDefence(string descriptor) => descriptor.StartsWith(SteelDivisionDefencePrefix, StringComparison.Ordinal);

    /// <summary>How Steel Division 2 names its defences: "Descriptor_Production_Bunker".</summary>
    public const string SteelDivisionDefencePrefix = "Descriptor_Production_";

    /// <summary>The name of a change's rule, which the Armory's marks name: "M1A1 ABRAMS: changed in the Armory".</summary>
    public static string EditRuleName(UnitEdit edit, Unit gameUnit, TextCatalog texts) =>
        (edit.Name ?? gameUnit.Name) + ": " + texts.Get("Units.Rule.Changed");

    /// <summary>
    /// The nation, role and stats a unit is given, each an action on the property the game keeps it in, as the
    /// game the rules are for writes it (<see cref="WarnoValueActions"/>, <see cref="SteelDivisionValueActions"/>).
    /// </summary>
    /// <param name="unit">The values given.</param>
    /// <param name="gameUnit">The unit they are given to (for a new unit, its model), as the game has it: its scales.</param>
    private List<JsonObject> ValueActions(UnitValues unit, Unit gameUnit) =>
        game == GameTitle.SteelDivision2 ? SteelDivisionValueActions(unit, gameUnit) : WarnoValueActions(unit, gameUnit);

    /// <summary>
    /// WARNO's actions for the values given: whole numbers as the game writes them, and the optics, vision and
    /// stealth with a decimal point.
    /// </summary>
    private static List<JsonObject> WarnoValueActions(UnitValues unit, Unit gameUnit)
    {
        var actions = new List<JsonObject>();
        if (unit.Nation is string nation) actions.Add(Action("MotherCountry", SetValue, "'" + nation + "'"));
        if (unit.Side is string side) actions.Add(Action("Coalition", SetValue, "TWargameCoalition/" + side));
        if (unit.Role is string role) actions.Add(Action("UnitRole", SetValue, "'" + role + "'"));
        if (unit.Factory is string factory) actions.Add(Action("FactoryType", SetValue, "Factory/" + factory));
        void Whole(string target, int? value)
        {
            if (value is int number) actions.Add(Action(target, SetValue, number.ToString(CultureInfo.InvariantCulture)));
        }
        void Decimal(string target, double? value)
        {
            if (value is double number) actions.Add(Action(target, SetValue, number.ToString("0.0##############", CultureInfo.InvariantCulture)));
        }
        Whole("$/GFX/Resources/Resource_CommandPoints", unit.Cost);
        Whole("MaxPhysicalDamages", unit.Strength);
        // a squad's soldiers, in its TInfantrySquadModuleDescriptor; the strength never changes it
        Whole("SoldierCount", unit.Soldiers);
        Whole("ResistanceFront" + ActionApplier.PathSeparator + "Index", unit.FrontArmor);
        Whole("ResistanceSides" + ActionApplier.PathSeparator + "Index", unit.SideArmor);
        Whole("ResistanceRear" + ActionApplier.PathSeparator + "Index", unit.RearArmor);
        Whole("ResistanceTop" + ActionApplier.PathSeparator + "Index", unit.TopArmor);
        Whole("MaxSpeedInKmph", unit.Speed is double kmh ? (int)Math.Round(kmh) : null);
        Whole("DisplayRoadSpeedInKmph", unit.RoadSpeed);
        Whole("FuelCapacity", unit.Fuel);
        // written with a decimal point, as the game's files have it (2000.0)
        Decimal("SupplyCapacity", unit.Supply);
        Decimal("DeploymentShiftGRU", unit.ForwardDeploy);
        if (gameUnit.OpticsInFlight)
        {
            // a plane's optics, read from LowAltitude: both altitudes get the new number, Standard stays 0
            Decimal("OpticalStrengths" + ActionApplier.PathSeparator + "EOpticalStrength/LowAltitude", unit.Optics);
            Decimal("OpticalStrengths" + ActionApplier.PathSeparator + "EOpticalStrength/HighAltitude", unit.Optics);
        }
        else Decimal("OpticalStrengths" + ActionApplier.PathSeparator + "EOpticalStrength/Standard", unit.Optics);
        Decimal("VisionRangesGRU" + ActionApplier.PathSeparator + "EVisionRange/Standard", unit.Vision);
        Decimal("UnitConcealmentBonus", unit.Stealth);
        Decimal("HitRollECM", unit.Ecm);
        // the specialties, the whole list as it is to be: those the game describes are named in quotes, in the given order
        if (unit.Specialties is IReadOnlyList<string> specialties)
            actions.Add(Action("SpecialtiesList", ActionApplier.SetWholeOperator, SpecialtiesListText(specialties)));
        return actions;
    }

    /// <summary>A unit's SpecialtiesList as the game writes it: "['_leader', '_resolute']", or "[]" for none.</summary>
    public static string SpecialtiesListText(IEnumerable<string> specialties) =>
        "[" + string.Join(", ", specialties.Select(name => "'" + name + "'")) + "]";

    /// <summary>
    /// Steel Division 2's actions for the values given, as its UniteDescriptor.ndf writes them (see the format notes,
    /// section 2.2). Each target is a property's name, found wherever it is in the unit: inside the module selectors'
    /// Default, and in the placement ghost's copy too, which shows the nation and role (each such name is in the
    /// unit's own modules only, once or in both copies). Numbers keep the files' forms: MaxDamages and FuelCapacity
    /// with a decimal point, distances and speeds as ((N) * Metre), in the files' own units (the unit's
    /// <see cref="Unit.MetresScale"/> and <see cref="Unit.SpeedScale"/> times what the game shows), the armour as the
    /// name of its plate's descriptor. A value the game shows twice (the strength in the HUD, the front armour on the
    /// label) is given to both.
    /// </summary>
    private static List<JsonObject> SteelDivisionValueActions(UnitValues unit, Unit gameUnit)
    {
        var actions = new List<JsonObject>();
        void Set(string target, string value) => actions.Add(Action(target, SetValue, value));
        if (unit.Nation is string nation)
        {
            Set("MotherCountry", "'" + nation + "'");
            Set("CountryTexture", "'" + CountryFlagTexture + nation + "'");
        }
        if (unit.Side is string side) Set("Nationalite", "ENationalite/" + side);
        if (unit.Role is string role) Set("TypeSpecificToken", "'" + role + "'");
        if (unit.Cost is int cost) Set("~/Resource_CommandPoints", WholeText(cost));
        if (unit.Strength is int strength)
        {
            Set("MaxDamages", DecimalText(strength));
            Set("MaxHPForHUD", WholeText(strength));
        }
        if (unit.FrontArmor is int front)
        {
            Set("ArmorDescriptorFront", ArmorPlate(front));
            // the label shows the front plate's number (PlatingValue); only some units have it
            Set("PlatingValue", WholeText(front));
        }
        if (unit.SideArmor is int sides) Set("ArmorDescriptorSides", ArmorPlate(sides));
        if (unit.RearArmor is int rear) Set("ArmorDescriptorRear", ArmorPlate(rear));
        if (unit.TopArmor is int top) Set("ArmorDescriptorTop", ArmorPlate(top));
        if (unit.Speed is double speed)
        {
            string written = InMetres(Math.Round(speed * (gameUnit.SpeedScale ?? 1), 10));
            if (gameUnit.SpeedIsInFlight) Set("Speed", written);
            else
            {
                // the game's units all move at their top speed in combat too: both are given the new speed
                Set("Maxspeed", written);
                Set("VitesseCombat", written);
            }
        }
        if (unit.RoadSpeed is int roadSpeed) Set("RealRoadSpeed", WholeText(roadSpeed));
        if (unit.Fuel is int fuel) Set("FuelCapacity", DecimalText(fuel));
        if (unit.Supply is { } supply) Set("SupplyCapacity", DecimalText(supply));
        if (unit.Optics is double optics) Set("OpticalStrength", WholeText((int)Math.Round(optics)));
        if (unit.Vision is double vision) Set("PorteeVision", InMetres(vision * (gameUnit.MetresScale ?? 1)));
        if (unit.Stealth is double stealth) Set("UnitConcealmentBonus", DecimalText(stealth));
        if (unit.Ecm is double ecm) Set("HitRollECM", DecimalText(ecm));
        // named and written as WARNO's: every unit has the list, once, and none in its ghost copy
        if (unit.Specialties is IReadOnlyList<string> specialties)
            actions.Add(Action("SpecialtiesList", ActionApplier.SetWholeOperator, SpecialtiesListText(specialties)));
        return actions;
    }

    /// <summary>What Steel Division 2's flags of the nations are called, before the nation's code: its units' CountryTexture.</summary>
    private const string CountryFlagTexture = "CommonTexture_MotherCountryFlag_";

    /// <summary>A whole number as the files write it: "85".</summary>
    private static string WholeText(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>A number with a decimal point, as the files write a float: "10.0", "2.5".</summary>
    private static string DecimalText(double number) => number.ToString("0.0##############", CultureInfo.InvariantCulture);

    /// <summary>A distance or speed as Steel Division 2 writes one, in its own units: "((12500) * Metre)".</summary>
    private static string InMetres(double number) => "((" + number.ToString("0.###############", CultureInfo.InvariantCulture) + ") * Metre)";

    /// <summary>Steel Division 2's armour plate of a level: its descriptor, such as "ArmorDescriptor_Blindage_18".</summary>
    private static string ArmorPlate(int level) =>
        UnitReader.ArmorDescriptorPrefix + UnitReader.ArmorPlateFamily + "_" + level.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A unit's changes to its weapons: a loadout of its own, a copy of the one it had (so no other unit's weapons
    /// change), the unit pointed at it, and the changes made in it. None when the unit's weapons are not changed, or its
    /// loadout is not known.
    /// </summary>
    /// <param name="values">The unit's values, with its weapon changes.</param>
    /// <param name="descriptor">The unit's descriptor.</param>
    /// <param name="unitName">The unit's name, for the rules' names.</param>
    /// <param name="loadout">The loadout it has, by descriptor: its model's, for a unit the mod adds.</param>
    /// <param name="unitFile">The file the unit is in, where it is pointed at its own loadout.</param>
    /// <param name="change">Whether it is a unit the mod adds or one it changes.</param>
    /// <param name="looksOf">The game's unit whose look it has (itself, or the one a new unit is made from), for its weapons' look (<see cref="LookPlanFor"/>).</param>
    /// <param name="pointsAt">For a new unit, the loadout its copy points at when not the one it is made from: the
    /// unit's own loadout this mod gives it, which the copy takes with it.</param>
    /// <returns>Whether the unit is given a loadout of its own.</returns>
    private bool LoadoutRules(UnitValues values, string descriptor, string unitName, string? loadout, string unitFile, string change, Unit looksOf, string? pointsAt = null)
    {
        string? ownLoadout = loadout;
        loadout = values.LoadoutFrom ?? loadout;
        // a squad or an aircraft with another game unit's model, or a squad with its own list of soldier models: its look's
        // copy has that model, with its weapons' changes or none
        OwnModel? lookModel = values.OwnModel is { Kind: not null } given && (given.ModelOf is not null || given.IsSquadList) ? given : null;
        if (values.LoadoutChanges.Count == 0 || loadout is null || !loadouts.TryGetValue(loadout, out Weapons.Loadout? original))
        {
            if (lookModel is not null && LookPlanFor([], null, ownLoadout, looksOf, descriptor, values.NamePrefix, lookModel) is LookPlan modelLook)
                LookRules(modelLook, descriptor, unitName, unitFile, change, lookModel);
            return false;
        }
        // a ground vehicle's model of the user's own has a look of its own
        LookPlan? look = values.OwnModel is null || lookModel is not null ? LookPlanFor(values.LoadoutChanges, original, ownLoadout, looksOf, descriptor, values.NamePrefix, lookModel) : null;
        string own = Weapons.LoadoutRules.OwnLoadoutName(descriptor, values.NamePrefix);
        Rule(new JsonObject
        {
            ["Name"] = Line(unitName, "Units.Rule.OwnLoadout", ("loadout", loadout)),
            ["Kind"] = "Clone",
            ["Params"] = new JsonObject { ["Source"] = loadout, ["NewName"] = own },
        }, LoadoutsFile, descriptor, "Loadout", change);
        Rule(new JsonObject
        {
            ["Name"] = Line(unitName, "Units.Rule.UsesOwnLoadout", ("loadout", own)),
            ["Kind"] = "Replace",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
            ["Params"] = new JsonObject { ["Find"] = Weapons.LoadoutRules.LoadoutReference(pointsAt ?? loadout, game), ["Replace"] = Weapons.LoadoutRules.LoadoutReference(own, game) },
        }, unitFile, descriptor, "Loadout", change);
        var actions = new JsonArray();
        // soldiers fire a weapon given them with its own flash and sound, as the squad's depiction copy does
        Func<string, IReadOnlyList<(string Property, string Value)>>? values2 = look?.Squad is null ? mountValues
            : ammunition => [.. mountValues?.Invoke(ammunition) ?? [], .. looks!.HeldOf(OriginalOf(ammunition))?.Fire is string fire ? [("EffectTag", "\"" + fire + "\"")] : Array.Empty<(string, string)>()];
        foreach (Weapons.LoadoutRules.LoadoutAction action in Weapons.LoadoutRules.ActionsFor(original, values.LoadoutChanges, game, values2, isBomb))
            actions.Add(Action(action.Target, action.Operator, action.Value));
        JsonObject weaponsRule = Rule(new JsonObject
        {
            ["Name"] = Line(unitName, "Units.Rule.WeaponsChanged", ("count", values.LoadoutChanges.Count)),
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, own)),
            ["Actions"] = actions,
        }, LoadoutsFile, descriptor, "Weapons", change);
        AttackStrategyRule(values, original, looksOf, descriptor, unitName, unitFile, change);
        if (game == GameTitle.SteelDivision2 && steelDivisionLooks is not null)
            SteelDivisionLookRules(values.LoadoutChanges, original, looksOf, descriptor, unitName, weaponsRule, change,
                SteelDivisionSwapLook(values, descriptor, unitName, ownLoadout, unitFile, change, looksOf, weaponsRule), values.NamePrefix);
        if (look is null) return true;
        // the Export log says which weapons keep the model they had
        if (look.Notes.Count > 0) ((JsonObject)weaponsRule["Params"]!)[NoteKey] = string.Join(" ", look.Notes);
        LookRules(look, descriptor, unitName, unitFile, change, lookModel);
        return true;
    }

    /// <summary>
    /// The look of the turrets a Steel Division 2 unit is given (<see cref="SteelDivisionLooks"/>): each weapon added to
    /// one fires its own flash and sound from the turret's point, under the next weapon number, as
    /// <see cref="Weapons.LoadoutRules.ActionsFor"/> numbers it; a turning one is aimed by its part of the model. They
    /// go in the lists of the depiction the unit has, which a unit made from another shares with it (the numbers they
    /// take are past that unit's own), or in its own copy of them (listKey). A weapon the game has no flash for fires
    /// unseen, as the Export log says.
    /// </summary>
    private void SteelDivisionLookRules(IReadOnlyList<Weapons.LoadoutChange> changes, Weapons.Loadout start, Unit looksOf, string descriptor,
        string unitName, JsonObject weaponsRule, string change, string? listKey, string prefix)
    {
        var weapons = new List<SteelDivisionLooks.Added>();
        int number = start.HighestWeaponNumber;
        foreach (Weapons.LoadoutChange add in changes.Where(each => each.Kind == Weapons.LoadoutChange.Add))
        {
            number++;
            if (changes.FirstOrDefault(each => each.Kind == Weapons.LoadoutChange.NewTurret && each.Turret == add.Turret) is { } turret
                && Weapons.LoadoutRules.TurretNumber(Weapons.LoadoutRules.TurretOf(turret).Tag) is int turretNumber && turret.FiresFrom.StartsWith("fx_", StringComparison.Ordinal))
                weapons.Add(new SteelDivisionLooks.Added(number, OriginalOf(add.Ammunition), turretNumber, turret.FiresFrom));
        }
        var aimed = new List<SteelDivisionLooks.Aimed>();
        foreach (Weapons.LoadoutChange added in Weapons.LoadoutRules.ArmedNewTurrets(changes).Where(each => each.Number > 0))
            if (Weapons.LoadoutRules.TurretOf(added) is { Type: Weapons.LoadoutRules.TurningTurret, Motion: { } motion } turret
                && Weapons.LoadoutRules.TurretNumber(turret.Tag) is int turretNumber)
                aimed.Add(new SteelDivisionLooks.Aimed(turretNumber, true, motion.TurnLimit ?? Math.PI, motion.HighestPitch ?? 0, -(motion.LowestPitch ?? 0)));
        if (steelDivisionLooks!.LookFor(looksOf.Look?.SteelDivisionDepiction ?? looksOf.Look?.Depiction, weapons, aimed, listKey, prefix) is not SteelDivisionLooks.Look look) return;
        if (look.Unseen.Count > 0)
        {
            var note = (JsonObject)weaponsRule["Params"]!;
            string unseen = string.Join(" ", look.Unseen.Select(ammunition => texts.Get("Units.Rule.FireUnseen", ("weapon", WeaponName(ammunition)))));
            note[NoteKey] = note[NoteKey] is JsonNode earlier ? earlier.GetValue<string>() + " " + unseen : unseen;
        }
        string name = Line(unitName, "Units.Rule.TurretLook", ("key", look.Key));
        if (look.Blocks != "") Rule(AddRule(name, look.Blocks), SteelDivisionLooks.BlocksFile, descriptor, "Weapons", change);
        foreach ((string file, string list, IReadOnlyList<string> items) in new[]
                 { (SteelDivisionLooks.ListsFile, "Weapons_" + look.ListKey, look.Entries), (SteelDivisionLooks.OperatorsFile, "Operators_" + look.Key, look.Operators) })
        {
            if (items.Count == 0) continue;
            var actions = new JsonArray();
            foreach (string item in items) actions.Add(Action(list, "Insert [array]", "LastIndex: " + item));
            Rule(new JsonObject
            {
                ["Name"] = name,
                ["Kind"] = "Edit",
                ["Params"] = new JsonObject { ["Scope"] = "constants" },
                ["Actions"] = actions,
            }, file, descriptor, "Weapons", change);
        }
    }

    /// <summary>The key of a rule's note for the Export log (an Armory rule's own, which the engine writes there when the rule runs).</summary>
    public const string NoteKey = Engine.Rules.RuleRunner.NoteKey;

    // ---- the look of the weapons ----

    /// <summary>What a unit's weapon changes make of its look: a copy of its squad's or aircraft's (none when nothing shows differently), and notes for the weapons that keep their model.</summary>
    private sealed record LookPlan(WeaponLooks.SquadCopy? Squad, WeaponLooks.AircraftCopy? Aircraft, IReadOnlyList<string> Notes, WeaponLooks.VehicleCopy? Vehicle = null);

    /// <summary>
    /// What a unit's weapon changes make of its look (<see cref="WeaponLooks"/>): each weapon it carries that its
    /// squad or aircraft does not show yet is shown as the game's units with it show it, in a copy of the look under a key
    /// of the unit's own; one no unit shows keeps the model its place had. Null for a unit with no such look, and for a
    /// game other than WARNO.
    /// </summary>
    /// <param name="changes">The unit's weapon changes.</param>
    /// <param name="start">The loadout they are made on: its own, or the one chosen to start from.</param>
    /// <param name="ownLoadout">The unit's own loadout, which its look shows.</param>
    /// <param name="unit">The game's unit whose look it has.</param>
    /// <param name="descriptor">The unit's descriptor, which names the copy.</param>
    /// <param name="prefix">The unit's name prefix (<see cref="UnitValues.NamePrefix"/>), which the copy's names take.</param>
    /// <param name="model">Another game unit's model the squad or aircraft has (<see cref="OwnModel.Kind"/>): the copy is made with it, weapon changes or none; null for none.</param>
    private LookPlan? LookPlanFor(IReadOnlyList<Weapons.LoadoutChange> changes, Weapons.Loadout? start, string? ownLoadout, Unit unit, string descriptor, string prefix, OwnModel? model = null)
    {
        if (looks is null || game != GameTitle.Warno) return null;
        Weapons.Loadout? own = ownLoadout is not null && loadouts.TryGetValue(ownLoadout, out Weapons.Loadout? found) ? found : null;
        if (own is null && model is null) return null;
        // the weapons are looked at only when both loadouts are known
        if (own is null) start = null;
        string key = model?.Key ?? Weapons.LoadoutRules.OwnLoadoutName(descriptor, prefix)["WeaponDescriptor_".Length..];
        var notes = new List<string>();
        if (looks.SquadOf(unit.Look?.Depiction) is WeaponLooks.Squad squad)
        {
            var shown = new Dictionary<int, string>();
            foreach (Weapons.LoadoutMount mount in own?.Mounts ?? [])
                if (mount.WeaponNumber > 0) shown.TryAdd(mount.WeaponNumber, mount.Ammunition);
            var weapons = new Dictionary<int, WeaponLooks.Held>();
            Dictionary<int, string> carried = start is null ? [] : WeaponsByNumber(start, changes);
            foreach ((int number, string ammunition) in carried)
            {
                string? was = shown.GetValueOrDefault(number);
                if (was == ammunition) continue;
                if (looks.HeldOf(OriginalOf(ammunition)) is WeaponLooks.Held held) weapons[number] = held;
                else notes.Add(KeptNote(ammunition, was));
            }
            // a weapon taken off leaves the look too: no soldier shows or fires it
            List<int> dropped = start is null ? [] : [.. shown.Keys.Where(number => !carried.ContainsKey(number) && WeaponLooks.HeldBy(squad, number) is not null)];
            WeaponLooks.Squad? soldiers = model?.Kind == OwnModel.SquadKind && !model.IsSquadList ? looks.SquadOf(model.ModelOfKey) : null;
            // a list of soldier models of its own, chosen one by one
            WeaponLooks.SquadList? list = model is { Kind: OwnModel.SquadKind, IsSquadList: true, SquadLow: string low }
                ? new WeaponLooks.SquadList(model.SquadModels, low, model.SquadUnique) : null;
            return new LookPlan(weapons.Count == 0 && dropped.Count == 0 && soldiers is null && list is null ? null
                : WeaponLooks.CopySquad(squad, key, weapons, soldiers, dropped, list), null, notes);
        }
        if (looks.AircraftOf(unit.Look?.Depiction) is WeaponLooks.Aircraft plane)
        {
            // each weapon by the aircraft's operator firing it (WeaponShootData_0_N); a weapon added gets one of its own (AircraftAdds)
            var weapons = new List<WeaponLooks.AircraftWeapon>();
            var swapped = new Dictionary<int, (string Weapon, string Was)>();
            Weapons.Loadout? changed = start is null ? null : Weapons.LoadoutRules.Changed(start, changes, "");
            foreach (Weapons.LoadoutMount mount in start?.Mounts ?? [])
            {
                if (IsRemoved(changes, mount) || mount.ShootNumber <= 0) continue;
                string ammunition = SwapAt(changes, mount)?.Ammunition ?? mount.Ammunition;
                string? was = own!.Mounts.FirstOrDefault(each => each.ShootNumber == mount.ShootNumber)?.Ammunition;
                if (was is null) continue;
                int? carried = CarriedShown(changed, mount.ShootNumber, ammunition);
                if (was == ammunition)
                {
                    // the same weapon with more or fewer salvos: what hangs follows, as long as it is hung as the game hangs it
                    if (carried is not null && carried != CarriedShown(own, mount.ShootNumber, ammunition) && looks.OrdnanceOf(OriginalOf(ammunition)) is WeaponLooks.Ordnance same)
                        weapons.Add(new WeaponLooks.AircraftWeapon(mount.ShootNumber, same, carried));
                    continue;
                }
                weapons.Add(new WeaponLooks.AircraftWeapon(mount.ShootNumber, looks.OrdnanceOf(OriginalOf(ammunition)) ?? new WeaponLooks.Ordnance(null, null, null, null), carried));
                swapped[mount.ShootNumber] = (ammunition, was);
            }
            WeaponLooks.Aircraft? other = model?.Kind is OwnModel.HelicopterKind or OwnModel.PlaneKind && model.ModelOfMesh is not null ? looks.AircraftOf(model.ModelOfKey) : null;
            (List<WeaponLooks.AircraftAdded> adds, List<int> aimed) = start is null || own is null ? ([], []) : AircraftAdds(plane, changes, start, own, notes);
            WeaponLooks.AircraftCopy? copy = weapons.Count == 0 && other is null && adds.Count == 0 && aimed.Count == 0 ? null
                : WeaponLooks.CopyAircraft(plane, key, weapons, other, other is null ? null : model!.ModelOfMesh, adds, aimed, prefix);
            foreach (int shoot in copy?.Kept ?? []) notes.Add(KeptNote(swapped[shoot].Weapon, swapped[shoot].Was));
            return new LookPlan(null, copy is { Added.Count: > 0 } ? copy : null, notes);
        }
        if (looks.VehicleOf(unit.Look?.Depiction) is WeaponLooks.Vehicle vehicle && start is not null && own is not null)
            return VehicleLookPlan(vehicle, changes, start, own, key, prefix);
        return null;
    }

    /// <summary>
    /// A plane given weapons it has no way to attack with (bombs, and no bombing): those ways added to its list
    /// (<see cref="Weapons.LoadoutRules.AttackStrategyFor"/>), or it never uses the weapons; and one with no weapon left
    /// for a way it had (its last bomb taken off): that way taken out, or WARNO's generation stops. A plane that circles
    /// its target (TRotateAroundAttackStrategyDescriptor) keeps its own.
    /// </summary>
    /// <param name="original">The loadout its changes are made on.</param>
    /// <param name="unit">The game's unit whose ways it has: itself, or the one a new unit is made from.</param>
    private void AttackStrategyRule(UnitValues values, Weapons.Loadout original, Unit unit, string descriptor, string unitName, string unitFile, string change)
    {
        if (gameWeapon is null || unit.AttackStrategies is not { } had || had.Contains("TRotateAroundAttackStrategyDescriptor")) return;
        var has = new HashSet<string>(had, StringComparer.Ordinal);
        var actions = new JsonArray();
        List<Weapons.Weapon?> carried = [.. Weapons.LoadoutRules.Changed(original, values.LoadoutChanges, "").Mounts.Select(mount => gameWeapon(mount.Ammunition))];
        // a weapon not known may be of any kind: every way is left then
        if (!carried.Contains(null))
            foreach (string lost in had.Distinct().Where(way => !Weapons.LoadoutRules.CanAttack(way, carried.Select(weapon => weapon!.FileValue("ProjectileType") ?? ""))))
                actions.Add(Action(Weapons.LoadoutRules.AttackStrategiesProperty, "Remove [array]", lost));
        int taken = actions.Count;
        // another unit's loadout brings weapons of its own beside the ones changed
        IEnumerable<string> given = values.LoadoutFrom is not null ? carried.OfType<Weapons.Weapon>().Select(weapon => weapon.Descriptor)
            : values.LoadoutChanges.Where(change => change.Kind is Weapons.LoadoutChange.Add or Weapons.LoadoutChange.Swap).Select(change => change.Ammunition);
        foreach (string ammunition in given)
            if (gameWeapon(ammunition) is Weapons.Weapon weapon && Weapons.LoadoutRules.AttackStrategyFor(weapon) is { } way && !has.Contains(way.Name) && (way.Or is null || !has.Contains(way.Or)))
            {
                has.Add(way.Name);
                actions.Add(Action(Weapons.LoadoutRules.AttackStrategiesProperty, "Insert [array]", way.Place + ": " + way.Name));
            }
        if (actions.Count == 0) return;
        Rule(new JsonObject
        {
            ["Name"] = Line(unitName, actions.Count > taken ? "Units.Rule.AttackStrategies" : "Units.Rule.AttackStrategiesLost"),
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
            ["Actions"] = actions,
        }, unitFile, descriptor, "Weapons", change);
    }

    /// <summary>
    /// How an aircraft fires the weapons added to it (<see cref="WeaponLooks.AircraftAdded"/>), with the fire effect the
    /// game's aircraft (or else ground vehicles) fire each with: one added to a turret of its own as that turret's first
    /// weapon fires (from its point, or from its place on the carriage); one added to a turret added from the point or
    /// mounts that turret was given ("as" or "aa" mounts: hung anew, as the game's aircraft hang it), else from the
    /// aircraft's first point. One with no fire effect, or nowhere to fire from, fires unseen, as the Export log says.
    /// A helicopter's turning turret added is aimed by the part of the model it was given, if any.
    /// </summary>
    private (List<WeaponLooks.AircraftAdded> Adds, List<int> Aimed) AircraftAdds(WeaponLooks.Aircraft plane, IReadOnlyList<Weapons.LoadoutChange> changes,
        Weapons.Loadout start, Weapons.Loadout own, List<string> notes)
    {
        var adds = new List<WeaponLooks.AircraftAdded>();
        string? firstPoint = plane.Anchors.OrderBy(pair => pair.Key).Select(pair => pair.Value).FirstOrDefault();
        int number = start.HighestWeaponNumber;
        foreach (Weapons.LoadoutChange add in changes.Where(change => change.Kind == Weapons.LoadoutChange.Add))
        {
            number++;
            string original = OriginalOf(add.Ammunition);
            WeaponLooks.Ordnance? hung = looks!.OrdnanceOf(original);
            string? effect = hung?.Fire ?? looks.GunfireOf(original)?.Effect;
            WeaponLooks.AircraftAdded? fired = null;
            if (effect is not null && add.Turret < start.Turrets.Count)
            {
                // as the turret's first weapon of its own fires
                int shoot = own.Mounts.Where(mount => mount.Turret == add.Turret && mount.ShootNumber > 0).Select(mount => mount.ShootNumber).FirstOrDefault();
                if (plane.Anchors.TryGetValue(shoot, out string? point)) fired = new(number, effect, point);
                else if (plane.Shots.TryGetValue(shoot, out (string Tag, int? Index) shot) && shot.Index is int index) fired = new(number, effect, null, index);
                else if (firstPoint is not null) fired = new(number, effect, firstPoint);
            }
            else if (effect is not null && changes.FirstOrDefault(change => change.Kind == Weapons.LoadoutChange.NewTurret && change.Turret == add.Turret) is { } turret)
            {
                string from = turret.FiresFrom ?? "";
                int? turretNumber = System.Text.RegularExpressions.Regex.Match(turret.MountText, @"\bTag\s*=\s*""tourelle(\d+)""") is { Success: true } tag ? int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture) : null;
                if (from is "as" or "aa" && turretNumber is int index && hung?.Info is not null)
                    fired = new(number, effect, null, index, from, hung, CarriedShown(Weapons.LoadoutRules.Changed(start, changes, ""), number, add.Ammunition));
                else if (from.StartsWith("fx_", StringComparison.Ordinal)) fired = new(number, effect, from);
                else if (firstPoint is not null) fired = new(number, effect, firstPoint);
            }
            if (fired is not null) adds.Add(fired);
            else notes.Add(texts.Get("Units.Rule.FireUnseen", ("weapon", WeaponName(add.Ammunition))));
        }
        // only by a part of the model the turret was given
        List<int> aimed = !plane.IsHelicopter ? [] : [.. Weapons.LoadoutRules.ArmedNewTurrets(changes).Where(change => change.Number > 0).Select(change => change.Number)];
        return (adds, aimed);
    }

    /// <summary>
    /// A ground vehicle's look for weapons added to it and turrets added (<see cref="WeaponLooks.CopyVehicle"/>): each
    /// weapon fires from its turret's point (the first of the unit's own weapons on it fires from, or the one a turret
    /// added was given), as the game's vehicles with it fire it; one no vehicle carries, or with no point to fire from,
    /// fires unseen, as the Export log says. A turning turret added is aimed by its part of the model.
    /// </summary>
    private LookPlan VehicleLookPlan(WeaponLooks.Vehicle vehicle, IReadOnlyList<Weapons.LoadoutChange> changes, Weapons.Loadout start, Weapons.Loadout own, string key, string prefix)
    {
        var notes = new List<string>();
        var weapons = new List<WeaponLooks.VehicleWeapon>();
        string? FirstAnchor(int turret) => own.Mounts.Where(mount => mount.Turret == turret && mount.ShootNumber > 0)
            .SelectMany(mount => vehicle.AnchorsOf(mount.ShootNumber)).FirstOrDefault();
        int number = start.HighestWeaponNumber;
        foreach (Weapons.LoadoutChange add in changes.Where(change => change.Kind == Weapons.LoadoutChange.Add))
        {
            number++;
            string? anchor = add.Turret < start.Turrets.Count ? FirstAnchor(add.Turret)
                : changes.FirstOrDefault(change => change.Kind == Weapons.LoadoutChange.NewTurret && change.Turret == add.Turret)?.FiresFrom is { Length: > 0 } from ? from : FirstAnchor(0);
            if (anchor is not null && looks!.GunfireOf(OriginalOf(add.Ammunition)) is WeaponLooks.Gunfire fire) weapons.Add(new WeaponLooks.VehicleWeapon(number, fire, anchor));
            else notes.Add(texts.Get("Units.Rule.FireUnseen", ("weapon", WeaponName(add.Ammunition))));
        }
        List<int> aimed = [.. Weapons.LoadoutRules.ArmedNewTurrets(changes).Select(Weapons.LoadoutRules.TurretOf)
            .Where(turret => turret.Type == Weapons.LoadoutRules.TurningTurret && Weapons.LoadoutRules.TurretNumber(turret.Tag) is not null)
            .Select(turret => Weapons.LoadoutRules.TurretNumber(turret.Tag)!.Value)];
        return new LookPlan(null, null, notes, WeaponLooks.CopyVehicle(vehicle, key, weapons, aimed, prefix));
    }

    /// <summary>
    /// The weapons a loadout has once the changes are made, by weapon number: its own (each swapped one as the other),
    /// less those taken off, then those added, each with the next number, in the order they were added, as
    /// <see cref="Weapons.LoadoutRules.ActionsFor"/> numbers them.
    /// </summary>
    private static Dictionary<int, string> WeaponsByNumber(Weapons.Loadout start, IReadOnlyList<Weapons.LoadoutChange> changes)
    {
        var weapons = new Dictionary<int, string>();
        foreach (Weapons.LoadoutMount mount in start.Mounts)
            if (mount.WeaponNumber > 0 && !IsRemoved(changes, mount)) weapons[mount.WeaponNumber] = SwapAt(changes, mount)?.Ammunition ?? mount.Ammunition;
        int number = start.HighestWeaponNumber;
        foreach (Weapons.LoadoutChange add in changes.Where(change => change.Kind == Weapons.LoadoutChange.Add)) weapons[++number] = add.Ammunition;
        return weapons;
    }

    /// <summary>
    /// How many an aircraft shows hung of a weapon it carries, as every one of the game's carriages counts them (bombs,
    /// rockets in pods, missiles): the salvos in its ammo box times the shots a salvo (Mk 82 x6: 1 x 6; Hydra x19: 2 x
    /// 19). Null when either is not known.
    /// </summary>
    private int? CarriedShown(Weapons.Loadout? changed, int shoot, string ammunition)
    {
        if (changed is null || shotsPerSalvo?.Invoke(ammunition) is not double perSalvo || perSalvo < 1) return null;
        if (changed.Mounts.FirstOrDefault(mount => mount.ShootNumber == shoot) is not Weapons.LoadoutMount mount || mount.AmmoBox < 0 || mount.AmmoBox >= changed.AmmoBoxes.Count) return null;
        int salvos = changed.AmmoBoxes[mount.AmmoBox];
        return salvos < 1 ? null : (int)Math.Round(salvos * perSalvo);
    }

    private static bool IsRemoved(IReadOnlyList<Weapons.LoadoutChange> changes, Weapons.LoadoutMount mount) =>
        changes.Any(change => change.Kind == Weapons.LoadoutChange.Remove && change.Turret == mount.Turret && change.Mount == mount.Index);

    private static Weapons.LoadoutChange? SwapAt(IReadOnlyList<Weapons.LoadoutChange> changes, Weapons.LoadoutMount mount) =>
        changes.LastOrDefault(change => change.Kind == Weapons.LoadoutChange.Swap && change.Turret == mount.Turret && change.Mount == mount.Index);

    /// <summary>
    /// A weapon as the mod makes it, by its descriptor: the game's with the mod's changes to it, or the mod's copy over the
    /// weapon it is made from (through copies of copies); null when neither is known.
    /// </summary>
    private static Weapons.Weapon? WeaponAsChanged(Mod mod, IReadOnlyList<Weapons.Weapon> game, string descriptor, int depth = 0)
    {
        if (game.FirstOrDefault(weapon => weapon.Descriptor == descriptor) is Weapons.Weapon own)
            return mod.WeaponEdits.FirstOrDefault(edit => edit.Descriptor == descriptor) is Weapons.WeaponEdit edit ? edit.Apply(own) : own;
        return depth < 10 && mod.Weapons.FirstOrDefault(copy => copy.Descriptor == descriptor) is Weapons.ModWeapon copy
            && WeaponAsChanged(mod, game, copy.MadeFrom, depth + 1) is Weapons.Weapon from ? copy.Apply(from) : null;
    }

    /// <summary>The game's weapon a weapon is: itself, or for the mod's copy, the weapon it is a copy of.</summary>
    private string OriginalOf(string ammunition)
    {
        for (int step = 0; step < 10 && modWeapons.FirstOrDefault(copy => copy.Descriptor == ammunition) is { MadeFrom.Length: > 0 } copy; step++) ammunition = copy.MadeFrom;
        return ammunition;
    }

    /// <summary>A weapon's name: the mod's copy's, or the game's weapon's; its descriptor when neither is known.</summary>
    private string WeaponName(string ammunition) =>
        modWeapons.FirstOrDefault(copy => copy.Descriptor == ammunition) is { Name.Length: > 0 } copy ? copy.Name
            : weaponNames.TryGetValue(ammunition, out string? name) && name != "" ? name : ammunition;

    /// <summary>The Export log's note for a weapon with no model to show: "M242 Bushmaster has no model, so the M60 model stays."</summary>
    private string KeptNote(string ammunition, string? was) => was is null
        ? texts.Get("Units.Rule.LookMissing", ("weapon", WeaponName(ammunition)))
        : texts.Get("Units.Rule.LookKept", ("weapon", WeaponName(ammunition)), ("old", WeaponName(was)));

    /// <summary>
    /// The rules that give a unit its look of its own (<see cref="LookPlanFor"/>): the copy added to the files, and the
    /// unit pointed at it. A squad's is added after its ghost, with an entry of its own in the squads' catalog and in
    /// their depictions (TUnitMimeticRegistration); the unit takes its key as its soldiers' (SoldierBlackHoleKey,
    /// BlackHoleKey, TransportedSoldier) and its showroom's ("squad_" and the key). An aircraft's goes after its own, and the unit takes its key, its carriage, and its
    /// showroom's key ("showroom_" and the key). With another game unit's model (<paramref name="model"/>), an
    /// aircraft takes that model as its ReferenceMesh too.
    /// </summary>
    private void LookRules(LookPlan look, string descriptor, string unitName, string unitFile, string change, OwnModel? model = null)
    {
        var actions = new JsonArray();
        string key;
        string shows = model is null ? "Weapons" : "Model";
        string NameOf(string lookKey) => model is null ? Line(unitName, "Units.Rule.OwnLook", ("key", lookKey))
            : Line(unitName, "Units.Rule.Model", ("model", model.ModelOfName ?? model.ModelOf ?? lookKey));
        if (look.Squad is WeaponLooks.SquadCopy squad)
        {
            key = squad.Identifier;
            string name = NameOf(key);
            Rule(AddAfterRule(name, squad.Added, squad.After), WeaponLooks.InfantryFile, descriptor, shows, change);
            Rule(new JsonObject
            {
                ["Name"] = name,
                ["Kind"] = "Edit",
                ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TTransportedInfantryCatalogEntries" },
                ["Actions"] = new JsonArray(Action("Entries", "Insert [array]", "LastIndex: " + squad.Entry)),
            }, WeaponLooks.InfantryFile, descriptor, shows, change);
            actions.Add(Action("SoldierBlackHoleKey", SetValue, "'" + key + "'"));
            actions.Add(Action("BlackHoleKey", SetValue, "'" + key + "'"));
            actions.Add(Action("TransportedSoldier", SetValue, "'" + key + "'"));
            // the deck builder shows the squad by its entry in the squads' depictions: the copy gets one of its own
            if (squad.Showroom is string showroom)
            {
                Rule(new JsonObject
                {
                    ["Name"] = name,
                    ["Kind"] = "Edit",
                    ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TUnitMimeticRegistration" },
                    ["Actions"] = new JsonArray(Action("UnitMimetics", "Insert [array]", "LastIndex: " + showroom)),
                }, WeaponLooks.InfantryFile, descriptor, shows, change);
                actions.Add(Action("ShowRoomBlackHoleIdentifier", SetValue, "\"" + WeaponLooks.SquadShowroomPrefix + key + "\""));
            }
        }
        else if (look.Aircraft is WeaponLooks.AircraftCopy plane)
        {
            key = plane.Key;
            string name = NameOf(key);
            foreach ((string file, string text, string? after) in plane.Added)
                Rule(after is null ? AddRule(name, text) : AddAfterRule(name, text, after), file, descriptor, shows, change);
            // the game draws the look its MimeticName names (BlackHoleKey is only the placement ghost's)
            actions.Add(Action("MimeticName", SetValue, "\"" + key + "\""));
            actions.Add(Action("BlackHoleKey", SetValue, "\"" + key + "\""));
            if (model?.ModelOfMesh is string mesh) actions.Add(Action("ReferenceMesh", SetValue, mesh));
            if (plane.Carriage is string carriage) actions.Add(Action("Connoisseur", SetValue, "$/GFX/Depiction/" + carriage));
            if (plane.HasShowroom) actions.Add(Action("ShowRoomBlackHoleIdentifier", SetValue, "\"showroom_" + key + "\""));
        }
        else if (look.Vehicle is WeaponLooks.VehicleCopy vehicle)
        {
            key = vehicle.Key;
            string name = NameOf(key);
            foreach ((string file, string text) in vehicle.Added) Rule(AddRule(name, text), file, descriptor, shows, change);
            if (vehicle.Crew is string crew)
                Rule(new JsonObject
                {
                    ["Name"] = name,
                    ["Kind"] = "Edit",
                    ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TTransportedInfantryCatalogEntries" },
                    ["Actions"] = new JsonArray(Action("Entries", "Insert [array]", "LastIndex: " + crew)),
                }, WeaponLooks.HumansFile, descriptor, shows, change);
            // the game draws the look its MimeticName names (BlackHoleKey is only the placement ghost's)
            actions.Add(Action("MimeticName", SetValue, "\"" + key + "\""));
            actions.Add(Action("BlackHoleKey", SetValue, "\"" + key + "\""));
        }
        else return;
        Rule(new JsonObject
        {
            ["Name"] = Line(unitName, "Units.Rule.UsesOwnLook", ("key", key)),
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
            ["Actions"] = actions,
        }, unitFile, descriptor, shows, change);
    }

    /// <summary>
    /// The rules that give a unit its rules add its number for deck codes, under a heading with its name: those
    /// <see cref="For"/> makes from <see cref="Mod.UnitDeckNumbers"/>.
    /// </summary>
    /// <param name="descriptor">The unit's descriptor.</param>
    /// <param name="unitName">Its name, for the rules' heading and name.</param>
    /// <param name="number">Its number for deck codes.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="game">The game whose DeckSerializer.ndf it goes into; WARNO when not given.</param>
    public static JsonArray DeckNumberRules(string descriptor, string unitName, int number, TextCatalog texts, GameTitle? game = null)
    {
        var writer = new UnitChangeRules(texts, null, game);
        writer.Group(unitName);
        writer.DeckNumberRule(descriptor, unitName, number, DeckNumberChange);
        return writer.rules;
    }

    /// <summary>
    /// The unit's number for deck codes, added to DeckSerializer.ndf: without one, a deck with the unit cannot be shared
    /// as a code. WARNO's file is one unnamed TDeckSerializerEntries naming units as $/GFX/Unit/X; Steel Division 2's is
    /// DeckSerializer is TDeckSerializer, naming them bare: (Descriptor_Unit_X, 446).
    /// </summary>
    /// <param name="change">Whether it is for a unit the mod adds (<see cref="NewChange"/>) or one its rules add (<see cref="DeckNumberChange"/>).</param>
    private void DeckNumberRule(string descriptor, string unitName, int number, string change)
    {
        if (game == GameTitle.SteelDivision2) SteelDivisionDeckNumberRule(descriptor, unitName, number, change);
        else WarnoDeckNumberRule(descriptor, unitName, number, change);
    }

    /// <summary>A unit's number for deck codes in WARNO's DeckSerializer.ndf (see <see cref="DeckNumberRule"/>).</summary>
    private void WarnoDeckNumberRule(string descriptor, string unitName, int number, string change) => Rule(new JsonObject
    {
        ["Name"] = Line(unitName, "Units.Rule.DeckNumber", ("number", number)),
        ["Kind"] = "Edit",
        ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TDeckSerializerEntries" },
        ["Actions"] = new JsonArray(Action("UnitIds", "Insert [array]",
            "LastIndex: ($/GFX/Unit/" + descriptor + ", " + number.ToString(CultureInfo.InvariantCulture) + ")")),
    }, DeckNumbersFile, descriptor, "Edit", change);

    /// <summary>A unit's number for deck codes in Steel Division 2's DeckSerializer.ndf (see <see cref="DeckNumberRule"/>).</summary>
    private void SteelDivisionDeckNumberRule(string descriptor, string unitName, int number, string change) => Rule(new JsonObject
    {
        ["Name"] = Line(unitName, "Units.Rule.DeckNumber", ("number", number)),
        ["Kind"] = "Edit",
        ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, "DeckSerializer")),
        ["Actions"] = new JsonArray(Action("UnitIds", "Insert [array]",
            "LastIndex: (" + descriptor + ", " + number.ToString(CultureInfo.InvariantCulture) + ")")),
    }, DeckNumbersFile, descriptor, "Edit", change);

    /// <summary>
    /// A card picture of the user's own: added to the game's list of unit pictures, under the texture name the unit's
    /// ButtonTexture is set to. The export copies the picture where the list says.
    /// </summary>
    /// <param name="descriptor">The unit's descriptor.</param>
    /// <param name="unitName">The unit's name, for the rule's.</param>
    /// <param name="pictureFile">The picture, as the app keeps it.</param>
    /// <param name="change">Whether it is for a unit the mod adds or one it changes (<see cref="NewChange"/>, <see cref="EditChange"/>).</param>
    /// <param name="texture">The texture name the unit's ButtonTexture is set to.</param>
    /// <param name="path">Where the export puts the picture, under GameData (WARNO's way: Steel Division 2's is worked out from the texture).</param>
    /// <param name="side">The unit's side, which Steel Division 2's texture is masked for.</param>
    private void PictureRule(string descriptor, string unitName, string pictureFile, string change, string texture, string path, string side)
    {
        if (game == GameTitle.SteelDivision2)
        {
            SteelDivisionPictureRules(descriptor, unitName, pictureFile, change, texture, side);
            return;
        }
        JsonObject rule = Rule(new JsonObject
        {
            ["Name"] = Line(unitName, "Units.Rule.Picture", ("picture", Path.GetFileName(pictureFile))),
            ["Kind"] = "Edit",
            ["Params"] = new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TBUCKToolAdditionalTextureBank" },
            ["Actions"] = new JsonArray(Action("Textures", "Insert [array]",
                "LastIndex: (\"" + texture + "\", MAP [( ~/ComponentState/Normal, TUIResourceTexture( FileName = \"GameData:/" + path + "\"))])")),
        }, PicturesFile, descriptor, "Picture", change);
        ((JsonObject)rule[ArmoryKey]!)[PictureFileKey] = pictureFile;
        ((JsonObject)rule[ArmoryKey]!)[PicturePathKey] = path;
    }

    /// <summary>
    /// A card picture of the user's own in Steel Division 2, as its modding manual says to add one: a texture of its
    /// own, of the Modded kind, whose FileName is under the mod's AssetsModding folder, and its entry in the game's bank
    /// of unit pictures (UnitButtonTextureAdditionalBank), which the unit's ButtonTexture names. The export copies the
    /// picture into AssetsModding, beside the mod's GameData folder.
    /// </summary>
    /// <param name="texture">The texture name the unit's ButtonTexture is set to.</param>
    /// <param name="side">The unit's side: Allied pictures are masked for the game's first side, Axis ones for its second, as the game's own.</param>
    private void SteelDivisionPictureRules(string descriptor, string unitName, string pictureFile, string change, string texture, string side)
    {
        string assetsPath = SteelDivisionPictureFolder + "/" + texture["Texture_Button_".Length..] + ".png";
        // relative to AssetsModding, with the backslashes the game's own FileNames have
        string fileName = assetsPath[(AssetsModdingFolder.Length + 1)..].Replace('/', '\\');
        string mask = side == "Axis" ? "CivMask/Nationalite2" : "CivMask/Nationalite1";
        string title = Line(unitName, "Units.Rule.Picture", ("picture", Path.GetFileName(pictureFile)));
        JsonObject declaration = Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Add",
            ["Params"] = new JsonObject
            {
                ["Text"] = "export " + texture + " is TUIResourceTextureWithUsefulnessMaskModded\n(\n    TypeMask = TypeMask/BuildMenu\n    CivMask  = " + mask
                    + "\n    FileName = '" + fileName + "'\n)",
                ["Name"] = "",
            },
        }, PicturesFile, descriptor, "Picture", change);
        ((JsonObject)declaration[ArmoryKey]!)[PictureFileKey] = pictureFile;
        ((JsonObject)declaration[ArmoryKey]!)[PicturePathKey] = assetsPath;
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, SteelDivisionPictureBank)),
            ["Actions"] = new JsonArray(Action("Textures", "Insert [array]",
                "LastIndex: (\"" + texture + "\", MAP [( ~/ComponentState/Normal, ~/" + texture + "), ])")),
        }, PicturesFile, descriptor, "Picture", change);
    }

    /// <summary>Steel Division 2's bank of unit pictures, at the end of ButtonTexturesUnites.ndf, which names each texture a unit's ButtonTexture may give.</summary>
    private const string SteelDivisionPictureBank = "UnitButtonTextureAdditionalBank";

    /// <summary>
    /// A mod's folder for its own pictures in Steel Division 2, beside its GameData folder (the modding manual's
    /// "AssetsModding/"), and where the Armory puts the units' card pictures in it. A picture path that starts with it
    /// is copied there rather than under GameData (<see cref="DivisionExtras.CopyPictures"/>).
    /// </summary>
    public const string AssetsModdingFolder = "AssetsModding", SteelDivisionPictureFolder = AssetsModdingFolder + "/UnitsIcons";

    /// <summary>The texture name of a unit's own card picture, as the game names its own: "Texture_Button_Unit_EZ_X".</summary>
    public static string PictureTexture(string descriptor) => "Texture_Button_" + descriptor["Descriptor_".Length..];

    /// <summary>
    /// The texture name of a picture of the user's own for one of the game's units: "Texture_Button_EZ_Unit_X", so it
    /// is never the name of the game's own picture for it. The EZ is the change's prefix (<see cref="UnitValues.NamePrefix"/>).
    /// </summary>
    public static string EditedPictureTexture(string descriptor, string prefix = ModUnit.DefaultNamePrefix) => "Texture_Button_" + prefix + "_" + descriptor["Descriptor_".Length..];

    /// <summary>Where the export puts a unit's own card picture, under GameData: in its side's folder, as the game's are.</summary>
    private static string PicturePath(ModUnit unit, Unit madeFrom) =>
        PictureFolder + (unit.Side ?? madeFrom.Side) + "/" + ModUnit.ShortName(unit.Descriptor) + ".png";

    /// <summary>Where the export puts a picture of the user's own for one of the game's units: "EZ_Unit_X.png" in its side's folder.</summary>
    private static string EditedPicturePath(UnitEdit edit, Unit gameUnit) =>
        PictureFolder + (edit.Side ?? gameUnit.Side) + "/" + edit.NamePrefix + "_" + edit.Descriptor["Descriptor_".Length..] + ".png";

    /// <summary>
    /// A unit's name token, made from its descriptor as a division's is (<see cref="DivisionChangeRules.TextToken"/>):
    /// ten characters, the most Steel Division 2 takes.
    /// </summary>
    public static string NameToken(string descriptor) => TextToken(descriptor, "name");

    // ---- a model of the user's own ----

    /// <summary>The files the declarations of a unit's own models are added to (see <see cref="OwnModel"/>).</summary>
    public const string ModelResourcesFile = "SharedResources.ndf", AlternativesFile = "DepictionAlternatives.ndf", VehicleDepictionsFile = "DepictionVehicles.ndf",
        GhostsFile = "DepictionGhosts.ndf", ShowroomFile = "DepictionVehiclesShowroom.ndf";

    /// <summary>The Armory's key for the files a rule copies into the mod: each its kept file (File) and its place under GameData (Path, such as "Assets/3D/Units/...").</summary>
    public const string CarriedFilesKey = "CarriedFiles";

    /// <summary>
    /// The unit's look under its own key: its MimeticName, BlackHoleKey, model and showroom look (see <see cref="OwnModel"/>);
    /// in Steel Division 2, its depiction (<see cref="SteelDivisionModelRules"/>).
    /// </summary>
    /// <param name="own">The model.</param>
    /// <param name="lookOf">The game's unit whose look the unit has: itself, or the unit a new one is made from.</param>
    private IEnumerable<JsonObject> OwnModelActions(OwnModel own, Unit lookOf)
    {
        // a squad's or aircraft's look is its own through its look's copy (LookRules)
        if (own.Kind is not null) yield break;
        if (game == GameTitle.SteelDivision2)
        {
            if (SteelDivisionModel(own, lookOf) is not null) yield return Action("Depiction", SetValue, "~/Gfx_" + own.Key);
            yield break;
        }
        yield return Action("MimeticName", SetValue, "\"" + own.Key + "\"");
        yield return Action("BlackHoleKey", SetValue, "\"" + own.Key + "\"");
        yield return Action("ReferenceMesh", SetValue, own.ReferenceMesh());
        // the Armory's and the battlegroup editor's 3D view
        yield return Action("ShowRoomBlackHoleIdentifier", SetValue, "\"showroom_" + own.Key + "\"");
    }

    /// <summary>
    /// A unit's own model: its models' declarations (with the files the export copies), its detail levels, its
    /// depiction, its placement ghost and its showroom entry, each added to its file (see <see cref="OwnModel"/>).
    /// </summary>
    private void OwnModelRules(string descriptor, string unitName, OwnModel own, string change, Unit lookOf, UnitValues values)
    {
        // a squad's or aircraft's is written with its look's copy (LoadoutRules)
        if (own.Kind is not null) return;
        if (game == GameTitle.SteelDivision2)
        {
            SteelDivisionModelRules(descriptor, unitName, own, change, lookOf, SteelDivisionSwaps(values, lookOf.WeaponSet));
            return;
        }
        string modelName = own.Model("High")?.Name ?? own.ModelOfName ?? own.ModelOf ?? own.Files.FirstOrDefault(file => file.Level is not null)?.Name ?? "";
        string title = Line(unitName, "Units.Rule.Model", ("model", modelName));
        // a game model's levels are declared already: only those given a file of the user's own are declared
        if (own.Files.Count > 0)
        {
            JsonObject resources = Rule(AddRule(title, own.ResourcesText()), ModelResourcesFile, descriptor, "Model", change);
            ((JsonObject)resources[ArmoryKey]!)[CarriedFilesKey] = new JsonArray([.. own.Files.Select(file =>
                (JsonNode)new JsonObject { ["File"] = file.Kept, ["Path"] = own.Folder.Trim('/') + "/" + file.Name })]);
            // the file that has the game load the mod's models, once for all of them: the export makes it, no file of the game's holds it
            if (!packDeclared)
            {
                packDeclared = true;
                var pack = (JsonObject)Rule(AddRule(unitName + ": " + DivisionExtras.PackFile, DivisionExtras.MeshPackText), "", descriptor, "Add", change)[ArmoryKey]!;
                pack.Remove(FileKey);
                pack[DivisionExtras.PackFileKey] = "GameData/ResourcePacks/" + DivisionExtras.ModFolderBlank + "/" + DivisionExtras.PackFile;
            }
        }
        Rule(AddRule(title, own.AlternativesText()), AlternativesFile, descriptor, "Model", change);
        Rule(AddRule(title, own.DepictionText()), VehicleDepictionsFile, descriptor, "Model", change);
        Rule(AddRule(title, own.GhostText()), GhostsFile, descriptor, "Model", change);
        Rule(AddRule(title, own.ShowroomText()), ShowroomFile, descriptor, "Model", change);
    }

    /// <summary>The look a Steel Division 2 vehicle given another game unit's model is drawn with, firing its swapped weapons' own effects; null when it cannot be written.</summary>
    private SteelDivisionLooks.Model? SteelDivisionModel(OwnModel own, Unit lookOf, IReadOnlyDictionary<int, string>? swaps = null) =>
        own is { Kind: null, ModelOf: string of } && steelDivisionLooks is not null && units.TryGetValue(of, out Unit? model)
            ? steelDivisionLooks.ModelFor(lookOf.Look?.SteelDivisionDepiction ?? lookOf.Look?.Depiction, model.Look?.SteelDivisionDepiction ?? model.Look?.Depiction, own.Key, swaps)
            : null;

    /// <summary>
    /// The weapons a Steel Division 2 unit's changes swap that its look shows, by the number it fires them under
    /// ('weapon_effet_tagN'): each the new weapon (the game's, for the mod's copy of one). Empty when none.
    /// </summary>
    /// <param name="values">The unit's values, with its weapon changes.</param>
    /// <param name="ownLoadout">The loadout its look shows: its own, or for a new unit the one it is made from.</param>
    private Dictionary<int, string> SteelDivisionSwaps(UnitValues values, string? ownLoadout) => SteelDivisionSwaps(values, ownLoadout, out _);

    /// <inheritdoc cref="SteelDivisionSwaps(UnitValues, string?)"/>
    /// <param name="was">The weapon each number fired before.</param>
    private Dictionary<int, string> SteelDivisionSwaps(UnitValues values, string? ownLoadout, out Dictionary<int, string> was)
    {
        var swaps = new Dictionary<int, string>();
        was = [];
        string? from = values.LoadoutFrom ?? ownLoadout;
        if (game != GameTitle.SteelDivision2 || values.LoadoutChanges.Count == 0 || from is null || ownLoadout is null
            || !loadouts.TryGetValue(from, out Weapons.Loadout? start) || !loadouts.TryGetValue(ownLoadout, out Weapons.Loadout? own))
            return swaps;
        var shown = new Dictionary<int, string>();
        foreach (Weapons.LoadoutMount mount in own.Mounts)
            if (mount.WeaponNumber > 0) shown.TryAdd(mount.WeaponNumber, OriginalOf(mount.Ammunition));
        foreach ((int number, string ammunition) in WeaponsByNumber(start, values.LoadoutChanges))
            if (shown.TryGetValue(number, out string? before) && OriginalOf(ammunition) is string now && now != before)
            {
                swaps[number] = now;
                was[number] = before;
            }
        return swaps;
    }

    /// <summary>
    /// A Steel Division 2 unit whose swapped weapons its look shows, with no other unit's model: a copy of its own
    /// depiction under its own key, whose swapped weapons fire their own flashes and sounds (<see cref="SteelDivisionLooks.ModelFor"/>),
    /// the unit drawn with it. Gives the key of its list, for its turrets added; with another unit's model, that model's
    /// copy (written with its swaps by <see cref="SteelDivisionModelRules"/>); null when it keeps its depiction's.
    /// </summary>
    private string? SteelDivisionSwapLook(UnitValues values, string descriptor, string unitName, string? ownLoadout, string unitFile, string change, Unit looksOf, JsonObject weaponsRule)
    {
        if (values.OwnModel is OwnModel own && SteelDivisionModel(own, looksOf) is not null) return own.Key;
        Dictionary<int, string> swaps = SteelDivisionSwaps(values, ownLoadout, out Dictionary<int, string> was);
        string? depiction = looksOf.Look?.SteelDivisionDepiction ?? looksOf.Look?.Depiction;
        string key = Weapons.LoadoutRules.OwnLoadoutName(descriptor, values.NamePrefix)["WeaponDescriptor_".Length..];
        if (swaps.Count == 0 || steelDivisionLooks!.ModelFor(depiction, depiction, key, swaps) is not SteelDivisionLooks.Model model) return null;
        string title = Line(unitName, "Units.Rule.SwapLook", ("key", key));
        Rule(AddRule(title, model.Depiction), model.DepictionFile, descriptor, "Weapons", change);
        if (model.Blocks != "") Rule(AddRule(title, model.Blocks), SteelDivisionLooks.BlocksFile, descriptor, "Weapons", change);
        Rule(AddRule(title, model.List), SteelDivisionLooks.ListsFile, descriptor, "Weapons", change);
        Rule(new JsonObject
        {
            ["Name"] = title,
            ["Kind"] = "Edit",
            ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
            ["Actions"] = new JsonArray(Action("Depiction", SetValue, "~/Gfx_" + key)),
        }, unitFile, descriptor, "Weapons", change);
        if (model.Kept.Count > 0)
            ((JsonObject)weaponsRule["Params"]!)[NoteKey] = string.Join(" ", model.Kept.Select(number =>
                texts.Get("Units.Rule.FlashKept", ("weapon", WeaponName(swaps[number])), ("old", WeaponName(was[number])))));
        return key;
    }

    /// <summary>The files a Steel Division 2 unit's showroom unit and wreck are in, each naming the depiction it is drawn with.</summary>
    public const string SteelDivisionShowRoomUnitsFile = "ShowRoomUnits.ndf", SteelDivisionWrecksFile = "UniteCadavreDescriptor.ndf";

    /// <summary>How Steel Division 2 names a unit's showroom unit and wreck: the prefix, then the unit's name without "Descriptor_Unit_".</summary>
    private const string ShowRoomUnitPrefix = "Descriptor_ShowRoomUnit_", WreckPrefix = "Descriptor_UnitCadavre_";

    /// <summary>Whether a Steel Division 2 unit made by the mod has a game unit's model of its own, and so its own showroom unit and wreck.</summary>
    private bool HasOwnSteelDivisionModel(ModUnit unit, Unit madeFrom) =>
        game == GameTitle.SteelDivision2 && unit.OwnModel is OwnModel own && SteelDivisionModel(own, madeFrom) is not null;

    /// <summary>
    /// A Steel Division 2 vehicle given another game unit's model: a depiction of its own (Gfx_&lt;key&gt;, a copy of
    /// the model's, so it turns, moves and wrecks as the model does), whose weapons fire the unit's own flashes and
    /// sounds from the model's points (<see cref="SteelDivisionLooks.ModelFor"/>); the unit names it (its edit or copy
    /// rule), and so do a game unit's showroom unit and wreck; a new unit's are copies of those of the unit it is made from.
    /// </summary>
    private void SteelDivisionModelRules(string descriptor, string unitName, OwnModel own, string change, Unit lookOf, IReadOnlyDictionary<int, string> swaps)
    {
        if (SteelDivisionModel(own, lookOf, swaps) is not SteelDivisionLooks.Model model) return;
        string title = Line(unitName, "Units.Rule.Model", ("model", own.ModelOfName ?? own.ModelOf ?? ""));
        Rule(AddRule(title, model.Depiction), model.DepictionFile, descriptor, "Model", change);
        if (model.Blocks != "") Rule(AddRule(title, model.Blocks), SteelDivisionLooks.BlocksFile, descriptor, "Model", change);
        Rule(AddRule(title, model.List), SteelDivisionLooks.ListsFile, descriptor, "Model", change);
        string core = descriptor["Descriptor_Unit_".Length..];
        if (change != EditChange)
        {
            // a new unit's showroom unit and wreck are copies of those of the unit it is made from, drawn with its model
            string fromCore = lookOf.Descriptor["Descriptor_Unit_".Length..];
            foreach ((string file, string prefix) in new[] { (SteelDivisionShowRoomUnitsFile, ShowRoomUnitPrefix), (SteelDivisionWrecksFile, WreckPrefix) })
                Rule(new JsonObject
                {
                    ["Name"] = title,
                    ["Kind"] = "Clone",
                    ["Params"] = new JsonObject { ["Source"] = prefix + fromCore, ["NewName"] = prefix + core },
                    ["Actions"] = new JsonArray(Action("Depiction", SetValue, "~/Gfx_" + own.Key)),
                }, file, descriptor, "Model", change);
            return;
        }
        foreach ((string file, string shown) in new[] { (SteelDivisionShowRoomUnitsFile, ShowRoomUnitPrefix + core), (SteelDivisionWrecksFile, WreckPrefix + core) })
            Rule(new JsonObject
            {
                ["Name"] = title,
                ["Kind"] = "Edit",
                ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, shown)),
                ["Actions"] = new JsonArray(Action("Depiction", SetValue, "~/Gfx_" + own.Key)),
            }, file, descriptor, "Model", change);
    }

    /// <summary>An Add rule: NDF text added after a declaration of its file (at its end when the file has none of that name).</summary>
    private static JsonObject AddAfterRule(string name, string text, string after) => new()
    {
        ["Name"] = name,
        ["Kind"] = "Add",
        ["Params"] = new JsonObject { ["Text"] = text, ["Name"] = "", ["Position"] = "after", ["After"] = after },
    };

    /// <summary>An Add rule: NDF text added at the end of its file.</summary>
    private static JsonObject AddRule(string name, string text) => new()
    {
        ["Name"] = name,
        ["Kind"] = "Add",
        ["Params"] = new JsonObject { ["Text"] = text, ["Name"] = "" },
    };

    // ---- making rules ----

    /// <summary>A group heading for a unit's rules.</summary>
    private void Group(string unitName) => rules.Add(new JsonObject
    {
        ["Name"] = unitName,
        ["Kind"] = "Group",
        ["Enabled"] = true,
        ["LogicGate"] = "All",
        ["Conditions"] = new JsonArray(),
        ["Actions"] = new JsonArray(),
        ["Params"] = new JsonObject(),
        [ArmoryKey] = new JsonObject { [ShowsKey] = "Group" },
    });

    /// <summary>Adds a rule with what every rule has, and what the Armory knows of it; it is returned to add to.</summary>
    private JsonObject Rule(JsonObject rule, string file, string descriptor, string shows, string change)
    {
        rule["Enabled"] = true;
        rule["LogicGate"] = "All";
        rule["Conditions"] ??= new JsonArray();
        rule["Actions"] ??= new JsonArray();
        rule["Params"] ??= new JsonObject();
        // a unit's rules go together: one alone would leave the unit half made, or its picture missing
        rule[ArmoryKey] = new JsonObject { [FileKey] = file, [UnitKey] = descriptor, [ShowsKey] = shows, [ChangeKey] = change, [LockedKey] = true };
        rules.Add(rule);
        return rule;
    }

    /// <summary>A rule's name for a unit: "ABRAMS HUNTER: new unit, model of M1A1 ABRAMS".</summary>
    private string Line(string unitName, string what, params (string Name, object? Value)[] blanks) => unitName + ": " + texts.Get(what, blanks);
}
