using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

/// <summary>A weapon's kind of projectile brings the values it needs, the game's most common ones, and lets go of them again.</summary>
public class WeaponPartnersTests
{
    private const string Kind = "ProjectileType", Speed = "ProjectileSpeedGRU", Arc = "PitchForParabolic", Fired = "MissileDescriptor";

    private static Weapon Of(string kind, params (string Name, string Value)[] values) => new()
    {
        Descriptor = "Ammo_" + kind, File = "Ammunition.ndf", Name = kind,
        FileValues = new Dictionary<string, string>(values.Select(each => KeyValuePair.Create(each.Name, each.Value))) { [Kind] = "EProjectileType/" + kind },
    };

    private static readonly Weapon Gun = Of("Obus", (Speed, "1767"), ("TirIndirect", "False"), ("DamageTypeEvolutionOverRangeDescriptor", "~/Evolution_AP"), ("TirReflexe", "False"), ("ReflexShotDisabledIfPriorityTarget", "False"));

    private static readonly Weapon[] Game =
    [
        Gun, Of("Artillerie", (Arc, "0.61"), (Speed, "300")) with { DispersionFar = 318 }, Of("Artillerie", (Arc, "0.61"), (Speed, "300")) with { DispersionFar = 318 },
        Of("Artillerie", (Arc, "1.01"), (Speed, "1000")) with { DispersionFar = 450 }, Of("Bombe", (Speed, "0.0"), ("TirIndirect", "True")),
        Of("GuidedMissile", (Fired, "~/Missile_A"), (Speed, "900")) with { Missile = "~/Missile_A", SpeedInMissile = true },
    ];

    private static WeaponEdit Edit(Weapon weapon, params string[] kinds)
    {
        var edit = new WeaponEdit { Descriptor = weapon.Descriptor };
        foreach (string kind in kinds) WeaponPartners.Choose(edit, weapon, Kind, "EProjectileType/" + kind, Game);
        return edit;
    }

    [Fact]
    public void An_artillery_shell_brings_the_most_common_arc_and_spread_and_keeps_the_speed_it_has()
    {
        WeaponEdit edit = Edit(Gun, "Artillerie");
        Assert.Equal((0.61, 318.0, null), (edit.Given(Arc), edit.Given(WeaponField.DispersionFar), edit.Given(Speed)));
    }

    [Fact]
    public void A_bomb_has_no_speed_and_falls_and_a_guided_missile_fires_a_missile()
    {
        WeaponEdit bomb = Edit(Gun, "Bombe"), missile = Edit(Gun, "GuidedMissile");
        Assert.Equal((0.0, "True"), (bomb.Given(Speed), bomb.Chosen("TirIndirect")));
        Assert.Equal((0.0, "~/Missile_A", "nil"), (missile.Given(Speed), missile.Chosen(Fired), missile.Chosen("DamageTypeEvolutionOverRangeDescriptor")));
        Assert.Equal("~/Missile_A", missile.Apply(Gun).FileValue(Fired));
    }

    [Theory]
    [InlineData("Artillerie")]
    [InlineData("Bombe")]
    [InlineData("GuidedMissile")]
    public void Back_to_its_own_kind_nothing_is_left_changed(string kind) => Assert.True(Edit(Gun, kind, "Artillerie", kind, "Obus").ChangesNothing);

    [Fact]
    public void A_missile_made_a_shell_gets_a_speed_of_its_own()
    {
        WeaponEdit edit = Edit(Game[^1], "Obus");
        Assert.Equal(1767, edit.Given(Speed));
        Assert.False(edit.Apply(Game[^1]).SpeedInMissile);
    }

    [Fact]
    public void A_value_typed_that_the_new_kind_takes_is_kept()
    {
        WeaponEdit edit = Edit(Gun, "Artillerie");
        edit.Give(Arc, 0.5);
        WeaponPartners.Choose(edit, Gun, Kind, "EProjectileType/Grenade", Game);
        Assert.Equal(0.5, edit.Given(Arc));
    }

    [Fact]
    public void No_reflex_fire_at_a_priority_target_needs_reflex_fire()
    {
        var edit = new WeaponEdit { Descriptor = Gun.Descriptor };
        WeaponPartners.Choose(edit, Gun, "ReflexShotDisabledIfPriorityTarget", "True", Game);
        Assert.Equal("True", edit.Chosen("TirReflexe"));
    }

    [Fact]
    public void What_the_ammunition_does_not_have_is_added_to_it()
    {
        const string text = "Ammo_Obus is TAmmunitionDescriptor\n(\n    ProjectileType = EProjectileType/Obus\n    ProjectileSpeedGRU = 1767\n    DispersionAtMaxRangeGRU = 64\n)\n";
        Weapon gun = Gun with { DispersionFar = 64, FileValues = new Dictionary<string, string> { [Kind] = "EProjectileType/Obus", [Speed] = "1767" } };
        foreach (string kind in new[] { "Artillerie", "GuidedMissile" })
        {
            var engine = new Engine.NdfEngine();
            engine.Load(text);
            Engine.Rules.RunResult result = engine.Run(Engine.Mods.RuleLoading.LoadForEngine(Divisions.DivisionChangeRules.ForFile(
                WeaponChangeRules.For(new Mod { WeaponEdits = [Edit(gun, kind)] }, [gun], new Languages.TextCatalog(), loadout => loadout), "Ammunition.ndf")), new Engine.Rules.RunOptions());
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            Assert.Empty(WeaponLimits.Find(result.Text!));
        }
    }
}
