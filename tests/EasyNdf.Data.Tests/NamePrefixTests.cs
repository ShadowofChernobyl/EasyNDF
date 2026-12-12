using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

public class NamePrefixTests
{
    [Fact]
    public void New_names_take_the_prefix_and_number_on_it()
    {
        Assert.Equal("Descriptor_Unit_EZ_Hunter_US", ModUnit.NewDescriptor("Hunter", "US", []));
        Assert.Equal("Descriptor_Unit_WTO_Hunter_US", ModUnit.NewDescriptor("Hunter", "US", [], "WTO"));
        Assert.Equal("Descriptor_Unit_WTO2_Hunter_US", ModUnit.NewDescriptor("Hunter", "US", ["Descriptor_Unit_WTO_Hunter_US"], "WTO"));
        Assert.Equal("Ammo_WTO_M256_DU", ModWeapon.NewDescriptor("M256 (DU)", [], "WTO"));
        Assert.Equal("Ammo_WTO2_M256_DU", ModWeapon.NewDescriptor("M256 (DU)", ["Ammo_WTO_M256_DU"], "WTO"));
    }

    [Fact]
    public void A_look_key_takes_the_prefix_once()
    {
        Assert.Equal("EZ_Hunter_US", OwnModel.KeyFor("Descriptor_Unit_EZ_Hunter_US"));
        Assert.Equal("WTO_Hunter_US", OwnModel.KeyFor("Descriptor_Unit_WTO_Hunter_US", "WTO"));
        Assert.Equal("WTO_M1A1_Abrams_US", OwnModel.KeyFor("Descriptor_Unit_M1A1_Abrams_US", "WTO"));
    }

    [Theory]
    [InlineData("EZ", true)]
    [InlineData("WTO2", true)]
    [InlineData("ABCDEFGHIJ", true)]
    [InlineData("", false)]
    [InlineData("2X", false)]
    [InlineData("W_T", false)]
    [InlineData("ABCDEFGHIJK", false)]
    [InlineData("É", false)]
    public void A_prefix_is_letters_and_digits_from_a_letter(string prefix, bool usable) => Assert.Equal(usable, ModUnit.IsNamePrefix(prefix));
}
