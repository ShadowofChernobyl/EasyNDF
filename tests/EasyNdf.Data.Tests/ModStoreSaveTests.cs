using System.Text;
using System.Text.Json.Nodes;

namespace EasyNdf.Data.Tests;

/// <summary>
/// A mod is saved from the text it is made into, no longer read back into JSON and made again first: the file must
/// hold exactly the bytes it held before, for rules with every kind of value and every character, and a mod too deep
/// to be saved must still fail to save.
/// </summary>
public class ModStoreSaveTests
{
    /// <summary>The text a mod was saved as before: its text read back into JSON and made again.</summary>
    private static string SavedBefore(Mod mod) => JsonFiles.ToText(JsonFiles.Parse(ModFiles.StoredText(mod)));

    /// <summary>Text with letters, quotes, a backslash, a line separator, an emoji, a tab and half of a pair.</summary>
    private static string AwkwardText(int seed) =>
        "Rule " + new string([(char)0xE9, (char)0x4E2D, (char)0xA0, (char)0x2028, (char)0xD83D, (char)0xDE00, (char)0x9]) + " \"quoted\" "
        + (char)0x5C + " back <tag> & 'single' a" + (char)0xD800 + "b " + seed;

    /// <summary>A rule with numbers, texts and lists of the kinds rules hold, and some read from a file as it was written.</summary>
    private static JsonNode RuleWithEveryKindOfValue(int seed)
    {
        var random = new Random(seed);
        var rule = new JsonObject
        {
            ["Name"] = AwkwardText(seed),
            ["Kind"] = "Edit",
            ["Enabled"] = random.Next(2) == 0,
            ["Numbers"] = new JsonArray(0.1, 1e-7, 1e21, 123456789012345, -0.0, 3.0, double.Epsilon, 1.0 / 3, random.NextDouble() * 1000, int.MaxValue, long.MinValue, 2.5m),
            ["Nothing"] = null,
            ["Control"] = new string([(char)0x1, (char)0x1F, (char)0x7F]),
        };
        // values parsed from a file, kept as the file wrote them
        rule["FromFile"] = JsonNode.Parse("{\"Value\": 1.50, \"Big\": 1E+3, \"Text\": \"" + (char)0x5C + "u00e9" + (char)0x5C + "n\", \"List\": [1, 2.0, -3e-2]}");
        return rule;
    }

    private static Mod MadeUpMod(int seed) => new()
    {
        Name = "Saved mod " + seed + " " + (char)0xE4,
        Presets =
        [
            new ModPreset { Name = "First", Rules = [RuleWithEveryKindOfValue(seed), RuleWithEveryKindOfValue(seed + 1)] },
            new ModPreset { Name = "Second (Ammunition.ndf)", Rules = [RuleWithEveryKindOfValue(seed + 2)], AppliesTo = ["Ammunition.ndf", "Units.ndf"] },
        ],
    };

    [Fact]
    public void A_saved_mod_file_holds_the_same_bytes_as_before()
    {
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        for (int seed = 0; seed < 20; seed++)
        {
            Mod mod = MadeUpMod(seed);
            store.Add(mod);
            store.Save(mod);
            string file = Directory.GetFiles(folder.Path, "*.mod.json", SearchOption.AllDirectories).Single(path => Path.GetFileName(path).StartsWith("Saved mod " + seed + " ", StringComparison.Ordinal));
            Assert.Equal(Encoding.UTF8.GetBytes(SavedBefore(mod)), File.ReadAllBytes(file));
        }
    }

    [Fact]
    public void A_read_only_mod_file_can_be_deleted_and_replaced()
    {
        // a mod copied in from a read-only place: Import's Replace deletes it, then saves the new one under its name
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        Mod old = MadeUpMod(1);
        store.Add(old);
        store.Save(old);
        string file = Directory.GetFiles(folder.Path, "*.mod.json", SearchOption.AllDirectories).Single();
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);

