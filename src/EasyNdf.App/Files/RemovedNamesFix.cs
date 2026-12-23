using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Engine.Editing;

namespace EasyNdf.App.Files;

/// <summary>
/// Fix for This WARNO Version: takes the value names WARNO no longer has (<see cref="RemovedNames"/>) out of the rules
/// of the mods that write them, after the export found them. Each Add rule's text loses the "Name = value" lines in
/// the brackets of the class that lost the name, and each Edit rule its "Add Property" actions of such a name. An
/// object of a removed class, and a name in an Armory rule, are only listed, to be taken out by hand. A backup of
/// each mod is saved first, and Undo puts it back.
/// </summary>
internal static class RemovedNamesFix
{
    /// <summary>The names the game no longer has, as the export that found them read them, for each file it found them in.</summary>
    private static readonly ConditionalWeakTable<FileEntry, RemovedSet> removedOf = new();

    /// <summary>Keeps what the export read as removed for a file, for the popup to take out.</summary>
    public static void Remember(FileEntry entry, RemovedSet removed) => removedOf.AddOrUpdate(entry, removed);

    /// <summary>A rule to change: its new text, or the actions to take out, and the lines that go.</summary>
    private sealed class RuleFix(JsonObject rule, string name)
    {
        public JsonObject Rule { get; } = rule;
        public string Name { get; } = name;
        public string? NewText { get; set; }
        public SortedSet<int> Actions { get; } = [];
        public List<string> Lines { get; } = [];
    }

    private sealed class RuleSetFix(ModPreset ruleSet)
    {
        public ModPreset RuleSet { get; } = ruleSet;
        public List<RuleFix> Rules { get; } = [];
    }

    private sealed class ModFix(Mod mod)
    {
        public Mod Mod { get; } = mod;
        public List<RuleSetFix> RuleSets { get; } = [];
        public List<string> ByHand { get; } = [];
        public int LineCount => RuleSets.Sum(set => set.Rules.Sum(rule => rule.Lines.Count));
        public int RuleCount => RuleSets.Sum(set => set.Rules.Count);
        public bool Ticked { get; set; } = true;
    }

    /// <summary>What would be taken out of each mod, for the files the last WARNO run found names the game no longer has in.</summary>
    private static List<ModFix> Plan(IEnumerable<FileEntry> entries)
    {
        var mods = new List<ModFix>();
        var seen = new HashSet<JsonObject>(ReferenceEqualityComparer.Instance);
        var fixes = new Dictionary<JsonObject, RuleFix>(ReferenceEqualityComparer.Instance);
        foreach (FileEntry entry in entries)
        {
            if (entry.RemovedNames is not { Count: > 0 } found || !removedOf.TryGetValue(entry, out RemovedSet? removed)) continue;
            HashSet<string> foundNames = [.. found.Select(name => name.Name)];
            foreach (FileRunner.ModRules part in FileRunner.StackFor(entry))
            {
                ModFix mod = mods.FirstOrDefault(each => ReferenceEquals(each.Mod, part.Mod)) ?? new ModFix(part.Mod);
                foreach (ModPreset ruleSet in part.RuleSets)
                {
                    RuleSetFix set = mod.RuleSets.FirstOrDefault(each => ReferenceEquals(each.RuleSet, ruleSet)) ?? new RuleSetFix(ruleSet);
                    foreach (JsonObject rule in ruleSet.Rules.OfType<JsonObject>())
                    {
                        if (!seen.Add(rule) || rule["Enabled"] is JsonValue on && on.TryGetValue(out bool isOn) && !isOn) continue;
                        if (FixFor(rule, removed, foundNames, mod.ByHand) is RuleFix fix)
                        {
                            fixes[rule] = fix;
                            set.Rules.Add(fix);
                        }
                    }
                    if (set.Rules.Count > 0 && !mod.RuleSets.Contains(set)) mod.RuleSets.Add(set);
                }
                // the Armory's rules are made again from its changes on each run: a name in one is for a hand to take out
                for (int at = part.ArmoryStart; at < part.ArmoryStart + part.ArmoryRules && at < part.Rules.Count; at++)
                    if (part.Rules[at] is JsonObject armory && FixFor(armory, removed, foundNames, mod.ByHand) is RuleFix inArmory)
                        mod.ByHand.Add(Texts.Get("Files.Fix.InArmory", ("rule", inArmory.Name)) + ": " + string.Join(", ", inArmory.Lines.Distinct()));
                if ((mod.RuleSets.Count > 0 || mod.ByHand.Count > 0) && !mods.Contains(mod)) mods.Add(mod);
            }
        }
        foreach (ModFix mod in mods)
        {
            List<string> distinct = [.. mod.ByHand.Distinct()];
            mod.ByHand.Clear();
            mod.ByHand.AddRange(distinct);
        }
        return mods;
    }

