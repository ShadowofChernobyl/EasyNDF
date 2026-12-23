using System.Globalization;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Rules;
using static EasyNdf.Data.Units.NdfValues;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// A guided missile's speed and acceleration. Older WARNO and Steel Division 2 write them in the ammunition
/// (ProjectileSpeedGRU, MaxAccelerationGRU). From WARNO v217301 on they are only in the missile it fires
/// (MissileDescriptors.ndf), in its movement module's DefaultConfig (MaxSpeedGRU, MaxAccelerationGRU), which the old
/// ammunition values always equalled. The Armory then reads them there, under the ammunition's names, and a change is
/// written there, on DefaultConfig only.
/// </summary>
public static class MissileSpeeds
{
    /// <summary>The file the missiles are in.</summary>
    public const string File = "MissileDescriptors.ndf";

    /// <summary>The ammunition's names for the speed and acceleration, which the Weapon pane's values go by.</summary>
    public const string Speed = "ProjectileSpeedGRU", Acceleration = "MaxAccelerationGRU";

    /// <summary>The missile's config they are read from and written to.</summary>
    public const string Config = "DefaultConfig";

    /// <summary>The two values, by the ammunition's names.</summary>
    public static IReadOnlyList<string> Fields { get; } = [Speed, Acceleration];

    /// <summary>Whether a Weapon pane value is the speed or the acceleration.</summary>
    public static bool IsField(string field) => field is Speed or Acceleration;

    /// <summary>The missile's property a value is written to: "DefaultConfig > MaxSpeedGRU".</summary>
    public static string Target(string field) =>
        Config + ActionApplier.PathSeparator + (field == Speed ? "MaxSpeedGRU" : "MaxAccelerationGRU");

    /// <summary>The missile's descriptor named by an ammunition's MissileDescriptor: "~/Descriptor_Missile_X" is "Descriptor_Missile_X".</summary>
    public static string DescriptorOf(string reference) => reference[(reference.LastIndexOf('/') + 1)..];

    /// <summary>
    /// A missile's speed and acceleration as its DefaultConfig writes them, under the ammunition's names; empty when it
    /// has no DefaultConfig.
    /// </summary>
    public static Dictionary<string, string> Read(ObjectValue missile)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Find(missile, Config) is not ObjectValue config) return values;
        if (Own(config, "MaxSpeedGRU") is ScalarValue speed) values[Speed] = speed.Text;
        if (Own(config, "MaxAccelerationGRU") is ScalarValue acceleration) values[Acceleration] = acceleration.Text;
        return values;
    }

    /// <summary>
    /// A weapon with its missile's speed and acceleration, when its ammunition has neither (WARNO v217301 on); the
    /// weapon as it is when its ammunition has them, or it fires no missile, or the missile is not found.
    /// </summary>
    /// <param name="weapon">The weapon, as read from its ammunition.</param>
    /// <param name="missiles">The missiles' values (<see cref="Read"/>), by descriptor.</param>
    public static Weapon WithMissileValues(Weapon weapon, IReadOnlyDictionary<string, Dictionary<string, string>> missiles)
    {
        if (!NeedsMissile(weapon) || !missiles.TryGetValue(DescriptorOf(weapon.Missile!), out Dictionary<string, string>? values) || values.Count == 0) return weapon;
        var fileValues = new Dictionary<string, string>(weapon.FileValues, StringComparer.Ordinal);
        foreach ((string field, string written) in values) fileValues[field] = written;
        return weapon with { FileValues = fileValues, SpeedInMissile = true };
    }

    /// <summary>
    /// A weapon the mod gave another missile, with that missile's speed and acceleration in place of the old one's:
    /// they are the missile's own, so any other weapon that fires it has them; a weapon that had none (made a guided
    /// missile) has its first one's. The weapon as it is when its missile is still its own, or no weapon among those given fires the new one.
    /// </summary>
    /// <param name="weapon">The weapon as changed.</param>
    /// <param name="before">The weapon before the change.</param>
    /// <param name="weapons">The weapons to look among.</param>
    public static Weapon WithNewMissile(Weapon weapon, Weapon before, IEnumerable<Weapon> weapons)
    {
        if (!(weapon.SpeedInMissile || before.Missile is null) || weapon.Missile is not string missile || before.Missile == missile) return weapon;
        string descriptor = DescriptorOf(missile);
        if (weapons.FirstOrDefault(each => each.SpeedInMissile && each.Missile is string other && DescriptorOf(other) == descriptor) is not Weapon firing) return weapon;
        var fileValues = new Dictionary<string, string>(weapon.FileValues, StringComparer.Ordinal);
        foreach (string field in Fields)
            if (firing.FileValue(field) is string written) fileValues[field] = written;
            else fileValues.Remove(field);
        return weapon with { FileValues = fileValues, SpeedInMissile = true };
    }

    /// <summary>Whether a weapon's speed and acceleration are to be read from its missile: it fires one, and its ammunition has neither.</summary>
    public static bool NeedsMissile(Weapon weapon) =>
        weapon.Missile is not null && weapon.FileValue(Speed) is null && weapon.FileValue(Acceleration) is null;

    /// <summary>
    /// Why the speed or acceleration of a weapon kept in its missile cannot be changed, as a text key; null when it can
    /// (or the value is not one of them, or is kept in the ammunition). A copy fires its original's missile, and so
    /// does any other weapon of the game firing the same one: a change would change them too.
    /// </summary>
    /// <param name="weapon">The weapon.</param>
    /// <param name="field">The value.</param>
    /// <param name="isCopy">Whether the weapon is a copy the mod adds.</param>
    /// <param name="game">The game's weapons, before the mod's changes.</param>
    public static string? WhyNotChanged(Weapon weapon, string field, bool isCopy, IEnumerable<Weapon> game)
    {
        if (!IsField(field) || !weapon.SpeedInMissile || weapon.Missile is not string missile) return null;
        if (isCopy) return "Weapons.Pane.Off.CopyMissile";
        string descriptor = DescriptorOf(missile);
        return game.Any(each => each.Descriptor != weapon.Descriptor && each.Missile is string other && DescriptorOf(other) == descriptor) ? "Weapons.Pane.Off.SharedMissile" : null;
    }

    /// <summary>A value as the missile writes it: whole numbers without a point, as the game's are.</summary>
    public static string Written(double value) => value == Math.Floor(value) && Math.Abs(value) < long.MaxValue
        ? ((long)value).ToString(CultureInfo.InvariantCulture)
        : value.ToString("0.0##############", CultureInfo.InvariantCulture);
}
