using System.IO;
using EasyNdf.Data;
using System.Windows;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The units the open mod adds: "+ New Unit…" opens the New Unit window, which makes one from scratch with another
/// unit's 3D model; Duplicate Unit… copies a unit whole under a new name; Delete Unit takes one the mod added out again.
/// Each goes through <see cref="ChangeDivisions"/>, as the division changes do: refused when a file it is written into
/// is not on the Files tab, otherwise saved in the mod with its rules in the Units Armory preset.
/// </summary>
public partial class UnitsPage
{
    /// <summary>"+ New Unit…": the New Unit window, on every type.</summary>
    private void NewUnitClicked(object sender, RoutedEventArgs e) => OpenNewUnitWindow();

    /// <summary>The New Unit window, with the source's units as the units to choose from; refused while the Armory cannot make rules.</summary>
    private void OpenNewUnitWindow()
    {
        if (loaded is null) return;
        if ((WhyUnitsCannotBeAdded() ?? WhyChangesCannotBeMade()) is string reason)
        {
            _ = TellWhyNot(reason);
            return;
        }
        // the files every new unit is written into are asked for now, before anything is typed, not at Create after
        // all five steps: a plain copy of the first unit is tried on a copy of the mod (weapon changes and a model of
        // the user's own can still need more, which Create says)
        if (ModelUnits().FirstOrDefault(each => !UnitChangeRules.IsSteelDivisionDefence(each.Descriptor)) is Unit first)
        {
            var added = new ModUnit { Descriptor = ModUnit.NewDescriptor("New unit", first.Nation, TakenUnitDescriptors(), AppData.Current.NamePrefix), Prefix = UnitValues.Kept(AppData.Current.NamePrefix), MadeFrom = first.Descriptor, Name = "New unit" };
            Mod trial = OpenMod.DeepCopy();
            added.DeckNumber = ModUnit.NextDeckNumber(GameUnits, trial, AppData.Current.Settings[ModUnit.FirstDeckNumberSetting]?.GetValue<int>() ?? 0);
            trial.Units.Add(added);
            List<string> missing = FilesMissingFor(trial);
            if (missing.Count > 0)
            {
                _ = MainView.Of(this).Messages.Tell(Texts.Count("Divisions.FilesMissing", missing.Count, ("files", string.Join(", ", missing))), DialogIcon.Error);
                return;
            }
        }
        MainView.Of(this).NewUnit.Open(ModelUnits(), Game, TakenUnitDescriptors(), ChooseUnitPicture, (unit, copies) => MakeUnit(unit, copies), gameUnits?.Catalog.ArmorLevels, this,
            Models.ModelViewer.CanShow(Game) ? ShowModel : null, loaded.Source, Models.ModelViewer.CanShow(Game) ? KeepModelFile : null,
            unit => HeldBySoldier(unit, LoadoutShownOf(unit)));
    }

    /// <summary>
    /// Keeps a file of a unit's own 3D model with the app's pictures, as a card picture of the user's own is kept, under
    /// a name of its own ("Mod - key - name"): the export finds it there by name and copies it into the mod.
    /// </summary>
    /// <exception cref="IOException">It could not be written.</exception>
    private string KeepModelFile(byte[] bytes, string name)
    {
        string folder = AppData.Current.Folders?.Pictures ?? AppFolders.TemporaryPictures;
        string safe = string.Concat((OpenMod.Name + " - " + name).Select(letter => Path.GetInvalidFileNameChars().Contains(letter) ? '_' : letter));
        string kept = Path.Combine(folder, safe);
        string stem = Path.GetFileNameWithoutExtension(safe), extension = Path.GetExtension(safe);
        for (int copy = 2; File.Exists(kept) || ModFolders.FindPicture(kept) is not null; copy++) kept = Path.Combine(folder, stem + " (" + copy + ")" + extension);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(kept, bytes);
        return kept;
    }

    /// <summary>
    /// The source's units a new unit can be made from: all of them; a Steel Division 2 defence makes a defence, in
    /// DefenseProductionsDescriptors.ndf.
    /// </summary>
    private IReadOnlyList<Unit> ModelUnits() => GameUnits;

    /// <summary>Whether a unit can be the model of a new unit (see <see cref="ModelUnits"/>): Steel Division 2's units of UniteDescriptor.ndf and its defences.</summary>
    private bool IsModelUnit(Unit unit) =>
        Game != Data.Game.GameTitle.SteelDivision2 || unit.File == UnitChangeRules.UnitsFile || UnitChangeRules.IsSteelDivisionDefence(unit.Descriptor);

    /// <summary>The unit descriptors in use: the source's, and those the open mod adds.</summary>
    private HashSet<string> TakenUnitDescriptors() =>
        [.. GameUnits.Select(unit => unit.Descriptor), .. OpenMod.Units.Select(unit => unit.Descriptor), .. (loaded?.Catalog.Units ?? []).Select(unit => unit.Descriptor)];

