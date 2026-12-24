using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Weapons;

/// <summary>What about a unit and its weapons stops WARNO's mod generation (<see cref="UnitWeaponChecks"/>).</summary>
public enum UnitWeaponFault
{
    /// <summary>A weapon that must deploy on a unit that can't (the weapon).</summary>
    CannotDeploy,

    /// <summary>A unit that deploys, with no weapon that must.</summary>
    NothingToDeploy,

    /// <summary>A plane's way to attack that none of its weapons can (the way).</summary>
    CannotAttack,

    /// <summary>An artillery shell or a grenade on a plane or a helicopter (the weapon).</summary>
    ArcOnAircraft,

    /// <summary>A unit with the order to manage its artillery, and no weapon firing artillery shells.</summary>
    NoArtillery,

    /// <summary>A bomb turret of a loadout that holds anything but one bomb (what it holds); the loadout stands for the unit.</summary>
    BombTurret,

    /// <summary>A bomb in a loadout that doesn't say how its bombs fall, as only bombers' do (the weapon); the loadout stands for the unit.</summary>
    NoBombTrajectory,

    /// <summary>A plane that circles its target, with a weapon that does not reach as far as its circle (the weapon, its Range and the circle's Radius).</summary>
    RangeInsideCircle,
}

/// <summary>A unit whose weapons stop generation, and the weapon or way to attack it is about; null where it is about none.</summary>
public sealed record UnitWeaponProblem(string Unit, UnitWeaponFault Fault, string? About, double Range = 0, double Radius = 0);

/// <summary>A turret set on another that its loadout does not have: both by their parts of the 3D model.</summary>
public sealed record LostMasterTurret(string Loadout, int Turret, int Master);

/// <summary>The units whose weapons WARNO's generation refuses. Every unit of the game keeps to these.</summary>
public static partial class UnitWeaponChecks
{
    /// <summary>The order a unit has only with a weapon firing artillery shells.</summary>
    public const string ArtilleryOrder = "AIManageArtillery_Focus";

    // a right angle, which the game writes as 1.5707963267948966
    private const double RightAngle = Math.PI / 2 + 1e-7;

    /// <param name="Range">The longest of its ranges: on the ground, against helicopters, planes and projectiles.</param>
    private sealed record Shot(string Weapon, string Kind, bool MustDeploy, double Range);

