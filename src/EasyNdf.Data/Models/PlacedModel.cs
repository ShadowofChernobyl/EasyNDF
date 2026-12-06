using System.Numerics;

namespace EasyNdf.Data.Models;

/// <summary>Puts a model's vertices somewhere else: hung on another model, or standing in a group of them.</summary>
public static class PlacedModel
{
    /// <summary>
    /// Vertices placed in the model: moved and turned so, each following the node given (and the others it bends
    /// with), or that node only.
    /// </summary>
    public static ModelVertex[] Moved(ModelVertex[] vertices, Matrix4x4 placed, Func<ModelVertex, byte> node, bool followsOne = false)
    {
        var moved = new ModelVertex[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            ModelVertex vertex = vertices[i];
            vertex.Position = Vector3.Transform(vertex.Position, placed);
            vertex.Normal = Turned(vertex.Normal, placed);
            vertex.Tangent = Turned(vertex.Tangent, placed);
            vertex.Binormal = Turned(vertex.Binormal, placed);
            vertex.Node = node(vertices[i]);
            if (followsOne) vertex.MoreNodes = vertex.Weights = 0;
            vertex.IsTrack = 0;
            moved[i] = vertex;
        }
        return moved;
    }

    /// <summary>A packed direction turned as the placing turns it.</summary>
    private static uint Turned(uint packed, Matrix4x4 placed)
    {
        static float Unpack(uint value, int shift) => (value >> shift & 0xFF) / 255f * 2 - 1;
        var direction = new Vector3(Unpack(packed, 0), Unpack(packed, 8), Unpack(packed, 16));
        Vector3 turned = Vector3.TransformNormal(direction, placed);
        return ModelVertex.Pack(turned.LengthSquared() > 1e-8f ? Vector3.Normalize(turned) : direction) | (packed & 0xFF000000);
    }
}
