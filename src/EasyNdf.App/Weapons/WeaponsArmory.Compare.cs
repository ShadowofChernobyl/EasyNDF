using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// The Weapons sub-tab's Compare, as the Units sub-tab's: a card a weapon (<see cref="WeaponCompareCard"/>), the
/// pinned weapon first and the others measured from it. Weapons are added from their menu (a right-click) or the
/// Weapon pane's Compare button, and kept by descriptor, so they stay when the weapons are read again.
/// </summary>
public partial class WeaponsArmory
{
    /// <summary>The weapons on Compare, by descriptor, in the order they were added.</summary>
    private readonly List<string> compared = [];

    /// <summary>The weapon the others on Compare are measured from: the first added, until another is pinned.</summary>
    private string? pinned;

    /// <summary>Adds a weapon to Compare, after those there, and shows Compare.</summary>
    private void Compare(Weapon weapon)
    {
        if (!compared.Contains(weapon.Descriptor)) compared.Add(weapon.Descriptor);
        ShowView(WeaponView.Compare);
    }

    /// <summary>Adds the weapons selected to Compare, after those there, and shows Compare.</summary>
    private void CompareAll(IEnumerable<Weapon> weapons)
    {
        compared.AddRange(weapons.Select(weapon => weapon.Descriptor).Where(descriptor => !compared.Contains(descriptor)).ToList());
        ShowView(WeaponView.Compare);
    }

    private void RemoveFromCompare(Weapon weapon)
    {
        compared.Remove(weapon.Descriptor);
        ShowAll();
    }

    /// <summary>"Pin for Comparison": the others on Compare are measured from this weapon, which goes first.</summary>
    private void Pin(Weapon weapon)
    {
        pinned = weapon.Descriptor;
        ShowAll();
    }

