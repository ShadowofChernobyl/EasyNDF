using System.Buffers;
using System.Security.Cryptography;

namespace EasyNdf.Data;

/// <summary>
/// Bytes written one after the other, kept in the pieces they were written in. Tuned for speed and memory: a block that
/// grows is copied each time it is full, and .NET's shared buffers are held for good once borrowed
/// (<see cref="JsonFiles.Utf8Of"/>); pieces are neither. Keep it that way when tidying.
/// </summary>
internal sealed class PiecedBytes : IBufferWriter<byte>
{
    /// <summary>The first piece's size, and the largest: below 85,000 bytes, so .NET keeps them with its short-lived data.</summary>
    private const int FirstPiece = 4 * 1024, LargestPiece = 64 * 1024;

    private readonly List<(byte[] Piece, int Used)> full = [];
    private byte[] current = [];
    private int used;

    /// <inheritdoc/>
    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, current.Length - used);
        used += count;
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return current.AsMemory(used);
    }

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return current.AsSpan(used);
    }

    private void MakeRoom(int sizeHint)
    {
        if (current.Length - used >= Math.Max(1, sizeHint)) return;
        if (used > 0) full.Add((current, used));
        int next = Math.Min(LargestPiece, Math.Max(FirstPiece, current.Length * 2));
        current = GC.AllocateUninitializedArray<byte>(Math.Max(next, sizeHint));
        used = 0;
    }

    /// <summary>All the bytes, in one block.</summary>
    public byte[] ToArray()
    {
        byte[] all = GC.AllocateUninitializedArray<byte>(checked((int)(full.Sum(piece => (long)piece.Used) + used)));
        int at = 0;
        foreach ((byte[] piece, int length) in full)
        {
            piece.AsSpan(0, length).CopyTo(all.AsSpan(at));
            at += length;
        }
        current.AsSpan(0, used).CopyTo(all.AsSpan(at));
        return all;
    }

    /// <summary>A fingerprint (SHA-256) of all the bytes, as of <see cref="ToArray"/>'s.</summary>
    public byte[] Print()
    {
        using var print = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach ((byte[] piece, int length) in full) print.AppendData(piece, 0, length);
        print.AppendData(current, 0, used);
        return print.GetHashAndReset();
    }
}
