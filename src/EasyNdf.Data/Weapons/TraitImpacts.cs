using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// What the traits of a weapon leave where it hits (<see cref="ModWeaponTrait.Impact"/>): a zone that shows nothing, from
/// which abilities of the mod's own work on the units near it for some seconds. The round lights a fire of half a second,
/// which shows nothing and burns once; that burn leaves a unit, which shows nothing either and has the abilities, and one more
/// that ends it. So the round's own fire gives way, and there is a zone for each shot.
/// </summary>
/// <param name="Name">What its parts in the files are named by: "EZ_hit_overcharged".</param>
/// <param name="Abilities">The abilities, each with how long it works.</param>
/// <param name="Trait">The first of the traits that leave it, by code name.</param>
public sealed record TraitZone(string Name, IReadOnlyList<(ModAbility Ability, double Seconds)> Abilities, string Trait)
{
    /// <summary>The files a zone is written in, besides those of the abilities.</summary>
    public const string FiresFile = "FireDescriptor.ndf";

    /// <summary>The ammunition of the game's a fire burns with, which the zone's is a copy of.</summary>
    public const string BurnMadeFrom = "Ammo_Degats_incendie";

    /// <summary>The fire a round with the zone lights, as its ammunition names it.</summary>
    public string Fire => "~/Descriptor_Fire_" + Name;

    /// <summary>The ammunition its fire burns with.</summary>
    public string Burn => "Ammo_" + Name + "_burn";

    /// <summary>The zone some traits leave together; null when none of them leaves one. An ability on order, or one that reaches no other unit, does nothing there.</summary>
    /// <param name="mod">The mod, for its abilities.</param>
    /// <param name="traits">The traits whose effect the weapon has.</param>
    public static TraitZone? Of(Mod mod, IEnumerable<ModWeaponTrait> traits)
    {
        var names = new List<string>();
        var all = new List<(ModAbility Ability, double Seconds)>();
        foreach (ModWeaponTrait trait in traits.Where(trait => trait.Impact.Count > 0))
        {
            List<(ModAbility, double)> its = [.. trait.Impact.Select(impact => (mod.Abilities.FirstOrDefault(ability => ability.Name == impact.Ability), impact.Seconds))
                .Where(each => each.Item1 is ModAbility ability && CanBeLeft(ability)).Select(each => (each.Item1!, each.Seconds))];
            if (its.Count == 0) continue;
            names.Add(trait.Name);
            foreach ((ModAbility ability, double seconds) in its)
            {
                // the same ability from two traits lasts as long as the longer
                int at = all.FindIndex(each => each.Ability == ability);
                if (at < 0) all.Add((ability, seconds));
                else if (all[at].Seconds < seconds) all[at] = (ability, seconds);
            }
        }
        return all.Count == 0 ? null : new TraitZone("EZ_hit_" + string.Join("__", names.Select(CleanName)), all, names[0]);
    }

    /// <summary>Whether an ability can work from where a weapon hits: it does something to the units around, on its own.</summary>
    public static bool CanBeLeft(ModAbility ability) => ability.TargetEffects.Count > 0 && ability.RangeGru > 0;

    /// <summary>A trait's code name as part of another name: "F&amp;F" is "F_F".</summary>
    internal static string CleanName(string name) => string.Concat(name.Select(letter => char.IsAsciiLetterOrDigit(letter) ? letter : '_'));

    /// <summary>The rules that add the zone to the game's files.</summary>
    /// <param name="ruleName">What the rules are called.</param>
    /// <param name="change">The Armory change they belong to.</param>
    public IEnumerable<JsonObject> Rules(string ruleName, string change)
    {
        double longest = Abilities.Max(each => each.Seconds);
        var skills = new List<string>();
        var abilities = new List<string>();
        var effects = new List<string>();
        var conditions = new List<string>();
        for (int index = 0; index < Abilities.Count; index++)
        {
            (ModAbility ability, double seconds) = Abilities[index];
            string name = Name + "_" + ability.Name;
            string? until = null;
            skills.Add(name);
            if (seconds < longest)
            {
                // it stops before the zone does: after its time the zone's unit gets a tag, and the ability works only without it
                string tag = Name + "_" + index.ToString(CultureInfo.InvariantCulture), pack = "UnitEffect_" + tag, raised = "Condition" + tag + "_Raised", over = "Condition" + tag;
                effects.Add("export " + pack + " is TEffectsPackDescriptor\n(\n    DescriptorId = " + StableGuid.From(pack) + "\n    NameForDebug = '" + tag
                    + "'\n    EffectsDescriptors = [\n        TUnitEffectRaiseTagDescriptor(TagListToRaise = [\"" + tag + "\"]),\n    ]\n)");
                conditions.Add(raised + " is TConditionTagRaisedInUnit\n(\n    DescriptorId = " + StableGuid.From(raised) + "\n    Tag = \"" + tag + "\"\n)\n\n"
                    + over + " is TConditionNot\n(\n    ConditionToInverse = " + raised + "\n    DescriptorId = " + StableGuid.From(over) + "\n)");
                abilities.Add(AbilityChangeRules.OnItself(tag + "_over", pack, seconds));
                skills.Add(tag + "_over");
                until = over;
            }
            abilities.Add(AbilityChangeRules.FromHit(ability, name, until));
        }
        abilities.Add(AbilityChangeRules.OnItself(Name + "_end", "UnitEffect_Destruction", longest));
        skills.Add(Name + "_end");
        if (effects.Count > 0) yield return AbilityChangeRules.AddRule(ruleName, change, AbilityChangeRules.EffectsFile, string.Join("\n\n", effects));
        if (conditions.Count > 0) yield return AbilityChangeRules.AddRule(ruleName, change, AbilityChangeRules.ConditionsFile, string.Join("\n\n", conditions));
        yield return AbilityChangeRules.AddRule(ruleName, change, AbilityChangeRules.AbilitiesFile, string.Join("\n\n", abilities));
        yield return AbilityChangeRules.AddRule(ruleName, change, FiresFile, UnitText(skills) + "\n\n" + FireText());
        yield return BurnRule(ruleName, change);
    }

