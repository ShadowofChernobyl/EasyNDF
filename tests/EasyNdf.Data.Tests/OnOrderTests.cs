using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The buttons of abilities that start on order: where each goes, and the order panel's menu and the in-battle
/// interface's resources, written after the abilities with every mod's buttons in the menu once.
/// </summary>
public class OnOrderTests
{
    private const string Resources = """
        UIInGameResource is TUISpecificInGameResources
        (
            Handler = $/UI/ResourcesHandler/InGameResourcesHandler
            ViewDescriptors = MAP
            [
                ("Chat", UIChat(PanelColorStyle = "Panel")), // the chat ) of a battle
                ("Beacon", ~/UIBeacon),
                ("Info", UIInfo()),
            ]
            CommonHUDResources          = ~/InGameHUDResource
            HUDResource                 = ~/InGameHUDResource
            CubeActionResources         = ~/TacticCubeActionResources
        )

        Width is 320.0

        """;

    private const string Menus = """
        TacticCubeActionResources is TUICommonCubeActionResources
        (
            CubeActionMenuDescriptor = ~/CubeAction_Menu_Ordres_Tactic
        )

        // If several actions are available for a slot, the last one is displayed
        CubeAction_Menu_Ordres_Tactic is TCubeActionMenuDescriptor
        (
            CubeActionName               = "Ordres_default"
            CubeActionContent            = MAP[
                ( 0, [ CubeAction_Order_Stop ] ),
                ( 2, [
                        ~/CubeAction_Order_ShootOnPositionSmoke,
                        ~/CubeAction_Order_ShootDefensiveSmoke,
                     ]),
                ( 5, [
                        ~/CubeAction_Order_UnloadAtPosition,
                     ]),
                ( 8, [ CubeAction_Order_UnloadFromTransport ] ),
                ( 11, [ CubeAction_Order_Sell ] ),
            ]
        )
        """;

    private const string Messages = """
        FeedbackMessage_OnUnitDestroyed                 is 0
        FeedbackMessage_OnIFV                           is 93

        export Generated_DispatchedMessageType_Enum is TDispatchedMessageType
        (
            Values = [
                "FeedbackMessage_OnUnitDestroyed",
                "FeedbackMessage_OnIFV",
            ]
        )

        """;

    private const string Abilities = """
        export Capacite_Choc is TCapaciteDescriptor
        (
            Name = "Choc"
        )

        """;

    private static ModAbility Ability(string name, int spot = 0, string starts = ModAbility.Order) => new()
    {
        Name = name, Title = name, Starts = starts, ButtonSpot = spot, TargetEffects = [new AbilityEffect("Kill")],
    };

    private static Mod ModWith(params ModAbility[] abilities) => new()
    {
        Name = "Test", Abilities = [.. abilities],
        Specialties = [.. abilities.Select(ability => new ModSpecialty { Name = "_" + ability.Name, Title = ability.Name, Abilities = [ability.AbilityName] })],
    };

    private static Unit UnitWith(string name, SpecialOrders orders, params string[] specialties) => new() { Descriptor = name, Name = name, SpecialOrders = orders, Specialties = specialties };

    private static JsonArray Rules(Mod mod, params Unit[] units) => AbilityChangeRules.For(mod, "Abilities", (what, ability) => what + " " + ability, units);

