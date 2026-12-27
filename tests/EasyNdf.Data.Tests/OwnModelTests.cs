using System.Numerics;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Models;
using EasyNdf.Data.Models.Fbx;
using EasyNdf.Data.Units;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A unit's own 3D model: the .fbx read and written back, its parts matched to the copied unit's, the copy the mod
/// carries (renamed, given a firing point, scaled, split into triangles), and the rules that give the unit its own look.
/// </summary>
public class OwnModelTests
{
    // ---- a small .fbx, as Blender writes one: a hull with a turret, a gun and a quad face ----

    private static FbxNode P(string name, params object[] values) => new("P", [name, "", "", "", .. values], []);

    private static FbxNode Model(long id, string name, string kind, Vector3 at) => new("Model", [id, name + "\0\u0001Model", kind], [
        new FbxNode("Version", 232),
        new FbxNode("Properties70", [], [P("Lcl Translation", (double)at.X, (double)at.Y, (double)at.Z)]),
    ]);

    /// <summary>A box of quads (six faces of four corners) along x from <paramref name="low"/> to <paramref name="high"/>.</summary>
    private static FbxNode Box(long id, string name, Vector3 low, Vector3 high)
    {
        double[] points = [low.X, low.Y, low.Z, high.X, low.Y, low.Z, high.X, high.Y, low.Z, low.X, high.Y, low.Z,
            low.X, low.Y, high.Z, high.X, low.Y, high.Z, high.X, high.Y, high.Z, low.X, high.Y, high.Z];
        int[] faces = [0, 3, 2, ~1, 4, 5, 6, ~7, 0, 1, 5, ~4, 1, 2, 6, ~5, 2, 3, 7, ~6, 3, 0, 4, ~7];
        return new FbxNode("Geometry", [id, name + "\0\u0001Geometry", "Mesh"], [
            new FbxNode("Vertices", points),
            new FbxNode("PolygonVertexIndex", faces),
            new FbxNode("LayerElementUV", [0], [new FbxNode("MappingInformationType", "ByPolygonVertex"), new FbxNode("ReferenceInformationType", "IndexToDirect"),
                new FbxNode("UV", new double[] { 0, 0, 1, 0, 1, 1, 0, 1 }), new FbxNode("UVIndex", Enumerable.Range(0, 24).Select(i => i % 4).ToArray())]),
        ]);
    }

    /// <summary>A tank in metres (Blender's 100 cm units): hull "Hull", turret "Turret" at 1.5 m up, gun "Gun_Barrel" 3 m long, no firing point.</summary>
    private static byte[] TankFbx(double unitCm = 100)
    {
        var file = new FbxFile { Version = 7400 };
        file.Nodes.Add(new FbxNode("GlobalSettings", [], [new FbxNode("Properties70", [], [P("UpAxis", 2), P("UnitScaleFactor", unitCm)])]));
        file.Nodes.Add(new FbxNode("Definitions", [], [new FbxNode("Count", 7), new FbxNode("ObjectType", ["Model"], [new FbxNode("Count", 3)])]));
        file.Nodes.Add(new FbxNode("Objects", [], [
            Model(10, "Hull", "Mesh", Vector3.Zero), Box(11, "Hull", new Vector3(-3, -1.5f, 0), new Vector3(3, 1.5f, 1.5f)),
            Model(20, "Turret", "Mesh", new Vector3(0, 0, 1.5f)), Box(21, "Turret", new Vector3(-1, -1, 0), new Vector3(1, 1, 0.8f)),
            Model(30, "Gun_Barrel", "Mesh", new Vector3(1, 0, 0.4f)), Box(31, "Gun_Barrel", new Vector3(0, -0.1f, -0.1f), new Vector3(3, 0.1f, 0.1f)),
            new FbxNode("Material", [40L, "Paint\0\u0001Material", ""], []),
        ]));
        file.Nodes.Add(new FbxNode("Connections", [], [
            new FbxNode("C", "OO", 10L, 0L), new FbxNode("C", "OO", 11L, 10L), new FbxNode("C", "OO", 40L, 10L),
            new FbxNode("C", "OO", 20L, 10L), new FbxNode("C", "OO", 21L, 20L), new FbxNode("C", "OO", 40L, 20L),
            new FbxNode("C", "OO", 30L, 20L), new FbxNode("C", "OO", 31L, 30L), new FbxNode("C", "OO", 40L, 30L),
        ]));
        return file.Write();
    }

    /// <summary>The copied unit's model as the game has it: a hull, turret 1, its gun mount, gun and firing point, and two wheels.</summary>
    private static ModelMesh CopiedTank()
    {
        static ModelNode Node(string name, int parent, float x, float z) => new(name, parent, Matrix4x4.CreateTranslation(x * 215, 0, z * 215));
        return new ModelMesh("Assets/3D/Units/US/Char/Tank/Tank.fbx", [], [
            Node("chassis", -1, 0, 0), Node("tourelle_01", 0, 0, 1.5f), Node("axe_canon_01", 1, 1, 1.9f), Node("canon_01", 2, 1, 1.9f),
            Node("fx_tourelle1_tir_01", 3, 4, 1.9f), Node("roue_d1", 0, 2, 0.4f), Node("roue_g1", 0, 2, 0.4f),
        ], new Vector3(-3, -1.5f, 0) * 215, new Vector3(3, 1.5f, 2) * 215);
    }

