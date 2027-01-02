using EasyNdf.App.Dialogs;
using EasyNdf.App.Editor;
using EasyNdf.App.Files;
using EasyNdf.Data.Checks;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Editing;

namespace EasyNdf.App.Tests;

/// <summary>The popup of an export that stops: a name as the Armory gives it, and what is wrong in a few words.</summary>
[Collection(AppModsTests.Name)]
public sealed class StopLinesTests
{
    private static FileRunner.Stop Stop(LoadProblem problem) => new(LoadProblemTexts.About(problem), LoadProblemTexts.Of(problem))
        { OfSeveral = count => LoadProblemTexts.Of(problem, count), Effect = LoadProblemTexts.EffectOf(problem), Look = LoadProblemTexts.LookOf(problem) };

    private static string[] Lines(params FileRunner.Stop[] stops) => [.. StopLines.Of(stops, null!, _ => { }).Select(line => string.Join(" | ", new[] { line.Name, line.Kind, line.What }.Where(part => part != "")))];

    private static LoadProblem Needs(string unit) => new(LoadFault.NeedsModule, "TacticalUnits.ndf", "Descriptor_Unit_" + unit, "TGenericMovementModuleDescriptor", "TLandMovementModuleDescriptor");

    [Fact]
    public void A_line_is_a_name_and_a_few_words() => Assert.Equal(
        [
            "Abrams | Order Sell needs TSellModuleDescriptor",
            "Abrams | Has the ability Choc twice",
            "Bradley | Ammo box 3 isn't there: Salves has 2",
            "GameData.ndf | 3D model key M1A1_US is there twice",
        ],
        Lines(
            Stop(new LoadProblem(LoadFault.OrderNeedsModule, "TacticalUnits.ndf", "Descriptor_Unit_Abrams_US", "Sell", "TSellModuleDescriptor")),
            new FileRunner.Stop("Descriptor_Unit_Abrams_US", ValueMessages.LineOf(new ValueProblem(0, 1, ValueProblemKind.ItemGivenTwice, "DefaultSkillList", "Capacite_Choc"), 0)),
            new FileRunner.Stop("WeaponDescriptor_EZ_Bradley_US", ValueMessages.LineOf(new ValueProblem(0, 1, ValueProblemKind.NoSuchAmmoBox, "AmmoBoxIndex", "2") { Index = 2, OtherValue = "2" }, 0)),
            Stop(new LoadProblem(LoadFault.LookTwice, "GameData.ndf", "M1A1_US"))));

    [Fact]
    public void The_same_problem_on_more_than_three_things_is_one_line_that_counts_them()
    {
        Assert.Equal(["A | Needs TGenericMovementModuleDescriptor", "B | Needs TGenericMovementModuleDescriptor", "C | Needs TGenericMovementModuleDescriptor"],
            Lines(Stop(Needs("A_US")), Stop(Needs("B_US")), Stop(Needs("C_US"))));
        FileRunner.Stop[] four = [Stop(Needs("A_US")), Stop(Needs("B_US")), Stop(Needs("C_US")), Stop(Needs("D_US")), new("WeaponDescriptor_A_US", "Needs TGenericMovementModuleDescriptor")];
        Assert.Equal(["4 units | Need TGenericMovementModuleDescriptor", "A | Needs TGenericMovementModuleDescriptor"], Lines(four));
        Assert.Equal("Need TGenericMovementModuleDescriptor\nMod generation will fail.\nA, B, C, D", StopLines.Of(four, null!, _ => { })[0].Tip);
    }

    [Fact]
    public void A_name_no_file_makes_keeps_its_own_columns()
    {
        PopupLine line = Assert.Single(StopLines.Of([new FileRunner.Stop("Descriptor_Unit_A_US", "Descriptor_OrderAvailability_X", Name: new MissingName("TacticalUnits.ndf", "Descriptor_Unit_A_US", MissingKind.Orders, "Descriptor_OrderAvailability_X"))], null!, _ => { }));
        Assert.Equal(("A", "Orders", "Descriptor_OrderAvailability_X", true), (line.Name, line.Kind, line.What, line.IsBad));
    }

    [Fact]
    public void The_tooltip_says_what_it_does_and_where()
    {
        PopupLine line = StopLines.Of([Stop(new LoadProblem(LoadFault.UnknownTrait, "WeaponDescriptor.ndf", "WeaponDescriptor_A_US", "KEX"))], null!, _ => { })[0];
        Assert.Equal("Trait KEX isn't in WeaponTraits.ndf\nWARNO closes when you open its Armory.\nWeaponDescriptor_A_US", line.Tip);
    }

    [Fact]
    public void A_look_goes_by_its_unit_and_the_tooltip_by_its_own_name()
    {
        LoadProblem problem = new(LoadFault.TooManyParts, "DepictionAerialUnits.ndf", "V44X_US", "Descriptor_Unit_V44X_US", "TacticAerialDepictionRegistration", 33, 32);
        PopupLine line = Assert.Single(StopLines.Of([Stop(problem)], null!, _ => { }));
        Assert.Equal(("V44X", "33 moving parts: the game has room for 32", "33 moving parts: the game has room for 32\nMod generation will fail.\nV44X_US"), (line.Name, line.What, line.Tip));
        // one no unit has
        Assert.Equal("V44X_Flaps", Assert.Single(StopLines.Of([Stop(problem with { In = "V44X_Flaps", About = "" })], null!, _ => { })).Name);
    }

    /// <summary>Every fault has words of its own, with nothing left to fill in and no full stop, as it follows a name.</summary>
    [Fact]
    public void Every_fault_is_said_in_words()
    {
        foreach (LoadFault fault in Enum.GetValues<LoadFault>())
            foreach (string about in new[] { "", "Descriptor_Unit_B_US" })
            {
                string said = LoadProblemTexts.Of(new LoadProblem(fault, "TacticalUnits.ndf", "Descriptor_Unit_A_US", about, "Descriptor_Unit_C_US", 9, 8));
                Assert.DoesNotContain("Files.Run", said);
                Assert.DoesNotMatch(@"[{}|]|\.$", said);
            }
    }
}
