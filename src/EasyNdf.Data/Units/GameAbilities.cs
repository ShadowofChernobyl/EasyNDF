using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Writing;
using static EasyNdf.Data.Units.NdfValues;

namespace EasyNdf.Data.Units;

/// <summary>An effect in one of the game's effects packs: what it does, and where its number is.</summary>
/// <param name="Pack">The pack, as EffetsSurUnite.ndf names it: "UnitEffect_resolute".</param>
/// <param name="Place">Which of the pack's effects it is, counted from 0.</param>
/// <param name="Type">Its type: "TUnitEffectIncreaseDamageTakenDescriptor".</param>
/// <param name="Effect">It in the terms of the mod's own effects; its kind is its type for one the app has no name for.</param>
/// <param name="Field">The property its number is in: "BonusDamage"; null for one without a number to change.</param>
public sealed record GameEffect(string Pack, int Place, string Type, AbilityEffect Effect, string? Field);

/// <summary>One of the game's abilities, as its files have it.</summary>
/// <param name="Ability">Whom it works on and when, in the terms of an ability of the mod's own.</param>
/// <param name="OnTargets">What it does to each target.</param>
/// <param name="OnItself">What it does to the unit that has it, while it has a target.</param>
public sealed record GameAbilityParts(ModAbility Ability, IReadOnlyList<GameEffect> OnTargets, IReadOnlyList<GameEffect> OnItself)
{
    /// <summary>All its effects, those on its targets first.</summary>
    public IEnumerable<GameEffect> Effects => OnTargets.Concat(OnItself);

    /// <summary>Whether one of its effects has a number that can be changed.</summary>
    public bool HasNumbers => Effects.Any(effect => effect.Field is not null);

    /// <summary>It with the numbers a mod gives its effects (<see cref="Mod.EffectEdits"/>).</summary>
    public GameAbilityParts With(IReadOnlyCollection<EffectEdit> edits)
    {
        if (edits.Count == 0) return this;
        IReadOnlyList<GameEffect> Changed(IReadOnlyList<GameEffect> effects) =>
            [.. effects.Select(effect => edits.FirstOrDefault(edit => edit.IsOf(effect)) is EffectEdit edit ? effect with { Effect = effect.Effect with { Amount = edit.Amount } } : effect)];
        IReadOnlyList<GameEffect> onTargets = Changed(OnTargets), onItself = Changed(OnItself);
        ModAbility ability = Ability.Copy();
        (ability.TargetEffects, ability.SelfEffects) = ([.. onTargets.Select(effect => effect.Effect)], [.. onItself.Select(effect => effect.Effect)]);
        return new GameAbilityParts(ability, onTargets, onItself);
    }
}

/// <summary>
/// Reads the game's abilities, for what its specialties do: CapaciteList.ndf says whom an ability works on and when, and
/// names a pack of effects in EffetsSurUnite.ndf; its conditions are in ConditionsDescriptor.ndf.
/// </summary>
public static class GameAbilities
{
    private const string Folder = "Generated/Gameplay/", AbilitiesPath = Folder + "Gfx/" + AbilityChangeRules.AbilitiesFile,
        EffectsPath = Folder + "Effects/" + AbilityChangeRules.EffectsFile, ConditionsPath = Folder + "Gfx/" + AbilityChangeRules.ConditionsFile;

    /// <summary>What the game's packs of effects on units are named with.</summary>
    public const string PackPrefix = "UnitEffect_";

    /// <summary>Every ability of the game's, by its name without "Capacite_"; none for a game without them.</summary>
    public static Dictionary<string, GameAbilityParts> Read(GameDataFiles files)
    {
        var problems = new List<string>();
        Dictionary<string, ObjectValue> Objects(string path, string prefix)
        {
            var found = new Dictionary<string, ObjectValue>(StringComparer.Ordinal);
            foreach (Declaration declaration in UnitReader.Declarations(files, path, name => name.StartsWith(prefix, StringComparison.Ordinal), problems, mustExist: false))
                if (declaration.Value is ObjectValue value) found.TryAdd(declaration.Name, value);
            return found;
        }
        Dictionary<string, ObjectValue> abilities = Objects(AbilitiesPath, SpecialtyAbilities.Prefix);
        if (abilities.Count == 0) return [];
        Dictionary<string, ObjectValue> packs = Objects(EffectsPath, PackPrefix), conditions = Objects(ConditionsPath, "Condition");
        var read = new Dictionary<string, GameAbilityParts>(StringComparer.Ordinal);
        foreach ((string descriptor, ObjectValue ability) in abilities)
        {
            string name = descriptor[SpecialtyAbilities.Prefix.Length..];
            List<GameEffect> Pack(string property) => Text(Own(ability, property)) is string pack && packs.TryGetValue(pack, out ObjectValue? found) ? EffectsOf(pack, found) : [];
            List<GameEffect> onTargets = Pack("TargetEffect"), onItself = Pack("SelfEffect");
            ModAbility parts = AbilityOf(name, ability, conditions);
            parts.TargetEffects = [.. onTargets.Select(effect => effect.Effect)];
            parts.SelfEffects = [.. onItself.Select(effect => effect.Effect)];
            read[name] = new GameAbilityParts(parts, onTargets, onItself);
        }
        return read;
    }

    // ---- whom it works on, and when ----

