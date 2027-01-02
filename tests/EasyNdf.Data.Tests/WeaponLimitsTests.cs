using EasyNdf.Data.Game;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>The weapon values WARNO's generation stops on, each found by itself; the same as the game's own answer for each.</summary>
public class WeaponLimitsTests
{
    private const string Gun = """
        Ammo_Gun is TAmmunitionDescriptor
        (
            Name = "GUN"
            ProjectileType = EProjectileType/Obus
            MinimumRangeGRU = 35
            MaximumRangeGRU = 1925
            MinimumRangeAirplaneGRU = 0
            MaximumRangeAirplaneGRU = 0
            AngleDispersion = 0.0
            DispersionAtMaxRangeGRU = 106
            RadiusSplashPhysicalDamagesGRU = 4
            TimeBetweenTwoSalvos = 6.5
            SupplyCost = 15.0
            AffichageMunitionParSalve = 1
            CorrectedShotDispersionMultiplier = 0.0
            ShotsCountPerSalvo = 4
            SimultaneousShotsCount = 1
            TimeBetweenTwoShots = 0.3 // seconds
            TimeBetweenTwoSalvos_Min = -1
            TimeBetweenTwoSalvos_Max = -1
            CanShootOnPosition = True
            NbSalvosShootOnPosition = 3
            TirIndirect = False
            TirReflexe = True
            ReflexShotDisabledIfPriorityTarget = True
            ProjectileSpeedGRU = 1767
            DamageTypeEvolutionOverRangeDescriptor = nil
        )
        """;

    [Theory]
    [InlineData("", null)]
    [InlineData("MinimumRangeGRU = 1925", "MinimumRangeGRU Below MaximumRangeGRU")]
    [InlineData("MinimumRangeAirplaneGRU = 500", null)]
    [InlineData("AngleDispersion = 0.8", "AngleDispersion Between ")]
    [InlineData("AngleDispersion = 0.785398", null)]
    [InlineData("CorrectedShotDispersionMultiplier = 1.0", "CorrectedShotDispersionMultiplier Below , CorrectedShotDispersionMultiplier ZeroWith ProjectileType")]
    [InlineData("SimultaneousShotsCount = 5", "SimultaneousShotsCount AtMost ShotsCountPerSalvo")]
    [InlineData("TimeBetweenTwoShots = 0.15", "TimeBetweenTwoShots Step ")]
    [InlineData("TimeBetweenTwoShots = 0.7", null)]
    [InlineData("TimeBetweenTwoShots = 0.0", null)]
    [InlineData("TimeBetweenTwoSalvos_Min = 2.0", "TimeBetweenTwoSalvos_Min AtMost TimeBetweenTwoSalvos_Max")]
    [InlineData("TimeBetweenTwoSalvos_Max = 5.0", null)]
    [InlineData("CanShootOnPosition = False", "NbSalvosShootOnPosition ZeroWith CanShootOnPosition")]
    [InlineData("NbSalvosShootOnPosition = 0", "NbSalvosShootOnPosition AboveZeroWith CanShootOnPosition")]
    [InlineData("TirReflexe = False", "ReflexShotDisabledIfPriorityTarget OffWith TirReflexe")]
    [InlineData("TirIndirect = True", null)]
    [InlineData("TimeBetweenTwoSalvos = 0.0", "TimeBetweenTwoSalvos AtLeast ")]
    [InlineData("TimeBetweenTwoSalvos = 0.2", "TimeBetweenTwoShots AtMost TimeBetweenTwoSalvos")]
    [InlineData("TimeBetweenTwoSalvos = 0.3", null)]
    [InlineData("SupplyCost = 0.0", "SupplyCost AtLeast ")]
    [InlineData("SupplyCost = 4000.0", null)]
    [InlineData("SupplyCost = 4001.0", "SupplyCost AtMost ")]
    [InlineData("DispersionAtMaxRangeGRU = 0", null)]
    [InlineData("AffichageMunitionParSalve = 0", "AffichageMunitionParSalve AboveZero ")]
    [InlineData("RadiusSplashPhysicalDamagesGRU = 3000", "RadiusSplashPhysicalDamagesGRU Below ")]
    [InlineData("ProjectileSpeedGRU = 1324.5 /*Increased by 1.5x; Original Value: 883*/", null)]
    [InlineData("TimeBetweenTwoSalvos_Min = 2.0 // was -1", "TimeBetweenTwoSalvos_Min AtMost TimeBetweenTwoSalvos_Max")]
    [InlineData("ProjectileType = EProjectileType/Artillerie", "PitchForParabolic AboveZeroWith ProjectileType")]
    [InlineData("ProjectileType = EProjectileType/Bombe", "ProjectileSpeedGRU ZeroWith ProjectileType, TirIndirect OnWith ProjectileType")]
    [InlineData("ProjectileType = EProjectileType/GuidedMissile", "MissileDescriptor ChosenWith ProjectileType, ProjectileSpeedGRU ZeroWith ProjectileType")]
    [InlineData("ProjectileSpeedGRU = 0", "ProjectileSpeedGRU AboveZeroWith ProjectileType")]
    [InlineData("DamageTypeEvolutionOverRangeDescriptor = ~/Evolution_AP", null)]
    public void Each_value_the_game_refuses_is_found_and_no_other(string line, string? expected)
    {
        string text = line == "" ? Gun : System.Text.RegularExpressions.Regex.Replace(Gun, @"(?m)^(\s*)" + line.Split(' ')[0] + @" = [^\r\n]*", "$1" + line);
        Assert.Equal(expected?.Split(", ") ?? [], WeaponLimits.Find(text).Select(broken => broken.Property + " " + broken.Limit + " " + broken.Other));
    }

