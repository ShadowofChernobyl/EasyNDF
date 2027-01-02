using System.Text.Json.Nodes;
using EasyNdf.Data.Languages;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// The mod's Armory presets, one for each part of the Armory with changes (Divisions, Battlegroups, Units, Weapons): its changes
/// as rules (<see cref="DivisionChangeRules"/>), made again whenever they change, followed by the rules made editable
/// from them, which are kept as they are. A part with neither has no preset. They are listed under Armory Changes on
/// the Rules tab, apart from the mod's other presets.
/// </summary>
public static class ArmoryPresets
{
    /// <summary>The Armory's parts in the order their presets are listed and run.</summary>
    public static IReadOnlyList<ArmoryPart> Parts { get; } = [ArmoryPart.Divisions, ArmoryPart.Battlegroups, ArmoryPart.Units, ArmoryPart.Weapons];

    /// <summary>The mod's preset for a part of the Armory, or null when it has none.</summary>
    public static ModPreset? Of(Mod mod, ArmoryPart part) => mod.Presets.FirstOrDefault(preset => preset.ArmoryPart == part);

    /// <summary>The mod's Armory presets, in the order they are listed and run.</summary>
    public static IReadOnlyList<ModPreset> AllOf(Mod mod) => [.. Parts.Select(part => Of(mod, part)).OfType<ModPreset>()];

    /// <summary>The rules of all the mod's Armory presets, in the order they run; the presets' own, not copies.</summary>
    public static IReadOnlyList<JsonNode?> RulesOf(Mod mod) => [.. AllOf(mod).SelectMany(preset => preset.Rules)];

    /// <summary>Whether the mod has an Armory preset.</summary>
    public static bool HasAny(Mod mod) => mod.Presets.Any(preset => preset.IsArmoryPreset);

    /// <summary>
    /// Whether two mods' Armory rules do the same: the order of a rule's properties, what an imported file writes besides
    /// (DataTypeToString, a value left as it is) and the names it gives a rule's conditions and actions do not count.
    /// </summary>
    public static bool SameRules(Mod one, Mod other) =>
        AsLoaded(one).Select(rule => Meaning(rule)).SequenceEqual(AsLoaded(other).Select(rule => Meaning(rule)), StringComparer.Ordinal);

    /// <summary>A mod's Armory rules as a mod file's are once read: with what a rule leaves out filled in.</summary>
    private static JsonArray AsLoaded(Mod mod) => RuleLoading.LoadRules(new JsonArray([.. RulesOf(mod).Select(rule => rule?.DeepClone())]));

    private static string Meaning(JsonNode? node, bool isRow = false) => node switch
    {
        JsonObject properties => "{" + string.Join(",", properties.Where(property => property.Key != "DataTypeToString" && !(isRow && property.Key == "Name"))
            .OrderBy(property => property.Key, StringComparer.Ordinal).Select(property => property.Key + ":" + Meaning(property.Value))) + "}",
        JsonArray items => "[" + string.Join(",", items.Select(item => Meaning(item, isRow: items.Parent is JsonObject && items.GetPropertyName() is "Conditions" or "Actions"))) + "]",
        _ => node?.ToJsonString() ?? "null",
    };

    /// <summary>
    /// Whether a locked rule is in another part's preset, as in mods saved before the Armory had parts, when one
    /// preset kept them all: the presets are then made again, each rule going to its own part's. Division headings
    /// are in every part's preset that has rules for the division.
    /// </summary>
    public static bool HasRulesOutOfPlace(Mod mod) =>
        AllOf(mod).Any(preset => preset.Rules.Any(rule => IsLocked(rule) && (string?)rule?["Kind"] != "Group" && DivisionChangeRules.PartOf(rule) != preset.ArmoryPart));

    /// <summary>Whether a rule is one the Armory made and keeps up to date: it is changed there, not on the Rules tab.</summary>
    public static bool IsLocked(JsonNode? rule) =>
        rule?[DivisionChangeRules.ArmoryKey] is JsonObject armory && !JsonValues.IsFalse(armory[DivisionChangeRules.LockedKey]);

    /// <summary>
    /// Makes the mod's Armory presets say what its Armory changes are now: a part's preset is added when it has none,
    /// and taken away when nothing is left in it.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's divisions, before the mod's changes.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="unitName">A unit's name as the Armory shows it, by its descriptor.</param>
    /// <param name="presetName">The name a part's new preset gets ("Divisions").</param>
    /// <param name="gameCards">The battlegroup cards the game has (<see cref="Units.UnitCatalog.BattlegroupCards"/>).</param>
    /// <param name="gameUnits">The game's units, which the units the mod adds are made from; none, for a mod that adds none.</param>
    /// <param name="gameWeapons">The game's weapons, which the mod's weapon changes are made on; none, for a mod that changes none.</param>
    /// <param name="gameLoadouts">The game's loadouts, which the mod's changes to units' weapons are made on.</param>
    /// <param name="armorLevels">How many levels each armour family has (<see cref="Units.UnitCatalog.ArmorLevels"/>), which a specialty's armour changes are held to.</param>
    /// <param name="gameTraits">The game's weapon traits by token, for which of them have an icon.</param>
    public static void Update(Mod mod, IReadOnlyList<Division> game, TextCatalog texts, Func<string, string> unitName,
        Func<ArmoryPart, string> presetName, IReadOnlySet<string>? gameCards = null, IReadOnlyList<Units.Unit>? gameUnits = null,
        IReadOnlyList<Weapons.Weapon>? gameWeapons = null, IReadOnlyDictionary<string, Weapons.Loadout>? gameLoadouts = null,
        IReadOnlyDictionary<string, string>? shownTabs = null, Units.WeaponLooks? looks = null, Units.SteelDivisionLooks? steelDivisionLooks = null,
        IReadOnlyDictionary<string, int>? armorLevels = null, IReadOnlyDictionary<string, Weapons.WeaponTrait>? gameTraits = null)
    {
        foreach (string change in KeptWithoutRules(mod).ToList()) LetGoOfSpecialtyOrAbility(mod, change, gameUnits, gameWeapons);
        Dictionary<ArmoryPart, JsonArray> made = SplitByPart(RulesFor(mod, game, texts, unitName, gameCards, gameUnits ?? [], gameWeapons ?? [], gameLoadouts, shownTabs, looks, steelDivisionLooks, armorLevels, gameTraits));
        LostChanges lost = LostChanges.Of(mod, game, gameUnits ?? [], gameWeapons ?? [], gameLoadouts);
        foreach (ArmoryPart part in Parts) UpdatePart(mod, part, made.GetValueOrDefault(part) ?? [], presetName(part), lost);
    }

