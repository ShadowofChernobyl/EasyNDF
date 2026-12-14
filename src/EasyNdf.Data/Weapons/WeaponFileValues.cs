using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Rules;
using static EasyNdf.Data.Units.NdfValues;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// The ammunition's values a weapon keeps as its file writes them (<see cref="Weapon.FileValues"/>), for the Weapon
/// pane: those it has no property of its own for. Each is named as a rule's action names it, so the same name reads
/// it and changes it. Most are the ammunition's own properties, which a rule finds by name wherever they are (the
/// hit-roll values are inside its HitRollRuleDescriptor, and their names are found nowhere else in it); the kind of
/// damage and two chances to hit need a path.
/// </summary>
public static class WeaponFileValues
{
    private const string Separator = ActionApplier.PathSeparator;

    /// <summary>The kind of damage, inside its Arme: "DamageFamily_ap" in Arme = TDamageTypeRTTI(Family=DamageFamily_ap Index=32).</summary>
    public const string DamageFamily = "Arme" + Separator + "Family";

    /// <summary>The two chances to hit the game always gives 0: always, and when the target is targeted.</summary>
    public const string AccuracyBase = "BaseHitValueModifiers" + Separator + "EBaseHitValueModifier/Base",
        AccuracyTargeted = "BaseHitValueModifiers" + Separator + "EBaseHitValueModifier/Targeted";

    /// <summary>Whether it must be deployed to fire, which <see cref="Weapon.MustDeploy"/> also says.</summary>
    public const string HasDeploymentTime = "HasDeploymentTime";

    /// <summary>The shots it fires at the same moment, which can be no more than the shots a salvo.</summary>
    public const string SimultaneousShots = "SimultaneousShotsCount";

    /// <summary>The angle it fires its shells at, in radians, which the pane shows in degrees.</summary>
    public const string Arc = "PitchForParabolic";

    /// <summary>The values WARNO v210942 on writes in the mounted weapon (TMountedWeaponDescriptor) rather than the ammunition.</summary>
    private static readonly string[] MountedNames = ["Name", "TypeCategoryName", "Caliber", "WeaponDescriptionToken"];

    /// <summary>The ammunition's own properties kept, found by name.</summary>
    private static readonly string[] OwnNames =
    [
        // damage
        "AllowSuppressDamageWhenNoImpact", "PiercingWeapon", "DamageTypeEvolutionOverRangeDescriptor", "TandemCharge", "IsHarmlessForAllies",
        "FireTriggeringProbability", "FireDescriptor", "SmokeDescriptor", "ForceHitTopArmor", "ForceHitTopArmorOnSuccess",
        "ComputeArmorFromImpactLocation", "IgnoreInflammabilityConditions",
        // range
        "MinimumRangeHelicopterGRU", "MinimumRangeAirplaneGRU", "MaximumRangeProjectileGRU", "MinimumRangeProjectileGRU",
        // accuracy
        "DistanceToTarget", "BaseCriticModifier", "AngleDispersion", "CorrectedShotDispersionMultiplier", "MaxSuccessiveHitCount",
        // rate of fire
        SimultaneousShots, "TimeBetweenTwoShots", "TimeBetweenTwoSalvos_Min", "TimeBetweenTwoSalvos_Max", "AffichageMunitionParSalve", "TimeBetweenTwoFx",
        // use
        "CanShootWhileMoving", HasDeploymentTime, "CanShootOnPosition", "NbSalvosShootOnPosition", "TirIndirect", "TirReflexe",
        "ReflexShotDisabledIfPriorityTarget", "TargetOnlyOneUnitInDistrict",
        // projectile
        "ProjectileType", "ProjectileSpeedGRU", "MaxAccelerationGRU", Arc, "MissileTimeBetweenCorrections", "IsFireAndForget", "Guidance",
        "IsSubAmmunition", "MissileDescriptor", "SalvoShotsSorted", "AffecteParNombre",
        // detection
        "NoiseDissimulationMalus", "ShotsBeforeMaxNoise",
        // display
        "MinMaxCategory", "ShowDamageInUI", "DisplaySalveAccuracy", "FxPower", "ImpactHappening", "WeaponCursorType",
        // where it is in the game's files
        "DescriptorId", "Name", "TypeCategoryName", "Caliber", "WeaponDescriptionToken",
    ];

    /// <summary>The values WARNO v217301 took out of the ammunition: older WARNO files and Steel Division 2's still have them.</summary>
    private static readonly string[] TakenOutOfWarno = ["AffecteParNombre", "MaxAccelerationGRU"];

