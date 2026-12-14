using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The values WARNO v217301 took out of the ammunition are left out of the Weapon pane only when none of the game's
/// weapons has them; older WARNO files and Steel Division 2 keep them.
/// </summary>
public class WeaponValuesShownTests
{
    private static readonly Weapon Plain = new() { Descriptor = "$/GFX/Weapon/Ammo_Gun", File = "Ammunition.ndf", Name = "Gun" };

    [Fact]
    public void ValuesTakenOutAreLeftOutOnlyWhenNoWeaponHasThem()
    {
        Weapon[] newer = [Plain];
        Weapon[] older = [Plain, Plain.WithFileValue("AffecteParNombre", "True").WithFileValue("MaxAccelerationGRU", "800")];
        foreach (string field in new[] { "AffecteParNombre", "MaxAccelerationGRU" })
        {
            Assert.False(WeaponFileValues.IsShownIn(field, GameTitle.Warno, newer));
            Assert.True(WeaponFileValues.IsShownIn(field, GameTitle.Warno, older));
            Assert.True(WeaponFileValues.IsShownIn(field, GameTitle.SteelDivision2, newer));
        }
        Assert.True(WeaponFileValues.IsShownIn("ProjectileSpeedGRU", GameTitle.Warno, newer));
    }
}
