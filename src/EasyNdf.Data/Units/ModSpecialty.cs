using System.Text.Json.Nodes;

namespace EasyNdf.Data.Units;

/// <summary>
/// A specialty the open mod adds to WARNO, made with the Specialties pop-up's New Specialty: its code name (as units'
/// SpecialtiesList name it), its name and description in the game's tooltip, and its icon, a game specialty's or a
/// picture of the user's own. The Armory's Units preset writes it as locked rules (<see cref="SpecialtyChangeRules"/>).
/// </summary>
public sealed class ModSpecialty
{
    /// <summary>Its code name, as units name it: "_mine_layer". Traits start with "_".</summary>
    public string Name { get; set; } = "";

    /// <summary>Its name in the game's tooltip: "Mine Layer".</summary>
    public string Title { get; set; } = "";

    /// <summary>The text under the name in the game's tooltip; may be empty.</summary>
    public string Description { get; set; } = "";

    /// <summary>The game texture its icon is, as the game's specialties name theirs ("Texture_Speciality_Icon_AA"); null for a picture of its own or none.</summary>
    public string? GameTexture { get; set; }

    /// <summary>A picture of the user's own for its icon, kept with the app's pictures as a plain .png; null for a game icon or none.</summary>
    public string? PictureFile { get; set; }

    /// <summary>What it does to the values of the units that have it, in the order they were added.</summary>
    public List<SpecialtyValue> Values { get; set; } = [];

    /// <summary>The game's abilities it gives the units that have it, as the game names them without "Capacite_": "Choc".</summary>
    public List<string> Abilities { get; set; } = [];

    /// <summary>Whether the game's tooltip lists what it does under the description.</summary>
    public bool ListInTooltip { get; set; } = true;

    /// <summary>
    /// Whether it changes the game's specialty of its code name (its icon, texts and what it does) instead of adding
    /// one; its code name then stays the game's.
    /// </summary>
    public bool EditsGame { get; set; }

    /// <summary>
    /// For a game specialty's change: whether its name and description are the game's, so the game's texts in every
    /// language stay (unless the tooltip lists what it does).
    /// </summary>
    public bool KeepsTexts { get; set; }

    /// <summary>For a game specialty's change: whether the game's file gives it no line for its name, or for its hint, so that one is added.</summary>
    public bool HasNoTitleLine { get; set; }

    /// <inheritdoc cref="HasNoTitleLine"/>
    public bool HasNoDescriptionLine { get; set; }

    /// <summary>Whether the game's specialty of its code name is taken out of the game's list (Delete Specialty… on a game one).</summary>
    public bool Removed { get; set; }

    /// <summary>
    /// For a deleted game specialty: the units Delete took it off, by descriptor, which Restore gives it back to; null
    /// for one deleted before this was kept.
    /// </summary>
    public List<string>? TakenFrom { get; set; }

    /// <summary>
    /// The longer text at the bottom of the game's tooltip ("Tooltip, More"); null for none, or for a game specialty's
    /// change, the game's own, which then stays in every language. Empty takes the game's away.
    /// </summary>
    public string? More { get; set; }

    /// <summary>For a game specialty's change: whether the game's file gives it no line for its longer text, so that one is added.</summary>
    public bool HasNoMoreLine { get; set; }

    /// <summary>
    /// Whether its rules were made editable: they are the user's own then, and the Armory no longer makes or changes them. What
    /// it does to the units that have it stays, in those units' rules.
    /// </summary>
    public bool KeptByHand { get; set; }

    /// <summary>The longest code name taken.</summary>
    public const int LongestName = 60;

