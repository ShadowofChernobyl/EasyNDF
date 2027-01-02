using EasyNdf.App.Mods;
using EasyNdf.Data;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Tests;

/// <summary>
/// A mod whose file can't be read is in no list, but the order, the groups and the switches keep it: once its file is
/// put right, it is where it was, and on if it was. Every change to the list let go of it before.
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class UnreadableModTests : IDisposable
{
    private readonly List<Mod> modsMade = [];
    private readonly string run = " " + Guid.NewGuid().ToString("N")[..8];
    private readonly System.Text.Json.Nodes.JsonObject listBefore = ModStack.Saved();

    public void Dispose()
    {
        AppData.Current.ModStore.Unreadable.Clear();
        foreach (Mod mod in modsMade) AppData.Current.ModStore.Mods.Remove(mod);
        ModStack.PutBack(listBefore);
    }

    private Mod Made(string name, GameTitle? game = null, bool on = false)
    {
        var mod = new Mod { Name = name + run, Game = game ?? GameTitle.Warno };
        AppData.Current.ModStore.Add(mod);
        modsMade.Add(mod);
        // each at the list's end, so the tests start from the order the mods are made in
        ModStack.Drop(mod, null, Controls.DropSpot.After);
        if (on) ModStack.SetOn(mod, true);
        return mod;
    }

    /// <summary>The mod's file can't be read, as the app finds it at its start.</summary>
    private static void Lose(Mod mod, string? name = null)
    {
        AppData.Current.ModStore.Mods.Remove(mod);
        AppData.Current.ModStore.Unreadable.Add(new UnreadableMod(@"C:\Mods\x.mod.json", name ?? mod.Name, mod.Game, ModFileFault.Missing) { Line = 4 });
    }

    /// <summary>Its file was put right.</summary>
    private static void Return(Mod mod)
    {
        AppData.Current.ModStore.Unreadable.Clear();
        AppData.Current.ModStore.Mods.Add(mod);
    }

    /// <summary>The list of the mods made here, as "A, [Group: B, C], D".</summary>
    private string List()
    {
        var lines = new List<string>();
        Dictionary<Mod, ModGroup> groups = ModStack.GroupsOf(ModStack.Layout);
        foreach (Mod mod in ModStack.Ordered.Where(modsMade.Contains)) lines.Add((groups.GetValueOrDefault(mod) is ModGroup group ? group.Name + "/" : "") + mod.Name[..^run.Length]);
        return string.Join(" ", lines);
    }

    [Fact]
    public void It_keeps_its_place_and_stays_on_while_others_are_moved_and_switched()
    {
        Mod a = Made("A"), lost = Made("Lost", on: true), b = Made("B"), c = Made("C");
        Lose(lost);
        Assert.Equal("A B C", List());

        ModStack.SetOn(a, true);
        ModStack.Move(c, -1);
        ModStack.SetOn(b, true);
        ModStack.SetOn(b, false);
        Assert.Equal("A C B", List());
        Return(lost);

        Assert.Equal("A Lost C B", List());
        Assert.True(ModStack.IsOn(lost));
        Assert.True(ModStack.IsOn(a));
        Assert.False(ModStack.IsOn(b));
    }

    [Fact]
    public void One_that_was_off_comes_back_off()
    {
        Mod a = Made("A"), lost = Made("Lost");
        Lose(lost);
        ModStack.SetOn(a, true);
        Return(lost);
        Assert.False(ModStack.IsOn(lost));
    }

    [Fact]
    public void It_keeps_its_group()
    {
        Mod a = Made("A"), b = Made("B"), lost = Made("Lost"), c = Made("C");
        ModStack.AddGroup("G", b);
        ModStack.MoveToGroup(c, null);
        Assert.Equal("A C G/B G/Lost", List());
        Lose(lost);

        // the group renamed and switched, the mod before it taken out of the group, another put in
        ModGroup group = ModStack.GroupOf(b)!;
        ModStack.ChangeGroup("G", group with { Name = "H" });
        ModStack.ChangeGroup("H", group with { Name = "H", IsOn = false });
        ModStack.MoveToGroup(a, "H");
        ModStack.MoveToGroup(b, null);
        Assert.Equal("C B H/A", List());
        Return(lost);

        Assert.Equal("C B H/Lost H/A", List());
        Assert.False(ModStack.GroupOf(lost)!.IsOn);
        ModStack.DeleteGroup("H");
    }

    [Fact]
    public void In_no_group_it_stays_below_the_box_above_it()
    {
        Mod a = Made("A"), lost = Made("Lost"), b = Made("B");
        ModStack.AddGroup("G", a);
        ModStack.Drop(lost, null, Controls.DropSpot.After);
        ModStack.Move(lost, 1);
        Assert.Equal("G/A G/B Lost", List());
        Lose(lost);

        Mod c = Made("C");
        ModStack.MoveToGroup(c, "G");
        Assert.Equal("G/A G/B G/C", List());
        Return(lost);

        Assert.Equal("G/A G/B G/C Lost", List());
        ModStack.DeleteGroup("G");
    }

    [Fact]
    public void A_group_deleted_leaves_it_where_it_was()
    {
        Mod a = Made("A"), b = Made("B"), lost = Made("Lost"), c = Made("C");
        ModStack.AddGroup("G", b);
        Lose(lost);
        ModStack.DeleteGroup("G");
        Return(lost);
        Assert.Equal("A B Lost C", List());
    }

    /// <summary>Mods of one game are on at a time: switching on one of another game switches it off, as it does the mods that are there.</summary>
    [Fact]
    public void A_mod_of_another_game_switched_on_switches_it_off()
    {
        Mod lost = Made("Lost", GameTitle.SteelDivision2, on: true), same = Made("Same", GameTitle.SteelDivision2), other = Made("Other");
        Lose(lost);
        ModStack.SetOn(same, true);
        ModStack.SetOn(same, false);
        Return(lost);
        Assert.True(ModStack.IsOn(lost));

        Lose(lost);
        ModStack.SetOn(other, true);
        Return(lost);
        Assert.False(ModStack.IsOn(lost));
    }

    /// <summary>A mistake before the mod's name leaves only its file's name, in which some characters are others.</summary>
    [Fact]
    public void One_known_by_its_file_alone_keeps_its_place_too()
    {
        Mod a = Made("A"), lost = Made("Lost: 2?", on: true), b = Made("B");
        Lose(lost, FileNames.ForName(lost.Name));
        ModStack.Move(b, -1);
        Return(lost);
        Assert.Equal("B A Lost: 2?", List());
        Assert.True(ModStack.IsOn(lost));
    }

    [Fact]
    public void Every_mistake_has_its_words()
    {
        foreach (ModFileFault fault in Enum.GetValues<ModFileFault>())
            foreach (string? program in new[] { null, "Notepad++" })
                foreach (string reason in new[] { "", "not a mod" })
                {
                    var file = new UnreadableMod(@"C:\Mods\x.mod.json", "Smarter AI", GameTitle.Warno, fault) { Line = 1204, Name = "ModName", Reason = reason };
                    string message = MainView.WhatIsWrong(file, program), line = MainView.InShort(file, program);
                    Assert.Contains("\"Smarter AI\"", message);
                    Assert.EndsWith("try again.", message);
                    foreach (string words in new[] { message, line })
                    {
                        Assert.DoesNotContain("{", words);
                        Assert.DoesNotContain("Rules.", words);
                    }
                }
        Assert.Equal("Line 1,204 in the file of \"Smarter AI\" repeats \"ModName\". Delete one of them, then try again.",
            MainView.WhatIsWrong(new UnreadableMod("", "Smarter AI", GameTitle.Warno, ModFileFault.NameTwice) { Line = 1204, Name = "ModName" }, null));
        Assert.Equal("Not a mod", MainView.InShort(new UnreadableMod("", "Smarter AI", GameTitle.Warno, ModFileFault.Other) { Reason = "not a mod" }, null));
    }
}
