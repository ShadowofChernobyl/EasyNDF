namespace EasyNdf.Data.Checks;

/// <summary>
/// The ids (DescriptorId) and names a file makes. WARNO takes each id once over all its files ("Duplicate descriptor
/// GUID"), as when a unit's text is copied with its id, and each name once in a file, and once over all of them for one
/// that starts with export ("Namespace opened twice").
/// </summary>
/// <param name="File">The file, by name.</param>
/// <param name="Ids">Each id, with the declaration it is in.</param>
/// <param name="Exported">The names it makes for other files.</param>
/// <param name="Twice">What it has twice itself.</param>
public sealed record NameChecks(string File, IReadOnlyDictionary<string, string> Ids, IReadOnlySet<string> Exported, IReadOnlyList<LoadProblem> Twice)
{
    /// <summary>Reads a file's text. Tuned for speed: it goes through the text line by line and looks only at those that start a declaration or give an id. Keep it that way when tidying.</summary>
    public static NameChecks Of(string file, string text)
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var exported = new HashSet<string>(StringComparer.Ordinal);
        var twice = new List<LoadProblem>();
        string within = "";
        ReadOnlySpan<char> all = text;
        bool inComment = false;
        foreach (Range range in all.Split('\n'))
        {
            ReadOnlySpan<char> line = all[range];
            if (inComment)
            {
                if (line.IndexOf("*/", StringComparison.Ordinal) < 0) continue;
                inComment = false;
                continue;
            }
            // a comment over several lines: a unit taken out of the file that way is not made
            int opens = line.LastIndexOf("/*", StringComparison.Ordinal);
            if (opens >= 0 && line[opens..].IndexOf("*/", StringComparison.Ordinal) < 0) inComment = true;
            if (line.IsEmpty) continue;
            if (char.IsAsciiLetter(line[0]) || line[0] == '_')
            {
                bool isExported = line.StartsWith("export ", StringComparison.Ordinal);
                ReadOnlySpan<char> name = NameBeforeIs(isExported ? line["export ".Length..] : line);
                if (name.IsEmpty) { within = ""; continue; }
                within = name.ToString();
                if (!names.Add(within)) twice.Add(new LoadProblem(LoadFault.MadeTwice, file, within));
                else if (isExported) exported.Add(within);
                continue;
            }
            int at = line.IndexOf("DescriptorId", StringComparison.Ordinal);
            if (at < 0 || line.IndexOf("//", StringComparison.Ordinal) is >= 0 and int comment && comment < at) continue;
            int open = line.IndexOf("GUID:{", StringComparison.Ordinal), close = open < 0 ? -1 : line[open..].IndexOf('}');
            if (close < 0 || line[(at + "DescriptorId".Length)..open].Trim() is not "=") continue;
            string id = line.Slice(open, close + 1).ToString();
            if (!ids.TryAdd(id, within)) twice.Add(new LoadProblem(LoadFault.SameId, file, within, ids[id]));
        }
        return new NameChecks(file, ids, exported, twice);
    }

    /// <summary>What several files have between them: an id or an exported name one of them has already.</summary>
    public static IEnumerable<LoadProblem> Between(IEnumerable<NameChecks> files)
    {
        var idIn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var nameIn = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (NameChecks file in files)
        {
            foreach ((string id, string within) in file.Ids)
                if (!idIn.TryAdd(id, within)) yield return new LoadProblem(LoadFault.SameId, file.File, within, idIn[id]);
            foreach (string name in file.Exported)
                if (!nameIn.TryAdd(name, file.File)) yield return new LoadProblem(LoadFault.MadeTwice, file.File, name, nameIn[name]);
        }
    }

    /// <summary>The name of "Name is …"; empty for a line that makes none (a template's, an unnamed one's).</summary>
    private static ReadOnlySpan<char> NameBeforeIs(ReadOnlySpan<char> line)
    {
        int end = 0;
        while (end < line.Length && (char.IsAsciiLetterOrDigit(line[end]) || line[end] == '_')) end++;
        ReadOnlySpan<char> after = line[end..], rest = after.TrimStart(" \t");
        if (rest.Length == after.Length || !rest.StartsWith("is", StringComparison.Ordinal)) return default;
        return rest.Length == 2 || !(char.IsAsciiLetterOrDigit(rest[2]) || rest[2] == '_') ? line[..end] : default;
    }
}
