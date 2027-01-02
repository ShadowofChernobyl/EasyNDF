using System.Globalization;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// A weapon's values by their English names, as the Weapon pane names them, for the game's tooltip of a trait that lists what
/// it does: the game's texts are written in English. A name that is not clear alone has its section after it: "Ground (Range)".
/// </summary>
public static class WeaponFieldNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        [WeaponFileValues.DamageFamily] = "Type (Damage)", [WeaponField.DamageLevel] = "Level (Damage)", [WeaponField.Damage] = "Damage",
        [WeaponField.Suppression] = "Suppression", [WeaponField.DamageRadius] = "Splash", [WeaponField.SuppressionRadius] = "Supp. splash",
        ["AllowSuppressDamageWhenNoImpact"] = "Stuns on a miss", ["PiercingWeapon"] = "Armor-piercing",
        ["DamageTypeEvolutionOverRangeDescriptor"] = "Weaker with range", ["TandemCharge"] = "Tandem charge",
        ["IsHarmlessForAllies"] = "Harmless to allies", ["FireTriggeringProbability"] = "Fire chance", ["FireDescriptor"] = "Fire",
        ["SmokeDescriptor"] = "Smoke", ["ForceHitTopArmor"] = "Hits top armor", ["ForceHitTopArmorOnSuccess"] = "Top armor on a hit",
        ["ComputeArmorFromImpactLocation"] = "Armor from impact", ["IgnoreInflammabilityConditions"] = "Ignores flammability",
        [WeaponField.Range] = "Ground (Range)", [WeaponField.MinimumRange] = "Ground, minimum (Range)",
        [WeaponField.HelicopterRange] = "Helicopters (Range)", ["MinimumRangeHelicopterGRU"] = "Helicopters, min.",
        [WeaponField.PlaneRange] = "Planes (Range)", ["MinimumRangeAirplaneGRU"] = "Planes, minimum (Range)",
        ["MaximumRangeProjectileGRU"] = "Missiles (Range)", ["MinimumRangeProjectileGRU"] = "Missiles, minimum",
        [WeaponField.AccuracyStopped] = "Stopped (Accuracy)", [WeaponField.AccuracyMoving] = "Moving (Accuracy)",
        ["DistanceToTarget"] = "Falls with distance", ["BaseCriticModifier"] = "Critical chance (Accuracy)",
        [WeaponField.DispersionFar] = "Disp. far (Accuracy)", [WeaponField.DispersionNear] = "Disp. near (Accuracy)",
        ["AngleDispersion"] = "Spread angle (Accuracy)", ["CorrectedShotDispersionMultiplier"] = "Corrected spread",
        ["MaxSuccessiveHitCount"] = "Successive hits (Accuracy)", [WeaponFileValues.AccuracyBase] = "Base (Accuracy)",
        [WeaponFileValues.AccuracyTargeted] = "Targeted (Accuracy)", [WeaponField.AimingTime] = "Aiming", [WeaponField.ShotsPerSalvo] = "Per salvo",
        [WeaponFileValues.SimultaneousShots] = "At once", ["TimeBetweenTwoShots"] = "Between shots", [WeaponField.Reload] = "Reload",
        ["TimeBetweenTwoSalvos_Min"] = "Reload, at least", ["TimeBetweenTwoSalvos_Max"] = "Reload, at most", [WeaponField.SupplyCost] = "Supply",
        ["AffichageMunitionParSalve"] = "Shown per salvo", ["TimeBetweenTwoFx"] = "Effects between", ["CanShootWhileMoving"] = "Fires on the move",
        [WeaponFileValues.HasDeploymentTime] = "Must deploy", ["CanShootOnPosition"] = "Fire Position",
        ["NbSalvosShootOnPosition"] = "Salvos at a position", ["TirIndirect"] = "Indirect fire", ["TirReflexe"] = "Reflex fire",
        ["ReflexShotDisabledIfPriorityTarget"] = "No reflex on priority", ["TargetOnlyOneUnitInDistrict"] = "One unit per district",
        ["ProjectileType"] = "Kind (Projectile)", ["ProjectileSpeedGRU"] = "Speed", ["MaxAccelerationGRU"] = "Acceleration",
        [WeaponFileValues.Arc] = "Arc", ["MissileTimeBetweenCorrections"] = "Course corrections", ["IsFireAndForget"] = "Fire and forget",
        ["Guidance"] = "Guidance", ["IsSubAmmunition"] = "Submunitions", ["MissileDescriptor"] = "Missile", ["SalvoShotsSorted"] = "Shots in order",
        ["AffecteParNombre"] = "Affected by number", ["NoiseDissimulationMalus"] = "Firing noise", ["ShotsBeforeMaxNoise"] = "Shots to full noise",
        ["MinMaxCategory"] = "Compared with", ["ShowDamageInUI"] = "Shows damage", ["DisplaySalveAccuracy"] = "Shows salvo accuracy",
        ["FxPower"] = "Effect size", ["ImpactHappening"] = "Impact effect", ["WeaponCursorType"] = "Cursor",
    };

    /// <summary>The values whose name has its section after it, in every language.</summary>
    public static IReadOnlySet<string> WithSection { get; } = Names.Where(each => each.Value.EndsWith(')')).Select(each => each.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>A value's name: "Damage"; the field itself for one that has none.</summary>
    public static string Of(string field) => Names.GetValueOrDefault(field, field);

    /// <summary>A change to a value as the tooltip lists it: "Damage x1.2", "Aiming -1", "Tandem charge = Yes".</summary>
    public static string TextOf(TraitValue value)
    {
        if (value.Choice is string choice) return Of(value.Field) + " = " + NameOf(value.Field, choice);
        double times = WeaponStat.Of(value.Field)?.ShownTimes ?? 1;
        string unit = WeaponStat.Of(value.Field) switch { { Highest: 100 } => "%", { ShownTimes: not 1 } => "°", _ => "" };
        string Number(double number) => number.ToString("0.###", CultureInfo.InvariantCulture);
        return value.How switch
        {
            SpecialtyValue.Add => Of(value.Field) + " " + (value.Amount < 0 ? "" : "+") + Number(value.Amount * times) + unit,
            SpecialtyValue.Multiply => Of(value.Field) + " x" + Number(value.Amount),
            _ => Of(value.Field) + " = " + Number(value.Amount * times) + unit,
        };
    }

    /// <summary>What a switch or choice is set to: "Yes", "AP MISSILE", "Guided missile", "Fire Incendie", "none".</summary>
    private static string NameOf(string field, string written)
    {
        if (WeaponChoice.Of(field)?.IsSwitch == true) return written == WeaponChoice.On ? "Yes" : "No";
        if (field == WeaponFileValues.DamageFamily) return WeaponChoice.FamilyName(written).Replace('_', ' ').ToUpperInvariant();
        if (written == "nil") return "none";
        if (Written.TryGetValue(written, out string? known)) return known;
        string name = written.Trim('\'', '"');
        name = name[(name.LastIndexOf('/') + 1)..];
        foreach (string prefix in new[] { "DamageTypeEvolutionOverRangeDescriptor_", "Descriptor_", "MinMax_", "Weapon_Cursor_", "Guidance_" })
            if (name.StartsWith(prefix, StringComparison.Ordinal)) name = name[prefix.Length..];
        return name.Replace('_', ' ');
    }

    private static readonly Dictionary<string, string> Written = new(StringComparer.Ordinal)
    {
        ["EProjectileType/Obus"] = "Shell", ["EProjectileType/Artillerie"] = "Artillery shell", ["EProjectileType/GuidedMissile"] = "Guided missile",
        ["EProjectileType/Bombe"] = "Bomb", ["EProjectileType/Grenade"] = "Grenade", ["EProjectileType/Fake"] = "Fake",
        ["EFXPower/Moyen"] = "Medium", ["EFXPower/UltraLourd"] = "Ultra heavy", ["Guidance_Radar"] = "Radar", ["Guidance_AntiRadar"] = "Anti-radar",
    };
}
