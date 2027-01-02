using System.Windows;
using EasyNdf.Data.Game;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>What the Weapons sub-tab's parts can do with a weapon; the Armory tab does it.</summary>
public interface IWeaponActions
{
    /// <summary>
    /// What the sub-tab's heading says after its title of where changes are saved: " · changes saved in My mod", or,
    /// while the open mod is for another game than the source's, that they are not saved.
    /// </summary>
    string SavedInLine { get; }

    /// <summary>
    /// "+ New Weapon…": a weapon of the open mod's own, a copy of one the user picks (an ammunition has some 60 values,
    /// many of them references, so a new one is never blank), carried by no unit until given; it is then selected.
    /// </summary>
    void NewWeapon();

    /// <summary>Whether a weapon's file is on the Files tab, so it can be shown in the File Editor.</summary>
    bool CanShowInEditor(Weapon weapon);

    /// <summary>Shows a weapon's descriptor in the File Editor.</summary>
    void ShowInEditor(Weapon weapon);

    /// <summary>Makes a new rule for a weapon, on the Rules tab.</summary>
    void NewRuleFor(Weapon weapon);

    /// <summary>Shows a unit, by its descriptor, on the Units sub-tab.</summary>
    void ShowUnit(string descriptor);

    /// <summary>Lists only the units that carry a weapon, on the Units sub-tab.</summary>
    void ShowUnitsUsing(Weapon weapon);

    /// <summary>Why the 3D viewer cannot open for a weapon (a game whose models cannot be read); null when it can.</summary>
    string? WhyNoModel(Weapon weapon);

    /// <summary>Opens a weapon's own 3D model in the model viewer, which says so when it has none.</summary>
    void ShowModel(Weapon weapon);

    /// <summary>The game of the weapons shown, whose own properties the Weapon pane names and changes.</summary>
    GameTitle Game { get; }

    /// <summary>Whether a weapon's values can be changed in the Weapon pane: one of the source's own, or a copy of the open mod's.</summary>
    bool CanChangeWeapon(Weapon weapon);

    /// <summary>
    /// Why one of a weapon's values cannot be changed though the weapon can (its game's ammunition has no such value,
    /// or its kind of damage has no level); null when it can.
    /// </summary>
    string? WhyValueCannotChange(Weapon weapon, string field);

    /// <summary>
    /// Why weapons cannot be added to the open mod here (new weapons, and copies for some units): the Armory does not
    /// add weapons for its game yet; null when they can.
    /// </summary>
    string? WhyWeaponsCannotBeAdded { get; }

    /// <summary>Whether a weapon is a copy the open mod adds, which can be renamed.</summary>
    bool IsCopy(Weapon weapon);

    /// <summary>
    /// Changes a value of a weapon (<see cref="WeaponField"/>), as typed, or a switch or choice (<see cref="WeaponChoice"/>),
    /// as the file writes it; for a copy of the mod's, its name too.
    /// Returns false when the change was refused (a file it needs is not on the Files tab, say).
    /// </summary>
    bool ChangeWeapon(Weapon weapon, string field, string typed);

    /// <summary>
    /// The values a switch or choice of a weapon can be given (<see cref="WeaponChoice.Offered"/>), as the file writes
    /// them: on and off, or each value the game's weapons have.
    /// </summary>
    IReadOnlyList<string> ChoicesFor(Weapon weapon, string field);

    /// <summary>Whether the Weapon pane shows a value at all for the game's weapons (<see cref="WeaponFileValues.IsShownIn"/>).</summary>
    bool ShowsValue(string field);

    /// <summary>Every weapon picture the game lists: its file, by texture name, for the Weapon pane's ✎.</summary>
    IReadOnlyDictionary<string, string> WeaponPictures { get; }

    /// <summary>
    /// Gives a weapon another weapon's picture, by texture name, or its own again with null. Returns false when the
    /// change was refused.
    /// </summary>
    bool ChangePicture(Weapon weapon, string? texture);

    /// <summary>Whether the open mod gives a weapon another picture.</summary>
    bool HasOtherPicture(Weapon weapon);

    /// <summary>Opens Weapon Traits for some weapons: those among them whose traits can change.</summary>
    /// <param name="weapons">The weapons: one, or those shown.</param>
    /// <param name="what">What the pop-up says it is for ("212 weapons shown"); null for the weapon's name.</param>
    /// <param name="at">What was clicked.</param>
    void OpenTraits(IReadOnlyList<Weapon> weapons, string? what, FrameworkElement at);

    /// <summary>The levels each kind of damage has, from the game's DamageResistance.ndf; null when not known.</summary>
    IReadOnlyDictionary<string, int>? DamageLevels { get; }

    /// <summary>Makes a copy of a weapon, named <paramref name="name"/>, carried by the units with the loadouts given in place of the weapon.</summary>
    void CopyWeapon(Weapon weapon, string name, IReadOnlyList<string> loadouts);

    /// <summary>The copies the open mod has made of a weapon, which units carrying it can be given.</summary>
    IReadOnlyList<Weapon> CopiesOf(Weapon weapon);

    /// <summary>For a copy of the open mod's, the weapon it was copied from; null for any other weapon.</summary>
    Weapon? OriginalOf(Weapon weapon);

    /// <summary>
    /// Gives the units with the loadouts given <paramref name="to"/> in place of <paramref name="from"/>: one of the
    /// mod's copies of it, or, for a copy, the weapon it was copied from again.
    /// </summary>
    void GiveCopy(Weapon to, Weapon from, IReadOnlyList<string> loadouts);

    /// <summary>
    /// The Delete key on a weapon, once the user says so: a copy of the open mod's is deleted (the units given it carry
    /// its original again); its changes to one of the game's weapons are taken back. The game's own weapons are never
    /// deleted, which a message says.
    /// </summary>
    Task DeleteWeapon(Weapon weapon);

    /// <summary>
    /// The Delete key on the weapons selected, once the user says so, as <see cref="DeleteWeapon"/> for each: the mod's
    /// copies are deleted, its changes to the game's weapons taken back, and the game's own stay.
    /// </summary>
    Task DeleteWeapons(IReadOnlyList<Weapon> weapons);
}
