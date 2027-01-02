using System.Text.Json.Nodes;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Mods;

/// <summary>
/// The mods in the order the Mods tab lists them, and which are on. Every mod that is on runs on export and Preview,
/// one after the other in that order, so a mod lower in the list runs later and wins where two change the same value
/// (<see cref="ModConflicts"/>). The open mod is the one being edited; it runs only when it is on, like any other.
/// Kept with the app's state by mod name ("modOrder", "modsOn"), not in the mods, so a mod file shared stays the same.
/// The list can have group headings, as a rule list has ("modGroups": the order again, with a heading where each group
/// starts): a mod is in the group whose heading is above it, and runs only while its group is on too. A group is drawn
/// as a box; a mod below the box is in no group ("modsOutOfGroup" names those, and the group above ends before them).
/// Kept before groups had an end, a list has none, and each group runs on to the next heading.
/// </summary>
public static class ModStack
{
    private const string OrderKey = "modOrder", OnKey = "modsOn", LayoutKey = "modGroups", OutKey = "modsOutOfGroup";

    private static AppData Data => AppData.Current;

    /// <summary>Every mod, in the Mods tab's order: those placed first, then any not placed yet, in the order they were made.</summary>
    public static IReadOnlyList<Mod> Ordered => [.. Layout.OfType<Mod>()];

    /// <summary>
    /// The Mods tab's list: each mod, in order, and a <see cref="ModGroup"/> heading where each group starts. Without
    /// groups, the order kept ("modOrder"); a mod not placed yet comes last.
    /// </summary>
    public static IReadOnlyList<object> Layout
    {
        get
        {
            var layout = new List<object>();
            var placed = new HashSet<Mod>();
            foreach (object entry in Kept)
                if (entry is ModGroup) layout.Add(entry);
                else if (Data.ModStore.Find((string)entry) is Mod mod && placed.Add(mod)) layout.Add(mod);
            foreach (Mod mod in Data.Mods)
                if (placed.Add(mod)) layout.Add(mod);
            return layout;
        }
    }

    /// <summary>The list as it is kept: each mod by its name, and a <see cref="ModGroup"/> heading where each group starts.</summary>
    private static List<object> Kept
    {
        get
        {
            if (Data.State[LayoutKey] is not JsonArray kept) return [.. NamesIn(OrderKey)];
            var list = new List<object>();
            foreach (JsonNode? entry in kept)
                if (entry is JsonObject heading && (string?)heading["group"] is string group)
                    list.Add(new ModGroup(group, heading["on"]?.GetValue<bool>() != false, heading["folded"]?.GetValue<bool>() == true));
                else if (entry is JsonValue value && value.TryGetValue(out string? mod)) list.Add(mod);
            return list;
        }
    }

    /// <summary>The group a mod is in: the heading above it, unless a mod below that group's box is between; null for none.</summary>
    public static ModGroup? GroupOf(Mod mod) => GroupsOf(Layout).GetValueOrDefault(mod);

    /// <summary>
    /// The group each mod of a list is in (<see cref="Layout"/>): the heading above it, until a mod below the group's box
    /// ends the group; mods in none are left out.
    /// </summary>
    public static Dictionary<Mod, ModGroup> GroupsOf(IReadOnlyList<object> layout)
    {
        HashSet<string> outside = [.. NamesIn(OutKey)];
        var groups = new Dictionary<Mod, ModGroup>();
        ModGroup? group = null;
        foreach (object entry in layout)
            if (entry is ModGroup heading) group = heading;
            else if (entry is Mod mod)
            {
                if (outside.Contains(mod.Name)) group = null;
                if (group is not null) groups[mod] = group;
            }
        return groups;
    }

    /// <summary>Whether a mod runs: it is on, and so is its group.</summary>
    public static bool Runs(Mod mod) => IsOn(mod) && GroupOf(mod)?.IsOn != false;

    /// <summary>The mods that run, in the order they run: those on, in a group that is on.</summary>
    public static IReadOnlyList<Mod> Running
    {
        get
        {
            IReadOnlyList<object> layout = Layout;
            Dictionary<Mod, ModGroup> groups = GroupsOf(layout);
            return [.. layout.OfType<Mod>().Where(mod => IsOn(mod) && groups.GetValueOrDefault(mod)?.IsOn != false)];
        }
    }

