using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using EasyNdf.App.Files;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.App.Text;

namespace EasyNdf.App;

/// <summary>
/// Undo and Redo (the HTML app's <c>hist*</c> functions). Everything kept in the mods (their presets and rules, and the
/// Armory's division changes), each mod's folders (the export folder its new files start with, and the WARNO mod folder
/// its UNITS.csv goes into), and the file list (which rows it has, in which order, and each row's preset, On checkbox
/// and export folder), is one state; each change files the state before it, and Undo puts a filed state back. Undo on
/// one tab can so take back a change made on another. A removed file row is kept whole in the history, so Undo brings it
/// back as it was. The open mod and the watermarks are not part of the state, as in the HTML app. The division changes
/// are: the Armory presets' rules are made from them, so putting back one without the other would part the two.
/// </summary>
public sealed partial class UndoHistory
{
    /// <summary>How many changes can be undone ("Undo steps", 60 unless set); older ones are forgotten.</summary>
    public static int MaximumSteps => int.TryParse(AppData.Current.Settings["undoSteps"]?.ToString(), out int steps) && steps > 0 ? steps : 60;

    private readonly AppData data;
    private readonly FileListModel files;
    private readonly List<UndoState> undoSteps = [];
    private readonly List<UndoState> redoSteps = [];
    private UndoState now;

    /// <summary>The mods' fingerprints (see <see cref="PrintOf"/>) as they are now, worked out again only after the mods change.</summary>
    private IReadOnlyList<string>? modsPrints;

    /// <summary>
    /// The mods as they were when <see cref="modsPrints"/> was worked out (see <see cref="ShapeOf"/>), to tell whether
    /// opening another mod came with a mod added or taken away; null when not known.
    /// </summary>
    private List<object?>? modsPrintsShape;

    /// <summary>While a filed state is put back, the changes that makes are not filed.</summary>
    private bool isPuttingBack;

    /// <summary>Set while one action is being filed: what it changes until the app next rests is one step.</summary>
    private bool isInOneAction;

    /// <summary>Set while the app changes the mods by itself (<see cref="WithoutStep"/>).</summary>
    private bool isTheAppsOwn;

    /// <summary>Starts with nothing to undo, from the mods and the file list as they are.</summary>
    public UndoHistory(AppData data, FileListModel files)
    {
        this.data = data;
        this.files = files;
        now = Here(null);
        marking = new RunOnceSoon(Mark);
        // Tuned for speed and memory: the rules of the mods nothing shows or runs yet are put away at once, as they were
        // just packed for the copies filed, rather than written out again at the first idle moment. Keep it that way
        // when tidying.
        HashSet<Mod> inUse = [.. Mods.ModStack.Running, data.OpenMod];
        foreach ((Mod mod, FiledMod filed) in data.Mods.Zip(now.Mods))
            if (!inUse.Contains(mod))
                foreach ((ModPreset ruleSet, ModPreset copy) in mod.Presets.Zip(filed.Copy.Presets)) ruleSet.PackRulesAs(copy);
    }

    /// <summary>Raised when <see cref="CanUndo"/> or <see cref="CanRedo"/> may have changed.</summary>
    public event Action? Changed;

    /// <summary>The mods as last filed: a copy of each, in the mods' order, with its rules put away. Only to be read.</summary>
    internal IEnumerable<Mod> FiledCopies => now.Mods.Select(mod => mod.Copy);

    /// <summary>Whether there is a change to undo.</summary>
    public bool CanUndo => undoSteps.Count > 0;

    /// <summary>Whether there is an undone change to redo.</summary>
    public bool CanRedo => redoSteps.Count > 0;

