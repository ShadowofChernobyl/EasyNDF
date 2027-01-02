using EasyNdf.App.Weapons;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Tests;

/// <summary>A trait's list of effects in the game's tooltip names the weapon's values as the Weapon pane does, in English.</summary>
public class WeaponFieldNamesTests
{
    [Fact]
    public void Every_value_a_trait_can_change_has_the_panes_name_in_the_games_tooltip()
    {
        List<string> fields = [.. WeaponPane.ChangeableValues.SelectMany(section => section.Fields)];

        Assert.Equal(73, fields.Count);
        Assert.Equal(fields.Distinct().Count(), fields.Count);
        Assert.All(fields, field =>
        {
            Assert.True(WeaponStat.Of(field) is not null || WeaponChoice.Of(field) is not null, field);
            Assert.Equal(WeaponPane.ValueLabel(field), WeaponFieldNames.Of(field));
        });
    }

    [Fact]
    public void What_a_choice_is_set_to_reads_as_the_pane_has_it()
    {
        (string Field, string Written)[] choices =
        [
            (WeaponFileValues.DamageFamily, "DamageFamily_ap_missile"), ("ProjectileType", "EProjectileType/GuidedMissile"), ("TandemCharge", "True"), ("FireDescriptor", "$/GFX/Weapon/Descriptor_Fire_NapalmLeger"),
            ("SmokeDescriptor", "nil"), ("Guidance", "Guidance_AntiRadar"), ("DamageTypeEvolutionOverRangeDescriptor", "~/DamageTypeEvolutionOverRangeDescriptor_AP1_1Km"),
        ];

        Assert.All(choices, choice => Assert.Equal(WeaponPane.ValueLabel(choice.Field) + " = " + WeaponPane.ChoiceText(choice.Field, choice.Written),
            WeaponFieldNames.TextOf(new TraitValue(choice.Field, SpecialtyValue.Set, 0, choice.Written))));
    }
}
