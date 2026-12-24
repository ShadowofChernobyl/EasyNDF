using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EasyNdf.Data;

/// <summary>
/// A fingerprint (SHA-256) of texts and JSON values given one after the other: the same for the same ones in the same
/// order. Tuned for speed and memory: a large mod's rules are gone through at every change in the Armory, and one text of
/// them all took over 100 MB each time. Keep it that way when tidying.
/// </summary>
public sealed class RunningPrint : IDisposable
{
    private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly ArrayBufferWriter<byte> written = new(16 * 1024);
    private readonly Utf8JsonWriter writer;

    public RunningPrint() => writer = new Utf8JsonWriter(written);

    public RunningPrint Add(string? text)
    {
        hash.AppendData(MemoryMarshal.AsBytes(text.AsSpan()));
        return this;
    }

    public RunningPrint Add(JsonNode value)
    {
        value.WriteTo(writer);
        writer.Flush();
        hash.AppendData(written.WrittenSpan);
        written.ResetWrittenCount();
        writer.Reset();
        return this;
    }

    /// <summary>The fingerprint of what was given.</summary>
    public string Finish() => Convert.ToHexString(hash.GetHashAndReset());

    public void Dispose()
    {
        writer.Dispose();
        hash.Dispose();
    }
}
