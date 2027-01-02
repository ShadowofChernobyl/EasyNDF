using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Weapons;

/// <summary>How a weapon's value breaks a limit.</summary>
public enum WeaponLimit
{
    /// <summary>It must be less than another value, or than a number.</summary>
    Below,

    /// <summary>It must be another value or less.</summary>
    AtMost,

    /// <summary>It must be a number or more.</summary>
    AtLeast,

    /// <summary>It must be above 0.</summary>
    AboveZero,

    /// <summary>It must be from 0 to a number.</summary>
    Between,

    /// <summary>It must be a multiple of a number.</summary>
    Step,

    /// <summary>With another value as it is, it must be above 0.</summary>
    AboveZeroWith,

    /// <summary>With another value as it is, it must be 0.</summary>
    ZeroWith,

    /// <summary>With another value as it is, it must be off or none.</summary>
    OffWith,

    /// <summary>With another value as it is, it must be on.</summary>
    OnWith,

    /// <summary>With another value as it is, one must be chosen (it is none).</summary>
    ChosenWith,
}

/// <summary>A value of a weapon WARNO does not take.</summary>
/// <param name="Weapon">The weapon: "Ammo_Canon_AP_120mm".</param>
/// <param name="Property">The value's property.</param>
/// <param name="Value">The value, as written.</param>
/// <param name="Limit">What it breaks.</param>
/// <param name="Other">The other property it goes by; null when it is a number alone.</param>
/// <param name="OtherValue">The other property's value, or the number.</param>
public sealed record BrokenWeaponLimit(string Weapon, string Property, string Value, WeaponLimit Limit, string? Other, string OtherValue);

/// <summary>A value of a unit that must be above 0 and is not.</summary>
public sealed record UnitAtZero(string Unit, string Property);

/// <summary>
/// The limits WARNO holds a weapon's values to, each of which stops mod generation at its first break, one a run: some
/// between two values (a reload of at least 5 s and at most 3 s), some between a value and a switch (Fire Position on
/// with no salvos for it). Every weapon of the game keeps them all.
/// </summary>
public static partial class WeaponLimits
{
    /// <summary>The widest spread angle, in radians (45°).</summary>
    public const double WidestSpread = 0.785398;

    /// <summary>The widest spread angle Steel Division 2 takes, in radians.</summary>
    public const double WidestSteelDivisionSpread = 0.2;

    /// <summary>What the time between two shots is a multiple of, in seconds.</summary>
    public const double ShotStep = 0.1;

    /// <summary>The shortest reload, in seconds.</summary>
    public const double ShortestReload = 0.1;

    /// <summary>The supply one shot takes (a salvo's by its shots), at the least and at the most.</summary>
    public const double LeastSupplyAShot = 0.001, MostSupplyAShot = 1000;

    /// <summary>What a splash radius must be less than.</summary>
    public const double WidestSplash = 2921.99;

    /// <summary>Whether a weapon's number must be above 0: the shots shown per salvo, and an artillery shell's spread at its longest range.</summary>
    public static bool NeverZero(string property, string kind) => property == "AffichageMunitionParSalve" || (property == "DispersionAtMaxRangeGRU" && kind == "Artillerie");

    /// <summary>The unit numbers that must be above 0.</summary>
    public static IReadOnlyList<string> NeverZeroInUnits { get; } = ["UnitConcealmentBonus", "SupplyCapacity"];

    /// <summary>Each minimum range with the range it must be less than, by their properties.</summary>
    public static IReadOnlyList<(string Minimum, string Maximum)> Ranges { get; } =
    [
        ("MinimumRangeGRU", "MaximumRangeGRU"), ("MinimumRangeHelicopterGRU", "MaximumRangeHelicopterGRU"),
        ("MinimumRangeAirplaneGRU", "MaximumRangeAirplaneGRU"), ("MinimumRangeProjectileGRU", "MaximumRangeProjectileGRU"),
    ];

    /// <summary>Whether a time between shots is one the game takes.</summary>
    public static bool IsStep(double seconds) => new NumberLimits { Step = ShotStep }.Allow(seconds);

    /// <summary>The kinds of projectile that fly in an arc, those with a speed of their own (an arc's too), and those with none.</summary>
    internal static readonly HashSet<string> Arcing = ["Artillerie", "Grenade"], WithSpeed = ["Obus", "Artillerie", "Grenade"], WithoutSpeed = ["Bombe", "Fake"];

    /// <summary>A kind of projectile without its enumeration: "EProjectileType/Obus" is "Obus".</summary>
    internal static string KindOf(string written) => written[(written.LastIndexOf('/') + 1)..];

