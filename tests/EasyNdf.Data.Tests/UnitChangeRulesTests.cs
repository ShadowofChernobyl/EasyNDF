using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The units a mod adds, as rules: run on made-up game files, the files they give must read back as the Armory shows
/// the units (<see cref="ModUnit.Apply"/>).
/// </summary>
public class UnitChangeRulesTests
{
    private const string Tank = "Descriptor_Unit_Tank_US";

    private const string DeckNumbers = """
        unnamed TDeckSerializerEntries
        (
            DivisionIds = MAP
            [
                (Descriptor_Deck_Division_US_Armored_multi, 12),
            ]
            UnitIds = MAP
            [
                ($/GFX/Unit/Descriptor_Unit_Tank_US, 3),
                ($/GFX/Unit/Descriptor_Unit_Truck_SOV, 41),
            ]
        )
        """;

    // laid out as the game's own: one texture bank, its pictures in a MAP
    private const string ButtonTextures = """
        UnitButtonTextureAdditionalBank is TBUCKToolAdditionalTextureBank
        (
            Textures = MAP
            [
                ("Texture_Button_Unit_Tank_US", MAP [( ~/ComponentState/Normal, TUIResourceTexture( FileName = "GameData:/Assets/2D/Interface/Common/UnitsIcons/NATO/Tank_US.png"))]),
            ]
        )
        """;

    private static Dictionary<string, string> Files()
    {
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files["Generated/Gameplay/Decks/DeckSerializer.ndf"] = DeckNumbers;
        files["UserInterface/Textures/ButtonTexturesUnites.ndf"] = ButtonTextures;
        return files;
    }

    private static UnitCatalog Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return UnitReader.Read(files, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    /// <summary>Runs the rules on each file, as the export does, and gives back the files they changed.</summary>
    private static List<ChangedFile> RunOnEachFile(JsonArray rules, Dictionary<string, string> files)
    {
        var changed = new List<ChangedFile>();
        foreach ((string path, string text) in files)
        {
            JsonArray forFile = DivisionChangeRules.ForFile(rules, Path.GetFileName(path));
            if (forFile.Count == 0) continue;
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(forFile), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
            changed.Add(new ChangedFile("C:/Mod/GameData/" + path, result.Text!));
        }
        return changed;
    }

    /// <summary>What the Armory shows of a unit, but its name (the game's texts give it) and its picture.</summary>
    private static string Describe(Unit unit) =>
        string.Join(" ", unit.Descriptor, unit.Side, unit.Nation, unit.Factory, unit.Role, unit.Cost, unit.Strength, unit.Armor, unit.Speed, unit.RoadSpeed,
            unit.Optics, unit.Vision, unit.Stealth, unit.Fuel, unit.Autonomy, unit.Ecm, unit.WeaponSet, unit.DeckNumber, "[" + string.Join(",", unit.Specialties) + "]",
            "[" + string.Join(",", unit.Weapons.Select(weapon => weapon.Name)) + "]");

    private static ModUnit NewTank(Mod mod, UnitCatalog game) => new()
    {
        Descriptor = ModUnit.NewDescriptor("Hunter tank", "UK", [.. game.Units.Select(unit => unit.Descriptor)]),
        MadeFrom = Tank,
        Name = "HUNTER",
        Nation = "UK",
        Side = "NATO",
        Role = "reco",
        DeckNumber = ModUnit.NextDeckNumber(game.Units, mod),
        Cost = 120, Strength = 7, FrontArmor = 4, SideArmor = 2, RearArmor = 1, TopArmor = 0,
        Speed = 80, RoadSpeed = 110, Fuel = 600, Autonomy = 1150, Optics = 1500, Vision = 3000.5, Stealth = 1.5, Ecm = -0.35,
    };

    [Fact]
    public void A_taken_descriptor_puts_the_number_on_the_EZ_and_its_picture_and_loadout_keep_it()
    {
        string first = ModUnit.NewDescriptor("Test Unit", "US", []);
        string second = ModUnit.NewDescriptor("Test Unit", "US", [first]);
        string third = ModUnit.NewDescriptor("Test Unit", "US", [first, second]);

        Assert.Equal("Descriptor_Unit_EZ_Test_Unit_US", first);
        Assert.Equal("Descriptor_Unit_EZ2_Test_Unit_US", second);
        Assert.Equal("Descriptor_Unit_EZ3_Test_Unit_US", third);
        Assert.Equal("Descriptor_Unit_EZ_M4_105_US", ModUnit.NewDescriptor("M4 105", "US", []));
        Assert.Equal(["Test_Unit_US", "EZ2_Test_Unit_US"], [ModUnit.ShortName(first), ModUnit.ShortName(second)]);
        Assert.Equal(["WeaponDescriptor_EZ_Test_Unit_US", "WeaponDescriptor_EZ2_Test_Unit_US"],
            [LoadoutRules.OwnLoadoutName(first), LoadoutRules.OwnLoadoutName(second)]);
    }

    [Fact]
    public void A_new_unit_reaches_the_files_as_the_Armory_shows_it_a_copy_of_its_model_unit_with_the_values_given()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        ModUnit hunter = NewTank(mod, game);
        mod.Units.Add(hunter);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit tank = game.Units.First(unit => unit.Descriptor == Tank);
        Unit shown = hunter.Apply(tank);
        Unit written = exported.Units.Single(unit => unit.Descriptor == hunter.Descriptor);
        Assert.Equal("Descriptor_Unit_EZ_Hunter_tank_UK", hunter.Descriptor);
        Assert.Equal(ModUnit.DefaultFirstDeckNumber, hunter.DeckNumber);
        Assert.Equal(Describe(shown), Describe(written));
        // nothing of the copy is taken away: it keeps the weapons and specialties its model expects
        Assert.Equal(tank.Weapons.Select(weapon => weapon.Name), written.Weapons.Select(weapon => weapon.Name));
        Assert.Equal(tank.Specialties, written.Specialties);
        Assert.Equal(Describe(tank), Describe(exported.Units.First(unit => unit.Descriptor == Tank)));
        Assert.Equal(tank.PictureSource, written.PictureSource);
    }

