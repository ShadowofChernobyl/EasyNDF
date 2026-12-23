using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Mods as packages (.mod.zip) and mod files carrying the pictures their Armory changes name: an export carries the
/// mod whole, an import reads it back, a package can put nothing anywhere else, and a mod file of an earlier version
/// reads as it always did.
/// </summary>
public class ModPackageTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] OtherPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9, 9];
    private const string Emblem = @"C:\Users\Someone\AppData\Local\EasyNDF\Pictures\WA - Emblem.png";
    private const string Card = @"C:\Users\Someone\AppData\Local\EasyNDF\Pictures\WA - Tank.png";

    /// <summary>How a shared mod names a picture: by its file name, in a folder with nobody's name in it.</summary>
    private static string Shared(string path) => @"C:\EasyNDF\Pictures\" + path.Split('\\')[^1];

    private static JsonObject FileRule(string stored)
    {
        JsonObject rule = RuleLoading.NewRule("File");
        rule["Params"]!["Destination"] = "GameData/Logo.png";
        rule["Params"]!["Stored"] = stored;
        rule["Params"]!["ChosenName"] = "Logo.png";
        return rule;
    }

    /// <summary>A mod with a File rule, a division with its own emblem and a unit with its own card picture.</summary>
    private static (Mod Mod, ModFileStore Store, string Stored) Sample(TemporaryFolder folder)
    {
        var store = new ModFileStore(Path.Combine(folder.Path, "store"));
        string stored = store.Keep(Encoding.UTF8.GetBytes("logo"), "Logo.png");
        var mod = new Mod { Name = "WA" };
        mod.Presets.Add(new ModPreset { Name = "WA Files", Rules = [FileRule(stored)] });
        mod.Divisions.Add(new ModDivision { Descriptor = "Descriptor_Deck_Division_US_Test_multi", EmblemFile = Emblem });
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "Descriptor_Unit_Tank_US", PictureFile = Card });
        return (mod, store, stored);
    }

    private static byte[]? Pictures(string path) =>
        path == Emblem ? Png : path == Card ? OtherPng : null;

    private static readonly byte[] Fbx = [.. "Kaydara FBX Binary  "u8, 0, 0x1A, 0, 7];

    [Fact]
    public void A_shared_mod_carries_its_3D_models_and_never_the_users_folders()
    {
        const string kept = @"C:\Users\Someone\AppData\Local\EasyNDF\Pictures\WA - Tank - M2.fbx", skin = @"C:\Users\Someone\AppData\Local\EasyNDF\Mods\WA\Armory Pictures\WA - Tank - Hull.png";
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _) = Sample(folder);
        mod.UnitEdits[0].OwnModel = new OwnModel { Key = "EZ_Tank", Files = [new OwnModelFile(kept, "M2.fbx", "High"), new OwnModelFile(skin, "Hull.png")] };
        mod.Nations.Add(new ModNation { Code = "AUT", Name = "Austria", FlagFile = Emblem });
        mod.Specialties.Add(new ModSpecialty { Name = "_x", PictureFile = Card });
        // the rule that copies them, beside one naming an .ndf file
        mod.Presets.Add(new ModPreset { Name = "Units", ArmoryPart = ArmoryPart.Units, Rules = [new JsonObject { ["Name"] = "Model", ["Kind"] = "Add", ["Armory"] = new JsonObject
        {
            ["File"] = "SharedResources.ndf", ["Files"] = new JsonArray(new JsonObject { ["File"] = kept, ["Path"] = "Assets/M2.fbx" }),
        } }] });
        byte[]? Bytes(string path) => path == kept ? Fbx : path == skin ? Png : Pictures(path);

        using var package = new MemoryStream();
        ModPackage.Write(package, mod, isOn: true, store, Bytes);
        package.Position = 0;
        Mod fromPackage = Assert.Single(ModPackage.Read(package, "WA.mod.zip"));
        string text = ModFiles.ExportText(mod, true, store, Bytes), backup = ModFiles.BackupText([mod], store, Bytes);
        using (var zip = new ZipArchive(package, ZipArchiveMode.Read))
        using (var reader = new StreamReader(zip.GetEntry("mod.json")!.Open()))
            Assert.All([reader.ReadToEnd(), text, backup], each => Assert.DoesNotContain("Someone", each));
        foreach (Mod read in new[] { fromPackage, Assert.Single(ModFiles.Read(text, "WA.mod.json")), Assert.Single(ModFiles.Read(backup, "backup.json")) })
        {
            Assert.Equal(Fbx, read.CarriedPictures["WA - Tank - M2.fbx"]);
            Assert.Equal(Png, read.CarriedPictures["WA - Tank - Hull.png"]);
            Assert.EndsWith(@"\Pictures\WA - Tank - M2.fbx", read.UnitEdits[0].OwnModel!.Files[0].Kept);
            Assert.Contains("\"SharedResources.ndf\"", ModFiles.StoredText(read));
        }
        // kept under another name on import: the model follows
        ModFiles.RepointPictures(fromPackage, new Dictionary<string, string> { ["WA - Tank - M2.fbx"] = @"D:\Here\M2 (2).fbx" });
        Assert.Equal(@"D:\Here\M2 (2).fbx", fromPackage.UnitEdits[0].OwnModel!.Files[0].Kept);
        Assert.DoesNotContain("Tank - M2.fbx", ModFiles.StoredText(fromPackage));
        // the mod itself names them where they are
        Assert.Equal(kept, mod.UnitEdits[0].OwnModel!.Files[0].Kept);
    }

    [Fact]
    public void A_backups_mods_share_its_files_rather_than_each_reading_them_again()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, string stored) = Sample(folder);
        var other = new Mod { Name = "Other", Presets = [new ModPreset { Name = "Other Files", Rules = [FileRule(stored)] }] };
        List<Mod> read = ModFiles.Read(Encoding.UTF8.GetBytes(ModFiles.BackupText([mod, other], store, Pictures, each => each == other)), "backup.json");
        Assert.Equal([false, true], read.Select(each => each.WasOn));
        Assert.Null(ModFiles.Read(ModFiles.BackupText([mod]), "backup.json")[0].WasOn);
        Assert.Equal(["WA", "Other"], read.Select(each => each.Name));
        Assert.Equal(Encoding.UTF8.GetBytes("logo"), read[0].CarriedFiles[stored]);
        Assert.Same(read[0].CarriedFiles, read[1].CarriedFiles);
        Assert.Same(read[0].CarriedPictures, read[1].CarriedPictures);
        Assert.Contains("WA - Tank.png", ModFiles.PictureNamesOf(read[0]));
        Assert.Empty(ModFiles.PictureNamesOf(read[1]));
    }

    [Fact]
    public void A_backup_holds_each_mods_own_package_and_reads_back_one_at_a_time()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, string stored) = Sample(folder);
        // two mods whose names give one file name, and one with no rule sets
        Mod[] others = [new Mod { Name = "A?" }, new Mod { Name = "A*", Presets = [new ModPreset { Name = "Star", Rules = [RuleLoading.NewRule("Edit")] }] }];
        string path = Path.Combine(folder.Path, "EasyNDF Mods Backup.zip");
        File.WriteAllText(path, "an earlier backup");
        var started = new List<int>();
        ModBackup.Write(path, [(mod, true), (others[0], false), (others[1], true)], store, Pictures, started.Add);

        Assert.Equal([0, 1, 2], started);
        Assert.Equal([path], Directory.GetFiles(folder.Path));
        IReadOnlyList<string> packages = ModBackup.PackagesIn(path);
        Assert.Equal(["WA.mod.zip", "A_.mod.zip", "A_ (2).mod.zip"], packages);
        List<Mod> read = [.. packages.Select(package => Assert.Single(ModBackup.Read(path, package)))];
        Assert.Equal([("WA", true), ("A?", false), ("A*", true)], read.Select(each => (each.Name, each.WasOn!.Value)));
        Assert.Equal(Encoding.UTF8.GetBytes("logo"), read[0].CarriedFiles[stored]);
        Assert.Equal(Png, read[0].CarriedPictures["WA - Emblem.png"]);
        Assert.Equal("Star", Assert.Single(read[2].Presets).Name);
    }

    [Fact]
    public void An_imported_mods_Armory_rules_count_as_the_same_and_changed_ones_do_not()
    {
        static Mod With(string value) => new()
        {
            Name = "WA", Presets = [new ModPreset { Name = "Units", ArmoryPart = ArmoryPart.Units, Rules = [JsonNode.Parse("""{"Name":"Tank","Kind":"Edit","Actions":[{"Name":"","Target":"MaxSpeedInKmph","Operator":"Set To","Value":"VALUE"}]}""".Replace("VALUE", value))] }],
        };
        Mod imported = ModFiles.Read(ModFiles.ExportText(With("80")), "WA.mod.json").Single();
        Assert.NotEqual(ModFiles.StoredText(With("80")), ModFiles.StoredText(imported));
        Assert.True(ArmoryPresets.SameRules(With("80"), imported));
        Assert.False(ArmoryPresets.SameRules(With("90"), imported));
    }

    [Fact]
    public void Other_files_are_no_backup()
    {
        using var folder = new TemporaryFolder();
        string notZip = Path.Combine(folder.Path, "a.zip"), game = Path.Combine(folder.Path, "b.zip");
        File.WriteAllText(notZip, "text");
        using (ZipArchive zip = ZipFile.Open(game, ZipArchiveMode.Create)) zip.CreateEntry("GameData/Units.ndf");
        Assert.Empty(ModBackup.PackagesIn(notZip));
        Assert.Empty(ModBackup.PackagesIn(game));
        Assert.Empty(ModBackup.PackagesIn(Path.Combine(folder.Path, "gone.zip")));
        Assert.Throws<ModFileException>(() => ModBackup.Read(game, "WA.mod.zip"));
    }

    [Fact]
    public void A_package_carries_the_mod_its_files_and_its_pictures()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, string stored) = Sample(folder);
        using var package = new MemoryStream();
        ModPackage.Write(package, mod, isOn: false, store, Pictures);
        package.Position = 0;

        Mod read = Assert.Single(ModPackage.Read(package, "WA.mod.zip"));
        Assert.Equal("WA", read.Name);
        Assert.False(read.WasOn);
        Assert.Equal(Encoding.UTF8.GetBytes("logo"), read.CarriedFiles[stored]);
        Assert.Equal(Png, read.CarriedPictures["WA - Emblem.png"]);
        Assert.Equal(OtherPng, read.CarriedPictures["WA - Tank.png"]);
        Assert.Equal(Shared(Emblem), read.Divisions[0].EmblemFile);
    }

    [Fact]
    public void A_mod_file_carries_its_pictures_too_and_reads_them_back()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _) = Sample(folder);
        Mod read = ModFiles.Read(ModFiles.ExportText(mod, isOn: true, store, Pictures), "WA.mod.json")[0];
        Assert.Equal(2, read.CarriedPictures.Count);
        Assert.Equal(Png, read.CarriedPictures["WA - Emblem.png"]);
    }

    [Fact]
    public void A_backup_carries_every_mods_pictures()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _) = Sample(folder);
        List<Mod> read = ModFiles.Read(ModFiles.BackupText([mod], store, Pictures), "backup.json");
        Assert.Equal(OtherPng, Assert.Single(read).CarriedPictures["WA - Tank.png"]);
    }

    [Fact]
    public void A_mod_file_without_pictures_reads_as_before_and_an_export_without_a_finder_leaves_them_out()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _) = Sample(folder);
        string text = ModFiles.ExportText(mod, isOn: true, store);
        Assert.Null(JsonNode.Parse(text)![ModFiles.PicturesKey]);
        Mod read = ModFiles.Read(text, "WA.mod.json")[0];
        Assert.Empty(read.CarriedPictures);
        Assert.Equal(Shared(Card), read.UnitEdits[0].PictureFile);
    }

    [Fact]
    public void A_package_never_takes_an_entry_outside_its_three_kinds_nor_a_picture_that_is_not_a_png()
    {
        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] bytes) { using Stream entry = zip.CreateEntry(name).Open(); entry.Write(bytes); }
            Add("mod.json", Encoding.UTF8.GetBytes("""{ "ModName": "Evil", "FormatVersion": 1, "Game": "WARNO", "Presets": [] }"""));
            Add("../../outside.png", Png);
            Add("pictures/../escape.png", Png);
            Add("pictures/sub/deep.png", Png);
            Add("pictures/notes.txt", Encoding.UTF8.GetBytes("text"));
            Add("pictures/fake.png", Encoding.UTF8.GetBytes("not a picture"));
            Add("pictures/good.png", Png);
            Add("files/not-a-stored-name.png", Png);
        }
        package.Position = 0;
        Mod read = Assert.Single(ModPackage.Read(package, "Evil.mod.zip"));
        Assert.Equal(["good.png"], read.CarriedPictures.Keys);
        Assert.Empty(read.CarriedFiles);
    }

    [Fact]
    public void A_damaged_package_is_refused_with_a_reason_and_nothing_else()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, ModFileStore store, _) = Sample(folder);
        using var whole = new MemoryStream();
        ModPackage.Write(whole, mod, isOn: true, store, Pictures);
        byte[] bytes = whole.ToArray();
        var random = new Random(1129);
        var damaged = new List<byte[]>();
        // cut short at every length, and with bytes changed here and there
        for (int length = 0; length < bytes.Length; length += Math.Max(1, bytes.Length / 400)) damaged.Add(bytes[..length]);
        for (int round = 0; round < 400; round++)
        {
            byte[] copy = (byte[])bytes.Clone();
            for (int change = 0; change < 1 + round % 6; change++) copy[random.Next(copy.Length)] = (byte)random.Next(256);
            damaged.Add(copy);
        }
        foreach (byte[] package in damaged)
        {
            using var input = new MemoryStream(package);
            try { ModPackage.Read(input, "WA.mod.zip"); }
            catch (ModFileException) { }
        }
    }

    [Fact]
    public void A_file_that_is_not_a_package_is_refused_with_a_reason()
    {
        using var notZip = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        Assert.Throws<ModFileException>(() => ModPackage.Read(notZip, "x.mod.zip"));
        using var noMod = new MemoryStream();
        using (var zip = new ZipArchive(noMod, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntry("readme.txt");
        noMod.Position = 0;
        Assert.Throws<ModFileException>(() => ModPackage.Read(noMod, "x.mod.zip"));
    }

    [Fact]
    public void Repointing_moves_every_place_a_picture_is_named()
    {
        using var folder = new TemporaryFolder();
        (Mod mod, _, _) = Sample(folder);
        mod.Presets.Add(new ModPreset { Name = "Divisions", Rules = [new JsonObject { ["Kind"] = "Edit", ["Armory"] = new JsonObject { ["PictureFile"] = Emblem } }] });
        ModFiles.RepointPictures(mod, new Dictionary<string, string> { ["WA - Emblem.png"] = @"D:\Here\WA - Emblem (2).png" });
        Assert.Equal(@"D:\Here\WA - Emblem (2).png", mod.Divisions[0].EmblemFile);
        Assert.Equal(@"D:\Here\WA - Emblem (2).png", (string?)mod.Presets[1].Rules[0]!["Armory"]!["PictureFile"]);
        Assert.Equal(Card, mod.UnitEdits[0].PictureFile);
    }
}
