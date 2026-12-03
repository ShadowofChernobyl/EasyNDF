using System.IO.Compression;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class ModdingAssetsTests
{
    private const string Picture = "Assets/3D/Units/GER/Char/Tiger/Tiger.png";

    private static void MakeModels(string folder)
    {
        string units = Path.Combine(folder, "Assets", "3D", "Units", "GER");
        Directory.CreateDirectory(units);
        using ZipArchive zip = ZipFile.Open(Path.Combine(units, "Char.zip"), ZipArchiveMode.Create);
        using Stream entry = zip.CreateEntry("Tiger/Tiger.png").Open();
        entry.Write([1, 2, 3]);
    }

    [Theory]
    [InlineData("Mods")] // as Steam installs the tool
    [InlineData("")] // the models copied out on their own
    public void The_models_are_found_in_the_tools_folder_beside_the_game(string inside)
    {
        using var temp = new TemporaryFolder();
        MakeModels(Path.Combine(temp.Path, ModdingAssets.FolderName, inside));

        using ModdingAssets? found = ModdingAssets.Find(Path.Combine(temp.Path, "Steel Division 2"), []);

        Assert.Equal([1, 2, 3], found!.ReadFile(Picture));
    }

    [Fact]
    public void A_folder_left_without_models_does_not_hide_the_tool_in_another_library()
    {
        using var temp = new TemporaryFolder();
        string game = Path.Combine(temp.Path, "games", "Steel Division 2"), first = Path.Combine(temp.Path, "first"), second = Path.Combine(temp.Path, "second");
        string empty = Path.Combine(temp.Path, "games", ModdingAssets.FolderName);
        Directory.CreateDirectory(empty);
        Directory.CreateDirectory(Path.Combine(first, "steamapps", "common", ModdingAssets.FolderName));
        Assert.Null(ModdingAssets.Find(game, [first, second]));
        Assert.Equal(empty, ModdingAssets.FolderWithoutModels(game, [first, second]));

        MakeModels(Path.Combine(second, "steamapps", "common", ModdingAssets.FolderName, "Mods"));

        using ModdingAssets? found = ModdingAssets.Find(game, [first, second]);
        Assert.True(found!.Has(Picture));
        Assert.Null(ModdingAssets.FolderWithoutModels(Path.Combine(temp.Path, "nowhere", "game"), []));
    }
}