    [Fact]
    public void A_duplicate_keeps_everything_of_the_unit_it_is_made_from_but_its_name()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var copy = new ModUnit { Descriptor = ModUnit.NewDescriptor("Tank two", "US", []), MadeFrom = Tank, IsDuplicate = true, Name = "TANK TWO" };
        mod.Units.Add(copy);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit written = exported.Units.Single(unit => unit.Descriptor == copy.Descriptor);
        Assert.Equal(Describe(copy.Apply(game.Units[0])), Describe(written));
        Assert.Equal(game.Units[0].Weapons.Count, written.Weapons.Count);
        Assert.Equal(game.Units[0].Specialties, written.Specialties);
        // its deck number was given when the rules were made
        Assert.Equal(ModUnit.DefaultFirstDeckNumber, copy.DeckNumber);
    }

    [Fact]
    public void A_copy_of_a_building_such_as_an_FOB_is_written_into_the_buildings_file_where_its_rule_finds_the_FOB()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        files["Generated/Gameplay/Gfx/BuildingDescriptors.ndf"] = UnitReaderTests.WarnoBuildings;
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var fob = new ModUnit { Descriptor = ModUnit.NewDescriptor("Big FOB", "US", []), MadeFrom = "Descriptor_Unit_FOB_US", Name = "BIG FOB" };
        mod.Units.Add(fob);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, files));

        Unit written = Assert.Single(exported.Units, unit => unit.Descriptor == fob.Descriptor);
        Assert.Equal("BuildingDescriptors.ndf", written.File);
        // the deck number given it points at a unit the game has
        Assert.Contains(fob.Descriptor, string.Concat(RunOnEachFile(rules, files).Select(file => file.Text)));
    }

    [Fact]
    public void A_card_picture_of_the_users_own_is_added_to_the_games_list_of_unit_pictures_and_copied_by_the_export()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        string picture = Path.Combine(temp.Path, "hunter.png");
        File.WriteAllBytes(picture, [1, 2, 3]);
        ModUnit hunter = NewTank(mod, game);
        hunter.PictureFile = picture;
        mod.Units.Add(hunter);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Assert.Equal("GameData:/Assets/2D/Interface/Common/UnitsIcons/NATO/Hunter_tank_UK.png", exported.Units.Single(unit => unit.Descriptor == hunter.Descriptor).PictureSource);
        Assert.Equal(picture, hunter.Apply(game.Units[0]).PictureSource);
        string exportedFile = Path.Combine(temp.Path, "Export", "GameData", "UserInterface", "Textures", "ButtonTexturesUnites.ndf");
        Assert.Equal([UnitChangeRules.PicturesFile], DivisionExtras.FilesWithPictures(rules));
        DivisionExtras.Outcome outcome = DivisionExtras.CopyPictures(rules, exportedFile, [temp.Path], "no {path}", "missing {path}");
        Assert.Equal((1, "", 0), (outcome.Pictures, outcome.Problem, outcome.Emblems));
        Assert.True(File.Exists(Path.Combine(temp.Path, "Export", "GameData", "Assets", "2D", "Interface", "Common", "UnitsIcons", "NATO", "Hunter_tank_UK.png")));
    }

    [Fact]
    public void Values_not_given_stay_those_of_the_unit_it_is_made_from()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        // below its road speed, which goes along above it (RoadSpeedTests)
        var faster = new ModUnit { Descriptor = ModUnit.NewDescriptor("Fast tank", "US", []), MadeFrom = Tank, Name = "FAST TANK", Speed = 70 };
        mod.Units.Add(faster);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit tank = game.Units.First(unit => unit.Descriptor == Tank);
        Unit written = exported.Units.Single(unit => unit.Descriptor == faster.Descriptor);
        Assert.Equal(Describe(faster.Apply(tank)), Describe(written));
        Assert.Equal((70.0, tank.Cost, tank.Armor, tank.Nation, tank.Role), (written.Speed, written.Cost, written.Armor, written.Nation, written.Role));
        // the copy's own name, its deck number and the speed: nothing else is set
        Assert.Equal(["ClassNameForDebug", "NameToken", "MaxSpeedInKmph"], rules[1]!["Actions"]!.AsArray().Select(action => (string?)action!["Target"]));
    }

    [Fact]
    public void A_new_units_name_goes_into_UNITS_csv_under_its_own_token()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });

        JsonArray rules = UnitChangeRules.For(mod, [tank], new TextCatalog());

        Assert.Contains(rules, DivisionExtras.NeedsNamesFile);
        Assert.Contains("\"" + UnitChangeRules.NameToken("Descriptor_Unit_EZ_Hunter_US") + "\";\"HUNTER\"", DivisionExtras.WithNames("", rules).Text);
    }

    [Fact]
    public void The_units_rules_go_in_the_Units_preset_and_deleting_one_takes_the_unit_out_of_the_mod_and_its_divisions()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        const string hunter = "Descriptor_Unit_EZ_Hunter_US";
        mod.Units.Add(new ModUnit { Descriptor = hunter, MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        var division = new ModDivision { Descriptor = "Descriptor_Deck_Division_US_Armored_multi", StartsFrom = "Descriptor_Deck_Division_US_Armored_multi" };
        division.Added.Add(new DivisionUnit { Unit = hunter, Cards = 2 });
        mod.Divisions.Add(division);

        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        ModPreset units = ArmoryPresets.Of(mod, ArmoryPart.Units)!;
        Assert.Equal(["HUNTER", "Clone", "Text", "Edit"], units.Rules.Select(rule => (string?)rule?["Kind"] == "Group" ? (string?)rule?["Name"] : (string?)rule?["Kind"]));
        Assert.All(units.Rules.Skip(1), rule => Assert.Equal(ArmoryPart.Units, DivisionChangeRules.PartOf(rule)));

        ArmoryPresets.TakeBack(mod, [], [units.Rules[1]]);

        Assert.Empty(mod.Units);
        Assert.Empty(mod.Divisions);
    }

    [Fact]
    public void A_new_units_name_is_a_Text_rule_of_its_own_and_switching_it_off_leaves_the_name_out()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        JsonArray rules = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        JsonNode text = rules.Single(rule => (string?)rule?["Kind"] == "Text")!;
        Assert.Equal(["UNITS.csv"], ArmoryFileAndTextRules.FilesWrittenBy(text));
        Assert.StartsWith("UNITS.csv: ", (string?)text["Name"]);
        Assert.Equal(["UNITS.csv"], ArmoryFileAndTextRules.PathsWrittenBy(text));
        Assert.True(ArmoryPresets.IsLocked(text));
        List<DictionaryText> names = DivisionExtras.ArmoryTextsOf(rules, "UNITS.csv");
        DictionaryText name = Assert.Single(names);
        Assert.Equal("HUNTER", name.Text);
        Assert.True(DivisionExtras.NeedsNamesFile(text));
        Assert.Empty(DivisionChangeRules.ForFile(rules, "TacticalUnits.ndf").Where(rule => (string?)rule?["Kind"] == "Text"));

        text["Enabled"] = false;

        Assert.Empty(DivisionExtras.ArmoryTextsOf(rules, "UNITS.csv"));
    }

    [Fact]
    public void A_switched_off_Text_rule_stays_off_when_the_Armory_makes_its_rules_again()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        void Update() => ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        Update();
        JsonNode Text() => ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules.Single(rule => (string?)rule?["Kind"] == "Text")!;
        Text()["Enabled"] = false;

        mod.Units[0].Name = "HUNTER 2";
        Update();

        Assert.False((bool)Text()["Enabled"]!);
        Assert.Contains("HUNTER 2", (string?)Text()["Name"]);
        Assert.Empty(DivisionExtras.ArmoryTextsOf(ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules, "UNITS.csv"));
    }

    [Fact]
    public void A_picture_and_model_files_are_copied_by_a_File_rule_of_their_own_which_switched_off_copies_nothing()
    {
        var rule = new JsonObject
        {
            ["Name"] = "Card", ["Kind"] = "Edit", ["Enabled"] = true,
            [DivisionChangeRules.ArmoryKey] = new JsonObject
            {
                [DivisionChangeRules.FileKey] = "TacticalUnits.ndf", [UnitChangeRules.UnitKey] = "Descriptor_Unit_X", [DivisionChangeRules.ChangeKey] = "Edit",
                [DivisionChangeRules.LockedKey] = true, [DivisionChangeRules.PictureFileKey] = "C:/Pics/card.png",
                [DivisionChangeRules.PicturePathKey] = "Assets/2D/Interface/UnitsIcons/X.png",
                [UnitChangeRules.CarriedFilesKey] = new JsonArray(new JsonObject { ["File"] = "C:/Pics/x.fbx", ["Path"] = "Assets/3D/Units/X/x.fbx" }),
            },
        };

        JsonArray rules = ArmoryFileAndTextRules.With([rule], GameTitle.Warno);

        Assert.Equal(["Edit", "File"], rules.Select(each => (string?)each?["Kind"]));
        JsonNode file = rules[1]!;
        Assert.Equal("card.png, x.fbx → GameData/Assets, ResourcePacks.ndf", (string?)file["Name"]);
        Assert.Equal(["GameData/Assets/2D/Interface/UnitsIcons/X.png", "GameData/Assets/3D/Units/X/x.fbx"], ArmoryFileAndTextRules.PathsWrittenBy(file));
        Assert.Equal(["TacticalUnits.ndf"], ArmoryFileAndTextRules.PathsWrittenBy(rules[0]));
        Assert.Equal(ArmoryPart.Units, DivisionChangeRules.PartOf(file));
        Assert.True(ArmoryFileAndTextRules.FilesInRule(rules[0]));
        Assert.Single(DivisionExtras.CarriedFiles(file));
        Assert.Equal(["TacticalUnits.ndf"], DivisionExtras.FilesWithPictures(rules));
        Assert.Empty(DivisionChangeRules.ForFile(rules, "TacticalUnits.ndf").Where(each => (string?)each?["Kind"] == "File"));

        file["Enabled"] = false;

        Assert.Empty(DivisionExtras.FilesWithPictures(rules));
    }

    [Fact]
    public void Make_editable_on_a_group_heading_lets_go_of_every_rule_under_it_and_they_stay_in_their_group()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        JsonNode heading = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules[0]!;
        Assert.Equal("Group", (string?)heading["Kind"]);

        ArmoryPresets.MakeEditable(mod, [], heading);
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        Assert.Empty(mod.Units);
        JsonArray kept = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        Assert.Equal(["HUNTER", "Clone", "Text", "Edit"], kept.Select(rule => (string?)rule?["Kind"] == "Group" ? (string?)rule?["Name"] : (string?)rule?["Kind"]));
        Assert.DoesNotContain(kept, ArmoryPresets.IsLocked);
    }

    [Fact]
    public void A_mod_saved_before_gets_its_Text_rules_when_read_also_for_rules_made_editable_and_only_once()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        // as saved before: no Text rule, no marks, and the unit made editable
        JsonArray rules = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        rules.Remove(rules.Single(rule => (string?)rule?["Kind"] == "Text"));
        foreach (JsonNode? rule in rules)
        {
            (rule?[DivisionChangeRules.ArmoryKey] as JsonObject)?.Remove(ArmoryFileAndTextRules.TextsInRuleKey);
            if (rule?[DivisionChangeRules.ArmoryKey] is JsonObject armory && (string?)rule["Kind"] != "Group") armory[DivisionChangeRules.LockedKey] = false;
        }

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "mod.json").Single();
        Mod again = ModFiles.Read(ModFiles.ExportText(read), "mod.json").Single();

        JsonArray kept = ArmoryPresets.Of(again, ArmoryPart.Units)!.Rules;
        JsonNode text = Assert.Single(kept, rule => (string?)rule?["Kind"] == "Text")!;
        Assert.False(ArmoryPresets.IsLocked(text));
        Assert.Equal("HUNTER", Assert.Single(DivisionExtras.ArmoryTextsOf(kept, "UNITS.csv")).Text);
    }

    [Fact]
    public void A_card_picture_keeps_one_File_rule_however_often_the_mod_is_read_and_one_repeated_before_is_dropped()
    {
        var mod = new Mod { Name = "My mod" };
        var rule = new JsonObject
        {
            ["Name"] = "Card", ["Kind"] = "Edit", ["Enabled"] = true,
            [DivisionChangeRules.ArmoryKey] = new JsonObject
            {
                [DivisionChangeRules.FileKey] = "TacticalUnits.ndf", [UnitChangeRules.UnitKey] = "Descriptor_Unit_X", [DivisionChangeRules.ChangeKey] = "Edit",
                [DivisionChangeRules.LockedKey] = true, [DivisionChangeRules.PictureFileKey] = "C:/Pics/card.png",
                [DivisionChangeRules.PicturePathKey] = "Assets/2D/Interface/UnitsIcons/X.png",
            },
        };
        mod.Presets.Add(new ModPreset { Name = "Units", Rules = ArmoryFileAndTextRules.With([rule], GameTitle.Warno), ArmoryPart = ArmoryPart.Units });
        JsonArray made = mod.Presets[0].Rules;
        // as saved by a build that added the File rule again on each read
        made.Add(made[1]!.DeepClone());

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "mod.json").Single();
        Mod again = ModFiles.Read(ModFiles.ExportText(read), "mod.json").Single();

        Assert.Equal(["Edit", "File"], again.Presets[0].Rules.Select(each => (string?)each?["Kind"]));
    }

    [Fact]
    public void Texts_of_a_rule_without_its_Text_rule_are_written_as_before()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        JsonArray rules = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        // as a mod saved before Text rules were made for the Armory's texts
        JsonNode text = rules.Single(rule => (string?)rule?["Kind"] == "Text")!;
        rules.Remove(text);
        foreach (JsonNode? rule in rules) (rule?[DivisionChangeRules.ArmoryKey] as JsonObject)?.Remove(ArmoryFileAndTextRules.TextsInRuleKey);

        Assert.Equal("HUNTER", Assert.Single(DivisionExtras.ArmoryTextsOf(rules, "UNITS.csv")).Text);
    }

    [Fact]
    public void Make_editable_keeps_every_rule_of_the_unit_by_hand_and_the_Armory_lets_go_of_it()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        ArmoryPresets.MakeEditable(mod, [], ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules[2]!);
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);

        Assert.Empty(mod.Units);
        JsonArray kept = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        // still under their group's heading, kept by hand with them
        Assert.Equal(["Group", "Clone", "Text", "Edit"], kept.Select(rule => (string?)rule?["Kind"]));
        Assert.DoesNotContain(kept, ArmoryPresets.IsLocked);
    }

    [Fact]
    public void A_unit_without_a_number_for_deck_codes_is_given_the_one_the_mod_keeps_and_reads_back_with_it()
    {
        const string truck = "Descriptor_Unit_Truck_SOV";
        Dictionary<string, string> files = Files();
        // the truck as a unit a mod's rules add: in no DeckSerializer.ndf
        files["Generated/Gameplay/Decks/DeckSerializer.ndf"] = DeckNumbers.Replace("        ($/GFX/Unit/" + truck + ", 41),\n", "").Replace("        ($/GFX/Unit/" + truck + ", 41),\r\n", "");
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.False(game.Units.Single(unit => unit.Descriptor == truck).HasDeckNumber);
        var mod = new Mod { Name = "My mod" };
        mod.UnitDeckNumbers[truck] = 16000;

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog(), unitName: _ => "TRUCK");
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, files));

        Assert.Equal(["TRUCK", "Edit"], rules.Select(rule => (string?)rule?["Kind"] == "Group" ? (string?)rule?["Name"] : (string?)rule?["Kind"]));
        Assert.Equal(16000, exported.Units.Single(unit => unit.Descriptor == truck).DeckNumber);
        // the game's own numbers are left as they are
        Assert.Equal(3, exported.Units.Single(unit => unit.Descriptor == Tank).DeckNumber);
    }

    [Fact]
    public void Deleting_a_number_for_deck_codes_or_making_it_editable_lets_go_of_it_and_nothing_else()
    {
        const string building = "Descriptor_Unit_YS_Doomsday";
        var mod = new Mod { Name = "My mod" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5 });
        mod.UnitDeckNumbers[building] = 16004;
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        JsonNode NumberRule() => ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules
            .Single(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == building && (string?)rule?["Kind"] == "Edit")!;

        ArmoryPresets.TakeBack(mod, [], [NumberRule()]);
        Assert.Empty(mod.UnitDeckNumbers);
        Assert.Single(mod.Units);

        mod.UnitDeckNumbers[building] = 16004;
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        ArmoryPresets.MakeEditable(mod, [], NumberRule());
        ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        Assert.Empty(mod.UnitDeckNumbers);
        Assert.Single(mod.Units);
        Assert.Equal(building, (string?)NumberRule()[DivisionChangeRules.ArmoryKey]![UnitChangeRules.UnitKey]);
        Assert.False(ArmoryPresets.IsLocked(NumberRule()));
    }

    [Fact]
    public void A_deck_number_rule_keeps_its_units_name_while_the_name_cannot_be_found()
    {
        const string drone = "Descriptor_Unit_Other_Mods_Drone_US";
        var mod = new Mod { Name = "My mod" };
        mod.UnitDeckNumbers[drone] = 16004;
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        void Update(Func<string, string> nameOf) => ArmoryPresets.Update(mod, [], new TextCatalog(), nameOf, part => part.ToString(), gameUnits: [tank]);
        string? Heading() => (string?)ArmoryPresets.RulesOf(mod)[0]?["Name"];

        Update(_ => "DRONE");
        Assert.Equal("DRONE", Heading());
        // the mod with the unit is off: the Armory gives its descriptor for a name
        Update(unit => unit);
        Assert.Equal("DRONE", Heading());
        Update(_ => "DRONE 2");
        Assert.Equal("DRONE 2", Heading());
    }

    [Fact]
    public void A_run_leaves_out_the_numbers_of_units_no_file_makes_and_the_mod_keeps_them()
    {
        const string absent = "Descriptor_Unit_Other_Mods_Drone_US", present = "Descriptor_Unit_YS_Doomsday";
        var mod = new Mod { Name = "My mod" };
        mod.UnitDeckNumbers[absent] = 16004;
        mod.UnitDeckNumbers[present] = 16005;
        ArmoryPresets.AddDeckNumberRules(mod, new TextCatalog(), _ => "UNIT", "Units");
        JsonArray Run() => [.. ArmoryPresets.RulesOf(mod).Select(rule => rule?.DeepClone())];
        static List<string?> Numbered(JsonArray rules) => [.. rules.Where(rule => (string?)rule?["Kind"] == "Edit").Select(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey])];

        JsonArray without = Run();
        int before = without.Count;
        Assert.Single(ArmoryPresets.LeaveOutDeckNumbers(without, new HashSet<string> { present }));
        Assert.Equal(before - 1, without.Count);
        Assert.Equal([present], Numbered(without));
        // with the other mod on, both are written, with the numbers they had
        JsonArray with = Run();
        Assert.Empty(ArmoryPresets.LeaveOutDeckNumbers(with, new HashSet<string> { present, absent }));
        Assert.Equal([absent, present], Numbered(with));
        Assert.Equal(16004, mod.UnitDeckNumbers[absent]);
        // one made editable is the user's: it stays, and the check of the export says what it names is missing
        ArmoryPresets.MakeEditable(mod, [], ArmoryPresets.RulesOf(mod).First(rule => (string?)rule?["Kind"] == "Edit" && (string?)rule[DivisionChangeRules.ArmoryKey]?[UnitChangeRules.UnitKey] == absent)!);
        Assert.Contains(absent, Numbered(Run()));
        JsonArray byHand = Run();
        Assert.Empty(ArmoryPresets.LeaveOutDeckNumbers(byHand, new HashSet<string> { present }));
    }

    [Fact]
    public void Numbers_given_at_export_get_the_rules_the_Armory_would_make_once_and_leave_the_other_presets_alone()
    {
        const string building = "Descriptor_Unit_YS_Doomsday";
        var mod = new Mod { Name = "My mod" };
        mod.Presets.Add(new ModPreset { Name = "By hand", Rules = [new JsonObject { ["Name"] = "kept", ["Kind"] = "Edit" }] });
        mod.UnitDeckNumbers[building] = 16004;

        ArmoryPresets.AddDeckNumberRules(mod, new TextCatalog(), _ => "DOOMSDAY", "Units");
        ArmoryPresets.AddDeckNumberRules(mod, new TextCatalog(), _ => "DOOMSDAY", "Units");
        JsonArray added = ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules;
        ArmoryPresets.Update(mod, [], new TextCatalog(), _ => "DOOMSDAY", part => part.ToString());

        Assert.Equal("kept", (string?)mod.Presets[0].Rules.Single()?["Name"]);
        Assert.Equal(["Group", "Edit"], added.Select(rule => (string?)rule?["Kind"]));
        Assert.Contains("16004", added[1]!["Actions"]![0]!["Value"]!.ToString());
        Assert.Equal(added.ToJsonString(), ArmoryPresets.Of(mod, ArmoryPart.Units)!.Rules.ToJsonString());
    }

    [Fact]
    public void The_numbers_for_deck_codes_a_mod_gives_are_kept_in_its_file_its_backup_and_its_copies()
    {
        var mod = new Mod { Name = "My mod" };
        mod.Presets.Add(new ModPreset { Name = "Rules" });
        mod.UnitDeckNumbers["Descriptor_Unit_YS_Doomsday"] = 16004;
        mod.UnitDeckNumbers["Descriptor_Unit_YC_Oracle"] = 16001;

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "My mod.json").Single();
        Mod restored = ModFiles.Read(ModFiles.BackupText([mod]), "backup.json").Single();
        Mod copy = mod.DeepCopy();
        copy.UnitDeckNumbers.Clear();

        Assert.Equal(mod.UnitDeckNumbers, read.UnitDeckNumbers);
        Assert.Equal(mod.UnitDeckNumbers, restored.UnitDeckNumbers);
        Assert.Equal(2, mod.UnitDeckNumbers.Count);
    }

    [Fact]
    public void A_mods_units_are_kept_in_its_file_and_its_copies()
    {
        var mod = new Mod { Name = "My mod" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", Nation = "US", DeckNumber = 5, Cost = 120, Stealth = 1.5 });

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "My mod.json").Single();
        Mod copy = mod.DeepCopy();
        copy.Units[0].Cost = 10;

        Assert.Equal(mod.Units[0].ToJson().ToJsonString(), read.Units[0].ToJson().ToJsonString());
        Assert.Equal(120, mod.Units[0].Cost);
        Assert.Null(read.Units[0].Strength);
    }

    [Fact]
    public void A_mod_file_cannot_make_an_export_copy_write_files_outside_its_places()
    {
        using var temp = new TemporaryFolder();
        string pictures = Path.Combine(temp.Path, "Pictures");
        Directory.CreateDirectory(pictures);
        string picture = Path.Combine(pictures, "own.png");
        File.WriteAllBytes(picture, [1, 2, 3]);
        string secret = Path.Combine(temp.Path, "secret.txt");
        File.WriteAllText(secret, "not for a mod");
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = Tank, Name = "HUNTER", DeckNumber = 5, PictureFile = picture });
        JsonArray rules = UnitChangeRules.For(mod, [tank], new TextCatalog());
        string gameData = Path.Combine(temp.Path, "Export", "GameData");
        string exportedFile = Path.Combine(gameData, "UserInterface", "Textures", "ButtonTexturesUnites.ndf");
        JsonNode pictureRule = rules.First(rule => rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PictureFileKey] is not null)!;
        JsonObject armory = (JsonObject)pictureRule[DivisionChangeRules.ArmoryKey]!;

        // a picture outside the app's picture folders is not copied into the mod
        armory[DivisionChangeRules.PictureFileKey] = secret;
        DivisionExtras.Outcome outcome = DivisionExtras.CopyPictures(rules, exportedFile, [pictures], "no {path}", "missing {path}");
        Assert.Equal((0, "missing " + secret), (outcome.Pictures, outcome.Problem));
        Assert.Empty(DivisionExtras.PictureFiles(rules, [pictures]));

        // a path leading out of GameData is not written
        armory[DivisionChangeRules.PictureFileKey] = picture;
        armory[DivisionChangeRules.PicturePathKey] = "../../secret.txt";
        Assert.Equal(0, DivisionExtras.CopyPictures(rules, exportedFile, [pictures], "no {path}", "missing {path}").Pictures);
        Assert.Equal("not for a mod", File.ReadAllText(secret));
    }

    // ---- changes to the game's own units ----

    [Fact]
    public void A_squads_soldiers_reach_the_files_on_their_own_and_a_strength_change_leaves_them_alone()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        string unitFile = files.Keys.Single(path => files[path].Contains("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),", StringComparison.Ordinal));
        files[unitFile] = files[unitFile].Replace("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),",
            "TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),\n                TInfantrySquadModuleDescriptor( SoldierCount = 6 ),", StringComparison.Ordinal);
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.Equal(6, game.Units.First(unit => unit.Descriptor == Tank).Soldiers);

        var stronger = new Mod { Name = "Stronger" };
        stronger.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Strength = 12 });
        Unit onlyStrength = Read(zip, RunOnEachFile(UnitChangeRules.For(stronger, game.Units, new TextCatalog()), files)).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal((12.0, 6), (onlyStrength.Strength, onlyStrength.Soldiers));

        var bigger = new Mod { Name = "Bigger" };
        var edit = new UnitEdit { Descriptor = Tank, Soldiers = 8 };
        bigger.UnitEdits.Add(edit);
        Unit written = Read(zip, RunOnEachFile(UnitChangeRules.For(bigger, game.Units, new TextCatalog()), files)).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal((10.0, 8), (written.Strength, written.Soldiers));
        Assert.Equal(8, edit.Apply(game.Units.First(unit => unit.Descriptor == Tank)).Soldiers);
        Assert.Equal("SoldierCount", UnitChanges.FileNameOf(UnitField.Soldiers, GameTitle.Warno));

        Mod read = ModFiles.Read(ModFiles.ExportText(bigger), "Bigger.json").Single();
        Assert.Equal(8, read.UnitEdits.Single().Soldiers);
    }

    [Fact]
    public void A_supply_units_supply_reaches_the_files_with_a_decimal_point_and_other_units_have_none()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        string unitFile = files.Keys.Single(path => files[path].Contains("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),", StringComparison.Ordinal));
        files[unitFile] = files[unitFile].Replace("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),",
            "TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),\n                TSupplyModuleDescriptor( SupplyDescriptor = $/GFX/Weapon/StandardSupply SupplyCapacity = 2000.0 SupplyPriority = 4 ),", StringComparison.Ordinal);
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.Equal(2000.0, game.Units.First(unit => unit.Descriptor == Tank).Supply);
        Assert.All(game.Units.Where(unit => unit.Descriptor != Tank), unit => Assert.Null(unit.Supply));

        var more = new Mod { Name = "More supply" };
        var edit = new UnitEdit { Descriptor = Tank, Supply = 3500 };
        more.UnitEdits.Add(edit);
        List<ChangedFile> changed = RunOnEachFile(UnitChangeRules.For(more, game.Units, new TextCatalog()), files);
        Assert.Contains("SupplyCapacity = 3500.0", changed.Single().Text);
        Assert.Equal(3500.0, Read(zip, changed).Units.Single(unit => unit.Descriptor == Tank).Supply);
        Assert.Equal("SupplyCapacity", UnitChanges.FileNameOf(UnitField.Supply, GameTitle.Warno));
        Assert.Equal(3500, ModFiles.Read(ModFiles.ExportText(more), "More.json").Single().UnitEdits.Single().Supply);
    }

    [Fact]
    public void A_units_forward_deploy_reaches_the_files_and_units_without_it_have_none()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        string unitFile = files.Keys.Single(path => files[path].Contains("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),", StringComparison.Ordinal));
        files[unitFile] = files[unitFile].Replace("TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),",
            "TBaseDamageModuleDescriptor( MaxPhysicalDamages = 10 ),\n                TDeploymentShiftModuleDescriptor( DeploymentShiftGRU = 2473.49823322 ),", StringComparison.Ordinal);
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.Equal(2473.49823322, game.Units.First(unit => unit.Descriptor == Tank).ForwardDeploy);
        Assert.All(game.Units.Where(unit => unit.Descriptor != Tank), unit => Assert.Null(unit.ForwardDeploy));

        var further = new Mod { Name = "Further" };
        further.UnitEdits.Add(new UnitEdit { Descriptor = Tank, ForwardDeploy = 3000 });
        List<ChangedFile> changed = RunOnEachFile(UnitChangeRules.For(further, game.Units, new TextCatalog()), files);
        Assert.Contains("DeploymentShiftGRU = 3000.0", changed.Single().Text);
        Assert.Equal(3000.0, Read(zip, changed).Units.Single(unit => unit.Descriptor == Tank).ForwardDeploy);
        Assert.Equal("DeploymentShiftGRU", UnitChanges.FileNameOf(UnitField.ForwardDeploy, GameTitle.Warno));
        Assert.Equal(3000.0, ModFiles.Read(ModFiles.ExportText(further), "Further.json").Single().UnitEdits.Single().ForwardDeploy);
    }

    [Fact]
    public void A_units_specialties_reach_the_files_as_the_whole_list_given_and_an_empty_list_clears_them()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.Equal(["_smoke_launcher", "leader"], game.Units.First(unit => unit.Descriptor == Tank).Specialties);

        var mod = new Mod { Name = "Specialties" };
        var edit = new UnitEdit { Descriptor = Tank, Specialties = ["_leader", "_resolute", "_smoke_launcher"] };
        mod.UnitEdits.Add(edit);
        Unit written = Read(zip, RunOnEachFile(UnitChangeRules.For(mod, game.Units, new TextCatalog()), files)).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal(["_leader", "_resolute", "_smoke_launcher"], written.Specialties);
        Assert.Equal(written.Specialties, edit.Apply(game.Units.First(unit => unit.Descriptor == Tank)).Specialties);
        Assert.Contains(UnitField.Specialties, edit.FieldsGiven());
        // the strength and the rest of the unit are left alone
        Assert.Equal(game.Units.First(unit => unit.Descriptor == Tank).Strength, written.Strength);

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "Specialties.json").Single();
        Assert.Equal(["_leader", "_resolute", "_smoke_launcher"], read.UnitEdits.Single().Specialties);

        var none = new Mod { Name = "None" };
        none.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Specialties = [] });
        Unit cleared = Read(zip, RunOnEachFile(UnitChangeRules.For(none, game.Units, new TextCatalog()), files)).Units.Single(unit => unit.Descriptor == Tank);
        Assert.Empty(cleared.Specialties);
        Assert.Null(ModFiles.Read(ModFiles.ExportText(new Mod { Name = "Kept", UnitEdits = { new UnitEdit { Descriptor = Tank, Strength = 9 } } }), "Kept.json").Single().UnitEdits.Single().Specialties);
    }

    [Fact]
    public void The_specialties_are_read_with_their_names_pictures_and_hints_and_grouped()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        files["Generated/UserInterface/UnitSpecialties.ndf"] = """
            UnitSpecialties is TUnitSpecialtiesContainer
            (
                Descriptors = MAP
                [
                    ( "_leader", TUnitSpecialtyDescriptor ( SpecialtyTextureName = "Texture_Speciality_Icon_cmd" SpecialtyHintTitleToken = "TANKNAME" ShowAsFilterInShowroom = False ) ),
                    ( "tank_A", TUnitSpecialtyDescriptor ( SpecialtyTextureName = "Texture_Speciality_Icon_A" ShowAsFilterInShowroom = False ) ),
                    ( "infantry", TUnitSpecialtyDescriptor ( SpecialtyTextureName = "Texture_Speciality_Icon_missing" ) ),
                ]
            )
            """;
        files["Generated/UserInterface/Textures/SpecialityIconTextures.ndf"] = """
            Texture_Speciality_Icon_cmd is TUIResourceTexture
            (
                FileName = "GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/cmd.png"
            )
            Texture_Speciality_Icon_A is TUIResourceTexture
            (
                FileName = "GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/A.png"
            )
            """;
        GameFileWriters.BaseZip(zip, files);
        IReadOnlyList<UnitSpecialty> specialties = Read(zip).Specialties;
        Assert.Equal(["_leader", "tank_A", "infantry"], specialties.Select(specialty => specialty.Name));
        Assert.Equal("M1 TANK", specialties[0].Title);
        Assert.Equal("GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/cmd.png", specialties[0].PictureSource);
        // no title in the texts: the name made readable; no texture file known: no picture
        Assert.Equal(("tank A", "infantry", (string?)null), (specialties[1].Title, specialties[2].Title, specialties[2].PictureSource));
        Assert.Equal([SpecialtyGroup.Trait, SpecialtyGroup.Grade, SpecialtyGroup.Role], specialties.Select(specialty => specialty.Group));
        Assert.Equal("['_leader', 'tank_A']", UnitChangeRules.SpecialtiesListText(["_leader", "tank_A"]));
    }

    [Fact]
    public void Soldiers_take_a_whole_number_of_1_or_more()
    {
        var squad = new Unit { Descriptor = "Descriptor_Unit_Squad_US", Name = "SQUAD", Soldiers = 6 };
        EditableStat soldiers = EditableStat.Of(UnitField.Soldiers)!;
        Assert.Equal(1, soldiers.ValueOf("1", squad, null));
        Assert.Equal(12, soldiers.ValueOf("12", squad, null));
        Assert.Null(soldiers.ValueOf("0", squad, null));
        Assert.Null(soldiers.ValueOf("2.5", squad, null));
        Assert.True(soldiers.IsOneOrMore);
    }

    [Fact]
    public void An_autonomy_takes_whole_seconds_of_1_or_more()
    {
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Autonomy = 575 };
        EditableStat autonomy = EditableStat.Of(UnitField.Autonomy)!;
        Assert.Equal(1150, autonomy.ValueOf("1150", tank, null));
        Assert.Null(autonomy.ValueOf("0", tank, null));
        Assert.Null(autonomy.ValueOf("575.5", tank, null));
        Assert.Equal("FuelMoveDuration", UnitChanges.FileNameOf(UnitField.Autonomy, GameTitle.Warno));
        Assert.Equal("FuelMoveDuration", UnitChanges.FileNameOf(UnitField.Autonomy, GameTitle.SteelDivision2));
    }

    [Fact]
    public void A_change_to_a_game_unit_reaches_the_files_as_the_Armory_shows_it_and_leaves_the_rest_of_the_unit_alone()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        string picture = Path.Combine(temp.Path, "own.png");
        File.WriteAllBytes(picture, [1, 2, 3]);
        var edit = new UnitEdit { Descriptor = Tank, Name = "BIG TANK", Nation = "UK", Side = "NATO", Cost = 150, SideArmor = 3, Vision = 2500.5, PictureFile = picture };
        mod.UnitEdits.Add(edit);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit tank = game.Units.First(unit => unit.Descriptor == Tank);
        Unit written = exported.Units.Single(unit => unit.Descriptor == Tank);
        Assert.Equal(Describe(edit.Apply(tank)), Describe(written));
        Assert.Equal((150.0, "UK", tank.Strength, tank.Armor with { Sides = 3 }), (written.Cost, written.Nation, written.Strength, written.Armor));
        Assert.Equal(tank.Weapons.Select(weapon => weapon.Name), written.Weapons.Select(weapon => weapon.Name));
        // its own picture under a texture name of its own, never the game's picture's
        Assert.Equal("GameData:/Assets/2D/Interface/Common/UnitsIcons/NATO/EZ_Unit_Tank_US.png", written.PictureSource);
        Assert.Contains("\"" + UnitChangeRules.NameToken(Tank) + "\";\"BIG TANK\"", DivisionExtras.WithNames("", rules).Text);
        // the other units are as the game has them
        Assert.All(game.Units.Where(unit => unit.Descriptor != Tank),
            unit => Assert.Equal(Describe(unit), Describe(exported.Units.Single(each => each.Descriptor == unit.Descriptor))));
    }

    [Fact]
    public void A_unit_added_as_a_copy_of_a_changed_one_is_copied_with_the_changes()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        UnitCatalog game = Read(zip);
        var mod = new Mod { Name = "My mod" };
        var edit = new UnitEdit { Descriptor = Tank, Strength = 12 };
        mod.UnitEdits.Add(edit);
        var copy = new ModUnit { Descriptor = ModUnit.NewDescriptor("Tank two", "US", []), MadeFrom = Tank, IsDuplicate = true, Name = "TANK TWO" };
        mod.Units.Add(copy);

        JsonArray rules = UnitChangeRules.For(mod, game.Units, new TextCatalog());
        UnitCatalog exported = Read(zip, RunOnEachFile(rules, Files()));

        Unit changedTank = edit.Apply(game.Units.First(unit => unit.Descriptor == Tank));
        Unit written = exported.Units.Single(unit => unit.Descriptor == copy.Descriptor);
        Assert.Equal(Describe(copy.Apply(changedTank)), Describe(written));
        Assert.Equal(12.0, written.Strength);
    }

    [Fact]
    public void A_change_set_back_to_the_games_values_changes_nothing_and_makes_no_rule()
    {
        var mod = new Mod { Name = "My mod" };
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        UnitEdit.For(mod, Tank).Give(UnitField.Cost, 90);
        Assert.Single(mod.UnitEdits);

        UnitEdit.For(mod, Tank).Give(UnitField.Cost, null);
        Assert.Empty(UnitChangeRules.For(mod, [tank], new TextCatalog()));
        UnitEdit.LetGoOfIfEmpty(mod, Tank);

        Assert.Empty(mod.UnitEdits);
    }

    [Fact]
    public void Deleting_a_changes_rule_gives_the_unit_back_as_the_game_has_it_and_make_editable_keeps_it_by_hand()
    {
        var tank = new Unit { Descriptor = Tank, Name = "TANK", Side = "NATO", Nation = "US" };
        Mod Changed()
        {
            var mod = new Mod { Name = "My mod" };
            mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Cost = 90 });
            ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
            return mod;
        }

        Mod deleted = Changed();
        JsonArray rules = ArmoryPresets.Of(deleted, ArmoryPart.Units)!.Rules;
        Assert.Equal(["TANK", "Edit"], rules.Select(rule => (string?)rule?["Kind"] == "Group" ? (string?)rule?["Name"] : (string?)rule?["Kind"]));
        Assert.Equal("TANK: Units.Rule.Changed", (string?)rules[1]!["Name"]);
        ArmoryPresets.TakeBack(deleted, [], [rules[1]]);
        Assert.Empty(deleted.UnitEdits);

        Mod editable = Changed();
        ArmoryPresets.MakeEditable(editable, [], ArmoryPresets.Of(editable, ArmoryPart.Units)!.Rules[1]!);
        ArmoryPresets.Update(editable, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: [tank]);
        Assert.Empty(editable.UnitEdits);
        Assert.DoesNotContain(ArmoryPresets.Of(editable, ArmoryPart.Units)!.Rules, ArmoryPresets.IsLocked);
    }

    [Fact]
    public void A_mods_changes_to_game_units_are_kept_in_its_file_and_its_copies()
    {
        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, Name = "BIG TANK", Cost = 120, Stealth = 1.5 });

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "My mod.json").Single();
        Mod copy = mod.DeepCopy();
        copy.UnitEdits[0].Cost = 10;

        Assert.Equal(mod.UnitEdits[0].ToJson().ToJsonString(), read.UnitEdits[0].ToJson().ToJsonString());
        Assert.Equal(120, mod.UnitEdits[0].Cost);
        Assert.Null(read.UnitEdits[0].Strength);
    }

    [Fact]
    public void A_changed_value_is_marked_with_the_changes_rule_and_a_value_other_rules_changed_keeps_theirs()
    {
        var game = new Unit { Descriptor = Tank, Name = "TANK", Cost = 100, Strength = 10 };
        var byRules = new Unit { Descriptor = Tank, Name = "TANK", Cost = 100, Strength = 14 };
        var edit = new UnitEdit { Descriptor = Tank, Cost = 150 };
        Unit shown = edit.Apply(byRules);

        UnitChanges changes = UnitChanges.None.WithEdited("My mod", [(game, shown, [.. edit.FieldsChanged()], "TANK: changed")]);

        UnitChange change = changes.Of(shown)!;
        Assert.Equal([new RuleOfMod("My mod", "TANK: changed")], change.RulesFor(UnitField.Cost));
        Assert.True(change.Changed(UnitField.Strength));
        Assert.False(change.Changed(UnitField.Speed));
        Assert.Equal(100.0, change.Game!.Cost);
    }

    [Fact]
    public void A_new_unit_takes_the_values_the_mod_gives_its_model_and_keeps_its_own()
    {
        var edit = new UnitEdit { Descriptor = Tank, Cost = 300, Speed = 80, Role = "armor" };
        var made = new ModUnit { Descriptor = "Descriptor_Unit_EZ_New_US", MadeFrom = Tank, Name = "New", Cost = 250 };

        made.TakeWhereKept(edit);

        Assert.Equal(250, made.Cost);
        Assert.Equal(80, made.Speed);
        Assert.Equal("armor", made.Role);
        Assert.Null(made.Strength);
    }

    /// <summary>A value the Unit pane lets one change that no rule writes would be kept in the mod and left out of the export without a word.</summary>
    [Fact]
    public void EveryValueTheArmoryChangesIsWrittenForBothGames()
    {
        // Steel Division 2's units have neither, so the pane shows neither
        string[] notInSteelDivision = [UnitField.ForwardDeploy, UnitField.Soldiers];
        foreach (GameTitle title in new[] { GameTitle.Warno, GameTitle.SteelDivision2 })
        {
            foreach (string field in EditableStat.All.Select(stat => stat.Field).Append(UnitField.Specialties))
            {
                if (title == GameTitle.SteelDivision2 && notInSteelDivision.Contains(field)) continue;
                var unit = new Unit { Descriptor = Tank, Name = "Tank", File = "UniteDescriptor.ndf" };
                var edit = new UnitEdit { Descriptor = Tank };
                if (field == UnitField.Specialties) edit.Specialties = ["_leader"];
                else edit.Give(field, 1);
                var mod = new Mod { Game = title, UnitEdits = [edit] };
                Assert.True(UnitChangeRules.For(mod, [unit], new TextCatalog()).Any(rule => rule?["Actions"] is JsonArray { Count: > 0 }), title.Name + ": " + field);
            }
        }
    }

    /// <summary>
    /// A copy starts from its unit as the mod leaves it, so what the unit's specialties did to it is not done to the
    /// copy twice, nor left on a copy that does not have them.
    /// </summary>
    [Theory]
    [InlineData(null, 2, "Choc,Choc_feedback")]
    [InlineData("_hard", 2, "Choc,Choc_feedback")]
    [InlineData("_hard,_dear", 2, "Choc,Choc_feedback,IFV")]
    [InlineData("_dear", 1, "IFV")]
    [InlineData("_dear", 1, "resolute,IFV", "resolute")]
    [InlineData(null, 2, "resolute,Choc,Choc_feedback", "resolute")]
    [InlineData("", 1, "resolute", "resolute")]
    [InlineData("", 1, "")]
    public void ACopyOfAUnitWithSpecialtiesOfTheModsOwnHasItsOwnSpecialtiesOnly(string? given, double times, string abilities, string? ofTheGame = null)
    {
        Dictionary<string, string> files = Files();
        if (ofTheGame is not null)
        {
            string units = files.Keys.Single(path => path.EndsWith("UniteDescriptor.ndf", StringComparison.Ordinal));
            string text = files[units];
            int list = text.IndexOf("ModulesDescriptors", text.IndexOf(Tank, StringComparison.Ordinal), StringComparison.Ordinal);
            files[units] = text.Insert(text.IndexOf('[', list) + 1, "\n" + SpecialtyAbilities.Module([ofTheGame]) + ",");
        }
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        var mod = new Mod
        {
            Specialties =
            [
                new ModSpecialty { Name = "_hard", Title = "Hard", Values = [new SpecialtyValue(UnitField.Cost, SpecialtyValue.Multiply, 2)], Abilities = ["Choc"] },
                new ModSpecialty { Name = "_dear", Title = "Dear", Values = [new SpecialtyValue(UnitField.Cost, SpecialtyValue.Add, 10)], Abilities = ["IFV"] },
            ],
            UnitEdits = [new UnitEdit { Descriptor = Tank, Specialties = ["_hard"], Speed = 33 }],
            Units = [new ModUnit { Descriptor = "Descriptor_Unit_EZ_Copy_US", Name = "Copy", MadeFrom = Tank, Specialties = given?.Split(',', StringSplitOptions.RemoveEmptyEntries) }],
        };
        double start = game.Units.Single(unit => unit.Descriptor == Tank).Cost!.Value;
        double expected = (start + (given?.Contains("_dear") == true ? 10 : 0)) * times;
        UnitCatalog made = Read(zip, RunOnEachFile(UnitChangeRules.For(mod, game.Units, new TextCatalog()), files));
        Unit copy = made.Units.Single(unit => unit.Descriptor == "Descriptor_Unit_EZ_Copy_US");
        Assert.Equal(33, copy.Speed);
        Assert.Equal(expected, copy.Cost);
        Assert.Equal(abilities, string.Join(",", copy.Abilities ?? []));
        string written = RunOnEachFile(UnitChangeRules.For(mod, game.Units, new TextCatalog()), files).Single(file => file.Text.Contains("EZ_Copy_US is") || file.Text.Contains("DefaultSkillList")).Text;
        Assert.InRange(System.Text.RegularExpressions.Regex.Count(written, "TCapaciteModuleDescriptor"), 1, 2);
    }
}
