using System.Text.RegularExpressions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Effects;

/// <summary>The pictures of an effect's texture: one, or every frame of its animation, and which one the script names.</summary>
/// <param name="Frames">The frames, in order; all the same size.</param>
/// <param name="Named">Which frame the script names, shown when the particle does not animate.</param>
public sealed record FxTextureSet(IReadOnlyList<Texture> Frames, int Named);

/// <summary>
/// The effects' textures in the game's archives (PC/Texture/Assets/2D/Fx/*.tgv). A script names one file
/// ('GameData:/Assets/2D/Fx/anim_explosion_03_002.png'); an animated particle plays every file of the same name with
/// another number (anim_explosion_03_001 to _037).
/// </summary>
/// <param name="archives">The game's archives.</param>
/// <param name="grouped">Whether the textures are parts of larger ones (Steel Division 2's), as the lists beside those place them.</param>
public sealed partial class FxTextures(GameArchives archives, bool grouped = false)
{
    private List<string>? effectFiles;

    /// <summary>Whether an archive path is an effect's texture, so the viewer's list of archive files can keep them.</summary>
    public static bool IsEffectTextureFile(string path) => path.StartsWith("PC/Texture/Assets/2D/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".tgv", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a part of a larger texture is.</summary>
    private sealed record Part(string Texture, int X, int Y, int Width, int Height);

    private const string GroupsFolder = "pc/texturegroup/autotexgroup_objects/texturegroup_fx";

    private Dictionary<string, Part>? parts;

    // the larger texture read last: an animation's frames are parts of one
    private (string Name, Texture? Texture) group = ("", null);

    /// <summary>Whether an archive path is one of Steel Division 2's larger effect textures, or the list of what each holds.</summary>
    public static bool IsGroupFile(string path) => path.StartsWith(GroupsFolder, StringComparison.OrdinalIgnoreCase)
        && (path.EndsWith(".tgv", StringComparison.OrdinalIgnoreCase) || path.EndsWith("_other.ndfbin", StringComparison.OrdinalIgnoreCase));

    /// <summary>The parts of the larger textures, by the texture each was made from (without its folder's drive and its ending).</summary>
    private Dictionary<string, Part> Parts()
    {
        if (parts is not null) return parts;
        parts = new Dictionary<string, Part>(StringComparer.OrdinalIgnoreCase);
        foreach (ArchiveFile list in archives.Files.Values.Where(file => IsGroupFile(file.Name) && file.Name.EndsWith(".ndfbin", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                BinaryNdf ndf = BinaryNdf.Read(list.Read());
                foreach (NdfObject part in ndf.Objects.Where(each => each.Class == "TTextureSmall"))
                    if (ndf.At(part.Fields.GetValueOrDefault("Container")) is NdfObject container && container.Get("TextureFileName", "") is { Length: > 0 } texture && part.Get("TexturePartFileName", "") is { Length: > 0 } made)
                        parts.TryAdd(PartName(made), new Part(Path.ChangeExtension(texture[(texture.IndexOf(":/", StringComparison.Ordinal) is int colon and >= 0 ? colon + 2 : 0)..], ".tgv"),
                            (int)part.Get("AbsX", 0f), (int)part.Get("AbsY", 0f), (int)part.Get("WidthPixel", 0f), (int)part.Get("HeightPixel", 0f)));
            }
            catch (Exception problem) when (problem is InvalidDataException or IOException or ArgumentException or IndexOutOfRangeException)
            {
                // the textures of a list that cannot be read are drawn as soft spots, as missing ones are
            }
        }
        return parts;
    }

    /// <summary>"GameData:/Assets/2D/Fx/Spot_32.tga" is "Assets/2D/Fx/Spot_32".</summary>
    private static string PartName(string texture)
    {
        string path = texture.Replace('\\', '/');
        if (path.IndexOf(":/", StringComparison.Ordinal) is int colon and >= 0) path = path[(colon + 2)..];
        return path.LastIndexOf('.') is int dot && dot > path.LastIndexOf('/') ? path[..dot] : path;
    }

    private FxTextureSet? ReadGrouped(string textureName, bool animated)
    {
        string name = PartName(textureName);
        if (!Parts().TryGetValue(name, out Part? named)) return null;
        List<(string Name, Part Part)> frames = [(name, named)];
        if (animated && Frame().Match(name) is { Success: true } number)
        {
            string start = name[..number.Index];
            // the same name with another number, of the same size
            frames = [.. Parts().Where(each => each.Key.Length == name.Length && each.Key.StartsWith(start, StringComparison.OrdinalIgnoreCase) && each.Key[start.Length..].All(char.IsAsciiDigit)
                && each.Value.Width == named.Width && each.Value.Height == named.Height).OrderBy(each => each.Key, StringComparer.OrdinalIgnoreCase).Select(each => (each.Key, each.Value))];
        }
        var read = new List<Texture>(frames.Count);
        int namedAt = 0;
        foreach ((string frame, Part part) in frames)
        {
            if (group.Name != part.Texture) group = (part.Texture, archives.Find(part.Texture) is ArchiveFile file ? Textures.ReadTexture(file.Read()) : null);
            if (group.Texture is not Texture whole || whole.CutBlocks(part.X, part.Y, part.Width, part.Height) is not Texture cut) continue;
            if (string.Equals(frame, name, StringComparison.OrdinalIgnoreCase)) namedAt = read.Count;
            read.Add(cut);
        }
        return read.Count == 0 ? null : new FxTextureSet(read, namedAt);
    }

    [GeneratedRegex(@"\d+$")]
    private static partial Regex Frame();

    /// <summary>A texture's frames: all of its animation, or only the one named; null when the archives do not have it.</summary>
    /// <param name="textureName">The name the script gives.</param>
    /// <param name="animated">Whether to read every frame of its animation.</param>
    public FxTextureSet? Read(string textureName, bool animated)
    {
        if (grouped) return ReadGrouped(textureName, animated);
        string path = ArchivePathOf(textureName);
        if (archives.Find(path) is not ArchiveFile named) return null;
        Match numbered = Numbered().Match(path);
        if (!animated || !numbered.Success) return new FxTextureSet([Textures.ReadTexture(named.Read())], 0);
        string start = numbered.Groups[1].Value;
        int digits = numbered.Groups[2].Length;
        effectFiles ??= [.. archives.Files.Keys.Where(IsEffectTextureFile).Order(StringComparer.OrdinalIgnoreCase)];
        List<string> frames = [.. effectFiles.Where(file => file.Length == start.Length + digits + 4 && file.StartsWith(start, StringComparison.OrdinalIgnoreCase) && file[start.Length..^4].All(char.IsAsciiDigit))];
        Texture first = Textures.ReadTexture(named.Read());
        var read = new List<Texture>(frames.Count);
        int namedAt = 0;
        foreach (string frame in frames)
        {
            if (string.Equals(frame, path, StringComparison.OrdinalIgnoreCase)) namedAt = read.Count;
            Texture texture = string.Equals(frame, path, StringComparison.OrdinalIgnoreCase) ? first : Textures.ReadTexture(archives.Find(frame)!.Read());
            // frames of another size or kind cannot share the animation's texture
            if (texture.Width == first.Width && texture.Height == first.Height && texture.Format == first.Format) read.Add(texture);
        }
        return read.Count == 0 ? new FxTextureSet([first], 0) : new FxTextureSet(read, namedAt);
    }

    /// <summary>Where the archives keep a texture a script names: 'GameData:/Assets/2D/Fx/spot.png' is PC/Texture/Assets/2D/Fx/spot.tgv.</summary>
    public static string ArchivePathOf(string textureName)
    {
        string path = textureName.Replace('\\', '/');
        int colon = path.IndexOf(":/", StringComparison.Ordinal);
        if (colon >= 0) path = path[(colon + 2)..];
        int dot = path.LastIndexOf('.');
        if (dot > path.LastIndexOf('/')) path = path[..dot];
        return "PC/Texture/" + path + ".tgv";
    }

    [GeneratedRegex(@"^(.*?)(\d+)\.tgv$", RegexOptions.IgnoreCase)]
    private static partial Regex Numbered();
}
