using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Engine.Mods;
using EasyNdf.App.Mods;
using EasyNdf.App.Text;

namespace EasyNdf.App.Rules;

/// <summary>
/// The Rules tab (the HTML app's <c>#pagePresets</c>): the open mod, its presets, which are selected and which is open,
/// and the open preset's rules. Questions to the user (names, "Delete...?") are asked by the page, which then calls
/// these methods; every change is saved at once (see <see cref="AppData.Save"/>), except while the rule window has a
/// rule open: its changes are saved on Done (see <see cref="StartEditingRule"/>).
/// </summary>
public sealed partial class RulesModel : INotifyPropertyChanged
{
    private readonly HashSet<ModPreset> selectedPresets = [];
    private ModPreset? presetAnchor;
    private readonly HashSet<int> selectedRules = [];
    private int ruleAnchor;
    private JsonArray? rulesShownFor;

    /// <summary>The mod shown last, and its name then, to tell another mod from the same one renamed or put back by Undo.</summary>
    private Mod? shownMod;
    private string shownModName = "";

    /// <summary>Starts with the open mod and its first preset.</summary>
    public RulesModel() => Refresh();

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    private static AppData Data => AppData.Current;

    /// <summary>The open mod.</summary>
    public Mod OpenMod => Data.OpenMod;

    /// <summary>Every mod's name, for the Mod box, in name order.</summary>
    public IReadOnlyList<string> ModNames => [.. Data.Mods.Select(m => m.Name)];

    /// <summary>
    /// The open mod's presets of its own as listed, which is the order they run in (<see cref="Mod.PresetsInOrder"/>):
    /// those in no group first, then each group's (<see cref="Mod.PresetGroups"/>), the groups in the order given them; its Armory
    /// presets are listed apart (<see cref="ArmoryPresetsOfOpenMod"/>).
    /// </summary>
    public IReadOnlyList<ModPreset> Presets => [.. OpenMod.PresetsInOrder().Where(p => !p.IsArmoryPreset)];

