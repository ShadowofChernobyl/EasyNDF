using System.Globalization;

namespace EasyNdf.Data.Units;

/// <summary>
/// The effects an ability of the mod's own can have, each as the game writes it in an effects pack
/// (TEffectsPackDescriptor's EffectsDescriptors).
/// </summary>
public static class AbilityEffects
{
    /// <summary>What an effect takes besides its kind.</summary>
    public enum Takes { Value, DamagePerSecond, Armor, Tag, Icon, YesNo, Nothing }

    /// <summary>
    /// An effect offered: its kind, its English name, what it takes, and for a value its class and field (and for
    /// Set to and Add, the field taking an amount in GRU, when it has one).
    /// </summary>
    public sealed record Kind(string Name, string Title, Takes Takes, string Class, string? Field = null, string? GruField = null, string? Extra = null);

    /// <summary>The values an effect can change.</summary>
    public static IReadOnlyList<Kind> Values { get; } =
    [
        new("AccuracyMoving", "Accuracy (moving)", Takes.Value, "TUnitEffectIncreaseWeaponPrecisionMouvementDescriptor", "ModifierValue"),
        new("AccuracyStopped", "Accuracy (stopped)", Takes.Value, "TUnitEffectIncreaseWeaponPrecisionArretDescriptor", "ModifierValue"),
        new("AccuracyAgainst", "Accuracy against it", Takes.Value, "TUnitEffectBonusPrecisionWhenTargetedDescriptor", "BonusPrecisionWhenTargeted"),
        new("AimTime", "Aim time", Takes.Value, "TBonusWeaponAimtimeEffectDescriptor", "ModifierValue"),
        new("Concealment", "Concealment", Takes.Value, "TUnitEffectIncreaseConcealmentBonusDescriptor", "BonusConcealmentBonus"),
        new("Damage", "Damage", Takes.Value, "TUnitEffectIncreaseWeaponPhysicalDamagesDescriptor", "ModifierValue"),
        new("Dispersion", "Dispersion", Takes.Value, "TUnitEffectIncreaseDispersionDescriptor", "BonusDispersion"),
        new("DispersionMaxRange", "Dispersion at max range", Takes.Value, "TUnitEffectIncreaseWeaponDispersionMaxRangeDescriptor", "ModifierValue"),
        new("Ecm", "ECM", Takes.Value, "TUnitEffectBonusHitRollECMDescriptor", "BonusHitRollECM"),
        new("Fatigue", "Fatigue", Takes.Value, "TUnitEffectAddFatigueDescriptor", "FatigueValue"),
        new("Optics", "Optics", Takes.Value, "TUnitEffectIncreaseOpticalStrengthDescriptor", "BonusOpticalStrength", Extra: "OpticalType = EOpticalStrength/Standard"),
        new("RangeGround", "Range (ground)", Takes.Value, "TUnitEffectIncreaseWeaponMaxRangeDescriptor", "ModifierValue", "ModifierValueGRU"),
        new("RangeHelicopters", "Range (helicopters)", Takes.Value, "TUnitEffectIncreaseWeaponMaxRangeHelicopterDescriptor", "ModifierValue", "ModifierValueGRU"),
        new("RangePlanes", "Range (planes)", Takes.Value, "TUnitEffectIncreaseWeaponMaxRangeAirplaneDescriptor", "ModifierValue", "ModifierValueGRU"),
        new("RangeMissiles", "Range (missiles)", Takes.Value, "TUnitEffectIncreaseWeaponMaxRangeProjectileDescriptor", "ModifierValue", "ModifierValueGRU"),
        new("RangeSmoke", "Range through smoke", Takes.Value, "TUnitEffectIncreaseWeaponMaxRangeIgnoreSmokeDescriptor", "BonusWeaponMaxRange"),
        new("Speed", "Speed", Takes.Value, "TUnitEffectIncreaseSpeedDescriptor", "BonusSpeedBaseInPercent"),
        new("Threat", "Threat level", Takes.Value, "TUnitEffectIncreaseDangerousnessDescriptor", "BonusDangerousness"),
        new("SalvoTime", "Time between salvos", Takes.Value, "TUnitEffectAlterWeaponTempsEntreDeuxSalvesDescriptor", "ModifierValue"),
        new("ShotTime", "Time between shots", Takes.Value, "TUnitEffectAlterWeaponTempsEntreDeuxTirsDescriptor", "ModifierValue"),
        new("Seats", "Transport seats", Takes.Value, "TUnitEffectTransportSlotNumberModificationDescriptor", "EffectOnTransportSlotNumber"),
        new("TurnSpeed", "Turn speed", Takes.Value, "TUnitEffectIncreaseChassisRotationSpeedDescriptor", "BonusChassisRotationSpeed"),
        new("TurretSpeed", "Turret turn speed", Takes.Value, "TUnitEffectIncreaseTurretRotationSpeedDescriptor", "BonusTurretRotationSpeed"),
        new("Veterancy", "Veterancy", Takes.Value, "TUnitEffectBonusExperienceLevelDescriptor", "ExperienceLevelModifier"),
        new("Vision", "Vision", Takes.Value, "TUnitEffectIncreaseVisionDescriptor", "BonusVisionBase"),
        new("Influence", "Zone influence", Takes.Value, "TUnitEffectIncreaseInfluenceValueDescriptor", "Bonus"),
        new("InfluenceMin", "Zone influence (min)", Takes.Value, "TUnitEffectIncreaseInfluenceValueMinDescriptor", "Bonus"),
        new("SupplyPenalty", "Campaign supply penalty", Takes.Value, "TStrategicSupplyMalusEffectDescriptor", "SupplyMalus"),
    ];

