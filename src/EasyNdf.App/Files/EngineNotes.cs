using System.Text.RegularExpressions;
using EasyNdf.App.Text;

namespace EasyNdf.App.Files;

/// <summary>
/// The notes the rules write while they run ("Removed from the file.", "Not run. The rule needs a target."), as Details
/// shows them: in the chosen language. The rules write them in English, as the Export log keeps them; a note not
/// listed here (a rule's own note, a check's message, a formula's error) is shown as written.
/// </summary>
public static class EngineNotes
{
    /// <summary>Notes said whole, the parts in quotes or numbers taken as blanks.</summary>
    private static readonly (Regex Pattern, string Key)[] Whole =
    [
        (Exactly("Removed from the file."), "Files.Details.Note.RemovedFromFile"),
        (Exactly("Removed from its list."), "Files.Details.Note.RemovedFromList"),
        (Exactly("Not removed. It is not in a list."), "Files.Details.Note.NotInList"),
        (Exactly("Nothing removed. A Remove rule needs at least one condition."), "Files.Details.Note.RemoveNeedsCondition"),
        (Exactly("Nothing replaced. The text to find is empty."), "Files.Details.Note.NothingToFind"),
        (Exactly("No descriptor with this name in the file."), "Files.Details.Note.NoSuchDescriptor"),
        (Pattern("No property named \"(?<name>.+)\" in this descriptor\\."), "Files.Details.Note.NoSuchProperty"),
        (Pattern("The file \"(?<path>.+)\" could not be read\\. Nothing was read from it\\."), "Files.Details.Note.FileUnread"),
        (Exactly("The new name has no {Title}, so every copy would get the same name: only the first is made."), "Files.Details.Note.NoTitleToken"),
        (Exactly(EasyNdf.Engine.Rules.RuleRunner.OnlyConstantsNote), "Files.Details.Note.OnlyConstants"),
        (Pattern("\"(?<column>.+)\" was left alone\\. \"(?<value>.*)\" is not a number\\. Write decimals with a point, like 1\\.5, and leave out any other text\\."), "Files.Details.Note.ColumnNotANumber"),
    ];

    /// <summary>A first sentence that says what was not done, and its text with the reason as {reason}.</summary>
    private static readonly (string English, string Key)[] Openings =
    [
        ("Not run. ", "Files.Details.Note.NotRun"),
        ("Not added. ", "Files.Details.Note.NotAdded"),
        ("Not cloned. ", "Files.Details.Note.NotCloned"),
    ];

    /// <summary>The reasons that follow an opening.</summary>
    private static readonly (Regex Pattern, string Key)[] Reasons =
    [
        (Exactly("The rule needs an object type."), "Files.Details.Note.NeedsObjectType"),
        (Exactly("The rule needs a target."), "Files.Details.Note.NeedsTarget"),
        (Exactly("The rule needs a target and a number."), "Files.Details.Note.NeedsTargetAndNumber"),
        (Exactly("The table needs a header row, a name column and at least one property column."), "Files.Details.Note.TableShape"),
        (Exactly("The rule needs a source file."), "Files.Details.Note.NeedsSourceFile"),
        (Pattern("\"(?<file>.+)\" is not on the Files tab\\."), "Files.Details.Note.NotOnFilesTab"),
        (Pattern("\"(?<value>.*)\" is not a whole number\\."), "Files.Details.Note.NotWholeNumber"),
        (Pattern("In \"(?<label>.*)\", \"(?<value>.*)\" is not a number\\. Write decimals with a point, like 1\\.5, and leave out any other text\\."), "Files.Details.Note.NotANumberIn"),
        (Exactly("The descriptor text is empty."), "Files.Details.Note.EmptyText"),
        (Exactly("The text holds no descriptor."), "Files.Details.Note.NoDescriptorInText"),
        (Exactly("\"Only add when\" needs at least one condition."), "Files.Details.Note.AddWhenNeedsCondition"),
        (Exactly("No descriptor passes the conditions."), "Files.Details.Note.NonePass"),
        (Pattern("1 descriptor passes the conditions\\."), "Files.Details.Note.OnePasses"),
        (Pattern("(?<count>[0-9]+) descriptors pass the conditions\\."), "Files.Details.Note.SomePass"),
        (Exactly("The rule needs a new name."), "Files.Details.Note.NeedsNewName"),
        (Exactly("\"Each descriptor that passes\" needs at least one condition."), "Files.Details.Note.EachNeedsCondition"),
        (Exactly("The rule needs a source name and a new name."), "Files.Details.Note.NeedsBothNames"),
        (Pattern("\"(?<name>.+)\" is not a valid descriptor name\\."), "Files.Details.Note.BadName"),
        (Pattern("\"(?<name>.+)\" was not found\\."), "Files.Details.Note.NotFound"),
    ];

    /// <summary>The note in the chosen language; as written when it is not one the rules write.</summary>
    public static string Shown(string note) => Translated(note) ?? note;

    /// <summary>The note in the chosen language; null when it is not one the rules write.</summary>
    public static string? Translated(string note)
    {
        if (Said(Whole, note) is string whole) return whole;
        foreach ((string english, string key) in Openings)
            if (note.StartsWith(english, StringComparison.Ordinal) && Said(Reasons, note[english.Length..]) is string reason)
                return Texts.Get(key, ("reason", reason));
        return null;
    }

    private static string? Said((Regex Pattern, string Key)[] table, string text)
    {
        foreach ((Regex pattern, string key) in table)
        {
            Match match = pattern.Match(text);
            if (!match.Success) continue;
            var blanks = pattern.GetGroupNames().Where(name => !char.IsDigit(name[0]))
                .Select(name => (name, (object?)(name == "count" ? Texts.Number(int.Parse(match.Groups[name].Value, System.Globalization.CultureInfo.InvariantCulture)) : match.Groups[name].Value))).ToArray();
            return Texts.Get(key, blanks);
        }
        return null;
    }

    private static Regex Exactly(string text) => Pattern(Regex.Escape(text));

    private static Regex Pattern(string pattern) => new("\\A" + pattern + "\\z", RegexOptions.CultureInvariant);
}