    [Theory]
    [InlineData("CanShootOnPosition", "True", null, "1")]
    [InlineData("CanShootOnPosition", "True", 4.0, "4")]
    [InlineData("CanShootOnPosition", "False", null, null)]
    [InlineData("TirReflexe", "False", null, null)]
    public void A_switch_takes_its_partner_along_in_a_change_and_in_a_copy(string field, string written, double? salvos, string? expected)
    {
        // Fire Position on is tried on a gun without it, the others on one with it
        bool turnedOn = written == "True";
        string text = turnedOn ? Gun.Replace("CanShootOnPosition = True", "CanShootOnPosition = False").Replace("    NbSalvosShootOnPosition = 3\n", "").Replace("    NbSalvosShootOnPosition = 3\r\n", "") : Gun;
        var values = new Dictionary<string, string> { ["CanShootOnPosition"] = turnedOn ? "False" : "True", ["TirReflexe"] = "True", ["ReflexShotDisabledIfPriorityTarget"] = "True" };
        if (!turnedOn) values["NbSalvosShootOnPosition"] = "3";
        var gun = new Weapon { Descriptor = "Ammo_Gun", File = "Ammunition.ndf", Name = "Gun", FileValues = values };
        var edit = new WeaponEdit { Descriptor = gun.Descriptor };
        var copy = new ModWeapon { Descriptor = "Ammo_EZ_Gun", MadeFrom = gun.Descriptor, File = gun.File, Name = "Copy" };
        foreach (WeaponValues changed in new WeaponValues[] { edit, copy })
        {
            changed.Choose(field, written);
            if (salvos is not null) changed.Give("NbSalvosShootOnPosition", salvos);
        }
        foreach (Mod mod in new[] { new Mod { WeaponEdits = [edit] }, new Mod { Weapons = [copy] } })
        {
            var engine = new Engine.NdfEngine();
            engine.Load(text);
            Engine.Rules.RunResult result = engine.Run(Engine.Mods.RuleLoading.LoadForEngine(Divisions.DivisionChangeRules.ForFile(
                WeaponChangeRules.For(mod, [gun], new Languages.TextCatalog(), loadout => loadout), "Ammunition.ndf")), new Engine.Rules.RunOptions());
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            Assert.Empty(WeaponLimits.Find(result.Text!));
            string made = result.Text![result.Text!.IndexOf(mod.Weapons.Count > 0 ? "Ammo_EZ_Gun is" : "Ammo_Gun is", StringComparison.Ordinal)..];
            if (field == "CanShootOnPosition")
                Assert.Equal(expected, System.Text.RegularExpressions.Regex.Match(made.Split("\n)")[0], @"NbSalvosShootOnPosition\s*=\s*(\d+)") is { Success: true } match ? match.Groups[1].Value : null);
        }
        Assert.Equal(field == "CanShootOnPosition" ? expected : "3", edit.Apply(gun).FileValue("NbSalvosShootOnPosition"));
    }