    /// <summary>The other effects.</summary>
    public static IReadOnlyList<Kind> Others { get; } =
    [
        new("DamageTaken", "Damage taken", Takes.DamagePerSecond, "TUnitEffectIncreaseDamageTakenDescriptor", "BonusDamage"),
        new("Heal", "Heal over time", Takes.DamagePerSecond, "TUnitEffectHealOverTimeDescriptor", "HealUnitsPerSecond"),
        new("ReplaceArmor", "Replace armor", Takes.Armor, "TUnitEffectReplaceArmorDescriptor"),
        new("AddTag", "Add a tag", Takes.Tag, "TUnitEffectRaiseTagDescriptor"),
        new("Icon", "Show an icon on the label", Takes.Icon, "TUnitEffectShowLabelIconDescriptor"),
        new("ChangeOwner", "Change owner (transfer)", Takes.Nothing, "TUnitEffectChangeTeamDescriptor"),
        new("LeaveGroups", "Leave unit groups", Takes.Nothing, "TUnitEffectRemoveFromUnitGroupsDescriptor"),
        new("Selectable", "Selectable", Takes.YesNo, "TUnitEffectSetSelectableDescriptor"),
        new("Reveal", "Reveal the unit", Takes.Nothing, "TUnitEffectMakeUnitVisibleDescriptor"),
        new("StopWithInertia", "Stop with inertia", Takes.Nothing, "TUnitEffectStopWithInertiaEffectDescriptor"),
        new("Rout", "Rout the unit", Takes.Nothing, "TDerouteUnitEffectDescriptor"),
        new("Remove", "Remove the unit", Takes.Nothing, "TUnitEffectRemoveUnitDescriptor"),
        new("Kill", "Kill the unit", Takes.Nothing, "TKillUnitEffectDescriptor"),
        new("Evacuate", "Evacuate (planes)", Takes.Nothing, "TEvacAirplaneEffectDescriptor"),
    ];

    /// <summary>The effect kind of a name; null for none.</summary>
    public static Kind? Of(string name) => Values.Concat(Others).FirstOrDefault(kind => kind.Name == name);

    /// <summary>The effect kind of one of the game's types; null for one the app has no name for.</summary>
    public static Kind? OfType(string type) => Values.Concat(Others).FirstOrDefault(kind => kind.Class == type);

    /// <summary>The damage types a damage effect takes: the game's EDamageType.</summary>
    public static IReadOnlyList<string> DamageTypes { get; } = ["Suppress", "Physical", "Stun"];

    /// <summary>The armor sides: the game's TArmorLocation, "Default" for all sides.</summary>
    public static IReadOnlyList<string> ArmorSides { get; } = ["Default", "Front", "Sides", "Rear", "Top"];

