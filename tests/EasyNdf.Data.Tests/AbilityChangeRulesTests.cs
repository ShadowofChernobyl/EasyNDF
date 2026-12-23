using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// An ability a mod adds is written as a TCapaciteDescriptor in CapaciteList.ndf, its effects as effects packs in
/// EffetsSurUnite.ndf and the conditions the game has none of in ConditionsDescriptor.ndf; every value as the game
/// writes it, whole where the game keeps a whole number.
/// </summary>
public class AbilityChangeRulesTests
{
    private const string Abilities = """
        export Capacite_Choc is TCapaciteDescriptor
        (
            Name = "Choc"
            RangeGRU = 350
        )

        """;

    private const string Effects = """
        export UnitEffect_Choc is TEffectsPackDescriptor
        (
            NameForDebug = 'Choc'
            EffectsDescriptors = [
            ]
        )

        """;

    private const string Conditions = """
        ConditionInMovement is TConditionInMovement
        (
            DescriptorId = GUID:{91ef51ae-d041-4e75-ae33-40e444f90eab}
        )

        """;

    private static ModAbility Fear() => new()
    {
        Name = "minefield_fear", Title = "Minefield Fear", RangeGru = 350, Affects = ModAbility.Enemy, OnlyTag = "GroundUnits", Delay = 40,
        Conditions = [new(AbilityCondition.NotMoving), new(AbilityCondition.AfterFiring, 15), new(AbilityCondition.HasNotTag, null, "Bailed_Out")],
        TargetEffects = [new("AccuracyMoving", AbilityEffect.AddPercent, -20), new("Dispersion", AbilityEffect.AddPercent, 12.6), new("AddTag", Option: "Panique")],
        SelfEffects = [new("Reveal")],
    };

    private static JsonArray Rules(params ModAbility[] abilities) =>
        AbilityChangeRules.For(new Mod { Abilities = [.. abilities] }, "Abilities", (what, ability) => ability + ": " + what);

