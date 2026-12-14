namespace EasyNdf.Engine.Editing;

/// <summary>What <see cref="RemovedLines.TakeOut"/> found in a text: the text without them, the lines taken out, and what is left for a hand.</summary>
/// <param name="Text">The text with the lines taken out; the same text when none were.</param>
/// <param name="Lines">Each line taken out, as it was written, trimmed.</param>
/// <param name="ByHand">Each object of a removed class the text writes: left in, to be taken out by hand.</param>
public sealed record TakenOut(string Text, IReadOnlyList<string> Lines, IReadOnlyList<string> ByHand);

/// <summary>
/// Takes the value names a game no longer has (<see cref="RemovedNames"/>) out of a text a mod adds, such as an Add
/// rule's descriptor: each "Name = value" written in the brackets of the class that lost the name, and only there. The
/// same name in another class's brackets (MaxAccelerationGRU in a missile's DefaultConfig) stays. An object of a removed
/// class is not taken out, as what holds it may need it: it is named in <see cref="TakenOut.ByHand"/>.
/// </summary>
public static class RemovedLines
{
    /// <summary>The text without the removed value names its classes write.</summary>
    public static TakenOut TakeOut(string text, RemovedSet removed)
    {
        if (removed.IsEmpty || string.IsNullOrEmpty(text)) return new TakenOut(text, [], []);
        bool holdsAny = removed.Classes.Any(type => text.Contains(type, StringComparison.Ordinal))
            || removed.Fields.Any(field => field.Value.Any(name => text.Contains(name, StringComparison.Ordinal)));
        if (!holdsAny) return new TakenOut(text, [], []);
        string blank = ExportValueCheck.Blanked(text);
        var cuts = new List<(int Start, int End)>();
        var byHand = new List<string>();
        RemovedNames.Scan(text, (_, type, name, start) =>
        {
            if (removed.Fields.TryGetValue(type, out IReadOnlySet<string>? names) && names.Contains(name)
                && Cut(blank, start) is { } cut && (cuts.Count == 0 || cuts[^1].End <= cut.Start))
                cuts.Add(cut);
        }, (descriptor, type) =>
        {
            if (removed.Classes.Contains(type)) byHand.Add(descriptor == type ? type : descriptor + ": " + type);
        });
        if (cuts.Count == 0) return new TakenOut(text, [], byHand);
        var lines = new List<string>();
        var made = new System.Text.StringBuilder(text.Length);
        int at = 0;
        foreach ((int start, int end) in cuts)
        {
            made.Append(text, at, start - at);
            lines.Add(text[start..end].Trim());
            at = end;
        }
        made.Append(text, at, text.Length - at);
        return new TakenOut(made.ToString(), lines, byHand);
    }

    /// <summary>
    /// Where "Name = value" written at <paramref name="start"/> ends: its whole line with the line break when nothing else
    /// is on the line, else the name and value alone with the spaces after them. Null when no value follows the "=".
    /// </summary>
    private static (int Start, int End)? Cut(string blank, int start)
    {
        int length = blank.Length;
        int at = start;
        while (at < length && (char.IsLetterOrDigit(blank[at]) || blank[at] == '_')) at++;
        while (at < length && blank[at] is ' ' or '\t') at++;
        if (at >= length || blank[at] != '=') return null;
        at++;
        int end = ValueEnd(blank, at);
        if (end < 0) return null;
        int lineStart = start;
        while (lineStart > 0 && blank[lineStart - 1] is ' ' or '\t') lineStart--;
        bool aloneBefore = lineStart == 0 || blank[lineStart - 1] == '\n';
        int after = end;
        while (after < length && blank[after] is ' ' or '\t') after++;
        bool aloneAfter = after >= length || blank[after] is '\r' or '\n';
        if (aloneBefore && aloneAfter)
        {
            if (after < length && blank[after] == '\r') after++;
            if (after < length && blank[after] == '\n') after++;
            else if (lineStart > 0)
            {
                // the last line: the break before it goes instead
                lineStart--;
                if (lineStart > 0 && blank[lineStart - 1] == '\r') lineStart--;
            }
            return (lineStart, after);
        }
        return (start, after);
    }

    /// <summary>
    /// The end of the value that starts after "=" at <paramref name="at"/>: a word, number or path, with what is in its
    /// brackets, joined by operators (| + - *); -1 when there is none.
    /// </summary>
    private static int ValueEnd(string blank, int at)
    {
        int length = blank.Length;
        while (at < length && blank[at] is ' ' or '\t' or '\r' or '\n') at++;
        if (at >= length || blank[at] is ')' or ']' or '}') return -1;
        int depth = 0;
        int end = at;
        while (at < length)
        {
            char c = blank[at];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}')
            {
                if (depth == 0) break;
                depth--;
                if (depth == 0) { end = at + 1; at++; continue; }
            }
            else if (depth == 0 && char.IsWhiteSpace(c))
            {
                // a value goes on past spaces only to an opening bracket or an operator ("TClass (", "A | B")
                int next = at;
                while (next < length && char.IsWhiteSpace(blank[next])) next++;
                if (next < length && (blank[next] is '(' or '|' or '+' or '*' || blank[end - 1] is '|' or '+' or '*' or '-' or '=')) { at = next; continue; }
                break;
            }
            else if (depth == 0 && c == ',') break;
            at++;
            if (depth == 0) end = at;
        }
        return end;
    }

    /// <summary>
    /// Whether an Edit rule's action writes a removed name: an "Add Property" of a name the file's export was found to
    /// write (<see cref="RemovedNames.Find"/>), which is class-aware. Set and other operators change only what is
    /// there, so they write nothing the game lacks.
    /// </summary>
    /// <param name="target">The action's target, a name or a path ("Outer > Name").</param>
    /// <param name="op">The action's operator.</param>
    /// <param name="foundInFile">The removed names the file's export writes.</param>
    public static bool WritesRemoved(string? target, string? op, IReadOnlySet<string> foundInFile)
    {
        if (string.IsNullOrEmpty(target) || Rules.EditComments.OperatorName(op) != "Add Property") return false;
        string last = target[(target.LastIndexOf('>') + 1)..].Trim();
        return foundInFile.Contains(last);
    }
}
