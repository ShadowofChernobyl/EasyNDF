using EasyNdf.Data.Checks;

namespace EasyNdf.Data.Tests;

/// <summary>
/// What WARNO asks of its files together (LoadChecks), on small files that have it all: each test breaks one thing. Each
/// was tried on the game's own mod generation, one fault at a time, and those that only close it later in the game itself.
/// </summary>
public class LoadChecksTests
{
    private const string Units = "Generated/Gameplay/TacticalUnits.ndf", Weapons = "Generated/Gameplay/Gfx/WeaponDescriptor.ndf", Orders = "Generated/Gameplay/Gfx/OrderAvailability_Tactic.ndf",
        Ammunition = "Generated/Gameplay/Gfx/Ammunition.ndf", Rules = "Generated/Gameplay/Decks/DivisionRules.ndf", Divisions = "Generated/Gameplay/Decks/Divisions.ndf",
        Cards = "Generated/Gameplay/Decks/DeckPacks.ndf", Decks = "Generated/Gameplay/Decks/Decks.ndf", Numbers = "Generated/Gameplay/Decks/DeckSerializer.ndf",
        Vehicles = "Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf", Operators = "Gameplay/Gfx/Units/DepictionOperators.ndf", Buttons = "Generated/UserInterface/Textures/ButtonTexturesUnites.ndf", Flags = "Generated/UserInterface/Textures/DivisionTextures.ndf";

    private static string Tank(string name, string weapons, string tags = "\"Char\"", string more = "") => $$"""
        export Descriptor_Unit_{{name}} is TEntityDescriptor
        (
            DescriptorId = GUID:{0000000{{name.Length}}-0000-0000-0000-00000000000{{(name[^1] % 10)}}}
            ModulesDescriptors = [
                TTagsModuleDescriptor( TagSet = [ {{tags}} ] ),
                ~/SellModuleDescriptor,
                LooksModule( MimeticName = "{{name}}" ),
                $/GFX/Weapon/WeaponDescriptor_{{weapons}},
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 60 ),
                TLandMovementModuleDescriptor(),
                TAutoCoverModuleDescriptor(),
                TDamageModuleDescriptor( Armor = TResistanceTypeRTTI(Family=ResistanceFamily_blindage Index=2) ),
                ~/EffectApplierModuleDescriptor,
                TCapaciteModuleDescriptor( DefaultSkillList = [ $/GFX/EffectCapacity/Capacite_Choc, ] ),
                TOrderableModuleDescriptor( UnlockableOrders = ~/Descriptor_OrderAvailability_{{name}} ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ),
                TUnitUIModuleDescriptor( SpecialtiesList = [ 'armor' ] ButtonTexture = 'Texture_{{name}}' ),{{more}}
            ]
        )

        """;