    private const string SteelDivisionGun = """
        export Ammo_Gun is TAmmunitionDescriptor
        (
            ProjectileType = EProjectileType/Obus
            TempsEntreDeuxTirs = 0.25
            PorteeMaximale = ((8000) * Metre)
            PorteeMinimaleTBA = ((0) * Metre)
            PorteeMaximaleTBA = ((0) * Metre)
            PorteeMinimale = ((0) * Metre)
            DispersionAtMaxRange = ((0) * Metre)
            AngleDispersion = 0.01
            TempsEntreDeuxSalves = 6.5
            TempsEntreDeuxSalves_Min = -1.0
            TempsEntreDeuxSalves_Max = -1.0
            NbTirParSalves = 1
            NbrProjectilesSimultanes = 2
            MissileDescriptor = nil
            SupplyCost = 0
            AffichageMunitionParSalve = 0
        )
        """;

    /// <summary>Each of WARNO's limits tried on Steel Division 2's generator: it has these, and takes the others (shots at once, steps of a tenth, no supply, no shots shown).</summary>
    [Theory]
    [InlineData("", null)]
    [InlineData("PorteeMinimale = ((8000) * Metre)", "MinimumRangeGRU Below MaximumRangeGRU 8000")]
    [InlineData("PorteeMinimaleTBA = ((500) * Metre)", null)]
    [InlineData("AngleDispersion = 0.2", null)]
    [InlineData("AngleDispersion = 0.3", "AngleDispersion Between  0.2")]
    [InlineData("TempsEntreDeuxSalves_Min = 2.0", "TimeBetweenTwoSalvos_Min AtMost TimeBetweenTwoSalvos_Max -1.0")]
    [InlineData("TempsEntreDeuxSalves_Max = 0.1", null)]
    [InlineData("TempsEntreDeuxSalves = 0.0", "TimeBetweenTwoSalvos AboveZero  0")]
    [InlineData("TempsEntreDeuxTirs = 7.0", "TimeBetweenTwoShots AtMost TimeBetweenTwoSalvos 6.5")]
    [InlineData("TempsEntreDeuxTirs = 6.5", null)]
    [InlineData("ProjectileType = EProjectileType/Artillerie", "DispersionAtMaxRangeGRU AboveZero  0")]
    [InlineData("ProjectileType = EProjectileType/GuidedMissile", "MissileDescriptor ChosenWith ProjectileType EProjectileType/GuidedMissile")]
    public void Each_value_Steel_Division_2_refuses_is_found_and_no_other(string line, string? expected)
    {
        string text = line == "" ? SteelDivisionGun : System.Text.RegularExpressions.Regex.Replace(SteelDivisionGun, @"(?m)^(\s*)" + line.Split(' ')[0] + @" = [^\r\n]*", "$1" + line);
        Assert.Equal(expected is null ? [] : [expected], WeaponLimits.FindInSteelDivision(text).Select(broken => broken.Property + " " + broken.Limit + " " + broken.Other + " " + broken.OtherValue));
    }

    /// <summary>A reload from 0.1 to 0.2 s with a shot every 0.25 s: refused, unless the shots have a range of their own.</summary>
    [Fact]
    public void Steel_Division_2s_shortest_reload_leaves_room_for_a_shot()
    {
        string ranged = SteelDivisionGun.Replace("TempsEntreDeuxSalves_Min = -1.0", "TempsEntreDeuxSalves_Min = 0.1").Replace("TempsEntreDeuxSalves_Max = -1.0", "TempsEntreDeuxSalves_Max = 0.2");
        BrokenWeaponLimit broken = Assert.Single(WeaponLimits.FindInSteelDivision(ranged));
        Assert.Equal(("TimeBetweenTwoShots", "TimeBetweenTwoSalvos_Min", "0.1"), (broken.Property, broken.Other, broken.OtherValue));
        Assert.Empty(WeaponLimits.FindInSteelDivision(ranged.Replace("TempsEntreDeuxTirs = 0.25", "TempsEntreDeuxTirs = 0.25\n    TempsEntreDeuxTirs_Min = 0.1\n    TempsEntreDeuxTirs_Max = 0.2")));
    }

    /// <summary>Where the game is installed: none of its own weapons breaks one.</summary>
    [Fact]
    public void Steel_Division_2s_own_weapons_keep_their_limits()
    {
        const string file = @"E:\Steel Division 2\Mods\Test Mod\GameData\Generated\Gameplay\Gfx\Ammunition.ndf";
        if (File.Exists(file)) Assert.Empty(WeaponLimits.FindInSteelDivision(File.ReadAllText(file)));
    }

