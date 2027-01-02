using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Units;

/// <summary>
/// The rules the specialties a mod adds become (<see cref="ModSpecialty"/>), laid out as the game's own are:
/// <list type="bullet">
/// <item>its entry in UnitSpecialties.ndf's Descriptors: its icon's texture and its name's and description's tokens;
/// the texts themselves go into UNITS.csv;</item>
/// <item>for a picture of its own, its texture in SpecialityIconTextures.ndf and its entry in the texture bank there,
/// the picture copied where the game keeps its specialties' icons, under a name the game's own never have.</item>
/// </list>
/// A specialty with a game icon names that icon's texture, and needs no picture.
/// </summary>
public static class SpecialtyChangeRules
{
    /// <summary>The file the game lists its specialties in.</summary>
    public const string SpecialtiesFile = "UnitSpecialties.ndf";

    /// <summary>The file the game's specialty icons' textures are in.</summary>
    public const string TexturesFile = "SpecialityIconTextures.ndf";

    /// <summary>Where the game keeps its specialties' icons, under GameData.</summary>
    public const string IconFolder = "Assets/2D/Interface/Common/UnitsIcons/Specialties/";

    /// <summary>The prefix of a specialty's change (<see cref="DivisionChangeRules.ChangeKey"/>): "Specialty:_mine_layer".</summary>
    public const string ChangePrefix = "Specialty:";

    /// <summary>The size of the game's specialty icons, which a picture of the user's own is made.</summary>
    public const int IconSize = 128;

    /// <summary>The name its own icon's texture has: "Texture_Speciality_Icon_EZ_mine_layer".</summary>
    public static string OwnTexture(string name) => "Texture_Speciality_Icon_" + IconName(name);

    /// <summary>
    /// What its own icon is named by: "EZ_mine_layer" for "_mine_layer"; "EZ0mine_layer" for "mine_layer", so two
    /// specialties never share a texture.
    /// </summary>
    private static string IconName(string name) => name.StartsWith('_') ? "EZ" + name : "EZ0" + name;

    /// <summary>Where its own icon goes, under GameData: ".../Specialties/EZ_mine_layer.png".</summary>
    public static string IconPath(string name) => IconFolder + IconName(name) + ".png";

    /// <summary>The token of its name in the tooltip, the same at every export.</summary>
    public static string TitleToken(string name) => DivisionChangeRules.TextToken(ChangePrefix + name, "title");

    /// <summary>The token of its description in the tooltip, the same at every export.</summary>
    public static string BodyToken(string name) => DivisionChangeRules.TextToken(ChangePrefix + name, "body");

    /// <summary>The token of its longer tooltip text, the same at every export.</summary>
    public static string MoreToken(string name) => DivisionChangeRules.TextToken(ChangePrefix + name, "more");