    /// <summary>A tank, a squad riding in a truck, and a division and battlegroup with them.</summary>
    private static Dictionary<string, string> Game() => new(StringComparer.OrdinalIgnoreCase)
    {
        [Units] = Tank("Tank", "Tank") + Tank("Truck", "Tank", "\"Camion\"", "\n        TTransporterModuleDescriptor( TransportableTagSet = [ \"Infanterie\" ] ),")
            + Tank("Squad", "Squad", "\"Infanterie\"", "\n        TInfantrySquadModuleDescriptor( SoldierCount = 5 ),\n        TTransportableModuleDescriptor(),"),
        [Weapons] = """
            export WeaponDescriptor_Tank is TWeaponManagerModuleDescriptor
            (
                Salves = [ 40, 10 ]
                TurretDescriptorList = [ TTurretTwoAxisDescriptor( MountedWeaponDescriptorList = [
                    TMountedWeaponDescriptor( AmmoBoxIndex = 0 Ammunition = $/GFX/Weapon/Ammo_Gun TraitsToken = [ "KE" ] InterfaceWeaponTexture = "Texture_Gun" ),
                ] ) ]
            )
            export WeaponDescriptor_Squad is TWeaponManagerModuleDescriptor
            (
                Salves = [ 40 ]
                TurretDescriptorList = [ TTurretInfanterieDescriptor( MountedWeaponDescriptorList = [ TMountedWeaponDescriptor( Ammunition = $/GFX/Weapon/Ammo_Gun ) ] ) ]
            )
            """,
        [Ammunition] = "export Ammo_Gun is TAmmunitionDescriptor\n(\n    Arme = TDamageTypeRTTI(Family=DamageFamily_ap Index=3)\n)\n",
        ["Generated/Gameplay/Gfx/AmmunitionMissiles.ndf"] = "",
        [Orders] = "Descriptor_OrderAvailability_Tank is [EOrderType/Stop, EOrderType/Sell]\nDescriptor_OrderAvailability_Truck is [EOrderType/Stop]\nDescriptor_OrderAvailability_Squad is [EOrderType/UseCapacite]\n",
        ["Generated/Gameplay/Gfx/CapaciteList.ndf"] = "export Capacite_Choc is TCapaciteDescriptor( SelfEffect = ~/Effect )\nexport Capacite_Far is TCapaciteDescriptor( TargetEffect = ~/Effect )\n",
        ["Generated/Gameplay/Gfx/DamageResistance.ndf"] = "Table is TGameplayDamageResistanceContainer\n(\n    ResistanceFamilyCounts = [ (ResistanceFamily_blindage, 4) ]\n    DamageFamilyCounts = [ (DamageFamily_ap, 5) ]\n)\n",
        ["Gameplay/Unit/ModulesStandard.ndf"] = "EffectApplierModuleDescriptor is TEffectApplierModuleDescriptor()\nSellModuleDescriptor is TSellModuleDescriptor(AllowAutosell = True)\n",
        ["Gameplay/Unit/Tactic/ModulesStandard.ndf"] = "template LooksModule\n[\n    MimeticName : string,\n]\nis TVehicleApparenceModuleDescriptor\n(\n    MimeticName = <MimeticName>\n)\n",
        ["Gameplay/Unit/CriticalEffects.ndf"] = "",
        ["Generated/UserInterface/WeaponTraits.ndf"] = "WeaponTraits is TWeaponTraitsContainer( Descriptors = MAP [ ( \"KE\", TWeaponTraitDescriptor() ) ] )\n",
        ["Generated/UserInterface/UnitSpecialties.ndf"] = "UnitSpecialties is TUnitSpecialtiesContainer( Descriptors = MAP [ ( \"armor\", TUnitSpecialtyDescriptor() ) ] )\n",
        ["Generated/UserInterface/DivisionTypes.ndf"] = "Types is TDivisionTypeDescriptions( DivisionTypes = MAP [ ('ARMORED', 'Texture_Type') ] )\n",
        [Rules] = """
            Division_A_Rule is TDeckDivisionRule
            (
                UnitRuleList = [
                    TDeckUniteRule( UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Tank AvailableWithoutTransport = True MaxPackNumber = 2 NumberOfUnitInPack = 4 NumberOfUnitInPackXPMultiplier = [ 0.0, 1.0 ] ),
                    TDeckUniteRule( UnitDescriptor = $/GFX/Unit/Descriptor_Unit_Squad AvailableWithoutTransport = False AvailableTransportList = [ $/GFX/Unit/Descriptor_Unit_Truck ] MaxPackNumber = 1 NumberOfUnitInPack = 6 NumberOfUnitInPackXPMultiplier = [ 1.0, 0.5 ] ),
                ]
            )
            """,
        [Divisions] = "export Division_A is TDeckDivisionDescriptor\n(\n    MaxActivationPoints = 5\n    DivisionRule = Division_A_Rule\n    CostMatrix = Costs_A\n    TypeToken = \"ARMORED\"\n    StandoutUnits = [ $/GFX/Unit/Descriptor_Unit_Tank, $/GFX/Unit/Descriptor_Unit_Truck ]\n)\n",
        [Cards] = "Card_Tank is DeckPackDescriptor( Xp = 1 Unit = $/GFX/Unit/Descriptor_Unit_Tank Number = 1 )\nCard_Squad is DeckPackDescriptor( Unit = $/GFX/Unit/Descriptor_Unit_Squad Transport = $/GFX/Unit/Descriptor_Unit_Truck Number = 6 )\n",
        [Decks] = "export Deck_A is TDeckDescriptor\n(\n    DeckDivision = $/GFX/Division/Division_A\n    DeckPackList = [ ~/Card_Tank, ~/Card_Squad ]\n)\n",
        [Numbers] = "unnamed TDeckSerializerEntries\n(\n    DivisionIds = MAP [ (Division_A, 1) ]\n    UnitIds = MAP [ ($/GFX/Unit/Descriptor_Unit_Tank, 1), ($/GFX/Unit/Descriptor_Unit_Squad, 2), ($/GFX/Unit/Descriptor_Unit_Truck, 3) ]\n)\n",
        ["Generated/Gameplay/Decks/DivisionCostMatrix.ndf"] = "Costs_A is MAP\n[\n    (Factory/Tanks, [1, 1, 2]),\n]\n",
        [Vehicles] = "unnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Tank' )\nunnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Truck' )\n",
        [Operators] = "CommonTacticOperators is [\n    Shader_Selection,\n    Shader_Spotted,\n]\n",
        ["Gameplay/Gfx/Templates/TemplateDepiction.ndf"] = "template TacticVehicleDepictionRegistration\n[\n    BlackHoleKey : string,\n    Operators : LIST<TOperator>,\n]\nis UnitDepictionRegistration\n(\n    BlackHoleKey = <BlackHoleKey>\n"
            + "    DepictionDescriptor = TDepictionDescriptor( Operators = CommonTacticOperators + [ Reset ] + <Operators> SubDepictions = <SubDepictions> )\n)\n",
        ["Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf"] = "unnamed TUnitMimeticRegistration( UnitMimetics = MAP [ ('Squad', Look()) ] )\n",
        ["Generated/Gameplay/Gfx/Depictions/DepictionGhosts.ndf"] = "unnamed GhostVehicleDepictionRegistration( BlackHoleKey = \"Tank\" )\n",
        [Buttons] = "Bank is TBUCKToolAdditionalTextureBank( Textures = MAP [ (\"Texture_Tank\", A()), (\"Texture_Truck\", A()), (\"Texture_Squad\", A()), (\"Texture_Gun\", A()) ] )\n",
    };

