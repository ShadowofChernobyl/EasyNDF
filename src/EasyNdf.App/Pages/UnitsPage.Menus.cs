using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// What the Units tab's buttons and right-click menus do: show a unit, its weapon set or a weapon's ammunition in the
/// File Editor, make a rule for it, compare it, pin it, copy its name.
/// </summary>
public partial class UnitsPage : IUnitActions
{
    /// <summary>
    /// A unit's menu, kept short by nesting related choices: File Editor (the unit, its weapon set), 3D Model (show,
    /// change), Specialties (this unit, the units shown); on Compare, pin it; compare it; new rules for it or for the
    /// units shown; copy its name; duplicate it, or delete it when the mod adds it; take it out of the division chosen,
    /// or add it to a division; Cards and Veterancy (copy and paste them, and the transports).
    /// </summary>
    public ContextMenu OpenUnitMenu(Unit unit, FrameworkElement at)
    {
        bool onCompare = view == UnitView.Compare;
        // the 3D views' shaders, made while the user reads the menu (Show 3D Model…, Change 3D Model…)
        if (Models.ModelViewer.CanShow(Game)) Models.ModelRenderer.Warm();
        MenuChoice?[] items =
        [
            Menus.Heading(unit.Name),
            Nest(Texts.Get("Editor.FileEditor"), ShowInEditorChoices(unit)),
            ModelNest(unit),
            SpecialtiesNest(unit, at),
            Menus.Line,
            onCompare && compared.Contains(unit) && !ReferenceEquals(unit, pinned) ? new MenuChoice(Texts.Get("Units.Menu.Pin"), () => Pin(unit)) : null,
            new MenuChoice(Texts.Get("Units.Menu.Compare"), () => Compare(unit), IsEnabled: !compared.Contains(unit)),
            new MenuChoice(Texts.Get("Units.Menu.NewRuleForUnit"), () => NewRuleFor(unit)),
            new MenuChoice(Texts.Get("Units.Menu.NewRuleForShown"), () => _ = NewRuleForShown(), IsEnabled: !onCompare && shown.Count > 0),
            new MenuChoice(Texts.Get("Units.Menu.CopyName"), () => Copy(unit.Descriptor), Key: unit.Descriptor),
            .. LineBefore(DuplicateChoices(unit)),
            MoveToTabChoice([unit]),
            Menus.Line,
            InChosenDivision(unit) ? new MenuChoice(Texts.Get("Divisions.Menu.Remove"), () => _ = AskToRemoveFromDivision(chosenDivision!, [unit]), Key: "Delete") : null,
            .. AddToDivisionChoices([unit]),
            .. LineBefore([CardsNest(unit, [unit], at)]),
        ];
        return at is Button ? Menus.ShowBelow(at, items) : Menus.Show(at, items);
    }

    /// <summary>
    /// The menu of several units selected (Ctrl+Click, Shift+Click, Ctrl+A), right-clicked on one of them: the specialties
    /// of them all, and their transports in the division chosen; compare them, a new rule for them, copy their names; take
    /// them out of the division, or add them to a division; their cards and veterancy.
    /// </summary>
    /// <param name="clicked">The unit right-clicked, one of those selected: what is copied comes from it.</param>
    private void OpenUnitsMenu(Unit clicked, IReadOnlyList<Unit> units, FrameworkElement at)
    {
        List<Unit> inDivision = [.. units.Where(InChosenDivision)];
        Menus.Show(at,
        [
            Menus.Heading(Texts.Count("Units.Menu.Selected", units.Count)),
            .. LineAfter([SpecialtiesOfAll(clicked, units, at), TransportsOfAll(clicked, units, at)]),
            new MenuChoice(Texts.Get("Units.Menu.Compare"), () => AddToCompare(units), IsEnabled: units.Any(unit => !compared.Contains(unit))),
            new MenuChoice(Texts.Get("Units.Menu.NewRuleForSelected"), () => _ = NewRuleForUnits(Texts.Get("Units.Rule.UnitsSelected"), units)),
            new MenuChoice(Texts.Get("Units.Menu.CopyNames"), () => Copy(string.Join(Environment.NewLine, units.Select(unit => unit.Descriptor)))),
            MoveToTabChoice(units),
            Menus.Line,
            inDivision.Count > 0 ? new MenuChoice(Texts.Get("Divisions.Menu.Remove"), () => _ = AskToRemoveFromDivision(chosenDivision!, inDivision), Key: "Delete") : null,
            .. AddToDivisionChoices(units),
            .. LineBefore([CardsNest(clicked, units, at)]),
        ]);
    }