    private static string Run(JsonArray rules, string file, string text)
    {
        var engine = new NdfEngine();
        engine.Load(text);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, file)), new RunOptions { WantText = true });
        Assert.Equal("", result.ParseError);
        Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.Equal(0, rule.Skipped));
        // what was written reads back as NDF
        var again = new NdfEngine();
        again.Load(result.Text!);
        Assert.Equal("", again.Run([], new RunOptions()).ParseError);
        return string.Join(" ", result.Text!.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void A_mod_with_no_abilities_gets_no_rules() => Assert.Empty(Rules());

    [Fact]
    public void The_ability_is_added_with_its_settings()
    {
        string text = Run(Rules(Fear()), AbilityChangeRules.AbilitiesFile, Abilities);
        Assert.Contains("export Capacite_EZ_minefield_fear is TCapaciteDescriptor", text);
        Assert.Contains("Name = \"EZ_minefield_fear\"", text);
        Assert.Contains("TargetTeamFilter = ~/CapaciteTargetFilter_ennemi", text);
        Assert.Contains("CastTime = 40.00", text);
        Assert.Contains("TargetEffect = ~/UnitEffect_EZ_minefield_fear_Target", text);
        // effects on targets and on itself are two abilities: WARNO's generation stops on one with both
        Assert.Contains("export Capacite_EZ_minefield_fear__self is TCapaciteDescriptor", text);
        Assert.Contains("TargetEffect = nil SelfEffect = ~/UnitEffect_EZ_minefield_fear_Self", text);
        Assert.DoesNotContain("TargetEffect = ~/UnitEffect_EZ_minefield_fear_Target SelfEffect", text);
        Assert.Contains("AllowedTargetTags = [ \"GroundUnits\", ]", text);
        Assert.Contains("Conditions = [ ~/ConditionNotInMovement, ~/ConditionEZ_minefield_fear_1, ~/ConditionEZ_minefield_fear_2, ]", text);
        Assert.Contains("export Capacite_Choc", text);
    }

    [Theory]
    [InlineData(ModAbility.Enemy)]
    [InlineData(ModAbility.Allied)]
    [InlineData(ModAbility.AnySide)]
    public void With_range_0_it_reaches_its_own_unit_whatever_side_it_affects(string affects)
    {
        ModAbility ability = Fear();
        ability.RangeGru = 0;
        ability.Affects = affects;
        string text = Run(Rules(ability), AbilityChangeRules.AbilitiesFile, Abilities);
        Assert.Contains("TargetTeamFilter = ~/CapaciteTargetFilter_joueur InfluenceMapAlliance = ~/AllianceRelation/vide RangeGRU = 0", text);
        Assert.Contains("TargetInSelf = False TargetMySelf = True", text);
    }

    [Fact]
    public void Its_effects_are_packs_and_whole_fields_stay_whole()
    {
        string text = Run(Rules(Fear()), AbilityChangeRules.EffectsFile, Effects);
        Assert.Contains("export UnitEffect_EZ_minefield_fear_Target is TEffectsPackDescriptor", text);
        Assert.Contains("TUnitEffectIncreaseWeaponPrecisionMouvementDescriptor(ModifierType = ~/ModifierType_Pourcentage ModifierValue = -20)", text);
        // BonusDispersion is a whole number in the game
        Assert.Contains("BonusDispersion = 13)", text);
        Assert.Contains("TUnitEffectRaiseTagDescriptor(TagListToRaise = [\"Panique\"])", text);
        Assert.Contains("export UnitEffect_EZ_minefield_fear_Self is TEffectsPackDescriptor", text);
        Assert.Contains("TUnitEffectMakeUnitVisibleDescriptor()", text);
    }

    [Fact]
    public void Change_owner_hands_the_unit_to_the_ability_s_player_and_fatigue_is_a_value()
    {
        Assert.Equal("TUnitEffectChangeTeamDescriptor(FutureTeam = TTeamIdentifierForUnitEffect(TeamType = ETeamTypeForUnitEffect/Caster))",
            AbilityEffects.Text(new AbilityEffect("ChangeOwner")));
        Assert.Equal("TUnitEffectAddFatigueDescriptor(ModifierType = ~/ModifierType_Additionnel FatigueValue = 2.5)",
            AbilityEffects.Text(new AbilityEffect("Fatigue", AbilityEffect.Add, 2.5)));
    }

    [Fact]
    public void Amounts_the_game_refuses_are_never_written()
    {
        Assert.Contains("Index=31)", AbilityEffects.Text(new AbilityEffect("ReplaceArmor", null, 99, "Front")));
        Assert.Contains("Index=1)", AbilityEffects.Text(new AbilityEffect("ReplaceArmor", null, 0, "Front")));
        ModAbility ability = Fear();
        ability.Conditions = [new(AbilityCondition.AfterFiring, 0)];
        Assert.Contains("Duration = 1 )", Run(Rules(ability), AbilityChangeRules.ConditionsFile, Conditions));
    }

    [Fact]
    public void Leaving_unit_groups_takes_nothing()
    {
        Assert.Equal("TUnitEffectRemoveFromUnitGroupsDescriptor()", AbilityEffects.Text(new AbilityEffect("LeaveGroups")));
    }

    [Fact]
    public void Its_own_conditions_are_declared()
    {
        string text = Run(Rules(Fear()), AbilityChangeRules.ConditionsFile, Conditions);
        Assert.Contains("ConditionEZ_minefield_fear_1 is TConditionTimeAfterShot", text);
        Assert.Contains("Duration = 15", text);
        Assert.Contains("ConditionEZ_minefield_fear_2_Raised is TConditionTagRaisedInUnit", text);
        Assert.Contains("Tag = \"Bailed_Out\"", text);
        Assert.Contains("ConditionEZ_minefield_fear_2 is TConditionNot ( ConditionToInverse = ConditionEZ_minefield_fear_2_Raised", text);
    }

    [Theory]
    [InlineData("Minefield Fear", "minefield_fear")]
    [InlineData("3rd Line", "a3rd_line")]
    [InlineData("Захват", "ability_2")]
    [InlineData("占領", "ability_2")]
    [InlineData("  ", "")]
    public void Its_code_name_is_made_from_any_name(string title, string expected)
    {
        string name = ModAbility.NameFrom(title, new HashSet<string> { "ability_1" });
        Assert.Equal(expected, name);
        Assert.True(name == "" || ModSpecialty.IsName(name));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1200)]
    public void Its_range_is_kept_by_a_copy_and_by_the_mod_file(int range)
    {
        ModAbility ability = Fear();
        ability.RangeGru = range;
        Assert.Equal(range, ability.Copy().RangeGru);
        Assert.Equal(range, ModAbility.FromJson((JsonObject)JsonNode.Parse(ability.ToJson().ToJsonString())!).RangeGru);
    }

    [Fact]
    public void A_specialty_gives_both_halves_of_an_ability_with_effects_on_targets_and_itself()
    {
        var mod = new Mod { Abilities = [Fear()], Specialties = [new ModSpecialty { Name = "_fear", Abilities = ["EZ_minefield_fear", "Choc"] }] };
        Assert.Equal(["EZ_minefield_fear", "EZ_minefield_fear__self", "Choc"], SpecialtyEffects.Of(mod)["_fear"].Abilities);
        Assert.Equal(["EZ_minefield_fear", "Choc"], mod.Specialties[0].Abilities);
        mod.Abilities[0].SelfEffects.Clear();
        Assert.Equal(["EZ_minefield_fear", "Choc"], SpecialtyEffects.Of(mod)["_fear"].Abilities);
    }

    [Fact]
    public void An_ability_survives_the_mod_file()
    {
        ModAbility back = ModAbility.FromJson(Fear().ToJson());
        Assert.Equal(Fear().ToJson().ToJsonString(), back.ToJson().ToJsonString());
    }

    [Fact]
    public void Ability_rules_belong_to_the_units_preset() =>
        Assert.All(Rules(Fear()).Where(rule => (string?)rule?["Kind"] != "Group"), rule => Assert.Equal(ArmoryPart.Units, DivisionChangeRules.PartOf(rule)));

    [Fact]
    public void A_specialty_lists_an_own_ability_by_its_name()
    {
        var specialty = new ModSpecialty { Name = "_fear", Title = "Fear", Abilities = ["EZ_minefield_fear"] };
        Assert.Equal("Minefield Fear.", SpecialtyChangeRules.BodyText(specialty, [Fear()]));
    }
}
