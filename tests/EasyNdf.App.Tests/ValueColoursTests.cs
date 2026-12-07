using EasyNdf.App.Rules;
using EasyNdf.Engine.Editing;

namespace EasyNdf.App.Tests;

/// <summary>
/// The row window's Value box and its Value popup colour a value alike: the popup is the File Editor's box (NDF colours)
/// with the value's extras drawn over them, and the Value box must give each character the same colour.
/// </summary>
public sealed class ValueColoursTests
{
    [Theory]
    [InlineData("{RangeMultiplier}")]
    [InlineData("LastIndex - 1: $/GFX/Weapon/Ammo_X")]
    [InlineData("FirstIndex: 'Text'")]
    [InlineData("~/TAcknowUnitType_Reco")]
    [InlineData("-3.5")]
    [InlineData("True")]
    [InlineData("TFormationModuleDescriptor(TypeUnitFormation = 'Reco')")]
    [InlineData("[1, 2, {Scale}]")]
    [InlineData("MAP [(1, 'a')]")]
    [InlineData("TDescriptor\n(\n    Name = 'A{Var}' // note\n)")]
    [InlineData("\"multi\r\nline\"")]
    public void ValueBoxMatchesTheValuePopup(string value)
    {
        Assert.Equal(PopupColours(value), BoxColours(value));
    }

    // each character's colour in the Value box ("ink" where uncoloured); line breaks left out
    private static string[] BoxColours(string text)
    {
        string[] colours = Enumerable.Repeat("ink", text.Length).ToArray();
        foreach (ColouredPiece piece in RuleTextColours.Pieces(text, RuleTextKind.Value))
            for (int i = piece.Start; i < piece.Start + piece.Length; i++) colours[i] = piece.Colour;
        return Breaks(text, colours);
    }

    // each character's colour in the popup: NDF colours line by line, then the extras over them
    private static string[] PopupColours(string text)
    {
        string[] colours = Enumerable.Repeat("ink", text.Length).ToArray();
        string[] lines = text.Split('\n');
        int offset = 0, block = 0;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');
            (List<ColouredPart> parts, int endsInside) = NdfColouring.ColourLine(line, block);
            foreach (ColouredPart part in parts)
                for (int i = part.Start; i < part.End; i++) colours[offset + i] = "s-" + part.Colour;
            block = endsInside;
            offset += raw.Length + 1;
        }
        foreach ((int start, int length, string colour) in RuleTextColours.ValueExtras(text))
            for (int i = start; i < start + length; i++) colours[i] = colour;
        return Breaks(text, colours);
    }

    private static string[] Breaks(string text, string[] colours) =>
        [.. colours.Select((colour, i) => text[i] is '\r' or '\n' ? "break" : colour)];
}
