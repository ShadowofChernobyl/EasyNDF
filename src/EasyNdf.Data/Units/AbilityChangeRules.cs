using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Units;

/// <summary>
/// The Armory's rules for the abilities a mod adds (<see cref="Mod.Abilities"/>): each a TCapaciteDescriptor added to
/// CapaciteList.ndf, its effects on targets and on the unit itself as TEffectsPackDescriptors added to
/// EffetsSurUnite.ndf, and the conditions it needs that the game has none of added to ConditionsDescriptor.ndf. And for the
/// numbers it changes in the effects of the game's own (<see cref="Mod.EffectEdits"/>), which are in EffetsSurUnite.ndf.
/// </summary>
public static class AbilityChangeRules
{
    /// <summary>The files the rules add to.</summary>
    public const string AbilitiesFile = "CapaciteList.ndf", EffectsFile = "EffetsSurUnite.ndf", ConditionsFile = "ConditionsDescriptor.ndf";

    /// <summary>What a mod ability's name starts with, so it never meets a game one: "EZ_minefield_fear".</summary>
    public const string Prefix = "EZ_";

    /// <summary>The Armory change of an ability's rules: "Ability:minefield_fear".</summary>
    public const string ChangePrefix = "Ability:";

    /// <summary>The Armory change of the rule for the numbers changed in one of the game's packs of effects: "Effects:UnitEffect_resolute".</summary>
    public const string EffectsPrefix = "Effects:";

    /// <summary>Takes the mod's own abilities it no longer has off its specialties and weapon traits: nothing would make what those name.</summary>
    public static void LetGoOfMissing(Mod mod)
    {
        HashSet<string> has = [.. mod.Abilities.Select(ability => ability.Name)];
        bool Gone(string name) => name.StartsWith(Prefix, StringComparison.Ordinal) && !has.Contains(name[Prefix.Length..]);
        foreach (ModSpecialty specialty in mod.Specialties) specialty.Abilities.RemoveAll(Gone);
        foreach (Weapons.ModWeaponTrait trait in mod.WeaponTraits)
        {
            trait.UnitAbilities.RemoveAll(Gone);
            trait.Impact.RemoveAll(impact => !has.Contains(impact.Ability));
        }
    }

    /// <summary>Whether a rule is one of an ability's, the mod's own or one of the game's.</summary>
    public static bool IsAbilityRule(JsonNode? rule) =>
        (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] is string change
        && (change.StartsWith(ChangePrefix, StringComparison.Ordinal) || change.StartsWith(EffectsPrefix, StringComparison.Ordinal));

    /// <summary>The colours an ability's range circle can be drawn in.</summary>
    public static IReadOnlyDictionary<string, string> CircleColors { get; } = new Dictionary<string, string>
    {
        ["Yellow"] = "RGBA[255,214,0,255]", ["White"] = "RGBA[255,255,255,255]", ["Red"] = "RGBA[235,64,52,255]",
        ["Green"] = "RGBA[90,200,90,255]", ["Blue"] = "RGBA[70,140,255,255]",
    };

    /// <summary>The rules for the abilities a mod adds and the numbers it changes in the game's; none for another game than WARNO, or a mod that does neither.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="groupName">The heading the rules go under ("Abilities").</param>
    /// <param name="ruleName">A rule's name, from what it does and the ability's name: ("Ability", "Minefield Fear").</param>
    /// <param name="gameUnits">The units before the mod's changes, for where the buttons of abilities on order go; none only keeps them apart.</param>
    /// <param name="effects">What the mod does to its units, for the abilities on order their weapons' traits bring.</param>
    public static JsonArray For(Mod mod, string groupName, Func<string, string, string> ruleName, IReadOnlyList<Unit>? gameUnits = null, UnitEffects? effects = null)
    {
        var rules = new JsonArray();
        if (mod.Game != GameTitle.Warno) return rules;
        IReadOnlyDictionary<string, int> spots = OnOrder.SpotsOf(mod, gameUnits ?? [], effects);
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
        if (OnOrder.ListsWithoutOrder(mod, gameUnits ?? [], effects) is { Count: > 0 } without)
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
        foreach (IGrouping<string, EffectEdit> pack in mod.EffectEdits.GroupBy(edit => edit.Pack)) rules.Add(EffectsRule(pack.Key, [.. pack], ruleName));
        if (rules.Count == 0) return rules;
        rules.Insert(0, new JsonObject
        {
            ["Name"] = groupName, ["Kind"] = "Group", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(), ["Actions"] = new JsonArray(),
            ["Params"] = new JsonObject(), [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionChangeRules.ShowsKey] = "Group" },
        });
        return rules;
    }

    /// <summary>The rule that writes the numbers a mod changes in one of the game's packs of effects, named after the ability they were changed in.</summary>
    private static JsonObject EffectsRule(string pack, IReadOnlyList<EffectEdit> edits, Func<string, string, string> ruleName) => new()
    {
        ["Name"] = ruleName("Changed", SpecialtyAbilities.Of(edits[0].Ability)?.Title ?? edits[0].Ability), ["Kind"] = "Edit",
        ["Conditions"] = new JsonArray(DivisionChangeRules.Condition(Conditions.DescriptorTitle, pack)),
        ["Actions"] = new JsonArray([.. edits.OrderBy(edit => edit.Place).Select(edit => DivisionChangeRules.Action(
            string.Join(ActionApplier.PathSeparator, "EffectsDescriptors", "Index" + edit.Place.ToString(CultureInfo.InvariantCulture), edit.Field),
            "Set To [int, float, string, boolean]", AbilityEffects.AmountText(edit.Field, edit.Amount)))]),
        ["Enabled"] = true, ["LogicGate"] = "All", ["Params"] = new JsonObject(),
        [DivisionChangeRules.ArmoryKey] = new JsonObject
        {
            [DivisionChangeRules.FileKey] = EffectsFile, [DivisionChangeRules.ShowsKey] = "Edit", [DivisionChangeRules.ChangeKey] = EffectsPrefix + pack, [DivisionChangeRules.LockedKey] = true,
        },
    };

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

    /// <summary>
    /// An ability as a weapon leaves it where it hits (<see cref="Weapons.TraitZone"/>): on its own, on the units around only, and
    /// without what goes by the unit that has it.
    /// </summary>
    /// <param name="condition">The condition that ends it early; null for none.</param>
    internal static string FromHit(ModAbility ability, string name, string? condition)
    {
        ModAbility left = ability.Copy();
        (left.Starts, left.Circle, left.FromTransport, left.UnitsItCarries, left.ItselfToo) = ("Auto", "Never", false, false, false);
        return Descriptor(left, name, PackName(ability, "Target"), null, condition is null ? [] : [condition]);
    }

    /// <summary>An ability a unit has on itself alone, which gives it an effects pack after some seconds.</summary>
    internal static string OnItself(string name, string pack, double seconds) =>
        Descriptor(new ModAbility { RangeGru = 0, OnlySeen = false, InTransports = false, Circle = "Never", Delay = seconds }, name, pack, null, []);

    /// <summary>A locked rule that adds a declaration to a file.</summary>
    internal static JsonObject AddRule(string name, string change, string file, string declaration) => new()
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
