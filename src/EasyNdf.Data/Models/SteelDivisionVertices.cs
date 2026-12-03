using System.Buffers.Binary;

namespace EasyNdf.Data.Models;

/// <summary>
/// Unpacks a block of vertices of Steel Division 2's mesh pack into plain vertices, one after another, as WARNO's unpack
/// to. A block is a "VBUF" head, the vertices' references, then each of the vertex's values ("SUBP") for all the vertices:
/// whole numbers, most of them the difference from the same value of the vertex referred to.
/// </summary>
public static class SteelDivisionVertices
{
    /// <summary>The block's vertices; throws <see cref="InvalidDataException"/> when it is not one this reads.</summary>
    /// <param name="block">The block.</param>
    /// <param name="count">How many vertices it holds.</param>
    /// <param name="stride">How many bytes each takes unpacked.</param>
    public static byte[] Unpack(ReadOnlySpan<byte> block, int count, out int stride)
    {
        try
        {
            return UnpackBlock(block, count, out stride);
        }
        catch (Exception problem) when (problem is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("a block of vertices cut short");
        }
    }

    private static byte[] UnpackBlock(ReadOnlySpan<byte> block, int count, out int stride)
    {
        if (!block[..4].SequenceEqual("VBUF"u8)) throw new InvalidDataException("not a block of vertices");
        stride = block[7];
        if (count < 0 || stride == 0) throw new InvalidDataException("a block of no vertices");
        int length = BinaryPrimitives.ReadInt32LittleEndian(block[12..]), at = 16;
        int[] references = References(Elements(block.Slice(at, length)), count);
        at += (length + 3) & ~3;
        var vertices = new byte[checked(count * stride)];
        while (at + 20 <= block.Length && block.Slice(at, 4).SequenceEqual("SUBP"u8))
        {
            int kind = block[at + 6], size = block[at + 9], offset = block[at + 11];
            bool isDifference = block[at + 8] == 2;
            length = BinaryPrimitives.ReadInt32LittleEndian(block[(at + 16)..]);
            if (offset + size > stride) throw new InvalidDataException("a value past the end of its vertex");
            Place(Elements(block.Slice(at + 20, length)), kind, isDifference, references, vertices, stride, offset);
            at += 20 + ((length + 3) & ~3);
        }
        return vertices;
    }

    /// <summary>
    /// Which vertex each vertex's values are told from: the second from the first; each after that from the one before it
    /// (a 0), or as many back as two bytes say (the first with its top bit set).
    /// </summary>
    private static int[] References(ushort[] codes, int count)
    {
        var references = new int[count];
        int at = 0;
        for (int vertex = 2; vertex < count; vertex++)
        {
            int back = codes[at++];
            back = (back & 0x80) != 0 ? (back & 0x7F) << 8 | codes[at++] : back + 1;
            if (back <= 0 || back > vertex) throw new InvalidDataException("a vertex told from one that is not there");
            references[vertex] = vertex - back;
        }
        return references;
    }

    /// <summary>One value of every vertex, put in its place: a position (2), a texture place (6) or four bytes.</summary>
    private static void Place(ushort[] elements, int kind, bool isDifference, int[] references, byte[] vertices, int stride, int offset)
    {
        // a position starts with its largest number and its box's corners; a texture place with its largest number
        (int head, int each) = kind switch { 2 => (14, 3), 6 => (2, 2), _ => (0, 4) };
        int count = references.Length;
        if (elements.Length < head + count * each) throw new InvalidDataException("too few values for the vertices");
        int mask = head > 0 ? elements[0] : 255;
        if (mask == 0) throw new InvalidDataException("values with no largest number");
        Span<float> low = stackalloc float[3], high = stackalloc float[3];
        if (kind == 2)
            for (int axis = 0; axis < 3; axis++)
            {
                low[axis] = Corner(elements, 1 + axis * 2);
                high[axis] = Corner(elements, 7 + axis * 2);
            }
        for (int vertex = 0; vertex < count; vertex++)
        {
            Span<ushort> values = elements.AsSpan(head + vertex * each, each);
            if (isDifference && vertex > 0)
            {
                Span<ushort> from = elements.AsSpan(head + references[vertex] * each, each);
                for (int i = 0; i < each; i++) values[i] = (ushort)((values[i] + from[i]) & mask);
            }
            Span<byte> to = vertices.AsSpan(vertex * stride + offset);
            for (int i = 0; i < each; i++)
            {
                if (kind == 2) BinaryPrimitives.WriteSingleLittleEndian(to[(i * 4)..], low[i] + (high[i] - low[i]) * values[i] / mask);
                // 16 bits over 0 to 8, as WARNO's
                else if (kind == 6) BinaryPrimitives.WriteUInt16LittleEndian(to[(i * 2)..], (ushort)((values[i] * 65535L + mask / 2) / mask));
                else to[i] = (byte)values[i];
            }
        }
    }

