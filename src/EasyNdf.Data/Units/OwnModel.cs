using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Units;

/// <summary>A file of a unit's own 3D model: where the app keeps it, and its name in the mod's model folder.</summary>
/// <param name="Kept">Where the app keeps it (its picture folders), found again by name like a unit's own picture.</param>
/// <param name="Name">Its name in the mod's model folder, such as "Tank.fbx" or "Tank_NM.png": a model's pictures keep the names it gives them.</param>
/// <param name="Level">For a model file, its detail level: "High" (up close), "Mid" or "Low"; null for a picture.</param>
public sealed record OwnModelFile(string Kept, string Name, string? Level = null);

/// <summary>A detail level of a unit's look (see <see cref="OwnModel.LevelsOf"/>).</summary>
/// <param name="Level">High, Mid or Low.</param>
/// <param name="Mesh">Its model's name, such as "Modele_M1A1HA_Abrams_US_MID".</param>
/// <param name="Hidden">The turrets hidden at its distance, such as "tourelle2"; empty when none are.</param>
public sealed record LookLevel(string Level, string Mesh, IReadOnlyList<string> Hidden);

/// <summary>
/// A unit's own 3D model, chosen in the New Unit window or the Armory's Change 3D Model window: the .fbx files and
/// pictures the export copies into the mod, and what the copied unit's look was when it was chosen. The unit's look
/// is filed under a key of its own (<see cref="Key"/>), so the game draws this model for it with the copied unit's
/// turrets, guns, effects and sounds:
/// <list type="bullet">
/// <item>its models are declared in SharedResources.ndf (Modele_&lt;key&gt;, and _MID and _LOW when given);</item>
/// <item>its detail levels are a copy of the copied unit's in DepictionAlternatives.ndf, with its own models;</item>
/// <item>its depiction is a copy of the copied unit's in DepictionVehicles.ndf (what turns, fires and moves);</item>
/// <item>its placement ghost and its showroom entry follow (DepictionGhosts.ndf, DepictionVehiclesShowroom.ndf);</item>
/// <item>the unit's MimeticName, BlackHoleKey, ReferenceMesh and ShowRoomBlackHoleIdentifier name them.</item>
/// </list>
/// This is how mods with models of their own add them (World in Flames' and YSM's units). Ground vehicles only: their
/// depictions are TacticVehicleDepictionRegistration.
/// <para>
/// A game unit's model (<see cref="ModelOf"/>) needs no files: the detail levels are that unit's, as the game has
/// them, so they name its models, and the depiction is still the copied unit's own, so the unit keeps its turrets'
/// turning, its weapons' fire effects and its sounds. The model must have the parts the depiction moves and fires from.
/// </para>
/// <para>
/// A squad's or an aircraft's (<see cref="Kind"/>) can take another game unit's model of its kind too: its look is
/// copied under its key as a weapon change copies it (<see cref="WeaponLooks"/>), with the other's soldiers, or the
/// other's detail levels and model. These have no files and no copied texts here: the rules read the looks when made.
/// </para>
/// </summary>
public sealed partial class OwnModel
{
    /// <summary>The key the unit's look is filed under, such as "EZ_Abrams_Hunter_US".</summary>
    public string Key { get; set; } = "";

    /// <summary>The folder under GameData its files go into, such as "Assets/3D/Units/US/Char/EZ_Abrams_Hunter_US".</summary>
    public string Folder { get; set; } = "";

    /// <summary>Its files: the models (one for each detail level given) and their pictures.</summary>
    public List<OwnModelFile> Files { get; set; } = [];

    /// <summary>The copied unit's look's key, such as "M1A1_Abrams_US".</summary>
    public string CopiedKey { get; set; } = "";

    /// <summary>The copied unit's depiction, as DepictionVehicles.ndf had it when the model was chosen (its whole registration).</summary>
    public string Depiction { get; set; } = "";

    /// <summary>The copied unit's detail levels, as DepictionAlternatives.ndf had them (its whole Alternatives_ list).</summary>
    public string Alternatives { get; set; } = "";

    /// <summary>
    /// The descriptor of the game unit whose model this is, such as "Descriptor_Unit_LuAZ_967M_SPG9_SOV"; null for
    /// a model of the user's own (its files). Its detail levels are then that unit's (<see cref="Alternatives"/>).
    /// </summary>
    public string? ModelOf { get; set; }

