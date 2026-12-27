using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Units;

/// <summary>
/// The Armory's rules for the abilities a mod adds (<see cref="Mod.Abilities"/>): each a TCapaciteDescriptor added to
/// CapaciteList.ndf, its effects on targets and on the unit itself as TEffectsPackDescriptors added to
/// EffetsSurUnite.ndf, and the conditions it needs that the game has none of added to ConditionsDescriptor.ndf.
/// </summary>
public static class AbilityChangeRules
{
    /// <summary>The files the rules add to.</summary>
    public const string AbilitiesFile = "CapaciteList.ndf", EffectsFile = "EffetsSurUnite.ndf", ConditionsFile = "ConditionsDescriptor.ndf";

    /// <summary>What a mod ability's name starts with, so it never meets a game one: "EZ_minefield_fear".</summary>
    public const string Prefix = "EZ_";

    /// <summary>The Armory change of an ability's rules: "Ability:minefield_fear".</summary>
    public const string ChangePrefix = "Ability:";

    /// <summary>Whether a rule is one of an ability's.</summary>
    public static bool IsAbilityRule(JsonNode? rule) =>
        ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey])?.StartsWith(ChangePrefix, StringComparison.Ordinal) == true;

    /// <summary>The colours an ability's range circle can be drawn in.</summary>
    public static IReadOnlyDictionary<string, string> CircleColors { get; } = new Dictionary<string, string>
    {
        ["Yellow"] = "RGBA[255,214,0,255]", ["White"] = "RGBA[255,255,255,255]", ["Red"] = "RGBA[235,64,52,255]",
        ["Green"] = "RGBA[90,200,90,255]", ["Blue"] = "RGBA[70,140,255,255]",
    };

    /// <summary>The rules for the abilities a mod adds; none for another game than WARNO, or a mod that adds none.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="groupName">The heading the rules go under ("Abilities").</param>
    /// <param name="ruleName">A rule's name, from what it does and the ability's name: ("Ability", "Minefield Fear").</param>
    /// <param name="gameUnits">The units before the mod's changes, for where the buttons of abilities on order go; none only keeps them apart.</param>
    public static JsonArray For(Mod mod, string groupName, Func<string, string, string> ruleName, IReadOnlyList<Unit>? gameUnits = null)
    {
        var rules = new JsonArray();
        if (mod.Game != GameTitle.Warno) return rules;
        IReadOnlyDictionary<string, int> spots = OnOrder.SpotsOf(mod, gameUnits ?? []);
        string? onOrder = null;
        foreach (ModAbility ability in mod.Abilities.Where(ability => ModSpecialty.IsName(ability.Name) && !ability.KeptByHand))
        {
            string change = ChangePrefix + ability.Name;
            string title = ability.Title.Trim() == "" ? ability.Name : ability.Title.Trim();
            string? target = ability.TargetEffects.Count > 0 ? PackName(ability, "Target") : null;
            string? self = ability.SelfEffects.Count > 0 ? PackName(ability, "Self") : null;
            if (target is not null) rules.Add(AddRule(ruleName("Effects", title), change, EffectsFile, Pack(target, ability.TargetEffects)));
            if (self is not null) rules.Add(AddRule(ruleName("SelfEffects", title), change, EffectsFile, Pack(self, ability.SelfEffects)));
            List<string> conditions = [];
            for (int index = 0; index < ability.Conditions.Count; index++)
            {
                (string name, string? declared) = Condition(ability, ability.Conditions[index], index);
                conditions.Add(name);
                if (declared is not null) rules.Add(AddRule(ruleName("Condition", title), change, ConditionsFile, declared));
            }
            // WARNO takes effects on targets or on the unit itself in an ability, never both: both are two abilities
            string text = ability.SelfAbilityName is string second
                ? Descriptor(ability, ability.AbilityName, target, null, conditions) + "\n\n" + Descriptor(ability, second, null, self, conditions)
                : Descriptor(ability, ability.AbilityName, target, self, conditions);
            JsonObject rule = AddRule(ruleName("Ability", title), change, AbilitiesFile, text);
            if (OnOrder.Is(ability))
            {
                onOrder ??= change;
                string label = DivisionChangeRules.TextToken(change, "button"), tip = DivisionChangeRules.TextToken(change, "buttonTip");
                bool hasTip = ability.ButtonTip.Trim() != "";
                var armory = (JsonObject)rule[DivisionChangeRules.ArmoryKey]!;
                armory[OnOrder.ButtonKey] = OnOrder.Button(ability, spots[ability.Name], label, hasTip ? tip : null);
                // in capitals, as the panel's other buttons
                var texts = new JsonObject { [label] = ability.ButtonLabel.ToUpperInvariant() };
                if (hasTip) texts[tip] = ability.ButtonTip.Trim();
                armory[DivisionChangeRules.TextsKey] = texts;
            }
            rules.Add(rule);
        }
        // the copies of the units' lists of orders go with the units' rules, for an ability kept by hand too; those made
        // editable are there already
        if (OnOrder.ListsWithoutOrder(mod, gameUnits ?? []) is { Count: > 0 } without)
        {
            HashSet<string> byHand = [.. ArmoryPresets.RulesOf(mod).Where(rule => !ArmoryPresets.IsLocked(rule) && (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == OnOrder.OrdersFile)
                .Select(rule => (string?)rule!["Params"]?["NewName"]).OfType<string>()];
            string end = OnOrder.OwnListEnd(mod);
            List<string> lists = [.. without.Values.Distinct(StringComparer.Ordinal).Where(list => !byHand.Contains(list + end))];
            if (lists.Count > 0)
                foreach (JsonObject orders in OnOrder.OrderListRules(ruleName("Orders", ""), ChangePrefix + mod.Abilities.First(OnOrder.Is).Name, lists, end)) rules.Add(orders);
        }
        if (onOrder is not null)
            foreach (JsonObject shared in OnOrder.SharedRules(what => ruleName(what, ""), onOrder)) rules.Add(shared);
        if (rules.Count == 0) return rules;
        rules.Insert(0, new JsonObject
        {
            ["Name"] = groupName, ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
            ["Params"] = new JsonObject(), [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionChangeRules.ShowsKey] = "Group" },
        });
        return rules;
    }

    /// <summary>The effects pack of an ability's: "UnitEffect_EZ_minefield_fear_Target".</summary>
    public static string PackName(ModAbility ability, string part) => "UnitEffect_" + Prefix + ability.Name + "_" + part;

    /// <summary>An effects pack, as the game declares one.</summary>
    private static string Pack(string name, IEnumerable<AbilityEffect> effects) =>
        "export " + name + " is TEffectsPackDescriptor\n(\n    DescriptorId = " + StableGuid.From(name) + "\n    NameForDebug = '" + name["UnitEffect_".Length..]
        + "'\n    EffectsDescriptors = [\n" + string.Concat(effects.Select(effect => "        " + AbilityEffects.Text(effect) + ",\n")) + "    ]\n)";

    /// <summary>
    /// A condition as the ability names it, and its declaration when the game has none of it: the game's own for
    /// moving and not moving, one of the ability's own for the rest.
    /// </summary>
    private static (string Name, string? Declared) Condition(ModAbility ability, AbilityCondition condition, int index)
    {
        string own = "Condition" + Prefix + ability.Name + "_" + index.ToString(CultureInfo.InvariantCulture);
        string Guid(string name) => StableGuid.From(name);
        switch (condition.Kind)
        {
            case AbilityCondition.Moving: return ("ConditionInMovement", null);
            case AbilityCondition.NotMoving: return ("ConditionNotInMovement", null);
            case AbilityCondition.AfterFiring:
                return (own, own + " is TConditionTimeAfterShot\n(\n    DescriptorId = " + Guid(own) + "\n    Duration = "
                    + Math.Max(AbilityCondition.LeastSeconds, condition.Seconds ?? 0).ToString("0.###", CultureInfo.InvariantCulture) + "\n)");
            default:
                string raised = own + "_Raised";
                string tag = own + "_Raised is TConditionTagRaisedInUnit\n(\n    DescriptorId = " + Guid(raised) + "\n    Tag = \"" + condition.Tag + "\"\n)";
                if (condition.Kind == AbilityCondition.HasTag) return (raised, tag);
                return (own, tag + "\n\n" + own + " is TConditionNot\n(\n    ConditionToInverse = " + raised + "\n    DescriptorId = " + Guid(own) + "\n)");
        }
    }

    /// <summary>The ability, as the game declares one, under a name of its own ("EZ_minefield_fear").</summary>
    private static string Descriptor(ModAbility ability, string abilityName, string? target, string? self, IReadOnlyList<string> conditions)
    {
        string name = "Capacite_" + abilityName;
        string Flag(bool on) => on ? "True" : "False";
        string Tags(string? tag) => tag is null ? "[\n    ]" : "[\n        \"" + tag + "\",\n    ]";
        // range 0 reaches only the unit itself, which is never its own enemy: as the game's own range 0 abilities, the player's units
        string teams = ability.RangeGru <= 0 ? "joueur" : ability.Affects switch
        {
            ModAbility.Allied => "allie", ModAbility.Own => "joueur", ModAbility.AnySide => "tout", _ => "ennemi",
        };
        string zone = ability.Zone switch
        {
            "Any" => "tout", "Allied" => "allie", "Own" => "joueur", "Enemy" => "ennemi", "Neutral" => "neutre", _ => "vide",
        };
        string stacking = ability.Stacking switch { "EachUnit" => "other_caster", "Always" => "always", _ => "never" };
        string feedback = ability.Circle switch
        {
            "Never" => "~/CapaciteFeedbackActivationMask_never",
            "SelectedAlone" => "~/CapaciteFeedbackActivationMask_soloselected | ~/CapaciteFeedbackActivationMask_anyalliance",
            _ => "~/CapaciteFeedbackActivationMask_selected | ~/CapaciteFeedbackActivationMask_anyalliance",
        };
        // one circle for the two
        bool circle = ability.Circle != "Never" && ability.RangeGru > 0 && abilityName == ability.AbilityName;
        string color = circle ? CircleColors.GetValueOrDefault(ability.CircleColor, CircleColors["Yellow"]) : "RGBA[0,0,0,0]";
        var text = new System.Text.StringBuilder();
        text.Append("export ").Append(name).Append(" is TCapaciteDescriptor\n(\n");
        void Line(string field, string value) => text.Append("    ").Append(field).Append(" = ").Append(value).Append('\n');
        Line("DescriptorId", StableGuid.From(name));
        Line("Name", "\"" + abilityName + "\"");
        Line("StackPolicy", "~/CapacityStackPolicy_" + stacking);
        Line("Trigger", OnOrder.Is(ability) ? "~/CapacityTriggerType_order_target_only_once" : "~/CapacityTriggerType_automatic");
        Line("TargetTeamFilter", "~/CapaciteTargetFilter_" + teams);
        Line("InfluenceMapAlliance", "~/AllianceRelation/" + zone);
        Line("RangeGRU", Math.Max(0, ability.RangeGru).ToString(CultureInfo.InvariantCulture));
        Line("CastTime", Math.Max(0, ability.Delay).ToString("0.00", CultureInfo.InvariantCulture));
        Line("CheckVisibility", Flag(ability.OnlySeen));
        Line("CanBeCastFromTransport", Flag(ability.FromTransport));
        Line("TargetEffect", target is null ? "nil" : "~/" + target);
        if (self is not null) Line("SelfEffect", "~/" + self);
        Line("CapacityDuration", (ability.Lasts is double lasts && lasts > 0 ? lasts : -1).ToString("0.00", CultureInfo.InvariantCulture));
        Line("TargetInBuilding", Flag(ability.InBuildings));
        Line("TargetInTransport", Flag(ability.InTransports));
        Line("TargetInSelf", Flag(ability.UnitsItCarries));
        // range 0: only the unit itself
        Line("TargetMySelf", Flag(ability.ItselfToo || ability.RangeGru <= 0));
        Line("FeedbackActivationMask", feedback);
        Line("DisplayRangeColor", color);
        Line("DisplayRangeThickness", circle ? "0.80" : "0.00");
        Line("AllowedTargetTags", Tags(ability.OnlyTag));
        Line("ForbiddenTargetTags", Tags(ability.NeverTag));
        if (conditions.Count > 0) Line("Conditions", "[\n" + string.Concat(conditions.Select(condition => "        ~/" + condition + ",\n")) + "    ]");
        text.Append(')');
        return text.ToString();
    }

    /// <summary>A locked rule that adds a declaration to a file.</summary>
    private static JsonObject AddRule(string name, string change, string file, string declaration) => new()
    {
        ["Name"] = name, ["Kind"] = "Add",
        ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
        ["Enabled"] = true, ["LogicGate"] = "All",
        ["Params"] = new JsonObject { ["Text"] = declaration, ["Name"] = "" },
        [DivisionChangeRules.ArmoryKey] = new JsonObject
        {
            [DivisionChangeRules.FileKey] = file, [DivisionChangeRules.ShowsKey] = "Add", [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true,
        },
    };
}
