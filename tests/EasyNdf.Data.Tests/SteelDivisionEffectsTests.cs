using EasyNdf.Data.Game;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

/// <summary>What Steel Division 2's effects and sounds are packed with.</summary>
public class SteelDivisionEffectsTests
{
    [Fact]
    public void An_LZ4_block_unpacks_its_plain_bytes_and_its_copies()
    {
        // "abc" plain, then 6 bytes from 3 back, then "z" plain
        byte[] packed = [0x32, (byte)'a', (byte)'b', (byte)'c', 3, 0, 0x10, (byte)'z'];

        Assert.Equal("abcabcabcz"u8.ToArray(), Lz4.Unpack(packed, 10));
    }

    [Theory]
    [InlineData(new byte[] { 0x32, 1, 2, 3 }, 3 + 1)] // cut short
    [InlineData(new byte[] { 0x32, 1, 2, 3, 9, 0 }, 9)] // a copy from before the block
    [InlineData(new byte[] { 0xF0, 255, 255 }, 600)] // a length that never ends
    [InlineData(new byte[] { 0x10, 1 }, 5)] // too few bytes
    [InlineData(new byte[] { 0x10, 1 }, -1)]
    public void A_damaged_LZ4_block_is_refused(byte[] packed, int size) =>
        Assert.Throws<InvalidDataException>(() => Lz4.Unpack(packed, size));

    [Fact]
    public void A_part_of_a_block_texture_is_cut_from_its_own_blocks()
    {
        // 8 x 8: four blocks, each filled with its number
        byte[] blocks = [.. Enumerable.Range(0, 4).SelectMany(block => Enumerable.Repeat((byte)block, 16))];
        var whole = new Texture(8, 8, "DXT5", blocks);

        Texture part = whole.CutBlocks(4, 4, 4, 4)!;

        Assert.Equal((4, 4), (part.Width, part.Height));
        Assert.All(part.Pixels, value => Assert.Equal(3, value));
        Assert.Null(whole.CutBlocks(2, 0, 4, 4)); // not whole blocks
        Assert.Null(whole.CutBlocks(4, 4, 8, 4)); // past its edge
        Assert.Null(new Texture(8, 8, "DXT1", blocks).CutBlocks(0, 0, 4, 4));
    }

    [Fact]
    public void A_damaged_sound_is_refused_with_an_error_the_viewer_expects()
    {
        var random = new Random(3);
        for (int i = 0; i < 500; i++)
        {
            var bytes = new byte[random.Next(0, 200)];
            random.NextBytes(bytes);
            if (bytes.Length > 12) (bytes[0], bytes[1], bytes[4], bytes[5], bytes[8], bytes[9], bytes[10]) = (1, 0, 0, 1, 0, 0, (byte)random.Next(3));
            try
            {
                EssSound.Decode(bytes);
            }
            catch (InvalidDataException)
            {
                // what the viewer leaves silent
            }
        }
    }
}