    /// <summary>
    /// The models that game unit's depiction hangs on its model's nodes, each an ObjectSubDepiction as the game has it,
    /// such as the MB-1 Pioneiro's M2HB on "base_tourelle_02": part of its look, so they come with its model, in place of
    /// the copied unit's own. Empty for a model of the user's own, and for a unit that hangs none.
    /// </summary>
    public List<string> ModelOfParts { get; set; } = [];

    /// <summary>
    /// The effect points the copied unit's model has that the game won't load a model without (such as fx_eau): the
    /// export checks the model of the user's own (High) still has them. Empty for a game unit's model.
    /// </summary>
    public List<string> NeededPoints { get; set; } = [];

    /// <summary>That game unit's name, for the rules' titles, such as "LuAZ-967M SPG-9"; null for a model of the user's own.</summary>
    public string? ModelOfName { get; set; }

    /// <summary>What kind of unit takes the model: null for a ground vehicle, else <see cref="SquadKind"/>, <see cref="HelicopterKind"/> or <see cref="PlaneKind"/>.</summary>
    public string? Kind { get; set; }

    /// <summary>The kinds of unit other than ground vehicles that can take another game unit's model.</summary>
    public const string SquadKind = "Squad", HelicopterKind = "Helicopter", PlaneKind = "Plane";

    /// <summary>The look key (BlackHoleKey) of the game unit whose model this is, such as "Gunners_US"; for a squad's or aircraft's.</summary>
    public string? ModelOfKey { get; set; }

    /// <summary>That game unit's model up close, such as "$/GFX/DepictionResources/Modele_A10_Thunderbolt_II_US"; for an aircraft's.</summary>
    public string? ModelOfMesh { get; set; }

    /// <summary>
    /// A squad's own list of soldier models, chosen one by one in the Change 3D Model window (from any squad, in any
    /// order): each a model descriptor such as "Modele_AeroRifles_US_02". Soldier 1 to <see cref="SquadUnique"/> each
    /// always use the model of their own number; the others share those after them. Empty when the squad keeps its
    /// own soldiers or takes another squad's whole (<see cref="ModelOfKey"/>).
    /// </summary>
    public List<string> SquadModels { get; set; } = [];

    /// <summary>The name of the unit each of <see cref="SquadModels"/> was taken from, null for the squad's own; for the window only.</summary>
    public List<string?> SquadFrom { get; set; } = [];

    /// <summary>The squad's far-away model (its LOD_Low), such as "Modele_AeroRifles_US_LOW"; with <see cref="SquadModels"/>.</summary>
    public string? SquadLow { get; set; }

    /// <summary>The name of the unit <see cref="SquadLow"/> was taken from, null for the squad's own; for the window only.</summary>
    public string? SquadLowFrom { get; set; }

    /// <summary>How many soldiers, from the first, keep a model of their own (the game's UniqueCount); with <see cref="SquadModels"/>.</summary>
    public int SquadUnique { get; set; }

    /// <summary>Whether it is a squad's own list of soldier models (<see cref="SquadModels"/>).</summary>
    public bool IsSquadList => SquadModels.Count > 0;

    /// <summary>The model up close the unit names as its ReferenceMesh: the game unit's (<see cref="HighMesh"/>), or the one of its own files.</summary>
    public string ReferenceMesh() => ModelOfMesh ?? ((ModelOf is not null || Model("High") is null) && HighMesh() is string theirs ? theirs : "$/GFX/DepictionResources/" + Resource("High"));

    /// <summary>The model file of a detail level; null when none is given for it.</summary>
    public OwnModelFile? Model(string level) => Files.FirstOrDefault(file => file.Level == level);

    /// <summary>
    /// The key a unit's own look gets: the prefix (<see cref="ModUnit.NamePrefixSetting"/>), "_" and its descriptor
    /// without "Descriptor_Unit_" (and without its own prefix): "EZ_Abrams_Hunter_US".
    /// </summary>
    public static string KeyFor(string descriptor, string prefix = ModUnit.DefaultNamePrefix) => prefix + "_" + ModUnit.ShortName(descriptor, prefix);

