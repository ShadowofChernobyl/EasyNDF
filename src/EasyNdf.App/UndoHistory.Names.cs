using System.Text.Json.Nodes;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App;

/// <summary>
/// The message Undo and Redo give: what the change was ("Undone: HUNT HOG's Cost."), worked out by comparing the two
/// states. When one step holds several changes (a new unit also changes its division), the main one is named with how
/// many more there are. A change no kind below covers (a mod's folders) gives the general line for where it was.
/// </summary>
public sealed partial class UndoHistory
{
    /// <summary>A unit's name as the Armory shows it, from its descriptor; null when not known. Set by the Armory when it reads a source.</summary>
    public static Func<string, string?>? UnitNames { get; set; }

    /// <summary>A weapon's name as the Armory shows it, from its descriptor; null when not known. Set by the Weapons Armory when it reads a source.</summary>
    public static Func<string, string?>? WeaponNames { get; set; }

    /// <summary>A division's name as the Armory shows it, by its descriptor; null when it has not read the divisions.</summary>
    public static Func<string, string?>? DivisionNames { get; set; }

    /// <summary>One change found: how high it ranks as the main one (lower first), and what it says.</summary>
    private sealed record NamedChange(int Rank, string What);

    /// <summary>
    /// The message for Undo (<paramref name="isUndo"/>) or Redo: what changed from <paramref name="before"/> to
    /// <paramref name="after"/>, the main change named, with how many more; <paramref name="general"/> when none is named.
    /// </summary>
    private static string MessageFor(UndoState before, UndoState after, bool isUndo, string general)
    {
        List<NamedChange> changes;
        try { changes = ChangesBetween(before, after); }
        catch (Exception problem)
        {
            // naming the change must never stop Undo: the general line is still right
            SessionLog.Write("Undo", "naming the change failed: " + problem.Message);
            return general;
        }
        if (changes.Count == 0) return general;
        NamedChange main = changes.OrderBy(change => change.Rank).First();
        int more = changes.Count - 1;
        string key = (isUndo, more) switch
        {
            (true, 0) => "Main.Undo.Named",
            (true, 1) => "Main.Undo.NamedMore1",
            (true, _) => "Main.Undo.NamedMore",
            (false, 0) => "Main.Redo.Named",
            (false, 1) => "Main.Redo.NamedMore1",
            _ => "Main.Redo.NamedMore",
        };
        return Texts.Get(key, ("what", main.What), ("count", Texts.Number(more)));
    }

    /// <summary>Every change named from one state to the next: the Armory's, the Mods tab's and the file list's.</summary>
    private static List<NamedChange> ChangesBetween(UndoState before, UndoState after)
    {
        var changes = new List<NamedChange>();
        Dictionary<string, Mod> was = ModsByName(before), now = ModsByName(after);
        List<string> gone = [.. was.Keys.Where(name => !now.ContainsKey(name))];
        List<string> came = [.. now.Keys.Where(name => !was.ContainsKey(name))];

        // a mod renamed: one name gone, one come, in the same place
        if (gone.Count == 1 && came.Count == 1 && PlaceOf(before, gone[0]) == PlaceOf(after, came[0]))
        {
            changes.Add(new(0, Texts.Get("Main.Change.Renamed", ("old", gone[0]), ("new", came[0]))));
            ArmoryChanges(was[gone[0]], now[came[0]], changes);
            RuleChanges(was[gone[0]], now[came[0]], changes);
        }
        else
        {
            foreach (string name in came) changes.Add(new(0, Texts.Get("Main.Change.Added", ("name", name))));
            foreach (string name in gone) changes.Add(new(0, Texts.Get("Main.Change.Deleted", ("name", name))));
        }
        foreach ((string name, Mod mod) in now)
        {
            if (!was.TryGetValue(name, out Mod? old)) continue;
            int at = IndexIn(before, name);
            if (at >= 0 && IndexIn(after, name) is int atNow and >= 0 && before.ModPrints[at] == after.ModPrints[atNow]) continue;
            ArmoryChanges(old, mod, changes);
            RuleChanges(old, mod, changes);
        }
        StackChanges(before.FoldersText, after.FoldersText, gone, came, changes);
        FileChanges(before, after, was, now, changes);
        return changes;
    }

