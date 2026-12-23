using System.IO;
using EasyNdf.App.Files;
using EasyNdf.Data.FileList;

namespace EasyNdf.App.Tests;

/// <summary>
/// Exporting files of a mod chosen as the Source into another mod also copies the source mod's other files (its
/// pictures, models, video) under GameData and CommonData: the exported .ndf files name them, and GenerateMod.bat stops
/// on any it cannot find (YSM's unit pictures, exported into another mod).
/// </summary>
public sealed class SourceModFilesTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNdf.App.Tests", Guid.NewGuid().ToString("N"));

    public SourceModFilesTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public async Task The_source_mods_other_files_go_into_the_mod_exported_into()
    {
        string source = Path.Combine(folder, "SourceMod");
        string target = Path.Combine(folder, "TargetMod");
        string ndf = Path.Combine(source, "GameData", "Gameplay", "Ammunition.ndf");
        Write(ndf, "export Ammo_One is TAmmo\n(\n    X = 1\n)\n");
        Write(Path.Combine(source, "GameData", "Assets", "2D", "Icon.png"), "picture");
        Write(Path.Combine(source, "CommonData", "Assets", "Model.fbx"), "model");
        Write(Path.Combine(source, "GameData", "Gameplay", "Other.ndf"), "export Other is TThing ( )\n");
        Write(Path.Combine(source, "GenerateMod.bat"), "rem");
        // one the target has already, different: the source's takes its place
        Write(Path.Combine(target, "GameData", "Assets", "2D", "Icon.png"), "old picture");
        File.SetLastWriteTimeUtc(Path.Combine(target, "GameData", "Assets", "2D", "Icon.png"), DateTime.UtcNow.AddHours(-1));
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("Ammunition.ndf", "GameData/Gameplay", ndf)], fromFolder: false,
            (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));

        await new FileRunner(model, new RunSettings { ExportEveryFile = true, AskExportFolder = false })
            .Run(write: true, () => Task.FromResult<string?>(target));

        Assert.Equal("picture", File.ReadAllText(Path.Combine(target, "GameData", "Assets", "2D", "Icon.png")));
        Assert.Equal("model", File.ReadAllText(Path.Combine(target, "CommonData", "Assets", "Model.fbx")));
        // only files other than .ndf: an .ndf goes only when it is on the list; nothing outside GameData and CommonData
        Assert.False(File.Exists(Path.Combine(target, "GameData", "Gameplay", "Other.ndf")));
        Assert.False(File.Exists(Path.Combine(target, "GenerateMod.bat")));
    }
}
