using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using EasyNdf.Data.FileList;
using EasyNdf.Engine.Rules;

namespace EasyNdf.App.Files;

/// <summary>
/// The Export log (Settings, Debug): while it is on, each Preview and Export writes what every rule did to one text file,
/// zipped in the data folder, replacing the last one. Zipped, as a large mod's log runs past 150 MB and zips to
/// a thirtieth of that. A line for each item a rule looked at (a descriptor, or whatever its
/// Applies to walks: an object of one type, the file's constants): whether it passed the rule's conditions, and each
/// edit made to it. Off by default, as a large mod's rules look at a great many items. Written in English, as the
/// session log is.
/// </summary>
public sealed class ExportLog
{
    /// <summary>The setting that turns it on.</summary>
    public const string Setting = "exportLog";

    private const string FileName = "ExportLog.zip";

    // the text file in the zip, and the name it is unzipped as to open it
    private const string TextName = "ExportLog.txt";

    // Tuned for speed and memory: what is logged is written in the background as the run goes on, into a file packed as it
    // is written: a large mod's log is 2 GB of text, which took 8 GB of memory kept as text until the end. Only a few files'
    // results wait at a time. Keep it that way when tidying.
    private readonly BlockingCollection<Action<LogText>> waiting = new(boundedCapacity: 3);
    private readonly Task<FileStream?> body;
    private readonly DateTime started = DateTime.Now;
    private readonly bool export;
    private int files, rules, looked, edits;

    private ExportLog(bool export)
    {
        this.export = export;
        body = Task.Run(WriteBody);
    }

