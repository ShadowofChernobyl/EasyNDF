using EasyNdf.Data.Game;

namespace EasyNdf.Data.Tests;

public class GameModsTests
{
    [Fact]
    public void YuriWarnoToolkit_mods_are_listed_after_the_others_and_marked()
    {
        string game = Path.Combine(Path.GetTempPath(), "ez-mods-" + Guid.NewGuid().ToString("N"));
        try
        {
            string mods = Path.Combine(game, "Mods");
            foreach (string folder in new[] { "Zulu", "ModData", Path.Combine(".ywt-generated", "Alpha"), Path.Combine(".ywt-generated", "Bravo") })
                Directory.CreateDirectory(Path.Combine(mods, folder, "GameData"));
            Directory.CreateDirectory(Path.Combine(mods, ".ywt-generated", "NotAMod"));

            List<GameMod> found = GameInstall.ModsOf(game);

            Assert.Equal(["Zulu", "Alpha", "Bravo"], found.Select(mod => mod.Name));
            Assert.Equal([false, true, true], found.Select(mod => mod.FromToolkit));
        }
        finally { Directory.Delete(game, recursive: true); }
    }
}
