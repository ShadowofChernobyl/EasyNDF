namespace EasyNdf.Data.Weapons;

/// <summary>The limits a number has now, from the values beside it (<see cref="WeaponStat.LimitsNow"/>); null where it has none.</summary>
public sealed record NumberLimits
{
    /// <summary>The lowest it can be.</summary>
    public double? AtLeast { get; init; }

    /// <summary>What it must be more than.</summary>
    public double? Above { get; init; }

    /// <summary>The highest it can be.</summary>
    public double? AtMost { get; init; }

    /// <summary>What it must be less than.</summary>
    public double? Below { get; init; }

    /// <summary>What it must be a multiple of.</summary>
    public double? Step { get; init; }

    /// <summary>Whether 0 (none) is taken too.</summary>
    public bool OrZero { get; init; }

    /// <summary>Whether a number keeps the limits.</summary>
    public bool Allow(double value) => (OrZero && value == 0)
        || (!(value < AtLeast) && !(value <= Above) && !(value > AtMost) && !(value >= Below) && (Step is not double step || Math.Abs(value / step - Math.Round(value / step)) < 1e-6));
}
