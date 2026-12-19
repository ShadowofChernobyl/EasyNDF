using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Tests;

/// <summary>
/// The change log's layout: each version lists areas (h3 data-area), General first and the rest by their English name,
/// with Added, Changed, Removed, Updated and Fixed under each in that order; every built-in language has each
/// version with the same areas, kinds and number of lines, made from the English as it is now.
/// </summary>
public sealed partial class ChangeLogTests
{
    private static readonly string AppFolder = Path.Combine(TextNameTests.RepositoryFolder(), "src", "EasyNdf.App");
    private static readonly string[] Areas = ["general", "about", "armory", "editor", "export", "files", "help", "mods", "settings"];
    private static readonly string[] Kinds = ["added", "changed", "removed", "updated", "fixed"];

    private static Dictionary<string, string> EnglishVersions()
    {
        string log = File.ReadAllText(Path.Combine(AppFolder, "Help", "changelog.html")).Replace("\r\n", "\n");
        return log.Split("<h2>").Skip(1).ToDictionary(piece => piece[..piece.IndexOf("</h2>", StringComparison.Ordinal)].Trim(), piece => "<h2>" + piece);
    }

    /// <summary>A version's outline: each area with each kind and its number of lines, in order.</summary>
    private static List<string> Outline(string html)
    {
        List<string> outline = [];
        foreach (Match area in AreaPattern().Matches(html))
            foreach (Match kind in KindPattern().Matches(area.Groups["body"].Value))
                outline.Add(area.Groups["area"].Value + "/" + kind.Groups["kind"].Value + "/" + Regex.Matches(kind.Groups["list"].Value, "<li>").Count);
        return outline;
    }

    [Fact]
    public void Every_version_lists_areas_in_order_with_kinds_in_order()
    {
        foreach ((string version, string html) in EnglishVersions())
        {
            List<string> outline = Outline(html);
            Assert.True(outline.Count > 0, version + " has no areas");
            Assert.Equal(Regex.Matches(html, "<li>").Count, outline.Sum(line => int.Parse(line.Split('/')[2])));
            List<string> areas = [.. outline.Select(line => line.Split('/')[0]).Distinct()];
            Assert.All(areas, area => Assert.Contains(area, Areas));
            Assert.Equal(areas.OrderBy(area => Array.IndexOf(Areas, area)), areas);
            foreach (string area in areas)
            {
                List<int> kinds = [.. outline.Where(line => line.StartsWith(area + "/", StringComparison.Ordinal)).Select(line => Array.IndexOf(Kinds, line.Split('/')[1]))];
                Assert.DoesNotContain(-1, kinds);
                Assert.Equal(kinds.Order(), kinds);
            }
        }
    }

    [Fact]
    public void Every_language_has_each_version_line_for_line()
    {
        Dictionary<string, string> english = EnglishVersions();
        foreach (string file in Directory.GetFiles(Path.Combine(AppFolder, "Languages"), "*.json"))
        {
            var texts = (JsonObject)JsonNode.Parse(File.ReadAllText(file))!["texts"]!;
            Assert.DoesNotContain(texts, text => Regex.IsMatch(text.Key, @"^Help\.ChangeLog\.\d"));
            foreach ((string version, string html) in english)
            {
                JsonNode? text = texts["Help.ChangeLogByArea." + version + ".Html"];
                Assert.True(text is not null, Path.GetFileName(file) + " lacks " + version);
                Assert.Equal(html, ((string)text!["english"]!).Replace("\r\n", "\n"));
                Assert.Equal(Outline(html).Select(line => line.Split('/')[1] + "/" + line.Split('/')[2]).Order(),
                    Outline((string)text["text"]!).Select(line => line.Split('/')[1] + "/" + line.Split('/')[2]).Order());
                Assert.Equal(Outline(html).Select(line => line.Split('/')[0]).Distinct().Order(), Outline((string)text["text"]!).Select(line => line.Split('/')[0]).Distinct().Order());
            }
        }
    }

    [GeneratedRegex("""<h3 data-area="(?<area>[a-z]+)">.*?</h3>(?<body>.*?)(?=<h3 |\z)""", RegexOptions.Singleline)]
    private static partial Regex AreaPattern();

    [GeneratedRegex("""<h4 data-kind="(?<kind>[a-z]+)">.*?</h4>\s*<ul>(?<list>.*?)</ul>""", RegexOptions.Singleline)]
    private static partial Regex KindPattern();
}
