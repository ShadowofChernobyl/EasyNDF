using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

public class UnitWeaponChecksTests
{
    private static string Unit(string part) =>
        "export Descriptor_Unit_X is TEntityDescriptor\n(\n    " + part + "\n    WeaponManager = $/GFX/Weapon/WeaponDescriptor_X\n    ValidOrders = ~/Descriptor_OrderAvailability_X\n)\n";

    private const string Weapons = "export WeaponDescriptor_X is TWeaponManagerModuleDescriptor\n(\n    BombTrajectoryConfig = $/GFX/Weapon/DefaultBombTrajectory\n    TMountedWeaponDescriptor\n    (\n        Ammunition = $/GFX/Weapon/Ammo_X\n    )\n)\n";

    private static string Shot(string kind, bool deploys = false) =>
        "export Ammo_X is TAmmunitionDescriptor\n(\n    ProjectileType = EProjectileType/" + kind + "\n" + (deploys ? "    HasDeploymentTime = True\n" : "") + ")\n";

    [Theory]
    [InlineData("Armor()", "Obus", false, null)]
    [InlineData("Armor()", "Obus", true, "CannotDeploy Ammo_X")]
    [InlineData("TWeaponDeploymentModuleDescriptor()", "Obus", true, null)]
    [InlineData("TWeaponDeploymentModuleDescriptor()", "Obus", false, "NothingToDeploy ")]
    [InlineData("AttackStrategiesDescriptorsSortedByPriority = [ DogfightAttackStrategyDescriptor, BombAttackStrategyDescriptor ]", "Obus", false, "CannotAttack BombAttackStrategyDescriptor")]
    [InlineData("AttackStrategiesDescriptorsSortedByPriority = [ DogfightAttackStrategyDescriptor, BombAttackStrategyDescriptor ]", "Bombe", false, null)]
    [InlineData("THelicopterMovementModuleDescriptor()", "Artillerie", false, "ArcOnAircraft Ammo_X")]
    [InlineData("AirplaneMovementDescriptor()", "Grenade", false, "ArcOnAircraft Ammo_X")]
    [InlineData("AirplaneMovementDescriptor()", "Bombe", false, null)]
    public void A_unit_and_its_weapons_fit_each_other(string part, string kind, bool deploys, string? found) =>
        Assert.Equal(found, UnitWeaponChecks.Find(Unit(part), Weapons, [Shot(kind, deploys)], null).Select(problem => problem.Fault + " " + problem.About).SingleOrDefault());

    [Theory]
    [InlineData("MaximumRangeGRU = 1500", "Obus", true)]
    [InlineData("MaximumRangeGRU = 1450", "Obus", false)]
    // the longest of its ranges counts, and a bomb is not one it fires on the way round
    [InlineData("MaximumRangeGRU = 0\n    MaximumRangeAirplaneGRU = 4000", "GuidedMissile", true)]
    [InlineData("MaximumRangeGRU = 0", "Bombe", true)]
    public void A_plane_that_circles_its_target_needs_weapons_that_reach_as_far_as_its_circle(string range, string kind, bool fits)
    {
        string gunship = Unit("AgilityRadiusGRU = 1500\n    AttackStrategiesDescriptorsSortedByPriority = [ TRotateAroundAttackStrategyDescriptor ( Policy = EAirplaneRotateAroundPolicy/TurnLeft ) ]");
        string gun = Shot(kind).Replace("(\n", "(\n    " + range + "\n", StringComparison.Ordinal);
        Assert.Equal(fits ? [] : [UnitWeaponFault.RangeInsideCircle], UnitWeaponChecks.Find(gunship, Weapons, [gun], null).Select(problem => problem.Fault));
    }

    [Theory]
    [InlineData("Bombe", 1, true)]
    [InlineData("Obus", 1, false)]
    [InlineData("Bombe", 2, false)]
    public void A_bomb_turret_holds_one_bomb(string kind, int weapons, bool fits)
    {
        string mount = "TMountedWeaponDescriptor\n(\n    Ammunition = $/GFX/Weapon/Ammo_X\n)\n";
        string loadout = "export WeaponDescriptor_X is TWeaponManagerModuleDescriptor\n(\n    BombTrajectoryConfig = $/GFX/Weapon/DefaultBombTrajectory\nTTurretBombardierDescriptor\n(\n" + string.Concat(Enumerable.Repeat(mount, weapons)) + ")\nTTurretUnitDescriptor\n(\n" + mount + ")\n)\n";
        Assert.Equal(fits ? [] : [UnitWeaponFault.BombTurret], UnitWeaponChecks.Find("", loadout, [Shot(kind)], null).Select(problem => problem.Fault));
    }

