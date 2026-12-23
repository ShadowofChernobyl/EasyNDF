using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;
using Xunit;

namespace EasyNdf.Data.Tests;

/// <summary>The rules a specialty the mod adds becomes, run on files laid out as WARNO's UnitSpecialties.ndf and SpecialityIconTextures.ndf.</summary>
public class SpecialtyChangeRulesTests
{
    private static readonly string SpecialtiesFile = """
        UnitSpecialties is TUnitSpecialtiesContainer
        (
            Descriptors = MAP
            [
                (
                    "AA",
                    TUnitSpecialtyDescriptor
                    (
                        SpecialtyTextureName       = "Texture_Speciality_Icon_AA"
                        SpecialtyHintTitleToken    = "GWHTQVXRKM"
                        SpecialtyHintBodyToken     = "EHMDGAYXHS"
                        ShowAsFilterInShowroom = True
                    )
                ),
            ]
        )

        """.ReplaceLineEndings("\n");

    private static readonly string TexturesFile = """
        Texture_Speciality_Icon_AA is TUIResourceTexture
        (
            FileName = "GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/AA.png"
        )
        UnitSpecialityAdditionalTextureBank is TBUCKToolAdditionalTextureBank
        (
            Textures = MAP
            [
                ("Texture_Speciality_Icon_AA", MAP [(~/ComponentState/Normal, ~/Texture_Speciality_Icon_AA)]),
            ]
        )

        """.ReplaceLineEndings("\n");

    private static JsonArray Rules(params ModSpecialty[] specialties) =>
        SpecialtyChangeRules.For(new Mod { Specialties = [.. specialties] }, "Specialties", (what, specialty) => specialty + ": " + what);

