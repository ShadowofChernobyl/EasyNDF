using System.Numerics;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Models;

/// <summary>
/// Steel Division 2's bunkers, machine gun nests, trenches and barbed wire, which have no model of their own: each is a
/// pattern of scenery models (<see cref="SceneryPatterns"/>), with its weapon among them. Each is given as one model: its
/// weapon's parts keep their nodes, so it turns and fires as a unit's does; the rest stands still.
/// </summary>
public sealed class SteelDivisionFortifications : IDisposable
{
    /// <summary>What a fortification's path starts with, before its pattern's name: no model in the game has such a path.</summary>
    public const string PathStart = "Fortification/";

    private const string PatternsFile = "scenery/basebuilding/save.boobspc", SceneryFolder = "pc/ndf/patchable/scenery/",
        WeaponsFile = SceneryFolder + "depiction/levelbuilddepiction.ndfbin";
    private static readonly string[] ModelFiles = [SceneryFolder + "basebuilding/models.ndfbin", SceneryFolder + "vegetation_belarus/vegetationbelarus.ndfbin"];

    /// <summary>The drawing modes a model is drawn in up close (bits 1 and 2), and a weapon's.</summary>
    private const uint CloseModes = 3, WeaponMode = 0x200000;

    private readonly ModelLinks links;
    private readonly Func<ModelFile, ModelMesh?> readUnitModel;
    private readonly SceneryPatterns? patterns;
    private readonly Dictionary<string, List<string>> scenery = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> weapons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SteelDivisionPack> packs = [];

    /// <summary>Opens the files the fortifications are in; those that are missing or cannot be read leave them without what they hold.</summary>
    /// <param name="gameFolder">The game's folder.</param>
    /// <param name="archives">Its archives, for the scenery's models.</param>
    /// <param name="links">Finds a weapon's model.</param>
    /// <param name="readUnitModel">Reads a unit's model: a mod's own, else the game's.</param>
    public SteelDivisionFortifications(string gameFolder, GameArchives archives, ModelLinks links, Func<ModelFile, ModelMesh?> readUnitModel)
    {
        this.links = links;
        this.readUnitModel = readUnitModel;
        patterns = Newest(gameFolder, "DataMap.dat", PatternsFile) is byte[] file ? Tried(() => SceneryPatterns.Read(file)) : null;
        if (patterns is null) return;
        foreach (string models in ModelFiles)
            if (Newest(gameFolder, "NDF_Win.dat", models) is byte[] listed && Tried(() => BinaryNdf.Read(listed)) is BinaryNdf ndf) AddModels(ndf);
        if (Newest(gameFolder, "NDF_Win.dat", WeaponsFile) is byte[] named && Tried(() => BinaryNdf.Read(named)) is BinaryNdf depictions) AddWeapons(depictions);
        foreach (string pack in SteelDivisionPack.SceneryFiles)
            if (Tried(() => SteelDivisionPack.OpenScenery(archives, pack)) is SteelDivisionPack opened) packs.Add(opened);
    }

    /// <summary>A fortification's weapon's depiction, such as "Gfx_Bunker_AT_75mm_GER"; null when it has no weapon.</summary>
    public string? WeaponOf(string pattern) =>
        patterns?.PartsOf(pattern).Where(part => (part.Modes & WeaponMode) != 0).Select(part => weapons.GetValueOrDefault(part.Name)).FirstOrDefault(found => found is not null);

    /// <summary>A fortification as one model; null when the game's files do not have it or none of its parts can be read.</summary>
    public ModelMesh? Read(string pattern)
    {
        if (patterns is null) return null;
        var nodes = new List<ModelNode> { new("fortification", -1, Matrix4x4.Identity) };
        var weaponParts = new List<ModelPart>();
        // the parts that stand still, put together by material: a trench has some hundred
        var still = new Dictionary<ModelMaterial, (List<ModelVertex> Vertices, List<int> Indexes)>();
        var read = new Dictionary<string, ModelMesh?>(StringComparer.OrdinalIgnoreCase);
        foreach (SceneryPart part in patterns.PartsOf(pattern))
        {
            if ((part.Modes & WeaponMode) != 0)
            {
                if (weapons.GetValueOrDefault(part.Name) is string gfx && links.SteelDivisionModels(gfx) is [string path, ..] && readUnitModel(new ModelFile(path)) is ModelMesh weapon)
                    AddWeapon(weapon, part.Place, nodes, weaponParts);
                continue;
            }
            if ((part.Modes & CloseModes) == 0) continue;
            foreach (string path in scenery.GetValueOrDefault(part.Name) ?? [])
            {
                if (!read.TryGetValue(path, out ModelMesh? mesh))
                    read[path] = mesh = packs.Where(pack => pack.Has(path)).Select(pack => pack.Read(path)).FirstOrDefault(found => found is not null);
                foreach (ModelPart piece in mesh?.Parts ?? [])
                {
                    if (!still.TryGetValue(piece.Material, out var together)) still[piece.Material] = together = ([], []);
                    int first = together.Vertices.Count;
                    together.Vertices.AddRange(PlacedModel.Moved(piece.Vertices, part.Place, _ => 0, followsOne: true));
                    together.Indexes.AddRange(piece.Indexes.Select(index => first + index));
                }
            }
        }
        List<ModelPart> parts = [.. weaponParts, .. still.Select(each => new ModelPart([.. each.Value.Vertices], [.. each.Value.Indexes], each.Key, IsTrackStrip: false))];
        if (parts.Count == 0) return null;
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (ModelPart part in parts)
            foreach (ModelVertex vertex in part.Vertices)
            {
                low = Vector3.Min(low, vertex.Position);
                high = Vector3.Max(high, vertex.Position);
            }
        return new ModelMesh(PathStart + pattern, parts, nodes, low, high);
    }