    /// <summary>
    /// Set while the rule window is open: its changes are not saved until Done, so nothing is filed meanwhile. Done
    /// files them as one step.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// The mods have changed: the next <see cref="Mark"/> compares them again. Tuned for speed: opening another mod
    /// keeps the mods' fingerprints rather than working them out again (see <see cref="ShapeOf"/>). Keep it that way when tidying.
    /// </summary>
    /// <param name="change">What changed. Opening another mod changes nothing in the mods themselves, so their fingerprints
    /// are kept: writing out every mod's rules again (some megabytes for a large mod) after each click on a mod took about
    /// a third of the click, with the memory it took to clean up. They are kept only while the mods are the same ones,
    /// holding as many rule sets, rules and changes as before (see <see cref="ShapeOf"/>), as a mod is opened just
    /// after it is added (New, Make Copy) without telling of the mod added.</param>
    public void ModsChanged(ModsChange change)
    {
        bool onlyOpened = change.OpenModChanged && !change.PresetsAdded && modsPrintsShape is not null && ShapeOf(data.Mods).SequenceEqual(modsPrintsShape);
        // Tuned for speed: working out every mod's fingerprint again took a third of a second with a large mod (some
        // 3,000 rules) beside the one changed. Only the one changed is worked out again; a change to the order alone
        // changes none. Keep it that way when tidying.
        if (onlyOpened || (change.OrderOnly && SameModsAsPrinted())) { }
        else if (change.Only is Mod changed && SameModsAsPrinted() && IndexOf(changed) is int at and >= 0)
        {
            List<string> prints = [.. modsPrints!];
            prints[at] = PrintOf(changed, ruleSetPrints[changed] = PrintsOf(changed));
            modsPrints = prints;
            modsPrintsShape = ShapeOf(data.Mods);
        }
        else modsPrints = null;
        Mark();
    }

    /// <summary>Whether the fingerprints kept are of these mods, in this order (none added, taken away or moved).</summary>
    private bool SameModsAsPrinted() =>
        modsPrints is not null && printedMods is not null && printedMods.Count == data.Mods.Count
        && printedMods.Zip(data.Mods).All(pair => ReferenceEquals(pair.First, pair.Second));

    /// <summary>The mods <see cref="modsPrints"/> are of, in order; null when not known (put back from Undo).</summary>
    private List<Mod>? printedMods;

    /// <summary>Where a mod is among the mods, or -1.</summary>
    private int IndexOf(Mod mod)
    {
        for (int i = 0; i < data.Mods.Count; i++) if (ReferenceEquals(data.Mods[i], mod)) return i;
        return -1;
    }

    /// <summary>
    /// <see cref="Mark"/> once for a burst of changes to the file list: comparing the whole list after each of a
    /// thousand files read took seconds. Undo and Redo mark first if one is waiting.
    /// </summary>
    public void MarkSoon() => marking.Ask();

    private readonly RunOnceSoon marking;

