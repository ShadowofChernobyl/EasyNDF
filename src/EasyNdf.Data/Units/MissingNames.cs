using System.Text.RegularExpressions;

namespace EasyNdf.Data.Units;

/// <summary>What a <see cref="MissingName"/> is.</summary>
public enum MissingKind { Unit, Weapon, Loadout, Ability, Division, Orders }

/// <summary>A unit, weapon, loadout, ability or list of orders a file names that no file makes: mod generation stops on it ("object not found").</summary>
/// <param name="File">The file that names it.</param>
/// <param name="In">What names it there, by descriptor.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Name">Its descriptor.</param>
public sealed record MissingName(string File, string In, MissingKind Kind, string Name);

/// <summary>
/// The units, weapons, loadouts, abilities and lists of orders WARNO's files name that no file makes, as after a game update
/// that took one out: a division with a unit, a loadout with a weapon, a unit with a loadout, an ability or its orders.
/// </summary>
public static partial class MissingNames
{
    private static readonly string[] UnitFiles = ["TacticalUnits.ndf", "UniteDescriptor.ndf", "BuildingDescriptors.ndf"];

    /// <summary>The files read, by name.</summary>
    public static IReadOnlyList<string> Files { get; } =
        ["DivisionRules.ndf", "Divisions.ndf", "WeaponDescriptor.ndf", .. UnitFiles, "Ammunition.ndf", "AmmunitionMissiles.ndf", "CapaciteList.ndf", OrdersFile];

    private const string OrdersFile = "OrderAvailability_Tactic.ndf";

    /// <summary>Finds them.</summary>
    /// <param name="textOf">A file's text as the mods leave it; null for one there is none of.</param>
    /// <param name="known">Whether a file's text can be known: one on the list but not run may make what is missing, so nothing looked up in it is reported.</param>
    public static List<MissingName> Find(Func<string, string?> textOf, Func<string, bool> known)
    {
        // Tuned for speed: the looks run side by side, each file is read once for all of them, and names are compared
        // where they stand in the text rather than as a string each. Keep it that way when tidying.
        var texts = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Text(string file)
        {
            lock (texts) return texts.TryGetValue(file, out string? read) ? read : texts[file] = known(file) ? textOf(file) : null;
        }
        List<MissingName> Look(string[] namedIn, Regex reference, MissingKind kind, params string[] madeIn)
        {
            var found = new List<MissingName>();
            if (!madeIn.All(known)) return found;
            List<string> made = [.. madeIn.Select(Text).OfType<string>()];
            if (made.Count == 0) return found;
            HashSet<string>? declared = null;
            foreach (string file in namedIn)
            {
                if (Text(file) is not string text) continue;
                declared ??= DeclaredIn(made);
                HashSet<string> gone = NamedButNotIn(text, reference, declared);
                if (gone.Count > 0) found.AddRange(Places(text, reference, gone).Select(place => new MissingName(file, place.In, kind, place.Name)));
            }
            return found;
        }
        Func<List<MissingName>>[] looks =
        [
            () => Look(["DivisionRules.ndf", "Divisions.ndf"], UnitReference(), MissingKind.Unit, UnitFiles),
            () => Look(["WeaponDescriptor.ndf"], WeaponReference(), MissingKind.Weapon, "Ammunition.ndf", "AmmunitionMissiles.ndf"),
            () => Look(["TacticalUnits.ndf", "UniteDescriptor.ndf"], LoadoutReference(), MissingKind.Loadout, "WeaponDescriptor.ndf"),
            () => Look(["TacticalUnits.ndf", "UniteDescriptor.ndf"], AbilityReference(), MissingKind.Ability, "CapaciteList.ndf"),
            () => Look(["TacticalUnits.ndf"], OrdersReference(), MissingKind.Orders, OrdersFile),
        ];
        return [.. Task.WhenAll(looks.Select(look => Task.Run(look))).GetAwaiter().GetResult().SelectMany(found => found)];
    }

