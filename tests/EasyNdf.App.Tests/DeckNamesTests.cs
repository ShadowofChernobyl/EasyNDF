using EasyNdf.App.Files;

namespace EasyNdf.App.Tests;

/// <summary>The names DeckSerializer.ndf gives numbers to, for Export's check that each is made.</summary>
public class DeckNamesTests
{
    [Theory]
    [InlineData("(Descriptor_Unit_A_US, 12),")]
    [InlineData("($/GFX/Unit/Descriptor_Unit_A_US, 12),")]
    [InlineData("(~/Descriptor_Unit_A_US, 12),")]
    public void A_unit_is_read_bare_or_by_its_path(string line) =>
        Assert.Equal(["Descriptor_Unit_A_US"], DeckNames.Keys("DivisionIds = MAP [ (Descriptor_Deck_Division_X, 4), ]\nUnitIds = MAP\n    [\n        " + line + "\n    ]", "UnitIds"));
}
