using System.Text.Json.Nodes;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// A weapon trait the open mod adds to WARNO, made with the Weapon Traits pop-up's New Trait, or its change to one of the
/// game's: its code name (as weapons' TraitsToken lists it), its name and description in the game's tooltip, its icon, and
/// what it does to the weapon, to the units that have the weapon and to the units near each hit. The Armory's Weapons
/// preset writes it as locked rules (<see cref="WeaponTraitChangeRules"/>).
/// </summary>
public sealed class ModWeaponTrait
{
    /// <summary>Its code name, as weapons list it: "overcharged"; a game trait's own for a change to it: "KINETIC".</summary>
    public string Name { get; set; } = "";

    /// <summary>Its name in the game's tooltip: "Overcharged".</summary>
    public string Title { get; set; } = "";

    /// <summary>The text under the name in the game's tooltip; may be empty.</summary>
    public string Description { get; set; } = "";

    /// <summary>The game texture its icon is, as the game's traits name theirs ("Texture_Trait_Icon_ke"); null for a picture of its own or none.</summary>
    public string? GameTexture { get; set; }

    /// <summary>A picture of the user's own for its icon, kept with the app's pictures as a plain .png; null for a game icon or none.</summary>
    public string? PictureFile { get; set; }

    /// <summary>Whether WARNO's Armory lists it in its Weapon filter.</summary>
    public bool InFilter { get; set; } = true;

    /// <summary>What it does to the weapon's values, in the order they were added.</summary>
    public List<TraitValue> Values { get; set; } = [];

    /// <summary>What it does to the values of every unit that has the weapon.</summary>
    public List<SpecialtyValue> UnitValues { get; set; } = [];

    /// <summary>The abilities it gives every unit that has the weapon, as the game names them without "Capacite_" (<see cref="SpecialtyAbilities"/>).</summary>
    public List<string> UnitAbilities { get; set; } = [];

    /// <summary>The abilities it gives the units near each hit, each for some seconds.</summary>
    public List<TraitImpact> Impact { get; set; } = [];

    /// <summary>Whether the game's tooltip lists what it does under the description.</summary>
    public bool ListInTooltip { get; set; } = true;

    /// <summary>Whether it changes the game's trait of its code name instead of adding one; its code name then stays the game's.</summary>
    public bool EditsGame { get; set; }

    /// <summary>For a game trait's change: whether its name and description are the game's, so the game's texts in every language stay.</summary>
    public bool KeepsTexts { get; set; }

    /// <summary>For a game trait's change: whether the game's file gives it no line for its name, or for its description, so that one is added.</summary>
    public bool HasNoTitleLine { get; set; }

    /// <inheritdoc cref="HasNoTitleLine"/>
    public bool HasNoDescriptionLine { get; set; }

    /// <summary>Whether the game's trait of its code name is taken out of the game's list (Delete Trait… on a game one).</summary>
    public bool Removed { get; set; }

    /// <summary>For a deleted game trait: the weapons Delete took it off, by descriptor, which Restore gives it back to.</summary>
    public List<string>? TakenFrom { get; set; }

    /// <summary>Whether its rules were made editable: they are the user's own then, and the Armory no longer makes or changes them.</summary>
    public bool KeptByHand { get; set; }

    /// <summary>Whether it does anything besides showing its icon.</summary>
    public bool HasEffect => !Removed && (Values.Count > 0 || UnitValues.Count > 0 || UnitAbilities.Count > 0 || Impact.Count > 0);

    /// <summary>Whether a code name is one a trait of the mod's own may have: letters, digits and "_", not starting with a digit.</summary>
    public static bool IsName(string name) => ModSpecialty.IsName(name);

    /// <summary>A code name made from a name: "Bigger Charge" is "bigger_charge"; empty when no letter from a to z or digit is in it.</summary>
    public static string NameFrom(string title)
    {
        string name = ModSpecialty.NameFrom(title).TrimStart('_');
        return name.Length > 0 && char.IsAsciiDigit(name[0]) ? "_" + name : name;
    }

    /// <summary>The mod's trait of a code name; null when it adds and changes none of that name.</summary>
    public static ModWeaponTrait? Of(Mod mod, string name) => mod.WeaponTraits.FirstOrDefault(trait => trait.Name == name);

    // ---- taking one away, and giving it back ----