    private static string Run(JsonArray rules, string file, string text)
    {
        var engine = new NdfEngine();
        engine.Load(text);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, file)), new RunOptions());
        Assert.Equal("", result.ParseError);
        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.AllEdits > 0, rule.Name + " changed nothing"));
        return result.Text!;
    }

    private static string Squeezed(string text) => string.Join(" ", text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void AModThatAddsNoSpecialtyGetsNoRules() => Assert.Empty(Rules());

    [Fact]
    public void ASpecialtyWithAGameIconIsAddedToTheListAndCarriesNoPicture()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "_mine_layer", Title = "Mine Layer", Description = "Lays mines.", GameTexture = "Texture_Speciality_Icon_AA" });
        Assert.DoesNotContain(rules, rule => rule?["Armory"]?["PictureFile"] is not null);
        string text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.Contains("(\"_mine_layer\", TUnitSpecialtyDescriptor(SpecialtyTextureName = \"Texture_Speciality_Icon_AA\" SpecialtyHintTitleToken = \""
            + SpecialtyChangeRules.TitleToken("_mine_layer") + "\" SpecialtyHintBodyToken = \"" + SpecialtyChangeRules.BodyToken("_mine_layer") + "\"", text);
        // the game's own stay
        Assert.Contains("\"GWHTQVXRKM\"", text);
        // its texts ride with the rule, for UNITS.csv
        JsonObject texts = (JsonObject)rules.First(rule => (string?)rule?["Kind"] == "Edit")!["Armory"]!["Texts"]!;
        Assert.Equal("Mine Layer", (string?)texts[SpecialtyChangeRules.TitleToken("_mine_layer")]);
        Assert.Equal("Lays mines.", (string?)texts[SpecialtyChangeRules.BodyToken("_mine_layer")]);
    }

    [Fact]
    public void ASpecialtyWithItsOwnPictureGetsATextureAndABankEntry()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "_mine_layer", Title = "Mine Layer", PictureFile = @"C:\Pictures\Mine.png" });
        string texture = SpecialtyChangeRules.OwnTexture("_mine_layer");
        Assert.Contains(rules, rule => (string?)rule?["Armory"]?["PictureFile"] == @"C:\Pictures\Mine.png"
            && (string?)rule?["Armory"]?["PicturePath"] == SpecialtyChangeRules.IconPath("_mine_layer"));
        string list = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.Contains("SpecialtyTextureName = \"" + texture + "\"", list);
        string textures = Squeezed(Run(rules, SpecialtyChangeRules.TexturesFile, TexturesFile));
        Assert.Contains(texture + " is TUIResourceTexture ( FileName = \"GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/EZ_mine_layer.png\" )", textures);
        Assert.Contains("(\"" + texture + "\", MAP [(~/ComponentState/Normal, ~/" + texture + ")])", textures);
    }

    [Fact]
    public void ASpecialtysTextsGetATextRuleForTheNamesFile()
    {
        JsonArray rules = ArmoryFileAndTextRules.With(Rules(new ModSpecialty { Name = "_x", Title = "Mine Layer", Description = "Lays mines.", GameTexture = "Texture_Speciality_Icon_AA" }), Game.GameTitle.Warno);
        JsonNode text = Assert.Single(rules, rule => (string?)rule?["Kind"] == FileAndTextRules.TextKind)!;
        string lines = (string?)text["Params"]?[FileAndTextRules.LinesKey] ?? "";
        Assert.Contains(SpecialtyChangeRules.TitleToken("_x") + ";Mine Layer", lines);
        Assert.Contains(SpecialtyChangeRules.BodyToken("_x") + ";Lays mines.", lines);
    }

    [Fact]
    public void AChangedGameSpecialtyChangesItsEntryInPlace()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "AA", Title = "Air Defense", Description = "Shoots planes.", EditsGame = true, GameTexture = "Texture_Speciality_Icon_AT" });
        string text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.Contains("SpecialtyTextureName = \"Texture_Speciality_Icon_AT\" SpecialtyHintTitleToken = \"" + SpecialtyChangeRules.TitleToken("AA")
            + "\" SpecialtyHintBodyToken = \"" + SpecialtyChangeRules.BodyToken("AA") + "\"", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "\"AA\""));
        Assert.DoesNotContain("GWHTQVXRKM", text);
        // the game's texts kept: only the icon changes
        rules = Rules(new ModSpecialty { Name = "AA", Title = "AA", Description = "Game text.", EditsGame = true, KeepsTexts = true, GameTexture = "Texture_Speciality_Icon_AT" });
        text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.Contains("SpecialtyTextureName = \"Texture_Speciality_Icon_AT\" SpecialtyHintTitleToken = \"GWHTQVXRKM\"", text);
        Assert.DoesNotContain(rules, rule => rule?["Armory"]?["Texts"] is not null);
    }

    [Fact]
    public void AGameSpecialtyWithNoLineForItsNameGetsOneWithItsNewName()
    {
        string file = SpecialtiesFile.Replace("SpecialtyHintTitleToken", "// SpecialtyHintTitleToken", StringComparison.Ordinal);
        JsonArray rules = Rules(new ModSpecialty { Name = "AA", Title = "Air Defense", EditsGame = true, HasNoTitleLine = true, GameTexture = "Texture_Speciality_Icon_AT" });
        Assert.Contains("SpecialtyHintTitleToken = \"" + SpecialtyChangeRules.TitleToken("AA") + "\"", Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, file)));
        Assert.True(ModSpecialty.FromJson(new ModSpecialty { Name = "AA", HasNoTitleLine = true, HasNoDescriptionLine = true }.ToJson()) is { HasNoTitleLine: true, HasNoDescriptionLine: true });
    }

    [Fact]
    public void AGameSpecialtyThatListsWhatItDoesKeepsTheGamesNameInEveryLanguage()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "AA", Title = "AA", Description = "Game text.", EditsGame = true, KeepsTexts = true, GameTexture = "Texture_Speciality_Icon_AA",
            Values = [new SpecialtyValue(UnitField.Ecm, SpecialtyValue.Add, -0.3)] });
        string text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.Contains("SpecialtyHintTitleToken = \"GWHTQVXRKM\" SpecialtyHintBodyToken = \"" + SpecialtyChangeRules.BodyToken("AA") + "\"", text);
        JsonObject texts = (JsonObject)rules.First(rule => (string?)rule?["Kind"] == "Edit")!["Armory"]!["Texts"]!;
        Assert.Equal("Game text. ECM -30%.", (string?)Assert.Single(texts).Value);
    }

    [Fact]
    public void ADeletedGameSpecialtyIsTakenOutOfTheList()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "AA", Title = "AA", EditsGame = true, Removed = true, GameTexture = "Texture_Speciality_Icon_AA" });
        string text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile));
        Assert.DoesNotContain("\"AA\"", text);
        Assert.Contains("Descriptors = MAP [", text);
        ModSpecialty back = ModSpecialty.FromJson(new ModSpecialty { Name = "AA", EditsGame = true, KeepsTexts = true, Removed = true }.ToJson());
        Assert.True(back.EditsGame && back.KeepsTexts && back.Removed);
    }

    [Fact]
    public void SpecialtyRulesBelongToTheUnitsPreset()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "_x", Title = "X", GameTexture = "Texture_Speciality_Icon_AA" });
        Assert.All(rules.Where(rule => (string?)rule?["Kind"] != "Group"), rule => Assert.Equal(ArmoryPart.Units, DivisionChangeRules.PartOf(rule)));
    }

    [Fact]
    public void ASpecialtyIsKeptInTheModFile()
    {
        var mod = new Mod { Name = "Test", Specialties = [new ModSpecialty { Name = "_x", Title = "X", Description = "D", GameTexture = "Texture_Speciality_Icon_AA" }] };
        Mod copy = mod.DeepCopy();
        Assert.Equal("D", copy.Specialties.Single().Description);
        Assert.NotSame(mod.Specialties[0], copy.Specialties[0]);
        ModSpecialty read = ModSpecialty.FromJson(mod.Specialties[0].ToJson());
        Assert.Equal(("_x", "X", "D", "Texture_Speciality_Icon_AA"), (read.Name, read.Title, read.Description, read.GameTexture));
    }

    [Fact]
    public void ValuesAreSetThenAddedThenMultiplied()
    {
        SpecialtyValue[] changes = [new(UnitField.Cost, SpecialtyValue.Multiply, 2), new(UnitField.Cost, SpecialtyValue.Add, 10), new(UnitField.Cost, SpecialtyValue.Set, 50)];
        Assert.Equal(120, SpecialtyEffects.Apply(40, changes));
    }

    [Fact]
    public void AUnitsSpecialtiesChangeItsValuesButNotThoseTheModGives()
    {
        var specialty = new ModSpecialty { Name = "_x", Title = "X", Values = [new(UnitField.Cost, SpecialtyValue.Add, 10), new(UnitField.Speed, SpecialtyValue.Multiply, 0.5), new(UnitField.Soldiers, SpecialtyValue.Add, 2)] };
        var effects = new Dictionary<string, ModSpecialty> { ["_x"] = specialty };
        var tank = new Unit { Descriptor = "Descriptor_Unit_T", Name = "T", Cost = 40, Speed = 61, Specialties = ["_x"] };
        var edit = new UnitEdit { Descriptor = tank.Descriptor, Speed = 80 };
        UnitEdit given = SpecialtyEffects.Given(edit, tank, effects, each => each.Copy());
        Assert.Equal(50, given.Cost);
        Assert.Equal(80, given.Speed);
        Assert.Null(given.Soldiers);
        Assert.Null(edit.Cost);
        // a unit without the specialty keeps its values
        var other = new UnitEdit { Descriptor = tank.Descriptor, Specialties = ["_y"] };
        Assert.Same(other, SpecialtyEffects.Given(other, tank, effects, each => each.Copy()));
    }

    [Fact]
    public void TheTooltipListsWhatItDoes()
    {
        var specialty = new ModSpecialty { Name = "_x", Title = "X", Description = "Lays mines.", Values = [new(UnitField.Cost, SpecialtyValue.Add, 10), new(UnitField.Speed, SpecialtyValue.Multiply, 0.9), new(UnitField.Stealth, SpecialtyValue.Add, -0.5)] };
        Assert.Equal("Lays mines. Cost +10, Speed x0.9, Stealth -0.5.", SpecialtyChangeRules.BodyText(specialty));
        // a full stop before the list only where the description ends without a mark
        specialty.Values = [new(UnitField.Cost, SpecialtyValue.Add, 10)];
        foreach ((string description, string text) in new[] { ("Fears mines", "Fears mines. Cost +10."), ("Fears (mines)", "Fears (mines). Cost +10."), ("Fears \"mines!\"", "Fears \"mines!\" Cost +10."), ("Effects:", "Effects: Cost +10.") })
        {
            specialty.Description = description;
            Assert.Equal(text, SpecialtyChangeRules.BodyText(specialty));
        }
        specialty.Description = "Lays mines.";
        specialty.ListInTooltip = false;
        Assert.Equal("Lays mines.", SpecialtyChangeRules.BodyText(specialty));
    }

    [Fact]
    public void ANewSpecialtysLongerTextHasALineOfItsOwn()
    {
        JsonArray rules = Rules(new ModSpecialty { Name = "_x", Title = "X", More = "Longer.", GameTexture = "Texture_Speciality_Icon_AA" });
        string line = "SpecialtyHintExtendedToken = \"" + SpecialtyChangeRules.MoreToken("_x") + "\"";
        Assert.Contains(line, Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile)));
        Assert.Contains(DivisionExtras.ArmoryTextsOf(rules), text => text.Token == SpecialtyChangeRules.MoreToken("_x") && text.Text == "Longer.");
        Assert.DoesNotContain("SpecialtyHintExtendedToken", Squeezed(Run(Rules(new ModSpecialty { Name = "_x", Title = "X" }), SpecialtyChangeRules.SpecialtiesFile, SpecialtiesFile)));
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("Own.", false, true)]
    [InlineData("Own.", false, false)]
    [InlineData("", false, true)]
    public void AGameSpecialtysLongerTextStaysUntilItIsChanged(string? more, bool gameStays, bool gameHasOne)
    {
        string file = gameHasOne ? SpecialtiesFile.Replace("ShowAsFilterInShowroom", "SpecialtyHintExtendedToken = \"INBSWDRRZV\"\n ShowAsFilterInShowroom", StringComparison.Ordinal) : SpecialtiesFile;
        JsonArray rules = Rules(new ModSpecialty { Name = "AA", Title = "AA", GameTexture = "Texture_Speciality_Icon_AT", EditsGame = true, KeepsTexts = true, ListInTooltip = false, More = more, HasNoMoreLine = !gameHasOne });
        string text = Squeezed(Run(rules, SpecialtyChangeRules.SpecialtiesFile, file));
        Assert.Equal(gameStays, text.Contains("INBSWDRRZV", StringComparison.Ordinal));
        Assert.Equal(more == "Own.", text.Contains("SpecialtyHintExtendedToken = \"" + SpecialtyChangeRules.MoreToken("AA") + "\"", StringComparison.Ordinal));
        // the name and the description stay the game's, in every language
        Assert.Contains("\"GWHTQVXRKM\"", text);
        Assert.Contains("\"EHMDGAYXHS\"", text);
        Assert.Equal(more == "Own." ? 1 : 0, DivisionExtras.ArmoryTextsOf(rules).Count);
    }

    [Fact]
    public void TheUnitsADeletedOneWasTakenOffSurviveTheModFile()
    {
        var gone = new ModSpecialty { Name = "AA", EditsGame = true, Removed = true, TakenFrom = ["Descriptor_Unit_A"], More = "" };
        ModSpecialty back = ModSpecialty.FromJson(gone.ToJson());
        Assert.Equal(["Descriptor_Unit_A"], back.TakenFrom);
        Assert.Equal("", back.More);
        Assert.Null(ModSpecialty.FromJson(new ModSpecialty { Name = "AA" }.ToJson()).TakenFrom);
    }

    [Fact]
    public void ValuesSurviveTheModFile()
    {
        var specialty = new ModSpecialty { Name = "_x", Title = "X", ListInTooltip = false, Values = [new(UnitField.Cost, SpecialtyValue.Add, 10)] };
        ModSpecialty back = ModSpecialty.FromJson(specialty.ToJson());
        Assert.Equal(specialty.Values, back.Values);
        Assert.False(back.ListInTooltip);
    }

    [Theory]
    [InlineData("Mine Layer", "_mine_layer")]
    [InlineData("  Anti-Tank  Mines! ", "_anti_tank_mines")]
    [InlineData("!!!", "")]
    public void ACodeNameIsMadeFromTheName(string title, string name) => Assert.Equal(name, ModSpecialty.NameFrom(title));

    [Theory]
    [InlineData(SpecialtyValue.Add, 50, 31)]
    [InlineData(SpecialtyValue.Multiply, 0, 1)]
    [InlineData(SpecialtyValue.Add, 2, 14)]
    public void AnArmorChangeStaysAmongTheLevelsOfTheUnitsArmor(string how, double amount, double expected)
    {
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank", Name = "Tank", Specialties = ["_thick"], Armor = new UnitArmor(12, 4, 2, 1),
            ArmorFamilies = new UnitArmorFamilies("ResistanceFamily_blindage", "ResistanceFamily_blindage", "ResistanceFamily_blindage", "ResistanceFamily_blindage") };
        var effects = new Dictionary<string, ModSpecialty> { ["_thick"] = new() { Name = "_thick", Values = [new SpecialtyValue(UnitField.FrontArmor, how, amount)] } };
        UnitEdit given = SpecialtyEffects.Given(new UnitEdit { Descriptor = tank.Descriptor }, tank, effects, each => each.Copy(),
            new Dictionary<string, int> { ["ResistanceFamily_blindage"] = 31 });
        Assert.Equal(expected, given.Given(UnitField.FrontArmor));
    }

    [Fact]
    public void SpecialtiesThatDifferOnlyInUnderscoresHaveIconsOfTheirOwn()
    {
        string[] names = ["_mine", "mine", "__mine"];
        Assert.Equal(3, names.Select(SpecialtyChangeRules.OwnTexture).Distinct().Count());
        Assert.Equal(3, names.Select(SpecialtyChangeRules.IconPath).Distinct().Count());
        Assert.Equal("Texture_Speciality_Icon_EZ_mine", SpecialtyChangeRules.OwnTexture("_mine"));
    }
}
