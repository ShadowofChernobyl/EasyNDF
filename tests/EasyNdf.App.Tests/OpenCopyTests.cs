using System.IO;
using EasyNdf.App.Windowing;

namespace EasyNdf.App.Tests;

public class OpenCopyTests
{
    /// <summary>A folder no other test uses; nothing is made on the disk.</summary>
    private static string NewFolder() => Path.Combine(Path.GetTempPath(), "easyndf-open-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Started_again_it_shows_the_one_that_is_open_and_ends()
    {
        string folder = NewFolder();
        var open = new OpenCopy(folder);
        Assert.True(open.MayRun());
        int shown = 0;
        open.Listen(isShown => { shown++; isShown(); });

        Assert.False(new OpenCopy(folder).MayRun());
        // the same folder however it is written, and each time
        Assert.False(new OpenCopy(folder.ToUpperInvariant() + Path.DirectorySeparatorChar).MayRun());
        Assert.Equal(2, shown);
        open.LetGo();
    }

    [Fact]
    public void One_with_another_data_folder_runs_beside_it()
    {
        var installed = new OpenCopy(NewFolder());
        var portable = new OpenCopy(NewFolder());
        Assert.True(installed.MayRun());
        Assert.True(portable.MayRun(patience: 0));
        installed.LetGo();
        portable.LetGo();
    }

    [Fact]
    public void One_that_does_not_answer_keeps_no_other_from_starting()
    {
        string folder = NewFolder();
        var hangs = new OpenCopy(folder);
        Assert.True(hangs.MayRun());
        hangs.Listen(_ => { });

        Assert.True(new OpenCopy(folder).MayRun(patience: 300));
        hangs.LetGo();
    }

    [Fact]
    public void One_that_is_closing_is_waited_for()
    {
        string folder = NewFolder();
        var closing = new OpenCopy(folder);
        Assert.True(closing.MayRun());
        // its window is closed: it answers no more, and ends a moment later
        closing.Listen(_ => { });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        new Thread(() => { Thread.Sleep(400); closing.LetGo(); }).Start();

        var next = new OpenCopy(folder);
        Assert.True(next.MayRun());
        Assert.InRange(clock.ElapsedMilliseconds, 350, 4000);
        // and is the open one from now on
        next.Listen(isShown => isShown());
        Assert.False(new OpenCopy(folder).MayRun());
        next.LetGo();
    }

    [Fact]
    public void One_that_starts_itself_again_makes_way()
    {
        string folder = NewFolder();
        var before = new OpenCopy(folder);
        Assert.True(before.MayRun());
        before.Listen(isShown => isShown());
        before.LetGo();

        var after = new OpenCopy(folder);
        Assert.True(after.MayRun(patience: 0));
        after.LetGo();
    }
}
