namespace EasyNdf.Data.Tests;

/// <summary>Which map mods are offered to start with an exported mod: map mods only, up to date, and not clashing with it.</summary>
public class MapModsTests
{
    private static readonly Dictionary<string, string> Game = new() { ["GFX/Weapon"] = "aaa", ["GFX/Unit"] = "bbb", ["Scenario/GFX/Skirmish"] = "ccc" };

    private static string Mod(string root, string folder, string name, string tags, int modGen, string hashes = "", int maps = 0)
    {
        string path = Path.Combine(root, folder);
        Directory.CreateDirectory(Path.Combine(path, "Maps"));
        File.WriteAllText(Path.Combine(path, "Config.ini"),
            $"[Properties]\nName = {name}\nTagList = {tags} ; Mod Steam Tags, do not modify\nModGenVersion = {modGen} ; ModGen revision, do not modify\n\n[Config] ; Used for mod compatibility check\n{hashes}");
        for (int map = 0; map < maps; map++) File.WriteAllText(Path.Combine(path, "Maps", $"Map{map}_Definition.dat"), "");
        return path;
    }

    [Fact]
    public void A_config_ini_is_read_with_its_comments_left_out()
    {
        ModConfig config = ModConfig.Parse(["[Properties]", "Name = Helbe", "TagList = Scenarios,Maps ; Mod Steam Tags", "ModGenVersion = 212400 ; ModGen",
            "[Config] ; Used for mod compatibility check", "GFX/Weapon=c4f2"]);

        Assert.Equal("Helbe", config.Name);
        Assert.Equal(["Scenarios", "Maps"], config.Tags);
        Assert.Equal(212400, config.ModGenVersion);
        Assert.Equal("c4f2", config.Hashes["GFX/Weapon"]);
    }

    [Fact]
    public void Only_up_to_date_map_mods_that_change_nothing_the_mod_changes_are_offered()
    {
        using var temp = new TemporaryFolder();
        string local = Path.Combine(temp.Path, "local"), workshop = Path.Combine(temp.Path, "workshop");
        Mod(local, "Helbe", "Helbe", "", 212400, maps: 2);                                  // no tags, but maps: a map mod
        Mod(local, "Empty", "Empty", "", 212400);                                           // no tags, no maps
        Mod(local, "MyMod", "MyMod", "Gameplay", 212400, "GFX/Weapon=aaa");                 // the mod itself
        Mod(workshop, "1", "Highway", "Scenarios,Maps", 135139, maps: 1);                   // too old
        Mod(workshop, "2", "Somero", "Scenarios,Maps", 197351, maps: 1);
        Mod(workshop, "3", "Playmobill", "Scenarios", 212400);                              // scenarios count as maps
        Mod(workshop, "4", "WTO", "Gameplay,Interface", 212400, "GFX/Unit=bbb");            // not a map mod
        Mod(workshop, "5", "Galactic", "Gameplay,Maps", 212400, "GFX/Weapon=aaa");          // shares GFX/Weapon with MyMod
        Mod(workshop, "6", "OldHashes", "Maps", 212400, "GFX/Unit=old");                    // built for another game version
        Mod(workshop, "7", "Helbe", "Maps", 212400, maps: 1);                               // same name as a local one
        Mod(workshop, "8", "Skirmish", "Maps", 201602, "Scenario/GFX/Skirmish=ccc", maps: 3);

        List<MapMod> found = MapMods.Find(Game, [(local, false), (workshop, true), (null, true)], "MyMod",
            ModConfig.Read(Path.Combine(local, "MyMod", "Config.ini")));

        Assert.Equal(["Helbe", "Somero", "Playmobill", "Skirmish"], found.Select(map => map.Name));
        Assert.False(found[0].Workshop);
        Assert.Equal(2, found[0].MapCount);
        Assert.True(found[3].Workshop);
    }

