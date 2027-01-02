using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Tests;

/// <summary>What an import says of the files a mod file had none or damaged ones of: which they are, and that each is there again once chosen.</summary>
public class LeftOutFileTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private static JsonObject FileRule(string name, string stored, string chosen, bool on = true)
    {
        JsonObject rule = RuleLoading.NewRule("File");
        rule["Name"] = name;
        rule["Enabled"] = on;
        rule["Params"]!["Destination"] = "GameData/Assets/" + name + ".fbx";
        rule["Params"]!["Stored"] = stored;
        rule["Params"]!["ChosenName"] = chosen;
        return rule;
    }

    private static byte[] Content(string name) => Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(name + " has a content of its own. ", 40)));

    /// <summary>A mod with three files; the store it is exported from lacks the third.</summary>
    private static (Mod Mod, ModFileStore Store, string Good, string Bad) Sample(TemporaryFolder folder)
    {
        var store = new ModFileStore(Path.Combine(folder.Path, "store"));
        string good = store.Keep(Content("Good"), "Good.fbx"), bad = store.Keep(Content("Bad"), "Bad.fbx");
        var mod = new Mod { Name = "WA", Presets = [new ModPreset { Name = "Files", Rules = [FileRule("First", good, "Good.fbx"), FileRule("Second", bad, "Bad.fbx", on: false), FileRule("Third", ModFileStore.NameFor([1], "x.fbx"), "")] }] };
        return (mod, store, good, bad);
    }

    /// <summary>The mod as another computer gets it: read, its files kept, and what is left out.</summary>
    private static List<LeftOutFile> Import(List<Mod> read, ModFileStore store, Func<string, bool>? hasPicture = null)
    {
        var leftOut = new List<LeftOutFile>();
        foreach (Mod mod in read)
        {
            var had = new HashSet<string>([.. mod.CarriedFiles.Keys, .. mod.CarriedPictures.Keys, .. mod.DamagedFiles], StringComparer.OrdinalIgnoreCase);
            store.KeepCarried(mod.CarriedFiles);
            leftOut.AddRange(LeftOutFile.In(mod, name => store.PathOf(name) is not null, hasPicture ?? (_ => false), had));
        }
        return leftOut;
    }

    private static string[] Say(IEnumerable<LeftOutFile> files) => [.. files.Select(file => file.Name + (file.IsDamaged ? " damaged, " : " missing, ") + file.Rule)];

    [Fact]
    public void A_package_with_a_damaged_file_comes_in_and_says_which_it_is()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, string good, string bad) = Sample(folder);
        using var package = new MemoryStream();
        ModPackage.Write(package, mod, isOn: true, store, null);
        byte[] bytes = package.ToArray();
        // the packed bytes begin right after the entry's name: a first one no packed stream can have
        int name = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes("files/" + bad));
        bytes[name + ("files/" + bad).Length] = 0xFF;

        List<Mod> read = ModPackage.Read(new MemoryStream(bytes), "WA.mod.zip");

        Assert.Equal([good], read[0].CarriedFiles.Keys);
        Assert.Equal([bad], read[0].DamagedFiles);
        // a rule that is off counts too, and one never told its file's name goes by where the file goes
        Assert.Equal(["Bad.fbx damaged, Second", "Third.fbx missing, Third"], Say(Import(read, new ModFileStore(Path.Combine(folder.Path, "theirs")))));
        // here already, from an earlier import: nothing to choose again
        Assert.Equal(["Third.fbx missing, Third"], Say(Import(ModPackage.Read(new MemoryStream(bytes), "WA.mod.zip"), store)));
    }

    [Theory]
    [InlineData("not base64!")]
    // whole, but not the file its name says
    [InlineData("AAAA")]
    public void A_mod_file_with_a_damaged_file_says_which_it_is(string content)
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _, string bad) = Sample(folder);
        JsonObject json = JsonNode.Parse(ModFiles.ExportText(mod, isOn: true, store))!.AsObject();
        json["Files"]![bad] = content;
        json["Pictures"] = new JsonObject { ["Fake.png"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("text")) };

        List<Mod> read = ModFiles.Read(json.ToJsonString(), "WA.mod.json");

        Assert.Contains("Fake.png", read[0].DamagedFiles);
        Assert.Equal(["Bad.fbx damaged, Second", "Third.fbx missing, Third"], Say(Import(read, new ModFileStore(Path.Combine(folder.Path, "theirs")))));
    }

    [Fact]
    public void A_picture_of_the_Armory_is_said_by_the_rule_that_copies_it()
    {
        // as the Armory makes them: the rule of the change, and the File rule that copies its picture
        static JsonObject Rule(string kind, string name, JsonObject armory) => new() { ["Name"] = name, ["Kind"] = kind, ["Params"] = new JsonObject { ["Stored"] = "", ["ChosenName"] = "x" }, [DivisionChangeRules.ArmoryKey] = armory };
        var change = new JsonObject { [DivisionChangeRules.PictureFileKey] = @"C:\EasyNDF\Pictures\Tank.png", [DivisionChangeRules.PicturePathKey] = "Assets/2D/Tank.png", ["FilesInRule"] = true };
        var copies = new JsonObject
        {
            [DivisionChangeRules.PictureFileKey] = @"C:\EasyNDF\Pictures\Tank.png", [DivisionChangeRules.PicturePathKey] = "Assets/2D/Tank.png",
            [UnitChangeRules.CarriedFilesKey] = new JsonArray(new JsonObject { ["File"] = "C:/EasyNDF/Pictures/Hull.fbx", ["Path"] = "Assets/3D/Hull.fbx" }),
        };
        var mod = new Mod { Name = "WA", Presets = [new ModPreset { Name = "Units", Rules = [Rule("Edit", "Tank", change), Rule("File", "Tank.png → GameData", copies)] }] };
        var there = new HashSet<string>();

        List<LeftOutFile> files = LeftOutFile.In(mod, _ => false, there.Contains, new HashSet<string> { "Hull.fbx" });

        Assert.Equal(["Tank.png missing, Tank.png → GameData", "Hull.fbx damaged, Tank.png → GameData"], Say(files));
        there.Add("Tank.png");
        Assert.Equal([false, true], files.Select(file => file.IsStillOut([mod], _ => false, there.Contains)));
        // the Armory made its rules again, for another model
        copies[UnitChangeRules.CarriedFilesKey]![0]!["File"] = "C:/EasyNDF/Pictures/Other.fbx";
        Assert.False(files[1].IsStillOut([mod], _ => false, there.Contains));
    }

    [Fact]
    public void A_file_is_off_the_list_once_its_rule_has_one()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, _, _, _) = Sample(folder);
        var theirs = new ModFileStore(Path.Combine(folder.Path, "theirs"));
        bool Has(string name) => theirs.PathOf(name) is not null;
        List<LeftOutFile> files = LeftOutFile.In(mod, Has, _ => false, new HashSet<string>());
        bool[] Still() => [.. files.Select(file => file.IsStillOut([mod], Has, _ => false))];
        JsonArray rules = mod.Presets[0].Rules;
        Assert.Equal([true, true, true], Still());

        // chosen again: the same file, another one, and one Windows would not let it read
        rules[0]!["Params"]!["Stored"] = theirs.Keep(Content("Good"), "Good.fbx");
        rules[1]!["Params"]!["Stored"] = theirs.Keep(Content("New"), "New.fbx");
        rules[2]!["Params"]!["Stored"] = "";
        Assert.Equal([false, false, true], Still());

        // moved up its rule set, it is found by its name; deleted, there is nothing left to choose
        JsonNode third = rules[2]!;
        rules.RemoveAt(2);
        rules.Insert(0, third);
        Assert.Same(third, files[2].RuleIn([mod])?.Rule);
        rules.RemoveAt(0);
        Assert.Null(files[2].RuleIn([mod]));
        Assert.Equal([false, false, false], Still());
        Assert.Null(files[0].RuleIn([]));
    }
}
