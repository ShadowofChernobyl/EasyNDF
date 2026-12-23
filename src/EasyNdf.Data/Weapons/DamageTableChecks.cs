using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Weapons;

/// <summary>What is wrong in WARNO's damage table.</summary>
public enum DamageTableProblemKind
{
    /// <summary>Two families have the same number (First and Second, Number).</summary>
    SameNumber,
    /// <summary>A family's number is not its place in its list (First, Number, Place).</summary>
    NotItsPlace,
    /// <summary>A row of the table has a different number of values than the resistance families need (First is the row, Has, Need).</summary>
    RowLength,
    /// <summary>The table has a different number of rows than the damage families need (Has, Need).</summary>
    RowCount,
}

/// <summary>One problem of the damage table; the fields used depend on <see cref="Kind"/>.</summary>
public sealed record DamageTableProblem(DamageTableProblemKind Kind, string First = "", string Second = "", int Number = 0, int Place = 0, int Has = 0, int Need = 0);

/// <summary>
/// Checks across WARNO's damage table files that stop mod generation, as when two mods each add a resistance family:
/// each family's number (DamageResistanceFamilyList.ndf) must be its own and its place in its list
/// (DamageResistanceFamilyListImpl.ndf), and DamageResistance.ndf needs one row per damage family level
/// (DamageFamilyCounts) with one value per resistance family level (ResistanceFamilyCounts): "Wrong resistance number
/// in TGameplayDamageResistanceContainer::Values for damage DamageFamily_ap_1: Expected 112 values, list has 143 values".
/// </summary>
public static partial class DamageTableChecks
{
    public const string FamiliesFile = "DamageResistanceFamilyList.ndf";
    public const string ListsFile = "DamageResistanceFamilyListImpl.ndf";
    public const string TableFile = "DamageResistance.ndf";

    /// <summary>The problems found; a text that is null (not known) leaves out the checks that need it.</summary>
    public static List<DamageTableProblem> Find(string? familiesText, string? listsText, string? tableText)
    {
        var found = new List<DamageTableProblem>();
        if (familiesText is not null)
        {
            // a number too big to count with is left out: the checks never stop the run they follow
            List<(string Name, int Number)> numbers = [.. Numbers().Matches(Uncommented(familiesText))
                .Select(match => (Name: match.Groups[1].Value, Number: WholeNumber(match.Groups[2].Value)))
                .Where(each => each.Number >= 0)];
            foreach (string prefix in new[] { "ResistanceFamily_", "DamageFamily_" })
            {
                var seen = new Dictionary<int, string>();
                foreach ((string name, int number) in numbers.Where(each => each.Name.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    if (seen.TryGetValue(number, out string? first)) found.Add(new(DamageTableProblemKind.SameNumber, first, name, number));
                    else seen[number] = name;
                }
            }
            if (listsText is not null)
            {
                string lists = Uncommented(listsText);
                foreach (string list in new[] { "Generated_ResistanceFamily_Enum", "Generated_DamageFamily_Enum" })
                {
                    List<string> names = ListNames(lists, list);
                    if (names.Count == 0) continue;
                    foreach ((string name, int number) in numbers)
                        if (names.IndexOf(name) is int place and >= 0 && place != number)
                            found.Add(new(DamageTableProblemKind.NotItsPlace, name, Number: number, Place: place));
                }
            }
        }
        if (tableText is not null)
        {
            string table = Uncommented(tableText);
            List<(string Name, int Count)> resistance = Counts(table, "ResistanceFamilyCounts");
            List<(string Name, int Count)> damage = Counts(table, "DamageFamilyCounts");
            List<int>? rows = RowLengths(table);
            if (resistance.Count > 0 && damage.Count > 0 && rows is not null)
            {
                long need = resistance.Sum(each => (long)each.Count);
                long rowsNeeded = damage.Sum(each => (long)each.Count);
                // only as many row names as the table has rows: a count typed far too big names no more than that
                List<string> rowNames = [.. damage.SelectMany(each => Enumerable.Range(1, each.Count).Select(level => each.Name + "_" + level)).Take(rows.Count)];
                if (rows.Count != rowsNeeded) found.Add(new(DamageTableProblemKind.RowCount, Has: rows.Count, Need: (int)Math.Min(rowsNeeded, int.MaxValue)));
                for (int i = 0; i < rowNames.Count; i++)
                    if (rows[i] != need) found.Add(new(DamageTableProblemKind.RowLength, rowNames[i], Has: rows[i], Need: (int)Math.Min(need, int.MaxValue)));
            }
        }
        return found;
    }

    /// <summary>The text without its // comments (the damage table files hold no strings with slashes).</summary>
    private static string Uncommented(string text) => Comment().Replace(text, "");

    /// <summary>The quoted names of one TResistanceFamilyList / TDamageFamilyList's Values, in order.</summary>
    private static List<string> ListNames(string text, string list)
    {
        Match start = Regex.Match(text, @"\b" + list + @"\s+is\s+\w+\s*\(\s*Values\s*=\s*\[");
        if (!start.Success) return [];
        int end = text.IndexOf(']', start.Index + start.Length);
        if (end < 0) return [];
        return [.. Quoted().Matches(text[(start.Index + start.Length)..end]).Select(match => match.Groups[1].Value)];
    }

    /// <summary>The (family, count) pairs of one of the table's count lists.</summary>
    private static List<(string, int)> Counts(string table, string list)
    {
        Match start = Regex.Match(table, @"\b" + list + @"\s*=\s*\[");
        if (!start.Success) return [];
        int end = table.IndexOf(']', start.Index + start.Length);
        if (end < 0) return [];
        List<(string, int)> pairs = [.. Pair().Matches(table[(start.Index + start.Length)..end])
            .Select(match => (match.Groups[1].Value, WholeNumber(match.Groups[2].Value)))];
        return pairs.All(each => each.Item2 >= 0) ? pairs : []; // a count too big to count with: the table isn't judged
    }

    /// <summary>The digits as a number, or -1 when they are too many to count with.</summary>
    private static int WholeNumber(string digits) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;

    /// <summary>The number of values in each row of the table's Values, in order; null when it isn't found whole.</summary>
    private static List<int>? RowLengths(string table)
    {
        Match start = Regex.Match(table, @"\bValues\s*=\s*\[");
        if (!start.Success) return null;
        var rows = new List<int>();
        int i = start.Index + start.Length;
        while (i < table.Length)
        {
            char c = table[i];
            if (c == ']') return rows;
            if (c == '[')
            {
                int end = table.IndexOf(']', i + 1);
                if (end < 0) return null;
                rows.Add(table[(i + 1)..end].Split(',').Count(value => value.Trim() != ""));
                i = end + 1;
                continue;
            }
            i++;
        }
        return null;
    }

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"^\s*(?:export\s+)?((?:ResistanceFamily|DamageFamily)_\w+)\s+is\s+([0-9]+)\s*$", RegexOptions.Multiline)]
    private static partial Regex Numbers();

    [GeneratedRegex(@"""([^""]*)""")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\(\s*(\w+)\s*,\s*([0-9]+)\s*\)")]
    private static partial Regex Pair();
}
