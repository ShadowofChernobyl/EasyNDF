using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// What WARNO's own abilities do is read from its files, for Edit Specialty to show, and a number changed there is one Edit rule
/// on the ability's effects pack, which follows a game update, goes with Delete and is the user's once made editable.
/// </summary>
public class GameAbilityTests
{
    private const string Abilities = """
        export Capacite_resolute is TCapaciteDescriptor
        (
            Name = "resolute"
            Trigger = ~/CapacityTriggerType_automatic
            TargetTeamFilter = ~/CapaciteTargetFilter_joueur
            InfluenceMapAlliance = ~/AllianceRelation/vide
            RangeGRU = 0
            CastTime = 0.00
            TargetEffect = ~/UnitEffect_resolute
            TargetMySelf = True
            FeedbackActivationMask = ~/CapaciteFeedbackActivationMask_never
        )

        export Capacite_sigint_close is TCapaciteDescriptor
        (
            Name = "sigint_close"
            Trigger = ~/CapacityTriggerType_automatic
            TargetTeamFilter = ~/CapaciteTargetFilter_ennemi
            InfluenceMapAlliance = ~/AllianceRelation/vide
            RangeGRU = 2250
            CastTime = 1.50
            TargetEffect = nil
            SelfEffect = ~/UnitEffect_sigint_close
            TargetMySelf = True
            FeedbackActivationMask = ~/CapaciteFeedbackActivationMask_soloselected | ~/CapaciteFeedbackActivationMask_anyalliance
            AllowedTargetTags = [ "GroundUnits", "Helo", ]
            ForbiddenTargetTags = [ "noSIGINT", ]
            Conditions = [ ~/ConditionTagNotRaisedInUnit_RadioJammed, ~/ConditionNotInMovement, ~/ConditionTimeAfterShot_15s, ~/ConditionOfSomeOtherKind, ]
        )
        """;

    private const string Effects = """
        export UnitEffect_resolute is TEffectsPackDescriptor
        (
            NameForDebug = 'resolute'
            EffectsDescriptors = [
                TUnitEffectIncreaseDamageTakenDescriptor
                (
                    ModifierType = ~/ModifierType_Pourcentage
                    BonusDamage = -20
                    DamageType = EDamageType/Suppress
                ),
                TUnitEffectHealOverTimeDescriptor
                (
                    NbUpdatePerSecond = 1
                    HealUnitsPerSecond = 0.5
                    DamageType = EDamageType/Suppress
                ),
            ]
        )

        export UnitEffect_sigint_close is TEffectsPackDescriptor
        (
            EffectsDescriptors = [
                TUnitEffectRaiseTagDescriptor( TagListToRaise = ["sigint_close", "heard"] ),
                TSomethingNewDescriptor( Strange = 3 ),
            ]
        )
        """;

    private const string Conditions = """
        ConditionTagRaisedInUnit_RadioJammed is TConditionTagRaisedInUnit ( Tag = "RadioJammed" )
        ConditionTagNotRaisedInUnit_RadioJammed is TConditionNot ( ConditionToInverse = ConditionTagRaisedInUnit_RadioJammed )
        ConditionTimeAfterShot_15s is TConditionTimeAfterShot ( Duration = 15.0 )
        ConditionNotInMovement is TConditionNot ( ConditionToInverse = ConditionInMovement )
        ConditionOfSomeOtherKind is TConditionOther ( A = 1 )
        """;

