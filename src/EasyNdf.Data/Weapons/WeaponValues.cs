using System.Text.Json.Nodes;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// The values the Armory lets the user give a weapon (<see cref="WeaponStat.All"/>, <see cref="WeaponChoice.All"/>), by
/// field. A value not given keeps the weapon's own, so only what the user changes is written. Shared by the open mod's
/// changes to the game's weapons (<see cref="WeaponEdit"/>) and the weapons it adds as copies (<see cref="ModWeapon"/>).
/// </summary>
public abstract class WeaponValues
{
    private readonly Dictionary<string, double> given = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> chosen = new(StringComparer.Ordinal);

    /// <summary>Properties a trait's effect adds to a weapon that lacks them, or takes out of it (<see cref="TraitEffects"/>): worked out anew each time, never saved.</summary>
    private readonly HashSet<string> putIn = new(StringComparer.Ordinal), takenOut = new(StringComparer.Ordinal);

    /// <summary>A value given, by its field (<see cref="WeaponField"/>); null when it is not given.</summary>
    public double? Given(string field) => given.TryGetValue(field, out double value) ? value : null;

    /// <summary>
    /// Gives a value, by its field (<see cref="WeaponField"/>), or takes it back with null. Those the game writes as
    /// whole numbers are rounded to one; a field that cannot be changed is not taken.
    /// </summary>
    /// <param name="field">The value's field.</param>
    /// <param name="value">The value, as the Armory shows it; null to take it back.</param>
    /// <param name="game">The game of the weapon, which says what is whole (<see cref="WeaponStat.IsWholeIn"/>); null for WARNO.</param>
    public void Give(string field, double? value, GameTitle? game = null)
    {
        if (WeaponStat.Of(field) is not WeaponStat stat) return;
        if (value is double number) given[field] = stat.IsWholeIn(game) ? Math.Round(number) : number;
        else given.Remove(field);
    }

    /// <summary>A switch or choice given (<see cref="WeaponChoice"/>), as the file writes it; null when it is not given.</summary>
    public string? Chosen(string field) => chosen.GetValueOrDefault(field);

    /// <summary>
    /// Gives a switch or choice (<see cref="WeaponChoice"/>), as the file writes it ("True", "EFXPower/Moyen"), or takes
    /// it back with null; a field that is not one is not taken.
    /// </summary>
    public void Choose(string field, string? written)
    {
        if (WeaponChoice.Of(field) is null) return;
        if (written is not null) chosen[field] = written;
        else chosen.Remove(field);
    }

    /// <summary>Has a switch or choice given written even where the weapon has no such property: a trait's effect adds it.</summary>
    internal void PutIn(string field) => putIn.Add(field);

    /// <summary>Takes a property out of the weapon: a trait's effect the game writes as one more property goes with it.</summary>
    internal void TakeOut(string field)
    {
        given.Remove(field);
        chosen.Remove(field);
        takenOut.Add(field);
    }

    /// <summary>Whether a switch or choice given is added to a weapon without it.</summary>
    internal bool IsPutIn(string field) => putIn.Contains(field);

    /// <summary>The properties taken out of the weapon.</summary>
    internal IReadOnlyCollection<string> TakenOut => takenOut;

    /// <summary>
    /// The picture given, by the game's texture name ("Texture_Interface_Weapon_M68_120"): another weapon's, chosen
    /// with the Weapon pane's ✎; null to keep the weapon's own.
    /// </summary>
    public string? Picture { get; set; }

    /// <summary>
    /// The traits given, by the game's tokens ("MOTION", "F&amp;F"), in the order the game shows them; null to keep the
    /// weapon's own. Interface only: the icons beside the weapon.
    /// </summary>
    public IReadOnlyList<string>? Traits { get; set; }

    /// <summary>
    /// The traits whose effect the weapon is given, by token: ticked in the Weapon Traits pop-up. A trait shown but not here is
    /// only its icon (as every one ticked before traits had effects); one here but not shown is only its effect. Null for none.
    /// </summary>
    public IReadOnlyList<string>? EffectsGiven { get; set; }

    /// <summary>The traits whose effect the weapon loses, by token: unticked there, with what stands behind them. Null for none.</summary>
    public IReadOnlyList<string>? EffectsTaken { get; set; }

    /// <summary>Whether it gives or takes the effect of any trait.</summary>
    public bool ChangesEffects => EffectsGiven is { Count: > 0 } || EffectsTaken is { Count: > 0 };

    /// <summary>
    /// Takes the values another gives where this one keeps the weapon's: a copy of a weapon whose rules are made editable
    /// has them itself from then on, as those rules run after the copy is made.
    /// </summary>
    public void TakeWhereKept(WeaponValues other)
    {
        Picture ??= other.Picture;
        Traits ??= other.Traits;
        // its own word on a trait's effect stays, the other's is taken for the rest
        IReadOnlyList<string> gives = EffectsGiven ?? [], takes = EffectsTaken ?? [];
        List<string> with = [.. (other.EffectsGiven ?? []).Except(takes).Union(gives)], without = [.. (other.EffectsTaken ?? []).Except(gives).Union(takes)];
        (EffectsGiven, EffectsTaken) = (with.Count > 0 ? with : null, without.Count > 0 ? without : null);
        foreach ((string field, double value) in other.given) given.TryAdd(field, value);
        foreach ((string field, string written) in other.chosen) chosen.TryAdd(field, written);
    }

