using System.Numerics;
using EasyNdf.Data.Models;
using Xunit;

namespace EasyNdf.Data.Tests;

public class ModelSketchTests
{
    /// <summary>A box 6 long (x, the front), 3 wide (y) and 2 high (z), with a firing point at its front top.</summary>
    private static ModelMesh Box()
    {
        Vector3[] corners = [.. from x in new[] { -3f, 3f } from y in new[] { -1.5f, 1.5f } from z in new[] { 0f, 2f } select new Vector3(x, y, z)];
        // each face as two triangles, by the corners' places (x * 4 + y * 2 + z)
        int[][] faces = [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]];
        int[] indexes = [.. faces.SelectMany(face => new[] { face[0], face[1], face[2], face[0], face[2], face[3] })];
        var part = new ModelPart([.. corners.Select(corner => new ModelVertex { Position = corner })], indexes, new ModelMaterial(null, null), false);
        ModelNode[] nodes = [new("Fx_Tourelle1_Tir_01", -1, Matrix4x4.CreateTranslation(3, 0, 2))];
        return new ModelMesh("box.fbx", [part], nodes, new Vector3(-3, -1.5f, 0), new Vector3(3, 1.5f, 2));
    }

    [Fact]
    public void A_box_is_drawn_from_above_and_from_the_side_as_one_closed_line_round_it_and_its_points_are_named_in_lower_case()
    {
        ModelSketch sketch = ModelSketch.Of(Box());

        // from above: right (y) across, front (x) up
        Assert.Single(sketch.Top.Loops);
        Assert.Equal(new Vector2(-1.5f, -3), sketch.Top.Low);
        Assert.Equal(new Vector2(1.5f, 3), sketch.Top.High);
        Vector2[] top = [.. sketch.Top.Loops[0]];
        Assert.InRange(top.Min(at => at.X), -1.6f, -1.4f);
        Assert.InRange(top.Max(at => at.X), 1.4f, 1.6f);
        Assert.InRange(top.Min(at => at.Y), -3.1f, -2.9f);
        Assert.InRange(top.Max(at => at.Y), 2.9f, 3.1f);

        // from the side: front (x) across, top (z) up
        Assert.Single(sketch.Side.Loops);
        Vector2[] side = [.. sketch.Side.Loops[0]];
        Assert.InRange(side.Max(at => at.X), 2.9f, 3.1f);
        Assert.InRange(side.Max(at => at.Y), 1.9f, 2.1f);
        Assert.InRange(side.Min(at => at.Y), -0.1f, 0.1f);

        Assert.Equal(new Vector3(3, 0, 2), sketch.Places["fx_tourelle1_tir_01"]);
    }

    [Fact]
    public void Two_parts_apart_are_drawn_as_two_lines()
    {
        ModelMesh box = Box();
        ModelPart moved = box.Parts[0] with { Vertices = [.. box.Parts[0].Vertices.Select(vertex => vertex with { Position = vertex.Position + new Vector3(0, 10, 0) })] };
        ModelSketch sketch = ModelSketch.Of(box with { Parts = [box.Parts[0], moved] });

        Assert.Equal(2, sketch.Top.Loops.Count);
        Assert.Single(sketch.Side.Loops);
    }
}
