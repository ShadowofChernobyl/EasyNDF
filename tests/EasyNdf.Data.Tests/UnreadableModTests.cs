using System.Text;
using EasyNdf.Data.Game;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A mod file that can't be read: whose it is, what is wrong with it and in which line, as the popup at the app's start
/// says it, and that it is read again once its mistake is put right.
/// </summary>
public sealed class UnreadableModTests
{
    /// <summary>A mod file as the app writes one, a value to a line.</summary>
    private const string Good = """
        {
          "ModName": "Smarter AI",
          "FormatVersion": 1,
          "Game": "SD2",
          "ArmoryFirst": true,
          "Presets": [
            {
              "PresetName": "Orders",
              "Rules": [
                {
                  "Name": "one",
                  "Kind": "Edit",
                  "Conditions": [],
                  "Actions": []
                },
                {
                  "Name": "two",
                  "Kind": "Edit",
                  "Conditions": [],
                  "Actions": []
                }
              ],
              "Group": "AI"
            }
          ]
        }
        """;

    private static readonly string Text = Good.ReplaceLineEndings("\n");

    /// <summary>The line a part of the file is in, counted from 1.</summary>
    private static int LineOf(string part, string? text = null) => 1 + (text ?? Text)[..(text ?? Text).IndexOf(part, StringComparison.Ordinal)].Count(each => each == '\n');

    private static string Changed(string part, string by)
    {
        int at = Text.IndexOf(part, StringComparison.Ordinal);
        Assert.True(at >= 0, part);
        return Text[..at] + by + Text[(at + part.Length)..];
    }

    /// <summary>What the app says of a mod file with this text.</summary>
    private static UnreadableMod Read(byte[] file)
    {
        ModFileException problem = Assert.Throws<ModFileException>(() => ModFiles.Read(file, "Smarter AI.mod.json"));
        return UnreadableMod.In(@"C:\Mods\Smarter AI\Smarter AI.mod.json", file, problem);
    }

    private static UnreadableMod Read(string text) => Read(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void The_file_without_a_mistake_is_read() => Assert.Equal(("Smarter AI", 2), (ModFiles.Read(Text, "x.mod.json")[0].Name, ModFiles.Read(Text, "x.mod.json")[0].Presets[0].Rules.Count));

    public static TheoryData<string, string, ModFileFault, int> Mistakes => new()
    {
        // a line there twice
        { "\"ModName\": \"Smarter AI\",\n", "\"ModName\": \"Smarter AI\",\n  \"ModName\": \"Smarter AI\",\n", ModFileFault.NameTwice, 3 },
        { "\"Kind\": \"Edit\",\n", "\"Kind\": \"Edit\",\n          \"Kind\": \"Edit\",\n", ModFileFault.NameTwice, LineOf("\"Kind\"") + 1 },
        // a comma missing at a line's end: before the next line
        { "\"Smarter AI\",", "\"Smarter AI\"", ModFileFault.Missing, 3 },
        { "\"FormatVersion\": 1,", "\"FormatVersion\": 1", ModFileFault.Missing, 4 },
        { "},\n        {", "}\n        {", ModFileFault.Missing, LineOf("\"two\"") - 1 },
        // a bracket missing, with its line or without
        { "        },\n", "", ModFileFault.Missing, LineOf("\"two\"") - 2 },
        { "      ],\n", "", ModFileFault.Missing, LineOf("\"Group\"") - 1 },
        { "      ],\n", "      ,\n", ModFileFault.Missing, LineOf("\"Group\"") },
        { "\"AI\"\n    }\n", "\"AI\"\n", ModFileFault.Missing, LineOf("\"AI\"") + 1 },
        // a comma too many: in its own line, not in that of the bracket after it
        { "\"AI\"\n", "\"AI\",\n", ModFileFault.CommaTooMany, LineOf("\"AI\"") },
        { "\"SD2\",", "\"SD2\",,", ModFileFault.CommaTooMany, 4 },
        { "\"Rules\": [\n", "\"Rules\": [\n,\n", ModFileFault.CommaTooMany, LineOf("\"Rules\"") + 1 },
        // the other mistakes: in their line
        { "\"SD2\",", "\"SD2,", ModFileFault.Mistake, 4 },
        { "\"SD2\",", "SD2\",", ModFileFault.Mistake, 4 },
        { "\"Game\":", "Game:", ModFileFault.Mistake, 4 },
        { "\"Game\":", "\"Game:", ModFileFault.Mistake, 4 },
        { "\"Game\":", "\"Game\"", ModFileFault.Mistake, 4 },
        { "true", "True", ModFileFault.Mistake, 5 },
        { "1,", ",", ModFileFault.Mistake, 3 },
        { "\"one\",", "\"one\" \"two\",", ModFileFault.Mistake, LineOf("\"one\"") },
        { "\"one\",", "\"o\\ne\\x\",", ModFileFault.Mistake, LineOf("\"one\"") },
        { "  \"Game\"", "  // the game\n  \"Game\"", ModFileFault.Mistake, 4 },
        { "  ]\n}", "  ]\n}\n}", ModFileFault.Mistake, LineOf("  ]\n}") + 2 },
        { "{\n  \"ModName\"", "\"ModName\"", ModFileFault.Mistake, 1 },
    };

    [Theory, MemberData(nameof(Mistakes))]
    public void A_mistake_is_found_in_its_line(string part, string by, ModFileFault fault, int line)
    {
        UnreadableMod found = Read(Changed(part, by));
        Assert.Equal((fault, line), (found.Fault, found.Line));
        // with the line ends Windows' editors write, and the mark some put first
        UnreadableMod again = Read([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Changed(part, by).Replace("\n", "\r\n", StringComparison.Ordinal))]);
        Assert.Equal(found, again);
    }