    /// <summary>
    /// Keeps a new list, its mods' order also as "modOrder", for what reads only that. <paramref name="outside"/>, when
    /// given, names the mods placed below a group's box; then, or otherwise, every mod in no group with a heading above
    /// it is kept as below a box, so each box stays as it shows whatever moves around it. The mods whose files could not
    /// be read keep their places too (<see cref="WithUnread"/>).
    /// </summary>
    private static void SaveLayout(List<object> layout, HashSet<string>? outside = null)
    {
        outside ??= [.. NamesIn(OutKey)];
        if (Data.ModStore.Unreadable.Count > 0) layout = WithUnread(layout, outside);
        var below = new List<JsonNode?>();
        bool inGroup = false, headingAbove = false;
        foreach (object entry in layout)
            if (entry is ModGroup) inGroup = headingAbove = true;
            else
            {
                if (outside.Contains(NameOf(entry))) inGroup = false;
                if (!inGroup && headingAbove) below.Add(NameOf(entry));
            }
        if (below.Count > 0) Data.State[OutKey] = new JsonArray([.. below]);
        else Data.State.Remove(OutKey);
        if (layout.OfType<ModGroup>().Any())
            Data.State[LayoutKey] = new JsonArray([.. layout.Select(entry => entry is ModGroup group
                ? new JsonObject { ["group"] = group.Name, ["on"] = group.IsOn, ["folded"] = group.IsFolded }
                : (JsonNode?)NameOf(entry))]);
        else Data.State.Remove(LayoutKey);
        Data.State[OrderKey] = new JsonArray([.. layout.Where(entry => entry is not ModGroup).Select(entry => (JsonNode?)NameOf(entry))]);
        Data.SaveState();
        ModConflictList.Forget();
        // no mod's contents changed: Undo keeps their fingerprints (UndoHistory.ModsChanged)
        Data.TellModsChanged(new ModsChange(OrderOnly: true));
    }

    /// <summary>The name of a list's mod: one that is there, or one whose file could not be read, which is a name alone.</summary>
    private static string NameOf(object entry) => entry as string ?? ((Mod)entry).Name;

    /// <summary>The file that could not be read of the mod with this name; null for a mod that is there, or that is gone.</summary>
    private static UnreadableMod? UnreadOf(string name) => Data.ModStore.Find(name) is not null ? null
        // one with its mistake before its name goes by its file's name
        : Data.ModStore.Unreadable.FirstOrDefault(file => file.Mod == name || file.Mod == FileNames.ForName(name));

    /// <summary>
    /// A new list with the mods whose files could not be read back in it, by name: no list shows them, so each stays
    /// where it was, after what it came after, in its group or in none. Left out, one came back last in the list once
    /// its file was put right.
    /// </summary>
    /// <param name="outside">The mods below a group's box, by name: takes those of them in no group.</param>
    private static List<object> WithUnread(List<object> layout, HashSet<string> outside)
    {
        List<object> before = Kept, list = [.. layout];
        List<string?> groupsBefore = GroupNamesOf(before, [.. NamesIn(OutKey)]);
        for (int at = 0; at < before.Count; at++)
        {
            if (before[at] is not string name || UnreadOf(name) is null) continue;
            bool isInGroup = groupsBefore[at] is not null;
            if (!isInGroup) outside.Add(name);
            List<string?> groups = GroupNamesOf(list, outside);
            int place = 0;
            for (int above = at - 1; above >= 0; above--)
            {
                string? group = groupsBefore[above];
                int there = before[above] is ModGroup heading ? IndexOfGroup(list, heading.Name) : list.FindIndex(entry => entry is not ModGroup && NameOf(entry) == (string)before[above]);
                // gone, or moved to another group since; the mods of a group deleted are where they were
                if (there < 0 || (groups[there] != group && (group is null || IndexOfGroup(list, group) >= 0))) continue;
                place = there + 1;
                // in no group, so below the whole box above it
                while (!isInGroup && groups[there] is not null && place < list.Count && list[place] is not ModGroup && groups[place] == groups[there]) place++;
                break;
            }
            list.Insert(place, name);
        }
        return list;
    }