    /// <summary>
    /// Move to Tab: the Armory tabs these units can be in, the one they are all in ticked. WARNO only, as its files name
    /// the tabs; the four the game shows no tab for are offered too. None for another game.
    /// </summary>
    private MenuChoice? MoveToTabChoice(IReadOnlyList<Unit> units)
    {
        if (Game != Data.Game.GameTitle.Warno || units.Count == 0) return null;
        string? all = units.Select(unit => unit.Factory).Distinct().Count() == 1 ? units[0].Factory : null;
        return MenuChoice.Submenu(Texts.Get("Units.Menu.MoveToTab"),
            [.. UnitNames.TabsToMoveTo.Select(tab => (MenuChoice?)new MenuChoice(UnitNames.Factory(tab), () => MoveToTab(units, tab), IsEnabled: tab != all, Symbol: tab == all ? "✓" : ""))]);
    }

    /// <summary>Puts units in an Armory tab, in the open mod: a unit put back in the source's own tab lets go of the change.</summary>
    private void MoveToTab(IReadOnlyList<Unit> units, string tab)
    {
        Dictionary<string, string> gameTabs = GameUnits.GroupBy(unit => unit.Descriptor).ToDictionary(group => group.Key, group => group.First().Factory, StringComparer.Ordinal);
        bool divisionsHaveRow = DivisionsHaveRowFor(tab);
        ChangeTabs(mod =>
        {
            // a spare tab comes in with its first unit: its place in the order, its name and its divisions' cost rows
            BringInTab(mod, tab, divisionsHaveRow);
            foreach (Unit unit in units)
            {
                string descriptor = unit.Descriptor;
                if (mod.Units.FirstOrDefault(each => each.Descriptor == descriptor) is ModUnit added)
                {
                    added.Factory = tab;
                    continue;
                }
                UnitEdit.For(mod, descriptor).Factory = gameTabs.GetValueOrDefault(descriptor) == tab ? null : tab;
                UnitEdit.LetGoOfIfEmpty(mod, descriptor);
            }
        });
    }

    /// <summary>Duplicate Unit… for a unit that can be copied, and Delete Unit for one the open mod adds; none for others.</summary>
    private MenuChoice?[] DuplicateChoices(Unit unit) =>
    [
        .. new[]
        {
            CanDuplicateUnit(unit) ? new MenuChoice(Texts.Get("Units.Menu.Duplicate"), () => _ = DuplicateUnit(unit)) : null,
            IsAddedUnit(unit) ? new MenuChoice(Texts.Get("Units.Menu.Delete"), () => _ = DeleteUnit(unit)) : null,
        }.OfType<MenuChoice>(),
    ];

    /// <summary>
    /// Related choices as one nested menu, so the right-click menus stay short; the choice itself when it is the only
    /// one (unless <paramref name="keepOneNested"/>: its label needs the nest's to make sense), none when there are none.
    /// </summary>
    private static MenuChoice? Nest(string label, IEnumerable<MenuChoice?> choices, bool keepOneNested = false)
    {
        List<MenuChoice?> present = [.. choices.Where(choice => choice is not null)];
        return present.Count switch
        {
            0 => null,
            1 when !keepOneNested => present[0],
            _ => MenuChoice.Submenu(label, present),
        };
    }

