using System.Text.Json;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Engine.Mods;

namespace EasyNdf.Data.Finding;

/// <summary>
/// What the Mods tab's search knows of a rule set's rules, by their places: enough for finding by name and for every
/// choice of the filter. Tuned for speed and memory: read from the rules' text without making JSON objects of it, and
/// kept with rules put away (<see cref="PackedBytes"/>), so searching every mod unpacks no rule set for good. Keep it
/// that way when tidying.
/// </summary>
public sealed class RuleFacts
{
    /// <summary>The rules' names; "" for one without a name.</summary>
    public required string[] Names { get; init; }

    /// <summary>The rules' types: "Edit", "Add"... "Group" for a group's heading.</summary>
    public required string[] Kinds { get; init; }

    /// <summary>Whether each rule runs as far as its rule set goes: its switch is on, and its group's.</summary>
    public required bool[] AreOn { get; init; }

    /// <summary>The place of the heading each rule is under; -1 for a rule in no group, and for a heading.</summary>
    public required int[] Headings { get; init; }

    /// <summary>The names of the files each rule says it writes (a File rule's, an Armory rule's), a line each; null for a rule that says none.</summary>
    public required string?[] Files { get; init; }

    /// <summary>How many rules there are, group headings among them.</summary>
    public int Count => Names.Length;

    /// <summary>Whether a rule is a group's heading.</summary>
    public bool IsHeading(int place) => Kinds[place] == GroupKind;

    private const string GroupKind = "Group";

    /// <summary>What <see cref="Of"/> keeps with rules put away.</summary>
    private static readonly object Kept = new();

    /// <summary>The facts of rules put away: read once, from any thread, as those never change.</summary>
    public static RuleFacts Of(PackedBytes rules) => (RuleFacts)rules.WorkedOut.GetOrAdd(Kept, _ => Read(rules.Unpack()));

    /// <summary>The facts of a rule set as it is now, on the thread its rules are changed on.</summary>
    public static RuleFacts In(ModPreset ruleSet) => ruleSet.PackedRules is PackedBytes rules ? Of(rules) : Read(ruleSet.RulesUtf8());

    /// <summary>Whether <see cref="Of"/> has read them before.</summary>
    internal static bool AreKeptWith(PackedBytes rules) => rules.WorkedOut.ContainsKey(Kept);

    /// <summary>Lets go of what <see cref="Of"/> kept, once nothing is searched for any more.</summary>
    internal static void LetGoOf(PackedBytes rules) => rules.WorkedOut.TryRemove(Kept, out _);

    /// <summary>The rule types' names, so the thousands of rules share a dozen texts.</summary>
    private static readonly string[] KnownKinds = [.. RuleLoading.Kinds.Keys];

