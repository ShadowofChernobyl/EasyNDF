using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EasyNdf.App.Text;
using EasyNdf.App.Windowing;
using EasyNdf.Data;

namespace EasyNdf.App.Dialogs;

/// <summary>A line of the console, in its colour.</summary>
public sealed record ConsoleLine(string Text, string Colour);

/// <summary>
/// The console for "Generate the mod after export": the mod's own GenerateMod.bat, run as a double-click runs it, its
/// output shown line by line as it comes (errors in the warning colour), then the game started with the mod when
/// "Launch" was ticked. The steps above the output say where it is. It stays open when done: any key, a click on the
/// output, or Close closes it. There is one at most; it never blocks the main window.
/// <para>
/// It is a window of its own, with its own taskbar button, not one owned by the main window: window managers such as
/// PowerToys FancyZones leave owned windows alone, so it could not be snapped into a zone. It still closes with the app
/// (ShutdownMode OnMainWindowClose).
/// </para>
/// </summary>
public partial class GenerateWindow : Window
{
    /// <summary>The window while it is open; null when closed.</summary>
    public static GenerateWindow? Current { get; private set; }

    /// <summary>Whether the window is open and still generating or launching: Export waits until it is done.</summary>
    public static bool IsBusy => Current is { finished: false };

    private readonly List<ConsoleLine> lines = [];

    /// <summary>The script's own output, as it came, to judge how it went.</summary>
    private readonly List<string> output = [];

    private readonly GameModFolder mod;
    private readonly bool launch, devMode, skipIntro;

    /// <summary>The map mods ticked to start with the mod (Export's "Maps..."), by name.</summary>
    private readonly IReadOnlyList<string> maps;
    private readonly DispatcherTimer clock;
    private readonly DateTime started = DateTime.Now;
    private readonly (string Name, Border Box)[] steps;
    private Process? process;
    private bool finished, stopped, scrollQueued;
    private string clockText = "Generate.Running";

    /// <summary>The question when the game is running already: true to close it and start again.</summary>
    private TaskCompletionSource<bool>? gameAnswer;

    /// <summary>The script's output read as it comes, its unfinished last line kept apart to see a question in it.</summary>
    private readonly ScriptOutput scriptOutput = new();

    /// <summary>The script's input: open until its question is answered or it waits at PAUSE; null once closed.</summary>
    private StreamWriter? scriptInput;

    /// <summary>This Windows' PAUSE prompt ("Press any key to continue . . ."), in the words of its language.</summary>
    private string pausePrompt = "";

    /// <summary>Whether the PAUSE prompt was seen and taken out of the output as it came.</summary>
    private bool pauseTaken;

    /// <summary>How many unmodified files WARNO's warning counted, for its question; null until it says.</summary>
    private int? unmodifiedFiles;

    /// <summary>WARNO's "WARNING: ... is unmodified" lines, one per file: shown as one summary line, kept whole for Copy Output.</summary>
    private readonly List<string> unmodifiedLines = [];

    /// <summary>Where the summary line of <see cref="unmodifiedLines"/> is in the output; -1 until the first.</summary>
    private int unmodifiedSummary = -1;

    /// <summary>Whether the output's last line is the script's own standard output (the PAUSE prompt can only be one).</summary>
    private bool lastLineFromStdout;

    /// <summary>Whether the game showed an error message box while generating (an NDF parsing error): the step failed then.</summary>
    private bool gameErrorShown;

    /// <summary>cmd's PAUSE prompt on this Windows, read once by running PAUSE with no input; "" when it could not be read.</summary>
    private static readonly Lazy<Task<string>> PausePromptText = new(() => Task.Run(ReadPausePrompt));

