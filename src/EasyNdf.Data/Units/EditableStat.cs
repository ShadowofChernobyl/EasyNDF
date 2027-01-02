using System.Globalization;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Units;

/// <summary>
/// A stat the Armory lets the user change (in the New Unit window, and in the Unit pane), and what it takes: a number
/// of 0 or more (or within <see cref="Range"/>), whole where the game writes it as one, and for an armour side a level
/// its armour family allows.
/// </summary>
/// <param name="Field">Its field (<see cref="UnitField"/>).</param>
/// <param name="Read">Reads it from a unit; null when the unit has none.</param>
/// <param name="IsWhole">Whether the game writes it as a whole number.</param>
/// <param name="Family">For an armour side, its armour family among a unit's; null for other stats.</param>
/// <param name="WholeInGames">The games that write it as a whole number though others do not, such as Steel Division 2's OpticalStrength.</param>
/// <param name="Range">The lowest and highest value it takes, for a stat that can be below 0 (ECM); null for 0 or more.</param>
/// <param name="IsPercent">Whether it is shown and typed as a percentage (-30 or -30% for the game's -0.3), as ECM is.</param>
public sealed record EditableStat(string Field, Func<Unit, double?> Read, bool IsWhole, Func<UnitArmorFamilies, string?>? Family = null,
    IReadOnlyList<GameTitle>? WholeInGames = null, (double Lowest, double Highest)? Range = null, bool IsPercent = false)
{
    /// <summary>Every stat that can be changed, in the order the Unit pane shows them: its overview, then its armour.</summary>
    public static IReadOnlyList<EditableStat> All { get; } =
    [
        new(UnitField.Cost, unit => unit.Cost, IsWhole: true),
        new(UnitField.Strength, unit => unit.Strength, IsWhole: true),
        // a squad's soldiers at full strength: 1 or more, and never changed with the strength
        new(UnitField.Soldiers, unit => unit.Soldiers, IsWhole: true, Range: (1, int.MaxValue)),
        new(UnitField.Speed, unit => unit.Speed, IsWhole: false, WholeInGames: [GameTitle.Warno]),
        new(UnitField.RoadSpeed, unit => unit.RoadSpeed, IsWhole: true),
        new(UnitField.Optics, unit => unit.Optics, IsWhole: false, WholeInGames: [GameTitle.SteelDivision2]),
        new(UnitField.Stealth, unit => unit.Stealth, IsWhole: false),
        new(UnitField.Fuel, unit => unit.Fuel, IsWhole: true),
        // the seconds a full tank lasts: 1 or more
        new(UnitField.Autonomy, unit => unit.Autonomy, IsWhole: true, Range: (1, int.MaxValue)),
        // a supply unit's supply: 0 or more
        new(UnitField.Supply, unit => unit.Supply, IsWhole: true, Range: (0, int.MaxValue)),
        new(UnitField.Vision, unit => unit.Vision, IsWhole: false),
        // how far outside the deployment zones: 0 or more
        new(UnitField.ForwardDeploy, unit => unit.ForwardDeploy, IsWhole: false, Range: (0, int.MaxValue)),
        // a guided missile's chance to hit is multiplied by (1 + ECM): the game's own are from -0.6 to 0
        new(UnitField.Ecm, unit => unit.Ecm, IsWhole: false, Range: (-1, 1), IsPercent: true),
        new(UnitField.FrontArmor, unit => unit.Armor.Front, IsWhole: true, families => families.Front),
        new(UnitField.SideArmor, unit => unit.Armor.Sides, IsWhole: true, families => families.Sides),
        new(UnitField.RearArmor, unit => unit.Armor.Rear, IsWhole: true, families => families.Rear),
        new(UnitField.TopArmor, unit => unit.Armor.Top, IsWhole: true, families => families.Top),
    ];

    /// <summary>The stat of a field; null for a field that cannot be changed.</summary>
    public static EditableStat? Of(string field) => All.FirstOrDefault(stat => stat.Field == field);

    /// <summary>Whether a game writes it as a whole number: always when <see cref="IsWhole"/>, else in the games named.</summary>
    public bool IsWholeIn(GameTitle? game) => IsWhole || (game is not null && WholeInGames?.Contains(game) == true);

    /// <summary>The unit's armour family for this armour side; null for other stats, or when it is not known.</summary>
    public string? FamilyOf(Unit unit) => Family?.Invoke(unit.ArmorFamilies);

    /// <summary>Whether it takes any whole number of 1 or more, with no highest (a squad's soldiers, the seconds of its autonomy).</summary>
    public bool IsOneOrMore => Range is (1, >= int.MaxValue);

    /// <summary>Whether WARNO takes it only above 0.</summary>
    public bool NeverZeroInWarno => Field is UnitField.Supply or UnitField.Stealth;

    /// <summary>
    /// A value typed for the stat of a unit, when the game takes it; null when it does not. Typed as the app writes
    /// numbers in its language, or with a "." for the decimals; a percentage in percent, with or without "%".
    /// </summary>
    /// <param name="text">What was typed.</param>
    /// <param name="unit">The unit it is for, whose armour families count.</param>
    /// <param name="levels">The levels of each armour family, from the game's files; null when not known.</param>
    /// <param name="culture">How the app writes numbers in its language; null for English. Not this computer's own
    /// settings, which can differ: "2,5" typed in English must be refused, not read as 2.5 or 25.</param>
    /// <param name="game">The game the unit is from, for the stats only some games write as whole numbers; null for none of those.</param>
    public double? ValueOf(string text, Unit unit, IReadOnlyDictionary<string, int>? levels, CultureInfo? culture = null, GameTitle? game = null)
    {
        // the minus sign the app shows ("−20%") is taken as well as the keyboard's
        string trimmed = text.Trim().Replace('−', '-');
        if (IsPercent && trimmed.EndsWith('%')) trimmed = trimmed[..^1].TrimEnd();
        if (TypedNumber.Read(trimmed, culture) is not double value) return null;
        if (IsPercent) value = Math.Round(value / 100, 10);
        if (Range is (double lowest, double highest) ? value < lowest || value > highest : value < 0) return null;
        // generation stops on a WARNO unit with no supply to give or no stealth (WeaponLimits.NeverZeroInUnits)
        if (value == 0 && NeverZeroInWarno && game != GameTitle.SteelDivision2) return null;
        if (IsWholeIn(game) && (value != Math.Floor(value) || value > int.MaxValue)) return null;
        // an armour side takes a level its family allows, and none when its kind of armour has no levels
        if (FamilyOf(unit) is string family && (ArmorLevels.HasNone(levels, family) || !ArmorLevels.Allows(levels, family, (int)value))) return null;
        return value;
    }
}