    private static Dictionary<string, Mod> ModsByName(UndoState state)
    {
        var mods = new Dictionary<string, Mod>(StringComparer.Ordinal);
        foreach (FiledMod mod in state.Mods) mods[mod.Copy.Name] = mod.Copy;
        return mods;
    }

    private static int IndexIn(UndoState state, string name)
    {
        for (int i = 0; i < state.Mods.Count; i++) if (state.Mods[i].Copy.Name == name) return i;
        return -1;
    }

    private static int PlaceOf(UndoState state, string name) => IndexIn(state, name);

    // ---- the Armory ----

    /// <summary>A mod's Armory changes: units added, unit values, turrets and models, divisions, weapons.</summary>
    private static void ArmoryChanges(Mod old, Mod mod, List<NamedChange> changes)
    {
        // new units
        Compare(old.Units, mod.Units, unit => unit.Descriptor, unit => unit.ToJson(),
            added => changes.Add(new(1, Texts.Get("Main.Change.Added", ("name", NewUnitName(added))))),
            removed => changes.Add(new(1, Texts.Get("Main.Change.TakenOut", ("name", NewUnitName(removed))))),
            (was, now) => UnitFieldChanges(NewUnitName(now), was.ToJson(), now.ToJson(), changes));
        // the game's units changed
        Compare(old.UnitEdits, mod.UnitEdits, edit => edit.Descriptor, edit => edit.ToJson(),
            added => UnitFieldChanges(UnitName(added.Descriptor, added.Name), [], added.ToJson(), changes),
            removed => UnitFieldChanges(UnitName(removed.Descriptor, removed.Name), removed.ToJson(), [], changes),
            (was, now) => UnitFieldChanges(UnitName(now.Descriptor, now.Name ?? was.Name), was.ToJson(), now.ToJson(), changes));
        // divisions
        Compare(old.Divisions, mod.Divisions, division => division.Descriptor, division => division.ToJson(),
            added => changes.Add(added.IsNew
                ? new(1, Texts.Get("Main.Change.Added", ("name", DivisionName(added))))
                : new(4, Texts.Get("Main.Change.Changed", ("name", DivisionName(added))))),
            removed => changes.Add(removed.IsNew
                ? new(1, Texts.Get("Main.Change.TakenOut", ("name", DivisionName(removed))))
                : new(4, Texts.Get("Main.Change.Changed", ("name", DivisionName(removed))))),
            (was, now) => DivisionFieldChanges(DivisionName(now), was.ToJson(), now.ToJson(), changes));
        // weapon traits: the mod's own, and its changes to the game's
        Compare(old.WeaponTraits, mod.WeaponTraits, trait => trait.Name, trait => trait.ToJson(),
            added => changes.Add(new(1, Texts.Get(added.Removed ? "Main.Change.TakenOut" : added.EditsGame ? "Main.Change.Changed" : "Main.Change.Added", ("name", TraitName(added))))),
            removed => changes.Add(new(1, Texts.Get(removed.EditsGame ? "Main.Change.Changed" : "Main.Change.TakenOut", ("name", TraitName(removed))))),
            (was, now) => changes.Add(new(2, Texts.Get("Main.Change.Changed", ("name", TraitName(now))))));
        // the numbers changed in the effects of WARNO's own abilities, by their pack
        static IEnumerable<(string Pack, string Ability, JsonArray Edits)> Packs(Mod mod) =>
            mod.EffectEdits.GroupBy(edit => edit.Pack).Select(pack => (pack.Key, pack.First().Ability, new JsonArray([.. pack.Select(edit => (JsonNode)edit.ToJson())])));
        NamedChange AbilityChanged(string ability) => new(2, Texts.Get("Main.Change.Changed", ("name", Data.Units.SpecialtyAbilities.Of(ability)?.Title ?? ability)));
        Compare(Packs(old), Packs(mod), pack => pack.Pack, pack => new JsonObject { ["Edits"] = pack.Edits.DeepClone() },
            added => changes.Add(AbilityChanged(added.Ability)), removed => changes.Add(AbilityChanged(removed.Ability)), (_, now) => changes.Add(AbilityChanged(now.Ability)));
        // new weapons
        Compare(old.Weapons, mod.Weapons, weapon => weapon.Descriptor, weapon => weapon.ToJson(),
            added => changes.Add(new(1, Texts.Get("Main.Change.Added", ("name", NewWeaponName(added))))),
            removed => changes.Add(new(1, Texts.Get("Main.Change.TakenOut", ("name", NewWeaponName(removed))))),
            (was, now) => WeaponFieldChanges(NewWeaponName(now), was.ToJson(), now.ToJson(), changes));
        // the game's weapons changed
        Compare(old.WeaponEdits, mod.WeaponEdits, edit => edit.Descriptor, edit => edit.ToJson(),
            added => WeaponFieldChanges(WeaponName(added.Descriptor), [], added.ToJson(), changes),
            removed => WeaponFieldChanges(WeaponName(removed.Descriptor), removed.ToJson(), [], changes),
            (was, now) => WeaponFieldChanges(WeaponName(now.Descriptor), was.ToJson(), now.ToJson(), changes));
    }

