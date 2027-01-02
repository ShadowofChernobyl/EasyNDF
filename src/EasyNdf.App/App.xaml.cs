using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EasyNdf.App.Theming;
using EasyNdf.Data;
using EasyNdf.Data.Themes;

namespace EasyNdf.App;

/// <summary>The app: it loads the saved data and theme, then opens the main window.</summary>
public partial class App : Application
{
    /// <summary>Runs before anything of WPF's: how the app is scaled on each monitor can only be set this early.</summary>
    static App() => Windowing.MonitorScaling.ApplySaved();

    /// <summary>
    /// Set by the test runs (screenshots, timings, checks) before the app starts. The app then keeps its data in memory
    /// only, so a run never changes the user's saved data nor depends on what an earlier run saved, and leaves an error
    /// nothing caught to the test run to report, rather than showing a box that would wait for a click.
    /// </summary>
    public static bool RunsTests { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Table and Variable rules that read a data file read it through the app (Files/DataFiles.cs)
        Engine.Rules.RunOptions.DataFileReader = Files.DataFiles.Read;
        Controls.CssTextPosition.Register();
        Controls.SmoothScrolling.Register();
        Controls.LongText.Register();
        Controls.TrimmedTip.Register();
        Controls.OffReason.Register();
        Controls.TextAreaScroll.Register();
        Controls.TabKeys.Register();
        Controls.PopupToggle.Register();
        KeyboardHelp.CancelTakesEnter();
        // tooltips open 25% sooner than WPF's 1000 ms
        System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(750));
        // each tooltip waits its full delay, even right after another one closed (WPF opens the next at once otherwise)
        System.Windows.Controls.ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(0));
        // the lists' one-line texts, until the saved setting is read
        Controls.ListText.Apply(wrap: false);

        // Switches for a PC that draws the app oddly (see README): "--render software" draws without the graphics
        // card, "--frame native" uses Windows' own title bar.
        if (HasSwitch(e.Args, "--render", "software")) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        if (!RunsTests) AppData.Load();
        Mods.ModStack.Start();
        if (!RunsTests) DispatcherUnhandledException += ErrorNotCaught;
        if (!RunsTests) TaskScheduler.UnobservedTaskException += BackgroundErrorNotCaught;
        Text.Texts.UseSaved();
        ThemeManager.ApplySaved();
        Controls.ListText.ApplySaved();
        // the start-up form's bar: the saved data, language and theme are read, and building the window is next
        StartForm.Progress(0.38, 0.79);
        int frameAt = Array.IndexOf(e.Args, "--frame");
        MainWindow = new MainWindow(frameAt >= 0 && frameAt + 1 < e.Args.Length ? e.Args[frameAt + 1] : "");
        // the start-up form's bar: the window is built, and showing it is the last step; the form closes once it is drawn
        StartForm.Progress(0.79, 0.98);
        MainWindow.ContentRendered += (_, _) =>
        {
            StartForm.Close();
            Windowing.OpenCopy.WindowIsThere(MainWindow);
        };
        MainWindow.Show();
        // Windows' file and folder dialogs open in the middle of the app's screen, not where one was last left
        if (!RunsTests) Windowing.FileDialogPlacement.Start();
        Updates.CheckSoon();
        // the packages copied to the clipboard by runs that have ended (Export Mod, To Clipboard) go now, not as a run
        // closes, so a copy not yet pasted still pastes after closing
        if (!RunsTests) _ = Task.Run(Mods.ModClipboard.ClearEndedRuns);
        // memory large work leaves behind is given back while the app sits idle
        Memory.TrimWhenIdle(Dispatcher);
    }

    /// <summary>
    /// An error nothing else caught: written to Errors.txt in the data folder and shown, so it can be reported, and the
    /// app keeps running rather than closing without a word. What the user was doing may be left half done, so the
    /// message says to check it.
    /// </summary>
    private void ErrorNotCaught(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        // before the window was ever shown there is nothing to keep running: carrying on would leave the process with no
        // window (only the start-up form), so it is told as a failed start and the app closes
        if (MainWindow is not { IsLoaded: true })
        {
            WriteError(e.Exception);
            EasyNdf.App.Startup.Report(e.Exception);
            Shutdown();
            return;
        }
        string? logFile = WriteError(e.Exception);
        string message = Text.Texts.Get("Main.Error", ("error", e.Exception.Message))
            + (logFile is null ? "" : Environment.NewLine + Environment.NewLine + Text.Texts.Get("Main.Error.File", ("file", logFile)));
        MessageBox.Show(MainWindow, message, "EasyNDF", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>
    /// An error in work started and left to finish by itself (a list filling, a model being read), which nothing was
    /// waiting on to catch: written to Errors.txt like any other, so it can be reported. No box is shown: Windows
    /// tells the app of it some time later, when the user is doing something else.
    /// </summary>
    private static void BackgroundErrorNotCaught(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        WriteError(e.Exception.InnerExceptions.Count == 1 ? e.Exception.InnerException! : e.Exception);
    }

    /// <summary>Writes an error to the session log and to Errors.txt in the data folder; returns that file, or null when it could not be written.</summary>
    private static string? WriteError(Exception error)
    {
        SessionLog.Write("Error", error.ToString());
        string? logFile = AppData.Current.Folders?.Root is string root ? System.IO.Path.Combine(root, "Errors.txt") : null;
        try
        {
            if (logFile is not null) System.IO.File.AppendAllText(logFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + error + Environment.NewLine + Environment.NewLine);
        }
        catch (Exception problem) when (problem is System.IO.IOException or UnauthorizedAccessException)
        {
            // the message shown still says what went wrong
            logFile = null;
        }
        return logFile;
    }

    /// <summary>Whether the command line has <paramref name="name"/> followed by <paramref name="value"/>.</summary>
    private static bool HasSwitch(string[] args, string name, string value)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length && args[at + 1] == value;
    }
}
