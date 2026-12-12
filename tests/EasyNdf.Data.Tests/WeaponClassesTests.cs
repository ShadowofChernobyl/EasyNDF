using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

public class WeaponClassesTests
{
    [Theory]
    [InlineData("Ammo_FM_AK_74", WeaponCategory.SmallArms, WeaponClass.Rifle)]
    [InlineData("Ammo_PM_uzi", WeaponCategory.SmallArms, WeaponClass.SubMachineGun)]
    [InlineData("Ammo_SAW_RPK_74_5_56mm", WeaponCategory.SmallArms, WeaponClass.LightMachineGun)]
    [InlineData("Ammo_hmg_M2HB_12_7mm", WeaponCategory.MachineGun, WeaponClass.MachineGun)]
    [InlineData("Ammo_RocketInf_M72_LAW_66mm", WeaponCategory.Rocket, WeaponClass.RocketLauncher)]
    [InlineData("Ammo_Grenade_Satchel_Charge", WeaponCategory.SmallArms, WeaponClass.SatchelCharge)]
    [InlineData("Ammo_Grenade_SMOKE", WeaponCategory.Smoke, WeaponClass.SmokeGrenade)]
    [InlineData("Ammo_Grenade_Flashbang", WeaponCategory.SmallArms, WeaponClass.Grenade)]
    [InlineData("Ammo_SMOKE_Vehicle_Grenadex8", WeaponCategory.Smoke, WeaponClass.VehicleSmoke)]
    [InlineData("Ammo_DCA_2_canons_ZU_23_2_23mm", WeaponCategory.AntiAir, WeaponClass.AntiAirGun)]
    [InlineData("Ammo_AGM_AGM65B_Maverick", WeaponCategory.Air, WeaponClass.AirMissile)]
    public void A_weapon_is_the_kind_its_name_says(string descriptor, WeaponCategory category, WeaponClass expected) =>
        Assert.Equal(expected, WeaponClasses.Of(descriptor, category));

    [Fact]
    public void A_weapon_named_otherwise_goes_by_its_category_and_deaths_are_no_weapon()
    {
        Assert.Equal(WeaponClass.Gun, WeaponClasses.Of("Ammo_EZ_M256_DU", WeaponCategory.Gun));
        Assert.Equal(WeaponClass.Howitzer, WeaponClasses.Of("Ammunition_Obusier_155", WeaponCategory.Artillery));
        Assert.Null(WeaponClasses.Of("Ammo_Mort_Infanterie", WeaponCategory.SmallArms));
    }

    [Theory]
    [InlineData("Ammo_Breda_30_LMG", WeaponCategory.SmallArms, "WTYP_FMINF", WeaponClass.LightMachineGun)]
    [InlineData("Ammo_20_ItK40_VKT_20mm_AA", WeaponCategory.SmallArms, "WTYP_SPAAG", WeaponClass.AntiAirGun)]
    [InlineData("Ammo_MP40", WeaponCategory.SmallArms, "WTYP_SMG", WeaponClass.SubMachineGun)]
    [InlineData("Ammo_Breda_8mm_Vehicule", WeaponCategory.MachineGun, "WTYP_MGTK", WeaponClass.MachineGun)]
    [InlineData("Ammo_Hispano_II_20mm_Nose_AirSol", WeaponCategory.Air, "WTYP_GUNAI", WeaponClass.Autocannon)]
    // the game's word wins over a WARNO name word: SD2's MAS 36 is a rifle, its FM Chatellerault an LMG
    [InlineData("Ammo_MAS36_x3", WeaponCategory.SmallArms, "WTYP_RIFLE", WeaponClass.Rifle)]
    [InlineData("Ammo_FM_Chatellerault", WeaponCategory.SmallArms, "WTYP_FMINF", WeaponClass.LightMachineGun)]
    // a token not known goes by the category, as before
    [InlineData("Ammo_DT", WeaponCategory.MachineGun, "FIHDSUWKGP", WeaponClass.MachineGun)]
    public void A_Steel_Division_2_weapon_is_the_kind_its_description_token_says(string descriptor, WeaponCategory category, string token, WeaponClass expected) =>
        Assert.Equal(expected, WeaponClasses.Of(descriptor, category, token));