    [Fact]
    public void An_fbx_file_is_read_and_written_back_with_its_parts_and_meshes()
    {
        byte[] bytes = TankFbx();
        FbxScene scene = FbxScene.Read(bytes);
        FbxScene again = FbxScene.Read(FbxFile.Read(bytes).Write());

        Assert.Equal(["Hull", "Turret", "Gun_Barrel"], scene.Parts.Select(part => part.Name));
        Assert.Equal(scene.Parts.Select(part => part.World.Translation), again.Parts.Select(part => part.World.Translation));
        // the gun sits in the turret, so its place in the model is the turret's and its own added
        Assert.Equal(new Vector3(1, 0, 1.9f), scene.Parts[2].World.Translation, new Vector3Comparer());
        ModelMesh mesh = scene.ToMesh("x", material => new ModelMaterial(material.Name, null));
        // 7 metres long (the hull from -3 to 3, the gun reaching 4), in the game's units
        Assert.Equal(7 * 215, mesh.High.X - mesh.Low.X, 1);
        Assert.Equal(1.5f * 215, mesh.Nodes[mesh.NodeNamed("turret")].Place.Z, 1);
        // three boxes of six quads: 36 triangles
        Assert.Equal(36, mesh.TriangleCount);
    }

    [Fact]
    public void The_parts_are_matched_by_a_similar_name_and_the_checks_say_what_is_missing()
    {
        FbxScene scene = FbxScene.Read(TankFbx());
        var fit = new ModelFit(scene, CopiedTank());
        ModelMesh shown = scene.ToMesh("x", material => new ModelMaterial(material.Name, null));

        string Chosen(string name) => scene.Parts.Single(part => part.Id == fit.Chosen[fit.Expected.FindIndex(each => each.Names.Contains(name))]).Name;
        Assert.Equal("Hull", Chosen("chassis"));
        Assert.Equal("Turret", Chosen("tourelle_01"));
        Assert.Equal("Gun_Barrel", Chosen("canon_01"));
        Assert.Equal(3, fit.BySimilarName.Count);
        List<FitCheck> checks = fit.Checks(shown);
        // no firing point, with the gun's end offered; no gun mount; no wheels; faces split into triangles; the size is right
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.NoFiringPoint" && check.FixKind!.StartsWith("GunsEnd:"));
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.NoMount");
        // WARNO won't start without either, so Done asks about both; not about the wheels
        Assert.Contains("axe_canon_01", fit.MissingRequired);
        Assert.Contains(fit.MissingRequired, name => name.StartsWith("fx_tourelle1_tir", StringComparison.Ordinal));
        Assert.DoesNotContain(fit.MissingRequired, name => name.StartsWith("roue", StringComparison.Ordinal) || name == "tourelle_01");
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.Wheels");
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.Triangulated");
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.SizeOk");
        Assert.False(fit.Blocks);
    }

    [Fact]
    public void A_missing_turret_gun_mount_gun_or_turret_base_is_a_problem_as_the_game_wont_load_the_model()
    {
        ModelMesh tank = CopiedTank();
        static ModelNode Node(string name, int parent) => new(name, parent, Matrix4x4.Identity);
        var twoTurrets = tank with { Nodes = [.. tank.Nodes, Node("base_tourelle_02", 0), Node("tourelle_02", 7), Node("axe_canon_02", 8), Node("canon_02", 9)] };
        FbxScene scene = FbxScene.Read(TankFbx());
        var fit = new ModelFit(scene, twoTurrets);
        List<FitCheck> checks = fit.Checks(scene.ToMesh("x", material => new ModelMaterial(material.Name, null)));

        Assert.Contains(fit.Expected, part => part.Role == PartRole.TurretBase && part.Number == 2 && part.Names[0] == "base_tourelle_02");
        foreach (string key in new[] { "NoTurret", "NoTurretBase", "NoMount", "NoGun" })
            Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check." + key && check.Level == CheckLevel.Problem);
        // each names the part as the game wants it
        Assert.Contains(checks, check => check.Text == "Units.OwnModel.Check.NoMount" && check.Blanks.Contains(("name", "axe_canon_02")));
        // a game unit's model without the base can't be used either
        Assert.Contains(ModelFit.MissingIn(fit.Expected, ["chassis", "tourelle_01", "axe_canon_01", "canon_01", "fx_tourelle1_tir_01", "tourelle_02", "axe_canon_02", "canon_02", "roue_d1"]),
            part => part.Role == PartRole.TurretBase);
    }

