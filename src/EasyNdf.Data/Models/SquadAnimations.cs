using System.Text.RegularExpressions;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Models;

/// <summary>
/// The animations soldiers play standing, by the pose their weapon gives them: DepictionAnimation.ndf's soldier
/// animations (DepictionOperator_SkeletalAnimation2_Default) tagged 'stand', with the pose's tag ('mmg', 'smg',
/// 'grenade') or alone for the others; each resource is a file of DepictionAnimationResources.ndf, and a soldier plays
/// one of a list's.
/// </summary>
public sealed partial class SquadAnimations
{
    private const string AnimationsFile = "Gameplay/Gfx/Units/DepictionAnimation.ndf", ResourcesFile = "Gameplay/Gfx/DepictionResources/DepictionAnimationResources.ndf";
    private const string DefaultPath = "GameData:/Assets/3D/Units/Common/Animations/Anims_Soldats/";

    private readonly Dictionary<string, List<string>> standing = new(StringComparer.Ordinal);

    /// <summary>
    /// The archive files a soldier of a pose can play standing ("AllPlatforms/Animation/Assets/.../Rifleman_Idle_MMG.baf"):
    /// the pose's own, else those of a soldier with no pose; none when the files have none.
    /// </summary>
    public IReadOnlyList<string> Standing(string? pose) =>
        pose is not null && standing.TryGetValue(pose, out List<string>? own) ? own : standing.GetValueOrDefault("") ?? [];

    /// <summary>Reads the soldiers' standing animations from the game's files (with a mod's changes, when they have them).</summary>
    public static SquadAnimations Read(GameDataFiles files)
    {
        var animations = new SquadAnimations();
        string? resources = files.Read(ResourcesFile), depictions = files.Read(AnimationsFile);
        if ((resources is null || depictions is null) && files.Read(SteelDivisionAnimationsFile) is string steelDivision) return ReadSteelDivision(steelDivision);
        if (resources is null || depictions is null) return animations;
        var fileOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match resource in Resource().Matches(resources))
        {
            string path = resource.Groups[2].Value switch
            {
                "SkeletalAnimationTemplate" => DefaultPath,
                _ => "",
            };
            if (path == "") continue;
            fileOf.TryAdd(resource.Groups[1].Value, ArchivePath(path + resource.Groups[3].Value));
        }
        // the default soldier's animations only (the template the squads' soldiers use)
        int start = depictions.IndexOf("template DepictionOperator_SkeletalAnimation2_Default", StringComparison.Ordinal);
        if (start < 0) return animations;
        int end = depictions.IndexOf("UpperBodyBones", start, StringComparison.Ordinal);
        string list = depictions[start..(end > start ? end : depictions.Length)];
        foreach (Match entry in StandEntry().Matches(list))
        {
            string[] tags = [.. Regex.Matches(entry.Groups[2].Value, @"'(\w+)'").Select(tag => tag.Groups[1].Value)];
            if (!tags.Contains("stand") || tags.Contains("dead")) continue;
            string pose = tags.FirstOrDefault(tag => tag != "stand") ?? "";
            List<string> found = [.. Regex.Matches(entry.Groups[1].Value, @"DepictionResources/(\w+)").Select(name => fileOf.GetValueOrDefault(name.Groups[1].Value)).OfType<string>()];
            if (found.Count > 0) animations.standing.TryAdd(pose, found);
        }
        return animations;
    }

    // ---- Steel Division 2 ----

    private const string SteelDivisionAnimationsFile = "Gameplay/Gfx/Units/Common/DepictionAnimation.ndf";

    /// <summary>
    /// Steel Division 2's: a soldier's animations' operator (DepictionOperator_SkeletalAnimation_SMG, its pose "SMG")
    /// names a tree, whose AnimIdle is the animation he plays standing (Fusilier_Idle_SMG); its FileName and its
    /// variants (NbVariantes, the second "Fusilier_Idle_SMG2") are the files, by name ("fusilier_idle_smg.baf"), in the
    /// animation pack's units' folder.
    /// </summary>
    private static SquadAnimations ReadSteelDivision(string text)
    {
        var animations = new SquadAnimations();
        var idleOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match tree in SteelDivisionTree().Matches(text)) idleOf.TryAdd(tree.Groups[1].Value, tree.Groups[2].Value);
        var filesOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (Match animation in SteelDivisionAnimation().Matches(text))
        {
            string file = animation.Groups[2].Value.ToLowerInvariant();
            int variants = Regex.Match(animation.Groups[3].Value, @"NbVariantes\s*=\s*(\d+)") is { Success: true } count ? int.Parse(count.Groups[1].Value) : 1;
            filesOf.TryAdd(animation.Groups[1].Value, [.. Enumerable.Range(1, Math.Max(1, variants)).Select(variant => file + (variant == 1 ? "" : variant.ToString()) + ".baf")]);
        }
        foreach (Match op in SteelDivisionOperator().Matches(text))
            if (idleOf.TryGetValue(op.Groups[2].Value, out string? idle) && filesOf.TryGetValue(idle, out List<string>? files))
                animations.standing.TryAdd(op.Groups[1].Value, files);
        return animations;
    }

    /// <summary>DepictionOperator_SkeletalAnimation_SMG is ...( ... AnimationTree = InfanterieSMGTree: the pose (1), the tree (2).</summary>
    [GeneratedRegex("""DepictionOperator_SkeletalAnimation_(\w+)\s+is\s+Template_DepictionOperator_SkeletalAnimation\s*\([^)]*?AnimationTree\s*=\s*(\w+)""")]
    private static partial Regex SteelDivisionOperator();

    /// <summary>private InfanterieSMGTree is InfanterieBaseTree( ... AnimIdle = Fusilier_Idle_SMG: the tree (1), its idle animation (2).</summary>
    [GeneratedRegex("""(\w+)\s+is\s+InfanterieBaseTree\s*\([^)]*?AnimIdle\s*=\s*(\w+)""")]
    private static partial Regex SteelDivisionTree();

    /// <summary>Fusilier_Idle is template_DepictionAnimation( FileName = 'Fusilier_Idle' ...): the name (1), the file (2), the rest (3).</summary>
    [GeneratedRegex("""(\w+)\s+is\s+template_DepictionAnimation\s*\(\s*FileName\s*=\s*'([^']+)'([^)]*)\)""")]
    private static partial Regex SteelDivisionAnimation();

    /// <summary>A resource's file in the archives: "GameData:/Assets/...x.fbx" is "AllPlatforms/Animation/Assets/...x.baf".</summary>
    private static string ArchivePath(string file) =>
        "AllPlatforms/Animation/" + Path.ChangeExtension(file.Replace("GameData:/", "", StringComparison.Ordinal), ".baf");

    /// <summary>export Name is SkeletalAnimationTemplate( FileName = 'x.fbx' ...: the name (1), the template (2), the file (3).</summary>
    [GeneratedRegex("""export\s+(\w+)\s+is\s+(SkeletalAnimationTemplate)\s*\(\s*FileName\s*=\s*'([^']+)'""")]
    private static partial Regex Resource();

    /// <summary>A TAnimationWithTags with a list of resources: the list (1), its tags (2).</summary>
    [GeneratedRegex("""Resources\s*=\s*\[([^\]]*)\][^\n]*?Tags\s*=\s*\[([^\]]*)\]""")]
    private static partial Regex StandEntry();
}