    /// <summary>The name of the group each line of a list is in, as <see cref="GroupsOf"/> finds them; null for none.</summary>
    private static List<string?> GroupNamesOf(List<object> list, HashSet<string> outside)
    {
        var groups = new List<string?>();
        string? group = null;
        foreach (object entry in list)
        {
            if (entry is ModGroup heading) group = heading.Name;
            else if (outside.Contains(NameOf(entry))) group = null;
            groups.Add(group);
        }
        return groups;
    }

    private static int IndexOfGroup(List<object> list, string name) => list.FindIndex(entry => entry is ModGroup group && group.Name == name);

    /// <summary>The mods that are on and whose files could not be read, by name: they stay on, unless they are of another game than <paramref name="game"/>.</summary>
    private static IEnumerable<string> UnreadOn(GameTitle? game) =>
        Data.ModStore.Unreadable.Count == 0 ? [] : NamesIn(OnKey).Where(name => UnreadOf(name) is UnreadableMod file && (game is null || file.Game == game));

    /// <summary>
    /// Puts mods just made that have no place in the list yet at its end, in the order given: a backup's mods keep
    /// their order, which decides whose change wins, rather than coming in by name.
    /// </summary>
    public static void PlaceLast(IReadOnlyList<Mod> mods)
    {
        HashSet<string> placed = [.. NamesIn(OrderKey)];
        List<Mod> added = [.. mods.Where(mod => !placed.Contains(mod.Name))];
        if (added.Count < 2) return;
        SaveLayout([.. Layout.Where(entry => entry is not Mod mod || !added.Contains(mod)), .. added]);
    }

    /// <summary>Whether a group of that name is in the list.</summary>
    public static bool HasGroup(string name) => Layout.OfType<ModGroup>().Any(group => group.Name == name);

    /// <summary>A new group, its heading just above a mod (so the mod and those under it are in it), or at the end.</summary>
    public static void AddGroup(string name, Mod? above)
    {
        List<object> layout = [.. Layout];
        int at = above is null ? -1 : layout.IndexOf(above);
        layout.Insert(at < 0 ? layout.Count : at, new ModGroup(name, true, false));
        SessionLog.Write("Mods", "New group " + name);
        SaveLayout(layout);
    }

    /// <summary>A group's heading changed: renamed, switched, folded.</summary>
    public static void ChangeGroup(string name, ModGroup changed)
    {
        List<object> layout = [.. Layout];
        int at = IndexOfGroup(layout, name);
        if (at < 0) return;
        bool switchedOn = changed.IsOn && layout[at] is ModGroup { IsOn: false };
        layout[at] = changed;
        // in the list kept too, where a mod whose file could not be read is found in its group by name
        if (Data.State[LayoutKey] is JsonArray kept)
            foreach (JsonObject heading in kept.OfType<JsonObject>().Where(heading => (string?)heading["group"] == name)) heading["group"] = changed.Name;
        SaveLayout(layout);
        // a group switched on brings its mods back: mods of one game run at a time, the game of its first mod that is on
        if (switchedOn && Running.FirstOrDefault(mod => GroupOf(mod)?.Name == changed.Name) is Mod first)
        {
            List<Mod> otherGame = [.. Ordered.Where(each => each.Game != first.Game && IsOn(each))];
            if (otherGame.Count == 0) return;
            List<string> names = [.. Ordered.Where(each => IsOn(each) && !otherGame.Contains(each)).Select(each => each.Name), .. UnreadOn(first.Game)];
            Data.State[OnKey] = new JsonArray([.. names.Select(name => (JsonNode?)name)]);
            Data.SaveState();
            ModConflictList.Forget();
            Data.TellModsChanged();
            SaySwitchedOff(otherGame, first.Game);
        }
    }

