using System.Text.RegularExpressions;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Models;

/// <summary>A squad's soldier models in order, its far-away model, and how many soldiers from the first keep their own (see <see cref="ModelLinks.SquadModels"/>).</summary>
public sealed record SquadModelList(IReadOnlyList<string> High, string? Low, int Unique);

/// <summary>
/// Finds the 3D models of a unit or a missile in the game's files: a model's descriptor (Modele_...) is a TResourceMesh
/// in GameData/Gameplay/Gfx/DepictionResources, whose Mesh is the model's path, written out or as a constant of those
/// files ("ModelFile_M1A1_Abrams_US", "US_AB_1", each "GameData:/....fbx"), and whose Textures, when it has one, is the
/// folder its pictures come from (one army's model painted for another's). A vehicle names its descriptor
/// (<see cref="UnitLook.Mesh"/>); an infantry squad's soldiers are listed in DepictionInfantry.ndf, up to ten models to
/// a squad; a missile names its descriptor in MissileDescriptors.ndf.
/// </summary>
/// <param name="files">The game's files, with a game mod's own copies first.</param>
public sealed partial class ModelLinks(GameDataFiles files)
{
    private const string ResourcesFolder = "/Gameplay/Gfx/DepictionResources/";

    /// <summary>
    /// Each model descriptor's Mesh as written: a path, or the name of a constant holding one, then what is added to it
    /// ("" for nothing; Modele_AEC_Militant_UK_Path+"/AEC_Militant.fbx" adds a file to a folder).
    /// </summary>
    private readonly Dictionary<string, (string Value, string Added)> meshes = new(StringComparer.Ordinal);

    /// <summary>Each model descriptor's Textures, for those that have one: a folder, such as "Assets/3D/Units/COL/Avion/SilverStar_Mk3AT".</summary>
    private readonly Dictionary<string, string> textureFolders = new(StringComparer.Ordinal);

    /// <summary>The constants holding a path, such as US_AB_1, "Assets/3D/Units/US/Infanterie/Airborne/Airborne_1.fbx".</summary>
    private readonly Dictionary<string, string> pathConstants = new(StringComparer.Ordinal);

    private readonly HashSet<string> filesRead = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>DepictionInfantry.ndf's text, once read (null when there is none).</summary>
    private string? infantryText;
    private bool infantryRead;
    private List<string>? resourceFiles;

    /// <summary>
    /// A unit's models, as their paths in the game ("Assets/3D/....fbx") with their pictures' folders: one for a vehicle
    /// or an aircraft, one for each soldier of an infantry squad; none when they cannot be found.
    /// </summary>
    public IReadOnlyList<ModelFile> ModelsOf(UnitLook look)
    {
        if (look.Mesh is not null && MeshPathOf(look.Mesh) is ModelFile file) return [file];
        // a squad's soldiers are its squad module's BlackHoleKey's (a mod's zombies keep another squad's MimeticName),
        // else its MimeticName's
        string? mimeticSquad = look.Mimetic is null ? null : look.Mimetic.StartsWith("squad_", StringComparison.Ordinal) ? look.Mimetic["squad_".Length..] : look.Mimetic;
        foreach (string? squad in new[] { look.Depiction, mimeticSquad })
        {
            if (squad is null) continue;
            List<ModelFile> soldiers = [.. SoldierDescriptors(squad).Select(MeshPathOf).OfType<ModelFile>().DistinctBy(soldier => soldier.Path + "|" + soldier.Textures, StringComparer.OrdinalIgnoreCase)];
            if (soldiers.Count > 0) return soldiers;
        }
        // else the model its depiction draws up close: Alternatives_<BlackHoleKey> in DepictionAlternatives.ndf
        foreach (string? key in new[] { look.Depiction, look.Mimetic })
            if (key is not null && AlternativesMesh(key) is string descriptor && MeshPathOf(descriptor) is ModelFile drawn) return [drawn];
        // a Steel Division 2 defence: its pattern, put together when it is read (SteelDivisionFortifications)
        if (look.Fortification is string pattern) return [new ModelFile(SteelDivisionFortifications.PathStart + pattern)];
        // Steel Division 2: the models its depiction draws up close
        return look.SteelDivisionDepiction is string gfx ? [.. SteelDivisionModels(gfx).Select(path => new ModelFile(path))] : [];
    }

    // ---- Steel Division 2 ----

    /// <summary>Steel Division 2's model descriptors' files (FileName), as written: a path, or the name of a constant holding one.</summary>
    private readonly Dictionary<string, string> steelDivisionFiles = new(StringComparer.Ordinal);

    /// <summary>Steel Division 2's constants holding a model's path, such as ModelFile_Tiger_E, "Assets\3D\Units\GER\Char\Tiger_E_GER\Tiger_E_GER.Ase2NdfBin".</summary>
    private readonly Dictionary<string, string> steelDivisionPaths = new(StringComparer.Ordinal);

    private List<string>? steelDivisionUnitFiles;

