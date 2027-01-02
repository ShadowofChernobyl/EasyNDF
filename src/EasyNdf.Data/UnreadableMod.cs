using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using EasyNdf.Data.Game;

namespace EasyNdf.Data;

/// <summary>What is wrong with a mod file the app could not read.</summary>
public enum ModFileFault
{
    /// <summary>The line gives a name its object has already, as a line doubled by hand does.</summary>
    NameTwice,

    /// <summary>A comma or a bracket is missing before the line.</summary>
    Missing,

    /// <summary>The line has a comma too many.</summary>
    CommaTooMany,

    /// <summary>The line has another mistake, such as a quote missing, or True in place of true.</summary>
    Mistake,

    /// <summary>The file ends in the middle of the mod, in the line.</summary>
    EndsEarly,

    /// <summary>The file holds nothing, or only the zeros a power cut leaves.</summary>
    Empty,

    /// <summary>The file was saved in another encoding than UTF-8.</summary>
    NotUtf8,

    /// <summary>Another program has the file open.</summary>
    Held,

    /// <summary>Windows doesn't let the app read the file.</summary>
    Refused,

    /// <summary>Something else, such as a file that is no mod: <see cref="UnreadableMod.Reason"/> says what, when it can be said.</summary>
    Other,
}

/// <summary>A mod file the app could not read: whose it is, and where its mistake is, for the user to put right.</summary>
/// <param name="Path">The file.</param>
/// <param name="Mod">The mod's name as the file gives it, or the file's own name when its mistake comes before that.</param>
/// <param name="Game">The mod's game as the file gives it; WARNO when it gives none, as for any mod.</param>
/// <param name="Fault">What is wrong.</param>
public sealed record UnreadableMod(string Path, string Mod, GameTitle Game, ModFileFault Fault)
{
    /// <summary>The line the mistake is in, counted from 1; 0 for a fault that is in none.</summary>
    public int Line { get; init; }

    /// <summary>The name given twice.</summary>
    public string Name { get; init; } = "";

    /// <summary>Why the app can't use the file, in words; "" when <see cref="Fault"/> says it all.</summary>
    public string Reason { get; init; } = "";

    /// <summary>A file Windows did not hand over.</summary>
    internal static UnreadableMod NotOpened(string path, Exception problem) =>
        new(path, ModFiles.NameFromFileName(path), GameTitle.Warno, JsonFiles.IsHeld(problem) ? ModFileFault.Held : problem is UnauthorizedAccessException ? ModFileFault.Refused : ModFileFault.Other)
        {
            Reason = problem.Message.TrimEnd('.'),
        };

    /// <summary>
    /// A file that was read and is no mod: its text is gone through again for its first mistake, as .NET's words for it
    /// ("'"' is invalid after a value") don't say what to do, nor, for a name given twice, where it is.
    /// </summary>
    internal static UnreadableMod In(string path, ReadOnlySpan<byte> file, ModFileException problem)
    {
        string mod = ModFiles.NameFromFileName(path), game = "";
        UnreadableMod With(ModFileFault fault, int line = 0) => new(path, mod, GameTitle.WithId(game) ?? GameTitle.Warno, fault) { Line = line };

        if (file.StartsWith(Encoding.UTF8.Preamble)) file = file[Encoding.UTF8.Preamble.Length..];
        ReadOnlySpan<byte> text = file.TrimEnd("\0 \t\r\n"u8);
        if (text.IsEmpty) return With(ModFileFault.Empty);
        if (text.StartsWith(Encoding.Unicode.Preamble) || text.StartsWith(Encoding.BigEndianUnicode.Preamble)) return With(ModFileFault.NotUtf8);

        var reader = new Utf8JsonReader(text);
        // the names of each object the reader is in, by how deep it is
        var names = new List<HashSet<string>>();
        (JsonTokenType Kind, int Start, int End, int Depth) last = default;
        string property = "";
        bool isUtf8 = true;
        try
        {
            while (reader.Read())
            {
                last = (reader.TokenType, (int)reader.TokenStartIndex, (int)reader.BytesConsumed, reader.CurrentDepth);
                switch (last.Kind)
                {
                    case JsonTokenType.StartObject:
                        while (names.Count <= last.Depth) names.Add(new HashSet<string>(StringComparer.Ordinal));
                        names[last.Depth].Clear();
                        break;
                    case JsonTokenType.PropertyName:
                        isUtf8 &= Utf8.IsValid(reader.ValueSpan);
                        property = TextOf(reader);
                        if (!names[last.Depth - 1].Add(property)) return With(ModFileFault.NameTwice, LineOf(text, last.Start)) with { Name = property };
                        break;
                    case JsonTokenType.String:
                        isUtf8 &= Utf8.IsValid(reader.ValueSpan);
                        if (last.Depth != 1) break;
                        if (property == "ModName" && TextOf(reader).Trim() is { Length: > 0 } name) mod = name;
                        else if (property == "Game") game = TextOf(reader);
                        break;
                }
            }
        }
        catch (JsonException)
        {
            (ModFileFault fault, int place) = MistakeAfter(text, last);
            return With(fault, LineOf(text, place));
        }
        return isUtf8 ? With(ModFileFault.Other) with { Reason = problem.InnerException is null ? problem.Message : "" } : With(ModFileFault.NotUtf8);
    }

