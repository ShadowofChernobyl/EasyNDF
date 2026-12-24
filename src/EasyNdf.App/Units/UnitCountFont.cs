using System.IO;
using System.Windows;
using System.Windows.Media;

namespace EasyNdf.App.Units;

/// <summary>A number drawn on a card in <see cref="UnitCountFont"/>.</summary>
public interface ICountFontMark
{
    /// <summary>The font the number is drawn in.</summary>
    FontFamily FontFamily { set; }

    /// <summary>The font's weight.</summary>
    FontWeight FontWeight { set; }
}

/// <summary>
/// The font a card's numbers are drawn in, which every number shown follows: the game's own (Liberator, read from its
/// archives by <see cref="Data.Game.GameFonts"/>) once a source is read, else the app's font in bold. A source read
/// later puts its game's font in place on every tile shown.
/// </summary>
/// <remarks>
/// Tuned for speed: the numbers are told of a new font themselves. As a resource of the app's, WPF went through
/// everything in the app for it, which held the window for a third of a second as a source was read. Keep it that way
/// when tidying.
/// </remarks>
public static class UnitCountFont
{
    private static FontFamily? family;
    private static FontWeight weight;

    /// <summary>Every number that follows the font; dropped as they are thrown away.</summary>
    private static readonly List<WeakReference<ICountFontMark>> marks = [];

    /// <summary>Gives a number the font now, and each font after it.</summary>
    public static void Follow(ICountFontMark mark)
    {
        // the list is tidied now and then, so thrown-away numbers do not pile up in it
        if (marks.Count % 1000 == 999) marks.RemoveAll(reference => !reference.TryGetTarget(out _));
        marks.Add(new WeakReference<ICountFontMark>(mark));
        if (family is not null) Give(mark);
    }

    private static void Give(ICountFontMark mark)
    {
        mark.FontFamily = family!;
        mark.FontWeight = weight;
    }

    /// <summary>Uses the game's font file, or the app's font in bold when there is none or it cannot be read.</summary>
    public static void Use(string? fontFile)
    {
        // the game's font is a medium weight of its own: made bold again, it would be smudged
        (family, weight) = FamilyIn(fontFile) is FontFamily game ? (game, FontWeights.Normal) : (Application.Current.Resources["ui-font"] as FontFamily, FontWeights.Bold);
        if (family is null) return;
        foreach (WeakReference<ICountFontMark> reference in marks.ToArray())
            if (reference.TryGetTarget(out ICountFontMark? mark)) Give(mark);
    }

    /// <summary>The font family in a font file; null when there is no file or it holds no font.</summary>
    private static FontFamily? FamilyIn(string? fontFile)
    {
        if (fontFile is null || !File.Exists(fontFile)) return null;
        try
        {
            return Fonts.GetFontFamilies(new Uri(Path.GetFullPath(fontFile))).FirstOrDefault();
        }
        catch (Exception problem) when (problem is IOException or UriFormatException or ArgumentException)
        {
            return null;
        }
    }
}
