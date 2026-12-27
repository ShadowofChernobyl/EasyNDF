using EasyNdf.App.Mods;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Files;

/// <summary>How what stops an export names the things it is about: as the Armory does, by their descriptors.</summary>
public static class StopNames
{
    private const string Unit = "Descriptor_Unit_", Loadout = "WeaponDescriptor_", Weapons = "Ammo_", DivisionStart = "Descriptor_Deck_Division_", RuleEnd = "_Rule";

    /// <summary>The kinds of things named, each counted in its own word.</summary>
    public enum Kind { Other, Unit, Loadout, Weapon, Division }

    /// <summary>What a descriptor is of. A division's list of units (its DivisionRule) stands for the division.</summary>
    public static Kind KindOf(string descriptor) =>
        descriptor.StartsWith(DivisionStart, StringComparison.Ordinal) ? Kind.Division
        : descriptor.StartsWith(Unit, StringComparison.Ordinal) ? Kind.Unit
        : descriptor.StartsWith(Loadout, StringComparison.Ordinal) ? Kind.Loadout
        : descriptor.StartsWith(Weapons, StringComparison.Ordinal) ? Kind.Weapon : Kind.Other;

    /// <summary>A unit's, weapon's or division's name ("M1A1 ABRAMS"), a loadout's by its unit's; anything else by its own.</summary>
    public static string Of(string descriptor)
    {
        switch (KindOf(descriptor))
        {
            case Kind.Division:
                string division = descriptor.EndsWith(RuleEnd, StringComparison.Ordinal) ? descriptor[..^RuleEnd.Length] : descriptor;
                return UndoHistory.DivisionNames?.Invoke(division) ?? UnitReader.DivisionNameFromDescriptor(division);
            case Kind.Unit:
                return UnitNamed(descriptor) ?? FromDescriptor(descriptor);
            case Kind.Loadout:
                // one the Armory made for a game unit has the mod's prefix, which that unit has not
                string own = Unit + descriptor[Loadout.Length..], games = own.Replace("EZ_", "", StringComparison.Ordinal);
                return UnitNamed(own) ?? UnitNamed(games) ?? FromDescriptor(games);
            case Kind.Weapon:
                return UndoHistory.WeaponNames?.Invoke(descriptor) ?? Weapon.NameOf(descriptor);
            default:
                return descriptor;
        }
    }

    private static string? UnitNamed(string descriptor) => UndoHistory.UnitNames?.Invoke(descriptor);

    private static string FromDescriptor(string unit) => UnitReader.NameFromDescriptor(unit, unit[(unit.LastIndexOf('_') + 1)..]);

    /// <summary>An ability's name: a mod's own by its title, the game's by the last of its descriptor ("Capacite_Choc" is Choc).</summary>
    public static string Ability(string descriptor)
    {
        string name = descriptor.StartsWith(SpecialtyAbilities.Prefix, StringComparison.Ordinal) ? descriptor[SpecialtyAbilities.Prefix.Length..] : descriptor;
        return ModStack.Running.SelectMany(mod => mod.Abilities).FirstOrDefault(ability => ability.AbilityName == name) is { } own && own.Title.Trim() != "" ? own.Title.Trim() : name.Replace('_', ' ');
    }

    /// <summary>So many things of one kind: "214 units".</summary>
    public static string Several(Kind kind, int count) => Texts.CountWide(kind switch
    {
        Kind.Unit => "Units.AddUnits.Count",
        Kind.Loadout => "Files.Run.Stop.Loadouts",
        Kind.Weapon => "Weapons.Shown",
        Kind.Division => "Units.Nation.Delete.Divisions",
        _ => "Files.Details.Descriptors.Count",
    }, count);
}
