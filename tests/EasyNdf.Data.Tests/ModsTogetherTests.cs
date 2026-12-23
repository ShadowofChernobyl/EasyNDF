using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>Two mods whose Armory rules add the same thing to one file: it is there once, as the later mod has it.</summary>
public class ModsTogetherTests
{
    private const string Specialties = """
        UnitSpecialties is TUnitSpecialtiesContainer
        (
            Descriptors = MAP
            [
                ("AA", TUnitSpecialtyDescriptor(SpecialtyTextureName = "Texture_Speciality_Icon_AA")),
            ]
        )
        """;

    private const string Unit = """
        export Descriptor_Unit_Tank_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTagsModuleDescriptor(TagSet = ["Unite"]),
            ]
        )
        """;

    /// <summary>Runs each mod's rules on the text, one mod after the other, as the export does; nothing may be skipped.</summary>
    private static string Run(string text, params JsonArray[] mods)
    {
        ModsTogether.Join(mods);
        foreach (JsonArray rules in mods)
        {
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(rules), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            text = result.Text!;
        }
        return text;
    }

    private static JsonArray SpecialtyRules(string title, string texture) => DivisionChangeRules.ForFile(SpecialtyChangeRules.For(
        new Mod { Name = title, Specialties = [new ModSpecialty { Name = "_mine", Title = title, GameTexture = texture }] }, "Specialties", (what, name) => what + name), SpecialtyChangeRules.SpecialtiesFile);

    [Fact]
    public void A_specialty_two_mods_add_is_in_the_list_once_as_the_later_mod_has_it()
    {
        string text = Run(Specialties, SpecialtyRules("One", "Texture_One"), SpecialtyRules("Two", "Texture_Two"));
        Assert.Single(Regex.Matches(text, "\"_mine\""));
        Assert.Contains("Texture_Two", text);
        Assert.Contains("\"AA\"", text);
    }

    [Fact]
    public void One_mods_rules_are_left_as_they_are()
    {
        JsonArray rules = SpecialtyRules("One", "Texture_One");
        string before = rules.ToJsonString();
        ModsTogether.Join([rules]);
        Assert.Equal(before, rules.ToJsonString());
        ModsTogether.Join([rules, SpecialtyRules("Two", "Texture_Two")]);
        Assert.Equal(before, rules.ToJsonString());
    }

    [Fact]
    public void A_rule_switched_off_adds_nothing_the_later_mod_must_take_out()
    {
        JsonArray off = SpecialtyRules("One", "Texture_One");
        foreach (JsonNode? rule in off) if ((string?)rule!["Kind"] != "Group") rule["Enabled"] = false;
        Assert.Contains("Texture_Two", Run(Specialties, off, SpecialtyRules("Two", "Texture_Two")));
    }

    private static JsonArray UnitRules(string ability, bool withCopy = false, string? copyAbility = null)
    {
        const string tank = "Descriptor_Unit_Tank_US";
        var mod = new Mod
        {
            Name = ability,
            Specialties = [new ModSpecialty { Name = "_" + ability, Abilities = [ability] }, new ModSpecialty { Name = "_copy", Abilities = copyAbility is null ? [] : [copyAbility] }],
            UnitEdits = [new UnitEdit { Descriptor = tank, Specialties = ["_" + ability] }],
        };
        if (withCopy) mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Copy_US", Name = "Copy", MadeFrom = tank, Specialties = copyAbility is null ? null : ["_copy"] });
        var unit = new Unit { Descriptor = tank, Name = "Tank", File = UnitChangeRules.UnitsFile };
        var rules = new JsonArray();
        foreach (JsonNode? rule in UnitChangeRules.For(mod, [unit], new TextCatalog()))
        {
            // the made-up unit has only its modules
            JsonNode copy = rule!.DeepClone();
            if (copy["Actions"] is JsonArray actions)
                foreach (JsonNode? other in actions.Where(action => (string?)action?["Target"] != "ModulesDescriptors").ToList()) actions.Remove(other);
            rules.Add(copy);
        }
        return DivisionChangeRules.ForFile(rules, UnitChangeRules.UnitsFile);
    }

    private static string ModuleOf(string text, string unit) =>
        Assert.Single(Regex.Matches(text[text.IndexOf(unit + " is", StringComparison.Ordinal)..].Split("\n)")[0], @"TCapaciteModuleDescriptor\(.*?\]\)")).Value;

    [Fact]
    public void A_unit_two_mods_give_their_first_ability_has_one_module_with_both()
    {
        string text = Run(Unit, UnitRules("IFV"), UnitRules("security"));
        Assert.Contains("Capacite_IFV, $/GFX/EffectCapacity/Capacite_security", ModuleOf(text, "Descriptor_Unit_Tank_US"));
        text = Run(Unit, UnitRules("IFV"), UnitRules("IFV"));
        Assert.Single(Regex.Matches(ModuleOf(text, "Descriptor_Unit_Tank_US"), "Capacite_IFV"));
    }

    [Theory]
    [InlineData(null, "IFV,security")]
    [InlineData("militia", "IFV,militia")]
    public void The_later_mods_copy_of_the_unit_has_one_module_too(string? copyAbility, string expected)
    {
        string text = Run(Unit, UnitRules("IFV"), UnitRules("security", withCopy: true, copyAbility));
        Assert.Contains("Capacite_IFV, $/GFX/EffectCapacity/Capacite_security", ModuleOf(text, "Descriptor_Unit_Tank_US"));
        string copy = ModuleOf(text, "Descriptor_Unit_EZ_Copy_US");
        Assert.Equal(expected, string.Join(",", Regex.Matches(copy, @"Capacite_(\w+)").Select(match => match.Groups[1].Value)));
    }
}
