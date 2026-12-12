using System.Numerics;

namespace EasyNdf.Data.Models;

/// <summary>
/// A model drawn flat, for the Add Turret window's graphs: its outline seen from above and from the side, and where its
/// named points are. The model's front is +x, its right +y and its top +z, as the viewer draws it.
/// </summary>
/// <param name="Top">Its outline from above: x is its right (+y), y its front (+x).</param>
/// <param name="Side">Its outline from the side: x is its front (+x), y its top (+z).</param>
/// <param name="Places">Where each of its own nodes is, by its name in lower case.</param>
public sealed record ModelSketch(ModelOutline Top, ModelOutline Side, IReadOnlyDictionary<string, Vector3> Places)
{
    /// <summary>
    /// The nodes of its own that part models hang on (base_tourelle_01 for the M998's M2HB), in lower case: a new
    /// weapon fires from one of them, as the game finds only the model's own nodes for it, not those of a part.
    /// </summary>
    public IReadOnlyList<string> Hangs { get; init; } = [];

    /// <summary>How many cells the longer side of a view is cut into: fine enough for a gun barrel on a 300-pixel graph.</summary>
    private const int Cells = 240;

    /// <summary>The model's sketch.</summary>
    /// <param name="mesh">The model.</param>
    /// <param name="drawn">The model with the part models its depiction hangs on it, for the outlines; the model alone when null.</param>
    /// <param name="hangs">The nodes of the model those parts hang on.</param>
    public static ModelSketch Of(ModelMesh mesh, ModelMesh? drawn = null, IEnumerable<string>? hangs = null)
    {
        var places = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (ModelNode node in mesh.Nodes) places.TryAdd(node.Name.ToLowerInvariant(), node.Place);
        ModelMesh outlined = drawn ?? mesh;
        return new ModelSketch(Outline(outlined, point => new Vector2(point.Y, point.X)), Outline(outlined, point => new Vector2(point.X, point.Z)), places)
        {
            Hangs = [.. (hangs ?? []).Select(name => name.ToLowerInvariant()).Where(places.ContainsKey).Distinct(StringComparer.Ordinal)],
        };
    }

    /// <summary>
    /// The outline of the model's shadow on a plane: its triangles filled into a grid of cells, then the edges between
    /// filled and empty cells traced into closed lines (marching squares), smoothed once.
    /// </summary>
    private static ModelOutline Outline(ModelMesh mesh, Func<Vector3, Vector2> flat)
    {
        Vector2 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (ModelPart part in mesh.Parts)
            foreach (int index in part.Indexes)
            {
                Vector2 at = flat(part.Vertices[index].Position);
                low = Vector2.Min(low, at);
                high = Vector2.Max(high, at);
            }
        if (low.X > high.X) return new ModelOutline([], Vector2.Zero, Vector2.Zero);
        float size = Math.Max(Math.Max(high.X - low.X, high.Y - low.Y), 1e-4f), cell = size / Cells;
        // an empty cell all round, so every line closes
        int width = (int)Math.Ceiling((high.X - low.X) / cell) + 3, height = (int)Math.Ceiling((high.Y - low.Y) / cell) + 3;
        Vector2 origin = low - new Vector2(cell * 1.5f);
        var filled = new bool[width, height];
        Vector2 Cell(Vector3 point) => (flat(point) - origin) / cell;
        foreach (ModelPart part in mesh.Parts)
            for (int i = 0; i + 2 < part.Indexes.Length; i += 3)
                Fill(filled, Cell(part.Vertices[part.Indexes[i]].Position), Cell(part.Vertices[part.Indexes[i + 1]].Position), Cell(part.Vertices[part.Indexes[i + 2]].Position));
        // specks a few cells across (a loose bolt, a light) are left out: on a graph they read as stray dots
        List<Vector2[]> loops = [.. Trace(filled).Where(loop => Across(loop) >= 4).Select(loop => Smoothed(loop).Select(at => origin + at * cell).ToArray())];
        return new ModelOutline(loops, low, high);
    }

    /// <summary>How far a line reaches, across or down, whichever is more.</summary>
    private static float Across(Vector2[] loop) =>
        Math.Max(loop.Max(at => at.X) - loop.Min(at => at.X), loop.Max(at => at.Y) - loop.Min(at => at.Y));

