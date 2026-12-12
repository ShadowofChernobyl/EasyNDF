using System.IO;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;
using EasyNdf.Data.Models.Fbx;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Models;

/// <summary>
/// The game units whose model a unit could take in the Change 3D Model window: those of its kind (ground vehicles,
/// squads, helicopters or planes) with a model, each with the first part of the unit's it lacks (see
/// <see cref="ModelFit.MissingIn"/>), as only a model with all of them lets the unit turn, aim, fire and fly.
/// </summary>
/// <param name="Unit">The game unit.</param>
/// <param name="Missing">The first of the unit's parts its model lacks; null when it has them all.</param>
internal sealed record GameUnitModel(Unit Unit, ExpectedPart? Missing);

/// <summary>The game units whose model a unit could take, and the unit's kind (<see cref="GameUnitModels.Vehicle"/> or an <see cref="OwnModel.Kind"/>); null when it has none of these.</summary>
internal sealed record GameUnitModelList(string? Kind, List<GameUnitModel> Units);

internal static class GameUnitModels
{
    private const string VehiclesFile = "Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf";

    /// <summary>The kind of a ground vehicle; the others are <see cref="OwnModel.Kind"/>'s.</summary>
    public const string Vehicle = "Vehicle";

    /// <summary>
    /// Reads which of the units are of the unit's kind with a model, and what each model lacks of the parts the unit
    /// uses; slow (it reads every model's parts), run it in the background. Units sharing a model are read once.
    /// </summary>
    /// <param name="unit">The unit whose model changes.</param>
    /// <param name="units">The game's units, in the order to show them.</param>
    /// <param name="source">Where their models are read from.</param>
    /// <param name="expected">The parts of the unit whose model changes.</param>
    /// <param name="stop">Stops the reading when the window closes.</param>
    public static GameUnitModelList Read(Unit unit, IReadOnlyList<Unit> units, UnitSource source, List<ExpectedPart> expected, CancellationToken stop)
    {
        if (source.Game == GameTitle.SteelDivision2) return SteelDivisionRead(unit, units, source, expected, stop);
        var found = new List<GameUnitModel>();
        static bool Wanted(ArchiveFile file) => MeshPack.IsPackFile(file.Name);
        GameArchives archives = GameArchives.Open(source.GameFolder, Wanted);
        if (source.Mod?.Folder is string modFolder) archives.AddLooseFiles(Path.Combine(modFolder, "Gen"), Wanted);
        using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        HashSet<string> vehicleKeys = files.Read(VehiclesFile) is string vehicles ? OwnModel.VehicleKeys(vehicles) : [];
        WeaponLooks looks = WeaponLooks.ReadLooks(files);
        string? KindOf(string? key) => key is null ? null : vehicleKeys.Contains(key) ? Vehicle : looks.SquadOf(key) is not null ? OwnModel.SquadKind
            : looks.AircraftOf(key) is WeaponLooks.Aircraft plane ? plane.IsHelicopter ? OwnModel.HelicopterKind : OwnModel.PlaneKind : null;
        string? kind = KindOf(unit.Look?.Depiction);
        if (kind is null) return new GameUnitModelList(null, found);
        var links = new ModelLinks(files);
        MeshPack? pack = MeshPack.Open(archives);
        List<MeshPack> packs = [.. MeshPack.OpenModPacks(archives), .. pack is null ? Array.Empty<MeshPack>() : [pack]];
        try
        {
            var namesByPath = new Dictionary<string, List<string>?>(StringComparer.OrdinalIgnoreCase);
            foreach (Unit each in units)
            {
                stop.ThrowIfCancellationRequested();
                if (each.Look is not UnitLook look || KindOf(look.Depiction) != kind) continue;
                if (links.ModelsOf(look).FirstOrDefault() is not ModelFile model) continue;
                if (!namesByPath.TryGetValue(model.Path, out List<string>? names))
                    namesByPath[model.Path] = names = packs.FirstOrDefault(each => each.Has(model.Path))?.ReadNodeNames(model.Path);
                if (names is null) continue;
                found.Add(new GameUnitModel(each, ModelFit.MissingIn(expected, names).FirstOrDefault()));
            }
        }
        finally
        {
            foreach (MeshPack each in packs) each.Dispose();
        }
        return new GameUnitModelList(kind, found);
    }

