using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EasyNdf.Data;

/// <summary>Reading and writing the app's JSON files.</summary>
public static class JsonFiles
{
    /// <summary>
    /// Written like the HTML app's <c>JSON.stringify(value, null, 2)</c>: two-space indents and letters such as é or 中 as they
    /// are, not as \u escapes, so the files look the same from both apps.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The text of a JSON value, as the app writes it.</summary>
    public static string ToText(JsonNode? value) => value is null ? "null" : TextOf(value, Options);

    /// <summary>
    /// Tuned for memory: a JSON value's text as UTF-8, as <see cref="JsonNode.ToJsonString"/> writes it, but in memory of
    /// its own. ToJsonString borrows .NET's shared buffers and hands them back for reuse, where they stay: writing out
    /// WARNO ACTUAL's rules left some 33 MB of them held for good ("Other .NET data" should stay small). Keep it
    /// that way when tidying.
    /// </summary>
    public static byte[] Utf8Of(JsonNode value, JsonSerializerOptions? options = null) => PiecesOf(value, options).ToArray();

    /// <summary><see cref="Utf8Of"/>, in the pieces it was written in: for what goes through them once, such as a fingerprint.</summary>
    internal static PiecedBytes PiecesOf(JsonNode value, JsonSerializerOptions? options = null)
    {
        // Tuned for speed: written in pieces rather than in one block made twice as large, and copied, each time it is
        // full, which took a third of the time for a large mod. Keep it that way when tidying.
        var written = new PiecedBytes();
        using (var writer = new Utf8JsonWriter(written, WriterOptions(options)))
            value.WriteTo(writer, options);
        return written;
    }

    /// <summary><see cref="PiecesOf(JsonNode, JsonSerializerOptions?)"/> of what <see cref="ToText"/> gives.</summary>
    internal static PiecedBytes PiecesOf(JsonNode value, bool asText) => PiecesOf(value, asText ? Options : null);

    private static JsonWriterOptions WriterOptions(JsonSerializerOptions? options) => new()
    {
        Encoder = options?.Encoder,
        Indented = options?.WriteIndented ?? false,
        IndentSize = options?.IndentSize ?? 2,
        // as deep as ToJsonString writes: 64 unless the options say otherwise (a writer's own default is 1,000)
        MaxDepth = options?.MaxDepth is int depth and > 0 ? depth : 64,
    };

    /// <summary>A writer that writes as <see cref="ToText"/> does, for a text put together from parts (<see cref="ModFiles.StoredUtf8"/>).</summary>
    internal static Utf8JsonWriter WriterAsText(System.Buffers.IBufferWriter<byte> to) => new(to, WriterOptions(Options));

    /// <summary>Writes a value with <see cref="WriterAsText"/>, as <see cref="ToText"/> writes it.</summary>
    internal static void WriteAsText(this JsonNode? value, Utf8JsonWriter writer)
    {
        if (value is null) writer.WriteNullValue();
        else value.WriteTo(writer, Options);
    }

    /// <summary><see cref="AsMadeAgain(string)"/> of a text in UTF-8.</summary>
    internal static byte[] AsMadeAgain(byte[] text) =>
        text.AsSpan().IndexOf("\\uFFFD"u8) >= 0 || text.AsSpan().IndexOf("\\ufffd"u8) >= 0
            ? System.Text.Encoding.UTF8.GetBytes(AsMadeAgain(System.Text.Encoding.UTF8.GetString(text))) : text;

    /// <summary>A JSON value's text, as <see cref="JsonNode.ToJsonString"/> writes it, without .NET's shared buffers (see <see cref="Utf8Of"/>).</summary>
    public static string TextOf(JsonNode value, JsonSerializerOptions? options = null) => System.Text.Encoding.UTF8.GetString(Utf8Of(value, options));

    /// <summary>
    /// JSON text made by <see cref="ToText"/> as it is when read back and made again: the same text, unless it holds half
    /// of a pair of UTF-16 characters (a broken emoji, say), which is made as the escape of the replacement character
    /// (<see cref="ReplacementEscape"/>), read back as that character itself, and then made as the character. Only such
    /// text is read back and made again.
    /// </summary>
    public static string AsMadeAgain(string text) =>
        text.Contains(ReplacementEscape, StringComparison.OrdinalIgnoreCase) ? ToText(Parse(text)) : text;