    /// <summary>Whether a rule is one of a specialty's (its change starts with <see cref="ChangePrefix"/>).</summary>
    public static bool IsSpecialtyRule(JsonNode? rule) =>
        ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey])?.StartsWith(ChangePrefix, StringComparison.Ordinal) == true;

    /// <summary>The rules for the specialties a mod adds; none for another game than WARNO, a mod that adds none, or one whose rules were made editable.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="groupName">The heading the rules go under ("Specialties").</param>
    /// <param name="ruleName">A rule's name, from what it does and the specialty's name: ("Specialty", "Mine Layer"), ("Icon", "Mine Layer").</param>
    public static JsonArray For(Mod mod, string groupName, Func<string, string, string> ruleName)
    {
        var rules = new JsonArray();
        if (mod.Game != GameTitle.Warno) return rules;
        foreach (ModSpecialty specialty in mod.Specialties.Where(specialty => ModSpecialty.IsName(specialty.Name) && !specialty.KeptByHand))
        {
            string change = ChangePrefix + specialty.Name;
            bool ownIcon = specialty.PictureFile is not null;
            string texture = ownIcon ? OwnTexture(specialty.Name) : specialty.GameTexture ?? "";
            string title = specialty.Title.Trim() == "" ? specialty.Name : specialty.Title.Trim();

            // a game specialty deleted: its entry is taken out of the game's list
            if (specialty.Removed)
            {
                rules.Add(Rule(ruleName("Removed", title), change, SpecialtiesFile, "Edit", ListScope(),
                    Action(EntryPath(specialty.Name), "", ActionApplier.RemovePropertyOperator)));
                continue;
            }
            JsonObject entry;
            // a game specialty changed: its entry's icon, and its texts unless they are the game's
            if (specialty.EditsGame)
            {
                bool texts = !specialty.KeepsTexts || BodyText(specialty, mod.Abilities) != specialty.Description.Trim();
                var actions = new JsonArray(Action(EntryPath(specialty.Name) + " > SpecialtyTextureName", "\"" + texture + "\"", "Set To"));
                if (texts)
                {
                    // a name left as the game's keeps its line, so it stays in every language
                    if (!specialty.KeepsTexts)
                        actions.Add(Action(EntryPath(specialty.Name) + " > SpecialtyHintTitleToken", "\"" + TitleToken(specialty.Name) + "\"", specialty.HasNoTitleLine ? "Add Property" : "Set To"));
                    actions.Add(Action(EntryPath(specialty.Name) + " > SpecialtyHintBodyToken", "\"" + BodyToken(specialty.Name) + "\"", specialty.HasNoDescriptionLine ? "Add Property" : "Set To"));
                }
                // the longer text: the mod's own, or, emptied, none; the game's stays otherwise
                string? more = specialty.More?.Trim();
                string moreLine = EntryPath(specialty.Name) + " > SpecialtyHintExtendedToken";
                if (more is { Length: > 0 }) actions.Add(Action(moreLine, "\"" + MoreToken(specialty.Name) + "\"", specialty.HasNoMoreLine ? "Add Property" : "Set To"));
                else if (more is not null && !specialty.HasNoMoreLine) actions.Add(Action(moreLine, "", ActionApplier.RemovePropertyOperator));
                entry = Rule(ruleName("Specialty", title), change, SpecialtiesFile, "Edit", ListScope(), null);
                entry["Actions"] = actions;
                if (texts || more is { Length: > 0 })
                {
                    JsonObject written = Texts(specialty, title, mod);
                    if (specialty.KeepsTexts) written.Remove(TitleToken(specialty.Name));
                    if (!texts) written.Remove(BodyToken(specialty.Name));
                    entry[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey] = written;
                }
            }
            else
            {
                entry = Rule(ruleName("Specialty", title), change, SpecialtiesFile, "Edit", ListScope(),
                    Action("Descriptors", "LastIndex: (\"" + specialty.Name + "\", TUnitSpecialtyDescriptor(SpecialtyTextureName = \"" + texture
                        + "\" SpecialtyHintTitleToken = \"" + TitleToken(specialty.Name) + "\" SpecialtyHintBodyToken = \"" + BodyToken(specialty.Name)
                        + (specialty.More?.Trim() is { Length: > 0 } ? "\" SpecialtyHintExtendedToken = \"" + MoreToken(specialty.Name) : "")
                        + "\" ShowAsFilterInShowroom = True))"));
                entry[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey] = Texts(specialty, title, mod);
            }
            rules.Add(entry);

            if (ownIcon)
            {
                JsonObject icon = Rule(ruleName("Icon", title), change, TexturesFile, "Add",
                    new JsonObject { ["Text"] = texture + " is TUIResourceTexture\n(\n    FileName = \"GameData:/" + IconPath(specialty.Name) + "\"\n)", ["Name"] = "" }, null);
                var armory = (JsonObject)icon[DivisionChangeRules.ArmoryKey]!;
                armory[DivisionChangeRules.ShowsKey] = "Picture";
                armory[DivisionChangeRules.PictureFileKey] = specialty.PictureFile;
                armory[DivisionChangeRules.PicturePathKey] = IconPath(specialty.Name);
                rules.Add(icon);
                rules.Add(Rule(ruleName("Bank", title), change, TexturesFile, "Edit", new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TBUCKToolAdditionalTextureBank" },
                    Action("Textures", "LastIndex: (\"" + texture + "\", MAP [(~/ComponentState/Normal, ~/" + texture + ")])")));
            }
        }
        if (rules.Count == 0) return rules;
        rules.Insert(0, new JsonObject
        {
            ["Name"] = groupName, ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
            ["Params"] = new JsonObject(), [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionChangeRules.ShowsKey] = "Group" },
        });
        return rules;
    }

    /// <summary>The rule scope of the game's list of specialties.</summary>
    private static JsonObject ListScope() => new() { ["Scope"] = "type", ["ScopeType"] = "TUnitSpecialtiesContainer" };

    /// <summary>The path to a specialty's entry in the list: Descriptors &gt; ["_choc"].</summary>
    private static string EntryPath(string name) => "Descriptors > [\"" + name + "\"]";

    /// <summary>A specialty's name and tooltip text, by their tokens, for UNITS.csv.</summary>
    private static JsonObject Texts(ModSpecialty specialty, string title, Mod mod)
    {
        var texts = new JsonObject { [TitleToken(specialty.Name)] = title, [BodyToken(specialty.Name)] = BodyText(specialty, mod.Abilities) };
        if (specialty.More?.Trim() is { Length: > 0 } more) texts[MoreToken(specialty.Name)] = more;
        return texts;
    }

    /// <summary>A locked rule of a specialty's on a file.</summary>
    private static JsonObject Rule(string name, string change, string file, string kind, JsonObject parameters, JsonObject? action) => new()
    {
        ["Name"] = name, ["Kind"] = kind,
        ["Conditions"] = new JsonArray(), ["Actions"] = action is null ? new JsonArray() : new JsonArray(action),
        ["Enabled"] = true, ["LogicGate"] = "All",
        ["Params"] = parameters,
        [DivisionChangeRules.ArmoryKey] = new JsonObject
        {
            [DivisionChangeRules.FileKey] = file, [DivisionChangeRules.ShowsKey] = kind, [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true,
        },
    };

    private static JsonObject Action(string target, string value, string operation = "Insert [array]") => new()
    {
        ["Name"] = "", ["Target"] = target, ["Operator"] = operation, ["Value"] = value, ["ManualOverride"] = false, ["CustomTarget"] = "",
        ["Comment"] = new JsonObject { ["Enabled"] = false, ["Text"] = "", ["IncludeTimestamp"] = false, ["IncludeOriginalValue"] = false, ["IncludeMod"] = false },
    };

    /// <summary>
    /// The tooltip's text: the description, and with <see cref="ModSpecialty.ListInTooltip"/> what it does after it
    /// ("Cost +10, Speed x0.9, Shock."), in English as the mod's texts are written. A description without a full stop
    /// gets one before the list.
    /// </summary>
    /// <param name="own">The mod's own abilities, listed by their names.</param>
    public static string BodyText(ModSpecialty specialty, IEnumerable<ModAbility>? own = null)
    {
        string description = specialty.Description.Trim();
        Dictionary<string, string> owned = (own ?? []).GroupBy(ability => ability.AbilityName).ToDictionary(group => group.Key, group => group.First().Title.Trim() is { Length: > 0 } title ? title : group.Key);
        List<string> items = [.. specialty.Values.Select(EffectText), .. specialty.Abilities.Select(name => owned.GetValueOrDefault(name) ?? SpecialtyAbilities.Of(name)?.Title ?? name)];
        return WithList(description, specialty.ListInTooltip ? items : []);
    }

    /// <summary>A description with a list of what something does after it, as a sentence of its own.</summary>
    internal static string WithList(string description, IReadOnlyCollection<string> items)
    {
        if (items.Count == 0) return description;
        string list = string.Join(", ", items) + ".";
        return description == "" ? list : (EndsSentence(description) ? description : description + ".") + " " + list;
    }

    /// <summary>Whether a text ends with a punctuation mark, before any closing quote or bracket: "Fears mines." or "(Slow.)".</summary>
    private static bool EndsSentence(string text) => text.TrimEnd('"', '\'', ')', ']', '»', '”', '’') is { Length: > 0 } words && ".!?…:;,。！？：；，、".Contains(words[^1]);

    /// <summary>A value change as the tooltip lists it: "Cost +10", "Speed x0.9", "Stealth = 2".</summary>
    public static string EffectText(SpecialtyValue value)
    {
        // a percentage as the game shows it: "-30%" for -0.3
        bool percent = value.How != SpecialtyValue.Multiply && EditableStat.Of(value.Field)?.IsPercent == true;
        string amount = (percent ? value.Amount * 100 : value.Amount).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + (percent ? "%" : "");
        string name = EnglishNames.GetValueOrDefault(value.Field, value.Field);
        return value.How switch
        {
            SpecialtyValue.Add => name + " " + (value.Amount < 0 ? "" : "+") + amount,
            SpecialtyValue.Multiply => name + " x" + amount,
            _ => name + " = " + amount,
        };
    }

    private static readonly Dictionary<string, string> EnglishNames = new()
    {
        [UnitField.RoadSpeed] = "Road speed", [UnitField.FrontArmor] = "Front armor", [UnitField.SideArmor] = "Side armor",
        [UnitField.RearArmor] = "Rear armor", [UnitField.TopArmor] = "Top armor", [UnitField.ForwardDeploy] = "Forward deploy",
        [UnitField.Ecm] = "ECM",
    };
}