    /// <summary>
    /// A unit's model drawn flat (<see cref="ModelSketch"/>), for the Add Turret window; null when it names no model or
    /// the model can't be read. Slow (it opens the game's model packs and the model's meshes): run it in the background.
    /// </summary>
    public static ModelSketch? SketchOf(Unit unit, UnitSource source)
    {
        if (unit.Look is not UnitLook look) return null;
        if (source.Game == GameTitle.SteelDivision2) return SteelDivisionSketchOf(look, source);
        static bool Wanted(ArchiveFile file) => MeshPack.IsPackFile(file.Name);
        GameArchives archives = GameArchives.Open(source.GameFolder, Wanted);
        if (source.Mod?.Folder is string modFolder) archives.AddLooseFiles(Path.Combine(modFolder, "Gen"), Wanted);
        using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        if (new ModelLinks(files).ModelsOf(look).FirstOrDefault() is not ModelFile model) return null;
        MeshPack? pack = MeshPack.Open(archives);
        List<MeshPack> packs = [.. MeshPack.OpenModPacks(archives), .. pack is null ? Array.Empty<MeshPack>() : [pack]];
        try
        {
            ModelMesh? Read(ModelFile file) => packs.FirstOrDefault(each => each.Has(file.Path))?.Read(file.Path);
            return Read(model) is ModelMesh mesh ? SketchWithParts(mesh, new DepictionReader(files).Read(look.Depiction ?? ""), files, Read) : null;
        }
        finally
        {
            foreach (MeshPack each in packs) each.Dispose();
        }
    }

    /// <summary>
    /// A model's sketch with the part models its depiction hangs on its nodes drawn in, as the viewer shows them (the
    /// M998's M2HB on base_tourelle_01). Its places stay the model's own: the game finds a new weapon's firing point only
    /// among those, so a part's own points are left out (one asked for stops the game loading) and the nodes the parts
    /// hang on are offered instead.
    /// </summary>
    private static ModelSketch SketchWithParts(ModelMesh mesh, UnitDepiction? depiction, GameDataFiles files, Func<ModelFile, ModelMesh?> read)
    {
        if (depiction is not { SubModels.Count: > 0 }) return ModelSketch.Of(mesh);
        ModelMesh drawn = ModelAssembly.Assemble(mesh, [], new UnitDepiction([], null, null) { SubModels = depiction.SubModels }, new ModelLinks(files).MeshPath, read, _ => []).Mesh;
        return ModelSketch.Of(mesh, drawn, depiction.SubModels.Select(sub => sub.Anchor));
    }

    /// <summary>
    /// A Steel Division 2 unit's model drawn flat (see <see cref="SketchOf"/>): the mod's own models first, as the mod
    /// tools generated them or as they are in its folder, then the game's pack.
    /// </summary>
    private static ModelSketch? SteelDivisionSketchOf(UnitLook look, UnitSource source)
    {
        GameArchives archives = SteelDivisionArchives(source);
        using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        if (new ModelLinks(files).ModelsOf(look).FirstOrDefault() is not ModelFile model) return null;
        List<IModelPack> packs = SteelDivisionPacks(source, archives);
        try
        {
            ModelMesh? Read(ModelFile file) => packs.FirstOrDefault(each => each.Has(file.Path))?.Read(file.Path);
            if (Read(model) is not ModelMesh mesh) return null;
            UnitDepiction? depiction = new SteelDivisionDepictions(files, new ModelLinks(files)).Read(look.SteelDivisionDepiction ?? look.Depiction ?? "");
            return SketchWithParts(mesh, depiction, files, Read);
        }
        finally
        {
            foreach (IModelPack each in packs) each.Dispose();
        }
    }

