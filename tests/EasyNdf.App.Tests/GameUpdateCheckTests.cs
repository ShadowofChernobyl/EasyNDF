using System.IO;
using System.IO.Compression;
using EasyNdf.App.Files;
using Xunit;

namespace EasyNdf.App.Tests;

/// <summary>An export folder is out of date when it is in a game mod folder whose base.zip is not the game's current one.</summary>
public class GameUpdateCheckTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "easyndf-updatecheck-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static void Zip(string path, string content, DateTime date)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        ZipArchiveEntry entry = archive.CreateEntry("GameData/a.ndf");
        entry.LastWriteTime = date;
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }

    private string Mod(string name, string content, DateTime date)
    {
        string folder = Path.Combine(root, "Game", "Mods", name);
        Zip(Path.Combine(folder, "base.zip"), content, date);
        Directory.CreateDirectory(Path.Combine(folder, "GameData", "Gameplay"));
        return folder;
    }

    private void Game(string content, DateTime date)
    {
        Zip(Path.Combine(root, "Game", "Mods", "ModData", "base.zip"), content, date);
        Directory.CreateDirectory(Path.Combine(root, "Game", "Data", "PC", "201602"));
        Directory.CreateDirectory(Path.Combine(root, "Game", "Data", "PC", "210942"));
    }

    [Fact]
    public void AFolderWithTheGamesOwnBaseFilesIsUpToDate()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "new", new DateTime(2026, 11, 10));
        Assert.Null(GameUpdateCheck.Check(mod));
    }

    [Fact]
    public void AFolderWithOlderBaseFilesIsOutOfDateAlsoFromInsideIt()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "old", new DateTime(2026, 8, 18));
        File.WriteAllText(Path.Combine(mod, "UpdateMod.bat"), "rem");
        GameUpdateCheck.OutOfDate? found = GameUpdateCheck.Check(Path.Combine(mod, "GameData", "Gameplay"));
        Assert.NotNull(found);
        Assert.Equal(mod, found!.ModFolder);
        Assert.Contains("2026", found.MadeFor);
        Assert.StartsWith("210942", found.Latest);
        Assert.NotNull(found.UpdateScript);
    }

    [Fact]
    public void AnOrdinaryFolderIsNeverOutOfDate()
    {
        Game("new", new DateTime(2026, 11, 10));
        string plain = Path.Combine(root, "Exports");
        Directory.CreateDirectory(plain);
        Assert.Null(GameUpdateCheck.Check(plain));
        Assert.Null(GameUpdateCheck.ModFolderOf(plain));
    }

    [Fact]
    public void AModFoldersGameCopiesAreLeftOutOnlyInAModFolder()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "new", new DateTime(2026, 11, 10));
        foreach (string folder in new[] { "GameData/Gameplay", "base/GameData", "oldbase/GameData", "GameData_backup", "CommonData_backup" })
        {
            Directory.CreateDirectory(Path.Combine(mod, folder));
            File.WriteAllText(Path.Combine(mod, folder, "a.ndf"), "x");
        }
        string plain = Path.Combine(root, "Other", "base");
        Directory.CreateDirectory(plain);
        File.WriteAllText(Path.Combine(plain, "b.ndf"), "x");

        string[] found = [.. GameUpdateCheck.FilesLeavingOutGameCopies(Path.Combine(root, "Game", "Mods")).Where(f => f.EndsWith(".ndf"))];
        Assert.Equal([Path.Combine(mod, "GameData", "Gameplay", "a.ndf")], found);
        // a folder called base that is not in a game mod folder is kept
        Assert.Single(GameUpdateCheck.FilesLeavingOutGameCopies(Path.Combine(root, "Other")));
    }

    [Fact]
    public void UnmergedFilesAreFoundWithTheirFirstMarkedLine()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "new", new DateTime(2026, 11, 10));
        string decks = Path.Combine(mod, "GameData", "Generated", "Gameplay", "Decks");
        Directory.CreateDirectory(decks);
        Directory.CreateDirectory(Path.Combine(mod, "CommonData", "Map"));
        // as UpdateMod's three-way merge writes it, here with Windows line ends
        File.WriteAllText(Path.Combine(decks, "DeckSerializer.ndf"), "a\r\nb\r\n<<<<<<<\r\nmine\r\n=======\r\ntheirs\r\n>>>>>>>\r\nc\r\n");
        File.WriteAllText(Path.Combine(mod, "CommonData", "Map", "M.ndf"), "x\n=======\ny\n");
        // a merged file, a line that only starts like a marker, and a marker in a file that is not .ndf
        File.WriteAllText(Path.Combine(mod, "GameData", "Gameplay", "Clean.ndf"), "a\n// =======\n<<<<<<< HEAD\n>>>>>>>>\n");
        File.WriteAllText(Path.Combine(mod, "GameData", "Gameplay", "Notes.txt"), "<<<<<<<\n");
        // the backup and the older base files are the game's copies, not the mod's
        Directory.CreateDirectory(Path.Combine(mod, "GameData_backup"));
        File.WriteAllText(Path.Combine(mod, "GameData_backup", "Old.ndf"), "<<<<<<<\n");

        List<GameUpdateCheck.Unmerged> found = GameUpdateCheck.UnmergedFiles(mod);
        Assert.Equal(
        [
            new GameUpdateCheck.Unmerged(Path.Combine("GameData", "Generated", "Gameplay", "Decks", "DeckSerializer.ndf"), 3),
            new GameUpdateCheck.Unmerged(Path.Combine("CommonData", "Map", "M.ndf"), 2),
        ], found);
    }

    [Fact]
    public void AModFolderWithNoMarkersHasNoUnmergedFiles()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "new", new DateTime(2026, 11, 10));
        File.WriteAllText(Path.Combine(mod, "GameData", "Gameplay", "A.ndf"), "a\nb\n");
        Assert.Empty(GameUpdateCheck.UnmergedFiles(mod));
    }

    [Fact]
    public void AnOldbaseFolderMeansTheLastUpdateDidNotFinish()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "old", new DateTime(2026, 8, 18));
        Assert.False(GameUpdateCheck.LastUpdateUnfinished(mod));
        Directory.CreateDirectory(Path.Combine(mod, "oldbase", "GameData"));
        Assert.True(GameUpdateCheck.LastUpdateUnfinished(mod));
    }

    [Fact]
    public void AReadOnlyBaseZipIsNoticed()
    {
        Game("new", new DateTime(2026, 11, 10));
        string mod = Mod("Mine", "old", new DateTime(2026, 8, 18));
        string zip = Path.Combine(mod, "base.zip");
        Assert.False(GameUpdateCheck.BaseIsReadOnly(mod));
        File.SetAttributes(zip, File.GetAttributes(zip) | FileAttributes.ReadOnly);
        try { Assert.True(GameUpdateCheck.BaseIsReadOnly(mod)); }
        finally { File.SetAttributes(zip, File.GetAttributes(zip) & ~FileAttributes.ReadOnly); }
    }
}