    /// <summary>Whether a code name is one a specialty may have: letters, digits and "_", not starting with a digit.</summary>
    public static bool IsName(string name) =>
        name.Length is > 0 and <= LongestName && !char.IsAsciiDigit(name[0]) && name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '_');

    /// <summary>
    /// A code name made from a name, as the game's traits are: "Mine Layer" is "_mine_layer". Letters other than a to z
    /// and digits are left out; empty when none is left.
    /// </summary>
    public static string NameFrom(string title)
    {
        var made = new System.Text.StringBuilder("_");
        foreach (char letter in title.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(letter)) made.Append(letter);
            else if (made[^1] != '_') made.Append('_');
        }
        string name = made.ToString().TrimEnd('_');
        if (name.Length > LongestName) name = name[..LongestName].TrimEnd('_');
        return name.Length <= 1 ? "" : name;
    }

    /// <summary>The mod's specialty of a code name; null when it adds none.</summary>
    public static ModSpecialty? Of(Mod mod, string name) => mod.Specialties.FirstOrDefault(specialty => specialty.Name == name);

    /// <summary>
    /// A specialty's rules deleted: a changed one of the game's is the game's again, a deleted one too, on the units Delete
    /// took it off, and one of the mod's own is taken off its units with it: the game closes when its Armory is opened while
    /// any unit has one not in its list.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="name">The specialty's code name.</param>
    /// <param name="units">The game's units by descriptor, before the mod's changes.</param>
    public static void TakeBack(Mod mod, string name, IReadOnlyDictionary<string, Unit> units)
    {
        if (Of(mod, name) is not ModSpecialty specialty) return;
        void Change(UnitValues values, string unit, IReadOnlyList<string>? game)
        {
            if (values.Specialties is not { } has) return;
            if (!specialty.EditsGame) values.Specialties = [.. has.Where(each => each != name)];
            // deleted before the units were kept: those that had it and whose specialties the mod sets without it
            else if (specialty.Removed && (specialty.TakenFrom?.Contains(unit) ?? game?.Contains(name) == true)) values.Specialties = WithBack([.. has], name, game);
        }
        foreach (UnitEdit edit in mod.UnitEdits.ToList())
        {
            IReadOnlyList<string>? game = units.GetValueOrDefault(edit.Descriptor)?.Specialties;
            Change(edit, edit.Descriptor, game);
            // a list that is the game's again is no change
            if (game is not null && edit.Specialties?.SequenceEqual(game, StringComparer.Ordinal) == true) edit.Specialties = null;
            UnitEdit.LetGoOfIfEmpty(mod, edit.Descriptor);
        }
        foreach (ModUnit added in mod.Units) Change(added, added.Descriptor, units.GetValueOrDefault(added.MadeFrom)?.Specialties);
        mod.Specialties.RemoveAll(each => each.Name == name);
    }

    /// <summary>A unit's specialties with one it had before the mod's changes back in its place; at the end when it had none of it.</summary>
    public static List<string> WithBack(List<string> specialties, string name, IReadOnlyList<string>? before)
    {
        if (specialties.Contains(name)) return specialties;
        int place = before is null ? -1 : before.ToList().IndexOf(name);
        int at = place < 0 ? -1 : specialties.FindIndex(each => before!.Skip(place + 1).Contains(each));
        List<string> back = [.. specialties];
        back.Insert(at < 0 ? back.Count : at, name);
        return back;
    }

    /// <summary>A copy that shares nothing with this one.</summary>
    public ModSpecialty Copy() => FromJson(ToJson());

    /// <summary>The specialty as an entry of the mod file's <c>Specialties</c>.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Name"] = Name, ["Title"] = Title };
        if (Description != "") json["Description"] = Description;
        if (GameTexture is not null) json["GameTexture"] = GameTexture;
        if (PictureFile is not null) json["PictureFile"] = PictureFile;
        if (Values.Count > 0) json["Values"] = new JsonArray([.. Values.Select(value => (JsonNode)value.ToJson())]);
        if (Abilities.Count > 0) json["Abilities"] = new JsonArray([.. Abilities.Select(name => (JsonNode)name)]);
        if (!ListInTooltip) json["ListInTooltip"] = false;
        if (EditsGame) json["EditsGame"] = true;
        if (KeepsTexts) json["KeepsTexts"] = true;
        if (HasNoTitleLine) json["HasNoTitleLine"] = true;
        if (HasNoDescriptionLine) json["HasNoDescriptionLine"] = true;
        if (Removed) json["Removed"] = true;
        if (TakenFrom is not null) json["TakenFrom"] = new JsonArray([.. TakenFrom.Select(unit => (JsonNode)unit)]);
        if (More is not null) json["More"] = More;
        if (HasNoMoreLine) json["HasNoMoreLine"] = true;
        if (KeptByHand) json["KeptByHand"] = true;
        return json;
    }

    /// <summary>Reads an entry of the mod file's <c>Specialties</c>.</summary>
    public static ModSpecialty FromJson(JsonObject json)
    {
        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        return new ModSpecialty
        {
            Name = Text(json["Name"]) ?? "",
            Title = Text(json["Title"]) ?? "",
            Description = Text(json["Description"]) ?? "",
            GameTexture = Text(json["GameTexture"]),
            PictureFile = Text(json["PictureFile"]),
            Values = [.. (json["Values"] as JsonArray ?? []).OfType<JsonObject>().Select(SpecialtyValue.FromJson).OfType<SpecialtyValue>()],
            Abilities = [.. (json["Abilities"] as JsonArray ?? []).Select(Text).OfType<string>().Where(name => name != "")],
            ListInTooltip = !JsonValues.IsFalse(json["ListInTooltip"]),
            EditsGame = json["EditsGame"] is JsonValue edits && edits.TryGetValue(out bool editsGame) && editsGame,
            KeepsTexts = json["KeepsTexts"] is JsonValue keeps && keeps.TryGetValue(out bool keepsTexts) && keepsTexts,
            HasNoTitleLine = json["HasNoTitleLine"] is JsonValue noTitle && noTitle.TryGetValue(out bool hasNoTitle) && hasNoTitle,
            HasNoDescriptionLine = json["HasNoDescriptionLine"] is JsonValue noDescription && noDescription.TryGetValue(out bool hasNoDescription) && hasNoDescription,
            Removed = json["Removed"] is JsonValue removed && removed.TryGetValue(out bool isRemoved) && isRemoved,
            TakenFrom = json["TakenFrom"] is JsonArray taken ? [.. taken.Select(Text).OfType<string>()] : null,
            More = Text(json["More"]),
            HasNoMoreLine = json["HasNoMoreLine"] is JsonValue noMore && noMore.TryGetValue(out bool hasNoMore) && hasNoMore,
            KeptByHand = json["KeptByHand"] is JsonValue byHand && byHand.TryGetValue(out bool keptByHand) && keptByHand,
        };
    }
}

