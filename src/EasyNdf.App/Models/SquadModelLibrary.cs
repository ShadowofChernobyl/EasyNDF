using System.IO;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Models;

/// <summary>
/// The soldier models of the game's squads, for the Change 3D Model window's squad lists: which models each squad
/// has, in order, with its far-away one (see <see cref="ModelLinks.SquadModels"/>), and each model read once, with its
/// pictures. The game's packs are opened once, when the window first asks, and closed with the window. Calls may
/// come from any thread: one runs at a time.
/// </summary>
internal sealed class SquadModelLibrary : IDisposable
{
    private readonly object gate = new();
    private readonly GameArchives archives;
    private readonly List<MeshPack> packs;
    private readonly GameDataFiles files;
    private readonly ModelLinks links;
    private readonly Dictionary<string, (ModelMesh Mesh, List<MaterialPictures> Pictures)?> read = new(StringComparer.Ordinal);
    private bool disposed;

    private SquadModelLibrary(GameArchives archives, List<MeshPack> packs, GameDataFiles files)
    {
        this.archives = archives;
        this.packs = packs;
        this.files = files;
        links = new ModelLinks(files);
    }

    /// <summary>Opens the game's (and a game mod's) packs and files; slow, run it in the background.</summary>
    public static SquadModelLibrary Open(UnitSource source)
    {
        static bool Wanted(ArchiveFile file) => MeshPack.IsPackFile(file.Name) || ModelTextures.IsModelTextureFile(file.Name) || ModelViewer.IsSoldierAnimation(file.Name);
        GameArchives archives = GameArchives.Open(source.GameFolder, Wanted);
        if (source.Mod?.Folder is string modFolder) archives.AddLooseFiles(Path.Combine(modFolder, "Gen"), Wanted);
        var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        MeshPack? pack = MeshPack.Open(archives);
        return new SquadModelLibrary(archives, [.. MeshPack.OpenModPacks(archives), .. pack is null ? Array.Empty<MeshPack>() : [pack]], files);
    }

    /// <summary>A squad's soldier models, far-away model and unique count, by its key ("AeroRifles_US"); null when it has no list.</summary>
    public SquadModelList? ListOf(string squad)
    {
        lock (gate) return disposed ? null : links.SquadModels(squad);
    }

    /// <summary>A model by its descriptor ("Modele_AeroRifles_US_02"), with its parts' pictures; null when it is not found or cannot be read.</summary>
    public (ModelMesh Mesh, List<MaterialPictures> Pictures)? Read(string descriptor)
    {
        lock (gate)
        {
            if (disposed) return null;
            if (read.TryGetValue(descriptor, out var known)) return known;
            (ModelMesh, List<MaterialPictures>)? found = null;
            try
            {
                if (links.MeshPath(descriptor) is ModelFile file && packs.FirstOrDefault(each => each.Has(file.Path))?.Read(file.Path) is ModelMesh mesh)
                {
                    mesh = mesh with { Textures = file.Textures };
                    found = (mesh, PicturesOf(mesh));
                }
            }
            catch (Exception problem) when (problem is IOException or InvalidDataException)
            {
                SessionLog.Write("Error", problem.ToString());
            }
            read[descriptor] = found;
            return found;
        }
    }

    /// <summary>
    /// A soldier as the game shows him: his model with the weapon he holds hung on it (none: as it is), and the
    /// animation the game plays for that weapon's pose standing, one of its list's by his place (null: none, or T-Pose).
    /// </summary>
    /// <param name="descriptor">His model ("Modele_AeroRifles_AB_US_02").</param>
    /// <param name="weapon">What he holds; null for nothing.</param>
    /// <param name="place">His place in the squad, which picks his animation.</param>
    /// <param name="moving">Whether he plays an animation (T-Pose off).</param>
    public (ModelMesh Mesh, List<MaterialPictures> Pictures, int Bones, SkeletalAnimation? Animation)? Soldier(string descriptor, ModelViewer.HeldWeapon? weapon, int place, bool moving)
    {
        if (Read(descriptor) is not var (mesh, pictures)) return null;
        lock (gate)
        {
            if (disposed) return null;
            try
            {
                ModelMesh? ReadFile(ModelFile file) => packs.FirstOrDefault(each => each.Has(file.Path))?.Read(file.Path) is ModelMesh read ? read with { Textures = file.Textures } : null;
                (ModelMesh whole, List<MaterialPictures> wholePictures) = weapon is null ? (mesh, pictures)
                    : ModelAssembly.Assemble(mesh, pictures, weapon.Hung, links.MeshPath, ReadFile, PicturesOf) is var assembled ? (assembled.Mesh, assembled.Pictures) : default;
                SkeletalAnimation? animation = null;
                if (moving && weapon is not null)
                {
                    IReadOnlyList<string> plays = (animations ??= SquadAnimations.Read(files)).Standing(weapon.Pose);
                    string? file = plays.Count == 0 ? null : plays[place % plays.Count];
                    if (file is not null && !played.TryGetValue(file, out animation))
                        played[file] = animation = archives.Find(file) is ArchiveFile found ? SkeletalAnimation.Read(found.Read()) : null;
                }
                return (whole, wholePictures, mesh.Nodes.Count, animation);
            }
            catch (Exception problem) when (problem is IOException or InvalidDataException)
            {
                SessionLog.Write("Error", problem.ToString());
                return (mesh, pictures, mesh.Nodes.Count, null);
            }
        }
    }

    private SquadAnimations? animations;
    private readonly Dictionary<string, SkeletalAnimation?> played = new(StringComparer.Ordinal);

    /// <summary>Each of a model's parts' pictures, from the atlas in its pictures' folder.</summary>
    private List<MaterialPictures> PicturesOf(ModelMesh model)
    {
        Func<ModelMaterial, MaterialPictures> picturesOf = ModelTextures.For(archives, model).PicturesOf;
        var byMaterial = new Dictionary<ModelMaterial, MaterialPictures>();
        var each = new List<MaterialPictures>();
        foreach (ModelPart part in model.Parts)
        {
            if (!byMaterial.TryGetValue(part.Material, out MaterialPictures? maps)) byMaterial[part.Material] = maps = picturesOf(part.Material);
            each.Add(maps);
        }
        return each;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            foreach (MeshPack pack in packs) pack.Dispose();
            files.Dispose();
            read.Clear();
        }
    }
}