    /// <summary>
    /// Groups folded or unfolded: kept, and nothing else is told, as no mod runs differently. Tuned for speed: telling
    /// every tab the mods changed made each fold take some 300 ms. Keep it that way when tidying.
    /// </summary>
    public static void FoldGroups(IReadOnlyCollection<string> names, bool folded)
    {
        if (Data.State[LayoutKey] is not JsonArray kept) return;
        foreach (JsonNode? entry in kept)
            if (entry is JsonObject heading && (string?)heading["group"] is string name && names.Contains(name)) heading["folded"] = folded;
        Data.SaveState();
    }

    /// <summary>A group's heading deleted: its mods stay where they are, in the group above, or in none.</summary>
    public static void DeleteGroup(string name)
    {
        List<object> layout = [.. Layout];
        layout.RemoveAll(entry => entry is ModGroup group && group.Name == name);
        SaveLayout(layout);
    }

    /// <summary>Moves a mod to the end of a group's box, or, for none, above the first heading.</summary>
    public static void MoveToGroup(Mod mod, string? name)
    {
        List<object> layout = [.. Layout];
        HashSet<string> outside = [.. NamesIn(OutKey)];
        outside.Remove(mod.Name);
        layout.Remove(mod);
        int at;
        if (name is null) at = layout.FindIndex(entry => entry is ModGroup);
        else
        {
            at = layout.FindIndex(entry => entry is ModGroup group && group.Name == name);
            if (at >= 0) for (at++; at < layout.Count && layout[at] is Mod member && !outside.Contains(member.Name); at++) { }
        }
        layout.Insert(at < 0 ? layout.Count : at, mod);
        SaveLayout(layout, outside);
    }

    /// <summary>
    /// Moves a group's box, its heading and its mods, past the part of the list above it (-1) or below it (+1): another
    /// box, or a mod in no group, which stays in none; false when it is already first or last.
    /// </summary>
    public static bool MoveGroup(string name, int by)
    {
        IReadOnlyList<object> layout = Layout;
        Dictionary<Mod, ModGroup> groups = GroupsOf(layout);
        // the list as its parts: each box, and each mod in no group on its own
        var parts = new List<List<object>>();
        foreach (object entry in layout)
            if (entry is Mod mod && groups.TryGetValue(mod, out ModGroup? group) && parts.Count > 0 && parts[^1][0] is ModGroup heading && ReferenceEquals(heading, group))
                parts[^1].Add(mod);
            else parts.Add([entry]);
        int which = parts.FindIndex(part => part[0] is ModGroup heading && heading.Name == name), other = which + by;
        if (which < 0 || other < 0 || other >= parts.Count) return false;
        (parts[which], parts[other]) = (parts[other], parts[which]);
        // a mod in no group passed by the box stays in none
        HashSet<string> outside = [.. NamesIn(OutKey)];
        if (parts[which][0] is Mod passed) outside.Add(passed.Name);
        SaveLayout([.. parts.SelectMany(part => part)], outside);
        return true;
    }

    /// <summary>The mods of a game that are on, in the order they run: those that run on a file of that game.</summary>
    public static IReadOnlyList<Mod> RunningFor(GameTitle game) => [.. Running.Where(mod => mod.Game == game)];

    /// <summary>
    /// The mods that are on whose game has files among these, in the order they run: those an export of the files
    /// runs. A mod whose game has no file there does not run.
    /// </summary>
    public static IReadOnlyList<Mod> RunningOn(IEnumerable<FileEntry> files)
    {
        HashSet<GameTitle> games = [.. files.Select(file => file.Game)];
        return [.. Running.Where(mod => games.Contains(mod.Game))];
    }

    /// <summary>
    /// The first start since mods could run together: only the open mod is on, as only the open mod ran before. From
    /// then on, opening a mod does not switch it on or off. Called once at start-up, on the app's own thread, so that
    /// <see cref="IsOn"/> never writes (an export asks it from another thread).
    /// </summary>
    public static void Start()
    {
        if (Data.State[OnKey] is JsonArray) return;
        Data.State[OnKey] = new JsonArray(Data.OpenMod.Name);
        Data.SaveState();
    }

