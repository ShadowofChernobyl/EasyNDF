namespace EasyNdf.Data.Tests;

/// <summary>Finding the mod a file is exported into, for "Generate the mod after export", and reading how its run went.</summary>
public class GameModFolderTests
{
    private static string MakeGame(string root, string script = "@echo off\r\nset GAME_NAME=WARNO\r\npython3 ..\\Utils\\Scripts\\GenerateMod.py \"%GAME_NAME%\" \"x\"\r\nPAUSE\r\n")
    {
        string mod = Path.Combine(root, "WARNO", "Mods", "MyMod");
        Directory.CreateDirectory(Path.Combine(mod, "GameData", "Generated", "Gameplay"));
        File.WriteAllText(Path.Combine(root, "WARNO", "WARNO.exe"), "");
        File.WriteAllText(Path.Combine(mod, GameModFolder.ScriptName), script);
        return mod;
    }

    [Fact]
    public void A_file_written_deep_in_the_mod_or_the_mods_folder_itself_finds_the_mod_and_the_game()
    {
        using var temp = new TemporaryFolder();
        string mod = MakeGame(temp.Path);

        GameModFolder found = GameModFolder.Of(Path.Combine(mod, "GameData", "Generated", "Gameplay", "Units.ndf"))!;

        Assert.Equal(mod, found.Folder);
        Assert.Equal("MyMod", found.Name);
        Assert.Equal("WARNO", found.GameName);
        Assert.Equal(Path.Combine(temp.Path, "WARNO", "WARNO.exe"), found.GameExe);
        Assert.Equal(mod, GameModFolder.Of(mod)!.Folder);
    }

    [Fact]
    public void A_folder_without_the_script_or_without_the_game_two_folders_up_is_no_mod()
    {
        using var temp = new TemporaryFolder();
        Directory.CreateDirectory(Path.Combine(temp.Path, "Mods", "Loose", "GameData"));
        Assert.Null(GameModFolder.Of(Path.Combine(temp.Path, "Mods", "Loose", "GameData")));

        string mod = MakeGame(temp.Path);
        File.Delete(Path.Combine(temp.Path, "WARNO", "WARNO.exe"));
        Assert.Null(GameModFolder.Of(mod));
    }

    [Fact]
    public void A_Steel_Division_2_script_names_no_game_and_the_game_is_found_by_its_exe()
    {
        using var temp = new TemporaryFolder();
        string mod = Path.Combine(temp.Path, "Steel Division 2", "Mods", "MyMod");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(temp.Path, "Steel Division 2", "SteelDivision2.exe"), "");
        File.WriteAllText(Path.Combine(mod, GameModFolder.ScriptName), "@echo off\r\n..\\..\\ModGen.exe /datapackonly /generateMod \"Mods/%CurrDirName%/\"\r\n");

        GameModFolder found = GameModFolder.Of(mod)!;

        Assert.Equal("Steel Division 2", found.GameName);
        Assert.True(found.IsSteelDivision2);
        // no mod or dev mode option: the mod is switched on in the game's mod list instead
        Assert.Equal("-skipintro", found.LaunchArguments(devMode: true, skipIntro: true));
        Assert.Equal("", found.LaunchArguments(devMode: false));
        Assert.True(GameModFolder.Succeeded(["Mod Generation Success"]));
    }

    [Fact]
    public void The_game_name_comes_from_the_script()
    {
        using var temp = new TemporaryFolder();
        string mod = MakeGame(temp.Path, "set GAME_NAME=SteelDivision2\r\n");
        File.WriteAllText(Path.Combine(temp.Path, "WARNO", "SteelDivision2.exe"), "");

        Assert.Equal("SteelDivision2", GameModFolder.Of(mod)!.GameName);
    }

    [Fact]
    public void A_run_succeeded_only_when_it_says_so_and_no_error_follows()
    {
        Assert.True(GameModFolder.Succeeded(["Generating mod...", "Generating Assets...", "Mod Generation Success!", "Copying mod gen data..."]));
        Assert.False(GameModFolder.Succeeded(["Generating mod...", "Error: Mod outdated. Update required."]));
        Assert.False(GameModFolder.Succeeded(["Mod Generation Success!", "Traceback (most recent call last):"]));
        Assert.False(GameModFolder.Succeeded(["Generating mod..."]));
    }

    [Fact]
    public void Dev_mode_adds_the_mods_root_data_as_its_launch_script_does()
    {
        var mod = new GameModFolder("C:/G/Mods/MyMod", "MyMod", "", "C:/G/WARNO.exe", "WARNO");

        Assert.Equal("-activatemods \"MyMod\"", mod.LaunchArguments(devMode: false));
        Assert.Equal("-activatemods \"MyMod\" -devmode -rootdata \"Mods/MyMod\"", mod.LaunchArguments(devMode: true));
        Assert.Equal("-activatemods \"MyMod\" -skipintro", mod.LaunchArguments(devMode: false, skipIntro: true));
    }

    [Fact]
    public void Map_mods_follow_the_mods_name_after_a_bar()
    {
        var mod = new GameModFolder("C:/G/Mods/MyMod", "MyMod", "", "C:/G/WARNO.exe", "WARNO");

        Assert.Equal("-activatemods \"MyMod|Helbe|Poland\" -skipintro", mod.LaunchArguments(devMode: false, skipIntro: true, ["Helbe", "Poland"]));
        Assert.Equal("-activatemods \"MyMod\"", mod.LaunchArguments(devMode: false, with: []));
    }

    [Fact]
    public void Dev_mode_beside_map_mods_leaves_out_hot_reload_which_takes_one_mod_only()
    {
        var mod = new GameModFolder("C:/G/Mods/MyMod", "MyMod", "", "C:/G/WARNO.exe", "WARNO");

        Assert.Equal("-activatemods \"MyMod|Helbe\" -devmode -uselocaldata", mod.LaunchArguments(devMode: true, with: ["Helbe"]));
        Assert.Equal("-activatemods \"MyMod|Helbe|WestFulda\" -devmode -uselocaldata -skipintro", mod.LaunchArguments(devMode: true, skipIntro: true, ["Helbe", "WestFulda"]));
        Assert.Equal("-activatemods \"MyMod\" -devmode -rootdata \"Mods/MyMod\"", mod.LaunchArguments(devMode: true, with: []));
    }

    [Fact]
    public void Steel_Division_2s_mod_list_names_the_mod_and_its_companions_and_keeps_its_note()
    {
        const string ModNote = ";Set every mod you want activated for the next game startup separated by a '|'.";

        Assert.Equal("[Config]\r\nActivatedMods = MyMod|Maps " + ModNote,
            GameModFolder.WithActivatedMods("[Config]\r\nActivatedMods = " + ModNote, ["MyMod", "Maps"]));
        // the game's own "Old|" is replaced, not added to
        Assert.Equal("[Config]\nActivatedMods = MyMod " + ModNote + "\n",
            GameModFolder.WithActivatedMods("[Config]\nActivatedMods = Old|" + ModNote + "\n", ["MyMod"]));
        Assert.Equal("[Config]\nActivatedMods = MyMod ;\nOther = 1\n", GameModFolder.WithActivatedMods("[Config]\nOther = 1\n", ["MyMod"]));
        Assert.Equal("[Config]\nActivatedMods = MyMod ;\n", GameModFolder.WithActivatedMods(null, ["MyMod", "mymod"]));
    }
}
