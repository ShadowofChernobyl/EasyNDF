using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

/// <summary>A game's file a game update moved to another folder is still found, by its name.</summary>
public class MovedGameFileTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNDF moved " + Guid.NewGuid());

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private GameDataFiles Files(string? modFolder, params (string Name, string Text)[] files)
    {
        string zip = Path.Combine(folder, Guid.NewGuid() + ".zip");
        GameFileWriters.BaseZip(zip, files.ToDictionary(file => file.Name, file => file.Text));
        return new GameDataFiles(zip, modFolder);
    }

    private const string Asked = "Generated/Gameplay/Decks/DivisionRules.ndf";

    [Fact]
    public void The_only_file_of_the_name_is_read_where_it_is_now()
    {
        using GameDataFiles files = Files(null, ("Generated/Gameplay/Divisions/DivisionRules.ndf", "moved"));
        Assert.True(files.Has(Asked));
        Assert.Equal("moved", files.Read(Asked));
        Assert.Equal("moved", files.Open(Asked)!.ReadToEnd());
    }

    [Fact]
    public void Two_files_of_the_name_or_a_path_outside_Generated_are_not_guessed_at()
    {
        using GameDataFiles two = Files(null, ("Generated/A/DivisionRules.ndf", "a"), ("Generated/B/DivisionRules.ndf", "b"));
        Assert.Null(two.Read(Asked));
        using GameDataFiles one = Files(null, ("Gameplay/Common/Pylons.ndf", "other"));
        Assert.Null(one.Read("Gameplay/Units/Pylons.ndf"));
    }

    [Fact]
    public void A_mods_own_copy_at_the_old_place_comes_first()
    {
        string mod = Path.Combine(folder, "Mod"), own = Path.Combine(mod, "GameData", "Generated", "Gameplay", "Decks", "DivisionRules.ndf");
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);
        File.WriteAllText(own, "the mod's");
        using GameDataFiles files = Files(mod, ("Generated/Gameplay/Divisions/DivisionRules.ndf", "moved"));
        Assert.Equal("the mod's", files.Read(Asked));
        using TextReader open = files.Open(Asked)!;
        Assert.Equal("the mod's", open.ReadToEnd());
    }
}
