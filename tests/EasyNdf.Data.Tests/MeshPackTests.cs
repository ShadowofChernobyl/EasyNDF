using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class MeshPackTests
{
    /// <summary>
    /// A texture place just left of or above a texture's edge is stored as a small negative number. Read as unsigned it
    /// became nearly 8, so a triangle across the edge stretched over the whole texture (dark smears on tank tracks).
    /// </summary>
    [Fact]
    public void TexturePlacesBelowZeroStayBelowZero()
    {
        byte[] bytes = new byte[2 * 16];
        Vertex(bytes, 0, -90, 3000);
        Vertex(bytes, 16, 32767, -32768);

        ModelVertex[] vertices = MeshPack.ReadVertices(bytes, 2, "Position_3f__TexCoord0_2s");

        Assert.Equal(-90 / 65535f * 8, vertices[0].TexturePlace.X, 5);
        Assert.Equal(3000 / 65535f * 8, vertices[0].TexturePlace.Y, 5);
        Assert.Equal(4f, vertices[1].TexturePlace.X, 3);
        Assert.Equal(-4f, vertices[1].TexturePlace.Y, 3);
    }

    private static void Vertex(byte[] bytes, int at, short u, short v)
    {
        BitConverter.GetBytes(1f).CopyTo(bytes, at);
        BitConverter.GetBytes((short)u).CopyTo(bytes, at + 12);
        BitConverter.GetBytes((short)v).CopyTo(bytes, at + 14);
    }
}