    [Fact]
    public void A_name_given_twice_is_named()
    {
        Assert.Equal("Kind", Read(Changed("\"Kind\": \"Edit\",\n", "\"Kind\": \"Edit\", \"Kind\": \"Edit\",\n")).Name);
        // one written with an escape is the same name
        Assert.Equal("Kind", Read(Changed("\"Kind\": \"Edit\",\n", "\"Kind\": \"Edit\", \"K\\u0069nd\": \"Edit\",\n")).Name);
    }

    /// <summary>A save cut short by a power cut or a full disk, wherever it was: not a comma or a quote to look for, but a file to replace.</summary>
    [Fact]
    public void A_file_cut_off_anywhere_ends_too_early()
    {
        for (int length = 1; length < Text.Length; length++)
        {
            string text = Text[..length];
            UnreadableMod found = Read(text);
            Assert.True(found.Fault == ModFileFault.EndsEarly, $"cut at {length}: {found.Fault} in {text[Math.Max(0, length - 30)..]}");
            Assert.Equal(1 + text.TrimEnd().Count(each => each == '\n'), found.Line);
            // what Windows may leave of the rest: zeros
            Assert.Equal(found, Read([.. Encoding.UTF8.GetBytes(text), .. new byte[40]]));
        }
    }

    [Fact]
    public void A_file_without_anything_in_it_is_empty()
    {
        foreach (byte[] file in new byte[][] { [], new byte[5000], "  \r\n"u8.ToArray(), Encoding.UTF8.GetPreamble() }) Assert.Equal((ModFileFault.Empty, 0), (Read(file).Fault, Read(file).Line));
    }

