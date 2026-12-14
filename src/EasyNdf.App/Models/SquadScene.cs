using System.Numerics;
using EasyNdf.Data.Models;

namespace EasyNdf.App.Models;

/// <summary>
/// A squad as it stands in battle: each soldier on a model of the squad's, holding his weapon, moving as the game's
/// animation for his weapon's pose moves him, the soldiers spread out in loose rows. They are made one model, each
/// soldier's bones counted from his own first node.
/// </summary>
internal sealed class SquadScene
{
    /// <summary>
    /// One soldier of the model: his nodes (from the first, so many; his own bones the first of them, then his weapons'),
    /// what he plays, from how far in, and where he stands.
    /// </summary>
    internal sealed record Soldier(int First, int Count, int Bones, SkeletalAnimation? Animation, double Start, Matrix4x4 Place);

    private readonly ModelMesh mesh;
    private readonly IReadOnlyList<Soldier> soldiers;
    private readonly Matrix4x4[] bindInverses;
    private readonly Matrix4x4[] bindLocals;
    private readonly Matrix4x4[] world;

    /// <summary>How far into the soldiers' animations it is, in seconds.</summary>
    public double Clock { get; private set; }

    /// <summary>Whether any soldier moves.</summary>
    public bool Moves => soldiers.Any(soldier => soldier.Animation is not null);

    private SquadScene(ModelMesh mesh, IReadOnlyList<Soldier> soldiers)
    {
        this.mesh = mesh;
        this.soldiers = soldiers;
        int count = mesh.Nodes.Count;
        bindInverses = new Matrix4x4[count];
        bindLocals = new Matrix4x4[count];
        world = new Matrix4x4[count];
        foreach (Soldier soldier in soldiers)
            for (int node = soldier.First; node < soldier.First + soldier.Count; node++)
            {
                ModelNode own = mesh.Nodes[node];
                Matrix4x4.Invert(own.World, out bindInverses[node]);
                Matrix4x4 parentWorld = own.Parent >= 0 ? mesh.Nodes[own.Parent].World : soldier.Place;
                Matrix4x4.Invert(parentWorld, out Matrix4x4 parentInverse);
                bindLocals[node] = own.World * parentInverse;
            }
    }

    /// <summary>Moves the soldiers on.</summary>
    public void Step(double seconds) => Clock += seconds;

    /// <summary>Where each soldier's node has moved to, as <see cref="ModelScene.Pose"/> gives it the shaders.</summary>
    public void Fill(Matrix4x4[] pose)
    {
        foreach (Soldier soldier in soldiers)
            // a node comes after its parent
            for (int node = soldier.First; node < soldier.First + soldier.Count && node < pose.Length; node++)
            {
                ModelNode own = mesh.Nodes[node];
                Matrix4x4 parentWorld = own.Parent >= 0 ? world[own.Parent] : soldier.Place;
                // only his own bones play: a weapon's root bone has the name of the hand it hangs in (arme_1)
                Matrix4x4 local = (node - soldier.First < soldier.Bones ? soldier.Animation?.LocalAt(own.Name, Clock + soldier.Start) : null) ?? bindLocals[node];
                world[node] = local * parentWorld;
                pose[node] = bindInverses[node] * world[node];
            }
    }

    /// <summary>The model's units in a metre: a soldier some 1.9 m tall is some 380 of them.</summary>
    private const float UnitsAMetre = 200;

    /// <summary>Where the k-th of so many soldiers stands: rows of up to five, 2.5 m apart, each row 3 m behind the last, every other row shifted half a place.</summary>
    private static Matrix4x4 PlaceOf(int k, int count)
    {
        int row = k / 5, inRow = Math.Min(5, count - row * 5), place = k % 5;
        float side = (place - (inRow - 1) / 2f + (row % 2 == 1 ? 0.5f : 0)) * 2.5f * UnitsAMetre;
        return Matrix4x4.CreateTranslation(-row * 3f * UnitsAMetre, side, 0);
    }

    /// <summary>
    /// Puts a squad's soldiers together: each soldier's model as read (with his weapon hung on it), his place in the
    /// squad, and his animation; a soldier plays his from a point of his place's, so they do not move as one.
    /// </summary>
    public static (ModelMesh Mesh, List<MaterialPictures> Pictures, SquadScene Scene) Build(string path,
        IReadOnlyList<(ModelMesh Mesh, int Number, int Bones, List<MaterialPictures> Pictures, SkeletalAnimation? Animation)> members)
    {
        var nodes = new List<ModelNode>();
        var parts = new List<ModelPart>();
        var pictures = new List<MaterialPictures>();
        var soldiers = new List<Soldier>();
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int k = 0; k < members.Count; k++)
        {
            (ModelMesh model, int number, int bones, List<MaterialPictures> modelPictures, SkeletalAnimation? animation) = members[k];
            Matrix4x4 place = PlaceOf(k, members.Count);
            int first = nodes.Count;
            foreach (ModelNode node in model.Nodes)
                nodes.Add(new ModelNode(node.Name, node.Parent >= 0 ? node.Parent + first : -1, node.World * place));
            foreach (ModelPart part in model.Parts)
                parts.Add(part with { Vertices = PlacedModel.Moved(part.Vertices, place, vertex => vertex.Node), NodeBase = first + part.NodeBase });
            pictures.AddRange(modelPictures);
            low = Vector3.Min(low, Vector3.Transform(model.Low, place));
            high = Vector3.Max(high, Vector3.Transform(model.High, place));
            soldiers.Add(new Soldier(first, model.Nodes.Count, bones, animation, animation is null ? 0 : animation.Seconds * (number * 0.37 % 1), place));
        }
        if (members.Count == 0) low = high = Vector3.Zero;
        var mesh = new ModelMesh(path, parts, nodes, low, high);
        return (mesh, pictures, new SquadScene(mesh, soldiers));
    }
}
