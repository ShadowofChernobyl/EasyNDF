using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// The rules the weapon traits a mod adds and changes become (<see cref="ModWeaponTrait"/>), laid out as the game's own are:
/// <list type="bullet">
/// <item>its entry in WeaponTraits.ndf's Descriptors: its icon's texture, its name's and description's tokens, and whether the
/// Armory's Weapon filter lists it; the texts themselves go into the interface's dictionaries;</item>
/// <item>for a picture of its own, its texture's entry in the interface's texture bank, the picture copied where the game
/// keeps its traits' icons, under a name the game's own never have;</item>
/// <item>what it leaves where a weapon hits (<see cref="TraitZone"/>);</item>
/// <item>and when a weapon shows more icons than the game's weapon panel has room for, a panel with room for four.</item>
/// </list>
/// What a trait does to the weapons and units that have it is in their own rules.
/// </summary>
public static class WeaponTraitChangeRules
{
    /// <summary>The file the game lists its weapon traits in, the one with the interface's textures, and the one of the panel that shows a weapon.</summary>
    public const string TraitsFile = "WeaponTraits.ndf", TexturesFile = "BUCKTextureBank.ndf", PanelFile = "UISpecificUnitInfoSingleWeaponPanelView.ndf";

    /// <summary>Where the game keeps its weapon traits' icons, under GameData.</summary>
    public const string IconFolder = "Assets/2D/Interface/Common/traits/";

    /// <summary>The prefix of a trait's change (<see cref="DivisionChangeRules.ChangeKey"/>): "WeaponTrait:overcharged".</summary>
    public const string ChangePrefix = "WeaponTrait:";

    /// <summary>The change of the rules that make room for a fourth icon; no code name has a space.</summary>
    public const string RoomChange = ChangePrefix + "room for four";

    /// <summary>The size of the game's trait icons, which a picture of the user's own is made.</summary>
    public const int IconWidth = 96, IconHeight = 48;

    /// <summary>How many icons a weapon has room for: in the game, and with the panel the rules give it.</summary>
    public const int RoomInGame = 3, RoomMade = 4;

    /// <summary>What its own icon is named by: "EZ_overcharged"; "EZ0_F_F" for a changed "F&amp;F", so two never share a texture.</summary>
    private static string IconName(ModWeaponTrait trait) => (trait.EditsGame ? "EZ0_" : "EZ_") + TraitZone.CleanName(trait.Name);

    /// <summary>The name its own icon's texture has: "Texture_Trait_Icon_EZ_overcharged".</summary>
    public static string OwnTexture(ModWeaponTrait trait) => "Texture_Trait_Icon_" + IconName(trait);

    /// <summary>Where its own icon goes, under GameData: ".../traits/EZ_overcharged.png".</summary>
    public static string IconPath(ModWeaponTrait trait) => IconFolder + IconName(trait) + ".png";

    /// <summary>The token of its name in the tooltip, the same at every export.</summary>
    public static string TitleToken(string name) => DivisionChangeRules.TextToken(ChangePrefix + name, "title");

    /// <summary>The token of its description in the tooltip, the same at every export.</summary>
    public static string BodyToken(string name) => DivisionChangeRules.TextToken(ChangePrefix + name, "body");

