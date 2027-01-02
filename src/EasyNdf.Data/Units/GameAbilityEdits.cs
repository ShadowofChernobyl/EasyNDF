namespace EasyNdf.Data.Units;

/// <summary>The game's abilities as the rules of the mods that are on make them.</summary>
/// <param name="Abilities">The abilities, by name.</param>
/// <param name="ModsOf">For each pack of effects that rules change, the mods whose rules do, in the order they run.</param>
public sealed record AbilitiesByRules(IReadOnlyDictionary<string, GameAbilityParts> Abilities, IReadOnlyDictionary<string, IReadOnlyList<string>> ModsOf);

/// <summary>What rules make of one of the game's abilities.</summary>
/// <param name="Made">The ability as it is then.</param>
/// <param name="Now">Each of the game's effects as it is then, in the game's order; null for one taken out.</param>
/// <param name="Added">The effects that are not the game's.</param>
/// <param name="Mods">The mods whose rules change its effects.</param>
public sealed record AbilityByRules(GameAbilityParts Made, IReadOnlyList<GameEffect?> Now, IReadOnlyList<GameEffect> Added, IReadOnlyList<string> Mods);

/// <summary>
/// The game's abilities with the numbers a mod changes in their effects, while they are changed in a pop-up: nothing of it
/// is the mod's until the pop-up's changes are kept.
/// </summary>
/// <param name="game">The game's abilities (<see cref="UnitCatalog.Abilities"/>).</param>
/// <param name="edits">The mod's changes (<see cref="Mod.EffectEdits"/>).</param>
public sealed class GameAbilityEdits(IReadOnlyDictionary<string, GameAbilityParts> game, IEnumerable<EffectEdit> edits)
{
    /// <summary>The changes as they are now.</summary>
    public IReadOnlyList<EffectEdit> Edits { get; private set; } = [.. edits];

    /// <summary>An ability as the game has it; null for one it does not have.</summary>
    public GameAbilityParts? Of(string ability) => game.GetValueOrDefault(ability);

    /// <summary>An ability with the mod's numbers; null for one the game does not have.</summary>
    public GameAbilityParts? Now(string ability) => Of(ability)?.With(Edits);

    /// <summary>The abilities as the rules of the mods that are on make them; null when no rules were run.</summary>
    public AbilitiesByRules? ByRules { get; init; }

    /// <summary>What rules make of an ability; null when they leave it as the game has it.</summary>
    public AbilityByRules? RulesOf(string ability)
    {
        if (Of(ability) is not GameAbilityParts parts || ByRules?.Abilities.GetValueOrDefault(ability) is not GameAbilityParts made) return null;
        (List<GameEffect?> onTargets, List<GameEffect> moreOnTargets) = Paired(parts.OnTargets, made.OnTargets);
        (List<GameEffect?> onItself, List<GameEffect> moreOnItself) = Paired(parts.OnItself, made.OnItself);
        List<GameEffect?> now = [.. onTargets, .. onItself];
        List<GameEffect> added = [.. moreOnTargets, .. moreOnItself];
        bool same = added.Count == 0 && parts.Effects.Zip(now).All(pair => pair.First.Effect == pair.Second?.Effect)
            && System.Text.Json.Nodes.JsonNode.DeepEquals(parts.Ability.ToJson(), made.Ability.ToJson());
        IEnumerable<string> packs = parts.Effects.Concat(made.Effects).Select(effect => effect.Pack).Distinct();
        return same ? null : new AbilityByRules(made, now, added, [.. packs.SelectMany(pack => ByRules.ModsOf.GetValueOrDefault(pack) ?? []).Distinct()]);
    }

    /// <summary>The game's effects with what rules made of each, and the effects left over, which they added: a rule can put one before the game's, so they are paired by what they do, not by place.</summary>
    private static (List<GameEffect?> Now, List<GameEffect> Added) Paired(IReadOnlyList<GameEffect> game, IReadOnlyList<GameEffect> made)
    {
        List<GameEffect> left = [.. made];
        var now = new List<GameEffect?>();
        foreach (GameEffect effect in game)
        {
            int at = left.FindIndex(each => each.Type == effect.Type && each.Effect.Option == effect.Effect.Option);
            now.Add(at < 0 ? null : left[at]);
            if (at >= 0) left.RemoveAt(at);
        }
        return (now, left);
    }

    /// <summary>Whether the mod changes a number of an ability's.</summary>
    public bool IsChanged(string ability) => Of(ability)?.Effects.Any(effect => Edits.Any(edit => edit.IsOf(effect))) == true;

    /// <summary>Whether the changes are these, in any order.</summary>
    public bool AreThe(IEnumerable<EffectEdit> edits) => Edits.ToHashSet().SetEquals(edits);

    /// <summary>Puts the changes back as they were.</summary>
    public void Reset(IReadOnlyList<EffectEdit> edits) => Edits = edits;

    /// <summary>Takes an ability's numbers as they are to be: one the game has too is no change.</summary>
    /// <param name="ability">The ability.</param>
    /// <param name="onTargets">Its effects on targets, in the game's order.</param>
    /// <param name="onItself">Those on the unit itself.</param>
    public void Keep(string ability, IReadOnlyList<AbilityEffect> onTargets, IReadOnlyList<AbilityEffect> onItself)
    {
        if (Of(ability) is not GameAbilityParts parts) return;
        List<EffectEdit> now = [.. Edits];
        foreach ((GameEffect effect, AbilityEffect made) in parts.OnTargets.Zip(onTargets).Concat(parts.OnItself.Zip(onItself)))
        {
            if (effect.Field is null || made.Amount is not double amount) continue;
            int at = now.FindIndex(edit => edit.IsOf(effect));
            if (at >= 0 && now[at].Amount == amount) continue;
            if (at >= 0) now.RemoveAt(at);
            if (effect.Effect.Amount != amount) now.Add(EffectEdit.For(ability, effect, amount));
        }
        Edits = now;
    }

    /// <summary>Gives abilities the game's numbers again, and every other one with the same effects.</summary>
    public void LetGo(IEnumerable<string> abilities) => Edits = Without(Edits, abilities);

    /// <summary>Changes without those of some abilities, and of every other one with the same effects.</summary>
    public IReadOnlyList<EffectEdit> Without(IReadOnlyList<EffectEdit> edits, IEnumerable<string> abilities)
    {
        HashSet<string> packs = [.. abilities.SelectMany(ability => Of(ability)?.Effects ?? []).Select(effect => effect.Pack)];
        return [.. edits.Where(edit => !packs.Contains(edit.Pack))];
    }
}
