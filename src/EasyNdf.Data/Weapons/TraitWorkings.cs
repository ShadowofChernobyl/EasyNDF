namespace EasyNdf.Data.Weapons;

/// <summary>A value one of WARNO's weapon traits sets on a weapon.</summary>
/// <param name="Field">The value.</param>
/// <param name="Written">What a switch or choice is set to, as the file writes it; null for a number.</param>
/// <param name="Number">The number; null for a switch or choice, and for the one most weapons of the weapon's kind have.</param>
/// <param name="IsLeast">Whether a weapon that has more keeps it.</param>
public sealed record TraitSet(string Field, string? Written, double? Number = null, bool IsLeast = false);

/// <summary>
/// What stands behind WARNO's own weapon traits. The trait a weapon lists only shows an icon; what it stands for is in the
/// weapon's values: Motion is CanShootWhileMoving with an accuracy on the move, Kinetic a kind of damage. Ticking a trait
/// gives a weapon those values, as the game's own weapons with it have them, and unticking takes them away. Sixteen of the
/// game's traits have such values; the others are only icons, or need another kind of weapon (<see cref="NeedsAnotherWeapon"/>).
/// </summary>
/// <param name="game">The game's weapons, which Motion's accuracy is learned from.</param>
/// <param name="levels">How many levels each kind of damage has (<see cref="Units.ArmorLevels"/>); null when not known.</param>
public sealed class TraitWorkings(IReadOnlyList<Weapon> game, IReadOnlyDictionary<string, int>? levels = null)
{
    private const string OnTheMove = "CanShootWhileMoving", TopArmor = "ForceHitTopArmor", Guided = "Guidance", FireAndForget = "IsFireAndForget", Tandem = "TandemCharge",
        Spread = "CorrectedShotDispersionMultiplier", Fire = "FireDescriptor", FireChance = "FireTriggeringProbability", FireAnywhere = "IgnoreInflammabilityConditions",
        Smoke = "SmokeDescriptor", AtPlace = "CanShootOnPosition", Falloff = "DamageTypeEvolutionOverRangeDescriptor", Kind = "ProjectileType", Pierces = "PiercingWeapon", None = "nil";

    private const string Kinetic = "DamageFamily_ap", Shaped = "DamageFamily_ap_missile", Thermobaric = "DamageFamily_thermobarique", Explosive = "DamageFamily_he";

    /// <summary>The fire most weapons that can set something on fire light, and its usual chance.</summary>
    private const string UsualFire = "$/GFX/Weapon/Descriptor_Fire_Incendie", Napalm = "$/GFX/Weapon/Descriptor_Fire_NapalmLeger", UsualSmoke = "$/GFX/Weapon/Descriptor_Smoke_Fumi120mm";

    /// <summary>How a shell's piercing falls with its range, for a gun given Kinetic.</summary>
    private const string KineticFalloff = "~/DamageTypeEvolutionOverRangeDescriptor_AP1_1Km";

    /// <summary>The spread a guided shell keeps.</summary>
    private const double GuidedSpread = 0.25;

    /// <summary>
    /// The nearest a shell given smoke lands. One that starts at DefensiveSmokeRangeMaxGRU (88, WeaponConstantes.ndf) or nearer
    /// counts as a vehicle's smoke launcher: the unit would fire it in place of its grenades, right in front of itself.
    /// </summary>
    private const double SmokeFrom = 100;

    /// <summary>The tokens of the traits other code names.</summary>
    public const string Radar = "RADAR", AntiRadar = "sead", SmokeShells = "smoke";

    /// <summary>A trait's workings.</summary>
    /// <param name="Fits">Whether a weapon can have the effect; <paramref name="Needs"/> names what it lacks otherwise.</param>
    /// <param name="IsOn">Whether a weapon has it.</param>
    /// <param name="Give">The weapon with it.</param>
    /// <param name="Take">The weapon without it, from the weapon and the game's own one; null for one a weapon can't be without (its other traits say what it is then).</param>
    /// <param name="RulesOut">The traits it can't be together with: ticking it unticks them.</param>
    /// <param name="Needs">What a weapon it does not fit lacks, as a text's name.</param>
    private sealed record Working(Func<Weapon, bool> Fits, Func<Weapon, bool> IsOn, Func<Weapon, Weapon> Give, Func<Weapon, Weapon, Weapon>? Take, string[] RulesOut, string Needs)
    {
        /// <summary>Whether its effect is only that another trait's is missing, so it is never said to be on by itself.</summary>
        public bool IsQuiet { get; init; }
    }

    private Dictionary<string, Working>? workings;

    private Dictionary<string, Working> Workings => workings ??= Made();

