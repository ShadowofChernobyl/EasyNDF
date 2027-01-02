namespace EasyNdf.Data.Weapons;

/// <summary>
/// A unit's loadout, as WeaponDescriptor.ndf lays it out (a TWeaponManagerModuleDescriptor, such as
/// "WeaponDescriptor_M1A1_Abrams_US"): its turrets, each turning a part of the unit's 3D model, the weapons mounted on
/// each, and the ammo boxes they draw from. It belongs to the unit, unlike the weapons (ammunition) it names, which
/// every unit carrying them shares.
/// </summary>
/// <param name="Descriptor">The loadout's descriptor.</param>
/// <param name="AmmoBoxes">
/// The rounds of each ammo box, by its place (Salves): a mounted weapon's AmmoBoxIndex (Steel Division 2's
/// SalvoStockIndex) picks one. Steel Division 2 lists 29 places, those it does not use as -1.
/// </param>
/// <param name="Turrets">The turrets, in the order the file lists them.</param>
/// <param name="MainSalvoCount">
/// How many entries Steel Division 2's SalvoIsMainSalvo has, one for each ammo box in use (some loadouts one more); null
/// for a loadout without that list, as WARNO's.
/// </param>
public sealed record Loadout(string Descriptor, IReadOnlyList<int> AmmoBoxes, IReadOnlyList<LoadoutTurret> Turrets, int? MainSalvoCount = null)
{
    /// <summary>Every mounted weapon, turret by turret.</summary>
    public IEnumerable<LoadoutMount> Mounts => Turrets.SelectMany(turret => turret.Mounts);

    /// <summary>The highest weapon number the loadout gives (WeaponAlternative_N), so a weapon added takes the next.</summary>
    public int HighestWeaponNumber => Mounts.Select(mount => mount.WeaponNumber).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Whether it says how its bombs fall (BombTrajectoryConfig): WARNO refuses a loadout holding bombs without it, so
    /// one given its first bombs gets the game's own.
    /// </summary>
    public bool HasBombTrajectory { get; init; }
}

/// <summary>A turret of a loadout: one moving part of the unit's 3D model and the weapons it carries.</summary>
/// <param name="Index">Its place in the loadout's list, from 0.</param>
/// <param name="Tag">Its name in the 3D model, such as "tourelle1".</param>
/// <param name="Type">How it moves, as the game names it: TTurretTwoAxisDescriptor, TTurretUnitDescriptor...</param>
/// <param name="Mounts">The weapons mounted on it.</param>
public sealed record LoadoutTurret(int Index, string Tag, string Type, IReadOnlyList<LoadoutMount> Mounts)
{
    /// <summary>How far and how fast it turns, as WeaponDescriptor.ndf says; null when the turret says none of it.</summary>
    public TurretMotion? Motion { get; init; }

    /// <summary>For a turret the Armory adds: the model's firing point it fires from ("fx_tourelle1_tir_01"); "" otherwise.</summary>
    public string FiresFrom { get; init; } = "";

    /// <summary>Its part of the 3D model by number (YulBoneOrdinal), which no other turret of the loadout has; null when it says none.</summary>
    public int? Bone { get; init; }

    /// <summary>Whether it names where its target is (TargetPositionPhysicalPropertyName), as Steel Division 2's with a weapon that fires without a break do; false for WARNO's.</summary>
    public bool HasTargetPosition { get; init; }

    /// <summary>The turret it is set on and turns with, by that one's <see cref="Bone"/> (MasterTurretYulBoneOrdinal); null for none.</summary>
    public int? Master { get; init; }

    /// <summary>Its tag as the file writes it, quotes and all ("tourelle1" in WARNO, 'tourelle1' in Steel Division 2); null when it has none.</summary>
    public string? TagText { get; init; }
}

/// <summary>
/// How far and how fast a turret turns, in radians, as its descriptor says; each null when it does not say. On aircraft
/// these are the arcs the weapons fire in, not parts that move.
/// </summary>
/// <param name="TurnLimit">How far it turns each way (AngleRotationMax); a full turn (2π) turns all the way round.</param>
/// <param name="LowestPitch">How far its gun goes down (AngleRotationMinPitch), below zero.</param>
/// <param name="HighestPitch">How far its gun goes up (AngleRotationMaxPitch).</param>
/// <param name="Speed">How fast it turns, in radians a second (VitesseRotation).</param>
/// <param name="Base">Which way it points at rest, turned from straight ahead (AngleRotationBase), as a rear gun does; its limit is each way from there.</param>
public sealed record TurretMotion(double? TurnLimit, double? LowestPitch, double? HighestPitch, double? Speed, double? Base = null)
{
    /// <summary>How far up its gun points at rest (AngleRotationBasePitch), in radians; null when it does not say.</summary>
    public double? BasePitch { get; init; }
}

/// <summary>A weapon mounted on a turret (a TMountedWeaponDescriptor).</summary>
/// <param name="Turret">Its turret's place in the loadout.</param>
/// <param name="Index">Its place on the turret, from 0.</param>
/// <param name="Ammunition">Its weapon, by the ammunition's descriptor, such as "Ammo_HMG_12_7_mm_M2HB".</param>
/// <param name="AmmoBox">The ammo box it draws from (AmmoBoxIndex; Steel Division 2's SalvoStockIndex).</param>
/// <param name="Count">How many of the weapon the mount has (NbWeapons).</param>
/// <param name="EffectTag">The flash and sound it fires with, such as "FireEffect_HMG_12_7_mm_M2HB".</param>
/// <param name="WeaponNumber">
/// Its number in the unit, which the 3D model's firing points use: the N of WeaponAlternative_N; in Steel Division 2,
/// which has none, the N of its EffectTag 'weapon_effet_tagN', one of its own in each loadout.
/// </param>
public sealed record LoadoutMount(int Turret, int Index, string Ammunition, int AmmoBox, int Count, string EffectTag, int WeaponNumber)
{
    /// <summary>
    /// The N of its WeaponShootDataPropertyName ("WeaponShootData_0_N"): what WARNO's depictions name the weapon by (an
    /// aircraft's operator for it, a squad's firing); 0 when it has none.
    /// </summary>
    public int ShootNumber { get; init; }

    /// <summary>
    /// Its own picture's path in the game (WARNO v210942 on, the mount's InterfaceWeaponTexture); null when the mount
    /// names none, and the picture is the ammunition's.
    /// </summary>
    public string? PictureSource { get; init; }

    /// <summary>Whether the game leaves it out of the weapons it shows for the unit (HideInInterface).</summary>
    public bool IsHidden { get; init; }
}