    /// <summary>The names these texts make: what <see cref="Declaration"/> finds, a line at a time.</summary>
    internal static HashSet<string> DeclaredIn(IEnumerable<string> texts)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> names = declared.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (string text in texts)
            foreach (Range line in text.AsSpan().Split('\n'))
                if (DeclaredOn(text.AsSpan()[line]) is { Length: > 0 } name) names.Add(name);
        return declared;
    }

    /// <summary>The name a line makes; empty when it makes none.</summary>
    private static ReadOnlySpan<char> DeclaredOn(ReadOnlySpan<char> line)
    {
        line = line.TrimStart(" \t");
        // most lines have no "is" at all
        if (line.IsEmpty || !(char.IsAsciiLetter(line[0]) || line[0] == '_') || line.IndexOf("is", StringComparison.Ordinal) < 0) return default;
        foreach (string word in (ReadOnlySpan<string>)["export", "private"])
            if (line.StartsWith(word, StringComparison.Ordinal) && line[word.Length..] is var after && after.TrimStart(" \t") is var rest
                && rest.Length < after.Length && NameBeforeIs(rest) is { Length: > 0 } name) return name;
        return NameBeforeIs(line);
    }

    private static ReadOnlySpan<char> NameBeforeIs(ReadOnlySpan<char> line)
    {
        if (line.IsEmpty || !(char.IsAsciiLetter(line[0]) || line[0] == '_')) return default;
        int end = 1;
        while (end < line.Length && IsWordPart(line[end])) end++;
        ReadOnlySpan<char> after = line[end..], rest = after.TrimStart(" \t");
        if (rest.Length == after.Length || !rest.StartsWith("is", StringComparison.Ordinal)) return default;
        return rest.Length == 2 || !(IsWordPart(rest[2]) || rest[2] is '\u200c' or '\u200d') ? line[..end] : default;
    }

    /// <summary>A \w of a pattern.</summary>
    private static bool IsWordPart(char character) => char.IsAsciiLetterOrDigit(character) || character == '_' || (character > 127
        && char.GetUnicodeCategory(character) is System.Globalization.UnicodeCategory.UppercaseLetter or System.Globalization.UnicodeCategory.LowercaseLetter
            or System.Globalization.UnicodeCategory.TitlecaseLetter or System.Globalization.UnicodeCategory.ModifierLetter or System.Globalization.UnicodeCategory.OtherLetter
            or System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark
            or System.Globalization.UnicodeCategory.DecimalDigitNumber or System.Globalization.UnicodeCategory.ConnectorPunctuation);

    /// <summary>The names a pattern finds in a text, each the word after the last / of what it finds, that are not among these.</summary>
    private static HashSet<string> NamedButNotIn(string text, Regex reference, HashSet<string> declared)
    {
        var gone = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> made = declared.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (ValueMatch match in reference.EnumerateMatches(text))
        {
            ReadOnlySpan<char> name = text.AsSpan(match.Index, match.Length);
            name = name[(name.LastIndexOf('/') + 1)..];
            if (!made.Contains(name)) gone.Add(name.ToString());
        }
        return gone;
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
    internal static partial Regex Declaration();

    [GeneratedRegex(@"\$/GFX/Unit/(\w+)")]
    private static partial Regex UnitReference();

    [GeneratedRegex(@"\bAmmunition\s*=\s*\$/GFX/Weapon/(\w+)")]
    private static partial Regex WeaponReference();

    [GeneratedRegex(@"\$/GFX/Weapon/(WeaponDescriptor_\w+)")]
    private static partial Regex LoadoutReference();

    [GeneratedRegex(@"[~/](Descriptor_OrderAvailability_\w+)")]
    private static partial Regex OrdersReference();

    [GeneratedRegex(@"\$/GFX/EffectCapacity/(Capacite_\w+)")]
    private static partial Regex AbilityReference();
}
