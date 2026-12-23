using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A specialty of the mod's own gives the units that have it the game's abilities it names, with their helpers: added
/// to a unit's DefaultSkillList, or in an abilities module of their own for a unit with none.
/// </summary>
public class SpecialtyAbilitiesTests
{
    private const string WithModule = "Descriptor_Unit_Inf_US", WithoutModule = "Descriptor_Unit_Truck_US";

    private const string Units = """
        export Descriptor_Unit_Inf_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TCapaciteModuleDescriptor
                (
                    DefaultSkillList = [
                        $/GFX/EffectCapacity/Capacite_resolute,
                    ]
                ),
                TUnitUIModuleDescriptor( SpecialtiesList = ['_resolute'] ),
                TProductionModuleDescriptor( FactoryType = Factory/Infantry ),
            ]
        )
        export Descriptor_Unit_Truck_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TUnitUIModuleDescriptor( SpecialtiesList = [] ),
                TProductionModuleDescriptor( FactoryType = Factory/Logistic ),
            ]
        )
        """;

    private static (UnitCatalog Game, TemporaryFolder Temp) Read()
    {
        var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Gfx/UniteDescriptor.ndf"] = Units;
        GameFileWriters.BaseZip(zip, files);
        using var data = new GameDataFiles(zip, null, null);
        return (UnitReader.Read(data, GameTitle.Warno, UnitReaderTests.WarnoTexts), temp);
    }

    [Fact]
    public void A_units_abilities_are_read_and_null_without_a_module()
    {
        (UnitCatalog game, TemporaryFolder temp) = Read();
        using (temp)
        {
            Assert.Equal(["resolute"], game.Units.Single(unit => unit.Descriptor == WithModule).Abilities);
            Assert.Null(game.Units.Single(unit => unit.Descriptor == WithoutModule).Abilities);
        }
    }

    [Fact]
    public void A_specialtys_abilities_and_helpers_go_into_the_list_or_a_new_module()
    {
        (UnitCatalog game, TemporaryFolder temp) = Read();
        using (temp)
        {
            var mod = new Mod { Name = "My mod" };
            mod.Specialties.Add(new ModSpecialty { Name = "_shock_troops", Title = "Shock Troops", GameTexture = "Texture_Speciality_Icon_choc", Abilities = ["Choc", "resolute"] });
            mod.UnitEdits.Add(new UnitEdit { Descriptor = WithModule, Specialties = ["_resolute", "_shock_troops"] });
            mod.UnitEdits.Add(new UnitEdit { Descriptor = WithoutModule, Specialties = ["_shock_troops"] });

            JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
            var engine = new NdfEngine();
            engine.Load(Units);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, "UniteDescriptor.ndf")), new RunOptions { WantText = true });
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.Equal(0, rule.Skipped));
            string text = string.Join(" ", result.Text!.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
            int split = text.IndexOf("export " + WithoutModule, StringComparison.Ordinal);
            string inf = text[..split], truck = text[split..];

            // resolute is kept once; Shock comes with its feedback
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(inf, "Capacite_resolute"));
            Assert.Contains("Capacite_Choc,", inf.Replace(" ", ""));
            Assert.Contains("Capacite_Choc_feedback", inf);
            Assert.Contains("TCapaciteModuleDescriptor(DefaultSkillList = [$/GFX/EffectCapacity/Capacite_Choc, $/GFX/EffectCapacity/Capacite_Choc_feedback, $/GFX/EffectCapacity/Capacite_resolute])", truck);
        }
    }

    [Fact]
    public void A_changed_game_specialty_reaches_every_game_unit_that_has_it()
    {
        (UnitCatalog game, TemporaryFolder temp) = Read();
        using (temp)
        {
            // no unit edit: the game's own Inf has _resolute, the truck has none
            var mod = new Mod { Name = "My mod" };
            mod.Specialties.Add(new ModSpecialty { Name = "_resolute", Title = "Resolute", EditsGame = true, GameTexture = "Texture_Speciality_Icon_resolute", Abilities = ["Choc"] });
            JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
            var engine = new NdfEngine();
            engine.Load(Units);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, "UniteDescriptor.ndf")), new RunOptions { WantText = true });
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.Equal(0, rule.Skipped));
            string text = string.Join(" ", result.Text!.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
            int split = text.IndexOf("export " + WithoutModule, StringComparison.Ordinal);
            Assert.Contains("Capacite_Choc", text[..split]);
            Assert.DoesNotContain("Capacite_Choc", text[split..]);
            // a deleted one does nothing to units
            mod.Specialties[0].Removed = true;
            Assert.DoesNotContain(UnitChangeRules.For(mod, game.Units, new TextCatalog()), rule => (string?)rule?["Kind"] == "Edit");
        }
    }

    [Fact]
    public void Abilities_survive_the_mod_file()
    {
        var specialty = new ModSpecialty { Name = "_x", Title = "X", Abilities = ["sniper"] };
        Assert.Equal(["sniper"], ModSpecialty.FromJson(specialty.ToJson()).Abilities);
    }
}
