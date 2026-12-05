using EasyNdf.Data.Models;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

public class DepictionReaderTests
{
    [Fact]
    public void A_model_alone_on_a_node_is_drawn_on_the_unit()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, new Dictionary<string, string>
        {
            ["Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf"] = """
                unnamed TacticVehicleDepictionRegistration
                (
                    BlackHoleKey = 'M4_VBE_BRZ'
                    Operators = []
                    SubDepictions = [
                        ObjectSubDepiction
                        (
                            Anchor = "base_tourelle_01"
                            MeshDescriptor = $/GFX/DepictionResources/Modele_M75_AIV_BEL_Tourelle_01
                        ),
                    ]
                )
                unnamed TacticVehicleDepictionRegistration
                (
                    BlackHoleKey = 'AIFV_B_Radar_NL'
                    SubDepictions = [
                        TSubDepiction
                        (
                            Anchors = ["base_tourelle_01"]
                            Depiction = TDepictionDescriptor
                            (
                                DepictionAlternatives = [ DepictionVisual_LOD_High( MeshDescriptor = $/GFX/DepictionResources/Modele_AIFV_B_Radar_NL_Tourelle_01 ) ]
                            )
                        ),
                    ]
                )
                """.Replace("\r\n", "\n"),
        });
        using var files = new GameDataFiles(zip, null);
        var reader = new DepictionReader(files);

        Assert.Equal([new SubModel("base_tourelle_01", "Modele_M75_AIV_BEL_Tourelle_01")], reader.Read("M4_VBE_BRZ")!.SubModels);
        Assert.Equal([new SubModel("base_tourelle_01", "Modele_AIFV_B_Radar_NL_Tourelle_01")], reader.Read("AIFV_B_Radar_NL")!.SubModels);
    }
}