        store.Delete(old);
        Assert.False(File.Exists(file));
        Mod incoming = MadeUpMod(1);
        store.Add(incoming);
        store.Save(incoming);
        Assert.Equal([file], Directory.GetFiles(folder.Path, "*.mod.json", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_mod_whose_file_another_program_holds_stays_until_it_lets_go()
    {
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        Mod mod = MadeUpMod(1);
        store.Add(mod);
        string file = store.PathOf(mod)!;
        Assert.Equal(OnlyModFileIn(folder.Path), file);

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert.True(JsonFiles.IsHeld(Assert.ThrowsAny<IOException>(() => store.Delete(mod))));
        Assert.Contains(mod, store.Mods);
        Assert.Equal(file, store.PathOf(mod));

        store.Delete(mod);
        Assert.False(File.Exists(file));
        Assert.Empty(store.Mods);
        // what else can go wrong with a file is not another program's doing
        Assert.False(JsonFiles.IsHeld(new UnauthorizedAccessException()));
        Assert.False(JsonFiles.IsHeld(new FileNotFoundException()));
        Assert.False(JsonFiles.IsHeld(new IOException("The device is not ready.", unchecked((int)0x80070015))));
    }

    private static string OnlyModFileIn(string folder) => Directory.GetFiles(folder, "*.mod.json", SearchOption.AllDirectories).Single();

    [Fact]
    public void Replacing_a_mod_whose_file_another_program_holds_keeps_the_old_one_and_says_why()
    {
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        Mod old = MadeUpMod(1);
        store.Add(old);
        string file = OnlyModFileIn(folder.Path);
        byte[] before = File.ReadAllBytes(file);
        Mod incoming = MadeUpMod(1), other = MadeUpMod(2);
        incoming.Presets.RemoveAt(1);

        ImportResult refused;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            refused = store.Import([incoming, other], (_, _) => ImportChoice.Replace);

        // the other mod of the import is in, and the old one is still there, in the app and on disk
        (Mod failed, Exception problem) = Assert.Single(refused.Failed);
        Assert.Same(incoming, failed);
        Assert.True(JsonFiles.IsHeld(problem));
        Assert.Empty(refused.Replaced);
        Assert.Same(other, refused.LastMod);
        Assert.Equal([old, other], store.Mods);
        Assert.Equal(before, File.ReadAllBytes(file));

        // free again: the same import works, in the same file
        ImportResult replaced = store.Import([incoming], (_, _) => ImportChoice.Replace);
        Assert.Empty(replaced.Failed);
        Assert.Equal([incoming.Name], replaced.Replaced);
        Assert.Equal([incoming, other], store.Mods);
        Assert.Equal(2, Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories).Length);
        Assert.Single(new ModStore(folder.Path).Find(incoming.Name)!.Presets);

        // the second try counts with the first
        refused.Add(replaced);
        Assert.Equal([incoming.Name], refused.Replaced);
        Assert.Equal(other.Presets.Count + 1, refused.Added);
        Assert.Same(incoming, refused.LastMod);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mod_file_held_for_a_moment_is_replaced_or_deleted_once_it_is_free(bool replace)
    {
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        Mod old = MadeUpMod(1);
        store.Add(old);
        var held = new FileStream(OnlyModFileIn(folder.Path), FileMode.Open, FileAccess.Read, FileShare.Read);
        // a thread of its own: the pool's are all busy at times, with every test running at once, and would let go too late
        var letGo = new Thread(() => { Thread.Sleep(300); held.Dispose(); });
        letGo.Start();

        if (replace) Assert.Empty(store.Import([MadeUpMod(1)], (_, _) => ImportChoice.Replace).Failed);
        else store.Delete(old);

        letGo.Join();
        Assert.Equal(replace ? 1 : 0, store.Mods.Count);
        Assert.Equal(replace ? 1 : 0, Directory.GetFiles(folder.Path, "*.mod.json", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void Replacing_a_mod_named_the_same_but_for_case_takes_the_new_name()
    {
        using var folder = new TemporaryFolder();
        var store = new ModStore(folder.Path);
        store.Add(new Mod { Name = "Test mod" });

        ImportResult result = store.Import([new Mod { Name = "TEST MOD" }], (_, _) => ImportChoice.Replace);

        Assert.Equal(["TEST MOD"], result.Replaced);
        Assert.Equal(["TEST MOD"], store.Mods.Select(mod => mod.Name));
        Assert.Equal(["TEST MOD"], new ModStore(folder.Path).Mods.Select(mod => mod.Name));
        Assert.Equal("TEST MOD.mod.json", Path.GetFileName(OnlyModFileIn(folder.Path)));
    }

    [Fact]
    public void A_large_mod_put_together_from_its_rule_sets_is_written_as_in_one_go()
    {
        var mod = new Mod { Name = "Large " + (char)0xE4, ArmoryFirst = true, PresetGroups = [new PresetGroup { Name = "Group" }] };
        for (int at = 0; at < 40; at++)
        {
            JsonArray rules = [];
            for (int rule = 0; rule < (at == 7 ? 0 : 60); rule++) rules.Add(at == 5 && rule == 3 ? null : RuleWithEveryKindOfValue(at * 100 + rule));
            mod.Presets.Add(new ModPreset { Name = AwkwardText(at), Rules = rules, AppliesTo = at % 3 == 0 ? ["A.ndf"] : null, Group = at % 4 == 0 ? "Group" : null });
            if (at % 2 == 0) mod.Presets[at].PackRules();
        }
        Assert.Equal(ModFiles.StoredText(mod), Encoding.UTF8.GetString(ModFiles.StoredUtf8(mod)));
        Assert.Equal(Encoding.UTF8.GetBytes(SavedBefore(mod)), JsonFiles.AsMadeAgain(ModFiles.StoredUtf8(mod)));
        Assert.True(mod.Presets[2].IsPacked);
        // one rule too deep is refused as before
        mod.Presets[1].Rules.Add(Nested(70));
        Assert.Throws<InvalidOperationException>(() => ModFiles.StoredText(mod));
        Assert.Throws<InvalidOperationException>(() => ModFiles.StoredUtf8(mod));
    }

    [Fact]
    public void Every_character_is_saved_as_before()
    {
        // each UTF-16 character on its own (halves of pairs among them), and with a whole pair after it
        string pair = new([(char)0xD83D, (char)0xDE00]);
        var texts = new JsonArray();
        for (int code = 0; code <= char.MaxValue; code++)
        {
            texts.Add(((char)code).ToString());
            texts.Add("a" + (char)code + pair + (char)code);
        }
        var mod = new Mod { Name = "Characters", Presets = [new ModPreset { Name = "All", Rules = [new JsonObject { ["Name"] = "Texts", ["Kind"] = "Edit", ["Params"] = texts }] }] };

        Assert.Equal(SavedBefore(mod), JsonFiles.AsMadeAgain(ModFiles.StoredText(mod)));
        // without halves of pairs, the text is written just as it is made
        var whole = new Mod { Name = "Whole", Presets = [new ModPreset { Name = "All", Rules = [RuleWithoutHalves()] }] };
        Assert.Equal(SavedBefore(whole), ModFiles.StoredText(whole));
    }

    private static JsonNode RuleWithoutHalves()
    {
        var texts = new JsonArray();
        for (int code = 0; code <= char.MaxValue; code++)
            if (!char.IsSurrogate((char)code)) texts.Add("x" + (char)code);
        return new JsonObject { ["Name"] = "Texts", ["Kind"] = "Edit", ["Params"] = texts };
    }

    /// <summary>Rules nested this deep: lists in lists.</summary>
    private static JsonNode Nested(int depth)
    {
        JsonNode inner = new JsonArray(1);
        for (int level = 1; level < depth; level++) inner = new JsonArray(inner);
        return new JsonObject { ["Name"] = "Deep", ["Kind"] = "Edit", ["Params"] = inner };
    }

    private static string Outcome(Func<string> save)
    {
        try { return save(); }
        catch (Exception problem) when (problem is InvalidOperationException or System.Text.Json.JsonException) { return "cannot be saved"; }
    }

    [Fact]
    public void A_mod_too_deep_to_save_still_cannot_be_saved()
    {
        int saved = 0, refused = 0;
        for (int depth = 50; depth <= 80; depth++)
        {
            var mod = new Mod { Name = "Deep " + depth, Presets = [new ModPreset { Name = "Deep", Rules = [Nested(depth)] }] };
            string before = Outcome(() => SavedBefore(mod));
            Assert.Equal(before, Outcome(() => JsonFiles.AsMadeAgain(ModFiles.StoredText(mod))));
            if (before == "cannot be saved") refused++;
            else saved++;
        }
        // both sides of the limit were tried
        Assert.True(saved > 0 && refused > 0, $"{saved} saved, {refused} refused");
    }

    /// <summary>Undo went on without a word when a mod's file could not be written, and closing the app lost what it had put back.</summary>
    [Fact]
    public void Undo_says_which_mod_could_not_be_saved_and_has_it_all_the_same()
    {
        using var temp = new TemporaryFolder();
        var store = new ModStore(temp.Path);
        var mod = new Mod { Name = "Mine", Presets = [new ModPreset { Name = "Set" }] };
        store.Add(mod);
        Mod before = mod.DeepCopy();
        before.Presets.Clear();

        IReadOnlyList<(Mod Mod, string Problem)> notSaved;
        using (new FileStream(store.PathOf(mod)!, FileMode.Open, FileAccess.Read, FileShare.Read)) notSaved = store.Restore([before]);

        Assert.Same(before, Assert.Single(notSaved).Mod);
        Assert.Same(before, store.Mods.Single());
        Assert.Empty(store.Restore([before]));
    }

    [Fact]
    public void A_mod_Undo_has_put_another_in_place_of_is_not_written_to_a_file_of_its_own()
    {
        using var temp = new TemporaryFolder();
        var store = new ModStore(temp.Path);
        var mod = new Mod { Name = "Mine", Presets = [new ModPreset { Name = "Set" }] };
        store.Add(mod);
        store.Restore([mod.DeepCopy()]);

        // something still holding the mod as it was saves it
        mod.Presets.Clear();
        store.Save(mod);

        Assert.Single(Directory.GetFiles(temp.Path, "*.mod.json", SearchOption.AllDirectories));
        store.Save(store.Mods.Single());
        Assert.Single(Directory.GetFiles(temp.Path, "*.mod.json", SearchOption.AllDirectories));
        Assert.Single(store.Mods.Single().Presets);
    }
}