    /// <summary>Steel Division 2's archives with its models, and a game mod's own as its tools generated them.</summary>
    public static GameArchives SteelDivisionArchives(UnitSource source, Func<ArchiveFile, bool>? alsoWanted = null)
    {
        bool Wanted(ArchiveFile file) => SteelDivisionPack.IsNeeded(file.Name) || alsoWanted?.Invoke(file) == true;
        GameArchives archives = GameArchives.Open(source.GameFolder, Wanted);
        if (source.Mod?.Folder is string modFolder) archives.AddLooseFiles(Path.Combine(modFolder, "Gen"), Wanted);
        return archives;
    }

    /// <summary>
    /// Steel Division 2's models: a game mod's own first, as its tools generated them (unless changed since) or as
    /// they are in its folder, then the game's pack. The caller disposes them.
    /// </summary>
    public static List<IModelPack> SteelDivisionPacks(UnitSource source, GameArchives archives)
    {
        List<IModelPack> packs = [];
        if (source.Mod?.Folder is string folder)
        {
            if (SteelDivisionPack.OpenMod(Path.Combine(folder, "Gen")) is var (generated, made)) packs.AddRange([new SteelDivisionModFolder(folder, made), generated]);
            packs.Add(new SteelDivisionModFolder(folder));
        }
        if (SteelDivisionPack.Open(archives) is SteelDivisionPack units) packs.Add(units);
        return packs;
    }

    /// <summary>
    /// <see cref="Read"/> for Steel Division 2: its ground vehicles (those with a depiction in its generated vehicles'
    /// file) can take another's model; squads and aircraft cannot yet.
    /// </summary>
    private static GameUnitModelList SteelDivisionRead(Unit unit, IReadOnlyList<Unit> units, UnitSource source, List<ExpectedPart> expected, CancellationToken stop)
    {
        var found = new List<GameUnitModel>();
        using var files = new GameDataFiles(GameInstall.BaseZipOf(source.GameFolder), source.Mod?.Folder);
        HashSet<string> vehicles = files.Read(SteelDivisionVehiclesFile) is string text
            ? [.. System.Text.RegularExpressions.Regex.Matches(text, @"(?m)^Gfx_(\w+)_Autogen is").Select(match => match.Groups[1].Value)] : [];
        bool IsVehicle(Unit each) => SteelDivisionLooks.KeyOf(each.Look?.SteelDivisionDepiction ?? each.Look?.Depiction) is string key && vehicles.Contains(key);
        if (!IsVehicle(unit)) return new GameUnitModelList(null, found);
        GameArchives archives = SteelDivisionArchives(source);
        var links = new ModelLinks(files);
        List<IModelPack> packs = SteelDivisionPacks(source, archives);
        try
        {
            var namesByPath = new Dictionary<string, List<string>?>(StringComparer.OrdinalIgnoreCase);
            foreach (Unit each in units)
            {
                stop.ThrowIfCancellationRequested();
                if (each.Look is not UnitLook look || !IsVehicle(each)) continue;
                if (links.ModelsOf(look).FirstOrDefault() is not ModelFile model) continue;
                if (!namesByPath.TryGetValue(model.Path, out List<string>? names))
                    namesByPath[model.Path] = names = packs.FirstOrDefault(pack => pack.Has(model.Path))?.Read(model.Path)?.Nodes.Select(node => node.Name).ToList();
                if (names is null) continue;
                found.Add(new GameUnitModel(each, ModelFit.MissingIn(expected, names).FirstOrDefault()));
            }
        }
        finally
        {
            foreach (IModelPack each in packs) each.Dispose();
        }
        return new GameUnitModelList(Vehicle, found);
    }

    private const string SteelDivisionVehiclesFile = "Generated/Gameplay/Gfx/Depictions/GeneratedDepictionVehicles.ndf";

}