    /// <summary>Whether a mod is on. Before <see cref="Start"/> has run, only the open mod is.</summary>
    public static bool IsOn(Mod mod)
    {
        if (Data.State[OnKey] is not JsonArray) return mod.Name == Data.OpenMod.Name;
        return NamesIn(OnKey).Contains(mod.Name);
    }

    /// <summary>
    /// Switches a mod on or off. What was found of the conflicts is forgotten: the files must be run again to know them.
    /// </summary>
    /// <remarks>
    /// Mods of one game run at a time: switching on a mod of another game switches the others off, and says so. Files
    /// of the two games written into one mod folder were the trouble (an SD2 mod's Armory files in a WARNO mod).
    /// </remarks>
    public static void SetOn(Mod mod, bool on)
    {
        SessionLog.Write("Mods", (on ? "Switched on " : "Switched off ") + mod.Name);
        List<Mod> otherGame = on ? [.. Ordered.Where(each => !ReferenceEquals(each, mod) && each.Game != mod.Game && IsOn(each))] : [];
        List<string> names = [.. Ordered.Where(each => ReferenceEquals(each, mod) ? on : IsOn(each) && !otherGame.Contains(each)).Select(each => each.Name), .. UnreadOn(on ? mod.Game : null)];
        Data.State[OnKey] = new JsonArray([.. names.Select(name => (JsonNode?)name)]);
        Data.SaveState();
        ModConflictList.Forget();
        Data.TellModsChanged();
        SaySwitchedOff(otherGame, mod.Game);
    }

    /// <summary>Says which mods of another game were switched off, so only one game's mods are on.</summary>
    private static void SaySwitchedOff(List<Mod> off, GameTitle game)
    {
        if (off.Count == 0) return;
        foreach (Mod each in off) SessionLog.Write("Mods", "Switched off " + each.Name + " (another game)");
        Notices.Say(Texts.Get("Rules.Mod.OneGame.SwitchedOff", ("mods", string.Join(", ", off.Select(each => each.Name))), ("game", game.Name)), NoticeKind.Caution);
    }

    /// <summary>A mod deleted is let go of: a mod made later under its name starts at the end, and off.</summary>
    public static void Deleted(string name)
    {
        foreach (string key in new[] { OrderKey, OnKey, LayoutKey, OutKey })
            if (Data.State[key] is JsonArray names)
                Data.State[key] = new JsonArray([.. names.Where(each => !(each is JsonValue value && value.TryGetValue(out string? text) && text == name)).Select(each => each?.DeepClone())]);
        Data.SaveState();
        ModConflictList.Forget();
    }

    /// <summary>
    /// Moves a mod up (-1) or down (+1) in the list, past one line; false when it is already first or last. At a group's
    /// box edge it crosses the edge instead: down from a box's last mod takes it out, below the box; up from just below
    /// a box puts it in as its last mod; down onto a heading makes it the group's first mod; up past its own heading
    /// takes it out, above the box.
    /// </summary>
    public static bool Move(Mod mod, int by)
    {
        List<object> layout = [.. Layout];
        Dictionary<Mod, ModGroup> groups = GroupsOf(layout);
        HashSet<string> outside = [.. NamesIn(OutKey)];
        int at = layout.IndexOf(mod), to = at + by;
        if (at < 0) return false;
        ModGroup? mine = groups.GetValueOrDefault(mod);
        object? next = to >= 0 && to < layout.Count ? layout[to] : null;
        ModGroup? nextGroup = next is Mod nextMod ? groups.GetValueOrDefault(nextMod) : next as ModGroup;
        if (by > 0 && mine is not null && !ReferenceEquals(nextGroup, mine))
        {
            // the box's last mod: out, below the box, where it is
            outside.Add(mod.Name);
            SaveLayout(layout, outside);
            return true;
        }
        if (by < 0 && mine is null && nextGroup is not null && (next is Mod || next is ModGroup) && at > 0 && HeadingAbove(layout, at))
        {
            // just below a box: in, as its last mod, where it is
            outside.Remove(mod.Name);
            SaveLayout(layout, outside);
            return true;
        }
        if (to < 0 || to >= layout.Count) return false;
        layout.RemoveAt(at);
        layout.Insert(to, mod);
        // down onto a heading: the group's first mod; up past its own heading: out, above the box
        if (by > 0 && next is ModGroup) outside.Remove(mod.Name);
        if (by < 0 && next is ModGroup) outside.Add(mod.Name);
        SaveLayout(layout, outside);
        return true;
    }