    /// <summary>Fills the cells whose middles a triangle covers, and those its corners are in, so thin parts stay.</summary>
    private static void Fill(bool[,] filled, Vector2 a, Vector2 b, Vector2 c)
    {
        int width = filled.GetLength(0), height = filled.GetLength(1);
        foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[a, b, c])
            filled[Math.Clamp((int)corner.X, 0, width - 1), Math.Clamp((int)corner.Y, 0, height - 1)] = true;
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area) < 1e-6f) return;
        int left = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), right = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        int top = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), bottom = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        static float Side(Vector2 from, Vector2 to, Vector2 at) => (to.X - from.X) * (at.Y - from.Y) - (to.Y - from.Y) * (at.X - from.X);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                Vector2 middle = new(x + 0.5f, y + 0.5f);
                float one = Side(a, b, middle), two = Side(b, c, middle), three = Side(c, a, middle);
                if (area > 0 ? one >= 0 && two >= 0 && three >= 0 : one <= 0 && two <= 0 && three <= 0) filled[x, y] = true;
            }
    }

    /// <summary>
    /// The closed lines between filled and empty cells, through the middles of the sides of the squares between four
    /// cells' middles; in cell units.
    /// </summary>
    private static List<Vector2[]> Trace(bool[,] filled)
    {
        int width = filled.GetLength(0), height = filled.GetLength(1);
        // a point is a side's middle, at twice its place so it is whole; each joins two others
        var joins = new Dictionary<(int, int), List<(int, int)>>();
        void Join((int, int) one, (int, int) two)
        {
            (joins.TryGetValue(one, out var a) ? a : joins[one] = []).Add(two);
            (joins.TryGetValue(two, out var b) ? b : joins[two] = []).Add(one);
        }
        for (int y = 0; y + 1 < height; y++)
            for (int x = 0; x + 1 < width; x++)
            {
                int kind = (filled[x, y] ? 1 : 0) | (filled[x + 1, y] ? 2 : 0) | (filled[x + 1, y + 1] ? 4 : 0) | (filled[x, y + 1] ? 8 : 0);
                (int, int) top = (2 * x + 1, 2 * y), right = (2 * x + 2, 2 * y + 1), bottom = (2 * x + 1, 2 * y + 2), left = (2 * x, 2 * y + 1);
                switch (kind)
                {
                    case 1 or 14: Join(left, top); break;
                    case 2 or 13: Join(top, right); break;
                    case 3 or 12: Join(left, right); break;
                    case 4 or 11: Join(right, bottom); break;
                    case 6 or 9: Join(top, bottom); break;
                    case 7 or 8: Join(left, bottom); break;
                    case 5: Join(left, top); Join(right, bottom); break;
                    case 10: Join(top, right); Join(bottom, left); break;
                }
            }
        var loops = new List<Vector2[]>();
        var done = new HashSet<(int, int)>();
        foreach ((int, int) start in joins.Keys)
        {
            if (!done.Add(start)) continue;
            var loop = new List<Vector2>();
            (int, int) before = start, at = start;
            while (true)
            {
                // a cell's middle is at (x + 0.5, y + 0.5): the point between cells x and x + 1 is at x + 1
                loop.Add(new Vector2(at.Item1 / 2f + 0.5f, at.Item2 / 2f + 0.5f));
                (int, int) next = joins[at].FirstOrDefault(other => other != before && !done.Contains(other), (-1, -1));
                if (next == (-1, -1)) break;
                done.Add(next);
                before = at;
                at = next;
            }
            loops.Add([.. loop]);
        }
        return loops;
    }

    /// <summary>A closed line with its corners cut once (Chaikin), so the cells' steps show as slopes.</summary>
    private static IEnumerable<Vector2> Smoothed(Vector2[] loop)
    {
        for (int i = 0; i < loop.Length; i++)
        {
            Vector2 from = loop[i], to = loop[(i + 1) % loop.Length];
            yield return Vector2.Lerp(from, to, 0.25f);
            yield return Vector2.Lerp(from, to, 0.75f);
        }
    }
}

/// <summary>A model's outline seen from one side: its closed lines, and the corners of the box round them.</summary>
public sealed record ModelOutline(IReadOnlyList<Vector2[]> Loops, Vector2 Low, Vector2 High);