    private static float Corner(ushort[] elements, int at) => BitConverter.Int32BitsToSingle(elements[at] | elements[at + 1] << 16);

    /// <summary>
    /// A packed run of numbers: some as they are, some copied from earlier in the run. After a 20-byte head come a bit for
    /// each step (0 a number, 1 a copy), the numbers, then the copies, whose lowest three bits say how long each is.
    /// </summary>
    public static ushort[] Elements(ReadOnlySpan<byte> packed)
    {
        if (packed[0] != 1 || packed[1] != 20) throw new InvalidDataException("a packed run of another kind");
        int bits = packed[2] & 0x7F;
        if (bits is 0 or > 16) throw new InvalidDataException("numbers of " + bits + " bits");
        int full = BinaryPrimitives.ReadInt32LittleEndian(packed[4..]);
        if ((packed[2] & 0x80) != 0)
        {
            // not packed: bytes, or pairs of them
            if (full < 0 || (long)full * (bits > 8 ? 2 : 1) > packed.Length - 8) throw new InvalidDataException("a run cut short");
            var plain = new ushort[full];
            for (int i = 0; i < full; i++) plain[i] = bits > 8 ? BinaryPrimitives.ReadUInt16LittleEndian(packed[(8 + i * 2)..]) : packed[8 + i];
            return plain;
        }
        int numbers = BinaryPrimitives.ReadInt32LittleEndian(packed[8..]), copies = BinaryPrimitives.ReadInt32LittleEndian(packed[12..]);
        // a copy of at most 259 numbers
        if (numbers < 0 || copies < 0 || full < 0 || (long)numbers * bits / 8 + copies > packed.Length || full > numbers + 259L * copies) throw new InvalidDataException("a run of " + full);
        int numbersAt = checked(20 + (numbers + copies + 32) / 32 * 4);
        int copiesAt = checked(numbersAt + (int)(((long)numbers * bits + 31) / 32 * 4));
        var elements = new ushort[full];
        int done = 0, number = 0;
        for (int step = 0; step < numbers + copies; step++)
        {
            if ((packed[20 + step / 8] >> (step % 8) & 1) == 0)
            {
                long bit = (long)number++ * bits;
                int at = numbersAt + (int)(bit / 8);
                uint window = packed[at];
                if (bit % 8 + bits > 8) window |= (uint)packed[at + 1] << 8;
                if (bit % 8 + bits > 16) window |= (uint)packed[at + 2] << 16;
                elements[done++] = (ushort)(window >> (int)(bit % 8) & (1u << bits) - 1);
                continue;
            }
            int first = packed[copiesAt], length, back;
            switch (first & 7)
            {
                case 4 or 5 or 6:
                    (length, back) = ((first & 7) - 3, (first >> 3) + 1);
                    copiesAt += 1;
                    break;
                case 1 or 2:
                    (length, back) = ((first & 7) + 1, ((first | packed[copiesAt + 1] << 8) >> 3) + 1);
                    copiesAt += 2;
                    break;
                case 3:
                    int two = first | packed[copiesAt + 1] << 8;
                    (length, back) = ((two >> 3 & 15) + 4, (two >> 7) + 1);
                    copiesAt += 2;
                    break;
                case 7:
                    int three = first | packed[copiesAt + 1] << 8 | packed[copiesAt + 2] << 16;
                    (length, back) = ((three >> 3 & 255) + 4, (three >> 11) + 1);
                    copiesAt += 3;
                    break;
                default:
                    throw new InvalidDataException("a copy of a kind not known");
            }
            if (back > done || done + length > full) throw new InvalidDataException("a copy from outside the run");
            for (int i = 0; i < length; i++, done++) elements[done] = elements[done - back];
        }
        return done == full ? elements : throw new InvalidDataException("a run of " + done + ", not " + full);
    }
}
