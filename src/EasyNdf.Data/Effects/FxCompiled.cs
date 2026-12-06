using System.Globalization;
using System.Numerics;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Effects;

/// <summary>
/// Steel Division 2's effects, which the game keeps compiled (vfx_bank.ndfbin and gamefx.ndfbin): turned back into the
/// declarations <see cref="FxPlayer"/> runs, as WARNO's scripts are read. The kinds of action, particle and calculation
/// are the same; a script's templates are filled in, and its operators and names are objects.
/// </summary>
public sealed class FxCompiled
{
    private readonly BinaryNdf file;
    private readonly string prefix;
    private readonly FxNode?[] made;
    private readonly bool[] making;
    private readonly List<FxDeclaration> declarations = [];

    private FxCompiled(BinaryNdf file, string prefix)
    {
        this.file = file;
        this.prefix = prefix;
        made = new FxNode?[file.Objects.Count];
        making = new bool[file.Objects.Count];
    }

    /// <summary>The declarations of a compiled file: each object other files can name, and the functions its calculations call.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="prefix">A name for the file, kept apart from the other's: its functions are declared under it.</param>
    public static List<FxDeclaration> Read(byte[] bytes, string prefix)
    {
        BinaryNdf file = BinaryNdf.Read(bytes);
        var reader = new FxCompiled(file, prefix);
        foreach ((int place, string path) in file.Exports)
            if (place < file.Objects.Count) reader.declarations.Add(new FxDeclaration(path[(path.LastIndexOf('/') + 1)..], reader.Made(place), null));
        return reader.declarations;
    }

    /// <summary>An object as the player reads it; a function or a table stands for its declaration's name.</summary>
    private FxNode Made(int place)
    {
        if (place < 0 || place >= made.Length) return FxNil.Value;
        if (made[place] is FxNode known) return known;
        // an object that holds itself has nothing the player could run
        if (making[place]) return FxNil.Value;
        making[place] = true;
        FxNode node = Make(file.Objects[place], place);
        making[place] = false;
        return made[place] = node;
    }

    private FxNode Value(object? value) => value switch
    {
        null => FxNil.Value,
        bool flag => Flag(flag),
        string text => new FxText(text),
        NdfReference reference => Made(reference.Object),
        NdfImport import => new FxName(import.Path),
        Vector2 pair => new FxConstant(FxValue.Of(new Vector4(pair, 0, 0), 2)),
        Vector3 vector => new FxConstant(FxValue.Of(vector)),
        Vector4 four => new FxConstant(FxValue.Of(four, 4)),
        List<object?> list => new FxList([.. list.Select(Value)]),
        Dictionary<string, object?> map => new FxCall(new FxName("MAP"), [.. map.Select(pair => new FxPair(new FxText(pair.Key), Value(pair.Value)))]),
        float or double or int or uint or short or ushort or byte => new FxNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        _ => FxNil.Value,
    };

    private static FxName Flag(bool flag) => new(flag ? "true" : "false");

    private static string NameOf(NdfObject thing) => thing.Get("_ShortDatabaseName", "");

