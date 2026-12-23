using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine;
using EasyNdf.Engine.Rules;
using Xunit;

namespace EasyNdf.Data.Tests;

/// <summary>The rules a nation the mod adds becomes, run on a nations file laid out as WARNO's UISpecificCountriesInfos.ndf.</summary>
public class NationChangeRulesTests
{
    private static readonly string NationsFile = """
        unnamed TUISpecificCountriesInfos
        (
            CountriesInfos = MAP
            [
                ("BEL", TUISpecificCountryInfos
                    (
                        FlagTexture = "CommonTexture_MotherCountryFlag_BEL"
                        Country = "BEL"
                        NameToken = "CtrBEL"
                        Coalition = TWargameCoalition/NATO
                    )
                ),
            ]
        )
        unnamed TBUCKToolAdditionalTextureBank
        (
            Textures = MAP
            [
                ("CommonTexture_MotherCountryFlag_BEL",  MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = "GameData:/Assets/2D/Interface/Common/Flags/BEL_FLAG.png"))]),
            ]
        )
        CountriesTextFormatScriptMap is MAP
        [
            (
                "BEL",
                TemplateTFS_Flag(TextureToken = "CommonTexture_MotherCountryFlag_BEL")
            ),
        ]

        """.ReplaceLineEndings("\n");

    private static JsonArray Rules(params ModNation[] nations) =>
        NationChangeRules.For(new Mod { Nations = [.. nations] }, "Nations", (what, nation) => nation + ": " + what);

    private static string Run(JsonArray rules)
    {
        var engine = new NdfEngine();
        engine.Load(NationsFile);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, NationChangeRules.NationsFile)), new RunOptions());
        Assert.Equal("", result.ParseError);
        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.AllEdits > 0, rule.Name + " changed nothing"));
        return result.Text!;
    }

    private static string Squeezed(string text) => string.Join(" ", text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void AModThatAddsNoNationGetsNoRules() => Assert.Empty(Rules());

    [Fact]
    public void ANationWithItsOwnFlagIsAddedToAllThreeLists()
    {
        string text = Squeezed(Run(Rules(new ModNation { Code = "AUT", Name = "Austria", Side = "NATO", FlagFile = @"C:\Pictures\Austria.png" })));
        Assert.Contains("(\"AUT\", TUISpecificCountryInfos(FlagTexture = \"CommonTexture_MotherCountryFlag_AUT\" Country = \"AUT\" NameToken = \"CtrAUT\" Coalition = TWargameCoalition/NATO))", text);
        Assert.Contains("(\"CommonTexture_MotherCountryFlag_AUT\", MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = \"GameData:/Assets/2D/Interface/Common/Flags/AUT_FLAG.png\"))])", text);
        Assert.Contains("(\"AUT\", TemplateTFS_Flag(TextureToken = \"CommonTexture_MotherCountryFlag_AUT\"))", text);
        // the game's own stay
        Assert.Contains("NameToken = \"CtrBEL\"", text);
    }

    [Fact]
    public void ANationWithAGameFlagUsesThatFlagsTextureAndCarriesNoPicture()
    {
        JsonArray rules = Rules(new ModNation { Code = "WAL", Name = "Wallonia", Side = "PACT", GameFlag = "BEL" });
        Assert.DoesNotContain(rules, rule => rule?["Armory"]?["PictureFile"] is not null);
        string text = Squeezed(Run(rules));
        Assert.Contains("(\"WAL\", TUISpecificCountryInfos(FlagTexture = \"CommonTexture_MotherCountryFlag_BEL\" Country = \"WAL\" NameToken = \"CtrWAL\" Coalition = TWargameCoalition/PACT))", text);
        Assert.Contains("(\"WAL\", TemplateTFS_Flag(TextureToken = \"CommonTexture_MotherCountryFlag_BEL\"))", text);
        Assert.DoesNotContain("CommonTexture_MotherCountryFlag_WAL", text);
    }

    [Fact]
    public void TheNameGoesIntoTheInterfaceDictionariesAndThePictureWhereTheGameKeepsFlags()
    {
        JsonArray rules = Rules(new ModNation { Code = "AUT", Name = "Austria", FlagFile = @"C:\Pictures\Austria.png" });
        Assert.Equal(["INTERFACE_OUTGAME.csv", "INTERFACE_INGAME.csv"], DivisionExtras.NamesFilesNeeded(rules, Game.GameTitle.Warno));
        Assert.Contains(DivisionExtras.ArmoryTextsOf(rules, "INTERFACE_OUTGAME.csv"), text => text.Token == "CtrAUT" && text.Text == "Austria");
        Assert.Empty(DivisionExtras.ArmoryTextsOf(rules, "UNITS.csv"));
        JsonNode flag = Assert.Single(rules, rule => rule?["Armory"]?["PictureFile"] is not null)!;
        Assert.Equal("Assets/2D/Interface/Common/Flags/AUT_FLAG.png", (string?)flag["Armory"]!["PicturePath"]);
        // the Divisions preset keeps them
        Assert.All(rules.Where(rule => (string?)rule?["Kind"] != "Group"), rule => Assert.Equal(ArmoryPart.Divisions, DivisionChangeRules.PartOf(rule)));
    }

    [Fact]
    public void AnotherGamesModGetsNoNationRules() =>
        Assert.Empty(NationChangeRules.For(new Mod { Game = Game.GameTitle.SteelDivision2, Nations = [new ModNation { Code = "AUT", Name = "Austria" }] }, "Nations", (what, nation) => what));

    [Fact]
    public void ANationRidesInTheModFile()
    {
        var mod = new Mod { Name = "M", Nations = [new ModNation { Code = "AUT", Name = "Austria", Side = "PACT", FlagFile = @"C:\Pictures\Austria.png" }] };
        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "m.json").Single();
        ModNation nation = Assert.Single(read.Nations);
        Assert.Equal(("AUT", "Austria", "PACT", @"C:\Pictures\Austria.png", (string?)null), (nation.Code, nation.Name, nation.Side, nation.FlagFile, nation.GameFlag));
        Assert.Contains(@"C:\Pictures\Austria.png", ModFiles.PicturePathsOf(JsonNode.Parse(ModFiles.ExportText(mod))));
    }
}