    private static ModAbility AbilityOf(string name, ObjectValue ability, Dictionary<string, ObjectValue> conditions)
    {
        string Last(string property) => Text(Own(ability, property)) is string text ? text[(text.LastIndexOf('_') + 1)..] : "";
        bool Flag(string property) => Text(Own(ability, property)) == "True";
        string? Tags(string property) => string.Join(", ", ItemsOf(Own(ability, property)).Select(Text).OfType<string>()) is { Length: > 0 } tags ? tags : null;
        // "~/CapaciteFeedbackActivationMask_selected | ~/CapaciteFeedbackActivationMask_anyalliance"
        string circle = Own(ability, "FeedbackActivationMask") is NdfValue mask ? CanonicalWriter.WriteCompact(mask) : "";
        return new ModAbility
        {
            Name = name, Title = SpecialtyAbilities.Of(name)?.Title ?? name,
            RangeGru = (int)Math.Round(Number(Own(ability, "RangeGRU")) ?? 0),
            Affects = Last("TargetTeamFilter") switch { "allie" => ModAbility.Allied, "joueur" => ModAbility.Own, "tout" => ModAbility.AnySide, _ => ModAbility.Enemy },
            OnlyTag = Tags("AllowedTargetTags"), NeverTag = Tags("ForbiddenTargetTags"),
            Zone = Last("InfluenceMapAlliance") switch { "tout" => "Any", "allie" => "Allied", "joueur" => "Own", "ennemi" => "Enemy", "neutre" => "Neutral", _ => "None" },
            ItselfToo = Flag("TargetMySelf"), InBuildings = Flag("TargetInBuilding"), InTransports = Flag("TargetInTransport"), UnitsItCarries = Flag("TargetInSelf"),
            OnlySeen = Flag("CheckVisibility"), FromTransport = Flag("CanBeCastFromTransport"),
            Circle = circle.Contains("_soloselected", StringComparison.Ordinal) ? "SelectedAlone" : circle.Contains("_selected", StringComparison.Ordinal) ? "Selected" : "Never",
            Starts = Last("Trigger") == "automatic" ? "Auto" : ModAbility.Order,
            Delay = Number(Own(ability, "CastTime")) ?? 0,
            Lasts = Number(Own(ability, "CapacityDuration")) is double lasts and > 0 ? lasts : null,
            Stacking = Text(Own(ability, "StackPolicy")) switch { "CapacityStackPolicy_always" => "Always", "CapacityStackPolicy_other_caster" => "EachUnit", _ => "Once" },
            Conditions = [.. ItemsOf(Own(ability, "Conditions")).Select(Text).OfType<string>().Select(condition => ConditionOf(condition, conditions))],
        };
    }

    /// <summary>A condition by the name an ability has it by; of a kind of its own, that name, for one that is none of the app's.</summary>
    private static AbilityCondition ConditionOf(string name, Dictionary<string, ObjectValue> conditions)
    {
        if (name is "ConditionNotInMovement") return new AbilityCondition(AbilityCondition.NotMoving);
        if (name is "ConditionInMovement") return new AbilityCondition(AbilityCondition.Moving);
        if (!conditions.TryGetValue(name, out ObjectValue? condition)) return new AbilityCondition(name);
        switch (condition.TypeName)
        {
            case "TConditionTagRaisedInUnit" when Text(Own(condition, "Tag")) is string tag:
                return new AbilityCondition(AbilityCondition.HasTag, null, tag);
            case "TConditionTimeAfterShot" when Number(Own(condition, "Duration")) is double seconds:
                return new AbilityCondition(AbilityCondition.AfterFiring, seconds);
            case "TConditionNot" when Text(Own(condition, "ConditionToInverse")) is string inverted && inverted != name:
                AbilityCondition other = ConditionOf(inverted, conditions);
                if (other.Kind == AbilityCondition.HasTag) return other with { Kind = AbilityCondition.HasNotTag };
                if (other.Kind == AbilityCondition.Moving) return new AbilityCondition(AbilityCondition.NotMoving);
                break;
        }
        return new AbilityCondition(name);
    }

    // ---- what it does ----

    private static List<GameEffect> EffectsOf(string pack, ObjectValue value) =>
        [.. ItemsOf(Own(value, "EffectsDescriptors")).OfType<ObjectValue>().Select((effect, place) => EffectOf(pack, place, effect))];

    private static GameEffect EffectOf(string pack, int place, ObjectValue effect)
    {
        if (AbilityEffects.OfType(effect.TypeName) is not AbilityEffects.Kind kind) return new GameEffect(pack, place, effect.TypeName, new AbilityEffect(effect.TypeName), null);
        string? how = Text(Own(effect, "ModifierType")) switch
        {
            "ModifierType_Multiplicatif" => AbilityEffect.Multiply,
            "ModifierType_Pourcentage" => AbilityEffect.AddPercent,
            "ModifierType_Remplacement" => AbilityEffect.Set,
            "ModifierType_Additionnel" => AbilityEffect.Add,
            _ => null,
        };
        string? field = kind.GruField is string gru && Own(effect, gru) is not null ? gru : kind.Field;
        double? amount = field is null ? null : Number(Own(effect, field));
        string? option = kind.Takes switch
        {
            AbilityEffects.Takes.DamagePerSecond => Text(Own(effect, "DamageType")),
            AbilityEffects.Takes.Tag => string.Join(", ", ItemsOf(Own(effect, "TagListToRaise")).Select(Text).OfType<string>()),
            AbilityEffects.Takes.Icon => Text(Own(effect, "TextureToken")),
            AbilityEffects.Takes.YesNo => Text(Own(effect, "Selectable")) == "False" ? "No" : "Yes",
            AbilityEffects.Takes.Armor => Text(Own(effect, "BlindageLocation")),
            _ => null,
        };
        if (kind.Takes == AbilityEffects.Takes.Armor && Own(effect, "ReplacementBlindage") is NdfValue armor) amount = Number(Find(armor, "Index"));
        return new GameEffect(pack, place, effect.TypeName, new AbilityEffect(kind.Name, how, amount, option), amount is null ? null : field);
    }
}