    /// <summary>
    /// The models a Steel Division 2 depiction draws up close. A vehicle's (Gfx_Tiger_E, or Gfx_Tiger_E_Autogen in the
    /// generated depictions) names its model's descriptor (Modele_Tiger_E). A gun's own model is its ammunition boxes,
    /// the gun a depiction hung on it (Gfx_PaK_36_Weapon): the gun is given, not its boxes and crew. A squad's
    /// (Gfx_PzGrenadier_1941_GR_Squad) has a depiction for each soldier: each different one is given. Paths are given
    /// from "Assets/" on, with forward slashes; none when they cannot be found.
    /// </summary>
    public IReadOnlyList<string> SteelDivisionModels(string gfx)
    {
        if (DepictionText(gfx) is not (string text, string block)) return [];
        List<Match> own = [.. SteelDivisionHigh().Matches(block).Cast<Match>()];
        if (own.Count == 0 && SteelDivisionAnyMesh().Match(block) is { Success: true } first) own.Add(first);
        // a squad's soldiers, or a vehicle's own model; a gun whose boxes are named apart (MeshDescriptor_Boites_203_H17_FIN)
        // has none found, and is given by the gun hung on it below
        bool squad = gfx.EndsWith("_Squad", StringComparison.Ordinal);
        if (squad || !own.Any(IsFromTemplate))
        {
            IReadOnlyList<string> found = Paths(squad ? own : own.Take(1));
            if (found.Count > 0 || squad) return found;
        }
        // drawn from a template: a gun's boxes, unless what hangs on it is no gun
        var hung = new List<Match>();
        foreach (string part in SubDepictionsOf(text, block))
            if (DepictionText(part) is (_, string partBlock) && SteelDivisionHigh().Match(partBlock) is { Success: true } mesh && !IsFromTemplate(mesh)) hung.Add(mesh);
        IReadOnlyList<string> guns = Paths(hung);
        return guns.Count > 0 ? guns : Paths(own.Take(1));
    }

    /// <summary>A Steel Division 2 squad's soldier: his model, the model of the weapon in his hand and the bone it hangs on, and his weapon's pose ("Rifle", "SMG", "MMG"; null for none).</summary>
    public sealed record SteelDivisionSoldier(string Model, string? Weapon, string Anchor, string? Pose);

    /// <summary>
    /// A Steel Division 2 squad's soldiers, in order (Gfx_Grenadier_700_GR_Squad, a TWeaponModelHolder): each of its
    /// WeaponModels is a soldier, with his model, the weapon his sub-depiction hangs on him (Gfx_Kar98k, whose model
    /// is in the infantry weapons' file) and his animations' operator (DepictionOperator_SkeletalAnimation_Rifle). None
    /// for a unit that is no squad, or whose soldiers' models cannot be found.
    /// </summary>
    /// <param name="gfx">The squad's depiction, with or without "_Squad" (Gfx_Grenadier_700_GR).</param>
    public IReadOnlyList<SteelDivisionSoldier> SteelDivisionSquad(string gfx)
    {
        string squad = gfx.EndsWith("_Squad", StringComparison.Ordinal) ? gfx : gfx + "_Squad";
        if (DepictionText(squad) is not (string text, string block) || !block.Contains("TWeaponModelHolder", StringComparison.Ordinal)) return [];
        var soldiers = new List<SteelDivisionSoldier>();
        string[] carriers = block.Split("TTimelyReceiverFactoryCarrier");
        foreach (string carrier in carriers.Skip(1))
        {
            if (SteelDivisionHigh().Match(carrier) is not { Success: true } mesh || Paths([mesh]) is not [string model, ..]) continue;
            string? weapon = null, anchor = "arme_1";
            if (SubDepictionName().Match(carrier) is { Success: true } part
                && Regex.Match(text, @"(?m)^(?:(?:export|private)\s+)?" + Regex.Escape(part.Value) + @"\s+is\s+TSubDepiction\s*\(\s*Anchor\s*=\s*'(\w+)'\s*Depiction\s*=\s*~?/?(\w+)") is { Success: true } hung)
            {
                // the models read keep their nodes' names in lower case (Arme_1 is arme_1)
                anchor = hung.Groups[1].Value.ToLowerInvariant();
                weapon = SteelDivisionWeaponModel(hung.Groups[2].Value);
            }
            string? pose = SteelDivisionPose().Match(carrier) is { Success: true } op ? op.Groups[1].Value : null;
            soldiers.Add(new SteelDivisionSoldier(model, weapon, anchor, pose));
        }
        return soldiers;
    }

    /// <summary>The model of a weapon soldiers hold (Gfx_Kar98k, a template of the infantry weapons' file); null when it has none.</summary>
    private string? SteelDivisionWeaponModel(string gfx)
    {
        steelDivisionWeapons ??= files.Read(GeneratedSquadWeapons) ?? "";
        Match declaration = Regex.Match(steelDivisionWeapons, @"(?m)^template\s+" + Regex.Escape(gfx) + @"\s*\[");
        if (!declaration.Success) return null;
        Match next = NextDeclaration().Match(steelDivisionWeapons, declaration.Index + declaration.Length);
        string block = steelDivisionWeapons[declaration.Index..(next.Success ? next.Index : steelDivisionWeapons.Length)];
        return SteelDivisionHigh().Match(block) is { Success: true } mesh && Paths([mesh]) is [string path, ..] ? path : null;
    }

    /// <summary>The infantry weapons' file, once read.</summary>
    private string? steelDivisionWeapons;

    private const string GeneratedSquadWeapons = "Generated/Gameplay/Gfx/Infanterie/GeneratedDepictionInfantryWeapons.ndf";

    /// <summary>A soldier's animations' operator: DepictionOperator_SkeletalAnimation_Rifle, with its pose (1).</summary>
    [GeneratedRegex("""DepictionOperator_SkeletalAnimation_(\w+)""")]
    private static partial Regex SteelDivisionPose();

    private static bool IsFromTemplate(Match mesh) => mesh.Groups[2].Success || mesh.Groups[3].Success;

