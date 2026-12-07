using System.Windows;
using System.Windows.Media;
using EasyNdf.App.Rules;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace EasyNdf.App.Editor;

/// <summary>
/// Colours what a rule's value holds beyond NDF, over the NDF colours: the list position before the colon and
/// <c>{Variable}</c> names (<see cref="RuleTextColours.ValueExtras"/>), so the Value popup shows the value in the same
/// colours as the row window's Value box it opened from.
/// </summary>
public sealed class VariableColourizer : DocumentColorizingTransformer
{
    protected override void ColorizeLine(DocumentLine line)
    {
        string text = CurrentContext.Document.Text;
        int lineEnd = line.Offset + line.Length;
        foreach ((int start, int length, string colour) in RuleTextColours.ValueExtras(text))
        {
            int from = Math.Max(start, line.Offset), to = Math.Min(start + length, lineEnd);
            if (from >= to || Application.Current.TryFindResource(colour) is not Brush brush) continue;
            ChangeLinePart(from, to, element => element.TextRunProperties.SetForegroundBrush(brush));
        }
    }
}
