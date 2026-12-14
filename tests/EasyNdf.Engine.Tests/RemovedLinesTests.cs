using EasyNdf.Engine.Editing;

namespace EasyNdf.Engine.Tests;

/// <summary>Fix for This WARNO Version: the lines taken out of a mod's texts.</summary>
public class RemovedLinesTests
{
    private static readonly RemovedSet Removed = new(
        new Dictionary<string, IReadOnlySet<string>>
        {
            ["TAmmunitionDescriptor"] = new HashSet<string> { "AffecteParNombre", "MaxAccelerationGRU" },
        },
        new HashSet<string> { "TGDOperatorInteger" });

    [Fact]
    public void TakesOutWtosThreeLines()
    {
        string ctws = "Ammo_AutoCanon_AP_40mm_CTWS_Marshall is TAmmunitionDescriptor\n(\n    MaximumRangeGRU                   = 2100\n"
            + "    AffecteParNombre                  = True\n    AngleDispersion                   = 0.0\n)\n"
            + "Ammo_AutoCanon_HE_40mm_CTWS_Marshall is TAmmunitionDescriptor\n(\n    Arme                              = TDamageTypeRTTI(Family=DamageFamily_he Index=1)\n"
            + "    AffecteParNombre                  = True\n    PhysicalDamages                   = 1.0\n)\n";
        string gl = "Ammo_PM_M4_Carbine_242_GL is TAmmunitionDescriptor\r\n(\r\n    MaximumRangeGRU = 500\r\n    AffecteParNombre = True\r\n    AngleDispersion = 0.0\r\n)";

        TakenOut first = RemovedLines.TakeOut(ctws, Removed);
        TakenOut second = RemovedLines.TakeOut(gl, Removed);

        Assert.Equal(["AffecteParNombre                  = True", "AffecteParNombre                  = True"], first.Lines);
        Assert.Equal(ctws.Replace("    AffecteParNombre                  = True\n", ""), first.Text);
        Assert.Equal(["AffecteParNombre = True"], second.Lines);
        Assert.Equal(gl.Replace("    AffecteParNombre = True\r\n", ""), second.Text);
        Assert.Empty(first.ByHand);
    }

    [Fact]
    public void TakesOutAFieldMidBlockAndOnASharedLine()
    {
        string text = "unnamed TAmmunitionDescriptor ( A = 1 AffecteParNombre = True B = [1, 2]\n    C = 3 )";

        TakenOut result = RemovedLines.TakeOut(text, Removed);

        Assert.Equal(["AffecteParNombre = True"], result.Lines);
        Assert.Equal("unnamed TAmmunitionDescriptor ( A = 1 B = [1, 2]\n    C = 3 )", result.Text);
    }

    [Fact]
    public void LeavesTheSameNameOnAnotherClass()
    {
        const string text = """
            Descriptor_Missile_X is TMissileDescriptor
            (
                DefaultConfig = TMissileConfiguration
                (
                    MaxAccelerationGRU = 311
                    MaxSpeedGRU = 389
                )
            )
            Ammo_X is TAmmunitionDescriptor
            (
                MaxAccelerationGRU = 2826
                PhysicalDamages = 1
            )
            Unit_X is TEntityDescriptor
            (
                ModulesDescriptors = [ TAirplaneModuleDescriptor ( MaxAccelerationGRU = 20 ) ]
            )
            """;

        TakenOut result = RemovedLines.TakeOut(text, Removed);

        Assert.Equal(["MaxAccelerationGRU = 2826"], result.Lines);
        Assert.Contains("MaxAccelerationGRU = 311", result.Text);
        Assert.Contains("MaxAccelerationGRU = 20", result.Text);
        Assert.DoesNotContain("2826", result.Text);
    }

    [Fact]
    public void ARemovedClassIsLeftForAHand()
    {
        const string text = "Op_X is TGDOperatorInteger\n(\n    Value = 1\n)";

        TakenOut result = RemovedLines.TakeOut(text, Removed);

        Assert.Equal(text, result.Text);
        Assert.Empty(result.Lines);
        Assert.Equal(["Op_X: TGDOperatorInteger"], result.ByHand);
    }

    [Fact]
    public void AddPropertyOfAFoundNameWritesIt()
    {
        var found = new HashSet<string> { "AffecteParNombre" };

        Assert.True(RemovedLines.WritesRemoved("AffecteParNombre", "Add Property [int, float, string, boolean]", found));
        Assert.False(RemovedLines.WritesRemoved("AffecteParNombre", "Set To [int, float, string, boolean]", found));
        Assert.False(RemovedLines.WritesRemoved("DefaultConfig > MaxAccelerationGRU", "Add Property", found));
    }
}