    /// <summary>
    /// Deletes a trait: every weapon of the mod loses it, as the game closes when its Armory opens on a weapon with a trait it
    /// has no entry of. One of the mod's own is taken out of the mod, with its effect; one of the game's is taken out of the
    /// game's list, and off the game's weapons that have it (<see cref="TakenFrom"/>). What the game itself gave a weapon with
    /// it stays the weapon's.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="name">The trait's code name.</param>
    /// <param name="game">The game's trait, for one of the game's; null for one of the mod's own.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    /// <param name="fromOthers">Whether the game's weapons the mod does not change lose it too.</param>
    public static void Delete(Mod mod, string name, WeaponTrait? game, IReadOnlyList<Weapon> weapons, bool fromOthers = true)
    {
        if (game is null)
        {
            RenameAndDelete(mod, new Dictionary<string, string>(), [name], weapons);
            return;
        }
        foreach (Weapon weapon in weapons.Where(weapon => weapon.Traits.Contains(name)))
            if (WeaponEdit.Of(mod, weapon.Descriptor) is WeaponEdit edit) edit.Traits ??= weapon.Traits;
            else if (fromOthers) WeaponEdit.For(mod, weapon.Descriptor).Traits = weapon.Traits;
        List<string> taken = [.. mod.WeaponEdits.Where(edit => edit.Traits?.Contains(name) == true).Select(edit => edit.Descriptor), .. mod.Weapons.Where(copy => copy.Traits?.Contains(name) == true).Select(copy => copy.Descriptor)];
        TakeIconOff(mod, name);
        ModWeaponTrait entry = Of(mod, name) ?? For(mod, game);
        entry.Removed = true;
        entry.TakenFrom = taken.Count > 0 ? taken : null;
    }

    /// <summary>A deleted trait of the game's back in its list, and on the weapons Delete took it off; its change by the mod, if it had one, as it was.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="name">The trait's code name.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    public static void Restore(Mod mod, string name, IReadOnlyList<Weapon> weapons)
    {
        if (Of(mod, name) is not ModWeaponTrait trait) return;
        foreach (string descriptor in trait.TakenFrom ?? [])
        {
            if (mod.Weapons.FirstOrDefault(each => each.Descriptor == descriptor) is ModWeapon copy)
            {
                if (copy.Traits is IReadOnlyList<string> its && !its.Contains(name)) copy.Traits = [.. its, name];
                continue;
            }
            if (weapons.FirstOrDefault(weapon => weapon.Descriptor == descriptor) is not Weapon weapon) continue;
            WeaponEdit edit = WeaponEdit.For(mod, descriptor);
            // in its place among the weapon's traits; a list that is the game's again is no change
            List<string> own = [.. (edit.Traits ?? weapon.Traits).Append(name).Distinct()];
            List<string> now = [.. weapon.Traits.Where(own.Contains), .. own.Except(weapon.Traits)];
            edit.Traits = now.SequenceEqual(weapon.Traits, StringComparer.Ordinal) ? null : now;
            WeaponEdit.LetGoOfIfEmpty(mod, descriptor);
        }
        trait.Removed = false;
        trait.TakenFrom = null;
        if (!trait.ChangesGame) mod.WeaponTraits.Remove(trait);
    }

    /// <summary>
    /// A trait's rules deleted: a changed trait of the game's is the game's again, a deleted one too, on the weapons Delete
    /// took it off, and one of the mod's own is taken off its weapons with it.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="name">The trait's code name.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    public static void TakeBack(Mod mod, string name, IReadOnlyList<Weapon> weapons)
    {
        if (Of(mod, name) is not ModWeaponTrait trait) return;
        if (!trait.EditsGame) Delete(mod, name, null, weapons);
        else if (trait.Removed) Restore(mod, name, weapons);
        mod.WeaponTraits.Remove(trait);
    }

    /// <summary>
    /// Traits' new code names on every weapon the mod changes or adds, and those of the mod's own that are deleted taken off them,
    /// icon and effect, and out of the mod. All at once, as one can take the name another had. A weapon left with its own traits is
    /// no longer changed.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="renamed">The new code names, by the old.</param>
    /// <param name="deleted">The code names, as the mod has them, of its own traits that are deleted.</param>
    /// <param name="weapons">The weapons before the mod's changes.</param>
    public static void RenameAndDelete(Mod mod, IReadOnlyDictionary<string, string> renamed, IReadOnlyCollection<string> deleted, IReadOnlyList<Weapon> weapons)
    {
        if (renamed.Count == 0 && deleted.Count == 0) return;
        bool Changes(IReadOnlyList<string>? traits) => traits?.Any(trait => renamed.ContainsKey(trait) || deleted.Contains(trait)) == true;
        List<string> Now(IReadOnlyList<string> traits) => [.. traits.Where(trait => !deleted.Contains(trait)).Select(trait => renamed.GetValueOrDefault(trait, trait)).Distinct()];
        foreach (WeaponValues values in mod.WeaponEdits.Cast<WeaponValues>().Concat(mod.Weapons).ToList())
        {
            if (Changes(values.EffectsGiven)) values.EffectsGiven = Now(values.EffectsGiven!) is { Count: > 0 } given ? given : null;
            if (Changes(values.EffectsTaken)) values.EffectsTaken = Now(values.EffectsTaken!) is { Count: > 0 } taken ? taken : null;
            if (Changes(values.Traits))
            {
                values.Traits = Now(values.Traits!);
                if (values is WeaponEdit its && weapons.FirstOrDefault(weapon => weapon.Descriptor == its.Descriptor)?.Traits.SequenceEqual(values.Traits, StringComparer.Ordinal) == true) values.Traits = null;
            }
            if (values is WeaponEdit edit) WeaponEdit.LetGoOfIfEmpty(mod, edit.Descriptor);
        }
        mod.WeaponTraits.RemoveAll(trait => !trait.EditsGame && deleted.Contains(trait.Name));
    }

