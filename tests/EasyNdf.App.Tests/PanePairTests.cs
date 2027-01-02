using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Controls;

namespace EasyNdf.App.Tests;

/// <summary>
/// A tab's two panes keep their place in the grid when only their sizes change (the Armory's sub-tabs and divisions
/// change the part of the second pane shown), and are laid out exactly as a pair laid out anew at that size.
/// </summary>
public sealed class PanePairTests
{
    [Fact]
    public void Changing_the_part_shown_keeps_the_same_panes_and_sizes_them_as_a_new_pair() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairPart");
        List<UIElement> before = [.. pair.Children.Cast<UIElement>()];
        pair.SecondPart = 0.4;
        Assert.Equal(before, pair.Children.Cast<UIElement>());

        PanePair fresh = NewPair("pairPart", part: 0.4);
        Assert.Equal(Layout(fresh), Layout(pair));
    });

    [Fact]
    public void Folding_and_opening_again_gives_the_same_panes_in_the_same_places() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairFold");
        List<UIElement> before = [.. pair.Children.Cast<UIElement>()];
        string layoutBefore = Layout(pair);
        pair.Fold(true);
        Assert.Equal(3, pair.Children.Count);
        Assert.Equal("Auto", pair.ColumnDefinitions[2].Width.ToString());
        pair.Fold(false);
        Assert.Equal(before, pair.Children.Cast<UIElement>());
        Assert.Equal(layoutBefore, Layout(pair));
    });

    [Fact]
    public void A_new_main_pane_takes_the_old_ones_place() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairMain");
        var newMain = new Border();
        pair.Main = newMain;
        Assert.Same(newMain, pair.Children[0]);
        Assert.Equal(3, pair.Children.Count);
        Assert.Equal(0, Grid.GetColumn(newMain));
    });

    [Fact]
    public void A_window_made_smaller_takes_room_from_the_second_pane_and_gives_it_back() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairSmaller");
        double[] wide = WidthsIn(pair, 1500);
        Assert.Equal(686, wide[2]); // 46% of the room
        Assert.Equal([320, 9, 571], WidthsIn(pair, 900));
        Assert.Equal(900, pair.ActualWidth); // nothing past the edge
        Assert.Equal(wide, WidthsIn(pair, 1500));
    });

    [Fact]
    public void The_first_width_in_a_small_window_is_measured_in_the_room_there_is() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairSmallFirst");
        Assert.Equal([346, 9, 295], WidthsIn(pair, 650)); // 46% of 641, not of the 800 the pane's width before the first layout takes
        Assert.Equal(650, pair.ActualWidth);
    });

    [Fact]
    public void A_width_set_in_a_small_window_shows_whole_in_a_larger_one() => WindowThread.Run(() =>
    {
        PanePair pair = NewPair("pairSetSmall");
        WidthsIn(pair, 900);
        pair.SetWholeSecondWidth(800);
        Assert.Equal([320, 9, 571], WidthsIn(pair, 900));
        Assert.Equal([691, 9, 800], WidthsIn(pair, 1500));
    });

    /// <summary>The pair laid out in a room this wide: the width of the main pane, the bar and the second pane.</summary>
    private static double[] WidthsIn(PanePair pair, double width)
    {
        // its first width is taken once it has been laid out, and laid out again
        for (int time = 0; time < 2; time++)
        {
            pair.Measure(new Size(width, 600));
            pair.Arrange(new Rect(0, 0, width, 600));
            pair.UpdateLayout();
        }
        return [.. pair.ColumnDefinitions.Select(column => column.ActualWidth)];
    }

    private static PanePair NewPair(string key, double part = 1)
    {
        var pair = new PanePair { Key = key };
        if (part != 1) pair.SecondPart = part;
        pair.Main = new Border();
        pair.Second = new Border();
        return pair;
    }

    /// <summary>The grid's columns and rows, and where each pane is, written out so two pairs can be compared.</summary>
    private static string Layout(PanePair pair) =>
        string.Join(" ", pair.ColumnDefinitions.Select(column => $"col {column.Width} min {column.MinWidth}"))
        + " | " + string.Join(" ", pair.RowDefinitions.Select(row => $"row {row.Height} min {row.MinHeight}"))
        + " | " + string.Join(" ", pair.Children.Cast<UIElement>().Select(pane => $"{pane.GetType().Name} {Grid.GetRow(pane)},{Grid.GetColumn(pane)} {pane.Visibility}"));
}
