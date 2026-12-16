using EasyNdf.App.Pages;

namespace EasyNdf.App.Tests;

/// <summary>
/// The export check's transport warnings: a transport the game does not accept for a unit is said once, naming the
/// divisions it is in, not once per division.
/// </summary>
public sealed class TransportWarningsTests
{
    [Fact]
    public void A_transport_not_accepted_in_many_divisions_is_one_line_naming_three()
    {
        var notAccepted = new Dictionary<(string Unit, string Transport), List<string>>
        {
            [("M1 ABRAMS", "UH-60A")] = ["First", "Second", "Third", "Fourth", "Fifth"],
            [("M1 ABRAMS", "CH-47D")] = ["First"],
        };
        var warnings = new List<string>();
        UnitsPage.WarnAboutTransportsNotAccepted(notAccepted, warnings);
        Assert.Equal(2, warnings.Count);
        Assert.StartsWith("First, Second, Third and 2 more: M1 ABRAMS has the UH-60A", warnings[0]);
        Assert.StartsWith("First: M1 ABRAMS has the CH-47D", warnings[1]);
    }
}