    /// <summary>The fields of the values given: the picture and traits first, then the numbers, then the switches and choices.</summary>
    public IEnumerable<string> FieldsGiven()
    {
        if (Picture is not null) yield return WeaponField.Picture;
        if (Traits is not null) yield return WeaponField.Traits;
        foreach (WeaponStat stat in WeaponStat.All)
            if (given.ContainsKey(stat.Field)) yield return stat.Field;
        foreach (WeaponChoice choice in WeaponChoice.All)
            if (chosen.ContainsKey(choice.Field)) yield return choice.Field;
    }

    /// <summary>Whether it gives any value at all.</summary>
    public bool GivesAnything => given.Count > 0 || chosen.Count > 0 || Picture is not null || Traits is not null || ChangesEffects;

    /// <summary>
    /// A weapon as it is with these values: <paramref name="weapon"/> with the values given in place of its own, and
    /// everything else (the units carrying it, and what the Armory does not change) its own. A picture given changes the texture's
    /// name only: where the texture's file is, the game's list says (<see cref="ModWeaponView"/> looks it up).
    /// </summary>
    protected internal Weapon Over(Weapon weapon)
    {
        if (Picture is not null) weapon = weapon with { PictureTexture = Picture, PictureSource = null };
        if (Traits is not null) weapon = weapon with { Traits = Traits };
        // first, as it says whether the speed is the weapon's own
        if (Chosen("ProjectileType") is string kind && weapon.FileValue("ProjectileType") is not null) weapon = weapon.OfKind(WeaponLimits.KindOf(kind));
        foreach (WeaponStat stat in WeaponStat.All)
            if (Given(stat.Field) is double value) weapon = stat.Set(weapon, value);
        // a rule cannot set what the ammunition does not have, so neither does the Armory (but for the missile a weapon made a guided one is given)
        foreach (WeaponChoice choice in WeaponChoice.All)
            if (Chosen(choice.Field) is string written && (choice.Read(weapon) is not null || IsPutIn(choice.Field) || WeaponPartners.Adds(this, choice.Field))) weapon = choice.Set(weapon, written);
        foreach (string field in takenOut) weapon = weapon.WithoutFileValue(field);
        return weapon;
    }

    // ---- the mod file ----

    /// <summary>
    /// Adds the values given to an entry of the mod file, as <c>Values: {Damage: 1.5, ...}</c>, and the switches and
    /// choices as <c>Choices: {FxPower: "EFXPower/Moyen", ...}</c>, and the traits as <c>Traits: ["MOTION", ...]</c>.
    /// </summary>
    protected void WriteValues(JsonObject json)
    {
        if (Picture is not null) json["Picture"] = Picture;
        if (Traits is not null) json["Traits"] = new JsonArray([.. Traits.Select(token => (JsonNode?)token)]);
        if (EffectsGiven is { Count: > 0 }) json["EffectsGiven"] = new JsonArray([.. EffectsGiven.Select(token => (JsonNode?)token)]);
        if (EffectsTaken is { Count: > 0 }) json["EffectsTaken"] = new JsonArray([.. EffectsTaken.Select(token => (JsonNode?)token)]);
        if (given.Count > 0)
        {
            var values = new JsonObject();
            foreach (string field in FieldsGiven().Where(given.ContainsKey)) values[field] = given[field];
            json["Values"] = values;
        }
        if (chosen.Count > 0)
        {
            var choices = new JsonObject();
            foreach (string field in FieldsGiven().Where(chosen.ContainsKey)) choices[field] = chosen[field];
            json["Choices"] = choices;
        }
    }

    /// <summary>
    /// Reads the values of an entry of the mod file; a field it does not know is left out. The values are taken as the
    /// file keeps them, already rounded for their game when given (a Steel Division 2 distance can have decimals).
    /// </summary>
    protected void ReadValues(JsonObject json)
    {
        if (JsonValues.AsText(json["Picture"]) is string picture && picture != "") Picture = picture;
        if (json["Traits"] is JsonArray traits) Traits = [.. traits.Select(JsonValues.AsText).Where(token => token != "")];
        if (json["EffectsGiven"] is JsonArray { Count: > 0 } effects) EffectsGiven = [.. effects.Select(JsonValues.AsText).Where(token => token != "")];
        if (json["EffectsTaken"] is JsonArray { Count: > 0 } without) EffectsTaken = [.. without.Select(JsonValues.AsText).Where(token => token != "")];
        if (json["Values"] is JsonObject values)
            foreach ((string field, JsonNode? node) in values)
                if (WeaponStat.Of(field) is not null && node is JsonValue value && value.TryGetValue(out double number)) given[field] = number;
        if (json["Choices"] is JsonObject choices)
            foreach ((string field, JsonNode? node) in choices)
                if (JsonValues.AsText(node) is string written && written != "") Choose(field, written);
    }
}
