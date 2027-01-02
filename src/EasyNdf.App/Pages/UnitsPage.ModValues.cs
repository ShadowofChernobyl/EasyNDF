using EasyNdf.App.Files;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.App.Weapons;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Armory shows the open mod's values (<see cref="OpenModUnits"/>): after a source is read, and whenever the open
/// mod, its rules or the Files tab's files change, the units are read again as the mod's rules make them, and the
/// values they change are marked (<see cref="ModMarks"/>). It happens only while the tab shows; a change made
/// elsewhere is caught up with when it is shown again.
/// </summary>
public partial class UnitsPage
{
    /// <summary>The units as the source has them, before the open mod's rules; null until a source has been read.</summary>
    private LoadedUnits? gameUnits;

    /// <summary>
    /// What the units shown were last worked out from: a fingerprint of <see cref="OpenModUnits.InputsOf"/>. Tuned for
    /// memory: the text itself holds every rule run, some 80 MB with WARNO ACTUAL on. Keep it that way when tidying.
    /// </summary>
    private string modValuesFrom = "";

    /// <summary>The units as the open mod's rules make them, before the units it adds in the Armory are put in; null until read.</summary>
    private ModUnits? unitsByRules;

    /// <summary>The units the open mod adds and changes in the Armory as they were last shown, as the mod file keeps them.</summary>
    private string addedUnitsShown = "";

    /// <summary>Counts the reads started, so one that a newer one has overtaken is ignored when it ends.</summary>
    private int modValueReads;

    /// <summary>The newest read while it is under way, else 0: a change of the open mod's own shows meanwhile, on the values read before, and leaves the card up.</summary>
    private int modValueReadUnderWay;

    private RunOnceSoon modValuesSoon = null!;

    /// <summary>Listens for changes to the mods; the Files tab's changes are passed on by the main view.</summary>
    private void PrepareModValues()
    {
        modValuesSoon = new RunOnceSoon(ShowModValuesSoon);
        AppData.Current.ModsChanged += _ => ModValuesMayHaveChanged();
        // "Show mods' changes" turned on or off: the divisions follow at once, the units once read again
        ModChangesSwitch.Changed += () =>
        {
            if (loaded is null) return;
            ModChanged();
            ModValuesMayHaveChanged();
        };
    }

    /// <summary>
    /// Something the mod's values depend on may have changed: they are worked out again soon while the tab shows,
    /// or when it is next shown.
    /// </summary>
    public void ModValuesMayHaveChanged()
    {
        if (IsDrawn && gameUnits is not null) modValuesSoon.Ask();
    }

    /// <summary>
    /// <see cref="ShowModValues"/>, asked for by a change. Awaited here, so an error in it reaches the app's error
    /// message (and Errors.txt) instead of being lost with its task.
    /// </summary>
    private async void ShowModValuesSoon() => await ShowModValues();

    /// <summary>
    /// The setting "Mark changed values" turned on or off: everything is drawn again, with the marks or without them;
    /// while the tab is hidden, when it is next shown.
    /// </summary>
    public void MarksSettingChanged()
    {
        if (loaded is null) return;
        if (!IsDrawn)
        {
            redrawWhenShown = true;
            return;
        }
        ShowAll();
    }