    /// <summary>What would be taken out of a rule: lines of its text, and its Add Property actions of a removed name; null for nothing.</summary>
    private static RuleFix? FixFor(JsonObject rule, RemovedSet removed, IReadOnlySet<string> foundNames, List<string> byHand)
    {
        var fix = new RuleFix(rule, (string?)rule["Name"] is { Length: > 0 } name ? name : "(unnamed)");
        if (rule["Params"]?["Text"] is JsonValue textValue && textValue.TryGetValue(out string? text) && text is not null)
        {
            TakenOut taken = RemovedLines.TakeOut(text, removed);
            if (taken.Lines.Count > 0)
            {
                fix.NewText = taken.Text;
                fix.Lines.AddRange(taken.Lines);
            }
            byHand.AddRange(taken.ByHand.Select(each => fix.Name + ": " + each));
        }
        if (rule["Actions"] is JsonArray actions)
            for (int at = 0; at < actions.Count; at++)
            {
                if (actions[at] is not JsonObject action) continue;
                string? target = (string?)action["CustomTarget"] is { Length: > 0 } custom && action["ManualOverride"] is JsonValue manual && manual.TryGetValue(out bool isManual) && isManual
                    ? custom : (string?)action["Target"];
                if (!RemovedLines.WritesRemoved(target, (string?)action["Operator"], foundNames)) continue;
                fix.Actions.Add(at);
                fix.Lines.Add(target + " = " + action["Value"]?.ToString());
            }
        return fix.Lines.Count > 0 ? fix : null;
    }

    /// <summary>
    /// After a Preview or Export that found names the game no longer has: a popup says mod generation would stop on them
    /// (and, when the export was to generate the mod, that it was not generated), with Fix for This WARNO Version…, which
    /// opens <see cref="Open"/>. Nothing when the run found none.
    /// </summary>
    /// <returns>Whether names were found, so generating is skipped.</returns>
    public static async Task<bool> AskAfterRun(MessageOverlay messages, IEnumerable<FileEntry> entries, bool generateAsked, bool stopped)
    {
        List<FileEntry> found = [.. entries.Where(entry => entry.RemovedNames is { Count: > 0 })];
        if (found.Count == 0) return false;
        int count = found.Sum(entry => entry.RemovedNames!.Count);
        string message = Texts.Count("Files.Run.RemovedNames.Ask", count, ("count", FileStatus.Count(count)),
            ("first", FileRunner.RemovedLine(found[0].RemovedNames![0])));
        if (stopped) message += "\n\n" + Texts.Get("Files.Run.RemovedNames.NothingExported");
        else if (generateAsked) message += "\n\n" + Texts.Get("Files.Run.RemovedNames.NotGenerated");
        DialogAnswer answer = await messages.Ask(message, new DialogOptions
        {
            Icon = DialogIcon.Error,
            Title = Texts.Get("Files.Run.RemovedNames.Title"),
            Ok = Texts.Get("Files.Run.RemovedNames.Fix"),
            Cancel = Texts.Get("Files.Run.RemovedNames.Close"),
        });
        if (answer.Choice == DialogChoice.Ok) await Open(messages, found);
        return true;
    }

    /// <summary>
    /// The popup: per mod, rule set and rule, the lines that would go, struck through, with a tick per mod; Take Out
    /// backs up the ticked mods and takes the lines out.
    /// </summary>
    public static async Task Open(MessageOverlay messages, IEnumerable<FileEntry> entries)
    {
        List<ModFix> mods = Plan(entries);
        if (mods.Count == 0)
        {
            await messages.Tell(Texts.Get("Files.Fix.Nothing"), DialogIcon.Error);
            return;
        }
        bool any = mods.Any(mod => mod.LineCount > 0);
        DialogAnswer answer = await messages.Ask(Texts.Get(any ? "Files.Fix.Ask" : "Files.Fix.OnlyByHand"), new DialogOptions
        {
            Icon = DialogIcon.Warning,
            Ok = any ? Texts.Get("Files.Fix.TakeOut") : new DialogOptions().Ok,
            Cancel = Texts.Get("Common.Cancel"),
            InfoOnly = !any,
            Extra = List(mods),
        });
        if (!any || answer.Choice != DialogChoice.Ok) return;
        foreach (ModFix mod in mods.Where(mod => mod.Ticked && mod.LineCount > 0)) TakeOut(mod);
    }

