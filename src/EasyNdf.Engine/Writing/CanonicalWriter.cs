using System.Text;
using EasyNdf.Engine.Ndf;

namespace EasyNdf.Engine.Writing;

/// <summary>
/// Writes a value from scratch in one fixed layout, without comments.
/// </summary>
/// <remarks>
/// This is not how exported files are written (see <see cref="ExportWriter"/>). It is the text conditions and the edit
/// log read, so a rule sees the same text whatever layout the file itself uses. The layout is that of the original
/// desktop app's writer: four spaces per level, property names padded to 34 characters.
/// </remarks>
public static class CanonicalWriter
{
    /// <summary>The text of one value.</summary>
    public static string Write(NdfValue value)
    {
        var output = new StringBuilder();
        WriteValue(value, output, indent: 0);
        return output.ToString();
    }

    /// <summary>The text of a whole declaration, ending with a line break.</summary>
    public static string Write(Declaration declaration)
    {
        var output = new StringBuilder();
        WriteDeclaration(declaration, output);
        return output.ToString();
    }

    /// <summary>Appends a declaration to the output.</summary>
    public static void WriteDeclaration(Declaration declaration, StringBuilder output)
    {
        if (declaration.IsUnnamed)
        {
            output.Append("unnamed ");
        }
        else
        {
            if (declaration.IsExported) output.Append("export ");
            output.Append(declaration.Prefix);
            output.Append(declaration.Name);
            if (declaration.TemplateParameters != "") output.Append('\n').Append(declaration.TemplateParameters);
            output.Append(" is ");
        }
        WriteValue(declaration.Value, output, indent: 0);
        output.Append('\n');
    }

    private static void NewLine(StringBuilder output, int indent)
    {
        output.Append('\n');
        for (int i = 0; i < indent; i++) output.Append("    ");
    }

    private static void WriteValue(NdfValue value, StringBuilder output, int indent)
    {
        switch (value)
        {
            case ObjectValue obj:
                output.Append(obj.TypeName);
                NewLine(output, indent);
                output.Append('(');
                foreach (var property in obj.Properties)
                {
                    NewLine(output, indent + 1);
                    if (property.IsMemberDeclaration) output.Append(property.Name).Append(" is ");
                    else output.Append(property.Name.PadRight(34)).Append("= ");
                    WriteValue(property.Value, output, indent + 1);
                }
                NewLine(output, indent);
                output.Append(')');
                break;

            case ListValue list:
                if (list.TypeName is not null) output.Append(list.TypeName);
                output.Append('[');
                foreach (var item in list.Items)
                {
                    NewLine(output, indent + 1);
                    WriteValue(item, output, indent + 1);
                    output.Append(',');
                }
                NewLine(output, indent);
                output.Append(']');
                break;

            case PairValue pair:
                output.Append('(');
                WriteValue(pair.First, output, indent);
                output.Append(pair.Kind == PairKind.Pair ? ", " : " | ");
                WriteValue(pair.Second, output, indent);
                output.Append(')');
                break;

            case AssignValue assign:
                output.Append(assign.Name).Append(" is ");
                WriteValue(assign.Value, output, indent);
                break;

            case BinaryValue binary:
                WriteValue(binary.Left, output, indent);
                output.Append(binary.Operator != "" ? " " + binary.Operator + " " : " ");
                WriteValue(binary.Right, output, indent);
                break;

            case WrappedValue { Kind: WrapKind.Parentheses } wrapped:
                output.Append('(');
                WriteValue(wrapped.Inner, output, indent);
                output.Append(')');
                break;

            case WrappedValue wrapped:
                output.Append('-');
                WriteValue(wrapped.Inner, output, indent);
                break;

            case ScalarValue { Kind: ScalarKind.Raw } raw:
                output.Append(CommentText.StripForConditions(raw.Text));
                break;

            case ScalarValue scalar:
                output.Append(scalar.Text);
                break;
        }
    }

    /// <summary>
    /// The text of <see cref="Write(NdfValue)"/> with every white-space character left out, as the edit log keeps a
    /// list. Tuned for speed: made directly, without first writing the layout (indents, names padded to 34) only to take
    /// it out again; a rule set inserting thousands of units into a division's list wrote that list twice per insert.
    /// It must give exactly what stripping Write's text gives (CanonicalWriterTests checks it); change both together.
    /// </summary>
    public static string WriteCompact(NdfValue value)
    {
        var output = new StringBuilder();
        WriteCompactValue(value, output);
        return output.ToString();
    }

    /// <summary><see cref="WriteCompact(NdfValue)"/> appended to a buffer.</summary>
    public static void WriteCompact(NdfValue value, StringBuilder output) => WriteCompactValue(value, output);

    private static void WriteCompactValue(NdfValue value, StringBuilder output)
    {
        switch (value)
        {
            case ObjectValue obj:
                AppendBare(output, obj.TypeName);
                output.Append('(');
                foreach (var property in obj.Properties)
                {
                    AppendBare(output, property.Name);
                    output.Append(property.IsMemberDeclaration ? "is" : "=");
                    WriteCompactValue(property.Value, output);
                }
                output.Append(')');
                break;

            case ListValue list:
                if (list.TypeName is not null) AppendBare(output, list.TypeName);
                output.Append('[');
                foreach (var item in list.Items)
                {
                    WriteCompactValue(item, output);
                    output.Append(',');
                }
                output.Append(']');
                break;

            case PairValue pair:
                output.Append('(');
                WriteCompactValue(pair.First, output);
                output.Append(pair.Kind == PairKind.Pair ? ',' : '|');
                WriteCompactValue(pair.Second, output);
                output.Append(')');
                break;

            case AssignValue assign:
                AppendBare(output, assign.Name);
                output.Append("is");
                WriteCompactValue(assign.Value, output);
                break;

            case BinaryValue binary:
                WriteCompactValue(binary.Left, output);
                AppendBare(output, binary.Operator);
                WriteCompactValue(binary.Right, output);
                break;

            case WrappedValue { Kind: WrapKind.Parentheses } wrapped:
                output.Append('(');
                WriteCompactValue(wrapped.Inner, output);
                output.Append(')');
                break;

            case WrappedValue wrapped:
                output.Append('-');
                WriteCompactValue(wrapped.Inner, output);
                break;

            case ScalarValue { Kind: ScalarKind.Raw } raw:
                AppendBare(output, CommentText.StripForConditions(raw.Text));
                break;

            case ScalarValue scalar:
                AppendBare(output, scalar.Text);
                break;
        }
    }

    /// <summary>Appends a text without its white-space characters.</summary>
    private static void AppendBare(StringBuilder output, string? text)
    {
        if (text is null) return;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!Text.JsText.IsWhiteSpace(text[i])) continue;
            output.Append(text, start, i - start);
            start = i + 1;
        }
        output.Append(text, start, text.Length - start);
    }

    /// <summary>
    /// The text a rule sees for a single value. A calculation such as 5 * 60 is written out; other values give their text.
    /// </summary>
    public static string PrimitiveText(NdfValue value) => value switch
    {
        BinaryValue or WrappedValue => Write(value),
        ScalarValue scalar => scalar.Text,
        _ => "",
    };
}