    /// <summary>
    /// Gives each unit of a mod with a model of the user's own a key of its own: a unit copied from one with such a model has
    /// the model with it, under the same key, and mod generation stops on a model declared twice.
    /// </summary>
    public static void GiveOwnKeys(Mod mod)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string descriptor, UnitValues unit) in mod.UnitEdits.Select(edit => (edit.Descriptor, (UnitValues)edit)).Concat(mod.Units.Select(added => (added.Descriptor, (UnitValues)added))))
            if (unit.OwnModel is OwnModel own && !taken.Add(own.Key)) taken.Add(unit.GiveModelOwnKey(descriptor));
    }

    /// <summary>The model resource's name for a detail level: Modele_&lt;key&gt;, Modele_&lt;key&gt;_MID, Modele_&lt;key&gt;_LOW.</summary>
    public string Resource(string level) => "Modele_" + Key + level switch { "Mid" => "_MID", "Low" => "_LOW", _ => "" };

    /// <summary>A copy that shares nothing with this one.</summary>
    public OwnModel Copy() => FromJson(ToJson())!;

    // ---- the mod file ----

    public JsonObject ToJson() => new()
    {
        ["Key"] = Key,
        ["Folder"] = Folder,
        ["Files"] = new JsonArray([.. Files.Select(file =>
        {
            var json = new JsonObject { ["Kept"] = file.Kept, ["Name"] = file.Name };
            if (file.Level is not null) json["Level"] = file.Level;
            return (JsonNode)json;
        })]),
        ["CopiedKey"] = CopiedKey,
        ["Depiction"] = Depiction,
        ["Alternatives"] = Alternatives,
        ["ModelOf"] = ModelOf,
        ["ModelOfName"] = ModelOfName,
        ["Kind"] = Kind,
        ["ModelOfKey"] = ModelOfKey,
        ["ModelOfMesh"] = ModelOfMesh,
        ["NeededPoints"] = NeededPoints.Count == 0 ? null : new JsonArray([.. NeededPoints.Select(point => (JsonNode)JsonValue.Create(point))]),
        ["ModelOfParts"] = ModelOfParts.Count == 0 ? null : new JsonArray([.. ModelOfParts.Select(part => (JsonNode)JsonValue.Create(part))]),
        ["SquadModels"] = SquadModels.Count == 0 ? null : new JsonArray([.. SquadModels.Select(model => (JsonNode)JsonValue.Create(model))]),
        ["SquadFrom"] = SquadModels.Count == 0 ? null : new JsonArray([.. SquadFrom.Select(from => (JsonNode?)(from is null ? null : JsonValue.Create(from)))]),
        ["SquadLow"] = SquadModels.Count == 0 ? null : SquadLow,
        ["SquadLowFrom"] = SquadModels.Count == 0 ? null : SquadLowFrom,
        ["SquadUnique"] = SquadModels.Count == 0 ? null : SquadUnique,
    };

    public static OwnModel? FromJson(JsonNode? node)
    {
        if (node is not JsonObject json) return null;
        return new OwnModel
        {
            Key = JsonValues.AsText(json["Key"]),
            Folder = JsonValues.AsText(json["Folder"]),
            Files = [.. (json["Files"] as JsonArray ?? []).OfType<JsonObject>()
                .Select(file => new OwnModelFile(JsonValues.AsText(file["Kept"]), JsonValues.AsText(file["Name"]), file["Level"] is null ? null : JsonValues.AsText(file["Level"])))],
            CopiedKey = JsonValues.AsText(json["CopiedKey"]),
            Depiction = JsonValues.AsText(json["Depiction"]),
            Alternatives = JsonValues.AsText(json["Alternatives"]),
            ModelOf = json["ModelOf"] is null ? null : JsonValues.AsText(json["ModelOf"]),
            ModelOfName = json["ModelOfName"] is null ? null : JsonValues.AsText(json["ModelOfName"]),
            Kind = json["Kind"] is null ? null : JsonValues.AsText(json["Kind"]),
            ModelOfKey = json["ModelOfKey"] is null ? null : JsonValues.AsText(json["ModelOfKey"]),
            ModelOfMesh = json["ModelOfMesh"] is null ? null : JsonValues.AsText(json["ModelOfMesh"]),
            ModelOfParts = [.. (json["ModelOfParts"] as JsonArray ?? []).Select(JsonValues.AsText)],
            NeededPoints = [.. (json["NeededPoints"] as JsonArray ?? []).Select(JsonValues.AsText)],
            SquadModels = [.. (json["SquadModels"] as JsonArray ?? []).Select(JsonValues.AsText)],
            SquadFrom = [.. (json["SquadFrom"] as JsonArray ?? []).Select(from => from is null ? null : JsonValues.AsText(from))],
            SquadLow = json["SquadLow"] is null ? null : JsonValues.AsText(json["SquadLow"]),
            SquadLowFrom = json["SquadLowFrom"] is null ? null : JsonValues.AsText(json["SquadLowFrom"]),
            SquadUnique = json["SquadUnique"] is JsonValue unique && unique.TryGetValue(out int count) ? count : 0,
        };
    }

    // ---- what the rules add ----

    /// <summary>The model declarations for SharedResources.ndf: each detail level's path and its TResourceMesh.</summary>
    public string ResourcesText()
    {
        var lines = new List<string>();
        foreach (string level in new[] { "High", "Mid", "Low" })
        {
            if (Model(level) is not OwnModelFile file) continue;
            string constant = "ModelFile_" + Key + level switch { "Mid" => "_MID", "Low" => "_LOW", _ => "" };
            lines.Add("export " + constant + " is 'GameData:/" + Folder.TrimEnd('/') + "/" + file.Name + "'");
            lines.Add("export " + Resource(level) + " is TResourceMesh\n(\n    Mesh = " + constant + "\n)");
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// The unit's detail levels for DepictionAlternatives.ndf: the copied unit's, renamed, each level's model its own
    /// (the model up close where no Mid or Low is given).
    /// </summary>
    public string AlternativesText()
    {
        string text = AlternativesHead().Replace(Alternatives, "Alternatives_" + Key + " is", 1);
        // a game model (a game unit's, or the unit's own with a farther level of the user's own): each level names its
        // own model as the game has it, but a level given a file
        bool gameModel = Model("High") is null;
        if (gameModel && !Files.Any(file => file.Level is not null)) return text;
        return MeshDescriptor().Replace(text, match =>
        {
            string level = match.Groups[1].Value;
            if (Model(level) is null && gameModel) return match.Value;
            string own = Model(level) is null ? Resource("High") : Resource(level);
            return match.Value[..(match.Groups[2].Index - match.Index)] + "$/GFX/DepictionResources/" + own;
        });
    }

    /// <summary>The unit's depiction for DepictionVehicles.ndf: the copied unit's, under its own key, with its own detail levels and model.</summary>
    public string DepictionText()
    {
        string text = Depiction;
        text = BlackHoleKey().Replace(text, match => match.Groups[1].Value + match.Groups[2].Value + Key + match.Groups[2].Value, 1);
        text = AlternativesValue().Replace(text, match => match.Groups[1].Value + "Alternatives_" + Key, 1);
        // a carried squad sits in the vehicle's own model
        text = text.Replace("$/GFX/DepictionResources/Modele_" + CopiedKey + ")", ReferenceMesh() + ")", StringComparison.Ordinal);
        // a game unit's model: the models its unit hangs on it, in place of those the copied unit hung on its own
        if (ModelOf is not null) text = WithHungModels(text, ModelOfParts);
        return text;
    }

    /// <summary>
    /// The models a depiction hangs alone on its model's nodes: its SubDepictions' ObjectSubDepiction items, each as
    /// written, such as ObjectSubDepiction( Anchor = "base_tourelle_02" MeshDescriptor = $/GFX/DepictionResources/... ).
    /// </summary>
    /// <param name="depiction">A depiction's whole registration.</param>
    public static List<string> HungModels(string depiction)
    {
        var found = new List<string>();
        if (SubDepictionsList().Match(depiction) is not { Success: true } list) return found;
        int end = Closing(depiction, list.Index + list.Length - 1, '[', ']');
        if (end < 0) return found;
        foreach (Match item in HungModel().Matches(depiction[..end], list.Index + list.Length))
        {
            int open = depiction.IndexOf('(', item.Index);
            int close = open < 0 ? -1 : Closing(depiction, open, '(', ')');
            if (close < 0 || close > end) break;
            found.Add(depiction[item.Index..(close + 1)]);
        }
        return found;
    }

    /// <summary>A depiction with its hung models (<see cref="HungModels"/>) replaced by the given ones; its other sub-depictions stay.</summary>
    /// <param name="depiction">A depiction's whole registration.</param>
    /// <param name="hung">The models to hang instead, each an ObjectSubDepiction as written.</param>
    public static string WithHungModels(string depiction, IReadOnlyList<string> hung)
    {
        string text = depiction;
        foreach (string own in HungModels(depiction))
        {
            int at = text.IndexOf(own, StringComparison.Ordinal);
            int after = at + own.Length;
            // the item's comma and the line it stood on go with it
            while (after < text.Length && text[after] is ' ' or '\t') after++;
            if (after < text.Length && text[after] == ',') after++;
            int start = at;
            while (start > 0 && text[start - 1] is ' ' or '\t') start--;
            if (start > 0 && text[start - 1] == '\n' && after < text.Length && text[after] is '\r' or '\n')
            {
                if (text[after] == '\r') after++;
                if (after < text.Length && text[after] == '\n') after++;
            }
            text = text[..start] + text[after..];
        }
        if (hung.Count == 0) return text;
        string items = string.Concat(hung.Select(part => "        " + part.Trim() + ",\n"));
        if (SubDepictionsList().Match(text) is { Success: true } list)
        {
            int end = Closing(text, list.Index + list.Length - 1, '[', ']');
            if (end < 0) return text;
            int line = text.LastIndexOf('\n', end) + 1;
            // before the line the list closes on, or before its bracket when it closes on a line of items
            int at = string.IsNullOrWhiteSpace(text[line..end]) ? line : end;
            return text[..at] + (at == end ? "\n" : "") + items + text[at..];
        }
        int last = text.LastIndexOf(')');
        return last < 0 ? text : text[..last].TrimEnd() + "\n\n    SubDepictions = [\n" + items + "    ]\n" + text[last..];
    }

    /// <summary>The model up close that <see cref="Alternatives"/> names, such as "$/GFX/DepictionResources/Modele_LuAZ_967M_SPG9_SOV"; null when it names none.</summary>
    public string? HighMesh() =>
        MeshDescriptor().Matches(Alternatives).FirstOrDefault(match => match.Groups[1].Value == "High")?.Groups[2].Value;

    /// <summary>
    /// The detail levels of a unit's Alternatives_ list, in order: each its level (High, Mid, Low), its model's name
    /// (such as "Modele_M1A1HA_Abrams_US_MID") and the turrets hidden at its distance (its DisabledOperators).
    /// </summary>
    /// <param name="alternatives">The list as written (see <see cref="ReadLook"/>).</param>
    public static List<LookLevel> LevelsOf(string alternatives)
    {
        var levels = new List<LookLevel>();
        foreach (Match level in LevelItem().Matches(alternatives))
        {
            string inside = level.Groups[2].Value;
            if (LevelMesh().Match(inside) is not { Success: true } mesh) continue;
            List<string> hidden = DisabledOperators().Match(inside) is { Success: true } disabled
                ? [.. Regex.Matches(disabled.Groups[1].Value, @"[""']([^""']+)[""']").Select(name => name.Groups[1].Value)] : [];
            levels.Add(new LookLevel(level.Groups[1].Value, mesh.Groups[1].Value, hidden));
        }
        return levels;
    }

    /// <summary>The unit's placement ghost, for DepictionGhosts.ndf.</summary>
    public string GhostText() =>
        "unnamed GhostVehicleDepictionRegistration\n(\n    Alternatives = Alternatives_" + Key + "\n    BlackHoleKey = \"" + Key + "\"\n    Selector = SpecificMechanicalDepictionSelector\n)";

    /// <summary>The unit's look in the showroom, for DepictionVehiclesShowroom.ndf.</summary>
    public string ShowroomText() =>
        "unnamed ShowroomVehicleDepictionRegistration\n(\n    BlackHoleKey = \"showroom_" + Key + "\"\n    Alternatives = Alternatives_" + Key
        + (ModelOf is not null && ModelOfParts.Count > 0 ? "\n    SubDepictions = [\n" + string.Concat(ModelOfParts.Select(part => "        " + part.Trim() + ",\n")) + "    ]" : "")
        + "\n)";

    // ---- reading the copied unit's look ----

    /// <summary>
    /// The copied unit's depiction (its whole TacticVehicleDepictionRegistration in DepictionVehicles.ndf) and its
    /// detail levels (its Alternatives_ list in DepictionAlternatives.ndf); null when either is not found: a unit whose
    /// look is not a ground vehicle's (an aircraft, a helicopter, infantry) cannot take a model of its own here.
    /// </summary>
    /// <param name="vehicles">DepictionVehicles.ndf's text.</param>
    /// <param name="alternatives">DepictionAlternatives.ndf's text.</param>
    /// <param name="key">The copied unit's BlackHoleKey.</param>
    public static (string Depiction, string Alternatives)? ReadLook(string vehicles, string alternatives, string key)
    {
        string? depiction = null;
        foreach (Match start in Registration().Matches(vehicles))
        {
            int open = vehicles.IndexOf('(', start.Index);
            int close = open < 0 ? -1 : Closing(vehicles, open, '(', ')');
            if (close < 0) continue;
            string block = vehicles[start.Index..(close + 1)];
            if (BlackHoleKey().Match(block) is { Success: true } found && found.Groups[3].Value == key)
            {
                depiction = block;
                break;
            }
        }
        if (depiction is null) return null;
        Match list = Regex.Match(alternatives, @"(?m)^\s*(?:export\s+)?Alternatives_" + Regex.Escape(key) + @"\s+is\s*\[");
        if (!list.Success) return null;
        int end = Closing(alternatives, list.Index + list.Length - 1, '[', ']');
        if (end < 0) return null;
        return (depiction, alternatives[list.Index..(end + 1)].Trim());
    }

    /// <summary>The look keys (BlackHoleKey) of every ground vehicle's depiction in DepictionVehicles.ndf's text.</summary>
    public static HashSet<string> VehicleKeys(string vehicles)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match start in Registration().Matches(vehicles))
        {
            int open = vehicles.IndexOf('(', start.Index);
            int close = open < 0 ? -1 : Closing(vehicles, open, '(', ')');
            if (close < 0) continue;
            if (BlackHoleKey().Match(vehicles, start.Index, close + 1 - start.Index) is { Success: true } found) keys.Add(found.Groups[3].Value);
        }
        return keys;
    }

    /// <summary>Where a bracket opened at <paramref name="open"/> closes, past strings and comments; -1 when it does not.</summary>
    private static int Closing(string text, int open, char opening, char closing)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '"' or '\'')
            {
                int end = text.IndexOf(c, i + 1);
                if (end < 0) return -1;
                i = end;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                int end = text.IndexOf('\n', i);
                if (end < 0) return -1;
                i = end;
            }
            else if (c == opening) depth++;
            else if (c == closing && --depth == 0) return i;
        }
        return -1;
    }

    [GeneratedRegex(@"(?m)^\s*unnamed\s+TacticVehicleDepictionRegistration\b")]
    private static partial Regex Registration();

    /// <summary>BlackHoleKey = 'key' or "key": what comes before the key (group 1), the quote (group 2), the key (group 3).</summary>
    [GeneratedRegex(@"\bSubDepictions\s*=\s*\[")]
    private static partial Regex SubDepictionsList();

    [GeneratedRegex(@"\bObjectSubDepiction\s*\(")]
    private static partial Regex HungModel();

    [GeneratedRegex(@"(BlackHoleKey\s*=\s*)(['""])([^'""]*)\2")]
    private static partial Regex BlackHoleKey();

    [GeneratedRegex(@"(Alternatives\s*=\s*)Alternatives_[A-Za-z0-9_]+")]
    private static partial Regex AlternativesValue();

    [GeneratedRegex(@"^\s*(?:export\s+)?Alternatives_[A-Za-z0-9_]+\s+is")]
    private static partial Regex AlternativesHead();

    /// <summary>A detail level's model: DepictionVisual_LOD_High( ... MeshDescriptor = $/GFX/DepictionResources/Modele_x: the level (group 1), the reference (group 2).</summary>
    [GeneratedRegex(@"DepictionVisual_LOD_(High|Mid|Low)\s*\(([^)]*)\)")]
    private static partial Regex LevelItem();

    [GeneratedRegex(@"MeshDescriptor\s*=\s*[$~]?/?(?:\w+/)*(\w+)")]
    private static partial Regex LevelMesh();

    [GeneratedRegex(@"DisabledOperators\s*=\s*\[([^\]]*)\]")]
    private static partial Regex DisabledOperators();

    [GeneratedRegex(@"DepictionVisual_LOD_(High|Mid|Low)\b[^)]*?MeshDescriptor\s*=\s*(\$/GFX/DepictionResources/[A-Za-z0-9_]+)")]
    private static partial Regex MeshDescriptor();
}