    [Fact]
    public void Maps_count_by_name_with_or_without_a_definition_file_and_old_ones_need_regenerating()
    {
        using var temp = new TemporaryFolder();
        string old = Mod(temp.Path, "Old", "Old", "", 212400), now = Mod(temp.Path, "New", "New", "", 212400);
        foreach (string file in new[] { "_1x1_A_Assets.dat", "_1x1_A_Definition.dat", "_1x1_A_Details.dat", "_2x2_B_Definition.dat" })
            File.WriteAllText(Path.Combine(old, "Maps", file), "");
        foreach (string file in new[] { "_1x1_A_asset.dat", "_1x1_A_Details.dat", "_2x2_B_Asset.dat", "Other.dat" })
            File.WriteAllText(Path.Combine(now, "Maps", file), "");

        Assert.Equal(2, MapMods.MapCount(old));
        Assert.Equal(2, MapMods.MapCount(now));
        Assert.True(MapMods.IsBuiltBefore217301(old));
        Assert.False(MapMods.IsBuiltBefore217301(now));
        List<MapMod> found = MapMods.Find(Game, [(temp.Path, false)], "MyMod", null);
        Assert.Equal([("New", false), ("Old", true)], found.Select(map => (map.Name, map.NeedsRegenerating)));
    }

    [Fact]
    public void Map_mods_from_before_217301_that_hold_ndf_files_are_left_out_as_they_stop_the_game()
    {
        using var temp = new TemporaryFolder();
        void Hold(string folder, string file)
        {
            string path = Path.Combine(temp.Path, folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        Mod(temp.Path, "Poland", "Poland", "Scenarios,Maps", 212400, maps: 1);
        Hold("Poland", "GameData/Localisation/Poland/LocalisationDicos.ndf");
        Mod(temp.Path, "Common", "Common", "Scenarios,Maps", 212400, maps: 1);
        Hold("Common", "CommonData/System/ClusterVersionOption.ndf");
        Mod(temp.Path, "Shores", "Urban Shores", "Scenarios,Maps", 201602, maps: 1);        // older still, but no .ndf file
        Hold("Shores", "GameData/Localisation/UNITS.csv");
        Mod(temp.Path, "Fulda", "WestFulda", "Scenarios,Maps", 217301, maps: 1);
        Hold("Fulda", "GameData/Localisation/WestFulda/LocalisationDicos.ndf");

        List<MapMod> found = MapMods.Find(Game, [(temp.Path, false)], "MyMod", null);

        Assert.Equal(["WestFulda", "Urban Shores"], found.Select(map => map.Name));
    }

    [Fact]
    public void Map_mods_made_for_an_older_version_come_last_with_the_reason()
    {
        using var temp = new TemporaryFolder();
        string local = Path.Combine(temp.Path, "local"), workshop = Path.Combine(temp.Path, "workshop");
        string poland = Mod(workshop, "1", "Poland", "Scenarios,Maps", 212400, maps: 1);
        Directory.CreateDirectory(Path.Combine(poland, "GameData"));
        File.WriteAllText(Path.Combine(poland, "GameData", "Dico.ndf"), "");
        Mod(workshop, "2", "Highway", "Scenarios,Maps", 135139, maps: 1);
        Mod(workshop, "3", "OldHashes", "Maps", 212400, "GFX/Unit=old");
        Mod(workshop, "4", "Helbe", "Maps", 135139, maps: 1);                               // an old copy of the local one
        Mod(workshop, "5", "Galactic", "Gameplay,Maps", 217301, "GFX/Weapon=aaa");          // shares GFX/Weapon with MyMod: not a matter of age
        Mod(workshop, "6", "Units", "Gameplay", 135139, "GFX/Unit=old");                    // not a map mod
        Mod(local, "Helbe", "Helbe", "Maps", 217301, maps: 2);

        List<MapMod> found = MapMods.FindWithOld(Game, [(local, false), (workshop, true)], "MyMod", new ModConfig("MyMod", [], 217301, new Dictionary<string, string> { ["GFX/Weapon"] = "aaa" }));

        Assert.Equal([("Helbe", MapAge.Current, 217301), ("Highway", MapAge.NotLoaded, 135139), ("OldHashes", MapAge.NotLoaded, 212400), ("Poland", MapAge.StopsTheGame, 212400)],
            found.Select(map => (map.Name, map.Age, map.ModGenVersion)));
    }

    [Fact]
    public void The_workshop_folder_is_beside_the_games_common_folder()
    {
        string? folder = MapMods.WorkshopFolder(Path.Combine("E:", "Steam", "steamapps", "common", "WARNO", "WARNO.exe"));

        Assert.Equal(Path.Combine("E:", "Steam", "steamapps", "workshop", "content", "1611600"), folder);
    }
}
