using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class SteelDivisionModFolderTests
{
    private const string Model = "Assets/3D/Units/GER/Char/Own/Own.Ase2NdfBin", Picture = "Assets/3D/Units/GER/Char/Own/Own.png";

    private static string Make(string mod)
    {
        string folder = Path.Combine(mod, "GameData", "Assets", "3D", "Units", "GER", "Char", "Own");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "Own.Ase2NdfBin"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(folder, "Own.png"), [4, 5]);
        return folder;
    }

    [Fact]
    public void A_mods_own_model_and_pictures_are_found_by_their_path_in_the_game()
    {
        using var temp = new TemporaryFolder();
        Make(temp.Path);
        using var folder = new SteelDivisionModFolder(temp.Path);
        Assert.True(folder.Has(Model));
        Assert.True(folder.Has(@"GameData:Assets\3D\Units\GER\Char\Own\Own.Ase2NdfBin"));
        Assert.False(folder.Has(Picture)); // no model
        Assert.False(folder.Has("Assets/3D/Units/GER/Char/Other/Other.Ase2NdfBin"));
        Assert.Equal([4, 5], folder.ReadFile(Picture));
        Assert.Null(folder.Read(Model)); // damaged: the next pack's is read instead
    }

    [Fact]
    public void After_generating_only_a_model_changed_since_is_read_from_the_folder()
    {
        using var temp = new TemporaryFolder();
        string own = Make(temp.Path);
        DateTime generated = DateTime.UtcNow.AddMinutes(1);
        Assert.False(new SteelDivisionModFolder(temp.Path, generated).Has(Model));
        File.SetLastWriteTimeUtc(Path.Combine(own, "Own.png"), generated.AddMinutes(1)); // only its picture
        Assert.True(new SteelDivisionModFolder(temp.Path, generated).Has(Model));
    }

    [Fact]
    public void A_mod_without_generated_models_or_with_a_damaged_pack_has_none()
    {
        using var temp = new TemporaryFolder();
        Assert.Null(SteelDivisionPack.OpenMod(temp.Path));
        string folder = Path.Combine(temp.Path, "PC", "Mesh", "Pack", "GfxDescriptor");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "Mesh_Mod.spk", "Skeleton_Mod.spk" }) File.WriteAllBytes(Path.Combine(folder, name), new byte[600]);
        Assert.Null(SteelDivisionPack.OpenMod(temp.Path));
    }
}
