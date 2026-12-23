namespace EasyNdf.Data.Weapons;

/// <summary>
/// The values of a WARNO weapon that go with its kind of projectile or a switch, as generation stops on one without the
/// other (<see cref="WeaponLimits"/>): an artillery shell needs an arc, a guided missile the missile it fires, a bomb has no speed and falls. Choosing the kind
/// changes them too, each only when the new kind does not take the value the weapon has: back to the weapon's own where
/// that fits, else to 0 where the kind has none, else to the value most of the game's weapons of the kind have.
/// </summary>
public static class WeaponPartners
{
    private const string Kind = "ProjectileType", Bomb = "Bombe", Missile = "GuidedMissile", Artillery = "Artillerie";

    private const string Indirect = "TirIndirect", Evolution = "DamageTypeEvolutionOverRangeDescriptor", Reflex = "TirReflexe", Fired = "MissileDescriptor", None = "nil";

    /// <summary>The numbers that go with the kind of projectile.</summary>
    private static readonly string[] Numbers = [WeaponFileValues.Arc, MissileSpeeds.Speed, "CorrectedShotDispersionMultiplier", WeaponField.DispersionFar];

    /// <summary>Whether a choice given is one its weapon's ammunition is given though it has no such value: the missile of a weapon made a guided one.</summary>
    internal static bool Adds(WeaponValues values, string field) => field == Fired && values.Chosen(Kind) is string kind && WeaponLimits.KindOf(kind) == Missile;

    /// <summary>What a kind of projectile does with a number.</summary>
    private enum Need { Any, Zero, AboveZero }

    /// <summary>Gives a weapon's changes a switch or choice, with the values that go with it.</summary>
    /// <param name="values">The mod's changes to the weapon.</param>
    /// <param name="own">The weapon without them.</param>
    /// <param name="field">The switch or choice (<see cref="WeaponChoice"/>).</param>
    /// <param name="written">The value chosen, as the file writes it.</param>
    /// <param name="game">The game's weapons, whose values are taken.</param>
    public static void Choose(WeaponValues values, Weapon own, string field, string written, IReadOnlyList<Weapon> game)
    {
        string kindBefore = KindOf(values.Over(own));
        values.Choose(field, written == own.FileValue(field) ? null : written);
        if (field == WeaponChoice.NoReflexOnPriority && written == WeaponChoice.On && values.Over(own).FileValue(Reflex) == WeaponChoice.Off)
            values.Choose(Reflex, own.FileValue(Reflex) == WeaponChoice.On ? null : WeaponChoice.On);
        if (field != Kind) return;

        // what the kind before brought along goes with it
        foreach (string number in Numbers)
            if (values.Given(number) is double given && given == Brought(number, kindBefore, own, game)) values.Give(number, null);
        if (kindBefore == Bomb && values.Chosen(Indirect) == WeaponChoice.On) values.Choose(Indirect, null);
        if (kindBefore == Missile && values.Chosen(Evolution) == None) values.Choose(Evolution, null);
        if (KindOf(own) != Missile && values.Chosen(Fired) is not null) values.Choose(Fired, null);

        string kind = KindOf(values.Over(own));
        foreach (string number in Numbers)
        {
            bool Fits() => NeedOf(number, kind, values.Over(own), game) switch
            {
                Need.Zero => !(WeaponStat.Of(number)!.Read(values.Over(own)) > 0),
                Need.AboveZero => WeaponStat.Of(number)!.Read(values.Over(own)) > 0,
                _ => true,
            };
            if (Fits()) continue;
            values.Give(number, null);
            if (!Fits()) values.Give(number, Brought(number, kind, own, game));
        }
        if (kind == Missile && values.Over(own).FileValue(Fired) is (null or None))
            values.Choose(Fired, game.Where(each => KindOf(each) == Missile).Select(each => each.FileValue(Fired)).Where(missile => missile is not (null or None))
                .GroupBy(missile => missile).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).FirstOrDefault()?.Key);
        Weapon now = values.Over(own);
        if (kind == Bomb && now.FileValue(Indirect) == WeaponChoice.Off) values.Choose(Indirect, own.FileValue(Indirect) == WeaponChoice.On ? null : WeaponChoice.On);
        if (kind == Missile && now.FileValue(Evolution) is string evolution && evolution != None) values.Choose(Evolution, own.FileValue(Evolution) == None ? null : None);
    }

    private static string KindOf(Weapon weapon) => WeaponLimits.KindOf(weapon.FileValue(Kind) ?? "");

    private static Need NeedOf(string number, string kind, Weapon weapon, IReadOnlyList<Weapon> game) => number switch
    {
        WeaponFileValues.Arc => WeaponLimits.Arcing.Contains(kind) ? Need.AboveZero : Need.Zero,
        // a guided missile's speed is in its missile, unless the game's files are older
        MissileSpeeds.Speed => weapon.SpeedInMissile ? Need.Any : WeaponLimits.WithSpeed.Contains(kind) ? Need.AboveZero : WeaponLimits.WithoutSpeed.Contains(kind) ? Need.Zero
            : kind == Missile && game.Any(each => each.SpeedInMissile) ? Need.Zero : Need.Any,
        WeaponField.DispersionFar => kind == Artillery ? Need.AboveZero : Need.Any,
        _ => kind == Artillery ? Need.Any : Need.Zero,
    };

    /// <summary>The number a kind of projectile brings along: 0 where it takes none, else the one most of the game's weapons of the kind have; null where it takes any.</summary>
    private static double? Brought(string number, string kind, Weapon weapon, IReadOnlyList<Weapon> game) => NeedOf(number, kind, weapon.OfKind(kind), game) switch
    {
        Need.Zero => 0,
        Need.AboveZero => game.Where(each => KindOf(each) == kind).Select(each => WeaponStat.Of(number)!.Read(each)).OfType<double>().Where(value => value > 0)
            .GroupBy(value => value).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).Select(group => (double?)group.Key).FirstOrDefault(),
        _ => null,
    };
}