    /// <summary>Calls back for each item added, taken away or changed between two lists, matched by their key.</summary>
    private static void Compare<T>(IEnumerable<T> old, IEnumerable<T> now, Func<T, string> keyOf, Func<T, JsonObject> jsonOf,
        Action<T> added, Action<T> removed, Action<T, T> changed)
    {
        var was = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (T item in old) was.TryAdd(keyOf(item), item);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (T item in now)
        {
            string key = keyOf(item);
            if (!seen.Add(key)) continue;
            if (!was.TryGetValue(key, out T? before)) added(item);
            else if (!JsonNode.DeepEquals(jsonOf(before), jsonOf(item))) changed(before, item);
        }
        foreach ((string key, T item) in was) if (!seen.Contains(key)) removed(item);
    }

    /// <summary>The names of the fields that differ between two entries, in the order they are written.</summary>
    private static IEnumerable<string> FieldsChanged(JsonObject was, JsonObject now) =>
        now.Select(pair => pair.Key).Concat(was.Select(pair => pair.Key)).Distinct(StringComparer.Ordinal)
            .Where(field => !JsonNode.DeepEquals(was[field], now[field]));

    /// <summary>A unit's changed values, each named: its stats by their names, its turrets, its model, its name.</summary>
    private static void UnitFieldChanges(string unit, JsonObject was, JsonObject now, List<NamedChange> changes)
    {
        bool turrets = false;
        foreach (string field in FieldsChanged(was, now))
        {
            if (field is "Descriptor" or "MadeFrom" or "IsDuplicate" or "DeckNumber" or "Prefix") continue;
            if (field is "Loadout" or "LoadoutFrom" or "LoadoutWas")
            {
                // the loadout and where it comes from are one change to the turrets
                if (!turrets) changes.Add(new(3, Texts.Get("Main.Change.Value", ("name", unit), ("field", Texts.Get("Main.Change.Field.Turrets")))));
                turrets = true;
                continue;
            }
            changes.Add(new(2, Texts.Get("Main.Change.Value", ("name", unit), ("field", UnitFieldName(field)))));
        }
    }

