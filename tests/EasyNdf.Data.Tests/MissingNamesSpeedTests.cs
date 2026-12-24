using EasyNdf.Data.Units;

namespace EasyNdf.Data.Tests;

public sealed class MissingNamesSpeedTests
{
    [Fact]
    public void Names_made_are_found_as_the_pattern_finds_them()
    {
        string[] parts = ["export", "private", "is", "isX", "is(", " ", "  ", "\t", "\n", "\r\n", "A", "_b", "9c", "Unit_1", "é", "Aé", "\u200d", "(", "TType", "//", "=", "this", "export\t", "is ", " is "];
        var random = new Random(20261223);
        for (int round = 0; round < 60_000; round++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(1, 14)).Select(_ => parts[random.Next(parts.Length)]));
            var expected = MissingNames.Declaration().Matches(text).Select(match => match.Groups[1].Value).ToHashSet();
            Assert.True(expected.SetEquals(MissingNames.DeclaredIn([text])), text.Replace("\n", "\\n") + " → " + string.Join(",", expected) + " / " + string.Join(",", MissingNames.DeclaredIn([text])));
        }
    }
}
