using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The Armory presets: each part's changes in its own preset, and deleting their rules on the Rules tab taking the
/// Armory changes back.
/// </summary>
public class ArmoryPresetsTests
{
    private const string Armored = "Descriptor_Deck_Division_US_Armored_multi";

    private static readonly BattlegroupCard Tank = new("Descriptor_Unit_Tank_US", 0, null);

    private static List<Division> Game() =>
    [
        new()
        {
            Descriptor = Armored, Name = "Armored", RuleName = Armored + "_Rule", IsForMultiplayer = true, EmblemTexture = "T", ActivationPoints = 50,
            Summary = "The game's",
            Battlegroup = new Battlegroup { Descriptor = "Descriptor_Deck_US_Armored_multi", Name = "Game's battlegroup", Cards = [Tank] },
        },
    ];

    private static void Update(Mod mod, List<Division> game) => ArmoryPresets.Update(mod, game, new TextCatalog(), unit => unit, part => part.ToString());

    private static List<JsonNode?> RulesFor(Mod mod, string change) =>
        [.. ArmoryPresets.RulesOf(mod).Where(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == change)];

    private static List<string> Kinds(ModPreset preset) => [.. preset.Rules.Select(rule => (string?)rule?["Kind"] ?? "")];

    [Fact]
    public void Each_part_keeps_its_own_rules_under_its_own_copy_of_the_division_heading()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = 70);
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [Tank, Tank]);
        Update(mod, game);

        ModPreset divisions = ArmoryPresets.Of(mod, ArmoryPart.Divisions)!;
        ModPreset battlegroups = ArmoryPresets.Of(mod, ArmoryPart.Battlegroups)!;
        Assert.Equal(["Group", "Edit"], Kinds(divisions));
        Assert.Equal(["Group", "Edit"], Kinds(battlegroups));
        Assert.Equal("Armored", (string?)battlegroups.Rules[0]!["Name"]);
        Assert.Equal(ArmoryPart.Battlegroups, DivisionChangeRules.PartOf(battlegroups.Rules[1]));
        Assert.Null(ArmoryPresets.Of(mod, ArmoryPart.Units));
        Assert.Equal([divisions, battlegroups], ArmoryPresets.AllOf(mod));
    }

    [Fact]
    public void A_part_whose_changes_are_all_taken_back_loses_its_preset()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = 70);
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [Tank, Tank]);
        Update(mod, game);

        ArmoryPresets.TakeBack(mod, game, RulesFor(mod, "Battlegroup"));
        Update(mod, game);

        Assert.Null(ArmoryPresets.Of(mod, ArmoryPart.Battlegroups));
        Assert.NotNull(ArmoryPresets.Of(mod, ArmoryPart.Divisions));
    }

    [Fact]
    public void A_mod_saved_with_one_Armory_preset_has_its_battlegroup_rules_moved_to_their_own()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [Tank, Tank]);
        Update(mod, game);
        // as a mod file from before the Armory had parts reads: one preset, marked FromArmory only
        JsonNode file = JsonNode.Parse(ModFiles.ExportText(mod))!;
        ((JsonObject)file["Presets"]![0]!).Remove("ArmoryPart");
        Mod old = ModFiles.Read(file.ToJsonString(), "old.json").Single();
        Assert.Equal(ArmoryPart.Divisions, old.Presets.Single().ArmoryPart);
        Assert.True(ArmoryPresets.HasRulesOutOfPlace(old));

        Update(old, game);

        Assert.False(ArmoryPresets.HasRulesOutOfPlace(old));
        Assert.Equal(ArmoryPart.Battlegroups, old.Presets.Single().ArmoryPart);
    }

    [Fact]
    public void An_Armory_preset_keeps_its_part_in_the_mod_file()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupCards = [Tank, Tank]);
        Update(mod, game);

        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "mod.json").Single();

        Assert.Equal(ArmoryPart.Battlegroups, read.Presets.Single().ArmoryPart);
    }

    [Fact]
    public void A_new_division_already_in_the_divisions_given_is_listed_once()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], [], GameTitle.Warno);
        // the divisions as read while the mod was on as another mod's: its new division is there already
        List<Division> read = DivisionChanges.Apply(game, mod);

        List<Division> shown = DivisionChanges.Apply(read, mod);

        Assert.Single(shown, division => division.Descriptor == added);
        Assert.Equal(game.Count(division => division.IsForMultiplayer) + 1, shown.Count);
    }

    [Fact]
    public void Deleting_a_new_divisions_battlegroup_rules_empties_its_battlegroup_and_keeps_the_division()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], [], GameTitle.Warno);
        DivisionChanges.ChangeDetails(mod, game, added, change => change.BattlegroupCards = [Tank]);
        Update(mod, game);

        ArmoryPresets.TakeBack(mod, game, [.. ArmoryPresets.Of(mod, ArmoryPart.Battlegroups)!.Rules]);
        Update(mod, game);

        Assert.Single(mod.Divisions);
        Assert.NotNull(ArmoryPresets.Of(mod, ArmoryPart.Divisions));
        Assert.Null(ArmoryPresets.Of(mod, ArmoryPart.Battlegroups));
    }

    [Fact]
    public void Deleting_a_change_rule_gives_the_game_division_that_value_back_and_keeps_its_other_changes()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.ActivationPoints = 70);
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.Summary = "Mine");
        Update(mod, game);

        ArmoryPresets.TakeBack(mod, game, RulesFor(mod, "Summary"));
        Update(mod, game);

        Division shown = DivisionChanges.Apply(game, mod).Single();
        Assert.Equal("The game's", shown.Summary);
        Assert.Equal(70, shown.ActivationPoints);
        Assert.Empty(RulesFor(mod, "Summary"));
        Assert.NotEmpty(RulesFor(mod, "Points"));
    }

    [Fact]
    public void Deleting_any_rule_of_a_new_division_deletes_the_division_and_the_preset_with_nothing_left()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.AddNew(mod, game, "Test Brigade", game[0], [], GameTitle.Warno);
        Update(mod, game);

        ArmoryPresets.TakeBack(mod, game, RulesFor(mod, "New").Take(1));
        Update(mod, game);

        Assert.Empty(mod.Divisions);
        Assert.False(ArmoryPresets.HasAny(mod));
    }

    /// <summary>Decks.ndf as the game has it: one deck per division, each a descriptor of its own.</summary>
    private static readonly string Decks = """
        export Descriptor_Deck_US_Armored_multi is TDeckDescriptor
        (
            DeckDivision = $/GFX/Division/Descriptor_Deck_Division_US_Armored_multi
            DeckName = "ARMOREDBG"
            DeckPackList = [ ~/Descriptor_Deck_Pack_Tank_US_1_1 ]
        )
        export Descriptor_Deck_US_Airborne_multi is TDeckDescriptor
        (
            DeckDivision = $/GFX/Division/Descriptor_Deck_Division_US_Airborne_multi
            DeckName = "AIRBORNEBG"
            DeckPackList = [ ~/Descriptor_Deck_Pack_Squad_US_1_1 ]
        )

        """.ReplaceLineEndings("\n");

    [Fact]
    public void A_game_divisions_battlegroup_disabled_leaves_the_deck_out_and_enabled_again_comes_back_as_it_was()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupName = "Mine");

        DivisionChanges.SetBattlegroupOff(mod, Armored, true);
        Update(mod, game);

        Assert.Null(DivisionChanges.Apply(game, mod).Single().Battlegroup);
        JsonNode remove = Assert.Single(RulesFor(mod, "BattlegroupOff"))!;
        Assert.Equal("Remove", (string?)remove["Kind"]);
        Assert.Equal("Decks.ndf", (string?)remove[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey]);
        Assert.Contains("Descriptor_Deck_US_Armored_multi", remove["Conditions"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(RulesFor(mod, "BattlegroupName"));
        // run on Decks.ndf, it takes the deck out and leaves the others
        var engine = new NdfEngine();
        engine.Load(Decks);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(new JsonArray(remove.DeepClone())), new RunOptions());
        Assert.DoesNotContain("Descriptor_Deck_US_Armored_multi", result.Text);
        Assert.Contains("Descriptor_Deck_US_Airborne_multi", result.Text);
        Assert.Equal(1, result.Edits);
        // kept in the mod file
        Mod read = ModFiles.Read(ModFiles.ExportText(mod), "mod.json").Single();
        Assert.True(read.Divisions.Single().BattlegroupOff);

        DivisionChanges.SetBattlegroupOff(mod, Armored, false);
        Update(mod, game);

        Assert.Equal("Mine", DivisionChanges.Apply(game, mod).Single().Battlegroup!.Name);
        Assert.Empty(RulesFor(mod, "BattlegroupOff"));
    }

    [Fact]
    public void Deleting_a_game_divisions_battlegroup_forgets_the_mods_changes_and_its_rule_taken_back_enables_it()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        DivisionChanges.ChangeDetails(mod, game, Armored, change => change.BattlegroupName = "Mine");

        DivisionChanges.DeleteBattlegroup(mod, Armored);
        Update(mod, game);

        ModDivision entry = mod.Divisions.Single();
        Assert.True(entry.BattlegroupOff);
        Assert.Equal("", entry.BattlegroupName);
        Assert.Null(DivisionChanges.Apply(game, mod).Single().Battlegroup);

        ArmoryPresets.TakeBack(mod, game, RulesFor(mod, "BattlegroupOff"));

        Assert.Empty(mod.Divisions);
    }

    [Fact]
    public void Deleting_a_new_divisions_battlegroup_takes_its_cards_name_and_rules_away()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddNew(mod, game, "Lancers", game[0], [Tank.Unit], GameTitle.Warno);
        DivisionChanges.ChangeDetails(mod, game, added, change => { change.BattlegroupCards = [Tank]; change.BattlegroupName = "Lancer BG"; });
        Update(mod, game);
        Assert.NotEmpty(ArmoryPresets.Of(mod, ArmoryPart.Battlegroups)?.Rules ?? []);

        DivisionChanges.DeleteBattlegroup(mod, added);
        Update(mod, game);

        ModDivision entry = mod.Divisions.Single();
        Assert.False(entry.BattlegroupOff);
        Assert.Null(entry.BattlegroupCards);
        Assert.Null(DivisionChanges.Apply(game, mod).Single(division => division.Descriptor == added).Battlegroup);
        Assert.Null(ArmoryPresets.Of(mod, ArmoryPart.Battlegroups));
    }

    [Fact]
    public void A_new_division_whose_number_the_game_took_gets_a_free_one_and_its_rule_writes_it()
    {
        List<Division> game = Game();
        var mod = new Mod { Name = "Test" };
        string added = DivisionChanges.AddNew(mod, game, "Old Brigade", game[0], ["Descriptor_Unit_Tank_US"], GameTitle.Warno);
        string kept = DivisionChanges.AddNew(mod, game, "Kept Brigade", game[0], ["Descriptor_Unit_Tank_US"], GameTitle.Warno);
        // numbered before new divisions started at 1000; the game update gave 453 to a division of its own
        ModDivision old = mod.Divisions.First(division => division.Descriptor == added);
        old.DeckNumber = 453;
        mod.Divisions.First(division => division.Descriptor == kept).DeckNumber = 1000;
        Update(mod, game);

        var gameNumbers = new Dictionary<int, string> { [452] = Armored, [453] = "Descriptor_Deck_Division_US_26th_Inf_multi" };
        var moved = Assert.Single(ArmoryPresets.MoveClashingDivisionNumbers(gameNumbers, [mod], new TextCatalog()));

        Assert.Equal((added, 453, 1001), (moved.Division.Descriptor, moved.Was, moved.Now));
        Assert.Equal(1001, old.DeckNumber);
        List<string> values = [.. ArmoryPresets.RulesOf(mod).SelectMany(Actions)
            .Where(action => (string?)action?["Target"] == "DivisionIds").Select(action => (string?)action?["Value"] ?? "")];
        Assert.Contains(values, value => value.EndsWith("(" + added + ", 1001)", StringComparison.Ordinal));
        Assert.DoesNotContain(values, value => value.Contains(", 453)", StringComparison.Ordinal));
        // nothing clashes now
        Assert.Empty(ArmoryPresets.MoveClashingDivisionNumbers(gameNumbers, [mod], new TextCatalog()));

        static IEnumerable<JsonNode?> Actions(JsonNode? rule) =>
            (rule?["Actions"] as JsonArray ?? []).Concat((rule?["Rules"] as JsonArray ?? []).SelectMany(Actions));
    }
}