    /// <summary>A unit field's name as the Unit pane shows it.</summary>
    private static string UnitFieldName(string field) => field switch
    {
        "Cost" => Texts.Get("Units.Stat.Cost"),
        "Strength" => Texts.Get("Units.Stat.Strength"),
        "FrontArmor" => Texts.Get("Units.Stat.FrontArmor"),
        "SideArmor" => Texts.Get("Units.Stat.SideArmor"),
        "RearArmor" => Texts.Get("Units.Stat.RearArmor"),
        "TopArmor" => Texts.Get("Units.Stat.TopArmor"),
        "Speed" => Texts.Get("Units.Stat.Speed"),
        "RoadSpeed" => Texts.Get("Units.Stat.RoadSpeed"),
        "Optics" => Texts.Get("Units.Stat.Optics"),
        "Stealth" => Texts.Get("Units.Stat.Stealth"),
        "Ecm" => Texts.Get("Units.Stat.Ecm"),
        "Soldiers" => Texts.Get("Units.Stat.Soldiers"),
        "Specialties" or "EffectsGiven" or "EffectsTaken" => Texts.Get("Units.Pane.Specialties"),
        "Fuel" => Texts.Get("Units.Pane.Fuel"),
        "Autonomy" => Texts.Get("Units.Pane.Autonomy"),
        "Supply" => Texts.Get("Units.Pane.Supply"),
        "ForwardDeploy" => Texts.Get("Units.Pane.ForwardDeploy"),
        "Vision" => Texts.Get("Units.Pane.Vision"),
        "Nation" => Texts.Get("Units.Pane.Nation"),
        "Role" => Texts.Get("Units.Pane.Role"),
        "Name" => Texts.Get("Main.Change.Field.Name"),
        "PictureFile" => Texts.Get("Main.Change.Field.Picture"),
        "OwnModel" => Texts.Get("Main.Change.Field.Model"),
        _ => Texts.Get("Main.Change.Field.Values"),
    };

    /// <summary>A division's changed parts: its units, name, emblem, card costs, battlegroup, or the division as a whole.</summary>
    private static void DivisionFieldChanges(string division, JsonObject was, JsonObject now, List<NamedChange> changes)
    {
        var parts = new List<string>();
        bool other = false;
        foreach (string field in FieldsChanged(was, now))
        {
            string? part = field switch
            {
                "Added" or "Removed" or "KeepsUnits" => "Main.Change.Field.Units",
                "Name" => "Main.Change.Field.Name",
                "EmblemTexture" or "EmblemSource" or "EmblemFile" => "Main.Change.Field.Emblem",
                "Costs" => "Main.Change.Field.Slots",
                "BattlegroupCards" or "BattlegroupName" or "BattlegroupOff" => "Main.Change.Field.Battlegroup",
                _ => null,
            };
            if (part is null) other = true;
            else if (!parts.Contains(part)) parts.Add(part);
        }
        foreach (string part in parts) changes.Add(new(4, Texts.Get("Main.Change.Value", ("name", division), ("field", Texts.Get(part)))));
        if (other) changes.Add(new(4, Texts.Get("Main.Change.Changed", ("name", division))));
    }

    /// <summary>A weapon's changed values, each named as the Weapon pane names it; its picture and traits.</summary>
    private static void WeaponFieldChanges(string weapon, JsonObject was, JsonObject now, List<NamedChange> changes)
    {
        foreach (string field in FieldsChanged(was, now))
        {
            if (field is "Values" or "Choices")
            {
                JsonObject wasValues = was[field] as JsonObject ?? [], nowValues = now[field] as JsonObject ?? [];
                foreach (string value in FieldsChanged(wasValues, nowValues))
                    changes.Add(new(2, Texts.Get("Main.Change.Value", ("name", weapon), ("field", Weapons.WeaponPane.FieldName(value) ?? Texts.Get("Main.Change.Field.Values")))));
            }
            else if (field == "Picture") changes.Add(new(2, Texts.Get("Main.Change.Value", ("name", weapon), ("field", Texts.Get("Main.Change.Field.Picture")))));
            else if (field is "Traits" or "EffectsGiven" or "EffectsTaken") changes.Add(new(2, Texts.Get("Main.Change.Value", ("name", weapon), ("field", Texts.Get("Main.Change.Field.Traits")))));
            else if (field is not ("Descriptor" or "MadeFrom" or "File")) changes.Add(new(2, Texts.Get("Main.Change.Changed", ("name", weapon))));
        }
    }

    private static string NewUnitName(ModUnit unit) => unit.Name != "" ? unit.Name : UnitName(unit.Descriptor, null);

    private static string UnitName(string descriptor, string? renamed) =>
        renamed ?? UnitNames?.Invoke(descriptor) ?? UnitReader.NameFromDescriptor(descriptor, "");

    private static string DivisionName(Data.Divisions.ModDivision division) =>
        division.Name != "" ? division.Name : DivisionNames?.Invoke(division.Descriptor) ?? UnitReader.DivisionNameFromDescriptor(division.Descriptor);