    /// <summary>
    /// Ctrl+Up and Ctrl+Down on the rule sets: every selected rule set moves one place up or down among those of its
    /// group (or of no group), and so runs earlier or later. At its box's edge it crosses into the next part of the list
    /// instead: down from a box's last rule set into the next box as its first, up from a box's first into the part
    /// above as its last (the rule sets in no group are above every box, as they run first). One that would pass the
    /// list's top or bottom, or run into another selected one held there, stays where it is.
    /// </summary>
    public void MoveSelectedPresets(int direction)
    {
        IReadOnlyList<ModPreset> listed = Presets;
        HashSet<string> groups = [.. OpenMod.PresetGroups.Select(group => group.Name)];
        string? GroupOf(ModPreset preset) => preset.Group is string group && groups.Contains(group) ? group : null;
        List<ModPreset> picked = [.. listed.Where(selectedPresets.Contains)];
        if (picked.Count == 0) return;
        var held = new HashSet<ModPreset>();
        bool moved = false;
        foreach (ModPreset preset in direction < 0 ? picked : Enumerable.Reverse(picked))
        {
            List<ModPreset> section = [.. Presets.Where(other => GroupOf(other) == GroupOf(preset))];
            int at = section.IndexOf(preset), to = at + direction;
            if ((to < 0 || to >= section.Count) && CrossPresetGroupEdge(preset, GroupOf(preset), direction))
            {
                moved = true;
                continue;
            }
            if (to < 0 || to >= section.Count || held.Contains(section[to]))
            {
                held.Add(preset);
                continue;
            }
            // the two change places in the mod's own list, which the order of running follows
            int mine = OpenMod.Presets.IndexOf(preset), theirs = OpenMod.Presets.IndexOf(section[to]);
            (OpenMod.Presets[mine], OpenMod.Presets[theirs]) = (OpenMod.Presets[theirs], OpenMod.Presets[mine]);
            moved = true;
        }
        if (!moved) return;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>
    /// A rule set at its part's edge moved on: into the next part of the list (no group, then each group in order), as
    /// the first of it going down and the last going up. False at the list's top or bottom.
    /// </summary>
    private bool CrossPresetGroupEdge(ModPreset preset, string? group, int direction)
    {
        List<string?> parts = [null, .. OpenMod.PresetGroups.Select(each => (string?)each.Name)];
        int at = parts.IndexOf(group), to = at + direction;
        if (at < 0 || to < 0 || to >= parts.Count) return false;
        string? target = parts[to];
        HashSet<string> groups = [.. OpenMod.PresetGroups.Select(each => each.Name)];
        List<ModPreset> members = [.. Presets.Where(other => !ReferenceEquals(other, preset) && (other.Group is string name && groups.Contains(name) ? name : null) == target)];
        OpenMod.Presets.Remove(preset);
        preset.Group = target;
        int place = members.Count == 0 ? OpenMod.Presets.Count
            : direction > 0 ? OpenMod.Presets.IndexOf(members[0]) : OpenMod.Presets.IndexOf(members[^1]) + 1;
        OpenMod.Presets.Insert(place, preset);
        return true;
    }

    /// <summary>The open mod's groups of rule sets, in name order, as listed.</summary>
    public IReadOnlyList<PresetGroup> PresetGroups => [.. OpenMod.PresetGroups];

    /// <summary>
    /// Ctrl+Up and Ctrl+Down on a group's heading: the group moves one place up or down among the groups, with its rule
    /// sets, and so they run earlier or later. The rule sets in no group stay above every group.
    /// </summary>
    public void MovePresetGroup(string name, int direction)
    {
        int at = OpenMod.PresetGroups.FindIndex(group => group.Name == name), to = at + direction;
        if (at < 0 || to < 0 || to >= OpenMod.PresetGroups.Count) return;
        (OpenMod.PresetGroups[at], OpenMod.PresetGroups[to]) = (OpenMod.PresetGroups[to], OpenMod.PresetGroups[at]);
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>Whether the open mod has a group of rule sets of that name.</summary>
    public bool PresetGroupExists(string name) => OpenMod.PresetGroups.Any(group => group.Name == name);

    /// <summary>A new group of rule sets; the selected ones go in it when <paramref name="withSelected"/>. Undo takes it back.</summary>
    public void NewPresetGroup(string name, bool withSelected)
    {
        if (PresetGroupExists(name)) return;
        OpenMod.PresetGroups.Add(new PresetGroup { Name = name });
        if (withSelected)
            foreach (ModPreset preset in SelectedPresets.Where(p => !p.IsArmoryPreset)) preset.Group = name;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>Puts the selected rule sets in a group, or in none (null).</summary>
    public void MovePresetsToGroup(string? name)
    {
        foreach (ModPreset preset in SelectedPresets.Where(p => !p.IsArmoryPreset)) preset.Group = name;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>Renames a group of rule sets; its rule sets follow.</summary>
    public void RenamePresetGroup(string name, string newName)
    {
        if (OpenMod.PresetGroups.FirstOrDefault(group => group.Name == name) is not PresetGroup renamed || PresetGroupExists(newName)) return;
        renamed.Name = newName;
        foreach (ModPreset preset in OpenMod.Presets.Where(p => p.Group == name)) preset.Group = newName;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>Deletes a group of rule sets; its rule sets are kept, in no group.</summary>
    public void DeletePresetGroup(string name)
    {
        OpenMod.PresetGroups.RemoveAll(group => group.Name == name);
        foreach (ModPreset preset in OpenMod.Presets.Where(p => p.Group == name)) preset.Group = null;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>Folds a group of rule sets away under its heading, or unfolds it; kept in the mod, as a rule group's fold is.</summary>
    public void FoldPresetGroup(string name, bool folded) => FoldPresetGroups(OpenMod.PresetGroups.Where(group => group.Name == name), folded);

    /// <summary>Every group of rule sets folded or unfolded: Alt and a click on one's arrow.</summary>
    public void FoldAllPresetGroups(bool folded) => FoldPresetGroups(OpenMod.PresetGroups, folded);

    private void FoldPresetGroups(IEnumerable<PresetGroup> groups, bool folded)
    {
        if (NarrowsRuleSets)
        {
            foreach (PresetGroup group in groups) FoldFound(RuleSetGroupKey(group.Name), folded);
            Refresh();
            return;
        }
        List<PresetGroup> changed = [.. groups.Where(group => group.IsFolded != folded)];
        if (changed.Count == 0) return;
        foreach (PresetGroup group in changed) group.IsFolded = folded;
        // Tuned for speed: a fold changes no run, so it is saved later and no other tab is told, as a rule group's fold
        Data.SaveLater(OpenMod);
        Refresh();
    }

    /// <summary>The open mod's Armory presets, listed under Armory Changes, in the order they are listed and run.</summary>
    public IReadOnlyList<ModPreset> ArmoryPresetsOfOpenMod => ArmoryPresets.AllOf(OpenMod);

    /// <summary>
    /// The preset whose rules are shown; null when the mod has none, or a part of the Armory with no changes is open
    /// (<see cref="OpenEmptyArmoryPart"/>). Opening a preset closes that part.
    /// </summary>
    public ModPreset? OpenPreset
    {
        get => openPreset;
        private set
        {
            openPreset = value;
            if (value is not null) OpenEmptyArmoryPart = null;
        }
    }

    private ModPreset? openPreset;

    /// <summary>
    /// The part of the Armory open from the Armory Changes list while no change was made in it, so it has no preset
    /// and no rules to show; null otherwise. Its preset opens in its place once a change is made there.
    /// </summary>
    public ArmoryPart? OpenEmptyArmoryPart { get; private set; }

    /// <summary>The selected presets, in the order listed, the Armory's last. The open one is always among them.</summary>
    public IReadOnlyList<ModPreset> SelectedPresets => [.. Presets.Concat(ArmoryPresetsOfOpenMod).Where(selectedPresets.Contains)];

    /// <summary>Whether a preset is selected.</summary>
    public bool IsSelected(ModPreset preset) => selectedPresets.Contains(preset);

    /// <summary>The open preset's rules; an empty list when no preset is open.</summary>
    public JsonArray Rules => OpenPreset?.Rules ?? [];

    /// <summary>The rule shown in the rule window and acted on by single-rule buttons.</summary>
    public int CurrentRule { get; private set; }

    /// <summary>The selected rules' places, in order.</summary>
    public IReadOnlyList<int> SelectedRules => [.. selectedRules.Where(i => i < Rules.Count).Order()];

    /// <summary>The rule list's lines, with folded groups' rules left out.</summary>
    public IReadOnlyList<RuleRow> RuleRows { get; private set; } = [];

    /// <summary>"Presets": the open mod's, the one in bold in the mod list (its name made the heading too long to read).</summary>
    public string PresetsTitle => Texts.Get("Rules.Presets");

    /// <summary>"Rules in WTO (Ammunition.ndf)", "Rules in Units" for a part of the Armory with no changes, or "Rules" with nothing open.</summary>
    public string RulesTitle =>
        ShownPreset is ModPreset open ? Texts.Get("Rules.RulesIn", ("preset", ArmoryPartTexts.NameOf(open)))
        : OpenPreset is not null ? Texts.Get("Rules.Rules")
        : OpenEmptyArmoryPart is ArmoryPart part ? Texts.Get("Rules.RulesIn", ("preset", ArmoryPartTexts.Name(part)))
        : Texts.Get("Rules.Rules");

    /// <summary>What the rule list says when it has no rules.</summary>
    public string NoRulesText =>
        RulesFound() is not null || HasNoMod ? Texts.Get("Rules.Search.NoRules")
        : OpenPreset is not null ? Texts.Get("Rules.NoRules")
        : OpenEmptyArmoryPart is ArmoryPart part ? Texts.Get("Rules.Armory.NoChanges", ("part", ArmoryPartTexts.Name(part)))
        : Texts.Get("Rules.NoRulesNoPreset");

    /// <summary>
    /// A click on a line of the Armory Changes list: the part's preset opens, alone; a part with no changes yet opens
    /// with no rules, saying where its changes are made.
    /// </summary>
    public void OpenArmoryPart(ArmoryPart part)
    {
        if (ArmoryPresets.Of(OpenMod, part) is ModPreset preset)
        {
            ClickPreset(preset, control: false, shift: false);
            return;
        }
        Picked();
        OpenPreset = null;
        OpenEmptyArmoryPart = part;
        selectedPresets.Clear();
        CurrentRule = 0;
        Refresh();
    }

    /// <summary>What the preset list says when the mod has no presets.</summary>
    public static string NoPresetsText => Texts.Get("Rules.NoPresetsInThis");

    /// <summary>Gives a notification of what the last action did.</summary>
    public void Say(string message, NoticeKind kind = NoticeKind.Done)
    {
        // a move's paste says nothing of its own: the move says it all in one message
        if (sayingHeld) { held = (message, kind); return; }
        Notices.Say(message, kind);
    }

    /// <summary>Whether messages are held back (a move's paste), and the last one held.</summary>
    private bool sayingHeld;
    private (string Message, NoticeKind Kind)? held;

    /// <summary>Pastes without a message; the one it would have given, if any, is returned.</summary>
    private (bool PresetsAdded, (string Message, NoticeKind Kind)? Said) PasteQuietly(string text)
    {
        (sayingHeld, held) = (true, null);
        try { return (PasteText(text), held); }
        finally { (sayingHeld, held) = (false, null); }
    }

    // ---- mods ----

    /// <summary>The Mod box: opens another mod, with its first preset.</summary>
    public void OpenModNamed(string name)
    {
        if (Data.Mods.FirstOrDefault(m => m.Name == name) is not Mod mod) return;
        // a mod the search left out (an import, a rule gone to from another tab): everything shows again
        if (!Shows(mod)) EndSearch();
        if (ReferenceEquals(mod, OpenMod)) { Picked(); return; }
        isPicked = true;
        Data.Open(mod);
        OpenPreset = null;
        selectedPresets.Clear();
        Refresh();
    }

    /// <summary>Whether a mod other than <paramref name="renamed"/> has this name already, in any case ("test 10" beside "Test 10").</summary>
    public static bool ModExists(string name, Mod? renamed = null) =>
        Data.Mods.Any(m => !ReferenceEquals(m, renamed) && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>"New": a new empty mod for a game, opened.</summary>
    public void NewMod(string name, EasyNdf.Data.Game.GameTitle game)
    {
        // an empty mod is nothing a search finds
        EndSearch();
        var mod = new Mod { Name = name, Game = game, ArmoryFirst = true };
        Data.Add(mod);
        Data.Open(mod);
        // a mod made to work in starts on; a copy or an import keeps its original's switch
        EasyNdf.App.Mods.ModStack.SetOn(mod, on: true);
        // a mod made to work in is the one the Armory changes, for its game
        EasyNdf.App.Mods.ModStack.ForgetArmoryChoice(game);
        OpenPreset = null;
        Refresh();
    }

    /// <summary>
    /// A mod's right-click menu, Game: the mod is for another game from now on, so it runs only on that game's files.
    /// What was found of the conflicts was for the mods as they ran, so it is forgotten. Undo takes it back.
    /// </summary>
    public void SetModGame(Mod mod, EasyNdf.Data.Game.GameTitle game)
    {
        if (mod.Game == game) return;
        mod.Game = game;
        EasyNdf.App.Mods.ModConflictList.Forget();
        Data.Save(mod);
        Refresh();
        Say(Texts.Get("Rules.Mod.GameChanged", ("mod", mod.Name), ("game", game.Name)));
    }

    /// <summary>
    /// A mod's Properties' "Armory changes run before rule sets": what its export, Preview, Details and the Armory run
    /// in which order (<see cref="Mod.ArmoryFirst"/>).
    /// </summary>
    public void SetArmoryFirst(Mod mod, bool on)
    {
        if (mod.ArmoryFirst == on) return;
        mod.ArmoryFirst = on;
        EasyNdf.App.Mods.ModConflictList.Forget();
        Data.Save(mod);
        Refresh();
        Say(Texts.Get(on ? "Rules.Mod.ArmoryFirstOn" : "Rules.Mod.ArmoryFirstOff", ("mod", mod.Name)));
    }

    /// <summary>"Rename": the open mod gets a new name; its file follows, and so do its place and switch on the Mods tab.</summary>
    public void RenameMod(string name)
    {
        Mod mod = OpenMod;
        EasyNdf.App.Mods.ModStack.Renamed(mod.Name, name);
        mod.Name = name;
        Data.Save(mod);
        Data.Open(mod);
        Refresh();
    }

    /// <summary>"Make copy": a copy of the open mod with all its presets and Armory changes, "Name (Copy)", opened.</summary>
    public void CopyMod()
    {
        Mod from = OpenMod;
        Mod copy = from.DeepCopy();
        copy.Name = Data.ModStore.FreeName(Texts.Get("Rules.Mod.CopyName", ("mod", from.Name)));
        Data.Add(copy);
        // the copy shows, found or not
        KeepShown([copy]);
        // a copy is switched on or off as its original is; two mods that change the same value are marked ⚠
        EasyNdf.App.Mods.ModStack.SetOn(copy, EasyNdf.App.Mods.ModStack.IsOn(from));
        Data.Open(copy);
        OpenPreset = null;
        Refresh();
        Say(Texts.Get("Rules.Mod.Copied", ("from", from.Name), ("copy", copy.Name), ("presets", WhatModHolds(copy))));
    }

    /// <summary>"Delete": the open mod goes, with its presets; the first mod left opens.</summary>
    /// <returns>
    /// Null when it is gone. Else why Windows won't delete its file: a program has it open (<see cref="JsonFiles.IsHeld"/>), or
    /// EasyNDF may not. Anything else that goes wrong is thrown.
    /// </returns>
    public Exception? DeleteMod()
    {
        // let go of only once it is gone: one whose file another program holds stays where it is, on or off as it was
        string name = OpenMod.Name;
        try { Data.ModStore.Delete(OpenMod); }
        catch (Exception problem) when (problem is UnauthorizedAccessException || JsonFiles.IsHeld(problem)) { return problem; }
        EasyNdf.App.Mods.ModStack.Deleted(name);
        if (Data.Mods.Count == 0) Data.Add(new Mod { Name = Data.ModStore.FreeName(ModStore.BlankModName), ArmoryFirst = true }); // there is always a mod to work in
        Data.Open(ModStack.Ordered.FirstOrDefault(mod => NarrowsMods && Found!.In(mod) is not null) ?? Data.Mods[0]);
        OpenPreset = null;
        Refresh();
        return null;
    }

    // ---- presets ----

    /// <summary>The rule sets that show, in the order they are on screen: those in no group, then each group's, unless it is folded.</summary>
    private List<ModPreset> PresetsOnScreen()
    {
        IReadOnlyList<ModPreset> shown = ShownPresets;
        HashSet<string> groups = [.. PresetGroups.Select(group => group.Name)];
        List<ModPreset> listed = [.. shown.Where(preset => preset.Group is null || !groups.Contains(preset.Group))];
        foreach (PresetGroup group in PresetGroups.Where(group => !(NarrowsRuleSets ? IsFoldedFound(RuleSetGroupKey(group.Name)) : group.IsFolded)))
            listed.AddRange(shown.Where(preset => preset.Group == group.Name));
        return listed;
    }

    /// <summary>
    /// A click on a preset: opens it. With Ctrl, adds it to the selection or takes it out; with Shift, selects from the
    /// one clicked last to this one.
    /// </summary>
    public void ClickPreset(ModPreset preset, bool control, bool shift)
    {
        // one the search left out, gone to from elsewhere; a part of the Armory with nothing found opens as it is
        if (!preset.IsArmoryPreset && !Shows(preset)) EndSearch();
        Picked();
        IReadOnlyList<ModPreset> listed = ShownPresets, onScreen = shift ? PresetsOnScreen() : [];
        ModPreset? was = OpenPreset;
        if (shift && presetAnchor is not null && onScreen.Contains(presetAnchor) && onScreen.Contains(preset))
        {
            int from = IndexIn(onScreen, presetAnchor), to = IndexIn(onScreen, preset);
            selectedPresets.Clear();
            for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) selectedPresets.Add(onScreen[i]);
            OpenPreset = preset;
        }
        else if (control)
        {
            if (selectedPresets.Contains(preset) && selectedPresets.Count > 1)
            {
                selectedPresets.Remove(preset);
                if (ReferenceEquals(OpenPreset, preset)) OpenPreset = listed.FirstOrDefault(selectedPresets.Contains) ?? preset;
            }
            else
            {
                selectedPresets.Add(preset);
                OpenPreset = preset;
            }
            presetAnchor = preset;
        }
        else
        {
            selectedPresets.Clear();
            selectedPresets.Add(preset);
            presetAnchor = preset;
            OpenPreset = preset;
        }
        if (!ReferenceEquals(OpenPreset, was)) CurrentRule = 0;
        Refresh();
    }

    /// <summary>Whether the open mod has a preset of this name already.</summary>
    public bool PresetExists(string name) => OpenMod.Presets.Any(p => p.Name == name);

    /// <summary>"New": a new empty preset in the open mod, opened.</summary>
    public void NewPreset(string name)
    {
        var preset = new ModPreset { Name = name };
        OpenMod.Presets.Add(preset);
        KeepShown([preset]);
        ShowPresets([preset]);
        Data.Save(OpenMod);
    }

    /// <summary>"Rename": the open preset gets a new name. File rows keep pointing at it.</summary>
    public void RenamePreset(string name)
    {
        if (OpenPreset is null) return;
        OpenPreset.Name = name;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>
    /// The Applies To window's Done: the files a rule set applies to, or null for the files its name holds. Saved in
    /// the mod, so Undo covers it, and the Files tab follows.
    /// </summary>
    public void SetAppliesTo(ModPreset ruleSet, List<string>? files)
    {
        ruleSet.AppliesTo = files;
        Data.Save(OpenMod);
        Refresh();
    }

    /// <summary>"Duplicate": a copy of each selected preset, "Name copy", selected.</summary>
    public void DuplicatePresets()
    {
        var made = new List<ModPreset>();
        foreach (ModPreset preset in SelectedPresets)
        {
            var copy = new ModPreset { Name = OpenMod.FreePresetName(Texts.Get("Rules.Preset.CopyName", ("name", preset.Name))), Rules = (JsonArray)preset.Rules.DeepClone(), AppliesTo = preset.AppliesTo is null ? null : [.. preset.AppliesTo], Group = preset.Group };
            ReseedClones(copy.Rules);
            OpenMod.Presets.Add(copy);
            made.Add(copy);
        }
        if (made.Count == 0) return;
        KeepShown(made);
        ShowPresets(made);
        Data.Save(OpenMod);
    }

    /// <summary>
    /// "Delete": the selected presets go. Files that used them have no preset after. An Armory preset's
    /// changes are taken back first (see <see cref="Pages.RulesPage"/>), so it is never deleted with changes left.
    /// </summary>
    public void DeletePresets() => DeletePresets(SelectedPresets);

    /// <summary>
    /// Deletes these presets, those still in the mod. The page passes the ones picked before it asked: taking back the
    /// Armory's changes can remove an Armory preset meanwhile, and the selection then moves to another preset.
    /// </summary>
    public void DeletePresets(IReadOnlyList<ModPreset> picked)
    {
        List<ModPreset> gone = [.. picked.Where(OpenMod.Presets.Contains)];
        // an Armory preset goes when the Armory's changes do, so nothing they make is left without its rules
        if (gone.Any(preset => preset.IsArmoryPreset && preset.Rules.Any(ArmoryPresets.IsLocked)))
        {
            Say(Texts.Get("Rules.Locked.PresetRefused"), NoticeKind.Caution);
            return;
        }
        foreach (ModPreset preset in gone) OpenMod.Presets.Remove(preset);
        selectedPresets.Clear();
        OpenPreset = null;
        CurrentRule = 0;
        // an Armory preset already removed with the Armory's changes still counts as deleted
        if (gone.Count > 0) Data.Save(OpenMod);
        Refresh();
        Say(Texts.Get("Rules.Deleted", ("what", Count(picked.Count))));
    }

    /// <summary>Selects and opens presets just made.</summary>
    private void ShowPresets(IReadOnlyList<ModPreset> made)
    {
        selectedPresets.Clear();
        foreach (ModPreset preset in made) selectedPresets.Add(preset);
        OpenPreset = made[0];
        presetAnchor = OpenPreset;
        CurrentRule = 0;
        Refresh();
    }

    /// <summary>"3 presets", "1 preset".</summary>
    public static string Count(int presets) => Texts.CountWide("Rules.PresetCount", presets);

    /// <summary>
    /// What a mod holds, as Export, Copy and Duplicate say it: the rule sets its Rule Sets list shows, and its Armory changes,
    /// named as Delete names them (the Armory's own sets are not counted as rule sets).
    /// </summary>
    public static string WhatModHolds(Mod mod)
    {
        int presets = mod.Presets.Count(preset => !preset.IsArmoryPreset);
        bool armory = mod.Presets.Any(preset => preset.IsArmoryPreset);
        return armory && presets > 0 ? Texts.Get("Rules.Mod.HoldsWithArmory", ("presets", Count(presets)))
            : armory ? Texts.Get("Rules.Mod.HoldsArmory") : Count(presets);
    }

    /// <summary>"1 rule", "3 rules".</summary>
    public static string CountRules(int rules) => Texts.CountWide("Rules.RuleCount", rules);

    // ---- pasting ----

    /// <summary>
    /// "Paste" (the HTML app's <c>pasteText</c>): presets on the clipboard, or a whole mod file's text, become presets of
    /// the open mod; rules go in after the selected rule; conditions and actions go into the open rule. Returns whether
    /// presets were added, so the Files tab can give them to files.
    /// </summary>
    public bool PasteText(string text)
    {
        string nothing = Texts.Get("Rules.Paste.Nothing");
        JsonNode? parsed;
        try { parsed = JsonFiles.Parse(text); }
        catch (System.Text.Json.JsonException) { Say(nothing, NoticeKind.Caution); return false; }
        List<JsonNode?> items = parsed is JsonArray list ? [.. list] : [parsed];
        // a mod file's text: its presets
        items = [.. items.SelectMany(x => x?["Presets"] is JsonArray presets ? [.. presets] : new List<JsonNode?> { x })];

        List<JsonObject> presetItems = [.. items.OfType<JsonObject>().Where(x => x["Rules"] is JsonArray)];
        // the open rule stays the open one until Done or Cancel: put in beside it, a rule became the open one, and Cancel wrote the other over it
        if (IsEditingRule && (presetItems.Count > 0 || items.OfType<JsonObject>().Any(x => KindOf(x) == "Rule")))
        {
            Say(Texts.Get("Main.RuleOpen"), NoticeKind.Caution);
            return false;
        }
        if (presetItems.Count > 0)
        {
            PastePresets(presetItems);
            items = [.. items.Where(x => x is not JsonObject one || !presetItems.Contains(one))];
            if (items.Count == 0) return true;
        }
        List<JsonObject> ruleItems = [.. items.OfType<JsonObject>().Where(x => KindOf(x) == "Rule")];
        List<JsonObject> conditionItems = [.. items.OfType<JsonObject>().Where(x => KindOf(x) == "Condition")];
        List<JsonObject> actionItems = [.. items.OfType<JsonObject>().Where(x => KindOf(x) == "Action")];
        if (ruleItems.Count == 0 && conditionItems.Count == 0 && actionItems.Count == 0)
        {
            if (presetItems.Count == 0) Say(nothing, NoticeKind.Caution);
            return presetItems.Count > 0;
        }

        bool madePreset = ruleItems.Count > 0 && NeedsPresetForNewRules;
        string madeNote = madePreset ? MadePresetNoteForOpen() : "";
        if (madePreset) MakePresetForRules();
        if (OpenPreset is null) { Say(Texts.Get("Rules.Paste.SelectRule"), NoticeKind.Caution); return presetItems.Count > 0; }
        var done = new List<string>();
        if (ruleItems.Count > 0)
        {
            int count = PasteRules(ruleItems);
            done.Add(CountRules(count));
        }
        if (conditionItems.Count > 0 || actionItems.Count > 0)
        {
            List<string>? rows = PasteRows(conditionItems, actionItems);
            if (rows is null)
            {
                if (ruleItems.Count > 0) SaveRules();
                return presetItems.Count > 0;
            }
            done.AddRange(rows);
        }
        SaveRules();
        Say(Texts.Get("Rules.Paste.Done", ("what", string.Join(" " + Texts.Get("Rules.Paste.And") + " ", done))) + (madePreset ? " " + madeNote : ""));
        return presetItems.Count > 0;
    }

    /// <summary>What "New rule" and Paste say when they had to make a preset to hold the rules.</summary>
    private string MadePresetNote => Texts.Get("Rules.Paste.MadePreset", ("preset", OpenMod.FreePresetName(Texts.Get("Rules.NewPresetName"))));

    /// <summary>Makes the preset "New preset" in the open mod, opened, to hold rules made with no preset open.</summary>
    private void MakePresetForRules()
    {
        var preset = new ModPreset { Name = OpenMod.FreePresetName(Texts.Get("Rules.NewPresetName")) };
        OpenMod.Presets.Add(preset);
        KeepShown([preset]);
        ShowPresets([preset]);
    }

    /// <summary>What a pasted item is: "Rule", "Condition", "Action", or "" (the HTML app's kind test).</summary>
    private static string KindOf(JsonObject item) =>
        (string?)item["DataTypeToString"] is { Length: > 0 } type ? type
        : item["Conditions"] is not null || item["Actions"] is not null ? "Rule"
        : item["Operand"] is not null ? "Condition"
        : item["Target"] is not null ? "Action" : "";

    /// <summary>Presets go into the open mod, selected. A name the mod has already gets a number.</summary>
    private void PastePresets(IReadOnlyList<JsonObject> pasted)
    {
        var made = new List<ModPreset>();
        foreach (JsonObject item in pasted)
        {
            string name = ((string?)item["PresetName"] ?? "").Trim();
            var preset = new ModPreset { Name = OpenMod.FreePresetName(name == "" ? Texts.Get("Rules.PresetName") : name), Rules = ModFiles.LoadRules(item["Rules"]),
                AppliesTo = ModFiles.AppliesToOf(item) };
            OpenMod.Presets.Add(preset);
            made.Add(preset);
        }
        KeepShown(made);
        ShowPresets(made);
        Data.Save(OpenMod);
        Say(Texts.Get("Rules.Paste.PresetsDone", ("presets", Count(made.Count)), ("mod", OpenMod.Name)));
    }

    /// <summary>Rules go in after the last selected rule, and become the selection. Returns how many.</summary>
    private int PasteRules(IReadOnlyList<JsonObject> pasted)
    {
        JsonArray added = ModFiles.LoadRules(new JsonArray([.. pasted.Select(r => r.DeepClone())]));
        IReadOnlyList<int> picked = SelectedRules;
        // with nothing selected, as when a search finds no rule here, at the end
        int at = picked.Count > 0 ? picked[^1] + 1 : Math.Min(CurrentRule + 1, Rules.Count);
        var rules = added.Select(r => r!.DeepClone()).ToList();
        for (int i = 0; i < rules.Count; i++)
        {
            ReseedClone((JsonObject)rules[i]);
            Rules.Insert(at + i, rules[i]);
        }
        KeepShown(rules);
        selectedRules.Clear();
        for (int i = 0; i < rules.Count; i++) selectedRules.Add(at + i);
        CurrentRule = at + rules.Count - 1;
        ruleAnchor = CurrentRule;
        Reveal(CurrentRule);
        return rules.Count;
    }

    // ---- rules ----

    /// <summary>
    /// A click on a rule's name: selects it. With Ctrl, adds it to the selection or takes it out; with Shift, selects from
    /// the rule clicked last to this one, leaving out rules hidden in folded groups.
    /// </summary>
    public void ClickRule(int index, bool control, bool shift)
    {
        Picked();
        if (shift && ruleAnchor >= 0 && ruleAnchor < Rules.Count)
        {
            selectedRules.Clear();
            bool[] hidden = HiddenRules();
            for (int i = Math.Min(ruleAnchor, index); i <= Math.Max(ruleAnchor, index); i++)
                if (!hidden[i]) selectedRules.Add(i);
            CurrentRule = index;
        }
        else if (control)
        {
            if (selectedRules.Contains(index) && selectedRules.Count > 1)
            {
                selectedRules.Remove(index);
                if (CurrentRule == index) CurrentRule = selectedRules.First();
            }
            else
            {
                selectedRules.Add(index);
                CurrentRule = index;
            }
            ruleAnchor = index;
        }
        else SelectOnly(index);
        Refresh();
    }

    /// <summary>Selects one rule alone.</summary>
    /// <summary>Picks a rule of the open rule set from elsewhere in the app, with its group unfolded so it shows.</summary>
    public void GoToRule(int index)
    {
        // a rule the search left out: everything shows again
        if (index < Rules.Count && RulesFound() is { } found && Rules[index] is JsonNode rule && !found.ContainsKey(rule)) EndSearch();
        Reveal(index);
        SelectOnly(index);
        Refresh();
    }

    public void SelectOnly(int index)
    {
        Picked();
        CurrentRule = index;
        selectedRules.Clear();
        selectedRules.Add(index);
        ruleAnchor = index;
    }

    /// <summary>
    /// Whether a rule is locked: one the Armory made in an Armory preset (<see cref="ArmoryPresets"/>). It is
    /// changed in the Armory, or made editable, not changed here.
    /// </summary>
    public bool IsLocked(int index) =>
        OpenPreset?.IsArmoryPreset == true && index >= 0 && index < Rules.Count && ArmoryPresets.IsLocked(Rules[index]);

    /// <summary>Whether the rule open in the rule window is locked: the window then only shows it.</summary>
    public bool IsOpenRuleLocked => !IsConfiguringSeveral && IsLocked(CurrentRule);

    /// <summary>
    /// Refuses a change to locked rules, saying where they are changed instead.
    /// </summary>
    /// <returns>True when refused, so the caller stops.</returns>
    public bool RefusedForLocked(IEnumerable<int> places)
    {
        if (!places.Any(IsLocked)) return false;
        Say(Texts.Get("Rules.Locked.Refused"), NoticeKind.Caution);
        return true;
    }

    /// <summary>
    /// Refuses switching locked rules on or off, saying where they are changed instead: a locked Text or File rule
    /// can be switched, to leave its texts or files out of the export (the Armory keeps it switched off).
    /// </summary>
    /// <returns>True when refused, so the caller stops.</returns>
    private bool RefusedSwitchForLocked(IEnumerable<int> places) =>
        RefusedForLocked(places.Where(place => !FileAndTextRules.IsTextOrFileRule(Rules[place])));

    /// <summary>A rule's switch.</summary>
    public void SetRuleOn(int index, bool on)
    {
        if (RefusedSwitchForLocked([index])) { Refresh(); return; }
        Rules[index]!["Enabled"] = on;
        SaveRules();
    }

    /// <summary>A Group's fold button: hides its rules, or shows them.</summary>
    public void ToggleFold(int index)
    {
        JsonNode rule = Rules[index]!;
        if (RulesFound() is not null)
        {
            FoldFound(rule, !IsFoldedFound(rule));
            Refresh();
            return;
        }
        rule["Collapsed"] = rule["Collapsed"]?.GetValue<bool>() != true;
        FoldsChanged();
    }

    /// <summary>
    /// A fold changed: the list shows it at once, and the mod keeps it from its next save, or as the app closes.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: folding only changes what the list shows, so it is not saved, told to the other tabs or made an
    /// Undo step there and then. Saving a large mod on each fold held the window for up to a second. Keep it that way
    /// when tidying.
    /// </remarks>
    private void FoldsChanged()
    {
        Data.SaveLater(OpenMod);
        Refresh();
    }

    /// <summary>Whether the open preset has a Group rule, so "Expand all" and "Collapse all" have something to do.</summary>
    public bool HasGroups => Rules.Any(rule => (string?)rule?["Kind"] == "Group");

    /// <summary>"Expand all" and "Collapse all": shows or hides the rules of every Group.</summary>
    public void FoldAllGroups(bool collapsed)
    {
        if (RulesFound() is not null)
        {
            foreach (JsonNode? rule in Rules) if (IsHeading(rule)) FoldFound(rule!, collapsed);
            Refresh();
            return;
        }
        bool changed = false;
        foreach (JsonNode? rule in Rules)
        {
            if ((string?)rule?["Kind"] != "Group" || (rule["Collapsed"]?.GetValue<bool>() == true) == collapsed) continue;
            rule["Collapsed"] = collapsed;
            changed = true;
        }
        if (changed) FoldsChanged();
    }

    /// <summary>
    /// Ctrl+Up and Ctrl+Down (the HTML app's <c>opMove</c>): every selected rule moves one place up or down. A rule that
    /// would pass the top or bottom, or run into another selected rule held there, stays where it is. At a group's box
    /// edge, a rule crosses the edge first (<see cref="CrossGroupEdge"/>): one press takes it out or puts it in.
    /// </summary>
    public void MoveSelectedRules(int direction)
    {
        IReadOnlyList<int> picked = SelectedRules;
        if (picked.Count == 0) return;
        // a rule cannot be moved past one the Armory made, nor can one of those move
        if (RefusedForLocked(picked.Concat(picked.Select(place => place + direction)))) return;
        var placed = new HashSet<int>();
        var movedTo = new Dictionary<int, int>();
        foreach (int place in direction < 0 ? picked : picked.Reverse())
        {
            int other = place + direction;
            // a selected rule next to it at the edge holds it, as at the top or bottom
            if (!placed.Contains(other) && CrossGroupEdge(place, direction, GroupHeadOf(Rules)) is int crossed and >= 0)
            {
                placed.Add(crossed);
                movedTo[place] = crossed;
                continue;
            }
            if (other < 0 || other >= Rules.Count || placed.Contains(other))
            {
                placed.Add(place);
                movedTo[place] = place;
                continue;
            }
            Swap(place, other);
            placed.Add(other);
            movedTo[place] = other;
        }
        CurrentRule = movedTo.GetValueOrDefault(CurrentRule, CurrentRule);
        selectedRules.Clear();
        selectedRules.UnionWith(placed);
        ruleAnchor = CurrentRule;
        if (CurrentRule < Rules.Count) Reveal(CurrentRule);
        SaveRules();
    }

    /// <summary>
    /// Ctrl+Up and Ctrl+Down, or a heading's arrows, when group headings are selected: each of those groups' boxes moves
    /// past the part of the list above or below it (another box, or a rule in no group), with all its rules, so no rule
    /// changes group. A rule in no group passed stays in none. Other selected rules stay selected where they go.
    /// </summary>
    public void MoveSelectedGroups(int direction)
    {
        if (OpenPreset?.IsArmoryPreset == true && RefusedForLocked(Enumerable.Range(0, Rules.Count))) return;
        List<(int Start, int End)> parts = ListParts();
        var picked = new HashSet<int>(SelectedRules);
        List<JsonNode?> selected = [.. picked.Select(place => Rules[place])];
        JsonNode? current = CurrentRule < Rules.Count ? Rules[CurrentRule] : null;
        // the parts as lists of rules, moved as wholes; boxes picked by their heading
        List<List<JsonNode?>> blocks = [.. parts.Select(part => Enumerable.Range(part.Start, part.End - part.Start + 1).Select(place => Rules[place]).ToList())];
        HashSet<List<JsonNode?>> movers = [.. blocks.Where((block, i) => IsHeading(block[0]) && picked.Contains(parts[i].Start))];
        var held = new HashSet<List<JsonNode?>>();
        foreach (List<JsonNode?> block in direction < 0 ? blocks.ToList() : Enumerable.Reverse(blocks).ToList())
        {
            if (!movers.Contains(block)) continue;
            int at = blocks.IndexOf(block), to = at + direction;
            if (to < 0 || to >= blocks.Count || held.Contains(blocks[to]))
            {
                held.Add(block);
                continue;
            }
            // a rule in no group passed by a box stays in none: it is marked so, wherever it lands
            foreach (JsonNode? rule in blocks[to]) if (!IsHeading(blocks[to][0]) && rule is JsonObject passed) passed[OutOfGroupKey] = true;
            (blocks[at], blocks[to]) = (blocks[to], blocks[at]);
        }
        List<JsonNode?> order = [.. blocks.SelectMany(block => block)];
        for (int place = 0; place < order.Count; place++) Rules[place] = null;
        for (int place = 0; place < order.Count; place++) Rules[place] = order[place];
        selectedRules.Clear();
        foreach (JsonNode? rule in selected) selectedRules.Add(Rules.IndexOf(rule));
        CurrentRule = current is null ? CurrentRule : Rules.IndexOf(current);
        ruleAnchor = CurrentRule;
        if (CurrentRule < Rules.Count) Reveal(CurrentRule);
        SaveRules();
    }

    /// <summary>Swaps two rules.</summary>
    private void Swap(int first, int second)
    {
        JsonNode? one = Rules[first], other = Rules[second];
        Rules[first] = null; Rules[second] = null; // a node can only be in one place of a list at a time
        Rules[first] = other;
        Rules[second] = one;
    }

    /// <summary>"Duplicate" in the menu (the HTML app's <c>opDup</c>): copies of the selected rules after the last of them, selected.</summary>
    public void DuplicateSelectedRules()
    {
        IReadOnlyList<int> picked = SelectedRules;
        if (picked.Count == 0 || RefusedForLocked(picked)) return;
        int at = picked[^1] + 1;
        List<JsonObject> copies = [.. picked.Select(place => (JsonObject)Rules[place]!.DeepClone())];
        for (int i = 0; i < copies.Count; i++)
        {
            ReseedClone(copies[i]);
            Rules.Insert(at + i, copies[i]);
        }
        KeepShown(copies);
        selectedRules.Clear();
        for (int i = 0; i < copies.Count; i++) selectedRules.Add(at + i);
        CurrentRule = at;
        ruleAnchor = at;
        Reveal(at);
        SaveRules();
    }

    /// <summary>Ctrl+A in the rule list: every rule, except those hidden in folded groups; during a search the rules found.</summary>
    public void SelectAllRules()
    {
        selectedRules.Clear();
        bool[] hidden = HiddenRules();
        for (int i = 0; i < Rules.Count; i++) if (!hidden[i]) selectedRules.Add(i);
        if (!selectedRules.Contains(CurrentRule)) CurrentRule = selectedRules.Count > 0 ? selectedRules.Min() : 0;
        Refresh();
    }

    /// <summary>"Enable" or "Disable" in the menu: every selected rule.</summary>
    public void SetSelectedRulesOn(bool on)
    {
        if (RefusedSwitchForLocked(SelectedRules)) return;
        foreach (int place in SelectedRules) Rules[place]!["Enabled"] = on;
        SaveRules();
    }

    /// <summary>Whether a group heading is among the selected rules: then whole groups move.</summary>
    public bool SelectionHasGroupHeading => SelectedRules.Any(IsGroupHeading);

    /// <summary>
    /// Whether deleting the selected rules would delete a group heading but not the rules under it, which then join the
    /// group above, or none.
    /// </summary>
    public bool DeletingLeavesGroupRulesBehind
    {
        get
        {
            IReadOnlyList<int> picked = SelectedRules;
            return picked.Any(place => IsGroupHeading(place) && place + 1 < Rules.Count && !IsGroupHeading(place + 1) && !picked.Contains(place + 1));
        }
    }

    /// <summary>Ctrl+A in the preset list: every preset of the mod, except those hidden in folded groups, as among the rules.</summary>
    public void SelectAllPresets()
    {
        selectedPresets.UnionWith(PresetsOnScreen());
        Refresh();
    }

    /// <summary>Deletes rules, by their places.</summary>
    public void DeleteRules(IReadOnlyList<int> places)
    {
        if (places.Count == 0 || RefusedForLocked(places)) return;
        string label = places.Count == 1 ? Texts.Get("Rules.Rule.Named", ("rule", RuleName(places[0]))) : CountRules(places.Count);
        int first = places.Min();
        foreach (int place in places.OrderDescending()) Rules.RemoveAt(place);
        SelectOnly(Math.Max(0, Math.Min(first, Rules.Count - 1)));
        if (Rules.Count == 0) selectedRules.Clear();
        SaveRules();
        Say(Texts.Get("Rules.Deleted", ("what", label)));
    }

    /// <summary>
    /// "New rule": a new rule of a type after the selected one, selected. With no preset of the user's own open, one is
    /// made to hold it (see <see cref="NeedsPresetForNewRules"/>).
    /// </summary>
    public void NewRule(string kind)
    {
        JsonObject rule = RuleLoading.NewRule(kind);
        // the name in the language shown: "New rule", "Neue Regel"
        rule["Name"] = Texts.Get((string?)rule["Kind"] switch
        {
            "Add" => "Rules.NewRule.Name.Add", "Clone" => "Rules.NewRule.Name.Clone", "Remove" => "Rules.NewRule.Name.Remove",
            "Replace" => "Rules.NewRule.Name.Replace", "Scale" => "Rules.NewRule.Name.Scale", "Formula" => "Rules.NewRule.Name.Formula",
            "Table" => "Rules.NewRule.Name.Table", "Lookup" => "Rules.NewRule.Name.Lookup", "Text" => "Rules.NewRule.Name.Text",
            "File" => "Rules.NewRule.Name.File", "Check" => "Rules.NewRule.Name.Check", "Group" => "Rules.NewRule.Name.Group",
            "Variable" => "Rules.NewRule.Name.Variable", _ => "Rules.NewRule.Name.Edit",
        });
        AddRule(rule);
    }

    /// <summary>A rule made elsewhere (such as the Units tab's "New Rule for This Unit"), added as <see cref="NewRule"/> adds one.</summary>
    /// <param name="forFile">The file the rule is for (a unit's, from the Armory): a rule set made to hold it applies to that file.</param>
    public void AddRule(JsonObject rule, string? forFile = null)
    {
        bool madePreset = NeedsPresetForNewRules;
        string madeNote = madePreset ? MadePresetNoteForOpen(forFile) : "";
        ModPreset? openBefore = OpenPreset;
        ArmoryPart? partBefore = OpenEmptyArmoryPart;
        int currentBefore = CurrentRule;
        if (madePreset) MakePresetForRules();
        if (madePreset && forFile is not null) OpenPreset!.AppliesTo = [forFile];
        int at = Rules.Count == 0 ? 0 : Math.Min(CurrentRule + 1, Rules.Count);
        Rules.Insert(at, rule);
        KeepShown([rule]);
        SelectOnly(at);
        Reveal(at);
        SaveRules();
        if (madePreset) Say(madeNote);
        added = new AddedRule(rule, madePreset ? OpenPreset : null, openBefore, partBefore, currentBefore, madeNote);
    }

    /// <summary>
    /// A rule just added, until the rule window opens on it: Cancel there takes it away again, with the rule set made to
    /// hold it, as if it had never been added.
    /// </summary>
    /// <param name="Rule">The rule added.</param>
    /// <param name="MadePreset">The rule set made for it; null when it went into one already there.</param>
    /// <param name="OpenBefore">The rule set open before.</param>
    /// <param name="PartBefore">The Armory part open before, with no rules of its own yet; null for none.</param>
    /// <param name="CurrentBefore">The rule selected before.</param>
    /// <param name="MadeNote">What was said of the rule set made; empty for none.</param>
    private sealed record AddedRule(JsonObject Rule, ModPreset? MadePreset, ModPreset? OpenBefore, ArmoryPart? PartBefore, int CurrentBefore, string MadeNote);

    /// <summary>The rule just added (see <see cref="AddedRule"/>); null once the window opened on another, or on none.</summary>
    private AddedRule? added;

    /// <summary>The rule the rule window is open on, when it was added just before; Cancel takes it away again.</summary>
    private AddedRule? addedBeforeEditing;

    /// <summary>
    /// Whether rules added now need a preset made for them: none is open, or an Armory preset is. An Armory preset runs
    /// only the rules the Armory made, each of which names the file it is for, so a rule added there would never run.
    /// </summary>
    private bool NeedsPresetForNewRules => OpenPreset is null || OpenPreset.IsArmoryPreset;

    /// <summary>What to say when a preset was made for new rules: why, when an Armory preset was open, then what to do with it.</summary>
    private string MadePresetNoteForOpen(string? forFile = null)
    {
        string made = forFile is null ? MadePresetNote : Texts.Get("Rules.Paste.MadePresetFor", ("preset", OpenMod.FreePresetName(Texts.Get("Rules.NewPresetName"))), ("file", forFile));
        return OpenPreset?.IsArmoryPreset == true || OpenEmptyArmoryPart is not null ? Texts.Get("Rules.Armory.OwnRulesElsewhere") + " " + made : made;
    }

    /// <summary>A rule's name, or "(unnamed)".</summary>
    public string RuleName(int index) => (string?)Rules[index]?["Name"] is { Length: > 0 } name ? name : Texts.Get("Rules.Rule.Unnamed");

    /// <summary>Whether a rule is a Group's heading.</summary>
    public bool IsGroupHeading(int index) => (string?)Rules[index]?["Kind"] == "Group";

    /// <summary>Some rules' places, with every rule in a selected heading's box among them (not those below the box).</summary>
    public List<int> WithRulesUnderGroups(IReadOnlyList<int> places)
    {
        int[] head = GroupHeadOf(Rules);
        var all = new SortedSet<int>();
        foreach (int place in places)
        {
            all.Add(place);
            if (!IsGroupHeading(place)) continue;
            for (int under = place + 1; under < Rules.Count && head[under] == place; under++) all.Add(under);
        }
        return [.. all];
    }

    /// <summary>A rule hidden inside a folded group's box (the HTML app's <c>ruleHidden</c>); a rule below the box shows.</summary>
    public bool IsHidden(int index)
    {
        if (index >= Rules.Count || IsGroupHeading(index)) return false;
        int heading = GroupHeadOf(Rules)[index];
        return heading >= 0 && Rules[heading]!["Collapsed"]?.GetValue<bool>() == true;
    }

    /// <summary>
    /// Which rules are hidden, in a folded group's box or left out by the search, all worked out at once. Tuned for speed: asking
    /// <see cref="IsHidden"/> rule by rule works the groups out again for each, slow with a division's thousands of rules.
    /// </summary>
    private bool[] HiddenRules()
    {
        int[] head = GroupHeadOf(Rules);
        var hidden = new bool[Rules.Count];
        if (RulesFound() is { } found)
        {
            HashSet<int> shown = [.. RuleRows.Select(row => row.Index)];
            // a heading shown for the rules found under it is not one of them: switched off or deleted, it took along its rules that do not show
            for (int i = 0; i < Rules.Count; i++) hidden[i] = !shown.Contains(i) || !found.ContainsKey(Rules[i]!);
            return hidden;
        }
        for (int i = 0; i < Rules.Count; i++) hidden[i] = head[i] >= 0 && Rules[head[i]]!["Collapsed"]?.GetValue<bool>() == true;
        return hidden;
    }

    /// <summary>Unfolds the group whose box holds a rule, so a rule just added or moved stays in view.</summary>
    private void Reveal(int index)
    {
        if (index >= Rules.Count || IsGroupHeading(index)) return;
        int heading = GroupHeadOf(Rules)[index];
        if (heading >= 0) Rules[heading]!["Collapsed"] = false;
    }

    /// <summary>Gives every copied Clone rule a new seed, so the copy makes different GUIDs from the rule it was copied from.</summary>
    private static void ReseedClones(JsonArray rules)
    {
        foreach (JsonNode? rule in rules) if (rule is JsonObject one) ReseedClone(one);
    }

    private static void ReseedClone(JsonObject rule)
    {
        if ((string?)rule["Kind"] == "Clone" && rule["Params"] is JsonObject parameters) parameters["Seed"] = RuleLoading.NewSeed();
    }

    /// <summary>
    /// Saves a change to the open preset's rules, and shows it. While the rule window has a rule open, the change is
    /// only shown in the window: it is saved on Done.
    /// </summary>
    public void SaveRules()
    {
        // a rule added counts as just added only until the window opens on it, before anything else is saved
        added = null;
        TidyGroupEnds();
        if (IsEditingRule) { Refresh(); return; }
        // the save tells every tab, this one too: its lists are drawn once, after the save, not also as it is told
        isSavingRules = true;
        try
        {
            Data.Save(OpenMod);
        }
        finally
        {
            isSavingRules = false;
        }
        Refresh();
    }

    /// <summary>Set while <see cref="SaveRules"/> saves: the notice that the mods changed does not draw the lists, as it then does.</summary>
    private bool isSavingRules;

    // ---- the rule window: changes kept until Done ----

    /// <summary>The open rule as it was when the rule window opened; null while the window is closed.</summary>
    private JsonObject? ruleBeforeEditing;

    /// <summary>
    /// Whether the rule window has a rule open. Its changes are written into the rule as they are made, but not saved,
    /// and the Rules tab's lists are not drawn again: saving the whole mod on every key made typing slow.
    /// </summary>
    public bool IsEditingRule => ruleBeforeEditing is not null;

    /// <summary>Whether the rule open in the rule window differs from what it was when the window opened.</summary>
    public bool HasUnsavedRuleChanges => OpenRule is JsonObject rule && ruleBeforeEditing is not null && !JsonNode.DeepEquals(rule, ruleBeforeEditing);

    /// <summary>The rule window opens on the open rule: keeps a copy of it, so Cancel can put it back.</summary>
    public void StartEditingRule()
    {
        if (OpenRule is JsonObject rule) ruleBeforeEditing = (JsonObject)rule.DeepClone();
        addedBeforeEditing = added is not null && ReferenceEquals(OpenRule, added.Rule) && !IsConfiguringSeveral ? added : null;
        added = null;
    }

    /// <summary>Done: the rule window's changes are saved, and the Rules tab shows them.</summary>
    public void FinishEditingRule()
    {
        if (!IsEditingRule || ForgetMade()) return;
        if (IsConfiguringSeveral)
        {
            JsonObject merged = ruleBeforeEditing!;
            ruleBeforeEditing = null;
            FinishEditingSeveral(merged);
            return;
        }
        bool isChanged = HasUnsavedRuleChanges;
        // edited, it stays in the list until something else is searched for, though it may no longer be found
        if (OpenRule is JsonObject edited) KeepShown([edited]);
        ruleBeforeEditing = null;
        addedBeforeEditing = null;
        if (isChanged) SaveRules();
        else Refresh();
    }

    /// <summary>
    /// Cancel: the open rule is put back as it was when the rule window opened; a rule added just before is taken away.
    /// Returns whether a rule was taken away, so the step that added it can be let go of too.
    /// </summary>
    public bool CancelEditingRule()
    {
        if (ruleBeforeEditing is not JsonObject before || ForgetMade()) return false;
        ruleBeforeEditing = null;
        AddedRule? justAdded = addedBeforeEditing;
        addedBeforeEditing = null;
        // several rules as one: nothing was written into them yet
        if (IsConfiguringSeveral) { ForgetSeveral(); Refresh(); return false; }
        // a rule added just before the window opened on it is taken away again, with the rule set made to hold it,
        // so Cancel leaves the mod as it was (and nothing for Undo to bring back)
        if (justAdded is not null && Rules.IndexOf(justAdded.Rule) is int place and >= 0)
        {
            Rules.RemoveAt(place);
            alsoShown.Remove(justAdded.Rule);
            if (justAdded.MadePreset is ModPreset made && made.Rules.Count == 0 && OpenMod.Presets.Remove(made))
            {
                selectedPresets.Clear();
                OpenPreset = justAdded.OpenBefore is ModPreset before2 && (OpenMod.Presets.Contains(before2) || ArmoryPresetsOfOpenMod.Contains(before2)) ? before2 : null;
                if (OpenPreset is not null) selectedPresets.Add(OpenPreset);
                else OpenEmptyArmoryPart = justAdded.PartBefore;
                // what was said of the rule set made no longer holds
                Notices.Withdraw(justAdded.MadeNote);
            }
            CurrentRule = Math.Max(0, Math.Min(justAdded.CurrentBefore, Rules.Count - 1));
            if (Rules.Count > 0) SelectOnly(CurrentRule);
            SaveRules();
            return true;
        }
        // put back in place, so the rule list and the windows still hold the same rule
        if (OpenRule is JsonObject rule) PutBack(rule, before);
        Refresh();
        return false;
    }

    /// <summary>
    /// The app closes and the changes to the open rule go, as the question before it says: they are in the mod already, and a save on
    /// the way out wrote them with it. The rule stays as it was when its window opened, one just added too.
    /// </summary>
    public void GiveUpRuleChanges()
    {
        if (HasUnsavedRuleChanges && !IsConfiguringSeveral && OpenRule is JsonObject rule) PutBack(rule, ruleBeforeEditing!);
    }

    /// <summary>Makes a JSON object hold what another holds, in the same order.</summary>
    public static void PutBack(JsonObject target, JsonObject source)
    {
        target.Clear();
        foreach ((string name, JsonNode? value) in source) target[name] = value?.DeepClone();
    }

    // ---- showing it ----

    /// <summary>Works out again what is open and selected, and the rule list's lines (the HTML app's renderPresetList and renderRuleList).</summary>
    public void Refresh()
    {
        if (isSavingRules) return;
        // the presets that can be open: the mod's own, then its Armory presets, listed apart
        IReadOnlyList<ModPreset> listed = [.. Presets, .. ArmoryPresetsOfOpenMod];
        if (!ReferenceEquals(OpenMod, shownMod))
        {
            // another mod: its first preset, unless the mod was only renamed
            if (shownMod is null || OpenMod.Name != shownModName)
            {
                OpenPreset = null;
                OpenEmptyArmoryPart = null;
            }
            shownMod = OpenMod;
        }
        shownModName = OpenMod.Name;
        if (OpenPreset is not null && !listed.Contains(OpenPreset))
        {
            // Undo and Redo put back copies of the presets: the copy of the open one stays open, on the same rule
            ModPreset? sameName = listed.FirstOrDefault(p => p.Name == OpenPreset.Name);
            OpenPreset = sameName;
            if (sameName is not null) CurrentRule = Math.Max(0, Math.Min(CurrentRule, sameName.Rules.Count - 1));
            FindShownAgain();
        }
        // a part of the Armory open with no changes: its preset opens once the first change is made
        if (OpenEmptyArmoryPart is ArmoryPart emptyPart && ArmoryPresets.Of(OpenMod, emptyPart) is ModPreset made) OpenPreset = made;
        // the first of them, or the first with something found
        if (OpenPreset is null && OpenEmptyArmoryPart is null) { OpenPreset = listed.FirstOrDefault(Shows) ?? listed.FirstOrDefault(); CurrentRule = 0; }
        selectedPresets.RemoveWhere(p => !listed.Contains(p) || (!p.IsArmoryPreset && !Shows(p)));
        if (OpenPreset is not null && !selectedPresets.Contains(OpenPreset)) { selectedPresets.Clear(); selectedPresets.Add(OpenPreset); }
        if (presetAnchor is null || !listed.Contains(presetAnchor)) presetAnchor = OpenPreset;

        JsonArray rules = Rules;
        // the rules the search found, each with the piece that holds its words; null when all show
        Dictionary<JsonNode, string>? found = RulesFound();
        if (!ReferenceEquals(rulesShownFor, rules))
        {
            // another preset: its own selection, not the last one's row numbers
            rulesShownFor = rules;
            // past the last rule after a search that found none of it
            if (CurrentRule >= rules.Count) CurrentRule = 0;
            selectedRules.Clear();
            // among rules found, the first of them is (below), not a heading above it
            if (rules.Count > 0 && found is null) selectedRules.Add(CurrentRule);
            ruleAnchor = CurrentRule;
        }
        selectedRules.RemoveWhere(i => i >= rules.Count);

        // each rule's group: the heading above it, unless a rule marked out of it ended the group (RulesModel.GroupEnds.cs)
        int[] head = GroupHeadOf(rules);
        bool IsShown(int i) => found is null || (rules[i] is JsonNode rule && found.ContainsKey(rule));
        // how many rules each heading has, how many of them show and which is the last, counted once: a division's
        // preset has hundreds of rules in many groups
        var memberCount = new int[rules.Count];
        var shownCount = new int[rules.Count];
        var lastShown = new int[rules.Count];
        for (int i = 0; i < rules.Count; i++)
        {
            if (head[i] < 0) continue;
            memberCount[head[i]]++;
            if (!IsShown(i)) continue;
            shownCount[head[i]]++;
            lastShown[head[i]] = i;
        }
        bool IsListed(int i) => found is null || (IsHeading(rules[i]) ? shownCount[i] > 0 : IsShown(i));
        if (found is null || IsEditingRule)
        {
            if (rules.Count > 0 && !selectedRules.Contains(CurrentRule)) { selectedRules.Clear(); selectedRules.Add(Math.Min(CurrentRule, rules.Count - 1)); }
        }
        else
        {
            // only rules that show are selected, so nothing out of sight is changed or deleted: else the first found
            selectedRules.RemoveWhere(i => !IsListed(i));
            if (selectedRules.Count == 0)
            {
                int first = Enumerable.Range(0, rules.Count).FirstOrDefault(i => !IsHeading(rules[i]) && IsShown(i), -1);
                if (first >= 0) selectedRules.Add(first);
                CurrentRule = ruleAnchor = first >= 0 ? first : rules.Count;
            }
            else if (!selectedRules.Contains(CurrentRule)) CurrentRule = ruleAnchor = selectedRules.Min();
        }

        KeepRowSelectionsFor(OpenRule);

        var rows = new List<RuleRow>();
        for (int i = 0; i < rules.Count; i++)
        {
            if (rules[i] is not JsonObject rule || !IsListed(i)) continue;
            bool isGroup = (string?)rule["Kind"] == "Group";
            JsonNode? heading = head[i] >= 0 ? rules[head[i]] : null;
            // among rules found, a group is open until it is folded there; its own fold is as before after the search
            bool IsFolded(JsonNode group) => found is null ? group["Collapsed"]?.GetValue<bool>() == true : IsFoldedFound(group);
            if (heading is not null && IsFolded(heading)) continue;
            bool off = rule["Enabled"]?.GetValue<bool>() == false || heading?["Enabled"]?.GetValue<bool>() == false;
            int members = isGroup ? shownCount[i] : 0;
            bool folded = isGroup && IsFolded(rule);
            Controls.GroupBoxPart part = isGroup ? (folded || members == 0 ? Controls.GroupBoxPart.Whole : Controls.GroupBoxPart.Top)
                : heading is null ? Controls.GroupBoxPart.None
                : lastShown[head[i]] == i ? Controls.GroupBoxPart.Bottom : Controls.GroupBoxPart.Middle;
            rows.Add(new RuleRow
            {
                Index = i, Rule = rule, IsSelected = selectedRules.Contains(i), IsInGroup = heading is not null, BoxPart = part, IsOff = off,
                Heading = isGroup ? rule : heading as JsonObject,
                HiddenCount = folded ? members : 0, IsLocked = IsLocked(i), IsCut = IsCut(rule), IsFolded = folded,
                FoundText = isGroup && members < memberCount[i] ? FoundText(members, memberCount[i]) : "",
                Piece = found is not null && found.TryGetValue(rule, out string? piece) ? piece : "",
            });
        }
        ShowRows(rows);
        Changed();
    }

    /// <summary>
    /// Takes the rule list's new lines. When they show the same as those on screen but for which are selected (a click),
    /// the lines on screen are kept and only told which are selected: making the whole list again on every click took
    /// up to a quarter of a second with a large mod's rule sets.
    /// </summary>
    private void ShowRows(List<RuleRow> rows)
    {
        if (RuleRows.Count == rows.Count && rows.Zip(RuleRows).All(pair => pair.First.ShowsTheSameAs(pair.Second)))
        {
            for (int i = 0; i < rows.Count; i++) RuleRows[i].IsSelected = rows[i].IsSelected;
            return;
        }
        RuleRows = [.. rows.Select(row => row.NoteShown())];
    }

    private static int IndexIn(IReadOnlyList<ModPreset> list, ModPreset preset)
    {
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], preset)) return i;
        return -1;
    }

    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