    /// <summary>
    /// Whether the Weapon pane shows a value for a game: always for Steel Division 2, and for WARNO unless it is one its
    /// newer files took out (<see cref="TakenOutOfWarno"/>) and none of the game's weapons has it, decided from the files
    /// rather than a version number.
    /// </summary>
    /// <param name="field">The value's field.</param>
    /// <param name="game">The game of the weapons.</param>
    /// <param name="weapons">The game's weapons.</param>
    public static bool IsShownIn(string field, GameTitle game, IEnumerable<Weapon> weapons) =>
        game == GameTitle.SteelDivision2 || !TakenOutOfWarno.Contains(field) || weapons.Any(weapon => weapon.FileValue(field) is not null);

    /// <summary>Every value kept: the ammunition's own properties, then those that need a path.</summary>
    public static IEnumerable<string> Names => OwnNames.Concat([DamageFamily, AccuracyBase, AccuracyTargeted]);

    /// <summary>
    /// The values kept of an ammunition, as its file writes them; a value it does not have is left out. Steel Division
    /// 2's values under names of its own are kept under WARNO's (<see cref="SteelDivisionAmmunition.RenamedFileValues"/>),
    /// its kind of damage whole ("EArmeType/AP_26"), and its distances in metres as the game shows them.
    /// </summary>
    /// <param name="ammunition">The ammunition descriptor.</param>
    /// <param name="inMetres">Turns a distance of the files ((N) * Metre) into metres as the game shows them; none to keep N.</param>
    /// <param name="mount">
    /// The first mounted weapon that fires it, or null: from WARNO v210942 on, the weapon's name and text keys
    /// (<see cref="MountedNames"/>) are written there, and are taken from it where the ammunition has none.
    /// </param>
    /// <remarks>
    /// Tuned for speed: the ammunition's properties are gone through once (<see cref="FirstPropertiesOf"/>), not once for
    /// each of the some sixty names looked for, which took a tenth of reading the weapons. Keep it that way when tidying.
    /// </remarks>
    public static Dictionary<string, string> Read(ObjectValue ammunition, Func<double?, double?>? inMetres = null, ObjectValue? mount = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, NdfValue> firstByName = FirstPropertiesOf(ammunition);
        NdfValue? FirstNamed(string name) => firstByName.GetValueOrDefault(name);
        foreach (string name in OwnNames)
            if (Written(FirstNamed(name)) is string written) values[name] = written;
        if (mount is not null)
            foreach (string name in MountedNames)
                if (!values.ContainsKey(name) && Written(Own(mount, name)) is string written) values[name] = written;
        if (Own(ammunition, "Arme") is ObjectValue damage && Written(Find(damage, "Family")) is string family) values[DamageFamily] = family;
        foreach ((string field, SteelDivisionAmmunition.Property property) in SteelDivisionAmmunition.RenamedFileValues)
        {
            if (values.ContainsKey(field) || FirstNamed(property.Name) is not NdfValue value) continue;
            string? kept = property.Form == SteelDivisionAmmunition.Form.Distance
                ? (inMetres is null ? NdfValues.Number(value) : inMetres(NdfValues.Number(value))) is double metres ? Number(metres) : null
                : Written(value);
            if (kept is not null) values[field] = kept;
        }
        if (FirstNamed("BaseHitValueModifiers") is NdfValue chances)
        {
            if (NumberFor(chances, "Base") is double always) values[AccuracyBase] = Number(always);
            if (NumberFor(chances, "Targeted") is double targeted) values[AccuracyTargeted] = Number(targeted);
        }
        return values;
    }

    /// <summary>
    /// The first property of each name inside an ammunition, in the order <see cref="NdfValues.Find"/> looks through it,
    /// so each is the one it would find.
    /// </summary>
    private static Dictionary<string, NdfValue> FirstPropertiesOf(ObjectValue ammunition)
    {
        var firstByName = new Dictionary<string, NdfValue>(StringComparer.Ordinal);
        foreach (Property property in AllProperties(ammunition)) firstByName.TryAdd(property.Name, property.Value);
        return firstByName;
    }

    /// <summary>A single value as its file writes it: a number, a word, a text in its quotes, a reference; null for a list or an object.</summary>
    private static string? Written(NdfValue? value) => value switch
    {
        ScalarValue scalar => scalar.Text,
        WrappedValue { Kind: WrapKind.Negative, Inner: ScalarValue inner } => "-" + inner.Text,
        _ => null,
    };

    private static string Number(double value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
