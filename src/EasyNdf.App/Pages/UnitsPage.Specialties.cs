using System.Windows;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.App.Weapons;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// The units' specialties: the Specialties pop-up (<see cref="SpecialtiesPopup"/>), opened from the Unit pane's
/// Specialties… button and a unit card's menu, for the unit or for the units shown. Each unit's whole list is kept in
/// the open mod (<see cref="UnitValues.Specialties"/>), as its other values are; a list set back to the unit's own lets
/// go of the change. WARNO only: Steel Division 2's units have no specialties.
/// </summary>
public partial class UnitsPage
{
    /// <inheritdoc/>
    public IReadOnlyList<UnitSpecialty> Specialties => loaded?.Catalog.Specialties ?? [];

    /// <inheritdoc/>
    public bool CanChangeSpecialties(Unit unit) =>
        Specialties.Count > 0 && CanChangeUnit(unit) && WhyValueCannotChange(unit, UnitField.Specialties) is null;

    /// <inheritdoc/>
    public void OpenSpecialties(Unit unit, FrameworkElement at) => OpenSpecialties([unit], unit.Name, at);

    /// <summary>A unit's card or table row inside the element a menu was opened on (the list); the element itself when there is none.</summary>
    private static FrameworkElement PlaceOf(Unit unit, FrameworkElement at) =>
        (FrameworkElement?)WeaponsArmory.VisualsIn<UnitTile>(at).FirstOrDefault(tile => ReferenceEquals(tile.Unit, unit))
        ?? WeaponsArmory.VisualsIn<UnitTableRowView>(at).FirstOrDefault(row => ReferenceEquals(row.Unit, unit))
        ?? at;

    /// <summary>"Specialties…" and "Specialties for the Units Shown…" for a unit's menu; none where specialties cannot change.</summary>
    private MenuChoice?[] SpecialtiesChoices(Unit unit, FrameworkElement at)
    {
        if (Specialties.Count == 0) return [];
        List<Unit> changeable = [.. shown.Where(CanChangeSpecialties)];
        return
        [
            CanChangeSpecialties(unit) ? new MenuChoice(Texts.Get("Units.Specialties.Menu"), () => OpenSpecialties(unit, PlaceOf(unit, at)), Tip: Texts.Get("Units.Specialties.Menu.Tip")) : null,
            new MenuChoice(Texts.Get("Units.Specialties.MenuShown"), () => OpenSpecialties(changeable, Texts.Count("Units.Specialties.UnitsShown", changeable.Count), PlaceOf(unit, at)),
                IsEnabled: view != UnitView.Compare && changeable.Count > 0, Tip: Texts.Get("Units.Specialties.MenuShown.Tip")),
        ];
    }

    /// <summary>
    /// Opens the pop-up on some units, beside the unit clicked's card (or table row) when the menu came from the list;
    /// Done gives and takes the specialties clicked, in the open mod, with one Undo.
    /// </summary>
    private void OpenSpecialties(IReadOnlyList<Unit> units, string what, FrameworkElement at)
    {
        if (units.Count == 0 || RefusedBeforeOpening()) return;
        SpecialtiesPopup.Open(at, units, what + " · " + OpenMod.Name, Specialties, SpecialtySource, (given, taken) => ChangeSpecialties(units, given, taken));
    }

    /// <summary>Where a specialty is from: "Game" for the source's own, else the mods whose rules describe it.</summary>
    private string SpecialtySource(string name)
    {
        if (gameUnits?.Catalog.Specialties.Any(specialty => specialty.Name == name) != false) return Texts.Get("Units.Specialties.Game");
        IReadOnlyList<string> mods = unitsByRules?.SpecialtyMods ?? [];
        return mods.Count == 0 ? Texts.Get("Units.Specialties.Game") : string.Join(", ", mods);
    }

    /// <summary>
    /// Gives some specialties to units and takes others from them, in the open mod. Each unit keeps its own specialties'
    /// order; those given come after them, in the game's order. A unit given its own list back lets go of the change.
    /// </summary>
    private bool ChangeSpecialties(IReadOnlyList<Unit> units, IReadOnlyList<string> given, IReadOnlyList<string> taken)
    {
        var changes = new List<(Unit Unit, List<string> Specialties, IReadOnlyList<string>? Before)>();
        foreach (Unit unit in units)
        {
            List<string> specialties = [.. unit.Specialties.Where(name => !taken.Contains(name)), .. given.Where(name => !unit.Specialties.Contains(name))];
            if (specialties.SequenceEqual(unit.Specialties, StringComparer.Ordinal)) continue;
            changes.Add((unit, specialties, UnitBeforeChanges(unit)?.Specialties));
        }
        if (changes.Count == 0) return false;
        return ChangeDivisions(mod =>
        {
            foreach ((Unit unit, List<string> specialties, IReadOnlyList<string>? before) in changes)
            {
                IReadOnlyList<string>? kept = before is not null && specialties.SequenceEqual(before, StringComparer.Ordinal) ? null : specialties;
                if (mod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor) is ModUnit added)
                {
                    added.Specialties = kept;
                    continue;
                }
                UnitEdit.For(mod, unit.Descriptor).Specialties = kept;
                UnitEdit.LetGoOfIfEmpty(mod, unit.Descriptor);
            }
        });
    }
}