    private GenerateWindow(Window owner, bool nativeFrame, GameModFolder mod, bool launch, bool devMode, bool skipIntro, int files, IReadOnlyList<string> maps)
    {
        InitializeComponent();
        this.mod = mod;
        this.launch = launch;
        this.devMode = devMode;
        this.skipIntro = skipIntro;
        this.maps = maps;
        if (nativeFrame) CaptionButtons.Visibility = Visibility.Collapsed;
        else _ = new CustomTitleBar(this, IsTitleBarAt);
        ApplyScale();
        Title = TitleText.Text = Texts.Get("Generate.Title", ("mod", mod.Name));
        Output.TextArea.TextView.LineTransformers.Add(new OutputColours(lines, Brush));
        // the File Editor's selection: the theme's selection colour, the text keeping its own colours
        Output.TextArea.SetResourceReference(ICSharpCode.AvalonEdit.Editing.TextArea.SelectionBrushProperty, "sel");
        Output.TextArea.SelectionForeground = null;
        Output.TextArea.SelectionBorder = null;
        Output.TextArea.SelectionCornerRadius = 0;
        // a theme chosen while it is open: the output's lines are drawn again in it
        Theming.ThemeManager.Applied += RedrawInTheme;
        Closed += (_, _) => Theming.ThemeManager.Applied -= RedrawInTheme;
        // its ? button opens the Help popup here, over this window; See more shows the page on the Help tab
        HelpPopup.ShowPage += id =>
        {
            if (MainView.Find(owner) is MainView view) view.ShowHelpPage(id);
            owner.Activate();
        };
        PreviewMouseDown += (_, e) =>
        {
            if (HelpPopup.IsOpen && !HelpPopup.Contains(e.GetPosition(HelpPopup)) && !IsHelpButton(e.OriginalSource as DependencyObject)) HelpPopup.Close();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && HelpPopup.IsOpen) { e.Handled = true; HelpPopup.Close(); } };
        // Escape answers the script's question No, wherever the focus is
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Prompt.IsOpen) { e.Handled = true; Prompt.Close(DialogChoice.Cancel); } };
        // Escape closes it once done, as the Close button does
        PreviewKeyDown += (_, e) => { if (finished && e.Key == Key.Escape) { e.Handled = true; Close(); } };
        List<string> names = [Texts.Get("Generate.Step.Export", ("files", Files.FileListModel.Files(files))), Texts.Get("Generate.Step.Generate")];
        if (launch) names.Add(Texts.Get("Generate.Step.Launch", ("game", mod.GameName)));
        steps = [.. names.Select(name => (name, Step(name)))];
        foreach ((string _, Border box) in steps)
        {
            if (Steps.Children.Count > 0)
            {
                var between = new TextBlock { Text = "›", Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                between.SetResourceReference(TextBlock.ForegroundProperty, "muted");
                Steps.Children.Add(between);
            }
            Steps.Children.Add(box);
        }
        clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        clock.Tick += (_, _) => Status.Text = Texts.Get(clockText, ("time", Elapsed()));
        Place(owner);
        // read ahead, so it is known before the script runs
        _ = PausePromptText.Value;
        Closing += (_, _) => Stop();
        Closed += (_, _) =>
        {
            clock.Stop();
            Current = null;
        };
    }

    /// <summary>
    /// Opens the console and runs the mod's GenerateMod.bat, then starts the game when asked to. An earlier console,
    /// finished, is closed first.
    /// </summary>
    /// <param name="owner">The main window.</param>
    /// <param name="nativeFrame">Whether the main window uses Windows' own title bar; the console then does too.</param>
    /// <param name="files">How many files the export wrote.</param>
    /// <param name="folder">Where it wrote them, for the first line.</param>
    /// <param name="maps">The map mods to start with the mod, by name.</param>
    public static void Start(Window owner, bool nativeFrame, GameModFolder mod, bool launch, bool devMode, bool skipIntro, int files, string folder,
        IReadOnlyList<string>? maps = null)
    {
        Current?.Close();
        Current = new GenerateWindow(owner, nativeFrame, mod, launch, devMode, skipIntro, files, maps ?? []);
        Current.Show();
        _ = Current.Run(files, folder);
    }

    /// <summary>Brings the console forward (Export while it still runs).</summary>
    public static void BringForward()
    {
        if (Current is not { } open) return;
        if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
        open.Activate();
    }

    private async Task Run(int files, string folder)
    {
        Say(Texts.Get("Generate.Exported", ("files", Files.FileListModel.Files(files)), ("folder", folder)), "ok");
        SetStep(1, "accent");
        // generating runs the game itself, which will not start a second time: an open game is closed first, if the user agrees
        if (RunningGame() is { Length: > 0 } open)
        {
            Say(Texts.Get("Generate.GameRunning", ("game", mod.GameName), ("mod", mod.Name)), "caution");
            if (!await AskAboutRunningGame(Texts.Get("Generate.CloseGame", ("game", mod.GameName)), Texts.Get("Common.Cancel")))
            {
                if (stopped) return;
                SetStep(1, "muted", struck: true);
                if (launch) SetStep(2, "muted", struck: true);
                Say(Texts.Get("Generate.LeftRunning", ("game", mod.GameName)), "muted");
                Finish(Texts.Get("Generate.Stopped"), "warn");
                return;
            }
            await CloseGame(open);
            if (stopped) return;
        }
        Say(Texts.Get("Generate.RunningScript", ("script", GameModFolder.ScriptName), ("folder", mod.Folder)), "accent");
        // Steel Division 2's generator says it is done in a message box of its own, and waits there
        if (mod.IsSteelDivision2) Say(Texts.Get("Generate.OkBox", ("game", mod.GameName)), "muted");
        clock.Start();
        bool generated = await Generate();
        if (stopped) return;
        // the game's error box answered "No" can still let the script say it succeeded: the mod is not launched broken
        if (!generated || gameErrorShown)
        {
            SetStep(1, "warn");
            Say("");
            Say(Texts.Get("Generate.Failed.Line", ("script", GameModFolder.ScriptName)), "warn");
            // the game's scripts run Python 3; Windows' "python3" without it only points to the Microsoft Store
            if (output.Any(line => line.Contains("Python was not found", StringComparison.OrdinalIgnoreCase) || line.Contains("'python3' is not recognized", StringComparison.OrdinalIgnoreCase)))
                Say(Texts.Get("Generate.NeedsPython"), "caution");
            if (launch)
            {
                SetStep(2, "muted", struck: true);
                Say(Texts.Get("Generate.NoLaunch", ("game", mod.GameName)), "muted");
            }
            Finish(Texts.Get("Generate.Failed"), "warn");
            return;
        }
        SetStep(1, "ok");
        Say("");
        Say(Texts.Get("Generate.Generated", ("mod", mod.Name), ("time", Elapsed())), "ok");
        if (launch && !await Launch()) return;
        await NameModsWithSameId();
        if (stopped) return;
        Finish(Texts.Get("Generate.Done", ("time", Elapsed())), "ok");
    }

    /// <summary>
    /// Runs GenerateMod.bat in the mod's folder, showing its lines as they come; true when it went well. Python is told
    /// not to hold its lines back, so they show in the order they happen. The script ends with PAUSE: its prompt is
    /// left out, as the console says its own.
    /// <para>
    /// WARNO's script (since 217301) may ask "remove unmodified files? (y/n)" with no line end: its output is read as raw
    /// text, so the question is seen, and the user answers it in a popup. The input stays open until then. A script
    /// that asks nothing (older WARNO) reaches PAUSE with the input still open: the input is closed when PAUSE's prompt
    /// comes, so PAUSE ends at once and generating never waits there. Steel Division 2's input is closed at once, with no
    /// answer written.
    /// </para>
    /// </summary>
    private async Task<bool> Generate()
    {
        // by its whole path: Windows may be set not to look in the current folder (NoDefaultCurrentDirectoryInExePath);
        // /d leaves out any AutoRun command that could move away from the mod's folder, which the script takes its name from
        var start = new ProcessStartInfo("cmd.exe", "/d /c \"\"" + mod.Script + "\"\"")
        {
            WorkingDirectory = mod.Folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["PYTHONUNBUFFERED"] = "1";
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        pausePrompt = await PausePromptText.Value;
        if (stopped) return false;
        try
        {
            process = new Process { StartInfo = start };
            process.ErrorDataReceived += (_, e) => { if (e.Data is string line) Dispatcher.BeginInvoke(() => FromScript(line, stdout: false)); };
            process.Start();
            scriptInput = process.StandardInput;
            // Steel Division 2's script asks nothing: its input is closed at once, with no answer, so PAUSE goes on at once
            if (mod.IsSteelDivision2) AnswerScript(null);
            Task reading = ReadOutput(process.StandardOutput.BaseStream);
            process.BeginErrorReadLine();
            // the game waits in a message box of its own on an NDF error ("Retry?"): what it says is shown here too
            var boxes = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            boxes.Tick += (_, _) => ShowGameBoxes();
            boxes.Start();
            try
            {
                await process.WaitForExitAsync();
                await reading;
            }
            finally
            {
                boxes.Stop();
                AnswerScript(null);
                // the script ended with its question still open (ended from outside): nothing is left to answer
                Prompt.Close(DialogChoice.Cancel);
            }
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Say(Texts.Get("Generate.NoStart", ("script", GameModFolder.ScriptName), ("reason", error.Message)), "warn");
            return false;
        }
        finally
        {
            process?.Dispose();
            process = null;
        }
        // the last lines queued before this
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        // only when PAUSE's prompt was not recognized as it came: the last line, when it is the script's standard output
        // (an error line, on standard error, can come after the prompt)
        if (!pauseTaken && lastLineFromStdout && EndsWithPause() && output.Count > 0 && !output[^1].Contains(GameModFolder.SuccessLine, StringComparison.Ordinal) && lines.Count > 0)
        {
            output.RemoveAt(output.Count - 1);
            RemoveLastLine();
        }
        return GameModFolder.Succeeded(output);
    }

    /// <summary>
    /// Reads the script's output as raw text, as it comes, and hands it to the window in order; a line with no end yet
    /// (a question waiting for its answer) is seen at once, not only when the next line comes.
    /// </summary>
    private async Task ReadOutput(Stream stream)
    {
        Decoder decoder = Encoding.UTF8.GetDecoder();
        byte[] bytes = new byte[4096];
        char[] chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(bytes).ConfigureAwait(false)) > 0)
            {
                string text = new(chars, 0, decoder.GetChars(bytes, 0, read, chars, 0));
                await Dispatcher.InvokeAsync(() => FromScriptText(text));
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException) { }
        await Dispatcher.InvokeAsync(() => { if (scriptOutput.Flush() is string last) FromScript(last); });
    }

    /// <summary>
    /// Text of the script's output: its whole lines are shown; its unfinished line is checked for WARNO's question,
    /// asked in the popup, or PAUSE's prompt, which closes the input so PAUSE ends at once.
    /// </summary>
    private void FromScriptText(string text)
    {
        foreach (string line in scriptOutput.Add(text))
        {
            if (ScriptOutput.UnmodifiedCount(line) is int count) unmodifiedFiles = count;
            // PAUSE's prompt, its line ended at once (the input closed already): left out, as the console says its own
            if (ScriptOutput.BeforePausePrompt(line, pausePrompt) is string ahead)
            {
                pauseTaken = true;
                if (ahead.Trim() != "") FromScript(ahead);
                continue;
            }
            FromScript(line);
        }
        if (stopped) return;
        string pending = scriptOutput.Partial;
        if (scriptInput is not null && ScriptOutput.IsRemoveUnmodifiedQuestion(pending))
        {
            FromScript(scriptOutput.TakePartial().TrimEnd());
            _ = AskAboutUnmodifiedFiles();
        }
        else if (!Prompt.IsOpen && ScriptOutput.BeforePausePrompt(pending, pausePrompt) is string before)
        {
            scriptOutput.TakePartial();
            pauseTaken = true;
            if (before.Trim() != "") FromScript(before);
            AnswerScript(null);
        }
    }

    /// <summary>The setting that answers WARNO's question: "ask", "yes" or "no".</summary>
    public const string RemoveUnmodifiedSetting = "removeUnmodified";

    /// <summary>
    /// WARNO's question, in the popup over the output: Yes removes the unmodified files, No (the default) keeps them.
    /// Answered without asking when the setting says Yes or No; the popup's "Don't show this again" tick saves its answer there.
    /// </summary>
    private async Task AskAboutUnmodifiedFiles()
    {
        string saved = AppData.Current.Settings[RemoveUnmodifiedSetting]?.ToString() ?? "ask";
        if (saved is "yes" or "no")
        {
            Say(Texts.Get("Generate.Unmodified.FromSettings", ("answer", Texts.Get(saved == "yes" ? "Generate.Unmodified.Yes" : "Generate.Unmodified.No"))), "accent");
            AnswerScript(saved == "yes" ? "y" : "n");
            return;
        }
        var never = new CheckBox { Content = Texts.Get("Generate.Unmodified.DontShow"), ToolTip = Texts.Get("Generate.Unmodified.DontShow.Tip") };
        never.SetResourceReference(StyleProperty, "Tick");
        string message = unmodifiedFiles is int count
            ? Texts.Get("Generate.Unmodified.Text", ("game", mod.GameName), ("count", count.ToString(Texts.Catalog.Culture)))
            : Texts.Get("Generate.Unmodified.TextNoCount", ("game", mod.GameName));
        DialogAnswer reply = await Prompt.Ask(message, new DialogOptions
        {
            Title = Texts.Get("Generate.Unmodified.Title"),
            Note = Texts.Get("Generate.Unmodified.Note"),
            Icon = DialogIcon.Question,
            Ok = Texts.Get("Generate.Unmodified.Yes"),
            Cancel = Texts.Get("Generate.Unmodified.No"),
            CancelIsDefault = true,
            BesideButtons = never,
        });
        if (stopped || scriptInput is null) return;
        bool yes = reply.Choice == DialogChoice.Ok;
        if (never.IsChecked == true)
        {
            AppData.Current.Settings[RemoveUnmodifiedSetting] = yes ? "yes" : "no";
            AppData.Current.SaveSettings();
        }
        Say(Texts.Get("Generate.Unmodified.Answered", ("answer", Texts.Get(yes ? "Generate.Unmodified.Yes" : "Generate.Unmodified.No"))), "accent");
        AnswerScript(yes ? "y" : "n");
    }

    /// <summary>
    /// Writes an answer to the script (none when null), then closes its input: what reads it next (PAUSE) ends at once.
    /// Once only; nothing when the script has ended.
    /// </summary>
    private void AnswerScript(string? answer)
    {
        if (scriptInput is not { } input) return;
        scriptInput = null;
        try
        {
            if (answer is not null) input.WriteLine(answer);
            input.Close();
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    /// <summary>cmd's PAUSE prompt in this Windows' language: PAUSE run with no input prints it and goes on at once.</summary>
    private static string ReadPausePrompt()
    {
        try
        {
            using Process? probe = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c pause")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            });
            if (probe is null) return "";
            probe.StandardInput.Close();
            string text = probe.StandardOutput.ReadToEnd();
            probe.WaitForExit(2000);
            return text.Trim();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { return ""; }
    }

    /// <summary>The game's message boxes already shown, so each shows once.</summary>
    private readonly HashSet<IntPtr> boxesShown = [];

    /// <summary>
    /// Shows any new message box of the game's: its title, then its text, in the warning colour when it reports an
    /// error. The box itself keeps waiting for its answer.
    /// </summary>
    private void ShowGameBoxes()
    {
        if (stopped) return;
        foreach (GameMessageBox box in GameMessageBoxes.Open(Path.GetFileNameWithoutExtension(mod.GameExe)))
        {
            if (!boxesShown.Add(box.Handle)) continue;
            bool error = box.Title.Contains("error", StringComparison.OrdinalIgnoreCase) || box.Text.Contains("error", StringComparison.OrdinalIgnoreCase);
            string colour = error ? "warn" : "caution";
            gameErrorShown |= error;
            Say(Texts.Get("Generate.GameBox", ("game", mod.GameName), ("title", box.Title)), colour);
            foreach (string line in box.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Say("   " + line.Trim(), colour);
            Say(Texts.Get("Generate.GameBox.Answer", ("game", mod.GameName)), "muted");
        }
    }

    /// <summary>Whether the script's last command is PAUSE, whose prompt comes last.</summary>
    private bool EndsWithPause()
    {
        try { return File.ReadLines(mod.Script).Select(line => line.Trim()).LastOrDefault(line => line != "") is string last && last.Equals("PAUSE", StringComparison.OrdinalIgnoreCase); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A line of the script's output: errors in the warning colour, success in the OK colour.</summary>
    private void FromScript(string line, bool stdout = true)
    {
        if (stopped) return;
        output.Add(line);
        // WARNO lists each unmodified file (thousands in a mod copied whole): one summary line, its count kept up to date
        if (stdout && ScriptOutput.IsUnmodifiedFileLine(line))
        {
            unmodifiedLines.Add(line);
            ShowUnmodifiedSummary();
            return;
        }
        Say(line, GameModFolder.IsError(line) ? "warn" : line.TrimStart().StartsWith(GameModFolder.SuccessLine, StringComparison.Ordinal) ? "ok" : "ink");
        lastLineFromStdout = stdout;
    }

    /// <summary>The summary line of the unmodified files: added at the first, its count changed in place after.</summary>
    private void ShowUnmodifiedSummary()
    {
        string text = Texts.Get("Generate.Unmodified.Summary", ("count", unmodifiedLines.Count.ToString("N0", Texts.Catalog.Culture)));
        if (unmodifiedSummary < 0)
        {
            Say(text, "caution");
            unmodifiedSummary = lines.Count - 1;
            return;
        }
        TextDocument document = Output.Document;
        DocumentLine at = document.GetLineByNumber(unmodifiedSummary + 1);
        document.Replace(at.Offset, at.Length, text);
        lines[unmodifiedSummary] = new ConsoleLine(text, "caution");
    }

    /// <summary>
    /// Starts the game with the mod on, in dev mode when ticked. When it is running already, asks first: close it and
    /// start again, or skip. False when the console was stopped meanwhile.
    /// </summary>
    private async Task<bool> Launch()
    {
        SetStep(2, "accent");
        // started again meanwhile
        if (RunningGame() is { Length: > 0 } running)
        {
            Say(Texts.Get("Generate.GameRunningAgain", ("game", mod.GameName), ("mod", mod.Name)), "caution");
            if (!await AskAboutRunningGame(Texts.Get("Generate.CloseAndStart", ("game", mod.GameName)), Texts.Get("Generate.SkipLaunch")))
            {
                if (stopped) return false;
                SetStep(2, "muted", struck: true);
                Say(Texts.Get("Generate.Skipped", ("game", mod.GameName)), "muted");
                return true;
            }
            await CloseGame(running);
            if (stopped) return false;
        }
        // Steel Division 2 takes no mod option: the mod is switched on in its mod list's Config.ini first
        string? notSwitchedOn = mod.IsSteelDivision2 ? mod.SwitchOnInGame() : null;
        if (notSwitchedOn is not null) Say(Texts.Get("Generate.SwitchOnFailed", ("mod", mod.Name), ("reason", notSwitchedOn)), "warn");
        Say(Texts.Get(notSwitchedOn is not null ? "Generate.StartingPlain" : devMode ? "Generate.StartingDev" : "Generate.Starting", ("game", mod.GameName), ("mod", mod.Name)), "accent");
        List<string> with = await MapsThatCanStart();
        string arguments = mod.LaunchArguments(devMode, skipIntro, with);
        Say("  " + Path.GetFileName(mod.GameExe) + " " + arguments, "muted");
        try
        {
            Process.Start(new ProcessStartInfo(mod.GameExe, arguments) { WorkingDirectory = Path.GetDirectoryName(mod.GameExe), UseShellExecute = false })?.Dispose();
            SetStep(2, "ok");
            Say(Texts.Get("Generate.Started", ("game", mod.GameName)), "ok");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetStep(2, "warn");
            Say(Texts.Get("Generate.LaunchFailed", ("game", mod.GameName), ("reason", error.Message)), "warn");
        }
        return true;
    }

    /// <summary>
    /// The ticked map mods the game takes with the mod as it was just generated: one that now changes a part the mod
    /// changes, or is gone or out of date, would stop the game, so it is left out and said so.
    /// </summary>
    private async Task<List<string>> MapsThatCanStart()
    {
        if (maps.Count == 0 || mod.IsSteelDivision2) return [];
        HashSet<string> offered = new(await Task.Run(() => MapMods.For(mod).Select(map => map.Name)), StringComparer.OrdinalIgnoreCase);
        foreach (string map in maps.Where(map => !offered.Contains(map))) Say(Texts.Get("Generate.MapLeftOut", ("map", map), ("mod", mod.Name)), "caution");
        return [.. maps.Where(offered.Contains)];
    }

    /// <summary>
    /// The last line, only when other generated mods have ID 0 too: it names them, as WARNO may load one of them instead
    /// (<see cref="SameIdMods"/>). Open Mod Folder then stands beside Copy Output.
    /// </summary>
    private async Task NameModsWithSameId()
    {
        if (mod.IsSteelDivision2) return;
        List<string> others = await Task.Run(() => SameIdMods.Beside(MapMods.LocalFolder(mod.GameName), mod.Name));
        if (stopped || others.Count == 0) return;
        Say(Texts.Count("Generate.SameId", others.Count, ("names", Names(others)), ("game", mod.GameName)), "caution");
        ModFolderButton.ToolTip = Texts.Get("Generate.ModFolder.Tip", ("game", mod.GameName));
        ModFolderButton.Visibility = Visibility.Visible;
    }

    /// <summary>"A", "A and B", "A, B and C"; of more, the first three and how many more there are.</summary>
    private static string Names(List<string> names)
    {
        const int most = 3;
        if (names.Count > most) return Texts.Get("Files.Conflicts.NamesAndMore", ("names", string.Join(", ", names.Take(most))), ("count", Texts.Number(names.Count - most)));
        return names.Count == 1 ? names[0] : Texts.Get("Files.Run.Pictures.Both", ("first", string.Join(", ", names.SkipLast(1))), ("second", names[^1]));
    }

    /// <summary>Open Mod Folder: the generated mods' folder in File Explorer.</summary>
    private void ModFolderClicked(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(MapMods.LocalFolder(mod.GameName)) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>The game's processes that are running, by the name of its .exe.</summary>
    private Process[] RunningGame() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(mod.GameExe));

    /// <summary>Closes the game as its own close button does; ended outright when still open after 20 seconds.</summary>
    private async Task CloseGame(Process[] running)
    {
        Say(Texts.Get("Generate.Closing", ("game", mod.GameName)), "muted");
        foreach (Process game in running)
        {
            try
            {
                game.CloseMainWindow();
                using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                try { await game.WaitForExitAsync(wait.Token); }
                catch (OperationCanceledException) { game.Kill(entireProcessTree: true); await game.WaitForExitAsync(); }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { game.Dispose(); }
        }
    }

    /// <summary>The question in the footer, with its two answers; true for the first (close the game).</summary>
    private async Task<bool> AskAboutRunningGame(string yes, string no)
    {
        gameAnswer = new TaskCompletionSource<bool>();
        AnswerYes.Content = yes;
        AnswerNo.Content = no;
        AnswerYes.Visibility = AnswerNo.Visibility = Visibility.Visible;
        StopButton.Visibility = Visibility.Collapsed;
        bool answer = await gameAnswer.Task;
        gameAnswer = null;
        AnswerYes.Visibility = AnswerNo.Visibility = Visibility.Collapsed;
        StopButton.Visibility = Visibility.Visible;
        return answer;
    }

    private void CloseGameClicked(object sender, RoutedEventArgs e) => gameAnswer?.TrySetResult(true);

    private void SkipLaunchClicked(object sender, RoutedEventArgs e) => gameAnswer?.TrySetResult(false);

    /// <summary>Done, well or not: the console stays open until Close (or Escape); its text can be selected and copied.</summary>
    private void Finish(string status, string colour)
    {
        finished = true;
        clock.Stop();
        Status.Text = status;
        Status.SetResourceReference(TextBlock.ForegroundProperty, colour);
        StopButton.Visibility = Visibility.Collapsed;
        CopyButton.Visibility = CloseButton.Visibility = Visibility.Visible;
        CloseButton.Focus();
    }

    /// <summary>Stop: the script and all it started (the game making the mod, the asset cooker) are ended.</summary>
    private void Stop()
    {
        if (finished) return;
        stopped = true;
        gameAnswer?.TrySetResult(false);
        Prompt.Close(DialogChoice.Cancel);
        try { process?.Kill(entireProcessTree: true); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        SetStep(1, "warn");
        if (launch) SetStep(2, "muted", struck: true);
        Say("");
        Say(Texts.Get("Generate.StoppedLine"), "warn");
        Finish(Texts.Get("Generate.Stopped"), "warn");
    }

    private void StopClicked(object sender, RoutedEventArgs e) => Stop();

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>Copy Output: every line, as text.</summary>
    private void CopyClicked(object sender, RoutedEventArgs e)
    {
        // the unmodified files' summary line copies as the script's own lines, one per file
        try { Clipboard.SetText(string.Join(Environment.NewLine, lines.SelectMany((line, at) => at == unmodifiedSummary ? unmodifiedLines : [line.Text]))); }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    /// <summary>A line at the end of the output, kept in view.</summary>
    private void Say(string text, string colour = "ink")
    {
        // one blank line between parts, even after the script's own
        if (text == "" && lines.Count > 0 && lines[^1].Text.Trim() == "") return;
        TextDocument document = Output.Document;
        document.Insert(document.TextLength, (lines.Count > 0 ? "\n" : "") + text);
        lines.Add(new ConsoleLine(text, colour));
        lastLineFromStdout = false;
        if (scrollQueued) return;
        scrollQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            scrollQueued = false;
            Output.ScrollToEnd();
        }, DispatcherPriority.Background);
    }

    /// <summary>Takes the last line out of the output (the script's PAUSE prompt).</summary>
    private void RemoveLastLine()
    {
        if (lines.Count == 0) return;
        TextDocument document = Output.Document;
        DocumentLine last = document.GetLineByNumber(document.LineCount);
        int start = lines.Count > 1 ? last.Offset - last.PreviousLine.DelimiterLength : 0;
        document.Remove(start, document.TextLength - start);
        lines.RemoveAt(lines.Count - 1);
    }

    /// <summary>Draws each line of the output in its own colour.</summary>
    private sealed class OutputColours(List<ConsoleLine> lines, Func<string, Brush> brushOf) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            if (line.LineNumber > lines.Count || line.Length == 0) return;
            // looked up as drawn, so a theme chosen while the window is open reaches the lines already there
            Brush brush = brushOf(lines[line.LineNumber - 1].Colour);
            ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(brush));
        }
    }

    /// <summary>A step's box, as the app's raised boxes.</summary>
    private Border Step(string name)
    {
        var box = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(9, 2, 9, 2), Child = new TextBlock { Text = name } };
        box.SetResourceReference(Border.BorderBrushProperty, "line");
        box.SetResourceReference(Border.BackgroundProperty, "well");
        ((TextBlock)box.Child).SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return box;
    }

    private void SetStep(int index, string colour, bool struck = false)
    {
        if (index >= steps.Length) return;
        var text = (TextBlock)steps[index].Box.Child;
        text.SetResourceReference(TextBlock.ForegroundProperty, colour);
        text.TextDecorations = struck ? TextDecorations.Strikethrough : null;
        if (index == 1 && colour == "accent") ((TextBlock)steps[0].Box.Child).SetResourceReference(TextBlock.ForegroundProperty, "ok");
        if (index == 2) clockText = colour == "accent" ? "Generate.Launching" : clockText;
    }

    private string Elapsed()
    {
        TimeSpan time = DateTime.Now - started;
        return ((int)time.TotalMinutes).ToString(Texts.Catalog.Culture) + ":" + time.Seconds.ToString("00", Texts.Catalog.Culture);
    }

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private void RedrawInTheme() => Output.TextArea.TextView.Redraw();

    /// <summary>Whether a click is on a ? button, which opens or closes the popup itself.</summary>
    private static bool IsHelpButton(DependencyObject? at)
    {
        for (; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is Button button && Controls.QuickHelp.GetPage(button) is not null) return true;
        return false;
    }

    /// <summary>"Interface size" applies here too, as in the main window.</summary>
    private void ApplyScale()
    {
        double percent = double.TryParse(AppData.Current.Settings["uiScale"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out double chosen) ? chosen : 100;
        double scale = Math.Clamp(percent, 50, 200) / 100;
        Page.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
    }

    /// <summary>Over the middle of the main window, kept on the screen.</summary>
    private void Place(Window owner)
    {
        Rect screen = SystemParameters.WorkArea;
        bool maximized = owner.WindowState == WindowState.Maximized;
        double left = maximized ? screen.Left : owner.Left, top = maximized ? screen.Top : owner.Top;
        double width = maximized ? screen.Width : owner.ActualWidth, height = maximized ? screen.Height : owner.ActualHeight;
        Width = Math.Min(Width, screen.Width - 40);
        Height = Math.Min(Height, screen.Height - 40);
        Left = Math.Max(screen.Left, Math.Min(left + (width - Width) / 2, screen.Right - Width));
        Top = Math.Max(screen.Top, Math.Min(top + (height - Height) / 2, screen.Bottom - Height));
    }

    /// <summary>Whether a point of the window is title bar that drags it: inside the title row, but not on its buttons.</summary>
    private bool IsTitleBarAt(Point point)
    {
        double bottom = TitleRow.TranslatePoint(new Point(0, TitleRow.ActualHeight), this).Y;
        if (point.Y < 0 || point.Y >= bottom) return false;
        for (DependencyObject? hit = InputHitTest(point) as DependencyObject; hit is not null; hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit))
            if (hit is ButtonBase) return false;
        return true;
    }
}
