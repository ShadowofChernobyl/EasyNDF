using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace EasyNdf.Data.FileList;

/// <summary>
/// A file's bytes kept packed in memory, for files taken out of an archive. Game files are plain text that packs to
/// about a thirtieth of its size, so a whole game's 4,000 files take some 15 MB instead of 450 MB.
/// </summary>
public sealed class PackedBytes
{
    private readonly byte[] packed;

    private PackedBytes(byte[] packed, long length)
    {
        this.packed = packed;
        Length = length;
    }

    /// <summary>The size of the bytes before packing.</summary>
    public long Length { get; }

    /// <summary>The size of the bytes packed: the memory they take while put away.</summary>
    public long PackedLength => packed.Length;

    /// <summary>Packs bytes. The quickest packing is used: it still makes game files about 30 times smaller.</summary>
    public static PackedBytes Pack(ReadOnlySpan<byte> bytes)
    {
        using var output = new MemoryStream();
        using (var packer = new BrotliStream(output, CompressionLevel.Fastest))
            packer.Write(bytes);
        return new PackedBytes(output.ToArray(), bytes.Length);
    }

    /// <summary><see cref="Pack(ReadOnlySpan{byte})"/> with their fingerprint known already (<see cref="Print"/>).</summary>
    internal static PackedBytes Pack(ReadOnlySpan<byte> bytes, byte[] print)
    {
        PackedBytes packed = Pack(bytes);
        packed.print = print;
        return packed;
    }

    private byte[]? print;

    /// <summary>
    /// A fingerprint (SHA-256) of the bytes before packing. Tuned for speed: worked out once, as packed bytes never
    /// change, so telling whether they are the same as others does not unpack them again. Keep it that way when tidying.
    /// </summary>
    internal byte[] Print => print ??= System.Security.Cryptography.SHA256.HashData(Unpack());

    /// <summary>
    /// Whether other packed bytes hold the same. Tuned for speed: the same bytes pack alike, so thousands of files are
    /// compared without unpacking any. Keep it that way when tidying.
    /// </summary>
    public bool HoldsTheSameAs(PackedBytes other) => Length == other.Length && packed.AsSpan().SequenceEqual(other.packed);

    /// <summary>What was worked out from these bytes, by what it is (<see cref="ModPreset.FromRules"/>).</summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<object, object> WorkedOut =>
        workedOut ?? Interlocked.CompareExchange(ref workedOut, new(), null) ?? workedOut;

    private System.Collections.Concurrent.ConcurrentDictionary<object, object>? workedOut;

    /// <summary>Packs a text exactly as it is, character for character.</summary>
    public static PackedBytes PackText(string text) => Pack(MemoryMarshal.AsBytes(text.AsSpan()));

    /// <summary>A text packed with <see cref="PackText"/>.</summary>
    public string UnpackText() => new(MemoryMarshal.Cast<byte, char>(Unpack()));

    /// <summary>The bytes as they were before packing.</summary>
    public byte[] Unpack()
    {
        var bytes = new byte[Length];
        using var unpacker = new BrotliStream(new MemoryStream(packed), CompressionMode.Decompress);
        unpacker.ReadExactly(bytes);
        return bytes;
    }
}
