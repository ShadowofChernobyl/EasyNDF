namespace EasyNdf.Data;

/// <summary>
/// What is typed in a Find box, matched against a name or a descriptor: in any case, and with a space and an
/// underscore taken as the same, so "M1A1 Abrams" finds Descriptor_Unit_M1A1_Abrams_US as well as the unit's name.
/// </summary>
public static class Typed
{
    /// <summary>Whether <paramref name="text"/> holds what was typed; true when nothing was.</summary>
    public static bool IsIn(string text, string typed)
    {
        string wanted = typed.Trim().Replace('_', ' ');
        return wanted == "" || text.Replace('_', ' ').Contains(wanted, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>
    /// Whether each word typed is in one of the texts, in any order: "canon 105" finds "Canon 105mm M68" and
    /// "105 canon" too. A space and an underscore both part words. True when nothing was typed.
    /// </summary>
    public static bool WordsIn(string typed, params string[] texts)
    {
        string[] words = typed.Split([' ', '_'], StringSplitOptions.RemoveEmptyEntries);
        return words.All(word => texts.Any(text => text.Contains(word, StringComparison.CurrentCultureIgnoreCase)));
    }
}