    /// <summary>
    /// "My own…" in the New Unit window: a card picture of the user's own, kept as a .png the game's tools read (as a
    /// division's emblem is); null when none was chosen, or it could not be kept, which a message says.
    /// </summary>
    private string? ChooseUnitPicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Units.New.Picture.Title"), Filter = Texts.Get("Divisions.Pane.Emblem.Picture.Filter") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return null;
        string? kept = KeepPicture(dialog.FileName);
        if (kept is null) _ = MainView.Of(this).Messages.Tell(Texts.Get("Divisions.Pane.Emblem.Picture.NotKept", ("file", dialog.FileName)), DialogIcon.Error);
        return kept;
    }

    /// <summary>
    /// Adds a unit to the open mod with the next deck number free, unless a file it is written into is not on the
    /// Files tab; once made, it is shown selected: in the division it is put into, else on the Units sub-tab.
    /// </summary>
    /// <param name="unit">The unit, with its changes to its model's weapons.</param>
    /// <param name="copies">The copies of weapons its changes mount, made with it.</param>
    /// <param name="into">The division it is put into, in the same step for Undo, and how that has it; null for none.</param>
    /// <returns>Whether it was made.</returns>
    private bool MakeUnit(ModUnit unit, IReadOnlyList<ModWeapon> copies, (string Division, DivisionUnit Rule)? into = null)
    {
        bool made = ChangeDivisions(mod =>
        {
            foreach (ModWeapon copy in copies) mod.Weapons.Add(copy.Copy());
            ModUnit added = unit.Copy();
            // made from a unit the mod changes: it starts from that unit as the mod has it
            if (added.MadeFrom is string model && UnitEdit.Of(mod, model) is UnitEdit edit) added.TakeWhereKept(edit);
            added.DeckNumber = ModUnit.NextDeckNumber(GameUnits, mod, AppData.Current.Settings[ModUnit.FirstDeckNumberSetting]?.GetValue<int>() ?? 0);
            mod.Units.Add(added);
            // the copies given its model's loadout reach its own loadout too, as they would its model's
            if (added.LoadoutFrom is string from) ModWeapon.FollowOwnLoadout(mod, from, LoadoutRules.OwnLoadoutName(added.Descriptor, added.NamePrefix));
            if (into is var (division, rule)) DivisionChanges.SetRule(mod, GameDivisions, division, rule with { Unit = added.Descriptor }, Rosters);
        }, division: into?.Division);
        if (made) _ = ShowMadeUnit(unit.Descriptor, isInDivision: into is not null);
        return made;
    }

    /// <summary>
    /// A unit just made, shown selected. One put into the division shown is selected there at once, as it is made: once
    /// the units are read again, seconds later with large mods, the user may be somewhere else. Any other is selected on
    /// the Units sub-tab when they are; it is in no division yet, so "Only units in a division" is switched off, or it
    /// would be hidden.
    /// </summary>
    private async Task ShowMadeUnit(string descriptor, bool isInDivision)
    {
        if (isInDivision)
        {
            ShowAddedUnits();
            if (loaded?.Catalog.Units.FirstOrDefault(unit => unit.Descriptor == descriptor) is not Unit copy || !InChosenDivision(copy)) return;
            selection.Selected = copy;
            BringUnitIntoView(copy);
            // on Battlegroups nothing new is in sight but the Unit pane: a battlegroup gets no card by itself, as most are full
            if (ShowsBattlegroup) Notices.Say(Texts.Get("Units.Duplicate.InDivision", ("unit", copy.Name), ("division", chosenDivision!.Name)));
            return;
        }
        await ShowModValues();
        if (loaded?.Catalog.Units.FirstOrDefault(unit => unit.Descriptor == descriptor) is not Unit made) return;
        if (filter.OnlyInDivision && !UnitsInADivision().Contains(made.Descriptor))
        {
            OnlyInDivision.IsChecked = false;
            filter.OnlyInDivision = false;
        }
        ShowInUnits(made);
    }

    /// <summary>
    /// Duplicate Unit…: a copy of a unit, everything kept but its name, which is asked for. A unit the mod adds is
    /// copied as the mod has it, made from the same unit; a game unit the mod changes, with the mod's changes. On the
    /// Divisions and Battlegroups sub-tabs the copy goes into the division shown, with the cards, veterancy and transports the unit has there.
    /// </summary>
    private async Task DuplicateUnit(Unit unit)
    {
        if ((WhyUnitsCannotBeAdded() ?? WhyChangesCannotBeMade()) is string reason)
        {
            await TellWhyNot(reason);
            return;
        }
        ModUnit? added = OpenMod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor);
        // only the source's own units and those the mod adds can be copied: another's rules make the rest
        if (added is null && !GameUnits.Any(each => each.Descriptor == unit.Descriptor)) return;
        string name = await MainView.Of(this).Messages.AskName(Texts.Get("Units.Duplicate.Ask", ("unit", unit.Name)), unit.Name);
        GiveKeysToUnits();
        if (name != "") DuplicateUnitAs(unit, name);
    }

    /// <summary>Makes a unit's copy, named as the user typed, and shows it.</summary>
    private void DuplicateUnitAs(Unit unit, string name)
    {
        ModUnit? added = OpenMod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor);
        // a game unit the mod changes is copied with those changes (stats, weapons, model), as it is shown
        ModUnit copy = added?.Copy() ?? (UnitEdit.Of(OpenMod, unit.Descriptor) is UnitEdit edit ? ModUnit.FromJson(edit.ToJson()) : new ModUnit());
        if (added is null) (copy.MadeFrom, copy.IsDuplicate) = (unit.Descriptor, true);
        copy.Name = name;
        copy.Descriptor = ModUnit.NewDescriptor(name, unit.Nation, TakenUnitDescriptors(), AppData.Current.NamePrefix, ModUnit.KindOf(copy.MadeFrom));
        copy.Prefix = UnitValues.Kept(AppData.Current.NamePrefix);
        MakeUnit(copy, [], DivisionForCopyOf(unit));
    }

    /// <summary>
    /// Where a unit's copy goes, and how: the division shown on the Divisions and Battlegroups sub-tabs, as that has the unit;
    /// null on the other sub-tabs, for a unit it does not have, and when the open mod cannot put units into it.
    /// </summary>
    private (string Division, DivisionUnit Rule)? DivisionForCopyOf(Unit unit) =>
        part is ArmoryPart.Divisions or ArmoryPart.Battlegroups && chosenDivision?.Units.FirstOrDefault(rule => rule.Unit == unit.Descriptor) is DivisionUnit rule
            && WhyDetailCannotChange(IDivisionEditing.AddingUnits) is null
            ? (chosenDivision.Descriptor, rule) : null;

    /// <summary>Whether a unit is one the open mod adds in the Armory, which Delete Unit can take out again.</summary>
    private bool IsAddedUnit(Unit unit) => OpenMod.Units.Any(each => each.Descriptor == unit.Descriptor);

    /// <summary>Whether a unit can be duplicated: one of the source's own, or one the open mod adds, in a game the Armory adds units to.</summary>
    private bool CanDuplicateUnit(Unit unit) =>
        WhyUnitsCannotBeAdded() is null && IsModelUnit(unit) && (IsAddedUnit(unit) || GameUnits.Any(each => each.Descriptor == unit.Descriptor));

    /// <summary>
    /// Why the Armory cannot add units (new ones, duplicates) to a mod of the source's game; null when it can. Steel
    /// Division 2's new units need files the Armory does not write for it yet.
    /// </summary>
    private string? WhyUnitsCannotBeAdded() =>
        UnitChangeRules.AddsUnits(Game) ? null : Texts.Get("Units.New.Off.NotForThisGame", ("game", Game.Name));

    /// <summary>
    /// Delete Unit, for a unit the open mod adds, once the user says so: it is taken out of the mod, and out of the
    /// mod's divisions that use it. Undo brings it back.
    /// </summary>
    private async Task DeleteUnit(Unit unit)
    {
        if (!await MainView.Of(this).Messages.Confirm(Texts.Get("Units.Delete.Ask", ("unit", unit.Name)), Texts.Get("Units.Menu.Delete"), DialogIcon.Warning)) return;
        ChangeDivisions(mod => ModUnit.RemoveFrom(mod, unit.Descriptor));
    }

    /// <summary>
    /// The Delete key on the Units sub-tab, once the user says so. The units the open mod adds are deleted; its changes
    /// to the game's units are taken back, those units as the game has them again. The game's own units are never
    /// deleted: a unit taken out of the game's files breaks every division and battlegroup that names it. With nothing
    /// to delete or take back, a message says so. Undo brings it all back.
    /// </summary>
    private async Task DeleteUnits(IReadOnlyList<Unit> units)
    {
        List<Unit> added = [.. units.Where(IsAddedUnit)];
        List<Unit> changed = [.. units.Where(unit => !IsAddedUnit(unit) && UnitEdit.Of(OpenMod, unit.Descriptor) is not null)];
        if (added.Count == 0 && changed.Count == 0)
        {
            await MainView.Of(this).Messages.Tell(Texts.Count("Units.Delete.GameUnit", units.Count, ("unit", units[0].Name)), DialogIcon.Error);
            return;
        }
        var question = new List<string>();
        if (added.Count > 0) question.Add(Texts.Count("Units.Delete.AskAdded", added.Count, ("unit", added[0].Name)));
        if (changed.Count > 0) question.Add(Texts.Count("Units.Delete.AskChanged", changed.Count, ("unit", changed[0].Name)));
        int left = units.Count - added.Count - changed.Count;
        if (left > 0) question.Add(Texts.Count("Units.Delete.Kept", left));
        if (!await MainView.Of(this).Messages.Confirm(string.Join("\n\n", question), Texts.Get("Units.Delete.Ok"), DialogIcon.Warning)) return;
        ChangeDivisions(mod =>
        {
            foreach (Unit unit in added) ModUnit.RemoveFrom(mod, unit.Descriptor);
            foreach (Unit unit in changed) UnitEdit.RemoveFrom(mod, unit.Descriptor);
        });
    }

    /// <inheritdoc/>
    public bool CanDuplicate(Unit unit) => CanDuplicateUnit(unit);

    /// <inheritdoc/>
    public void Duplicate(Unit unit) => _ = DuplicateUnit(unit);
}