    /// <summary>Writes what is logged, in order, into a packed file of its own, which is gone once closed; null when it can't be written.</summary>
    private FileStream? WriteBody()
    {
        FileStream? file = null;
        try
        {
            string folder = Path.Combine(Path.GetTempPath(), "EasyNDF");
            Directory.CreateDirectory(folder);
            file = new FileStream(Path.Combine(folder, "log-" + Guid.NewGuid().ToString("N")[..8]), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
            using (var writer = new StreamWriter(new DeflateStream(file, CompressionLevel.Fastest, leaveOpen: true), Utf8, 1 << 16))
            {
                var text = new LogText(writer);
                foreach (Action<LogText> part in waiting.GetConsumingEnumerable()) part(text);
            }
            return file;
        }
        // any failure: what waits must still be taken, or the run would wait for it for good
        catch (Exception problem)
        {
            notWritten = problem.Message;
            file?.Dispose();
            // the run goes on without its log
            foreach (Action<LogText> _ in waiting.GetConsumingEnumerable()) { }
            return null;
        }
    }

    private static readonly UTF8Encoding Utf8 = new(false);

    private string? notWritten;

    /// <summary>The log's text as it is written: a line break kept in a name or a note is made the file's own.</summary>
    private sealed class LogText(TextWriter to)
    {
        private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n\f\u0085\u2028\u2029");

        public LogText Append(string? text)
        {
            if (string.IsNullOrEmpty(text)) return this;
            to.Write(text.AsSpan().ContainsAny(Breaks) ? text.ReplaceLineEndings("\r\n") : text);
            return this;
        }

        public LogText Append(char character, int times)
        {
            for (; times > 0; times--) to.Write(character);
            return this;
        }

        public LogText AppendLine(string? text = null)
        {
            Append(text);
            to.Write("\r\n");
            return this;
        }
    }

    /// <summary>The zipped log; null when the app keeps no data folder.</summary>
    public static string? FilePath => AppData.Current.Folders?.Root is string root ? Path.Combine(root, FileName) : null;

    /// <summary>The last log unzipped to the temporary folder, for a text editor to open; returns that file.</summary>
    public static string Unzipped()
    {
        string to = Path.Combine(Path.GetTempPath(), "EasyNDF", TextName);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using ZipArchive zip = ZipFile.OpenRead(FilePath!);
        (zip.GetEntry(TextName) ?? throw new InvalidDataException(FileName + " has no " + TextName)).ExtractToFile(to, overwrite: true);
        return to;
    }

    /// <summary>Whether the setting is on.</summary>
    public static bool IsOn => AppData.Current.Settings[Setting]?.GetValue<bool>() == true;

    /// <summary>A log for this run when the setting is on; null otherwise.</summary>
    public static ExportLog? Start(bool export) => IsOn && FilePath is not null ? new ExportLog(export) : null;

    /// <summary>
    /// What the rules did to one file: its rules in the order they ran, under the mod and rule set each came from, each
    /// with the items it looked at.
    /// </summary>
    public void Add(FileEntry entry, RunResult result, IReadOnlyList<RuleSource> sources, long milliseconds)
    {
        string name = FileShown(entry);
        waiting.Add(text => Write(text, name, result, sources, milliseconds));
    }

    private void Write(LogText part, string name, RunResult result, IReadOnlyList<RuleSource> sources, long milliseconds)
    {
        part.Append('=', 100).AppendLine();
        // the file as the Files tab shows it, its folder with forward slashes
        part.AppendLine(name);
        int fileEdits = result.Edits;
        part.AppendLine($"{Count(fileEdits, "edit", "edits")}, {milliseconds.ToString(CultureInfo.InvariantCulture)} ms"
            + (result.ParseError != "" ? ", ERROR: " + result.ParseError : ""));
        int ruleCount = 0, lookedCount = 0;
        RuleSource? source = null;
        for (int i = 0; i < result.Stats.Count; i++)
        {
            if (sources.LastOrDefault(each => each.First <= i && i < each.First + each.Count) is RuleSource from && !ReferenceEquals(from, source))
            {
                source = from;
                part.AppendLine().AppendLine(from.Mod + " > " + (from.RuleSet ?? "Armory changes"));
            }
            RuleStats rule = result.Stats[i];
            List<string> notes = result.RuleNotes is { } said && i < said.Count ? said[i] : [];
            if (rule.Kind == "Group")
            {
                part.AppendLine($"[{rule.Name}]" + (rule.Enabled ? "" : " (off)"));
                foreach (string note in notes) part.AppendLine("    · " + OneLine(note));
                continue;
            }
            ruleCount++;
            List<ScopeStep> steps = result.Steps is { } all && i < all.Count ? all[i] : [];
            lookedCount += steps.Count;
            part.AppendLine($"  {rule.Kind}: {rule.Name}    ({Summary(rule, steps)})");
            // what is said of the rule as a whole: why it did not run, a Check's result, a variable's value
            foreach (string note in notes) part.AppendLine("      · " + OneLine(note));
            if (steps.Count > 0)
            {
                int width = Math.Min(80, steps.Max(each => each.Item.Length)) + 3;
                foreach (ScopeStep each in steps)
                    part.Append("      ").Append(each.Item).Append(' ', width - each.Item.Length).Append(What(each)).Append("    <- ").AppendLine(each.Reason);
            }
            else if (notes.Count == 0)
            {
                // what a rule did that is not on an item it looked at, when nothing else says it
                foreach (EditLogEntry entryLine in result.Logs[i])
                    part.AppendLine("      " + entryLine.Descriptor + "   " + (entryLine.IsNote ? entryLine.New : Change(entryLine)));
            }
        }
        foreach (RunWarning warning in result.Warnings) part.AppendLine("  Warning: " + warning.Rule + ": " + OneLine(warning.Message));
        lastFile = name;
        files++;
        rules += ruleCount;
        looked += lookedCount;
        edits += fileEdits;
    }

    /// <summary>
    /// How the file's run ended, as its row on the Files tab says it (previewed, exported and where, held back, not run),
    /// with the values the export check found wrong. A file no rule ran on gets its own heading here.
    /// </summary>
    public void Result(FileEntry entry, IReadOnlyList<Data.FileList.RunValueError> valueErrors)
    {
        // the row's message now: it says something else once the file is written
        string name = FileShown(entry), message = entry.Message;
        waiting.Add(part =>
        {
            if (lastFile != name)
            {
                part.Append('=', 100).AppendLine().AppendLine(name).AppendLine("No rule ran on this file.");
                files++;
            }
            part.AppendLine("Status    " + (message == "" ? "done" : OneLine(message)));
            foreach (var error in valueErrors)
            {
                var problem = error.Error.Problem;
                string where = (error.Error.Descriptor != "" ? error.Error.Descriptor + ", " : "") + "line " + error.Error.Line;
                part.AppendLine($"  Value error: {where}: {problem.Name} = {OneLine(problem.Value)} ({Words(problem.Kind.ToString())}"
                    + (problem.Expected != "" ? ", takes " + problem.Expected : "") + ")");
            }
            part.AppendLine();
            lastFile = null;
        });
    }

    /// <summary>A line for the run as a whole, such as the export stopped by a Check rule before any file was written.</summary>
    public void Note(string line)
    {
        waiting.Add(text => text.AppendLine(OneLine(line)).AppendLine());
    }

    /// <summary>Says something with a list of its own, a line each.</summary>
    public void Note(string heading, IReadOnlyList<string> lines) => waiting.Add(text =>
    {
        text.AppendLine(OneLine(heading));
        foreach (string line in lines) text.Append("  ").AppendLine(OneLine(line));
        text.AppendLine();
    });

    /// <summary>The export was stopped by a Check rule before any file was written: the summary says so, not "cancelled".</summary>
    public void Stopped() => stopped = true;

    private bool stopped;

    // the file the last section was for, so its result joins it
    private string? lastFile;

    private static string FileShown(FileEntry entry) => (entry.Folder == "" ? "" : entry.Folder.Replace('\\', '/').TrimEnd('/') + "/") + entry.Name;

    /// <summary>
    /// Writes the log, zipped, replacing the last one; off the window's thread, as a large mod's log takes seconds to
    /// zip. A file that cannot be written is left as it was.
    /// </summary>
    public Task Finish(int fileCount, bool cancelled)
    {
        waiting.CompleteAdding();
        if (FilePath is not string path) return Task.CompletedTask;
        string mods = string.Join(", ", Mods.ModStack.Running.Select(mod => mod.Name));
        return Task.Run(() => Finish(path, mods, fileCount, cancelled));
    }

    private void Finish(string path, string mods, int fileCount, bool cancelled)
    {
        using FileStream? written = body.GetAwaiter().GetResult();
        if (written is null)
        {
            SessionLog.Write("Export log", "Not written: " + notWritten);
            return;
        }
        string version = MainView.AppVersion;
        var head = new StringBuilder();
        head.AppendLine($"EasyNDF {version} - Export log ({(export ? "Export" : "Preview")})");
        head.AppendLine("Started   " + started.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        head.AppendLine("Mods on   " + mods);
        head.AppendLine($"Result    {Count(files, "file", "files")}, {Count(rules, "rule", "rules")}, {N(looked)} looked at, {Count(edits, "edit", "edits")}"
            + (stopped ? " (stopped by a Check rule: no file written)" : cancelled ? $" (cancelled after {files} of {fileCount} files)" : ""));
        head.AppendLine();
        var foot = new StringBuilder();
        foot.Append('=', 100).AppendLine();
        foot.AppendLine("Done      " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        written.Position = 0;
        Write(path, head.ToString(), written, foot.ToString());
    }

    // the text between passes from one packed file to the other as it is, never whole in memory
    private static void Write(string path, string head, Stream packed, string foot)
    {
        string part = path + ".part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            using (Stream entry = zip.CreateEntry(TextName, CompressionLevel.Optimal).Open())
            using (var text = new DeflateStream(packed, CompressionMode.Decompress, leaveOpen: true))
            {
                entry.Write(Encoding.UTF8.Preamble);
                entry.Write(Utf8.GetBytes(head));
                text.CopyTo(entry, 1 << 20);
                entry.Write(Utf8.GetBytes(foot));
            }
            File.Move(part, path, overwrite: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            SessionLog.Write("Export log", "Not written: " + problem.Message);
            try { File.Delete(part); }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string Summary(RuleStats rule, List<ScopeStep> steps)
    {
        if (!rule.Enabled) return "off";
        if (rule.OffByGroup) return "off: its group is off";
        if (rule.Kind == "Variable") return "set";
        if (rule.Kind is "Text" or "File") return "written on export, apart from this file";
        string done = Count(rule.AllEdits, "edit", "edits") + (rule.Skipped > 0 ? $", {N(rule.Skipped)} skipped" : "");
        if (steps.Count == 0) return rule.Kind == "Check" ? $"{Count(rule.Matched, "match", "matches")}" : done;
        return $"{N(steps.Count)} looked at, {N(steps.Count(each => each.Passed))} passed, {done}";
    }

    private static string What(ScopeStep step)
    {
        // why a value was left as it was: not found, already that value, held at the Maximum
        string notes = step.Notes.Count == 0 ? "" : string.Join("; ", step.Notes.Distinct().Select(OneLine));
        if (!step.Passed) return "skipped" + (notes != "" ? ": " + notes : "");
        // what was done: values changed, then removed, added, cloned, a variable changed
        List<string> done = [.. step.Edits.Select(Change), .. step.Done.Select(OneLine)];
        if (done.Count == 0) return "passed, no edits" + (notes != "" ? ": " + notes : "");
        return string.Join("; ", done) + (notes != "" ? "; " + notes : "");
    }

    private static string Change(EditLogEntry edit) =>
        (edit.Target + " " + OneLine(edit.Old) + " → " + OneLine(edit.New)).Trim();

    // a value written over several lines is shown on one, as the line is one item
    private static string OneLine(string value) => !value.AsSpan().ContainsAny('\r', '\n') ? value.Trim() : string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()));

    // a kind's name as words: NumberGivenTwice is "number given twice"
    private static string Words(string name) => System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

    private static string N(int count) => count.ToString("N0", CultureInfo.InvariantCulture);

    private static string Count(int count, string one, string many) => N(count) + " " + (count == 1 ? one : many);
}