/// <summary>A change a specialty makes to a value of the units that have it: "Cost", Add, 10.</summary>
/// <param name="Field">The value, as <see cref="UnitField"/> names it (an <see cref="EditableStat"/>).</param>
/// <param name="How"><see cref="Set"/>, <see cref="Add"/> or <see cref="Multiply"/>.</param>
/// <param name="Amount">The amount: the value set, added (below 0 takes away) or multiplied by.</param>
public sealed record SpecialtyValue(string Field, string How, double Amount)
{
    /// <summary>The ways a specialty changes a value.</summary>
    public const string Set = "Set", Add = "Add", Multiply = "Multiply";

    /// <summary>The value as an entry of a specialty's <c>Values</c>.</summary>
    public JsonObject ToJson() => new() { ["Field"] = Field, ["How"] = How, ["Amount"] = Amount };

    /// <summary>Reads an entry of a specialty's <c>Values</c>; null for one that is not a change the Armory makes.</summary>
    public static SpecialtyValue? FromJson(JsonObject json)
    {
        string field = json["Field"] is JsonValue f && f.TryGetValue(out string? fieldName) ? fieldName : "";
        string how = json["How"] is JsonValue h && h.TryGetValue(out string? howName) ? howName : "";
        double? amount = JsonValues.Number(json["Amount"]);
        return EditableStat.Of(field) is null || how is not (Set or Add or Multiply) || amount is null ? null : new SpecialtyValue(field, how, amount.Value);
    }
}