    [Theory]
    [InlineData("TimeBetweenTwoShots", "7", false)]
    [InlineData("TimeBetweenTwoShots", "0.25", true)]
    [InlineData("TimeBetweenTwoSalvos", "0.1", false)]
    [InlineData("TimeBetweenTwoSalvos", "0", false)]
    [InlineData("TimeBetweenTwoSalvos", "1", true)]
    [InlineData("AngleDispersion", "0.3", false)]
    [InlineData("AngleDispersion", "0.2", true)]
    [InlineData("AffichageMunitionParSalve", "0", true)]
    public void The_pane_takes_only_numbers_Steel_Division_2_does(string property, string typed, bool taken)
    {
        var gun = new Weapon
        {
            Descriptor = "Ammo_Gun", File = "Ammunition.ndf", Name = "Gun", Reload = 6.5,
            FileValues = new Dictionary<string, string> { ["TimeBetweenTwoShots"] = "0.25", ["AngleDispersion"] = "0.01", ["AffichageMunitionParSalve"] = "1", ["ProjectileType"] = "EProjectileType/Obus" },
        };
        Assert.Equal(taken, WeaponStat.All.First(stat => stat.Target == property).ValueOf(typed, gun, null, game: GameTitle.SteelDivision2) is not null);
    }

    [Fact]
    public void An_artillery_shell_needs_a_spread_at_its_longest_range()
    {
        string shell = Gun.Replace("EProjectileType/Obus", "EProjectileType/Artillerie").Replace("TirIndirect = False", "PitchForParabolic = 0.7");
        Assert.Empty(WeaponLimits.Find(shell));
        Assert.Equal(("DispersionAtMaxRangeGRU", WeaponLimit.AboveZero), Assert.Single(WeaponLimits.Find(shell.Replace("DispersionAtMaxRangeGRU = 106", "DispersionAtMaxRangeGRU = 0"))) is var broken ? (broken.Property, broken.Limit) : default);
    }

    [Theory]
    [InlineData("UnitConcealmentBonus = 0.0", true)]
    [InlineData("UnitConcealmentBonus = 0", true)]
    [InlineData("SupplyCapacity = 0.0 /* was 500 */", true)]
    [InlineData("UnitConcealmentBonus = 0.5", false)]
    [InlineData("SupplyCapacity = 500.0", false)]
    public void A_unit_needs_some_stealth_and_a_supply_unit_some_supply(string line, bool found) =>
        Assert.Equal(found, WeaponLimits.FindUnitsAtZero("export Descriptor_Unit_X is TEntityDescriptor\n(\n    " + line + "\n)\n").Count == 1);

    [Fact]
    public void A_missile_must_move()
    {
        const string missile = "export Descriptor_Missile_X is TEntityDescriptor\n(\n    MaxSpeedGRU = 0\n    MaxAccelerationGRU = 350\n)\n";
        Assert.Equal((MissileSpeeds.Speed, WeaponLimit.AboveZero), Assert.Single(WeaponLimits.FindInMissiles(missile)) is var broken ? (broken.Property, broken.Limit) : default);
    }

    [Theory]
    [InlineData("MinimumRange", "1,924", true)]
    [InlineData("MinimumRange", "1,925", false)]
    [InlineData("Range", "35", false)]
    [InlineData("Range", "0", true)]
    [InlineData("AngleDispersion", "0.79", false)]
    [InlineData("TimeBetweenTwoShots", "0.25", false)]
    [InlineData("TimeBetweenTwoShots", "0.3", true)]
    [InlineData("TimeBetweenTwoSalvos_Max", "1", false)]
    [InlineData("NbSalvosShootOnPosition", "0", false)]
    [InlineData("ProjectileSpeedGRU", "0", false)]
    [InlineData("ProjectileSpeedGRU", "900", true)]
    public void The_pane_takes_only_numbers_the_game_does(string field, string typed, bool taken)
    {
        var weapon = new Weapon { Descriptor = "Ammo_Gun", File = "Ammunition.ndf", Name = "Gun", Range = 1925, MinimumRange = 35, FileValues = new Dictionary<string, string>
            { ["AngleDispersion"] = "0.0", ["TimeBetweenTwoShots"] = "0.3", ["ProjectileType"] = "EProjectileType/Obus", ["NbSalvosShootOnPosition"] = "1", ["ProjectileSpeedGRU"] = "1767", ["TimeBetweenTwoSalvos_Min"] = "2.0", ["TimeBetweenTwoSalvos_Max"] = "5.0" } };
        Assert.Equal(taken, WeaponStat.Of(field)!.ValueOf(typed, weapon, null) is not null);
    }
}