    /// <summary>Reads the facts from the rules' text (UTF-8).</summary>
    internal static RuleFacts Read(byte[] text)
    {
        List<string> names = [], kinds = [];
        List<bool> on = [];
        List<int> headings = [];
        List<string?> files = [];
        // the heading the rules read now are under, and whether it is on
        int heading = -1;
        bool headingIsOn = true;
        var reader = new Utf8JsonReader(text);
        reader.Read();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            string name = "", kind = "Edit";
            bool isOn = true, isOut = false;
            string? file = null;
            if (reader.TokenType == JsonTokenType.StartObject)
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    if (reader.ValueTextEquals("Name"u8)) name = TextAt(ref reader) ?? "";
                    else if (reader.ValueTextEquals("Kind"u8)) kind = KindAt(ref reader);
                    else if (reader.ValueTextEquals("Enabled"u8)) { reader.Read(); isOn = reader.TokenType != JsonTokenType.False; reader.Skip(); }
                    else if (reader.ValueTextEquals("OutOfGroup"u8)) isOut = IsTruthyAt(ref reader);
                    else if (reader.ValueTextEquals("Params"u8)) FilesIn(ref reader, ref file, inParams: true);
                    else if (reader.ValueTextEquals(DivisionChangeRules.ArmoryKey)) FilesIn(ref reader, ref file, inParams: false);
                    else { reader.Read(); reader.Skip(); }
                }
            else reader.Skip();
            // as the rule list draws groups: a heading starts one, a rule marked out of it ends it (RulesModel.GroupEnds.cs)
            bool isHeading = kind == GroupKind;
            if (isHeading) (heading, headingIsOn) = (names.Count, isOn);
            else if (isOut) (heading, headingIsOn) = (-1, true);
            headings.Add(isHeading ? -1 : heading);
            on.Add(isOn && (isHeading || headingIsOn));
            names.Add(name);
            kinds.Add(kind);
            files.Add(isHeading ? null : file);
        }
        return new RuleFacts { Names = [.. names], Kinds = [.. kinds], AreOn = [.. on], Headings = [.. headings], Files = [.. files] };
    }

    /// <summary>The text of the property the reader is at; null when it holds something else, which is passed over.</summary>
    private static string? TextAt(ref Utf8JsonReader reader)
    {
        reader.Read();
        if (reader.TokenType == JsonTokenType.String) return reader.GetString();
        reader.Skip();
        return null;
    }

    private static string KindAt(ref Utf8JsonReader reader)
    {
        reader.Read();
        if (reader.TokenType != JsonTokenType.String) { reader.Skip(); return "Edit"; }
        foreach (string known in KnownKinds) if (reader.ValueTextEquals(known)) return known;
        return reader.GetString() is { Length: > 0 } other ? other : "Edit";
    }

    /// <summary>As <see cref="JsonValues.IsTruthy"/>, of the property the reader is at.</summary>
    private static bool IsTruthyAt(ref Utf8JsonReader reader)
    {
        reader.Read();
        switch (reader.TokenType)
        {
            case JsonTokenType.False or JsonTokenType.Null: return false;
            case JsonTokenType.String: return reader.ValueSpan.Length > 0;
            case JsonTokenType.Number: return !reader.TryGetDouble(out double number) || number != 0;
            default: reader.Skip(); return true;
        }
    }

    /// <summary>
    /// Adds the files a rule says it writes, by name: a File rule's destination, in its Params, or what a rule made from
    /// the Armory is for and copies (<see cref="ArmoryFileAndTextRules.PathsWrittenBy"/>).
    /// </summary>
    private static void FilesIn(ref Utf8JsonReader reader, ref string? files, bool inParams)
    {
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); return; }
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (inParams ? reader.ValueTextEquals(FileAndTextRules.DestinationKey)
                : reader.ValueTextEquals(DivisionChangeRules.FileKey) || reader.ValueTextEquals(DivisionExtras.PackFileKey) || reader.ValueTextEquals(DivisionChangeRules.PicturePathKey))
                AddFile(ref files, TextAt(ref reader));
            else if (!inParams && reader.ValueTextEquals(ArmoryFileAndTextRules.WritesKey)) TextsIn(ref reader, ref files, "");
            else if (!inParams && reader.ValueTextEquals(Units.UnitChangeRules.CarriedFilesKey)) TextsIn(ref reader, ref files, "Path");
            else { reader.Read(); reader.Skip(); }
        }
    }

    /// <summary>Adds the files of a list: its texts, or a property of each of its objects.</summary>
    private static void TextsIn(ref Utf8JsonReader reader, ref string? files, string property)
    {
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartArray) { reader.Skip(); return; }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String && property == "") AddFile(ref files, reader.GetString());
            else if (reader.TokenType == JsonTokenType.StartObject && property != "")
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                    if (reader.ValueTextEquals(property)) AddFile(ref files, TextAt(ref reader));
                    else { reader.Read(); reader.Skip(); }
            else reader.Skip();
        }
    }

    private static void AddFile(ref string? files, string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        string name = path[(Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1)..];
        files = files is null ? name : files + "\n" + name;
    }
}
