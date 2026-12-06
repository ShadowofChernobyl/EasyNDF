using System.Numerics;
using System.Text;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Tests;

public class SceneryPatternsTests
{
    /// <summary>
    /// Two patterns: "Defense_Nest" holds the part "Sandbags" moved to (10, 20, 30) and the pattern "Gun_Pit" moved to
    /// (100, 0, 0); "Gun_Pit" holds the part "Gun" turned a quarter round and moved to (1, 2, 3).
    /// </summary>
    private static byte[] File()
    {
        var bytes = new List<byte>(new byte[116]);
        int Add(IEnumerable<byte> more) { int at = bytes.Count; bytes.AddRange(more); return at; }
        static byte[] Ints(params int[] numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
        static byte[] Floats(params float[] numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
        (int Records, int Pool) Names(params string[] names)
        {
            int pool = Add(names.SelectMany(Encoding.ASCII.GetBytes)), from = 0;
            var records = new List<byte>();
            foreach (string name in names) { records.AddRange(Ints(from)); records.AddRange(BitConverter.GetBytes((ushort)name.Length)); records.AddRange(new byte[2]); from += name.Length; }
            return (Add(records), pool);
        }

        int modes = Add(Ints(3, 0x200000));
        var parts = Names("Sandbags", "Gun");
        var patterns = Names("Defense_Nest", "Gun_Pit");
        // parts: kind in the low 4 bits, placing in bits 4-6, mode from bit 7, number from bit 13
        int nestParts = Add([.. Ints(0 | 0x00 | 0 << 7 | 0 << 13), .. Floats(10, 20, 30), .. Ints(1 | 0x00 | 0 << 7 | 1 << 13), .. Floats(100, 0, 0)]);
        int nestStarts = Add([0, 0, 4, 0]);
        int pitParts = Add([.. Ints(0 | 0x40 | 1 << 7 | 1 << 13), .. Floats(0, 1, 1, 2, 1, 3)]);
        int pitStarts = Add([0, 0]);
        byte[] Record(int partsAt, int partsSize, int startsAt, int startsSize) => [.. new byte[36], .. Ints(partsAt, partsSize, startsAt, startsSize)];
        int records = Add([.. Record(nestParts, 32, nestStarts, 4), .. Record(pitParts, 28, pitStarts, 2)]);

        byte[] file = [.. bytes];
        "LBH0"u8.CopyTo(file);
        foreach ((int at, int value) in new[] { (20, modes), (24, 8), (52, records), (56, 104), (84, patterns.Records), (88, 16), (92, patterns.Pool), (100, parts.Records), (104, 16), (108, parts.Pool) })
            BitConverter.GetBytes(value).CopyTo(file, at);
        return file;
    }

    [Fact]
    public void A_pattern_gives_its_parts_and_those_of_the_patterns_inside_it_each_in_its_place()
    {
        SceneryPatterns patterns = SceneryPatterns.Read(File());

        Assert.Equal(["Defense_Nest", "Gun_Pit"], patterns.PatternNames);
        IReadOnlyList<SceneryPart> parts = patterns.PartsOf("defense_nest");
        Assert.Equal(["Sandbags", "Gun"], parts.Select(part => part.Name));
        Assert.Equal(3u, parts[0].Modes);
        Assert.Equal(new Vector3(10, 20, 30), Vector3.Transform(Vector3.Zero, parts[0].Place));
        Assert.Equal(0x200000u, parts[1].Modes);
        // the gun: turned a quarter round, moved to (1, 2, 3) in its pit, and the pit to (100, 0, 0)
        Assert.Equal(new Vector3(101, 2, 3), Vector3.Transform(Vector3.Zero, parts[1].Place));
        Vector3 along = Vector3.TransformNormal(Vector3.UnitX, parts[1].Place);
        Assert.Equal(0, along.X, 4);
        Assert.Equal(1, Math.Abs(along.Y), 4);
    }

    [Fact]
    public void A_missing_pattern_has_no_parts_and_a_file_of_something_else_cannot_be_read()
    {
        Assert.Empty(SceneryPatterns.Read(File()).PartsOf("Defense_Trench"));
        Assert.Throws<InvalidDataException>(() => SceneryPatterns.Read(new byte[200]));
        Assert.Throws<InvalidDataException>(() => SceneryPatterns.Read([.. File().Take(130)]));
    }
}