    /// <summary>The 3D Model menu: a click on its own line shows the model, as Show 3D Model… does.</summary>
    private MenuChoice? ModelNest(Unit unit)
    {
        MenuChoice show = ShowModelChoice(unit);
        MenuChoice? nest = Nest(Texts.Get("Units.OwnModel.Heading"), [show, ChangeModelChoice(unit)]);
        return nest?.Choices is { } choices && show.IsEnabled ? MenuChoice.Submenu(nest.Label, choices, show.Run) : nest;
    }

    /// <summary>The Specialties menu: a click on its own line opens the unit's, as This Unit… does.</summary>
    private MenuChoice? SpecialtiesNest(Unit unit, FrameworkElement at)
    {
        MenuChoice?[] choices = SpecialtiesChoices(unit, at);
        MenuChoice? nest = Nest(Texts.Get("Units.Pane.Specialties"), choices, keepOneNested: true);
        return nest is not null && choices[0] is MenuChoice thisUnit ? MenuChoice.Submenu(nest.Label, nest.Choices!, thisUnit.Run) : nest;
    }

    /// <summary>Transports… for the units selected, for those the division shown has that can ride in one; null when there are none, and on Battlegroups, whose cards each have one of their own.</summary>
    private MenuChoice? TransportsOfAll(Unit clicked, IReadOnlyList<Unit> units, FrameworkElement at)
    {
        if (ShowsBattlegroup || chosenDivision is not Division division) return null;
        List<DivisionEntry> entries = EntriesOf(clicked, units);
        if (entries.All(entry => entry.Unit.SeatsTaken is null)) return null;
        string firstSide = UnitNames.SidesOf(Game)[0];
        return new MenuChoice(Texts.Get("Divisions.Menu.Transports"), () =>
            DivisionTransportPopup.Open(PlaceOf(clicked, at), entries, division.Name, unitsByDescriptor, unit => unit.Side == firstSide, this));
    }

    /// <summary>The Cards and Veterancy menu: a click on its own line opens the pop-up for the units, as a card's veterancy marks do.</summary>
    private MenuChoice? CardsNest(Unit clicked, IReadOnlyList<Unit> units, FrameworkElement at)
    {
        MenuChoice? nest = Nest(Texts.Get("Divisions.Menu.CardsGroup"), DivisionClipboardChoices(clicked, units), keepOneNested: true);
        return nest?.Choices is { } choices && !ShowsBattlegroup && chosenDivision is Division division
            ? MenuChoice.Submenu(nest.Label, choices, () => DivisionUnitPopup.Open(PlaceOf(clicked, at), EntriesOf(clicked, units), division.Name, this)) : nest;
    }

    /// <summary>Those choices there are, with a line after them; none when there are none.</summary>
    private static MenuChoice?[] LineAfter(MenuChoice?[] choices) => choices.All(choice => choice is null) ? [] : [.. choices, Menus.Line];

    /// <summary>Some choices with a line before them; none when there are none.</summary>
    private static MenuChoice?[] LineBefore(MenuChoice?[] choices) => choices.All(choice => choice is null) ? [] : [Menus.Line, .. choices];

    /// <summary>Whether a unit is in the division chosen in the list.</summary>
    private bool InChosenDivision(Unit unit) => chosenDivision?.Units.Any(rule => rule.Unit == unit.Descriptor) == true;

    /// <summary>
    /// "Show Unit in File Editor", "Show Weapon Set in File Editor" when the unit has one, and "Ammunition": a nested
    /// menu with each ammunition the unit carries, by weapon name, once each.
    /// </summary>
    internal MenuChoice?[] ShowInEditorChoices(Unit unit) =>
    [
        ShowInEditorChoice(Texts.Get("Units.Menu.ShowUnit"), unit.Descriptor, unit.File),
        unit.WeaponSet is null ? null : ShowInEditorChoice(Texts.Get("Units.Menu.ShowWeaponSet"), unit.WeaponSet, UnitFiles.WeaponSets),
        Nest(Texts.Get("Units.Menu.AmmunitionGroup"),
            unit.Weapons.DistinctBy(weapon => weapon.Ammunition)
                .Select(weapon => ShowInEditorChoice(weapon.Name, weapon.Ammunition, weapon.AmmunitionFile ?? UnitFiles.Ammunition)),
            keepOneNested: true),
    ];

