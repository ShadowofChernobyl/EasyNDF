using EasyNdf.Data.Divisions;

namespace EasyNdf.Data.Tests;

public class DlcDivisionsTests
{
    [Theory]
    [InlineData("Descriptor_Deck_Division_BEL_16e_Mecanisee_multi", "NORTHAG")]
    [InlineData("Descriptor_Deck_Division_FR_152e_Infanterie_multi", "Nemesis #2: Plateau d'Albion")]
    [InlineData("Descriptor_Deck_Division_RDA_Rugen_Gruppierung", "Early Access Pack")]
    [InlineData("Descriptor_Deck_Division_VEN_4a_Division_multi", "Tropic Storm")]
    [InlineData("Descriptor_Deck_Division_SOV_NavalGroup_Bakthin", "Black Sunday")]
    [InlineData("Descriptor_Deck_Division_GR_5SS_Panzer_multi", "Death on the Vistula")]
    public void A_DLC_division_names_its_pack(string descriptor, string pack) => Assert.Equal(pack, DlcDivisions.PackOf(descriptor));

    [Theory]
    [InlineData("Descriptor_Deck_Division_US_3rd_Arm_multi")]
    [InlineData("Descriptor_Deck_Division_BEL_Division_Mobilisation_multi")]
    [InlineData("Descriptor_Deck_Division_UK_15Scot_multi")]
    [InlineData("EZ_Division_My_Own")]
    public void A_base_game_or_own_division_has_no_pack(string descriptor) => Assert.Null(DlcDivisions.PackOf(descriptor));

    [Theory]
    [InlineData("Descriptor_Deck_Division_US_101st_Airborne_multi", true)]
    // shown as the base game's in its division picker, and yet a DLC's for its generator
    [InlineData("Descriptor_Deck_Division_US_3rd_Armored_Dv2", true)]
    [InlineData("Descriptor_Deck_Division_SOV_63GRD_Tali_HB", true)]
    [InlineData("Descriptor_Deck_Division_SOV_9Gd_Kavalerii_Lenina_HB", false)]
    [InlineData("Descriptor_Deck_Division_US_TF_Butler_multi", false)]
    [InlineData("Descriptor_Deck_Division_BEL_16e_Mecanisee_multi", false)]
    public void Divisions_of_SD2s_DLCs_refuse_new_units(string descriptor, bool refused) =>
        Assert.Equal(refused, SteelDivisionDivisions.IsInDlc(descriptor));
}
