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
/// The mod's division changes as rules: run on made-up division files, the files they give must read back as the
/// Armory shows the divisions.
/// </summary>
public class DivisionChangeRulesTests
{
    private const string Armored = "Descriptor_Deck_Division_US_Armored_multi";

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
            ]
        )
        """;

    private static Dictionary<string, string> Files() => new()
    {
        ["Generated/Gameplay/Decks/Divisions.ndf"] = DivisionReaderTests.WarnoDivisions,
        ["Generated/Gameplay/Decks/DivisionRules.ndf"] = DivisionReaderTests.WarnoDivisionRules,
        ["Generated/Gameplay/Decks/DivisionCostMatrix.ndf"] = DivisionReaderTests.WarnoCosts,
        ["Generated/Gameplay/Decks/DeckSerializer.ndf"] = DeckNumbers,
        ["Generated/UserInterface/Textures/DivisionTextures.ndf"] = DivisionReaderTests.WarnoEmblems,
        ["Generated/Gameplay/Decks/Decks.ndf"] = BattlegroupTests.Decks,
        ["Generated/Gameplay/Decks/DeckPacks.ndf"] = BattlegroupTests.DeckPacks,
    };

    private static List<Division> Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return DivisionReader.Read(files, GameTexts.FromPairs([]), []);
    }

    /// <summary>Runs the Armory presets' rules on each file, as the export does, and gives back the files it changed.</summary>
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

    private static string Describe(Division division) =>
        division.Descriptor + " " + division.ActivationPoints + " " + division.Country + " " + division.Side + " [" + string.Join(" ", division.Tags) + "] "
        + string.Join("; ", division.Costs.OrderBy(cost => cost.Key).Select(cost => cost.Key + "=" + string.Join(",", cost.Value))) + " | "
        + string.Join("; ", division.Units.Select(unit => unit.Unit + " " + unit.Cards + "x" + unit.UnitsPerCard + " " + unit.AvailableWithoutTransport
            + " [" + string.Join(",", unit.VeterancyMultipliers) + "] (" + string.Join(",", unit.Transports) + ")"));

    [Fact]
    public void Every_change_made_in_the_Armory_reaches_the_files_as_the_Armory_shows_it()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };

        // a game division changed in every way
        DivisionChanges.AddUnits(mod, game, Armored, ["Descriptor_Unit_Jeep_US"]);
        DivisionChanges.RemoveUnit(mod, game, Armored, "Descriptor_Unit_Rifles_US");
        DivisionUnit tank = game[0].Units[0];
        DivisionChanges.SetRule(mod, game, Armored, tank with
        {
            Cards = 8, VeterancyMultipliers = [1.0, 0.5, 0.25, 0.0], AvailableWithoutTransport = false, Transports = ["Descriptor_Unit_Truck_US"],
        });
        DivisionChanges.ChangeDetails(mod, game, Armored, change =>
        {
            change.ActivationPoints = 55;
            change.Costs = new() { ["Art"] = [1, 2, 2, 3, 3], ["Defense"] = [], ["Tanks"] = [1, 2] };
            change.Country = "UK";
            change.ListOrder = 7;
        });
        DivisionChanges.Rename(mod, game, Armored, "Iron Fist");
        // and a new one
        string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], ["Descriptor_Unit_Tank_US"], GameTitle.Warno);

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        List<Division> exported = Read(zip, RunOnEachFile(rules, Files()));
        List<Division> shown = DivisionChanges.Apply(game, mod);

        Division armored = exported.First(division => division.Descriptor == Armored);
        Assert.Equal(Describe(shown[0]), Describe(armored));
        Assert.Equal(DivisionChangeRules.NameToken(Armored), armored.NameToken);
        Assert.Equal(7.0, armored.ListOrder);

        Division brigade = exported.First(division => division.Descriptor == added);
        Assert.Equal(Describe(shown.First(division => division.Descriptor == added)), Describe(brigade));
        Assert.Equal(NewDivisionStart.FirstDeckNumber, brigade.DeckNumber);
        Assert.Equal((NewDivisionStart.WarnoPlaceholderType, ""), (brigade.TypeToken, brigade.EmblemTexture));
        Assert.Equal(DivisionChangeRules.NameToken(added), brigade.NameToken);
        // the game's division keeps its own unit list
        Assert.Contains(armored.Units, unit => unit.Unit == "Descriptor_Unit_Jeep_US");
    }

    [Fact]
    public void An_official_battlegroup_s_cards_order_and_name_reach_the_files_with_the_cards_the_game_lacks()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };
        var veteranTank = new BattlegroupCard("Descriptor_Unit_Tank_US", 2, null);
        var rifles = new BattlegroupCard("Descriptor_Unit_Rifles_US", 0, "Descriptor_Unit_Humvee_US");
        var tank = new BattlegroupCard("Descriptor_Unit_Tank_US", 1, null);
        DivisionChanges.ChangeDetails(mod, game, Armored, change =>
        {
            change.BattlegroupCards = [veteranTank, rifles, tank, veteranTank];
            change.BattlegroupName = "Iron Fist";
        });

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        List<ChangedFile> changed = RunOnEachFile(rules, Files());
        Battlegroup exported = Read(zip, changed).First(division => division.Descriptor == Armored).Battlegroup!;

        Assert.Equal([veteranTank, rifles, tank, veteranTank], exported.Cards);
        string token = DivisionChangeRules.TextToken(Armored, "battlegroup");
        Assert.Equal(token, exported.NameToken);
        // the one card the game lacks is added once, though the battlegroup has it twice
        Assert.Single(rules, rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == "DeckPacks.ndf");
        // the name goes into UNITS.csv under the deck's token
        Assert.Contains("\"" + token + "\";\"Iron Fist\"", DivisionExtras.WithNames("", rules).Text);
    }

    [Fact]
    public void A_new_division_gets_an_official_battlegroup_once_it_has_cards()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], ["Descriptor_Unit_Tank_US"], GameTitle.Warno);
        Assert.DoesNotContain(DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit),
            rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == "Decks.ndf");

        var card = new BattlegroupCard("Descriptor_Unit_Tank_US", 0, null);
        DivisionChanges.ChangeDetails(mod, game, added, change => change.BattlegroupCards = [card, card]);
        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        Division brigade = Read(zip, RunOnEachFile(rules, Files())).First(division => division.Descriptor == added);

        Assert.NotNull(brigade.Battlegroup);
        Assert.Equal(ModDivision.DeckDescriptorOf(added), brigade.Battlegroup.Descriptor);
        Assert.Equal([card, card], brigade.Battlegroup.Cards);
        // its name, made from the division's, goes into UNITS.csv under the deck's token
        Assert.Contains("\"" + DivisionChangeRules.TextToken(added, "battlegroup") + "\";", DivisionExtras.WithNames("", rules).Text);
    }

    [Fact]
    public void A_battlegroup_change_is_kept_in_the_mod_file_and_let_go_of_as_one()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };
        var card = new BattlegroupCard("Descriptor_Unit_Rifles_US", 2, "Descriptor_Unit_Bradley_US");
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [card]);

        ModDivision read = ModDivision.FromJson(mod.Divisions[0].ToJson());
        Assert.Equal([card], read.BattlegroupCards);
        Assert.Equal("", read.BattlegroupName);

        read.LetGoOf("Battlegroup", game[0]);
        Assert.True(read.ChangesNothing);
        // the game's own cards given back let the change go
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [.. game[0].Battlegroup!.Cards]);
        Assert.Empty(mod.Divisions);
    }

    [Fact]
    public void A_division_taken_out_stays_out_when_its_nation_and_type_change_too()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change =>
        {
            change.Country = "UK";
            change.TypeToken = "MECHANIZED";
        });
        DivisionChanges.Delete(mod, Armored);

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        Division armored = Read(zip, RunOnEachFile(rules, Files())).First(division => division.Descriptor == Armored);

        Assert.DoesNotContain("DEFAULT", armored.Tags);
        Assert.Contains("MECHANIZED", armored.Tags);
        Assert.DoesNotContain("ARMORED", armored.Tags);
    }

    [Fact]
    public void Every_rule_of_a_new_division_with_its_own_picture_changes_something()
    {
        List<Division> game = Read(WriteZip(out TemporaryFolder temp));
        using (temp)
        {
            var mod = new Mod { Name = "Test" };
            string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], ["Descriptor_Unit_Tank_US"], GameTitle.Warno);
            DivisionChanges.ChangeDetails(mod, game, added, change => change.EmblemFile = "C:/Pictures/Brigade.png");

            JsonArray rules = DivisionChangeRules.ForFile(DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit), "Divisions.ndf");
            var engine = new NdfEngine();
            engine.Load(Files()["Generated/Gameplay/Decks/Divisions.ndf"]);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(rules), new RunOptions());

            // a rule that changes nothing is listed as one that may not have run
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.Edits > 0, rule.Name + " changed nothing"));
        }
    }

    private static string WriteZip(out TemporaryFolder temp)
    {
        temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        return zip;
    }

    [Fact]
    public void A_detail_set_to_the_games_value_over_another_mods_is_kept_and_written()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        Division start = game.Single(division => division.Descriptor == Armored);
        // another mod that runs changes the emblem, the points and the name
        Division made = start with { EmblemTexture = "Texture_Division_Emblem__vide", EmblemSource = "x", ActivationPoints = start.ActivationPoints + 5, Name = "Other" };
        var mod = new Mod { Name = "Test" };

        DivisionChanges.ChangeDetails(mod, game, Armored, change => (change.EmblemTexture, change.EmblemSource) = (start.EmblemTexture, start.EmblemSource), made);
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = start.ActivationPoints, made);
        DivisionChanges.Rename(mod, game, Armored, start.Name, made);

        ModDivision entry = ModDivision.FromJson(mod.Divisions.Single().ToJson());
        Assert.Equal(["Emblem", "Name", "Points"], entry.AsGame.Order());
        Division shown = entry.Apply(made);
        Assert.Equal((start.EmblemTexture, start.EmblemSource, start.ActivationPoints, start.Name), (shown.EmblemTexture, shown.EmblemSource, shown.ActivationPoints, shown.Name));
        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        Assert.Equal(["Emblem", "Name", "Points"], rules.Select(rule => (string?)rule!["Armory"]?["Change"]).Where(change => change is not null).Distinct().Order());
        // it stays when another detail changes while the other mod is off, and goes with its rule
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ListOrder = 3, start);
        Assert.Equal(start.EmblemTexture, mod.Divisions.Single().EmblemTexture);
        mod.Divisions.Single().LetGoOf("Emblem", start);
        Assert.Null(mod.Divisions.Single().EmblemTexture);
        Assert.DoesNotContain("Emblem", mod.Divisions.Single().AsGame);
        // with nothing else changing it, the game's value is no change, as before
        var alone = new Mod { Name = "Alone" };
        DivisionChanges.ChangeDetails(alone, game, Armored, change => change.EmblemTexture = start.EmblemTexture, start);
        Assert.Empty(alone.Divisions);
    }

    [Fact]
    public void Reset_gives_the_games_values_over_what_another_mod_changes()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        Division start = game.Single(division => division.Descriptor == Armored);
        // another mod, run before, changes details and units; its rules are run on the files for real
        var other = new Mod { Name = "Other" };
        DivisionChanges.ChangeDetails(other, game, Armored, change => change.ActivationPoints = 70);
        DivisionChanges.Rename(other, game, Armored, "Other name");
        DivisionChanges.RemoveUnit(other, game, Armored, start.Units[0].Unit);
        DivisionChanges.SetRule(other, game, Armored, start.Units[^1] with { Cards = start.Units[^1].Cards + 3 });
        IReadOnlyList<ChangedFile> byOther = Run(other, game, []);
        Division made = Read(zip, byOther).Single(division => division.Descriptor == Armored);
        Assert.Contains("Units", ModDivision.Differences(start, made));

        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ListOrder = 99);
        DivisionChanges.Reset(mod, game, Armored, made);

        // as the Armory shows it, and as the files are after both mods
        Division shown = DivisionChanges.Apply([made], ModWithCopyOf(mod), null, game).Single();
        Assert.Empty(ModDivision.Differences(start, shown).Except(["Name", "Tags"]));
        Assert.Equal(start.Name, shown.Name);
        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);
        Assert.DoesNotContain("Units", ModDivision.Differences(start, exported));
        Assert.DoesNotContain("Points", ModDivision.Differences(start, exported));
        Assert.Equal(start.ListOrder, exported.ListOrder);
        // deleting its rule lets the units go; with nothing else changing the division, a reset leaves nothing
        mod.Divisions.Single().LetGoOf("Units", start);
        Assert.DoesNotContain("Units", mod.Divisions.Single().AsGame);
        DivisionChanges.Reset(mod, game, Armored, start);
        Assert.Empty(mod.Divisions);
    }

    /// <summary>The division as another mod, run before, leaves it with a unit put in, and the files then.</summary>
    private static (List<Division> Game, Division Made, IReadOnlyList<ChangedFile> Files) WithUnitOfAnotherMod(string zip, string unit, bool isStandout = false)
    {
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var other = new Mod { Name = "Other" };
        DivisionChanges.AddUnits(other, game, Armored, [unit]);
        if (isStandout) DivisionChanges.ChangeDetails(other, game, Armored, change => change.StandoutUnits = [unit]);
        IReadOnlyList<ChangedFile> files = Run(other, game, []);
        return (game, Read(zip, files).Single(division => division.Descriptor == Armored), files);
    }

    [Fact]
    public void A_unit_another_mod_put_in_a_division_is_in_it_once_when_its_cards_are_changed()
    {
        const string jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        (List<Division> game, Division made, IReadOnlyList<ChangedFile> byOther) = WithUnitOfAnotherMod(zip, jeep);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.SetRule(mod, game, Armored, made.Units.Single(unit => unit.Unit == jeep) with { Cards = 9 });

        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);
        Division shown = DivisionChanges.Apply([made], mod, null, game).Single();

        Assert.Equal(9, shown.Units.Single(unit => unit.Unit == jeep).Cards);
        Assert.Equal(Describe(shown), Describe(exported));
    }

    [Fact]
    public void A_signature_unit_another_mod_put_in_the_division_is_written()
    {
        const string jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        (List<Division> game, Division made, IReadOnlyList<ChangedFile> byOther) = WithUnitOfAnotherMod(zip, jeep);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.StandoutUnits = ["Descriptor_Unit_Tank_US", jeep], made);

        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);

        Assert.Equal(["Descriptor_Unit_Tank_US", jeep], DivisionChanges.Apply([made], mod, null, game).Single().StandoutUnits);
        Assert.Equal(["Descriptor_Unit_Tank_US", jeep], exported.StandoutUnits);
    }

    [Fact]
    public void A_unit_taken_out_is_no_signature_unit_when_another_mod_made_it_one()
    {
        const string jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        (List<Division> game, Division made, IReadOnlyList<ChangedFile> byOther) = WithUnitOfAnotherMod(zip, jeep, isStandout: true);
        Assert.Equal([jeep], made.StandoutUnits);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.RemoveUnit(mod, game, Armored, jeep, null, made);

        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);

        Assert.DoesNotContain(exported.Units, unit => unit.Unit == jeep);
        Assert.Empty(exported.StandoutUnits);
    }

    /// <summary>After the second the list was the game's again, which is not written: the other mod's stayed, with both units gone.</summary>
    [Fact]
    public void Two_signature_units_of_another_mod_taken_out_one_after_the_other_are_both_gone_from_the_list()
    {
        const string tank = "Descriptor_Unit_Tank_US", jeep = "Descriptor_Unit_Jeep_US", other = "Descriptor_Unit_Other_US";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var first = new Mod { Name = "Other" };
        DivisionChanges.AddUnits(first, game, Armored, [jeep, other]);
        DivisionChanges.ChangeDetails(first, game, Armored, change => change.StandoutUnits = [tank, jeep, other]);
        IReadOnlyList<ChangedFile> byOther = Run(first, game, []);
        Division made = Read(zip, byOther).Single(division => division.Descriptor == Armored);
        Assert.Equal([tank, jeep, other], made.StandoutUnits);
        var mod = new Mod { Name = "Test" };
        foreach (string unit in new[] { jeep, other }) DivisionChanges.RemoveUnit(mod, game, Armored, unit, null, made);

        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);

        Assert.Equal([tank], exported.StandoutUnits);
        Assert.Equal([tank], DivisionChanges.Apply([made], mod, null, game).Single().StandoutUnits);
    }

    [Fact]
    public void A_unit_taken_out_of_a_division_of_the_mods_own_is_added_again_at_once()
    {
        const string jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        (List<Division> game, _, _) = WithUnitOfAnotherMod(Path.Combine(temp.Path, "base.zip"), jeep);
        var mod = new Mod { Name = "Test" };
        string own = DivisionChanges.Duplicate(mod, game, Armored, "Mine", game.Single(division => division.Descriptor == Armored));
        // as when the division copied had a unit of another mod taken out
        DivisionChanges.EntryOf(mod, own)!.Removed.Add(jeep);
        Assert.Equal(1, DivisionChanges.AddUnits(mod, game, own, [jeep]));
        Assert.Contains(DivisionChanges.Apply(game, mod).Single(division => division.Descriptor == own).Units, unit => unit.Unit == jeep);
    }

    [Fact]
    public void The_games_signature_unit_taken_out_leaves_those_of_another_mod()
    {
        const string tank = "Descriptor_Unit_Tank_US", jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        (List<Division> game, Division made, IReadOnlyList<ChangedFile> byOther) = WithUnitOfAnotherMod(zip, jeep, isStandout: true);
        Assert.Contains(tank, game.Single(division => division.Descriptor == Armored).StandoutUnits);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.RemoveUnit(mod, game, Armored, tank, null, made);

        Division exported = Read(zip, Run(mod, game, byOther)).Single(division => division.Descriptor == Armored);

        Assert.Equal(DivisionChanges.Apply([made], mod, null, game).Single().StandoutUnits, exported.StandoutUnits);
        Assert.Equal([jeep], exported.StandoutUnits);
    }

    [Fact]
    public void A_unit_taken_out_is_added_again_once_the_mod_that_put_it_in_is_off()
    {
        const string jeep = "Descriptor_Unit_Jeep_US";
        using var temp = new TemporaryFolder();
        (List<Division> game, Division made, _) = WithUnitOfAnotherMod(Path.Combine(temp.Path, "base.zip"), jeep);
        Division start = game.Single(division => division.Descriptor == Armored);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.RemoveUnit(mod, game, Armored, jeep, null, made);
        // with the other mod on, it is back as that one has it: nothing is left to change
        Mod copy = ModWithCopyOf(mod);
        Assert.Equal(1, DivisionChanges.AddUnits(copy, game, Armored, [jeep], null, made));
        Assert.Empty(copy.Divisions);

        Assert.Equal(1, DivisionChanges.AddUnits(mod, game, Armored, [jeep], null, start));
        Assert.Contains(DivisionChanges.Apply(game, mod).Single(division => division.Descriptor == Armored).Units, unit => unit.Unit == jeep);
    }

    /// <summary>A mod whose divisions went through its mod file.</summary>
    private static Mod ModWithCopyOf(Mod mod)
    {
        var copy = new Mod { Name = mod.Name };
        copy.Divisions.AddRange(mod.Divisions.Select(each => each.Copy()));
        return copy;
    }

    /// <summary>The division files as a mod's division rules leave them, on the files as an earlier mod left them.</summary>
    private static List<ChangedFile> Run(Mod mod, List<Division> game, IReadOnlyList<ChangedFile> before)
    {
        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        var changed = new List<ChangedFile>();
        foreach ((string path, string text) in Files())
        {
            var engine = new NdfEngine();
            engine.Load(before.FirstOrDefault(file => file.Path == path)?.Text ?? text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile(rules, Path.GetFileName(path))), new RunOptions());
            Assert.Equal("", result.ParseError);
            changed.Add(new ChangedFile(path, result.Text!));
        }
        return changed;
    }

    [Fact]
    public void A_type_changed_alone_changes_the_type_tag_too()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, Files());
        List<Division> game = Read(zip);
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.TypeToken = "MECHANIZED");

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        Division armored = Read(zip, RunOnEachFile(rules, Files())).First(division => division.Descriptor == Armored);

        Assert.Equal(["DEFAULT", "US", "NATO", "MECHANIZED"], armored.Tags);
    }

    [Fact]
    public void Each_rule_names_its_file_and_is_locked_to_the_Armory()
    {
        var game = new List<Division>
        {
            new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, ActivationPoints = 50 },
        };
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = 60);

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);

        Assert.Equal(["Group", "Edit"], rules.Select(rule => (string?)rule!["Kind"]));
        Assert.All(rules, rule => Assert.True(DivisionChangeRules.IsFromArmory(rule)));
        Assert.Equal("Divisions.ndf", (string?)rules[1]![DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey]);
        Assert.Empty(DivisionChangeRules.ForFile(rules, "DivisionRules.ndf"));
    }

    [Fact]
    public void A_file_gets_only_the_group_headings_that_have_its_rules_under_them()
    {
        static JsonObject Group(string name) => new() { ["Name"] = name, ["Kind"] = "Group", ["Armory"] = new JsonObject { ["Shows"] = "Group" } };
        static JsonObject Rule(string name, string file, bool outOfGroup = false)
        {
            var rule = new JsonObject { ["Name"] = name, ["Kind"] = "Edit", ["Armory"] = new JsonObject { ["File"] = file } };
            if (outOfGroup) rule["OutOfGroup"] = true;
            return rule;
        }
        // as two parts' presets hold them: each division's heading in both, its rules for other files
        JsonNode?[] rules =
        [
            Group("Division A"), Rule("A unit list", "DivisionRules.ndf"),
            Group("Division B"), Rule("B unit list", "DivisionRules.ndf"),
            Rule("made editable", "WeaponDescriptor.ndf", outOfGroup: true),
            Group("Division A"), Rule("A deck", "Decks.ndf"),
            Group("New unit"), Rule("its weapons", "WeaponDescriptor.ndf"),
            Group("Division B"), Rule("B deck", "Decks.ndf"),
        ];

        JsonArray forWeapons = DivisionChangeRules.ForFile(rules, "WeaponDescriptor.ndf");

        // the heading put first for the rule outside every group, then the one group with a rule for the file
        Assert.Equal(["Divisions", "made editable", "New unit", "its weapons"], forWeapons.Select(rule => (string?)rule!["Name"]));
        Assert.Equal(["Division A", "A unit list", "Division B", "B unit list"],
            DivisionChangeRules.ForFile(rules, "DivisionRules.ndf").Select(rule => (string?)rule!["Name"]));
    }

    [Fact]
    public void Names_go_into_a_new_UNITS_csv_beside_its_other_lines_as_the_game_writes_them()
    {
        var game = new List<Division>
        {
            new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T" },
        };
        var mod = new Mod { Name = "Test" };
        DivisionChanges.Rename(mod, game, Armored, "Say \"Hi\"; now");
        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        string line = "\"" + DivisionChangeRules.NameToken(Armored) + "\";\"Say ''Hi'', now\"";

        (string text, int count) = DivisionExtras.WithNames("\"TOKEN\";\"REFTEXT\"\r\n\"OTHER\";\"Kept\"\r\n" + line.Replace("now", "then") + "\r\n", rules);

        // the line of the same token is replaced, the others kept
        Assert.Equal((1, "\"TOKEN\";\"REFTEXT\"\r\n\"OTHER\";\"Kept\"\r\n" + line + "\r\n"), (count, text));
        // an empty file gets the game's heading line
        Assert.Equal("\"TOKEN\";\"REFTEXT\"\r\n" + line + "\r\n", DivisionExtras.WithNames("", rules).Text);
        Assert.Contains(rules, DivisionExtras.NeedsNamesFile);
    }

    [Fact]
    public void Summary_and_history_texts_go_into_UNITS_csv_under_tokens_of_their_own()
    {
        var game = new List<Division>
        {
            new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T", SummaryToken = "SUMUS3AD", Summary = "The game's" },
        };
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.Summary = "Mine");
        string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], [], GameTitle.Warno);

        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);
        string csv = DivisionExtras.WithNames("", rules).Text;

        // the game division's summary under a token of its own, the game's left as it is
        Assert.Contains("\"" + DivisionChangeRules.TextToken(Armored, "summary") + "\";\"Mine\"", csv);
        Assert.DoesNotContain("SUMUS3AD", csv);
        // a new division's summary is its name, its history empty, and neither is the division's it was made from
        Assert.Contains("\"" + DivisionChangeRules.TextToken(added, "summary") + "\";\"Test Brigade\"", csv);
        Assert.Contains("\"" + DivisionChangeRules.TextToken(added, "history") + "\";\"\"", csv);
        Assert.Equal("", DivisionChanges.Apply(game, mod).First(division => division.Descriptor == added).History);
        // the game's text given again lets the change go
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.Summary = "The game's");
        Assert.Null(DivisionChanges.EntryOf(mod, Armored));
    }

    [Fact]
    public void Pictures_are_copied_into_the_export_folders_GameData()
    {
        using var temp = new TemporaryFolder();
        string gameData = Path.Combine(temp.Path, "Export", "GameData");
        string picture = Path.Combine(temp.Path, "mine.png");
        File.WriteAllBytes(picture, [1, 2, 3]);
        var game = new List<Division>
        {
            new() { Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T" },
        };
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.EmblemFile = picture);
        JsonArray rules = DivisionChangeRules.For(mod, game, new TextCatalog(), unit => unit);

        string divisionsFile = Path.Combine(gameData, "Generated", "Gameplay", "Decks", "Divisions.ndf");
        DivisionExtras.Outcome outcome = DivisionExtras.CopyPictures(rules, divisionsFile, [temp.Path], "no {path}", "missing {path}");

        Assert.Equal((1, "", 1), (outcome.Pictures, outcome.Problem, outcome.Emblems));
        Assert.True(File.Exists(Path.Combine(gameData, "Assets", "2D", "Interface", "UseOutGame", "Division", "Emblem", "US_Armored.png")));
        // outside a GameData folder, nothing is copied, and the problem says where
        Assert.Equal("no C:/Elsewhere/Divisions.ndf", DivisionExtras.CopyPictures(rules, "C:/Elsewhere/Divisions.ndf", [temp.Path], "no {path}", "missing {path}").Problem);
    }

    [Theory]
    [InlineData(@"E:\Mods\Test Mod\GameData\Generated\Gameplay\Decks\DivisionCostMatrix.ndf", true)]
    [InlineData(@"E:\Mods\Test Mod\GameData\Gameplay\Decks\DivisionCostMatrix.ndf", false)]
    [InlineData(@"C:\Mods\Mod.zip > GameData/Gameplay/Decks/DivisionCostMatrix.ndf", false)]
    [InlineData(@"C:\Desktop\DivisionCostMatrix.ndf", true)]
    [InlineData(@"E:\Steel Division 2\CommonData\Gameplay\Gfx\DivisionCostMatrix.ndf", false)]
    public void The_Armory_writes_only_to_a_game_folders_Generated_files(string source, bool writes)
    {
        // Steel Division 2 has a short DivisionCostMatrix.ndf outside Generated: a new division's costs added to it too were declared twice
        var entry = new EasyNdf.Data.FileList.FileEntry { Name = "DivisionCostMatrix.ndf", Source = source, Game = GameTitle.SteelDivision2 };
        Assert.Equal(writes, DivisionChangeRules.WritesTo(entry));
        // WARNO has one file of each name, wherever an update moves it
        entry.Game = GameTitle.Warno;
        Assert.True(DivisionChangeRules.WritesTo(entry));
    }

    [Fact]
    public void No_unit_is_added_to_a_Steel_Division_2_DLC_division()
    {
        // the game stops on a pack a mod adds to a DLC division: its DLC is the base game's, not the division's
        Assert.True(SteelDivisionDivisions.IsInDlc("Descriptor_Deck_Division_US_101st_Airborne_multi"));
        Assert.False(SteelDivisionDivisions.IsInDlc("Descriptor_Deck_Division_SOV_2CCharGd_multi"));
        var mod = new Mod();
        Assert.Equal(0, DivisionChanges.AddUnits(mod, [], "Descriptor_Deck_Division_US_101st_Airborne_multi", ["Descriptor_Unit_AB_Commander_UK"]));
        Assert.Empty(mod.Divisions);
    }

    [Fact]
    public void A_unit_added_to_a_division_comes_as_the_game_most_often_has_it_and_a_copy_as_its_model()
    {
        DivisionUnit Rule(string unit, int perCard, params string[] transports) =>
            new() { Unit = unit, Cards = 1, UnitsPerCardByPhase = [perCard, 0, 0], VeterancyMultipliers = [0, 0, 1.0], AvailableWithoutTransport = true, Transports = transports };
        Division Of(string name, params DivisionUnit[] units) => new() { Descriptor = name, Name = name, IsForMultiplayer = true, Units = units };
        List<Division> game =
        [
            Of("A", Rule("Descriptor_Unit_Commander_UK", 1, "Descriptor_Unit_Jeep_UK", "Descriptor_Unit_Truck_CMP")),
            Of("B", Rule("Descriptor_Unit_Commander_UK", 1, "Descriptor_Unit_Jeep_UK")),
            Of("C", Rule("Descriptor_Unit_Engineer_Ldr_US", 3, "Descriptor_Unit_Jeep_US")),
        ];
        // as common either way: the one with fewer transports
        Assert.Equal(["Descriptor_Unit_Jeep_UK"], DivisionChanges.RuleFor("Descriptor_Unit_Commander_UK", game).Transports);
        var mod = new Mod { Units = [new() { Descriptor = "Descriptor_Unit_EZ_Test_US", MadeFrom = "Descriptor_Unit_Engineer_Ldr_US" }] };
        DivisionUnit copy = DivisionChanges.RuleFor("Descriptor_Unit_EZ_Test_US", game, mod);
        Assert.Equal(("Descriptor_Unit_EZ_Test_US", 3), (copy.Unit, copy.UnitsPerCardByPhase[0]));
        // in no division, and no model: one unit in the first phase, as the game's commonest
        Assert.Equal([1, 0, 0], DivisionChanges.RuleFor("Descriptor_Unit_Nobody", game).UnitsPerCardByPhase);
    }

    [Fact]
    public void The_export_folder_column_shows_the_mod_and_the_last_folder()
    {
        Assert.Equal("Test Mod › Decks", EasyNdf.Data.FileList.FileListView.FolderName(@"E:\Steel Division 2\Mods\Test Mod\GameData\Generated\Gameplay\Decks\"));
        Assert.Equal("Test Mod", EasyNdf.Data.FileList.FileListView.FolderName(@"E:\Steel Division 2\Mods\Test Mod\GameData"));
        Assert.Equal("Test Mod › Gfx", EasyNdf.Data.FileList.FileListView.FolderName(@"E:\Steel Division 2\Mods\Test Mod\CommonData\Gameplay\Gfx"));
        Assert.Equal("Out", EasyNdf.Data.FileList.FileListView.FolderName(@"C:\Out"));
        Assert.Equal(@"C:\", EasyNdf.Data.FileList.FileListView.FolderName(@"C:\"));
        // the folder the file goes into: its export folder and the folders it was added from
        var row = new EasyNdf.Data.FileList.FileEntry { Name = "Divisions.ndf", Folder = "Gameplay/Decks", ExportFolder = @"E:\Mods\Test Mod\GameData\Generated" };
        Assert.Equal(@"E:\Mods\Test Mod\GameData\Generated\Gameplay\Decks", EasyNdf.Data.FileList.FileListView.FileFolderOf(row));
    }
}