using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.Data;
using EasyNdf.Data.FileList;

namespace EasyNdf.App.Tests;

/// <summary>
/// Two dictionary files of one name from a Source mod's Localisation folders (WiF's and another) both go into the mod's
/// own Localisation folder: the second is joined to the first, not written over it, and the Source's own copies are not
/// copied into the mod beside it, where their texts (YSM's main menu title) won over the Text rules'.
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class DictionaryJoinTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNdf.App.Tests", Guid.NewGuid().ToString("N"));
    private Mod? mod;

    public DictionaryJoinTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (mod is not null)
        {
            ModStack.SetOn(mod, false);
            AppData.Current.ModStore.Delete(mod);
        }
        Directory.Delete(folder, recursive: true);
    }

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Joined_dictionaries_keep_both_files_lines_the_later_winning()
    {
        string joined = FileRunner.JoinDictionaries("\"TOKEN\";\"REFTEXT\"\r\n\"A\";\"one\"\r\n\"B\";\"two\"\r\n", "\"TOKEN\";\"REFTEXT\"\r\n\"B\";\"zwei\"\r\n\"C\";\"drei\"\r\n");
        Assert.Equal("\"TOKEN\";\"REFTEXT\"\r\n\"A\";\"one\"\r\n\"B\";\"zwei\"\r\n\"C\";\"drei\"\r\n", joined);
    }

    [Fact]
    public async Task Two_source_dictionaries_become_one_with_the_text_rules_texts()
    {
        mod = new Mod
        {
            Name = "Dictionary join test",
            Presets = [new ModPreset { Name = "DJ (INTERFACE_OUTGAME.csv)", Rules = [new JsonObject { ["Name"] = "Title", ["Kind"] = "Text", ["Params"] = new JsonObject { ["Text"] = "YSMTIT;WTO title" } }] }],
        };
        AppData.Current.ModStore.Add(mod);
        ModStack.SetOn(mod, true);
        string source = Path.Combine(folder, "Mods", "Source");
        string first = Write(Path.Combine(source, "GameData", "Localisation", "WiF", "INTERFACE_OUTGAME.csv"), "\"TOKEN\";\"REFTEXT\"\r\n\"YSMTIT\";\"YSM title\"\r\n\"WIFX\";\"WiF text\"\r\n");
        string second = Write(Path.Combine(source, "GameData", "Localisation", "Other", "INTERFACE_OUTGAME.csv"), "\"TOKEN\";\"REFTEXT\"\r\n\"OTHERX\";\"Other text\"\r\n");
        string target = Path.Combine(folder, "Mods", "Target");
        Directory.CreateDirectory(Path.Combine(target, "GameData"));
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("INTERFACE_OUTGAME.csv", "GameData/Localisation/WiF", first), new FileToAdd("INTERFACE_OUTGAME.csv", "GameData/Localisation/Other", second)],
            fromFolder: false, (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));

        await new FileRunner(model, new RunSettings { AskExportFolder = false }).Run(write: true, () => Task.FromResult<string?>(target));

        string[] written = Directory.GetFiles(target, "INTERFACE_OUTGAME.csv", SearchOption.AllDirectories);
        string ours = Assert.Single(written);
        Assert.Equal(Path.Combine(target, "GameData", "Localisation", "Target", "INTERFACE_OUTGAME.csv"), ours);
        string text = File.ReadAllText(ours);
        Assert.Contains("\"WIFX\";\"WiF text\"", text);
        Assert.Contains("\"OTHERX\";\"Other text\"", text);
        Assert.Contains("\"YSMTIT\";\"WTO title\"", text);
        Assert.DoesNotContain("YSM title", text);
    }

    [Fact]
    public async Task A_translation_table_in_a_Localisation_folder_needs_no_LocalisationDicos()
    {
        string source = Path.Combine(folder, "Mods", "Source");
        string table = Write(Path.Combine(source, "GameData", "Localisation", "Database", "Translations.csv"), "\"TOKEN\";\"LANG\";\"REFTEXT\";\"TEXT\"\r\n");
        string dictionary = Write(Path.Combine(source, "GameData", "Localisation", "Own", "INTERFACE_OUTGAME.csv"), "\"TOKEN\";\"REFTEXT\"\r\n\"X\";\"x\"\r\n");
        string target = Path.Combine(folder, "Mods", "Target");
        Directory.CreateDirectory(Path.Combine(target, "GameData"));
        var model = new FileListModel();
        await model.AddFiles([new FileToAdd("Translations.csv", "GameData/Localisation/Database", table), new FileToAdd("INTERFACE_OUTGAME.csv", "GameData/Localisation/Own", dictionary)],
            fromFolder: false, (_, _) => Task.FromResult(new DuplicateAnswer(DuplicateChoice.KeepBoth, false)));
        DateTime before = DateTime.Now;

        await new FileRunner(model, new RunSettings { ExportEveryFile = true, AskExportFolder = false }).Run(write: true, () => Task.FromResult<string?>(target));

        List<string> warned = [.. Notices.Recent.Where(notice => notice.At >= before && notice.Text.Contains("LocalisationDicos.ndf")).Select(notice => notice.Text)];
        Assert.DoesNotContain(warned, text => text.Contains("Database"));
        Assert.NotEmpty(warned);
    }
}