    private static void TakeIconOff(Mod mod, string name)
    {
        foreach (WeaponValues values in mod.WeaponEdits.Cast<WeaponValues>().Concat(mod.Weapons))
            if (values.Traits?.Contains(name) == true) values.Traits = [.. values.Traits.Where(trait => trait != name)];
    }

    /// <summary>The mod's entry for one of the game's traits, as the game has it: put in, to be changed.</summary>
    private static ModWeaponTrait For(Mod mod, WeaponTrait game)
    {
        ModWeaponTrait entry = FromGame(game);
        mod.WeaponTraits.Add(entry);
        return entry;
    }

    /// <summary>One of the game's traits as a change to it that changes nothing yet.</summary>
    public static ModWeaponTrait FromGame(WeaponTrait game) => new()
    {
        Name = game.Token, Title = game.Name, Description = game.Description, GameTexture = game.Texture, InFilter = game.InFilter, ListInTooltip = false,
        EditsGame = true, KeepsTexts = true, HasNoTitleLine = game.HasNoTitleLine, HasNoDescriptionLine = game.HasNoDescriptionLine, IsAsGame = true,
    };

    /// <summary>Whether a change to one of the game's traits still changes nothing of it, as when it was only deleted.</summary>
    public bool IsAsGame { get; set; }

    private bool ChangesGame => !IsAsGame;

    /// <summary>One of the mod's abilities taken off this trait, where it gives it to units or leaves it where a weapon hits.</summary>
    /// <param name="ability">The ability's code name.</param>
    public void LetGoOfAbility(string ability)
    {
        UnitAbilities.Remove(AbilityChangeRules.Prefix + ability);
        Impact.RemoveAll(impact => impact.Ability == ability);
    }

    /// <summary>A copy that shares nothing with this one.</summary>
    public ModWeaponTrait Copy() => FromJson(ToJson());

    /// <summary>The trait as an entry of the mod file's <c>WeaponTraits</c>.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Name"] = Name, ["Title"] = Title };
        if (Description != "") json["Description"] = Description;
        if (GameTexture is not null) json["GameTexture"] = GameTexture;
        if (PictureFile is not null) json["PictureFile"] = PictureFile;
        if (!InFilter) json["InFilter"] = false;
        if (Values.Count > 0) json["Values"] = new JsonArray([.. Values.Select(value => (JsonNode)value.ToJson())]);
        if (UnitValues.Count > 0) json["UnitValues"] = new JsonArray([.. UnitValues.Select(value => (JsonNode)value.ToJson())]);
        if (UnitAbilities.Count > 0) json["UnitAbilities"] = new JsonArray([.. UnitAbilities.Select(name => (JsonNode)name)]);
        if (Impact.Count > 0) json["Impact"] = new JsonArray([.. Impact.Select(impact => (JsonNode)impact.ToJson())]);
        if (!ListInTooltip) json["ListInTooltip"] = false;
        if (EditsGame) json["EditsGame"] = true;
        if (KeepsTexts) json["KeepsTexts"] = true;
        if (HasNoTitleLine) json["HasNoTitleLine"] = true;
        if (HasNoDescriptionLine) json["HasNoDescriptionLine"] = true;
        if (Removed) json["Removed"] = true;
        if (TakenFrom is not null) json["TakenFrom"] = new JsonArray([.. TakenFrom.Select(weapon => (JsonNode)weapon)]);
        if (KeptByHand) json["KeptByHand"] = true;
        if (IsAsGame) json["IsAsGame"] = true;
        return json;
    }

    /// <summary>Reads an entry of the mod file's <c>WeaponTraits</c>; a change it does not know is left out.</summary>
    public static ModWeaponTrait FromJson(JsonObject json)
    {
        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        bool Is(string key) => json[key] is JsonValue value && value.TryGetValue(out bool on) && on;
        return new ModWeaponTrait
        {
            Name = Text(json["Name"]) ?? "",
            Title = Text(json["Title"]) ?? "",
            Description = Text(json["Description"]) ?? "",
            GameTexture = Text(json["GameTexture"]),
            PictureFile = Text(json["PictureFile"]),
            InFilter = !JsonValues.IsFalse(json["InFilter"]),
            Values = [.. (json["Values"] as JsonArray ?? []).OfType<JsonObject>().Select(TraitValue.FromJson).OfType<TraitValue>()],
            UnitValues = [.. (json["UnitValues"] as JsonArray ?? []).OfType<JsonObject>().Select(SpecialtyValue.FromJson).OfType<SpecialtyValue>()],
            UnitAbilities = [.. (json["UnitAbilities"] as JsonArray ?? []).Select(Text).OfType<string>().Where(name => name != "")],
            Impact = [.. (json["Impact"] as JsonArray ?? []).OfType<JsonObject>().Select(TraitImpact.FromJson).OfType<TraitImpact>()],
            ListInTooltip = !JsonValues.IsFalse(json["ListInTooltip"]),
            EditsGame = Is("EditsGame"),
            KeepsTexts = Is("KeepsTexts"),
            HasNoTitleLine = Is("HasNoTitleLine"),
            HasNoDescriptionLine = Is("HasNoDescriptionLine"),
            Removed = Is("Removed"),
            TakenFrom = json["TakenFrom"] is JsonArray taken ? [.. taken.Select(Text).OfType<string>()] : null,
            KeptByHand = Is("KeptByHand"),
            IsAsGame = Is("IsAsGame"),
        };
    }
}

