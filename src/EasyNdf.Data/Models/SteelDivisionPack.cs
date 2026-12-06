using System.Numerics;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Models;

/// <summary>
/// Steel Division 2's 3D models: the units' mesh pack in the game's archives ("MESHPCPC", version 10), laid out much as
/// WARNO's (see <see cref="MeshPack"/>). Its vertices are packed another way (<see cref="SteelDivisionVertices"/>), its
/// materials name whole texture files, and the models' nodes are in a pack of their own.
/// </summary>
public sealed class SteelDivisionPack : IModelPack
{
    private const string Folder = "pc/mesh/pack/gfxdescriptor/";
    private const string MeshFile = Folder + "mesh_all.spk", NodeFile = Folder + "skeleton_all.spk", EffectMeshFile = "pc/mesh/pack/fx/fx.spk",
        ModMeshFile = Folder + "mesh_mod.spk", ModNodeFile = Folder + "skeleton_mod.spk";

    /// <summary>The packs of the fortifications' models and their plants (see <see cref="SteelDivisionFortifications"/>).</summary>
    internal static readonly string[] SceneryFiles = ["pc/mesh/pack/basebuilding/models.spk", "pc/mesh/pack/vegetation_belarus/vegetationbelarus.spk"];

    /// <summary>A pack's file, opened: its header's numbers and what it lists.</summary>
    private sealed class PackFile : IDisposable
    {
        private readonly FileStream stream;
        private readonly long start;
        private readonly object reading = new();

