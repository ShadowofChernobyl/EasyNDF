using System.Text.Json.Nodes;

namespace EasyNdf.Data.Units;

/// <summary>
/// An ability a mod adds (<see cref="Mod.Abilities"/>), for its specialties to give: who it affects and how far, when
/// it works, and what it does to each target and to the unit itself. Written as a TCapaciteDescriptor, with its
/// effects as TEffectsPackDescriptors and its conditions (<see cref="AbilityChangeRules"/>).
/// </summary>
public sealed class ModAbility
{
    /// <summary>Its code name: letters, digits and "_" (<see cref="ModSpecialty.IsName"/>), "minefield_fear".</summary>
    public string Name { get; set; } = "";

    /// <summary>Its name in the app: "Minefield Fear".</summary>
    public string Title { get; set; } = "";

    /// <summary>How far it reaches, in GRU; 0 for only the unit itself.</summary>
    public int RangeGru { get; set; } = 350;

    /// <summary>Whose units it affects: <see cref="Enemy"/>, <see cref="Allied"/>, <see cref="Own"/> or <see cref="AnySide"/>.</summary>
    public string Affects { get; set; } = Enemy;

    /// <summary>The ways an ability picks its targets' side.</summary>
    public const string Enemy = "Enemy", Allied = "Allied", Own = "Own", AnySide = "Any";

    /// <summary>A tag a unit must have to be a target; null for any unit.</summary>
    public string? OnlyTag { get; set; }

    /// <summary>A tag that keeps a unit from being a target; null for none.</summary>
    public string? NeverTag { get; set; }

    /// <summary>Whose zone a target must be in: "None" (no check), "Any", "Allied", "Own", "Enemy" or "Neutral".</summary>
    public string Zone { get; set; } = "None";

    /// <summary>Whether the unit with the ability is a target too.</summary>
    public bool ItselfToo { get; set; }

    /// <summary>Whether units in buildings can be targets.</summary>
    public bool InBuildings { get; set; } = true;

    /// <summary>Whether units in transports can be targets.</summary>
    public bool InTransports { get; set; } = true;

    /// <summary>Whether the units it carries can be targets.</summary>
    public bool UnitsItCarries { get; set; }

    /// <summary>Whether a unit is a target only while seen.</summary>
    public bool OnlySeen { get; set; } = true;

    /// <summary>Whether the ability works while its unit is carried.</summary>
    public bool FromTransport { get; set; }

    /// <summary>When its range circle shows: "Selected", "SelectedAlone" or "Never".</summary>
    public string Circle { get; set; } = "Selected";

    /// <summary>The range circle's colour (<see cref="AbilityChangeRules.CircleColors"/>).</summary>
    public string CircleColor { get; set; } = "Yellow";

    /// <summary>How it starts: "Auto" (on its own) or "Order" (a button on the unit, on one target).</summary>
    public string Starts { get; set; } = "Auto";

    /// <summary>The value of <see cref="Starts"/> for an ability with a button.</summary>
    public const string Order = "Order";

    /// <summary>For one that starts on order: its button's text; empty for its name.</summary>
    public string ButtonText { get; set; } = "";

    /// <summary>For one that starts on order: the text of its button's tooltip; may be empty.</summary>
    public string ButtonTip { get; set; } = "";

    /// <summary>For one that starts on order: the button's spot in the Special column, 1 to 4; 0 for a free one (<see cref="OnOrder"/>).</summary>
    public int ButtonSpot { get; set; }

    /// <summary>What its button says.</summary>
    public string ButtonLabel => ButtonText.Trim() is { Length: > 0 } text ? text : Title.Trim() is { Length: > 0 } title ? title : Name;

    /// <summary>Seconds from its conditions being met to it working.</summary>
    public double Delay { get; set; }

    /// <summary>Seconds it lasts; null for as long as its conditions hold.</summary>
    public double? Lasts { get; set; }

    /// <summary>How it stacks: "Once" (once per target), "EachUnit" (again from each unit) or "Always".</summary>
    public string Stacking { get; set; } = "Once";

    /// <summary>What the unit with it must be for it to work.</summary>
    public List<AbilityCondition> Conditions { get; set; } = [];

    /// <summary>What it does to each target.</summary>
    public List<AbilityEffect> TargetEffects { get; set; } = [];

    /// <summary>What it does to the unit itself while it has a target.</summary>
    public List<AbilityEffect> SelfEffects { get; set; } = [];

    /// <summary>Whether its rules were made editable, as <see cref="ModSpecialty.KeptByHand"/>: the units it is given to keep it.</summary>
    public bool KeptByHand { get; set; }