    /// <summary>The menu of the list's empty room: a new rule for the units shown.</summary>
    private void OpenListMenu(FrameworkElement at) =>
        Menus.Show(at, [new MenuChoice(Texts.Get("Units.Menu.NewRuleForShown"), () => _ = NewRuleForShown(), IsEnabled: shown.Count > 0)]);

    /// <summary>
    /// A weapon's menu: show it on the Weapons sub-tab; File Editor (its ammunition, its missile, the unit's weapon set,
    /// the unit), nested; copy it for this unit; a new rule for its ammunition; copy the ammunition's name.
    /// </summary>
    public ContextMenu OpenWeaponMenu(Unit unit, UnitWeapon weapon, FrameworkElement at)
    {
        MenuChoice?[] items =
        [
            Menus.Heading(weapon.Name),
            new MenuChoice(Texts.Get("Units.Menu.ShowInWeapons"), () => ShowWeaponInArmory(weapon.Ammunition), IsEnabled: CanShowWeaponInArmory(weapon.Ammunition),
                Tip: Texts.Get("Units.Menu.ShowInWeapons.Tip")),
            Menus.Line,
            Nest(Texts.Get("Editor.FileEditor"),
            [
                ShowInEditorChoice(Texts.Get("Units.Menu.ShowAmmunition"), weapon.Ammunition, weapon.AmmunitionFile ?? UnitFiles.Ammunition),
                weapon.Missile is null ? null : ShowInEditorChoice(Texts.Get("Units.Menu.ShowMissile"), weapon.Missile, UnitFiles.Missiles),
                unit.WeaponSet is null ? null : ShowInEditorChoice(Texts.Get("Units.Menu.ShowWeaponSet"), unit.WeaponSet, UnitFiles.WeaponSets),
                ShowInEditorChoice(Texts.Get("Units.Menu.ShowUnit"), unit.Descriptor, unit.File),
            ]),
            CopyForUnitChoice(unit, weapon),
            Menus.Line,
            new MenuChoice(Texts.Get("Units.Menu.NewRuleForAmmunition"), () => NewRule(weapon.Name, [weapon.Ammunition])),
            new MenuChoice(Texts.Get("Units.Menu.CopyName"), () => Copy(weapon.Ammunition), Key: weapon.Ammunition),
        ];
        return at is Button ? Menus.ShowBelow(at, items) : Menus.Show(at, items);
    }

    /// <summary>
    /// "Copy for This Unit": in one step, a copy of the weapon that only this unit carries (with the units sharing its
    /// loadout, which carry the same weapons), as Copy... on the Weapons sub-tab makes for the units ticked. The other
    /// units keep the original. None for a unit with no loadout, or a weapon that cannot be copied here.
    /// </summary>
    private MenuChoice? CopyForUnitChoice(Unit unit, UnitWeapon carried)
    {
        if (unit.WeaponSet is not string loadout || WhyWeaponsCannotBeAdded is not null) return null;
        if (loaded?.Catalog.Weapons?.FirstOrDefault(each => each.Descriptor == carried.Ammunition) is not Weapon weapon) return null;
        IReadOnlyList<Unit> sharing = UnitsSharingLoadout(unit);
        string tip = sharing.Count == 0
            ? Texts.Get("Units.Menu.CopyForUnit.Tip")
            : Texts.Get("Units.Menu.CopyForUnit.Shared.Tip", ("units", string.Join(", ", sharing.Select(other => other.Name))));
        return new MenuChoice(Texts.Get("Units.Menu.CopyForUnit"),
            () => CopyWeapon(weapon, Texts.Get("Weapons.Copy.DefaultName", ("weapon", weapon.Name)), [loadout]), Tip: tip);
    }