    /// <summary>
    /// A line of the Mods tab's list dragged to a new place (<see cref="Controls.ListDrag"/>): a mod dropped on a group's
    /// mod joins that group; on a mod in no group, above a heading or under the list, it is in no group; below a
    /// heading, it is the group's first (its last, when the group is folded). A heading dragged moves its whole box,
    /// which never goes into another. Every other mod keeps its group.
    /// </summary>
    /// <param name="dragged">A <see cref="Mod"/> or a <see cref="ModGroup"/>.</param>
    /// <param name="target">The mod or heading dropped on; null for the empty part under the list.</param>
    public static void Drop(object dragged, object? target, Controls.DropSpot spot)
    {
        List<object> layout = [.. Layout];
        Dictionary<Mod, ModGroup> groups = GroupsOf(layout);
        // the layout's own entries, not the copies the list's lines were made from
        object? Find(object? entry) => entry switch
        {
            Mod mod => layout.FirstOrDefault(each => ReferenceEquals(each, mod)),
            ModGroup group => layout.OfType<ModGroup>().FirstOrDefault(each => each.Name == group.Name),
            _ => null,
        };
        object? moved = Find(dragged), at = Find(target);
        if (moved is null || (target is not null && at is null) || ReferenceEquals(moved, at)) return;
        bool after = spot == Controls.DropSpot.After || at is null;
        List<object> BoxOf(ModGroup heading) => [heading, .. layout.OfType<Mod>().Where(mod => ReferenceEquals(groups.GetValueOrDefault(mod), heading))];
        var groupOf = layout.OfType<Mod>().ToDictionary(mod => mod, mod => groups.GetValueOrDefault(mod));
        List<object> taken;
        if (moved is ModGroup box)
        {
            taken = BoxOf(box);
            if (at is not null && taken.Contains(at)) return;
            // a box lands before or after the target's whole box
            ModGroup? targetBox = at as ModGroup ?? (at is Mod targetMod ? groups.GetValueOrDefault(targetMod) : null);
            if (targetBox is not null) at = after ? BoxOf(targetBox)[^1] : targetBox;
        }
        else
        {
            var mod = (Mod)moved;
            taken = [mod];
            ModGroup? joins = null;
            if (at is ModGroup heading)
            {
                if (after)
                {
                    joins = heading;
                    if (heading.IsFolded) at = BoxOf(heading)[^1];
                }
            }
            else if (at is Mod targetMod) joins = groups.GetValueOrDefault(targetMod);
            groupOf[mod] = joins;
        }
        foreach (object entry in taken) layout.Remove(entry);
        int place = at is null ? layout.Count : layout.IndexOf(at) + (after ? 1 : 0);
        layout.InsertRange(place, taken);
        SaveLayout(layout, [.. groupOf.Where(pair => pair.Value is null).Select(pair => pair.Key.Name)]);
    }

    /// <summary>Whether a group's heading is above a place in the list.</summary>
    private static bool HeadingAbove(List<object> layout, int at) => layout.Take(at).Any(entry => entry is ModGroup);

    /// <summary>The Armory's "Mod Being Edited" choices, by game id: kept only once a user chooses one there.</summary>
    private const string ArmoryKey = "armoryMods";

    /// <summary>
    /// The mod chosen in the Armory to save a game's changes in, while it can take them: it is still there, for that
    /// game, and runs. Null when none was chosen, or it cannot take them now; the Armory then picks one itself (the open
    /// mod, or the last that runs), as it did before there was a choice.
    /// </summary>
    public static Mod? ArmoryChoice(GameTitle game) =>
        Data.State[ArmoryKey] is JsonObject byGame && byGame[game.Id] is JsonValue value && value.TryGetValue(out string? name)
            && Data.Mods.FirstOrDefault(mod => mod.Name == name) is Mod chosen && chosen.Game == game && Runs(chosen)
            ? chosen : null;