    /// <summary>
    /// The code name made from an ability's name: "Minefield Fear" is "minefield_fear". A name with no letters a to z or
    /// digits (Russian, Chinese, Japanese) gets the first free "ability_1"; empty for an empty name.
    /// </summary>
    /// <param name="title">The name typed.</param>
    /// <param name="taken">The code names the mod's other abilities have.</param>
    public static string NameFrom(string title, IReadOnlySet<string> taken)
    {
        string name = ModSpecialty.NameFrom(title).TrimStart('_');
        // "3rd Line": a code name does not start with a digit
        if (name != "" && char.IsAsciiDigit(name[0])) name = "a" + name;
        if (name != "" || title.Trim() == "") return name;
        int number = 1;
        while (taken.Contains("ability_" + number)) number++;
        return "ability_" + number;
    }

    /// <summary>The name a specialty's <see cref="ModSpecialty.Abilities"/> gives it by: "EZ_minefield_fear".</summary>
    public string AbilityName => AbilityChangeRules.Prefix + Name;

    /// <summary>
    /// The name of the second ability its effects on the unit itself are written as, when it has effects on targets
    /// too: WARNO takes only one of the two in an ability. Null when one ability holds it all. A code name never has
    /// "__", so no other ability is named so.
    /// </summary>
    public string? SelfAbilityName => TargetEffects.Count > 0 && SelfEffects.Count > 0 ? AbilityName + "__self" : null;

    /// <summary>A copy, to change without changing this one.</summary>
    public ModAbility Copy() => FromJson(ToJson());

    /// <summary>The ability as an entry of the mod file's <c>Abilities</c>.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["Name"] = Name, ["Title"] = Title, ["RangeGru"] = RangeGru, ["Affects"] = Affects, ["Zone"] = Zone,
            ["ItselfToo"] = ItselfToo, ["InBuildings"] = InBuildings, ["InTransports"] = InTransports, ["UnitsItCarries"] = UnitsItCarries,
            ["OnlySeen"] = OnlySeen, ["FromTransport"] = FromTransport, ["Circle"] = Circle, ["CircleColor"] = CircleColor,
            ["Starts"] = Starts, ["Delay"] = Delay, ["Stacking"] = Stacking,
            ["Conditions"] = new JsonArray([.. Conditions.Select(condition => (JsonNode)condition.ToJson())]),
            ["TargetEffects"] = new JsonArray([.. TargetEffects.Select(effect => (JsonNode)effect.ToJson())]),
            ["SelfEffects"] = new JsonArray([.. SelfEffects.Select(effect => (JsonNode)effect.ToJson())]),
        };
        if (OnlyTag is not null) json["OnlyTag"] = OnlyTag;
        if (NeverTag is not null) json["NeverTag"] = NeverTag;
        if (Lasts is double lasts) json["Lasts"] = lasts;
        if (ButtonText != "") json["ButtonText"] = ButtonText;
        if (ButtonTip != "") json["ButtonTip"] = ButtonTip;
        if (ButtonSpot != 0) json["ButtonSpot"] = ButtonSpot;
        if (KeptByHand) json["KeptByHand"] = true;
        return json;
    }

    /// <summary>Reads an entry of the mod file's <c>Abilities</c>.</summary>
    public static ModAbility FromJson(JsonObject json)
    {
        var made = new ModAbility();
        string Text(string key, string fallback) => json[key] is JsonValue value && value.TryGetValue(out string? text) ? text : fallback;
        bool Flag(string key, bool fallback) => json[key] is JsonValue value && value.TryGetValue(out bool flag) ? flag : fallback;
        double? Number(string key) => JsonValues.Number(json[key]);
        made.Name = Text("Name", "");
        made.Title = Text("Title", "");
        made.RangeGru = (int)(Number("RangeGru") ?? made.RangeGru);
        made.Affects = Text("Affects", made.Affects);
        made.OnlyTag = json["OnlyTag"] is null ? null : Text("OnlyTag", "");
        made.NeverTag = json["NeverTag"] is null ? null : Text("NeverTag", "");
        made.Zone = Text("Zone", made.Zone);
        made.ItselfToo = Flag("ItselfToo", made.ItselfToo);
        made.InBuildings = Flag("InBuildings", made.InBuildings);
        made.InTransports = Flag("InTransports", made.InTransports);
        made.UnitsItCarries = Flag("UnitsItCarries", made.UnitsItCarries);
        made.OnlySeen = Flag("OnlySeen", made.OnlySeen);
        made.FromTransport = Flag("FromTransport", made.FromTransport);
        made.Circle = Text("Circle", made.Circle);
        made.CircleColor = Text("CircleColor", made.CircleColor);
        made.Starts = Text("Starts", made.Starts);
        made.ButtonText = Text("ButtonText", "");
        made.ButtonTip = Text("ButtonTip", "");
        made.ButtonSpot = Number("ButtonSpot") is >= 1 and <= OnOrder.Spots and double spot ? (int)spot : 0;
        made.KeptByHand = Flag("KeptByHand", false);
        made.Delay = Number("Delay") ?? 0;
        made.Lasts = Number("Lasts");
        made.Stacking = Text("Stacking", made.Stacking);
        made.Conditions = [.. (json["Conditions"] as JsonArray ?? []).OfType<JsonObject>().Select(AbilityCondition.FromJson).OfType<AbilityCondition>()];
        made.TargetEffects = [.. (json["TargetEffects"] as JsonArray ?? []).OfType<JsonObject>().Select(AbilityEffect.FromJson).OfType<AbilityEffect>()];
        made.SelfEffects = [.. (json["SelfEffects"] as JsonArray ?? []).OfType<JsonObject>().Select(AbilityEffect.FromJson).OfType<AbilityEffect>()];
        return made;
    }
}

