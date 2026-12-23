using System.Text.Json.Nodes;
using EasyNdf.App.Files;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Tests;

/// <summary>The Export window's recent folders: each game's own, and labels that tell folders of one name apart.</summary>
public sealed class RecentExportFoldersTests
{
    private static readonly (GameTitle, string)[] Installs = [(GameTitle.Warno, @"C:\Steam\WARNO")];

    [Fact]
    public void Each_game_has_its_own_folders()
    {
        var settings = new JsonObject { ["recentExportFolders"] = new JsonArray(@"C:\Steam\WARNO\Mods\Old", @"D:\Out") };
        RecentExportFolders.Remember(settings, @"D:\Tanks", GameTitle.SteelDivision2);
        RecentExportFolders.Remember(settings, @"D:\Planes", GameTitle.Warno);
        // a folder kept without its game: the one in WARNO's folder is WARNO's, the other either's
        Assert.Equal([@"D:\Tanks", @"D:\Out"], RecentExportFolders.For(settings, GameTitle.SteelDivision2, Installs));
        Assert.Equal([@"D:\Planes", @"C:\Steam\WARNO\Mods\Old", @"D:\Out"], RecentExportFolders.For(settings, GameTitle.Warno, Installs));
        // used for the other game since: it is that game's
        RecentExportFolders.Remember(settings, @"d:\tanks", GameTitle.Warno);
        Assert.DoesNotContain(@"D:\Tanks", RecentExportFolders.For(settings, GameTitle.SteelDivision2, Installs), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void One_games_exports_do_not_push_out_the_others()
    {
        var settings = new JsonObject();
        RecentExportFolders.Remember(settings, @"D:\Tanks", GameTitle.SteelDivision2);
        for (int number = 0; number < 15; number++) RecentExportFolders.Remember(settings, @"D:\Mod" + number, GameTitle.Warno);
        Assert.Equal([@"D:\Tanks"], RecentExportFolders.For(settings, GameTitle.SteelDivision2, []));
        Assert.Equal(10, RecentExportFolders.For(settings, GameTitle.Warno, []).Count);
    }

    [Fact]
    public void Folders_of_one_name_show_the_folder_that_differs()
    {
        Assert.Equal(["WTOArma (Steam)", "WTOArma (Share)", "YSM"], RecentExportFolders.Labels([@"C:\Steam\Mods\WTOArma", @"D:\Share\Mods\WTOArma", @"D:\Share\Mods\YSM"]));
        Assert.Equal(["Mod (A)", "Mod (B)", "Mod (E:)"], RecentExportFolders.Labels([@"C:\A\Mod\", @"C:\B\Mod", @"E:\Mod"]));
    }
}
