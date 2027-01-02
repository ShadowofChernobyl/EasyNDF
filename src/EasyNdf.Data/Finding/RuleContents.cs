using System.Text;
using System.Text.Json;
using EasyNdf.Data.Divisions;

namespace EasyNdf.Data.Finding;

/// <summary>
/// Finds rules by what they hold: the descriptors, properties, values and texts of their conditions, actions and
/// settings, not the choices from fixed lists ("Contains", "Set To"), which nearly every rule has. Tuned for speed and
/// memory: the rules' text is gone through as it is, and a rule is only taken apart when the words are somewhere in it.
/// Keep it that way when tidying.
/// </summary>
internal static class RuleContents
{
    /// <summary>The most characters of what holds the words that are given back: more does not fit beside a rule's name.</summary>
    private const int MostShown = 80;

    /// <summary>The settings of a rule that are a choice from a list, a number of the app's own, or a comment's words.</summary>
    private static readonly HashSet<string> NotContents =
    [
        "Op", "Mode", "RoundMode", "Position", "SourceGate", "Expect", "Scope", "Seed", "CommentText", "Operator", "DataTypeToString", FileAndTextRules.StoredKey,
    ];

    /// <summary>
    /// The rules that hold some words, by place, each with the piece that holds them, such as "MaximumRangeGRU" for "range".
    /// </summary>
    /// <param name="text">The rules' text (UTF-8).</param>
    /// <param name="words">The words.</param>
    internal static Dictionary<int, string> Holding(byte[] text, string words)
    {
        var found = new Dictionary<int, string>();
        if (words == "") return found;
        // words written in the text as they are, letter for letter, are looked for there first; for others, such as a
        // quotation mark, which the text writes in code, or an É, every rule is taken apart
        ReadOnlySpan<byte> written = words.All(IsWrittenAsItIs) ? Encoding.ASCII.GetBytes(words) : [];
        var reader = new Utf8JsonReader(text);
        reader.Read();
        int place = -1;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            place++;
            int start = (int)reader.TokenStartIndex;
            Utf8JsonReader rule = reader;
            reader.Skip();
            if (rule.TokenType != JsonTokenType.StartObject) continue;
            if (!written.IsEmpty && !HoldsInAnyCase(text.AsSpan(start, (int)reader.BytesConsumed - start), written)) continue;
            if (PieceIn(ref rule, words) is string piece) found[place] = piece;
        }
        return found;
    }

    /// <summary>Whether JSON text holds a character as itself, whoever wrote it: some are always written in code, some only by careful writers.</summary>
    private static bool IsWrittenAsItIs(char c) => c is >= ' ' and <= '~' and not ('"' or '\\' or '\'' or '&' or '<' or '>' or '+' or '`');

    /// <summary>Whether bytes hold others, English letters in either case.</summary>
    internal static bool HoldsInAnyCase(ReadOnlySpan<byte> text, ReadOnlySpan<byte> words)
    {
        byte first = words[0];
        byte small = (byte)char.ToLowerInvariant((char)first), capital = (byte)char.ToUpperInvariant((char)first);
        while (text.Length >= words.Length)
        {
            int at = small == capital ? text.IndexOf(small) : text.IndexOfAny(small, capital);
            if (at < 0 || at + words.Length > text.Length) return false;
            if (Ascii.EqualsIgnoreCase(text.Slice(at, words.Length), words)) return true;
            text = text[(at + 1)..];
        }
        return false;
    }

    /// <summary>The piece of a rule that holds the words; null when none does. The reader is at the rule's start.</summary>
    private static string? PieceIn(ref Utf8JsonReader reader, string words)
    {
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string? piece = null;
            bool isSettings = reader.ValueTextEquals("Params"u8);
            if (isSettings || reader.ValueTextEquals("Conditions"u8) || reader.ValueTextEquals("Actions"u8))
            {
                reader.Read();
                piece = isSettings ? InObject(ref reader, words) : InRows(ref reader, words);
            }
            else { reader.Read(); reader.Skip(); }
            if (piece is not null) return piece;
        }
        return null;
    }

    /// <summary>In a list of conditions or actions, or whatever a setting is.</summary>
    private static string? InRows(ref Utf8JsonReader reader, string words)
    {
        if (reader.TokenType == JsonTokenType.StartObject) return InObject(ref reader, words);
        if (reader.TokenType == JsonTokenType.String) return PieceOf(ref reader, words);
        if (reader.TokenType != JsonTokenType.StartArray) return null;
        string? piece = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            string? here = InRows(ref reader, words);
            piece ??= here;
        }
        return piece;
    }

    /// <summary>
    /// In a condition, an action, or a rule's settings. A condition or action whose operand or target was typed by hand
    /// ("ManualOverride") goes by that one, not by the one left in the dropdown.
    /// </summary>
    private static string? InObject(ref Utf8JsonReader reader, string words)
    {
        if (reader.TokenType != JsonTokenType.StartObject) return InRows(ref reader, words);
        string? piece = null, chosen = null, typed = null;
        bool byHand = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string property = reader.GetString()!;
            reader.Read();
            // a comment's words are written beside the value, they are not what the rule finds or sets
            if (NotContents.Contains(property) || property == "Comment") { reader.Skip(); continue; }
            if (property == "ManualOverride") { byHand = reader.TokenType == JsonTokenType.True; reader.Skip(); continue; }
            string? here = InRows(ref reader, words);
            if (property is "Operand" or "Target") chosen = here;
            else if (property is "CustomOperand" or "CustomTarget") typed = here;
            else piece ??= here;
        }
        return piece ?? (byHand ? typed : chosen);
    }

    private static string? PieceOf(ref Utf8JsonReader reader, string words)
    {
        string value = reader.GetString()!;
        int at = value.IndexOf(words, StringComparison.OrdinalIgnoreCase);
        return at < 0 ? null : PieceAround(value, at, words.Length);
    }

    /// <summary>The whole word or name around a place of a text: "Ammo_Radar_US" for "radar", "Radar Operator" for "radar op".</summary>
    internal static string PieceAround(string value, int at, int length)
    {
        static bool IsOfAName(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '/' or '$' or '~' or '-';
        int start = at, end = at + length;
        while (start > 0 && at - start < MostShown && IsOfAName(value[start - 1])) start--;
        while (end < value.Length && end - at < MostShown && IsOfAName(value[end])) end++;
        return value[start..end].ReplaceLineEndings(" ").Trim();
    }
}
