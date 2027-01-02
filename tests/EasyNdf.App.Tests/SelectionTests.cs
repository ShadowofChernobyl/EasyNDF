using EasyNdf.App.Controls;

namespace EasyNdf.App.Tests;

/// <summary>What is selected by clicks with Ctrl and Shift, and by Ctrl+A: units and weapons alike.</summary>
public class SelectionTests
{
    private static readonly string[] Shown = ["a", "b", "c", "d", "e"];

    private static Selection<string> With(params string[] chosen)
    {
        var selection = new Selection<string>(StringComparer.Ordinal);
        foreach (string one in chosen) selection.Toggle(one);
        return selection;
    }

    [Fact]
    public void A_click_selects_one_and_Ctrl_adds_one_or_takes_it_away()
    {
        Selection<string> selection = With("a", "c");

        Assert.Equal(["a", "c"], selection.All);
        Assert.Equal("c", selection.Selected);
        selection.Toggle("c");
        // the one clicked before is the pane's again
        Assert.Equal(("a", false), (selection.Selected, selection.IsSelected("c")));
        selection.Selected = "d";
        Assert.Equal(["d"], selection.All);
        selection.Toggle("d");
        Assert.Null(selection.Selected);
    }

    [Fact]
    public void Shift_selects_those_between_from_the_same_one_each_time()
    {
        Selection<string> selection = With("b");

        selection.SelectRange(Shown, "d");
        Assert.Equal(["b", "c", "d"], selection.All);
        selection.SelectRange(Shown, "a");
        Assert.Equal(["b", "a"], selection.All);
        Assert.Equal("a", selection.Selected);
        // from one the filters hide now: the one clicked alone
        selection.SelectRange(["c", "d"], "d");
        Assert.Equal(["d"], selection.All);
    }

    [Fact]
    public void Ctrl_A_keeps_the_one_clicked_last_for_the_pane()
    {
        Selection<string> selection = With("b");

        selection.SelectAll(Shown);

        Assert.Equal(5, selection.All.Count);
        Assert.Equal("b", selection.Selected);
        With().SelectAll(Shown);
    }

    [Fact]
    public void Several_are_let_go_when_the_filters_hide_them_and_one_alone_is_kept()
    {
        Selection<string> selection = With("a", "b", "c");

        selection.KeepOnly(["b", "c", "d"]);
        Assert.Equal(["b", "c"], selection.All);
        selection.Renew(one => one == "c" ? null : one);
        Assert.Equal(["b"], selection.All);
        selection.KeepOnly([]);
        Assert.Equal(["b"], selection.All);
    }

    [Fact]
    public void A_change_is_told_once_and_choosing_the_same_one_again_is_none()
    {
        Selection<string> selection = With("a");
        int told = 0;
        selection.Changed += () => told++;

        selection.Selected = "a";
        Assert.Equal(0, told);
        selection.SelectAll(Shown);
        Assert.Equal(1, told);
        // one of several clicked alone is a change, though it was the last
        selection.Selected = "a";
        Assert.Equal((2, 1), (told, selection.All.Count));
    }
}