    /// <summary>The problems once a file is changed, as one line each.</summary>
    private static string[] After(string file, string was, string now)
    {
        Dictionary<string, string> files = Game();
        Assert.Contains(was, files[file], StringComparison.Ordinal);
        files[file] = files[file].Replace(was, now, StringComparison.Ordinal);
        return Say(LoadChecks.FindNew(TextOf(files), TextOf(Game()), changed => changed == file));
    }

    /// <summary>A file these small ones leave out is there with nothing in it.</summary>
    private static Func<string, string?> TextOf(Dictionary<string, string> files) => place => files.GetValueOrDefault(place, "");

    private static string[] Say(IEnumerable<LoadProblem> problems) => [.. problems.Select(problem =>
        string.Join(" ", new[] { problem.Fault.ToString(), problem.In, problem.About, problem.Other, problem.Number == 0 && problem.Limit == 0 ? "" : problem.Number + "/" + problem.Limit }.Where(part => part != "")
            .Select(part => part.Replace("Descriptor_Unit_", "").Replace("ModuleDescriptor", ""))))];

    [Fact]
    public void Files_that_fit_together_have_no_problems() => Assert.Empty(LoadChecks.Find(TextOf(Game()), _ => true));

    [Theory]
    [InlineData("$/GFX/Weapon/WeaponDescriptor_Tank,\n        TGeneric", "$/GFX/Weapon/WeaponDescriptor_Squad,\n        TGeneric", "SquadWeapons Tank WeaponDescriptor_Squad", "SquadWeapons Truck WeaponDescriptor_Squad")]
    // what is missing is said once, though two others need it
    [InlineData("TLandMovementModuleDescriptor(),", "", "NeedsModule Tank TLandMovement TSell")]
    [InlineData("TGenericMovementModuleDescriptor( MaxSpeedInKmph = 60 ),", "", "NeedsModule Tank TGenericMovement TLandMovement")]
    [InlineData("~/SellModuleDescriptor,", "", "OrderNeedsModule Tank Sell TSell")]
    [InlineData("~/EffectApplierModuleDescriptor,", "", "AbilityNeedsModule Tank Capacite_Choc TEffectApplier", "AbilityNeedsModule Truck Capacite_Choc TEffectApplier")]
    [InlineData("MimeticName = \"Tank\"", "MimeticName = \"Panzer\"", "NoLook Tank Panzer")]
    [InlineData("SpecialtiesList = [ 'armor' ] ButtonTexture = 'Texture_Tank'", "SpecialtiesList = [ 'none' ] ButtonTexture = 'Texture_None'", "UnknownSpecialty Tank none", "NoPicture Tank Texture_None")]
    [InlineData("Index=2", "Index=5", "LevelOutOfRange Tank ResistanceFamily_blindage 5/4")]
    [InlineData("TransportableTagSet = [ \"Infanterie\" ]", "TransportableTagSet = [ \"Char\" ]", "TransportCannotCarry Division_A Squad Truck", "CardTransport Division_A Squad Truck")]
    [InlineData("TTransportableModuleDescriptor(),", "", "CardTransport Division_A Squad Truck")]
    public void A_unit_is_judged_with_what_it_is_made_of(string was, string now, params string[] expected) =>
        Assert.Equal(expected, After(Units, was, now).Where(line => expected.Contains(line) || line.StartsWith(expected[0].Split(' ')[0] + " Tank", StringComparison.Ordinal)));

