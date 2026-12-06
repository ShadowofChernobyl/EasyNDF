namespace EasyNdf.Data.Models;

/// <summary>Unpacks an LZ4 block: runs of bytes as they are, each followed by a copy from earlier in what is unpacked.</summary>
public static class Lz4
{
    /// <summary>The bytes unpacked; throws <see cref="InvalidDataException"/> when they are not as many as they should be.</summary>
    public static byte[] Unpack(ReadOnlySpan<byte> packed, int size)
    {
        if (size < 0 || size > packed.Length * 255L) throw new InvalidDataException("an LZ4 block of " + size);
        var bytes = new byte[size];
        int at = 0, done = 0;
        while (at < packed.Length)
        {
            byte token = packed[at++];
            int plain = Length(packed, token >> 4, ref at);
            if (at + plain > packed.Length || done + plain > size) throw new InvalidDataException("an LZ4 block cut short");
            packed.Slice(at, plain).CopyTo(bytes.AsSpan(done));
            at += plain;
            done += plain;
            if (at >= packed.Length) break;
            if (at + 2 > packed.Length) throw new InvalidDataException("an LZ4 block cut short");
            int back = packed[at] | packed[at + 1] << 8;
            at += 2;
            int copied = Length(packed, token & 15, ref at) + 4;
            if (back == 0 || back > done || done + copied > size) throw new InvalidDataException("an LZ4 copy from outside the block");
            for (int i = 0; i < copied; i++, done++) bytes[done] = bytes[done - back];
        }
        return done == size ? bytes : throw new InvalidDataException("an LZ4 block of " + done + ", not " + size);
    }

    /// <summary>A length: 15 goes on in the bytes that follow, up to one that is not 255.</summary>
    private static int Length(ReadOnlySpan<byte> packed, int start, ref int at)
    {
        int length = start;
        if (start < 15) return length;
        while (true)
        {
            if (at >= packed.Length) throw new InvalidDataException("an LZ4 block cut short");
            byte more = packed[at++];
            length += more;
            if (more != 255) return length;
        }
    }
}