    [Fact]
    public void A_Steel_Division_2_grenade_with_no_token_goes_by_its_TypeArme() =>
        Assert.Equal(WeaponClass.Grenade, WeaponClasses.Of("Ammo_Stielhandgranate_24", WeaponCategory.Gun, "", "Grenade"));

    [Fact]
    public void Every_kind_but_vehicle_smoke_is_pictured_by_a_weapon()
    {
        foreach (WeaponClass kind in Enum.GetValues<WeaponClass>().Where(kind => kind != WeaponClass.VehicleSmoke))
            Assert.True(WeaponClasses.PicturedBy.ContainsKey(kind), kind.ToString());
    }

    [Theory]
    [InlineData(WeaponClass.LightMachineGun, "WTYP_FMINF", WeaponCategory.MachineGun)]
    [InlineData(WeaponClass.MachineGun, "WTYP_MGTK", WeaponCategory.MachineGun)]
    [InlineData(WeaponClass.AntiAirGun, "WTYP_SPAAG", WeaponCategory.AntiAir)]
    [InlineData(WeaponClass.Autocannon, "WTYP_AUTO", WeaponCategory.Autocannon)]
    [InlineData(WeaponClass.Autocannon, "WTYP_GUNAI", WeaponCategory.Air)]
    [InlineData(WeaponClass.RocketLauncher, "WTYP_BAZ", WeaponCategory.Rocket)]
    [InlineData(WeaponClass.Howitzer, "WTYP_HOW", WeaponCategory.Artillery)]
    [InlineData(WeaponClass.SubMachineGun, "WTYP_SMG", WeaponCategory.SmallArms)]
    public void A_weapon_the_game_names_is_in_the_tab_WARNOs_of_its_kind_are_in(WeaponClass kind, string token, WeaponCategory expected) =>
        Assert.Equal(expected, WeaponClasses.CategoryOf(kind, token));

    [Fact]
    public void An_AA_gun_firing_bullets_sorts_as_high_explosive_and_a_bazooka_as_a_rocket()
    {
        Assert.Equal(WeaponKind.HighExplosive, WeaponClasses.SortOf(WeaponClass.AntiAirGun, WeaponKind.SmallArms));
        Assert.Equal(WeaponKind.AntiArmor, WeaponClasses.SortOf(WeaponClass.AntiAirGun, WeaponKind.AntiArmor));
        Assert.Equal(WeaponKind.Rocket, WeaponClasses.SortOf(WeaponClass.RocketLauncher, WeaponKind.AntiArmor));
        Assert.Equal(WeaponKind.SmallArms, WeaponClasses.SortOf(WeaponClass.LightMachineGun, WeaponKind.SmallArms));
    }

    [Fact]
    public void Weapons_the_game_names_are_one_kind_only_when_named_alike()
    {
        Weapon Of(WeaponClass kind, bool named) => new() { Descriptor = "Ammo_" + kind, File = "Ammunition.ndf", Name = kind.ToString(), Kind = WeaponKind.SmallArms, Class = kind, ClassFromGame = named };
        Assert.False(LoadoutRules.SameKind(Of(WeaponClass.LightMachineGun, true), Of(WeaponClass.SubMachineGun, true)));
        Assert.True(LoadoutRules.SameKind(Of(WeaponClass.LightMachineGun, true), Of(WeaponClass.LightMachineGun, true)));
        // WARNO's: by sort, as before
        Assert.True(LoadoutRules.SameKind(Of(WeaponClass.LightMachineGun, false), Of(WeaponClass.SubMachineGun, false)));
    }
}