    /// <summary>How <see cref="ToText"/> writes half of a pair of UTF-16 characters: the escape of the replacement character.</summary>
    private const string ReplacementEscape = "\\uFFFD";

    /// <summary>
    /// Parses JSON text. A byte order mark at the start is ignored, as the HTML app ignores it.
    /// Throws <see cref="JsonException"/> when the text is not JSON.
    /// </summary>
    public static JsonNode? Parse(string text) => JsonNode.Parse(text.TrimStart('﻿'), null, NamesOnce);

    /// <summary><see cref="Parse(string)"/>, from a file's bytes (UTF-8, without its mark).</summary>
    internal static JsonNode? Parse(ReadOnlySpan<byte> utf8) => JsonNode.Parse(utf8, null, NamesOnce);

    /// <summary>
    /// A name given twice in one object, as a line doubled by hand leaves, is refused as the text is read. .NET otherwise
    /// throws only when something looks into that object, wherever that is: one such mod file kept the app from starting.
    /// </summary>
    private static readonly JsonDocumentOptions NamesOnce = new() { AllowDuplicateProperties = false };

    /// <summary>Reads and parses a file, or returns null when it is missing or is not JSON.</summary>
    public static JsonNode? TryRead(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : null; }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Writes a file safely: the text goes to a temporary file first, which then replaces the old one.
    /// If the app or the PC stops halfway, the old file is still whole. The new text is on the disk before it replaces
    /// the old file: otherwise a power cut just after could leave the new name on an empty file.
    /// </summary>
    public static void Write(string path, JsonNode? value) => WriteText(path, ToText(value));

    /// <summary>
    /// Writes JSON text the app has already made with <see cref="ToText"/>, safely, as <see cref="Write"/> does.
    /// </summary>
    public static void WriteText(string path, string text) => WriteText(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary><see cref="WriteText(string, string)"/> of a text in UTF-8 already.</summary>
    internal static void WriteText(string path, byte[] text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".saving";
        using (FileStream file = File.Create(temporary))
        {
            file.Write(text);
            file.Flush(flushToDisk: true);
        }
        PutInPlace(temporary, path);
    }

    /// <summary>
    /// Moves the written file over the old one. Another program (a virus scanner, a backup or search tool) may hold the
    /// old file for a moment, which Windows refuses as "access denied": the move is tried again for about a second
    /// before giving up. A read-only old file is made writable first: the app's own files are its to replace.
    /// </summary>
    private static void PutInPlace(string temporary, string path) => OnceFree(path, () => File.Move(temporary, path, overwrite: true));

    /// <summary>Deletes a file of the app's, with the same patience and the same care for a read-only one as a save.</summary>
    internal static void Delete(string path) => OnceFree(path, () => File.Delete(path));

    /// <summary>Whether a change to a file failed because a program has it open: Windows says it is in use, a part of it is locked, or it is mapped into memory.</summary>
    public static bool IsHeld(Exception problem) => problem is IOException && (problem.HResult & 0xFFFF) is 32 or 33 or 1224;

    /// <summary>Changes a file, tried again for about a second while another program holds it.</summary>
    private static void OnceFree(string path, Action change)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                    File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                change();
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 10)
                {
                    // "access denied" doesn't say that another program has the file open: the user is told when it does
                    if (error is UnauthorizedAccessException && WhyHeld(path) is IOException held) throw held;
                    throw;
                }
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Windows' own words for a file another program has open; null when none has.</summary>
    private static IOException? WhyHeld(string path)
    {
        try
        {
            using var alone = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return null;
        }
        catch (FileNotFoundException) { return null; }
        catch (IOException held) { return held; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Writes a large file straight from what <paramref name="write"/> writes, as <see cref="Write"/> writes one (indented,
    /// through a temporary file so a cut-off save leaves the old file whole), without building it in memory first.
    /// </summary>
    public static void WriteStreamed(string path, Action<Utf8JsonWriter> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".saving";
        using (FileStream file = File.Create(temporary))
        {
            using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true, IndentSize = Options.IndentSize, Encoder = Options.Encoder }))
                write(writer);
            file.Flush(flushToDisk: true);
        }
        PutInPlace(temporary, path);
    }
}
