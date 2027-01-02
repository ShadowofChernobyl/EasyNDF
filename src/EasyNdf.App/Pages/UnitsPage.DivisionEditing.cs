using System.IO;
using System.Windows;
using EasyNdf.Data;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Mods;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// What changes a division on the Units tab: adding units to it (from a unit's menu, or + Add Units…), taking them out,
/// changing how it has them, a new division, renaming, duplicating or deleting one, and the Division pane's details.
/// Every change is saved in the mod open on the Rules tab.
/// </summary>
public partial class UnitsPage : IDivisionEditing
{
    // ---- the units' menus ----

    /// <summary>
    /// "Add to Division": one item with a menu of its own: New Division… first, then the mod's new divisions (in a menu
    /// named after the mod), then the game's by side, each by nation in a menu of its own; those that have every unit already are dim. For a game
    /// whose divisions' units the Armory does not write yet, the item is dim, its tip saying why.
    /// </summary>
    /// <param name="units">The unit right-clicked, or the units selected.</param>
    private MenuChoice?[] AddToDivisionChoices(IReadOnlyList<Unit> units)
    {
        if (loaded is null) return [];
        if (WhyDetailCannotChange(DivisionDetail.Units) is string why) return [new MenuChoice(Texts.Get("Divisions.Menu.AddTo"), () => { }, IsEnabled: false, Tip: why)];
        var choices = new List<MenuChoice?> { new MenuChoice(Texts.Get("Divisions.Menu.AddToNew"), () => _ = AddToNewDivision(units)), Menus.Line };
        // the mod's new divisions are a group of their own beside NATO and PACT, by nation as theirs are: a mod adding
        // many (one per nation and kind) would otherwise make one long list
        List<Division> modsOwn = [.. divisions.Where(IsNewInMod)];
        if (modsOwn.Count > 0) choices.Add(MenuChoice.Submenu(OpenMod.Name, ByNation(modsOwn, units, null)));
        foreach (IGrouping<string, Division> sideGroup in divisions.Where(division => !IsNewInMod(division) && !DivisionChanges.IsRemoved(OpenMod, division.Descriptor)).GroupBy(division => division.Side))
            choices.Add(MenuChoice.Submenu(UnitNames.Side(sideGroup.Key), ByNation(sideGroup, units, UnitNames.Side(sideGroup.Key))));
        return [MenuChoice.Submenu(Texts.Get("Divisions.Menu.AddTo"), choices)];
    }