    /// <summary>The backups' folder: Backups beside the Mods folder, as the app keeps no backups of single mods elsewhere.</summary>
    private static string BackupFolder => Path.Combine(AppData.Current.Folders!.Root, "Backups");

    /// <summary>Saves a copy of a mod in the backups' folder, named after it and the time; returns its path. A folder that can't be written to throws.</summary>
    public static string BackUp(Mod mod)
    {
        string backup = Path.Combine(BackupFolder, SafeName(mod.Name) + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".mod.json");
        Directory.CreateDirectory(BackupFolder);
        File.WriteAllText(backup, ModFiles.StoredText(mod));
        return backup;
    }

    /// <summary>Backs up a mod, takes its lines out, saves it, and says so with Undo.</summary>
    private static void TakeOut(ModFix fix)
    {
        Mod mod = fix.Mod;
        string backup;
        try { backup = BackUp(mod); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notices.Say(Texts.Get("Files.Fix.NotBackedUp", ("mod", mod.Name), ("reason", error.Message)), NoticeKind.Problem);
            return;
        }
        foreach (RuleFix rule in fix.RuleSets.SelectMany(set => set.Rules))
        {
            if (rule.NewText is string text && rule.Rule["Params"] is JsonObject parameters) parameters["Text"] = text;
            if (rule.Rule["Actions"] is JsonArray actions)
                foreach (int at in rule.Actions.Reverse()) actions.RemoveAt(at);
        }
        AppData.Current.Save(mod);
        SessionLog.Write("Mods", $"Fix for This WARNO Version: took {fix.LineCount} lines out of {fix.RuleCount} rules in {mod.Name}; backup {backup}");
        Notices.Say(Texts.Get("Files.Fix.Done", ("lines", Texts.Count("Files.Fix.Lines", fix.LineCount, ("count", FileStatus.Count(fix.LineCount)))),
            ("rules", Texts.Count("Files.Fix.Rules", fix.RuleCount, ("count", FileStatus.Count(fix.RuleCount)))), ("mod", mod.Name), ("file", backup)),
            NoticeKind.Done, new NoticeAction(Texts.Get("Files.Fix.Undo"), () => Undo(mod, backup)));
    }

