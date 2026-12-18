using System.Text.Json.Nodes;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// A nation the open mod adds to WARNO, made with the Armory's New Nation pop-up: its code, name, side and flag. The
/// code is what units and divisions name it by (MotherCountry, CountryId), so it stays once the nation is made. The
/// Armory's Divisions preset writes it as locked rules (<see cref="NationChangeRules"/>).
/// </summary>
public sealed class ModNation
{
    /// <summary>The nation's code, as the files name it: two to four capital letters, such as "AUT".</summary>
    public string Code { get; set; } = "";

    /// <summary>The nation's name, the same in every language: "Austria".</summary>
    public string Name { get; set; } = "";

    /// <summary>The side it fights on, as the files name it: "NATO" or "PACT".</summary>
    public string Side { get; set; } = "NATO";

    /// <summary>A flag picture of the user's own, kept with the app's pictures as a plain .png; null for a game nation's flag.</summary>
    public string? FlagFile { get; set; }

    /// <summary>The game nation whose flag it shows, by code ("BEL"), when it has no picture of its own; null for none.</summary>
    public string? GameFlag { get; set; }

    /// <summary>The codes a nation may have: two to four capital letters, as the game's ("US", "BEL").</summary>
    public static bool IsCode(string code) => code.Length is >= 2 and <= 4 && code.All(letter => letter is >= 'A' and <= 'Z');

    /// <summary>The mod's nation of a code; null when it adds none.</summary>
    public static ModNation? Of(Mod mod, string code) => mod.Nations.FirstOrDefault(nation => nation.Code == code);

    /// <summary>A copy that shares nothing with this one.</summary>
    public ModNation Copy() => FromJson(ToJson());

    /// <summary>The nation as an entry of the mod file's <c>Nations</c>.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Code"] = Code, ["Name"] = Name, ["Side"] = Side };
        if (FlagFile is not null) json["FlagFile"] = FlagFile;
        if (GameFlag is not null) json["GameFlag"] = GameFlag;
        return json;
    }

    /// <summary>Reads an entry of the mod file's <c>Nations</c>.</summary>
    public static ModNation FromJson(JsonObject json)
    {
        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        return new ModNation
        {
            Code = Text(json["Code"]) ?? "",
            Name = Text(json["Name"]) ?? "",
            Side = Text(json["Side"]) ?? "NATO",
            FlagFile = Text(json["FlagFile"]),
            GameFlag = Text(json["GameFlag"]),
        };
    }
}