    /// <summary>Whether a rule is one of a trait's (its change starts with <see cref="ChangePrefix"/>).</summary>
    public static bool IsTraitRule(JsonNode? rule) =>
        ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey])?.StartsWith(ChangePrefix, StringComparison.Ordinal) == true;

    /// <summary>The rules for the weapon traits a mod adds and changes; none for another game than WARNO, or a trait whose rules were made editable.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="groupName">The heading the rules go under ("Weapon Traits").</param>
    /// <param name="ruleName">A rule's name, from what it does and the trait's name: ("Trait", "Overcharged"), ("Icon", "Overcharged").</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    /// <param name="known">The game's traits, by token, for which of them have an icon; null counts every one.</param>
    /// <param name="levels">How many levels each kind of damage has.</param>
    public static JsonArray For(Mod mod, string groupName, Func<string, string, string> ruleName, IReadOnlyList<Weapon> weapons,
        IReadOnlyDictionary<string, WeaponTrait>? known = null, IReadOnlyDictionary<string, int>? levels = null)
    {
        var rules = new JsonArray();
        if (mod.Game != GameTitle.Warno) return rules;
        List<TraitZone> zones = ZonesOf(mod, weapons, levels);
        foreach (ModWeaponTrait trait in mod.WeaponTraits.Where(trait => trait.Name != "" && !trait.KeptByHand))
        {
            string change = ChangePrefix + trait.Name, title = TitleOf(trait);
            // a game trait deleted: its entry is taken out of the game's list
            if (trait.Removed)
            {
                rules.Add(Rule(ruleName("Removed", title), change, TraitsFile, "Edit", ListScope(), Action(EntryPath(trait.Name), ActionApplier.RemovePropertyOperator, "")));
                continue;
            }
            bool ownIcon = trait.PictureFile is not null;
            string texture = ownIcon ? OwnTexture(trait) : trait.GameTexture ?? "";
            rules.Add(Entry(trait, ruleName("Trait", title), change, title, texture, mod));
            if (ownIcon)
            {
                JsonObject icon = Rule(ruleName("Icon", title), change, TexturesFile, "Edit", new JsonObject { ["Scope"] = "type", ["ScopeType"] = "TBUCKToolAdditionalTextureBank" },
                    Action("Textures", InsertItem, "LastIndex: (\"" + texture + "\", MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = \"GameData:/" + IconPath(trait) + "\"))])"));
                var armory = (JsonObject)icon[DivisionChangeRules.ArmoryKey]!;
                armory[DivisionChangeRules.ShowsKey] = "Picture";
                armory[DivisionChangeRules.PictureFileKey] = trait.PictureFile;
                armory[DivisionChangeRules.PicturePathKey] = IconPath(trait);
                rules.Add(icon);
            }
            // what the weapons with it leave where they hit, those with another such trait too
            foreach (TraitZone zone in zones.Where(zone => zone.Trait == trait.Name))
                foreach (JsonObject rule in zone.Rules(ruleName("Impact", title), change)) rules.Add(rule);
        }
        // one of a trait kept by hand that is not among its rules: a weapon was given another such trait since
        foreach (TraitZone zone in zones.Where(zone => ModWeaponTrait.Of(mod, zone.Trait) is { KeptByHand: true } && !ArmoryPresets.RulesOf(mod).Any(rule => !ArmoryPresets.IsLocked(rule) && (string?)rule?["Params"]?["NewName"] == zone.Burn)))
            foreach (JsonObject rule in zone.Rules(ruleName("Impact", TitleOf(ModWeaponTrait.Of(mod, zone.Trait)!)), ChangePrefix + zone.Trait)) rules.Add(rule);
        if (NeedsRoom(mod, weapons, known) && !IsKeptByHand(mod, RoomChange))
            foreach (JsonObject rule in RoomRules(ruleName("Room", ""))) rules.Add(rule);
        if (rules.Count == 0) return rules;
        rules.Insert(0, new JsonObject
        {
            ["Name"] = groupName, ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
            ["Params"] = new JsonObject(), [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionChangeRules.ShowsKey] = "Group" },
        });
        return rules;
    }

    private const string InsertItem = "Insert [array]", SetValue = "Set To [int, float, string, boolean]", SetList = "Set To [list, object]", AddProperty = "Add Property";

    private static string TitleOf(ModWeaponTrait trait) => trait.Title.Trim() is { Length: > 0 } title ? title : trait.Name;

    /// <summary>A trait's entry in the game's list: put in for one of the mod's own, or changed for one of the game's.</summary>
    private static JsonObject Entry(ModWeaponTrait trait, string ruleName, string change, string title, string texture, Mod mod)
    {
        string body = BodyText(trait, mod.Abilities);
        // a line break is written as the game's dictionaries write one
        var texts = new JsonObject { [TitleToken(trait.Name)] = title, [BodyToken(trait.Name)] = body.Replace("\n", "\\n", StringComparison.Ordinal) };
        JsonObject entry = Rule(ruleName, change, TraitsFile, "Edit", ListScope(), null);
        if (!trait.EditsGame)
        {
            entry["Actions"] = new JsonArray(Action("Descriptors", InsertItem, "LastIndex: (\"" + trait.Name + "\", TWeaponTraitDescriptor(TraitTextureName = \"" + texture
                + "\" TraitHintTitleToken = \"" + TitleToken(trait.Name) + "\" TraitHintBodyToken = \"" + BodyToken(trait.Name) + "\" ShowAsFilterInShowroom = " + (trait.InFilter ? "True" : "False") + "))"));
            entry[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey] = texts;
            return entry;
        }
        var actions = new JsonArray();
        string path = EntryPath(trait.Name) + ActionApplier.PathSeparator;
        if (texture != "") actions.Add(Action(path + "TraitTextureName", SetValue, "\"" + texture + "\""));
        // a name left as the game's keeps its line, so it stays in every language
        if (trait.KeepsTexts) texts.Remove(TitleToken(trait.Name));
        else actions.Add(Action(path + "TraitHintTitleToken", trait.HasNoTitleLine ? AddProperty : SetValue, "\"" + TitleToken(trait.Name) + "\""));
        if (trait.KeepsTexts && body == trait.Description.Trim()) texts.Remove(BodyToken(trait.Name));
        else actions.Add(Action(path + "TraitHintBodyToken", trait.HasNoDescriptionLine ? AddProperty : SetValue, "\"" + BodyToken(trait.Name) + "\""));
        actions.Add(Action(path + "ShowAsFilterInShowroom", SetValue, trait.InFilter ? "True" : "False"));
        entry["Actions"] = actions;
        if (texts.Count > 0) entry[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.TextsKey] = texts;
        return entry;
    }

    /// <summary>
    /// The tooltip's text: the description, and with <see cref="ModWeaponTrait.ListInTooltip"/> what the trait does after it
    /// ("Damage x1.2, Reload x1.1, Cost +10."), in English as the mod's texts are written.
    /// </summary>
    /// <param name="own">The mod's own abilities, listed by their names.</param>
    public static string BodyText(ModWeaponTrait trait, IEnumerable<ModAbility>? own = null)
    {
        List<ModAbility> abilities = [.. own ?? []];
        string NameOf(ModAbility ability) => ability.Title.Trim() is { Length: > 0 } title ? title : ability.Name;
        List<string> items =
        [
            .. trait.Values.Select(WeaponFieldNames.TextOf), .. trait.UnitValues.Select(SpecialtyChangeRules.EffectText),
            .. trait.UnitAbilities.Select(name => abilities.FirstOrDefault(ability => ability.AbilityName == name) is ModAbility ability ? NameOf(ability) : SpecialtyAbilities.Of(name)?.Title ?? name),
            .. trait.Impact.Select(impact => (abilities.FirstOrDefault(ability => ability.Name == impact.Ability) is ModAbility ability ? NameOf(ability) : impact.Ability)
                + " near the hit (" + impact.Seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s)"),
        ];
        return SpecialtyChangeRules.WithList(trait.Description.Trim(), trait.ListInTooltip ? items : []);
    }

    // ---- where the weapons hit ----

    /// <summary>The zones the mod's weapons leave, each once.</summary>
    private static List<TraitZone> ZonesOf(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, int>? levels)
    {
        if (!mod.WeaponTraits.Any(trait => !trait.Removed && trait.Impact.Count > 0) || TraitEffects.For(mod, weapons, levels) is not TraitEffects effects) return [];
        return [.. weapons.Select(weapon => weapon.Descriptor).Concat(WeaponChangeRules.WeaponsOf(mod).Select(copy => copy.Descriptor))
            .SelectMany(weapon => new[] { effects.ZoneOf(weapon), effects.ZoneInRulesByHand(weapon) }).OfType<TraitZone>().DistinctBy(zone => zone.Name)];
    }

    // ---- room for a fourth icon ----

    /// <summary>The most icons a weapon the mod gives traits shows; 0 when it gives none any.</summary>
    /// <inheritdoc cref="For"/>
    public static int MostIcons(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, WeaponTrait>? known) => IconsShown(mod, weapons, known).Select(each => each.Icons).Append(0).Max();

    /// <summary>The weapons that show more icons than the game has room for, each with the traits it shows.</summary>
    /// <inheritdoc cref="For"/>
    public static IReadOnlyList<(string Weapon, IReadOnlyList<string> Traits)> NeedingRoom(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, WeaponTrait>? known) =>
        [.. IconsShown(mod, weapons, known).Where(each => each.Icons > RoomInGame).Select(each => (each.Weapon, each.Traits)).DistinctBy(each => each.Weapon)];

    /// <summary>How many icons each weapon the mod changes the traits of shows.</summary>
    private static IEnumerable<(string Weapon, IReadOnlyList<string> Traits, int Icons)> IconsShown(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, WeaponTrait>? known)
    {
        var game = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in weapons) game.TryAdd(weapon.Descriptor, weapon);
        foreach (WeaponEdit edit in mod.WeaponEdits)
            if (edit.Traits is IReadOnlyList<string> traits && game.ContainsKey(edit.Descriptor)) yield return (edit.Descriptor, traits, IconsOf(mod, traits, known));
        foreach (ModWeapon copy in WeaponChangeRules.WeaponsOf(mod))
            if (copy.Traits is IReadOnlyList<string> traits) yield return (copy.Descriptor, traits, IconsOf(mod, traits, known));
        // one whose rules were made editable shows its icons still
        foreach ((string weapon, IReadOnlyList<string> traits) in WeaponChangeRules.TraitsShownByHand(mod)) yield return (weapon, traits, IconsOf(mod, traits, known));
        // a game trait without an icon that the mod gives one, on the weapons that have it
        HashSet<string> nowWith = [.. mod.WeaponTraits.Where(trait => trait.EditsGame && !trait.Removed && HasIcon(mod, trait.Name, known) && known?.GetValueOrDefault(trait.Name) is { Texture: null or "" }).Select(trait => trait.Name)];
        if (nowWith.Count > 0)
            foreach (Weapon weapon in game.Values.Where(weapon => weapon.Traits.Any(nowWith.Contains))) yield return (weapon.Descriptor, weapon.Traits, IconsOf(mod, weapon.Traits, known));
    }

    /// <summary>How many of some traits show an icon.</summary>
    public static int IconsOf(Mod mod, IEnumerable<string> traits, IReadOnlyDictionary<string, WeaponTrait>? known) => traits.Distinct().Count(trait => HasIcon(mod, trait, known));

    private static bool HasIcon(Mod mod, string trait, IReadOnlyDictionary<string, WeaponTrait>? known) => ModWeaponTrait.Of(mod, trait) is ModWeaponTrait own
        ? !own.Removed && (own.PictureFile is not null || own.GameTexture is { Length: > 0 }) : known is null || known.GetValueOrDefault(trait) is { Texture.Length: > 0 };

    private static bool NeedsRoom(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, WeaponTrait>? known) => MostIcons(mod, weapons, known) > RoomInGame;

    /// <summary>
    /// The weapon panel's row of icons cut into four cells instead of three, each icon three quarters as large. Every step sets
    /// what it changes, so a second mod that does the same changes nothing more.
    /// </summary>
    private static IEnumerable<JsonObject> RoomRules(string ruleName)
    {
        const string list = "WeaponTraitList";
        yield return RuleOn(ruleName, RoomChange, PanelFile, "Edit", [], [Condition(list)],
            Action("BladeDescriptor > ComponentFrame > MagnifiableWidthHeight", SetList, CellWidth),
            Action("BladeDescriptor > Components > Index0 > TextureFrame", SetList, "TUIFramePropertyRTTI(RelativeWidthHeight = [1.0, 0.75] AlignementToAnchor = [0.5, 0.5] AlignementToFather = [0.5, 0.5])"),
            Action("ForegroundComponents > Index0 > Elements", SetList, "[" + string.Join(", ", Cell(1), Cell(1), Cell(1), Cell(2)) + "]"));
    }

    private const string CellWidth = "[SingleWeaponColumnWidth div 4.0, 0.0]";

    /// <summary>One of the row's cells, with the line at its right.</summary>
    private static string Cell(int line) => "BUCKListElementDescriptor(ComponentDescriptor = BUCKContainerDescriptor(ComponentFrame = TUIFramePropertyRTTI(RelativeWidthHeight = [0.0, 1.0] MagnifiableWidthHeight = "
        + CellWidth + ") HasBorder = true BorderLineColorToken = 'MarronPanel_noir' BorderThicknessToken = '" + line + "' BordersToDraw = ~/TBorderSide/Right))";

    /// <summary>Whether the rules of a change were made editable: they are the user's own then.</summary>
    private static bool IsKeptByHand(Mod mod, string change) => ArmoryPresets.RulesOf(mod)
        .Any(rule => !ArmoryPresets.IsLocked(rule) && (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == change);

    // ---- making rules ----

    /// <summary>The rule scope of the game's list of weapon traits.</summary>
    private static JsonObject ListScope() => new() { ["Scope"] = "type", ["ScopeType"] = "TWeaponTraitsContainer" };

    /// <summary>The path to a trait's entry in the list: Descriptors &gt; ["KINETIC"].</summary>
    private static string EntryPath(string name) => "Descriptors" + ActionApplier.PathSeparator + "[\"" + name + "\"]";

    private static JsonObject Condition(string descriptor) => DivisionChangeRules.Condition(Conditions.DescriptorTitle, descriptor);

    private static JsonObject Action(string target, string operation, string value) => DivisionChangeRules.Action(target, operation, value);

    private static JsonObject Rule(string name, string change, string file, string kind, JsonObject parameters, JsonObject? action) =>
        RuleOn(name, change, file, kind, parameters, [], action is null ? [] : [action]);

    /// <summary>A locked rule of a trait's on a file.</summary>
    private static JsonObject RuleOn(string name, string change, string file, string kind, JsonObject parameters, JsonArray conditions, params JsonObject[] actions) => new()
    {
        ["Name"] = name, ["Kind"] = kind, ["Conditions"] = conditions, ["Actions"] = new JsonArray([.. actions]), ["Enabled"] = true, ["LogicGate"] = "All", ["Params"] = parameters,
        [DivisionChangeRules.ArmoryKey] = new JsonObject
        {
            [DivisionChangeRules.FileKey] = file, [DivisionChangeRules.ShowsKey] = kind, [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true,
        },
    };
}
