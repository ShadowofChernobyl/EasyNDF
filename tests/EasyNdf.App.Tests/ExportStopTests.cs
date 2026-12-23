using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.Data;

namespace EasyNdf.App.Tests;

/// <summary>An export writes nothing when what it made would stop the game's mod generation, and everything when it would not.</summary>
[Collection(AppModsTests.Name)]
public sealed class ExportStopTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNDF stop " + Guid.NewGuid());
    private readonly JsonNode? exportFolders = AppData.Current.State["exportFolders"]?.DeepClone();
    private Mod? mod;

    public ExportStopTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (mod is not null)
        {
            ModStack.SetOn(mod, false);
            AppData.Current.ModStore.Delete(mod);
        }
        // the open mod keeps the folder an export went to
        AppData.Current.State["exportFolders"] = exportFolders;
        Directory.Delete(folder, recursive: true);
    }

    private async Task<(FileRunner Runner, FileListModel Model, string Out)> Export(string weapon, bool holdBack)
    {
        string gfx = "GameData/Generated/Gameplay/Gfx", output = Path.Combine(folder, "out");
        (string Name, string Text)[] files =
        [
            ("WeaponDescriptor.ndf", "export WeaponDescriptor_A is TWeapon\n(\n    Ammunition = $/GFX/Weapon/Ammo_One\n    X = 1\n)\n"),
            ("Ammunition.ndf", "export Ammo_One is TAmmo\n(\n    X = 1\n)\n"),
            ("AmmunitionMissiles.ndf", "export Ammo_Two is TAmmo\n(\n    X = 1\n)\n"),
        ];
        var rule = new JsonObject
        {
            ["Name"] = "Swap", ["Kind"] = "Edit", ["Enabled"] = true, ["LogicGate"] = "All", ["Params"] = new JsonObject(),
            ["Conditions"] = new JsonArray(new JsonObject { ["Operand"] = "Descriptor Title", ["Operator"] = "Is Equal To", ["Value"] = "WeaponDescriptor_A" }),
            ["Actions"] = new JsonArray(new JsonObject { ["Target"] = "Ammunition", ["Operator"] = "Set To [int, float, string, boolean]", ["Value"] = "$/GFX/Weapon/" + weapon }),
        };
        mod = new Mod { Name = "Export stop test", Presets = [new ModPreset { Name = "Swap", AppliesTo = [.. files.Select(file => file.Name)], Rules = [rule] }] };
        AppData.Current.ModStore.Add(mod);
        ModStack.SetOn(mod, true);
        var model = new FileListModel();
        foreach ((string name, string text) in files) File.WriteAllText(Path.Combine(folder, name), text);
        await model.AddFiles([.. files.Select(file => new FileToAdd(file.Name, gfx, Path.Combine(folder, file.Name)))], fromFolder: false,
            (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));
        var runner = new FileRunner(model, new RunSettings { HoldBackFailing = holdBack });
        await runner.Run(write: true, () => Task.FromResult<string?>(output));
        return (runner, model, output);
    }

    [Fact]
    public async Task A_name_no_file_makes_stops_the_export_before_anything_is_written()
    {
        (FileRunner runner, FileListModel model, string output) = await Export("Ammo_Gone", holdBack: true);
        Assert.True(runner.Stopped);
        Assert.Equal(("WeaponDescriptor_A", "Ammo_Gone"), (runner.StopsGeneration.Single().Name!.In, runner.StopsGeneration[0].Name!.Name));
        Assert.False(Directory.Exists(output) && Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Any());
        Assert.DoesNotContain(model.Entries, entry => entry.Done);
    }

    [Fact]
    public async Task With_the_safety_check_off_the_files_are_written_and_the_problem_is_still_found()
    {
        (FileRunner runner, _, string output) = await Export("Ammo_Gone", holdBack: false);
        Assert.False(runner.Stopped);
        Assert.Single(runner.StopsGeneration);
        Assert.Contains("Ammo_Gone", File.ReadAllText(Directory.EnumerateFiles(output, "WeaponDescriptor.ndf", SearchOption.AllDirectories).Single()));
    }

    [Fact]
    public async Task With_nothing_wrong_the_files_held_are_written()
    {
        (FileRunner runner, FileListModel model, string output) = await Export("Ammo_Two", holdBack: true);
        Assert.Empty(runner.StopsGeneration);
        Assert.False(runner.Stopped);
        Assert.Contains("Ammo_Two", File.ReadAllText(Directory.EnumerateFiles(output, "WeaponDescriptor.ndf", SearchOption.AllDirectories).Single()));
        Assert.True(model.Entries.Single(entry => entry.Name == "WeaponDescriptor.ndf").Done);
    }
}
