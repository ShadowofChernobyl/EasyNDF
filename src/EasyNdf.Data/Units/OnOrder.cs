using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EasyNdf.Data.Divisions;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Units;

/// <summary>The game's orders that have a button in the order panel's Special column, where an ability's button goes too.</summary>
[Flags]
public enum SpecialOrders
{
    None = 0,
    Smoke = 1,
    UnloadAtPosition = 2,
    Unload = 4,
    Sell = 8,

    /// <summary>The order an ability's button gives, which a unit needs too: units with abilities of the game's own have it.</summary>
    UseAbility = 16,
}

/// <summary>
/// The buttons of abilities that start on order (<see cref="ModAbility.Starts"/> "Order"). A button names its ability, and
/// the game reads its order panel's files before the abilities, so the panel's menu, with the buttons in it, and the
/// in-battle interface's resources, which name the menu, are written after the abilities in CapaciteList.ndf instead of
/// in their own file, which keeps names for what they use. Both are made at export from the files on the Files tab as
/// the mods' rules make them, once for all the mods that run (<see cref="Fill"/>).
/// </summary>
public static partial class OnOrder
{
    /// <summary>The lists of the orders each unit takes: the game drops an ability's order its unit's list does not have.</summary>
    public const string OrdersFile = "OrderAvailability_Tactic.ndf";

    /// <summary>The in-battle interface's resources, the order panel's menus, and the messages an order shows.</summary>
    public const string ResourcesFile = "UIInGameResources.ndf", MenusFile = "CubeActionsMenus.ndf", MessagesFile = "FeedbackTypes.ndf";

    /// <summary>The files the buttons are made from.</summary>
    public static IReadOnlyList<string> FilesRead { get; } = [ResourcesFile, MenusFile, MessagesFile];

    /// <summary>The key, under the Armory's, of an ability's button: its ability, slot and text tokens.</summary>
    public const string ButtonKey = "OrderButton";

    /// <summary>The key, under the Armory's, of a rule for all the buttons together, with which part of them it writes.</summary>
    public const string PartKey = "OrderButtons";

    private const string MenuPart = "Menu", ResourcesPart = "Resources", NamesPart = "Names", MessagePart = "Message", MessageListPart = "MessageList";

    private const string Resources = "UIInGameResource", Components = "$/UI/Components/", Message = "FeedbackMessage_OnUseCapaciteOrder", Messages = "Generated_DispatchedMessageType_Enum";

    /// <summary>The game's order with a button in each spot of the Special column, top to bottom.</summary>
    public static IReadOnlyList<SpecialOrders> OrderInSpot { get; } = [SpecialOrders.Smoke, SpecialOrders.UnloadAtPosition, SpecialOrders.Unload, SpecialOrders.Sell];

    /// <summary>How many spots the Special column has.</summary>
    public const int Spots = 4;

    /// <summary>The menu's slot of a spot (1 to 4): the panel has three columns, Special the last.</summary>
    private static int SlotOf(int spot) => (spot * 3) - 1;

    /// <summary>Whether an ability has a button.</summary>
    public static bool Is(ModAbility ability) => ability.Starts == ModAbility.Order;

    /// <summary>Whether a rule is one of the buttons' whose text the export makes (<see cref="Fill"/>).</summary>
    public static bool IsMadeAtExport(JsonNode? rule) => PartOf(rule) is MenuPart or NamesPart or MessagePart;

    // ---- where each button goes ----

