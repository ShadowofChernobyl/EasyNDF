using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// WARNO v217301 took a guided missile's speed and acceleration out of its ammunition: they are read from its missile's
/// DefaultConfig (MissileDescriptors.ndf), and a change is written there, on DefaultConfig only.
/// </summary>
public class MissileSpeedsTests
{
    private const string Stinger = "Ammo_SAM_Stinger";
    private const string MissilesPath = "Generated/Gameplay/Gfx/MissileDescriptors.ndf";

    private const string Missiles = """
        export Descriptor_Missile_Stinger is TEntityDescriptor
        (
            ModulesDescriptors = [
                TGuidedMissileMovementModuleDescriptor
                (
                    DefaultConfig = TGuidedMissileMovementConfigDescriptor
                    (
                        MaxSpeedGRU        = 4946
                        MaxAccelerationGRU = 2826
                        AutoGyr            = 1.9
                    )
                    UncontrollableConfig = TGuidedMissileMovementConfigDescriptor
                    (
                        MaxSpeedGRU        = 4946
                        MaxAccelerationGRU = 2826
                        AutoGyr            = 1.3
                    )
                ),
            ]
        )
        """;

    private static Dictionary<string, string> Files()
    {
        Dictionary<string, string> files = UnitReaderTests.WarnoFiles();
        files[MissilesPath] = Missiles;
        return files;
    }