/// <summary>
/// What the unit with an ability must be for it to work: <see cref="NotMoving"/>, <see cref="Moving"/>,
/// <see cref="AfterFiring"/> (for <see cref="Seconds"/>), <see cref="HasTag"/> or <see cref="HasNotTag"/> (<see cref="Tag"/>).
/// </summary>
public sealed record AbilityCondition(string Kind, double? Seconds = null, string? Tag = null)
{
    /// <summary>The fewest seconds <see cref="AfterFiring"/> takes: generation stops on less.</summary>
    public const double LeastSeconds = 1;

    /// <summary>The kinds of condition.</summary>
    public const string NotMoving = "NotMoving", Moving = "Moving", AfterFiring = "AfterFiring", HasTag = "HasTag", HasNotTag = "HasNotTag";

    /// <summary>The condition as an entry of an ability's <c>Conditions</c>.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Kind"] = Kind };
        if (Seconds is double seconds) json["Seconds"] = seconds;
        if (Tag is not null) json["Tag"] = Tag;
        return json;
    }

    /// <summary>Reads an entry of an ability's <c>Conditions</c>; null for one of no known kind.</summary>
    public static AbilityCondition? FromJson(JsonObject json)
    {
        string kind = json["Kind"] is JsonValue k && k.TryGetValue(out string? text) ? text : "";
        double? seconds = JsonValues.Number(json["Seconds"]);
        string? tag = json["Tag"] is JsonValue t && t.TryGetValue(out string? name) ? name : null;
        return kind switch
        {
            NotMoving or Moving => new AbilityCondition(kind),
            AfterFiring when seconds is not null => new AbilityCondition(kind, seconds),
            HasTag or HasNotTag when !string.IsNullOrWhiteSpace(tag) => new AbilityCondition(kind, null, tag),
            _ => null,
        };
    }
}

/// <summary>
/// One thing an ability does to a unit: a value changed (<see cref="Kind"/> one of <see cref="AbilityEffects.Values"/>,
/// <see cref="How"/> and <see cref="Amount"/>), or another effect (<see cref="AbilityEffects.Others"/>) with its
/// <see cref="Option"/> (a damage type, an armor side, a tag, an icon, Yes or No) and amount where it takes one.
/// </summary>
public sealed record AbilityEffect(string Kind, string? How = null, double? Amount = null, string? Option = null)
{
    /// <summary>The ways a value is changed, as the game's ModifierType names them.</summary>
    public const string Add = "Add", AddPercent = "AddPercent", Multiply = "Multiply", Set = "Set";

    /// <summary>The effect as an entry of an ability's effects.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Kind"] = Kind };
        if (How is not null) json["How"] = How;
        if (Amount is double amount) json["Amount"] = amount;
        if (Option is not null) json["Option"] = Option;
        return json;
    }

    /// <summary>Reads an entry of an ability's effects; null for one of no known kind.</summary>
    public static AbilityEffect? FromJson(JsonObject json)
    {
        string kind = json["Kind"] is JsonValue k && k.TryGetValue(out string? text) ? text : "";
        string? how = json["How"] is JsonValue h && h.TryGetValue(out string? way) ? way : null;
        double? amount = JsonValues.Number(json["Amount"]);
        string? option = json["Option"] is JsonValue o && o.TryGetValue(out string? chosen) ? chosen : null;
        return AbilityEffects.Of(kind) is null ? null : new AbilityEffect(kind, how, amount, option);
    }
}