    /// <summary>
    /// The spot (1 to 4) of each ability with a button, by its code name: the one chosen, else the first of 2nd, 3rd, 4th
    /// and 1st that no other button of its units has and the fewest of its units have an order of the game's in.
    /// </summary>
    /// <param name="abilities">The mod's abilities; those that start on their own are passed over.</param>
    /// <param name="unitsOf">The units that have an ability.</param>
    public static IReadOnlyDictionary<string, int> SpotsOf(IReadOnlyList<ModAbility> abilities, Func<ModAbility, IReadOnlyCollection<Unit>> unitsOf)
    {
        var spots = new Dictionary<string, int>(StringComparer.Ordinal);
        List<(ModAbility Ability, IReadOnlyCollection<Unit> Units, HashSet<string> Names)> all = [.. abilities.Where(Is).Select(ability =>
        {
            IReadOnlyCollection<Unit> units = unitsOf(ability);
            return (ability, units, units.Select(unit => unit.Descriptor).ToHashSet(StringComparer.Ordinal));
        })];
        foreach (var (ability, units, names) in all.OrderBy(each => each.Ability.ButtonSpot is >= 1 and <= Spots ? 0 : 1))
        {
            if (ability.ButtonSpot is >= 1 and <= Spots and int chosen)
            {
                spots[ability.Name] = chosen;
                continue;
            }
            HashSet<int> taken = [.. all.Where(other => spots.ContainsKey(other.Ability.Name) && (names.Count == 0 || other.Names.Count == 0 || other.Names.Overlaps(names)))
                .Select(other => spots[other.Ability.Name])];
            spots[ability.Name] = ((int[])[2, 3, 4, 1]).OrderBy(spot => taken.Contains(spot) ? 1 : 0)
                .ThenBy(spot => units.Count(unit => unit.SpecialOrders.HasFlag(OrderInSpot[spot - 1]))).First();
        }
        return spots;
    }

    /// <summary>The spots of a mod's buttons, with the units as the mod leaves them.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="gameUnits">The units before the mod's changes.</param>
    /// <param name="effects">What the mod does to its units, for the abilities their weapons' traits bring; null leaves those out.</param>
    public static IReadOnlyDictionary<string, int> SpotsOf(Mod mod, IReadOnlyList<Unit> gameUnits, UnitEffects? effects = null)
    {
        if (!mod.Abilities.Any(Is)) return new Dictionary<string, int>();
        List<Unit> units = UnitsAsLeft(mod, gameUnits, effects);
        return SpotsOf(mod.Abilities, ability => UnitsWith(ability, SpecialtiesOf(mod, effects), units));
    }

    /// <summary>The mod's specialties, with those that stand for its weapon traits.</summary>
    private static IEnumerable<ModSpecialty> SpecialtiesOf(Mod mod, UnitEffects? effects) => effects is null ? mod.Specialties : mod.Specialties.Concat(effects.OfWeapons);

