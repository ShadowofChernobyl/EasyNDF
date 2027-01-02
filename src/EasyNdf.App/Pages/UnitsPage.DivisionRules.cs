using System.Text.Json.Nodes;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Divisions;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.App.Rules;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// Every division change made in the Armory goes through <see cref="ChangeDivisions"/>: it is refused when it needs a
/// file that is not on the Files tab (with a message saying which, every time); otherwise it is made, the mod's
/// Armory presets are made again from the changes (<see cref="ArmoryPresets"/>), and the mod is saved. Nothing
/// is kept that the Rules tab does not show.
/// </summary>
public partial class UnitsPage
{
    /// <summary>
    /// Makes a division change, unless a file it is written into is not on the Files tab. The change is tried on a
    /// copy of the mod first, so a refused one changes nothing. A change that only takes things back needs no file.
    /// The cards it leaves no place for in the division's Official Battlegroup go with it (<see cref="ChangeWithItsCards"/>),
    /// or in every division's (<see cref="TakeOutCardsWithoutPlace"/>), and a notice says which.
    /// </summary>
    /// <param name="change">The change, made to the mod given: once on the copy, then on the open mod.</param>
    /// <param name="division">The division it changes, if one: refused, saying why, when the open mod cannot change it (<see cref="WhyNotThisModsDivision"/>).</param>
    /// <returns>Whether it was made.</returns>
    private bool ChangeDivisions(Action<Mod> change, string? division = null)
    {
        if (division is not null && WhyNotThisModsDivision(division) is string notHere)
        {
            _ = MainView.Of(this).Messages.Tell(notHere, DialogIcon.Error);
            return false;
        }
        if (WhyChangesCannotBeMade() is string reason)
        {
            _ = TellWhyNot(reason);
            return false;
        }
        // a game the Armory writes in part only takes some changes: the others would be saved and never written
        Mod tried = OpenMod.DeepCopy();
        string cardsGone = "";
        IReadOnlyList<CardsTakenOut> taken = [];
        void Make(Mod mod)
        {
            if (division is null) change(mod);
            else cardsGone = ChangeWithItsCards(mod, change, division);
        }
        Make(tried);
        if (division is null && ChangesTabs(OpenMod, tried)) (taken, cardsGone) = TakeOutCardsWithoutPlace(OpenMod, tried);
        if (!UnitChangeRules.WritesEverythingOf(tried))
        {
            _ = MainView.Of(this).Messages.Tell(WhyNotWrittenForThisGame(tried), DialogIcon.Error);
            return false;
        }
        // a change the game's own files have no place for any more would be kept and never written
        if (GoneFor(tried).Count > 0)
        {
            _ = TellFilesGone(GoneFor(tried));
            return false;
        }
        List<string> missing = FilesMissingFor(tried);
        if (missing.Count > 0)
        {
            _ = MainView.Of(this).Messages.Tell(Texts.Count("Divisions.FilesMissing", missing.Count, ("files", string.Join(", ", missing))), DialogIcon.Error);
            return false;
        }
        onlyValuesChange = ChangesOnlyValues(OpenMod, tried);
        try
        {
            Make(OpenMod);
            // the cards found on the copy. Tuned for speed: looked for again, every battlegroup is gone through a second time
            foreach (CardsTakenOut cards in taken) TakeOut(OpenMod, cards, MadeBefore(cards.Division.Descriptor));
            SaveDivisionChanges();
        }
        finally { onlyValuesChange = false; }
        if (cardsGone != "") Notices.Say(cardsGone, NoticeKind.Caution);
        return true;
    }

    /// <summary>
    /// While a change to nothing but values of units and weapons is made: it is drawn once the units are read again with
    /// it (<see cref="drawWaitsForUnits"/>), as nothing else shown changes.
    /// </summary>
    private bool onlyValuesChange;

    /// <summary>Whether a change leaves every division, tab, nation, specialty, ability and weapon trait as it is, and adds and takes away no unit or weapon.</summary>
    private static bool ChangesOnlyValues(Mod before, Mod after)
    {
        static IEnumerable<string> Rest(Mod mod) =>
        [
            .. mod.Divisions.Select(division => division.ToJson().ToJsonString()), .. mod.Tabs.Select(tab => tab.ToJson().ToJsonString()), string.Join("|", mod.TabOrder ?? []),
            .. mod.Nations.Select(nation => nation.ToJson().ToJsonString()), .. mod.Specialties.Select(specialty => specialty.ToJson().ToJsonString()),
            .. mod.Abilities.Select(ability => ability.ToJson().ToJsonString()), .. mod.EffectEdits.Select(edit => edit.ToJson().ToJsonString()), .. mod.WeaponTraits.Select(trait => trait.ToJson().ToJsonString()),
            .. mod.Units.Select(unit => unit.Descriptor), .. mod.Weapons.Select(weapon => weapon.Descriptor),
        ];
        return Rest(before).SequenceEqual(Rest(after), StringComparer.Ordinal);
    }