        public PackFile(ArchiveFile file)
        {
            stream = new FileStream(file.Archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                start = file.Offset;
                byte[] head = Read(0, 512);
                if (!head.AsSpan(0, 8).SequenceEqual("MESHPCPC"u8) || BitConverter.ToInt32(head, 8) != 10) throw new InvalidDataException("not a Steel Division 2 mesh pack");
                Header = new uint[128];
                for (int i = 0; i < Header.Length; i++) Header[i] = BitConverter.ToUInt32(head, i * 4);
                Entries = MeshPack.ReadNameTree(Read(Header[13], (int)Header[14]));
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public uint[] Header { get; }

        public Dictionary<string, MeshPack.Entry> Entries { get; }

        public byte[] Read(long at, int count)
        {
            var bytes = new byte[count];
            lock (reading)
            {
                stream.Position = start + at;
                stream.ReadExactly(bytes);
            }
            return bytes;
        }

        public void Dispose() => stream.Dispose();
    }

    /// <summary>A material: its textures, and the model's node for each number its vertices use (null: the same number).</summary>
    private sealed record Look(string? Colour, string? Normal, int ColourPlace, int NormalPlace, MaterialOpacity Opacity, IReadOnlyList<int>? Nodes);

    private readonly PackFile meshes;
    private readonly PackFile? nodes;
    private readonly List<string> vertexKinds;
    private readonly List<Look> materials = [];

    /// <summary>Whether its vertices and triangles are stored as they are, not packed: the scenery's.</summary>
    private readonly bool plain;

    private SteelDivisionPack(PackFile meshes, PackFile? nodes, bool plain = false)
    {
        this.meshes = meshes;
        this.nodes = nodes;
        this.plain = plain;
        uint[] header = meshes.Header;
        vertexKinds = MeshPack.ReadVertexKinds(meshes.Read(header[16], (int)header[17]), (int)header[18]);
        BinaryNdf ndf = BinaryNdf.Read(meshes.Read(header[19], (int)header[20]));
        if (ndf.Objects.Count > 0)
            foreach (object? each in ndf.Objects[0].List("Value")) materials.Add(LookOf(ndf.At(each)));
    }

    /// <summary>Whether an archive path is one the pack or its models' pictures need.</summary>
    public static bool IsNeeded(string path) =>
        path.Equals(MeshFile, StringComparison.OrdinalIgnoreCase) || path.Equals(NodeFile, StringComparison.OrdinalIgnoreCase)
        || path.Equals(EffectMeshFile, StringComparison.OrdinalIgnoreCase) || SceneryFiles.Contains(path, StringComparer.OrdinalIgnoreCase)
        || path.StartsWith("pc/texturegroup/assets/3d/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".tgv", StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens the pack in the game's archives; null when the archives have none.</summary>
    public static SteelDivisionPack? Open(GameArchives archives) => Open(archives.Find(MeshFile), archives.Find(NodeFile));

    /// <summary>
    /// Opens the pack the game's mod tools make of a mod's own models in its Gen folder, and when it was made; null when
    /// there is none or it cannot be read. Its textures are read once the folder is among the archives' files
    /// (see <see cref="GameArchives.AddLooseFiles"/>); every mod's pack has the same name, so a pack is opened by its folder.
    /// </summary>
    public static (SteelDivisionPack Pack, DateTime Made)? OpenMod(string genFolder)
    {
        ArchiveFile? Loose(string name)
        {
            string path = Path.Combine(genFolder, name.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? new ArchiveFile(path, name, 0, new FileInfo(path).Length) : null;
        }
        try
        {
            return Loose(ModMeshFile) is ArchiveFile file && Open(file, Loose(ModNodeFile)) is SteelDivisionPack pack ? (pack, File.GetLastWriteTimeUtc(file.Archive)) : null;
        }
        catch (Exception problem) when (problem is InvalidDataException or IOException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    private static SteelDivisionPack? Open(ArchiveFile? meshFile, ArchiveFile? nodeFile)
    {
        if (meshFile is null || nodeFile is null) return null;
        var meshes = new PackFile(meshFile);
        PackFile? nodes = null;
        try
        {
            nodes = new PackFile(nodeFile);
            return new SteelDivisionPack(meshes, nodes);
        }
        catch
        {
            meshes.Dispose();
            nodes?.Dispose();
            throw;
        }
    }

    /// <summary>Opens the pack of the effects' own models (debris, casings), which have no nodes; null when the archives have none.</summary>
    public static SteelDivisionPack? OpenEffects(GameArchives archives) => OpenWithoutNodes(archives, EffectMeshFile, false);

    /// <summary>Opens one of the packs of scenery (<see cref="SceneryFiles"/>), whose models stand still; null when the archives have none.</summary>
    internal static SteelDivisionPack? OpenScenery(GameArchives archives, string pack) => OpenWithoutNodes(archives, pack, true);

    private static SteelDivisionPack? OpenWithoutNodes(GameArchives archives, string pack, bool plain)
    {
        if (archives.Find(pack) is not ArchiveFile file) return null;
        var meshes = new PackFile(file);
        try
        {
            return new SteelDivisionPack(meshes, null, plain);
        }
        catch
        {
            meshes.Dispose();
            throw;
        }
    }

    /// <summary>Whether the pack has a model of this path, such as "Assets/3D/Units/GER/Char/Tiger_E_GER/Tiger_E_GER.Ase2NdfBin".</summary>
    public bool Has(string path) => meshes.Entries.ContainsKey(ModdingAssets.Normalised(path));

    /// <summary>How many models the pack lists.</summary>
    public int ModelCount => meshes.Entries.Count;

    /// <summary>A model by its path; null when the pack has none, or it cannot be read.</summary>
    public ModelMesh? Read(string path)
    {
        if (!meshes.Entries.TryGetValue(ModdingAssets.Normalised(path), out MeshPack.Entry? entry)) return null;
        try
        {
            List<ModelNode> modelNodes = NodesOf(entry.Path);
            uint[] header = meshes.Header;
            byte[] mesh = meshes.Read(header[28] + entry.Mesh * 4L, 4);
            int first = BitConverter.ToUInt16(mesh, 0), count = BitConverter.ToUInt16(mesh, 2);
            byte[] partEntries = meshes.Read(header[31] + first * 12L, count * 12);
            List<ModelPart> parts = [];
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            for (int p = 0; p < count; p++)
            {
                foreach (ModelPart part in PartsOf(partEntries.AsSpan(p * 12, 12), modelNodes.Count))
                {
                    foreach (ModelVertex vertex in part.Vertices)
                    {
                        low = Vector3.Min(low, vertex.Position);
                        high = Vector3.Max(high, vertex.Position);
                    }
                    parts.Add(part);
                }
            }
            MeshPack.MarkTrackStrips(parts, modelNodes);
            return new ModelMesh(ModdingAssets.Normalised(path), parts, modelNodes, low, high);
        }
        catch (Exception problem) when (problem is InvalidDataException or EndOfStreamException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// A part: after its mesh's number, its material, its triangles' head and its vertices' head. Its triangles can be
    /// painted with several areas of its textures (a soldier's clothes and his kit): it is given back as a part for each.
    /// </summary>
    private List<ModelPart> PartsOf(ReadOnlySpan<byte> entry, int nodeCount)
    {
        uint[] header = meshes.Header;
        int material = BitConverter.ToUInt16(entry[2..]);
        byte[] indexHead = meshes.Read(header[34] + BitConverter.ToUInt16(entry[4..]) * 16L, 16);
        byte[] vertexHead = meshes.Read(header[39] + BitConverter.ToUInt16(entry[6..]) * 16L, 16);
        Look look = material < materials.Count ? materials[material] : new Look(null, null, 0, 0, MaterialOpacity.Solid, null);

        int count = BitConverter.ToInt32(vertexHead, 8);
        string kind = vertexKinds[BitConverter.ToUInt16(vertexHead, 12)];
        byte[] block = meshes.Read(header[42] + BitConverter.ToUInt32(vertexHead, 0), BitConverter.ToInt32(vertexHead, 4));
        // the scenery's vertices are not packed; a unit's packed block can be as long as plain ones would be
        int stride = kind.Split("__").Sum(attribute => attribute.EndsWith("3f", StringComparison.Ordinal) ? 12 : 4);
        byte[] bytes = plain && block.Length == (long)count * stride ? block : SteelDivisionVertices.Unpack(block, count, out stride);
        var areas = new List<int>();
        int offset = 0;
        foreach (string attribute in kind.Split("__"))
        {
            if (attribute.StartsWith("BlIdx", StringComparison.Ordinal)) NameNodes(bytes, offset, stride, look.Nodes, nodeCount);
            else if (attribute.StartsWith("TexPackedAtlas", StringComparison.Ordinal)) areas.Add(offset);
            offset += attribute.EndsWith("3f", StringComparison.Ordinal) ? 12 : 4;
        }
        ModelVertex[] vertices = MeshPack.ReadVertices(bytes, count, kind);
        byte[] indexBlock = meshes.Read(header[37] + BitConverter.ToUInt32(indexHead, 0), BitConverter.ToInt32(indexHead, 4));
        int indexCount = BitConverter.ToInt32(indexHead, 8);
        int[] indexes = plain && indexBlock.Length == indexCount * 2L ? PlainIndexes(indexBlock, vertices.Length) : MeshPack.ReadIndexes(MeshPack.UnpackZlib(indexBlock), indexCount, vertices.Length);

        TextureArea Area(int vertex, int place)
        {
            if (place >= areas.Count) return new TextureArea(0, 0, 255, 255);
            int at = vertex * stride + areas[place];
            return new TextureArea(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
        }
        var byMaterial = new Dictionary<ModelMaterial, List<int>>();
        for (int i = 0; i + 2 < indexes.Length; i += 3)
        {
            var painted = new ModelMaterial(look.Colour, look.Normal) { IsPacked = true, Opacity = look.Opacity, ColourArea = Area(indexes[i], look.ColourPlace), NormalArea = Area(indexes[i], look.NormalPlace) };
            if (!byMaterial.TryGetValue(painted, out List<int>? triangles)) byMaterial[painted] = triangles = [];
            triangles.AddRange([indexes[i], indexes[i + 1], indexes[i + 2]]);
        }
        return [.. byMaterial.Select(each => byMaterial.Count == 1 ? new ModelPart(vertices, indexes, each.Key, IsTrackStrip: false) : Cut(vertices, each.Value, each.Key))];
    }

    /// <summary>The scenery's triangles, which are not packed: each vertex's number, in 16 bits.</summary>
    private static int[] PlainIndexes(byte[] block, int vertexCount)
    {
        var indexes = new int[block.Length / 2];
        for (int i = 0; i < indexes.Length; i++)
            if ((indexes[i] = BitConverter.ToUInt16(block, i * 2)) >= vertexCount) throw new InvalidDataException($"a triangle names vertex {indexes[i]} of {vertexCount}");
        return indexes;
    }

    /// <summary>Some of a part's triangles as a part of its own, with the vertices they use.</summary>
    private static ModelPart Cut(ModelVertex[] vertices, List<int> triangles, ModelMaterial material)
    {
        var places = new Dictionary<int, int>();
        List<ModelVertex> used = [];
        var indexes = new int[triangles.Count];
        for (int i = 0; i < indexes.Length; i++)
        {
            if (!places.TryGetValue(triangles[i], out int place))
            {
                places[triangles[i]] = place = used.Count;
                used.Add(vertices[triangles[i]]);
            }
            indexes[i] = place;
        }
        return new ModelPart([.. used], indexes, material, IsTrackStrip: false);
    }

    /// <summary>Turns the numbers a material's vertices use into the model's nodes.</summary>
    private static void NameNodes(byte[] vertices, int offset, int stride, IReadOnlyList<int>? nodes, int nodeCount)
    {
        for (int at = offset; at < vertices.Length; at += stride)
            for (int i = at; i < at + 4; i++)
            {
                int node = nodes is not null && vertices[i] < nodes.Count ? nodes[vertices[i]] : vertices[i];
                vertices[i] = node >= 0 && node < nodeCount ? (byte)node : (byte)0;
            }
    }

    /// <summary>A material's textures, listed by kind, in the order of the areas a vertex has for them.</summary>
    private static Look LookOf(NdfObject? material)
    {
        if (material?.Fields.GetValueOrDefault("Textures") is not Dictionary<string, object?> textures) return new Look(null, null, 0, 0, MaterialOpacity.Solid, null);
        List<string> kinds = [.. textures.Keys.Order(StringComparer.Ordinal)];
        string? File(string kind) => textures.GetValueOrDefault(kind) is List<object?> named && named.Count > 0 ? named[0] as string : null;
        string? colour = new[] { "CombinedDSTexture", "CombinedDATexture", "DiffuseTextureNoAlpha" }.FirstOrDefault(textures.ContainsKey);
        return new Look(colour is null ? null : File(colour), File("NormalTexture"), colour is null ? 0 : kinds.IndexOf(colour), Math.Max(0, kinds.IndexOf("NormalTexture")),
            // only this kind of colour texture has the opacity in its alpha; the other's is a shine
            ModelMaterial.OpacityOf(colour == "CombinedDATexture", material.List("Tags")),
            material.Fields.GetValueOrDefault("SkinningRemapping") is List<object?> numbers ? [.. numbers.Select(number => Convert.ToInt32(number))] : null);
    }

    /// <summary>A model's nodes, from the pack of nodes; none when it lists none for the model.</summary>
    private List<ModelNode> NodesOf(string path)
    {
        if (nodes is null || !nodes.Entries.TryGetValue(path, out MeshPack.Entry? entry) || (entry.Nodes + 1) * 8L > nodes.Header[45]) return [];
        byte[] head = nodes.Read(nodes.Header[44] + entry.Nodes * 8L, 8);
        byte[] block = nodes.Read(nodes.Header[47] + BitConverter.ToUInt32(head, 0), BitConverter.ToInt32(head, 4));
        return MeshPack.ReadNodes(block, BitConverter.ToInt32(block, 20));
    }

    /// <summary>Closes the archives.</summary>
    public void Dispose()
    {
        meshes.Dispose();
        nodes?.Dispose();
    }
}

/// <summary>The pictures of a Steel Division 2 model read from its pack: parts of texture files in the archives.</summary>
public sealed class SteelDivisionPictures(GameArchives archives)
{
    private readonly Dictionary<string, Texture?> opened = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A material's pictures; each null when the archives do not have it or it cannot be read.</summary>
    public MaterialPictures PicturesOf(ModelMaterial material)
    {
        Picture? colour = Cut(material.Colour, material.ColourArea);
        if (colour is not null && material.Opacity == MaterialOpacity.Solid)
            for (int i = 3; i < colour.Rgba.Length; i += 4) colour.Rgba[i] = 255;
        return new MaterialPictures(colour, Cut(material.Normal, material.NormalArea), null);
    }

    private Picture? Cut(string? name, TextureArea area)
    {
        if (name is null) return null;
        try
        {
            string path = Path.ChangeExtension(name[(name.IndexOf(":/", StringComparison.Ordinal) is int colon and >= 0 ? colon + 2 : 0)..], ".tgv");
            if (!opened.TryGetValue(path, out Texture? texture))
                opened[path] = texture = archives.Find(path) is ArchiveFile file ? Textures.ReadTexture(file.Read()) : null;
            if (texture is null) return null;
            (int x, int y, int width, int height) = area.Of(texture.Width, texture.Height);
            return texture.Crop(x, y, Math.Min(width, texture.Width - x), Math.Min(height, texture.Height - y));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