    private static int LineOf(ReadOnlySpan<byte> text, int place) => 1 + text[..place].Count((byte)'\n');

    /// <summary>A name or a text as it reads; as it is written when it can't be read (half of a pair of UTF-16 characters, letters that are no UTF-8).</summary>
    private static string TextOf(Utf8JsonReader reader)
    {
        try { return reader.GetString() ?? ""; }
        catch (InvalidOperationException) { return Encoding.UTF8.GetString(reader.ValueSpan); }
    }

    /// <summary>What is wrong after the last part of a text that could be read, and where.</summary>
    private static (ModFileFault Fault, int Place) MistakeAfter(ReadOnlySpan<byte> text, (JsonTokenType Kind, int Start, int End, int Depth) last)
    {
        (ModFileFault, int) endsEarly = (ModFileFault.EndsEarly, text.Length - 1);
        int at = NextAfter(text, last.End);
        if (at == text.Length) return endsEarly;
        bool isAfterValue = last.Kind is not (JsonTokenType.None or JsonTokenType.PropertyName or JsonTokenType.StartObject or JsonTokenType.StartArray);
        // not JSON from the start, or something more after the mod's end, such as a bracket too many
        if (last.Kind == JsonTokenType.None || (isAfterValue && last.Depth == 0)) return (ModFileFault.Mistake, at);
        if (text[at] == ',' && last.Kind != JsonTokenType.PropertyName)
        {
            if (!isAfterValue) return (ModFileFault.CommaTooMany, at);
            int next = NextAfter(text, at + 1);
            if (next == text.Length || RunsOut(text, next)) return endsEarly;
            return text[next] switch
            {
                (byte)'}' or (byte)']' => (ModFileFault.CommaTooMany, at),
                (byte)',' => (ModFileFault.CommaTooMany, next),
                // an object where a name belongs: the one before it is still open
                (byte)'{' => (ModFileFault.Missing, next),
                _ => (ModFileFault.Mistake, next),
            };
        }
        if (RunsOut(text, at)) return endsEarly;
        // a name among the values of an array: the array is still open
        if (last.Kind == JsonTokenType.String && text[at] == ':') return (ModFileFault.Missing, last.Start);
        bool isNext = text[at] is (byte)'"' or (byte)'{' or (byte)'[' or (byte)'-' or (>= (byte)'0' and <= (byte)'9'), isEnd = text[at] is (byte)'}' or (byte)']';
        bool isOnLaterLine = text[last.End..at].Contains((byte)'\n');
        return (isAfterValue && (isNext || isEnd) && isOnLaterLine) || (last.Kind == JsonTokenType.StartArray && text[at] == '}') ? (ModFileFault.Missing, at) : (ModFileFault.Mistake, at);
    }

    /// <summary>The next place that is not white space; the text's length when there is none.</summary>
    private static int NextAfter(ReadOnlySpan<byte> text, int place)
    {
        int next = text[place..].IndexOfAnyExcept(" \t\r\n"u8);
        return next < 0 ? text.Length : place + next;
    }

    /// <summary>Whether what starts at a place is cut off by the end of the file: a text without its second quote, or a name or a word nothing follows.</summary>
    private static bool RunsOut(ReadOnlySpan<byte> text, int place)
    {
        if (text[place] != '"')
        {
            while (place < text.Length && (char.IsAsciiLetterOrDigit((char)text[place]) || text[place] is (byte)'-' or (byte)'+' or (byte)'.')) place++;
            return place == text.Length;
        }
        for (place++; place < text.Length && text[place] != '"'; place++)
        {
            // a text never goes on in the next line: its quote is missing in this one
            if (text[place] < ' ') return false;
            if (text[place] == '\\') place++;
        }
        return place >= text.Length || NextAfter(text, place + 1) == text.Length;
    }
}
