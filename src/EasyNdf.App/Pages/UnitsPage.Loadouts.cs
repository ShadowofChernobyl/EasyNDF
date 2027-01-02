using System.IO;
using System.Windows;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Files;
using EasyNdf.App.Text;
using EasyNdf.App.Weapons;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Unit pane's weapons editor (<see cref="LoadoutEditor"/>): a unit's loadout, turret by turret, its weapons swapped,
/// changed as copies of the user's own, taken off and added. Each change is kept with the unit's other changes (its
/// <see cref="UnitValues.LoadoutChanges"/>) and goes through <see cref="ChangeDivisions"/>, as every Armory change
/// does: refused when a file it is written into (WeaponDescriptor.ndf, the unit's file) is not on the Files tab,
/// otherwise saved as locked rules in the Units preset, with Undo. The unit gets a loadout of its own, a copy of the
/// one it had, so no other unit's weapons change.
/// </summary>
public partial class UnitsPage
{
    /// <inheritdoc/>
    public FrameworkElement? LoadoutEditorFor(Unit unit)
    {
        // a unit the Armory does not change (one a mod's own rules make) shows its turrets as they are, when the
        // source as shown has its loadout
        if (!CanChangeUnit(unit))
            return unit.WeaponSet is string set && loaded?.Catalog.Loadouts?.GetValueOrDefault(set) is Loadout shown
                ? LoadoutEditor.Build(shown, [], ShownWeapons(), new ShownLoadoutActions(this, unit)) : null;
        // another mod gives the unit weapons of its own and the open mod changes none: they show as that mod makes
        // them, as they are in the game, and that mod changes them (the open mod's copy would be of the game's)
        if (OtherModChangingWeapons(unit) is string otherMod && loaded?.Catalog.Loadouts?.GetValueOrDefault(unit.WeaponSet ?? "") is Loadout byOtherMod)
            return new System.Windows.Controls.StackPanel { Children =
            {
                LoadoutEditor.Build(byOtherMod, [], ShownWeapons(), new ShownLoadoutActions(this, unit)),
                Units.UnitPane.Muted(Texts.Get("Weapons.Loadout.OtherMod", ("mod", otherMod)), new Thickness(0, 2, 0, 0)),
            } };
        if (OriginalLoadoutOf(unit) is not Loadout original) return null;
        IReadOnlyList<LoadoutChange> changes = LoadoutChangesOf(unit);
        Dictionary<string, Weapon> weapons = ShownWeapons();
        // in the pane, the Checks go under the turrets
        FrameworkElement checks = LoadoutEditor.Checks(original, changes, weapons, LoadoutFactsFor(unit, original, isNewUnit: false, unit.File),
            change => TakeBackLoadoutChange(unit, change));
        checks.Margin = new Thickness(0, 6, 0, 0);
        return new System.Windows.Controls.StackPanel { Children = { LoadoutEditor.Build(original, changes, weapons, new UnitLoadoutActions(this, unit)), checks } };
    }

    /// <summary>What the Checks say about a unit's loadout: whose it is, what it becomes, and the files it is written into.</summary>
    /// <param name="unit">The unit; for a unit being made, its model.</param>
    /// <param name="original">The loadout the changes are made on.</param>
    /// <param name="isNewUnit">Whether the unit is being made in the New Unit window.</param>
    /// <param name="unitFile">The file the unit is written into.</param>
    /// <param name="ownLoadout">The unit's own loadout, when the unit is not <paramref name="unit"/>.</param>
    /// <param name="pending">The New Unit window's copies not made yet.</param>
    private LoadoutFacts LoadoutFactsFor(Unit unit, Loadout original, bool isNewUnit, string unitFile, string? ownLoadout = null, PendingLoadout? pending = null)
    {
        List<string> files = [UnitChangeRules.LoadoutsFile, Path.GetFileName(unitFile)];
        IReadOnlyList<string> lookFiles = gameUnits?.Catalog.Looks?.FilesOf(GameUnitOf(unit)) ?? [];
        // Steel Division 2's turrets added fire and aim through the depiction files' lists
        IReadOnlyList<LoadoutChange> changes = pending?.Changes ?? LoadoutChangesOf(unit);
        Unit shown = CopiedOf(unit) ?? GameUnitOf(unit);
        if (gameUnits?.Catalog.SteelDivisionLooks is Data.Units.SteelDivisionLooks steelDivision && changes.Any(change => change.Kind == LoadoutChange.NewTurret)
            && steelDivision.HasList(shown.Look?.SteelDivisionDepiction ?? shown.Look?.Depiction))
            lookFiles = [Data.Units.SteelDivisionLooks.BlocksFile, Data.Units.SteelDivisionLooks.ListsFile, Data.Units.SteelDivisionLooks.OperatorsFile];
        bool vehicle = gameUnits?.Catalog.Looks?.VehicleOf(GameUnitOf(unit).Look?.Depiction) is not null;
        List<string> missing = [.. files.Concat(lookFiles).Distinct().Where(file => LoadedFile(file) is null)];
        return new LoadoutFacts(unit.Name, isNewUnit, original.Descriptor, ownLoadout ?? LoadoutRules.OwnLoadoutName(unit.Descriptor, UnitValues.PrefixOf(OpenMod, unit.Descriptor)), [.. files.Distinct()], missing,
            lookFiles, ShowsOwnFor(unit, pending), vehicle, pending?.Soldiers ?? unit.Soldiers ?? GameUnitOf(unit).Soldiers, SharedBoxesMayDiffer: Game == Data.Game.GameTitle.SteelDivision2,
            // the Soldiers row changed: each soldier still needs a weapon
            SoldiersChanged: (pending?.Soldiers ?? unit.Soldiers) is int own && own != shown.Soldiers);
    }

