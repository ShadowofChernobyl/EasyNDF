using System.Text.Json.Nodes;

namespace EasyNdf.App.Tests;

/// <summary>After an update, the user is asked once about each new bundled mod, unless told not to or the mod is gone.</summary>
public class BundledModUpdateTests
{
    private static bool Due(JsonObject state, JsonObject settings, string text = "new", params string[] mods) =>
        MainView.BundledModUpdateIsDue(state, settings, text, mods, "WTO");

    [Fact]
    public void A_new_bundled_mod_is_offered_once()
    {
        var state = new JsonObject();
        Assert.True(Due(state, [], "new", "WTO", "My mod"));
        Assert.False(Due(state, [], "new", "WTO", "My mod"));
        Assert.True(Due(state, [], "newer", "WTO"));
    }

    [Fact]
    public void Not_asked_when_switched_off_or_the_mod_is_gone_and_still_remembered_as_offered()
    {
        var state = new JsonObject();
        Assert.False(Due(state, new JsonObject { [MainView.AskBundledModSetting] = false }, "new", "WTO"));
        Assert.False(Due(state, [], "new", "WTO"));
        Assert.False(Due([], [], "new", "My mod"));
    }

    [Fact]
    public void The_bundled_mod_is_read_and_has_its_rule_sets()
    {
        EasyNdf.Data.Mod mod = EasyNdf.App.Mods.DefaultMods.TacticalOverhaul;
        Assert.Equal("WARNO Tactical Overhaul", mod.Name);
        Assert.Equal(19, mod.Presets.Count);
        Assert.Contains(mod.Presets, preset => preset.Name == "WTO (TacticalUnits.ndf)");
    }

    [Fact]
    public void Update_replaces_the_rule_sets_and_every_Armory_change_but_keeps_the_deck_numbers()
    {
        var mine = new EasyNdf.Data.Mod
        {
            Name = "WTO",
            Presets = [new EasyNdf.Data.ModPreset { Name = "Old" }],
            PresetGroups = [new EasyNdf.Data.PresetGroup { Name = "My group" }],
            Units = [new EasyNdf.Data.Units.ModUnit()],
            UnitEdits = [new EasyNdf.Data.Units.UnitEdit()],
            Weapons = [new EasyNdf.Data.Weapons.ModWeapon()],
            WeaponEdits = [new EasyNdf.Data.Weapons.WeaponEdit()],
            Divisions = [new EasyNdf.Data.Divisions.ModDivision()],
            Tabs = [new EasyNdf.Data.Divisions.ModTab()],
            TabOrder = ["INF"],
        };
        mine.UnitDeckNumbers["Descriptor_Unit_Mine"] = 400000;
        var bundled = new EasyNdf.Data.Mod { Name = "WTO", Presets = [new EasyNdf.Data.ModPreset { Name = "New" }] };

        MainView.UpdateInPlace(mine, bundled);

        Assert.Equal(["New"], mine.Presets.Select(preset => preset.Name));
        Assert.Empty(mine.PresetGroups);
        Assert.Empty(mine.Units);
        Assert.Empty(mine.UnitEdits);
        Assert.Empty(mine.Weapons);
        Assert.Empty(mine.WeaponEdits);
        Assert.Empty(mine.Divisions);
        Assert.Empty(mine.Tabs);
        Assert.Null(mine.TabOrder);
        Assert.Equal(400000, mine.UnitDeckNumbers["Descriptor_Unit_Mine"]);
    }

    [Fact]
    public void Update_counts_what_only_the_users_copy_has()
    {
        var mine = new EasyNdf.Data.Mod { Name = "WTO" };
        mine.Presets.Add(new EasyNdf.Data.ModPreset { Name = "Shared" });
        mine.Presets.Add(new EasyNdf.Data.ModPreset { Name = "My tweaks" });
        mine.Divisions.Add(new EasyNdf.Data.Divisions.ModDivision { Descriptor = "Descriptor_Deck_Mine" });
        mine.Units.Add(new EasyNdf.Data.Units.ModUnit { Descriptor = "Descriptor_Unit_Mine" });
        mine.UnitEdits.Add(new EasyNdf.Data.Units.UnitEdit { Descriptor = "Descriptor_Unit_Both" });
        mine.WeaponEdits.Add(new EasyNdf.Data.Weapons.WeaponEdit { Descriptor = "Ammo_Mine" });
        var next = new EasyNdf.Data.Mod { Name = "WTO" };
        next.Presets.Add(new EasyNdf.Data.ModPreset { Name = "Shared" });
        next.UnitEdits.Add(new EasyNdf.Data.Units.UnitEdit { Descriptor = "Descriptor_Unit_Both" });

        Assert.Equal((1, 1, 1, 1), MainView.RemovedByUpdate(mine, next));
        Assert.Equal((0, 0, 0, 0), MainView.RemovedByUpdate(next, next));
    }
}