    /// <summary>The units with a problem, each problem once.</summary>
    /// <param name="unitsText">TacticalUnits.ndf's text.</param>
    /// <param name="weaponsText">WeaponDescriptor.ndf's text.</param>
    /// <param name="ammunitionTexts">Ammunition.ndf and AmmunitionMissiles.ndf's texts.</param>
    /// <param name="ordersText">OrderAvailability_Tactic.ndf's text; null leaves out the orders.</param>
    public static List<UnitWeaponProblem> Find(string unitsText, string weaponsText, IEnumerable<string> ammunitionTexts, string? ordersText)
    {
        var shots = new Dictionary<string, Shot>(StringComparer.Ordinal);
        foreach (string text in ammunitionTexts)
            foreach ((string weapon, string body) in GenerationChecks.Declarations(text, "TAmmunitionDescriptor"))
                shots[weapon] = new Shot(weapon, WeaponLimits.KindOf(KindLine().Match(body).Groups[1].Value), DeployLine().IsMatch(body),
                    RangeLine().Matches(body).Select(line => double.TryParse(line.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double range) ? range : 0).DefaultIfEmpty(0).Max());
        // a loadout with a weapon these files do not have is left out: what it fires isn't known
        var bySet = new Dictionary<string, List<Shot>>(StringComparer.Ordinal);
        foreach ((string set, string body) in GenerationChecks.Declarations(weaponsText, "TWeaponManagerModuleDescriptor"))
        {
            List<Shot?> carried = [.. GenerationChecks.AmmunitionIn(body).Select(shots.GetValueOrDefault)];
            if (!carried.Contains(null)) bySet[set] = [.. carried.OfType<Shot>()];
        }
        var found = new List<UnitWeaponProblem>();
        foreach ((string set, string body) in GenerationChecks.Declarations(weaponsText, "TWeaponManagerModuleDescriptor"))
        {
            if (!body.Contains(LoadoutRules.BombTrajectoryProperty, StringComparison.Ordinal) && bySet.GetValueOrDefault(set)?.FirstOrDefault(shot => shot.Kind == "Bombe") is Shot bomb)
                found.Add(new UnitWeaponProblem(set, UnitWeaponFault.NoBombTrajectory, bomb.Weapon));
            if (!body.Contains(LoadoutRules.BombTurret, StringComparison.Ordinal)) continue;
            MatchCollection turrets = GenerationChecks.TurretStart().Matches(body);
            for (int index = 0; index < turrets.Count; index++)
            {
                if (turrets[index].Value != LoadoutRules.BombTurret) continue;
                List<string> holds = [.. GenerationChecks.AmmunitionIn(body[turrets[index].Index..(index + 1 < turrets.Count ? turrets[index + 1].Index : body.Length)])];
                // one written another way (no weapon read) is left to the game
                if (holds.Count > 1 || (holds.Count == 1 && shots.TryGetValue(holds[0], out Shot? shot) && shot.Kind != "Bombe"))
                    found.Add(new UnitWeaponProblem(set, UnitWeaponFault.BombTurret, string.Join(", ", holds)));
            }
        }
        HashSet<string> withOrder = ordersText is null ? [] : [.. OrderList().Matches(ordersText).Where(list => list.Groups[2].Value.Contains("/" + ArtilleryOrder, StringComparison.Ordinal)).Select(list => list.Groups[1].Value)];

        foreach ((string unit, string body) in GenerationChecks.Declarations(unitsText, "TEntityDescriptor"))
        {
            if (GenerationChecks.WeaponSetIn(body) is not string set || !bySet.TryGetValue(set, out List<Shot>? carried)) continue;
            bool deploys = body.Contains("TWeaponDeploymentModuleDescriptor", StringComparison.Ordinal);
            Shot? mustDeploy = carried.FirstOrDefault(shot => shot.MustDeploy);
            if (mustDeploy is not null && !deploys) found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.CannotDeploy, mustDeploy.Weapon));
            if (mustDeploy is null && deploys) found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.NothingToDeploy, null));
            if (WaysList().Match(body) is { Success: true } ways)
                foreach (Match way in WayName().Matches(ways.Groups[1].Value))
                    if (!LoadoutRules.CanAttack(way.Value, carried.Select(shot => "/" + shot.Kind))) found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.CannotAttack, way.Value));
            if (carried.FirstOrDefault(shot => WeaponLimits.Arcing.Contains(shot.Kind)) is Shot arcing && FlyingPart().IsMatch(body))
                found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.ArcOnAircraft, arcing.Weapon));
            if (body.Contains("TRotateAroundAttackStrategyDescriptor", StringComparison.Ordinal) && Number(RadiusLine(), body) is double radius
                && carried.FirstOrDefault(shot => shot.Kind != "Bombe" && shot.Range < radius) is Shot near)
                found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.RangeInsideCircle, near.Weapon, near.Range, radius));
            if (withOrder.Count > 0 && !carried.Any(shot => shot.Kind == "Artillerie") && OrdersUsed().Match(body) is { Success: true } orders && withOrder.Contains(orders.Groups[1].Value))
                found.Add(new UnitWeaponProblem(unit, UnitWeaponFault.NoArtillery, null));
        }
        return found;
    }

    /// <summary>The turrets that turn with another (MasterTurretYulBoneOrdinal) their loadout no longer has.</summary>
    /// <param name="weaponsText">WeaponDescriptor.ndf's text.</param>
    public static List<LostMasterTurret> LostMasters(string weaponsText)
    {
        var found = new List<LostMasterTurret>();
        foreach ((string set, string body) in GenerationChecks.Declarations(weaponsText, "TWeaponManagerModuleDescriptor"))
        {
            if (!body.Contains("MasterTurretYulBoneOrdinal", StringComparison.Ordinal)) continue;
            List<string> turrets = [.. GenerationChecks.TurretStart().Split(body).Skip(1)];
            HashSet<int> parts = [.. turrets.Select(turret => NumberIn(PartLine(), turret)).OfType<int>()];
            foreach (string turret in turrets)
                if (NumberIn(MasterLine(), turret) is int master && !parts.Contains(master))
                    found.Add(new LostMasterTurret(set, NumberIn(PartLine(), turret) ?? 0, master));
        }
        return found;
    }

    /// <summary>
    /// The turrets whose arc or aim generation refuses, each by its loadout and its part of the 3D model: a turning one
    /// must aim above and below where its gun rests (AngleRotationBasePitch) unless it is set on another, a fixed one needs an arc of up to a full
    /// turn, must aim higher than it aims lowest, and neither beyond a right angle.
    /// </summary>
    /// <param name="weaponsText">WeaponDescriptor.ndf's text.</param>
    public static List<(string Loadout, int Turret)> BadAims(string weaponsText)
    {
        var found = new List<(string Loadout, int Turret)>();
        foreach ((string set, string body) in GenerationChecks.Declarations(weaponsText, "TWeaponManagerModuleDescriptor"))
        {
            MatchCollection starts = GenerationChecks.TurretStart().Matches(body);
            for (int index = 0; index < starts.Count; index++)
            {
                string kind = starts[index].Value, turret = body[starts[index].Index..(index + 1 < starts.Count ? starts[index + 1].Index : body.Length)];
                if (kind is not (LoadoutRules.TurningTurret or LoadoutRules.FixedTurret)) continue;
                var aim = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (Match line in AimLine().Matches(turret))
                    if (double.TryParse(line.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double angle)) aim[line.Groups[1].Value] = angle;
                // one that does not say its aim is left to the game
                if (!aim.TryGetValue(LoadoutRules.UpProperty, out double up) || !aim.TryGetValue(LoadoutRules.DownProperty, out double down)) continue;
                double rest = aim.GetValueOrDefault("AngleRotationBasePitch");
                bool fits = kind == LoadoutRules.TurningTurret ? (down < rest && rest < up) || MasterLine().IsMatch(turret)
                    : down < up && up <= RightAngle && down >= -RightAngle && (!aim.TryGetValue(LoadoutRules.ArcProperty, out double arc) || (arc > 0 && arc < 6.2832));
                if (!fits) found.Add((set, NumberIn(PartLine(), turret) ?? 0));
            }
        }
        return found;
    }

    private static double? Number(Regex line, string text) =>
        line.Match(text) is { Success: true } found && double.TryParse(found.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;

    [GeneratedRegex(@"^[ \t]*MaximumRange(?:Helicopter|Airplane|Projectile)?GRU[ \t]*=[ \t]*([0-9.]+)", RegexOptions.Multiline)]
    private static partial Regex RangeLine();

    [GeneratedRegex(@"^[ \t]*AgilityRadiusGRU[ \t]*=[ \t]*([0-9.]+)", RegexOptions.Multiline)]
    private static partial Regex RadiusLine();

    private static int? NumberIn(Regex line, string text) =>
        line.Match(text) is { Success: true } found && int.TryParse(found.Groups[1].Value, out int number) ? number : null;

    [GeneratedRegex(@"^[ \t]*ProjectileType[ \t]*=[ \t]*([\w/]+)", RegexOptions.Multiline)]
    private static partial Regex KindLine();

    [GeneratedRegex(@"^[ \t]*HasDeploymentTime[ \t]*=[ \t]*True\b", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex DeployLine();

    [GeneratedRegex(@"\bAttackStrategiesDescriptorsSortedByPriority\s*=\s*\[([^\]]*)\]")]
    private static partial Regex WaysList();

    [GeneratedRegex(@"\w+AttackStrategyDescriptor")]
    private static partial Regex WayName();

    [GeneratedRegex(@"\b(?:AirplaneMovementDescriptor|THelicopterMovementModuleDescriptor)\b")]
    private static partial Regex FlyingPart();

    [GeneratedRegex(@"\bValidOrders\s*=\s*[~$/\w]*/(\w+)")]
    private static partial Regex OrdersUsed();

    [GeneratedRegex(@"^(?:export\s+)?(Descriptor_OrderAvailability_\w+)\s+is\s*\[([^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex OrderList();

    [GeneratedRegex(@"^[ \t]*(AngleRotationMax|AngleRotationMaxPitch|AngleRotationMinPitch|AngleRotationBasePitch)[ \t]*=[ \t]*(-?[0-9.]+(?:[eE][-+]?[0-9]+)?)", RegexOptions.Multiline)]
    private static partial Regex AimLine();

    [GeneratedRegex(@"^[ \t]*YulBoneOrdinal[ \t]*=[ \t]*(\d+)", RegexOptions.Multiline)]
    private static partial Regex PartLine();

    [GeneratedRegex(@"^[ \t]*MasterTurretYulBoneOrdinal[ \t]*=[ \t]*(\d+)", RegexOptions.Multiline)]
    private static partial Regex MasterLine();
}