    private string UnitText(IEnumerable<string> skills)
    {
        string name = "Descriptor_Unit_" + Name;
        return "export " + name + " is TEntityDescriptor\n(\n    DescriptorId = " + StableGuid.From(name) + "\n    ClassNameForDebug = 'Unit_" + Name + "'\n    ModulesDescriptors = [\n"
            + "        TTypeUnitModuleDescriptor(),\n        TTagsModuleDescriptor( TagSet = [ \"" + Name + "\" ] ),\n        TFlagsModuleDescriptor(),\n"
            + "        TPositionModuleDescriptor\n        (\n            InitialCollisionPlane = TCollisionPlane/Ground\n            InGeoDb = True\n        ),\n"
            + "        TLinkTeamModuleDescriptor(),\n        TEffectApplierModuleDescriptor(),\n        " + SpecialtyAbilities.Module(skills) + ",\n    ]\n)";
    }

    private string FireText()
    {
        string name = "Descriptor_Fire_" + Name;
        return "export " + name + " is TEntityDescriptor\n(\n    World = WorldIndices_Fires\n    DescriptorId = " + StableGuid.From(name) + "\n    ClassNameForDebug = 'Fire_" + Name + "'\n    ModulesDescriptors = [\n"
            + "        ~/SimpleTypeUnitModuleDescriptor,\n        ~/EmptyTagsModuleDescriptor,\n        ~/FirePositionModuleDescriptor,\n        ~/LinkTeamModuleDescriptor,\n"
            + "        TApparenceModuleDescriptor\n        (\n            ReferenceMesh = $/GFX/DepictionResources/Rien\n"
            + "            Depiction = TTimelyDepictionReceiverFactory( DepictionDescriptor = TDepictionDescriptor( Scaler = TIdentityScaler() Selector = OnlyHighDepictionSelector"
            + " DepictionAlternatives = [ DepictionVisual_LOD_High( MeshDescriptor = $/GFX/DepictionResources/Rien ), ] Operators = [] Actions = MAP [] ) )\n            DefaultVisibility = True\n        ),\n"
            + "        TFireModuleDescriptor\n        (\n            TimeToLive = 0.5\n            TimeBeforeSpreading = 10\n            TimeBeforeSpreadAttempt = 10\n            SpreadProbability = 0\n"
            + "            IsNewFireProbability = 0\n            RadiusGRU = 1\n            AmmunitionForBurn = $/GFX/Weapon/" + Burn + "\n            TimeBetweenBurns = 0.3\n"
            + "            IgniteDistricts = False\n            OverridenSpreadDescriptor = nil\n            SmokeDescriptor = nil\n        ),\n    ]\n)";
    }

    /// <summary>What the fire burns with: a copy of what the game's do that hurts nobody and leaves the zone's unit.</summary>
    private JsonObject BurnRule(string ruleName, string change)
    {
        const string set = "Set To [int, float, string, boolean]";
        return new JsonObject
        {
            ["Name"] = ruleName, ["Kind"] = "Clone", ["Enabled"] = true, ["LogicGate"] = "All", ["Conditions"] = new JsonArray(),
            ["Params"] = new JsonObject { ["Source"] = BurnMadeFrom, ["NewName"] = Burn },
            ["Actions"] = new JsonArray(DivisionChangeRules.Action("PhysicalDamages", set, "0.01"), DivisionChangeRules.Action("RadiusSplashPhysicalDamagesGRU", set, "0"),
                DivisionChangeRules.Action("SuppressDamages", set, "0"), DivisionChangeRules.Action("RadiusSplashSuppressDamagesGRU", set, "0"),
                DivisionChangeRules.Action("SmokeDescriptor", set, "~/Descriptor_Unit_" + Name)),
            [DivisionChangeRules.ArmoryKey] = new JsonObject
            {
                [DivisionChangeRules.FileKey] = "Ammunition.ndf", [DivisionChangeRules.ShowsKey] = "Clone", [DivisionChangeRules.ChangeKey] = change, [DivisionChangeRules.LockedKey] = true,
            },
        };
    }
}