    private static Dictionary<string, GameAbilityParts> Read(string effects = Effects)
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, new Dictionary<string, string>
        {
            ["Generated/Gameplay/Gfx/CapaciteList.ndf"] = Abilities, ["Generated/Gameplay/Effects/EffetsSurUnite.ndf"] = effects, ["Generated/Gameplay/Gfx/ConditionsDescriptor.ndf"] = Conditions,
        });
        using var files = new GameDataFiles(zip);
        return GameAbilities.Read(files);
    }

    private static Mod Changed(double suppression = -40, Dictionary<string, GameAbilityParts>? game = null)
    {
        GameAbilityParts resolute = (game ?? Read())["resolute"];
        return new Mod { Name = "My mod", EffectEdits = [EffectEdit.For("resolute", resolute.OnTargets[0], suppression)] };
    }

    private static void Update(Mod mod) => ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString());

    private static JsonNode RuleOf(Mod mod) => ArmoryPresets.RulesOf(mod).Single(rule => (string?)rule!["Kind"] == "Edit")!;

    [Fact]
    public void An_ability_is_read_with_whom_it_works_on_and_when()
    {
        Dictionary<string, GameAbilityParts> read = Read();

        Assert.Equal(["resolute", "sigint_close"], read.Keys.Order());
        ModAbility resolute = read["resolute"].Ability, near = read["sigint_close"].Ability;
        Assert.Equal((0, ModAbility.Own, 0.0, "Never", null, 0), (resolute.RangeGru, resolute.Affects, resolute.Delay, resolute.Circle, resolute.OnlyTag, resolute.Conditions.Count));
        Assert.Equal((2250, ModAbility.Enemy, 1.5, "SelectedAlone", "GroundUnits, Helo", "noSIGINT"), (near.RangeGru, near.Affects, near.Delay, near.Circle, near.OnlyTag, near.NeverTag));
        // one of a kind the app has no words for keeps its name in the files
        Assert.Equal([new(AbilityCondition.HasNotTag, null, "RadioJammed"), new(AbilityCondition.NotMoving), new(AbilityCondition.AfterFiring, 15), new("ConditionOfSomeOtherKind")], near.Conditions);
    }

    [Fact]
    public void Its_effects_are_read_with_their_numbers_and_one_of_an_unknown_kind_by_its_type()
    {
        Dictionary<string, GameAbilityParts> read = Read();
        GameAbilityParts resolute = read["resolute"], near = read["sigint_close"];

        Assert.Equal([new("DamageTaken", AbilityEffect.AddPercent, -20, "Suppress"), new("Heal", null, 0.5, "Suppress")], resolute.Ability.TargetEffects);
        Assert.Equal(["BonusDamage", "HealUnitsPerSecond"], resolute.OnTargets.Select(effect => effect.Field));
        Assert.Empty(resolute.OnItself);
        Assert.True(resolute.HasNumbers);
        Assert.Equal([new("AddTag", null, null, "sigint_close, heard"), new("TSomethingNewDescriptor")], near.Ability.SelfEffects);
        Assert.False(near.HasNumbers);
    }

    [Fact]
    public void A_game_without_abilities_has_none()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, new Dictionary<string, string> { ["Generated/Gameplay/TacticalUnits.ndf"] = "" });
        using var files = new GameDataFiles(zip);
        Assert.Empty(GameAbilities.Read(files));
    }

    [Fact]
    public void A_number_changed_is_one_rule_that_changes_that_number_alone()
    {
        Dictionary<string, GameAbilityParts> game = Read();
        Mod mod = Changed(-40, game);
        mod.EffectEdits.Add(EffectEdit.For("resolute", game["resolute"].OnTargets[1], 0.75));
        Update(mod);

        JsonNode rule = RuleOf(mod);
        Assert.StartsWith("Resolute: ", (string?)rule["Name"]);
        Assert.Equal((AbilityChangeRules.EffectsFile, ArmoryPart.Units), ((string?)rule["Armory"]!["File"], DivisionChangeRules.PartOf(rule)));
        var engine = new NdfEngine();
        engine.Load(Effects);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile([.. ArmoryPresets.RulesOf(mod).Select(each => each!.DeepClone())], AbilityChangeRules.EffectsFile)), new RunOptions { WantText = true });
        Assert.Equal(("", 1), (result.ParseError, result.Stats.Single(each => each.Kind == "Edit").Matched));
        Assert.Equal(Effects.Replace("BonusDamage = -20", "BonusDamage = -40").Replace("HealUnitsPerSecond = 0.5", "HealUnitsPerSecond = 0.75").ReplaceLineEndings("\n"), result.Text!.ReplaceLineEndings("\n"));
        // what the files then say is what the popup shows
        Assert.Equal(Read(result.Text!)["resolute"].Ability.TargetEffects, game["resolute"].With(mod.EffectEdits).Ability.TargetEffects);
    }

    [Fact]
    public void The_mods_file_keeps_it()
    {
        Mod mod = Changed();
        Assert.Equal(mod.EffectEdits, mod.DeepCopy().EffectEdits);
        Assert.Equal(mod.EffectEdits, ModFiles.Read(ModFiles.ExportText(mod), "My mod.mod.json").Single().EffectEdits);
        // a backup has a mod's Armory changes with its first rule set
        Update(mod);
        Assert.Equal(mod.EffectEdits, ModFiles.Read(ModFiles.BackupText([mod]), "backup.json").Single().EffectEdits);
    }

    [Fact]
    public void Deleting_its_rule_takes_the_change_back_and_making_it_editable_keeps_the_rule()
    {
        Mod mod = Changed(), byHand = mod.DeepCopy();
        Update(mod);
        Update(byHand);

        Assert.Equal([new ArmoryChange(ArmoryChangeKind.Effects, "UnitEffect_resolute")], new ArmoryOrigins(mod, [], [], []).Of(RuleOf(mod)));
        ArmoryPresets.TakeBack(mod, [], [RuleOf(mod)]);
        Update(mod);
        Assert.Empty(mod.EffectEdits);
        Assert.Empty(ArmoryPresets.RulesOf(mod));

        string rule = RuleOf(byHand)["Actions"]!.ToJsonString();
        ArmoryPresets.MakeEditable(byHand, [], RuleOf(byHand));
        Update(byHand);
        Assert.Empty(byHand.EffectEdits);
        Assert.Equal((rule, false), (RuleOf(byHand)["Actions"]!.ToJsonString(), ArmoryPresets.IsLocked(RuleOf(byHand))));
    }

    [Fact]
    public void A_game_update_that_moves_the_effect_is_followed()
    {
        Mod mod = Changed();
        const string heal = "TUnitEffectHealOverTimeDescriptor";
        int first = Effects.IndexOf("        TUnitEffectIncrease", StringComparison.Ordinal), second = Effects.IndexOf("        " + heal, StringComparison.Ordinal), end = Effects.IndexOf("    ]", second, StringComparison.Ordinal);
        Dictionary<string, GameAbilityParts> now = Read(Effects[..first] + Effects[second..end] + Effects[first..second] + Effects[end..]);

        Assert.True(EffectEdit.Follow(mod, now));
        Assert.Equal(1, mod.EffectEdits.Single().Place);
        Assert.Equal(-40, now["resolute"].With(mod.EffectEdits).OnTargets[1].Effect.Amount);
        Assert.False(EffectEdit.Follow(mod, now));
        // one the game no longer has stays as it is: its rule changes nothing
        Assert.False(EffectEdit.Follow(mod, Read(Effects.Replace("TUnitEffectIncreaseDamageTakenDescriptor", "TOtherDescriptor"))));
    }

    [Fact]
    public void A_popup_keeps_only_the_numbers_that_differ_from_the_games()
    {
        Dictionary<string, GameAbilityParts> game = Read();
        var edits = new GameAbilityEdits(game, []);
        List<AbilityEffect> Typed(double suppression, double heal) => [new("DamageTaken", AbilityEffect.AddPercent, suppression, "Suppress"), new("Heal", null, heal, "Suppress")];

        edits.Keep("resolute", Typed(-40, 0.5), []);
        Assert.Equal([new EffectEdit("resolute", "UnitEffect_resolute", 0, "TUnitEffectIncreaseDamageTakenDescriptor", "BonusDamage", -40)], edits.Edits);
        Assert.True(edits.IsChanged("resolute"));
        Assert.False(edits.IsChanged("sigint_close"));
        Assert.Equal((-20.0, -40.0), (edits.Of("resolute")!.OnTargets[0].Effect.Amount, edits.Now("resolute")!.OnTargets[0].Effect.Amount));
        edits.Keep("resolute", Typed(-30, 0.25), []);
        Assert.Equal([-30, 0.25], edits.Edits.Select(edit => edit.Amount));
        // WARNO's numbers typed again are no change
        edits.Keep("resolute", Typed(-20, 0.5), []);
        Assert.True(edits.AreThe([]));
        edits.Keep("resolute", Typed(-30, 0.25), []);
        edits.LetGo(["resolute"]);
        Assert.Empty(edits.Edits);
    }

    /// <summary>What a mod's rules add to Resolute, as WTO does: one effect before the game's, and another number.</summary>
    [Fact]
    public void What_rules_add_to_an_ability_is_told_apart_from_the_games_effects()
    {
        string ruled = Effects.Replace("""
                    EffectsDescriptors = [
                        TUnitEffectIncreaseDamageTakenDescriptor
                """, """
                    EffectsDescriptors = [
                        TUnitEffectRaiseTagDescriptor( TagListToRaise = ["calm"] ),
                        TUnitEffectIncreaseDamageTakenDescriptor
                """, StringComparison.Ordinal).Replace("BonusDamage = -20", "BonusDamage = -30", StringComparison.Ordinal);
        Assert.Contains("calm", ruled, StringComparison.Ordinal);
        var edits = new GameAbilityEdits(Read(), [])
        {
            ByRules = new AbilitiesByRules(Read(ruled), new Dictionary<string, IReadOnlyList<string>> { ["UnitEffect_resolute"] = ["A Mod"] }),
        };

        AbilityByRules made = edits.RulesOf("resolute")!;
        Assert.Equal([-30, 0.5], made.Now.Select(effect => effect!.Effect.Amount));
        Assert.Equal("calm", Assert.Single(made.Added).Effect.Option);
        Assert.Equal(["A Mod"], made.Mods);
        // an ability the rules leave as it is, and abilities no rules were run on
        Assert.Null(edits.RulesOf("sigint_close"));
        Assert.Null(new GameAbilityEdits(Read(), []).RulesOf("resolute"));
    }

    [Fact]
    public void An_effect_rules_take_out_is_told()
    {
        string ruled = Effects[..Effects.IndexOf("TUnitEffectHealOverTimeDescriptor", StringComparison.Ordinal)] + "]\n)\n" + Effects[Effects.IndexOf("export UnitEffect_sigint_close", StringComparison.Ordinal)..];
        var edits = new GameAbilityEdits(Read(), []) { ByRules = new AbilitiesByRules(Read(ruled), new Dictionary<string, IReadOnlyList<string>>()) };

        AbilityByRules made = edits.RulesOf("resolute")!;
        Assert.NotNull(made.Now[0]);
        Assert.Null(made.Now[1]);
        Assert.Empty(made.Added);
    }
}
