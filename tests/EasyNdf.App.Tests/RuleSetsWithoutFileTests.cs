using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.Data;
using EasyNdf.Data.FileList;

namespace EasyNdf.App.Tests;

/// <summary>
/// A run warns of the rule sets whose file is not on the list: their rules run nowhere, and the game then stops on
/// what other rules expect them to make (a stun descriptor added to DamageLevels.ndf, used in TacticalUnits.ndf, when
/// the Source mod folder had no DamageLevels.ndf).
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class RuleSetsWithoutFileTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNdf.App.Tests", Guid.NewGuid().ToString("N"));
    private Mod? mod;

    public RuleSetsWithoutFileTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (mod is not null)
        {
            ModStack.SetOn(mod, false);
            AppData.Current.ModStore.Delete(mod);
        }
        Directory.Delete(folder, recursive: true);
    }

    private static JsonObject Rule(string kind, bool enabled = true) => new()
    {
        ["Name"] = kind + " rule",
        ["Kind"] = kind,
        ["Enabled"] = enabled,
        ["LogicGate"] = "Any",
        ["Conditions"] = new JsonArray(new JsonObject { ["Operand"] = "Descriptor Title", ["Operator"] = "Contains", ["Value"] = "Ammo" }),
        ["Actions"] = new JsonArray(new JsonObject { ["Target"] = "X", ["Operator"] = "Set To", ["Value"] = "2" }),
    };

    [Fact]
    public async Task Rule_sets_whose_file_is_not_on_the_list_are_named()
    {
        mod = new Mod
        {
            Name = "Missing file test",
            Presets =
            [
                new ModPreset { Name = "MF (Ammunition.ndf)", Rules = [Rule("Edit")] },
                new ModPreset { Name = "MF (DamageLevels.ndf)", Rules = [Rule("Group"), Rule("Edit")] },
                // nothing to run: only a heading, or only rules switched off
                new ModPreset { Name = "MF (Terrains.ndf)", Rules = [Rule("Group")] },
                new ModPreset { Name = "MF (Ravitaillement.ndf)", Rules = [Rule("Edit", enabled: false)] },
                // names no file
                new ModPreset { Name = "MF notes", Rules = [Rule("Edit")] },
            ],
        };
        AppData.Current.ModStore.Add(mod);
        ModStack.SetOn(mod, true);
        string path = Path.Combine(folder, "Ammunition.ndf");
        File.WriteAllText(path, "export Ammo_One is TAmmo\n(\n    X = 1\n)\n");
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("Ammunition.ndf", "GameData/Generated/Gameplay/Gfx", path)], fromFolder: false,
            (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));

        // other mods that are on in the test data may add their own: only this mod's are looked at
        Assert.Equal([("MF (DamageLevels.ndf)", "DamageLevels.ndf")], FileRunner.RuleSetsWithoutFile(model.Entries.Where(entry => entry.On)).Where(each => each.RuleSet.StartsWith("MF ", StringComparison.Ordinal)));

        await new FileRunner(model, new RunSettings()).Run(write: false, () => Task.FromResult<string?>(null));
        Assert.Contains(Notices.Recent, notice => notice.Kind == NoticeKind.Problem && notice.Details.Contains("DamageLevels.ndf: MF rule set"));
    }

    [Fact]
    public async Task A_rule_set_named_with_a_dash_matches_its_file_in_CommonData()
    {
        mod = new Mod { Name = "Missing file test", Presets = [new ModPreset { Name = "MF Intro Video — Intro.ndf", Rules = [Rule("Edit")] }] };
        AppData.Current.ModStore.Add(mod);
        ModStack.SetOn(mod, true);
        string path = Path.Combine(folder, "Intro.ndf");
        File.WriteAllText(path, "IntroVideo is TVideo\n(\n    X = 1\n)\n");
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("Intro.ndf", "CommonData/LogoVideos", path)], fromFolder: true,
            (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));
        Assert.DoesNotContain(FileRunner.RuleSetsWithoutFile(model.Entries.Where(entry => entry.On)), each => each.RuleSet.StartsWith("MF ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Armory_changes_without_their_file_are_named_on_one_line_for_it()
    {
        static JsonObject ArmoryRule() => new() { ["Name"] = "Changed", ["Kind"] = "Edit", ["Enabled"] = true, ["Armory"] = new JsonObject { ["File"] = "WeaponDescriptor.ndf" } };
        mod = new Mod { Name = "Missing file test", Presets = [new ModPreset { Name = "Units", ArmoryPart = ArmoryPart.Units, Rules = [ArmoryRule()] }, new ModPreset { Name = "Weapons", ArmoryPart = ArmoryPart.Weapons, Rules = [ArmoryRule()] }] };
        AppData.Current.ModStore.Add(mod);
        ModStack.SetOn(mod, true);
        string path = Path.Combine(folder, "Ammunition.ndf");
        File.WriteAllText(path, "export Ammo_One is TAmmo\n(\n    X = 1\n)\n");
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("Ammunition.ndf", "GameData/Generated/Gameplay/Gfx", path)], fromFolder: false,
            (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));
        Assert.Contains(("WeaponDescriptor.ndf", "Armory unit changes, Armory weapon changes"), FileRunner.FilesNotOnList(model.Entries.Where(entry => entry.On)));
    }
}