    [Fact]
    public void A_model_made_in_centimetres_is_offered_a_scale_and_the_copy_is_that_size()
    {
        FbxScene scene = FbxScene.Read(TankFbx(unitCm: 1));
        var fit = new ModelFit(scene, CopiedTank());
        FitCheck tooSmall = Assert.Single(fit.Checks(scene.ToMesh("x", material => new ModelMaterial(material.Name, null))),
            check => check.Text == "Units.OwnModel.Check.TooSmall");
        Assert.Equal("Scale:100", tooSmall.FixKind);

        fit.Scale = 100;
        ModelMesh copy = FbxScene.Read(fit.MakeCopy(TankFbx(unitCm: 1))).ToMesh("x", material => new ModelMaterial(material.Name, null));
        Assert.Equal(7 * 215, copy.High.X - copy.Low.X, 1);
    }

    [Fact]
    public void The_copy_has_the_games_part_names_a_firing_point_at_the_guns_end_and_triangles_only()
    {
        byte[] original = TankFbx();
        FbxScene scene = FbxScene.Read(original);
        var fit = new ModelFit(scene, CopiedTank());
        fit.AtGunsEnd.Add(fit.Expected.FindIndex(each => each.Role == PartRole.FiringPoint));

        FbxScene copy = FbxScene.Read(fit.MakeCopy(original));

        Assert.Equal(["Chassis", "Tourelle_01", "Canon_01", "Fx_Tourelle1_Tir_01"], copy.Parts.Select(part => part.Name));
        Assert.False(copy.HasLargerFaces);
        // the point is at the end of the 3 m gun, which starts 1 m forward
        Assert.Equal(new Vector3(4, 0, 1.9f), copy.Parts.Single(part => part.Name == "Fx_Tourelle1_Tir_01").World.Translation, new Vector3Comparer());
        ModelMesh mesh = copy.ToMesh("x", material => new ModelMaterial(material.Name, null));
        Assert.Equal(36, mesh.TriangleCount);
    }

    [Fact]
    public void A_soldiers_model_cannot_be_given_to_a_vehicle()
    {
        var file = FbxFile.Read(TankFbx());
        file.Node("Objects")!.Children.Add(new FbxNode("Deformer", [50L, "Skin\0\u0001Deformer", "Skin"], []));
        foreach (FbxNode model in file.Node("Objects")!.All("Model")) model.Values[1] = "Spine" + model.Long(0) + "\0\u0001Model";
        var fit = new ModelFit(FbxScene.Read(file.Write()), CopiedTank());

        Assert.True(fit.Blocks);
        Assert.Equal("Units.OwnModel.Check.Soldier", Assert.Single(fit.Checks(FbxScene.Read(file.Write()).ToMesh("x", material => new ModelMaterial(material.Name, null)))).Text);
    }

    [Fact]
    public void A_skinned_meshs_points_follow_their_bones_so_a_soldier_moves_with_his_animation()
    {
        // a body mesh skinned to two bones: points 0-3 all to "Pelvis", points 4-7 three quarters "Spine", a quarter "Pelvis"
        var file = new FbxFile { Version = 7400 };
        file.Nodes.Add(new FbxNode("GlobalSettings", [], [new FbxNode("Properties70", [], [P("UpAxis", 2), P("UnitScaleFactor", 100.0)])]));
        file.Nodes.Add(new FbxNode("Objects", [], [
            Model(10, "Body", "Mesh", Vector3.Zero), Box(11, "Body", new Vector3(-0.2f, -0.2f, 0), new Vector3(0.2f, 0.2f, 1.8f)),
            Model(20, "Pelvis", "LimbNode", new Vector3(0, 0, 1)), Model(30, "Spine", "LimbNode", new Vector3(0, 0, 0.3f)),
            new FbxNode("Deformer", [50L, "Skin\0\u0001Deformer", "Skin"], []),
            new FbxNode("Deformer", [51L, "Pelvis\0\u0001SubDeformer", "Cluster"], [new FbxNode("Indexes", new[] { 0, 1, 2, 3, 4, 5, 6, 7 }), new FbxNode("Weights", new double[] { 1, 1, 1, 1, 0.25, 0.25, 0.25, 0.25 })]),
            new FbxNode("Deformer", [52L, "Spine\0\u0001SubDeformer", "Cluster"], [new FbxNode("Indexes", new[] { 4, 5, 6, 7 }), new FbxNode("Weights", new double[] { 0.75, 0.75, 0.75, 0.75 })]),
        ]));
        file.Nodes.Add(new FbxNode("Connections", [], [
            new FbxNode("C", "OO", 10L, 0L), new FbxNode("C", "OO", 11L, 10L), new FbxNode("C", "OO", 20L, 0L), new FbxNode("C", "OO", 30L, 20L),
            new FbxNode("C", "OO", 50L, 11L), new FbxNode("C", "OO", 51L, 50L), new FbxNode("C", "OO", 52L, 50L),
            new FbxNode("C", "OO", 20L, 51L), new FbxNode("C", "OO", 30L, 52L),
        ]));

        ModelMesh mesh = FbxScene.Read(file.Write()).ToMesh("x", material => new ModelMaterial(material.Name, null));

        int pelvis = mesh.Nodes.ToList().FindIndex(node => node.Name == "pelvis"), spine = mesh.Nodes.ToList().FindIndex(node => node.Name == "spine");
        ModelVertex[] vertices = mesh.Parts.SelectMany(part => part.Vertices).ToArray();
        float middle = (vertices.Min(vertex => vertex.Position.Z) + vertices.Max(vertex => vertex.Position.Z)) / 2;
        // the low points follow the pelvis alone, as a game mesh writes a point with one bone (weights all 0)
        Assert.Contains(vertices, vertex => vertex.Position.Z < middle && vertex.Node == pelvis && vertex.Weights == 0);
        // the high points follow the spine most, then the pelvis: 191 and 64 out of 255
        ModelVertex high = vertices.First(vertex => vertex.Position.Z > middle);
        Assert.Equal(spine, high.Node);
        Assert.Equal((uint)pelvis, high.MoreNodes & 0xFF);
        Assert.Equal(191u, high.Weights & 0xFF);
        Assert.Equal(64u, high.Weights >> 8 & 0xFF);
        Assert.DoesNotContain(vertices, vertex => vertex.Node == mesh.Nodes.ToList().FindIndex(node => node.Name == "body"));
    }

