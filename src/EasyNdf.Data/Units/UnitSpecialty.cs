using System.Text.RegularExpressions;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Units;

/// <summary>Which of the Specialties popup's groups a specialty is in.</summary>
public enum SpecialtyGroup
{
    /// <summary>What a unit can do or is ("_leader", "_para", "_smoke_launcher"): the names that start with "_".</summary>
    Trait,

    /// <summary>What the unit is for ("infantry", "hq_tank", "mortar").</summary>
    Role,

    /// <summary>A tank's grade, A to D ("tank_A").</summary>
    Grade,
}

/// <summary>
/// A unit specialty as the game describes it in UnitSpecialties.ndf: "_leader" is Leader, with its picture and the
/// hint the game shows for it. A unit lists its specialties in its SpecialtiesList.
/// </summary>
/// <param name="Name">The specialty as a unit's SpecialtiesList names it: "_leader".</param>
/// <param name="Title">Its name in the game's texts: "Leader"; the name made readable when the texts have none.</param>
/// <param name="Description">Its hint in the game's texts; empty when there is none.</param>
/// <param name="PictureSource">Its picture's path in the game ("GameData:/…/cmd.png"); null when it is not known.</param>
public sealed record UnitSpecialty(string Name, string Title, string Description, string? PictureSource)
{
    /// <summary>Its icon's texture, as the file names it ("Texture_Speciality_Icon_AA"); null when it is not known.</summary>
    public string? Texture { get; init; }

    /// <summary>Whether the file gives it no line for its name, or for its hint, as nine of the infantry roles have no name.</summary>
    public bool HasNoTitleLine { get; init; }

    /// <inheritdoc cref="HasNoTitleLine"/>
    public bool HasNoDescriptionLine { get; init; }

    /// <summary>The longer text at the bottom of its tooltip in the game; empty when it has none.</summary>
    public string More { get; init; } = "";

    /// <summary>Whether the file gives it no line for its longer text, as most have none.</summary>
    public bool HasNoMoreLine { get; init; }

    /// <summary>Its group in the popup: traits start with "_", tank grades with "tank_", the rest are roles.</summary>
    public SpecialtyGroup Group => Name.StartsWith('_') ? SpecialtyGroup.Trait
        : Name.StartsWith("tank_", StringComparison.Ordinal) ? SpecialtyGroup.Grade : SpecialtyGroup.Role;
}

/// <summary>
/// Reads the game's unit specialties: UnitSpecialties.ndf gives each its texture's name and its texts' tokens;
/// SpecialityIconTextures.ndf gives each texture its file. Steel Division 2 has neither: its units have no specialties.
/// </summary>
public static class UnitSpecialtyReader
{
    /// <summary>The file that describes the specialties.</summary>
    public const string File = "UnitSpecialties.ndf";

    /// <summary>The file that gives their pictures' files.</summary>
    public const string TexturesFile = "SpecialityIconTextures.ndf";

    /// <summary>Every specialty the game describes, in the file's order; empty when it describes none.</summary>
    public static List<UnitSpecialty> Read(GameDataFiles files, GameTexts texts)
    {
        var specialties = new List<UnitSpecialty>();
        string described = (files.Read(File) ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        if (described == "") return specialties;
        var textures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match texture in TextureFile.Matches(files.Read(TexturesFile) ?? ""))
            textures.TryAdd(texture.Groups[1].Value, GamePictures.Normalised(texture.Groups[2].Value));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match specialty in Descriptor.Matches(described))
        {
            string name = specialty.Groups[1].Value;
            if (!seen.Add(name)) continue;
            string body = specialty.Groups[2].Value;
            string? texture = Value(body, "SpecialtyTextureName");
            string? titleToken = Value(body, "SpecialtyHintTitleToken"), bodyToken = Value(body, "SpecialtyHintBodyToken"), moreToken = Value(body, "SpecialtyHintExtendedToken");
            string title = Plain(texts.Get(titleToken) ?? "");
            string description = Plain(texts.Get(bodyToken) ?? "");
            specialties.Add(new UnitSpecialty(name, title == "" ? Readable(name) : title, description,
                texture is null ? null : textures.GetValueOrDefault(texture)) 
                { Texture = texture, HasNoTitleLine = titleToken is null, HasNoDescriptionLine = bodyToken is null, HasNoMoreLine = moreToken is null, More = Plain(texts.Get(moreToken) ?? "") });
        }
        return specialties;
    }

    /// <summary>A specialty's name made readable, for one the game's texts do not name: "_smoke_launcher" is "smoke launcher".</summary>
    public static string Readable(string name) => name.TrimStart('_').Replace('_', ' ');

    /// <summary>
    /// A game text without its markup: "[SHOCK#trait_SHOCK]" is "SHOCK", "#up{VERY HIGH}" is "VERY HIGH", and its
    /// line breaks are spaces.
    /// </summary>
    /// <param name="text">The text, as the dictionary has it.</param>
    /// <param name="keepsLines">Whether its line breaks stay.</param>
    internal static string Plain(string text, bool keepsLines = false)
    {
        text = Regex.Replace(text, @"\[([^\]#]+)#[^\]]*\]", "$1");
        text = Regex.Replace(text, @"#\w+\{([^}]*)\}", "$1");
        if (keepsLines) return string.Join("\n", text.Replace("\\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => Regex.Replace(line, @"\s+", " ").Trim()).Where(line => line != ""));
        return Regex.Replace(text.Replace("\\n", " ", StringComparison.Ordinal), @"\s+", " ").Trim();
    }

    /// <summary>A quoted value of a descriptor's body: SpecialtyTextureName = "Texture_Speciality_Icon_AA".</summary>
    private static string? Value(string body, string name)
    {
        Match value = Regex.Match(body, name + @"\s*=\s*[""']([^""']*)[""']");
        return value.Success ? value.Groups[1].Value : null;
    }

    // ( "AA", TUnitSpecialtyDescriptor ( ... ) ), one of the MAP's pairs
    private static readonly Regex Descriptor = new(@"\(\s*[""']([^""']+)[""']\s*,\s*TUnitSpecialtyDescriptor\s*\((.*?)\)\s*\)", RegexOptions.Singleline | RegexOptions.Compiled);

    // Texture_Speciality_Icon_AA is TUIResourceTexture ( FileName = "GameData:/…/AA.png" )
    private static readonly Regex TextureFile = new(@"(Texture_\w+)\s+is\s+\w+\s*\(\s*FileName\s*=\s*[""']([^""']+)[""']", RegexOptions.Compiled);
}
