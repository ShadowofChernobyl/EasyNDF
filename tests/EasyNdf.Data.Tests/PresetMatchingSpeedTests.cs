using EasyNdf.Data.FileList;

namespace EasyNdf.Data.Tests;

/// <summary>The quick search for a file's name in a rule set's name finds what looking at each place in turn finds.</summary>
public class PresetMatchingSpeedTests
{
    [Fact]
    public void Names_are_found_as_by_looking_at_each_place()
    {
        var random = new Random(20261223);
        string Text(int most) => string.Concat(Enumerable.Range(0, random.Next(most)).Select(_ => "aab./- ("[random.Next(8)]));
        int found = 0;
        for (int i = 0; i < 200_000; i++)
        {
            string name = Text(14), file = Text(5);
            string[] folders = [.. Enumerable.Range(0, random.Next(3)).Select(_ => "ab"[..random.Next(1, 3)])];
            int fit = PresetMatching.Fit(name, file, folders);
            Assert.Equal(SlowFit(name, file, folders), fit);
            if (fit >= 0) found++;
        }
        Assert.True(found > 1000);
    }

    /// <summary>As it was before it was tuned.</summary>
    private static int SlowFit(string name, string file, string[] folders)
    {
        static bool IsName(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-';
        int at = -1;
        if (file != "")
            for (int i = name.Length - file.Length; i >= 0 && at < 0; i--)
                if (string.CompareOrdinal(name, i, file, 0, file.Length) == 0 && (i == 0 || !IsName(name[i - 1])) && (i + file.Length >= name.Length || !IsName(name[i + file.Length]))) at = i;
        if (at < 0) return -1;
        int matched = 0, end = at;
        while (end > 0 && name[end - 1] == '/')
        {
            if (folders.Length == 0) break;
            int index = folders.Length - 1 - matched;
            if (index < 0) return -1;
            int start = end - 1 - folders[index].Length;
            if (start < 0 || name[start..(end - 1)] != folders[index] || (start > 0 && IsName(name[start - 1]))) return -1;
            matched++;
            end = start;
        }
        return matched;
    }
}