    // ---- the rules ----

    private const string Vehicles = """
        DepictionOperator_Tank_US_Weapon1 is DepictionOperator_WeaponInstantFire
        (
            FireEffectTag = "weapon_effet_tag1"
        )
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'Tank_US'
            Selector = SpecificMechanicalDepictionSelector
            Alternatives = Alternatives_Tank_US
            Operators = [ DepictionOperator_Tank_US_Weapon1 ]
            SubDepictionGenerators = [ TransportedInfantrySubGenerator(Mesh = $/GFX/DepictionResources/Modele_Tank_US) ]
        )
        """;

    private const string Alternatives = """
        Alternatives_Tank_US is
        [
            DepictionVisual_LOD_High( MeshDescriptor=$/GFX/DepictionResources/Modele_Tank_US ),
            DepictionVisual_LOD_Mid( MeshDescriptor=$/GFX/DepictionResources/Modele_Tank_US_MID ),
            DepictionVisual_LOD_Low( DisabledOperators=[ "tourelle2" ] MeshDescriptor=$/GFX/DepictionResources/Modele_Tank_US_LOW ),
        ]
        """;

    [Fact]
    public void The_copied_units_look_is_read_and_given_the_units_own_key_and_models()
    {
        (string depiction, string alternatives) = OwnModel.ReadLook(Vehicles, Alternatives, "Tank_US")!.Value;
        var own = new OwnModel
        {
            Key = "EZ_Hunter_US", Folder = "Assets/3D/Units/US/Char/EZ_Hunter_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = alternatives,
            Files = [new OwnModelFile("C:/Kept/Hunter.fbx", "Hunter.fbx", "High"), new OwnModelFile("C:/Kept/Hunter_LOW.fbx", "Hunter_LOW.fbx", "Low")],
        };

        Assert.Contains("BlackHoleKey = 'EZ_Hunter_US'", own.DepictionText());
        Assert.Contains("Alternatives = Alternatives_EZ_Hunter_US", own.DepictionText());
        Assert.Contains("Mesh = $/GFX/DepictionResources/Modele_EZ_Hunter_US)", own.DepictionText());
        string levels = own.AlternativesText();
        Assert.StartsWith("Alternatives_EZ_Hunter_US is", levels);
        // the model up close where no Mid is given; the Low given; what the level hides kept
        Assert.Contains("DepictionVisual_LOD_Mid( MeshDescriptor=$/GFX/DepictionResources/Modele_EZ_Hunter_US )", levels);
        Assert.Contains("DisabledOperators=[ \"tourelle2\" ] MeshDescriptor=$/GFX/DepictionResources/Modele_EZ_Hunter_US_LOW", levels);
        Assert.Contains("export Modele_EZ_Hunter_US_LOW is TResourceMesh", own.ResourcesText());
        Assert.Contains("'GameData:/Assets/3D/Units/US/Char/EZ_Hunter_US/Hunter.fbx'", own.ResourcesText());
        Assert.Null(OwnModel.ReadLook(Vehicles, Alternatives, "Plane_US"));
        Assert.Equal(own.ToJson().ToJsonString(), OwnModel.FromJson(own.ToJson())!.ToJson().ToJsonString());
    }

