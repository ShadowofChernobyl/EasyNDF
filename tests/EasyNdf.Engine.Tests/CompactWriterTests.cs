using System.Text;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Rules;
using EasyNdf.Engine.Text;
using EasyNdf.Engine.Writing;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// The edit log's text of a list is made directly by CanonicalWriter.WriteCompact; it must be exactly the canonical text
/// with its white space taken out, as it was made before, so the Details pane and Mod Conflicts read the same values.
/// </summary>
public class CompactWriterTests
{
    private const string File =
        "export Descriptor_Deck_Division_A_Rule is TDeckDivisionRule\n(\n" +
        "    UnitRuleList = [\n" +
        "        TDeckUniteRule\n        (\n            UnitDescriptor = $/GFX/Unit/Descriptor_Unit_A // a comment\n" +
        "            NumberOfUnitInPackXPMultiplier = [1.0, 0.75, 0.5, 0.0]\n            Name = \"two words\"\n        ),\n    ]\n" +
        "    Pairs = MAP [ (EDamage/Kinetic, 3), (~/Other, -2 + 5 * (1 / 4)) ]\n" +
        "    Flags = Flag/A | Flag/B\n" +
        "    Inner is TInner ( X = 1 /* old */ )\n)\n";

    private static string Stripped(string text)
    {
        var output = new StringBuilder();
        foreach (char c in text) if (!JsText.IsWhiteSpace(c)) output.Append(c);
        return output.ToString();
    }

    private static IEnumerable<NdfValue> Every(NdfValue value)
    {
        yield return value;
        IEnumerable<NdfValue> inner = value switch
        {
            ObjectValue obj => obj.Properties.Select(p => p.Value),
            ListValue list => list.Items,
            PairValue pair => [pair.First, pair.Second],
            AssignValue assign => [assign.Value],
            BinaryValue binary => [binary.Left, binary.Right],
            WrappedValue wrapped => [wrapped.Inner],
            _ => [],
        };
        foreach (NdfValue each in inner.SelectMany(Every)) yield return each;
    }

    [Fact]
    public void Compact_text_is_the_canonical_text_without_white_space()
    {
        NdfDocument document = Parser.Parse(File);
        int checkedValues = 0;
        foreach (NdfValue value in document.Declarations.SelectMany(d => Every(d.Value)))
        {
            Assert.Equal(Stripped(CanonicalWriter.Write(value)), CanonicalWriter.WriteCompact(value));
            checkedValues++;
        }
        Assert.True(checkedValues > 20);
    }

    [Fact]
    public void An_insert_logs_the_list_before_and_after_as_before()
    {
        var engine = new NdfEngine();
        engine.Load(File);
        var rule = new Rule
        {
            Name = "add a unit",
            Kind = "Edit",
            LogicGate = "All",
            Actions = [new RuleAction { Target = "UnitRuleList", Operator = "Insert [array]", Value = "LastIndex: TDeckUniteRule ( UnitDescriptor = $/GFX/Unit/Descriptor_Unit_B )" }],
        };
        RunResult result = engine.Run([rule], new RunOptions { LogLimit = 10, WantText = true });
        EditLogEntry entry = Assert.Single(result.Logs[0]);

        // as made before: the whole list written, its white space taken out, then the log's usual trimming
        string before = Stripped(CanonicalWriter.Write(UnitList(File)));
        string after = Stripped(CanonicalWriter.Write(UnitList(result.Text!)));
        EditLogEntry expected = EditLogEntry.OfChange(entry.Descriptor, entry.Target, before, after);
        Assert.Equal(expected.Old, entry.Old);
        Assert.Equal(expected.New, entry.New);
        Assert.Equal(expected.NewPrint, entry.NewPrint);
        Assert.Contains("Descriptor_Unit_B", entry.New, StringComparison.Ordinal);
    }

    /// <summary>A long list isn't written out whole for the log: the entry is the same as if it were, wherever the item goes and however long the items are.</summary>
    [Fact]
    public void An_insert_into_a_long_list_logs_the_same_as_the_whole_list_would()
    {
        var random = new Random(20270101);
        for (int round = 0; round < 300; round++)
        {
            bool isMap = random.Next(2) == 0;
            string Item(string name) => isMap ? $"(~/{name}, {random.Next(1, 99999)})" : random.Next(3) == 0 ? $"TRule(Unit = ~/{name} Names = [{string.Join(", ", Enumerable.Range(0, random.Next(1, 30)).Select(n => "'" + name + n + "'"))}])" : "~/" + name;
            int count = random.Next(95, 260), at = random.Next(5) switch { 0 => 0, 1 => count, 2 => random.Next(0, 4), 3 => count - random.Next(0, 4), _ => random.Next(0, count + 1) };
            List<string> items = [.. Enumerable.Range(0, count).Select(n => Item("Unit_" + new string((char)('a' + random.Next(26)), random.Next(1, 40)) + "_" + n))];
            // one with no list in it, as the item is logged as typed, without the comma the writer ends a list with
            string name = "New_Unit_" + new string('n', random.Next(1, 200)), added = isMap ? Item(name) : "~/" + name;
            string text = "Holder is THolder\n(\n    Things = " + (isMap ? "MAP" : "") + "[" + string.Join(", ", items) + "]\n)\n";
            var engine = new NdfEngine();
            engine.Load(text);
            var rule = new Rule { Name = "add", Kind = "Edit", LogicGate = "All", Actions = [new RuleAction { Target = "Things", Operator = "Insert [array]", Value = at + ": " + added }] };
            RunResult result = engine.Run([rule], new RunOptions { LogLimit = 10, WantText = true });
            EditLogEntry entry = Assert.Single(result.Logs[0]);

            string Whole(string of) => CanonicalWriter.WriteCompact(((ObjectValue)Parser.Parse(of).Declarations[0].Value).Properties.Single().Value);
            EditLogEntry expected = EditLogEntry.OfChange(entry.Descriptor, entry.Target, Whole(text), Whole(result.Text!));
            Assert.Equal(expected.Old, entry.Old);
            Assert.Equal(expected.New, entry.New);
            Assert.Equal((expected.OldLeftOut, expected.NewLeftOut), (entry.OldLeftOut, entry.NewLeftOut));
            Assert.True(entry.AddsOnly);
        }
    }

    private static ListValue UnitList(string text) =>
        (ListValue)((ObjectValue)Parser.Parse(text).Declarations[0].Value).Properties.First(p => p.Name == "UnitRuleList").Value;
}