    [Fact]
    public void A_bomb_needs_a_loadout_that_says_how_its_bombs_fall()
    {
        string tank = Weapons.Replace("    BombTrajectoryConfig = $/GFX/Weapon/DefaultBombTrajectory\n", "", StringComparison.Ordinal);
        Assert.Equal(["NoBombTrajectory Ammo_X"], UnitWeaponChecks.Find("", tank, [Shot("Bombe")], null).Select(problem => problem.Fault + " " + problem.About));
        Assert.Empty(UnitWeaponChecks.Find("", Weapons, [Shot("Bombe")], null));
        Assert.Empty(UnitWeaponChecks.Find("", tank, [Shot("Obus")], null));
    }

    [Fact]
    public void A_unit_with_the_artillery_order_needs_artillery()
    {
        const string orders = "Descriptor_OrderAvailability_X is [EOrderType/Stop, EOrderType/AIManageArtillery_Focus, EOrderType/AIStop]\n";
        Assert.Empty(UnitWeaponChecks.Find(Unit(""), Weapons, [Shot("Artillerie")], orders));
        Assert.Equal(UnitWeaponFault.NoArtillery, Assert.Single(UnitWeaponChecks.Find(Unit(""), Weapons, [Shot("Obus")], orders)).Fault);
        Assert.Empty(UnitWeaponChecks.Find(Unit(""), Weapons, [Shot("Obus")], "Descriptor_OrderAvailability_X is [EOrderType/Stop]\n"));
    }

    [Theory]
    [InlineData("TTurretTwoAxisDescriptor", 1, 0.5, -0.1, 0, true)]
    [InlineData("TTurretTwoAxisDescriptor", 0, 0.5, -0.1, 0, true)]
    [InlineData("TTurretTwoAxisDescriptor", 1, 0, -0.1, 0, false)]
    [InlineData("TTurretTwoAxisDescriptor", 1, 0.5, 0, 0, false)]
    [InlineData("TTurretTwoAxisDescriptor", 1, 0.5, 0, 0.1, true)]
    [InlineData("TTurretTwoAxisDescriptor", 1, 0.5, 0, 0.6, false)]
    [InlineData("TTurretUnitDescriptor", 1, 0.5, 0, 0, true)]
    [InlineData("TTurretUnitDescriptor", 1, 0, 0, 0, false)]
    [InlineData("TTurretUnitDescriptor", 1, 1.5707963267948966, -1.5707963267948966, 0, true)]
    [InlineData("TTurretUnitDescriptor", 1, 1.5708, 0, 0, false)]
    [InlineData("TTurretTwoAxisDescriptor", 1, 2.5, -2, 0, true)]
    [InlineData("TTurretUnitDescriptor", 0, 0.5, -0.1, 0, false)]
    [InlineData("TTurretUnitDescriptor", 7, 0.5, -0.1, 0, false)]
    public void A_turret_must_have_somewhere_to_aim(string kind, double arc, double up, double down, double rest, bool fits)
    {
        string text = FormattableString.Invariant($"export WeaponDescriptor_X is TWeaponManagerModuleDescriptor\n(\n{kind}\n(\n    AngleRotationMax = {arc}\n    AngleRotationMaxPitch = {up}\n    AngleRotationMinPitch = {down}\n    AngleRotationBasePitch = {rest}\n    YulBoneOrdinal = 2\n)\n)\n");
        Assert.Equal(fits ? [] : [("WeaponDescriptor_X", 2)], UnitWeaponChecks.BadAims(text));
        // one set on another turret aims as it likes, as the Avenger's machine gun does
        if (kind == LoadoutRules.TurningTurret) Assert.Empty(UnitWeaponChecks.BadAims(text.Replace("    YulBone", "    MasterTurretYulBoneOrdinal = 1\n    YulBone", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_turret_set_on_another_needs_it()
    {
        static string Turret(int part, int? master) => "TTurretTwoAxisDescriptor\n(\n" + (master is null ? "" : "    MasterTurretYulBoneOrdinal = " + master + "\n") + "    YulBoneOrdinal = " + part + "\n)\n";
        static string Loadout(params string[] turrets) => "export WeaponDescriptor_X is TWeaponManagerModuleDescriptor\n(\n" + string.Concat(turrets) + ")\n";
        Assert.Empty(UnitWeaponChecks.LostMasters(Loadout(Turret(1, null), Turret(4, 1))));
        Assert.Equal(new LostMasterTurret("WeaponDescriptor_X", 4, 1), Assert.Single(UnitWeaponChecks.LostMasters(Loadout(Turret(4, 1)))));
    }
}