    /// <summary>
    /// The rules made from the Armory's changes: the divisions', then the units', then the weapons', each that writes
    /// texts or carries files followed by its Text or File rule (<see cref="ArmoryFileAndTextRules"/>).
    /// </summary>
    public static JsonArray RulesFor(Mod mod, IReadOnlyList<Division> game, TextCatalog texts, Func<string, string> unitName,
        IReadOnlySet<string>? gameCards, IReadOnlyList<Units.Unit> gameUnits, IReadOnlyList<Weapons.Weapon> gameWeapons,
        IReadOnlyDictionary<string, Weapons.Loadout>? gameLoadouts = null, IReadOnlyDictionary<string, string>? shownTabs = null, Units.WeaponLooks? looks = null, Units.SteelDivisionLooks? steelDivisionLooks = null,
        IReadOnlyDictionary<string, int>? armorLevels = null, IReadOnlyDictionary<string, Weapons.WeaponTrait>? gameTraits = null)
    {
        Dictionary<string, string>? tabOf = mod.Tabs.Count == 0 && mod.TabOrder is null ? null : TabsOf(mod, gameUnits, shownTabs);
        JsonArray rules = DivisionChangeRules.For(mod, game, texts, unitName, gameCards, tabOf is null ? null : unit => tabOf.GetValueOrDefault(unit));
        foreach (JsonNode? rule in TabRulesFor(mod, game, texts, tabOf)) rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in NationChangeRules.For(mod, texts.Get("Divisions.Nations.Group"), (what, nation) => what switch
        {
            "Flag" => texts.Get("Divisions.Nations.Rule.Flag", ("nation", nation)),
            "Icon" => texts.Get("Divisions.Nations.Rule.Icon", ("nation", nation)),
            _ => texts.Get("Divisions.Nations.Rule.Nation", ("nation", nation)),
        }))
            rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in Units.SpecialtyChangeRules.For(mod, texts.Get("Units.Specialties.RuleGroup"), (what, specialty) => what switch
        {
            "Icon" => texts.Get("Units.Specialties.Rule.Icon", ("specialty", specialty)),
            "Bank" => texts.Get("Units.Specialties.Rule.Bank", ("specialty", specialty)),
            "Removed" => texts.Get("Units.Specialties.Rule.Removed", ("specialty", specialty)),
            _ => texts.Get("Units.Specialties.Rule.Specialty", ("specialty", specialty)),
        }))
            rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in Units.AbilityChangeRules.For(mod, texts.Get("Units.Abilities.RuleGroup"), (what, ability) => what switch
        {
            "Effects" => texts.Get("Units.Abilities.Rule.Effects", ("ability", ability)),
            "SelfEffects" => texts.Get("Units.Abilities.Rule.SelfEffects", ("ability", ability)),
            "Condition" => texts.Get("Units.Abilities.Rule.Condition", ("ability", ability)),
            "Menu" => texts.Get("Units.Abilities.Rule.Menu"),
            "Resources" => texts.Get("Units.Abilities.Rule.Resources"),
            "Names" => texts.Get("Units.Abilities.Rule.Names"),
            "Message" => texts.Get("Units.Abilities.Rule.Message"),
            "Orders" => texts.Get("Units.Abilities.Rule.Orders"),
            "Changed" => ability + ": " + texts.Get("Units.Rule.Changed"),
            _ => texts.Get("Units.Abilities.Rule.Ability", ("ability", ability)),
        }, gameUnits, new Units.UnitEffects(mod, gameUnits, gameWeapons, gameLoadouts, armorLevels)))
            rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in Units.UnitChangeRules.For(mod, gameUnits, texts, gameLoadouts, unitName, gameWeapons, looks, steelDivisionLooks, armorLevels)) rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in Weapons.WeaponTraitChangeRules.For(mod, texts.Get("Weapons.Traits.RuleGroup"), (what, trait) => what switch
        {
            "Icon" => texts.Get("Weapons.Traits.Rule.Icon", ("trait", trait)),
            "Removed" => texts.Get("Weapons.Traits.Rule.Removed", ("trait", trait)),
            "Impact" => texts.Get("Weapons.Traits.Rule.Impact", ("trait", trait)),
            "Room" => texts.Get("Weapons.Traits.Rule.Room"),
            _ => texts.Get("Weapons.Traits.Rule.Trait", ("trait", trait)),
        }, gameWeapons, gameTraits, armorLevels))
            rules.Add(rule!.DeepClone());
        foreach (JsonNode? rule in Weapons.WeaponChangeRules.For(mod, gameWeapons, texts, loadout => UnitsWithLoadout(gameUnits, loadout, unit => unit.Name), gameLoadouts, armorLevels, loadout => UnitsWithLoadout(gameUnits, loadout, unit => BattlegroupCard.CoreName(unit.Descriptor)))) rules.Add(rule!.DeepClone());
        // what the changes write besides NDF, each as a Text or File rule of its own
        return ArmoryFileAndTextRules.With(rules, mod.Game);
    }

    /// <summary>
    /// Each unit's tab of the Armory: the game's, or the one the mod gives it, or the one the Armory shows it in
    /// (<paramref name="shownTabs"/>, which follows the rule sets too).
    /// </summary>
    private static Dictionary<string, string> TabsOf(Mod mod, IReadOnlyList<Units.Unit> gameUnits, IReadOnlyDictionary<string, string>? shownTabs)
    {
        var tabOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Units.Unit unit in gameUnits) tabOf[unit.Descriptor] = unit.Factory;
        foreach (var (descriptor, tab) in shownTabs ?? new Dictionary<string, string>()) tabOf[descriptor] = tab;
        foreach (Units.UnitEdit edit in mod.UnitEdits.Where(edit => edit.Factory is not null)) tabOf[edit.Descriptor] = edit.Factory!;
        foreach (Units.ModUnit added in mod.Units)
            tabOf[added.Descriptor] = added.Factory ?? tabOf.GetValueOrDefault(added.MadeFrom) ?? "";
        return tabOf;
    }

    /// <summary>
    /// The rules for the mod's changes to the Armory's tabs (<see cref="TabChangeRules"/>); each division is as the mod leaves
    /// it. A new division has its rows in the costs it is made with.
    /// </summary>
    /// <param name="tabOf">Each unit's tab (<see cref="TabsOf"/>); null for a mod that changes no tab.</param>
    private static JsonArray TabRulesFor(Mod mod, IReadOnlyList<Division> game, TextCatalog texts, Dictionary<string, string>? tabOf)
    {
        if (tabOf is null) return [];
        List<Division> divisions = [.. game.Select(division =>
            mod.Divisions.FirstOrDefault(change => !change.IsNew && change.StartsFrom == division.Descriptor) is ModDivision change ? change.Apply(division) : division)];
        string TabName(string tab) => ModTab.Of(mod, tab)?.Label is { Length: > 0 } label ? label : tab;
        return TabChangeRules.For(mod, divisions, tabOf, texts.Get("Divisions.Tabs.Group"), (what, tab) => what switch
        {
            "Order" => texts.Get("Divisions.Tabs.Rule.Order"),
            "Name" => texts.Get("Divisions.Tabs.Rule.Name", ("tab", TabName(tab))),
            _ => texts.Get("Divisions.Tabs.Rule.Row", ("tab", TabName(tab))),
        });
    }

    /// <summary>The game's units with a loadout (WeaponDescriptor), each by its name or descriptor, for the name of a rule that changes it.</summary>
    private static string UnitsWithLoadout(IReadOnlyList<Units.Unit> gameUnits, string loadout, Func<Units.Unit, string> nameOf)
    {
        List<string> names = [.. gameUnits.Where(unit => unit.WeaponSet == loadout).Select(nameOf)];
        return names.Count == 0 ? loadout : string.Join(", ", names);
    }

    /// <summary>
    /// One part's preset: the rules made for it, then those it had for what the source no longer has, then the rules kept by
    /// hand in it. A new division's kept by hand come first, as the Armory writes a new division's: its unit list is a copy of
    /// its starting division's as the game has it, before the mod's changes to that one (<see cref="DivisionChangeRules.For"/>).
    /// So do the copies of lists of orders for units with an ability's button: the units' rules change those copies.
    /// </summary>
    private static void UpdatePart(Mod mod, ArmoryPart part, JsonArray rules, string presetName, LostChanges lost)
    {
        ModPreset? preset = Of(mod, part);
        lost.KeepIn(rules, preset);
        // a locked Text or File rule switched off stays off when made again, so its texts or files stay out of the export
        HashSet<string> off = [.. (preset?.Rules ?? []).Where(rule => IsLocked(rule) && FileAndTextRules.IsTextOrFileRule(rule) && JsonValues.IsFalse(rule!["Enabled"]))
            .Select(ArmoryFileAndTextRules.Identity)];
        if (off.Count > 0)
            foreach (JsonNode? rule in rules)
                if (FileAndTextRules.IsTextOrFileRule(rule) && off.Contains(ArmoryFileAndTextRules.Identity(rule))) rule!["Enabled"] = false;
        int first = 0;
        foreach (List<JsonNode> group in KeptByHand(preset))
        {
            bool goesFirst = group.Where(rule => (string?)rule["Kind"] == "Clone").Select(rule => rule[DivisionChangeRules.ArmoryKey]).Any(armory => part switch
            {
                ArmoryPart.Divisions => armory?[DivisionChangeRules.DivisionKey] is not null,
                ArmoryPart.Units => (string?)armory?[DivisionChangeRules.FileKey] == Units.OnOrder.OrdersFile && armory?[Units.UnitChangeRules.UnitKey] is null,
                _ => false,
            });
            foreach (JsonNode kept in group) rules.Insert(goesFirst ? first++ : rules.Count, kept);
        }
        if (rules.Count == 0)
        {
            if (preset is not null) mod.Presets.Remove(preset);
            return;
        }
        if (preset is null)
        {
            preset = new ModPreset { Name = mod.FreePresetName(presetName), ArmoryPart = part };
            mod.Presets.Add(preset);
        }
        preset.Rules = rules;
    }

    /// <summary>
    /// The rules of a preset kept by hand, after those the Armory makes, each still in its group: a rule made editable
    /// under one of the Armory's group headings gets a copy of that heading, kept by hand too, and the rules of one
    /// group, made editable at different times, share one heading. Rules in no group come first, out of the group
    /// above them.
    /// </summary>
    /// <returns>The rules group by group, each with its heading.</returns>
    private static List<List<JsonNode>> KeptByHand(ModPreset? preset)
    {
        var groups = new List<(JsonNode? Heading, List<JsonNode> Rules)> { (null, []) };
        (JsonNode? Heading, List<JsonNode> Rules) GroupFor(JsonNode heading)
        {
            string name = (string?)heading["Name"] ?? "";
            foreach (var group in groups)
                if (group.Heading is not null && (string?)group.Heading["Name"] == name) return group;
            JsonNode copy = heading.DeepClone();
            if (copy[DivisionChangeRules.ArmoryKey] is JsonObject armory) armory[DivisionChangeRules.LockedKey] = false;
            var made = (copy, new List<JsonNode>());
            groups.Add(made);
            return made;
        }
        JsonNode? heading = null;
        foreach (JsonNode? rule in preset?.Rules ?? [])
        {
            if (rule is null) continue;
            if ((string?)rule["Kind"] == "Group")
            {
                heading = rule;
                // a heading kept by hand stays, with no rules under it too
                if (!IsLocked(rule)) GroupFor(rule);
                continue;
            }
            if (JsonValues.IsTruthy(rule["OutOfGroup"])) heading = null;
            if (IsLocked(rule)) continue;
            JsonNode copy = rule.DeepClone();
            if (copy is JsonObject each) each.Remove("OutOfGroup");
            (heading is null ? groups[0] : GroupFor(heading)).Rules.Add(copy);
        }
        if (groups[0].Rules.Count > 0) groups[0].Rules[0]["OutOfGroup"] = true;
        return [.. groups.Select(group => (List<JsonNode>)(group.Heading is null ? group.Rules : [group.Heading, .. group.Rules]))];
    }

    /// <summary>
    /// The rules made from the Armory's changes, each in its part's list (see <see cref="DivisionChangeRules.PartOf"/>),
    /// under a copy of its division's heading: a part gets a division's heading only when it has rules for it.
    /// </summary>
    private static Dictionary<ArmoryPart, JsonArray> SplitByPart(JsonArray rules)
    {
        var split = new Dictionary<ArmoryPart, JsonArray>();
        var headingGiven = new Dictionary<ArmoryPart, JsonNode>();
        JsonNode? heading = null;
        foreach (JsonNode? rule in rules)
        {
            if ((string?)rule?["Kind"] == "Group")
            {
                heading = rule;
                continue;
            }
            ArmoryPart part = DivisionChangeRules.PartOf(rule);
            if (!split.TryGetValue(part, out JsonArray? list)) split[part] = list = [];
            if (heading is not null && !ReferenceEquals(headingGiven.GetValueOrDefault(part), heading))
            {
                list.Add(heading.DeepClone());
                headingGiven[part] = heading;
            }
            list.Add(rule!.DeepClone());
        }
        return split;
    }

    /// <summary>Takes out the rules that give a unit its number for deck codes, so <see cref="AddDeckNumberRules"/> writes them again with a new number.</summary>
    public static void RemoveDeckNumberRules(Mod mod, string unit)
    {
        foreach (ModPreset preset in mod.Presets.Where(preset => preset.ArmoryPart is not null))
            RemoveDeckNumberRules(preset.Rules, unit);
    }

    private static void RemoveDeckNumberRules(JsonArray rules, string unit)
    {
        for (int at = rules.Count - 1; at >= 0; at--)
        {
            JsonNode? rule = rules[at];
            if ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == Units.UnitChangeRules.DeckNumberChange
                && (string?)rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.UnitKey] == unit)
                rules.RemoveAt(at);
            else if (rule?["Rules"] is JsonArray inside) RemoveDeckNumberRules(inside, unit);
        }
    }

    /// <summary>
    /// Takes the Armory's rules that number a unit no file makes out of a run's own copy of the rules. A mod whose
    /// divisions take every unit (freedom decks) keeps the numbers of other mods' units too, from an export with both
    /// on: exported without that mod the number names nothing, and mod generation stops on it. The mod keeps the number
    /// and its rule, so with the other mod on again the unit has the same one in deck codes. A rule made editable is
    /// the user's, and stays.
    /// </summary>
    /// <param name="rules">The rules a file's run has, as copies.</param>
    /// <param name="known">Every unit the files make, after the mods' rules.</param>
    /// <returns>Where the rules taken out were in the list; those inside groups are not among them.</returns>
    public static List<int> LeaveOutDeckNumbers(JsonArray rules, IReadOnlySet<string> known)
    {
        var places = new List<int>();
        for (int at = rules.Count - 1; at >= 0; at--)
        {
            JsonNode? rule = rules[at];
            if (rule?["Rules"] is JsonArray inside) LeaveOutDeckNumbers(inside, known);
            else if (IsLocked(rule) && (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == Units.UnitChangeRules.DeckNumberChange
                && (string?)rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.UnitKey] is string unit && !known.Contains(unit))
            {
                rules.RemoveAt(at);
                places.Add(at);
            }
        }
        return places;
    }

    /// <summary>A division moved to a free number for deck codes, as another division had its number.</summary>
    public sealed record DivisionNumberMoved(Mod Mod, ModDivision Division, int Was, int Now, string Other);

    /// <summary>
    /// The new divisions of the mods given (in their order) whose number for deck codes another division has too, as
    /// the game file's DivisionIds have them or an earlier division of these mods: each gets the next free number from
    /// <see cref="NewDivisionStart.FirstDeckNumber"/> on, and the rule that writes it to DeckSerializer.ndf writes that
    /// one. A game update gives its new divisions numbers a mod's division took before, and mod generation stops on two
    /// divisions with one number.
    /// </summary>
    /// <param name="gameNumbers">The game's divisions by their number (DeckSerializer.ndf's DivisionIds).</param>
    public static List<DivisionNumberMoved> MoveClashingDivisionNumbers(IReadOnlyDictionary<int, string> gameNumbers, IEnumerable<Mod> mods, TextCatalog texts)
    {
        List<Mod> all = [.. mods];
        var takenBy = new Dictionary<int, string>(gameNumbers);
        HashSet<int> inUse = [.. gameNumbers.Keys, .. all.SelectMany(mod => mod.Divisions.Select(division => division.DeckNumber ?? 0))];
        int next = Units.ModUnit.CountFrom(inUse, NewDivisionStart.FirstDeckNumber, Units.ModUnit.MostDeckNumber);
        var moved = new List<DivisionNumberMoved>();
        foreach (Mod mod in all)
            foreach (ModDivision own in mod.Divisions.Where(division => division.IsNew && !division.IsRemoved).OrderBy(division => division.Descriptor, StringComparer.Ordinal))
            {
                if (own.DeckNumber is not int was) continue;
                if (!takenBy.TryGetValue(was, out string? other) || other == own.Descriptor) { takenBy.TryAdd(was, own.Descriptor); continue; }
                do next++; while (inUse.Contains(next));
                inUse.Add(next);
                MoveNewDivisionDeckNumber(mod, own, next, texts);
                takenBy[next] = own.Descriptor;
                moved.Add(new DivisionNumberMoved(mod, own, was, next, other));
            }
        return moved;
    }

    /// <summary>
    /// A new division gets another number for deck codes: the division keeps it, and the rule that writes it to
    /// DeckSerializer.ndf writes it from now on. The Armory writes the same rule the next time it saves.
    /// </summary>
    public static void MoveNewDivisionDeckNumber(Mod mod, ModDivision division, int number, TextCatalog texts)
    {
        int? was = division.DeckNumber;
        division.DeckNumber = number;
        if (was is null) return;
        string old = "(" + division.Descriptor + ", " + was.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        foreach (ModPreset preset in mod.Presets.Where(preset => preset.ArmoryPart is not null)) Renumber(preset.Rules);

        void Renumber(JsonArray rules)
        {
            foreach (JsonNode? rule in rules)
            {
                if (rule?["Rules"] is JsonArray inside) Renumber(inside);
                if (rule?["Actions"] is not JsonArray actions || actions.Count != 1 || (string?)actions[0]?["Target"] != "DivisionIds"
                    || (string?)actions[0]?["Value"] is not string value || !value.EndsWith(old, StringComparison.Ordinal)) continue;
                actions[0]!["Value"] = value[..^old.Length] + "(" + division.Descriptor + ", " + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                rule!["Name"] = (division.Name != "" ? division.Name : division.Descriptor) + ": " + texts.Get("Divisions.Rule.DeckNumber", ("number", number));
            }
        }
    }

    /// <summary>
    /// A unit the mod adds gets another number for deck codes: the unit keeps it, and the rule that writes it to
    /// DeckSerializer.ndf writes it from now on. The Armory writes the same rule the next time it saves.
    /// </summary>
    public static void MoveNewUnitDeckNumber(Mod mod, Units.ModUnit unit, int number, TextCatalog texts)
    {
        int? was = unit.DeckNumber;
        unit.DeckNumber = number;
        foreach (ModPreset preset in mod.Presets.Where(preset => preset.ArmoryPart is not null)) Renumber(preset.Rules);

        void Renumber(JsonArray rules)
        {
            foreach (JsonNode? rule in rules)
            {
                if (rule?["Rules"] is JsonArray inside) Renumber(inside);
                if ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] != Units.UnitChangeRules.NewChange
                    || (string?)rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.UnitKey] != unit.Descriptor
                    || rule?["Actions"] is not JsonArray actions || actions.Count != 1 || (string?)actions[0]?["Target"] != "UnitIds"
                    || (string?)actions[0]?["Value"] is not string value || was is null) continue;
                string old = ", " + was.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                if (!value.EndsWith(old, StringComparison.Ordinal)) continue;
                actions[0]!["Value"] = value[..^old.Length] + ", " + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                rule!["Name"] = unit.Name + ": " + texts.Get("Units.Rule.DeckNumber", ("number", number));
            }
        }
    }

    /// <summary>
    /// Adds, at the end of the mod's Units preset, the rules of the numbers for deck codes it gives
    /// (<see cref="Mod.UnitDeckNumbers"/>) that have none yet, leaving the other presets as they are: the export gives
    /// numbers without the Armory, which writes them in their place the next time it makes the presets again.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="unitName">A unit's name, by its descriptor.</param>
    /// <param name="presetName">The name the Units preset gets when the mod has none.</param>
    public static void AddDeckNumberRules(Mod mod, TextCatalog texts, Func<string, string> unitName, string presetName)
    {
        HashSet<string> written = [.. RulesOf(mod)
            .Where(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == Units.UnitChangeRules.DeckNumberChange)
            .Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[Units.UnitChangeRules.UnitKey]).OfType<string>()];
        List<KeyValuePair<string, int>> missing = [.. mod.UnitDeckNumbers.Where(pair => !written.Contains(pair.Key))];
        if (missing.Count == 0) return;
        ModPreset? preset = Of(mod, ArmoryPart.Units);
        if (preset is null)
        {
            preset = new ModPreset { Name = mod.FreePresetName(presetName), ArmoryPart = ArmoryPart.Units };
            mod.Presets.Add(preset);
        }
        foreach ((string unit, int number) in missing)
            foreach (JsonNode? rule in Units.UnitChangeRules.DeckNumberRules(unit, unitName(unit), number, texts, mod.Game))
                preset.Rules.Add(rule!.DeepClone());
    }

    /// <summary>
    /// Deleting rules of an Armory preset on the Rules tab takes back the Armory changes they come from
    /// (<see cref="ArmoryOrigins"/>), so the Armory and the rules never disagree and no rule deleted is made again at once.
    /// Rules made editable are only deleted.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's divisions, before the mod's changes.</param>
    /// <param name="rules">The rules deleted, from an Armory preset.</param>
    /// <param name="gameUnits">The game's units, before the mod's changes; none for a mod whose specialties and weapon traits change no unit.</param>
    /// <param name="gameWeapons">The game's weapons, before the mod's changes.</param>
    /// <param name="gameLoadouts">The game's loadouts.</param>
    /// <param name="armorLevels">How many levels each armour family has.</param>
    public static void TakeBack(Mod mod, IReadOnlyList<Division> game, IEnumerable<JsonNode?> rules, IReadOnlyList<Units.Unit>? gameUnits = null,
        IReadOnlyList<Weapons.Weapon>? gameWeapons = null, IReadOnlyDictionary<string, Weapons.Loadout>? gameLoadouts = null, IReadOnlyDictionary<string, int>? armorLevels = null)
    {
        var origins = new ArmoryOrigins(mod, game, gameUnits ?? [], gameWeapons ?? [], gameLoadouts, armorLevels);
        origins.TakeBack(mod, [.. rules.SelectMany(origins.Of).Distinct()]);
    }

    /// <summary>
    /// Takes one change back: a game division gets those values back as the game has them, and a division or unit
    /// the mod makes is deleted whole, as its rules only make sense together (a unit is taken out of the divisions too);
    /// a new division's battlegroup takes back only its battlegroup, so deleting in the Battlegroups preset never empties
    /// the Divisions preset. The changes that need the game's units and weapons are <see cref="ArmoryOrigins.TakeBack"/>'s.
    /// </summary>
    internal static void TakeBack(Mod mod, IReadOnlyList<Division> game, ArmoryChange change)
    {
        switch (change.Kind)
        {
            case ArmoryChangeKind.Unit: TakeBackUnit(mod, change.Name, Units.UnitChangeRules.EditChange); break;
            case ArmoryChangeKind.NewUnit: TakeBackUnit(mod, change.Name, Units.UnitChangeRules.NewChange); break;
            case ArmoryChangeKind.DeckNumber: TakeBackUnit(mod, change.Name, Units.UnitChangeRules.DeckNumberChange); break;
            case ArmoryChangeKind.Weapon: TakeBackWeapon(mod, change.Name, Weapons.WeaponChangeRules.EditChange); break;
            case ArmoryChangeKind.NewWeapon: TakeBackWeapon(mod, change.Name, Weapons.WeaponChangeRules.NewChange); break;
            case ArmoryChangeKind.Ability: LetGoOfSpecialtyOrAbility(mod, Units.AbilityChangeRules.ChangePrefix + change.Name); break;
            case ArmoryChangeKind.Effects: mod.EffectEdits.RemoveAll(edit => edit.Pack == change.Name); break;
            // a tab's rules (Edit Tab, the tab order): the tab's change is taken back whole, its name, tooltip and cost rows
            // together; the order rule gives the game's order back; a nation is taken out
            case ArmoryChangeKind.Tab: LetGoOfTabOrNation(mod, "Tab:" + change.Name); break;
            case ArmoryChangeKind.TabOrder: LetGoOfTabOrNation(mod, "Order"); break;
            case ArmoryChangeKind.Nation: LetGoOfTabOrNation(mod, NationChangeRules.ChangePrefix + change.Name); break;
            case ArmoryChangeKind.Battlegroup when DivisionChanges.EntryOf(mod, change.Name) is ModDivision entry:
                LetGoOfBattlegroup(entry);
                // its rules would be kept while the source lacks the division it starts from (LostChanges)
                if (Of(mod, ArmoryPart.Battlegroups) is ModPreset battlegroups)
                    foreach (JsonNode? own in battlegroups.Rules.Where(each => IsLocked(each) && (string?)each?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] == change.Name).ToList())
                        battlegroups.Rules.Remove(own);
                break;
            case ArmoryChangeKind.NewDivision or ArmoryChangeKind.Division when DivisionChanges.EntryOf(mod, change.Name) is ModDivision entry:
                // one whose game division the source no longer has is taken back whole: there are no values to give back
                if (entry.IsNew || game.FirstOrDefault(each => each.Descriptor == entry.StartsFrom) is not Division start)
                {
                    mod.Divisions.Remove(entry);
                    break;
                }
                entry.LetGoOf(change.Part, start);
                if (entry.ChangesNothing) mod.Divisions.Remove(entry);
                break;
        }
    }

    /// <summary>
    /// A unit's rules deleted: a change to one of the game's units is taken back whole, the unit as the game has it
    /// again; a unit the mod adds is deleted, and taken out of the mod's divisions.
    /// </summary>
    private static void TakeBackUnit(Mod mod, string unit, string? change)
    {
        if (change == Units.UnitChangeRules.EditChange) Units.UnitEdit.RemoveFrom(mod, unit);
        else if (change == Units.UnitChangeRules.DeckNumberChange) mod.UnitDeckNumbers.Remove(unit);
        else Units.ModUnit.RemoveFrom(mod, unit);
    }

    /// <summary>
    /// A weapon's rules deleted: a change to one of the game's weapons is taken back whole, the weapon as the game has
    /// it again; a weapon the mod adds is deleted, with the copies made from it, and the loadouts given it carry their
    /// original again.
    /// </summary>
    private static void TakeBackWeapon(Mod mod, string weapon, string? change)
    {
        if (change == Weapons.WeaponChangeRules.EditChange) mod.WeaponEdits.RemoveAll(edit => edit.Descriptor == weapon);
        else Weapons.ModWeapon.RemoveFrom(mod, weapon);
    }

    /// <summary>
    /// Make Editable: the rules of one change are kept by hand from now on, and the Armory lets go of the change, so
    /// the two cannot both make it. For a new division, every one of its rules is kept, and the Armory lets go of the
    /// whole division; from the Battlegroups preset, only its battlegroup's rules are kept, and the Armory lets go of
    /// its battlegroup only.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's divisions, before the mod's changes.</param>
    /// <param name="rule">One of the change's rules, from an Armory preset.</param>
    /// <param name="gameUnits">The game's units, before the mod's changes, for the copies made from a unit let go of; none when not known.</param>
    /// <param name="armorLevels">How many levels each armour family has, as for <see cref="Update"/>.</param>
    /// <param name="gameWeapons">The game's weapons, before the mod's changes, for what their traits do to those copies.</param>
    /// <param name="gameLoadouts">The game's loadouts, before the mod's changes.</param>
    public static void MakeEditable(Mod mod, IReadOnlyList<Division> game, JsonNode rule, IReadOnlyList<Units.Unit>? gameUnits = null, IReadOnlyDictionary<string, int>? armorLevels = null,
        IReadOnlyList<Weapons.Weapon>? gameWeapons = null, IReadOnlyDictionary<string, Weapons.Loadout>? gameLoadouts = null)
    {
        if (rule[DivisionChangeRules.ArmoryKey] is not JsonObject armory) return;
        // a group heading stands for every rule under it, as when it is deleted: each of their changes is let go of,
        // and the heading is kept by hand with them, so they stay in their group
        if ((string?)rule["Kind"] == "Group")
        {
            foreach (JsonNode under in RulesUnder(mod, rule).Where(IsLocked).ToList()) MakeEditable(mod, game, under, gameUnits, armorLevels, gameWeapons, gameLoadouts);
            armory[DivisionChangeRules.LockedKey] = false;
            return;
        }
        if ((string?)armory[Units.UnitChangeRules.UnitKey] is string unit)
        {
            MakeUnitEditable(mod, unit, gameUnits?.FirstOrDefault(each => each.Descriptor == unit), armorLevels, gameWeapons, gameLoadouts);
            return;
        }
        if ((string?)armory[Weapons.WeaponChangeRules.WeaponKey] is string weapon)
        {
            MakeWeaponEditable(mod, weapon);
            return;
        }
        string division = (string?)armory[DivisionChangeRules.DivisionKey] ?? "";
        string change = (string?)armory[DivisionChangeRules.ChangeKey] ?? "";
        if (division == "" && (MakeTabOrNationEditable(mod, change, game, gameUnits) || MakeSpecialtyOrAbilityEditable(mod, change, (string?)armory[DivisionChangeRules.FileKey] == Units.OnOrder.OrdersFile))) return;
        ArmoryPart part = DivisionChangeRules.PartOf(rule);
        ModDivision? entry = DivisionChanges.EntryOf(mod, division);
        Division? start = game.FirstOrDefault(each => each.Descriptor == entry?.StartsFrom);
        // one whose game division the source no longer has is let go of whole, as its rules can't be made again
        if (entry is { IsNew: false } && start is null)
        {
            foreach (JsonNode? each in RulesOf(mod))
                if (each?[DivisionChangeRules.ArmoryKey] is JsonObject other && (string?)other[DivisionChangeRules.DivisionKey] == division)
                    other[DivisionChangeRules.LockedKey] = false;
            mod.Divisions.Remove(entry);
            return;
        }
        // Steel Division 2's cap on a transport and the unit that brought the transport in go together
        change = DivisionChangeRules.ChangeWith(change, start);
        // a new division let go of whole takes its battlegroup's rules with it: its deck names the division
        bool wholeNewDivision = entry is { IsNew: true } && part != ArmoryPart.Battlegroups;
        foreach (JsonNode? each in RulesOf(mod))
        {
            if (each?[DivisionChangeRules.ArmoryKey] is not JsonObject other) continue;
            if (!wholeNewDivision && DivisionChangeRules.PartOf(each) != part) continue;
            if ((string?)other[DivisionChangeRules.DivisionKey] == division && DivisionChangeRules.ChangeWith((string?)other[DivisionChangeRules.ChangeKey] ?? "", start) == change)
                other[DivisionChangeRules.LockedKey] = false;
        }
        if (entry is null) return;
        if (entry.IsNew && part == ArmoryPart.Battlegroups)
        {
            LetGoOfBattlegroup(entry);
            return;
        }
        if (entry.IsNew)
        {
            mod.Divisions.Remove(entry);
            return;
        }
        // a unit taken out is not among its signature units either: still the Armory's to say once that change is let go of
        IReadOnlyList<string> standouts = entry.Apply(start!).StandoutUnits;
        entry.LetGoOf(change, start!);
        if (change != "Standout" && !entry.Apply(start!).StandoutUnits.SequenceEqual(standouts)) entry.StandoutUnits = [.. standouts];
        if (entry.ChangesNothing) mod.Divisions.Remove(entry);
    }

    /// <summary>
    /// A nation the mod adds, a tab it changes, or its order of the tabs, let go of by the change its rules are for; false for
    /// any other change. A tab goes whole: its name and tooltip, and its cost rows.
    /// </summary>
    private static bool LetGoOfTabOrNation(Mod mod, string change)
    {
        string name = change[(change.IndexOf(':') + 1)..];
        if (change == "Order") mod.TabOrder = null;
        else if (change.StartsWith("Tab:", StringComparison.Ordinal) || change.StartsWith("TabRow:", StringComparison.Ordinal)) mod.Tabs.RemoveAll(each => each.Factory == name);
        else if (change.StartsWith(NationChangeRules.ChangePrefix, StringComparison.Ordinal)) mod.Nations.RemoveAll(each => each.Code == name);
        else return false;
        return true;
    }

    /// <summary>
    /// A nation the mod adds, a tab it changes, or its order of the tabs, made editable; false for any other change. A tab's
    /// rules go together, and the tabs the game does not show go with the order that lists them: the Armory would write
    /// another order for those it still had.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="change">The change, such as "Tab:Support".</param>
    /// <param name="game">The game's divisions, before the mod's changes.</param>
    /// <param name="gameUnits">The game's units, before the mod's changes; none when not known.</param>
    private static bool MakeTabOrNationEditable(Mod mod, string change, IReadOnlyList<Division> game, IReadOnlyList<Units.Unit>? gameUnits)
    {
        string tab = change.StartsWith("Tab:", StringComparison.Ordinal) || change.StartsWith("TabRow:", StringComparison.Ordinal) ? change[(change.IndexOf(':') + 1)..] : "";
        bool withOrder = change == "Order" || TabChangeRules.SpareTabs.Contains(tab);
        List<string> tabs = withOrder ? [.. mod.Tabs.Select(each => each.Factory).Where(TabChangeRules.SpareTabs.Contains)] : tab == "" ? [] : [tab];
        HashSet<string> together = [change, .. tabs.SelectMany(name => new[] { "Tab:" + name, "TabRow:" + name })];
        if (withOrder) together.Add("Order");
        // the mod's new divisions have their rows in the costs they are made with, which no rule kept by hand adds to: from now on they are their own
        if (tabs.Count > 0 && mod.Divisions.Any(each => each.IsNew))
        {
            Dictionary<string, string> tabOf = TabsOf(mod, gameUnits ?? [], null);
            foreach (ModDivision own in mod.Divisions.Where(each => each.IsNew))
                foreach (ModTab each in mod.Tabs.Where(each => tabs.Contains(each.Factory) && own.Costs?.ContainsKey(each.Factory) != true))
                    if (each.SlotsOf(own.Descriptor) is { Count: > 0 } slots
                        && (own.IsGenerated || (game.FirstOrDefault(start => start.Descriptor == own.StartsFrom) is Division start ? own.Apply(start).Units : own.Added).Any(unit => tabOf.GetValueOrDefault(unit.Unit) == each.Factory)))
                        (own.Costs ??= [])[each.Factory] = [.. slots];
        }
        if (!LetGoOfTabOrNation(mod, change)) return false;
        foreach (string name in tabs) LetGoOfTabOrNation(mod, "Tab:" + name);
        if (withOrder) LetGoOfTabOrNation(mod, "Order");
        foreach (JsonNode? each in RulesOf(mod))
            if (each?[DivisionChangeRules.ArmoryKey] is JsonObject other && other[DivisionChangeRules.DivisionKey] is null && together.Contains((string?)other[DivisionChangeRules.ChangeKey] ?? ""))
                other[DivisionChangeRules.LockedKey] = false;
        return true;
    }

    /// <summary>
    /// A specialty taken out of the mod and off its units, an ability taken out of it and off its specialties and weapon
    /// traits, or a weapon trait taken out of it and off its weapons, by the change its rules are for; nothing for any other
    /// change.
    /// </summary>
    private static void LetGoOfSpecialtyOrAbility(Mod mod, string change, IReadOnlyList<Units.Unit>? gameUnits = null, IReadOnlyList<Weapons.Weapon>? gameWeapons = null)
    {
        string name = change[(change.IndexOf(':') + 1)..];
        if (change.StartsWith(Units.SpecialtyChangeRules.ChangePrefix, StringComparison.Ordinal))
            Units.ModSpecialty.TakeBack(mod, name, (gameUnits ?? []).GroupBy(unit => unit.Descriptor).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal));
        else if (change.StartsWith(Units.AbilityChangeRules.ChangePrefix, StringComparison.Ordinal))
        {
            mod.Abilities.RemoveAll(each => each.Name == name);
            foreach (Units.ModSpecialty specialty in mod.Specialties) specialty.Abilities.Remove(Units.AbilityChangeRules.Prefix + name);
            foreach (Weapons.ModWeaponTrait trait in mod.WeaponTraits) trait.LetGoOfAbility(name);
        }
        // the panel with room for four goes with the weapons that need it
        else if (change.StartsWith(Weapons.WeaponTraitChangeRules.ChangePrefix, StringComparison.Ordinal) && change != Weapons.WeaponTraitChangeRules.RoomChange)
            Weapons.ModWeaponTrait.TakeBack(mod, name, gameWeapons ?? []);
    }

    /// <summary>
    /// The specialties and abilities kept by hand whose rules are all deleted since, by their change: nothing makes them any
    /// more, so the units must not be given them. <see cref="Update"/> lets go of them.
    /// </summary>
    public static IEnumerable<string> KeptWithoutRules(Mod mod)
    {
        List<string> kept = [.. mod.Specialties.Where(each => each.KeptByHand).Select(each => Units.SpecialtyChangeRules.ChangePrefix + each.Name),
            .. mod.Abilities.Where(each => each.KeptByHand).Select(each => Units.AbilityChangeRules.ChangePrefix + each.Name),
            .. mod.WeaponTraits.Where(each => each.KeptByHand).Select(each => Weapons.WeaponTraitChangeRules.ChangePrefix + each.Name)];
        if (kept.Count == 0) return [];
        HashSet<string> written = [.. RulesOf(mod).Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey]).OfType<string>()];
        return kept.Where(change => !written.Contains(change));
    }

    /// <summary>
    /// A specialty, an ability or a weapon trait of the mod's made editable; false for any other change. Its rules are kept by hand from now
    /// on; what it does to the units that have it stays in their rules, so the export writes the same as before
    /// (<see cref="Units.ModSpecialty.KeptByHand"/>). The numbers changed in one of the game's abilities are let go of: nothing else is made with them.
    /// </summary>
    /// <param name="orderLists">Whether it is the copies of the units' lists of orders that are made editable: they are the units' rather than the ability's, and go by themselves.</param>
    private static bool MakeSpecialtyOrAbilityEditable(Mod mod, string change, bool orderLists)
    {
        string name = change[(change.IndexOf(':') + 1)..];
        bool isAbility = change.StartsWith(Units.AbilityChangeRules.ChangePrefix, StringComparison.Ordinal);
        bool isTrait = change.StartsWith(Weapons.WeaponTraitChangeRules.ChangePrefix, StringComparison.Ordinal);
        bool isEffects = change.StartsWith(Units.AbilityChangeRules.EffectsPrefix, StringComparison.Ordinal);
        if (!isAbility && !isTrait && !isEffects && !change.StartsWith(Units.SpecialtyChangeRules.ChangePrefix, StringComparison.Ordinal)) return false;
        foreach (JsonNode? each in RulesOf(mod))
            if (each?[DivisionChangeRules.ArmoryKey] is JsonObject other && (string?)other[DivisionChangeRules.ChangeKey] == change
                && (string?)other[DivisionChangeRules.FileKey] == Units.OnOrder.OrdersFile == orderLists)
                other[DivisionChangeRules.LockedKey] = false;
        if (orderLists) return true;
        if (isEffects) mod.EffectEdits.RemoveAll(edit => edit.Pack == name);
        else if (isAbility) foreach (Units.ModAbility ability in mod.Abilities.Where(each => each.Name == name)) ability.KeptByHand = true;
        else if (isTrait) foreach (Weapons.ModWeaponTrait trait in mod.WeaponTraits.Where(each => each.Name == name)) trait.KeptByHand = true;
        else foreach (Units.ModSpecialty specialty in mod.Specialties.Where(each => each.Name == name)) specialty.KeptByHand = true;
        return true;
    }

    /// <summary>The rules under a group heading of one of the mod's Armory presets, up to the next heading or the group's end.</summary>
    private static List<JsonNode> RulesUnder(Mod mod, JsonNode heading)
    {
        foreach (ModPreset preset in AllOf(mod))
        {
            int at = preset.Rules.IndexOf(heading);
            if (at < 0) continue;
            var under = new List<JsonNode>();
            foreach (JsonNode? rule in preset.Rules.Skip(at + 1))
            {
                if (rule is null) continue;
                if ((string?)rule["Kind"] == "Group" || JsonValues.IsTruthy(rule["OutOfGroup"])) break;
                under.Add(rule);
            }
            return under;
        }
        return [];
    }

    /// <summary>
    /// A unit the mod adds, or its change to one of the game's, made editable: every one of its rules is kept by hand
    /// from now on, and the Armory lets go of the unit. The rules still make it, so the divisions that use it keep it.
    /// </summary>
    private static void MakeUnitEditable(Mod mod, string unit, Units.Unit? gameUnit, IReadOnlyDictionary<string, int>? armorLevels,
        IReadOnlyList<Weapons.Weapon>? gameWeapons, IReadOnlyDictionary<string, Weapons.Loadout>? gameLoadouts)
    {
        if (Units.UnitEdit.Of(mod, unit) is Units.UnitEdit edit)
            KeepInCopies(mod, Units.UnitChangeRules.WithoutUnwritten(edit, mod.Game), gameUnit, new Units.UnitEffects(mod, gameUnit is null ? [] : [gameUnit], gameWeapons, gameLoadouts, armorLevels));
        foreach (JsonNode? each in RulesOf(mod))
            if (each?[DivisionChangeRules.ArmoryKey] is JsonObject other && (string?)other[Units.UnitChangeRules.UnitKey] == unit)
                other[DivisionChangeRules.LockedKey] = false;
        mod.Units.RemoveAll(each => each.Descriptor == unit);
        mod.UnitEdits.RemoveAll(each => each.Descriptor == unit);
        mod.UnitDeckNumbers.Remove(unit);
    }

    /// <summary>
    /// The units made from a game unit whose change the Armory lets go of: they are copies of it as the change leaves it, and
    /// its rules kept by hand run after the copies are made. So they take the change's values and weapons as their own.
    /// </summary>
    private static void KeepInCopies(Mod mod, Units.UnitEdit edit, Units.Unit? gameUnit, Units.UnitEffects effects)
    {
        // the copy as the export makes it, of the game's unit with the change given
        Units.Unit Made(Units.ModUnit copy, Units.Unit from, Units.UnitEdit change) => effects.CopyMade(copy, from, change);
        foreach (Units.ModUnit copy in mod.Units.Where(each => each.MadeFrom == edit.Descriptor))
        {
            Units.Unit? before = gameUnit is null ? null : Made(copy, gameUnit, edit);
            copy.TakeWhereKept(edit);
            // the model's key stays in the change's rules
            if (edit.OwnModel is not null && copy.OwnModel?.Key == edit.OwnModel.Key) copy.GiveModelOwnKey(copy.Descriptor);
            if (copy.LoadoutChanges.Count == 0 && edit.LoadoutChanges.Count > 0)
            {
                (copy.LoadoutFrom, copy.LoadoutWas, copy.LoadoutChanges) = (edit.LoadoutFrom, edit.LoadoutWas, [.. edit.LoadoutChanges]);
                Weapons.ModWeapon.FollowOwnLoadout(mod, Weapons.LoadoutRules.OwnLoadoutName(edit.Descriptor, edit.NamePrefix), Weapons.LoadoutRules.OwnLoadoutName(copy.Descriptor, copy.NamePrefix));
            }
            if (before is null) continue;
            // what the mod's own specialties add to a value the change gives stays in it
            Units.Unit after = Made(copy, gameUnit!, new Units.UnitEdit { Descriptor = edit.Descriptor });
            foreach (Units.EditableStat stat in Units.EditableStat.All)
                if (stat.Read(before) is double was && stat.Read(after) != was) copy.Give(stat.Field, was);
        }
    }

    /// <summary>
    /// A weapon the mod adds, or its change to one of the game's, made editable: every one of its rules is kept by hand
    /// from now on, and the Armory lets go of the weapon. The rules still make it, so the loadouts given it keep it. They run
    /// after the Armory's, so the copies made from it take its values as their own, and one the mod adds is no longer what
    /// they are made from.
    /// </summary>
    private static void MakeWeaponEditable(Mod mod, string weapon)
    {
        Weapons.ModWeapon? added = mod.Weapons.FirstOrDefault(each => each.Descriptor == weapon);
        Weapons.WeaponValues? values = added is not null ? added : Weapons.WeaponEdit.Of(mod, weapon);
        // a unit given one of the copies in the place of this weapon names the copy from now on
        if (added is not null && mod.Weapons.Any(each => each.MadeFrom == weapon))
            foreach ((string unit, Units.UnitValues of) in mod.UnitEdits.Select(edit => (edit.Descriptor, (Units.UnitValues)edit)).Concat(mod.Units.Select(unit => (unit.Descriptor, (Units.UnitValues)unit))))
                if (of.LoadoutChanges.Any(change => change.Ammunition == weapon))
                    of.LoadoutChanges = [.. Weapons.LoadoutRules.WithCopies(of.LoadoutChanges, [.. mod.Weapons.Where(each => each.MadeFrom == weapon)], Weapons.LoadoutRules.OwnLoadoutName(unit, of.NamePrefix), mod.Game)];
        if (values is not null)
            foreach (Weapons.ModWeapon copy in mod.Weapons.Where(each => each.MadeFrom == weapon))
            {
                copy.TakeWhereKept(values);
                if (added is not null) copy.MadeFrom = added.MadeFrom;
            }
        foreach (JsonNode? each in RulesOf(mod))
            if (each?[DivisionChangeRules.ArmoryKey] is JsonObject other && (string?)other[Weapons.WeaponChangeRules.WeaponKey] == weapon)
            {
                other[DivisionChangeRules.LockedKey] = false;
                if (added is not null && (string?)each["Kind"] == "Clone") other[Weapons.WeaponChangeRules.MadeWeaponKey] = added.ToJson();
            }
        mod.Weapons.RemoveAll(each => each.Descriptor == weapon);
        mod.WeaponEdits.RemoveAll(each => each.Descriptor == weapon);
    }

    /// <summary>A new division's battlegroup let go of: the division keeps everything else, its battlegroup empty again, as it started.</summary>
    private static void LetGoOfBattlegroup(ModDivision entry)
    {
        entry.BattlegroupCards = null;
        entry.BattlegroupName = "";
        // a generated battlegroup's settings too, or the Armory makes its rules again at once
        entry.BattlegroupGeneration = null;
    }
}