    private static UnitCatalog Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return UnitReader.Read(files, GameTitle.Warno, UnitReaderTests.WarnoTexts);
    }

    private static (string Zip, UnitCatalog Game) GameFiles(TemporaryFolder temp, Dictionary<string, string> files)
    {
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files);
        return (zip, Read(zip));
    }

    private static Weapon StingerOf(UnitCatalog catalog) => catalog.Weapons!.Single(weapon => weapon.Descriptor == Stinger);

    [Fact]
    public void A_missile_ammunition_without_speed_reads_its_missiles_DefaultConfig()
    {
        using var temp = new TemporaryFolder();
        Weapon stinger = StingerOf(GameFiles(temp, Files()).Game);

        Assert.True(stinger.SpeedInMissile);
        Assert.Equal(4946, WeaponStat.Of(MissileSpeeds.Speed)!.Read(stinger));
        Assert.Equal(2826, WeaponStat.Of(MissileSpeeds.Acceleration)!.Read(stinger));
        // the Acceleration row comes back for WARNO once a weapon has it
        Assert.True(WeaponFileValues.IsShownIn(MissileSpeeds.Acceleration, GameTitle.Warno, [stinger]));
    }

    [Fact]
    public void An_ammunition_with_its_own_speed_keeps_it_as_older_files_write_it()
    {
        using var temp = new TemporaryFolder();
        Dictionary<string, string> files = Files();
        files["Generated/Gameplay/Gfx/AmmunitionMissiles.ndf"] = files["Generated/Gameplay/Gfx/AmmunitionMissiles.ndf"]
            .Replace("MissileDescriptor = ", "ProjectileSpeedGRU = 3000\n    MaxAccelerationGRU = 1000\n    MissileDescriptor = ", StringComparison.Ordinal);
        Weapon stinger = StingerOf(GameFiles(temp, files).Game);

        Assert.False(stinger.SpeedInMissile);
        Assert.Equal((3000.0, 1000.0), (stinger.FileNumber(MissileSpeeds.Speed), stinger.FileNumber(MissileSpeeds.Acceleration)));
    }

    [Fact]
    public void A_missing_missile_file_leaves_the_speed_unknown()
    {
        using var temp = new TemporaryFolder();
        Weapon stinger = StingerOf(GameFiles(temp, UnitReaderTests.WarnoFiles()).Game);

        Assert.False(stinger.SpeedInMissile);
        Assert.Null(stinger.FileValue(MissileSpeeds.Speed));
    }

    [Fact]
    public void A_speed_change_is_written_to_the_missiles_DefaultConfig_only_and_reads_back_as_the_Armory_shows_it()
    {
        using var temp = new TemporaryFolder();
        Dictionary<string, string> files = Files();
        (string zip, UnitCatalog game) = GameFiles(temp, files);
        var mod = new Mod { Name = "My mod" };
        WeaponEdit edit = WeaponEdit.For(mod, Stinger);
        edit.Give(MissileSpeeds.Speed, 6000);
        edit.Give(MissileSpeeds.Acceleration, 3000);
        edit.Give(WeaponField.Damage, 9);

        JsonArray rules = WeaponChangeRules.For(mod, game.Weapons!, new TextCatalog(), loadout => loadout);

        JsonObject missileRule = rules.OfType<JsonObject>().Single(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == MissileSpeeds.File);
        Assert.Equal("Descriptor_Missile_Stinger", (string?)missileRule["Conditions"]![0]!["Value"]);
        Assert.Equal(["DefaultConfig > MaxSpeedGRU=6000", "DefaultConfig > MaxAccelerationGRU=3000"],
            missileRule["Actions"]!.AsArray().Select(action => (string?)action!["Target"] + "=" + (string?)action["Value"]));
        // the ammunition's rule has the damage, and nothing it no longer has
        JsonObject ammunitionRule = rules.OfType<JsonObject>().Single(rule => (string?)rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == "AmmunitionMissiles.ndf");
        Assert.Equal(["PhysicalDamages"], ammunitionRule["Actions"]!.AsArray().Select(action => (string?)action!["Target"]));

        List<ChangedFile> changed = Run(rules, files);
        string missileText = changed.Single(file => file.Path.EndsWith("MissileDescriptors.ndf", StringComparison.Ordinal)).Text;
        // UncontrollableConfig is left as it was
        Assert.Equal((1, 1), (System.Text.RegularExpressions.Regex.Matches(missileText, "4946").Count, System.Text.RegularExpressions.Regex.Matches(missileText, "6000").Count));

        Weapon exported = StingerOf(Read(zip, changed));
        Weapon shown = StingerOf(ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog);
        Assert.Equal((6000.0, 3000.0, 9.0), (WeaponStat.Of(MissileSpeeds.Speed)!.Read(exported)!.Value, WeaponStat.Of(MissileSpeeds.Acceleration)!.Read(exported)!.Value, exported.Damage!.Value));
        Assert.Equal(WeaponStat.Of(MissileSpeeds.Speed)!.Read(shown), WeaponStat.Of(MissileSpeeds.Speed)!.Read(exported));

        // a mod's rule on the missile shows as a change of the weapon
        WeaponChange change = WeaponChanges.Between("My mod", game.Weapons!, Read(zip, changed).Weapons!, []).Of(exported)!;
        Assert.Contains(MissileSpeeds.Speed, change.Fields);
        Assert.Contains(MissileSpeeds.Acceleration, change.Fields);
    }

    [Fact]
    public void A_speed_kept_in_a_missile_is_not_changed_on_a_copy_nor_where_other_weapons_fire_the_missile()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = GameFiles(temp, Files()).Game;
        Weapon stinger = StingerOf(game);

        Assert.Null(MissileSpeeds.WhyNotChanged(stinger, MissileSpeeds.Speed, isCopy: false, game.Weapons!));
        Assert.Null(MissileSpeeds.WhyNotChanged(stinger, WeaponField.Damage, isCopy: true, game.Weapons!));
        Assert.Equal("Weapons.Pane.Off.CopyMissile", MissileSpeeds.WhyNotChanged(stinger, MissileSpeeds.Speed, isCopy: true, game.Weapons!));
        Weapon twin = stinger with { Descriptor = "Ammo_SAM_Stinger_Twin" };
        Assert.Equal("Weapons.Pane.Off.SharedMissile", MissileSpeeds.WhyNotChanged(stinger, MissileSpeeds.Acceleration, isCopy: false, [.. game.Weapons!, twin]));
    }

    [Fact]
    public void Another_missile_brings_its_own_speed_and_the_old_ones_is_left_alone()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = GameFiles(temp, Files()).Game;
        Weapon stinger = StingerOf(game);
        var fast = new Dictionary<string, string>(stinger.FileValues) { [MissileSpeeds.Speed] = "7000", ["MissileDescriptor"] = "~/Descriptor_Missile_Fast" };
        game = game with { Weapons = [.. game.Weapons!, stinger with { Descriptor = "Ammo_SAM_Fast", Missile = "~/Descriptor_Missile_Fast", FileValues = fast }] };
        var mod = new Mod { Name = "My mod" };
        WeaponEdit edit = WeaponEdit.For(mod, Stinger);
        edit.Give(MissileSpeeds.Speed, 6000);
        edit.Choose("MissileDescriptor", "~/Descriptor_Missile_Fast");

        Assert.Equal(7000.0, WeaponStat.Of(MissileSpeeds.Speed)!.Read(StingerOf(ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog)));
        Assert.DoesNotContain(WeaponChangeRules.For(mod, game.Weapons!, new TextCatalog(), loadout => loadout),
            rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.FileKey] == MissileSpeeds.File);
    }

    [Fact]
    public void A_copys_rules_never_write_a_missiles_speed_to_its_ammunition()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = GameFiles(temp, Files()).Game;
        var mod = new Mod { Name = "My mod" };
        var copy = new ModWeapon { Descriptor = "Ammo_EZ_Stinger", Name = "Stinger 2", MadeFrom = Stinger, File = "AmmunitionMissiles.ndf" };
        copy.Give(MissileSpeeds.Speed, 6000);
        mod.Weapons.Add(copy);

        JsonArray rules = WeaponChangeRules.For(mod, game.Weapons!, new TextCatalog(), loadout => loadout);

        Assert.DoesNotContain(rules.OfType<JsonObject>().SelectMany(rule => rule["Actions"]!.AsArray()), action => (string?)action!["Target"] is MissileSpeeds.Speed or "DefaultConfig > MaxSpeedGRU");
    }

    /// <summary>Runs the rules on each file, as the export does, and gives back the files they changed.</summary>
    private static List<ChangedFile> Run(JsonArray rules, Dictionary<string, string> files)
    {
        var changed = new List<ChangedFile>();
        foreach ((string path, string text) in files)
        {
            JsonArray forFile = DivisionChangeRules.ForFile(rules, Path.GetFileName(path));
            if (forFile.Count == 0) continue;
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(forFile), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats.Where(rule => rule.Kind != "Group"), rule => Assert.True(rule.Matched > 0, rule.Name + " matched nothing"));
            changed.Add(new ChangedFile("C:/Mod/GameData/" + path, result.Text!));
        }
        return changed;
    }
}