    /// <summary>The mods' rules for a file made as the export makes them, and run on it.</summary>
    private static string Run(string file, string text, params JsonArray[] mods)
    {
        List<JsonArray> rules = [.. mods.Select(mod => DivisionChangeRules.ForFile(mod, file))];
        Assert.Null(OnOrder.Fill(rules, OnOrder.ExportedNames([]), Resources, Menus, Messages));
        foreach (JsonArray each in rules)
        {
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(each), new RunOptions());
            Assert.Equal("", result.ParseError);
            text = result.Text!;
        }
        return string.Join(" ", text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void AnAbilityThatStartsOnItsOwnNeedsNoInterfaceFiles()
    {
        JsonArray rules = Rules(ModWith(Ability("a", starts: "Auto")));
        Assert.False(OnOrder.AnyIn(rules));
        Assert.DoesNotContain(rules, rule => rule?["Armory"]?["OrderButton"] is not null);
    }

    [Fact]
    public void TheMenuAndTheResourcesComeAfterTheAbilitiesWithTheButtonsLastInTheirSlots()
    {
        string text = Run(AbilityChangeRules.AbilitiesFile, Abilities, Rules(ModWith(Ability("a", 2), Ability("b", 3))));
        Assert.Contains("( 5, [ $/UI/Components/CubeAction_Order_UnloadAtPosition, ~/EZ_Button_EZ_a ] )", text);
        Assert.Contains("( 8, [ $/UI/Components/CubeAction_Order_UnloadFromTransport, ~/EZ_Button_EZ_b ] )", text);
        Assert.Contains("( 2, [ $/UI/Components/CubeAction_Order_ShootOnPositionSmoke, $/UI/Components/CubeAction_Order_ShootDefensiveSmoke ] )", text);
        Assert.Contains("Descriptor = ~/Capacite_EZ_a", text);
        Assert.Contains("CubeActionResources = ~/EZ_CubeActions", text);
        Assert.Contains("CubeActionMenuDescriptor = ~/EZ_OrderMenu", text);
        Assert.Contains("HUDResource = $/UI/Components/InGameHUDResource", text);
        Assert.Contains("(\"Chat\", $/UI/Components/EZ_View_0)", text);
        Assert.Contains("(\"Info\", $/UI/Components/EZ_View_1)", text);
        Assert.Contains("(\"Beacon\", $/UI/Components/EZ_UIBeacon)", text);
        Assert.True(text.IndexOf("Capacite_EZ_b is", StringComparison.Ordinal) < text.IndexOf("EZ_Button_EZ_a is", StringComparison.Ordinal));
    }

    [Fact]
    public void TheResourcesLeaveTheirOwnFileAndNamesTakeTheirPlace()
    {
        string text = Run(OnOrder.ResourcesFile, Resources, Rules(ModWith(Ability("a"))));
        Assert.DoesNotContain("TUISpecificInGameResources", text);
        Assert.Contains("Width is 320.0", text);
        Assert.Contains("export EZ_View_0 is UIChat(PanelColorStyle = \"Panel\")", text);
        Assert.Contains("export EZ_View_1 is UIInfo()", text);
        Assert.Contains("export EZ_UIBeacon is ~/UIBeacon", text);
        // it has a name for other files already, in its own: generation stops on a second one
        Assert.DoesNotContain("InGameHUDResource", text);
        Assert.DoesNotContain("EZ_TacticCubeActionResources", text);
    }

    [Fact]
    public void TheMessageOfTheOrderGetsTheNextNumber()
    {
        string text = Run(OnOrder.MessagesFile, Messages, Rules(ModWith(Ability("a"))));
        Assert.Contains("FeedbackMessage_OnUseCapaciteOrder is 94", text);
        Assert.Contains("\"FeedbackMessage_OnIFV\", \"FeedbackMessage_OnUseCapaciteOrder\"", text);
    }

    [Fact]
    public void TwoModsShareOneMenu()
    {
        JsonArray one = Rules(ModWith(Ability("a", 2))), two = Rules(ModWith(Ability("b", 2)));
        string text = Run(AbilityChangeRules.AbilitiesFile, Abilities, one, two);
        Assert.Single(text.Split("EZ_OrderMenu is").Skip(1));
        Assert.Single(text.Split("TUISpecificInGameResources").Skip(1));
        Assert.Contains("~/EZ_Button_EZ_a, ~/EZ_Button_EZ_b ] )", text);
        Assert.Single(Run(OnOrder.ResourcesFile, Resources, one, two).Split("export EZ_UIBeacon").Skip(1));
        Assert.Single(Run(OnOrder.MessagesFile, Messages, one, two).Split("OnUseCapaciteOrder is").Skip(1));
    }

    [Fact]
    public void ATextMadeEditableStaysAsTheUserHasItAndIsMadeWhileItIsEmpty()
    {
        JsonArray rules = Rules(ModWith(Ability("EZ_hold")), UnitWith("A", SpecialOrders.None, "_EZ_hold"));
        List<JsonNode> made = [.. rules.OfType<JsonNode>().Where(OnOrder.IsMadeAtExport)];
        Assert.Equal(3, made.Count);
        foreach (JsonNode rule in made) rule[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.LockedKey] = false;
        made[0]["Params"]!["Text"] = "typed by hand";

        Assert.Null(OnOrder.Fill([rules], OnOrder.ExportedNames([]), Resources, Menus, Messages));

        Assert.Equal("typed by hand", (string?)made[0]["Params"]!["Text"]);
        Assert.All(made.Skip(1), rule => Assert.NotEqual("", (string?)rule["Params"]!["Text"]));
    }

    [Fact]
    public void AFileWithoutThePanelIsNamed()
    {
        Assert.Equal(OnOrder.MenusFile, OnOrder.Fill([DivisionChangeRules.ForFile(Rules(ModWith(Ability("a"))), AbilityChangeRules.AbilitiesFile)], OnOrder.ExportedNames([]), Resources, "", Messages));
        Assert.Equal(OnOrder.ResourcesFile, OnOrder.Fill([DivisionChangeRules.ForFile(Rules(ModWith(Ability("a"))), OnOrder.ResourcesFile)], OnOrder.ExportedNames([]), "", Menus, Messages));
    }

    [Fact]
    public void TheButtonsTextsGoToTheInterfacesDictionaryAndNotToTheUnits()
    {
        ModAbility ability = Ability("a");
        (ability.Title, ability.ButtonTip) = ("Take Over", "Takes one.");
        JsonArray rules = ArmoryFileAndTextRules.With(Rules(ModWith(ability)), Game.GameTitle.Warno);
        Assert.Equal(["TAKE OVER", "Takes one."], DivisionExtras.ArmoryTextsOf(rules, "INTERFACE_INGAME.csv").Select(text => text.Text));
        Assert.Empty(DivisionExtras.ArmoryTextsOf(rules));
        ability.ButtonText = "Seize";
        Assert.Contains(DivisionExtras.ArmoryTextsOf(Rules(ModWith(ability)), "INTERFACE_INGAME.csv"), text => text.Text == "SEIZE");
    }

    [Fact]
    public void AnAutomaticButtonGoesWhereItsUnitsHaveNoOrderAndNoOtherButton()
    {
        Mod mod = ModWith(Ability("a"), Ability("b"));
        Unit truck = UnitWith("T", SpecialOrders.UnloadAtPosition | SpecialOrders.Unload | SpecialOrders.Smoke, "_a"), tank = UnitWith("K", SpecialOrders.None, "_b");
        IReadOnlyDictionary<string, int> spots = OnOrder.SpotsOf(mod, [truck, tank]);
        Assert.Equal(4, spots["a"]);
        Assert.Equal(2, spots["b"]);
        // on one unit, they are kept apart
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "K", Specialties = ["_a", "_b"] });
        spots = OnOrder.SpotsOf(mod, [truck, tank]);
        Assert.NotEqual(spots["a"], spots["b"]);
        // a chosen one stays
        mod.Abilities[0].ButtonSpot = 3;
        Assert.Equal(3, OnOrder.SpotsOf(mod, [truck, tank])["a"]);
    }

    [Fact]
    public void AUnitGetsACopyOfItsListWithTheAbilitysOrderWhenItHasNone()
    {
        Unit On(string name, SpecialOrders orders) => new() { Descriptor = name, Name = name, OrderList = "Orders_" + name, SpecialOrders = orders, Specialties = ["_a"] };
        JsonArray rules = Rules(ModWith(Ability("a")), On("T", SpecialOrders.Sell), On("K", SpecialOrders.UseAbility), UnitWith("N", SpecialOrders.None));
        string text = Run(OnOrder.OrdersFile, "Orders_T is [EOrderType/Stop]\nOrders_K is [EOrderType/UseCapacite]\n", rules);
        Assert.Equal("Orders_T is [EOrderType/Stop] Orders_T_EZ_a is [EOrderType/Stop, EOrderType/UseCapacite] Orders_K is [EOrderType/UseCapacite]", text);
        // one whose units all have it needs no rule
        Assert.Empty(DivisionChangeRules.ForFile(Rules(ModWith(Ability("a")), On("K", SpecialOrders.UseAbility)), OnOrder.OrdersFile));
    }

    [Fact]
    public void EachUnitNamesTheListThatFitsItsAbilities()
    {
        Unit tank = new() { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", Side = "NATO", Nation = "US", File = "TacticalUnits.ndf", OrderList = "Orders_T", Specialties = ["_old"] };
        Mod mod = ModWith(Ability("a"));
        List<string> ListsOf(string rule) => [.. UnitChangeRules.For(mod, [tank], new Languages.TextCatalog()).Where(each => (string?)each?["Kind"] == rule)
            .SelectMany(each => (JsonArray)each!["Actions"]!).Where(action => (string?)action?["Target"] is "ValidOrders" or "UnlockableOrders").Select(action => (string)action!["Value"]!)];

        // a new unit with the ability, made from one without: the game's unit keeps its list
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_New_US", MadeFrom = tank.Descriptor, Name = "NEW", DeckNumber = 5, Specialties = ["_a"] });
        Assert.Equal(["~/Orders_T_EZ_a", "~/Orders_T_EZ_a"], ListsOf("Clone"));
        Assert.Empty(ListsOf("Edit"));

        // the other way round: the copy has the game's list again, as the ability is taken out of it
        mod.Units[0].Specialties = ["_old"];
        mod.UnitEdits.Add(new UnitEdit { Descriptor = tank.Descriptor, Specialties = ["_old", "_a"] });
        Assert.Equal(["~/Orders_T_EZ_a", "~/Orders_T_EZ_a"], ListsOf("Edit"));
        Assert.Equal(["~/Orders_T", "~/Orders_T"], ListsOf("Clone"));
    }

    [Fact]
    public void WhatAButtonHidesOnAUnitIsFound()
    {
        Mod mod = ModWith(Ability("a", 3), Ability("b", 3));
        IReadOnlyDictionary<string, int> spots = OnOrder.SpotsOf(mod, []);
        Assert.Equal(SpecialOrders.Unload, Assert.Single(OnOrder.HiddenOn(UnitWith("T", SpecialOrders.Unload, "_a"), mod, spots)).Order);
        Assert.Empty(OnOrder.HiddenOn(UnitWith("T", SpecialOrders.Smoke, "_a"), mod, spots));
        Assert.Equal("a", Assert.Single(OnOrder.HiddenOn(UnitWith("T", SpecialOrders.None, "_a", "_b"), mod, spots)).Other?.Name);
    }

    [Fact]
    public void TheOrdersOfEachListAreRead()
    {
        Dictionary<string, IReadOnlyList<string>> orders = OnOrder.ReadOrders("""
            Descriptor_OrderAvailability_A is [EOrderType/Stop, EOrderType/Move]
            Descriptor_OrderAvailability_B is [EOrderType/ShootDefensiveSmoke, EOrderType/UnloadAtPosition, EOrderType/UnloadFromTransport]
            Descriptor_OrderAvailability_C is [EOrderType/Sell]
            """);
        Assert.Equal(["Stop", "Move"], orders["Descriptor_OrderAvailability_A"]);
        Assert.Equal(SpecialOrders.None, OnOrder.SpecialIn(orders["Descriptor_OrderAvailability_A"]));
        Assert.Equal(SpecialOrders.Smoke | SpecialOrders.UnloadAtPosition | SpecialOrders.Unload, OnOrder.SpecialIn(orders["Descriptor_OrderAvailability_B"]));
        Assert.Equal(SpecialOrders.Sell, OnOrder.SpecialIn(orders["Descriptor_OrderAvailability_C"]));
    }

    [Fact]
    public void NamesForOtherFilesAreFoundInTheInterfacesFiles() =>
        Assert.Equal(["B", "InGameHUDResource"], OnOrder.ExportedNames(["A is TX()\n  export B is TX()\n// export C is TX()\n"]).Order());

    [Fact]
    public void TheButtonSurvivesTheModFile()
    {
        ModAbility ability = Ability("a", 3);
        (ability.ButtonText, ability.ButtonTip) = ("Seize", "Tip.");
        ModAbility back = ModAbility.FromJson(ability.ToJson());
        Assert.Equal((3, "Seize", "Tip."), (back.ButtonSpot, back.ButtonText, back.ButtonTip));
    }
}
