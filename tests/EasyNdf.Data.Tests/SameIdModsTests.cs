namespace EasyNdf.Data.Tests;

/// <summary>Which other generated mods share ID 0 with the mod just generated: WARNO may load one of them instead.</summary>
public class SameIdModsTests
{
    private static void Mod(string root, string folder, string? id)
    {
        string path = Path.Combine(root, folder);
        Directory.CreateDirectory(path);
        if (id is not null) File.WriteAllText(Path.Combine(path, "Config.ini"), $"[Properties]\nName = {folder}\n{id}\nVersion = 0\n\n[Config]\nID=0\n");
    }

    [Fact]
    public void The_other_mods_with_id_0_are_named_in_order()
    {
        using var temp = new TemporaryFolder();
        Mod(temp.Path, "MyMod", "ID = 0 ; Mod Steam ID, do not modify");
        Mod(temp.Path, "Lanes", "ID = 0 ; Mod Steam ID, do not modify");
        Mod(temp.Path, "apart", "id=0");
        Mod(temp.Path, "Uploaded", "ID = 2972088449 ; Mod Steam ID, do not modify");
        Mod(temp.Path, "NoIdLine", "TagList = Gameplay");
        Mod(temp.Path, "NoConfig", null);

        Assert.Equal(["apart", "Lanes"], SameIdMods.Beside(temp.Path, "mymod"));
    }

    [Fact]
    public void None_are_named_for_a_mod_with_an_id_of_its_own_or_alone_or_not_there()
    {
        using var temp = new TemporaryFolder();
        Mod(temp.Path, "Uploaded", "ID = 2972088449 ; Mod Steam ID, do not modify");
        Mod(temp.Path, "Lanes", "ID = 0");

        Assert.Empty(SameIdMods.Beside(temp.Path, "Uploaded"));
        Assert.Empty(SameIdMods.Beside(temp.Path, "Lanes"));
        Assert.Empty(SameIdMods.Beside(temp.Path, "Missing"));
        Assert.Empty(SameIdMods.Beside(Path.Combine(temp.Path, "nowhere"), "Lanes"));
    }
}
