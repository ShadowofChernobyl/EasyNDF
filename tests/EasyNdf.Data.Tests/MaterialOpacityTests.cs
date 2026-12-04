using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class MaterialOpacityTests
{
    [Theory]
    [InlineData(false, null, MaterialOpacity.Solid)]
    [InlineData(false, "Transparency", MaterialOpacity.Solid)] // no opacity texture to say how see-through
    [InlineData(true, null, MaterialOpacity.CutOut)]
    [InlineData(true, "IndexedChenilles", MaterialOpacity.CutOut)]
    [InlineData(true, "Transparency", MaterialOpacity.Glass)] // WARNO
    [InlineData(true, "transparency", MaterialOpacity.Glass)] // Steel Division 2
    public void A_materials_alpha_is_read_from_its_textures_and_tags(bool hasOpacity, string? tag, MaterialOpacity expected) =>
        Assert.Equal(expected, ModelMaterial.OpacityOf(hasOpacity, tag is null ? null : ["EugSurfaceMaterial", tag]));
}