    /// <summary>A weapon stood at its place, with its own nodes under the fortification's.</summary>
    private static void AddWeapon(ModelMesh weapon, Matrix4x4 place, List<ModelNode> nodes, List<ModelPart> parts)
    {
        int first = nodes.Count;
        foreach (ModelNode node in weapon.Nodes) nodes.Add(new ModelNode(node.Name, node.Parent >= 0 ? node.Parent + first : 0, node.World * place));
        // a model without nodes follows the fortification's
        foreach (ModelPart part in weapon.Parts)
            parts.Add(part with
            {
                Vertices = PlacedModel.Moved(part.Vertices, place, vertex => weapon.Nodes.Count == 0 ? (byte)0 : vertex.Node, followsOne: weapon.Nodes.Count == 0),
                NodeBase = weapon.Nodes.Count == 0 ? 0 : first + part.NodeBase,
                IsTrackStrip = false,
            });
    }

    // ---- what the parts' names stand for ----

    /// <summary>Each scenery model's files by the name it is registered under: those drawn up close while it is whole.</summary>
    private void AddModels(BinaryNdf ndf)
    {
        foreach (NdfObject each in ndf.Objects)
        {
            if (each.Get("RegistrationName", "") is not { Length: > 0 } name || ndf.At(each.Fields.GetValueOrDefault("Fallback")) is not NdfObject whole || scenery.ContainsKey(name)) continue;
            List<string> files = [.. whole.List("ModeEntry").Select(ndf.At).OfType<NdfObject>()
                .Where(entry => entry.Fields.GetValueOrDefault("ModeMask") is object mask && (Convert.ToInt64(mask) & CloseModes) != 0)
                .Select(entry => ndf.At(entry.Fields.GetValueOrDefault("SceneryDescriptor"))?.Fields.GetValueOrDefault("ModelASE") as string).OfType<string>()
                .Select(ModdingAssets.Normalised).Distinct(StringComparer.OrdinalIgnoreCase)];
            if (files.Count > 0) scenery[name] = files;
        }
    }

    /// <summary>Each weapon's depiction by the name it is registered under: "$/GFX/Everything/Gfx_Bunker_HMG42" for Bunker_MG_34_Weapon.</summary>
    private void AddWeapons(BinaryNdf ndf)
    {
        foreach (NdfObject each in ndf.Objects)
            if (each.Get("RegistrationName", "") is { Length: > 0 } name
                && ndf.At(each.Fields.GetValueOrDefault("DepictionAspect"))?.Get("DepictionDatabaseName", "") is { Length: > 0 } depiction)
                weapons.TryAdd(name, depiction[(depiction.LastIndexOf('/') + 1)..]);
    }

    // ---- files ----

    /// <summary>A file from the newest of the game's archives of a name that has it; null when none has.</summary>
    private static byte[]? Newest(string gameFolder, string archive, string file)
    {
        string data = Path.Combine(gameFolder, "Data", "PC");
        if (!Directory.Exists(data)) return null;
        return Directory.EnumerateFiles(data, archive, SearchOption.AllDirectories).OrderByDescending(GameArchives.VersionOf, StringComparer.Ordinal)
            .Select(path => Tried(() => EdatArchive.FindFile(path, file)?.Read())).FirstOrDefault(found => found is not null);
    }

    private static T? Tried<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception problem) when (problem is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Closes the archives.</summary>
    public void Dispose()
    {
        foreach (SteelDivisionPack pack in packs) pack.Dispose();
    }
}