    [Fact]
    public void Upgrades_that_lead_back_are_one_problem_a_circle()
    {
        Assert.Equal(["UpgradesItself Tank"], After(Units, "ButtonTexture = 'Texture_Tank'", "ButtonTexture = 'Texture_Tank' UpgradeFromUnit = Descriptor_Unit_Tank"));
        Dictionary<string, string> files = Game();
        files[Units] = files[Units].Replace("ButtonTexture = 'Texture_Tank'", "ButtonTexture = 'Texture_Tank' UpgradeFromUnit = Descriptor_Unit_Truck")
            .Replace("ButtonTexture = 'Texture_Truck'", "ButtonTexture = 'Texture_Truck' UpgradeFromUnit = Descriptor_Unit_Tank")
            .Replace("ButtonTexture = 'Texture_Squad'", "ButtonTexture = 'Texture_Squad' UpgradeFromUnit = Descriptor_Unit_Tank");
        Assert.Equal(["UpgradesInCircle Tank Truck"], Say(LoadChecks.Find(TextOf(files), _ => true)));
    }

    [Fact]
    public void A_unit_with_a_module_made_elsewhere_is_not_said_to_lack_one() =>
        Assert.Empty(After(Units, "~/SellModuleDescriptor,", "$/GFX/Unit/MyOwnSellModule,"));

    [Fact]
    public void Weapons_are_judged_by_their_traits_pictures_levels_and_the_room_for_them()
    {
        Assert.Equal(["UnknownTrait WeaponDescriptor_Tank KEX"], After(Weapons, "\"KE\"", "\"KEX\""));
        Assert.Equal(["NoPicture WeaponDescriptor_Tank Texture_None"], After(Weapons, "\"Texture_Gun\"", "\"Texture_None\""));
        Assert.Equal(["LevelOutOfRange Ammo_Gun DamageFamily_ap 6/5"], After(Ammunition, "Index=3", "Index=6"));
        Assert.Equal(["UnknownFamily Ammo_Gun DamageFamily_new"], After(Ammunition, "DamageFamily_ap", "DamageFamily_new"));
        const string first = "TMountedWeaponDescriptor( AmmoBoxIndex = 0 Ammunition = $/GFX/Weapon/Ammo_Gun TraitsToken = [ \"KE\" ] InterfaceWeaponTexture = \"Texture_Gun\" ),";
        string More(int boxes, string hidden = "") => string.Concat(Enumerable.Range(0, boxes).Select(box => "TMountedWeaponDescriptor( AmmoBoxIndex = " + box + " Ammunition = $/GFX/Weapon/Ammo_Gun" + hidden + " ),"));
        Assert.Equal(["TooManyWeaponsShown Tank WeaponDescriptor_Tank 9/8", "TooManyWeaponsShown Truck WeaponDescriptor_Tank 9/8"], After(Weapons, first, More(9)));
        Assert.Empty(After(Weapons, first, More(8)));
        Assert.Empty(After(Weapons, first, More(9, " HideInInterface = true")));
    }

