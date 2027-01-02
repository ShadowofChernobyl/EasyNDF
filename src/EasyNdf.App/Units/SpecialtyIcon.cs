using System.Windows.Controls;
using System.Windows.Media;

namespace EasyNdf.App.Units;

/// <summary>
/// A unit specialty's picture from the game (UnitSpecialties.ndf), such as Leader's, drawn as the game draws it: most
/// are light shapes, some in colour (Resolute's red flag). Read in the background, as the units' pictures are. A
/// specialty a mod adds may have a picture of the user's own: its source is then the file's full path.
/// </summary>
public sealed class SpecialtyIcon : Image
{
    /// <summary>The width the game's specialty pictures are read at, enough for the sizes they are drawn at.</summary>
    private const double ReadWidth = 60;

    private readonly string source;
    private readonly double readWidth;

    /// <summary>A specialty's picture, <paramref name="size"/> pixels square.</summary>
    /// <param name="source">Its picture's path in the game.</param>
    /// <param name="size">How big it is drawn.</param>
    /// <param name="readWidth">The width it is read at, for one drawn bigger than a specialty's.</param>
    public SpecialtyIcon(string source, double size, double readWidth = ReadWidth)
    {
        this.source = source;
        this.readWidth = readWidth;
        Width = size;
        Height = size;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => Load();
    }

    private async void Load()
    {
        if (Source is not null) return;
        // a picture of the user's own (a specialty a mod adds): read from its file
        if (System.IO.Path.IsPathRooted(source))
        {
            Source = OwnPicture(source);
            return;
        }
        if (UnitPictureLibrary.Current is not UnitPictureLibrary library) return;
        if (library.TryGetKept(source, readWidth, out ImageSource? kept)) Source = kept;
        else Source = await library.GetAsync(source, readWidth);
    }

    /// <summary>A picture file read in full and let go of, so it can be replaced; null when it cannot be read.</summary>
    public static ImageSource? OwnPicture(string path)
    {
        try
        {
            var picture = new System.Windows.Media.Imaging.BitmapImage();
            picture.BeginInit();
            picture.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            picture.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
            picture.UriSource = new Uri(path);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or NotSupportedException or System.IO.FileFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