    private static string TraitName(ModWeaponTrait trait) => trait.Title.Trim() is { Length: > 0 } title ? title : trait.Name;

    private static string NewWeaponName(ModWeapon weapon) => weapon.Name != "" ? weapon.Name : WeaponName(weapon.Descriptor);

    private static string WeaponName(string descriptor) => WeaponNames?.Invoke(descriptor) ?? Weapon.NameOf(descriptor);

    // ---- the Mods tab ----

    /// <summary>A mod's rule sets added, deleted or changed, and changes to its rules (which name the mod only).</summary>
    private static void RuleChanges(Mod old, Mod mod, List<NamedChange> changes)
    {
        // the Armory's own rule sets are made from its changes, named above
        List<ModPreset> wasSets = [.. old.Presets.Where(set => set.ArmoryPart is null)];
        List<ModPreset> nowSets = [.. mod.Presets.Where(set => set.ArmoryPart is null)];
        var wasNames = wasSets.Select(set => set.Name).ToHashSet(StringComparer.Ordinal);
        var nowNames = nowSets.Select(set => set.Name).ToHashSet(StringComparer.Ordinal);
        List<ModPreset> added = [.. nowSets.Where(set => !wasNames.Contains(set.Name))];
        List<ModPreset> deleted = [.. wasSets.Where(set => !nowNames.Contains(set.Name))];
        if (added.Count == 1 && deleted.Count == 1 && nowSets.IndexOf(added[0]) == wasSets.IndexOf(deleted[0]))
        {
            // renamed in place
            changes.Add(new(5, Texts.Get("Main.Change.RuleSetChanged", ("set", added[0].Name), ("mod", mod.Name))));
        }
        else
        {
            foreach (ModPreset set in added) changes.Add(new(5, Texts.Get("Main.Change.RuleSetAdded", ("set", set.Name), ("mod", mod.Name))));
            foreach (ModPreset set in deleted) changes.Add(new(5, Texts.Get("Main.Change.RuleSetDeleted", ("set", set.Name), ("mod", mod.Name))));
        }
        bool rules = false;
        foreach (ModPreset set in nowSets)
        {
            if (wasSets.FirstOrDefault(each => each.Name == set.Name) is not ModPreset before) continue;
            if (before.Group != set.Group) changes.Add(new(5, Texts.Get("Main.Change.RuleSetChanged", ("set", set.Name), ("mod", mod.Name))));
            if (!rules && before.RulesText() != set.RulesText()) rules = true;
        }
        if (!rules && !wasSets.Select(set => set.Name).SequenceEqual(nowSets.Select(set => set.Name)) && added.Count == 0 && deleted.Count == 0)
            changes.Add(new(5, Texts.Get("Main.Change.RuleSetsOrder", ("mod", mod.Name))));
        if (rules) changes.Add(new(6, Texts.Get("Main.Change.Rule", ("mod", mod.Name))));
    }

    /// <summary>Mods switched on or off, and the mods' order or groups.</summary>
    private static void StackChanges(string wasText, string nowText, List<string> gone, List<string> came, List<NamedChange> changes)
    {
        JsonObject was = JsonNode.Parse(wasText)?["stack"] as JsonObject ?? [], now = JsonNode.Parse(nowText)?["stack"] as JsonObject ?? [];
        HashSet<string> wasOn = Names(was["modsOn"]), nowOn = Names(now["modsOn"]);
        // a mod added or deleted brings its own line; its place in the lists is part of that
        var skip = gone.Concat(came).ToHashSet(StringComparer.Ordinal);
        if (was["modsOn"] is not null && now["modsOn"] is not null)
        {
            foreach (string name in nowOn.Where(name => !wasOn.Contains(name) && !skip.Contains(name)))
                changes.Add(new(5, Texts.Get("Main.Change.SwitchedOn", ("name", name))));
            foreach (string name in wasOn.Where(name => !nowOn.Contains(name) && !skip.Contains(name)))
                changes.Add(new(5, Texts.Get("Main.Change.SwitchedOff", ("name", name))));
        }
        List<string> wasOrder = [.. Ordered(was["modOrder"]).Where(name => !skip.Contains(name))];
        List<string> nowOrder = [.. Ordered(now["modOrder"]).Where(name => !skip.Contains(name))];
        bool orderChanged = wasOrder.Count > 0 && nowOrder.Count > 0 && !wasOrder.SequenceEqual(nowOrder);
        if (orderChanged) changes.Add(new(5, Texts.Get("Main.Change.ModsOrder")));
        else if (gone.Count + came.Count == 0
            && (!JsonNode.DeepEquals(was["modGroups"], now["modGroups"]) || !JsonNode.DeepEquals(was["modsOutOfGroup"], now["modsOutOfGroup"])))
            changes.Add(new(5, Texts.Get("Main.Change.ModsGroups")));
    }

