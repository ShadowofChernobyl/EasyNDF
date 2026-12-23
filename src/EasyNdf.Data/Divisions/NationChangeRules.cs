using System.Text.Json.Nodes;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// The rules the nations a mod adds become (<see cref="ModNation"/>), all for WARNO's UISpecificCountriesInfos.ndf,
/// laid out as the game's own nations are there:
/// <list type="bullet">
/// <item>its entry in CountriesInfos: its flag's texture, its code, its name's token and its side; the name itself goes
/// into the dictionaries the Armory's interface texts go into;</item>
/// <item>for a flag picture of its own, the flag's texture in the texture bank, the picture copied where the game keeps
/// its flags (Assets/2D/Interface/Common/Flags/&lt;code&gt;_FLAG.png);</item>
/// <item>its flag in CountriesTextFormatScriptMap, as every nation has one there.</item>
/// </list>
/// A nation with a game nation's flag shows that nation's texture, and needs no picture.
/// </summary>
public static class NationChangeRules
{
    /// <summary>The file the game lists its nations in.</summary>
    public const string NationsFile = "UISpecificCountriesInfos.ndf";

    /// <summary>Where the game keeps its nations' flags, under GameData.</summary>
    public const string FlagFolder = "Assets/2D/Interface/Common/Flags/";

    /// <summary>The prefix of a nation's change (<see cref="DivisionChangeRules.ChangeKey"/>): "Nation:AUT".</summary>
    public const string ChangePrefix = "Nation:";

    /// <summary>The name of a nation's flag texture, as the game's are: "CommonTexture_MotherCountryFlag_BEL".</summary>
    public static string FlagTexture(string code) => "CommonTexture_MotherCountryFlag_" + code;

    /// <summary>The token of a nation's name, as the game's are: "CtrBEL".</summary>
    public static string NameToken(string code) => "Ctr" + code;

    /// <summary>Where a nation's flag picture goes, under GameData: "Assets/2D/Interface/Common/Flags/AUT_FLAG.png".</summary>
    public static string FlagPath(string code) => FlagFolder + code + "_FLAG.png";

    /// <summary>The rules for the nations a mod adds; none for another game than WARNO, or a mod that adds none.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="groupName">The heading the rules go under ("Nations").</param>
    /// <param name="ruleName">A rule's name, from what it does and the nation's name: ("Nation", "Austria"), ("Flag", "Austria").</param>
    public static JsonArray For(Mod mod, string groupName, Func<string, string, string> ruleName)
    {
        var rules = new JsonArray();
        if (mod.Game != GameTitle.Warno) return rules;
        foreach (ModNation nation in mod.Nations.Where(nation => ModNation.IsCode(nation.Code)))
        {
            string change = ChangePrefix + nation.Code;
            bool ownFlag = nation.FlagFile is not null;
            string texture = ownFlag || nation.GameFlag is null ? FlagTexture(nation.Code) : FlagTexture(nation.GameFlag);
            string side = nation.Side == "PACT" ? "PACT" : "NATO";

            JsonObject entry = Rule(ruleName("Nation", nation.Name), change, "TUISpecificCountriesInfos", Action("CountriesInfos", "LastIndex: (\"" + nation.Code
                + "\", TUISpecificCountryInfos(FlagTexture = \"" + texture + "\" Country = \"" + nation.Code + "\" NameToken = \"" + NameToken(nation.Code)
                + "\" Coalition = TWargameCoalition/" + side + "))"));
            entry[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey] = new JsonObject { [NameToken(nation.Code)] = nation.Name };
            rules.Add(entry);

            if (ownFlag)
            {
                JsonObject flag = Rule(ruleName("Flag", nation.Name), change, "TBUCKToolAdditionalTextureBank", Action("Textures", "LastIndex: (\"" + texture
                    + "\", MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = \"GameData:/" + FlagPath(nation.Code) + "\"))])"));
                var armory = (JsonObject)flag[DivisionChangeRules.ArmoryKey]!;
                armory[DivisionChangeRules.ShowsKey] = "Picture";
                armory[DivisionChangeRules.PictureFileKey] = nation.FlagFile;
                armory[DivisionChangeRules.PicturePathKey] = FlagPath(nation.Code);
                rules.Add(flag);
            }

            JsonObject icon = Rule(ruleName("Icon", nation.Name), change, null, Action("CountriesTextFormatScriptMap",
                "LastIndex: (\"" + nation.Code + "\", TemplateTFS_Flag(TextureToken = \"" + texture + "\"))"));
            rules.Add(icon);
        }
        if (rules.Count == 0) return rules;
        rules.Insert(0, new JsonObject
        {
            ["Name"] = groupName, ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
            ["Params"] = new JsonObject(), [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionChangeRules.ShowsKey] = "Group" },
        });
        return rules;
    }

    /// <summary>An Edit rule for the nations file: on the objects of a type, or on its constants when <paramref name="scopeType"/> is null.</summary>
    private static JsonObject Rule(string name, string change, string? scopeType, JsonObject action) => new()
    {
        ["Name"] = name, ["Kind"] = "Edit",
        ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(action),
        ["Enabled"] = true, ["LogicGate"] = "All",
        ["Params"] = scopeType is null ? new JsonObject { ["Scope"] = "constants" } : new JsonObject { ["Scope"] = "type", ["ScopeType"] = scopeType },
        [DivisionChangeRules.ArmoryKey] = new JsonObject
        {
            [DivisionChangeRules.FileKey] = NationsFile, [DivisionChangeRules.ShowsKey] = "Edit", [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true,
        },
    };

    private static JsonObject Action(string target, string value) => new()
    {
        ["Name"] = "", ["Target"] = target, ["Operator"] = "Insert [array]", ["Value"] = value, ["ManualOverride"] = false, ["CustomTarget"] = "",
        ["Comment"] = new JsonObject { ["Enabled"] = false, ["Text"] = "", ["IncludeTimestamp"] = false, ["IncludeOriginalValue"] = false, ["IncludeMod"] = false },
    };
}