    /// <summary>
    /// Files the state before a change, if the mods or the file list differ from the last state filed (the HTML app's
    /// <c>histMark</c>). Call it after every change; nothing is filed when nothing changed.
    /// </summary>
    public void Mark()
    {
        if (isPuttingBack || IsPaused) return;
        // a change to a watermark is no step but part of the states that have the mod so: a deleted mod comes back with the one it had
        foreach (FiledMod last in now.Mods)
            if (data.ModStore.Find(last.Copy.Name) is Mod mod) last.Copy.Watermark = mod.Watermark;
        IReadOnlyList<string> modsNow = ModsPrintsNow();
        string foldersText = FoldersText(data);
        // most changes to the list are not the user's (a file read, a status shown): this check needs no copying
        bool sameMods = SamePrints(modsNow, now.ModPrints);
        if (sameMods && foldersText == now.FoldersText && RowsAreAsFiled()) return;
        List<UndoRow> rows = [.. files.Entries.Select(UndoRow.Of)];
        string rowsText = RowsText(rows);
        if (sameMods && foldersText == now.FoldersText && rowsText == now.RowsText) return;

        // the mods are copied only now that they are filed: a click that changes nothing copies nothing
        List<FiledMod> filed = File(data.Mods, modsNow, now);
        if (isTheAppsOwn)
        {
            // the states filed with a mod just as it was before have it as it is now: what was made again is the same for them
            Dictionary<string, FiledMod> filedNow = filed.ToDictionary(mod => mod.Copy.Name);
            Dictionary<string, FiledMod> madeAgain = now.Mods.Where(was => filedNow.TryGetValue(was.Copy.Name, out FiledMod? mod) && mod.Print != was.Print).ToDictionary(was => was.Print, was => filedNow[was.Copy.Name]);
            now = new UndoState(filed, rows, rowsText, foldersText);
            Replace(madeAgain);
            return;
        }
        // one action is one step, even when it saves in several parts
        if (!isInOneAction)
        {
            undoSteps.Add(now);
            while (undoSteps.Count > MaximumSteps) undoSteps.RemoveAt(0);
        }
        if (!isInOneAction)
        {
            isInOneAction = true;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => isInOneAction = false);
        }
        redoSteps.Clear();
        now = new UndoState(filed, rows, rowsText, foldersText);
        Changed?.Invoke();
    }

    /// <summary>
    /// A change the app makes to the mods by itself, such as the Armory rules of an earlier version made again: it is no
    /// step but part of the states that have the mod so. As a step, Undo took it back first, which left the mod with the earlier
    /// version's rules until the next change in the Armory, and one made after an Undo emptied Redo.
    /// </summary>
    public void WithoutStep(Action change)
    {
        // what the user did before it is a step of its own
        marking.RunIfAsked();
        Mark();
        isTheAppsOwn = true;
        try
        {
            change();
            Mark();
            // and which version made the rules, for every state that has a mod as it is now: one said to be older is looked over again each time it is put back
            Replace(now.Mods.Where(mod => mod.RulesMade != Mods.ArmoryRulesMade.Of(mod.Copy.Name)).ToDictionary(mod => mod.Print, mod => mod with { RulesMade = Mods.ArmoryRulesMade.Of(mod.Copy.Name) }));
        }
        finally { isTheAppsOwn = false; }
    }

    /// <summary>Puts other filed mods in place of those of these fingerprints, in every state.</summary>
    private void Replace(IReadOnlyDictionary<string, FiledMod> byPrint)
    {
        if (byPrint.Count == 0) return;
        now = now.With(byPrint);
        foreach (List<UndoState> steps in new[] { undoSteps, redoSteps })
            for (int i = 0; i < steps.Count; i++) steps[i] = steps[i].With(byPrint);
    }

    /// <summary>Undo: puts back the state before the last change.</summary>
    public UndoResult Undo()
    {
        marking.RunIfAsked();
        if (files.IsBusy) return new UndoResult(Texts.Get("Main.Undo.Busy"), IsDone: false);
        if (undoSteps.Count == 0) return new UndoResult(Texts.Get("Main.Undo.Nothing"), IsDone: false);
        UndoState was = now;
        redoSteps.Add(now);
        now = undoSteps[^1];
        undoSteps.RemoveAt(undoSteps.Count - 1);
        PutBack(now);
        OpenModChanged(was, now);
        // the message names the change, or where it was, since Undo on one tab can take back a change made on the other
        string undone = MessageFor(now, was, isUndo: true, WhereChanged(was, now) switch
        {
            ChangePlace.Armory => Texts.Get("Main.Undo.Armory"),
            ChangePlace.Rules => Texts.Get("Main.Undo.Rules"),
            _ => Texts.Get("Main.Undo.Files"),
        });
        SessionLog.Write("Undo", undone);
        return new UndoResult(undone, IsDone: true);
    }

    /// <summary>Redo: puts back the state an Undo took away.</summary>
    public UndoResult Redo()
    {
        marking.RunIfAsked();
        if (files.IsBusy) return new UndoResult(Texts.Get("Main.Undo.Busy"), IsDone: false);
        if (redoSteps.Count == 0) return new UndoResult(Texts.Get("Main.Redo.Nothing"), IsDone: false);
        UndoState was = now;
        undoSteps.Add(now);
        now = redoSteps[^1];
        redoSteps.RemoveAt(redoSteps.Count - 1);
        PutBack(now);
        OpenModChanged(was, now);
        string redone = MessageFor(was, now, isUndo: false, WhereChanged(was, now) switch
        {
            ChangePlace.Armory => Texts.Get("Main.Redo.Armory"),
            ChangePlace.Rules => Texts.Get("Main.Redo.Rules"),
            _ => Texts.Get("Main.Redo.Files"),
        });
        SessionLog.Write("Redo", redone);
        return new UndoResult(redone, IsDone: true);
    }

    /// <summary>
    /// Opens the mod whose change Undo or Redo just took back or put back, when another mod is open: a change made in
    /// mod A, then mod B opened, is undone with mod A shown again, so the change can be seen going.
    /// </summary>
    private void OpenModChanged(UndoState one, UndoState other)
    {
        Dictionary<string, string> before = PrintByMod(one), after = PrintByMod(other);
        string? changed = after.Keys.FirstOrDefault(name => before.TryGetValue(name, out string? print) && print != after[name]);
        if (changed is null || changed == data.OpenMod.Name || data.ModStore.Find(changed) is not Mod mod) return;
        data.Open(mod);
    }

    /// <summary>A state's mods' fingerprints (see <see cref="PrintOf"/>), by the mod's name.</summary>
    private static Dictionary<string, string> PrintByMod(UndoState state)
    {
        var byMod = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (FiledMod mod in state.Mods) byMod[mod.Copy.Name] = mod.Print;
        return byMod;
    }

    /// <summary>Where a change was made, for the message saying what Undo or Redo did.</summary>
    private enum ChangePlace { Files, Rules, Armory }

    /// <summary>
    /// Where the change between two states was: the Armory for a division change or a unit added (which change the
    /// Armory presets too), the Rules tab for another change to the mods, else the file list (a mod's folders are set
    /// from it).
    /// </summary>
    private static ChangePlace WhereChanged(UndoState one, UndoState other)
    {
        if (ArmoryPart(one.Mods) != ArmoryPart(other.Mods)) return ChangePlace.Armory;
        if (!SamePrints(one.ModPrints, other.ModPrints) || StackPart(one.FoldersText) != StackPart(other.FoldersText)) return ChangePlace.Rules;
        return ChangePlace.Files;
    }

    /// <summary>The mods' order and which are on, from a <see cref="FoldersText"/>.</summary>
    private static string StackPart(string foldersText) => JsonNode.Parse(foldersText)?["stack"]?.ToJsonString() ?? "";

    /// <summary>The filed mods' division changes, units added and unit changes, with the mods they are in.</summary>
    private static string ArmoryPart(IEnumerable<FiledMod> mods)
    {
        // each line with its mod's name, so adding or renaming a mod without divisions or units is not an Armory change
        var part = new StringBuilder();
        foreach (Mod mod in mods.Select(filed => filed.Copy))
        {
            foreach (Data.Divisions.ModDivision division in mod.Divisions)
                part.Append(mod.Name).Append("|division ").Append(division.ToJson().ToJsonString()).Append('\n');
            foreach (Data.Units.ModUnit unit in mod.Units)
                part.Append(mod.Name).Append("|unit ").Append(unit.ToJson().ToJsonString()).Append('\n');
            foreach (Data.Units.UnitEdit edit in mod.UnitEdits)
                part.Append(mod.Name).Append("|unit edit ").Append(edit.ToJson().ToJsonString()).Append('\n');
        }
        return part.ToString();
    }

    /// <summary>
    /// A change was taken back by hand (Cancel on a rule just added takes the rule away again): when the mods and the
    /// file list are as the last step filed them, that step is let go of, so Undo does not bring the change back. Nothing
    /// happens otherwise.
    /// </summary>
    public void TakeBackLastStep()
    {
        if (undoSteps.Count == 0 || isPuttingBack) return;
        UndoState last = undoSteps[^1];
        List<UndoRow> rows = [.. files.Entries.Select(UndoRow.Of)];
        if (!SamePrints(ModsPrintsNow(), last.ModPrints) || FoldersText(data) != last.FoldersText || RowsText(rows) != last.RowsText) return;
        undoSteps.RemoveAt(undoSteps.Count - 1);
        now = last;
        isInOneAction = false;
        Changed?.Invoke();
    }

    /// <summary>Forgets every change, after "Clear all data": there is nothing to undo.</summary>
    public void Forget()
    {
        undoSteps.Clear();
        redoSteps.Clear();
        // the next change is a step of its own, even within the moment of the last one
        isInOneAction = false;
        modsPrints = null;
        modsPrintsShape = null;
        now = Here(now);
        Changed?.Invoke();
    }

    /// <summary>The state as it is now.</summary>
    /// <param name="before">The state filed before, whose packed rules can be shared; null for none, as the app starts.</param>
    private UndoState Here(UndoState? before)
    {
        List<FiledMod> filed;
        if (before is null)
        {
            // Tuned for speed: the rules are packed first, and their fingerprints are those of the packed ones, so each
            // rule set is written out once, not twice, before the window opens. Keep it that way when tidying.
            filed = [.. data.Mods.Select(mod => mod.DeepCopy(packRules: true)).Zip(data.Mods, (copy, mod) => new FiledMod(copy, PrintOf(mod, PrintsOf(copy)), Mods.ArmoryRulesMade.Of(mod.Name)))];
            TakePrints([.. filed.Select(mod => mod.Print)], [.. filed.Select(mod => PrintsOf(mod.Copy))]);
        }
        else
        {
            IReadOnlyList<string> modsNow = ModsPrintsNow();
            filed = File(data.Mods, modsNow, before);
        }
        List<UndoRow> rows = [.. files.Entries.Select(UndoRow.Of)];
        return new UndoState(filed, rows, RowsText(rows), FoldersText(data));
    }

    /// <summary>Keeps the mods' fingerprints as they are now, and each of their rule sets'.</summary>
    private void TakePrints(IReadOnlyList<string> prints, IEnumerable<byte[][]> ofRuleSets)
    {
        modsPrints = prints;
        modsPrintsShape = ShapeOf(data.Mods);
        printedMods = [.. data.Mods];
        ruleSetPrints.Clear();
        foreach ((Mod mod, byte[][] each) in data.Mods.Zip(ofRuleSets)) ruleSetPrints[mod] = each;
    }

    /// <summary>The fingerprints of each mod's rule sets' rules, as <see cref="modsPrints"/> was worked out from them.</summary>
    private readonly Dictionary<Mod, byte[][]> ruleSetPrints = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Puts a filed state back (the HTML app's <c>histApply</c>). The mods get copies of the filed ones, their rules put
    /// away as the history's own are, until something reads them: rules put away never change, so the two can share them.
    /// Tuned for speed: unpacking every rule set of every mod took a second with large mods. Keep it that way when tidying.
    /// A mod that comes back is opened; when the open mod is gone, the first one is.
    /// </summary>
    private void PutBack(UndoState state)
    {
        isPuttingBack = true;
        try
        {
            var hadMods = data.Mods.Select(m => m.Name).ToHashSet();
            List<Mod> mods = [.. state.Mods.Select(m => m.Copy.DeepCopy(packRules: true))];
            // the watermarks stay as they are now, as in the HTML app
            foreach (Mod mod in mods)
                if (data.ModStore.Find(mod.Name) is Mod current) mod.Watermark = current.Watermark;
            foreach ((Mod mod, string problem) in data.ModStore.Restore(mods)) data.SaveOnceMore(mod, problem);

            PutFoldersBack(state.FoldersText);
            // rules an earlier version made are due to be made again once more
            foreach (FiledMod mod in state.Mods) Mods.ArmoryRulesMade.PutBack(mod.Copy.Name, mod.RulesMade);
            string? cameBack = data.Mods.Select(m => m.Name).FirstOrDefault(name => !hadMods.Contains(name));
            if (cameBack is not null) data.State["openMod"] = cameBack;
            else if (data.ModStore.Find((string?)data.State["openMod"] ?? "") is null) data.State["openMod"] = data.Mods[0].Name;
            data.SaveState();

            files.PutBack([.. state.Rows.Select(row => row.ToSaved())]);
            modsPrints = state.ModPrints;
            modsPrintsShape = null;
            printedMods = null;
            ruleSetPrints.Clear();
            // not as another mod opened: the rows keep the presets they had
            data.TellModsChanged(new ModsChange(PutBack: true));
        }
        finally
        {
            isPuttingBack = false;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Each mod's folders as one text, to tell whether they changed and to put them back: the folder its new files
    /// start with ("exportFolders") and the WARNO mod folder its UNITS.csv goes into ("gameMods"), both kept by mod name;
    /// and the mods' order on the Mods tab and which of them are on (<see cref="Mods.ModStack"/>).
    /// </summary>
    private static string FoldersText(AppData data) => new JsonObject
    {
        ["exportFolders"] = data.State["exportFolders"]?.DeepClone(),
        ["gameMods"] = data.State["gameMods"]?.DeepClone(),
        // the mods' order and which are on, which change what an export writes
        ["stack"] = Mods.ModStack.Saved(),
    }.ToJsonString();

    /// <summary>Puts each mod's folders back as filed (see <see cref="FoldersText"/>).</summary>
    private void PutFoldersBack(string foldersText)
    {
        if (JsonNode.Parse(foldersText) is not JsonObject folders) return;
        data.State["exportFolders"] = folders["exportFolders"]?.DeepClone();
        data.State["gameMods"] = folders["gameMods"]?.DeepClone();
        if (folders["stack"] is JsonObject stack) Mods.ModStack.PutBack(stack);
    }

    /// <summary>The mods' fingerprints (see <see cref="PrintOf"/>), worked out again when the mods have changed since.</summary>
    private IReadOnlyList<string> ModsPrintsNow()
    {
        if (modsPrints is null)
        {
            // Tuned for speed: every mod's rule sets at once, on several cores, as the window waits for it as the app
            // starts. Keep it that way when tidying.
            ModPreset[] ruleSets = [.. data.Mods.SelectMany(mod => mod.Presets)];
            var ofRuleSet = new byte[ruleSets.Length][];
            ModPreset.ForEach(ruleSets, i => ofRuleSet[i] = ruleSets[i].RulesPrint());
            var byMod = new List<byte[][]>(data.Mods.Count);
            int first = 0;
            foreach (Mod mod in data.Mods)
            {
                byMod.Add(ofRuleSet[first..(first + mod.Presets.Count)]);
                first += mod.Presets.Count;
            }
            TakePrints([.. data.Mods.Zip(byMod, (mod, each) => PrintOf(mod, each))], byMod);
        }
        return modsPrints!;
    }

    /// <summary>
    /// What the mods are made of, without their contents: each mod, its name and game, and each of its lists (rule
    /// sets, each with its rules and files; division, unit and weapon changes) with how many it holds. The same shape
    /// means no mod was added, taken away or put back from Undo.
    /// </summary>
    private static List<object?> ShapeOf(IEnumerable<Mod> mods)
    {
        var shape = new List<object?>();
        foreach (Mod mod in mods)
        {
            shape.AddRange([mod, mod.Name, mod.Game, mod.ArmoryFirst, mod.Presets, mod.Presets.Count, string.Join("|", mod.PresetGroups.Select(group => group.Name))]);
            foreach (ModPreset preset in mod.Presets)
                // the version and count rather than the rules themselves: reading them would unpack every rule set put away
                shape.AddRange([preset, preset.Name, preset.RulesVersion, preset.RuleCount, preset.AppliesTo, preset.AppliesTo?.Count, preset.Group]);
            shape.AddRange([mod.Divisions, mod.Divisions.Count, mod.Units, mod.Units.Count, mod.UnitEdits, mod.UnitEdits.Count,
                mod.WeaponEdits, mod.WeaponEdits.Count, mod.Weapons, mod.Weapons.Count, mod.WeaponTraits, mod.WeaponTraits.Count,
                mod.EffectEdits, mod.EffectEdits.Count]);
        }
        return shape;
    }

    /// <summary>
    /// A fingerprint of a mod's name, game, presets, their groups, rules, division, unit and weapon changes, to tell whether it changed.
    /// Tuned for memory: each state's mods were compared by their whole text, held unpacked for the state now even with
    /// nothing to undo: some 90 MB for mods of 65 MB on disk. A fingerprint takes a few bytes, and no such text is ever
    /// put together. Keep it that way when tidying.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="ofRuleSets">Each of its rule sets' fingerprint of its rules (<see cref="ModPreset.RulesPrint"/>).</param>
    private static string PrintOf(Mod mod, byte[][] ofRuleSets)
    {
        using var print = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string text) => print.AppendData(MemoryMarshal.AsBytes(text.AsSpan()));
        Add("mod " + mod.Name + "\n");
        Add("game " + mod.Game.Id + "\n");
        for (int i = 0; i < mod.Presets.Count; i++)
        {
            ModPreset preset = mod.Presets[i];
            Add("preset " + preset.Name + "\n");
            print.AppendData(ofRuleSets[i]);
            Add("\napplies to " + (preset.AppliesTo is null ? "-" : string.Join("|", preset.AppliesTo)) + "\n");
            Add("in group " + (preset.Group is null ? "-" : "|" + preset.Group) + "\n");
        }
        // the groups in their order, as rule sets run in it, but not which are folded: a fold is no step. What is left out
        // here is no step either, and an Undo of an earlier change would take it along, for good
        foreach (PresetGroup group in mod.PresetGroups) Add("group " + group.Name + "\n");
        Add("armory first " + mod.ArmoryFirst + "\n");
        Add("tab order " + (mod.TabOrder is null ? "-" : string.Join("|", mod.TabOrder)) + "\n");
        foreach (Data.Divisions.ModTab tab in mod.Tabs) Add("tab " + tab.ToJson().ToJsonString() + "\n");
        foreach (Data.Divisions.ModNation nation in mod.Nations) Add("nation " + nation.ToJson().ToJsonString() + "\n");
        foreach (Data.Units.ModSpecialty specialty in mod.Specialties) Add("specialty " + specialty.ToJson().ToJsonString() + "\n");
        foreach (Data.Units.ModAbility ability in mod.Abilities) Add("ability " + ability.ToJson().ToJsonString() + "\n");
        foreach (Data.Units.EffectEdit edit in mod.EffectEdits) Add("effect edit " + edit.ToJson().ToJsonString() + "\n");
        foreach (Data.Weapons.ModWeaponTrait trait in mod.WeaponTraits) Add("weapon trait " + trait.ToJson().ToJsonString() + "\n");
        foreach (Data.Divisions.ModDivision division in mod.Divisions) Add("division " + division.ToJson().ToJsonString() + "\n");
        foreach (Data.Units.ModUnit unit in mod.Units) Add("unit " + unit.ToJson().ToJsonString() + "\n");
        foreach (Data.Units.UnitEdit edit in mod.UnitEdits) Add("unit edit " + edit.ToJson().ToJsonString() + "\n");
        foreach (Data.Weapons.WeaponEdit edit in mod.WeaponEdits) Add("weapon edit " + edit.ToJson().ToJsonString() + "\n");
        foreach (Data.Weapons.ModWeapon weapon in mod.Weapons) Add("weapon " + weapon.ToJson().ToJsonString() + "\n");
        return Convert.ToHexString(print.GetHashAndReset());
    }

    /// <summary>The fingerprint of each of a mod's rule sets' rules, worked out on several cores.</summary>
    private static byte[][] PrintsOf(Mod mod)
    {
        var prints = new byte[mod.Presets.Count][];
        ModPreset.ForEach(mod.Presets, i => prints[i] = mod.Presets[i].RulesPrint());
        return prints;
    }

    /// <summary>
    /// Whether the file list is still as last filed: the same rows in the same order, each with the same On box and
    /// export folder.
    /// </summary>
    private bool RowsAreAsFiled()
    {
        IReadOnlyList<FileEntry> entries = files.Entries;
        IReadOnlyList<UndoRow> filed = now.Rows;
        if (entries.Count != filed.Count) return false;
        for (int i = 0; i < filed.Count; i++)
        {
            FileEntry entry = entries[i];
            UndoRow row = filed[i];
            if (!ReferenceEquals(entry, row.Entry) || entry.On != row.On || entry.ExportFolder != row.ExportFolder)
                return false;
        }
        return true;
    }

    /// <summary>The file rows as one text, to tell whether they changed.</summary>
    private static string RowsText(IEnumerable<UndoRow> rows) =>
        string.Join("\n", rows.Select(r => r.Entry.Id + "|" + (r.On ? 1 : 0) + "|" + r.ExportFolder));

    /// <summary>Whether two lists of the mods' fingerprints are the same.</summary>
    private static bool SamePrints(IReadOnlyList<string> one, IReadOnlyList<string> other) =>
        ReferenceEquals(one, other) || one.Count == other.Count && one.Zip(other).All(pair => pair.First == pair.Second);

    /// <summary>
    /// The mods as filed: copies with their rules packed. Tuned for speed and memory: each step kept every mod as JSON
    /// objects, some hundreds of MB a step for a mod of 8,000 rules (WARNO ACTUAL); packed, a few MB. A mod as it was in
    /// the state before shares that state's packed rules, and in a mod that changed, each rule set that did not: a change
    /// to one rule set packs that one only. Keep it that way when tidying.
    /// </summary>
    /// <param name="mods">The mods now.</param>
    /// <param name="prints">Their fingerprints (see <see cref="PrintOf"/>).</param>
    /// <param name="before">The state filed before, whose packed mods can be shared; null for none.</param>
    private List<FiledMod> File(IReadOnlyList<Mod> mods, IReadOnlyList<string> prints, UndoState? before)
    {
        var earlier = new Dictionary<string, FiledMod>(StringComparer.Ordinal);
        if (before is not null)
            foreach (FiledMod mod in before.Mods) earlier[mod.Copy.Name] = mod;
        var filed = new List<FiledMod>(mods.Count);
        for (int i = 0; i < mods.Count; i++)
        {
            ModPreset?[]? same = null;
            if (earlier.TryGetValue(mods[i].Name, out FiledMod? was))
                same = was.Print == prints[i] ? [.. was.Copy.Presets] : SameRules(mods[i], was.Copy);
            filed.Add(new FiledMod(mods[i].DeepCopy(packRules: true, sameRulesAs: same), prints[i], Mods.ArmoryRulesMade.Of(mods[i].Name)));
        }
        return filed;
    }

    /// <summary>
    /// For each of a changed mod's rule sets, the one filed before that holds the same rules, told by their
    /// fingerprints; null for one whose rules changed. None when the fingerprints of its rule sets are not known.
    /// </summary>
    private ModPreset?[]? SameRules(Mod mod, Mod filed)
    {
        if (!ruleSetPrints.TryGetValue(mod, out byte[][]? prints) || prints.Length != mod.Presets.Count) return null;
        var byPrint = new Dictionary<string, ModPreset>(StringComparer.Ordinal);
        foreach (ModPreset ruleSet in filed.Presets) byPrint.TryAdd(Convert.ToHexString(ruleSet.RulesPrint()), ruleSet);
        return [.. prints.Select(print => byPrint.GetValueOrDefault(Convert.ToHexString(print)))];
    }

    /// <summary>A mod as filed: a copy with its rules packed, its fingerprint (see <see cref="PrintOf"/>), and which version of the app had made its Armory rules (<see cref="Mods.ArmoryRulesMade"/>).</summary>
    private sealed record FiledMod(Mod Copy, string Print, string? RulesMade);

    /// <summary>One filed state: the mods (packed copies), the file rows, the mods' folders, and what compares them.</summary>
    private sealed class UndoState(IReadOnlyList<FiledMod> mods, IReadOnlyList<UndoRow> rows, string rowsText, string foldersText)
    {
        public IReadOnlyList<FiledMod> Mods => mods;

        /// <summary>Each mod's fingerprint (see <see cref="PrintOf"/>), in the mods' order.</summary>
        public IReadOnlyList<string> ModPrints { get; } = [.. mods.Select(mod => mod.Print)];

        public IReadOnlyList<UndoRow> Rows => rows;

        public string RowsText => rowsText;

        public string FoldersText => foldersText;

        /// <summary>This state with other mods in place of those of these fingerprints; itself when it has none of them.</summary>
        public UndoState With(IReadOnlyDictionary<string, FiledMod> byPrint) => !mods.Any(mod => byPrint.ContainsKey(mod.Print)) ? this
            : new UndoState([.. mods.Select(mod => byPrint.GetValueOrDefault(mod.Print) ?? mod)], rows, rowsText, foldersText);
    }

    /// <summary>
    /// About how much memory the history takes, for the usage readout: the packed rules of each step's mods (counted once
    /// where steps share them), and the texts the file rows are compared by. The copies' division, unit and weapon changes are left out: they are small beside the rules.
    /// </summary>
    public long AboutBytes()
    {
        var counted = new HashSet<object>(ReferenceEqualityComparer.Instance);
        long bytes = 0;
        foreach (UndoState state in undoSteps.Concat(redoSteps).Append(now))
        {
            foreach (FiledMod mod in state.Mods)
            {
                foreach (ModPreset preset in mod.Copy.Presets)
                    if (preset.PackedRules is PackedBytes packed && counted.Add(packed)) bytes += packed.PackedLength;
            }
            if (counted.Add(state.RowsText)) bytes += 2L * state.RowsText.Length;
        }
        return bytes;
    }

    /// <summary>A file row as filed: the row, its On box and its export folder.</summary>
    private sealed record UndoRow(FileEntry Entry, bool On, string? ExportFolder)
    {
        /// <summary>The row as it is now.</summary>
        public static UndoRow Of(FileEntry entry) => new(entry, entry.On, entry.ExportFolder);

        /// <summary>The row as it was filed, for the file list to put back.</summary>
        public SavedFileRow ToSaved() => new(Entry, On, ExportFolder);
    }
}

/// <summary>What Undo or Redo did.</summary>
/// <param name="Message">What to tell the user, such as "Undone: a change to the file list." or "Nothing to undo."</param>
/// <param name="IsDone">Whether a change was undone or redone.</param>
public sealed record UndoResult(string Message, bool IsDone);