    /// <summary>
    /// Reads the units as the open mod makes them, unless nothing they depend on has changed, and shows them with
    /// their changes marked, and the units the mod adds in the Armory with them. The unit selected, the units compared
    /// and the division chosen stay.
    /// </summary>
    private async Task ShowModValues()
    {
        if (gameUnits is not LoadedUnits game || MainView.Find(this) is not MainView main)
        {
            DrawIfWaiting();
            return;
        }
        // the pictures and flags the mods shown bring (a division's emblem, a new unit's picture, a nation's flag),
        // found again only when the mods change: drawn with the units below when they differ
        // (the open mod's always, as its divisions show either way)
        List<Data.Mod> modsShown = ArmoryShowsModChanges ? [.. Mods.ModStack.RunningFor(game.Source.Game).Append(OpenMod).Distinct()] : [OpenMod];
        ModPictureSources modPictures = ModPictureSources.Of(modsShown, AppData.Current.ModFileStore);
        // the names of the nations they add, the open mod's last so its own take the place of another's
        UnitNames.ModNations = modsShown.OrderBy(mod => mod == OpenMod).SelectMany(mod => mod.Nations).GroupBy(nation => nation.Code)
            .ToDictionary(group => group.Key, group => group.Last().Name);
        bool picturesChanged = UnitPictureLibrary.Current?.UseModPictures(modPictures) == true;
        // the tutorial's sample Ammunition.ndf is not the game's: the Armory leaves it out
        var entries = main.FilesTab.Model.Entries.Where(entry => !Files.TutorialSample.Is(entry)).ToList();
        var settings = RunSettings.From(AppData.Current.Settings);
        // with "Show mods' changes" off, the units are shown as the source has them
        string inputs = ArmoryShowsModChanges ? OpenModUnits.InputsOf(entries, OpenMod, game.Source.Game, settings) : "as the source has them";
        bool readNow = inputs != modValuesFrom;
        if (readNow && !ArmoryShowsModChanges)
        {
            modValuesFrom = inputs;
            ++modValueReads;
            modValueReadUnderWay = 0;
            unitsByRules = new ModUnits(game.Catalog, UnitChanges.None);
        }
        else if (readNow)
        {
            modValuesFrom = inputs;
            // reading them takes a while: the change shows meanwhile, under the note that says so
            DrawIfWaiting();
            int mine = ++modValueReads;
            modValueReadUnderWay = mine;
            ModUnits read;
            StartApplyingMods(mine);
            try
            {
                read = await OpenModUnits.Read(game, entries, OpenMod, settings,
                    new Progress<ModApplyStep>(step => { if (mine == modValueReads) ShowApplyingStep(step); }));
            }
            catch (Exception problem) when (problem is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException
                or Engine.Ndf.NdfParseException)
            {
                // the game's files could not be read again (moved, or in use), or a file on the Files tab is not valid NDF
                // (the Files tab says so when it is run): the values stay as they are, and are worked out again at the
                // next change
                modValuesFrom = "";
                StopApplyingMods(mine);
                return;
            }
            finally
            {
                if (modValueReadUnderWay == mine) modValueReadUnderWay = 0;
            }
            // a newer read, or another source read meanwhile, wins
            if (mine != modValueReads || !ReferenceEquals(game, gameUnits)) return;
            unitsByRules = read;
            ShowApplyingStep(ModApplyStep.Showing);
        }
        // the units the mod adds and changes are not in its rules' run (their rules are locked), so they are looked at on their own
        string added = AddedUnitsText();
        if (!readNow && added == addedUnitsShown && !picturesChanged)
        {
            DrawIfWaiting();
            return;
        }
        addedUnitsShown = added;
        try
        {
            ShowUnitsMadeBy(unitsByRules ?? new ModUnits(game.Catalog, UnitChanges.None));
        }
        finally
        {
            if (modValueReadUnderWay == 0) StopApplyingMods(modValueReads);
            DrawIfWaiting();
        }
        // once they are drawn: saving tells every tab, this one too
        if (ArmoryShowsModChanges) _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, MakeArmoryPresetsAgainIfDue);
    }

    /// <summary>
    /// The units as the mods shown make them, when they are not the source's own: kept beside the source's, for the
    /// usage readout.
    /// </summary>
    internal int ModdedUnitCount => unitsByRules is ModUnits read && !ReferenceEquals(read.Catalog, gameUnits?.Catalog) ? read.Catalog.Units.Count : 0;

    /// <summary>
    /// "Some of your mod's changes aren't shown", while a game mod is the source and files on the Files tab with the
    /// open mod's rules are not that game mod's own copies; the tooltip names them and says why.
    /// </summary>
    private void ShowFilesNotShown(IReadOnlyList<string> files, Data.Units.UnitSource source)
    {
        NotShownText.Visibility = files.Count > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        NotShownText.ToolTip = files.Count == 0 ? null
            : Texts.Get("Units.ModFilesNotShown.Tip", ("files", string.Join(", ", files.Distinct(StringComparer.OrdinalIgnoreCase))), ("source", source.Name));
    }

    /// <summary>The units and weapons the open mod adds and changes in the Armory, as the mod file keeps them, to tell when they change.</summary>
    private string AddedUnitsText() =>
        string.Join("\n", new[] { "shown " + ShowsOpenMod }.Concat(OpenMod.Units.Select(unit => unit.ToJson().ToJsonString())
            .Concat(OpenMod.UnitEdits.Select(edit => "edit " + edit.ToJson().ToJsonString()))
            .Concat(OpenMod.WeaponEdits.Select(edit => "weapon edit " + edit.ToJson().ToJsonString()))
            .Concat(OpenMod.Weapons.Select(weapon => "weapon " + weapon.ToJson().ToJsonString()))
            .Concat(OpenMod.Specialties.Select(specialty => "specialty " + specialty.ToJson().ToJsonString()))
            .Concat(OpenMod.WeaponTraits.Select(trait => "weapon trait " + trait.ToJson().ToJsonString()))));

    /// <summary>The units the open mod adds and changes, shown at once as it makes them, on the units as its rules made them last; those are read again after any change.</summary>
    private void ShowAddedUnits()
    {
        string added = AddedUnitsText();
        if (gameUnits is not LoadedUnits game || added == addedUnitsShown) return;
        addedUnitsShown = added;
        ShowUnitsMadeBy(unitsByRules ?? new ModUnits(game.Catalog, UnitChanges.None));
    }

    /// <summary>What the open mod's specialties, and the traits of its weapons, do to the units.</summary>
    private UnitEffects EffectsOnUnits() => new(OpenMod, GameUnits, GameWeapons, GameLoadouts, gameUnits?.Catalog.ArmorLevels);

    /// <summary>The open mod's weapon traits as the Armory was last drawn with them.</summary>
    private string traitsDrawn = "";

    /// <summary>
    /// Shows the units as the open mod's rules make them, with the units it adds in the Armory; nothing is drawn again
    /// when neither before nor now does the mod change anything.
    /// </summary>
    private void ShowUnitsMadeBy(ModUnits byRules)
    {
        if (gameUnits is not LoadedUnits game) return;
        ShowFilesNotShown(byRules.FilesNotShown, game.Source);
        ModUnits shown = WithWeaponChanges(WithAddedUnits(WithOtherModsUnits(WithHandPictures(WithEditedUnits(byRules, game.Catalog)))), game.Catalog);
        bool nothingBefore = ModMarks.Changes.Count == 0 && WeaponMarks.Changes.Count == 0 && ReferenceEquals(loaded?.Catalog, game.Catalog);
        bool nothingNow = shown.Changes.Count == 0 && shown.WeaponChanges.Count == 0 && ReferenceEquals(shown.Catalog, game.Catalog);
        // a trait of the game's given another name or icon changes no weapon, but is named and drawn on many
        string traits = string.Join("\n", OpenMod.WeaponTraits.Select(trait => trait.ToJson().ToJsonString()));
        bool sameTraits = traits == traitsDrawn;
        traitsDrawn = traits;
        if (nothingBefore && nothingNow && sameTraits) return;
        ModMarks.Changes = shown.Changes;
        WeaponMarks.Changes = shown.WeaponChanges;
        loaded = game with { Catalog = shown.Catalog };
        ShowUnitsAgain();
    }

    /// <summary>
    /// The units with the open mod's changes to them in the Armory (<see cref="UnitEdit"/>), each made on the unit as
    /// the mod's rules make it, and marked against the game's. The same units are given back when the mod changes none.
    /// </summary>
    /// <param name="byRules">The units as the mod's rules make them.</param>
    /// <param name="game">The units as the source has them, before any rule, for the marks.</param>
    private ModUnits WithEditedUnits(ModUnits byRules, UnitCatalog game)
    {
        if (!ShowsOpenMod) return byRules;
        // a game specialty the mod changes reaches every unit that has it, and a weapon's trait every one that carries the
        // weapon, whether or not the mod changes the unit
        UnitEffects effects = EffectsOnUnits();
        if (OpenMod.UnitEdits.Count == 0 && !effects.Any) return byRules;
        var gameByDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in game.Units) gameByDescriptor.TryAdd(unit.Descriptor, unit);
        var editsByDescriptor = new Dictionary<string, UnitEdit>(StringComparer.Ordinal);
        foreach (UnitEdit edit in OpenMod.UnitEdits) editsByDescriptor.TryAdd(edit.Descriptor, edit);

        var units = new List<Unit>(byRules.Catalog.Units.Count);
        var marks = new List<(Unit Game, Unit Shown, IReadOnlyCollection<string> Fields, string Rule)>();
        Dictionary<string, Weapon> weapons = WeaponsByDescriptor(byRules.Catalog);
        foreach (Unit unit in byRules.Catalog.Units)
        {
            UnitEdit? own = editsByDescriptor.GetValueOrDefault(unit.Descriptor);
            if ((own is null && !effects.Reaches(unit)) || !gameByDescriptor.TryGetValue(unit.Descriptor, out Unit? gameUnit)
                // with what its specialties and weapons do, as the rules write it
                || effects.GivenToUnit(own, gameUnit) is not UnitEdit edit || (own is null && edit.ChangesNothing))
            {
                units.Add(unit);
                continue;
            }
            // its file run with the Armory's changes as rules, then the hand rules: it is as the game gets it, its name and picture
            // aside, and its weapons, whose file is not run so: it names a loadout of its own that is not there
            Unit shown = edit.WithLoadoutChanges(byRules.RunWithArmoryRules.Contains(unit.File) ? unit.WithNameAndPicture(edit.Name ?? unit.Name, PictureFileOf(edit.PictureFile)) : edit.Apply(unit),
                unit.Descriptor, byRules.Catalog.Loadouts, weapons);
            units.Add(shown);
            // the weapons its changes swap, take off or add are its change's too
            IEnumerable<string> weaponFields = edit.LoadoutChanges.Count == 0 ? [] : UnitChanges.FieldsChanged(unit, shown).Where(IsWeaponField);
            // and what follows from its changes: the strength and forward deployment its traits make, the road speed its speed takes along
            IEnumerable<string> following = new[] { (UnitField.Strength, shown.Strength != unit.Strength), (UnitField.ForwardDeploy, shown.ForwardDeploy != unit.ForwardDeploy), (UnitField.RoadSpeed, shown.RoadSpeed != unit.RoadSpeed) }
                .Where(each => each.Item2 && edit.Given(each.Item1) is null).Select(each => each.Item1);
            marks.Add((gameUnit, shown, [.. edit.FieldsChanged().Concat(weaponFields).Concat(following)], UnitChangeRules.EditRuleName(edit, gameUnit, Texts.Catalog)));
        }
        if (marks.Count == 0) return byRules;
        UnitCatalog catalog = byRules.Catalog with { Units = units };
        return byRules with { Catalog = catalog, Changes = byRules.Changes.WithEdited(OpenMod.Name, marks) };
    }

    /// <summary>
    /// The units with those the open mod adds in the Armory, each made from its unit as the mod's rules make that one,
    /// as the export copies it from the file those rules give. A unit the source has already, because the source is
    /// the mod's own export, is shown as the mod has it now, in its place: the export is an older copy, without the
    /// changes made since. The others are put in after the source's. A unit made from one the source does not have is
    /// left out. The same units are given back when the mod adds none.
    /// </summary>
    private ModUnits WithAddedUnits(ModUnits byRules)
    {
        if (!ShowsOpenMod || OpenMod.Units.Count == 0) return byRules;
        var byDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in byRules.Catalog.Units) byDescriptor.TryAdd(unit.Descriptor, unit);
        var made = new Dictionary<string, Unit>(StringComparer.Ordinal);
        Dictionary<string, Weapon> weapons = WeaponsByDescriptor(byRules.Catalog);
        UnitEffects effects = EffectsOnUnits();
        foreach (ModUnit unit in OpenMod.Units)
            // made by the Armory's rules, then the hand rules, in a file run so: as the game gets it, its name, picture and weapons aside
            if (byDescriptor.TryGetValue(unit.Descriptor, out Unit? byArmoryRules) && byRules.RunWithArmoryRules.Contains(byArmoryRules.File))
            {
                // with no weapons changed on itself, it has the loadout of the unit it is made from, which can be one of that one's own
                (UnitValues changed, string owner) = unit.LoadoutChanges.Count == 0 && UnitEdit.Of(OpenMod, unit.MadeFrom) is UnitEdit original ? (original, unit.MadeFrom) : ((UnitValues)unit, unit.Descriptor);
                made.TryAdd(unit.Descriptor, changed.WithLoadoutChanges(byArmoryRules.WithNameAndPicture(unit.Name, PictureFileOf(unit.PictureFile)), owner, byRules.Catalog.Loadouts, weapons));
            }
            else if (byDescriptor.TryGetValue(unit.MadeFrom, out Unit? madeFrom))
                made.TryAdd(unit.Descriptor, unit.WithLoadoutChanges(WithItsEffects(unit, effects).Apply(madeFrom), unit.Descriptor, byRules.Catalog.Loadouts, weapons));
        if (made.Count == 0) return byRules;

        // an earlier export of a unit gives way to the unit as the mod has it, where the export put it
        List<Unit> units = [.. byRules.Catalog.Units.Select(unit => made.GetValueOrDefault(unit.Descriptor) ?? unit)];
        units.AddRange(made.Values.Where(unit => !byDescriptor.ContainsKey(unit.Descriptor)));
        UnitCatalog catalog = byRules.Catalog with { Units = units };
        return byRules with { Catalog = catalog, Changes = byRules.Changes.WithAdded(OpenMod.Name, made.Keys) };
    }

    /// <summary>A unit the open mod adds, with what its specialties and weapons do, as the rules write it.</summary>
    /// <param name="unit">The unit.</param>
    /// <param name="effects">What the mod's specialties and weapon traits do to units.</param>
    private ModUnit WithItsEffects(ModUnit unit, UnitEffects effects) =>
        effects.Any && GameUnits.FirstOrDefault(each => each.Descriptor == unit.MadeFrom) is Unit gameUnit ? effects.GivenToCopy(unit, gameUnit) : unit;

    /// <summary>
    /// The units the other mods that are on add in the Armory, with the names and pictures those mods give them. Their
    /// rules make the units, but a new unit's name is in its mod's own texts and its picture is the user's file, which
    /// the game's files read do not have: without this, such a unit was named after its descriptor and drawn with its
    /// model's picture. The same units are given back when no other mod adds any.
    /// </summary>
    private ModUnits WithOtherModsUnits(ModUnits byRules)
    {
        if (!ArmoryShowsModChanges) return byRules;
        var given = new Dictionary<string, ModUnit>(StringComparer.Ordinal);
        foreach (Data.Mod mod in Mods.ModStack.RunningFor(Game).Where(mod => !ReferenceEquals(mod, OpenMod)))
            foreach (ModUnit unit in mod.Units) given[unit.Descriptor] = unit;
        if (given.Count == 0) return byRules;
        bool changed = false;
        List<Unit> units = [.. byRules.Catalog.Units.Select(unit =>
        {
            if (!given.TryGetValue(unit.Descriptor, out ModUnit? added)) return unit;
            changed = true;
            return unit.WithNameAndPicture(added.Name, PictureFileOf(added.PictureFile));
        })];
        return changed ? byRules with { Catalog = byRules.Catalog with { Units = units } } : byRules;
    }

    /// <summary>
    /// The units with the pictures the mods' File rules kept by hand put where the units' pictures are read from: a
    /// unit's picture made editable in the Mods tab, or one a rule set copies in. The game's files read do not have
    /// those pictures, so without this the unit was drawn with the game's. The same units are given back when no
    /// such rule gives a unit's picture.
    /// </summary>
    private ModUnits WithHandPictures(ModUnits byRules)
    {
        if (!ArmoryShowsModChanges) return byRules;
        Dictionary<string, List<Func<string?>>> pictures = HandPictures();
        if (pictures.Count == 0) return byRules;
        // the last one that is there; looked for only when a unit's picture is one of them, as nearly none of the files the mods carry are.
        // Tuned for speed: Keep it that way when tidying.
        string? FileAt(string place) => pictures.TryGetValue(place, out List<Func<string?>>? files) ? files.AsEnumerable().Reverse().Select(find => find()).FirstOrDefault(file => file is not null) : null;
        bool changed = false;
        List<Unit> units = [.. byRules.Catalog.Units.Select(unit =>
        {
            if (unit.PictureSource is not string source || FileAt(PicturePlace(source)) is not string file) return unit;
            changed = true;
            return unit.WithNameAndPicture(unit.Name, file);
        })];
        return changed ? byRules with { Catalog = byRules.Catalog with { Units = units } } : byRules;
    }

    /// <summary>
    /// The pictures the File rules kept by hand of the mods that are on copy into the mod, by where they go
    /// (<see cref="PicturePlace"/>), each what finds the file on this computer (null when it is not there): the Armory's
    /// rules made editable, and the rule sets' File rules. A later mod's picture for the same place wins, as on export.
    /// </summary>
    private Dictionary<string, List<Func<string?>>> HandPictures()
    {
        var pictures = new Dictionary<string, List<Func<string?>>>(StringComparer.OrdinalIgnoreCase);
        void Add(string place, Func<string?> find)
        {
            if (!pictures.TryGetValue(place, out List<Func<string?>>? files)) pictures[place] = files = [];
            files.Add(find);
        }
        foreach (Data.Mod mod in Mods.ModStack.RunningFor(Game))
        {
            foreach (System.Text.Json.Nodes.JsonNode rule in DivisionExtras.RulesThatAreOn(ArmoryPresets.RulesOf(mod)))
                if (!ArmoryPresets.IsLocked(rule) && (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PicturePathKey] is string place
                    && (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PictureFileKey] is string named)
                    Add(PicturePlace(place), () => PictureFileOf(named));
            // each rule set judged on its own; a later one's file for a place wins
            IEnumerable<FileAndTextRules.CarriedFile> files = mod.PresetsInOrder().Where(ruleSet => !ruleSet.IsArmoryPreset)
                .SelectMany(ruleSet => ruleSet.FromRules(FilesCarried, FilesCarriedBy));
            foreach (FileAndTextRules.CarriedFile carried in FileAndTextRules.LastOfEachPlace(files))
                Add(PicturePlace(carried.Destination), () => AppData.Current.ModFileStore.PathOf(carried.StoredName) is string kept && System.IO.File.Exists(kept) ? kept : null);
        }
        return pictures;
    }

    /// <summary>The files a rule set's File rules carry, judged on its own, for <see cref="Data.ModPreset.FromRules"/>.</summary>
    private static readonly object FilesCarried = new();

    private static List<FileAndTextRules.CarriedFile> FilesCarriedBy(System.Text.Json.Nodes.JsonArray rules) => FileAndTextRules.FilesOf(FileAndTextRules.EachInItsOwnRuleSet([rules]));

    /// <summary>Works out what the Armory asks of a rule set put away, ahead of when it does (<see cref="ArmoryAhead"/>).</summary>
    internal static void PrepareRuleSet(Data.ModPreset ruleSet)
    {
        ruleSet.PrepareFromRules(NamesMade, NamesMadeBy);
        if (!ruleSet.IsArmoryPreset) ruleSet.PrepareFromRules(FilesCarried, FilesCarriedBy);
    }

    /// <summary>A picture's place under GameData, the same however it is written: "GameData:/Assets/2D/x.png", "GameData/Assets/2D/x.png" or with backslashes.</summary>
    private static string PicturePlace(string path)
    {
        string place = path.Replace('\\', '/').TrimStart('/');
        foreach (string start in new[] { "GameData:/", "GameData/" })
            if (place.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return place[start.Length..].TrimStart('/');
        return place;
    }

    /// <summary>
    /// A picture a mod keeps, where it is on this computer: as the mod file names it, or, for a mod made on another
    /// computer, the file of that name among the app's kept pictures; null when it is in neither place.
    /// </summary>
    private static string? PictureFileOf(string? kept)
    {
        if (string.IsNullOrEmpty(kept)) return null;
        if (System.IO.File.Exists(kept)) return kept;
        if (ModFolders.FindPicture(kept) is string moved) return moved;
        string folder = AppData.Current.Folders?.Pictures ?? Data.AppFolders.TemporaryPictures;
        string here = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(kept));
        return System.IO.File.Exists(here) ? here : null;
    }

    /// <summary>Whether a unit's field is one of its weapons' (<see cref="UnitField.OfWeapon"/>), their count or longest range.</summary>
    private static bool IsWeaponField(string field) =>
        field.StartsWith("Weapon", StringComparison.Ordinal) || field == UnitField.LongestRange;

    /// <summary>A catalog's weapons by descriptor.</summary>
    private static Dictionary<string, Weapon> WeaponsByDescriptor(UnitCatalog catalog)
    {
        var weapons = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in catalog.Weapons ?? []) weapons.TryAdd(weapon.Descriptor, weapon);
        return weapons;
    }

    /// <summary>
    /// The units and weapons with the open mod's weapon changes in the Armory (<see cref="ModWeaponView"/>): its
    /// changes to the game's weapons and the copies it adds, carried by the units given them, all marked against the
    /// game's. The same units are given back when the mod changes no weapon.
    /// </summary>
    /// <param name="shown">The units as the mod's rules and its other Armory changes make them.</param>
    /// <param name="game">The units as the source has them, before any rule, for the marks.</param>
    private ModUnits WithWeaponChanges(ModUnits shown, UnitCatalog game)
    {
        if (!ShowsOpenMod) return shown;
        ModWeaponView.Result result = ModWeaponView.Apply(OpenMod, shown.Catalog, game, Texts.Catalog);
        if (ReferenceEquals(result.Catalog, shown.Catalog)) return shown;
        return shown with
        {
            Catalog = result.Catalog,
            Changes = shown.Changes.WithEdited(OpenMod.Name, result.UnitMarks),
            WeaponChanges = shown.WeaponChanges.WithArmory(OpenMod.Name, result.WeaponMarks),
        };
    }

    /// <summary>
    /// Shows the units just read in place of those shown, keeping what was selected and compared: the same units, by
    /// their descriptors, as read now.
    /// </summary>
    private void ShowUnitsAgain()
    {
        if (loaded is null) return;
        var byDescriptor = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in loaded.Catalog.Units) byDescriptor.TryAdd(unit.Descriptor, unit);
        Unit? Now(Unit? unit) => unit is not null && byDescriptor.TryGetValue(unit.Descriptor, out Unit? found) ? found : null;

        List<Unit> stillCompared = [.. compared.Select(Now).OfType<Unit>()];
        compared.Clear();
        compared.AddRange(stillCompared);
        pinned = Now(pinned);
        // the units selected are their new copies before the view is drawn, which keeps only units it shows
        isRenewingSelection = true;
        try { selection.Renew(Now); }
        finally { isRenewingSelection = false; }
        // the same source read again: the types folded away stay folded
        HashSet<string> folded = [.. foldedCategories];
        HashSet<string> foldedInBattlegroup = [.. foldedBattlegroupCategories];
        ReadDivisions();
        foldedCategories.UnionWith(folded);
        foldedBattlegroupCategories.UnionWith(foldedInBattlegroup);
        // brought up to date for the export's check while the tab is hidden: drawn when next shown
        if (onlyBringingUpToDate && !IsVisible)
        {
            redrawWhenShown = true;
            return;
        }
        ShowAll();
    }

    /// <summary>While the units selected give way to their new copies: the Unit pane is not drawn for it, as everything is drawn right after.</summary>
    private bool isRenewingSelection;

    /// <summary>
    /// A change to values of units or weapons, or Undo, waits to be drawn until the units are read again with it, a moment later and
    /// before the screen is: drawn at once as well, everything was drawn twice, first with the old values. Tuned for
    /// speed: Keep it that way when tidying.
    /// </summary>
    private bool drawWaitsForUnits;

    /// <summary>Draws a change that waited for units (<see cref="drawWaitsForUnits"/>) and was not drawn with them, as none of them changed.</summary>
    private void DrawIfWaiting()
    {
        if (!drawWaitsForUnits) return;
        onlyCardsChange = onlyCardsPutBack;
        try { ApplyMod(chosenDivision?.Descriptor); }
        finally { onlyCardsChange = onlyCardsPutBack = false; }
    }

    /// <summary>Whether Undo or Redo put back nothing but battlegroups' cards, of what the Armory shows (<see cref="DifferOnlyInCards"/>).</summary>
    private bool onlyCardsPutBack;

    /// <summary>
    /// The units as the mods that are on make them now, worked out even while the tab is hidden: Run export checks the
    /// divisions with them, and the Files tab's files may have changed since the Armory was last shown.
    /// </summary>
    public async Task BringModValuesUpToDate()
    {
        if (gameUnits is null) return;
        onlyBringingUpToDate = true;
        try
        {
            await ShowModValues();
        }
        finally
        {
            onlyBringingUpToDate = false;
        }
    }

    /// <summary>Whether the units are being worked out for the export's check alone, so not drawn while the tab is hidden.</summary>
    private bool onlyBringingUpToDate;
}
