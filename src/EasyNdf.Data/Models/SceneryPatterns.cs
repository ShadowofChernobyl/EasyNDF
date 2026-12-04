using System.Numerics;
using System.Text;

namespace EasyNdf.Data.Models;

/// <summary>A part of a pattern: a scenery model or a weapon by the name it is registered under, where it stands, and when it is drawn.</summary>
/// <param name="Name">Its name, such as "Bunker_AT_BaseBuilding" or "Bunker_AT_75mm_GER_Weapon".</param>
/// <param name="Modes">When it is drawn: the bits of the game's drawing modes.</param>
/// <param name="Place">Where it stands in the pattern, laid out as <see cref="Matrix4x4"/> expects (a point times the matrix).</param>
public sealed record SceneryPart(string Name, uint Modes, Matrix4x4 Place);

/// <summary>
/// Steel Division 2's patterns of scenery (scenery/basebuilding/save.boobspc): what a bunker, a machine gun nest, a trench
/// or barbed wire is made of, each part with its place. A pattern's parts can be patterns themselves. All numbers are
/// little-endian; offsets are from the file's start.
/// </summary>
public sealed class SceneryPatterns
{
    private const int HeadSize = 116, RecordSize = 52, MostDeep = 8;

    private sealed record Pattern(int Starts, int StartsSize, int Parts, int PartsSize);

    private readonly byte[] file;
    private readonly uint[] modes;
    private readonly List<string> partNames, names;
    private readonly List<Pattern> patterns = [];

    private SceneryPatterns(byte[] file)
    {
        this.file = file;
        if (file.Length < HeadSize || !file.AsSpan(0, 4).SequenceEqual("LBH0"u8)) throw new InvalidDataException("not a file of scenery patterns");
        modes = [.. Enumerable.Range(0, Word(24) / 4).Select(i => (uint)Word(Word(20) + i * 4))];
        names = Names(Word(84), Word(88), Word(92));
        partNames = Names(Word(100), Word(104), Word(108));
        for (int at = Word(52); at + RecordSize <= Word(52) + Word(56); at += RecordSize)
            patterns.Add(new Pattern(Word(at + 44), Word(at + 48), Word(at + 36), Word(at + 40)));
    }

    /// <summary>Reads the patterns of a file; throws <see cref="InvalidDataException"/> when it cannot be read.</summary>
    public static SceneryPatterns Read(byte[] file)
    {
        try
        {
            return new SceneryPatterns(file);
        }
        catch (Exception problem) when (problem is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("a file of scenery patterns that cannot be read", problem);
        }
    }

    /// <summary>The patterns' names, such as "Defense_Bunker_AT_PaK_40".</summary>
    public IReadOnlyList<string> PatternNames => names;

    /// <summary>A pattern's parts, with those of the patterns it is made of, by its name in any capitals; none when the file has no such pattern.</summary>
    public IReadOnlyList<SceneryPart> PartsOf(string pattern)
    {
        var parts = new List<SceneryPart>();
        int index = names.FindIndex(name => name.Equals(pattern, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index < patterns.Count) Add(index, Matrix4x4.Identity, 0, parts);
        return parts;
    }

    private void Add(int index, Matrix4x4 under, int deep, List<SceneryPart> parts)
    {
        Pattern pattern = patterns[index];
        int count = pattern.StartsSize / 2;
        for (int i = 0; i < count; i++)
        {
            int start = BitConverter.ToUInt16(Bytes(pattern.Starts + i * 2, 2)) * 4;
            // a part starts with its number, its kind (1: a pattern, 6: an area's edge), how it is placed and its modes
            uint head = (uint)Word(pattern.Parts + start);
            int kind = (int)(head & 0xF), number = (int)(head >> 13), mode = (int)(head >> 7 & 0x3F);
            if (kind is not (0 or 1) || Placed(pattern.Parts + start + 4, head & 0x70) is not Matrix4x4 own) continue;
            Matrix4x4 place = own * under;
            if (kind == 0 && number < partNames.Count && mode < modes.Length) parts.Add(new SceneryPart(partNames[number], modes[mode], place));
            else if (kind == 1 && number < patterns.Count && deep < MostDeep) Add(number, place, deep + 1, parts);
        }
    }

    /// <summary>
    /// How a part is placed: moved only (x, y, z); also turned and sized level (the turn's first row, x, y, the height's
    /// size, z); turned and stretched level (the turn's rows as 16-bit numbers whose 1 is 10923, x, y, z, the height's
    /// size); or any way (three rows of turn and move).
    /// </summary>
    private Matrix4x4? Placed(int at, uint how)
    {
        float N(int i) => BitConverter.ToSingle(Bytes(at + i * 4, 4));
        float Short(int i) => BitConverter.ToInt16(Bytes(at + i * 2, 2)) / 10923f;
        return how switch
        {
            0x00 => Matrix4x4.CreateTranslation(N(0), N(1), N(2)),
            0x40 => Of(N(0), N(1), 0, N(2), -N(1), N(0), 0, N(3), 0, 0, N(4), N(5)),
            0x60 => Of(Short(0), Short(1), 0, N(2), Short(2), Short(3), 0, N(3), 0, 0, N(5), N(4)),
            0x70 => Of(N(0), N(1), N(2), N(3), N(4), N(5), N(6), N(7), N(8), N(9), N(10), N(11)),
            _ => null,
        };
    }

    /// <summary>Three rows of turn and move, as a point times a matrix takes them.</summary>
    private static Matrix4x4 Of(float a, float b, float c, float x, float d, float e, float f, float y, float g, float h, float i, float z) =>
        new(a, d, g, 0, b, e, h, 0, c, f, i, 0, x, y, z, 1);

    private List<string> Names(int records, int size, int pool) =>
        [.. Enumerable.Range(0, size / 8).Select(i => Encoding.ASCII.GetString(Bytes(pool + Word(records + i * 8), BitConverter.ToUInt16(Bytes(records + i * 8 + 4, 2)))))];

    private int Word(int at) => BitConverter.ToInt32(Bytes(at, 4));

    private ReadOnlySpan<byte> Bytes(int at, int count) => file.AsSpan(at, count);
}
