using System.IO;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Models;

/// <summary>
/// The copied unit's 3D model, read for the 3D Model panel: the model as the game has it (its parts are the ones a
/// model of the user's own must have, and its size the one to compare with), its pictures, where it is in the game, and
/// its look (its depiction and detail levels, which the unit's own look copies, see <see cref="OwnModel"/>).
/// </summary>
/// <param name="Mesh">The model; null when it could not be found.</param>
/// <param name="Pictures">Each of its parts' pictures; empty when the model was not found.</param>
/// <param name="Path">Its path in the game, such as "Assets/3D/Units/US/Char/M1A1_Abrams/M1A1_Abrams.fbx"; null when it was not found.</param>
/// <param name="Key">Its look's key (its BlackHoleKey), such as "M1A1_Abrams_US"; null when the unit names none.</param>
/// <param name="Look">Its depiction and detail levels; null when it is not a ground vehicle's look.</param>
/// <param name="Problem">What stopped the model being read; null when nothing did.</param>
internal sealed record CopiedModel(ModelMesh? Mesh, List<MaterialPictures> Pictures, string? Path, string? Key,
    (string Depiction, string Alternatives)? Look, string? Problem = null)
{
    /// <summary>
    /// The model as it is drawn: with the models its look hangs alone on its nodes (ObjectSubDepiction, such as the
    /// MB-1 Pioneiro's turret MG), which a unit given this unit's model hangs too; <see cref="Mesh"/> when it hangs none.
    /// </summary>
    public ModelMesh? Drawn { get; init; }

    /// <summary>The pictures of <see cref="Drawn"/>'s parts.</summary>
    public List<MaterialPictures>? DrawnPictures { get; init; }

    private const string VehiclesFile = "Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf";
    private const string AlternativesFile = "Generated/Gameplay/Gfx/Depictions/DepictionAlternatives.ndf";

    /// <summary>Reads a unit's model and look from its source (the game, or a game mod with its own Gen folder); slow, run it in the background.</summary>
    public static CopiedModel Read(Unit unit, UnitSource source)
    {
        string? key = unit.Look?.Depiction;
        try
        {
            static bool Wanted(ArchiveFile file) => MeshPack.IsPackFile(file.Name) || ModelTextures.IsModelTextureFile(file.Name);
            bool steelDivision = source.Game == GameTitle.SteelDivision2;
            GameArchives archives = steelDivision ? GameUnitModels.SteelDivisionArchives(source, file => ModelTextures.IsModelTextureFile(file.Name)) : GameArchives.Open(source.GameFolder, Wanted);
            if (!steelDivision && source.Mod?.Folder is string modFolder) archives.AddLooseFiles(System.IO.Path.Combine(modFolder, "Gen"), Wanted);
            using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
            (string, string)? look = null;
            if (key is not null && files.Read(VehiclesFile) is string vehicles && files.Read(AlternativesFile) is string alternatives)
                look = OwnModel.ReadLook(vehicles, alternatives, key);
            if (unit.Look is not UnitLook unitLook) return new CopiedModel(null, [], null, key, look);
            ModelFile? file = new ModelLinks(files).ModelsOf(unitLook).FirstOrDefault();
            if (file is null) return new CopiedModel(null, [], null, key, look);
            List<IModelPack> packs;
            if (steelDivision) packs = GameUnitModels.SteelDivisionPacks(source, archives);
            else
            {
                MeshPack? pack = MeshPack.Open(archives);
                packs = [.. MeshPack.OpenModPacks(archives), .. pack is null ? Array.Empty<MeshPack>() : [pack]];
            }
            try
            {
                List<MaterialPictures> PicturesOf(ModelMesh model) => PicturesIn(archives, model);
                ModelMesh? ReadFile(ModelFile model) =>
                    packs.FirstOrDefault(each => each.Has(model.Path))?.Read(model.Path) is ModelMesh read ? read with { Textures = model.Textures } : null;
                ModelMesh? mesh = ReadFile(file);
                List<MaterialPictures> pictures = mesh is null ? [] : PicturesOf(mesh);
                var hung = look is (string depiction, _) ? OwnModel.HungModels(depiction).Select(HungOne).OfType<SubModel>().ToList() : [];
                if (mesh is null || hung.Count == 0) return new CopiedModel(mesh, pictures, file.Path, key, look);
                var links = new ModelLinks(files);
                ModelAssembly.Assembled drawn = ModelAssembly.Assemble(mesh, pictures, new UnitDepiction([], null, null) { SubModels = hung }, links.MeshPath, ReadFile, PicturesOf);
                return new CopiedModel(mesh, pictures, file.Path, key, look) { Drawn = drawn.Mesh, DrawnPictures = drawn.Pictures };
            }
            finally
            {
                foreach (IModelPack each in packs) each.Dispose();
            }
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new CopiedModel(null, [], null, key, null, problem.Message);
        }
    }

    /// <summary>Each of a model's parts' pictures, from the game's archives.</summary>
    private static List<MaterialPictures> PicturesIn(GameArchives archives, ModelMesh model)
    {
        // Steel Division 2's models name their pictures as its pack has them, as the viewer reads them
        Func<ModelMaterial, MaterialPictures> picturesOf = model.Parts.Any(part => part.Material.IsPacked)
            ? new SteelDivisionPictures(archives).PicturesOf : ModelTextures.For(archives, model).PicturesOf;
        var byMaterial = new Dictionary<ModelMaterial, MaterialPictures>();
        List<MaterialPictures> each = [];
        foreach (ModelPart part in model.Parts)
        {
            if (!byMaterial.TryGetValue(part.Material, out MaterialPictures? maps)) byMaterial[part.Material] = maps = picturesOf(part.Material);
            each.Add(maps);
        }
        return each;
    }

    /// <summary>
    /// A WARNO model by its descriptor (such as "Modele_M1A1HA_Abrams_US_MID", a farther detail level), with its
    /// pictures; null when it is not found. Slow, run it in the background.
    /// </summary>
    /// <exception cref="IOException">The game's files could not be read.</exception>
    public static (ModelMesh Mesh, List<MaterialPictures> Pictures)? ReadModel(UnitSource source, string descriptor)
    {
        static bool Wanted(ArchiveFile file) => MeshPack.IsPackFile(file.Name) || ModelTextures.IsModelTextureFile(file.Name);
        GameArchives archives = GameArchives.Open(source.GameFolder, Wanted);
        if (source.Mod?.Folder is string modFolder) archives.AddLooseFiles(System.IO.Path.Combine(modFolder, "Gen"), Wanted);
        using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        if (new ModelLinks(files).MeshPath(descriptor) is not ModelFile file) return null;
        MeshPack? pack = MeshPack.Open(archives);
        List<IModelPack> packs = [.. MeshPack.OpenModPacks(archives), .. pack is null ? Array.Empty<MeshPack>() : [pack]];
        try
        {
            if (packs.FirstOrDefault(each => each.Has(file.Path))?.Read(file.Path) is not ModelMesh read) return null;
            ModelMesh mesh = read with { Textures = file.Textures };
            return (mesh, PicturesIn(archives, mesh));
        }
        finally
        {
            foreach (IModelPack each in packs) each.Dispose();
        }
    }

    /// <summary>One model hung alone on a node, from its ObjectSubDepiction text; null when it names no node or model.</summary>
    private static SubModel? HungOne(string text) =>
        System.Text.RegularExpressions.Regex.Match(text, @"\bAnchor\s*=\s*""(\w+)""") is { Success: true } anchor
        && System.Text.RegularExpressions.Regex.Match(text, @"\bMeshDescriptor\s*=\s*[$~]?/?(?:\w+/)*(\w+)") is { Success: true } mesh
            ? new SubModel(anchor.Groups[1].Value, mesh.Groups[1].Value) : null;
}
