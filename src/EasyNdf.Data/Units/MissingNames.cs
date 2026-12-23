using System.Text.RegularExpressions;

namespace EasyNdf.Data.Units;

/// <summary>What a <see cref="MissingName"/> is.</summary>
public enum MissingKind { Unit, Weapon, Loadout, Ability, Division }

/// <summary>A unit, weapon, loadout or ability a file names that no file makes: mod generation stops on it ("object not found").</summary>
/// <param name="File">The file that names it.</param>
/// <param name="In">What names it there, by descriptor.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Name">Its descriptor.</param>
public sealed record MissingName(string File, string In, MissingKind Kind, string Name);

/// <summary>
/// The units, weapons, loadouts and abilities WARNO's files name that no file makes, as after a game update that took one
/// out: a division with a unit, a loadout with a weapon, a unit with a loadout or an ability.
/// </summary>
public static partial class MissingNames
{
    private static readonly string[] UnitFiles = ["TacticalUnits.ndf", "UniteDescriptor.ndf", "BuildingDescriptors.ndf"];

    /// <summary>The files read, by name.</summary>
    public static IReadOnlyList<string> Files { get; } =
        ["DivisionRules.ndf", "Divisions.ndf", "WeaponDescriptor.ndf", .. UnitFiles, "Ammunition.ndf", "AmmunitionMissiles.ndf", "CapaciteList.ndf"];

    /// <summary>Finds them.</summary>
    /// <param name="textOf">A file's text as the mods leave it; null for one there is none of.</param>
    /// <param name="known">Whether a file's text can be known: one on the list but not run may make what is missing, so nothing looked up in it is reported.</param>
    public static List<MissingName> Find(Func<string, string?> textOf, Func<string, bool> known)
    {
        var found = new List<MissingName>();
        var texts = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Text(string file) => texts.TryGetValue(file, out string? read) ? read : texts[file] = known(file) ? textOf(file) : null;
        void Look(string[] namedIn, Regex reference, MissingKind kind, params string[] madeIn)
        {
            if (!madeIn.All(known)) return;
            List<string> made = [.. madeIn.Select(Text).OfType<string>()];
            if (made.Count == 0) return;
            HashSet<string>? declared = null;
            foreach (string file in namedIn)
            {
                if (Text(file) is not string text) continue;
                declared ??= [.. made.SelectMany(each => Declaration().Matches(each).Select(match => match.Groups[1].Value))];
                HashSet<string> gone = [.. reference.Matches(text).Select(match => match.Groups[1].Value).Where(name => !declared.Contains(name))];
                if (gone.Count > 0) found.AddRange(Places(text, reference, gone).Select(place => new MissingName(file, place.In, kind, place.Name)));
            }
        }
        Look(["DivisionRules.ndf", "Divisions.ndf"], UnitReference(), MissingKind.Unit, UnitFiles);
        Look(["WeaponDescriptor.ndf"], WeaponReference(), MissingKind.Weapon, "Ammunition.ndf", "AmmunitionMissiles.ndf");
        Look(["TacticalUnits.ndf", "UniteDescriptor.ndf"], LoadoutReference(), MissingKind.Loadout, "WeaponDescriptor.ndf");
        Look(["TacticalUnits.ndf", "UniteDescriptor.ndf"], AbilityReference(), MissingKind.Ability, "CapaciteList.ndf");
        return found;
    }

    /// <summary>Where a text names each of these, each once in a declaration; one in a comment is passed over.</summary>
    private static IEnumerable<(string In, string Name)> Places(string text, Regex reference, HashSet<string> names)
    {
        var seen = new HashSet<(string, string)>();
        string within = "";
        foreach (string line in text.Split('\n'))
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && Declaration().Match(line) is { Success: true } begins) within = begins.Groups[1].Value;
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            foreach (Match match in reference.Matches(line))
                if ((comment < 0 || match.Index < comment) && names.Contains(match.Groups[1].Value) && seen.Add((within, match.Groups[1].Value)))
                    yield return (within, match.Groups[1].Value);
        }
    }

    [GeneratedRegex(@"(?m)^[ \t]*(?:export[ \t]+|private[ \t]+)?([A-Za-z_]\w*)[ \t]+is\b")]
    private static partial Regex Declaration();

    [GeneratedRegex(@"\$/GFX/Unit/(\w+)")]
    private static partial Regex UnitReference();

    [GeneratedRegex(@"\bAmmunition\s*=\s*\$/GFX/Weapon/(\w+)")]
    private static partial Regex WeaponReference();

    [GeneratedRegex(@"\$/GFX/Weapon/(WeaponDescriptor_\w+)")]
    private static partial Regex LoadoutReference();

    [GeneratedRegex(@"\$/GFX/EffectCapacity/(Capacite_\w+)")]
    private static partial Regex AbilityReference();
}