    /// <summary>
    /// The game's unit a unit's look is asked of: once its weapons change, the unit has a look of its own (EZ_...),
    /// which the looks do not know. The unit itself for one the mod adds.
    /// </summary>
    private Unit GameUnitOf(Unit unit) => GameUnits.FirstOrDefault(game => game.Descriptor == unit.Descriptor) ?? unit;

    /// <summary>
    /// Whether a unit shows a weapon put in its loadout as itself (<see cref="WeaponLooks.ShowsOwn"/>), a copy as its
    /// original; null for each when the source has no looks (another game).
    /// </summary>
    /// <param name="unit">The unit; for a unit being made, its model.</param>
    /// <param name="pending">The New Unit window's copies not made yet.</param>
    private Func<Weapon, bool?> ShowsOwnFor(Unit unit, PendingLoadout? pending = null)
    {
        Unit gameUnit = GameUnitOf(unit);
        return weapon =>
        {
            if (gameUnits?.Catalog.Looks is not WeaponLooks looks) return null;
            string original = weapon.Descriptor;
            for (int step = 0; step < 10 && WeaponChangeRules.WeaponsOf(OpenMod).Concat(pending?.Copies ?? []).FirstOrDefault(copy => copy.Descriptor == original) is { MadeFrom.Length: > 0 } copy; step++)
                original = copy.MadeFrom;
            return looks.ShowsOwn(gameUnit, original);
        };
    }