    /// <summary>
    /// "Show … in File Editor", with the file's name at the right. A file not on the Files tab yet is added from the
    /// source first; dim only while no source is read, with a tooltip saying to add the file.
    /// </summary>
    private MenuChoice ShowInEditorChoice(string label, string descriptor, string file)
    {
        bool can = CanShowInEditor(file);
        return new MenuChoice(label, () => ShowInEditor(descriptor, file), IsEnabled: can, Key: file,
            Tip: can ? descriptor : Texts.Get("Units.Menu.NotLoaded.Tip", ("file", file)));
    }

    /// <summary>
    /// A file on the Files tab with this name that has been read; null when there is none. Of two of one name (Steel
    /// Division 2 has a short CommonData UniteDescriptor.ndf beside the Generated one), the one the Armory writes to.
    /// </summary>
    private FileEntry? LoadedFile(string file) =>
        MainView.Find(this)?.FilesTab.Model.Entries
            .Where(entry => entry.Source is not null && !Files.TutorialSample.Is(entry) && string.Equals(entry.Name, file, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(Data.Divisions.DivisionChangeRules.WritesTo).FirstOrDefault();

    /// <inheritdoc/>
    /// <remarks>True while a source is read too: a file not on the Files tab is added from it (<see cref="ShowInEditor(string, string)"/>).</remarks>
    public bool CanShowInEditor(string file) => LoadedFile(file) is not null || loaded is not null;

    /// <inheritdoc/>
    /// <remarks>
    /// A file not on the Files tab yet is added from the Armory's source first, as Add Its Files would add it, so a
    /// double-click on a card does what the footnote says without a trip to the Files tab.
    /// </remarks>
    public async void ShowInEditor(string descriptor, string file)
    {
        FileEntry? entry = LoadedFile(file);
        // the File Editor comes to the front at once, with its loading card, while the file is added
        if (entry is null && loaded?.Source is UnitSource source && MainView.Find(this) is MainView main)
            entry = await main.EditorTab.AddingFromSource(file, () => main.FilesTab.AddFromSource(source, file));
        if (entry is not null) _ = MainView.Of(this).EditorTab.ShowDescriptor(entry, descriptor);
    }

    /// <inheritdoc/>
    public bool CanShowInEditor(Unit unit) => CanShowInEditor(unit.File);

    /// <inheritdoc/>
    public void ShowInEditor(Unit unit) => ShowInEditor(unit.Descriptor, unit.File);

    /// <inheritdoc/>
    public void NewRuleFor(Unit unit) => NewRule(unit.Name, [unit.Descriptor], unit.File);

    /// <inheritdoc/>
    public void Compare(Unit unit) => AddToCompare([unit]);

    /// <summary>"New Rule for the Units Shown…": one rule matching every unit the filters leave.</summary>
    private Task NewRuleForShown() => NewRuleForUnits(Texts.Get("Units.Rule.UnitsShown"), shown);

    /// <summary>
    /// One new rule matching some units. A rule of many conditions is slow to open and to read, so past a hundred units
    /// the user is asked first.
    /// </summary>
    private async Task NewRuleForUnits(string name, IReadOnlyList<Unit> units)
    {
        if (units.Count > 100 && !await MainView.Of(this).Messages.Confirm(Texts.Get("Units.Rule.ManyUnits", ("count", Texts.Number(units.Count))), Texts.Get("Units.Rule.MakeIt"), DialogIcon.Question))
            return;
        // the units' file, when they share one (a building is in another), is the one the rule set made for it applies to
        List<string> files = [.. units.Select(unit => unit.File).Distinct(StringComparer.OrdinalIgnoreCase)];
        NewRule(name, [.. units.Select(unit => unit.Descriptor)], files.Count == 1 ? files[0] : null);
    }

    /// <summary>A new Edit rule on the Rules tab for some descriptors, opened to choose what it changes.</summary>
    /// <param name="file">The file the descriptors are in: a rule set made to hold the rule applies to it.</param>
    internal void NewRule(string name, IReadOnlyList<string> descriptors, string? file = null) => MainView.Of(this).RulesTab.AddRuleFor(name, descriptors, file);

    internal static void Copy(string text)
    {
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { } // the clipboard is busy with another program
    }
}