    /// <summary>Undo: the mod's rule sets as the backup has them.</summary>
    private static void Undo(Mod mod, string backup)
    {
        try
        {
            Mod? saved = ModFiles.Read(File.ReadAllBytes(backup), Path.GetFileName(backup)).FirstOrDefault();
            if (saved is null) throw new IOException(backup);
            foreach (ModPreset ruleSet in mod.Presets)
                if (saved.Presets.FirstOrDefault(each => each.Name == ruleSet.Name) is ModPreset before)
                    ruleSet.Rules = (JsonArray)before.Rules.DeepClone();
            AppData.Current.Save(mod);
            Notices.Say(Texts.Get("Files.Fix.Undone", ("mod", mod.Name)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ModFileException)
        {
            Notices.Say(Texts.Get("Files.Fix.NotUndone", ("reason", error.Message)), NoticeKind.Problem);
        }
    }

    private static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    // ---- the popup's list ----

    /// <summary>Lines shown for one rule before "and N more", so a mod with thousands opens at once.</summary>
    private const int MostLinesShown = 40;

    private static FrameworkElement List(List<ModFix> mods)
    {
        var rows = new StackPanel();
        foreach (ModFix mod in mods)
        {
            if (rows.Children.Count > 0) rows.Children.Add(Separator());
            var body = new StackPanel { Margin = new Thickness(20, 2, 0, 0) };
            // every mod starts folded; a plain arrow before the tick, as in a tree, opens it
            var fold = new TextBlock { Text = "▶", FontSize = 10, Width = 16, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
            fold.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            var tick = new CheckBox { Style = (Style)Application.Current.FindResource("Tick"), IsChecked = mod.LineCount > 0, IsEnabled = mod.LineCount > 0, VerticalAlignment = VerticalAlignment.Center };
            tick.Checked += (_, _) => mod.Ticked = true;
            tick.Unchecked += (_, _) => mod.Ticked = false;
            mod.Ticked = mod.LineCount > 0;
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(fold);
            head.Children.Add(tick);
            var modName = new TextBlock { Text = mod.Mod.Name, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0), Cursor = Cursors.Hand };
            head.Children.Add(modName);
            string counts = mod.RuleCount > 1
                ? Texts.Count("Files.Fix.Rules", mod.RuleCount, ("count", FileStatus.Count(mod.RuleCount))) + ", " + Texts.Count("Files.Fix.Lines", mod.LineCount, ("count", FileStatus.Count(mod.LineCount)))
                : Texts.Count("Files.Fix.Lines", mod.LineCount, ("count", FileStatus.Count(mod.LineCount)));
            head.Children.Add(Dim(counts));
            rows.Children.Add(head);
            rows.Children.Add(body);
            void Fill()
            {
                if (body.Children.Count > 0) return;
                foreach (RuleSetFix set in mod.RuleSets)
                {
                    body.Children.Add(Dim(set.RuleSet.Name, new Thickness(0, 4, 0, 0)));
                    foreach (RuleFix rule in set.Rules)
                    {
                        var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 2, 0, 0) };
                        name.Children.Add(new TextBlock { Text = rule.Name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 });
                        name.Children.Add(Dim(FileStatus.Count(rule.Lines.Count), new Thickness(6, 0, 0, 0)));
                        body.Children.Add(name);
                        foreach (string line in rule.Lines.Take(MostLinesShown)) body.Children.Add(Struck(line));
                        if (rule.Lines.Count > MostLinesShown)
                            body.Children.Add(Dim(Texts.Get("Files.Run.DeckNames.More", ("count", FileStatus.Count(rule.Lines.Count - MostLinesShown))), new Thickness(24, 0, 0, 0)));
                    }
                }
                if (mod.ByHand.Count > 0)
                {
                    var hand = new TextBlock { Text = Texts.Get("Files.Fix.ByHand"), Margin = new Thickness(0, 6, 0, 0) };
                    hand.SetResourceReference(TextBlock.ForegroundProperty, "caution");
                    body.Children.Add(hand);
                    foreach (string each in mod.ByHand.Take(MostLinesShown)) body.Children.Add(Code(each, new Thickness(12, 0, 0, 0)));
                    if (mod.ByHand.Count > MostLinesShown)
                        body.Children.Add(Dim(Texts.Get("Files.Run.DeckNames.More", ("count", FileStatus.Count(mod.ByHand.Count - MostLinesShown))), new Thickness(12, 0, 0, 0)));
                }
            }
            body.Visibility = Visibility.Collapsed;
            void Toggle(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool open = body.Visibility != Visibility.Visible;
                if (open) Fill();
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                fold.Text = open ? "▼" : "▶";
            }
            fold.MouseLeftButtonUp += Toggle;
            modName.MouseLeftButtonUp += Toggle;
        }
        var list = new Border { Padding = new Thickness(6), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = rows, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        list.SetResourceReference(Border.BorderBrushProperty, "line");
        list.SetResourceReference(Border.BackgroundProperty, "well");
        var backup = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        backup.Inlines.Add(new System.Windows.Documents.Run(Texts.Get("Files.Fix.BackupKept") + " "));
        var path = new System.Windows.Documents.Run(BackupFolder);
        path.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "mono");
        backup.Inlines.Add(path);
        backup.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { MaxWidth = 620, Children = { list, backup } };
    }

    private static TextBlock Dim(string text, Thickness margin = default)
    {
        var block = new TextBlock { Text = text, Margin = margin, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return block;
    }

    private static TextBlock Code(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
        block.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
        return block;
    }

    private static TextBlock Struck(string line)
    {
        TextBlock block = Code(line, new Thickness(24, 0, 0, 0));
        block.TextDecorations = TextDecorations.Strikethrough;
        block.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        return block;
    }

    private static Separator Separator()
    {
        var line = new Separator { Margin = new Thickness(0, 6, 0, 4) };
        line.SetResourceReference(Control.BackgroundProperty, "line");
        return line;
    }
}