    [Fact]
    public void A_new_unit_with_its_own_model_gets_rules_that_add_its_look_and_carry_its_files()
    {
        (string depiction, string alternatives) = OwnModel.ReadLook(Vehicles, Alternatives, "Tank_US")!.Value;
        var mod = new Mod { Name = "My mod" };
        mod.Units.Add(new ModUnit
        {
            Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = "Descriptor_Unit_Tank_US", Name = "HUNTER", DeckNumber = 5,
            OwnModel = new OwnModel
            {
                Key = "EZ_Hunter_US", Folder = "Assets/3D/Units/US/Char/EZ_Hunter_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = alternatives,
                Files = [new OwnModelFile("C:/Kept/Hunter.fbx", "Hunter.fbx", "High"), new OwnModelFile("C:/Kept/Hunter.png", "Hunter.png")],
            },
        });
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO" };

        JsonArray rules = UnitChangeRules.For(mod, [tank], new TextCatalog());

        JsonObject clone = rules.OfType<JsonObject>().Single(rule => (string?)rule["Kind"] == "Clone");
        string[] targets = [.. ((JsonArray)clone["Actions"]!).Select(action => (string)action!["Target"]!)];
        Assert.Contains("BlackHoleKey", targets);
        Assert.Contains("ReferenceMesh", targets);
        Assert.Contains("ShowRoomBlackHoleIdentifier", targets);
        // the file that has the game load the mod's models is no file of the game's: its rule says where the export makes it
        JsonObject pack = rules.OfType<JsonObject>().Single(DivisionExtras.DeclaresMeshPack);
        Assert.Equal("GameData/ResourcePacks/{mod}/ResourcePacks.ndf", (string?)pack[DivisionChangeRules.ArmoryKey]![DivisionExtras.PackFileKey]);
        Assert.Equal(DivisionExtras.MeshPackText, (string?)pack["Params"]!["Text"]);
        Assert.DoesNotContain(DivisionChangeRules.FilesOf(rules).SelectMany(file => DivisionChangeRules.ForFile(rules, file)), DivisionExtras.DeclaresMeshPack);
        string[] files = [.. rules.OfType<JsonObject>().Where(rule => (string?)rule["Kind"] == "Add" && rule != pack).Select(rule => (string)rule[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey]!)];
        Assert.Equal([UnitChangeRules.ModelResourcesFile, UnitChangeRules.AlternativesFile, UnitChangeRules.VehicleDepictionsFile, UnitChangeRules.GhostsFile, UnitChangeRules.ShowroomFile], files);
        JsonObject resources = rules.OfType<JsonObject>().Single(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == UnitChangeRules.ModelResourcesFile);
        Assert.Equal([("C:/Kept/Hunter.fbx", "Assets/3D/Units/US/Char/EZ_Hunter_US/Hunter.fbx"), ("C:/Kept/Hunter.png", "Assets/3D/Units/US/Char/EZ_Hunter_US/Hunter.png")],
            DivisionExtras.CarriedFiles(resources));

        // each addition is valid NDF that adds to its file
        foreach (JsonObject add in rules.OfType<JsonObject>().Where(rule => (string?)rule["Kind"] == "Add" && rule != pack))
        {
            var engine = new NdfEngine();
            engine.Load((string?)add[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey] == UnitChangeRules.VehicleDepictionsFile ? Vehicles : "Existing is 1\n");
            RunResult result = engine.Run(RuleLoading.LoadForEngine(new JsonArray(add.DeepClone())), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats, stat => Assert.Equal(0, stat.Skipped));
        }
    }

    private const string JeepAlternatives = """
        Alternatives_Jeep_SOV is
        [
            DepictionVisual_LOD_High( MeshDescriptor=$/GFX/DepictionResources/Modele_Jeep_SOV ),
            DepictionVisual_LOD_Low( MeshDescriptor=$/GFX/DepictionResources/Modele_Jeep_SOV_LOW ),
        ]
        """;

