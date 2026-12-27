using EasyNdf.Engine.Editing;
using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>What the checks between files read of a text and its values.</summary>
internal static class Reading
{
    /// <summary>
    /// What is wanted of each declaration of a text, in its order; one that does not read is left out, as the syntax check
    /// reports it. Tuned for speed: the declarations are read several at a time, each on its own, so a file of 30 MB takes
    /// a quarter of a second and its values are let go of at once. Keep it that way when tidying.
    /// </summary>
    public static List<T> Of<T>(string text, Func<Declaration, T?> wanted) where T : class
    {
        List<(int Start, int End)> stretches = [.. NdfChecker.DeclarationStretches(text)];
        var made = new T?[stretches.Count];
        Parallel.For(0, stretches.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, index =>
        {
            try
            {
                foreach (Declaration declaration in Parser.Parse(text[stretches[index].Start..stretches[index].End]).Declarations) made[index] ??= wanted(declaration);
            }
            catch (NdfParseException) { }
        });
        return [.. made.OfType<T>()];
    }

    /// <summary>A value an object gives a name; null when it gives none, or nil.</summary>
    public static NdfValue? Of(this ObjectValue item, string name)
    {
        foreach (Property property in item.Properties)
            if (property.Name == name && !property.IsMemberDeclaration) return property.Value is ScalarValue { Kind: ScalarKind.Nil } ? null : property.Value;
        return null;
    }

    /// <summary>The name a reference, a path or a plain word ends with: Descriptor_Unit_X of $/GFX/Unit/Descriptor_Unit_X; null for anything else.</summary>
    public static string? Name(this NdfValue? value) =>
        value is ScalarValue { Kind: ScalarKind.Reference or ScalarKind.Path or ScalarKind.Identifier } scalar ? scalar.Text[(scalar.Text.LastIndexOf('/') + 1)..] : null;

    /// <summary>A quoted text without its quotes; null for anything else.</summary>
    public static string? Text(this NdfValue? value) => value is ScalarValue { Kind: ScalarKind.String, Text.Length: >= 2 } scalar ? scalar.Text[1..^1] : null;

    /// <summary>A plain number; null for anything else.</summary>
    public static double? Number(this NdfValue? value) =>
        value is ScalarValue { Kind: ScalarKind.Number } scalar && double.TryParse(scalar.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number) ? number : null;

    /// <summary>A plain whole number; null for anything else.</summary>
    public static int? Whole(this NdfValue? value) => value.Number() is double number && number == Math.Floor(number) && Math.Abs(number) < int.MaxValue ? (int)number : null;

    /// <summary>Whether a value is True.</summary>
    public static bool IsTrue(this NdfValue? value) => value is ScalarValue { Kind: ScalarKind.Identifier } scalar && scalar.Text.Equals("True", StringComparison.OrdinalIgnoreCase);

    /// <summary>A list's items; none for anything else.</summary>
    public static IReadOnlyList<NdfValue> Items(this NdfValue? value) => value is ListValue list ? list.Items : [];
}
