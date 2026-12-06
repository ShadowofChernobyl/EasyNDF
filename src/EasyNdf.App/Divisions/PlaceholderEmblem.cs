using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.Data;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The emblem a generated division starts with: a plain grey shield, so the game shows a placeholder rather than an
/// empty space until the user picks one. Not the nation's flag, which the game's screens show beside the emblem
/// already. Kept with the user's own pictures, so the export copies it into the mod as it copies theirs.
/// </summary>
internal static class PlaceholderEmblem
{
    /// <summary>Its file's name in the app's Pictures folder.</summary>
    public const string FileName = "PlaceholderEmblem.png";

    /// <summary>Its side, in pixels.</summary>
    private const int Side = 256;

    /// <summary>Its file, written the first time; null when it cannot be written.</summary>
    public static string? Kept()
    {
        string path = Path.Combine(AppData.Current.Folders?.Pictures ?? AppFolders.TemporaryPictures, FileName);
        if (File.Exists(path)) return path;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Png());
            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The shield as a plain .png: 8-bit colour with transparency, not interlaced, as the game's tools read.</summary>
    private static byte[] Png()
    {
        var shield = Geometry.Parse("M128,18 L222,50 L222,126 C222,186 182,222 128,242 C74,222 34,186 34,126 L34,50 Z");
        var fill = new SolidColorBrush(Color.FromRgb(0x4A, 0x52, 0x4C));
        var edge = new Pen(new SolidColorBrush(Color.FromRgb(0x98, 0xA3, 0x9B)), 10) { LineJoin = PenLineJoin.Round };
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen()) context.DrawGeometry(fill, edge, shield);
        var bitmap = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder { Interlace = PngInterlaceOption.Off };
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0)));
        using var bytes = new MemoryStream();
        encoder.Save(bytes);
        return bytes.ToArray();
    }
}