    private IReadOnlyList<string> Paths(IEnumerable<Match> meshes) =>
        [.. meshes.Select(mesh => mesh.Groups[2].Success ? ModdingAssets.Normalised(mesh.Groups[2].Value)
            : mesh.Groups[3].Success ? SteelDivisionConstant(mesh.Groups[3].Value) : SteelDivisionPathOf(mesh.Groups[1].Value))
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    private const string GeneratedVehicles = "Generated/Gameplay/Gfx/Depictions/GeneratedDepictionVehicles.ndf", GeneratedSquads = "Generated/Gameplay/Gfx/Infanterie/GeneratedDepictionInfantry.ndf",
        // a gun with no depiction file of its own (the 203 mm H17) is depicted here
        GeneratedGuns = "Generated/Gameplay/Gfx/Depictions/GeneratedDepictionCarriableUnits.ndf";

    private static bool IsGenerated(string path) => path is GeneratedVehicles or GeneratedSquads or GeneratedGuns;

    /// <summary>The depiction file read last: a gun's parts are in the file of its own.</summary>
    private (string Path, string? Text) depictionFileRead = ("", null);

    /// <summary>A Steel Division 2 depiction as it is written, then those hung on it (a gun's is its crew's); none when no file has it.</summary>
    public IEnumerable<string> DepictionBlocks(string gfx)
    {
        if (DepictionText(gfx) is not (string text, string block)) yield break;
        yield return block;
        foreach (string part in SubDepictionsOf(text, block).Distinct().ToList())
            if (DepictionText(part) is (_, string partBlock)) yield return partBlock;
    }

    /// <summary>A depiction's file and its own part of it: in a file of its name or its gun's, else among the generated ones; null when none has it.</summary>
    private (string Text, string Block)? DepictionText(string gfx)
    {
        steelDivisionUnitFiles ??= [.. files.PathsWithModWhere(path => path.Contains("/Gameplay/Gfx/Units/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase))];
        if (!gfx.StartsWith("Gfx_", StringComparison.Ordinal)) return null;
        string stem = gfx["Gfx_".Length..];
        foreach (string end in new[] { "_Autogen", "_Weapon" })
            if (stem.EndsWith(end, StringComparison.Ordinal)) stem = stem[..^end.Length];
        // each is read only when the ones before do not have it: the generated ones are large
        IEnumerable<string> own = steelDivisionUnitFiles.Where(path => path.EndsWith("/" + stem + "_Depiction.ndf", StringComparison.OrdinalIgnoreCase)
            // a bunker's weapon's is in a file of its name
            || (stem.StartsWith("Bunker_", StringComparison.Ordinal) && path.EndsWith("/" + stem + ".ndf", StringComparison.OrdinalIgnoreCase)));
        foreach (string path in own.Append(GeneratedVehicles).Append(GeneratedSquads).Append(GeneratedGuns))
        {
            if (depictionFileRead.Path != path) depictionFileRead = (path, IsGenerated(path) ? files.Read(path) : files.ReadPath(path));
            if (depictionFileRead.Text is not string text) continue;
            // the parts of a gun depicted in the generated files are private (Gfx_203_H17_FIN_Servant_1)
            Match declaration = Regex.Match(text, @"(?m)^(?:(?:export|private)\s+)?" + Regex.Escape(gfx) + @"\s+is\b");
            if (!declaration.Success) continue;
            Match next = NextDeclaration().Match(text, declaration.Index + declaration.Length);
            return (text, text[declaration.Index..(next.Success ? next.Index : text.Length)]);
        }
        return null;
    }

    /// <summary>The depictions hung on one, in its order: each SubDepiction_... it names, whose Depiction is another of the file, and those written in place.</summary>
    private static IEnumerable<string> SubDepictionsOf(string text, string block)
    {
        foreach (Match name in SubDepictionName().Matches(block))
        {
            Match declared = Regex.Match(text, @"(?m)^(?:(?:export|private)\s+)?" + Regex.Escape(name.Value) + @"\s+is\s+TSubDepiction\s*\([^()]*?\bDepiction\s*=\s*~?/?(\w+)");
            if (declared.Success) yield return declared.Groups[1].Value;
        }
        foreach (Match inPlace in SubDepictionInPlace().Matches(block)) yield return inPlace.Groups[1].Value;
    }

    [GeneratedRegex("""\bSubDepiction_\w+""")]
    private static partial Regex SubDepictionName();

    [GeneratedRegex("""\bTSubDepiction\s*\([^()]*?\bDepiction\s*=\s*~?/?(\w+)""")]
    private static partial Regex SubDepictionInPlace();

    /// <summary>A Steel Division 2 model descriptor's path ("Assets/3D/...Ase2NdfBin"); null when no unit file has it.</summary>
    private string? SteelDivisionPathOf(string descriptor) =>
        // a vehicle's descriptor usually sits in a file of its own name (Modele_Tiger_E in Tiger_E.ndf)
        SteelDivisionFound(() => SteelDivisionResolved(descriptor), descriptor.StartsWith("Modele_", StringComparison.Ordinal) ? descriptor["Modele_".Length..] : descriptor);

    /// <summary>The path a constant holds (ModelFile_MotRifles_BUL); the soldiers' are together in one file. Null when no unit file has it.</summary>
    private string? SteelDivisionConstant(string name) =>
        SteelDivisionFound(() => steelDivisionPaths.TryGetValue(name, out string? path) ? ModdingAssets.Normalised(path) : null, "Gfx_infanterie");

    /// <summary>What is looked for, reading the unit files one after the other, the one of a name first, until one gives it.</summary>
    private string? SteelDivisionFound(Func<string?> lookUp, string firstFile)
    {
        if (lookUp() is string known) return known;
        foreach (string path in steelDivisionUnitFiles!.Where(path => path.EndsWith("/" + firstFile + ".ndf", StringComparison.OrdinalIgnoreCase)).Concat(steelDivisionUnitFiles!))
        {
            if (!filesRead.Add(path)) continue;
            if (files.ReadPath(path) is not string text) continue;
            foreach (Match file in SteelDivisionFileLine().Matches(text)) steelDivisionFiles.TryAdd(file.Groups[1].Value, file.Groups[2].Value);
            foreach (Match constant in SteelDivisionPathConstant().Matches(text)) steelDivisionPaths.TryAdd(constant.Groups[1].Value, constant.Groups[2].Value);
            if (lookUp() is string found) return found;
        }
        return null;
    }

    /// <summary>A Steel Division 2 descriptor's path once its FileName, and the constant it names if it names one, have been read; null before.</summary>
    private string? SteelDivisionResolved(string descriptor)
    {
        if (!steelDivisionFiles.TryGetValue(descriptor, out string? file)) return null;
        if (file.StartsWith("GameData:", StringComparison.OrdinalIgnoreCase)) return ModdingAssets.Normalised(file);
        return steelDivisionPaths.TryGetValue(file, out string? path) ? ModdingAssets.Normalised(path) : null;
    }

    /// <summary>
    /// A Steel Division 2 depiction's close model: DepictionDescriptor_LOD_High( MeshDescriptor = Modele_... ) (group 1),
    /// or a template's, with the model's path (group 2) or the constant that holds it (group 3):
    /// LOD_InfantryHigh( MeshDescriptor = TemplateMeshDescriptor_X( ModelFile = ModelFile_X ) ).
    /// </summary>
    [GeneratedRegex("""DepictionDescriptor_LOD_(?:Infantry)?High\s*\(\s*MeshDescriptor\s*=\s*~?/?([A-Za-z0-9_]+)(?:\s*\(\s*ModelFile\s*=\s*(?:["']([^"']+)["']|~?/?([A-Za-z0-9_]+)))?""")]
    private static partial Regex SteelDivisionHigh();

    /// <summary>Any model a Steel Division 2 depiction names, for one with no LOD_High.</summary>
    [GeneratedRegex("""MeshDescriptor\s*=\s*~?/?([A-Za-z0-9_]+)(?:\s*\(\s*ModelFile\s*=\s*(?:["']([^"']+)["']|~?/?([A-Za-z0-9_]+)))?""")]
    private static partial Regex SteelDivisionAnyMesh();

    /// <summary>A Steel Division 2 model descriptor (a TResource… such as TResourceMultiMaterialMeshWithLod): its name, then its FileName, a path in quotes or a constant's name.</summary>
    [GeneratedRegex("""(?:export\s+)?([A-Za-z0-9_]+)\s+is\s+TResource\w*\s*\((?:[^()]|\([^()]*\))*?\bFileName\s*=\s*["']?([^"'\s)]+)""")]
    private static partial Regex SteelDivisionFileLine();

    /// <summary>A Steel Division 2 constant holding a model's path: its name, then the path from "GameData:" on.</summary>
    [GeneratedRegex("""(?m)^\s*(?:export\s+)?([A-Za-z0-9_]+)\s+is\s+["'](GameData:[^"']+\.Ase2NdfBin)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex SteelDivisionPathConstant();

    /// <summary>The model a vehicle's or aircraft's depiction draws up close (its LOD_High, else its first); null when it has none.</summary>
    private string? AlternativesMesh(string key)
    {
        string? text = files.Read("Generated/Gameplay/Gfx/Depictions/DepictionAlternatives.ndf");
        if (text is null) return null;
        Match declaration = Regex.Match(text, @"(?m)^(?:export\s+)?Alternatives_" + Regex.Escape(key) + @"\s+is\b");
        if (!declaration.Success) return null;
        Match next = NextDeclaration().Match(text, declaration.Index + declaration.Length);
        string block = text[declaration.Index..(next.Success ? next.Index : text.Length)];
        Match close = AlternativeMesh().Matches(block).FirstOrDefault(match => match.Groups[1].Value.Contains("High", StringComparison.Ordinal))
            ?? AlternativeMesh().Match(block);
        return close.Success ? close.Groups[2].Value : null;
    }

    /// <summary>A missile's model, by its descriptor in MissileDescriptors.ndf (such as "Descriptor_Missile_ATGM_BGM71_TOW"); null when none is found.</summary>
    public ModelFile? MissileModel(string missile)
    {
        string? text = files.Read("Generated/Gameplay/Gfx/MissileDescriptors.ndf");
        if (text is null) return null;
        Match declaration = Regex.Match(text, @"(?m)^(?:export\s+)?" + Regex.Escape(missile) + @"\s+is\b");
        if (!declaration.Success) return null;
        // the first model it names after its own name, before the next declaration
        Match next = NextDeclaration().Match(text, declaration.Index + declaration.Length);
        int end = next.Success ? next.Index : text.Length;
        Match mesh = ReferenceMesh().Match(text[declaration.Index..end]);
        return mesh.Success ? MeshPathOf(mesh.Groups[1].Value) : null;
    }

    /// <summary>
    /// The model of a weapon that is not a missile but has one of its own, by its ammunition's descriptor: a weapon held
    /// by soldiers, or a bomb or rocket pod an aircraft carries. The first unit whose weapons use the ammunition gives it:
    /// for soldiers, the weapon's HandheldEquipmentKey ("WeaponAlternative_N") in the squad's AllWeaponAlternatives_ list in
    /// DepictionInfantry.ndf; for an aircraft, its turret's number (N of Tag "tourelleN") as WeaponIndex in the aircraft's
    /// SubGenerators_Showroom_ in MissileCarriageDepiction.ndf, or for rockets in pods the pod its pylon set gives (see
    /// <see cref="ReadPods"/>). Null when no unit carries a model of it (guns, shells).
    /// </summary>
    public ModelFile? CarriedModel(string ammunition)
    {
        carried ??= ReadCarried();
        foreach ((string unit, string? key, int? number) in carried.Mounts.GetValueOrDefault(ammunition) ?? [])
        {
            if (key is not null && carried.Held.TryGetValue((unit, key), out string? held) && MeshPathOf(held) is ModelFile weapon) return weapon;
            if (number is int n && carried.OnPylons.TryGetValue((unit, n), out string? hung) && MeshPathOf(hung) is ModelFile ordnance) return ordnance;
            if (number is int p && carried.Pods.TryGetValue((unit, p), out string? pod) && MeshPathOf(pod) is ModelFile rockets) return rockets;
        }
        return null;
    }

    /// <summary>What <see cref="CarriedModel"/> reads, once: every unit's weapons, the squads' held weapons and the aircraft's carried ones.</summary>
    private sealed record CarriedModels(
        Dictionary<string, List<(string Unit, string? Key, int? Number)>> Mounts,
        Dictionary<(string Unit, string Key), string> Held,
        Dictionary<(string Unit, int Number), string> OnPylons,
        Dictionary<(string Unit, int Number), string> Pods);

    private CarriedModels? carried;

    private CarriedModels ReadCarried()
    {
        var mounts = new Dictionary<string, List<(string Unit, string? Key, int? Number)>>(StringComparer.Ordinal);
        if (files.Read("Generated/Gameplay/Gfx/WeaponDescriptor.ndf") is string weapons)
        {
            MatchCollection managers = WeaponManager().Matches(weapons);
            for (int i = 0; i < managers.Count; i++)
            {
                string unit = managers[i].Groups[1].Value;
                int end = i + 1 < managers.Count ? managers[i + 1].Index : weapons.Length;
                // each turret's values run to the next turret's start; its Tag ("tourelle2") is the number the carriage
                // lists give its weapons (WeaponIndex), as two guns on one turret share it
                string[] turrets = weapons[managers[i].Index..end].Split("TTurret");
                foreach (string turret in turrets.Skip(1))
                {
                    Match tag = TurretTag().Match(turret);
                    int? number = tag.Success ? int.Parse(tag.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
                    // each mounted weapon's values run to the next one's start
                    foreach (string part in turret.Split("TMountedWeaponDescriptor").Skip(1))
                    {
                        Match ammo = MountAmmunition().Match(part);
                        if (!ammo.Success) continue;
                        Match key = HandheldKey().Match(part);
                        if (!mounts.TryGetValue(ammo.Groups[1].Value, out var list)) mounts[ammo.Groups[1].Value] = list = [];
                        list.Add((unit, key.Success ? key.Groups[1].Value : null, number));
                    }
                }
            }
        }
        var held = new Dictionary<(string Unit, string Key), string>();
        if (files.Read("Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf") is string infantry)
            foreach (Match list in WeaponAlternatives().Matches(infantry))
            {
                // the list ends at the first "]" alone on its line, after the selectors' own brackets
                Match close = ListEnd().Match(infantry, list.Index);
                string block = infantry[list.Index..(close.Success ? close.Index : infantry.Length)];
                foreach (Match weapon in HeldWeapon().Matches(block)) held.TryAdd((list.Groups[1].Value, weapon.Groups[1].Value), weapon.Groups[2].Value);
            }
        var onPylons = new Dictionary<(string Unit, int Number), string>();
        if (files.Read("Generated/Gameplay/Gfx/MissileCarriageDepiction.ndf") is string carriages)
        {
            MatchCollection showrooms = ShowroomCarriage().Matches(carriages);
            for (int i = 0; i < showrooms.Count; i++)
            {
                // up to the next declaration: the next aircraft's in-game list comes before its showroom list
                Match next = NextDeclaration().Match(carriages, showrooms[i].Index + showrooms[i].Length);
                int end = next.Success ? next.Index : carriages.Length;
                foreach (Match hung in CarriedOrdnance().Matches(carriages[showrooms[i].Index..end]))
                    onPylons.TryAdd((showrooms[i].Groups[1].Value, int.Parse(hung.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)), hung.Groups[1].Value);
            }
        }
        return new CarriedModels(mounts, held, onPylons, ReadPods());
    }

    /// <summary>
    /// The rocket pods units carry, by unit and weapon number: MissileCarriage.ndf gives a weapon carried in pods
    /// (MountingType=eMountingPod) with its rocket count and the unit's pylon set; Pylons.ndf gives the set's pod models,
    /// each named by how many rockets it holds (PodModelPylon4, 7, 19). A weapon's pod is the largest of them whose size
    /// divides its rocket count (14 rockets are two pods of 7; 28, four of 7; 38, two of 19).
    /// </summary>
    private Dictionary<(string Unit, int Number), string> ReadPods()
    {
        var pods = new Dictionary<(string Unit, int Number), string>();
        if (files.Read("Gameplay/Gfx/Units/Pylons.ndf") is not string pylons || files.Read("Generated/Gameplay/Gfx/MissileCarriage.ndf") is not string carriages) return pods;
        // each pylon set's models, and each multi-set's pod set
        var models = new Dictionary<string, List<(int Size, string Model)>>(StringComparer.Ordinal);
        var podSets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match set in PylonSetDeclaration().Matches(pylons))
        {
            Match next = NextDeclaration().Match(pylons, set.Index + set.Length);
            string block = pylons[set.Index..(next.Success ? next.Index : pylons.Length)];
            if (set.Groups[2].Value == "TMultiPylonSet")
            {
                if (PodPylonSet().Match(block) is { Success: true } pod) podSets[set.Groups[1].Value] = pod.Groups[1].Value;
                continue;
            }
            models[set.Groups[1].Value] = [.. PylonModel().Matches(block)
                .Select(model => (Size: int.TryParse(TrailingDigits().Match(model.Groups[1].Value).Value, out int size) ? size : 0, Model: model.Groups[1].Value))
                .Where(model => model.Size > 0)];
        }
        foreach (Match carriage in CarriageDeclaration().Matches(carriages))
        {
            Match next = NextDeclaration().Match(carriages, carriage.Index + carriage.Length);
            string block = carriages[carriage.Index..(next.Success ? next.Index : carriages.Length)];
            if (CarriagePylonSet().Match(block) is not { Success: true } setName || !podSets.TryGetValue(setName.Groups[1].Value, out string? podSet)
                || !models.TryGetValue(podSet, out var sizes) || sizes.Count == 0) continue;
            foreach (Match info in PodWeapon().Matches(block))
            {
                int count = int.Parse(info.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                int number = int.Parse(info.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (sizes.Where(size => count % size.Size == 0).OrderByDescending(size => size.Size).FirstOrDefault() is { Model: string model })
                    pods.TryAdd((carriage.Groups[1].Value, number), model);
            }
        }
        return pods;
    }

    /// <summary>A pylon set in Pylons.ndf: its name (group 1) and its kind (group 2: TPylonSet or TMultiPylonSet).</summary>
    [GeneratedRegex("""(?m)^(?:export\s+)?(\w+)\s+is\s+(TPylonSet|TMultiPylonSet)\b""")]
    private static partial Regex PylonSetDeclaration();

    /// <summary>A multi-set's pod set: PodPylonSet = &lt;set&gt; (group 1).</summary>
    [GeneratedRegex("""\bPodPylonSet\s*=\s*~?/?(\w+)""")]
    private static partial Regex PodPylonSet();

    /// <summary>A pylon model: ModelResource = $/GFX/DepictionResources/&lt;model&gt; (group 1).</summary>
    [GeneratedRegex("""\bModelResource\s*=\s*\$/GFX/DepictionResources/(\w+)""")]
    private static partial Regex PylonModel();

    /// <summary>The digits a pod model's name ends with: how many rockets it holds.</summary>
    [GeneratedRegex("""\d+$""")]
    private static partial Regex TrailingDigits();

    /// <summary>A unit's carriage in MissileCarriage.ndf: MissileCarriage_&lt;unit&gt; is TMissileCarriageConnoisseur (group 1, the unit).</summary>
    [GeneratedRegex("""(?m)^(?:export\s+)?MissileCarriage_(\w+?)\s+is\s+TMissileCarriageConnoisseur\b""")]
    private static partial Regex CarriageDeclaration();

    /// <summary>A carriage's pylon set: PylonSet = ~/&lt;set&gt; (group 1).</summary>
    [GeneratedRegex("""\bPylonSet\s*=\s*~?/?(\w+)""")]
    private static partial Regex CarriagePylonSet();

    /// <summary>A weapon carried in pods: its MissileCount (group 1) and WeaponIndex (group 2), with MountingType=eMountingPod.</summary>
    [GeneratedRegex("""TMissileCarriageWeaponInfo\(\s*MissileCount\s*=\s*(\d+)[^)]*?MountingType\s*=\s*eMountingPod[^)]*?WeaponIndex\s*=\s*(\d+)""")]
    private static partial Regex PodWeapon();

    /// <summary>A unit's weapons: WeaponDescriptor_&lt;unit&gt; is TWeaponManagerModuleDescriptor (group 1, the unit).</summary>
    [GeneratedRegex("""(?m)^(?:export\s+)?WeaponDescriptor_(\w+)\s+is\s+TWeaponManagerModuleDescriptor\b""")]
    private static partial Regex WeaponManager();

    /// <summary>A mounted weapon's ammunition: $/GFX/Weapon/&lt;descriptor&gt; (group 1).</summary>
    [GeneratedRegex("""\bAmmunition\s*=\s*\$/GFX/Weapon/(\w+)""")]
    private static partial Regex MountAmmunition();

    /// <summary>A soldier's weapon slot: HandheldEquipmentKey = "WeaponAlternative_N" (group 1).</summary>
    [GeneratedRegex("""\bHandheldEquipmentKey\s*=\s*["']([^"']+)["']""")]
    private static partial Regex HandheldKey();

    /// <summary>A turret's number: the N of its Tag = "tourelleN" (group 1).</summary>
    [GeneratedRegex("""\bTag\s*=\s*["']tourelle(\d+)["']""")]
    private static partial Regex TurretTag();

    /// <summary>A squad's held weapons: AllWeaponAlternatives_&lt;unit&gt; is [ (group 1, the unit).</summary>
    [GeneratedRegex("""(?m)^(?:export\s+)?AllWeaponAlternatives_(\w+)\s+is\s*\[""")]
    private static partial Regex WeaponAlternatives();

    /// <summary>A held weapon: SelectorId = ['WeaponAlternative_N'] (group 1) MeshDescriptor = $/GFX/DepictionResources/&lt;model&gt; (group 2).</summary>
    [GeneratedRegex("""SelectorId\s*=\s*\[\s*['"]([^'"]+)['"]\s*\]\s*MeshDescriptor\s*=\s*\$/GFX/DepictionResources/(\w+)""")]
    private static partial Regex HeldWeapon();

    /// <summary>An aircraft's or vehicle's carried ordnance as its showroom shows it: SubGenerators_Showroom_&lt;unit&gt; is (group 1).</summary>
    [GeneratedRegex("""(?m)^(?:export\s+)?SubGenerators_Showroom_(\w+)\s+is\b""")]
    private static partial Regex ShowroomCarriage();

    /// <summary>One carried kind: its ProjectileModelResource (group 1), then its WeaponIndex (group 2).</summary>
    [GeneratedRegex("""ProjectileModelResource\s*=\s*\$/GFX/DepictionResources/(\w+)(?:(?!ProjectileModelResource)[\s\S])*?WeaponIndex\s*=\s*(\d+)""")]
    private static partial Regex CarriedOrdnance();

    /// <summary>
    /// The models of a squad's soldiers: TacticDepiction_&lt;squad&gt;_Alternatives in DepictionInfantry.ndf lists one per
    /// soldier with the selector LOD_High ('01', '02'…), then a lighter one for far away.
    /// </summary>
    private List<string> SoldierDescriptors(string squad)
    {
        // Tuned for speed: the file is read once, not for each squad (the Change 3D Model window looks at every squad's soldiers)
        if (!infantryRead)
        {
            infantryText = files.Read("Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf");
            infantryRead = true;
        }
        string? text = infantryText;
        if (text is null) return [];
        int start = text.IndexOf("TacticDepiction_" + squad + "_Alternatives is", StringComparison.Ordinal);
        if (start < 0) return CatalogMeshes(text, squad);
        // the selectors' own brackets close before the list's, so the list ends at the first "]" alone on its line
        Match close = ListEnd().Match(text, start);
        string list = text[start..(close.Success ? close.Index : text.Length)];
        return [.. SoldierLine().Matches(list).Select(match => match.Groups[1].Value)];
    }

    /// <summary>
    /// A squad's soldier models as its list has them, in order (one may come twice), its far-away model (LOD_Low) and
    /// how many soldiers from the first keep a model of their own (its selector's UniqueCount); null when the squad has
    /// no list of its own (one given another squad's soldiers has only its catalog entry).
    /// </summary>
    public SquadModelList? SquadModels(string squad)
    {
        SoldierDescriptors(squad);
        string? text = infantryText;
        if (text is null) return null;
        int start = text.IndexOf("TacticDepiction_" + squad + "_Alternatives is", StringComparison.Ordinal);
        if (start < 0) return null;
        Match close = ListEnd().Match(text, start);
        string list = text[start..(close.Success ? close.Index : text.Length)];
        List<string> high = [.. SoldierLine().Matches(list).Select(match => match.Groups[1].Value)];
        string? low = LowLine().Match(list) is { Success: true } far ? far.Groups[1].Value : null;
        int unique = 0;
        if (Regex.Match(text, @"\bTacticDepiction_" + Regex.Escape(squad) + @"_Soldier is[^(]*\(\s*Selector\s*=\s*(\w+)") is { Success: true } selector
            && Regex.Match(text, @"\b" + Regex.Escape(selector.Groups[1].Value) + @"\s+is\s+TemplateInfantrySelectorTactic\s*\([^)]*UniqueCount\s*=\s*(\d+)") is { Success: true } count)
            unique = int.Parse(count.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        return new SquadModelList(high, low, unique);
    }

    [GeneratedRegex("""SelectorId\s*=\s*\[\s*LOD_Low\s*\]\s*MeshDescriptor\s*=\s*\$/GFX/DepictionResources/([A-Za-z0-9_]+)""")]
    private static partial Regex LowLine();

    /// <summary>
    /// A squad's soldiers as its entry in the infantry catalog names them (TTransportedInfantryEntry, Identifier =
    /// "squad", Meshes = [...]): what a squad with no soldier list of its own shows, such as one given another squad's
    /// model in the Armory.
    /// </summary>
    private static List<string> CatalogMeshes(string text, string squad)
    {
        int at = text.IndexOf("Identifier = \"" + squad + "\"", StringComparison.Ordinal);
        if (at < 0) return [];
        int meshes = text.IndexOf("Meshes", at, StringComparison.Ordinal);
        int entryEnd = text.IndexOf("UnitMimetic", at, StringComparison.Ordinal);
        if (meshes < 0 || entryEnd >= 0 && meshes > entryEnd) return [];
        int close = text.IndexOf(']', meshes);
        if (close < 0) return [];
        return [.. CatalogMesh().Matches(text, meshes).TakeWhile(match => match.Index < close).Select(match => match.Groups[1].Value)];
    }

    [GeneratedRegex("""\$/GFX/DepictionResources/([A-Za-z0-9_]+)""")]
    private static partial Regex CatalogMesh();

    /// <summary>A model descriptor's model ("Assets/3D/....fbx"), such as a pylon's or a launcher's; null when no DepictionResources file has it.</summary>
    public ModelFile? MeshPath(string descriptor) =>
        // a Steel Division 2 soldier's weapon is given by its model's path (see SteelDivisionSquad)
        descriptor.EndsWith(".Ase2NdfBin", StringComparison.OrdinalIgnoreCase) ? new ModelFile(descriptor) : MeshPathOf(descriptor);

    /// <summary>A model descriptor's model ("Assets/3D/....fbx"); null when no DepictionResources file has it.</summary>
    private ModelFile? MeshPathOf(string descriptor)
    {
        if (Resolved(descriptor) is ModelFile known) return known;
        // a mod's new units often name their models in files of their own, which the game does not have
        resourceFiles ??= [.. files.PathsWithModWhere(path => path.Contains(ResourcesFolder, StringComparison.OrdinalIgnoreCase) && path.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase))];
        // a vehicle's descriptor usually sits in a file of its own name; the shared files hold soldiers, weapons and missiles
        // (WARNO v217301 moved most infantry weapons to Gfx_infantry_weapons.ndf)
        string ownFile = "/" + (descriptor.StartsWith("Modele_", StringComparison.Ordinal) ? descriptor["Modele_".Length..] : descriptor) + ".ndf";
        IEnumerable<string> likely = resourceFiles.Where(path => path.EndsWith(ownFile, StringComparison.OrdinalIgnoreCase))
            .Concat(resourceFiles.Where(path => path.EndsWith("/Gfx_infanterie.ndf", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/Gfx_infantry_weapons.ndf", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/AllMissileResources.ndf", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/SharedResources.ndf", StringComparison.OrdinalIgnoreCase)));
        foreach (string path in likely.Concat(resourceFiles))
        {
            if (!filesRead.Add(path)) continue;
            if (files.ReadPath(path) is not string text) continue;
            foreach (Match mesh in MeshLine().Matches(text))
            {
                string value = mesh.Groups[2].Success ? mesh.Groups[2].Value : mesh.Groups[3].Value;
                if (!meshes.TryAdd(mesh.Groups[1].Value, (value, mesh.Groups[4].Value))) continue;
                // its Textures, before or after its Mesh among its values, up to the next declaration
                Match next = NextDeclaration().Match(text, mesh.Index + mesh.Length);
                Match textures = TexturesLine().Match(text, mesh.Index, (next.Success ? next.Index : text.Length) - mesh.Index);
                if (textures.Success) textureFolders[mesh.Groups[1].Value] = textures.Groups[1].Value.TrimEnd('/');
            }
            foreach (Match constant in PathConstant().Matches(text)) pathConstants.TryAdd(constant.Groups[1].Value, constant.Groups[2].Value);
            if (Resolved(descriptor) is ModelFile found) return found;
        }
        return null;
    }

    /// <summary>A descriptor's model once its Mesh, and the constant it names if it names one, have been read; null before.</summary>
    private ModelFile? Resolved(string descriptor)
    {
        if (!meshes.TryGetValue(descriptor, out var mesh)) return null;
        string? path = mesh.Value.StartsWith("GameData:/", StringComparison.OrdinalIgnoreCase) ? mesh.Value["GameData:/".Length..] : pathConstants.GetValueOrDefault(mesh.Value);
        return path is null ? null : new ModelFile(path + mesh.Added, textureFolders.GetValueOrDefault(descriptor));
    }

    /// <summary>
    /// A TResourceMesh: its name (Modele_... in the game, anything in a mod), then its Mesh wherever it comes among its
    /// values: a path in quotes (group 2) or a constant's name, with or without "~/" before it (group 3), then any text
    /// in quotes added to it with "+" (group 4).
    /// </summary>
    [GeneratedRegex("""(?:export\s+)?([A-Za-z0-9_]+)\s+is\s+TResourceMesh\s*\((?:[^()]|\([^()]*\))*?\bMesh\s*=\s*(?:["']([^"']+)["']|(?:~/)?([^"'\s)+]+))(?:\s*\+\s*["']([^"']*)["'])?""")]
    private static partial Regex MeshLine();

    /// <summary>A TResourceMesh's Textures: the folder after "GameData:/" (group 1).</summary>
    [GeneratedRegex("""\bTextures\s*=\s*["']GameData:/([^"']+)["']""")]
    private static partial Regex TexturesLine();

    /// <summary>A depiction's visual: its selector (DepictionVisual_LOD_High...), then the model descriptor it draws.</summary>
    [GeneratedRegex("""(\w*)\s*\(\s*(?:SelectorId\s*=\s*\[[^\]]*\]\s*)?MeshDescriptor\s*=\s*\$/GFX/DepictionResources/([A-Za-z0-9_]+)""")]
    private static partial Regex AlternativeMesh();

    /// <summary>
    /// A constant holding a path: its name, then the path after "GameData:/" (which stays in group 2's text). It need
    /// not start a line: some files put one straight after the declaration before it, as in
    /// "...TResourceMesh (Mesh=DCA_ZUR_23_2S_JOD_POL_LOW)DCA_ZUR_23_2S_JOD_POL is 'GameData:/...'".
    /// </summary>
    [GeneratedRegex("""(?<![A-Za-z0-9_])(?:export\s+)?([A-Za-z0-9_]+)\s+is\s+["']GameData:/([^"']+)["']""")]
    private static partial Regex PathConstant();

    [GeneratedRegex("""SelectorId\s*=\s*\[\s*LOD_High\s*,[^\]]*\]\s*MeshDescriptor\s*=\s*\$/GFX/DepictionResources/([A-Za-z0-9_]+)""")]
    private static partial Regex SoldierLine();

    [GeneratedRegex("""(?m)^\s*\]\s*$""")]
    private static partial Regex ListEnd();

    [GeneratedRegex("""ReferenceMesh\s*=\s*\$/GFX/DepictionResources/([A-Za-z0-9_]+)""")]
    private static partial Regex ReferenceMesh();

    [GeneratedRegex("""(?m)^(?:(?:export|private)\s+)?[A-Za-z0-9_]+\s+is\b""")]
    private static partial Regex NextDeclaration();
}