    /// <summary>
    /// Whether a weapon's switches and choices can't go together, as <see cref="Find"/> has it: bombs always fall, a guided missile
    /// has a missile and damage that never falls with range, and reflex fire that is off can't be held back.
    /// </summary>
    internal static bool CannotGoTogether(Weapon weapon)
    {
        string kind = KindOf(weapon.FileValue("ProjectileType") ?? "");
        return (kind == "Bombe" && weapon.FileValue("TirIndirect") == WeaponChoice.Off)
            || (kind == "GuidedMissile" && (weapon.FileValue("DamageTypeEvolutionOverRangeDescriptor") is not (null or "nil") || weapon.FileValue("MissileDescriptor") is null or "nil"))
            || (weapon.FileValue(WeaponChoice.NoReflexOnPriority) == WeaponChoice.On && weapon.FileValue("TirReflexe") == WeaponChoice.Off);
    }

    /// <summary>The broken limits of the weapons of an ammunition file's text, in its order.</summary>
    public static List<BrokenWeaponLimit> Find(string ammunitionText)
    {
        var found = new List<BrokenWeaponLimit>();
        var missilesWithSpeed = new List<BrokenWeaponLimit>();
        int missiles = 0;
        foreach ((string weapon, string body) in GenerationChecks.Declarations(ammunitionText, "TAmmunitionDescriptor"))
        {
            // Tuned for speed: the weapon's lines are read once into a table
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match line in ValueLine().Matches(body)) values.TryAdd(line.Groups[1].Value, line.Groups[2].Value);
            string Text(string name) => values.GetValueOrDefault(name) ?? "";
            double? Number(string name) => double.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;
            void Broken(string name, WeaponLimit limit, string? other, string? value = null) =>
                found.Add(new BrokenWeaponLimit(weapon, name, Text(name), limit, other, value ?? Text(other!)));

            foreach ((string minimum, string maximum) in Ranges)
                if (Number(maximum) is double most and > 0 && Number(minimum) is double least && least >= most) Broken(minimum, WeaponLimit.Below, maximum);
            if (Number("TimeBetweenTwoSalvos_Min") is double atLeast && Number("TimeBetweenTwoSalvos_Max") is double atMost && atLeast > atMost)
                Broken("TimeBetweenTwoSalvos_Min", WeaponLimit.AtMost, "TimeBetweenTwoSalvos_Max");
            if (Number(WeaponFileValues.SimultaneousShots) is double atOnce && Number("ShotsCountPerSalvo") is double salvo && atOnce > salvo)
                Broken(WeaponFileValues.SimultaneousShots, WeaponLimit.AtMost, "ShotsCountPerSalvo");
            if (Number("AngleDispersion") is < 0 or > WidestSpread) Broken("AngleDispersion", WeaponLimit.Between, null, WidestSpread.ToString(CultureInfo.InvariantCulture));
            if (Number("CorrectedShotDispersionMultiplier") is >= 1) Broken("CorrectedShotDispersionMultiplier", WeaponLimit.Below, null, "1");
            if (Number("TimeBetweenTwoShots") is double between && !IsStep(between)) Broken("TimeBetweenTwoShots", WeaponLimit.Step, null, ShotStep.ToString(CultureInfo.InvariantCulture));
            static string Written(double number) => number.ToString("0.######", CultureInfo.InvariantCulture);
            if (Number("TimeBetweenTwoSalvos") is double reload)
            {
                if (reload < ShortestReload) Broken("TimeBetweenTwoSalvos", WeaponLimit.AtLeast, null, Written(ShortestReload));
                else if (Number("TimeBetweenTwoShots") > reload) Broken("TimeBetweenTwoShots", WeaponLimit.AtMost, "TimeBetweenTwoSalvos");
            }
            if (Number("SupplyCost") is double supply && Number("ShotsCountPerSalvo") is double shots and > 0)
            {
                if (supply / shots < LeastSupplyAShot) Broken("SupplyCost", WeaponLimit.AtLeast, null, Written(LeastSupplyAShot * shots));
                else if (supply / shots > MostSupplyAShot) Broken("SupplyCost", WeaponLimit.AtMost, null, Written(MostSupplyAShot * shots));
            }
            if (Number("RadiusSplashPhysicalDamagesGRU") >= WidestSplash) Broken("RadiusSplashPhysicalDamagesGRU", WeaponLimit.Below, null, Written(WidestSplash));
            string kind = KindOf(Text("ProjectileType"));
            foreach (string name in new[] { "AffichageMunitionParSalve", "DispersionAtMaxRangeGRU" })
                if (Number(name) is <= 0 && NeverZero(name, kind)) Broken(name, WeaponLimit.AboveZero, null, "0");
            if (Text("CanShootOnPosition") is "True" or "False")
            {
                bool onPosition = Text("CanShootOnPosition") == "True", hasSalvos = Number("NbSalvosShootOnPosition") is > 0;
                if (onPosition != hasSalvos) Broken("NbSalvosShootOnPosition", onPosition ? WeaponLimit.AboveZeroWith : WeaponLimit.ZeroWith, "CanShootOnPosition");
            }
            if (Text("ReflexShotDisabledIfPriorityTarget") == "True" && Text("TirReflexe") == "False") Broken("ReflexShotDisabledIfPriorityTarget", WeaponLimit.OffWith, "TirReflexe");
            if (kind == "") continue;
            bool arcs = Number(WeaponFileValues.Arc) is > 0;
            if (arcs != Arcing.Contains(kind)) Broken(WeaponFileValues.Arc, arcs ? WeaponLimit.ZeroWith : WeaponLimit.AboveZeroWith, "ProjectileType");
            bool moves = Number("ProjectileSpeedGRU") is > 0;
            if (!moves && WithSpeed.Contains(kind)) Broken("ProjectileSpeedGRU", WeaponLimit.AboveZeroWith, "ProjectileType");
            if (moves && WithoutSpeed.Contains(kind)) Broken("ProjectileSpeedGRU", WeaponLimit.ZeroWith, "ProjectileType");
            if (kind == "GuidedMissile")
            {
                missiles++;
                if (moves) missilesWithSpeed.Add(new BrokenWeaponLimit(weapon, "ProjectileSpeedGRU", Text("ProjectileSpeedGRU"), WeaponLimit.ZeroWith, "ProjectileType", Text("ProjectileType")));
            }
            if (kind == "GuidedMissile" && Text("MissileDescriptor") is ("" or "nil")) Broken("MissileDescriptor", WeaponLimit.ChosenWith, "ProjectileType");
            // the spread of a corrected fire is only an artillery shell's
            if (kind != "Artillerie" && Number("CorrectedShotDispersionMultiplier") is > 0) Broken("CorrectedShotDispersionMultiplier", WeaponLimit.ZeroWith, "ProjectileType");
            // bombs always fall
            if (kind == "Bombe" && Text("TirIndirect") == "False") Broken("TirIndirect", WeaponLimit.OnWith, "ProjectileType");
            if (kind == "GuidedMissile" && Text("DamageTypeEvolutionOverRangeDescriptor") is not ("" or "nil")) Broken("DamageTypeEvolutionOverRangeDescriptor", WeaponLimit.OffWith, "ProjectileType");
        }
        // a guided missile's speed is the missile's own (MissileDescriptors.ndf); in the files of an older WARNO every
        // weapon with one still has it, and may
        if (missilesWithSpeed.Count < 20 || missilesWithSpeed.Count * 2 < missiles) found.AddRange(missilesWithSpeed);
        return found;
    }

    /// <summary>Steel Division 2's names for the ranges of <see cref="Ranges"/>, in their order.</summary>
    private static readonly (string Minimum, string Maximum)[] SteelDivisionRanges =
        [("PorteeMinimale", "PorteeMaximale"), ("PorteeMinimaleHA", "PorteeMaximaleHA"), ("PorteeMinimaleTBA", "PorteeMaximaleTBA"), ("PorteeMinimaleProjectile", "PorteeMaximaleProjectile")];

    /// <summary>
    /// The broken limits of the weapons of a Steel Division 2 ammunition file's text, in its order, by the names the pane knows
    /// the values by. Each of WARNO's (<see cref="Find"/>) was tried on its generator (January 2027): these are the ones it
    /// stops on.
    /// </summary>
    public static List<BrokenWeaponLimit> FindInSteelDivision(string ammunitionText)
    {
        var found = new List<BrokenWeaponLimit>();
        foreach ((string weapon, string body) in GenerationChecks.Declarations(ammunitionText, "TAmmunitionDescriptor"))
        {
            // Tuned for speed: the weapon's lines are read once into a table
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match line in ValueLine().Matches(body)) values.TryAdd(line.Groups[1].Value, Metres().Replace(line.Groups[2].Value, "$1"));
            string Text(string name) => values.GetValueOrDefault(name) ?? "";
            double? Number(string name) => double.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;
            void Broken(string name, string theirs, WeaponLimit limit, string? other, string value) => found.Add(new BrokenWeaponLimit(weapon, name, Text(theirs), limit, other, value));

            foreach (((string minimum, string maximum), (string theirMinimum, string theirMaximum)) in Ranges.Zip(SteelDivisionRanges))
                if (Number(theirMaximum) is double most and > 0 && Number(theirMinimum) >= most) Broken(minimum, theirMinimum, WeaponLimit.Below, maximum, Text(theirMaximum));
            if (Number("AngleDispersion") is < 0 or > WidestSteelDivisionSpread)
                Broken("AngleDispersion", "AngleDispersion", WeaponLimit.Between, null, WidestSteelDivisionSpread.ToString(CultureInfo.InvariantCulture));
            double? shortest = Number("TempsEntreDeuxSalves_Min");
            if (shortest > Number("TempsEntreDeuxSalves_Max")) Broken("TimeBetweenTwoSalvos_Min", "TempsEntreDeuxSalves_Min", WeaponLimit.AtMost, "TimeBetweenTwoSalvos_Max", Text("TempsEntreDeuxSalves_Max"));
            if (Number("TempsEntreDeuxSalves") is <= 0) Broken("TimeBetweenTwoSalvos", "TempsEntreDeuxSalves", WeaponLimit.AboveZero, null, "0");
            else if (Number("TempsEntreDeuxTirs") > Number("TempsEntreDeuxSalves")) Broken("TimeBetweenTwoShots", "TempsEntreDeuxTirs", WeaponLimit.AtMost, "TimeBetweenTwoSalvos", Text("TempsEntreDeuxSalves"));
            // with a range for the reload, its shortest counts too; a weapon with a range for the time between its shots goes by that one
            else if (shortest > 0 && Number("TempsEntreDeuxTirs_Max") is not > 0 && Number("TempsEntreDeuxTirs") > shortest) Broken("TimeBetweenTwoShots", "TempsEntreDeuxTirs", WeaponLimit.AtMost, "TimeBetweenTwoSalvos_Min", Text("TempsEntreDeuxSalves_Min"));
            string kind = KindOf(Text("ProjectileType"));
            if (kind == "Artillerie" && Number("DispersionAtMaxRange") is <= 0) Broken("DispersionAtMaxRangeGRU", "DispersionAtMaxRange", WeaponLimit.AboveZero, null, "0");
            if (kind == "GuidedMissile" && Text("MissileDescriptor") is "" or "nil") Broken("MissileDescriptor", "MissileDescriptor", WeaponLimit.ChosenWith, "ProjectileType", Text("ProjectileType"));
        }
        return found;
    }

    // a distance of Steel Division 2's, "((8000) * Metre)"
    [GeneratedRegex(@"^\(\s*\(\s*(-?[0-9.]+)\s*\)\s*\*\s*Metre\s*\)$")]
    private static partial Regex Metres();

    /// <summary>The numbers of a missiles file that must be above 0 and are not: each missile with its speed or acceleration, by the names the weapon's values go by.</summary>
    public static List<BrokenWeaponLimit> FindInMissiles(string missilesText)
    {
        var found = new List<BrokenWeaponLimit>();
        foreach ((string missile, string body) in GenerationChecks.Declarations(missilesText, "TEntityDescriptor"))
            foreach (Match line in MissileLine().Matches(body))
                if (double.TryParse(line.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && number <= 0)
                    found.Add(new BrokenWeaponLimit(missile, line.Groups[1].Value == "MaxSpeedGRU" ? MissileSpeeds.Speed : MissileSpeeds.Acceleration, line.Groups[2].Value, WeaponLimit.AboveZero, null, "0"));
        return found;
    }

    /// <summary>The units of a units file with a number that must be above 0 (<see cref="NeverZeroInUnits"/>) and is not.</summary>
    public static List<UnitAtZero> FindUnitsAtZero(string unitsText)
    {
        var found = new List<UnitAtZero>();
        // Tuned for speed: most files have none, so the units are only gone through when one line has it
        if (!ZeroLine().IsMatch(unitsText)) return found;
        foreach ((string unit, string body) in GenerationChecks.Declarations(unitsText, "TEntityDescriptor"))
            foreach (Match line in ZeroLine().Matches(body)) found.Add(new UnitAtZero(unit, line.Groups[1].Value));
        return found;
    }

    [GeneratedRegex(@"^[ \t]*(MaxSpeedGRU|MaxAccelerationGRU)[ \t]*=[ \t]*(-?[0-9.]+)", RegexOptions.Multiline)]
    private static partial Regex MissileLine();

    [GeneratedRegex(@"^[ \t]*(UnitConcealmentBonus|SupplyCapacity)[ \t]*=[ \t]*-?(?:0+(?:\.0*)?|\.0+)(?![0-9.])", RegexOptions.Multiline)]
    private static partial Regex ZeroLine();

    // a property's line in a weapon: "    AngleDispersion = 0.0", its comment (// or /* */, as a mod may leave one) left out
    [GeneratedRegex(@"^[ \t]*(\w+)[ \t]*=[ \t]*([^\s/][^\r\n]*?)[ \t]*(?://.*|/\*.*)?$", RegexOptions.Multiline)]
    private static partial Regex ValueLine();
}