    [Fact]
    public void A_division_keeps_to_its_units()
    {
        Dictionary<string, string> files = Game();
        files[Rules] = files[Rules].Replace("Descriptor_Unit_Tank", "Descriptor_Unit_Jeep", StringComparison.Ordinal);
        files[Divisions] = files[Divisions].Replace("Descriptor_Unit_Truck ]", "Descriptor_Unit_Gone ]", StringComparison.Ordinal);
        // one no file makes is said to be missing instead
        Assert.Equal(["LostSignatureUnit Division_A Tank"], Say(LoadChecks.Find(TextOf(files), _ => true)).Where(line => line.StartsWith("Lost", StringComparison.Ordinal)));
        Assert.Equal(["UnknownDivisionType Division_A ARMOR"], After(Divisions, "\"ARMORED\"", "\"ARMOR\""));
        Assert.Equal(["UnknownDivisionType Division_A"], After(Divisions, "    TypeToken = \"ARMORED\"\n", ""));
        Assert.Contains("TransportCannotCarry Division_A Squad Tank", After(Rules, "[ $/GFX/Unit/Descriptor_Unit_Truck ]", "[ $/GFX/Unit/Descriptor_Unit_Tank, $/GFX/Unit/Descriptor_Unit_Truck ]"));
    }

    [Fact]
    public void A_battlegroups_division_units_and_transports_need_a_deck_number()
    {
        Assert.Equal(["NoDeckNumber Division_A Squad"], After(Numbers, ", ($/GFX/Unit/Descriptor_Unit_Squad, 2)", ""));
        Assert.Equal(["NoDeckNumber Division_A Truck"], After(Numbers, ", ($/GFX/Unit/Descriptor_Unit_Truck, 3)", ""));
        Assert.Equal(["NoDeckNumber Division_A"], After(Numbers, "(Division_A, 1)", ""));
        // a unit no battlegroup has generates without one
        Dictionary<string, string> files = Game();
        files[Decks] = files[Decks].Replace(", ~/Card_Squad", "", StringComparison.Ordinal);
        files[Numbers] = files[Numbers].Replace(", ($/GFX/Unit/Descriptor_Unit_Squad, 2), ($/GFX/Unit/Descriptor_Unit_Truck, 3)", "", StringComparison.Ordinal);
        Assert.Empty(LoadChecks.Find(TextOf(files), _ => true));
    }

    [Fact]
    public void A_battlegroup_keeps_to_its_division()
    {
        Assert.Equal(["CardVeterancy Division_A Tank 1/0"], After(Cards, "Xp = 1", "Xp = 0"));
        Assert.Equal(["CardTransport Division_A Squad"], After(Cards, "Transport = $/GFX/Unit/Descriptor_Unit_Truck ", ""));
        Assert.Equal(["CardUnits Division_A Squad 5/6"], After(Cards, "Number = 6", "Number = 5"));
        Assert.Equal(["CardUnits Division_A Squad 0/6"], After(Cards, "Number = 6", "Number = 0"));
        Assert.Equal(["CardNotInDivision Division_A Truck 1/0"], After(Cards, "Unit = $/GFX/Unit/Descriptor_Unit_Tank", "Unit = $/GFX/Unit/Descriptor_Unit_Truck"));
        Assert.Equal(["TooManyCards Division_A Tank 3/2"], After(Decks, "~/Card_Tank, ", "~/Card_Tank, ~/Card_Tank, ~/Card_Tank, ").Where(line => line.StartsWith("TooManyCards", StringComparison.Ordinal)));
        Assert.Equal(["TooManyPoints Division_A 2/1"], After(Divisions, "MaxActivationPoints = 5", "MaxActivationPoints = 1"));
    }

    [Fact]
    public void A_look_or_a_picture_is_named_once()
    {
        Assert.Equal(["LookTwice Tank"], After(Vehicles, "unnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Truck' )", "unnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Truck' )\nunnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Tank' )"));
        Dictionary<string, string> files = Game();
        files[Flags] = "Flags is TBUCKToolAdditionalTextureBank( Textures = MAP [ (\"Texture_Gun\", A()) ] )\n";
        Assert.Equal(["PictureTwice Texture_Gun ButtonTexturesUnites.ndf"], Say(LoadChecks.Find(TextOf(files), file => file == Flags)));
    }

