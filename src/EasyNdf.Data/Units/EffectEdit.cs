using System.Text.Json.Nodes;

namespace EasyNdf.Data.Units;

/// <summary>
/// A number a mod changes in an effect of one of the game's abilities (<see cref="Mod.EffectEdits"/>): 40% less suppression
/// for Resolute, not 20%. It counts for every unit with the ability, and for every ability with the same pack of effects,
/// as the game's two for instructors. Written as an Edit rule on EffetsSurUnite.ndf (<see cref="AbilityChangeRules"/>).
/// </summary>
/// <param name="Ability">The ability it was changed in, which its rule is named after: "resolute".</param>
/// <param name="Pack">The pack the effect is in: "UnitEffect_resolute".</param>
/// <param name="Place">Which of the pack's effects it is, counted from 0.</param>
/// <param name="Type">The effect's type, by which it is found when a game update moves it in its pack.</param>
/// <param name="Field">The property its number is in: "BonusDamage".</param>
/// <param name="Amount">The number.</param>
public sealed record EffectEdit(string Ability, string Pack, int Place, string Type, string Field, double Amount)
{
    /// <summary>Whether it is a change to this effect.</summary>
    public bool IsOf(GameEffect effect) => effect.Pack == Pack && effect.Place == Place && effect.Type == Type && effect.Field == Field;

    /// <summary>The change of an effect's number, made in an ability.</summary>
    public static EffectEdit For(string ability, GameEffect effect, double amount) => new(ability, effect.Pack, effect.Place, effect.Type, effect.Field!, amount);

    /// <summary>The change as an entry of the mod file's <c>EffectEdits</c>.</summary>
    public JsonObject ToJson() => new() { ["Ability"] = Ability, ["Pack"] = Pack, ["Place"] = Place, ["Type"] = Type, ["Field"] = Field, ["Amount"] = Amount };

    /// <summary>Reads an entry of the mod file's <c>EffectEdits</c>; null for one that says too little.</summary>
    public static EffectEdit? FromJson(JsonObject json)
    {
        string Text(string name) => json[name] is JsonValue value && value.TryGetValue(out string? text) ? text.Trim() : "";
        return Text("Pack") is { Length: > 0 } pack && Text("Type") is { Length: > 0 } type && Text("Field") is { Length: > 0 } field && JsonValues.Number(json["Amount"]) is double amount
            ? new EffectEdit(Text("Ability"), pack, (int)Math.Max(0, JsonValues.Number(json["Place"]) ?? 0), type, field, amount) : null;
    }

    /// <summary>
    /// Follows a game update that moved effects in their packs: a change whose place now holds another effect goes where its
    /// pack has one of its type, when there is only one. One that is gone stays as it is, and its rule changes nothing.
    /// </summary>
    /// <returns>Whether any moved.</returns>
    public static bool Follow(Mod mod, IReadOnlyDictionary<string, GameAbilityParts> abilities)
    {
        bool moved = false;
        for (int index = 0; index < mod.EffectEdits.Count; index++)
        {
            EffectEdit edit = mod.EffectEdits[index];
            List<GameEffect> pack = [.. abilities.Values.SelectMany(ability => ability.Effects).Where(effect => effect.Pack == edit.Pack).DistinctBy(effect => effect.Place)];
            if (pack.Any(edit.IsOf)) continue;
            if (pack.Where(effect => effect.Type == edit.Type && effect.Field == edit.Field).ToList() is not [GameEffect now]) continue;
            mod.EffectEdits[index] = edit with { Place = now.Place };
            moved = true;
        }
        return moved;
    }
}
