using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class SteelDivisionVerticesTests
{
    private static byte[] Ints(params int[] numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];

    private static byte[] Plain(int bits, params ushort[] elements) =>
        [1, 20, (byte)(0x80 | bits), 0, .. Ints(elements.Length), .. bits > 8 ? elements.SelectMany(BitConverter.GetBytes) : elements.Select(each => (byte)each)];

    private static byte[] Sub(int kind, bool isDifference, int size, int offset, byte[] run) =>
        [.. "SUBP"u8, 0x0c, 0, (byte)kind, 3, (byte)(isDifference ? 2 : 0), (byte)size, 0, (byte)offset, 0, 0, 0, 0, .. Ints(run.Length), .. run, .. new byte[(4 - run.Length % 4) % 4]];

    private static ushort[] Floats(params float[] numbers) =>
        [.. numbers.SelectMany(number => new[] { (ushort)BitConverter.SingleToInt32Bits(number), (ushort)(BitConverter.SingleToInt32Bits(number) >> 16) })];

    /// <summary>Four vertices: a position, a texture place and four bytes, 20 bytes each.</summary>
    private static byte[] Block()
    {
        byte[] references = Plain(8, 0, 0x80, 3); // the third from the second, the fourth from the first
        return [.. "VBUF"u8, 8, 0, 0xa1, 20, 0, 3, 0, 2, .. Ints(references.Length), .. references, .. new byte[(4 - references.Length % 4) % 4],
            .. Sub(2, true, 12, 0, Plain(16, [100, .. Floats(0, 0, 0, 100, 200, 100), 0, 10, 20, 30, 1, 1, 1, 100, 0, 0, 5, 0, 100])),
            .. Sub(6, true, 4, 12, Plain(16, 8191, 0, 8191, 0, 1, 0, 0, 0, 8191, 0)),
            .. Sub(4, false, 4, 16, Plain(8, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16))];
    }

    [Fact]
    public void Each_value_is_told_from_the_vertex_referred_to_and_goes_round_past_the_largest()
    {
        byte[] vertices = SteelDivisionVertices.Unpack(Block(), 4, out int stride);

        Assert.Equal(20, stride);
        float At(int vertex, int axis) => BitConverter.ToSingle(vertices, vertex * 20 + axis * 4);
        Assert.Equal((10f, 40f, 30f), (At(0, 0), At(0, 1), At(0, 2)));
        // 10 + 1 and so on, kept to the bits of the largest number (100)
        Assert.Equal((11 & 100, (21 & 100) * 2, 31 & 100), ((int)At(1, 0), (int)At(1, 1), (int)At(1, 2)));
        Assert.Equal(((10 + 5) & 100, (20 & 100) * 2, (30 + 100) & 100), ((int)At(3, 0), (int)At(3, 1), (int)At(3, 2)));
        Assert.Equal(65535, BitConverter.ToUInt16(vertices, 12));
        Assert.Equal(0, BitConverter.ToUInt16(vertices, 20 + 12));
        Assert.Equal([13, 14, 15, 16], vertices[(3 * 20 + 16)..(3 * 20 + 20)]);
    }

    [Fact]
    public void A_run_is_numbers_and_copies_from_earlier_in_it()
    {
        // 3 numbers of 4 bits (1, 2, 3), then copies of each kind: 2 from 2 back; 3 from 5 back; 4 from 1 back; 5 from 1 back
        byte[] run = [1, 20, 4, 0, .. Ints(3 + 2 + 3 + 4 + 5, 3, 4), 0, 0, 0, 0, 0b0111_1000, 0, 0, 0, 0x21, 0x03, 0, 0,
            (1 << 3) | 5, (4 << 3) | 2, 0, 3, 0, (1 << 3) | 7, 0, 0];

        Assert.Equal([1, 2, 3, 2, 3, 1, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3], SteelDivisionVertices.Elements(run).Select(each => (int)each));
    }

    [Fact]
    public void A_damaged_block_is_refused()
    {
        byte[] whole = Block();
        var random = new Random(5);
        for (int round = 0; round < 5000; round++)
        {
            byte[] damaged = round % 2 == 0 ? whole[..random.Next(whole.Length)] : [.. whole];
            for (int i = 0; i < 3 && damaged.Length > 0; i++) damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            try
            {
                SteelDivisionVertices.Unpack(damaged, 4, out _);
            }
            catch (InvalidDataException)
            {
                // refused, which is right
            }
        }
    }
}