    /// <summary>
    /// The units a mod gives an ability with a button whose list of orders does not have the order it gives, each with
    /// that list. They get a copy of it that has the order (<see cref="OwnListEnd"/>), and the list stays as it is: a unit
    /// made from another shares its list, and generation stops on a unit with the order and no abilities.
    /// </summary>
    internal static Dictionary<string, string> ListsWithoutOrder(Mod mod, IReadOnlyList<Unit> gameUnits, UnitEffects? effects = null)
    {
        var lists = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!mod.Abilities.Any(Is)) return lists;
        List<Unit> units = UnitsAsLeft(mod, gameUnits, effects);
        foreach (Unit unit in mod.Abilities.Where(Is).SelectMany(ability => UnitsWith(ability, SpecialtiesOf(mod, effects), units)))
            if (unit.OrderList is string list && !unit.SpecialOrders.HasFlag(SpecialOrders.UseAbility)) lists.TryAdd(unit.Descriptor, list);
        return lists;
    }

    /// <summary>What the name of a mod's copy of a list of orders ends with, after the list's own: its first ability with a button, so no two mods' copies share a name.</summary>
    internal static string OwnListEnd(Mod mod) => "_" + mod.Abilities.First(Is).AbilityName;

    /// <summary>The units with the specialties and the orders the mod leaves them, and those it adds: only what is read of them here.</summary>
    private static List<Unit> UnitsAsLeft(Mod mod, IReadOnlyList<Unit> gameUnits, UnitEffects? effects)
    {
        Dictionary<string, UnitEdit> edits = mod.UnitEdits.Where(edit => edit.Specialties is not null || edit.ChangesEffects).GroupBy(edit => edit.Descriptor)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
        Dictionary<string, Unit> byName = gameUnits.GroupBy(unit => unit.Descriptor).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        // a unit's weapons bring it theirs as specialties of its own (UnitEffects)
        IReadOnlyList<string> Whole(string unit, IReadOnlyList<string> specialties) => effects?.NamesOfWeapons(unit) is { Count: > 0 } brought ? [.. specialties, .. brought] : specialties;
        return [.. gameUnits.Select(Left), .. mod.Units.Where(added => byName.ContainsKey(added.MadeFrom)).Select(Added)];

        Unit Left(Unit unit)
        {
            UnitEdit? edit = edits.GetValueOrDefault(unit.Descriptor);
            IReadOnlyList<string> now = Whole(unit.Descriptor, edit?.Specialties ?? unit.Specialties);
            SpecialOrders orders = Orders(unit, edit?.WithTraits(unit));
            return ReferenceEquals(now, unit.Specialties) && orders == unit.SpecialOrders ? unit : With(unit, unit.Descriptor, now, orders);
        }

        Unit Added(ModUnit added)
        {
            Unit from = byName[added.MadeFrom];
            Unit changed = edits.GetValueOrDefault(from.Descriptor)?.WithTraits(from) ?? from;
            return With(from, added.Descriptor, Whole(added.Descriptor, added.Specialties ?? from.Specialties), Orders(from, added.WithTraits(changed)));
        }

        // with the orders its ticks give it and take from it; whether its list has the one abilities need stays the list's to say
        static SpecialOrders Orders(Unit unit, Unit? ticked) =>
            ticked is null ? unit.SpecialOrders : (ticked.SpecialOrders & ~SpecialOrders.UseAbility) | (unit.SpecialOrders & SpecialOrders.UseAbility);

        static Unit With(Unit unit, string descriptor, IReadOnlyList<string> specialties, SpecialOrders orders) =>
            new() { Descriptor = descriptor, Name = unit.Name, Specialties = specialties, SpecialOrders = orders, OrderList = unit.OrderList };
    }

    /// <summary>The units one of these specialties gives an ability.</summary>
    public static IReadOnlyCollection<Unit> UnitsWith(ModAbility ability, IEnumerable<ModSpecialty> specialties, IEnumerable<Unit> units)
    {
        HashSet<string> giving = [.. specialties.Where(specialty => !specialty.Removed && specialty.Abilities.Contains(ability.AbilityName)).Select(specialty => specialty.Name)];
        return giving.Count == 0 ? [] : [.. units.Where(unit => unit.Specialties.Any(giving.Contains))];
    }

    /// <summary>
    /// What a mod's buttons hide on a unit: the game's order in the same spot, and another of the mod's buttons there
    /// (the last of a spot's is the one the game shows).
    /// </summary>
    /// <param name="unit">The unit, as the mod makes it.</param>
    /// <param name="mod">The mod.</param>
    /// <param name="spots">Where the buttons are (<see cref="SpotsOf(Mod, IReadOnlyList{Unit}, UnitEffects?)"/>).</param>
    /// <param name="effects">What the mod does to its units, for the abilities their weapons' traits bring; null leaves those out.</param>
    public static IReadOnlyList<(ModAbility Button, SpecialOrders Order, ModAbility? Other)> HiddenOn(Unit unit, Mod mod, IReadOnlyDictionary<string, int> spots, UnitEffects? effects = null)
    {
        HashSet<string> names = [.. unit.Specialties, .. effects?.NamesOfWeapons(unit.Descriptor) ?? []];
        List<ModSpecialty> its = [.. SpecialtiesOf(mod, effects).Where(specialty => !specialty.Removed && names.Contains(specialty.Name))];
        var hidden = new List<(ModAbility, SpecialOrders, ModAbility?)>();
        List<ModAbility> has = [.. mod.Abilities.Where(ability => spots.ContainsKey(ability.Name) && its.Any(specialty => specialty.Abilities.Contains(ability.AbilityName)))];
        foreach (IGrouping<int, ModAbility> inSpot in has.GroupBy(ability => spots[ability.Name]))
        {
            ModAbility shown = inSpot.Last();
            SpecialOrders order = OrderInSpot[inSpot.Key - 1];
            if (unit.SpecialOrders.HasFlag(order)) hidden.Add((shown, order, null));
            foreach (ModAbility other in inSpot.SkipLast(1)) hidden.Add((shown, SpecialOrders.None, other));
        }
        return hidden;
    }

    /// <summary>
    /// The orders in each list of orders (OrderAvailability_Tactic.ndf), by the list's name, which a unit's ValidOrders names:
    /// "Stop", "Load"...
    /// </summary>
    /// <remarks>Tuned for speed: the game has 3,381 lists of some forty orders, so each order's name is made once and shared.</remarks>
    public static Dictionary<string, IReadOnlyList<string>> ReadOrders(string text)
    {
        var found = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> known = names.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (Match line in OrderList().Matches(text))
        {
            ReadOnlySpan<char> orders = line.Groups[2].ValueSpan;
            var list = new List<string>();
            foreach (Range part in orders.Split(','))
            {
                ReadOnlySpan<char> order = orders[part].Trim();
                order = order[(order.LastIndexOf('/') + 1)..];
                if (order.Length == 0) continue;
                if (!known.TryGetValue(order, out string? name)) names[name = order.ToString()] = name;
                list.Add(name);
            }
            found[line.Groups[1].Value] = list;
        }
        return found;
    }

    /// <summary>The game's special orders among a unit's, with <see cref="SpecialOrders.UseAbility"/> for a unit that has it.</summary>
    public static SpecialOrders SpecialIn(IReadOnlyList<string> orders) =>
        (orders.Contains("ShootOnPositionSmoke") || orders.Contains("ShootDefensiveSmoke") ? SpecialOrders.Smoke : 0)
        | (orders.Contains("UnloadAtPosition") || orders.Contains("Evacuate") ? SpecialOrders.UnloadAtPosition : 0)
        | (orders.Contains("UnloadFromTransport") ? SpecialOrders.Unload : 0) | (orders.Contains("Sell") ? SpecialOrders.Sell : 0)
        | (orders.Contains(AbilityOrder) ? SpecialOrders.UseAbility : 0);

    private const string AbilityOrder = "UseCapacite";

    [GeneratedRegex(@"^(?:export\s+)?(\w+)\s+is\s*\[([^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex OrderList();

    // ---- the rules ----

    /// <summary>What a button's ability keeps for it: where it goes and its texts' tokens.</summary>
    internal static JsonObject Button(ModAbility ability, int spot, string label, string? tip)
    {
        var button = new JsonObject { ["Ability"] = ability.AbilityName, ["Slot"] = SlotOf(spot), ["Label"] = label };
        if (tip is not null) button["Tip"] = tip;
        return button;
    }

    /// <summary>A rule of the abilities with a button; <paramref name="part"/> null for one each mod keeps for itself.</summary>
    private static JsonObject Made(string name, string change, string kind, string file, string? part, JsonObject parameters, JsonArray? conditions = null, JsonArray? actions = null)
    {
        var armory = new JsonObject { [DivisionChangeRules.FileKey] = file, [DivisionChangeRules.ShowsKey] = kind, [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true };
        if (part is not null) armory[PartKey] = part;
        return new()
        {
            ["Name"] = name, ["Kind"] = kind, ["Conditions"] = conditions ?? [], ["Actions"] = actions ?? [], ["Enabled"] = true, ["LogicGate"] = "All", ["Params"] = parameters,
            [DivisionChangeRules.ArmoryKey] = armory,
        };
    }

    /// <summary>The rules that copy lists of orders and put the order an ability's button gives in the copies (<see cref="ListsWithoutOrder"/>): each mod's own, for its units.</summary>
    /// <param name="name">The rules' name.</param>
    /// <param name="change">The Armory change they belong to.</param>
    /// <param name="orderLists">The lists to copy.</param>
    /// <param name="ownListEnd">What each copy's name ends with (<see cref="OwnListEnd"/>).</param>
    internal static IEnumerable<JsonObject> OrderListRules(string name, string change, IReadOnlyList<string> orderLists, string ownListEnd) =>
        // one each: "Each descriptor that passes" finds no lists on their own, as they are constants
        orderLists.Select(list => Made(name, change, "Clone", OrdersFile, null, new JsonObject { ["Source"] = list, ["NewName"] = list + ownListEnd }))
            .Append(Made(name, change, "Edit", OrdersFile, null, new JsonObject { ["Scope"] = "constants" }, null,
                [.. orderLists.Select(list => DivisionChangeRules.Action(list + ownListEnd, "Insert [array]", "LastIndex: EOrderType/" + AbilityOrder))]));

    /// <summary>
    /// The rules every mod with a button needs once: the menu and the resources, after the abilities; the resources out of
    /// their own file, with names for what they use in their place; and the message the game looks up when the order is
    /// given, without which it closes.
    /// </summary>
    /// <param name="nameOf">A rule's name, from what it does.</param>
    /// <param name="change">The Armory change they belong to.</param>
    internal static IEnumerable<JsonObject> SharedRules(Func<string, string> nameOf, string change)
    {
        JsonObject Made(string what, string kind, string file, string part, JsonObject parameters, JsonArray? conditions = null, JsonArray? actions = null) =>
            OnOrder.Made(nameOf(what), change, kind, file, part, parameters, conditions, actions);
        JsonObject Text(string text) => new() { ["Text"] = text, ["Name"] = "" };
        yield return Made("Menu", "Add", AbilityChangeRules.AbilitiesFile, MenuPart, Text(""));
        yield return Made("Resources", "Remove", ResourcesFile, ResourcesPart, [], [DivisionChangeRules.Condition(Conditions.DescriptorTitle, Resources)]);
        yield return Made("Names", "Add", ResourcesFile, NamesPart, Text(""));
        yield return Made("Message", "Add", MessagesFile, MessagePart, Text(""));
        yield return Made("Message", "Edit", MessagesFile, MessageListPart, [], [DivisionChangeRules.Condition(Conditions.DescriptorTitle, Messages)],
            [DivisionChangeRules.Action("Values", "Insert [array]", "LastIndex: \"" + Message + "\"")]);
    }

    /// <summary>Whether a file, by its name, is one the shared rules write to outside the game's Generated folder.</summary>
    public static bool Writes(string fileName) =>
        string.Equals(fileName, ResourcesFile, StringComparison.OrdinalIgnoreCase) || string.Equals(fileName, MessagesFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether any of the rules is one of the shared ones, made at export.</summary>
    public static bool AnyIn(IEnumerable<JsonNode?> rules) => rules.Any(rule => PartOf(rule) is not null);

    /// <summary>
    /// What a rule that all abilities with a button need together does, whichever of them it was made with; null for any other
    /// rule: the shared ones (<see cref="SharedRules"/>), and those for the units' lists of orders (<see cref="OrderListRules"/>).
    /// </summary>
    internal static string? SharedPartOf(JsonNode? rule) => rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory
        || (string?)armory[DivisionChangeRules.ChangeKey] is not string change || !change.StartsWith(AbilityChangeRules.ChangePrefix, StringComparison.Ordinal) ? null
        : PartOf(rule) ?? ((string?)armory[DivisionChangeRules.FileKey] == OrdersFile ? OrdersFile : null);

    private static string? PartOf(JsonNode? rule) => (string?)rule?[DivisionChangeRules.ArmoryKey]?[PartKey];

    /// <summary>The rules without the shared ones, copies: what the files the menu is made from are read with.</summary>
    public static JsonArray WithoutShared(IEnumerable<JsonNode?> rules) => [.. rules.Where(rule => PartOf(rule) is null).Select(rule => rule?.DeepClone())];

    /// <summary>
    /// Makes the shared rules of the mods that run on a file: one of each part stays on, the menu's the last mod's, after
    /// every ability, with the buttons of all of them.
    /// </summary>
    /// <param name="rulesOfMods">Each mod's rules for the file, in the order they run; copies, as they are changed.</param>
    /// <param name="exported">The names the interface's files have for other files already (<see cref="ExportedNames"/>): generation stops on a second one.</param>
    /// <param name="resources">UIInGameResources.ndf as the mods' other rules make it.</param>
    /// <param name="menus">The battles' CubeActionsMenus.ndf, likewise.</param>
    /// <param name="messages">FeedbackTypes.ndf, likewise.</param>
    /// <returns>The file that does not have what the buttons need; null when all is made.</returns>
    public static string? Fill(IReadOnlyList<JsonArray> rulesOfMods, IReadOnlySet<string> exported, string resources, string menus, string messages)
    {
        List<JsonNode> on = [.. rulesOfMods.SelectMany(rules => DivisionExtras.RulesThatAreOn([.. rules])).Where(rule => !JsonValues.IsFalse(rule["Enabled"]))];
        foreach (IGrouping<string, JsonNode> part in on.Where(rule => PartOf(rule) is not null).GroupBy(rule => PartOf(rule)!).ToList())
        {
            JsonNode kept = part.Key == MenuPart ? part.Last() : part.First();
            foreach (JsonNode rule in part.Where(rule => !ReferenceEquals(rule, kept))) rule["Enabled"] = false;
            // the only one, made editable: it stays as the user has it. With another beside it, one is made for the buttons of both
            if (part.Count() == 1 && !ArmoryPresets.IsLocked(kept) && JsonValues.AsText(kept["Params"]?["Text"]).Trim() != "") continue;
            switch (part.Key)
            {
                case NamesPart:
                    if (NamesText(resources, exported) is not string names) return ResourcesFile;
                    kept["Params"]!["Text"] = names;
                    break;
                case MenuPart:
                    List<JsonObject> buttons = [.. on.Select(rule => rule[DivisionChangeRules.ArmoryKey]?[ButtonKey]).OfType<JsonObject>().DistinctBy(button => (string?)button["Ability"])];
                    if (MenuText(menus, buttons) is not string menu) return MenusFile;
                    if (ResourcesText(resources, exported) is not string moved) return ResourcesFile;
                    kept["Params"]!["Text"] = menu + "\n\n" + moved;
                    break;
                case MessagePart:
                    int next = MessageNumber().Matches(messages).Select(found => int.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(-1).Max() + 1;
                    if (next == 0) return MessagesFile;
                    kept["Params"]!["Text"] = Message + " is " + next.ToString(CultureInfo.InvariantCulture);
                    break;
            }
        }
        return null;
    }

    /// <summary>The names these files declare for other files to use ("export X is"); the one WARNO's resources have is always among them, in case its file is not on the Files tab.</summary>
    public static IReadOnlySet<string> ExportedNames(IEnumerable<string> texts)
    {
        var names = new HashSet<string>(StringComparer.Ordinal) { "InGameHUDResource" };
        foreach (string text in texts)
            foreach (Match name in ExportedName().Matches(text)) names.Add(name.Groups[1].Value);
        return names;
    }

    [GeneratedRegex(@"^[ \t]*export[ \t]+(\w+)[ \t]+is\b", RegexOptions.Multiline)]
    private static partial Regex ExportedName();

    [GeneratedRegex(@"^\s*FeedbackMessage_\w+\s+is\s+(\d+)", RegexOptions.Multiline)]
    private static partial Regex MessageNumber();

    // ---- the texts ----

    private const string MenuHolder = "TacticCubeActionResources", ViewPrefix = "View_";

    /// <summary>The names the resources' own file gives what they use, so they can be named from another file.</summary>
    private static string? NamesText(string text, IReadOnlySet<string> exported)
    {
        if (Declaration(text, Resources) is not string resources) return null;
        (string moved, List<string> views) = WithViewsNamed(resources);
        IEnumerable<string> names = LocalName().Matches(moved).Select(name => name.Groups[1].Value).Distinct()
            .Where(name => !name.StartsWith(ViewPrefix, StringComparison.Ordinal) && name != MenuHolder && !exported.Contains(name));
        return string.Join("\n", views.Select((view, at) => "export EZ_" + ViewPrefix + at.ToString(CultureInfo.InvariantCulture) + " is " + view)
            .Concat(names.Select(name => "export EZ_" + name + " is ~/" + name)));
    }

    /// <summary>The resources as they are written after the abilities: what they use by the names their own file gives it, their menu the one with the buttons.</summary>
    private static string? ResourcesText(string text, IReadOnlySet<string> exported) =>
        Declaration(text, Resources) is not string resources ? null
            : LocalName().Replace(WithViewsNamed(resources).Text, name => name.Groups[1].Value == MenuHolder ? "~/EZ_CubeActions" : Components + (exported.Contains(name.Groups[1].Value) ? "" : "EZ_") + name.Groups[1].Value);

    /// <summary>The resources with each view made in place ("Template(…)") under a name of its own, and those views.</summary>
    private static (string Text, List<string> Views) WithViewsNamed(string resources)
    {
        var views = new List<string>();
        string named = ViewInPlace().Replace(resources, view =>
        {
            views.Add(view.Groups[2].Value);
            return view.Groups[1].Value + "~/" + ViewPrefix + (views.Count - 1).ToString(CultureInfo.InvariantCulture) + ")";
        });
        return (named, views);
    }

    [GeneratedRegex(@"~/(\w+)")]
    private static partial Regex LocalName();

    [GeneratedRegex(@"(\(\s*""\w+""\s*,\s*)(\w+\s*\([^()]*\))\s*\)")]
    private static partial Regex ViewInPlace();

    /// <summary>The battles' order menu with the buttons, each after what its slot has: the game shows the last that a unit can use.</summary>
    private static string? MenuText(string text, IReadOnlyList<JsonObject> buttons)
    {
        if (Declaration(text, MenuHolder) is not string holder || MenuName().Match(holder) is not { Success: true } named) return null;
        string menuName = named.Groups[1].Value;
        if (Declaration(text, menuName) is not string menu) return null;
        var made = new StringBuilder();
        foreach (JsonObject button in buttons)
        {
            string ability = (string?)button["Ability"] ?? "", tip = (string?)button["Tip"] ?? "", label = (string?)button["Label"] ?? "";
            made.Append("EZ_Button_").Append(ability).Append(" is TCubeActionCapacityButtonInformationsDescriptor\n(\n")
                .Append("    ButtonTextToken = '").Append(label).Append("'\n    HintDico = \"INGAME\"\n    HintTitleToken = '").Append(label)
                .Append("'\n    HintBodyToken = '").Append(tip).Append("'\n    HintExtendedToken = ''\n    CubeActionName = \"CubeAction_").Append(ability)
                .Append("\"\n    DebugName = \"InGameCubeAction_").Append(ability).Append("\"\n    CubeActionFunctionType = 1\n    Descriptor = ~/Capacite_").Append(ability).Append("\n)\n\n");
        }
        int added = 0;
        menu = MenuSlot().Replace(menu, slot =>
        {
            IEnumerable<string> actions = slot.Groups[2].Value.Split(',').Select(action => action.Trim()).Where(action => action != "")
                .Select(action => action.StartsWith('$') ? action : Components + (action.StartsWith("~/", StringComparison.Ordinal) ? action[2..] : action));
            List<string> here = [.. buttons.Where(button => JsonValues.AsText(button["Slot"]) == slot.Groups[1].Value).Select(button => "~/EZ_Button_" + (string?)button["Ability"])];
            added += here.Count;
            return "( " + slot.Groups[1].Value + ", [ " + string.Join(", ", actions.Concat(here)) + " ] )";
        });
        if (added != buttons.Count) return null;
        made.Append("EZ_CubeActions").Append(holder[MenuHolder.Length..].Replace("~/" + menuName, "~/EZ_OrderMenu", StringComparison.Ordinal)).Append("\n\n");
        made.Append("EZ_OrderMenu").Append(menu[menuName.Length..]);
        return made.ToString();
    }

    [GeneratedRegex(@"CubeActionMenuDescriptor\s*=\s*~/(\w+)")]
    private static partial Regex MenuName();

    [GeneratedRegex(@"\(\s*(\d+)\s*,\s*\[([^\]]*)\]\s*,?\s*\)")]
    private static partial Regex MenuSlot();

    /// <summary>A declaration ("Name is Type ( … )") without its comments; null when the text has none of the name.</summary>
    private static string? Declaration(string text, string name)
    {
        Match start = Regex.Match(text, @"^[ \t]*(?:export\s+)?(" + Regex.Escape(name) + @"\s+is\s+\w+\s*\()", RegexOptions.Multiline);
        if (!start.Success) return null;
        var made = new StringBuilder(start.Groups[1].Value);
        int depth = 1;
        for (int at = start.Index + start.Length; at < text.Length; at++)
        {
            char letter = text[at];
            if (letter is '"' or '\'')
            {
                int end = text.IndexOf(letter, at + 1);
                if (end < 0) return null;
                made.Append(text, at, end - at + 1);
                at = end;
                continue;
            }
            if (letter == '/' && at + 1 < text.Length && text[at + 1] is '/' or '*')
            {
                bool line = text[at + 1] == '/';
                int end = text.IndexOf(line ? "\n" : "*/", at + 2, StringComparison.Ordinal);
                if (end < 0) return null;
                at = line ? end - 1 : end + 1;
                continue;
            }
            made.Append(letter);
            if (letter == '(') depth++;
            else if (letter == ')' && --depth == 0) return made.ToString().Replace("\r", "", StringComparison.Ordinal);
        }
        return null;
    }
}