    /// <summary>
    /// Divisions in a menu for each nation, by name; those with no nation go in one named <paramref name="noNation"/>,
    /// or straight in the list when it is null (a mod's divisions).
    /// </summary>
    private List<MenuChoice?> ByNation(IEnumerable<Division> group, IReadOnlyList<Unit> units, string? noNation)
    {
        var byNation = group.GroupBy(division => division.Country)
            .OrderBy(nation => noNation is null && nation.Key == "" ? 1 : 0)
            .ThenBy(nation => UnitNames.Nation(nation.Key), StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
        var choices = new List<MenuChoice?>();
        foreach (IGrouping<string, Division> nation in byNation)
        {
            List<MenuChoice?> each = [.. nation.OrderBy(division => division.ListOrder ?? double.MaxValue).Select(division => AddToChoice(division, units))];
            if (nation.Key == "" && noNation is null) choices.AddRange(each);
            else choices.Add(MenuChoice.Submenu(nation.Key == "" ? noNation! : UnitNames.Nation(nation.Key), each));
        }
        return choices;
    }

    /// <summary>A division to add units to; dim, with a tip saying so, when it has every one of them already.</summary>
    private MenuChoice AddToChoice(Division division, IReadOnlyList<Unit> units)
    {
        bool hasAll = units.All(unit => division.Units.Any(rule => rule.Unit == unit.Descriptor));
        bool isDlc = SteelDivisionDivisions.IsInDlc(division.Descriptor);
        return new MenuChoice(division.Name, () => AddToDivision(division, units), IsEnabled: !hasAll && !isDlc,
            Tip: isDlc ? Texts.Get("Divisions.Off.Dlc") : hasAll ? Texts.Get("Divisions.Menu.HasIt.Tip") : "");
    }

    // ---- a division's menu, in the list ----

    /// <summary>
    /// A division's menu: rename, duplicate or delete it (a game division the mod took out is restored instead); give
    /// every unit all its transports, or take them all away, as a freedom deck does; for a game division the mod
    /// changes, put it back as the game has it; copy its name.
    /// </summary>
    private void OpenDivisionMenu(Division division, FrameworkElement at)
    {
        ModDivision? inMod = DivisionChanges.EntryOf(OpenMod, division.Descriptor);
        bool isRemoved = inMod is { IsRemoved: true };
        // what the Armory cannot write for the game is dim, its tip saying why
        string? noRename = WhyDetailCannotChange(DivisionDetail.Name);
        string? noCopy = WhyDetailCannotChange(DivisionDetail.New);
        string? noDelete = IsNewInMod(division) ? null : WhyDetailCannotChange(DivisionDetail.TakenOut);
        string? noUnits = WhyDetailCannotChange(DivisionDetail.Units);
        MenuChoice?[] items =
        [
            Menus.Heading(division.Name),
            new MenuChoice(Texts.Get("Divisions.Menu.Rename"), () => _ = RenameDivision(division), IsEnabled: noRename is null, Tip: noRename ?? ""),
            new MenuChoice(Texts.Get("Divisions.Menu.Duplicate"), () => _ = DuplicateDivision(division), IsEnabled: noCopy is null, Tip: noCopy ?? ""),
            MoveDivisionMenu(division),
            isRemoved
                ? new MenuChoice(Texts.Get("Divisions.Menu.Restore"), () => RestoreDivision(division))
                : new MenuChoice(Texts.Get("Divisions.Menu.Delete"), () => _ = DeleteDivision(division), IsEnabled: noDelete is null, Tip: noDelete ?? ""),
            Menus.Line,
            isRemoved ? null : new MenuChoice(Texts.Get("Divisions.Transports.GiveAll"), () => GiveEveryUnitAllTransports(division), IsEnabled: noUnits is null,
                Tip: noUnits ?? Texts.Get("Divisions.Transports.GiveAll.Tip")),
            isRemoved ? null : new MenuChoice(Texts.Get("Divisions.Transports.TakeAll"), () => TakeEveryUnitsTransports(division), IsEnabled: noUnits is null,
                Tip: noUnits ?? Texts.Get("Divisions.Transports.TakeAll.Tip")),
            isRemoved ? null : Menus.Line,
            isRemoved ? null : BattlegroupMenu(division, inMod),
            CanResetDivision(division, inMod) ? new MenuChoice(Texts.Get("Divisions.Menu.Reset"), () => _ = ResetDivision(division, inMod)) : null,
            inMod is { IsNew: false } ? new MenuChoice(Texts.Get("Divisions.Menu.Revert"), () => _ = RevertDivision(division, inMod)) : null,
            new MenuChoice(Texts.Get("Units.Menu.CopyName"), () => UnitsPage.Copy(division.Descriptor), Key: division.Descriptor),
        ];
        Menus.Show(at, items);
    }

    /// <summary>
    /// "Official Battlegroup", a submenu: Disable (Enable once off) and Delete, each asking first. Dim, with the reason,
    /// when the division has none or the Armory cannot write it for the game.
    /// </summary>
    private MenuChoice BattlegroupMenu(Division division, ModDivision? inMod)
    {
        bool off = inMod is { BattlegroupOff: true };
        bool has = division.Battlegroup is not null || off;
        string? why = WhyDetailCannotChange(DivisionDetail.Battlegroup) ?? (has ? null : Texts.Get("Divisions.Menu.Battlegroup.None"));
        return MenuChoice.Submenu(Texts.Get("Divisions.Menu.Battlegroup"),
        [
            off
                ? new MenuChoice(Texts.Get("Divisions.Menu.Battlegroup.Enable"), () => ChangeDivisions(mod => DivisionChanges.SetBattlegroupOff(mod, division.Descriptor, false), division: division.Descriptor),
                    IsEnabled: why is null, Tip: why ?? "")
                : new MenuChoice(Texts.Get("Divisions.Menu.Battlegroup.Disable"), () => _ = DisableBattlegroup(division), IsEnabled: why is null, Tip: why ?? ""),
            new MenuChoice(Texts.Get("Divisions.Menu.Battlegroup.Delete"), () => _ = DeleteBattlegroup(division), IsEnabled: why is null, Tip: why ?? ""),
        ]);
    }

    /// <summary>Disable, once the user says so: the division's Official Battlegroup is kept in the mod, left out of the game.</summary>
    private async Task DisableBattlegroup(Division division)
    {
        if (!await MainView.Of(this).Messages.Confirm(Texts.Get("Divisions.Battlegroup.DisableAsk", ("division", division.Name)),
            Texts.Get("Divisions.Battlegroup.Disable"), DialogIcon.Warning)) return;
        ChangeDivisions(mod => DivisionChanges.SetBattlegroupOff(mod, division.Descriptor, true), division: division.Descriptor);
    }

    /// <summary>Delete, once the user says so: see <see cref="DivisionChanges.DeleteBattlegroup"/>.</summary>
    private async Task DeleteBattlegroup(Division division)
    {
        string question = IsNewInMod(division)
            ? Texts.Get("Divisions.Battlegroup.DeleteAsk", ("division", division.Name))
            : Texts.Get("Divisions.Battlegroup.DeleteGameAsk", ("division", division.Name), ("mod", OpenMod.Name));
        if (!await MainView.Of(this).Messages.Confirm(question, Texts.Get("Common.Menu.Delete"), DialogIcon.Warning)) return;
        ChangeDivisions(mod => DivisionChanges.DeleteBattlegroup(mod, division.Descriptor), division: division.Descriptor);
    }

    // ---- the changes ----

    /// <summary>
    /// Adds units to a division, those it has already left as they are, saved in the mod as one change. The user stays
    /// where they are, on whichever division: only a new division is brought into view.
    /// </summary>
    private void AddToDivision(Division division, IReadOnlyList<Unit> units)
    {
        ChangeDivisions(mod => DivisionChanges.AddUnits(mod, GameDivisions, division.Descriptor, units.Select(unit => unit.Descriptor), Rosters, MadeBefore(division.Descriptor)), division: division.Descriptor);
    }

    /// <summary>
    /// "Add to New Division…": asks for a name, then makes a new division in the mod with the unit alone. It starts with
    /// the details (points, costs, emblem, type) of a game division that has the unit, or else one of its nation.
    /// </summary>
    /// <param name="units">The unit right-clicked, or the units selected: the first one's nation is the division's.</param>
    private async Task AddToNewDivision(IReadOnlyList<Unit> units)
    {
        Unit first = units[0];
        if (DivisionChanges.StartFor(GameDivisions, first.Descriptor, first.Nation, first.Side) is not Division start) return;
        string nation = OneFrom(first.Nation);
        string question = units.Count == 1
            ? Texts.Get("Divisions.New.Ask", ("nation", nation), ("unit", first.Name))
            : Texts.Get("Divisions.New.AskMany", ("nation", nation), ("count", Texts.Number(units.Count)));
        string name = await MainView.Of(this).Messages.AskName(question, Texts.Get("Divisions.New.Name"));
        if (name != "") MakeNewDivision(name, start, units);
    }

    /// <summary>
    /// "+": asks for a name, then makes a new division in the mod with no units, in the fixed state a new division
    /// starts in (<see cref="NewDivisionStart"/>). Its nation is that of the division shown; with All units, or a division
    /// the ticked nations leave out of the list, the one nation ticked, if one is, as the new one would be left out too; else
    /// the first division's. It can be changed in the Division pane.
    /// </summary>
    private async void NewDivisionClicked(object sender, RoutedEventArgs e)
    {
        (string Country, string Side)? nation = chosenDivision is Division shown && filter.Passes(shown) ? (shown.Country, shown.Side) : NationTicked();
        if (nation is null && chosenDivision is Division hidden) nation = (hidden.Country, hidden.Side);
        // the frame its files are made from: a game division of its nation (none of its values are kept)
        Division? start = GameDivisions.Where(division => division.IsForMultiplayer)
            .FirstOrDefault(division => nation is null || division.Country == nation.Value.Country)
            ?? GameDivisions.FirstOrDefault(division => division.IsForMultiplayer);
        if (start is null) return;
        nation ??= (start.Country, start.Side);
        string name = await MainView.Of(this).Messages.AskName(
            Texts.Get(NewDivisionQuestion, ("nation", OneFrom(nation.Value.Country))), Texts.Get("Divisions.New.Name"));
        if (name == "") return;
        string descriptor = "";
        if (!ChangeDivisions(mod => descriptor = DivisionChanges.AddNew(mod, GameDivisions, name, start, [], Game, nation), division: start.Descriptor)) return;
        ShowDivisionNamed(descriptor);
    }

    /// <summary>
    /// The question "+" asks, which says what a new division starts with: WARNO's usual points and card slots, or, in
    /// Steel Division 2, those of a game division of its nation (<see cref="Data.Divisions.NewDivisionStart"/>).
    /// </summary>
    private string NewDivisionQuestion => Game == Data.Game.GameTitle.Warno ? "Divisions.NewEmpty.Ask" : "Divisions.NewEmpty.Ask.FromGameDivision";

    /// <summary>A nation as "one from …" takes it: in English some have "the" before them ("one from the Netherlands").</summary>
    private static string OneFrom(string country)
    {
        string name = UnitNames.Nation(country);
        return Texts.Catalog.LanguageCode == Data.Languages.LanguagePack.EnglishCode && name is "United States" or "United Kingdom" or "Netherlands" or "Soviet Union" or "Italian Social Republic"
            ? "the " + name : name;
    }

    /// <summary>The one nation ticked in the filter, with its side; null when none or several are.</summary>
    private (string Country, string Side)? NationTicked()
    {
        if (filter.Nations.Count != 1) return null;
        string country = filter.Nations.First();
        Unit? any = loaded?.Catalog.Units.FirstOrDefault(unit => unit.Nation == country);
        return any is null ? null : (SteelDivisionDivisions.CountryOf(country, GameDivisions), any.Side);
    }

    /// <summary>A new division in the mod with some units, of the first one's nation, saved and shown.</summary>
    private void MakeNewDivision(string name, Division start, IReadOnlyList<Unit> units)
    {
        string descriptor = "";
        (string Country, string Side) nation = (units[0].Nation, units[0].Side);
        if (!ChangeDivisions(mod => descriptor = DivisionChanges.AddNew(mod, GameDivisions, name, start, [.. units.Select(unit => unit.Descriptor)], Game, nation), division: start.Descriptor)) return;
        ShowUnitIn(descriptor, units[^1]);
    }

    /// <summary>
    /// "+ Add Units…" with a division chosen: the Add Units window, with every unit of the source, those the division
    /// has already dim; the units ticked are added to it. The window's type filter starts on the type the units are
    /// for: the one whose "+ Add Units…" was clicked, else the type tab chosen; the next time it opens, it starts again.
    /// </summary>
    /// <param name="factory">The type to show first, such as "Tanks"; "" for every type.</param>
    private void AddUnitsToDivision(string factory)
    {
        if (loaded is null || chosenDivision is null) return;
        Division division = chosenDivision;
        HashSet<Unit> already = [.. DivisionGroups.Entries(division, unitsByDescriptor).Select(entry => entry.Unit)];
        MainView.Of(this).AddUnits.Open(Texts.Get("Divisions.AddUnits.Title", ("division", division.Name)), loaded.Catalog.Units, Game, already,
            units => AddUnits(division, units), factory, filter.VanillaUnits);
    }

    /// <summary>Adds units to a division, saved in the mod.</summary>
    private void AddUnits(Division division, IReadOnlyList<Unit> units)
    {
        ChangeDivisions(mod => DivisionChanges.AddUnits(mod, GameDivisions, division.Descriptor, units.Select(unit => unit.Descriptor), Rosters, MadeBefore(division.Descriptor)), division: division.Descriptor);
    }

    /// <summary>A unit's cards, units per card or veterancy as changed in the table, saved in the mod.</summary>
    private bool KeepRule(DivisionUnit rule)
    {
        if (chosenDivision is null) return false;
        string division = chosenDivision.Descriptor;
        return ChangeDivisions(mod => DivisionChanges.SetRule(mod, GameDivisions, division, rule, Rosters), division: division);
    }

    /// <inheritdoc/>
    public bool ChangeRule(DivisionUnit rule) => KeepRule(rule);

    /// <inheritdoc/>
    public bool ChangeRules(IReadOnlyList<DivisionUnit> rules) => chosenDivision is Division division && ChangeRules(division, rules);

    /// <inheritdoc/>
    public IReadOnlyList<DivisionEntry> SelectedWith(DivisionEntry clicked) =>
        selection.All.Count > 1 && selection.IsSelected(clicked.Unit) ? EntriesOf(clicked.Unit, selection.All) : [clicked];

    /// <summary>Some units as the division shown has them, those it has, the one clicked first.</summary>
    private List<DivisionEntry> EntriesOf(Unit clicked, IReadOnlyList<Unit> units)
    {
        if (chosenDivision is not Division division) return [];
        var rules = new Dictionary<string, DivisionUnit>(StringComparer.Ordinal);
        foreach (DivisionUnit rule in division.Units) rules.TryAdd(rule.Unit, rule);
        return [.. units.Where(unit => !ReferenceEquals(unit, clicked)).Prepend(clicked)
            .Select(unit => rules.TryGetValue(unit.Descriptor, out DivisionUnit? rule) ? new DivisionEntry(rule, unit) : null).OfType<DivisionEntry>()];
    }

    /// <summary>
    /// "Give Every Unit All Its Transports", for a freedom deck: every unit of the division that can ride in a transport
    /// gets every transport the game accepts for it, after those it has. One change in the mod, undone as one.
    /// </summary>
    private void GiveEveryUnitAllTransports(Division division)
    {
        List<DivisionUnit> changed = [];
        foreach (DivisionUnit rule in division.Units)
        {
            if (!unitsByDescriptor.TryGetValue(rule.Unit, out Unit? unit)) continue;
            List<string> added = [.. TransportsFor(unit).Select(transport => transport.Descriptor).Where(transport => !rule.Transports.Contains(transport))];
            if (added.Count > 0) changed.Add(rule with { Transports = [.. rule.Transports, .. added] });
        }
        ChangeRules(division, changed);
    }

    /// <summary>
    /// "Take Every Unit's Transports Away": every unit of the division loses its transports, and can be taken without
    /// one, so none is left that cannot be taken at all. One change in the mod, undone as one.
    /// </summary>
    private void TakeEveryUnitsTransports(Division division)
    {
        List<DivisionUnit> changed = [.. division.Units
            .Where(rule => rule.Transports.Count > 0 || !rule.AvailableWithoutTransport)
            .Where(rule => unitsByDescriptor.TryGetValue(rule.Unit, out Unit? unit) && unit.SeatsTaken is not null)
            .Select(rule => rule with { Transports = [], AvailableWithoutTransport = true })];
        ChangeRules(division, changed);
    }

    /// <summary>Several units' lines of a division changed at once, saved in the mod as one change. Returns whether it was saved.</summary>
    private bool ChangeRules(Division division, IReadOnlyList<DivisionUnit> changed)
    {
        if (changed.Count == 0) return false;
        return ChangeDivisions(mod =>
        {
            foreach (DivisionUnit rule in changed) DivisionChanges.SetRule(mod, GameDivisions, division.Descriptor, rule, Rosters);
        }, division: division.Descriptor);
    }

    /// <inheritdoc/>
    public IReadOnlyList<Unit> TransportsFor(Unit unit) => loaded is null ? [] : Transports.ValidFor(unit, loaded.Catalog);

    /// <inheritdoc/>
    public IReadOnlyList<Unit> InGameOrder(IReadOnlySet<Unit> units) => loaded is null ? [] : [.. loaded.Catalog.Units.Where(units.Contains)];

    /// <summary>
    /// "Remove from Division" and the Delete key: asks first, the button that removes them taking the keyboard, so Enter
    /// confirms; then takes the units out.
    /// </summary>
    private async Task AskToRemoveFromDivision(Division division, IReadOnlyList<Unit> units)
    {
        string question = units.Count == 1
            ? Texts.Get("Divisions.Remove.Ask", ("unit", units[0].Name), ("division", division.Name))
            : Texts.Get("Divisions.Remove.AskMany", ("count", Texts.Number(units.Count)), ("division", division.Name));
        bool remove = await MainView.Of(this).Messages.Confirm(question, Texts.Get("Divisions.Remove.Ok"), DialogIcon.Question);
        GiveKeysToUnits();
        if (remove) RemoveFromDivision(division, units);
    }

    /// <summary>
    /// The Delete key, outside a box: with a division shown, its selected units are taken out of it; on the Units
    /// sub-tab, the selected units are deleted from the mod (<see cref="DeleteUnits"/>). Each once asked. On the
    /// Battlegroups sub-tab the selected cards leave the battlegroup alone (<see cref="TakeOutSelectedCards"/>). The
    /// Weapons sub-tab has its own (see WeaponsArmory).
    /// </summary>
    private void DeleteKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || !KeyboardHelp.NoneOrShift() || part == Data.ArmoryPart.Weapons) return;
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem) return;
        if (ShowsBattlegroup)
        {
            e.Handled = TakeOutSelectedCards();
            return;
        }
        if (chosenDivision is Division division)
        {
            List<Unit> inDivision = [.. selection.All.Where(InChosenDivision)];
            if (inDivision.Count == 0) return;
            e.Handled = true;
            _ = KeyboardHelp.AskFromList(() => AskToRemoveFromDivision(division, inDivision));
            return;
        }
        if (part != Data.ArmoryPart.Units || selection.All.Count == 0) return;
        e.Handled = true;
        _ = KeyboardHelp.AskFromList(() => DeleteUnits([.. selection.All]));
    }

    /// <inheritdoc/>
    public void RemoveUnit(Unit unit)
    {
        if (chosenDivision is Division division) _ = AskToRemoveFromDivision(division, [unit]);
    }

    /// <summary>Takes units out of a division, saved in the mod as one change.</summary>
    private void RemoveFromDivision(Division division, IReadOnlyList<Unit> units)
    {
        bool removed = ChangeDivisions(mod =>
        {
            foreach (Unit unit in units) DivisionChanges.RemoveUnit(mod, GameDivisions, division.Descriptor, unit.Descriptor, Rosters, MadeBefore(division.Descriptor));
        }, division: division.Descriptor);
        if (removed) selection.Selected = null;
    }

    /// <summary>Renames a division, as the user types it; a game division keeps its renaming as a change in the mod.</summary>
    private async Task RenameDivision(Division division)
    {
        string name = await MainView.Of(this).Messages.AskName(Texts.Get("Divisions.Rename.Ask", ("division", division.Name)), division.Name);
        if (name == "" || name == division.Name) return;
        ChangeDivisions(mod => DivisionChanges.Rename(mod, GameDivisions, division.Descriptor, name, MadeBefore(division.Descriptor)), division: division.Descriptor);
    }

    /// <summary>A copy of a division, as a new division in the mod named as the user types, shown once made.</summary>
    private async Task DuplicateDivision(Division division)
    {
        string name = await MainView.Of(this).Messages.AskName(Texts.Get("Divisions.Duplicate.Ask", ("division", division.Name)), FreeName(division.Name));
        if (name != "") DuplicateAs(division, name);
    }

    /// <summary>Makes and saves the copy, and shows it.</summary>
    private void DuplicateAs(Division division, string name)
    {
        string descriptor = "";
        if (!ChangeDivisions(mod => descriptor = DivisionChanges.Duplicate(mod, GameDivisions, division.Descriptor, name, division, DivisionCopies), division: division.Descriptor)) return;
        ShowDivisionNamed(descriptor);
    }

    /// <summary>A name no division shown has: "3rd Armored (2)", "3rd Armored (3)"...</summary>
    private string FreeName(string name)
    {
        int number = 2;
        while (divisions.Any(division => division.Name == name + " (" + number + ")")) number++;
        return name + " (" + number + ")";
    }

    /// <summary>
    /// Deletes a division, once the user says so: the mod's new division goes from the mod; a game division is taken
    /// out of the game's list, as decks made with it would no longer open.
    /// </summary>
    private async Task DeleteDivision(Division division)
    {
        bool isNew = IsNewInMod(division);
        string question = isNew
            ? Texts.Get("Divisions.Delete.Ask", ("division", division.Name))
            : Texts.Get("Divisions.DeleteGame.Ask", ("division", division.Name), ("mod", OpenMod.Name));
        if (!await MainView.Of(this).Messages.Confirm(question, Texts.Get("Common.Menu.Delete"), DialogIcon.Warning)) return;
        ChangeDivisions(mod => DivisionChanges.Delete(mod, division.Descriptor), division: division.Descriptor);
    }

    /// <summary>Puts a game division the mod took out back in the game's list.</summary>
    private void RestoreDivision(Division division)
    {
        ChangeDivisions(mod => DivisionChanges.Restore(mod, division.Descriptor), division: division.Descriptor);
    }

    /// <summary>Lets go of the mod's changes to a game division, once the user says so: the game's division is shown again.</summary>
    private async Task RevertDivision(Division division, ModDivision inMod)
    {
        if (!await MainView.Of(this).Messages.Confirm(Texts.Get("Divisions.Revert.Ask", ("division", division.Name), ("mod", OpenMod.Name)), Texts.Get("Divisions.Revert.Do"), DialogIcon.Warning)) return;
        // by its descriptor, as the change is tried on a copy of the mod first
        ChangeDivisions(mod => mod.Divisions.RemoveAll(each => each.Descriptor == inMod.Descriptor));
    }

    /// <summary>Whether a game division is not as the game has it, by the open mod's changes or by what else runs.</summary>
    private bool CanResetDivision(Division division, ModDivision? inMod) =>
        inMod is { IsNew: false } || (ArmoryShowsModChanges && inMod is null && OthersChange(division.Descriptor));

    /// <summary>Whether what runs besides the open mod's own Armory changes makes a game division other than the game has it.</summary>
    private bool OthersChange(string descriptor) =>
        ArmoryShowsModChanges && GameDivisions.FirstOrDefault(each => each.Descriptor == descriptor) is Division game
        && MadeBefore(descriptor) is Division made && ModDivision.Differences(game, made).Count > 0;

    /// <summary>
    /// "Reset to Default…": a game division back as the game has it. When other mods change it too, they are listed (in a
    /// list that scrolls, as a user may have a great many on), and the user chooses: the game's values, set over theirs,
    /// or only the open mod's changes undone.
    /// </summary>
    private async Task ResetDivision(Division division, ModDivision? inMod)
    {
        string descriptor = division.Descriptor;
        if (!OthersChange(descriptor))
        {
            if (await MainView.Of(this).Messages.Confirm(Texts.Get("Divisions.Reset.Ask", ("division", division.Name), ("mod", OpenMod.Name)), Texts.Get("Divisions.Reset.Do"), DialogIcon.Warning))
                ChangeDivisions(mod => DivisionChanges.Reset(mod, GameDivisions, descriptor, null), division: descriptor);
            return;
        }
        List<(string Mod, string What, bool Later)> others = OthersThatChange(descriptor);
        DialogAnswer answer = await MainView.Of(this).Messages.Ask(
            Texts.Count("Divisions.Reset.AskOthers", others.Count, ("division", division.Name)) + (others.Any(each => each.Later) ? "\n" + Texts.Get("Divisions.Reset.Later", ("mod", OpenMod.Name)) : ""),
            new DialogOptions
            {
                Icon = DialogIcon.Question,
                Extra = OthersList(others),
                Ok = Texts.Get("Divisions.Reset.Game"),
                Alternative = inMod is null ? null : Texts.Get("Divisions.Reset.OnlyThis"),
            });
        if (answer.Choice == DialogChoice.Ok)
        {
            Division? made = MadeBefore(descriptor);
            ChangeDivisions(mod => DivisionChanges.Reset(mod, GameDivisions, descriptor, made), division: descriptor);
        }
        else if (answer.Choice == DialogChoice.Alternative) ChangeDivisions(mod => mod.Divisions.RemoveAll(each => !each.IsNew && each.Descriptor == descriptor));
    }

    /// <summary>
    /// What changes a division besides the open mod's own Armory changes, what runs after the open mod first: each mod with how many
    /// Armory rules it has for it, or "rule sets" for one that only has rule sets for the divisions' files; and whether
    /// it runs after the open mod.
    /// </summary>
    private List<(string Mod, string What, bool Later)> OthersThatChange(string descriptor)
    {
        var found = new List<(string, string, bool)>();
        bool later = false;
        foreach (Mod mod in ModStack.RunningFor(Game))
        {
            bool open = ReferenceEquals(mod, OpenMod);
            int rules = open ? 0 : ArmoryPresets.RulesOf(mod).Count(rule => (string?)rule?["Kind"] != "Group"
                && (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == descriptor);
            if (rules > 0) found.Add((mod.Name, Texts.Count("Divisions.Reset.Rules", rules), later));
            else if (DivisionMarks.HasRuleSetForDivisions(mod)) found.Add((mod.Name, Texts.Get("Divisions.Reset.RuleSets"), later && !open));
            if (open) later = true;
        }
        return [.. found.OrderBy(each => each.Item3 ? 0 : 1)];
    }

    /// <summary>The mods that change a division, a line each, in a box that scrolls past eight.</summary>
    private static Controls.Bevel OthersList(List<(string Mod, string What, bool Later)> others)
    {
        var lines = new StackPanel();
        foreach ((string mod, string what, bool later) in others)
        {
            var line = new DockPanel { Margin = new Thickness(6, 2, 6, 2) };
            var right = new TextBlock { Text = what + (later ? " · " + Texts.Get("Divisions.Reset.RunsLater") : ""), Margin = new Thickness(16, 0, 0, 0) };
            right.SetResourceReference(TextBlock.ForegroundProperty, later ? "caution" : "muted");
            DockPanel.SetDock(right, Dock.Right);
            line.Children.Add(right);
            line.Children.Add(new TextBlock { Text = mod, TextTrimming = TextTrimming.CharacterEllipsis });
            lines.Children.Add(line);
        }
        var frame = new Controls.Bevel { Margin = new Thickness(0, 8, 0, 4), Child = new ScrollViewer { MaxHeight = 168, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = lines } };
        frame.SetResourceReference(Controls.Bevel.TopLeftProperty, "lo");
        frame.SetResourceReference(Controls.Bevel.BottomRightProperty, "hi");
        frame.SetResourceReference(Controls.Bevel.BackgroundProperty, "well");
        return frame;
    }

    /// <summary>
    /// Chooses a division just made (or one a rule on the Rules tab is for), with all its categories, on the Divisions
    /// sub-tab unless Battlegroups shows, and remembers it for next time.
    /// </summary>
    private void ShowDivisionNamed(string descriptor)
    {
        if (part == ArmoryPart.Units)
        {
            part = ArmoryPart.Divisions;
            AppData.Current.State["armoryPart"] = part.ToString();
            ShowPartButtons();
        }
        AppData.Current.State["division"] = descriptor;
        AppData.Current.SaveState();
        filter.Factory = "";
        ApplyMod(descriptor);
    }

    /// <summary>A new division with a unit just made: it is chosen, the unit selected in it.</summary>
    private void ShowUnitIn(string descriptor, Unit unit)
    {
        ShowDivisionNamed(descriptor);
        selection.Selected = unit;
    }

    // ---- the Division pane's changes ----

    /// <inheritdoc/>
    public IReadOnlyList<(string Country, string Side)> Nations =>
        [.. GameDivisions.Where(division => division.Country != "").Select(division => (division.Country, division.Side))
            .Concat(ModNationsShown.Select(nation => (nation.Code, nation.Side))).Distinct()];

    /// <inheritdoc/>
    public string GameName => Game.Name;

    /// <inheritdoc/>
    public IReadOnlyList<string> Types => [.. GameDivisions.Select(division => division.TypeToken).Where(type => type != "").Distinct()];

    /// <inheritdoc/>
    public IReadOnlyList<string> Economies => [.. GameDivisions.Where(division => division.Tags.Contains("DEFAULT")).Select(division => division.Economy).Where(economy => economy != "").Distinct().Order(StringComparer.Ordinal)];

    /// <inheritdoc/>
    public bool Rename(string name)
    {
        if (chosenDivision is null) return false;
        string division = chosenDivision.Descriptor;
        return ChangeDivisions(mod => DivisionChanges.Rename(mod, GameDivisions, division, name, MadeBefore(division)), division: division);
    }

    /// <inheritdoc/>
    public string? WhyDetailCannotChange(string detail)
    {
        if (chosenDivision is Division made && WhyNotThisModsDivision(made.Descriptor) is string notHere) return notHere;
        if (detail == IDivisionEditing.AddingUnits)
            return chosenDivision is Division dlc && SteelDivisionDivisions.IsInDlc(dlc.Descriptor) ? Texts.Get("Divisions.Off.Dlc") : WhyDetailCannotChange(DivisionDetail.Units);
        if (!DivisionChangeRules.Has(Game, detail)) return Texts.Get("Divisions.Pane.Off.NotInGame", ("game", Game.Name));
        if (!DivisionChangeRules.Writes(Game, detail))
            return detail switch
            {
                DivisionDetail.New or DivisionDetail.Generated or DivisionDetail.TakenOut or DivisionDetail.Battlegroup => Texts.Get("Divisions.Off.NotForThisGame", ("game", Game.Name)),
                DivisionDetail.EmblemPicture => Texts.Get("Divisions.Pane.Off.Picture", ("game", Game.Name)),
                _ => Texts.Get("Divisions.Pane.Off.Texts", ("game", Game.Name)),
            };
        if (detail != DivisionDetail.Costs || chosenDivision is not Division shown || DivisionChangeRules.WritesCosts(Game, shown)) return null;
        // costs other divisions share would change theirs too; costs written inside the division have no matrix to change
        return shown.CostsSharedWith > 0
            ? Texts.Count("Divisions.Cost.Off.Shared", shown.CostsSharedWith, ("matrix", shown.CostMatrixName))
            : Texts.Get("Divisions.Cost.Off.InPlace", ("game", Game.Name));
    }

    /// <summary>
    /// Why the open mod cannot change a division: one another mod makes (shown with Show Mods' Changes), which is not
    /// in the source the mod's changes start from; null for the source's divisions and the open mod's own.
    /// </summary>
    private string? WhyNotThisModsDivision(string descriptor)
    {
        if (GameDivisions.Count == 0 || GameDivisions.Any(division => division.Descriptor == descriptor) || OpenMod.Divisions.Any(entry => entry.Descriptor == descriptor)) return null;
        string name = DivisionsBeforeArmoryChanges.FirstOrDefault(division => division.Descriptor == descriptor)?.Name is { Length: > 0 } shown ? shown : descriptor;
        // the running mod that makes it, before a copy of it that is switched off
        return AppData.Current.Mods.Where(mod => mod != OpenMod && mod.Divisions.Any(entry => entry.IsNew && entry.Descriptor == descriptor)).OrderBy(mod => ModStack.Runs(mod) ? 0 : 1).FirstOrDefault() is Mod maker
            ? Texts.Get("Divisions.Off.OtherMod", ("division", name), ("mod", maker.Name))
            : Texts.Get("Divisions.Off.NotInSource", ("division", name));
    }

    /// <summary>
    /// Why the Armory cannot write a mod's changes for the source's game, said when one is refused: the first division
    /// change it does not write (units in a division, new divisions and the like, or a detail), else what it does not
    /// write of units and weapons.
    /// </summary>
    private string WhyNotWrittenForThisGame(Mod mod)
    {
        ModDivision? entry = mod.Divisions.FirstOrDefault(each => !DivisionChangeRules.WritesEverythingOf(each, Game));
        if (entry is null) return Texts.Get("Divisions.NotForThisGame", ("game", Game.Name));
        string detail = DivisionChangeRules.DetailsOf(entry).First(each => !DivisionChangeRules.Writes(Game, each));
        return WhyDetailCannotChange(detail) ?? Texts.Get("Divisions.Off.NotForThisGame", ("game", Game.Name));
    }

    /// <inheritdoc/>
    public bool ChangeDetails(Action<ModDivision> change)
    {
        if (chosenDivision is null) return false;
        string division = chosenDivision.Descriptor;
        return ChangeDivisions(mod => DivisionChanges.ChangeDetails(mod, GameDivisions, division, change, MadeBefore(division)), division: division);
    }

    /// <summary>
    /// "Game's…": every emblem of the game's divisions, as small pictures in a box under the button; a click takes it,
    /// in place of a picture of the user's own.
    /// </summary>
    public void ChooseGameEmblem(FrameworkElement button)
    {
        var emblems = new WrapPanel { Width = 330 };
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
        };
        IEnumerable<Division> withEmblem = GameDivisions.Where(division => division.EmblemSource is not null).GroupBy(division => division.EmblemTexture).Select(group => group.First());
        foreach (Division owner in withEmblem.OrderBy(division => division.Name, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true)))
        {
            var choice = new Button { Content = new DivisionEmblem(owner.EmblemSource, 36, keepsRoom: true), Padding = new Thickness(2), Margin = new Thickness(1),
                // the game's blank emblem, whichever division uses it
                ToolTip = owner.EmblemTexture == "Texture_Division_Emblem__vide" ? Texts.Get("Divisions.Pane.Emblem.None") : owner.Name };
            Division taken = owner;
            choice.Click += (_, _) =>
            {
                popup.IsOpen = false;
                ChangeDetails(change => (change.EmblemTexture, change.EmblemSource, change.EmblemFile) = (taken.EmblemTexture, taken.EmblemSource, null));
            };
            emblems.Children.Add(choice);
        }
        var frame = new Controls.Bevel { Padding = new Thickness(3), Child = new ScrollViewer { MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = emblems } };
        frame.SetResourceReference(Controls.Bevel.TopLeftProperty, "hi");
        frame.SetResourceReference(Controls.Bevel.BottomRightProperty, "lo");
        frame.SetResourceReference(Controls.Bevel.BackgroundProperty, "panel");
        popup.Child = frame;
        popup.IsOpen = true;
    }

    /// <summary>
    /// "Picture…": a picture of the user's own for the emblem, kept as a plain .png the game's tools read (see
    /// <see cref="GameReadyPicture"/>); its export will copy it into the mod's folder.
    /// </summary>
    public void ChooseEmblemPicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Divisions.Pane.Emblem.Picture.Title"), Filter = Texts.Get("Divisions.Pane.Emblem.Picture.Filter") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        string? kept = KeepPicture(dialog.FileName);
        if (kept is null)
        {
            _ = MainView.Of(this).Messages.Tell(Texts.Get("Divisions.Pane.Emblem.Picture.NotKept", ("file", dialog.FileName)), DialogIcon.Error);
            return;
        }
        ChangeDetails(change => change.EmblemFile = kept);
    }

    /// <summary>
    /// A copy of a chosen picture, kept with the app's data (<see cref="AppFolders.Pictures"/>) as a plain .png, named
    /// after the open mod and the file; null when it cannot be read as a picture or written.
    /// </summary>
    private string? KeepPicture(string chosen, Func<string, string, bool>? write = null)
    {
        string folder = AppData.Current.Folders?.Pictures ?? AppFolders.TemporaryPictures;
        string name = string.Concat((OpenMod.Name + " - " + Path.GetFileNameWithoutExtension(chosen)).Select(letter => Path.GetInvalidFileNameChars().Contains(letter) ? '_' : letter));
        // a name of its own: two pictures of the same name from different folders replaced each other, changing the
        // emblem of a division that used the first
        string kept = Path.Combine(folder, name + ".png");
        // a picture already moved into a mod's folder keeps its name too
        for (int copy = 2; File.Exists(kept) || ModFolders.FindPicture(kept) is not null; copy++) kept = Path.Combine(folder, name + " (" + copy + ").png");
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return (write ?? GameReadyPicture.Write)(chosen, kept) ? kept : null;
    }

    /// <summary>"+ Add…": the Add Units window, with the division's units; those standing out already dim.</summary>
    public void AddStandoutUnits()
    {
        if (chosenDivision is null) return;
        Division division = chosenDivision;
        List<Unit> ownUnits = [.. DivisionGroups.Entries(division, unitsByDescriptor).Select(entry => entry.Unit)];
        HashSet<Unit> already = [.. ownUnits.Where(unit => division.StandoutUnits.Contains(unit.Descriptor))];
        MainView.Of(this).AddUnits.Open(Texts.Get("Divisions.Standout.Title", ("division", division.Name)), ownUnits, Game, already,
            units => ChangeDetails(change => change.StandoutUnits = [.. division.StandoutUnits, .. units.Select(unit => unit.Descriptor)]), vanilla: filter.VanillaUnits);
    }

    // ---- the costs, from the cost buttons in the type headings ----

    /// <inheritdoc/>
    public void ChangeCost(string factory, int card, int cost) => ChangeCosts(factory, costs => costs[card] = cost);

    /// <inheritdoc/>
    public void RemoveCost(string factory, int card) => ChangeCosts(factory, costs => costs.RemoveAt(card));

    /// <inheritdoc/>
    public void AddCost(string factory) => ChangeCosts(factory, costs => costs.Add(costs.Count > 0 ? costs[^1] : 1));

    /// <summary>
    /// The chosen division's costs with one type's changed by <paramref name="change"/>, saved as its costs. Costs
    /// other divisions share (a WARNO matrix many divisions name) change theirs too: the user is warned first, with how
    /// many share them, and decides.
    /// </summary>
    private void ChangeCosts(string factory, Action<List<int>> change)
    {
        if (chosenDivision is null) return;
        // costs that are not the division's own alone are never changed where the game can't take it (Steel Division 2)
        if (WhyDetailCannotChange(DivisionDetail.Costs) is string why)
        {
            _ = MainView.Of(this).Messages.Tell(why, DialogIcon.Error);
            return;
        }
        if (chosenDivision.CostsSharedWith > 0 && !sharedCostsAllowed)
        {
            _ = ChangeSharedCostsAfterWarning(factory, change, chosenDivision.CostsSharedWith + 1);
            return;
        }
        ChangeCostsNow(factory, change);
    }

    /// <summary>"Don't ask again during this session" was ticked in the warning before changing shared costs: it is not shown again until the app restarts.</summary>
    private bool sharedCostsAllowed;

    /// <summary>
    /// Warns that the costs are shared, by how many divisions, and changes them only when the user says they know what
    /// they are doing. Nothing is refused here: the user decides.
    /// </summary>
    /// <param name="sharing">How many divisions share the costs, the chosen one among them.</param>
    private async Task ChangeSharedCostsAfterWarning(string factory, Action<List<int>> change, int sharing)
    {
        DialogAnswer answer = await MainView.Of(this).Messages.Ask(
            Texts.Get("Divisions.Cost.Shared.Warn", ("count", Texts.Number(sharing))),
            new DialogOptions { Icon = DialogIcon.Warning, Ok = Texts.Get("Weapons.Risky.GoOn"), CheckText = Texts.Get("Weapons.Risky.HideForSession") });
        if (answer.Choice != DialogChoice.Ok) return;
        if (answer.IsChecked) sharedCostsAllowed = true;
        ChangeCostsNow(factory, change);
    }

    /// <summary>The chosen division's costs with one type's changed, saved, after any warning.</summary>
    private void ChangeCostsNow(string factory, Action<List<int>> change)
    {
        if (chosenDivision is null) return;
        // a row the mod's spare tab gives the division becomes the division's own row for the tab
        if (ChangeTabRow(factory, change)) return;
        Dictionary<string, List<int>> costs = chosenDivision.Costs.ToDictionary(cost => cost.Key, cost => cost.Value.ToList());
        if (!costs.TryGetValue(factory, out List<int>? list)) costs[factory] = list = [];
        change(list);
        // only this type's heading is drawn again when the mod is saved, not the whole tab
        costsChangedOf = factory;
        // a refused change saves nothing, so nothing clears it: the next save of the mod must draw the whole tab
        if (!ChangeDetails(each => each.Costs = costs)) costsChangedOf = null;
    }

    /// <summary>The type whose costs were just changed, while the change is saved; null otherwise.</summary>
    private string? costsChangedOf;

    /// <inheritdoc/>
    void IDivisionEditing.AddUnits(string factory) => AddUnitsToDivision(factory);

    /// <inheritdoc/>
    public bool CanShowDivisionInEditor => CanShowInEditor(UnitFiles.Divisions);

    /// <inheritdoc/>
    public void ShowDivisionInEditor()
    {
        if (chosenDivision is not null) ShowInEditor(chosenDivision.Descriptor, UnitFiles.Divisions);
    }
}
