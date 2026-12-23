using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyNdf.Data;

/// <summary>Reads a number typed in a box, the way the app shows numbers in its language.</summary>
public static partial class TypedNumber
{
    /// <summary>
    /// The number typed; null when it is none. Digits in groups of three, as the app shows them, are one number
    /// ("16,000" in English, "16.000" in German, "16 000" in French); else it is read with the language's decimal mark,
    /// or with a ".", which people type whatever their language. "2,5" typed in English is no number, not 2.5 or 25.
    /// </summary>
    /// <param name="text">What was typed.</param>
    /// <param name="culture">How the app writes numbers in its language; null for English. Not this computer's own settings, which can differ.</param>
    public static double? Read(string text, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.InvariantCulture;
        // the minus sign the app shows is taken as well as the keyboard's
        string typed = text.Trim().Replace('−', '-');
        if (WithoutGroups(typed, culture.NumberFormat) is string digits) typed = digits;
        if (!double.TryParse(typed, NumberStyles.Float, culture, out double number)
            && !double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return null;
        return double.IsFinite(number) ? number : null;
    }

    /// <summary>A number written in groups of three without what separates them; null when it is not written so.</summary>
    private static string? WithoutGroups(string typed, NumberFormatInfo format)
    {
        string separator = format.NumberGroupSeparator, plain = typed;
        // French and Russian separate with a space no keyboard has: any space is taken for it
        if (separator.Length == 1 && char.IsWhiteSpace(separator[0])) (plain, separator) = (AnySpace().Replace(typed, " "), " ");
        if (separator == "" || !plain.Contains(separator, StringComparison.Ordinal)) return null;
        int mark = plain.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        string whole = mark < 0 ? plain : plain[..mark];
        string[] groups = whole.TrimStart('-', '+').Split(separator);
        bool grouped = groups[0].Length is > 0 and <= 3 && groups[0][0] != '0' && groups.All(group => group.All(char.IsAsciiDigit)) && groups.Skip(1).All(group => group.Length == 3);
        return grouped ? whole.Replace(separator, "", StringComparison.Ordinal) + (mark < 0 ? "" : plain[mark..]) : null;
    }

    [GeneratedRegex(@"\s")]
    private static partial Regex AnySpace();
}