    /// <summary>The game's traits that need another kind of weapon for what they stand for: indirect fire, submunitions, an effect on the crew.</summary>
    public static IReadOnlySet<string> NeedsAnotherWeapon { get; } = new HashSet<string>(StringComparer.Ordinal) { "IND", "cluster", "incendiary", "flashbang", "activeprotection" };

    /// <summary>The game's traits that stand for values a weapon can be given, in the order they are given: Tandem needs what High-explosive Anti-tank brings.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["MOTION", "STAT", "KINETIC", "HEAT", "TANDEM", "F&F", "manual", "SACLOS", "semiAuto", Radar, AntiRadar, "thermobaric", "CLGP", "OTA", "napalm", SmokeShells];

    /// <summary>The traits only a guided missile can have the effect of.</summary>
    public static IReadOnlySet<string> OfMissiles { get; } = new HashSet<string>(StringComparer.Ordinal) { "F&F", "manual", "SACLOS", "semiAuto", AntiRadar };

    /// <summary>The values a trait sets, for a list to name; none for a trait that is only an icon. They are what <see cref="Give"/> does.</summary>
    public static IReadOnlyList<TraitSet> Sets(string trait) => trait switch
    {
        "MOTION" => [new(OnTheMove, WeaponChoice.On), new(WeaponField.AccuracyMoving, null)],
        "STAT" => [new(OnTheMove, WeaponChoice.Off), new(WeaponField.AccuracyMoving, null, 0)],
        "KINETIC" => [new(WeaponFileValues.DamageFamily, Kinetic), new(Falloff, KineticFalloff)],
        "HEAT" => [new(WeaponFileValues.DamageFamily, Shaped), new(Falloff, None)],
        "TANDEM" => [new(Tandem, WeaponChoice.On)],
        "F&F" => [new(FireAndForget, WeaponChoice.On)],
        "manual" or "SACLOS" or "semiAuto" => [new(FireAndForget, WeaponChoice.Off)],
        Radar => [new(Guided, "Guidance_Radar")],
        AntiRadar => [new(Guided, "Guidance_AntiRadar"), new(FireAndForget, WeaponChoice.On)],
        "thermobaric" => [new(WeaponFileValues.DamageFamily, Thermobaric)],
        "CLGP" => [new(Spread, null, GuidedSpread)],
        "OTA" => [new(TopArmor, WeaponChoice.On)],
        "napalm" => [new(Fire, Napalm), new(FireChance, null, 1), new(FireAnywhere, WeaponChoice.On)],
        SmokeShells => [new(Smoke, UsualSmoke), new(AtPlace, WeaponChoice.On), new(WeaponField.MinimumRange, null, SmokeFrom, IsLeast: true)],
        _ => [],
    };

    /// <summary>Whether a weapon can have a trait's effect.</summary>
    public bool Fits(string trait, Weapon weapon) => Workings.TryGetValue(trait, out Working? working) && working.Fits(weapon);

    /// <summary>What a weapon lacks for a trait's effect, as a text's name ("Weapons.Traits.Needs.Piercing"); "" when it lacks nothing.</summary>
    public string Lacks(string trait, Weapon weapon) => Workings.TryGetValue(trait, out Working? working) && !working.Fits(weapon) ? working.Needs : "";

    /// <summary>Whether a weapon leaves smoke where it hits: a smoke grenade, a gun's smoke shell, a vehicle's launchers.</summary>
    internal static bool FiresSmoke(Weapon weapon) => weapon.FileValue(Smoke) is not (null or None);

    /// <summary>Whether a weapon has what a trait stands for, whatever icons it shows.</summary>
    public bool IsOn(string trait, Weapon weapon) => Workings.TryGetValue(trait, out Working? working) && working.IsOn(weapon);

    /// <summary>Whether a trait only says that another one's effect is missing (the ways a missile is guided by hand).</summary>
    public bool IsQuiet(string trait) => Workings.TryGetValue(trait, out Working? working) && working.IsQuiet;

    /// <summary>Whether unticking a trait takes something from the weapon.</summary>
    public bool CanTake(string trait) => Workings.TryGetValue(trait, out Working? working) && working.Take is not null;

    /// <summary>The traits a trait can't be together with.</summary>
    public IReadOnlyList<string> RuledOutBy(string trait) => Workings.TryGetValue(trait, out Working? working) ? working.RulesOut : [];

    /// <summary>A weapon with a trait's effect; the weapon itself when it has it already or can't have it.</summary>
    public Weapon Give(string trait, Weapon weapon) =>
        Workings.TryGetValue(trait, out Working? working) && working.Fits(weapon) && !working.IsOn(weapon) ? working.Give(weapon) : weapon;

