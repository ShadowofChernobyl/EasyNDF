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

    private static ListValue UnitList(string text) =>
        (ListValue)((ObjectValue)Parser.Parse(text).Declarations[0].Value).Properties.First(p => p.Name == "UnitRuleList").Value;
}
