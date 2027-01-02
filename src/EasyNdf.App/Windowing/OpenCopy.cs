using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace EasyNdf.App.Windowing;

/// <summary>
/// One EasyNDF on one data folder: started again, it shows the one that is open, and ends. Two would write the same mods, and
/// the one that saves last would undo what the other changed. A portable copy keeps its data beside its program, so it runs
/// beside the installed one.
/// </summary>
/// <remarks>
/// The open one is known by a name made from its data folder, which Windows forgets when its process ends, however it ends.
/// Nothing here may keep the app from starting: beside one that does not answer (it hangs), or can't be asked (it runs as
/// administrator), the new one opens as well, as it always did.
/// </remarks>
public sealed class OpenCopy
{
    /// <summary>How long the open one is given to answer, and how often it is asked, in milliseconds.</summary>
    private const int Patience = 5000, Interval = 250;

    private readonly string name;
    private readonly EventWaitHandle asked, answered;
    private Mutex? mark;
    private volatile bool isLeaving;

    /// <param name="dataFolder">The data folder; however it is spelled, the same folder gives the same name.</param>
    public OpenCopy(string dataFolder)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder)).ToUpperInvariant();
        name = @"Local\EasyNDF-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..24];
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-asked");
        answered = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-answered");
    }

    /// <summary>
    /// Whether this one is to run: none is open on the folder, or the one that is ends meanwhile, or does not answer. False once
    /// the open one has shown its window.
    /// </summary>
    public bool MayRun(int patience = Patience)
    {
        answered.Reset();
        for (long until = Environment.TickCount64 + patience; ;)
        {
            mark = new Mutex(false, name, out bool isFirst);
            if (isFirst)
            {
                asked.Reset();
                return true;
            }
            mark.Dispose();
            mark = null;
            // Windows lets the program the user has just started pass on the right to come to the front
            AllowSetForegroundWindow(AnyProcess);
            // asked each time: the open one may only have begun to listen just now
            asked.Set();
            if (answered.WaitOne(Interval)) return false;
            if (Environment.TickCount64 >= until) return true;
        }
    }

    /// <summary>
    /// Waits for another start to ask, for as long as the app runs, and has <paramref name="show"/> bring the window up. It is
    /// given what to call once the window is there; without that call the other one waits for this one to end.
    /// </summary>
    public void Listen(Action<Action> show) =>
        new Thread(() =>
        {
            while (asked.WaitOne() && !isLeaving) show(() => answered.Set());
        }) { IsBackground = true, Name = "Another start" }.Start();

    /// <summary>The next start may run although this one has not ended yet.</summary>
    public void LetGo()
    {
        isLeaving = true;
        mark?.Dispose();
        mark = null;
    }

    // ---- this app's own ----

    /// <summary>How long a start takes at most, in milliseconds: one that is still without its window then hangs, and answers no more.</summary>
    private const int LongestStart = 60_000;

    private static readonly long startedAt = Environment.TickCount64;
    private static OpenCopy? own;
    private static volatile Window? window;
    private static volatile bool isClosed;

    /// <summary>As the app starts, before it reads or shows anything: whether it is to run (<see cref="MayRun"/>).</summary>
    public static bool TakeDataFolder()
    {
        try
        {
            var copy = new OpenCopy(Data.AppFolders.ForThisApp().Root);
            if (!copy.MayRun()) return false;
            copy.Listen(ShowWindow);
            own = copy;
        }
        // nothing here may stop the app from starting: whatever goes wrong, it opens as it would without this
        catch (Exception) { }
        return true;
    }

    /// <summary>The app's window is drawn: another start shows it from now on, until it is closed.</summary>
    public static void WindowIsThere(Window main)
    {
        window = main;
        main.Closed += (_, _) => isClosed = true;
    }

    /// <summary>Before the app starts itself again (Reset look and layout, Clear all data): the new one runs while this one still closes.</summary>
    public static void MakeWay() => own?.LetGo();

    /// <summary>Another start asks for the window, on a thread of its own.</summary>
    private static void ShowWindow(Action isShown)
    {
        // closed, and still writing what it keeps: the other one starts once it has ended
        if (isClosed) return;
        // still starting: the window comes by itself
        if (window is not Window open)
        {
            if (Environment.TickCount64 - startedAt < LongestStart) isShown();
            return;
        }
        open.Dispatcher.BeginInvoke(() =>
        {
            // closed while this waited its turn: shown or not, nothing of this one would be left
            if (isClosed) return;
            IntPtr handle = new WindowInteropHelper(open).Handle;
            if (open.WindowState == WindowState.Minimized) ShowWindow(handle, Restore);
            // with a dialog of Windows' own open over it (choosing a file), that one is in use
            SetForegroundWindow(GetLastActivePopup(handle));
            isShown();
        });
    }

    private const int AnyProcess = -1, Restore = 9;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetLastActivePopup(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int how);
}