    [Fact]
    public void A_look_has_no_more_than_32_operators_with_those_of_its_template()
    {
        // tried in the game: 32 with the template's makes a mod that runs, 34 stops mod generation
        const string tank = "BlackHoleKey = 'Tank'";
        static string List(int count) => "[ " + string.Join(", ", Enumerable.Range(1, count).Select(each => "Op_" + each + "( Bones = [ 'a', 'b' ] )")) + ", ]";
        Assert.Empty(After(Vehicles, tank, tank + " Operators = " + List(29)));
        Assert.Equal(["TooManyParts Tank Tank TacticVehicleDepictionRegistration 33/32"], After(Vehicles, tank, tank + " Operators = " + List(30)));
        // no unit has it: it goes by its own name
        Assert.Equal(["TooManyParts Boat TacticVehicleDepictionRegistration 33/32"], After(Vehicles, "unnamed TacticVehicleDepictionRegistration( " + tank, "unnamed TacticVehicleDepictionRegistration( BlackHoleKey = 'Boat' Operators = " + List(30) + " )\nunnamed TacticVehicleDepictionRegistration( " + tank));
        // joined with a list made elsewhere, in the same file or in none that is read (which counts as none)
        Assert.Equal(["TooManyParts Tank Tank TacticVehicleDepictionRegistration 40/32"], After(Vehicles, "unnamed TacticVehicleDepictionRegistration( " + tank, "Shared is " + List(20) + "\nunnamed TacticVehicleDepictionRegistration( " + tank + " Operators = ~/Shared + " + List(17)));
        Assert.Empty(After(Vehicles, tank, tank + " Operators = ~/Elsewhere + " + List(29)));
        // a part it carries has room of its own
        Assert.Empty(After(Vehicles, tank, tank + " Operators = " + List(29) + " SubDepictions = [ TSubDepiction( Depiction = TDepictionDescriptor( Operators = " + List(32) + " ) ) ]"));
        Assert.Equal(["TooManyParts Flaps TDepictionDescriptor 33/32"], After(Vehicles, "unnamed TacticVehicleDepictionRegistration( " + tank, "Flaps is TDepictionDescriptor( Operators = " + List(33) + " )\nunnamed TacticVehicleDepictionRegistration( " + tank));
        // given to every look at once
        Assert.Equal(["TooManyParts Tank Tank TacticVehicleDepictionRegistration 33/32"], Say(FindNewWith(files =>
        {
            files[Vehicles] = files[Vehicles].Replace(tank, tank + " Operators = " + List(29), StringComparison.Ordinal);
            files[Operators] = files[Operators].Replace("Shader_Spotted,", "Shader_Spotted,\n    Shader_New,", StringComparison.Ordinal);
        }, Operators)));
    }

    /// <summary>What is found once files are changed, of which the checks are told of one.</summary>
    private static List<LoadProblem> FindNewWith(Action<Dictionary<string, string>> change, string changedFile)
    {
        Dictionary<string, string> files = Game();
        change(files);
        return LoadChecks.FindNew(TextOf(files), TextOf(Game()), file => file == changedFile);
    }

    /// <summary>A specialty's or a weapon trait's icon no bank gives, such as one a game update took out: WARNO closes as its Armory shows it.</summary>
    [Theory]
    [InlineData("UnitSpecialties", "\"armor\", TUnitSpecialtyDescriptor(", "SpecialtyTextureName", "armor")]
    [InlineData("WeaponTraits", "\"KE\", TWeaponTraitDescriptor(", "TraitTextureName", "KE")]
    public void The_icon_of_a_specialty_or_a_trait_has_to_be_there(string file, string before, string property, string named)
    {
        string place = "Generated/UserInterface/" + file + ".ndf";
        Assert.Equal(["NoPicture " + named + " Texture_None"], After(place, before, before + " " + property + " = \"Texture_None\""));
        Assert.Empty(After(place, before, before + " " + property + " = \"Texture_Tank\""));
        Assert.Empty(After(place, before, before + " " + property + " = \"\""));
    }

    [Fact]
    public void A_menu_icon_that_is_not_there_is_let_be() =>
        // tried in the game: such a unit shows in its Armory and in battle, and can be selected
        Assert.Empty(After(Units, "ButtonTexture = 'Texture_Tank'", "ButtonTexture = 'Texture_Tank' MenuIconTexture = 'Texture_None'"));

