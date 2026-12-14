using System.Text;
using System.Text.RegularExpressions;

namespace EasyNdf.Data;

/// <summary>
/// A script's output as it comes, split into lines, with the unfinished last line kept apart: a question the script
/// prints without a line end and then waits on (Python's input(), cmd's PAUSE) shows only there.
/// A line ends at "\n", "\r\n" or a lone "\r", as Process.OutputDataReceived splits them.
/// </summary>
public sealed partial class ScriptOutput
{
    /// <summary>WARNO's question since 217301, printed with no line end (GenerateMod.py, PromptRemoveUnchangedFiles).</summary>
    private const string QuestionWords = "remove unmodified files";

    /// <summary>cmd's PAUSE prompt in English, for when the prompt of this Windows could not be read.</summary>
    public const string EnglishPausePrompt = "Press any key to continue . . .";

    private readonly StringBuilder partial = new();

    /// <summary>Whether the last text ended with "\r", so a "\n" starting the next ends no second line.</summary>
    private bool afterReturn;

    /// <summary>The unfinished last line: text after the last line end.</summary>
    public string Partial => partial.ToString();

    /// <summary>Adds text as it came; gives back the lines it finished.</summary>
    public List<string> Add(string text)
    {
        List<string> lines = [];
        foreach (char c in text)
        {
            if (c == '\n' && afterReturn) { afterReturn = false; continue; }
            afterReturn = c == '\r';
            if (c is '\r' or '\n')
            {
                lines.Add(partial.ToString());
                partial.Clear();
            }
            else partial.Append(c);
        }
        return lines;
    }

    /// <summary>Takes the unfinished line out (a question answered here, so it does not join the next line).</summary>
    public string TakePartial()
    {
        string text = partial.ToString();
        partial.Clear();
        return text;
    }

    /// <summary>At the end of the output: the unfinished line, when it has text; null otherwise.</summary>
    public string? Flush() => partial.Length > 0 ? TakePartial() : null;

    /// <summary>Whether an unfinished line is WARNO's "Would you like to remove unmodified files (recommended)? (y/n) ".</summary>
    public static bool IsRemoveUnmodifiedQuestion(string partial) =>
        partial.Contains(QuestionWords, StringComparison.OrdinalIgnoreCase) && partial.TrimEnd().EndsWith("(y/n)", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The number of unmodified files in WARNO's line "WARNING: Your mod contains N unmodified files (see above)...";
    /// null for any other line.
    /// </summary>
    public static int? UnmodifiedCount(string line) =>
        UnmodifiedLine().Match(line) is { Success: true } found && int.TryParse(found.Groups[1].Value, out int count) ? count : null;

    /// <summary>Whether a line is one of WARNO's "WARNING: GameData\...\x.ndf is unmodified", one per such file.</summary>
    public static bool IsUnmodifiedFileLine(string line) => UnmodifiedFile().IsMatch(line);

    /// <summary>
    /// When an unfinished line ends with cmd's PAUSE prompt (this Windows' own, read with <paramref name="prompt"/>, or
    /// the English one): the text before the prompt, "" when none; null when it does not end with the prompt.
    /// </summary>
    public static string? BeforePausePrompt(string partial, string prompt)
    {
        string text = partial.TrimEnd();
        foreach (string candidate in new[] { prompt.Trim(), EnglishPausePrompt })
            if (candidate != "" && text.EndsWith(candidate, StringComparison.Ordinal)) return text[..^candidate.Length];
        return null;
    }

    [GeneratedRegex(@"^WARNING: .+ is unmodified\s*$")]
    private static partial Regex UnmodifiedFile();

    [GeneratedRegex(@"WARNING: Your mod contains (\d+) unmodified files")]
    private static partial Regex UnmodifiedLine();
}
