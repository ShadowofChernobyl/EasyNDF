using System.Globalization;
using System.Text.RegularExpressions;
using EasyNdf.Data.Effects;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Models;

/// <summary>
/// Reads how Steel Division 2 shows a unit (<see cref="UnitDepiction"/>) from its files: the unit's depiction (Gfx_...)
/// names its operators and its weapons; each weapon's block names its muzzle effect and its sound. The files are large
/// and only a few declarations of each are needed, so those are found in their text. Each file is read the first time
/// it is needed, and kept while the reader is.
/// </summary>
/// <param name="files">The game's files, with a game mod's own copies first.</param>
/// <param name="links">Finds a unit's depiction in them.</param>
public sealed partial class SteelDivisionDepictions(GameDataFiles files, ModelLinks links)
{
    private const string Generated = "Generated/Gameplay/Gfx/";
    private const string WeaponsFile = Generated + "GeneratedDepictionUnitWeaponBlock.ndf";
    private const string BlocksFile = Generated + "GeneratedDepictionWeaponBlock.ndf";
    private const string WeaponEffectsFile = Generated + "GeneratedDepictionFXWeapons.ndf";
    private const string FullEffectsFile = Generated + "WeaponFullFx.ndf";
    private const string UnitOperatorsFile = Generated + "GeneratedDepictionUnitOperatorBlock.ndf";
    private const string WeaponSoundsFile = "Generated/Sound/WeaponSoundHappenings.ndf";
    private const string SoundsFile = "Generated/Sound/SoundDescriptors.ndf";
    private const string MotorsFile = "Generated/Sound/MotorSounds.ndf";
    private const string OperatorsFile = "Gameplay/Gfx/Units/Common/DepictionOperators.ndf";

    private readonly Dictionary<string, string> texts = new(StringComparer.Ordinal);

    /// <summary>Lets go of the files read (some 8 MB): a depiction is read once, when the viewer opens.</summary>
    public void Release() => texts.Clear();

    /// <summary>A unit's depiction by its name (such as "Gfx_Tiger_E"); null when no file has it.</summary>
    public UnitDepiction? Read(string gfx)
    {
        List<string> blocks = [.. links.DepictionBlocks(gfx).Select(WithoutComments)];
        if (blocks.Count == 0) return null;
        string all = string.Join("\n", blocks);
        // the operators it names, with those of the lists among them written out
        string operators = string.Join("\n", OperatorNames().Matches(all).Select(match => match.Value).Distinct().Select(name =>
            name.StartsWith("Operators_", StringComparison.Ordinal) ? Block(UnitOperatorsFile, name) : Block(OperatorsFile, name)).OfType<string>().Prepend(all));
        return new UnitDepiction(RotorsOf(operators, all), EngineOf(operators), null)
        {
            Weapons = WeaponsOf(all),
            Recoils = RecoilsOf(operators),
            MovementEffects = [.. MovementNames().Matches(all).Select(match => match.Value).Distinct()],
        };
    }

    // ---- weapons ----

