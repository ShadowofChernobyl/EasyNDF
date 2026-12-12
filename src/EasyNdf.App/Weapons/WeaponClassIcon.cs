using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// A weapon kind's icon (<see cref="WeaponClass"/>): the picture of the game weapon that stands for it (the AK-74 for
/// rifles, the RPG-7 for rocket launchers; <see cref="WeaponClasses.PicturedBy"/>), its shape only, cut to its edges and
/// filled with the accent colour. Vehicle smoke takes the game's smoke launcher picture with its shading, in the
/// accent colour, mirrored to face right as the weapons do. Shown before the kind's name where weapons are picked: the Unit pane's
/// weapons, New Unit's Weapons step and the Swap popup. Steel Division 2's kinds take its own weapons' pictures (<see cref="WeaponClasses.PicturedBySteelDivision"/>), their shadows left out. A source without that weapon (a mod that removes it) shows the name alone.
/// </summary>
public sealed class WeaponClassIcon : FrameworkElement
{
    /// <summary>The icon's size, as the line of text it sits in.</summary>
    private const double IconWidth = 34, IconHeight = 13;

    /// <summary>The width the game's pictures are read at: twice the icon's, for a sharp shape at 200% scaling.</summary>
    private const double ReadWidth = 132;

    private static readonly DependencyProperty ArtProperty = DependencyProperty.Register(
        "Art", typeof(Brush), typeof(WeaponClassIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Each kind's picture source, from the source read last.</summary>
    private static Dictionary<WeaponClass, string> sources = [];

    /// <summary>
    /// Whether the pictures have a soft shadow to leave out (Steel Division 2's): only their nearly solid pixels make the
    /// shape, the shadow's see-through ones none.
    /// </summary>
    private static bool withoutShadow;

    /// <summary>The shapes already cut, by picture source.</summary>
    private static readonly Dictionary<string, ImageSource?> cut = new(StringComparer.Ordinal);

    /// <summary>The shaded pictures in a colour, by picture source and colour.</summary>
    private static readonly Dictionary<(string, Color), ImageSource> tinted = [];

    private readonly string source;
    /// <summary>Drawn with the picture's shading, mirrored, rather than as a flat shape (vehicle smoke).</summary>
    private readonly bool asIs;
    private ImageSource? shape;

    /// <summary>Takes each kind's picture from the source read: its weapon's picture, and WARNO's smoke launcher.</summary>
    public static void Use(UnitCatalog catalog)
    {
        var pictures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Weapon weapon in catalog.Weapons ?? [])
            if (weapon.PictureSource is string picture) pictures.TryAdd(weapon.Descriptor, picture);
        var found = new Dictionary<WeaponClass, string>();
        bool warno = catalog.Game == Data.Game.GameTitle.Warno;
        foreach ((WeaponClass kind, string descriptor) in warno ? WeaponClasses.PicturedBy : WeaponClasses.PicturedBySteelDivision)
            if (pictures.TryGetValue(descriptor, out string? picture)) found[kind] = picture;
        if (warno) found[WeaponClass.VehicleSmoke] = WeaponClasses.VehicleSmokePicture;
        sources = found;
        // the two games' pictures can share a path, so the shapes cut for the other game are not kept
        if (withoutShadow == warno) cut.Clear();
        withoutShadow = !warno;
    }

    /// <summary>A weapon's kind's name, for text.</summary>
    public static string NameOf(WeaponClass kind) => Texts.Get(kind switch
    {
        WeaponClass.Rifle => "Weapons.Class.Rifle",
        WeaponClass.RifleGrenade => "Weapons.Class.RifleGrenade",
        WeaponClass.SubMachineGun => "Weapons.Class.SubMachineGun",
        WeaponClass.SniperRifle => "Weapons.Class.SniperRifle",
        WeaponClass.Shotgun => "Weapons.Class.Shotgun",
        WeaponClass.LightMachineGun => "Weapons.Class.LightMachineGun",
        WeaponClass.MachineGun => "Weapons.Class.MachineGun",
        WeaponClass.GrenadeLauncher => "Weapons.Class.GrenadeLauncher",
        WeaponClass.RocketLauncher => "Weapons.Class.RocketLauncher",
        WeaponClass.GuidedMissile => "Weapons.Class.GuidedMissile",
        WeaponClass.AntiAirMissile => "Weapons.Class.AntiAirMissile",
        WeaponClass.Grenade => "Weapons.Class.Grenade",
        WeaponClass.SatchelCharge => "Weapons.Class.SatchelCharge",
        WeaponClass.SmokeGrenade => "Weapons.Class.SmokeGrenade",
        WeaponClass.Flamethrower => "Weapons.Class.Flamethrower",
        WeaponClass.Gun => "Weapons.Class.Gun",
        WeaponClass.Autocannon => "Weapons.Class.Autocannon",
        WeaponClass.AntiAirGun => "Weapons.Class.AntiAirGun",
        WeaponClass.Howitzer => "Weapons.Class.Howitzer",
        WeaponClass.Mortar => "Weapons.Class.Mortar",
        WeaponClass.RocketArtillery => "Weapons.Class.RocketArtillery",
        WeaponClass.Bomb => "Weapons.Class.Bomb",
        WeaponClass.AirRockets => "Weapons.Class.AirRockets",
        WeaponClass.AirMissile => "Weapons.Class.AirMissile",
        WeaponClass.VehicleSmoke => "Weapons.Class.VehicleSmoke",
        _ => "Weapons.Class.Rifle",
    });

    /// <summary>
    /// The weapon's kind in a line: its icon (where the source has its picture) and its name, as inlines; the broader
    /// category's name for a weapon of no kind.
    /// </summary>
    public static IEnumerable<Inline> Inlines(Weapon weapon)
    {
        if (weapon.Class is not WeaponClass kind)
        {
            yield return new Run(WeaponNames.Kind(weapon));
            yield break;
        }
        if (sources.TryGetValue(kind, out string? source))
            yield return new InlineUIContainer(new WeaponClassIcon(source, asIs: kind == WeaponClass.VehicleSmoke) { Margin = new Thickness(0, 0, 5, 0) })
            { BaselineAlignment = BaselineAlignment.Center };
        var name = new Run(NameOf(kind));
        name.SetResourceReference(TextElement.ForegroundProperty, "ink");
        yield return name;
    }

    /// <summary>Puts a weapon's kind and, after a dot, <paramref name="rest"/> in a line of text, in place of what it had.</summary>
    public static void Fill(TextBlock line, Weapon? weapon, string rest)
    {
        line.Inlines.Clear();
        if (weapon is null)
        {
            line.Inlines.Add(new Run(UnitNumbers.None + (rest == "" ? "" : " · " + rest)));
            return;
        }
        line.Inlines.AddRange(Inlines(weapon));
        if (rest != "") line.Inlines.Add(new Run(" · " + rest));
    }

    private WeaponClassIcon(string source, bool asIs)
    {
        this.source = source;
        this.asIs = asIs;
        Width = IconWidth;
        Height = IconHeight;
        SnapsToDevicePixels = true;
        SetResourceReference(ArtProperty, "accent");
        if (cut.TryGetValue(source, out ImageSource? done)) shape = done;
        else Loaded += (_, _) => Load();
    }

    private async void Load()
    {
        if (shape is not null || UnitPictureLibrary.Current is not UnitPictureLibrary library) return;
        ImageSource? picture = library.TryGetKept(source, ReadWidth, out ImageSource? kept) ? kept : await library.GetAsync(source, ReadWidth);
        if (!cut.TryGetValue(source, out shape))
        {
            shape = Cut(picture as BitmapSource, asIs, withoutShadow && !asIs);
            cut[source] = shape;
        }
        InvalidateVisual();
    }

    /// <summary>A picture in one colour, its shading kept: each pixel as light as it was, against the lightest.</summary>
    private static ImageSource Tint(BitmapSource picture, Color colour)
    {
        var pixels = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int width = pixels.PixelWidth, height = pixels.PixelHeight, stride = width * 4;
        byte[] data = new byte[stride * height];
        pixels.CopyPixels(data, stride, 0);
        double lightest = 1;
        for (int at = 0; at < data.Length; at += 4)
            if (data[at + 3] >= 16) lightest = Math.Max(lightest, Light(data, at));
        for (int at = 0; at < data.Length; at += 4)
        {
            double share = Light(data, at) / lightest;
            data[at] = (byte)(colour.B * share);
            data[at + 1] = (byte)(colour.G * share);
            data[at + 2] = (byte)(colour.R * share);
        }
        BitmapSource result = BitmapSource.Create(width, height, picture.DpiX, picture.DpiY, PixelFormats.Bgra32, null, data, stride);
        result.Freeze();
        return result;
    }

    /// <summary>How light a pixel is, from 0 to 255.</summary>
    private static double Light(byte[] data, int at) => 0.114 * data[at] + 0.587 * data[at + 1] + 0.299 * data[at + 2];

    /// <summary>
    /// The picture cut to the edges of its shape (the game's have room around them), so every kind's icon is as large
    /// as the line allows; mirrored left to right when asked.
    /// </summary>
    private static ImageSource? Cut(BitmapSource? picture, bool mirror, bool withoutShadow)
    {
        if (picture is null) return null;
        BitmapSource pixels = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int width = pixels.PixelWidth, height = pixels.PixelHeight;
        byte[] data = new byte[width * height * 4];
        pixels.CopyPixels(data, width * 4, 0);
        if (withoutShadow)
        {
            // the shadow is see-through, the weapon nearly solid: opacity 170 and under is gone, 235 and over is full
            for (int at = 3; at < data.Length; at += 4)
                data[at] = data[at] <= 170 ? (byte)0 : data[at] >= 235 ? (byte)255 : (byte)((data[at] - 170) * 255 / 65);
            pixels = BitmapSource.Create(width, height, picture.DpiX, picture.DpiY, PixelFormats.Bgra32, null, data, width * 4);
        }
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (data[(y * width + x) * 4 + 3] < 16) continue;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        BitmapSource result = right < 0 ? pixels : new CroppedBitmap(pixels, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        if (mirror) result = new TransformedBitmap(result, new ScaleTransform(-1, 1));
        result.Freeze();
        return result;
    }

    /// <summary>
    /// The picture's shape, filled with the accent colour, as large as fits, centred; vehicle smoke with its shading,
    /// its lightest part in the accent colour.
    /// </summary>
    protected override void OnRender(DrawingContext drawing)
    {
        if (shape is null || GetValue(ArtProperty) is not Brush art) return;
        if (asIs)
        {
            if (art is not SolidColorBrush { Color: Color colour } || shape is not BitmapSource picture) return;
            if (!tinted.TryGetValue((source, colour), out ImageSource? shaded)) tinted[(source, colour)] = shaded = Tint(picture, colour);
            double scale = Math.Min(ActualWidth / shaded.Width, ActualHeight / shaded.Height);
            double width = shaded.Width * scale, height = shaded.Height * scale;
            drawing.DrawImage(shaded, new Rect((ActualWidth - width) / 2, (ActualHeight - height) / 2, width, height));
            return;
        }
        drawing.PushOpacityMask(new ImageBrush(shape) { Stretch = Stretch.Uniform });
        drawing.DrawRectangle(art, null, new Rect(0, 0, ActualWidth, ActualHeight));
        drawing.Pop();
    }
}