    /// <summary>A path's last name: "$/System/EvaluableIntrinsics/sin" is "sin".</summary>
    private static string Last(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>An object of a type, with its properties under other names where the player knows them by those.</summary>
    private FxObject Thing(NdfObject thing, string type, params (string Own, string Known)[] renamed)
    {
        var properties = new Dictionary<string, FxNode>(StringComparer.Ordinal);
        // a spawner's values given before: those of its starting values, then of those after placing
        var given = new HashSet<string>(StringComparer.Ordinal);
        FxList Starting(object? value)
        {
            var kept = new List<FxNode>();
            foreach (FxNode initialiser in Initialisers(value))
            {
                string? field = initialiser is FxObject { Properties: var own } && own.GetValueOrDefault("Field") is FxName name ? name.Value : null;
                if (field is not null && !given.Add(field) && IsFilledIn(field, ((FxObject)initialiser).Properties.GetValueOrDefault("InitFunction"))) continue;
                kept.Add(initialiser);
            }
            return new FxList(kept);
        }
        FxList? starting = thing.Fields.ContainsKey("Initialisers") ? Starting(thing.Fields["Initialisers"]) : null;
        foreach ((string name, object? value) in thing.Fields)
        {
            if (name == "_ShortDatabaseName") continue;
            properties[renamed.FirstOrDefault(each => each.Own == name).Known ?? name] = name switch
            {
                "InputParameters" => Named(value, "DefaultValue"),
                "LocalVariables" => Named(value, "InitialValue"),
                // pairs, or a map
                "NamedParams" when value is List<object?> pairs =>
                    new FxCall(new FxName("MAP"), [.. pairs.OfType<List<object?>>().Where(pair => pair.Count == 2).Select(pair => new FxPair(Value(pair[0]), Value(pair[1])))]),
                "Initialisers" => starting!,
                "PostTransformInitialisers" => Starting(value),
                _ => Value(value),
            };
        }
        return new FxObject(type, properties, new Dictionary<string, FxNode>());
    }

    private static FxObject Thing(string type, params (string Name, FxNode Value)[] properties) =>
        new(type, properties.ToDictionary(each => each.Name, each => each.Value, StringComparer.Ordinal), new Dictionary<string, FxNode>());

    /// <summary>An action's parameters or local values: each by its name, with its default or first value.</summary>
    private FxList Named(object? value, string kept)
    {
        var items = new List<FxNode>();
        foreach (object? each in value as List<object?> ?? [])
            if (file.At(each) is NdfObject marker && NameOf(marker) is { Length: > 0 } name)
                items.Add(new FxPair(new FxName(name), marker.Fields.TryGetValue(kept, out object? first) && first is not null ? Thing("TActionAlias", (kept, Value(first))) : Thing("TActionAlias")));
        return new FxList(items);
    }

    /// <summary>
    /// Whether a particle's starting value is one the compiler filled in, as each list of them carries every common
    /// value (a size of 300, white, fully shown) whether its script gave it or not: left out when the spawner gave that
    /// value before, which it would otherwise undo (a muzzle flash's size, set again after it is placed).
    /// </summary>
    private static bool IsFilledIn(string field, FxNode? value) => (Last(field), value) switch
    {
        ("Size", FxNumber { Value: 300 }) => true,
        ("Alpha" or "ColorMultiplier", FxNumber { Value: 1 }) => true,
        ("ColorRGB" or "ColorModifier", FxConstant { Value.Vector: var colour }) => colour == Vector3.One,
        _ => false,
    };

    /// <summary>A particle's initialisers, those inside lists of them among the others.</summary>
    private IEnumerable<FxNode> Initialisers(object? value)
    {
        foreach (object? each in value as List<object?> ?? [])
        {
            if (file.At(each) is NdfObject { Class: "TParticleInitialiserList" } list)
                foreach (FxNode inside in Initialisers(list.Fields.GetValueOrDefault("Initialisers"))) yield return inside;
            else yield return Value(each);
        }
    }

    private FxNode Make(NdfObject thing, int place)
    {
        FxNode Field(string name) => Value(thing.Fields.GetValueOrDefault(name));
        switch (thing.Class)
        {
            case "TConstantFloat" or "TConstantInteger" or "TEvaluableFloatAdjustable" or "TEvaluableIntegerAdjustable":
                return thing.Fields.TryGetValue("Value", out object? number) || thing.Fields.TryGetValue("DefaultValue", out number) ? Value(number) : new FxNumber(0);
            case "TConstantBool" or "TEvaluableBooleanAdjustable":
                return Flag(thing.Get("Value", false) || thing.Get("DefaultValue", false));
            case "TConstantFloat3":
                return thing.Fields.ContainsKey("Value") ? Field("Value") : new FxConstant(FxValue.Of(Vector3.Zero));
            case "TEvaluableColorPickerAdjustable":
                return thing.Fields.GetValueOrDefault("DefaultValue") is Vector4 colour ? new FxConstant(FxValue.Of(new Vector3(colour.X, colour.Y, colour.Z))) : Field("DefaultValue");
            case "TEugBFloat" or "TEugBInteger" or "TEugBBoolean" or "TEugBPBaseClass":
                return thing.Fields.ContainsKey("Value") ? Field("Value") : new FxNumber(0);
            case "TConstant":
                return Field("Value");
            case "TParenthesis":
                return Field("Code");
            // a model a particle is drawn as
            case "TResourceMultiMaterialMesh":
                return Thing("Template_MeshResourcesForFxEditor", ("Value", Field("FileName")));
            // a name: a parameter of the action or the function around it, or a value an action works out as it starts
            case "TActionAlias" or "TAlias" or "TPinnableValue":
                return new FxName(NameOf(thing));
            case "TIntrinsicCall_1Param":
                return Operator(thing, Field("Param"));
            case "TIntrinsicCall_2Param":
                return Operator(thing, Field("Param0"), Field("Param1"));
            case "TIntrinsicCall_3Param":
                return Operator(thing, Field("Param0"), Field("Param1"), Field("Param2"));
            case "TIntrinsicCall_NParam":
                return Operator(thing, [.. (Field("Params") as FxList)?.Items ?? []]);
            case "TFunctionCall":
                return new FxCall(Field("Function") is FxName function ? function : new FxName(""), (Field("EffectiveParams") as FxList)?.Items ?? []);
            case "TFunctionDeclaration":
                return Function(thing, place);
            case "TFloatTable" or "TFloat3Table" or "TMeshTable" or "TSelect":
                return Declared(place, Thing(
                    thing.Get("IndexBetween0AndCountMinusOne", false) ? "Compiled_IndexTable" : thing.Get("Interpolate", false) ? "Compiled_SmoothTable" : "Template_FloatTable", ("Values", Field("Values"))));
            case "TParticleAccessor":
                return Thing("Template_ParticleAccessor_ForBank", ("Field", Field("Field")));
            case "TSpawnerAccessor":
                return Thing("Template_SpawnerAccessor_ForBank", ("Field", Field("Field")));
            case "TAparametricFunction":
                return Thing("Template_AparametricFunction_ForBank", ("Function", Field("Function")));
            case "TActionDependentValue":
                return Thing("TActionDependentValue", ("Name", Field("Name")));
            case "TParticleInitialiserWithEvaluable":
                return Thing(thing, "Compiled_ParticleInitialiser");
            // turns as fast as its RotationSpeed says, which the player does for every particle
            case "TParticleEvolver_HardCodedRotation":
                return new FxList([]);
            case "TParticleEvolver_SpraySpawner":
                return Thing(thing, "EvolverSpraySpawner");
            case "TParticleEvolver_TrailSpawner":
            {
                FxObject trail = Thing(thing, "TrailSpawner");
                // in the game's units, where WARNO's scripts give metres
                return trail.Get("DistanceBetweenSpawn") is FxNode apart
                    ? trail with { Properties = new Dictionary<string, FxNode>(trail.Properties, StringComparer.Ordinal) { ["DistanceBetweenSpawn"] = new FxBinary("div", apart, new FxNumber(FxEvaluator.UnitsAMetre)) } }
                    : trail;
            }
            case "TParticleRenderer_Standard": return Thing("ParticleRendererStandard");
            case "TParticleRenderer_Null": return Thing("ParticleRendererNull");
            case "TParticleRenderer_Plane": return Thing("Template_ParticleRendererPlane");
            case "TParticleRenderer_RealSticker": return Thing("ParticleRendererSticker");
            case "TParticleRenderer_Rotor": return Thing("ParticleRendererRotor");
            case "TParticleRendererTrail_NewSystem": return Thing("ParticleRendererMeshTrail");
            case "TFxElementRenderInfo":
                return RenderInfo(thing);
            case "TConstantTexture":
                return file.At(thing.Fields.GetValueOrDefault("MeshMaterial")) is NdfObject material && TextureOf(material) is string texture ? new FxText(texture) : FxNil.Value;
            case "TActionCall":
                return thing.Fields.ContainsKey("InputParameters")
                    ? Thing(thing, "ActionCallWithParameters", ("InputParameters", "Params"), ("NamedParams", "NamedParameters"))
                    : Thing(thing, "TActionCall");
            case "TSimultaneousAction" or "TSimultaneousActionForActionCallTemplate" or "TSimultaneousActionWithMultiLaunchLimit":
                return Thing(thing, thing.Fields.ContainsKey("InputParameters") ? "SimultaneousActionDeclaration" : "TSimultaneousAction", ("InputParameters", "Params"));
            // one after another, in a frame or with parameters of its own: inside an action that has them
            case "TSequentialAction" or "TCompetitionAction" or "TActionDescriptorFireAndForget" or "TRepeatSimultaneousAction" or "TRepeatSequentialAction"
                when thing.Fields.ContainsKey("InputParameters") || thing.Fields.ContainsKey("LocalVariables") || thing.Fields.ContainsKey("Mobile"):
                return Inside(Thing(thing, thing.Class));
            default:
                return Thing(thing, thing.Class);
        }
    }

    /// <summary>An action put inside one that takes its parameters, its local values and its frame.</summary>
    private static FxObject Inside(FxObject inner)
    {
        (string Own, string Known)[] taken = [("InputParameters", "Params"), ("LocalVariables", "LocalVariables"), ("Mobile", "Mobile"), ("Disabled", "Disabled")];
        Dictionary<string, FxNode> left = inner.Properties.Where(each => taken.All(one => one.Own != each.Key)).ToDictionary(each => each.Key, each => each.Value, StringComparer.Ordinal);
        var outside = new Dictionary<string, FxNode>(StringComparer.Ordinal) { ["Actions"] = new FxList([inner with { Properties = left }]) };
        foreach ((string own, string known) in taken)
            if (inner.Get(own) is FxNode kept) outside[known] = kept;
        return new FxObject(outside.ContainsKey("Params") ? "SimultaneousActionDeclaration" : "TSimultaneousAction", outside, new Dictionary<string, FxNode>());
    }

    private string DeclaredName(int place) => prefix + "#" + place.ToString(CultureInfo.InvariantCulture);

    /// <summary>Declares a function or a table under a name of its own, and gives that name.</summary>
    private FxName Declared(int place, FxObject function)
    {
        declarations.Add(new FxDeclaration(DeclaredName(place), function, null));
        return new FxName(DeclaredName(place));
    }

    private static bool IsNamedIntrinsic(NdfObject? thing) => thing?.Class is "TNamedUnaryIntrinsic" or "TNamedBinaryIntrinsic";

    private static bool IsTable(NdfObject? thing) => thing?.Class is "TFloatTable" or "TFloat3Table" or "TMeshTable" or "TSelect";

    private FxNode Function(NdfObject thing, int place)
    {
        object? intrinsic = thing.Fields.GetValueOrDefault("Intrinsic");
        NdfObject? own = file.At(intrinsic);
        // a function that picks from a table is the table
        if (IsTable(own)) return Value(intrinsic);
        // known by its name at once: its code may call it
        made[place] = new FxName(DeclaredName(place));
        var properties = new Dictionary<string, FxNode>(StringComparer.Ordinal);
        if (IsNamedIntrinsic(own)) properties["Intrinsic"] = new FxName(own!.Get("Operator", ""));
        else if (intrinsic is NdfImport import) properties["Intrinsic"] = new FxName(Last(import.Path));
        if (thing.Fields.TryGetValue("Code", out object? code)) properties["Code"] = Value(code);
        properties["Params"] = new FxList([.. thing.List("Params").Select(file.At).OfType<NdfObject>().Select(parameter => new FxPair(new FxName(NameOf(parameter)), FxNil.Value))]);
        return Declared(place, new FxObject("Template_FunctionDeclaration", properties, new Dictionary<string, FxNode>()));
    }

    /// <summary>A calculation: an operator's, or a call of a built-in function.</summary>
    private FxNode Operator(NdfObject thing, params FxNode[] given)
    {
        object? intrinsic = thing.Fields.GetValueOrDefault("Intrinsic");
        NdfObject? own = file.At(intrinsic);
        // a table picked from in place
        if (IsTable(own)) return new FxCall(Value(intrinsic), given);
        string name = intrinsic is NdfImport import ? Last(import.Path) : IsNamedIntrinsic(own) ? own!.Get("Operator", "") : "";
        string? written = name switch
        {
            "IntrinsicOperatorAdd" => "+",
            "IntrinsicOperatorSub" => "-",
            "IntrinsicOperatorMul" => "*",
            "IntrinsicOperatorDiv" => "div",
            "IntrinsicOperatorMod" => "%",
            "IntrinsicOperatorEqual" => "==",
            "IntrinsicOperatorNotEqual" => "!=",
            "IntrinsicOperatorLesser" => "<",
            "IntrinsicOperatorGreater" => ">",
            "IntrinsicOperatorLesserEqual" => "<=",
            "IntrinsicOperatorGreaterEqual" => ">=",
            "IntrinsicOperatorAnd" => "&",
            "IntrinsicOperatorOr" => "|",
            _ => null,
        };
        if (written is not null && given.Length == 2) return new FxBinary(written, given[0], given[1]);
        if (name == "not" && given.Length == 1) return new FxUnary("not", given[0]);
        // a choice works out only the side it takes
        if (name == "ifte" && given.Length == 3) return new FxChoice(given[0], given[1], given[2]);
        if (name == "ToVector") return new FxCall(new FxName("float" + Math.Clamp(given.Length, 2, 4).ToString(CultureInfo.InvariantCulture)), given);
        return new FxCall(new FxName(name), given);
    }

    /// <summary>How a kind of particle is drawn, from its material: its texture, and whether it gives light or covers what is behind it.</summary>
    private FxObject RenderInfo(NdfObject thing)
    {
        NdfObject? material = file.At(thing.Fields.GetValueOrDefault("MeshMaterial"));
        HashSet<string> tags = [.. (material?.List("Tags") ?? []).OfType<string>()];
        var properties = new List<(string, FxNode)>();
        if (material is not null && TextureOf(material) is string texture) properties.Add(("TextureName", new FxText(texture)));
        properties.Add(("EmissiveParticle", Flag(tags.Contains("EmissiveParticle"))));
        properties.Add(("OpaqueParticle", Flag(tags.Contains("OpaqueParticle"))));
        string type = (material?.Get("MaterialType", "") ?? "") switch
        {
            "ParticleDistortion" => "Template_DistortionParticleRenderInfo",
            "ParticleSticker" or "ParticleStickerDisplacement" => "ParticleRenderInfoSticker",
            "SurfaceStandard" => "ParticleMeshRenderInfo",
            "DeferredParticle" => "DeferredParticleRenderInfo",
            _ => tags.Contains("LitParticle") ? "LitParticleRenderInfo" : "ParticleRenderInfo",
        };
        return Thing(type, [.. properties]);
    }

    private static string? TextureOf(NdfObject material) =>
        material.Fields.GetValueOrDefault("Textures") is Dictionary<string, object?> textures && textures.GetValueOrDefault("OARTexture0") is List<object?> { Count: > 0 } named ? named[0] as string : null;
}
