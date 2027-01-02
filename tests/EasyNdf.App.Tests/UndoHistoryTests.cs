using System.Text.Json.Nodes;
using System.Windows.Threading;
using EasyNdf.App.Files;
using EasyNdf.App.Mods;
using EasyNdf.Data;

namespace EasyNdf.App.Tests;

/// <summary>
/// Undo files a step for each change to the mods, and none for opening another mod; a mod added and then opened, as
/// New and Make Copy do, is a change even though only the opening is told.
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class UndoHistoryTests : IDisposable
{
    private readonly List<Mod> modsMade = [];

    public void Dispose()
    {
        // by name: Undo and Redo put copies in place of the mods made
        foreach (Mod mod in modsMade)
            if (AppData.Current.ModStore.Find(mod.Name) is Mod now) AppData.Current.ModStore.Delete(now);
    }

    private Mod NewMod(string name)
    {
        var mod = new Mod { Name = name, Presets = [new ModPreset { Name = name + " (Ammunition.ndf)", Rules = [new JsonObject { ["Name"] = "A rule", ["Kind"] = "Edit" }] }] };
        AppData.Current.ModStore.Add(mod);
        modsMade.Add(mod);
        return mod;
    }

    private static UndoHistory NewHistory()
    {
        var history = new UndoHistory(AppData.Current, new FileListModel());
        AppData.Current.ModsChanged += history.ModsChanged;
        return history;
    }

    [Fact]
    public void Opening_another_mod_is_not_a_step()
    {
        Mod first = NewMod("Undo open test A");
        Mod second = NewMod("Undo open test B");
        UndoHistory history = NewHistory();
        try
        {
            AppData.Current.Open(second);
            AppData.Current.Open(first);
            Assert.False(history.CanUndo);
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    /// <summary>
    /// The Armory rules an earlier version made are made again by the app itself: that is no step, and after an Undo it leaves
    /// Redo as it is. A state from before it, put back, is due for it once more.
    /// </summary>
    [Fact]
    public void What_the_app_makes_again_by_itself_is_no_step()
    {
        string name = NewMod("Undo own change test").Name;
        Mod Now() => AppData.Current.ModStore.Find(name)!;
        string RuleNow() => (string)Now().Presets[0].Rules[0]!["Name"]!;
        void Rename(string rule)
        {
            Now().Presets[0].Rules[0]!["Name"] = rule;
            AppData.Current.Save(Now());
        }
        bool IsDue() => ArmoryRulesMade.AreOlder(name, "9.9.9", "the game");
        ArmoryRulesMade.Forget(name);
        UndoHistory history = NewHistory();
        void MadeAgain(string rule) => history.WithoutStep(() =>
        {
            ArmoryRulesMade.Remember(name, "9.9.9", "the game");
            Rename(rule);
        });
        try
        {
            Rename("By the user");
            MadeAgain("By the user, made again");
            Assert.True(history.CanUndo);

            history.Undo();
            Assert.Equal("A rule", RuleNow());
            Assert.True(IsDue());
            MadeAgain("A rule, made again");
            Assert.False(history.CanUndo);
            Assert.True(history.CanRedo);

            history.Redo();
            Assert.Equal("By the user, made again", RuleNow());
            Assert.False(IsDue());
            history.Undo();
            Assert.Equal("A rule, made again", RuleNow());
            Assert.False(IsDue());

            // a step that is another mod's: the state before it has this mod as it is made again now
            Rest();
            Mod other = NewMod("Undo own change test, another");
            AppData.Current.TellModsChanged();
            MadeAgain("A rule, made once more");
            history.Undo();
            Assert.Null(AppData.Current.ModStore.Find(other.Name));
            Assert.Equal("A rule, made once more", RuleNow());

            // looked over with nothing to make again: the states before it are not due any more either
            ArmoryRulesMade.Forget(name);
            Rest();
            Rename("By the user again");
            history.Undo();
            Assert.Equal("A rule, made once more", RuleNow());
            ArmoryRulesMade.Forget(name);
            history.WithoutStep(() => ArmoryRulesMade.Remember(name, "9.9.9", "the game"));
            history.Redo();
            history.Undo();
            Assert.False(IsDue());
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
            ArmoryRulesMade.Forget(name);
        }
    }

    [Fact]
    public void Each_change_to_the_groups_of_rule_sets_or_the_run_order_is_a_step_and_a_fold_is_none()
    {
        string name = NewMod("Undo group test").Name;
        Mod Now() => AppData.Current.ModStore.Find(name)!;
        UndoHistory history = NewHistory();
        void Change(Action<Mod> change)
        {
            change(Now());
            AppData.Current.Save(Now());
            Rest();
        }
        try
        {
            string firstRule = "A rule";
            Change(mod => mod.Presets[0].Rules[0]!["Name"] = "Renamed first");
            Change(mod => mod.PresetGroups.Add(new PresetGroup { Name = "Weapons" }));
            Change(mod => mod.Presets[0].Group = "Weapons");
            Change(mod => mod.ArmoryFirst = !mod.ArmoryFirst);
            bool armoryFirst = Now().ArmoryFirst;

            history.Undo();
            Assert.Equal(!armoryFirst, Now().ArmoryFirst);
            Assert.Equal("Weapons", Now().Presets[0].Group);
            history.Undo();
            Assert.Null(Now().Presets[0].Group);
            Assert.Single(Now().PresetGroups);
            history.Undo();
            Assert.Empty(Now().PresetGroups);
            Assert.Equal("Renamed first", (string?)Now().Presets[0].Rules[0]?["Name"]);
            history.Undo();
            Assert.Equal(firstRule, (string?)Now().Presets[0].Rules[0]?["Name"]);
            Assert.False(history.CanUndo);

            // and all of it comes back
            for (int step = 0; step < 4; step++) history.Redo();
            Assert.Equal(("Weapons", armoryFirst, "Renamed first"), (Now().Presets[0].Group, Now().ArmoryFirst, (string?)Now().Presets[0].Rules[0]?["Name"]));

            // folding a group shows less, and changes nothing
            Change(mod => mod.PresetGroups[0].IsFolded = true);
            history.Undo();
            Assert.Equal(!armoryFirst, Now().ArmoryFirst);
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    /// <summary>A change to a watermark is no step, so the copy Undo brings a deleted mod back from may have an earlier one.</summary>
    [Fact]
    public void A_deleted_mod_comes_back_with_the_watermark_it_had()
    {
        Mod mod = NewMod("Undo watermark test");
        UndoHistory history = NewHistory();
        try
        {
            mod.Watermark = new ModWatermark(true, "Author", "2.0", "1", Ask: true);
            AppData.Current.Save(mod);
            Assert.False(history.CanUndo);
            AppData.Current.ModStore.Delete(mod);
            AppData.Current.TellModsChanged();
            Assert.True(history.Undo().IsDone);
            Assert.Equal("2.0", AppData.Current.ModStore.Find(mod.Name)?.Watermark?.Version);
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    [Fact]
    public void A_mod_added_then_opened_is_a_step_and_undo_takes_it_away()
    {
        NewMod("Undo add test A");
        UndoHistory history = NewHistory();
        try
        {
            AppData.Current.Open(AppData.Current.Mods[0]);
            Mod added = NewMod("Undo add test B");
            AppData.Current.Open(added);
            Assert.True(history.CanUndo);
            history.Undo();
            Assert.Null(AppData.Current.ModStore.Find("Undo add test B"));
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    [Fact]
    public void A_rule_changed_and_saved_after_opening_is_a_step()
    {
        Mod first = NewMod("Undo edit test A");
        Mod second = NewMod("Undo edit test B");
        UndoHistory history = NewHistory();
        try
        {
            AppData.Current.Open(second);
            Assert.False(history.CanUndo);
            second.Presets[0].Rules[0]!["Name"] = "Changed";
            AppData.Current.Save(second);
            Assert.True(history.CanUndo);
            AppData.Current.Open(first);
            history.Undo();
            Assert.Equal("A rule", (string?)AppData.Current.ModStore.Find("Undo edit test B")!.Presets[0].Rules[0]!["Name"]);
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    [Fact]
    public void Steps_kept_packed_come_back_as_they_were_and_leave_the_history_as_it_was()
    {
        NewMod("Undo pack test A");
        Mod second = NewMod("Undo pack test B");
        UndoHistory history = NewHistory();
        try
        {
            foreach (string name in new[] { "First", "Second" })
            {
                Mod mod = AppData.Current.ModStore.Find("Undo pack test B")!;
                mod.Presets[0].Rules[0]!["Name"] = name;
                AppData.Current.Save(mod);
                // each change its own step: the moment of the one before is over
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            }
            string NameNow() => (string?)AppData.Current.ModStore.Find("Undo pack test B")!.Presets[0].Rules[0]!["Name"] ?? "";
            history.Undo();
            Assert.Equal("First", NameNow());
            history.Undo();
            Assert.Equal("A rule", NameNow());
            Assert.False(history.CanUndo);
            history.Redo();
            history.Redo();
            Assert.Equal("Second", NameNow());
            history.Undo();
            Assert.Equal("First", NameNow());
            Assert.Equal("A rule", (string?)AppData.Current.ModStore.Find("Undo pack test A")!.Presets[0].Rules[0]!["Name"]);
        }
        finally
        {
            AppData.Current.ModsChanged -= history.ModsChanged;
        }
    }

    /// <summary>Lets the window's thread rest, as it does between two things the user does: the next change is a step of its own.</summary>
    private static void Rest() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    [Fact]
    public void Changes_made_while_the_history_is_paused_are_one_step_as_an_export_is()
    {
        WindowThread.Run(() =>
        {
            Mod mod = NewMod("Undo pause test");
            UndoHistory history = NewHistory();
            try
            {
                // not paused: two changes, with a rest between them, are two steps
                mod.Presets[0].Rules[0]!["Name"] = "First";
                AppData.Current.Save(mod);
                Rest();
                mod.Presets[0].Rules[0]!["Name"] = "Second";
                AppData.Current.Save(mod);
                Rest();
                history.Undo();
                Assert.Equal("First", (string?)AppData.Current.ModStore.Find("Undo pause test")!.Presets[0].Rules[0]!["Name"]);
                history.Undo();
                Assert.False(history.CanUndo);

                // paused, as while an export runs: the same two changes are one step, filed when the pause ends
                mod = AppData.Current.ModStore.Find("Undo pause test")!;
                history.IsPaused = true;
                mod.Presets[0].Rules[0]!["Name"] = "First";
                AppData.Current.Save(mod);
                Rest();
                mod.Presets[0].Rules[0]!["Name"] = "Second";
                AppData.Current.Save(mod);
                Rest();
                Assert.False(history.CanUndo);
                history.IsPaused = false;
                history.Mark();
                Assert.True(history.CanUndo);
                history.Undo();
                Assert.Equal("A rule", (string?)AppData.Current.ModStore.Find("Undo pause test")!.Presets[0].Rules[0]!["Name"]);
                Assert.False(history.CanUndo);
            }
            finally
            {
                AppData.Current.ModsChanged -= history.ModsChanged;
            }
        });
    }
}