    /// <summary>A weapon without a trait's effect; the weapon itself when it does not have it.</summary>
    /// <param name="own">The game's weapon it is, whose own values come back where the trait's stood.</param>
    public Weapon Take(string trait, Weapon weapon, Weapon own) =>
        Workings.TryGetValue(trait, out Working? working) && working.Take is not null && working.IsOn(weapon) ? working.Take(weapon, own) : weapon;

    private Dictionary<string, Working> Made()
    {
        static Weapon Set(Weapon weapon, string field, string? written) => written is null ? weapon.WithoutFileValue(field) : WeaponChoice.Of(field)?.Set(weapon, written) ?? weapon.WithFileValue(field, written);
        static Weapon Number(Weapon weapon, string field, double value) => WeaponStat.Of(field)!.Set(weapon, value);
        static bool Is(Weapon weapon, string field, string written) => weapon.FileValue(field) == written;
        static string? Damage(Weapon weapon) => weapon.FileValue(WeaponFileValues.DamageFamily);
        static string KindOf(Weapon weapon) => WeaponLimits.KindOf(weapon.FileValue(Kind) ?? "");
        // a weapon of a higher level than the new kind of damage has gets the highest it has (TraitEffects)
        bool Has(string family) => !Units.ArmorLevels.HasNone(levels, family);
        bool Missile(Weapon weapon) => KindOf(weapon) == "GuidedMissile";
        bool Piercing(Weapon weapon) => Is(weapon, Pierces, WeaponChoice.On);
        bool Exploding(Weapon weapon) => Damage(weapon) is Explosive or "DamageFamily_howz" or Thermobaric;

        // every smoke round of the game's can be fired at a place, which is all WARNO ever fires one at
        static Weapon SmokeShell(Weapon weapon)
        {
            Weapon with = Set(Set(weapon, Smoke, UsualSmoke), AtPlace, WeaponChoice.On);
            double nearest = Math.Min(SmokeFrom, with.Range ?? SmokeFrom);
            return with.MinimumRange is double from && from < nearest ? Number(with, WeaponField.MinimumRange, nearest) : with;
        }

        var byHand = new Working(Missile, weapon => !Is(weapon, FireAndForget, WeaponChoice.On), weapon => Set(weapon, FireAndForget, null), null, ["F&F", AntiRadar], "Weapons.Traits.Needs.Missile") { IsQuiet = true };
        return new Dictionary<string, Working>(StringComparer.Ordinal)
        {
            ["MOTION"] = new(weapon => !weapon.MustDeploy, weapon => Is(weapon, OnTheMove, WeaponChoice.On),
                weapon => Set(weapon.AccuracyMoving is > 0 || weapon.AccuracyMoving is null ? weapon : Number(weapon, WeaponField.AccuracyMoving, MovingAccuracy(weapon)), OnTheMove, WeaponChoice.On),
                (weapon, _) => Set(weapon.AccuracyMoving is null ? weapon : Number(weapon, WeaponField.AccuracyMoving, 0), OnTheMove, WeaponChoice.Off), ["STAT"], "Weapons.Traits.Needs.NoDeploying"),
            ["STAT"] = new(weapon => weapon.FileValue(OnTheMove) is not null, weapon => Is(weapon, OnTheMove, WeaponChoice.Off),
                weapon => Set(weapon.AccuracyMoving is null ? weapon : Number(weapon, WeaponField.AccuracyMoving, 0), OnTheMove, WeaponChoice.Off), null, ["MOTION"], ""),
            // a guided missile's damage never falls with range: WARNO's generation stops on one that does
            ["KINETIC"] = new(weapon => Piercing(weapon) && Has(Kinetic), weapon => Damage(weapon) == Kinetic,
                weapon => Set(Set(weapon, WeaponFileValues.DamageFamily, Kinetic), Falloff, Missile(weapon) ? None : KineticFalloff), null, ["HEAT", "TANDEM"], "Weapons.Traits.Needs.Piercing"),
            ["HEAT"] = new(weapon => Piercing(weapon) && Has(Shaped), weapon => Damage(weapon) == Shaped,
                weapon => Set(Set(weapon, WeaponFileValues.DamageFamily, Shaped), Falloff, None), null, ["KINETIC"], "Weapons.Traits.Needs.Piercing"),
            ["TANDEM"] = new(weapon => Damage(weapon) == Shaped, weapon => Is(weapon, Tandem, WeaponChoice.On), weapon => Set(weapon, Tandem, WeaponChoice.On),
                (weapon, _) => Set(weapon, Tandem, WeaponChoice.Off), [], "Weapons.Traits.Needs.ShapedCharge"),
            ["F&F"] = new(Missile, weapon => Is(weapon, FireAndForget, WeaponChoice.On), weapon => Set(weapon, FireAndForget, WeaponChoice.On),
                (weapon, _) => Set(weapon, FireAndForget, null), ["manual", "SACLOS", "semiAuto"], "Weapons.Traits.Needs.Missile"),
            ["manual"] = byHand, ["SACLOS"] = byHand, ["semiAuto"] = byHand,
            [Radar] = new(_ => true, weapon => Is(weapon, Guided, "Guidance_Radar"), weapon => Set(weapon, Guided, "Guidance_Radar"), (weapon, _) => Set(weapon, Guided, null), [AntiRadar], ""),
            [AntiRadar] = new(Missile, weapon => Is(weapon, Guided, "Guidance_AntiRadar"), weapon => Set(Set(weapon, Guided, "Guidance_AntiRadar"), FireAndForget, WeaponChoice.On),
                (weapon, _) => Set(Set(weapon, Guided, null), FireAndForget, null), [Radar, "manual", "SACLOS", "semiAuto"], "Weapons.Traits.Needs.Missile"),
            ["thermobaric"] = new(weapon => Exploding(weapon) && Has(Thermobaric), weapon => Damage(weapon) == Thermobaric, weapon => Set(weapon, WeaponFileValues.DamageFamily, Thermobaric),
                (weapon, own) => Set(weapon, WeaponFileValues.DamageFamily, Damage(own) is string family and not Thermobaric ? family : Explosive), [], "Weapons.Traits.Needs.Explosive"),
            // only an artillery shell's spread is corrected: the generation stops on another one with it
            ["CLGP"] = new(weapon => Is(weapon, "TirIndirect", WeaponChoice.On) && KindOf(weapon) is "" or "Artillerie", weapon => weapon.FileNumber(Spread) == GuidedSpread,
                weapon => Number(weapon, Spread, GuidedSpread), (weapon, own) => Number(weapon, Spread, own.FileNumber(Spread) is double had && had != GuidedSpread ? had : 0.7), [], "Weapons.Traits.Needs.Indirect"),
            ["OTA"] = new(_ => true, weapon => Is(weapon, TopArmor, WeaponChoice.On), weapon => Set(weapon, TopArmor, WeaponChoice.On), (weapon, _) => Set(weapon, TopArmor, null), [], ""),
            ["napalm"] = new(Exploding, weapon => weapon.FileValue(Fire)?.Contains("Napalm", StringComparison.Ordinal) == true,
                weapon => Set(Number(Set(weapon, Fire, Napalm), FireChance, 1), FireAnywhere, WeaponChoice.On),
                (weapon, own) =>
                {
                    bool had = own.FileValue(Fire)?.Contains("Napalm", StringComparison.Ordinal) == true;
                    Weapon without = Set(Set(weapon, Fire, had ? UsualFire : own.FileValue(Fire) ?? None), FireAnywhere, had ? null : own.FileValue(FireAnywhere));
                    double? chance = had ? 0.05 : own.FileNumber(FireChance);
                    return chance is double some ? Number(without, FireChance, some) : without.WithoutFileValue(FireChance);
                }, [], "Weapons.Traits.Needs.Explosive"),
            [SmokeShells] = new(Exploding, FiresSmoke, weapon => SmokeShell(weapon), (weapon, _) => Set(weapon, Smoke, None), [], "Weapons.Traits.Needs.Explosive"),
        };
    }