    /// <summary>
    /// The loadout a unit's weapon changes are made on: the one they were first made on, else the unit's own as the
    /// source has it, or for a unit the mod adds, its model's. Null when the source has none the editor can lay out.
    /// </summary>
    private Loadout? OriginalLoadoutOf(Unit unit)
    {
        string? from = ValuesOf(OpenMod, unit.Descriptor)?.LoadoutFrom;
        if (from is null)
        {
            string modelOrUnit = OpenMod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor)?.MadeFrom ?? unit.Descriptor;
            from = GameUnits.FirstOrDefault(each => each.Descriptor == modelOrUnit)?.WeaponSet;
        }
        return from is null ? null : gameUnits?.Catalog.Loadouts?.GetValueOrDefault(from);
    }

    /// <summary>
    /// The mod that is on and gives one of the source's units weapons of its own in the Armory, while the open mod
    /// changes none of its weapons and the Armory shows the mods' changes; the last such mod in the order, as its
    /// weapons are the ones the game gets. Null for none.
    /// </summary>
    private string? OtherModChangingWeapons(Unit unit)
    {
        if (!ArmoryShowsModChanges || !IsSourceUnit(unit) || IsAddedUnit(unit) || ValuesOf(OpenMod, unit.Descriptor) is { } own && (own.LoadoutFrom is not null || own.LoadoutChanges.Count > 0))
            return null;
        return Mods.ModStack.RunningFor(Game).LastOrDefault(mod => !ReferenceEquals(mod, OpenMod) && UnitEdit.Of(mod, unit.Descriptor)?.LoadoutChanges.Count > 0)?.Name;
    }

    /// <summary>
    /// Whether a change can't be made in the open mod now (it is off on the Mods tab, say): said at once, before a
    /// window opens to choose the change, as New Unit does, rather than after it is chosen.
    /// </summary>
    private bool RefusedBeforeOpening()
    {
        if (WhyChangesCannotBeMade() is not string reason) return false;
        _ = TellWhyNot(reason);
        return true;
    }

    /// <summary>The open mod's changes to a unit's weapons; none when it has none.</summary>
    private IReadOnlyList<LoadoutChange> LoadoutChangesOf(Unit unit) => ValuesOf(OpenMod, unit.Descriptor)?.LoadoutChanges ?? [];

    /// <summary>The values a mod gives a unit: those of a unit it adds, or its change to one of the source's; null for neither.</summary>
    private static UnitValues? ValuesOf(Mod mod, string descriptor) =>
        (UnitValues?)mod.Units.FirstOrDefault(each => each.Descriptor == descriptor) ?? UnitEdit.Of(mod, descriptor);

    /// <summary>The weapons as the Armory shows them, the open mod's copies among them, by descriptor.</summary>
    private Dictionary<string, Weapon> ShownWeapons()
    {
        var weapons = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in loaded?.Catalog.Weapons ?? []) weapons.TryAdd(weapon.Descriptor, weapon);
        return weapons;
    }

    /// <summary>
    /// Changes a unit's weapon changes in the open mod: those of a unit it adds, or its change to one of the source's,
    /// which is let go of once it changes nothing. The first change gives the unit its own loadout: the mod's copies of
    /// weapons given the loadout it had are given its own too, so it keeps carrying them.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="change">Changes the list, given the mod being changed (a trial copy first, then the open mod).</param>
    private bool ChangeLoadout(Unit unit, Action<List<LoadoutChange>, Mod> change)
    {
        string descriptor = unit.Descriptor;
        string? from = OriginalLoadoutOf(unit)?.Descriptor;
        string own = LoadoutRules.OwnLoadoutName(descriptor, UnitValues.PrefixOf(OpenMod, descriptor));
        bool isAdded = IsAddedUnit(unit);
        return ChangeDivisions(mod =>
        {
            UnitValues values = isAdded ? mod.Units.First(each => each.Descriptor == descriptor) : UnitEdit.For(mod, descriptor);
            bool first = values.LoadoutChanges.Count == 0;
            values.LoadoutFrom ??= from;
            change(values.LoadoutChanges, mod);
            if (values.LoadoutChanges.Count == 0)
            {
                values.LoadoutFrom = null;
                if (!first) ModWeapon.LetGoOfOwnLoadout(mod, own);
            }
            else if (first && from is not null) ModWeapon.FollowOwnLoadout(mod, from, own);
            if (!isAdded) UnitEdit.LetGoOfIfEmpty(mod, descriptor);
        });
    }

    /// <summary>
    /// A copy of a weapon, of the open mod's own, for a unit: named after the weapon and the unit, given to no loadout
    /// (the unit's change mounts it). Its descriptor; it is added to the mod given.
    /// </summary>
    private string NewCopyFor(Weapon weapon, Unit unit, Mod mod)
    {
        string name = Texts.Get("Weapons.Loadout.CopyName", ("weapon", weapon.Name), ("unit", unit.Name));
        IEnumerable<string> taken = ShownWeapons().Keys.Concat(mod.Weapons.Select(copy => copy.Descriptor));
        string descriptor = ModWeapon.NewDescriptor(name, [.. taken], AppData.Current.NamePrefix);
        mod.Weapons.Add(new ModWeapon { Descriptor = descriptor, MadeFrom = weapon.Descriptor, File = weapon.File, Name = name });
        return descriptor;
    }

    /// <summary>A mount's place in the loadout as changed: the same weapon number on the same turret.</summary>
    private static LoadoutMount? NowOf(Loadout changed, LoadoutMount mount) =>
        changed.Mounts.FirstOrDefault(each => each.Turret == mount.Turret && each.WeaponNumber == mount.WeaponNumber);

    /// <summary>A reason's words, from its text key and what it names.</summary>
    private static string ReasonText(string key, string other, double? shots) =>
        key == "" ? "" : Texts.Get(key, ("weapon", other), ("shots", Units.UnitNumbers.Of(shots)));

    // ---- what the editor's buttons do ----

    /// <summary>Whether a unit is one of WARNO's planes or helicopters, whose weapons can't fire in an arc.</summary>
    private bool IsWarnoAircraft(Unit unit) => Game != Data.Game.GameTitle.SteelDivision2 && unit.IsAircraft;

    /// <summary>Swap…: the Swap window for a place; the weapon picked goes there, as it is or as a copy.</summary>
    private void SwapWeapon(Unit unit, LoadoutMount mount)
    {
        if (RefusedBeforeOpening()) return;
        if (OriginalLoadoutOf(unit) is not Loadout original) return;
        OpenSwapWindow(original, LoadoutChangesOf(unit), ShownWeapons(), unit.Name, ShowsOwnFor(unit), IsWarnoAircraft(unit), mount, (weapon, asCopy) => Swapped(unit, mount, weapon, asCopy));
    }

    /// <summary>
    /// The Swap window for a place in a loadout as its changes make it: every weapon, sorted by whether it fits there
    /// (<see cref="LoadoutRules.FitOf"/>); the one picked is used as it is, or as a copy.
    /// </summary>
    /// <param name="original">The loadout the changes are made on.</param>
    /// <param name="changes">The unit's changes to its weapons so far.</param>
    /// <param name="weapons">Every weapon by descriptor, the copies made or to be made among them.</param>
    /// <param name="unitName">The unit's name, for the window's second line.</param>
    /// <param name="showsOwn">Whether the unit shows a weapon as itself (<see cref="ShowsOwnFor"/>): a squad's fit are those soldiers carry.</param>
    /// <param name="aircraft">Whether the unit is one of WARNO's planes or helicopters (<see cref="IsWarnoAircraft"/>).</param>
    /// <param name="mount">The place, in the loadout the changes are made on.</param>
    /// <param name="use">What is done with the weapon picked, and whether a copy of it is wanted.</param>
    private void OpenSwapWindow(Loadout original, IReadOnlyList<LoadoutChange> changes, IReadOnlyDictionary<string, Weapon> weapons, string unitName,
        Func<Weapon, bool?> showsOwn, bool aircraft, LoadoutMount mount, Action<Weapon, bool> use)
    {
        Loadout changed = LoadoutRules.Changed(original, changes, "");
        if (NowOf(changed, mount) is not LoadoutMount now) return;
        Weapon? current = weapons.GetValueOrDefault(now.Ammunition);
        List<SwapChoice> choices = [.. weapons.Values.Where(weapon => weapon.Descriptor != now.Ammunition).Select(weapon =>
        {
            var fit = LoadoutRules.FitOf(changed, now, weapon, weapons, showsOwn, sharedBoxesMayDiffer: Game == Data.Game.GameTitle.SteelDivision2, aircraft);
            return new SwapChoice(weapon, fit.Fit, ReasonText(fit.Reason, fit.Other, fit.Shots));
        })];
        string title = Texts.Get("Weapons.Loadout.SwapTitle", ("weapon", current?.Name ?? Weapon.NameOf(now.Ammunition)));
        string where = Texts.Get("Weapons.Loadout.Where", ("unit", unitName), ("turret", mount.Turret + 1));
        // the place's ammo box, and the weapons firing from it with this one, which must fire the same a salvo
        List<Weapon> sharing = [.. changed.Mounts.Where(other => other != now && other.AmmoBox == now.AmmoBox).Select(other => weapons.GetValueOrDefault(other.Ammunition)).OfType<Weapon>()];
        MainView.Of(this).SwapWeapon.Open(title, where, current, choices, IsCopy, offerCopy: true, use, SwapKind.Swap, new SwapBox(now.AmmoBox + 1, sharing), WhyWeaponsCannotBeAdded);
    }

    /// <summary>A weapon picked for a place: the swap kept (the game's own weapon there again lets go of it), a copy made first when wanted.</summary>
    private void Swapped(Unit unit, LoadoutMount mount, Weapon weapon, bool asCopy)
    {
        ChangeLoadout(unit, (changes, mod) =>
        {
            string ammunition = asCopy ? NewCopyFor(weapon, unit, mod) : weapon.Descriptor;
            // the salvos of a copy just made are those of the weapon picked
            if (OriginalLoadoutOf(unit) is Loadout original) LoadoutRules.Swap(original, changes, mount, ammunition, (name, count) => UsualSalvosOf(name == ammunition ? weapon.Descriptor : name, count));
        });
    }

    /// <summary>
    /// The salvos the game's units carry of a weapon, for as many of it (<see cref="LoadoutRules.UsualSalvos"/>): of a copy, those
    /// of the weapon it is made from; of a weapon only the units of other mods carry, theirs. Null when none does.
    /// </summary>
    private int? UsualSalvosOf(string ammunition, int count, PendingLoadout? pending = null)
    {
        List<ModWeapon> copies = [.. WeaponChangeRules.WeaponsOf(OpenMod), .. pending?.Copies ?? []];
        for (int step = 0; step <= copies.Count && copies.Find(copy => copy.Descriptor == ammunition) is ModWeapon copy; step++) ammunition = copy.MadeFrom;
        return LoadoutRules.UsualSalvos(gameUnits?.Catalog.Loadouts?.Values ?? [], ammunition, count) ?? LoadoutRules.UsualSalvos(loaded?.Catalog.Loadouts?.Values ?? [], ammunition, count);
    }

    /// <summary>Copy and Change…: a copy of the weapon there now, mounted in its place, shown on the Weapons sub-tab to change.</summary>
    private void CopyAndChange(Unit unit, LoadoutMount mount)
    {
        if (RefusedBeforeOpening()) return;
        if (OriginalLoadoutOf(unit) is not Loadout original) return;
        Loadout changed = LoadoutRules.Changed(original, LoadoutChangesOf(unit), "");
        if (NowOf(changed, mount) is not LoadoutMount now || ShownWeapons().GetValueOrDefault(now.Ammunition) is not Weapon weapon) return;
        string? made = null;
        bool done = ChangeLoadout(unit, (changes, mod) =>
        {
            made = NewCopyFor(weapon, unit, mod);
            changes.RemoveAll(change => change.Kind == LoadoutChange.Swap && change.Turret == mount.Turret && change.Mount == mount.Index);
            changes.Add(new LoadoutChange(LoadoutChange.Swap, mount.Turret, mount.Index, made));
        });
        if (done && made is not null) ShowWeapon(made);
    }

    /// <summary>
    /// ✕: the weapon taken off, once asked, as its place on the model is left unused. The rule finds it by its text, read
    /// from WeaponDescriptor.ndf on the Files tab, which it is written into: without the file, the change is refused.
    /// </summary>
    private async Task RemoveWeapon(Unit unit, LoadoutMount mount)
    {
        if (OriginalLoadoutOf(unit) is not Loadout original) return;
        string weaponName = ShownWeapons().GetValueOrDefault(mount.Ammunition)?.Name ?? Weapon.NameOf(mount.Ammunition);
        Dialogs.MessageOverlay messages = MainView.Of(this).Messages;
        if (!await ConfirmRemove(messages, original, LoadoutChangesOf(unit), mount, weaponName, unit.Name)) return;
        if (await MountTextOf(original, mount) is not string text) return;
        ChangeLoadout(unit, (changes, _) => changes.Add(new LoadoutChange(LoadoutChange.Remove, mount.Turret, mount.Index, MountText: text)));
    }

    /// <summary>
    /// Asks before a weapon is taken off: whether Take Off was pressed. For a turret's last weapon, a line of its own under
    /// the question, bold in the headings' colour, says the turret goes too, as a turret is never left with no weapon
    /// (<see cref="LoadoutRules.EmptiedTurrets"/>).
    /// </summary>
    private static async Task<bool> ConfirmRemove(Dialogs.MessageOverlay messages, Loadout original, IReadOnlyList<LoadoutChange> changes, LoadoutMount mount,
        string weaponName, string unitName)
    {
        System.Windows.Controls.TextBlock? turretGoes = null;
        if (LoadoutRules.EmptiesTurret(original, changes, mount))
        {
            // under the question's words, past the icon
            turretGoes = new System.Windows.Controls.TextBlock
            {
                Text = Texts.Get("Weapons.Loadout.RemoveAlsoTurret", ("turret", mount.Turret + 1)),
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(44, 2, 0, 8),
            };
            turretGoes.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "accent");
        }
        Dialogs.DialogAnswer reply = await messages.Ask(Texts.Get("Weapons.Loadout.RemoveAsk", ("weapon", weaponName), ("unit", unitName)),
            new Dialogs.DialogOptions { Ok = Texts.Get("Weapons.Loadout.RemoveOk"), Icon = DialogIcon.Question, Extra = turretGoes });
        return reply.Choice == Dialogs.DialogChoice.Ok;
    }

    /// <summary>
    /// A mounted weapon's text, read from WeaponDescriptor.ndf on the Files tab, for the rule that takes it off; null,
    /// with a message saying why, when the file is not there or does not have it.
    /// </summary>
    private async Task<string?> MountTextOf(Loadout original, LoadoutMount mount)
    {
        Dialogs.MessageOverlay messages = MainView.Of(this).Messages;
        if (LoadedFile(UnitChangeRules.LoadoutsFile) is not FileEntry file)
        {
            await messages.Tell(Texts.Count("Divisions.FilesMissing", 1, ("files", UnitChangeRules.LoadoutsFile)), DialogIcon.Error);
            return null;
        }
        string? text = await Task.Run(() => LoadoutRules.MountText(new StringReader(FileContent.Text(file)), original.Descriptor, mount.Turret, mount.Index));
        if (text is null) await messages.Tell(Texts.Get("Weapons.Loadout.NoMount", ("loadout", original.Descriptor)), DialogIcon.Error);
        return text;
    }

    /// <summary>+ Add to This Turret…: the window to pick a weapon to add; it gets an ammo box of its own.</summary>
    private void AddWeapon(Unit unit, LoadoutTurret turret)
    {
        if (RefusedBeforeOpening()) return;
        if (OriginalLoadoutOf(unit) is not Loadout original) return;
        OpenAddWindow(original, LoadoutChangesOf(unit), ShownWeapons(), unit.Name, ShowsOwnFor(unit), IsWarnoAircraft(unit), turret, (weapon, asCopy) => _ = Added(unit, turret, weapon, asCopy));
    }

    /// <summary>
    /// The window to pick a weapon to add to a turret: those of the kinds it carries first, then others, then those it
    /// cannot take (<see cref="LoadoutRules.WhyNotAdd"/>); the one picked is used as it is, or as a copy.
    /// </summary>
    private void OpenAddWindow(Loadout original, IReadOnlyList<LoadoutChange> changes, IReadOnlyDictionary<string, Weapon> weapons, string unitName,
        Func<Weapon, bool?> showsOwn, bool aircraft, LoadoutTurret turret, Action<Weapon, bool> use)
    {
        Loadout changed = LoadoutRules.Changed(original, changes, "");
        LoadoutTurret now = changed.Turrets[turret.Index];
        IEnumerable<Data.Units.WeaponKind> kinds = now.Mounts.Select(mount => weapons.GetValueOrDefault(mount.Ammunition)?.Kind).OfType<Data.Units.WeaponKind>();
        List<SwapChoice> choices = [.. weapons.Values.Select(weapon =>
        {
            string? why = LoadoutRules.WhyNotAdd(now, weapon, weapons, addedTurret: turret.Index >= original.Turrets.Count, aircraft);
            // a squad's fit are the weapons soldiers carry, shown in their hands; another unit's, the kinds the turret has
            LoadoutRules.Fit fit = why is not null ? LoadoutRules.Fit.CannotGoThere
                : (showsOwn(weapon) ?? kinds.Contains(weapon.Kind)) ? LoadoutRules.Fit.Fits : LoadoutRules.Fit.OtherKind;
            return new SwapChoice(weapon, fit, why is null ? "" : Texts.Get(why));
        })];
        string title = Texts.Get("Weapons.Loadout.AddTitle", ("number", turret.Index + 1));
        string where = Texts.Get("Weapons.Loadout.Where", ("unit", unitName), ("turret", turret.Index + 1));
        MainView.Of(this).SwapWeapon.Open(title, where, null, choices, IsCopy, offerCopy: true, use, SwapKind.Add, noCopyReason: WhyWeaponsCannotBeAdded);
    }

    /// <summary>
    /// A weapon picked to add: mounted after the turret's own, with an ammo box of the salvos another unit carrying it
    /// has, and the flash and sound the game gives it there; a copy made first when wanted. Steel Division 2's is
    /// mounted as the game mounts it in another loadout, read from WeaponDescriptor.ndf on the Files tab.
    /// </summary>
    /// <param name="newTurret">For a turret being added (<see cref="PickFirstWeapon"/>): the turret, added with the weapon.</param>
    private async Task Added(Unit unit, LoadoutTurret turret, Weapon weapon, bool asCopy, LoadoutChange? newTurret = null)
    {
        string? gameMount = null;
        if (Game == Data.Game.GameTitle.SteelDivision2)
        {
            string original = WeaponChangeRules.WeaponsOf(OpenMod).FirstOrDefault(copy => copy.Descriptor == weapon.Descriptor)?.MadeFrom ?? weapon.Descriptor;
            if (!await GameMountOf(original, mount => gameMount = mount)) return;
        }
        ChangeLoadout(unit, (changes, mod) =>
        {
            if (newTurret is not null) changes.Add(newTurret);
            changes.Add(AddChange(turret, changes, weapon, asCopy ? NewCopyFor(weapon, unit, mod) : weapon.Descriptor, gameMount: gameMount));
        });
    }

    /// <summary>
    /// Step 2 of adding a turret: the window to pick its weapon, the one + Add to This Turret… opens. The turret is
    /// added with the weapon picked, as one change; Cancel adds neither, so no turret is left with no weapon.
    /// </summary>
    private void PickFirstWeapon(Unit unit, Loadout original, LoadoutChange newTurret)
    {
        List<LoadoutChange> withTurret = [.. LoadoutChangesOf(unit), newTurret];
        LoadoutTurret turret = LoadoutRules.Changed(original, withTurret, "").Turrets[newTurret.Turret];
        OpenAddWindow(original, withTurret, ShownWeapons(), unit.Name, ShowsOwnFor(unit), IsWarnoAircraft(unit), turret, (weapon, asCopy) => _ = Added(unit, turret, weapon, asCopy, newTurret));
    }

    /// <summary>
    /// How the game mounts a weapon in a loadout, read from WeaponDescriptor.ndf on the Files tab, which a weapon added
    /// is written into (<see cref="LoadoutRules.MountTextOf"/>): given to <paramref name="found"/>, null when no loadout
    /// has it. False, with a message saying why, when the file is not on the Files tab.
    /// </summary>
    private async Task<bool> GameMountOf(string ammunition, Action<string?> found)
    {
        if (LoadedFile(UnitChangeRules.LoadoutsFile) is not FileEntry file)
        {
            await MainView.Of(this).Messages.Tell(Texts.Count("Divisions.FilesMissing", 1, ("files", UnitChangeRules.LoadoutsFile)), DialogIcon.Error);
            return false;
        }
        found(await Task.Run(() => LoadoutRules.MountTextOf(new StringReader(FileContent.Text(file)), ammunition)));
        return true;
    }

    /// <summary>
    /// The change adding a weapon to a turret, after its own and those added before: with an ammo box of the salvos
    /// another unit carrying it has, and the flash and sound the game gives it there (a copy's, its original's).
    /// </summary>
    /// <param name="turret">The turret, in the loadout the changes are made on.</param>
    /// <param name="changes">The unit's changes so far.</param>
    /// <param name="weapon">The weapon picked.</param>
    /// <param name="ammunition">What is mounted: the weapon, or a copy of it just made.</param>
    /// <param name="pending">The New Unit window's copies not made yet, which may be the weapon picked.</param>
    /// <param name="gameMount">
    /// For Steel Division 2, how the game mounts the weapon in another loadout (<see cref="GameMountOf"/>); null when
    /// none has it. Its weapon fires from the turret's own weapon's point of the model.
    /// </param>
    private LoadoutChange AddChange(LoadoutTurret turret, IReadOnlyList<LoadoutChange> changes, Weapon weapon, string ammunition, PendingLoadout? pending = null,
        string? gameMount = null)
    {
        string original = WeaponChangeRules.WeaponsOf(OpenMod).Concat(pending?.Copies ?? []).FirstOrDefault(copy => copy.Descriptor == weapon.Descriptor)?.MadeFrom ?? weapon.Descriptor;
        (int salvos, string effect) = HowGameCarries(original);
        int place = turret.Mounts.Count + changes.Count(change => change.Kind == LoadoutChange.Add && change.Turret == turret.Index);
        // in Steel Division 2 one added to a turret added fires as its own weapon number, which its turret's look gives it
        bool addedTurret = changes.Any(change => change.Kind == LoadoutChange.NewTurret && change.Turret == turret.Index);
        string mountText = Game == Data.Game.GameTitle.SteelDivision2
            ? LoadoutRules.SteelDivisionMountText(gameMount, ammunition,
                addedTurret ? "weapon_effet_tag" + LoadoutRules.NumberBlank : turret.Mounts.FirstOrDefault()?.EffectTag ?? effect)
            : LoadoutRules.NewMountText(ammunition, effect);
        return new LoadoutChange(LoadoutChange.Add, turret.Index, place, ammunition, mountText, salvos);
    }

    /// <summary>
    /// How the game carries a weapon elsewhere: the salvos in its ammo box, as a swap takes them (<see cref="UsualSalvosOf"/>),
    /// and its flash and sound, from the first loadout with it; a box of 1 and an effect named as the game names its own when none
    /// has it.
    /// </summary>
    private (int Salvos, string Effect) HowGameCarries(string ammunition)
    {
        int salvos = UsualSalvosOf(ammunition, 1) ?? 1;
        foreach (Loadout loadout in gameUnits?.Catalog.Loadouts?.Values ?? [])
            foreach (LoadoutMount mount in loadout.Mounts)
                if (mount.Ammunition == ammunition && mount.AmmoBox < loadout.AmmoBoxes.Count)
                    return (salvos, mount.EffectTag);
        string name = ammunition.StartsWith("Ammo_", StringComparison.Ordinal) ? ammunition[5..] : ammunition;
        return (salvos, "FireEffect_" + name);
    }

    /// <summary>
    /// Takes back a change: the weapon put back, the swap undone, the weapon or turret added taken away (a turret with
    /// the weapons added to it; one added with its last weapon).
    /// </summary>
    private void TakeBackLoadoutChange(Unit unit, LoadoutChange taken) => ChangeLoadout(unit, (changes, _) =>
    {
        if (OriginalLoadoutOf(unit) is Loadout original) LoadoutRules.TakeBack(changes, taken, original, (name, count) => UsualSalvosOf(name, count));
    });

    /// <summary>
    /// Whether a unit can be given a turret of its own: in WARNO, a squad, a ground vehicle or an aircraft; in Steel
    /// Division 2, a vehicle or an aircraft whose depiction lists its weapons' effects (its soldiers' weapons are shown
    /// another way).
    /// </summary>
    private bool CanAddTurret(Unit unit)
    {
        if (!LoadoutRules.Writes(Game, LoadoutChange.NewTurret)) return false;
        if (Game == Data.Game.GameTitle.SteelDivision2)
        {
            Unit shown = CopiedOf(unit) ?? GameUnitOf(unit);
            return gameUnits?.Catalog.SteelDivisionLooks is Data.Units.SteelDivisionLooks steelDivision && OriginalLoadoutOf(unit) is Loadout own
                && own.Turrets.Any(turret => turret.Type != LoadoutRules.SquadTurret) && steelDivision.HasList(shown.Look?.SteelDivisionDepiction ?? shown.Look?.Depiction);
        }
        if (gameUnits?.Catalog.Looks is not WeaponLooks looks) return false;
        string? key = (CopiedOf(unit) ?? GameUnitOf(unit)).Look?.Depiction;
        return looks.SquadOf(key) is not null || looks.VehicleOf(key) is not null || looks.AircraftOf(key) is not null;
    }

    /// <summary>
    /// Gives a unit a turret after its own and those added before: a squad's at once (soldiers need no part of a
    /// model), a ground vehicle's or an aircraft's as chosen in the Add Turret window, which reads the model
    /// meanwhile. An aircraft's next free mounts for hung weapons are those after its carriage's and the turrets added
    /// before that took mounts.
    /// </summary>
    private void AddTurret(Unit unit)
    {
        if (RefusedBeforeOpening()) return;
        WeaponLooks? looks = gameUnits?.Catalog.Looks;
        if (OriginalLoadoutOf(unit) is not Loadout original || loaded is null || looks is null && Game != Data.Game.GameTitle.SteelDivision2) return;
        IReadOnlyList<LoadoutChange> changes = LoadoutChangesOf(unit);
        int place = original.Turrets.Count + changes.Count(change => change.Kind == LoadoutChange.NewTurret);
        int number = LoadoutRules.NextTurretNumber(original, changes);
        Unit looked = CopiedOf(unit) ?? GameUnitOf(unit);
        if (looks?.SquadOf(looked.Look?.Depiction) is not null)
        {
            PickFirstWeapon(unit, original, new LoadoutChange(LoadoutChange.NewTurret, place, 0, MountText: LoadoutRules.NewTurretText(LoadoutRules.SquadTurret, number)));
            return;
        }
        Data.Units.UnitSource source = loaded.Source;
        Task<Data.Models.ModelSketch?> model = Task.Run(() => Models.GameUnitModels.SketchOf(looked, source));
        HashSet<int> used = [.. original.Turrets.Concat(LoadoutRules.AddedTurrets(changes)).Select(turret => LoadoutRules.TurretNumber(turret.Tag)).OfType<int>()];
        double speed = original.Turrets.Select(turret => turret.Motion?.Speed).OfType<double>().FirstOrDefault(1.0);
        Dialogs.AddTurretWindow.Aircraft? air = null;
        if (looks?.AircraftOf(looked.Look?.Depiction) is Data.Units.WeaponLooks.Aircraft plane)
        {
            (int hung, int airToAir) = plane.Hung;
            List<LoadoutChange> added = [.. changes.Where(change => change.Kind == LoadoutChange.NewTurret)];
            air = new(plane.IsHelicopter, hung + added.Count(change => change.FiresFrom == "as"), airToAir + added.Count(change => change.FiresFrom == "aa"));
        }
        MainView.Of(this).AddTurret.Open(unit.Name, model, used, number, speed, air, choice =>
            PickFirstWeapon(unit, original, new LoadoutChange(LoadoutChange.NewTurret, place, 0, MountText: choice.Text, Number: choice.AimedPart, FiresFrom: choice.FiresFrom)), Game);
    }

    /// <summary>
    /// Whether a turret can be edited: one that fires within an arc and aims (not a squad's or a bomb bay); a turret
    /// added wherever one can be added, one of the unit's own in either game.
    /// </summary>
    private bool CanEditTurret(Unit unit, LoadoutTurret turret) =>
        turret.Type is LoadoutRules.FixedTurret or LoadoutRules.TurningTurret
        && (!LoadoutChangesOf(unit).Any(change => change.Kind == LoadoutChange.NewTurret && change.Turret == turret.Index) || CanAddTurret(unit));

    /// <summary>
    /// Opens a turret in the Add Turret window: a turret added as it was chosen, all of it to change again (the weapons
    /// added to it stay); one of the unit's own with its point and kind as its model has them, its arc and aim to change.
    /// Done keeps only the values that differ from the game's; none of them, and the turret is as the game has it.
    /// </summary>
    private void EditTurret(Unit unit, LoadoutTurret turret)
    {
        if (RefusedBeforeOpening()) return;
        if (OriginalLoadoutOf(unit) is not Loadout original || loaded is null) return;
        IReadOnlyList<LoadoutChange> changes = LoadoutChangesOf(unit);
        Unit looked = CopiedOf(unit) ?? GameUnitOf(unit);
        Data.Units.UnitSource source = loaded.Source;
        Task<Data.Models.ModelSketch?> model = Task.Run(() => Models.GameUnitModels.SketchOf(looked, source));
        static double Degrees(double? radians, double otherwise) => radians is double value ? Math.Min(180, Math.Round(Math.Abs(value) * 180 / Math.PI)) : otherwise;
        static double Radians(double degrees) => Math.Round(degrees * Math.PI / 180, 4);
        bool turns = turret.Type == LoadoutRules.TurningTurret;
        if (changes.FirstOrDefault(change => change.Kind == LoadoutChange.NewTurret && change.Turret == turret.Index) is { } added)
        {
            LoadoutTurret shown = LoadoutRules.TurretOf(added);
            List<LoadoutChange> others = [.. changes.Where(change => change != added)];
            HashSet<int> used = [.. original.Turrets.Concat(LoadoutRules.AddedTurrets(others)).Select(each => LoadoutRules.TurretNumber(each.Tag)).OfType<int>()];
            int number = !turns && LoadoutRules.TurretNumber(shown.Tag) is int own ? own : LoadoutRules.NextTurretNumber(original, changes);
            double speed = shown.Motion?.Speed ?? original.Turrets.Select(each => each.Motion?.Speed).OfType<double>().FirstOrDefault(1.0);
            Dialogs.AddTurretWindow.Aircraft? air = null;
            if (gameUnits?.Catalog.Looks?.AircraftOf(looked.Look?.Depiction) is Data.Units.WeaponLooks.Aircraft plane)
            {
                (int hung, int airToAir) = plane.Hung;
                List<LoadoutChange> before = [.. others.Where(change => change.Kind == LoadoutChange.NewTurret && change.Turret < turret.Index)];
                air = new(plane.IsHelicopter, hung + before.Count(change => change.FiresFrom == "as"), airToAir + before.Count(change => change.FiresFrom == "aa"));
            }
            var edit = new Dialogs.AddTurretWindow.Editing(turret.Index, added.FiresFrom, turns, false,
                Degrees(shown.Motion?.TurnLimit, turns ? 180 : 30), Degrees(shown.Motion?.HighestPitch, 20), Degrees(shown.Motion?.LowestPitch, 10));
            MainView.Of(this).AddTurret.Open(unit.Name, model, used, number, speed, air, choice =>
                ChangeLoadout(unit, (list, _) => LoadoutRules.Replace(list, added, added with { MountText = choice.Text, Number = choice.AimedPart, FiresFrom = choice.FiresFrom })),
                Game, edit);
            return;
        }
        // the game's values, and those shown now
        (double arc, double up, double down) game = (Degrees(turret.Motion?.TurnLimit, turns ? 180 : 0), Degrees(turret.Motion?.HighestPitch, 0), Degrees(turret.Motion?.LowestPitch, 0));
        Data.Weapons.TurretMotion? now = LoadoutRules.AimedMotion(turret, changes);
        string? points = LoadoutRules.TurretNumber(turret.Tag) is int part ? "fx_tourelle" + part.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_tir_" : null;
        var mine = new Dialogs.AddTurretWindow.Editing(turret.Index, points, turns, true,
            Degrees(now?.TurnLimit, game.arc), Degrees(now?.HighestPitch, game.up), Degrees(now?.LowestPitch, game.down), (turret.Motion?.BasePitch ?? 0) * 180 / Math.PI);
        MainView.Of(this).AddTurret.Open(unit.Name, model, new HashSet<int>(), 0, 0, null, choice =>
        {
            double? Changed(double chosen, double was) => Math.Abs(chosen - was) < 0.5 ? null : Radians(chosen);
            (double? arc, double? up, double? down) = (Changed(choice.Arc, game.arc), Changed(choice.Up, game.up), Changed(choice.Down, game.down));
            ChangeLoadout(unit, (list, _) =>
            {
                list.RemoveAll(change => change.Kind == LoadoutChange.Aim && change.Turret == turret.Index);
                if (arc is not null || up is not null || down is not null)
                    list.Add(new LoadoutChange(LoadoutChange.Aim, turret.Index, 0, MountText: LoadoutRules.AimText(arc, up, down)));
            });
        }, Game, mine);
    }

    /// <summary>The editor's buttons for one unit.</summary>
    private sealed class UnitLoadoutActions(UnitsPage page, Unit unit) : ILoadoutActions
    {
        public string? MarkedWeapon => page.MarkedWeapon;

        public void Swap(LoadoutMount mount) => page.SwapWeapon(unit, mount);

        public bool? ShowsOwn(Weapon weapon) => page.ShowsOwnFor(unit)(weapon);

        public void CopyAndChange(LoadoutMount mount) => page.CopyAndChange(unit, mount);

        public void Remove(LoadoutMount mount) => _ = page.RemoveWeapon(unit, mount);

        public void TakeBack(LoadoutChange change) => page.TakeBackLoadoutChange(unit, change);

        public void Add(LoadoutTurret turret) => page.AddWeapon(unit, turret);

        public bool CanAddTurret => page.CanAddTurret(unit);

        public void AddTurret() => page.AddTurret(unit);

        public bool CanEditTurret(LoadoutTurret turret) => page.CanEditTurret(unit, turret);

        public void EditTurret(LoadoutTurret turret) => page.EditTurret(unit, turret);

        public void Replace(LoadoutChange? old, LoadoutChange? updated) =>
            page.ChangeLoadout(unit, (changes, _) => LoadoutRules.Replace(changes, old, updated));

        public void ShowWeapon(string ammunition) => page.ShowWeaponInArmory(ammunition);

        public string? WhyCopiesCannotBeMade => page.WhyWeaponsCannotBeAdded;

        public bool HasCount => LoadoutRules.Writes(page.Game, LoadoutChange.Count);

        public void OpenWeaponMenu(string ammunition, FrameworkElement at)
        {
            if (unit.Weapons.FirstOrDefault(weapon => weapon.Ammunition == ammunition) is UnitWeapon carried) page.OpenWeaponMenu(unit, carried, at);
        }
    }

    /// <summary>The weapons editor's actions for a unit it only shows: nothing changes; a weapon's menu and double-click work as for any unit.</summary>
    private sealed class ShownLoadoutActions(UnitsPage page, Unit unit) : ILoadoutActions
    {
        public bool CanChange => false;

        public string? MarkedWeapon => page.MarkedWeapon;

        public bool HasCount => LoadoutRules.Writes(page.Game, LoadoutChange.Count);

        public void Swap(LoadoutMount mount) { }

        public void CopyAndChange(LoadoutMount mount) { }

        public void Remove(LoadoutMount mount) { }

        public void TakeBack(LoadoutChange change) { }

        public void Add(LoadoutTurret turret) { }

        public void Replace(LoadoutChange? old, LoadoutChange? updated) { }

        public void ShowWeapon(string ammunition) => page.ShowWeaponInArmory(ammunition);

        public void OpenWeaponMenu(string ammunition, FrameworkElement at)
        {
            if (unit.Weapons.FirstOrDefault(weapon => weapon.Ammunition == ammunition) is UnitWeapon carried) page.OpenWeaponMenu(unit, carried, at);
        }
    }
}