    /// <summary>Keeps the mod chosen in the Armory for its game's changes.</summary>
    public static void ChooseForArmory(Mod mod)
    {
        if (Data.State[ArmoryKey] is not JsonObject byGame) Data.State[ArmoryKey] = byGame = new JsonObject();
        byGame[mod.Game.Id] = mod.Name;
        Data.SaveState();
    }

    /// <summary>
    /// Lets go of the Armory's choice for a game: a mod that runs was opened on the Mods tab, and the Armory changes
    /// that one, as it always did. Of the two ways to choose, the last one used counts.
    /// </summary>
    public static void ForgetArmoryChoice(GameTitle game)
    {
        if (Data.State[ArmoryKey] is not JsonObject byGame || !byGame.Remove(game.Id)) return;
        Data.SaveState();
    }

    /// <summary>
    /// A mod renamed keeps its place and whether it is on, its folders and its property scan picks: they are kept by
    /// name. (The folders were left under the old name before.) The conflicts found named the old name, so they are
    /// forgotten.
    /// </summary>
    public static void Renamed(string oldName, string newName)
    {
        foreach (string key in new[] { OrderKey, OnKey, LayoutKey, OutKey })
            if (Data.State[key] is JsonArray names)
                Data.State[key] = new JsonArray([.. names.Select(name => name is JsonValue value && value.TryGetValue(out string? text)
                    ? (JsonNode?)(text == oldName ? newName : text) : name?.DeepClone())]);
        foreach (string key in new[] { "exportFolders", "gameMods", "scanPick", ArmoryRulesMade.Key })
            if (Data.State[key] is JsonObject byMod && byMod[oldName] is JsonNode kept)
            {
                byMod.Remove(oldName);
                byMod[newName] = kept.DeepClone();
            }
        if (Data.State[ArmoryKey] is JsonObject byGame)
            foreach (string game in byGame.Select(pair => pair.Key).ToList())
                if (byGame[game] is JsonValue value && value.TryGetValue(out string? chosen) && chosen == oldName) byGame[game] = newName;
        Data.SaveState();
        ModConflictList.Forget();
    }

    /// <summary>The names kept under a key of the state; none when it has none.</summary>
    private static List<string> NamesIn(string key) =>
        Data.State[key] is JsonArray names ? [.. names.OfType<JsonValue>().Select(name => name.TryGetValue(out string? text) ? text : null).OfType<string>()] : [];

    /// <summary>The order and the mods on, as one text, for Undo (see <see cref="UndoHistory"/>).</summary>
    public static JsonObject Saved() => new()
    {
        [OrderKey] = Data.State[OrderKey]?.DeepClone(),
        [OnKey] = Data.State[OnKey]?.DeepClone(),
        [LayoutKey] = Data.State[LayoutKey]?.DeepClone(),
        [OutKey] = Data.State[OutKey]?.DeepClone(),
    };

    /// <summary>
    /// Puts back an order and mods on kept by <see cref="Saved"/>. When they differ from now, the conflicts found were
    /// for the order undone, so they are forgotten.
    /// </summary>
    public static void PutBack(JsonObject saved)
    {
        bool isDifferent = Saved().ToJsonString() != saved.ToJsonString();
        Data.State[OrderKey] = saved[OrderKey]?.DeepClone();
        Data.State[OnKey] = saved[OnKey]?.DeepClone();
        if (saved[LayoutKey] is JsonNode layout) Data.State[LayoutKey] = layout.DeepClone();
        else Data.State.Remove(LayoutKey);
        if (saved[OutKey] is JsonNode outside) Data.State[OutKey] = outside.DeepClone();
        else Data.State.Remove(OutKey);
        if (isDifferent) ModConflictList.Forget();
    }
}

/// <summary>A group's heading in the Mods tab's list: its name, whether it is on (its mods run only then), whether folded.</summary>
public sealed record ModGroup(string Name, bool IsOn, bool IsFolded);