    /// <summary>
    /// Compare: a card a weapon, the pinned weapon first and the others in the order they were added. A weapon no
    /// longer read (a copy taken out of the mod) is left out.
    /// </summary>
    private void ShowCompare()
    {
        CompareList.Children.Clear();
        compared.RemoveAll(descriptor => !AllWeapons.Any(weapon => weapon.Descriptor == descriptor));
        List<Weapon> weapons = [.. compared.Select(descriptor => AllWeapons.First(weapon => weapon.Descriptor == descriptor))];
        if (pinned is null || !compared.Contains(pinned)) pinned = compared.FirstOrDefault();
        Weapon? pinnedWeapon = weapons.FirstOrDefault(weapon => weapon.Descriptor == pinned);
        if (pinnedWeapon is null)
        {
            var empty = new TextBlock { Text = Texts.Get("Weapons.Compare.Nothing"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 10) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            CompareList.Children.Add(empty);
            return;
        }
        foreach (Weapon weapon in weapons.OrderBy(weapon => weapon.Descriptor == pinned ? 0 : 1))
        {
            Weapon shownWeapon = weapon;
            CompareList.Children.Add(new WeaponCompareCard(weapon, pinnedWeapon, weapons, () => RemoveFromCompare(shownWeapon), at => OpenWeaponMenu(shownWeapon, at))
            {
                Margin = new Thickness(0, 0, 0, 8),
            });
        }
    }

    /// <summary>
    /// "Show 3D Model…" for a weapon: its own model (a missile, a weapon soldiers hold, a bomb or rocket pod); for a gun,
    /// which is part of the model of the unit carrying it, the viewer says no model is available.
    /// </summary>
    private static MenuChoice ShowModelChoice(IWeaponActions tab, Weapon weapon)
    {
        string? why = tab.WhyNoModel(weapon);
        return new MenuChoice(Texts.Get("Units.Model.Menu.Show"), () => tab.ShowModel(weapon), IsEnabled: why is null,
            Tip: why ?? Texts.Get("Units.Model.Menu.ShowWeapon.Tip"));
    }

    /// <summary>Weapon Traits, for this weapon or for the weapons shown, with a line under it; none where traits can't change.</summary>
    private MenuChoice?[] TraitsChoices(IWeaponActions tab, Weapon weapon, FrameworkElement at)
    {
        if (!CanChangeTraits(tab, weapon)) return [];
        List<Weapon> all = [.. shown.Where(tab.CanChangeWeapon)];
        void This() => tab.OpenTraits([weapon], null, at);
        return
        [
            MenuChoice.Submenu(Texts.Get("Weapons.Traits.Title"),
            [
                new MenuChoice(Texts.Get("Weapons.Traits.Menu.This"), This, Tip: Texts.Get("Weapons.Traits.Menu.This.Tip")),
                new MenuChoice(Texts.Get("Weapons.Traits.Menu.Shown"), () => tab.OpenTraits(all, Texts.Count("Weapons.Traits.WeaponsShown", all.Count), at), IsEnabled: view != WeaponView.Compare && all.Count > 0, Tip: Texts.Get("Weapons.Traits.Menu.Shown.Tip")),
            ], This),
            Menus.Line,
        ];
    }

    /// <summary>A weapon's menu, or, for one of several selected, the menu of them all.</summary>
    private void OpenMenu(Weapon weapon, FrameworkElement at)
    {
        if (IsOneOfSeveral(weapon)) OpenWeaponsMenu(SelectedWeapons(), at);
        else OpenWeaponMenu(weapon, at);
    }

    /// <summary>
    /// The menu of several weapons selected (Ctrl+Click, Shift+Click, Ctrl+A), right-clicked on one of them: the traits
    /// of them all, compare them, copy their descriptors.
    /// </summary>
    private void OpenWeaponsMenu(List<Weapon> weapons, FrameworkElement at)
    {
        if (actions is not IWeaponActions tab) return;
        List<Weapon> changeable = [.. weapons.Where(weapon => CanChangeTraits(tab, weapon))];
        MenuChoice?[] traits = changeable.Count == 0 ? []
            : [new MenuChoice(Texts.Get("Weapons.Traits.Open.Tip"), () => tab.OpenTraits(changeable, Texts.Count("Weapons.Menu.Selected", changeable.Count), at)), Menus.Line];
        Menus.Show(at,
        [
            Menus.Heading(Texts.Count("Weapons.Menu.Selected", weapons.Count)),
            .. traits,
            new MenuChoice(Texts.Get("Units.Menu.Compare"), () => CompareAll(weapons), IsEnabled: weapons.Any(weapon => !compared.Contains(weapon.Descriptor))),
            new MenuChoice(Texts.Get("Units.Menu.CopyNames"), () => Pages.UnitsPage.Copy(string.Join(Environment.NewLine, weapons.Select(weapon => weapon.Descriptor)))),
        ]);
    }

    /// <summary>Whether a weapon's traits can be changed here: in a game that has them, one of the source's own weapons or the mod's.</summary>
    private static bool CanChangeTraits(IWeaponActions tab, Weapon weapon) =>
        TraitIcon.Known.Count > 0 && tab.CanChangeWeapon(weapon) && tab.WhyValueCannotChange(weapon, WeaponField.Traits) is null;

    /// <summary>
    /// A weapon's menu, on a right-click on its card or row, or ▾ on Compare: show it in the File Editor, show a missile's
    /// 3D model, list the units using it, make a rule for it, compare it (or pin it, or take it off Compare), copy its
    /// descriptor.
    /// </summary>
    private void OpenWeaponMenu(Weapon weapon, FrameworkElement at)
    {
        if (actions is null) return;
        IWeaponActions tab = actions;
        bool onCompare = view == WeaponView.Compare && compared.Contains(weapon.Descriptor);
        MenuChoice?[] items =
        [
            Menus.Heading(weapon.Name),
            new MenuChoice(Texts.Get("Units.Pane.ShowInEditor"), () => tab.ShowInEditor(weapon), IsEnabled: tab.CanShowInEditor(weapon)),
            ShowModelChoice(tab, weapon),
            new MenuChoice(Texts.Get("Weapons.Menu.ShowUnits"), () => tab.ShowUnitsUsing(weapon), IsEnabled: weapon.Users.Count > 0,
                Key: weapon.Users.Count > 0 ? Texts.Count("Weapons.UnitCount", weapon.Users.Count) : Texts.Get("Weapons.Menu.ShowUnits.None"),
                Tip: weapon.Users.Count > 0 ? "" : Texts.Get("Weapons.Pane.CarriedByNone")),
            new MenuChoice(Texts.Get("Weapons.Menu.NewRule"), () => tab.NewRuleFor(weapon)),
            Menus.Line,
            .. TraitsChoices(tab, weapon, at),
            onCompare && weapon.Descriptor != pinned ? new MenuChoice(Texts.Get("Units.Menu.Pin"), () => Pin(weapon)) : null,
            onCompare ? new MenuChoice(Texts.Get("Weapons.Menu.RemoveFromCompare"), () => RemoveFromCompare(weapon))
                : new MenuChoice(Texts.Get("Units.Menu.Compare"), () => Compare(weapon), IsEnabled: !compared.Contains(weapon.Descriptor)),
            new MenuChoice(Texts.Get("Units.Menu.CopyName"), () => Pages.UnitsPage.Copy(weapon.Descriptor), Key: weapon.Descriptor),
            tab.IsCopy(weapon) ? new MenuChoice(Texts.Get("Weapons.Menu.Delete"), () => _ = tab.DeleteWeapon(weapon), Key: "Delete") : null,
        ];
        if (at is Button) Menus.ShowBelow(at, items);
        else Menus.Show(at, items);
    }
}