    [Fact]
    public void What_the_games_own_files_break_is_not_judged()
    {
        // an update that gives the game's own units a specialty the check knows nothing of: the mod's are let be too
        Dictionary<string, string> game = Game(), files = Game();
        game[Units] = game[Units].Replace("SpecialtiesList = [ 'armor' ] ButtonTexture = 'Texture_Truck'", "SpecialtiesList = [ 'new' ] ButtonTexture = 'Texture_Truck'");
        files[Units] = game[Units].Replace("SpecialtiesList = [ 'armor' ] ButtonTexture = 'Texture_Tank'", "SpecialtiesList = [ 'none' ] ButtonTexture = 'Texture_None'");
        Assert.Equal(["NoPicture Tank Texture_None"], Say(LoadChecks.FindNew(TextOf(files), TextOf(game), file => file == Units)));
    }

    [Fact]
    public void What_a_file_not_known_is_needed_for_is_not_judged()
    {
        Dictionary<string, string> files = Game();
        files[Units] = files[Units].Replace("SpecialtiesList = [ 'armor' ]", "SpecialtiesList = [ 'none' ]").Replace("MimeticName = \"Tank\"", "MimeticName = \"Panzer\"");
        Assert.Empty(LoadChecks.Find(place => place is Vehicles or "Generated/UserInterface/UnitSpecialties.ndf" ? null : TextOf(files)(place), file => file == Units));
    }

    [Theory]
    [InlineData("Generated/Gameplay/Gfx", "WeaponDescriptor.ndf", Weapons)]
    [InlineData("", "WeaponDescriptor.ndf", Weapons)]
    [InlineData("GameData\\Gameplay\\Unit\\Tactic", "ModulesStandard.ndf", "Gameplay/Unit/Tactic/ModulesStandard.ndf")]
    [InlineData("Gameplay/Unit", "ModulesStandard.ndf", "Gameplay/Unit/ModulesStandard.ndf")]
    [InlineData("", "ModulesStandard.ndf", null)]
    [InlineData("Generated/Gameplay/Gfx", "SmokeDescriptor.ndf", null)]
    public void A_file_is_known_by_its_name_and_by_its_folder_where_two_share_it(string folder, string name, string? place) => Assert.Equal(place, LoadChecks.PlaceOf(folder, name));

    [Fact]
    public void An_id_or_a_name_given_twice_is_found_in_a_file_and_between_files()
    {
        const string one = "export Unit_A is TEntityDescriptor\n(\n    DescriptorId = GUID:{aa-1}\n    Mimetic = TMimetic( DescriptorId = GUID:{aa-2} )\n)\nprivate_B is TThing\n(\n    DescriptorId = GUID:{AA-1} // copied\n)\nexport Unit_A is TEntityDescriptor\n(\n)\n";
        NameChecks first = NameChecks.Of("One.ndf", one);
        Assert.Equal(["SameId private_B Unit_A", "MadeTwice Unit_A"], Say(first.Twice));
        NameChecks second = NameChecks.Of("Two.ndf", "export Unit_A is TEntityDescriptor\n(\n    DescriptorId = GUID:{aa-2}\n)\nprivate_B is TThing()\n// export Unit_C is TThing\n/*\nexport Unit_D is TThing\n(\n    DescriptorId = GUID:{aa-1}\n)\n*/\n");
        Assert.Empty(second.Twice);
        Assert.Equal(["SameId Unit_A Unit_A", "MadeTwice Unit_A One.ndf"], Say(NameChecks.Between([first, second])));
    }

    [Fact]
    public void The_games_own_files_have_no_problems()
    {
        // point EASYNDF_GAMEDATA at an unpacked GameData to check the game's own files
        if (Environment.GetEnvironmentVariable("EASYNDF_GAMEDATA") is not { Length: > 0 } gameData) return;
        string? TextOf(string place) => File.Exists(Path.Combine(gameData, place)) ? File.ReadAllText(Path.Combine(gameData, place)) : null;
        Assert.All(LoadChecks.Files, place => Assert.True(TextOf(place) is not null, place));
        Assert.Empty(LoadChecks.Find(TextOf, _ => true));
    }
}
