using System.Text.Json.Nodes;

namespace EasyNdf.Data.Tests;

public class OtherStoreTests
{
    [Fact]
    public void Settings_keep_saved_values_over_the_defaults()
    {
        using var folder = new TemporaryFolder();
        var store = new SettingsStore(folder.Path);
        var settings = store.LoadSettings();
        settings["decimals"] = 3;
        store.SaveSettings(settings);

        var loaded = new SettingsStore(folder.Path).LoadSettings();

        Assert.Equal(3, (int)loaded["decimals"]!);
        Assert.Equal("steam", (string?)loaded["theme"]);
    }

    [Fact]
    public void Settings_of_another_kind_are_taken_over_or_give_the_default()
    {
        using var folder = new TemporaryFolder();
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"),
            """{ "logCap": "750", "decimals": "many", "uiScale": 125, "undoSteps": "80", "tooltips": "false", "wrapRows": 1, "theme": ["x"], "cols": "all", "stamp": null, "panesAuto": "true", "edZoom": "14", "bevel": 1, "own": 5 }""");

        JsonObject loaded = new SettingsStore(folder.Path).LoadSettings();

        Assert.Equal(750, loaded["logCap"]!.GetValue<int>());
        Assert.Equal(2, loaded["decimals"]!.GetValue<int>());
        Assert.Equal("125", loaded["uiScale"]!.GetValue<string>());
        Assert.Equal("80", loaded["undoSteps"]!.GetValue<string>());
        Assert.False(loaded["tooltips"]!.GetValue<bool>());
        Assert.False(loaded["wrapRows"]!.GetValue<bool>());
        Assert.Equal("steam", loaded["theme"]!.GetValue<string>());
        Assert.IsType<JsonObject>(loaded["cols"]);
        Assert.Null(loaded["stamp"]);
        Assert.Equal(5, loaded["own"]!.GetValue<int>());
        // those without a default, which are read as a switch or a number all the same
        Assert.True(loaded["panesAuto"]!.GetValue<bool>());
        Assert.Equal(14, loaded["edZoom"]!.GetValue<double>());
        Assert.False(loaded.ContainsKey("bevel"));
    }

    [Fact]
    public void A_theme_file_round_trips_in_the_export_format()
    {
        using var folder = new TemporaryFolder();
        var store = new ThemeStore(folder.Path);
        store.Save(new CustomTheme { Name = "Mine", Scheme = "light", Colors = { ["bg"] = "#ffffff" } });

        CustomTheme theme = new ThemeStore(folder.Path).Themes.Single();

        Assert.Equal("light", theme.Scheme);
        Assert.Equal("#ffffff", theme.Colors["bg"]);
        Assert.Contains("\"EasyNDFTheme\": 1", File.ReadAllText(Directory.GetFiles(folder.Path).Single()));
    }

    [Fact]
    public void Filters_import_with_free_names_and_export_together()
    {
        using var folder = new TemporaryFolder();
        var store = new FilterStore(folder.Path);
        const string file = """{"EasyNDF":"descriptor filters","Version":1,"Filters":{"Long range":{"Gate":"Any","Conditions":[{"On":true,"Name":"","Property":"MaximumRangeGRU","Test":"is greater than","Value":"1000"}]}}}""";

        Assert.Equal(1, store.Import(file, "a.json"));
        Assert.Equal(1, store.Import(file, "a.json"));

        var again = new FilterStore(folder.Path);
        Assert.Equal(["Long range", "Long range (2)"], again.Filters.Select(f => f.Name).Order());
        Assert.Equal("Any", again.Filters[0].Gate);
        Assert.Throws<ModFileException>(() => store.Import("{}", "b.json"));
    }
}

public class ScanStoreTests
{
    [Fact]
    public void Scans_are_saved_as_before_and_read_back()
    {
        using var folder = new TemporaryFolder();
        string path = Path.Combine(folder.Path, "scans.json");
        var store = new ScanStore(path);
        store.Scans["Gameplay/Gfx/Ammunition.ndf"] = new ScanInfo(["Damage", "MaxRange"], ["Ammo_A", "Ammo_\"B\""], ["TAmmunitionDescriptor"]);
        store.Scans["Other.ndf"] = new ScanInfo([], ["Ünïcode"], []);

        store.Save();

        // the same text as the whole file built in memory and written, as it was saved before
        var before = new JsonObject();
        foreach ((string key, ScanInfo scan) in store.Scans)
            before[key] = new JsonObject
            {
                ["names"] = new JsonArray([.. scan.Names.Select(n => JsonValue.Create(n))]),
                ["titles"] = new JsonArray([.. scan.Titles.Select(n => JsonValue.Create(n))]),
                ["types"] = new JsonArray([.. scan.Types.Select(n => JsonValue.Create(n))]),
            };
        Assert.Equal(JsonFiles.ToText(before), File.ReadAllText(path));
        var read = new ScanStore(path);
        Assert.Equal(["Damage", "MaxRange"], read.Scans["Gameplay/Gfx/Ammunition.ndf"].Names);
        Assert.Equal(["Ammo_A", "Ammo_\"B\""], read.Scans["Gameplay/Gfx/Ammunition.ndf"].Titles);
        Assert.Equal(["Ünïcode"], read.Scans["Other.ndf"].Titles);
    }

    [Fact]
    public void A_scans_file_that_cannot_be_read_leaves_no_scans()
    {
        using var folder = new TemporaryFolder();
        string path = Path.Combine(folder.Path, "scans.json");
        File.WriteAllText(path, "{ \"A.ndf\": { \"names\": [\"Damage\"");

        Assert.Empty(new ScanStore(path).Scans);
    }
}