    /// <summary>
    /// The files a change would write into that are not loaded on the Files tab for the source's game: those of the rules it adds or
    /// changes in the Armory presets, and UniteDescriptor.ndf for a generated division, whose units are made from it.
    /// UNITS.csv is not among them: it is the mod's own, and the export makes it when the Files tab has none.
    /// </summary>
    /// <param name="trial">A copy of the open mod with the change made; working its rules out gives its new divisions their deck numbers.</param>
    private List<string> FilesMissingFor(Mod trial)
    {
        JsonArray rules = RulesOf(trial);
        // Tuned for speed: with every file loaded that any of the rules writes, as nearly always, none is missing for
        // those of the change, and which those are need not be worked out. Keep it that way when tidying.
        if (FilesNotLoaded([.. rules]).Count == 0) return [];
        // copies, as working the rules out gives new divisions their deck numbers
        HashSet<string> before = [.. RulesOf(OpenMod.DeepCopy()).Select(rule => rule!.ToJsonString())];
        return FilesNotLoaded([.. rules.Where(rule => !before.Contains(rule!.ToJsonString()))]);
    }

    /// <summary>The files these rules write into, and those what they add is made from, that are not loaded on the Files tab for the source's game.</summary>
    private List<string> FilesNotLoaded(IReadOnlyCollection<JsonNode?> changed)
    {
        List<string> files = [.. changed
            .Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey])
            .OfType<string>()];
        // a generated division's units are made at export from the units on the Files tab
        if (GeneratedUnitLists.AnyIn(changed)) files.Add(UnitChangeRules.UnitsFileOf(GameUnits));
        // and a generated battlegroup is chosen by its units' weapons, and written into Decks.ndf and DeckPacks.ndf
        if (GeneratedBattlegroups.AnyIn(changed)) files.AddRange(Files.GeneratedListsMaker.BattlegroupFiles);
        IEnumerable<string> needed = files.Distinct(StringComparer.OrdinalIgnoreCase);
        var entries = MainView.Of(this).FilesTab.Model.Entries.Where(entry => !Files.TutorialSample.Is(entry)).ToList();
        // a file of another game would not take the change: only the mods of its own game run on it
        return [.. needed.Where(file => !entries.Any(entry => entry.Source is not null && entry.Game == Game && UnitReader.SameFile(file, entry.Name)))];
    }

    private JsonArray RulesOf(Mod mod) => ArmoryPresets.RulesFor(mod, GameDivisions, Texts.Catalog, UnitNameOf, GameBattlegroupCards, GameUnits, GameWeapons, GameLoadouts, ShownTabs(), gameUnits?.Catalog.Looks, gameUnits?.Catalog.SteelDivisionLooks, gameUnits?.Catalog.ArmorLevels, gameUnits?.Catalog.Traits);

    /// <summary>
    /// The source's loadouts before the open mod's rules, which units' weapon changes are made on: without them, no
    /// rule for a unit's weapons is made.
    /// </summary>
    private IReadOnlyDictionary<string, Data.Weapons.Loadout>? GameLoadouts => gameUnits?.Catalog.Loadouts;

    /// <summary>The source's units before the open mod's rules, which the units the mod adds are made from.</summary>
    private IReadOnlyList<Unit> GameUnits => gameUnits?.Catalog.Units ?? [];

    /// <summary>The battlegroup cards the game has, so a mod's rules add only those it lacks.</summary>
    private IReadOnlySet<string>? GameBattlegroupCards => gameUnits?.Catalog.BattlegroupCards;

    /// <summary>
    /// Why the Armory presets cannot be made again now; null when it can. Made again without a change's rules, the
    /// change would still be saved in the mod but shown nowhere and never exported, so it is not made at all:
    /// <list type="bullet">
    /// <item>the open mod is for another game than the source's: the changes would be made to the wrong game's files;</item>
    /// <item>Steel Division 2 lays its files out differently: only changes to its own units', weapons' and divisions'
    /// values can be written as rules yet (<see cref="UnitChangeRules.WritesEverythingOf"/>);</item>
    /// <item>without the source's divisions no rule can be made.</item>
    /// </list>
    /// A change to something the source does not have (a game update took it out or renamed it, or another source is
    /// chosen) stops nothing: the rules it has are kept as they are (<see cref="LostChanges"/>).
    /// </summary>
    /// <summary>Why a change cannot be made in the open mod now, with the reason a person can act on first; null when it can.</summary>
    private string? WhyChangesCannotBeMade() =>
        OtherGameReason
        // a change made while it can't be seen would be made blind
        ?? (ArmoryShowsModChanges ? null : Texts.Get("Units.ModChanges.OffEdit"))
        ?? (ModStack.Runs(OpenMod) ? null : Texts.Get("Units.ModChanges.ModOffEdit", ("mod", OpenMod.Name)))
        ?? WhyRulesCannotBeMade();

    private string? WhyRulesCannotBeMade()
    {
        if (OtherGameReason is string otherGame) return otherGame;
        if (!UnitChangeRules.WritesEverythingOf(OpenMod)) return WhyNotWrittenForThisGame(OpenMod);
        if (GameDivisions.Count == 0) return Texts.Get("Rules.Locked.ArmoryNotRead");
        if (GoneFor(OpenMod) is { Count: > 0 } gone) return FilesGoneText(gone);
        return null;
    }

    // ---- files the game no longer has ----

    /// <summary>The files a mod's Armory changes are written with that the game itself no longer has (<see cref="ArmoryFiles"/>), by name.</summary>
    private List<string> GoneFor(Mod mod) =>
        gameUnits is not { Source.Mod: null, Catalog.MissingFiles: { Count: > 0 } missing } || mod.Game != Game ? [] : [.. ArmoryFiles.NeededBy(mod).Intersect(missing, StringComparer.OrdinalIgnoreCase)];

    /// <summary>What is said about them where only words can be: "WARNO no longer has DivisionRules.ndf. …".</summary>
    private string FilesGoneText(IReadOnlyList<string> files) =>
        Texts.Get("Armory.Update.FileGone.Words", ("game", Game.Name), ("files", string.Join(", ", files))) + " " + Texts.Get("Armory.Update.FileGone.Text");

    private Task TellFilesGone(IReadOnlyList<string> files) =>
        ListPopup.Show(MainView.Of(this).Messages, DialogIcon.Error, Texts.Count("Armory.Update.FileGone.Title", files.Count, ("game", Game.Name)),
            Texts.Get("Armory.Update.FileGone.Text"), [.. files.Select(file => new PopupLine(file))]);

    /// <summary>Says why a change can't be made; files the game no longer has in a list of their own.</summary>
    private Task TellWhyNot(string reason) =>
        GoneFor(OpenMod) is { Count: > 0 } gone && reason == FilesGoneText(gone) ? TellFilesGone(gone) : MainView.Of(this).Messages.Tell(reason, DialogIcon.Error);

    /// <summary>
    /// Why the Rules tab cannot change the Armory's rules now (delete them, or make them editable); null when it can.
    /// </summary>
    public string? ArmoryRulesBlockedReason => WhyRulesCannotBeMade();

    /// <summary>The Armory presets made again from the mod's changes, and the mod saved.</summary>
    private void SaveDivisionChanges() => SaveDivisionChanges(OpenMod);

    /// <summary>As <see cref="SaveDivisionChanges()"/>, for a mod of the Armory's game other than the one it edits (one open on the Mods tab).</summary>
    private void SaveDivisionChanges(Mod mod)
    {
        // made again without some changes' rules, those changes would go unseen (see WhyRulesCannotBeMade)
        if (WhyRulesCannotBeMade() is not null) return;
        // still to be looked over since a game or app update: left to LookOver, which moves its weapon changes
        bool due = MadeBefore(mod);
        if (!due && GameStampNow is not null) LoadoutPlaces.Remember(mod, GameLoadouts);
        UpdateArmoryPresets(mod);
        // before the save, which files the change for Undo with it
        if (!due && GameStampNow is string game) ArmoryRulesMade.Remember(mod.Name, MainView.AppVersion, game);
        AppData.Current.Save(mod);
    }

    /// <summary>The game version the Armory shows (<see cref="ArmoryRulesMade.GameStamp"/>); null while a mod's folder is the source.</summary>
    private string? GameStampNow => gameUnits is { Source.Mod: null } game ? StampOf(game) : null;

    private static string StampOf(LoadedUnits game) => ArmoryRulesMade.GameStamp(Data.Game.GameInstall.BaseZipOf(game.Source.GameFolder));

    private void UpdateArmoryPresets(Mod mod)
    {
        if (gameUnits is not null) UpdateArmoryPresets(mod, gameUnits.Catalog, UnitNameOf, ShownTabs());
    }

    private static void UpdateArmoryPresets(Mod mod, UnitCatalog game, Func<string, string> unitName, IReadOnlyDictionary<string, string>? shownTabs) =>
        ArmoryPresets.Update(mod, game.Divisions, Texts.Catalog, unitName, ArmoryPartTexts.Name, game.BattlegroupCards, game.Units, game.Weapons ?? [], game.Loadouts, shownTabs, game.Looks, game.SteelDivisionLooks, game.ArmorLevels, game.Traits);

    /// <summary>
    /// A mod with division changes made before they were rules has no Armory preset yet, and one saved before the
    /// Armory had parts keeps all its rules in one: its presets are made the first time the Armory reads the mod's
    /// divisions, so its changes show on the Rules tab, each under its own part.
    /// </summary>
    private void MakeArmoryPresetsIfMissing()
    {
        if (GameDivisions.Count == 0 || !ArmoryPresetsNeedMaking()) return;
        // after the divisions are shown: saving tells every tab, this one too, which would draw it again meanwhile
        Dispatcher.BeginInvoke(() =>
        {
            if (ArmoryPresetsNeedMaking()) MainView.Of(this).History.WithoutStep(SaveDivisionChanges);
        });
    }

    /// <summary>
    /// Whether a mod's Armory presets were last made by an earlier version of the app, or from another version of the
    /// game. Only from the game itself: a mod's folder as the source may have been left behind by a game update.
    /// </summary>
    private bool MadeBefore(Mod mod) => gameUnits is { Source.Mod: null } game && IsDue(mod, game);

    /// <summary>Whether a mod is to be looked over (<see cref="LookOver"/>) with a game: its rules can be made from it, and were last made before it or before this version of the app.</summary>
    private static bool IsDue(Mod mod, LoadedUnits game) =>
        mod.Game == game.Source.Game && ArmoryPresets.HasAny(mod) && UnitChangeRules.WritesEverythingOf(mod) && game.Catalog.Divisions.Count > 0
        && !ArmoryFiles.NeededBy(mod).Intersect(game.Catalog.MissingFiles, StringComparer.OrdinalIgnoreCase).Any()
        && ArmoryRulesMade.AreOlder(mod.Name, MainView.AppVersion, StampOf(game));

    /// <summary>The open mod looked over once the Armory shows it, when it is due.</summary>
    private async void MakeArmoryPresetsAgainIfDue()
    {
        if (gameUnits is { Source.Mod: null } game && IsDue(OpenMod, game)) await LookOver(OpenMod, game, UnitNameOf, ShownTabs);
    }

    /// <summary>
    /// Before an export: the mods it runs looked over when they are due, as weapon changes made before a game update would
    /// hit the weapons that stand in their places now, as would numbers changed in the game's abilities, and a plane's speed or a
    /// road speed set in 1.3.2 or before did nothing in the game. Mods that change none of them wait for the Armory. The game is read for it when the Armory has not read
    /// it, once for a mod and game update.
    /// </summary>
    public async Task LookOverBeforeExport(IEnumerable<Mod> running)
    {
        foreach (IGrouping<Data.Game.GameTitle, Mod> ofGame in running.Where(mod => ArmoryPresets.HasAny(mod) && !lookedOver.Contains(mod.Name)
                     && (mod.EffectEdits.Count > 0 || mod.Units.Cast<UnitValues>().Concat(mod.UnitEdits).Any(values => values.LoadoutChanges.Count > 0 || values.Speed is not null || values.RoadSpeed is not null))).GroupBy(mod => mod.Game).ToList())
        {
            LoadedUnits? game = gameUnits is { Source.Mod: null } shown && shown.Source.Game == ofGame.Key ? shown : null;
            if (game is null)
            {
                await sources.LookOnceAsync();
                if (sources.Sources.FirstOrDefault(source => source.Mod is null && source.Game == ofGame.Key) is not UnitSource source) continue;
                string stamp = ArmoryRulesMade.GameStamp(Data.Game.GameInstall.BaseZipOf(source.GameFolder));
                if (!ofGame.Any(mod => ArmoryRulesMade.AreOlder(mod.Name, MainView.AppVersion, stamp))) continue;
                string cacheRoot = AppData.Current.Folders?.Cache ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EasyNDF", "Cache");
                try { game = await Task.Run(() => UnitLibrary.Load(source, cacheRoot)); }
                catch (Exception problem) when (problem is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException) { continue; }
            }
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Unit unit in game.Catalog.Units) names.TryAdd(unit.Descriptor, unit.Name);
            foreach (ModUnit unit in ModStack.RunningFor(ofGame.Key).SelectMany(mod => mod.Units)) names.TryAdd(unit.Descriptor, unit.Name);
            bool isShown = ReferenceEquals(game, gameUnits);
            foreach (Mod mod in ofGame.Where(mod => IsDue(mod, game)))
                // a tab's rules go by the units it shows, which the Armory alone knows
                if (isShown || (mod.Tabs.Count == 0 && mod.TabOrder is null))
                {
                    lookedOver.Add(mod.Name);
                    await LookOver(mod, game, descriptor => isShown ? UnitNameOf(descriptor) : names.GetValueOrDefault(descriptor, descriptor), () => isShown ? ShownTabs() : null);
                }
        }
    }

    /// <summary>The mods looked over for an export since the app started, by name: one that has to wait for the Armory does not have the game read again each time.</summary>
    private readonly HashSet<string> lookedOver = new(StringComparer.Ordinal);

    /// <summary>
    /// A mod's Armory presets an earlier version made, or made before a game update, made again: this version may write a
    /// change better, and the game may have moved the weapons its changes are for (<see cref="LoadoutPlaces"/>), or taken
    /// out what they change (<see cref="LostChanges"/>). Each is said, and the mod is left as it is when neither did.
    /// Once the units the mods' rules make are known, as the rules are named after them; when one is not (the mod adding
    /// it is off), at a later visit.
    /// </summary>
    private async Task LookOver(Mod mod, LoadedUnits game, Func<string, string> unitName, Func<IReadOnlyDictionary<string, string>?> shownTabs)
    {
        // never in the middle of an Undo that brought it here, which would not know of it
        await System.Windows.Threading.Dispatcher.Yield();
        UnitCatalog catalog = game.Catalog;
        // the weapons it takes off are found by their whole text, which a game update can change
        HashSet<string> loadouts = [.. mod.Units.Cast<UnitValues>().Concat(mod.UnitEdits).Where(values => values.LoadoutChanges.Any(change => change.Kind == LoadoutChange.Remove))
            .Select(values => values.LoadoutFrom).OfType<string>()];
        HashSet<string> changed = [.. mod.UnitEdits.Where(edit => edit.LoadoutChanges.Count > 0).Select(edit => edit.Descriptor), .. mod.Units.Where(unit => unit.LoadoutChanges.Count > 0).Select(unit => unit.MadeFrom)];
        loadouts.UnionWith(catalog.Units.Where(unit => changed.Contains(unit.Descriptor)).Select(unit => unit.WeaponSet).OfType<string>());
        Dictionary<string, List<List<string>>> texts = [];
        if (loadouts.Count > 0)
            try
            {
                texts = await Task.Run(() =>
                {
                    using var files = new GameDataFiles(Data.Game.GameInstall.BaseZipOf(game.Source.GameFolder));
                    using System.IO.TextReader? file = files.Open("Generated/Gameplay/Gfx/" + UnitChangeRules.LoadoutsFile);
                    return file is null ? [] : LoadoutRules.MountTexts(file, loadouts);
                });
            }
            catch (Exception problem) when (problem is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or Engine.Ndf.NdfParseException)
            {
                return; // the game's file can't be read now: at a later visit
            }
        // deleted, or done meanwhile
        if (!AppData.Current.Mods.Contains(mod) || !IsDue(mod, game)) return;
        string? MountText(string loadout, int turret, int mount) =>
            texts.TryGetValue(loadout, out List<List<string>>? turrets) && turret < turrets.Count && mount < turrets[turret].Count ? turrets[turret][mount] : null;
        // tried on a copy, so a mod nothing changes in is not saved
        Mod made = mod.DeepCopy();
        List<LoadoutPlaces.Followed> followed = LoadoutPlaces.Follow(made, catalog.Units, catalog.Loadouts, MountText);
        bool otherwise = LoadoutPlaces.RefreshTexts(made, MountText) | LoadoutPlaces.Remember(made, catalog.Loadouts) | EffectEdit.Follow(made, catalog.Abilities);
        UpdateArmoryPresets(made, catalog, unitName, shownTabs());
        static int Unnamed(Mod mod) => ArmoryPresets.RulesOf(mod).Count(rule => ((string?)rule?["Name"])?.Contains("Descriptor_", StringComparison.Ordinal) == true);
        LostChanges lost = LostChanges.Of(mod, catalog.Divisions, catalog.Units, catalog.Weapons ?? [], catalog.Loadouts);
        if (lost.IsEmpty && Unnamed(made) > Unnamed(mod)) return;
        bool same = ArmoryPresets.SameRules(made, mod);
        if (followed.Count > 0)
            try { SessionLog.Write("Mods", $"{mod.Name}: weapon changes moved after a game update; backup {RemovedNamesFix.BackUp(mod)}"); }
            catch (Exception problem) when (problem is System.IO.IOException or UnauthorizedAccessException) { return; } // nothing is moved without a copy
        if (!same || followed.Count > 0 || otherwise)
            MainView.Of(this).History.WithoutStep(() =>
            {
                ArmoryRulesMade.Remember(mod.Name, MainView.AppVersion, StampOf(game));
                LoadoutPlaces.Follow(mod, catalog.Units, catalog.Loadouts, MountText);
                LoadoutPlaces.RefreshTexts(mod, MountText);
                LoadoutPlaces.Remember(mod, catalog.Loadouts);
                EffectEdit.Follow(mod, catalog.Abilities);
                UpdateArmoryPresets(mod, catalog, unitName, shownTabs());
                AppData.Current.Save(mod);
            });
        else MainView.Of(this).History.WithoutStep(() => ArmoryRulesMade.Remember(mod.Name, MainView.AppVersion, StampOf(game)));
        if (followed.Count > 0) SayMoved(followed, game, unitName);
        else if (!same) Notices.Say(Texts.Get("Divisions.Rules.MadeAgain", ("mod", mod.Name), ("version", MainView.AppVersion)));
        if (!lost.IsEmpty) SayRemoved(mod, lost, game.Source.Game.Name);
    }

    /// <summary>"WARNO moved weapons on 2 units. Your changes moved too.", with the list behind Show.</summary>
    private void SayMoved(IReadOnlyList<LoadoutPlaces.Followed> followed, LoadedUnits game, Func<string, string> unitName)
    {
        var weaponNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Weapon weapon in game.Catalog.Weapons ?? []) weaponNames.TryAdd(weapon.Descriptor, weapon.Name);
        string NameOf(LoadoutPlaces.WeaponMove move) => move.Weapon == "" ? Texts.Get("Armory.Update.Turret", ("number", move.Turret + 1)) : weaponNames.GetValueOrDefault(move.Weapon) ?? Weapon.NameOf(move.Weapon);
        List<PopupLine> lines = [.. followed.SelectMany(unit => unit.Weapons.Select(move => new PopupLine(unitName(unit.Descriptor), Texts.Get("Armory.Update.Turret", ("number", move.Turret + 1)),
            NameOf(move), IsBad: move.IsGone, End: move.IsGone ? Texts.Get("Armory.Update.Moved.Gone")
                : move.NowTurret != move.Turret ? Texts.Get("Armory.Update.Moved.Turret", ("from", move.Turret + 1), ("to", move.NowTurret + 1))
                : Texts.Get("Armory.Update.Moved.Place", ("from", move.Place + 1), ("to", move.NowPlace + 1)))))];
        Notices.Say(Texts.Count("Armory.Update.Moved", followed.Count, ("game", game.Source.Game.Name)), NoticeKind.Caution, new NoticeAction(Texts.Get("Armory.Update.Show"),
            () => _ = ListPopup.Show(MainView.Of(this).Messages, DialogIcon.Warning, Texts.Get("Armory.Update.Moved.Title"), "", lines)));
    }

    /// <summary>"WARNO removed 3 things My Mod changes.", with the list behind Show, each line opening its rule.</summary>
    private void SayRemoved(Mod mod, LostChanges lost, string game)
    {
        Notices.Say(Texts.Count("Armory.Update.Removed", lost.Missing.Count, ("game", game), ("mod", mod.Name)), NoticeKind.Caution, new NoticeAction(Texts.Get("Armory.Update.Show"), () =>
        {
            List<PopupLine> lines = [.. lost.Missing.Select(thing =>
            {
                List<(System.Text.Json.Nodes.JsonNode Rule, string Heading)> rules = RulesFor(mod, thing);
                string name = thing.Kind switch
                {
                    LostKind.Weapon => Weapon.NameOf(thing.Descriptor),
                    LostKind.Division => UnitReader.DivisionNameFromDescriptor(thing.Descriptor),
                    // the heading of a change to the unit itself is its name
                    LostKind.Unit when rules.FirstOrDefault(each => (string?)each.Rule[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == thing.Descriptor).Heading is { Length: > 0 } heading => heading,
                    LostKind.Unit => UnitReader.NameFromDescriptor(thing.Descriptor, thing.Descriptor[(thing.Descriptor.LastIndexOf('_') + 1)..]),
                    _ => thing.Descriptor,
                };
                return new PopupLine(name, KindName(thing.Kind), RulesModel.CountRules(rules.Count), Open: rules.Count == 0 ? null : () => MainView.Of(this).RulesTab.ShowRule(mod, rules[0].Rule));
            })];
            _ = ListPopup.Show(MainView.Of(this).Messages, DialogIcon.Warning, Texts.Get("Armory.Update.Removed.Title", ("game", game)), Texts.Get("Armory.Update.Removed.Text"), lines);
        }));
    }

    /// <summary>A mod's Armory rules for something the game no longer has, each with the heading it is under.</summary>
    private static List<(System.Text.Json.Nodes.JsonNode Rule, string Heading)> RulesFor(Mod mod, LostThing thing)
    {
        var found = new List<(System.Text.Json.Nodes.JsonNode, string)>();
        foreach (ModPreset preset in ArmoryPresets.AllOf(mod))
        {
            string heading = "";
            foreach (System.Text.Json.Nodes.JsonNode? rule in preset.Rules)
            {
                if ((string?)rule?["Kind"] == "Group") heading = (string?)rule["Name"] ?? "";
                else if (rule?[DivisionChangeRules.ArmoryKey] is System.Text.Json.Nodes.JsonObject armory && ArmoryPresets.IsLocked(rule)
                    && (thing.Own.Contains((string?)(armory[UnitChangeRules.UnitKey] ?? armory[WeaponChangeRules.WeaponKey] ?? armory[DivisionChangeRules.DivisionKey]) ?? "")
                        || ((string?)armory[DivisionChangeRules.ChangeKey])?.StartsWith("Unit:" + thing.Descriptor + ":", StringComparison.Ordinal) == true))
                    found.Add((rule, heading));
            }
        }
        return found;
    }

    /// <summary>What kind of thing it is, as the lists say it.</summary>
    internal static string KindName(LostKind kind) => Texts.Get(kind switch
    {
        LostKind.Unit => "Units.Table.Unit",
        LostKind.Weapon => "Units.Weapons.Weapon",
        LostKind.Division => "Divisions.Pane.Division",
        _ => "Armory.Update.Loadout",
    });

    /// <summary>
    /// Whether the open mod's Armory presets are missing for its changes, keep rules in the wrong part's preset, or lack
    /// the rules of units' weapon changes (an earlier version made the presets without them).
    /// </summary>
    private bool ArmoryPresetsNeedMaking() =>
        (HasArmoryChanges(OpenMod) && !ArmoryPresets.HasAny(OpenMod)) || ArmoryPresets.HasRulesOutOfPlace(OpenMod) || LacksLoadoutRules(OpenMod)
        || LacksDeckNumberRules(OpenMod) || KeepsEmptiedTurrets(OpenMod);

    /// <summary>
    /// Whether a number for deck codes the mod gives a unit has no rule in its Armory presets: a mod file can carry the
    /// numbers without their rules (one made by another tool).
    /// </summary>
    private static bool LacksDeckNumberRules(Mod mod)
    {
        if (mod.UnitDeckNumbers.Count == 0) return false;
        HashSet<string> numbered = [.. ArmoryPresets.RulesOf(mod)
            .Where(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == UnitChangeRules.DeckNumberChange)
            .Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey]).OfType<string>()];
        return mod.UnitDeckNumbers.Keys.Any(unit => !numbered.Contains(unit));
    }

    /// <summary>
    /// Whether a unit of the mod has weapon changes the Armory presets have no rule for, in WeaponDescriptor.ndf, while
    /// the source has the loadout they are made on (so the rules can be made).
    /// </summary>
    private bool LacksLoadoutRules(Mod mod)
    {
        var unitsWithRules = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Text.Json.Nodes.JsonNode? rule in ArmoryPresets.RulesOf(mod))
            if ((string?)rule?["Armory"]?["File"] == UnitChangeRules.LoadoutsFile && (string?)rule?["Armory"]?["Unit"] is string unit) unitsWithRules.Add(unit);
        IEnumerable<(string Descriptor, UnitValues Values)> changed =
            mod.Units.Select(unit => (unit.Descriptor, (UnitValues)unit)).Concat(mod.UnitEdits.Select(edit => (edit.Descriptor, (UnitValues)edit)));
        return changed.Any(each => each.Values.LoadoutChanges.Count > 0 && !unitsWithRules.Contains(each.Descriptor)
            && each.Values.LoadoutFrom is string from && GameLoadouts?.ContainsKey(from) == true);
    }

    /// <summary>
    /// Whether a unit of the mod has a turret its weapon changes leave with no weapon, which its rules do not take out
    /// (an earlier version left it, and WARNO's mod generation crashes on it: <see cref="LoadoutRules.EmptiedTurrets"/>).
    /// </summary>
    private bool KeepsEmptiedTurrets(Mod mod)
    {
        var unitsTakingOut = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Text.Json.Nodes.JsonNode? rule in ArmoryPresets.RulesOf(mod))
            if ((string?)rule?["Armory"]?["File"] == UnitChangeRules.LoadoutsFile && (string?)rule?["Armory"]?["Unit"] is string unit
                && rule?["Actions"] is System.Text.Json.Nodes.JsonArray actions
                && actions.Any(action => ((string?)action?["Target"])?.StartsWith("TurretDescriptorList > [", StringComparison.Ordinal) == true))
                unitsTakingOut.Add(unit);
        IEnumerable<(string Descriptor, UnitValues Values)> changed =
            mod.Units.Select(unit => (unit.Descriptor, (UnitValues)unit)).Concat(mod.UnitEdits.Select(edit => (edit.Descriptor, (UnitValues)edit)));
        return changed.Any(each => !unitsTakingOut.Contains(each.Descriptor) && each.Values.LoadoutChanges.Count > 0
            && each.Values.LoadoutFrom is string from && GameLoadouts?.GetValueOrDefault(from) is Loadout original
            && LoadoutRules.EmptiedTurrets(original, each.Values.LoadoutChanges).Any(turret => turret.TagText is not null || turret.Bone is not null));
    }

    /// <summary>Whether a mod has changes made in the Armory, which its Armory presets hold as rules.</summary>
    private static bool HasArmoryChanges(Mod mod) =>
        mod.Divisions.Count > 0 || mod.Units.Count > 0 || mod.UnitEdits.Count > 0 || mod.WeaponEdits.Count > 0 || mod.Weapons.Count > 0 || mod.WeaponTraits.Count > 0 || mod.EffectEdits.Count > 0 || mod.Tabs.Count > 0 || mod.TabOrder is not null;

    /// <summary>
    /// The division marks (<see cref="DivisionMarks"/>) compare the division shown with the source's own, before any
    /// rule, and name the Armory presets' rules.
    /// </summary>
    private void UseDivisionMarks() =>
        DivisionMarks.Use(gameUnits?.Catalog.Divisions ?? [], chosenDivision, OpenMod.Name, ShowsOpenMod ? ArmoryPresets.RulesOf(OpenMod) : [], GeneratedBeforeChanges(),
            ArmoryShowsModChanges ? [.. ModStack.RunningFor(Game).Where(mod => !ReferenceEquals(mod, OpenMod))] : []);

    /// <summary>
    /// The generated division chosen as its generation makes it, before the user's own changes to its units; null when
    /// the division chosen is not a generated one.
    /// </summary>
    private Division? GeneratedBeforeChanges()
    {
        if (chosenDivision is null || EntryShown(chosenDivision.Descriptor) is not { IsGenerated: true } entry) return null;
        Division? start = GameDivisions.FirstOrDefault(division => division.Descriptor == entry.StartsFrom);
        if (start is null) return null;
        ModDivision plain = entry.Copy();
        plain.Added = [];
        plain.Removed = [];
        return plain.Apply(Rosters.StartOf(plain, start));
    }

    /// <summary>
    /// The units of the generated division chosen whose numbers are as its generation makes them, which the table shows
    /// dimmed; empty for any other division.
    /// </summary>
    private IReadOnlySet<string> UnitsAsGenerated()
    {
        if (chosenDivision is null || EntryShown(chosenDivision.Descriptor) is not { IsGenerated: true } entry) return new HashSet<string>();
        return new HashSet<string>(chosenDivision.Units.Select(unit => unit.Unit).Where(unit => !entry.Added.Any(added => added.Unit == unit)), StringComparer.Ordinal);
    }

    /// <summary>A unit's name as the Armory shows it, by its descriptor, one the open mod has just added too; the descriptor for a unit the source does not have.</summary>
    private string UnitNameOf(string descriptor) => unitsByDescriptor.TryGetValue(descriptor, out Unit? unit) ? unit.Name
        : OpenMod.Units.FirstOrDefault(each => each.Descriptor == descriptor)?.Name ?? descriptor;

    /// <summary>
    /// Whether the Armory has read a source's divisions: the Armory presets are made from them, so without them it
    /// could not be made again.
    /// </summary>
    public bool CanMakeEditable => WhyRulesCannotBeMade() is null;

    /// <summary>
    /// Whether the Armory can make a mod's Armory rules again: it has read a source of the mod's game. The mod is the
    /// one the rules are in (open on the Mods tab), which need not be the one the Armory edits.
    /// </summary>
    public bool CanMakeEditableIn(Mod mod) => CanMakeEditable && mod.Game == Game;

    /// <summary>
    /// Make Editable, from the Rules tab: the change's rules are kept by hand from now on, and the Armory lets go of
    /// the change. Those the export fills in get what it would write now first, so there is something to edit.
    /// </summary>
    /// <param name="mod">The mod the rule is in: the one open on the Mods tab, which need not be the one the Armory edits.</param>
    public async Task MakeEditable(JsonNode rule, Mod mod)
    {
        if (!CanMakeEditableIn(mod)) return;
        IReadOnlyDictionary<JsonNode, string> texts = new Dictionary<JsonNode, string>();
        try
        {
            texts = await MainView.Of(this).FilesTab.Runner.TextsMadeWith(mod, rule);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or EasyNdf.Engine.Ndf.NdfParseException)
        {
            // a file they are made from cannot be read now: they stay empty, and the export fills them in as before
        }
        // the Armory may have been changed, or put on another game, meanwhile
        if (!CanMakeEditableIn(mod)) return;
        ArmoryPresets.MakeEditable(mod, GameDivisions, rule, GameUnits, gameUnits?.Catalog.ArmorLevels, GameWeapons, GameLoadouts);
        foreach ((JsonNode made, string text) in texts)
            if (!ArmoryPresets.IsLocked(made) && made["Params"] is JsonObject parameters) parameters["Text"] = text;
        SaveDivisionChanges(mod);
    }

    /// <summary>
    /// Rules kept by hand deleted on the Rules tab: when a specialty or an ability has none left, the Armory lets go of it
    /// and makes its units' rules again without it (<see cref="ArmoryPresets.KeptWithoutRules"/>).
    /// </summary>
    public void HandRulesDeleted(Mod mod)
    {
        if (CanMakeEditableIn(mod) && ArmoryPresets.KeptWithoutRules(mod).Any()) SaveDivisionChanges(mod);
    }

    /// <summary>What deleting rules of an Armory preset on the Rules tab takes back, and what goes with them; nothing is changed yet.</summary>
    /// <param name="mod">The mod the rules are in: the one open on the Mods tab, which need not be the one the Armory edits.</param>
    public ArmoryTakeBack PlanTakeBack(IReadOnlyList<JsonNode?> rules, Mod mod) =>
        new(mod, rules, each => new ArmoryOrigins(each, GameDivisions, GameUnits, GameWeapons, GameLoadouts, gameUnits?.Catalog.ArmorLevels), UpdateArmoryPresets);

    /// <summary>The question before it.</summary>
    /// <param name="others">How many rules of the user's own are deleted with them.</param>
    internal TakeBackQuestion QuestionFor(ArmoryTakeBack plan, IReadOnlyList<JsonNode?> rules, int others, Mod mod) => new(plan, rules, others, mod, gameUnits!.Catalog);

    /// <summary>The Armory takes the changes back that the rules deleted come from, and the presets are made again without them.</summary>
    public void TakeBack(ArmoryTakeBack plan, Mod mod)
    {
        if (!CanMakeEditableIn(mod)) return;
        Mod before = mod.DeepCopy();
        plan.Apply();
        string cardsGone = TakeOutCardsWithoutPlace(before, mod, isShown: ReferenceEquals(mod, OpenMod)).Said;
        SaveDivisionChanges(mod);
        if (cardsGone != "") Notices.Say(cardsGone, NoticeKind.Caution);
    }

    /// <summary>
    /// Show in Armory, from the Rules tab: the division the rule is for is chosen in the Armory, the unit it adds is
    /// selected on the Units sub-tab, or the weapon it changes on the Weapons sub-tab.
    /// </summary>
    public void ShowWhatRuleChanges(JsonNode rule)
    {
        if (ArmoryTakeBack.SubjectOf(rule) is ArmorySubject subject) Show(subject);
    }

    /// <summary>A unit, a weapon or a division shown in the Armory, as Show in Armory asks.</summary>
    public void Show(ArmorySubject subject)
    {
        if (subject.Kind == ArmorySubjectKind.Weapon) ShowWeapon(subject.Name);
        else if (subject.Kind == ArmorySubjectKind.Division) ShowDivisionNamed(subject.Name);
        else if (loaded?.Catalog.Units.FirstOrDefault(unit => unit.Descriptor == subject.Name) is Unit unit) ShowInUnits(unit);
    }
}