    /// <summary>The label icons the game's effects show.</summary>
    public static IReadOnlyList<string> Icons { get; } =
    [
        "icone_shock", "icone_sniper", "icone_mp", "icone_ifv", "icone_gsr", "icone_leader", "icone_reserviste", "icone_security", "icone_sf",
        "icone_electronic_warfare", "icone_fireDirection", "icone_sigint_close", "icone_sigint_far", "icone_effet_stressOnMiss",
    ];

    /// <summary>The lowest and highest armor level: generation stops on any other.</summary>
    public const int LowestArmor = 1, HighestArmor = 31;

    /// <summary>The effect as the game writes it inside an effects pack.</summary>
    public static string Text(AbilityEffect effect)
    {
        Kind kind = Of(effect.Kind) ?? throw new ArgumentException("No effect " + effect.Kind, nameof(effect));
        string amount = AmountText(kind.Field ?? "", effect.Amount ?? 0);
        string body = kind.Takes switch
        {
            Takes.Value => ValueBody(kind, effect, amount),
            Takes.DamagePerSecond when kind.Name == "Heal" =>
                "NbUpdatePerSecond = 1 HealUnitsPerSecond = " + amount + " DamageType = EDamageType/" + (effect.Option ?? "Suppress"),
            Takes.DamagePerSecond =>
                "ModifierType = ~/" + ModifierType(effect.How) + " BonusDamage = " + amount + " DamageType = EDamageType/" + (effect.Option ?? "Suppress"),
            Takes.Armor => "ReplacementBlindage = TResistanceTypeRTTI(Family=ResistanceFamily_blindage Index=" + (int)Math.Clamp(effect.Amount ?? 0, LowestArmor, HighestArmor)
                + ") BlindageLocation = ~/TArmorLocation/" + (effect.Option ?? "Default"),
            Takes.Tag => "TagListToRaise = [\"" + effect.Option + "\"]",
            Takes.Icon => "TextureToken = \"" + effect.Option + "\"",
            Takes.YesNo => "Selectable = " + (effect.Option == "No" ? "False" : "True"),
            _ when kind.Name == "StopWithInertia" => "UpdateEachTick = True",
            // the unit goes to the player whose unit has the ability
            _ when kind.Name == "ChangeOwner" => "FutureTeam = TTeamIdentifierForUnitEffect(TeamType = ETeamTypeForUnitEffect/Caster)",
            _ => "",
        };
        return kind.Class + "(" + body + ")";
    }

    private static string ValueBody(Kind kind, AbilityEffect effect, string amount)
    {
        string field = kind.GruField is string gru && effect.How is AbilityEffect.Set or AbilityEffect.Add ? gru : kind.Field!;
        if (field != kind.Field) amount = AmountText(field, effect.Amount ?? 0);
        return (kind.Extra is null ? "" : kind.Extra + " ") + "ModifierType = ~/" + ModifierType(effect.How) + " " + field + " = " + amount;
    }

    /// <summary>The game's ModifierType of a way to change a value.</summary>
    public static string ModifierType(string? how) => how switch
    {
        AbilityEffect.Multiply => "ModifierType_Multiplicatif",
        AbilityEffect.AddPercent => "ModifierType_Pourcentage",
        AbilityEffect.Set => "ModifierType_Remplacement",
        _ => "ModifierType_Additionnel",
    };

    /// <summary>The fields the game keeps as whole numbers.</summary>
    private static readonly HashSet<string> WholeFields =
    [
        "SupplyMalus", "ExperienceLevelModifier", "BonusPrecisionWhenTargeted", "BonusChassisRotationSpeed", "BonusDangerousness",
        "BonusDispersion", "BonusTurretRotationSpeed",
    ];

    /// <summary>Whether a value kind takes whole numbers only.</summary>
    public static bool IsWhole(Kind kind) => kind.Field is string field && WholeFields.Contains(field);

    /// <summary>An effect's number as the game writes it in a property: a field the game keeps whole takes no decimal point, or generation stops.</summary>
    public static string AmountText(string field, double amount) =>
        WholeFields.Contains(field) ? ((long)Math.Round(amount)).ToString(CultureInfo.InvariantCulture) : amount.ToString("0.####", CultureInfo.InvariantCulture);
}