    private static HashSet<string> Names(JsonNode? list) => [.. Ordered(list)];

    private static IEnumerable<string> Ordered(JsonNode? list) =>
        list is JsonArray names ? names.OfType<JsonValue>().Select(name => name.TryGetValue(out string? text) ? text : null).OfType<string>() : [];

    // ---- the file list ----

    /// <summary>Files added or taken out, the files' order, and a file's rule set, On tick or export folder.</summary>
    private static void FileChanges(UndoState before, UndoState after, Dictionary<string, Mod> was, Dictionary<string, Mod> now, List<NamedChange> changes)
    {
        var wasRows = before.Rows.ToDictionary(row => row.Entry.Id);
        var nowIds = after.Rows.Select(row => row.Entry.Id).ToHashSet();
        // one action can change many files at once (a folder's On tick): each kind is one change, with how many files
        void Add(List<string> names, string oneKey, string manyKey)
        {
            if (names.Count == 1) changes.Add(new(7, Texts.Get(oneKey, ("name", names[0]))));
            else if (names.Count > 1) changes.Add(new(7, Texts.Get(manyKey, ("count", Texts.Number(names.Count)))));
        }
        Add([.. after.Rows.Where(row => !wasRows.ContainsKey(row.Entry.Id)).Select(row => row.Entry.Name)], "Main.Change.Added", "Main.Change.FilesAdded");
        Add([.. before.Rows.Where(row => !nowIds.Contains(row.Entry.Id)).Select(row => row.Entry.Name)], "Main.Change.TakenOut", "Main.Change.FilesTakenOut");
        List<int> wasOrder = [.. before.Rows.Select(row => row.Entry.Id).Where(nowIds.Contains)];
        List<int> nowOrder = [.. after.Rows.Select(row => row.Entry.Id).Where(wasRows.ContainsKey)];
        if (!wasOrder.SequenceEqual(nowOrder)) changes.Add(new(7, Texts.Get("Main.Change.FilesOrder")));
        List<string> ticks = [], folders = [];
        foreach (UndoRow row in after.Rows)
        {
            if (!wasRows.TryGetValue(row.Entry.Id, out UndoRow? old)) continue;
            if (old.On != row.On) ticks.Add(row.Entry.Name);
            if (old.ExportFolder != row.ExportFolder) folders.Add(row.Entry.Name);
        }
        Add(ticks, "Main.Change.OnTick", "Main.Change.OnTicks");
        Add(folders, "Main.Change.ExportFolder", "Main.Change.ExportFolders");
        // a file's rule set: the files a rule set applies to
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, Mod mod) in now)
        {
            if (!was.TryGetValue(name, out Mod? old)) continue;
            foreach (ModPreset set in mod.Presets)
            {
                if (old.Presets.FirstOrDefault(each => each.Name == set.Name) is not ModPreset before2) continue;
                IEnumerable<string> one = before2.AppliesTo ?? [], other = set.AppliesTo ?? [];
                foreach (string file in one.Except(other, StringComparer.OrdinalIgnoreCase).Concat(other.Except(one, StringComparer.OrdinalIgnoreCase)))
                    files.Add(file);
            }
        }
        Add([.. files.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/').TrimEnd('/')) is { Length: > 0 } shortName ? shortName : file)],
            "Main.Change.FileRuleSet", "Main.Change.FileRuleSets");
    }
}