    [Fact]
    public void A_file_saved_in_another_encoding_says_so()
    {
        string accented = Changed("Smarter AI", "Smarter AI, amélioré");
        Assert.Equal(ModFileFault.NotUtf8, Read(Encoding.Latin1.GetBytes(accented)).Fault);
        Assert.Equal(ModFileFault.NotUtf8, Read([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Text)]).Fault);
    }

    /// <summary>A file whose text is fine and is no mod gives the reason an import gives; .NET's own words for a value of the wrong kind are not for the user.</summary>
    [Fact]
    public void A_file_that_is_no_mod_gives_its_reason()
    {
        UnreadableMod other = Read("{ \"theme\": \"slate\" }");
        Assert.Equal(ModFileFault.Other, other.Fault);
        Assert.Contains("Presets", other.Reason);
        // half of a pair of characters in the mod's name can't be read as text
        UnreadableMod wrong = Read(Changed("Smarter AI", "\\ud800"));
        Assert.Equal((ModFileFault.Other, ""), (wrong.Fault, wrong.Reason));
    }

    /// <summary>The mod goes by the name and the game its file gives, as far as the file is read; by the file's name and WARNO otherwise.</summary>
    [Fact]
    public void The_mod_is_named_as_its_file_names_it()
    {
        string renamed = Changed("Smarter AI", "Smarter AI: 2");
        int rules = renamed.IndexOf("\"Conditions\"", StringComparison.Ordinal);
        UnreadableMod late = Read(renamed[..rules] + "," + renamed[rules..]), early = Read(renamed.Replace("{\n  \"ModName\"", "{\n  ,\"ModName\"", StringComparison.Ordinal));
        Assert.Equal(("Smarter AI: 2", GameTitle.SteelDivision2), (late.Mod, late.Game));
        Assert.Equal(("Smarter AI", GameTitle.Warno), (early.Mod, early.Game));
    }

    [Fact]
    public void A_file_put_right_is_read_again_and_one_still_wrong_says_what_is_left()
    {
        using var folder = new TemporaryFolder();
        string first = Write(folder, "Smarter AI", Changed("\"SD2\",", "\"SD2\"").Replace("true", "True", StringComparison.Ordinal)), second = Write(folder, "Zero", "");
        new ModStore(folder.Path).Add(new Mod { Name = "Tank Pack" });

        var store = new ModStore(folder.Path);
        Assert.Equal(["Tank Pack"], store.Mods.Select(mod => mod.Name));
        Assert.Equal([(first, ModFileFault.Missing), (second, ModFileFault.Empty)], store.Unreadable.Select(file => (file.Path, file.Fault)));

        // the comma is back, the mistake in the line after it is not
        File.WriteAllText(first, Text.Replace("true", "True", StringComparison.Ordinal));
        Assert.Empty(store.ReadAgain());
        Assert.Equal([(ModFileFault.Mistake, 5), (ModFileFault.Empty, 0)], store.Unreadable.Select(file => (file.Fault, file.Line)));

        File.WriteAllText(first, Text);
        Mod mod = Assert.Single(store.ReadAgain());
        Assert.Equal(["Smarter AI", "Tank Pack"], store.Mods.Select(each => each.Name));
        Assert.Equal(first, store.PathOf(mod));
        Assert.Equal(second, Assert.Single(store.Unreadable).Path);
        // it is saved where it was
        mod.Presets[0].Name = "Renamed";
        store.Save(mod);
        Assert.Contains("Renamed", File.ReadAllText(first));

        // a file deleted is no mistake any more
        File.Delete(second);
        Assert.Empty(store.ReadAgain());
        Assert.Empty(store.Unreadable);
    }

    [Fact]
    public void A_file_another_program_has_open_is_read_once_it_is_closed()
    {
        using var folder = new TemporaryFolder();
        string file = Write(folder, "Smarter AI", Text);
        ModStore store;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store = new ModStore(folder.Path);
            Assert.Equal((file, ModFileFault.Held), (Assert.Single(store.Unreadable).Path, store.Unreadable[0].Fault));
        }
        Assert.Equal("Smarter AI", Assert.Single(store.ReadAgain()).Name);
    }

    /// <summary>A name the app gives by itself is never that of a mod whose file can't be read: it comes back under its own name.</summary>
    [Fact]
    public void A_name_made_free_leaves_the_mod_that_cant_be_read_its_own()
    {
        using var folder = new TemporaryFolder();
        string file = Write(folder, "My mod", "");
        var store = new ModStore(folder.Path);
        store.Add(new Mod { Name = store.FreeName("My mod") });
        Assert.Equal(["My mod (2)"], store.Mods.Select(mod => mod.Name));

        File.WriteAllText(file, Changed("Smarter AI", "My mod"));
        Assert.Equal("My mod", Assert.Single(store.ReadAgain()).Name);
        Assert.Equal(["My mod", "My mod (2)"], new ModStore(folder.Path).Mods.Select(mod => mod.Name));
    }

    private static string Write(TemporaryFolder folder, string mod, string text)
    {
        string path = Path.Combine(folder.Path, mod, mod + ".mod.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }
}
