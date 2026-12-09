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

    [Fact]
    public void A_gunship_s_turrets_are_aimed_as_its_aiming_operators_say()
    {
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, new Dictionary<string, string>
        {
            ["Gameplay/Gfx/Units/DepictionOperators.ndf"] = """
                DepictionOperator_Turret_1_Aim is TCosmeticTurretOperatorDesc
                (
                    OperatorId = 'tourelle1'
                    ZAxisNode  = 'tourelle_01'
                    YAxisNode = 'axe_canon_01'
                )
                DepictionOperator_Turret_3_Aim is TCosmeticTurretOperatorDesc
                (
                    OperatorId = 'tourelle3'
                    ZAxisNode  = 'tourelle_03'
                )
                """.Replace("\r\n", "\n"),
            ["Generated/Gameplay/Gfx/Depictions/DepictionAerialUnits.ndf"] = """
                unnamed TacticAerialDepictionRegistration
                (
                    BlackHoleKey = 'AC_130H_Gunship_US'
                    Operators = [ DepictionOperator_Turret_1_Aim, DepictionOperator_Turret_3_Aim ]
                )
                unnamed TacticAerialDepictionRegistration
                (
                    BlackHoleKey = 'A10_Thunderbolt_US'
                    Operators = []
                )
                """.Replace("\r\n", "\n"),
        });
        using var files = new GameDataFiles(zip, null);
        var reader = new DepictionReader(files);

        IReadOnlyDictionary<string, TurretAim> aims = reader.Read("AC_130H_Gunship_US")!.Aims;
        Assert.Equal(new TurretAim("tourelle1", "tourelle_01", "axe_canon_01"), aims["tourelle1"]);
        Assert.Equal(new TurretAim("tourelle3", "tourelle_03", null), aims["tourelle3"]);
        Assert.Equal(2, aims.Count);
        Assert.Empty(reader.Read("A10_Thunderbolt_US")!.Aims);
    }
}