    [Fact]
    public void A_game_units_model_keeps_its_own_levels_and_the_units_own_depiction_with_no_files()
    {
        (string depiction, _) = OwnModel.ReadLook(Vehicles, Alternatives, "Tank_US")!.Value;
        var own = new OwnModel
        {
            Key = "EZ_Tank_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = JeepAlternatives.Trim(),
            ModelOf = "Descriptor_Unit_Jeep_SOV", ModelOfName = "JEEP",
        };

        // the jeep's levels, each its own model as the game has it, under the unit's key
        string levels = own.AlternativesText();
        Assert.StartsWith("Alternatives_EZ_Tank_US is", levels);
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_Jeep_SOV )", levels);
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_Jeep_SOV_LOW )", levels);
        // the tank's own turning and firing, and its squad seated in the jeep's model
        Assert.Contains("DepictionOperator_Tank_US_Weapon1", own.DepictionText());
        Assert.Contains("Mesh = $/GFX/DepictionResources/Modele_Jeep_SOV)", own.DepictionText());
        Assert.Equal("$/GFX/DepictionResources/Modele_Jeep_SOV", own.ReferenceMesh());
        Assert.Equal(own.ToJson().ToJsonString(), OwnModel.FromJson(own.ToJson())!.ToJson().ToJsonString());

        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "Descriptor_Unit_Tank_US", OwnModel = own });
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO" };
        JsonArray rules = UnitChangeRules.For(mod, [tank], new TextCatalog());
        string[] files = [.. rules.OfType<JsonObject>().Where(rule => (string?)rule["Kind"] == "Add").Select(rule => (string)rule[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.FileKey]!)];
        // no models to declare and no files to carry
        Assert.Equal([UnitChangeRules.AlternativesFile, UnitChangeRules.VehicleDepictionsFile, UnitChangeRules.GhostsFile, UnitChangeRules.ShowroomFile], files);
        Assert.Contains(rules.OfType<JsonObject>().SelectMany(rule => rule["Actions"] as JsonArray ?? []).OfType<JsonObject>(),
            action => (string?)action["Target"] == "ReferenceMesh" && ((string?)action["Value"])?.Contains("Modele_Jeep_SOV") == true);
    }

    [Fact]
    public void A_game_model_given_a_farther_level_of_the_users_own_keeps_the_games_others_and_carries_only_that_file()
    {
        (string depiction, string alternatives) = OwnModel.ReadLook(Vehicles, Alternatives, "Tank_US")!.Value;
        // the levels as the panel shows them, with the turrets the far one hides
        Assert.Equal([("High", "Modele_Tank_US", 0), ("Mid", "Modele_Tank_US_MID", 0), ("Low", "Modele_Tank_US_LOW", 1)],
            OwnModel.LevelsOf(alternatives).Select(level => (level.Level, level.Mesh, level.Hidden.Count)));
        Assert.Equal(["tourelle2"], OwnModel.LevelsOf(alternatives)[2].Hidden);
        var own = new OwnModel
        {
            Key = "EZ_Tank_US", Folder = "Assets/3D/Units/US/Char/EZ_Tank_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = alternatives,
            Files = [new OwnModelFile("C:/Kept/Tank_LOW.fbx", "Tank_LOW.fbx", "Low")],
        };
        string levels = own.AlternativesText();
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_Tank_US )", levels);
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_Tank_US_MID )", levels);
        Assert.Contains("DisabledOperators=[ \"tourelle2\" ] MeshDescriptor=$/GFX/DepictionResources/Modele_EZ_Tank_US_LOW", levels);
        Assert.Equal("$/GFX/DepictionResources/Modele_Tank_US", own.ReferenceMesh());
        Assert.DoesNotContain("export Modele_EZ_Tank_US is", own.ResourcesText());
        Assert.Contains("export Modele_EZ_Tank_US_LOW is TResourceMesh", own.ResourcesText());

        var mod = new Mod { Name = "My mod" };
        mod.UnitEdits.Add(new UnitEdit { Descriptor = "Descriptor_Unit_Tank_US", OwnModel = own });
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO" };
        JsonArray rules = UnitChangeRules.For(mod, [tank], new TextCatalog());
        JsonObject resources = rules.OfType<JsonObject>().Single(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == UnitChangeRules.ModelResourcesFile);
        Assert.Equal([("C:/Kept/Tank_LOW.fbx", "Assets/3D/Units/US/Char/EZ_Tank_US/Tank_LOW.fbx")], DivisionExtras.CarriedFiles(resources));

        // a game unit's model given one: the same, its other levels its own
        var jeep = new OwnModel
        {
            Key = "EZ_Tank_US", Folder = "Assets/3D/Units/US/Char/EZ_Tank_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = JeepAlternatives.Trim(),
            ModelOf = "Descriptor_Unit_Jeep_SOV", ModelOfName = "JEEP", Files = [new OwnModelFile("C:/Kept/Jeep_LOW.fbx", "Jeep_LOW.fbx", "Low")],
        };
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_Jeep_SOV )", jeep.AlternativesText());
        Assert.Contains("MeshDescriptor=$/GFX/DepictionResources/Modele_EZ_Tank_US_LOW )", jeep.AlternativesText());
        Assert.Equal("$/GFX/DepictionResources/Modele_Jeep_SOV", jeep.ReferenceMesh());
    }

    private const string PioneiroDepiction = """
        unnamed TacticVehicleDepictionRegistration
        (
            BlackHoleKey = 'X1_Pioneiro_BRZ'
            Alternatives = Alternatives_X1_Pioneiro_BRZ
            Operators = [ DepictionOperator_Turret_2_Aim ]

            SubDepictions = [
                ObjectSubDepiction
                (
                    Anchor = "base_tourelle_02"
                    MeshDescriptor = $/GFX/DepictionResources/Modele_X1_Pioneiro_BRZ_Tourelle_02
                ),
            ]
        )
        """;

    [Fact]
    public void A_game_units_model_brings_the_models_its_unit_hangs_on_it()
    {
        // the MB-1 Pioneiro hangs its M2HB on its turret as a model of its own
        string gun = Assert.Single(OwnModel.HungModels(PioneiroDepiction));
        Assert.Contains("base_tourelle_02", gun);
        (string depiction, _) = OwnModel.ReadLook(Vehicles, Alternatives, "Tank_US")!.Value;
        var own = new OwnModel
        {
            Key = "EZ_Tank_US", CopiedKey = "Tank_US", Depiction = depiction, Alternatives = JeepAlternatives.Trim(),
            ModelOf = "Descriptor_Unit_X1_Pioneiro_BRZ", ModelOfName = "MB-1 PIONEIRO", ModelOfParts = [gun],
        };
        // a tank that hangs nothing gets the Pioneiro's gun, in the game and in the showroom
        string text = own.DepictionText();
        Assert.Contains("Modele_X1_Pioneiro_BRZ_Tourelle_02", text);
        Assert.Contains("Modele_X1_Pioneiro_BRZ_Tourelle_02", own.ShowroomText());
        Assert.Equal(own.ToJson().ToJsonString(), OwnModel.FromJson(own.ToJson())!.ToJson().ToJsonString());
        foreach (string written in new[] { text, own.ShowroomText() })
        {
            var engine = new NdfEngine();
            engine.Load(written);
            Assert.Equal("", engine.Run(RuleLoading.LoadForEngine(new JsonArray()), new RunOptions()).ParseError);
        }
        // the Pioneiro given another unit's model drops its gun, keeping its list; given its own back, it has one gun
        string bare = OwnModel.WithHungModels(PioneiroDepiction, []);
        Assert.Empty(OwnModel.HungModels(bare));
        Assert.Contains("SubDepictions = [", bare);
        Assert.Single(OwnModel.HungModels(OwnModel.WithHungModels(PioneiroDepiction, [gun])));
        // a model of the user's own keeps the copied unit's depiction as it is
        Assert.Single(OwnModel.HungModels(new OwnModel { Key = "EZ_X", CopiedKey = "X1_Pioneiro_BRZ", Depiction = PioneiroDepiction }.DepictionText()));
    }

    [Fact]
    public void A_helicopters_rotors_are_parts_and_a_model_without_one_cannot_be_used()
    {
        static ModelNode Node(string name, int parent) => new(name, parent, Matrix4x4.Identity);
        var helicopter = new ModelMesh("Assets/3D/Units/US/Helico/H/H.fbx", [], [
            Node("chassis", -1), Node("bloc_moteur_1", 0), Node("helice_ls_1", 1), Node("bloc_moteur_2", 0), Node("helice_ls_2", 3),
            Node("as_1_1", 0), Node("as_1_2", 0), Node("tourelle_01", 0), Node("axe_canon_01", 7), Node("canon_01", 8), Node("fx_tourelle1_tir_01", 9),
        ], Vector3.Zero, Vector3.One);
        List<ExpectedPart> expected = ModelFit.ExpectedOf(helicopter);
        Assert.Contains(expected, part => part.Role == PartRole.Rotor && part.Number == 2 && part.Names.SequenceEqual(["bloc_moteur_2", "helice_ls_2"]));
        Assert.Contains(expected, part => part.Role == PartRole.Pylons && part.Names.Count == 2);
        // a model with one rotor lacks rotor 2; one with its hub but no blades lacks it too
        ExpectedPart missing = Assert.Single(ModelFit.MissingIn(expected, ["chassis", "bloc_moteur_1", "helice_ls_1", "as_1_1", "tourelle_01", "axe_canon_01", "canon_01", "fx_tourelle1_tir_01"]));
        Assert.Equal((PartRole.Rotor, 2), (missing.Role, missing.Number));
        Assert.Single(ModelFit.MissingIn(expected, ["chassis", "bloc_moteur_1", "helice_ls_1", "bloc_moteur_2", "as_1_1", "tourelle_01", "axe_canon_01", "canon_01", "fx_tourelle1_tir_01"]));
        // pylons are a group: fewer is no reason to refuse it, none is
        Assert.Empty(ModelFit.MissingIn(expected, ["chassis", "bloc_moteur_1", "helice_ls_1", "bloc_moteur_2", "helice_ls_2", "as_1_1", "tourelle_01", "axe_canon_01", "canon_01", "fx_tourelle1_tir_01"]));
        Assert.Equal(PartRole.Pylons, Assert.Single(ModelFit.MissingIn(expected, ["chassis", "bloc_moteur_1", "helice_ls_1", "bloc_moteur_2", "helice_ls_2", "tourelle_01", "axe_canon_01", "canon_01", "fx_tourelle1_tir_01"])).Role);
    }

    [Fact]
    public void A_model_with_none_of_a_vehicles_wheels_or_tracks_cannot_be_used_but_one_without_its_effect_points_can()
    {
        static ModelNode Node(string name) => new(name, name == "chassis" ? -1 : 0, Matrix4x4.Identity);
        var truck = new ModelMesh("Assets/3D/Units/US/Vehicule/M113/M113.fbx", [], [
            Node("chassis"), Node("roue_d1"), Node("roue_g1"), Node("chenille_d"), Node("chenille_g"), Node("fx_moteur_01"),
        ], Vector3.Zero, Vector3.One);
        List<ExpectedPart> expected = ModelFit.ExpectedOf(truck);
        // a mortar: a chassis and nothing else
        Assert.Equal([PartRole.Wheels, PartRole.Tracks], ModelFit.MissingIn(expected, ["chassis"]).Select(part => part.Role));
        // some of its wheels, one track and no effect points: worth knowing, no reason to refuse it
        Assert.Empty(ModelFit.MissingIn(expected, ["chassis", "roue_d1", "chenille_d"]));
    }

    [Fact]
    public void A_soldiers_weapon_points_are_parts()
    {
        var soldier = new ModelMesh("Assets/3D/Units/US/Infanterie/GI/GI.fbx", [], [
            new ModelNode("bip01", -1, Matrix4x4.Identity), new ModelNode("arme_1", 0, Matrix4x4.Identity), new ModelNode("arme_2", 0, Matrix4x4.Identity),
        ], Vector3.Zero, Vector3.One);
        Assert.Equal([(PartRole.WeaponPoint, 1), (PartRole.WeaponPoint, 2)], ModelFit.ExpectedOf(soldier).Select(part => (part.Role, part.Number)));
    }

    [Fact]
    public void The_looks_of_ground_vehicles_are_listed_by_key() =>
        Assert.Equal(["Tank_US"], OwnModel.VehicleKeys(Vehicles));

    [Fact]
    public void Exporting_model_files_declares_the_mods_mesh_pack_once()
    {
        using var temp = new TemporaryFolder();
        string gameData = Path.Combine(temp.Path, "MyMod", "GameData");
        Directory.CreateDirectory(gameData);
        DivisionExtras.DeclareMeshPack(gameData);
        string file = Path.Combine(gameData, "ResourcePacks", "MyMod", "ResourcePacks.ndf");
        Assert.Contains("PackRelativePath = \"MeshPack/MyMod/Mesh_All.spk\"", File.ReadAllText(file));
        File.WriteAllText(file, "kept");
        DivisionExtras.DeclareMeshPack(gameData);
        Assert.Equal("kept", File.ReadAllText(file));
    }

    [Fact]
    public void The_mesh_packs_rule_gives_the_declaration_its_text()
    {
        using var temp = new TemporaryFolder();
        string gameData = Path.Combine(temp.Path, "MyMod", "GameData");
        string file = Path.Combine(gameData, "ResourcePacks", "MyMod", "ResourcePacks.ndf");
        static JsonObject Rule(string text, bool locked = true, bool on = true) => new()
        {
            ["Name"] = "pack", ["Kind"] = "Add", ["Enabled"] = on, ["Params"] = new JsonObject { ["Text"] = text },
            [DivisionChangeRules.ArmoryKey] = new JsonObject { [DivisionExtras.PackFileKey] = "GameData/ResourcePacks/{mod}/ResourcePacks.ndf", [DivisionChangeRules.LockedKey] = locked },
        };

        // switched off, it is left out
        DivisionExtras.DeclareMeshPack(gameData, [Rule("first {mod}", on: false)]);
        Assert.False(File.Exists(file));
        // the mod's folder stands in its place; a file the mod has is left as it is
        DivisionExtras.DeclareMeshPack(gameData, [Rule("first {mod}")]);
        Assert.Equal("first MyMod", File.ReadAllText(file).Trim());
        DivisionExtras.DeclareMeshPack(gameData, [Rule("second {mod}")]);
        Assert.Equal("first MyMod", File.ReadAllText(file).Trim());
        // made editable, the text is the user's: written each time
        DivisionExtras.DeclareMeshPack(gameData, [Rule("third {mod}", locked: false)]);
        Assert.Equal("third MyMod", File.ReadAllText(file).Trim());
    }

    private sealed class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.001f;
        public int GetHashCode(Vector3 value) => 0;
    }

    [Fact]
    public void A_new_unit_shown_in_the_Armory_has_a_look_its_own_model_or_its_base_units()
    {
        var tank = new Unit { Descriptor = "Descriptor_Unit_Tank_US", Name = "TANK", File = UnitChangeRules.UnitsFile, Nation = "US", Side = "NATO",
            Look = new UnitLook("Modele_Tank_US", "Tank_US", "Tank_US") };
        var copy = new ModUnit { Descriptor = "Descriptor_Unit_EZ_Copy_US", MadeFrom = tank.Descriptor, Name = "COPY" };
        Assert.Equal(tank.Look, copy.Apply(tank).Look);

        var own = new ModUnit
        {
            Descriptor = "Descriptor_Unit_EZ_Hunter_US", MadeFrom = tank.Descriptor, Name = "HUNTER",
            OwnModel = new OwnModel { Key = "EZ_Hunter_US", Folder = "Assets/3D/Units/US/Char/EZ_Hunter_US", CopiedKey = "Tank_US" },
        };
        Assert.Equal(new UnitLook("Modele_EZ_Hunter_US", "EZ_Hunter_US", "EZ_Hunter_US"), own.Apply(tank).Look);
    }
}
