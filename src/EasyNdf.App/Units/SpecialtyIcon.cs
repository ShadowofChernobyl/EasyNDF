using System.Windows.Controls;
using System.Windows.Media;

namespace EasyNdf.App.Units;

/// <summary>
/// A unit specialty's picture from the game (UnitSpecialties.ndf), such as Leader's, drawn as the game draws it: most
/// are light shapes, some in colour (Resolute's red flag). Read in the background, as the units' pictures are.
/// </summary>
public sealed class SpecialtyIcon : Image
{
    /// <summary>The width the game's specialty pictures are read at, enough for the sizes they are drawn at.</summary>
    private const double ReadWidth = 60;

    private readonly string source;

    /// <summary>A specialty's picture, <paramref name="size"/> pixels square.</summary>
    /// <param name="source">Its picture's path in the game.</param>
    /// <param name="size">How big it is drawn.</param>
    public SpecialtyIcon(string source, double size)
    {
        this.source = source;
        Width = size;
        Height = size;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => Load();
    }

    private async void Load()
    {
        if (Source is not null || UnitPictureLibrary.Current is not UnitPictureLibrary library) return;
        if (library.TryGetKept(source, ReadWidth, out ImageSource? kept)) Source = kept;
        else Source = await library.GetAsync(source, ReadWidth);
    }
}