/// <summary>
/// A change a trait makes to a value of the weapons that have it: "Damage", Multiply, 1.2, or a switch or choice set as the
/// file writes it: "TandemCharge", "True".
/// </summary>
/// <param name="Field">The value, as <see cref="WeaponField"/> names it (a <see cref="WeaponStat"/> or a <see cref="WeaponChoice"/>).</param>
/// <param name="How"><see cref="SpecialtyValue.Set"/>, <see cref="SpecialtyValue.Add"/> or <see cref="SpecialtyValue.Multiply"/>; always Set for a switch or choice.</param>
/// <param name="Amount">The number set, added (below 0 takes away) or multiplied by; 0 for a switch or choice.</param>
/// <param name="Choice">What a switch or choice is set to, as the file writes it; null for a number.</param>
public sealed record TraitValue(string Field, string How, double Amount, string? Choice = null)
{
    /// <summary>The value as an entry of a trait's <c>Values</c>.</summary>
    public JsonObject ToJson() => Choice is not null ? new() { ["Field"] = Field, ["Choice"] = Choice } : new() { ["Field"] = Field, ["How"] = How, ["Amount"] = Amount };

    /// <summary>Reads an entry of a trait's <c>Values</c>; null for one that is not a change the Armory makes.</summary>
    public static TraitValue? FromJson(JsonObject json)
    {
        string field = JsonValues.AsText(json["Field"]), choice = JsonValues.AsText(json["Choice"]), how = JsonValues.AsText(json["How"]);
        if (choice != "") return WeaponChoice.Of(field) is null ? null : new TraitValue(field, SpecialtyValue.Set, 0, choice);
        return WeaponStat.Of(field) is null || how is not (SpecialtyValue.Set or SpecialtyValue.Add or SpecialtyValue.Multiply) || JsonValues.Number(json["Amount"]) is not double amount
            ? null : new TraitValue(field, how, amount);
    }
}

/// <summary>An ability of the mod's own a trait gives the units near each hit of its weapon.</summary>
/// <param name="Ability">The ability, by its code name (<see cref="ModAbility.Name"/>): its range is measured from the hit.</param>
/// <param name="Seconds">How long it lasts after the hit.</param>
public sealed record TraitImpact(string Ability, double Seconds)
{
    /// <summary>The ability as an entry of a trait's <c>Impact</c>.</summary>
    public JsonObject ToJson() => new() { ["Ability"] = Ability, ["Seconds"] = Seconds };

    /// <summary>Reads an entry of a trait's <c>Impact</c>; null for one with no ability or no time.</summary>
    public static TraitImpact? FromJson(JsonObject json) =>
        JsonValues.AsText(json["Ability"]) is { Length: > 0 } ability && JsonValues.Number(json["Seconds"]) is double and > 0 and double seconds ? new TraitImpact(ability, seconds) : null;
}