    /// <summary>
    /// The weapons of the unit's lists (Weapons_...): for each effect tag, the blocks of its muzzles in turn, whose first
    /// gives the effect and the sound. A tag fired as "tir_c" is a stream of fire.
    /// </summary>
    private Dictionary<int, DepictedWeapon> WeaponsOf(string depiction)
    {
        var weapons = new Dictionary<int, DepictedWeapon>();
        foreach (string list in WeaponLists().Matches(depiction).Select(match => match.Value).Distinct())
        {
            if (Block(WeaponsFile, list) is not string entries) continue;
            foreach (IGrouping<int, Match> tag in WeaponEntry().Matches(entries).GroupBy(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)))
            {
                List<string> blocks = [.. tag.Select(entry => Block(BlocksFile, entry.Groups[3].Value)).OfType<string>()];
                if (blocks.Count == 0 || weapons.ContainsKey(tag.Key)) continue;
                List<string> anchors = [.. blocks.SelectMany(block => AnchorLine().Matches(block).Select(match => match.Groups[1].Value.ToLowerInvariant())).Distinct()];
                Match effect = EffectName().Match(blocks[0]), sound = SoundName().Match(blocks[0]);
                weapons[tag.Key] = new DepictedWeapon(tag.Key, anchors, tag.First().Groups[2].Value == "tir_c", new WeaponLook(tag.First().Groups[3].Value,
                    effect.Success && FiringEffectOf(effect.Value) is string firing ? [firing] : [], sound.Success ? SoundOf(sound.Value) : null));
            }
        }
        return weapons;
    }

    /// <summary>A weapon's muzzle effect: its template names a whole effect (FX_Full_...), whose Firing is the muzzle's.</summary>
    private string? FiringEffectOf(string weapon)
    {
        if (Block(WeaponEffectsFile, weapon) is not string template || FullEffect().Match(template) is not { Success: true } full) return null;
        return Block(FullEffectsFile, full.Groups[1].Value) is string whole && FiringLine().Match(whole) is { Success: true } firing ? firing.Groups[1].Value : null;
    }

    private SoundChoice? SoundOf(string happening)
    {
        if (Block(WeaponSoundsFile, happening) is not string block || SoundTemplate().Match(block) is not { Success: true } template) return null;
        SoundChoice? choice = Block(SoundsFile, template.Groups[1].Value) is string sounds ? FilesOf(sounds) : null;
        return choice is null ? null : choice with { Volume = VolumeLine().Match(block) is { Success: true } volume ? Number(volume.Groups[1].Value) : 1 };
    }

    /// <summary>The sound files a text names, as the archives keep them; null for none.</summary>
    private static SoundChoice? FilesOf(string text)
    {
        List<string> paths = [.. SoundFile().Matches(text).Select(match => ArchivePathOf(match.Groups[1].Value)).Distinct()];
        return paths.Count == 0 ? null : new SoundChoice(paths, 1, 1, 0);
    }

    /// <summary>"GameData:\Assets\Sons\SFX_SD\A.wav" (with or without the first slash) as the archives keep it.</summary>
    public static string ArchivePathOf(string gameFile)
    {
        string path = gameFile.Replace('\\', '/');
        int colon = path.IndexOf(':');
        if (colon >= 0) path = path[(colon + 1)..];
        return "AllPlatforms/Sound/" + Path.ChangeExtension(path.TrimStart('/'), ".ess");
    }

    /// <summary>Whether an archive path is a sound the viewer may play: not the units' voices, some 16,000 files.</summary>
    public static bool IsSoundFile(string path) =>
        path.StartsWith("AllPlatforms/Sound/Assets/Sons/SFX", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".ess", StringComparison.OrdinalIgnoreCase);

    // ---- what moves ----

    private Dictionary<int, GunRecoil> RecoilsOf(string operators)
    {
        var recoils = new Dictionary<int, GunRecoil>();
        foreach (Match use in RecoilUse().Matches(operators))
        {
            if (Block(OperatorsFile, use.Groups[1].Value) is not string template) continue;
            // a machine gun's recoil names no node
            if (RecoilNode().Match(template) is not { Success: true } node || node.Groups[1].Value.Length == 0) continue;
            double? Value(string name) => Regex.Match(template, @"\b" + name + @"\s*=\s*([\d.]+)") is { Success: true } found ? Number(found.Groups[1].Value) : null;
            if (Value("MaxRecoil") is double distance && Value("RecoilSpeed") is double speed)
                recoils.TryAdd(int.Parse(use.Groups[2].Value, CultureInfo.InvariantCulture), new GunRecoil((node.Groups[1].Value + use.Groups[2].Value).ToLowerInvariant(), distance, speed, Value("RecoilPeak") ?? 0.5));
        }
        return recoils;
    }

    /// <summary>A plane's propellers (TRotor), each with the blur its depiction draws in place of its blades.</summary>
    private static List<UnitRotor> RotorsOf(string operators, string depiction)
    {
        var blurs = new Dictionary<string, FxAttachment>(StringComparer.Ordinal);
        foreach (Match blur in BlurEntry().Matches(depiction))
        {
            string written = blur.Groups[2].Value;
            double? Value(string name) => Regex.Match(written, name + @"\s*=\s*([\d.]+)") is { Success: true } found ? Number(found.Groups[1].Value) : null;
            if (Regex.Match(written, """SousMobile\s*=\s*["'](\w+)["']""") is { Success: true } anchor)
                blurs.TryAdd(blur.Groups[1].Value, new FxAttachment(anchor.Groups[1].Value.ToLowerInvariant(), "FX_Binder_Rotor", new Dictionary<string, FxValue>
                {
                    ["parPaleLength"] = FxValue.Of(Value("PaleLength") ?? 1000),
                    ["parPaleCount"] = FxValue.Of(Value("PaleCount") ?? 3),
                }));
        }
        var rotors = new List<UnitRotor>();
        foreach (Match rotor in Rotor().Matches(operators))
        {
            string written = rotor.Value;
            string? Name(string property) => Regex.Match(written, property + @"\s*=\s*'(\w+)'") is { Success: true } found ? found.Groups[1].Value.ToLowerInvariant() : null;
            if (Name("RotorBoneName") is not string node || rotors.Any(known => known.Node == node)) continue;
            Match axis = Regex.Match(written, @"RotationAxis\s*=\s*VECTOR\s*\[\s*(-?[\d.]+)\s*,\s*(-?[\d.]+)\s*,\s*(-?[\d.]+)");
            int about = !axis.Success ? 0 : Number(axis.Groups[1].Value) != 0 ? 0 : Number(axis.Groups[2].Value) != 0 ? 1 : 2;
            double speed = Regex.Match(written, @"RotationSpeed\s*=\s*([\d.]+)") is { Success: true } turns ? Number(turns.Groups[1].Value) : 242;
            string? action = Regex.Match(written, @"BlurActionId\s*=\s*\[\s*'(\w+)'") is { Success: true } id ? id.Groups[1].Value : null;
            rotors.Add(new UnitRotor(node, about, speed, true, Name("BladesBoneName"), action, action is not null ? blurs.GetValueOrDefault(action) : null)
            {
                BladeCount = Math.Max(2, Regex.Match(written, @"NbBlade\s*=\s*(\d+)") is { Success: true } count ? int.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture) : 2),
                IsPropeller = true,
            });
        }
        return rotors;
    }

    /// <summary>An engine's sounds: those it runs with, and those it idles with; they rise and fall at so much a second.</summary>
    private EngineSounds? EngineOf(string operators)
    {
        if (MotorName().Match(operators) is not { Success: true } name || Block(MotorsFile, name.Value) is not string motor) return null;
        int idle = motor.IndexOf("IdleAndStopSounds", StringComparison.Ordinal), run = motor.IndexOf("RunSounds", StringComparison.Ordinal);
        string running = run < 0 ? "" : idle > run ? motor[run..idle] : motor[run..], idling = idle < 0 ? "" : run > idle ? motor[idle..run] : motor[idle..];
        double Seconds(string property, double otherwise) =>
            Regex.Match(motor, @"\b" + property + @"\s*=\s*([\d.]+)") is { Success: true } rate && Number(rate.Groups[1].Value) is > 0 and double each ? 1 / each : otherwise;
        return new EngineSounds(null, FilesOf(running), FilesOf(idling), null, Seconds("RunInFadeVelocity", 0.5), Seconds("RunOutFadeVelocity", 1));
    }

    // ---- the files ----

    private static double Number(string text) => double.Parse(text.TrimEnd('.'), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>A file's text without its comments; empty when it is missing.</summary>
    private string Text(string file)
    {
        if (!texts.TryGetValue(file, out string? text)) texts[file] = text = WithoutComments(files.Read(file) ?? "");
        return text;
    }

    private static string WithoutComments(string text) => Comment().Replace(text, "");

    /// <summary>A declaration of a file as it is written, up to the next one; null when the file has none of that name.</summary>
    private string? Block(string file, string name)
    {
        string text = Text(file);
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + name.Length, StringComparison.Ordinal))
        {
            // the whole name, at the start of a line but for how it is declared
            int line = text.LastIndexOf('\n', Math.Max(0, at - 1)) + 1, after = at + name.Length;
            if (after < text.Length && (char.IsLetterOrDigit(text[after]) || text[after] == '_') || !Declares().IsMatch(text.AsSpan(line, at - line))) continue;
            Match next = Declaration().Match(text, after);
            return text[at..(next.Success ? next.Index : text.Length)];
        }
        return null;
    }

    [GeneratedRegex(@"//[^\r\n]*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"^(?:export\s+|private\s+|template\s+)*$")]
    private static partial Regex Declares();

    // a declaration starts a line: what is inside one is indented, or is a bracket
    [GeneratedRegex(@"(?m)^(?:export |private |template )*[A-Za-z_]\w*\s*(?:is\b|\r?\n\[)")]
    private static partial Regex Declaration();

    [GeneratedRegex(@"\b(?:Operators|DepictionOperator)_\w+")]
    private static partial Regex OperatorNames();

    [GeneratedRegex(@"\bWeapons_\w+")]
    private static partial Regex WeaponLists();

    [GeneratedRegex(@"\bDepictionAction_MovementFX_\w+")]
    private static partial Regex MovementNames();

    [GeneratedRegex(@"\[\s*'weapon_effet_tag(\d+)'\s*,\s*'(\w+)'\s*(?:,\s*'\w+'\s*)?\]\s*,\s*(\w+)")]
    private static partial Regex WeaponEntry();

    [GeneratedRegex(@"\bAnchor\s*=\s*'(\w+)'")]
    private static partial Regex AnchorLine();

    [GeneratedRegex(@"\bFXWeapon_\w+")]
    private static partial Regex EffectName();

    [GeneratedRegex(@"\bSFXWeapon_\w+")]
    private static partial Regex SoundName();

    [GeneratedRegex(@"\bFX\s*=\s*(?:~/)?(\w+)")]
    private static partial Regex FullEffect();

    [GeneratedRegex(@"\bFiring\s*=\s*(?:~/)?(\w+)")]
    private static partial Regex FiringLine();

    [GeneratedRegex(@"\bSoundDesc(?:List)?\s*=\s*(\w+)")]
    private static partial Regex SoundTemplate();

    [GeneratedRegex(@"\bVolume\s*=\s*([\d.]+)")]
    private static partial Regex VolumeLine();

    [GeneratedRegex("""\bFileName\s*=\s*['"]([^'"]+)['"]""")]
    private static partial Regex SoundFile();

    [GeneratedRegex(@"\b(DepictionOperator_TurretRecoil\w*)\s*\(\s*TurretNum\s*=\s*'(\d+)'")]
    private static partial Regex RecoilUse();

    [GeneratedRegex(@"\bRecoilNode\s*=\s*'(\w*)'")]
    private static partial Regex RecoilNode();

    [GeneratedRegex(@"\[\s*'(\w+)'\s*\]\s*,\s*Template_DepictionAction_Rotor\s*\(([^)]*)\)")]
    private static partial Regex BlurEntry();

    [GeneratedRegex(@"\bTRotor\s*\([^()]*\)")]
    private static partial Regex Rotor();

    [GeneratedRegex(@"\bDepictionOperatorNode_MotorSound_\w+")]
    private static partial Regex MotorName();
}