    // ---- Motion's accuracy ----

    private readonly Dictionary<string, double> shares = new(StringComparer.Ordinal);

    /// <summary>
    /// The accuracy on the move most weapons of a weapon's kind have for its standing accuracy: guns keep about four fifths of
    /// it, machine guns three fifths, bombs and air-to-air missiles all of it. In steps of five, as the game's mostly are, and
    /// whole where that is too coarse; never none for a weapon that hits anything standing.
    /// </summary>
    public double MovingAccuracy(Weapon weapon)
    {
        double standing = weapon.AccuracyStopped ?? 0, kept = standing * ShareKept(weapon);
        return standing <= 0 ? 0 : Math.Clamp(kept < 15 ? Math.Max(1, Math.Round(kept)) : Math.Round(kept / 5) * 5, 1, 100);
    }

    private double ShareKept(Weapon weapon)
    {
        foreach (string field in new[] { "MinMaxCategory", Kind })
        {
            if (weapon.FileValue(field) is not string kind) continue;
            string key = field + " " + kind;
            if (!shares.TryGetValue(key, out double share))
            {
                List<double> all = [.. game.Where(each => each.FileValue(field) == kind && each.FileValue(OnTheMove) == WeaponChoice.On && each.AccuracyStopped > 0 && each.AccuracyMoving > 0)
                    .Select(each => each.AccuracyMoving!.Value / each.AccuracyStopped!.Value).Order()];
                shares[key] = share = all.Count == 0 ? 0 : all[all.Count / 2];
            }
            if (share > 0) return Math.Min(1, share);
        }
        return 0.8;
    }
}
