using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The Armory's rules for a nation, a tab, the order of the tabs, a specialty and an ability, made editable or deleted on
/// the Mods tab: the Armory lets go of what they make, and nothing else of the mod changes.
/// </summary>
public class ArmoryRulesByHandTests
{
    private static Unit Squad(string name, params string[] specialties) => new()
    {
        Descriptor = "Descriptor_Unit_" + name + "_US", Name = name, File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO", Specialties = specialties, Abilities = [],
    };

    /// <summary>The unit whose rule the changed game specialty makes.</summary>
    private const string Led = "Descriptor_Unit_Led_US";

    /// <summary>A mod with one of each: the ability starts on order, so it has the order panel's rules too.</summary>
    private static Mod Made()
    {
        var mod = new Mod
        {
            Name = "Test",
            Abilities = [new ModAbility { Name = "fear", Title = "Fear", Starts = ModAbility.Order, TargetEffects = [new AbilityEffect("Kill")] }],
            Specialties =
            [
                new ModSpecialty { Name = "_miner", Title = "Miner", GameTexture = "Texture_Speciality_Icon_AA", Abilities = ["EZ_fear"] },
                new ModSpecialty { Name = "_leader", Title = "Leader", GameTexture = "Texture_Speciality_Icon_AA", EditsGame = true, KeepsTexts = true, Abilities = ["sniper"] },
            ],
            Nations = [new ModNation { Code = "XYZ", Name = "Xylonia", Side = "NATO", GameFlag = "CommonTexture_MotherCountryFlag_BEL" }],
        };
        mod.Tabs.Add(new ModTab { Factory = "Support", Label = "SUP", TipTitle = "SUPPORT", Slots = [1, 1, 2, 3] });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "Descriptor_Unit_Other_US", Specialties = ["_miner"] });
        Update(mod);
        return mod;
    }

    private static void Update(Mod mod) => ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(),
        gameUnits: [Squad("Led", "_leader"), Squad("Other")]);

    private static string? ChangeOf(JsonNode? rule) => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey];

    private static List<JsonNode> RulesOf(Mod mod) => [.. ArmoryPresets.RulesOf(mod).OfType<JsonNode>().Where(rule => (string?)rule["Kind"] != "Group")];

    /// <summary>What the rules do, whichever order they are in and whoever keeps them.</summary>
    private static List<string> Written(Mod mod) => [.. RulesOf(mod).Select(rule =>
    {
        var copy = (JsonObject)rule.DeepClone();
        copy.Remove("OutOfGroup");
        ((JsonObject)copy[DivisionChangeRules.ArmoryKey]!).Remove(DivisionChangeRules.LockedKey);
        return copy.ToJsonString();
    }).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("Nation:XYZ")]
    [InlineData("Tab:Support")]
    [InlineData("Order")]
    [InlineData("Specialty:_miner")]
    [InlineData("Specialty:_leader")]
    [InlineData("Ability:fear")]
    public void A_change_made_editable_is_kept_by_hand_and_writes_the_same(string change)
    {
        Mod mod = Made();
        List<string> before = Written(mod);

        ArmoryPresets.MakeEditable(mod, [], RulesOf(mod).First(rule => ChangeOf(rule) == change));
        Update(mod);

        Assert.All(RulesOf(mod).Where(rule => ChangeOf(rule) == change && (string?)rule[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey] != OnOrder.OrdersFile),
            rule => Assert.False(ArmoryPresets.IsLocked(rule)));
        Assert.Equal(before, Written(mod));
    }

    [Fact]
    public void A_units_rule_made_by_a_changed_game_specialty_is_not_made_again_once_editable()
    {
        Mod mod = Made();
        List<string> before = Written(mod);
        JsonNode rule = RulesOf(mod).Single(each => (string?)each[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == Led);

        ArmoryPresets.MakeEditable(mod, [], rule);
        Update(mod);
        Assert.Equal(before, Written(mod));

        // a change made to the specialty later reaches the units whose rules the Armory still makes, not this one again
        mod.Specialties.Single(specialty => specialty.Name == "_leader").Abilities.Add("Choc");
        Update(mod);
        Assert.Single(RulesOf(mod), each => (string?)each[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == Led);
    }

    [Fact]
    public void An_ability_kept_by_hand_is_let_go_of_once_its_rules_are_deleted()
    {
        Mod mod = Made();
        ArmoryPresets.MakeEditable(mod, [], RulesOf(mod).First(rule => ChangeOf(rule) == "Ability:fear"));
        Update(mod);
        Assert.Empty(ArmoryPresets.KeptWithoutRules(mod));

        ModPreset units = ArmoryPresets.Of(mod, ArmoryPart.Units)!;
        foreach (JsonNode? rule in units.Rules.Where(rule => ChangeOf(rule) == "Ability:fear").ToList()) units.Rules.Remove(rule);
        Assert.Equal(["Ability:fear"], ArmoryPresets.KeptWithoutRules(mod));
        Update(mod);

        Assert.Empty(mod.Abilities);
        Assert.Empty(mod.Specialties.Single(specialty => specialty.Name == "_miner").Abilities);
        Assert.DoesNotContain(RulesOf(mod), rule => rule.ToJsonString().Contains("EZ_fear", StringComparison.Ordinal));
    }

    [Fact]
    public void Deleting_a_nations_rules_takes_the_nation_out()
    {
        Mod mod = Made();
        ArmoryPresets.TakeBack(mod, [], [RulesOf(mod).First(rule => ChangeOf(rule) == "Nation:XYZ")]);
        Update(mod);
        Assert.Empty(mod.Nations);
        Assert.DoesNotContain(RulesOf(mod), rule => ChangeOf(rule) == "Nation:XYZ");
    }

    [Fact]
    public void What_is_kept_by_hand_rides_in_the_mod_file()
    {
        Assert.True(ModSpecialty.FromJson(new ModSpecialty { Name = "_miner", KeptByHand = true }.ToJson())!.KeptByHand);
        Assert.True(ModAbility.FromJson(new ModAbility { Name = "fear", KeptByHand = true }.ToJson())!.KeptByHand);
        Assert.False(ModSpecialty.FromJson(new ModSpecialty { Name = "_miner" }.ToJson())!.KeptByHand);
        Assert.False(ModAbility.FromJson(new ModAbility { Name = "fear" }.ToJson())!.KeptByHand);
    }

    [Fact]
    public void Every_rule_names_its_file_and_is_empty_only_when_the_export_makes_it()
    {
        foreach (JsonNode rule in RulesOf(Made()))
        {
            string name = (string)rule["Name"]!;
            if (FileAndTextRules.IsTextOrFileRule(rule)) continue;
            Assert.False(string.IsNullOrEmpty((string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey]), name + " names no file");
            bool isEmpty = (string?)rule["Kind"] == "Add" ? JsonValues.AsText(rule["Params"]?["Text"]).Trim() == "" : (string?)rule["Kind"] == "Edit" && rule["Actions"] is not JsonArray { Count: > 0 };
            Assert.True(!isEmpty || OnOrder.IsMadeAtExport(rule), name + " is empty");
        }
    }
}
