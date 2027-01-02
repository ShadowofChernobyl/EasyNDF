using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Mods;
using EasyNdf.App.Rules;
using EasyNdf.App.Windowing;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;
using EasyNdf.Engine.Mods;
using Microsoft.Win32;
using EasyNdf.App.Text;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Rules tab: the mods, their presets and the open preset's rules. The data is a <see cref="RulesModel"/>; this class
/// asks the questions (names, "Delete...?") in the message window and passes the answers on.
/// </summary>
public partial class RulesPage : UserControl
{
    /// <summary>The tab's data.</summary>
    public RulesModel Model { get; } = new();

    /// <summary>How many listed files use a preset, for the preset list (set by the main view, from the Files tab).</summary>
    public Func<ModPreset, int> FilesUsing { get; set; } = _ => 0;

    /// <summary>
    /// The games of the files on the Files tab (set by the main view): a mod that is on whose game has none of them is
    /// dimmed, as it runs on nothing. Empty while the Files tab has no file.
    /// </summary>
    public Func<IReadOnlySet<GameTitle>> FileGames { get; set; } = () => new HashSet<GameTitle>();

    /// <summary>The files on the Files tab changed: a mod's line may now be dimmed, or no longer, for its game.</summary>
    public void FilesChanged() => ShowMods();

    /// <summary>Undo and Redo, set by the main view; Ctrl+Z, Ctrl+Y and the right-click menus use it.</summary>
    public UndoHistory? History { get; set; }

    /// <summary>Builds the tab.</summary>
    public RulesPage()
    {
        InitializeComponent();
        DataContext = Model;
        PrepareDrags();
        Model.PropertyChanged += (_, _) => Show();
        AppData.Current.ModsChanged += Model.ModsChanged;
        // the rule lines' type names and summaries are written in the language in use
        Texts.LanguageChanged += Model.Refresh;
        // a Preview or export found which values two mods both change
        ModConflictList.Changed += ShowMods;
        // and what each rule did, which the filter can ask about
        ModConflictList.Changed += Model.LastRunsChanged;
        SearchBar.Use(Model);
        IsVisibleChanged += (_, _) => { if (IsVisible && listOfLeftOut is not null) ShowLeftOutAgain(); };
        RuleBox.SizeChanged += (_, _) => FitPieces();
        SetUpColumnGrips();
        Show();
    }

    /// <summary>Ends a search, for what points at the whole lists.</summary>
    internal void EndSearch()
    {
        Model.EndSearch();
        Model.Refresh();
    }

    /// <summary>The message window of the main view this page is in.</summary>
    private MessageOverlay Messages => MainView.Of(this).Messages;

    // ---- showing it ----

    /// <summary>Fills in what the model does not bind: the mod list, the other lists, and which buttons can be used.</summary>
    private void Show()
    {
        // the rule window's changes show once Done saves them: drawing the lists again on every key made typing slow
        if (Model.IsEditingRule) return;
        ShowMods();
        ShowAppliesTo();

        IReadOnlyList<ModPreset> presets = Model.ShownPresets;
        bool several = Model.SelectedPresets.Count > 1;
        ShowPresetLines(presets, several);
        NoPresets.Text = Model.NarrowsRuleSets ? Texts.Get("Rules.Search.NoRuleSets") : RulesModel.NoPresetsText;
        NoPresets.Visibility = presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ArmoryLines.ItemsSource = ArmoryPresets.Parts.Select(ArmoryLineOf).ToList();

        ShowRuleLines();
        NoRules.Visibility = Model.RuleRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // what the search left out is not acted on: its buttons are off
        bool hasPreset = Model.ShownPreset is not null;
        // an Armory preset is named after its part of the Armory
        RenamePresetButton.IsEnabled = hasPreset && !several && !Model.OpenPreset!.IsArmoryPreset;
        DuplicatePresetButton.IsEnabled = DeletePresetButton.IsEnabled = hasPreset;
        RenameModButton.IsEnabled = ExportModButton.IsEnabled = WatermarkButton.IsEnabled = DeleteModButton.IsEnabled = !Model.HasNoMod;
        foreach (Button button in new[] { RenameModButton, ExportModButton, WatermarkButton, DeleteModButton }) OffReason.SetText(button, Texts.Get("Rules.Search.NoMods"));
        // a dim button says why it is dim
        string noRuleSet = Texts.Get(Model.NarrowsRuleSets ? "Rules.Search.NoRuleSets" : "Rules.Preset.Off.NoneOpen");
        OffReason.SetText(RenamePresetButton, !hasPreset ? noRuleSet
            : several ? Texts.Get("Rules.RenamePreset.Off.Several")
            : Texts.Get("Rules.RenamePreset.Off.Armory"));
        OffReason.SetText(DuplicatePresetButton, noRuleSet);
        OffReason.SetText(DeletePresetButton, noRuleSet);
    }

    /// <summary>What a rule found by what it holds shows of it takes up to about half its line, so its name keeps the rest.</summary>
    private void FitPieces() => Resources["piece-width"] = Math.Max(60, RuleBox.ActualWidth * 0.46);

    /// <summary>
    /// The rule lines, drawn again from the model's rows; the list stays where it was scrolled to, as it did while every
    /// line was made: a new list of lines can send a list that makes only those in view back to its top.
    /// </summary>
    private void ShowRuleLines()
    {
        if (ReferenceEquals(RuleLines.ItemsSource, Model.RuleRows)) return;
        var scroller = RuleLines.Template?.FindName("RuleScroller", RuleLines) as ScrollViewer;
        double offset = scroller?.VerticalOffset ?? 0;
        RuleLines.ItemsSource = Model.RuleRows;
        if (scroller is null || offset <= 0) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (Math.Abs(scroller.VerticalOffset - offset) > 0.5) scroller.ScrollToVerticalOffset(offset);
        });
    }

    /// <summary>
    /// The preset list's lines. A click only changes which are selected, so the lines are kept and told what changed:
    /// making all of them again on every click took a quarter of a second with a large mod's 70 rule sets. They are made
    /// again only when the presets themselves change (added, removed, renamed, moved, another mod).
    /// </summary>
    private void ShowPresetLines(IReadOnlyList<ModPreset> presets, bool several)
    {
        // the rule sets in no group, then each group's heading with its rule sets under it, unless it is folded
        var wanted = new List<(ModPreset? Preset, PresetGroup? Group, int Hidden, Controls.GroupBoxPart Part)>();
        HashSet<string> groups = [.. Model.PresetGroups.Select(group => group.Name)];
        foreach (ModPreset preset in presets.Where(p => p.Group is null || !groups.Contains(p.Group))) wanted.Add((preset, null, 0, Controls.GroupBoxPart.None));
        foreach (PresetGroup kept in Model.PresetGroups)
        {
            List<ModPreset> members = [.. presets.Where(p => p.Group == kept.Name)];
            // among rule sets found, groups with none are left out, and the others are open until folded there
            if (Model.NarrowsRuleSets && members.Count == 0) continue;
            PresetGroup group = Model.NarrowsRuleSets ? new PresetGroup { Name = kept.Name, IsFolded = Model.IsFoldedFound(RulesModel.RuleSetGroupKey(kept.Name)) } : kept;
            bool alone = group.IsFolded || members.Count == 0;
            wanted.Add((null, group, group.IsFolded ? members.Count : 0, alone ? Controls.GroupBoxPart.Whole : Controls.GroupBoxPart.Top));
            if (!group.IsFolded)
                wanted.AddRange(members.Select((member, i) => ((ModPreset?)member, (PresetGroup?)null, 0,
                    i == members.Count - 1 ? Controls.GroupBoxPart.Bottom : Controls.GroupBoxPart.Middle)));
        }
        if (PresetLines.ItemsSource is not ObservableCollection<object> lines || lines.Count != wanted.Count
            || lines.Zip(wanted).Any(pair => pair.First switch
            {
                PresetLine line => !ReferenceEquals(line.Preset, pair.Second.Preset) || line.Name != pair.Second.Preset!.Name || line.BoxPart != pair.Second.Part,
                PresetGroupLine heading => pair.Second.Group is null || heading.Name != pair.Second.Group.Name || heading.IsFolded != pair.Second.Group.IsFolded || heading.Hidden != pair.Second.Hidden
                    || heading.BoxPart != pair.Second.Part
                    || heading.IsSelected != (heading.Name == keyGroup),
                _ => true,
            }))
        {
            // the lines on screen are told their new rule sets, and only those too many or too few are taken away or made:
            // made again for another mod, some 50 of them took most of the time of opening it. Tuned for speed: Keep it that way when tidying.
            lines = PresetLines.ItemsSource as ObservableCollection<object> ?? [];
            for (int at = 0; at < wanted.Count; at++)
            {
                (ModPreset? preset, PresetGroup? group, int hidden, Controls.GroupBoxPart part) = wanted[at];
                if (preset is not null)
                {
                    bool isInGroup = preset.Group is string name && groups.Contains(name);
                    if (at < lines.Count && lines[at] is PresetLine kept) kept.Take(preset, isInGroup, part);
                    else Put(at, new PresetLine(preset, isInGroup, part));
                }
                else if (new PresetGroupLine(group!.Name, group.IsFolded, hidden, group.Name == keyGroup) { BoxPart = part } is var heading && (at >= lines.Count || !heading.Equals(lines[at]))) Put(at, heading);
            }
            while (lines.Count > wanted.Count) lines.RemoveAt(lines.Count - 1);
            PresetLines.ItemsSource = lines;
        }
        void Put(int at, object line)
        {
            if (at < lines.Count) lines[at] = line;
            else lines.Add(line);
        }
        foreach (PresetLine line in lines.OfType<PresetLine>()) line.Show(Model.IsSelected(line.Preset), several && ReferenceEquals(line.Preset, Model.OpenPreset), Model.IsCut(line.Preset), Model.FoundTextOf(line.Preset));
    }

    /// <summary>A group's heading in the preset list: its name, whether folded, and how many rule sets that hides.</summary>
    /// <param name="IsSelected">Whether it is the heading clicked last, which Ctrl+Up and Ctrl+Down move.</param>
    public sealed record PresetGroupLine(string Name, bool IsFolded, int Hidden, bool IsSelected = false)
    {
        /// <summary>Which part of its group's box the heading is: the top, or the whole box when folded or empty.</summary>
        public Controls.GroupBoxPart BoxPart { get; init; }

        /// <summary>Drawn as a rule group's heading is (RuleLine).</summary>
        public bool IsGroup => true;

        /// <summary>A heading of rule sets is never off: rule sets have no switch.</summary>
        public bool IsOff => false;

        /// <summary>"3 rule sets hidden", beside a folded heading.</summary>
        public string HiddenText => Texts.CountWide("Rules.PresetGroup.Hidden", Hidden);
    }

    /// <summary>A group's heading in the mod list: its name, whether on and folded, and how many mods folding hides.</summary>
    public sealed record ModGroupLine(ModGroup Group, int Hidden)
    {
        /// <summary>Which part of its group's box the heading is: the top, or the whole box when folded or empty.</summary>
        public Controls.GroupBoxPart BoxPart { get; init; }

        /// <summary>The group's name.</summary>
        public string Name => Group.Name;

        /// <summary>Whether its mods may run.</summary>
        public bool IsOn => Group.IsOn;

        /// <summary>Whether it is off: its name is dim, as its mods are.</summary>
        public bool IsOff => !Group.IsOn;

        /// <summary>Whether its mods are folded away: as kept, or, among mods a search found, for that search.</summary>
        public bool IsFolded => FoldedFound ?? Group.IsFolded;

        /// <summary>Whether it is folded among the mods a search found; null while no search is on.</summary>
        public bool? FoldedFound { get; init; }

        /// <summary>Drawn as a rule group's heading is (RuleLine).</summary>
        public bool IsGroup => true;

        /// <summary>A heading is never selected.</summary>
        public bool IsSelected => false;

        /// <summary>"2 mods hidden", beside a folded heading.</summary>
        public string HiddenText => Texts.CountWide("Rules.ModGroup.Hidden", Hidden);
    }

    /// <summary>A line of the preset list: its name, whether it is selected, and how many rules it has.</summary>
    public sealed class PresetLine(ModPreset preset, bool isInGroup, Controls.GroupBoxPart boxPart) : System.ComponentModel.INotifyPropertyChanged
    {
        /// <summary>The preset the line shows.</summary>
        public ModPreset Preset { get; private set; } = preset;

        /// <summary>The preset's name, as it was when the line took it (a rename has it taken again).</summary>
        public string Name { get; private set; } = preset.Name;

        /// <summary>Shows another preset, or the same one renamed or moved, in this line.</summary>
        public void Take(ModPreset shown, bool isUnderHeading, Controls.GroupBoxPart part)
        {
            if (ReferenceEquals(shown, Preset) && shown.Name == Name && isUnderHeading == IsInGroup && part == BoxPart) return;
            (Preset, Name, IsInGroup, BoxPart) = (shown, shown.Name, isUnderHeading, part);
            shownUseText = UseText;
            // every value the line shows may be another
            Raise("");
        }

        /// <summary>Whether the line is selected.</summary>
        public bool IsSelected { get; private set; }

        /// <summary>Whether it is under a group's heading, a step further in.</summary>
        public bool IsInGroup { get; private set; } = isInGroup;

        /// <summary>Which part of its group's box the line is; none for a rule set in no group.</summary>
        public Controls.GroupBoxPart BoxPart { get; private set; } = boxPart;

        /// <summary>Whether it is the open one while several are selected (then drawn in bold).</summary>
        public bool IsOpenAmongSeveral { get; private set; }

        /// <summary>Whether the rule set is cut and waits for a paste in another mod: its line is faded.</summary>
        public bool IsCut { get; private set; }

        /// <inheritdoc/>
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        /// <summary>How many of its rules a search found, "3 of 12"; null while all of them show.</summary>
        private string? foundText;

        /// <summary>Sets whether the line is selected, open and cut, and shows its rule count again (rules may have been added), or how many were found.</summary>
        public void Show(bool isSelected, bool isOpenAmongSeveral, bool isCut, string? found)
        {
            foundText = found;
            if (isCut != IsCut) { IsCut = isCut; Raise(nameof(IsCut)); }
            if (isSelected != IsSelected) { IsSelected = isSelected; Raise(nameof(IsSelected)); }
            if (isOpenAmongSeveral != IsOpenAmongSeveral) { IsOpenAmongSeveral = isOpenAmongSeveral; Raise(nameof(IsOpenAmongSeveral)); }
            string use = UseText;
            if (use != shownUseText) { shownUseText = use; Raise(nameof(UseText)); Raise(nameof(UseTip)); Raise(nameof(AppliesToNothing)); }
        }

        /// <summary>The count last shown, so a click that changes no count tells WPF nothing.</summary>
        private string? shownUseText;

        private void Raise(string property) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(property));

        /// <summary>
        /// Whether the rule set applies to no file at all: it has no files of its own and its name holds no file name,
        /// as a "New rule set" just made. It never runs until its Applies To is set.
        /// </summary>
        public bool AppliesToNothing => RuleSetFiles.Named(Preset).Count == 0;

        /// <summary>"12 rules", folders left out, or "3 of 12" of them found; "⚠ no file" when it applies to no file at all, as it then never runs.</summary>
        public string UseText => AppliesToNothing ? Texts.Get("Rules.Preset.NoFile") : foundText ?? RulesModel.CountRules(Preset.RuleCountWithoutGroups);

        /// <summary>The tooltip of "⚠ no file".</summary>
        public string? UseTip => AppliesToNothing ? Texts.Get("Rules.AppliesTo.None.Tip") : null;
    }

    /// <summary>
    /// A line of the Armory Changes list: a part of the Armory, and its preset of the changes made there; null when no
    /// change was made there.
    /// </summary>
    public sealed record ArmoryLine(ArmoryPart Part, ModPreset? Preset, bool IsSelected)
    {
        /// <summary>How many of its rules a search found, "3 of 12"; null while all of them show.</summary>
        public string? FoundText { get; init; }

        /// <summary>Whether a search found nothing in it.</summary>
        public bool IsLeftOut { get; init; }

        /// <summary>Whether its name is dim: it has no rules, or none that a search found.</summary>
        public bool IsDim => IsEmpty || IsLeftOut;

        /// <summary>The part's name, as its sub-tab in the Armory has it.</summary>
        public string Name => ArmoryPartTexts.Name(Part);

        /// <summary>How many rules its preset has, group headings left out; "None" when it has none.</summary>
        public string CountText => Preset is null ? Texts.Get("Rules.Armory.None")
            : FoundText ?? RulesModel.CountRules(Preset.RuleCountWithoutGroups);

        /// <summary>Whether no change was made in the part: its name is dim, and it opens with no rules.</summary>
        public bool IsEmpty => Preset is null;

        /// <summary>What the part's preset holds, and when it runs.</summary>
        public string ToolTip => ArmoryPartTexts.PresetTip(Part);
    }

    /// <summary>The Armory Changes line of a part of the Armory, for the open mod.</summary>
    private ArmoryLine ArmoryLineOf(ArmoryPart part)
    {
        ModPreset? preset = ArmoryPresets.Of(Model.OpenMod, part);
        bool isOpen = preset is not null ? Model.IsSelected(preset) : Model.OpenEmptyArmoryPart == part;
        return new ArmoryLine(part, preset, isOpen && !Model.HasNoMod) { FoundText = preset is null ? null : Model.FoundTextOf(preset), IsLeftOut = preset is not null && !Model.Shows(preset) };
    }

    // ---- dragging lines to move them ----

    /// <summary>Mods, rule sets and rules can be dragged to a new place, into a group's box or out of it (Controls/ListDrag.cs).</summary>
    private void PrepareDrags()
    {
        static ScrollViewer? Around(DependencyObject at)
        {
            for (DependencyObject? each = at; each is not null; each = System.Windows.Media.VisualTreeHelper.GetParent(each))
                if (each is ScrollViewer view) return view;
            return null;
        }
        _ = new ListDrag(ModLines, () => Around(ModLines), line => line is ModLine or ModGroupLine, DropMod, (dragged, target, spot) => dragged is ModLine && target switch
        {
            ModLine mod => mod.IsInGroup,
            ModGroupLine => spot == DropSpot.After,
            _ => false,
        }, line => line switch { ModLine mod => mod.Mod, ModGroupLine heading => "group:" + heading.Name, _ => null },
        line => line switch { ModGroupLine heading => heading.Name, ModLine { GroupName: string name } => name, _ => null });
        _ = new ListDrag(PresetLines, () => Around(PresetLines), line => line is PresetLine or PresetGroupLine, DropRuleSet, (dragged, target, spot) => dragged is PresetLine && target switch
        {
            PresetLine preset => preset.IsInGroup,
            // above a heading: into the box above it, when there is one (rule sets in no group stay above every box)
            PresetGroupLine heading => spot == DropSpot.After || Model.PresetGroups.ToList().FindIndex(group => group.Name == heading.Name) > 0,
            // under the list: the last box
            _ => Model.PresetGroups.Count > 0,
        }, line => line switch { PresetLine preset => preset.Preset, PresetGroupLine heading => "group:" + heading.Name, _ => null },
        line => line switch { PresetGroupLine heading => heading.Name, PresetLine { IsInGroup: true } member => member.Preset.Group, _ => null });
        _ = new ListDrag(RuleLines, () => RuleLines.Template?.FindName("RuleScroller", RuleLines) as ScrollViewer,
            line => line is RuleRow { IsLocked: false },
            (dragged, target, spot) => Model.DropRules(((RuleRow)dragged).Index, (target as RuleRow)?.Index ?? -1, spot),
            (dragged, target, spot) => dragged is RuleRow { IsGroup: false } && target is RuleRow row && (row.IsGroup ? spot == DropSpot.After : row.IsInGroup),
            line => (line as RuleRow)?.Rule,
            line => (line as RuleRow)?.Heading);
    }

    /// <summary>A line of the mod list dropped beside another, or under the list.</summary>
    private void DropMod(object dragged, object? target, DropSpot spot)
    {
        ModStack.Drop(dragged is ModLine draggedMod ? draggedMod.Mod : ((ModGroupLine)dragged).Group, target switch
        {
            ModLine mod => mod.Mod,
            ModGroupLine heading => heading.Group,
            _ => null,
        }, spot);
        ShowMods();
    }

    /// <summary>A line of the rule set list dropped beside another, or under the list.</summary>
    private void DropRuleSet(object dragged, object? target, DropSpot spot)
    {
        if (dragged is PresetLine preset)
            Model.DropPresets(preset.Preset, (target as PresetLine)?.Preset, (target as PresetGroupLine)?.Name, spot);
        else if (dragged is PresetGroupLine heading)
            Model.DropPresetGroup(heading.Name, target switch
            {
                PresetGroupLine other => other.Name,
                PresetLine { IsInGroup: true } member => member.Preset.Group,
                _ => null,
            }, spot);
    }

    // ---- the mods ----

    /// <summary>A mod's ⚠: the Mod Conflicts window, on the conflicts that mod is in. The mod's line is not opened.</summary>
    private void ConflictMarkClicked(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ModLine line) return;
        e.Handled = true;
        MainView.Of(this).Conflicts.Open(line.Name);
    }

    /// <summary>
    /// A line of the mod list: the mod, whether it is the open one, whether it is on, its Armory parts as letters, the
    /// values another mod that is on also changes, and whether it runs on no file, as none on the Files tab is for its
    /// game.
    /// </summary>
    /// <summary>The open mod's on/off switch in the list, for the tutorial to outline; null while its line is not drawn.</summary>
    internal FrameworkElement? OpenModSwitch()
    {
        foreach (object item in ModLines.Items)
            if (item is ModLine { IsSelected: true } && ModLines.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject line)
                return FirstSwitch(line);
        return null;
        static CheckBox? FirstSwitch(DependencyObject at)
        {
            if (at is CheckBox found) return found;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
                if (FirstSwitch(System.Windows.Media.VisualTreeHelper.GetChild(at, i)) is CheckBox inside) return inside;
            return null;
        }
    }

    public sealed record ModLine(Mod Mod, bool IsSelected, bool IsOn, IReadOnlyList<ModLetter> Letters, IReadOnlyList<ModConflict> Conflicts, bool HasNoFileOfItsGame)
    {
        /// <summary>Whether it is under a group's heading, a step further in.</summary>
        public bool IsInGroup { get; init; }

        /// <summary>Whether its group is off: it does not run, and is dim.</summary>
        public bool GroupIsOff { get; init; }

        /// <summary>Which part of its group's box the line is; none for a mod in no group.</summary>
        public Controls.GroupBoxPart BoxPart { get; init; }

        /// <summary>The name of the group the mod is in; null for none.</summary>
        public string? GroupName { get; init; }

        /// <summary>The mod's name.</summary>
        public string Name => Mod.Name;

        /// <summary>The game the mod is for, by its short name ("WARNO", "SD2"), small and dim at the right of the name.</summary>
        public string GameId => Mod.Game.Id;

        /// <summary>The game's tooltip: which game the mod is for, and what that means.</summary>
        public string GameTip => Texts.Get("Rules.ModGame.Tip", ("game", Mod.Game.Name));

        /// <summary>Whether the mod is on but runs on nothing, as no file on the Files tab is for its game: it is dimmed.</summary>
        public bool IsIdle => IsOn && HasNoFileOfItsGame;

        /// <summary>What a search found in it, "12 rules in 3 rule sets"; null for nothing to say.</summary>
        public string? FoundText { get; init; }

        /// <summary>The line's tooltip: the mod's name, what a search found in it, and, while it runs on nothing, why.</summary>
        public string LineTip => string.Join("\n", new[] { Name, FoundText, IsIdle ? Texts.Get("Rules.ModIdle.Tip", ("game", Mod.Game.Name)) : null }.OfType<string>());

        /// <summary>Whether another mod that is on changes a value this one does: it is marked ⚠.</summary>
        public bool HasConflicts => Conflicts.Count > 0;

        /// <summary>The most values the ⚠'s tooltip lists; the rest are counted.</summary>
        private const int TipLines = 12;

        /// <summary>
        /// The ⚠'s tooltip: how many values, then each with the file and the mod that wins, as "Ammunition.ndf ›
        /// Ammo_X › MaximumRangeGRU: WTO wins over My mod". The mod lower on the list runs later and wins.
        /// </summary>
        public string ConflictsTip
        {
            get
            {
                var lines = new List<string> { Texts.Count("Rules.ModConflicts.Tip", Conflicts.Count) };
                foreach (ModConflict conflict in Conflicts.Take(TipLines))
                    lines.Add(Texts.Get("Rules.ModConflict.Line", ("file", conflict.File), ("descriptor", conflict.Descriptor), ("property", conflict.Property),
                        ("winner", conflict.Winner), ("other", conflict.Overridden)));
                if (Conflicts.Count > TipLines) lines.Add(Texts.Count("Rules.ModConflicts.More", Conflicts.Count - TipLines));
                lines.Add(Texts.Get("Rules.ModConflicts.Click"));
                return string.Join("\n", lines);
            }
        }
    }

    /// <summary>
    /// A letter of a mod's line, as the Files tab's Armory column has them: D, B, U or W, lit when the mod has changes
    /// in that part of the Armory.
    /// </summary>
    public sealed record ModLetter(Mod Mod, ArmoryPart Part, bool IsLit, int RuleCount)
    {
        /// <summary>The part's letter.</summary>
        public string Text => ArmoryLetterTexts.Letter(Part);

        /// <summary>What it stands for, and how many rules the mod's changes there make.</summary>
        public string ToolTip => IsLit
            ? Texts.Count("Rules.ModLetter.Has.Tip", RuleCount, ("part", ArmoryPartTexts.Name(Part)))
            : Texts.Get("Rules.ModLetter.None.Tip", ("part", ArmoryPartTexts.Name(Part)));
    }

    /// <summary>
    /// The mod list, in the order the mods run, the open mod's line marked; and, folded, the strip naming the open mod.
    /// </summary>
    private void ShowMods()
    {
        IReadOnlyList<object> layout = ModStack.Layout;
        IReadOnlyList<Mod> mods = [.. layout.OfType<Mod>()];
        // an empty Files tab says nothing of the games: no mod is dimmed for it
        IReadOnlySet<GameTitle> fileGames = FileGames();
        var lines = new List<object>();
        // each mod's group: the heading above it, until a mod below the group's box (ModStack.GroupsOf)
        Dictionary<Mod, ModGroup> groups = ModStack.GroupsOf(layout);
        // among mods a search found, groups with none are left out, and the others are open until folded there
        bool narrows = Model.NarrowsMods;
        bool IsFolded(ModGroup group) => narrows ? Model.IsFoldedFound(RulesModel.ModGroupKey(group.Name)) : group.IsFolded;
        List<object> shown = [.. layout.Where(entry => entry is not Mod mod || Model.Shows(mod))];
        ModGroup? GroupAt(int i) => i < shown.Count && shown[i] is Mod each ? groups.GetValueOrDefault(each) : null;
        for (int i = 0; i < shown.Count; i++)
        {
            if (shown[i] is ModGroup heading)
            {
                int members = shown.OfType<Mod>().Count(mod => ReferenceEquals(groups.GetValueOrDefault(mod), heading));
                if (narrows && members == 0) continue;
                lines.Add(new ModGroupLine(heading, IsFolded(heading) ? members : 0)
                {
                    BoxPart = IsFolded(heading) || members == 0 ? Controls.GroupBoxPart.Whole : Controls.GroupBoxPart.Top,
                    FoldedFound = narrows ? IsFolded(heading) : null,
                });
            }
            else if (shown[i] is Mod mod && GroupAt(i) is var group && (group is null || !IsFolded(group)))
                lines.Add(new ModLine(mod, ReferenceEquals(mod, Model.OpenMod), ModStack.IsOn(mod), LettersOf(mod), ModConflictList.Of(mod),
                    fileGames.Count > 0 && !fileGames.Contains(mod.Game))
                {
                    IsInGroup = group is not null, GroupIsOff = group?.IsOn == false, GroupName = group?.Name, FoundText = Model.FoundTextOf(mod),
                    BoxPart = group is null ? Controls.GroupBoxPart.None
                        : ReferenceEquals(GroupAt(i + 1), group) ? Controls.GroupBoxPart.Middle : Controls.GroupBoxPart.Bottom,
                });
        }
        ShowModLines(lines);
        NoMods.Visibility = lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // "1 of 3 on": the mods that run, on and in a group that is on
        ModsLine.Text = Texts.Get("Rules.ModsOn", ("on", Texts.Number(ModStack.Running.Count)), ("all", Texts.Number(mods.Count)));
        RuleSetsModName.Text = Model.OpenMod.Name;
    }

    /// <summary>What each line of the mod list showed when it was put there (<see cref="ToldBy"/>).</summary>
    private List<string> modLinesTold = [];

    /// <summary>A switch in the mod list was clicked: it shows the click by itself, so the lines are made again to show what came of it.</summary>
    private bool modSwitchWasClicked;

    /// <summary>
    /// Puts lines into the mod list: those that show what the line in their place does are left as they are. Tuned for
    /// speed: every click on the tab shows the mods again, and making all their lines again took up to 40 ms of it. Keep
    /// it that way when tidying.
    /// </summary>
    private void ShowModLines(List<object> lines)
    {
        List<string> told = [.. lines.Select(ToldBy)];
        if (!modSwitchWasClicked && ModLines.ItemsSource is ObservableCollection<object> shown && shown.Count == lines.Count)
        {
            for (int at = 0; at < lines.Count; at++)
                if (told[at] != modLinesTold[at] || !IsForTheSame(shown[at], lines[at])) shown[at] = lines[at];
        }
        else ModLines.ItemsSource = new ObservableCollection<object>(lines);
        modLinesTold = told;
        modSwitchWasClicked = false;
    }

    /// <summary>Whether two lines stand for the same mod or group, with the same conflicts behind its mark.</summary>
    private static bool IsForTheSame(object one, object other) => (one, other) switch
    {
        (ModLine a, ModLine b) => ReferenceEquals(a.Mod, b.Mod) && a.Conflicts.SequenceEqual(b.Conflicts) && a.Letters.SequenceEqual(b.Letters),
        (ModGroupLine a, ModGroupLine b) => a.Equals(b),
        _ => false,
    };

    /// <summary>All a line of the mod list shows, as text; the language too, as its tooltips are in it.</summary>
    private static string ToldBy(object line) => Texts.Catalog.LanguageCode + "|" + line switch
    {
        ModLine mod => string.Join("|", mod.Name, mod.GameId, mod.LineTip, mod.IsSelected, mod.IsOn, mod.IsIdle, mod.IsInGroup, mod.GroupIsOff, mod.GroupName, mod.BoxPart, mod.Conflicts.Count),
        ModGroupLine group => string.Join("|", group.Name, group.IsOn, group.IsFolded, group.Hidden, group.HiddenText, group.BoxPart),
        _ => "",
    };

    // ---- which files the open rule set applies to ----

    /// <summary>
    /// The line under the rules' heading: "Applies to Ammunition.ndf", "Applies to Ammunition.ndf and 2 other files"
    /// (the tooltip lists them all), or "Applies to no file" in the caution colour, with Change... An Armory preset's
    /// files are those its changes are written into; they follow the changes, so it has no Change....
    /// </summary>
    private void ShowAppliesTo()
    {
        AppliesText.Inlines.Clear();
        AppliesText.ToolTip = null;
        IReadOnlyList<string>? files = Model.ShownPreset is ModPreset ruleSet
            ? ruleSet.IsArmoryPreset ? [.. DivisionChangeRules.FilesOf(ruleSet.Rules).Concat(ruleSet.Rules.Any(DivisionExtras.DeclaresMeshPack) ? [DivisionExtras.PackFile] : []).Order(StringComparer.OrdinalIgnoreCase)] : RuleSetFiles.Named(ruleSet)
            : null;
        ChangeAppliesButton.Visibility = Model.ShownPreset is { IsArmoryPreset: false } ? Visibility.Visible : Visibility.Collapsed;
        if (files is null) return;
        if (files.Count == 0)
        {
            AppliesText.Inlines.Add(Coloured(Texts.Get("Rules.AppliesTo.None"), "caution"));
            AppliesText.ToolTip = Texts.Get("Rules.AppliesTo.None.Tip");
            return;
        }
        AppliesText.Inlines.Add(Coloured(Texts.Get("Rules.AppliesTo.Lead") + " ", "muted"));
        var first = new Run(files[0]);
        first.SetResourceReference(TextElement.FontFamilyProperty, "mono");
        AppliesText.Inlines.Add(first);
        if (files.Count > 1)
        {
            AppliesText.Inlines.Add(Coloured(" " + Texts.Count("Rules.AppliesTo.Others", files.Count - 1, ("count", Texts.Number(files.Count - 1))), "muted"));
            AppliesText.ToolTip = FilesTip(files);
        }
        // one file has no tooltip of its own: cut short, the line shows itself whole on hover (Controls/TrimmedTip.cs)
    }

    /// <summary>The most files the Applies To tooltip lists; the rest are counted, so a rule set of hundreds of files gives a tooltip that fits.</summary>
    private const int FilesTipLines = 12;

    /// <summary>The Applies To tooltip: the files, one a line, the first twelve, then "and 40 more".</summary>
    private static string FilesTip(IReadOnlyList<string> files)
    {
        var lines = files.Take(FilesTipLines).ToList();
        if (files.Count > FilesTipLines) lines.Add(Texts.CountWide("Rules.AppliesTo.More", files.Count - FilesTipLines));
        return string.Join("\n", lines);
    }

    /// <summary>A piece of text in one of the theme's colours.</summary>
    private static Run Coloured(string words, string colour)
    {
        var run = new Run(words);
        run.SetResourceReference(TextElement.ForegroundProperty, colour);
        return run;
    }

    /// <summary>"Change...": the Applies To window for the open rule set.</summary>
    private void ChangeAppliesClicked(object sender, RoutedEventArgs e)
    {
        if (Model.OpenPreset is ModPreset ruleSet) OpenAppliesTo(ruleSet);
    }

    /// <summary>The Applies To window for a rule set; Done saves the choice in the mod.</summary>
    private void OpenAppliesTo(ModPreset ruleSet)
    {
        if (ruleSet.IsArmoryPreset) return;
        MainView view = MainView.Of(this);
        view.AppliesTo.Open(ruleSet, view.FilesTab.Model.Entries, files => Model.SetAppliesTo(ruleSet, files));
    }

    /// <summary>A mod's letters: each part of the Armory, lit when the mod's preset for it has rules.</summary>
    private static List<ModLetter> LettersOf(Mod mod) =>
    [
        .. ArmoryPresets.Parts.Select(part =>
        {
            int rules = ArmoryPresets.Of(mod, part)?.Rules.Count(rule => (string?)rule?["Kind"] != "Group") ?? 0;
            return new ModLetter(mod, part, rules > 0, rules);
        }),
    ];

    /// <summary>A click on a group's heading in the mod list folds it, or unfolds it.</summary>
    private void ModGroupClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ModGroupLine line } || e.OriginalSource is DependencyObject source && IsInButton(source)) return;
        FoldModGroup(line);
    }

    private void ModGroupFoldClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ModGroupLine line }) return;
        e.Handled = true;
        if (IsForEveryFolder) FoldAllModGroups(!line.IsFolded);
        else FoldModGroup(line);
    }

    /// <summary>Every group of mods folded or unfolded: Alt and a click on one's arrow.</summary>
    private void FoldAllModGroups(bool folded)
    {
        List<string> names = [.. ModStack.Layout.OfType<ModGroup>().Select(group => group.Name)];
        if (Model.NarrowsMods) foreach (string name in names) Model.FoldFound(RulesModel.ModGroupKey(name), folded);
        else ModStack.FoldGroups(names, folded);
        ShowMods();
    }

    private void FoldModGroup(ModGroupLine line)
    {
        if (Model.NarrowsMods)
        {
            Model.FoldFound(RulesModel.ModGroupKey(line.Name), !line.IsFolded);
            ShowMods();
            return;
        }
        // Tuned for speed: only the fold is kept and the list drawn again (ModStack.FoldGroups)
        ModStack.FoldGroups([line.Name], !line.IsFolded);
        ShowMods();
    }

    /// <summary>A group's switch: off, none of its mods run, though each keeps its own switch; on, those on run again.</summary>
    private void ModGroupSwitchClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: ModGroupLine line } box) return;
        e.Handled = true;
        SessionLog.Write("Mods", (box.IsChecked == true ? "Switched on group " : "Switched off group ") + line.Name);
        modSwitchWasClicked = true;
        ModStack.ChangeGroup(line.Name, line.Group with { IsOn = box.IsChecked == true });
        ShowMods();
    }

    /// <summary>A click on a group's heading in the rule set list folds it, or unfolds it.</summary>
    private void PresetGroupClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PresetGroupLine line } || e.OriginalSource is DependencyObject source && IsInButton(source)) return;
        keyGroup = line.Name;
        Model.FoldPresetGroup(line.Name, !line.IsFolded);
    }

    /// <summary>
    /// The group of rule sets whose heading was clicked last, which Ctrl+Up and Ctrl+Down move among the groups; null
    /// once a rule set is clicked, which the keys then move.
    /// </summary>
    private string? keyGroup;

    /// <summary>A rule set is picked: the keys are its own again, not a group heading's.</summary>
    private void PickPreset(ModPreset preset, bool control, bool shift)
    {
        keyGroup = null;
        Model.ClickPreset(preset, control, shift);
    }

    private void PresetGroupFoldClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PresetGroupLine line }) return;
        e.Handled = true;
        if (IsForEveryFolder) Model.FoldAllPresetGroups(!line.IsFolded);
        else Model.FoldPresetGroup(line.Name, !line.IsFolded);
    }

    /// <summary>Whether an element is in a button or a switch, whose own click acts.</summary>
    private static bool IsInButton(DependencyObject source)
    {
        for (DependencyObject? at = source; at is not null && at is not Border { DataContext: ModGroupLine or PresetGroupLine }; at = at is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    /// <summary>New ▾ under the rule sets: a rule set, or a group to put rule sets in.</summary>
    private void NewPresetMenuClicked(object sender, RoutedEventArgs e) => Menus.ShowAbove(NewPresetButton,
    [
        new MenuChoice(Texts.Get("Rules.NewMenu.RuleSet"), () => NewPresetClicked(this, e)),
        new MenuChoice(Texts.Get("Rules.NewMenu.Group"), () => NewPresetGroup(withSelected: false)),
    ]);

    /// <summary>Asks for a name, and makes a group of rule sets; the selected ones go in it when asked from them.</summary>
    private async void NewPresetGroup(bool withSelected)
    {
        string name = await Messages.AskName(Texts.Get("Rules.Group.NewName"));
        if (name == "") return;
        if (Model.PresetGroupExists(name)) { await Messages.Tell(Texts.Get("Rules.Group.Exists"), DialogIcon.Error); return; }
        Model.NewPresetGroup(name, withSelected);
    }

    private async void RenamePresetGroup(string name)
    {
        string newName = await Messages.AskName(Texts.Get("Rules.Group.Rename"), name);
        if (newName == "" || newName == name) return;
        if (Model.PresetGroupExists(newName)) { await Messages.Tell(Texts.Get("Rules.Group.Exists"), DialogIcon.Error); return; }
        Model.RenamePresetGroup(name, newName);
    }

    /// <summary>Asks for a name, and makes a group in the mod list, its heading above a mod (or at the end).</summary>
    private async void NewModGroup(Mod? above)
    {
        string name = await Messages.AskName(Texts.Get("Rules.Group.NewName"));
        if (name == "") return;
        if (ModStack.HasGroup(name)) { await Messages.Tell(Texts.Get("Rules.Group.Exists"), DialogIcon.Error); return; }
        ModStack.AddGroup(name, above);
        ShowMods();
    }

    private async void RenameModGroup(ModGroup group)
    {
        string name = await Messages.AskName(Texts.Get("Rules.Group.Rename"), group.Name);
        if (name == "" || name == group.Name) return;
        if (ModStack.HasGroup(name)) { await Messages.Tell(Texts.Get("Rules.Group.Exists"), DialogIcon.Error); return; }
        ModStack.ChangeGroup(group.Name, group with { Name = name });
        ShowMods();
    }

    /// <summary>The mod whose line the last press was on, when it was the second press of a double-click, as Windows counts it.</summary>
    private string? modPressedTwice;

    private void ModPressed(object sender, MouseButtonEventArgs e) =>
        modPressedTwice = e.ClickCount == 2 && sender is FrameworkElement { DataContext: ModLine line } ? line.Name : null;

    /// <summary>A click on a mod's line opens it; a double-click opens its Properties.</summary>
    private void ModClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ModLine line }) return;
        bool twice = modPressedTwice == line.Name;
        modPressedTwice = null;
        Model.OpenModNamed(line.Name);
        // the click draws the lines anew: WPF looks again at what the mouse is over, as for the rules
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Mouse.Synchronize);
        if (twice && Model.OpenMod.Name == line.Name) _ = EditModProperties(Model.OpenMod);
    }

    /// <summary>
    /// A mod's Properties: OK renames it (refused for a name another mod has), sets its game, whether its Armory
    /// changes run before its rule sets, and its watermark; each only when changed.
    /// </summary>
    internal async Task EditModProperties(Mod mod)
    {
        MainView view = MainView.Of(this);
        if (view.RefusedForOpenRule()) return;
        Model.OpenModNamed(mod.Name);
        ModProperties? kept = await view.ModProperties.Edit(mod);
        if (kept is null || !ReferenceEquals(Model.OpenMod, mod)) return;
        if (kept.Name != "" && kept.Name != mod.Name)
        {
            if (RulesModel.ModExists(kept.Name, mod)) await Messages.Tell(Texts.Get("Rules.Mod.Exists"), DialogIcon.Error);
            else Model.RenameMod(kept.Name);
        }
        if (kept.Game != mod.Game) Model.SetModGame(mod, kept.Game);
        if (kept.ArmoryFirst != mod.ArmoryFirst) Model.SetArmoryFirst(mod, kept.ArmoryFirst);
        if (kept.Watermark != WatermarkWindow.WatermarkOf(mod))
        {
            mod.Watermark = kept.Watermark;
            AppData.Current.Save(mod);
        }
        ShowMods();
    }

    /// <summary>A mod's switch: on, it runs with the other mods that are on; off, it does not run. Undo takes it back.</summary>
    private void ModSwitchClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: ModLine line } box) return;
        e.Handled = true;
        modSwitchWasClicked = true;
        ModStack.SetOn(line.Mod, box.IsChecked == true);
        ShowMods();
    }

    /// <summary>
    /// Moves the open mod up or down the list: it then runs earlier or later than the others, and a mod lower on the
    /// list wins where two change the same value. Undo takes it back.
    /// </summary>
    private void MoveOpenMod(int by)
    {
        if (Model.NarrowsMods) MoveAmongShown(ModLines, line => (line as ModLine)?.Mod == Model.OpenMod, by, DropMod);
        else if (ModStack.Move(Model.OpenMod, by)) ShowMods();
    }

    /// <summary>
    /// A line moved up or down while a search shows some of a list: past the next line shown, as if dragged there. Past
    /// the next line of all, which may not show, nothing would be seen to move.
    /// </summary>
    private static void MoveAmongShown(ItemsControl list, Func<object, bool> isIt, int by, Action<object, object?, DropSpot> drop)
    {
        List<object> lines = [.. list.Items.Cast<object>()];
        int at = lines.FindIndex(line => isIt(line)), to = at + by;
        if (at >= 0 && to >= 0 && to < lines.Count) drop(lines[at], lines[to], by < 0 ? DropSpot.Before : DropSpot.After);
    }

    /// <summary>A click on a mod's letter opens the mod, and that part of the Armory's preset.</summary>
    private void ModLetterClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ModLetter letter }) return;
        e.Handled = true;
        Model.OpenModNamed(letter.Mod.Name);
        Model.OpenArmoryPart(letter.Part);
    }

    /// <summary>A mod file dragged over the list can be dropped there, unless a popup or question is open (<see cref="MainView.TakesNoMods"/>).</summary>
    private void ModFilesDraggedOver(object sender, DragEventArgs e)
    {
        e.Effects = !MainView.Of(this).TakesNoMods && DroppedModFiles(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Mod files (and backups) dropped on the list are imported, as with "Import mod...".</summary>
    private async void ModFilesDropped(object sender, DragEventArgs e)
    {
        List<string> files = DroppedModFiles(e);
        e.Handled = true;
        if (files.Count > 0 && !MainView.Of(this).TakesNoMods) await ImportModFiles(files);
    }

    /// <summary>The mod files, packages and backups being dragged or dropped.</summary>
    private static List<string> DroppedModFiles(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] paths
            ? [.. paths.Where(IsModFile)]
            : [];

    private static bool IsModFile(string path) =>
        path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || ModPackage.IsPackage(path) || (path.EndsWith(ModBackup.Extension, StringComparison.OrdinalIgnoreCase) && IsBackup(path));

    /// <summary>The .zip looked into last, and whether it is a backup: a drag over the list asks again and again.</summary>
    private static (string Path, bool IsBackup) lookedInto = ("", false);

    private static bool IsBackup(string path)
    {
        if (lookedInto.Path != path) lookedInto = (path, ModBackup.PackagesIn(path).Count > 0);
        return lookedInto.IsBackup;
    }

    /// <summary>
    /// "New": asks the new mod's name and its game, in a dropdown under the name that starts with the game of the
    /// Source chosen on the Files tab, or else the open mod's. A mod runs only on files of its game.
    /// </summary>
    private async void NewModClicked(object sender, RoutedEventArgs e) => await AskNewMod();

    /// <summary>Asks for a new mod as "New" does (the Armory's "Mod Being Edited" has it too); false when none was made.</summary>
    internal async Task<bool> AskNewMod()
    {
        // not under a rule left open (asked from the Armory in a window of its own): the new mod would take its place
        if (MainView.Of(this).RefusedForOpenRule()) return false;
        var game = new GameChoice(GameChoice.StartingGame(MainView.Of(this).Sources.Chosen?.Game));
        string name = await Messages.AskName(Texts.Get("Rules.Mod.NewName"),
            new DialogOptions { UnderInput = game.Labelled(GameChoice.Label, Texts.Get("Rules.Mod.Game.Tip")) });
        if (name == "") return false;
        if (RulesModel.ModExists(name)) { await Messages.Tell(Texts.Get("Rules.Mod.Exists"), DialogIcon.Error); return false; }
        Model.NewMod(name, game.Chosen);
        return true;
    }

    private async void RenameModClicked(object sender, RoutedEventArgs e)
    {
        string old = Model.OpenMod.Name, name = await Messages.AskName(Texts.Get("Rules.Mod.Rename"), old);
        if (name == "" || name == old) return;
        // the same mod's name in another case is a rename like any other
        if (RulesModel.ModExists(name, Model.OpenMod)) { await Messages.Tell(Texts.Get("Rules.Mod.Exists"), DialogIcon.Error); return; }
        Model.RenameMod(name);
    }

    private void CopyModClicked(object sender, RoutedEventArgs e) => Model.CopyMod();

    /// <summary>"Watermark...": the open mod's watermark comment.</summary>
    private void WatermarkClicked(object sender, RoutedEventArgs e) => _ = MainView.Of(this).Watermark.Edit(Model.OpenMod);

    private async void DeleteModClicked(object sender, RoutedEventArgs e)
    {
        // the rule sets counted are those the Rule Sets list shows; the Armory's own sets are named as its changes
        int presets = Model.Presets.Count;
        bool armory = Model.OpenMod.Presets.Any(preset => preset.IsArmoryPreset);
        string mod = Model.OpenMod.Name;
        string question = (presets > 0, armory) switch
        {
            (true, true) => Texts.Get("Rules.Mod.DeleteAskWithBoth", ("mod", mod), ("presets", RulesModel.Count(presets))),
            (true, false) => Texts.Get("Rules.Mod.DeleteAskWithPresets", ("mod", mod), ("presets", RulesModel.Count(presets))),
            (false, true) => Texts.Get("Rules.Mod.DeleteAskWithArmory", ("mod", mod)),
            _ => Texts.Get("Rules.Mod.DeleteAsk", ("mod", mod)),
        };
        // the button names what it does, so a quick Enter is not taken for "OK, read that"
        if (await Messages.Confirm(question, Texts.Get("Rules.Delete"), DialogIcon.Warning)) await DeleteOpenMod();
    }

    /// <summary>Deletes the open mod. While Windows won't delete its file, says what stops it, and tries again as often as asked to.</summary>
    private async Task DeleteOpenMod()
    {
        while (Model.DeleteMod() is Exception problem)
        {
            if (!await TryModFileAgain(Model.OpenMod, problem, Texts.Get("Rules.Mod.NotDeleted"), Texts.Get("Rules.Mod.NotDeleted.Refused", ("mod", Model.OpenMod.Name)))) return;
        }
    }

    /// <summary>Says what stops Windows from deleting or replacing a mod's file, naming the program that has it open; whether to try again.</summary>
    /// <param name="refused">What to say when no program has it open: Windows doesn't allow it.</param>
    private async Task<bool> TryModFileAgain(Mod mod, Exception problem, string title, string refused)
    {
        string file = AppData.Current.ModStore.PathOf(mod) ?? "";
        string why = !JsonFiles.IsHeld(problem) ? refused
            : await Task.Run(() => FileHolder.NameOf(file)) is string program ? Texts.Get("Rules.Mod.NotDeleted.HeldBy", ("program", program), ("mod", mod.Name))
            : Texts.Get("Rules.Mod.NotDeleted.Held", ("mod", mod.Name));
        DialogAnswer answer = await Messages.Ask(why, new DialogOptions { Icon = DialogIcon.Error, Title = title, MessageTip = file, Ok = Texts.Get("Rules.Mod.NotDeleted.TryAgain") });
        return answer.Choice == DialogChoice.Ok;
    }

    /// <summary>"Import mod...": adds the mods in mod files or backups; a mod of a name already here asks what to do.</summary>
    private async void ImportModClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Texts.Get("Rules.Mod.ImportTitle"), Filter = Texts.Get("Settings.ModFilesAndPackages"), Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        await ImportModFiles(dialog.FileNames);
    }

    /// <summary>Imports mod files or backups (also the Settings tab's "Restore backup..."), asking about each mod of a name already here.</summary>
    public Task ImportModFiles(IEnumerable<string> paths) => MainView.Of(this).RefusedForOpenRule() ? Task.CompletedTask :
        ImportMods(paths.SelectMany(SourcesIn));

    /// <summary>What a file holds to import: a package or mod file (or an earlier backup), or each package of a backup, read one at a time.</summary>
    private static IEnumerable<ModSource> SourcesIn(string path)
    {
        string name = Path.GetFileName(path), folder = Path.GetDirectoryName(path) ?? "";
        if (ModPackage.IsPackage(path))
            return [new ModSource(name, folder, () => "", () => { using FileStream package = File.OpenRead(path); return ModPackage.Read(package, name); })];
        if (ModBackup.PackagesIn(path) is { Count: > 0 } packages)
            return packages.Select(package => new ModSource(package, path, () => "", () => ModBackup.Read(path, package), IsOfBackup: true));
        return [new ModSource(name, folder, () => "", () => ModFiles.Read(File.ReadAllBytes(path), name))];
    }

    /// <summary>
    /// "Import Mod from Clipboard": the mods of a mod file's text on the clipboard (as Copy Mod to Clipboard puts it
    /// there, or copied from a message or a web page), imported as a mod file is.
    /// </summary>
    private async void ImportModFromClipboardClicked(object sender, RoutedEventArgs e)
    {
        // mod files copied as files (Export Mod, To Clipboard, or copied in File Explorer): imported as Import Mod imports them
        if (ClipboardModFiles() is { Count: > 0 } files)
        {
            await ImportModFiles(files);
            return;
        }
        string text = ClipboardText().Trim();
        string name = Texts.Get("Rules.Mod.ClipboardName");
        // told here, not as a failed import: nothing was tried
        bool holdsMod;
        try { holdsMod = text.Length > 0 && await Task.Run(() => ModFiles.Read(text, name + ".mod.json").Count > 0); }
        catch (ModFileException) { holdsMod = false; }
        if (!holdsMod)
        {
            Model.Say(Texts.Get("Rules.Mod.ClipboardEmpty"), NoticeKind.Caution);
            return;
        }
        await ImportMods([new ModSource(name + ".mod.json", "", () => text)]);
    }

    /// <summary>The mod files (.mod.zip, .mod.json, .json) copied onto the clipboard as files that are still there; none when it holds no files.</summary>
    private List<string> ClipboardModFiles()
    {
        try
        {
            if (!Clipboard.ContainsFileDropList()) return [];
            return [.. Clipboard.GetFileDropList().Cast<string>().Where(path => File.Exists(path)
                && IsModFile(path))];
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return [];
        }
    }

    /// <summary>
    /// Export Mod, "To Clipboard": the open mod's package (Name.mod.zip, as To File writes it) put on the clipboard as a
    /// file, as File Explorer copies one: pasting into a folder, Discord or an email gives the package, and Import Mod,
    /// From Clipboard in another EasyNDF reads it. The file is kept in this run's own folder (<see cref="ModClipboard"/>).
    /// </summary>
    private async void CopyModToClipboardClicked(object sender, RoutedEventArgs e)
    {
        Mod mod = Model.OpenMod;
        bool on = ModStack.IsOn(mod);
        string path;
        try
        {
            path = ModClipboard.NewPackagePath(FileNames.ForName(mod.Name) + ModPackage.Extension);
            // written away from the window: a mod carrying files can be hundreds of megabytes
            await Task.Run(() =>
            {
                using FileStream package = File.Create(path);
                ModPackage.Write(package, mod, on, AppData.Current.ModFileStore, ModPictures.Read);
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _ = Messages.Tell(Texts.Get("Rules.Mod.NotSaved", ("reason", error.Message)), DialogIcon.Error);
            return;
        }
        try
        {
            Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Model.Say(Texts.Get("Rules.ClipboardBusy"), NoticeKind.Caution);
            return;
        }
        Model.Say(Texts.Get("Rules.Mod.CopiedToClipboard", ("mod", mod.Name), ("presets", RulesModel.WhatModHolds(mod))));
    }

    /// <summary>
    /// Export Mod, "To Clipboard as .JSON": the open mod as its mod file's text, to paste into a message or into another
    /// EasyNDF (older ones too) with Import Mod from Clipboard. A mod whose carried files make it too large for the
    /// clipboard is not copied.
    /// </summary>
    private async void CopyModJsonToClipboardClicked(object sender, RoutedEventArgs e)
    {
        Mod mod = Model.OpenMod;
        bool on = ModStack.IsOn(mod);
        string text = await Task.Run(() => ModFiles.ExportText(mod, on, AppData.Current.ModFileStore, ModPictures.Read));
        if (text.Length > MostClipboardText)
        {
            _ = Messages.Tell(Texts.Get("Rules.Mod.TooLargeToCopy", ("mod", mod.Name), ("size", Texts.Number((long)Math.Round(text.Length / 1048576.0)))), DialogIcon.Warning);
            return;
        }
        if (CopyToClipboard(text)) Model.Say(Texts.Get("Rules.Mod.CopiedToClipboard", ("mod", mod.Name), ("presets", RulesModel.WhatModHolds(mod))));
    }

    /// <summary>The longest text put on the clipboard, in characters: beyond it Windows and the programs pasted into struggle.</summary>
    private const int MostClipboardText = 32 * 1024 * 1024;

    /// <summary>Where mods are imported from: a name to show, the folder shown under it, and how its text is read.</summary>
    /// <param name="ReadMods">For a package (.mod.zip): its mods, read with the files and pictures it carries; null for a mod file's text.</param>
    /// <param name="IsOfBackup">Whether it is one of the packages of a backup, the backup then its folder.</param>
    private sealed record ModSource(string Name, string Folder, Func<string> Read, Func<List<Mod>>? ReadMods = null, bool IsOfBackup = false);

    /// <summary>
    /// The answers to "a mod of that name already exists" through one import: one given for all the rest, and whether
    /// it was cancelled, after which no more files are read.
    /// </summary>
    private sealed class ImportAsking
    {
        public ImportChoice? ForAll;
        public bool Cancelled;

        /// <summary>The mods brought in of each backup so far: they keep its order, though its packages are read one at a time.</summary>
        public readonly Dictionary<string, List<Mod>> OfBackup = [];
    }

    private async Task ImportMods(IEnumerable<ModSource> sources)
    {
        List<ModSource> files = [.. sources];
        var asking = new ImportAsking();
        using Work.Job job = Work.Start(Texts.Get("Main.Usage.Job.Importing"));
        var problems = new List<string>();
        var leftOut = new List<LeftOutFile>();
        int added = 0, skipped = 0;
        Mod? last = null;
        int loading = 0;
        try
        {
            for (int at = 0; at < files.Count && !asking.Cancelled; at++)
            {
                ModSource path = files[at];
                loading = Loading.Start(Texts.Get("Rules.Loading.Importing", ("file", path.Name)), path.Folder,
                    Texts.Get("Rules.Loading.Reading"), Texts.Get("Rules.Loading.Adding"), Texts.Get("Rules.Loading.Carried"), Texts.Get("Rules.Loading.Showing"));
                (bool read, Mod? lastOfFile, int addedOfFile, int skippedOfFile) = await ImportModFile(path, loading, problems, leftOut, asking, later: [.. files.Skip(at + 1).Select(file => ModFiles.NameFromFileName(file.Name))]);
                if (!read) continue;
                added += addedOfFile;
                skipped += skippedOfFile;
                last = lastOfFile ?? last;
            }
            if (last is not null)
            {
                await Loading.StepThatHolds(loading, 3, showNow: false);
                AppData.Current.Open(last);
                AppData.Current.TellModsChanged(new ModsChange(PresetsAdded: true));
            }
            Model.Refresh();
        }
        finally
        {
            Loading.End(loading);
        }
        var parts = new List<string>();
        if (added > 0) parts.Add(Texts.Get("Rules.Mod.ImportAdded", ("count", added)));
        if (skipped > 0) parts.Add(Texts.Get("Rules.Mod.ImportSkipped", ("count", skipped)));
        if (parts.Count > 0) Model.Say(Texts.Get("Rules.Mod.Imported", ("parts", string.Join(", ", parts))));
        if (problems.Count > 0) await Messages.Tell(Texts.Get("Rules.Mod.ImportFailed", ("problems", string.Join(", ", problems))), DialogIcon.Error);
        // the import is done by then: nothing waits for the list
        if (leftOut.Count > 0) _ = ShowLeftOut(leftOut);
    }

    /// <summary>
    /// Imports one mod file, the loading card's steps following along: hidden while a question is asked about a mod of
    /// a name already here.
    /// </summary>
    /// <param name="problems">Takes what went wrong.</param>
    /// <param name="leftOut">Takes the files the mod file had none or damaged ones of.</param>
    /// <param name="later">The mods of the import's files after this one, as those are named: a mod kept beside another doesn't take their names.</param>
    private async Task<(bool Read, Mod? Last, int Added, int Skipped)> ImportModFile(ModSource path, int loading, List<string> problems, List<LeftOutFile> leftOut, ImportAsking asking, IReadOnlyList<string> later)
    {
        {
            List<Mod> incoming;
            // read away from the window: a mod carrying files can be 100 MB, a second or more to read, and the window
            // would stop answering ("Not Responding") meanwhile
            try { incoming = await Task.Run(() => path.ReadMods is not null ? path.ReadMods() : ModFiles.Read(path.Read(), path.Name)); }
            catch (Exception error) when (error is ModFileException or IOException or UnauthorizedAccessException)
            {
                problems.Add(path.Name + " (" + error.Message + ")");
                return (false, null, 0, 0);
            }
            catch (OutOfMemoryException)
            {
                problems.Add(path.Name + " (" + Texts.Get("Rules.Mod.ImportNoMemory") + ")");
                return (false, null, 0, 0);
            }
            // what to do with each mod of a name already here, asked before anything changes
            // "Do this for all" answers the rest of the import, its other files too; Cancel leaves this file and the
            // ones after it out (files before it are in already)
            var choices = new Dictionary<Mod, ImportChoice>();
            List<(Mod Mod, Mod Existing)> clashes = [.. incoming.Select(mod => (mod, AppData.Current.ModStore.Clashing(mod.Name))).Where(pair => pair.Item2 is not null).Select(pair => (pair.mod, pair.Item2!))];
            for (int at = 0; at < clashes.Count; at++)
            {
                (Mod mod, Mod existing) = clashes[at];
                if (asking.ForAll is ImportChoice forAll) { choices[mod] = forAll; continue; }
                Loading.Hide(loading);
                DialogAnswer answer = await Messages.Ask(
                    Texts.Get("Rules.Mod.ImportExists", ("mod", mod.Name), ("existing", RulesModel.Count(existing.Presets.Count)), ("count", mod.Presets.Count)),
                    new DialogOptions
                    {
                        Icon = DialogIcon.Warning, Ok = Texts.Get("Files.Duplicate.Replace"), Alternative = Texts.Get("Files.Duplicate.KeepBoth"), AlternativeIsDefault = true, Cancel = Texts.Get("Files.Duplicate.Skip"),
                        Stop = Texts.Get("Common.Cancel"),
                        CheckText = at < clashes.Count - 1 || later.Count > 0 ? Texts.Get("Rules.Mod.ImportSameForAll") : null,
                    });
                if (answer.Choice == DialogChoice.Stop)
                {
                    asking.Cancelled = true;
                    return (false, null, 0, 0);
                }
                choices[mod] = answer.Choice switch { DialogChoice.Ok => ImportChoice.Replace, DialogChoice.Alternative => ImportChoice.KeepBoth, _ => ImportChoice.Skip };
                if (answer.IsChecked) asking.ForAll = choices[mod];
            }
            await Loading.StepThatHolds(loading, 1, showNow: false);
            // one that clashes only with another of this import (names of a backup that differ in case alone) was not asked about: both stay
            ImportResult result = AppData.Current.ModStore.Import(incoming, (_, mod) => choices.GetValueOrDefault(mod, ImportChoice.KeepBoth), later);
            // one in whose place Windows won't let the new mod go: says what stops it, and replaces it as often as asked to
            for (int at = 0; at < result.Failed.Count; at++)
            {
                (Mod mod, Exception problem) = result.Failed[at];
                Mod? old = choices.TryGetValue(mod, out ImportChoice choice) && choice == ImportChoice.Replace && (problem is UnauthorizedAccessException || JsonFiles.IsHeld(problem))
                    ? AppData.Current.ModStore.Clashing(mod.Name) : null;
                if (old is null)
                {
                    problems.Add(mod.Name + " (" + problem.Message + ")");
                    continue;
                }
                Loading.Hide(loading);
                if (await TryModFileAgain(old, problem, Texts.Get("Rules.Mod.NotReplaced"), Texts.Get("Rules.Mod.NotReplaced.Refused", ("mod", old.Name)))) result.Add(AppData.Current.ModStore.Import([mod], (_, _) => ImportChoice.Replace));
            }
            // another version may have made their Armory rules
            foreach (Mod mod in incoming) ArmoryRulesMade.Forget(mod.Name);
            // the files the mods' File rules carry go into the app's store, where their rules find them
            List<Mod> kept = [.. incoming.Where(AppData.Current.Mods.Contains)];
            await Loading.StepThatHolds(loading, 2, showNow: kept.Any(mod => mod.CarriedFiles.Count > 0));
            // what each mod file had, damaged or not, before its bytes are let go of
            List<HashSet<string>> had = [.. kept.Select(mod => new HashSet<string>([.. mod.CarriedFiles.Keys, .. mod.CarriedPictures.Keys, .. mod.DamagedFiles], StringComparer.OrdinalIgnoreCase))];
            int problemsBefore = problems.Count;
            // a backup's mods share its files: kept once
            var stored = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (Mod mod in kept)
            {
                try { if (stored.Add(mod.CarriedFiles)) AppData.Current.ModFileStore.KeepCarried(mod.CarriedFiles); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add(path.Name + " (" + error.Message + ")"); }
                // the pictures its Armory changes name, where the Armory finds them; a different one of a name already
                // here is kept under another name, and the mod points at it
                try { if (ModPictures.KeepCarried(mod)) AppData.Current.Save(mod); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add(path.Name + " (" + error.Message + ")"); }
            }
            // files the disk had no room for, say, are not the mod file's to answer for
            if (problems.Count == problemsBefore)
                for (int at = 0; at < kept.Count; at++) leftOut.AddRange(LeftOutFile.In(kept[at], HasFile, HasPicture, had[at]));
            // on disk now, so their bytes are not held for as long as the app runs
            foreach (Mod mod in incoming) (mod.CarriedFiles, mod.CarriedPictures) = (new Dictionary<string, byte[]>(), new Dictionary<string, byte[]>());
            List<Mod> together = kept;
            if (path.IsOfBackup)
            {
                if (!asking.OfBackup.TryGetValue(path.Folder, out together!)) asking.OfBackup[path.Folder] = together = [];
                together.AddRange(kept);
            }
            ModStack.PlaceLast(together);
            // each mod comes in switched on or off as it was when exported; on when its file doesn't say
            foreach (Mod mod in kept) ModStack.SetOn(mod, mod.WasOn ?? true);
            return (true, result.LastMod, result.Added, result.Skipped);
        }
    }

    /// <summary>"Export mod": saves the open mod as a mod file, to share or keep.</summary>
    private async void ExportModClicked(object sender, RoutedEventArgs e)
    {
        Mod mod = Model.OpenMod;
        // a package (.mod.zip) by default; a single .mod.json for EasyNDF before 1.1.5, which reads no packages
        var dialog = new SaveFileDialog { Title = Texts.Get("Rules.ExportMod"), FileName = FileNames.ForName(mod.Name) + ModPackage.Extension, Filter = Texts.Get("Rules.Mod.ExportFilter.Both"), FilterIndex = 1 };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        string path = dialog.FileName;
        bool on = ModStack.IsOn(mod);
        int loading = Loading.Start(Texts.Get("Rules.Loading.Exporting", ("mod", mod.Name)), path, Texts.Get("Rules.Loading.Writing"));
        try
        {
            // written away from the window: a mod carrying files can be hundreds of megabytes
            await Task.Run(() =>
            {
                // into a file beside it first, moved into its place once whole: a full disk cost the mod file that was there
                string whole = path + ".part";
                try
                {
                    if (ModPackage.IsPackage(path) || dialog.FilterIndex == 1 && !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        using FileStream package = File.Create(whole);
                        ModBackup.WritePackage(package, mod, on, AppData.Current.ModFileStore, ModPictures.Read);
                    }
                    else File.WriteAllText(whole, ModFiles.ExportText(mod, on, AppData.Current.ModFileStore, ModPictures.Read));
                    File.Move(whole, path, overwrite: true);
                }
                finally { File.Delete(whole); }
            });
            Model.Say(Texts.Get("Rules.Mod.Exported", ("mod", mod.Name), ("presets", RulesModel.WhatModHolds(mod))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Loading.End(loading);
            _ = Messages.Tell(Texts.Get("Rules.Mod.NotSaved", ("reason", error.Message)), DialogIcon.Error);
        }
        finally
        {
            Loading.End(loading);
        }
    }

    private Controls.LoadingCover? loadingCover;

    /// <summary>The loading card while a mod is imported or exported.</summary>
    private Controls.LoadingCover Loading => loadingCover ??= new Controls.LoadingCover(this);

    // ---- presets ----

    private void PresetClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PresetLine line }) return;
        ModifierKeys keys = Keyboard.Modifiers;
        PickPreset(line.Preset, keys.HasFlag(ModifierKeys.Control), keys.HasFlag(ModifierKeys.Shift));
    }

    /// <summary>A click on a part of the Armory: its preset opens, alone, or the part with no rules when it has no changes.</summary>
    private void ArmoryPartClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ArmoryLine line }) Model.OpenArmoryPart(line.Part);
    }

    private async void NewPresetClicked(object sender, RoutedEventArgs e)
    {
        string name = await Messages.AskName(Texts.Get("Rules.Preset.NewName"));
        if (name == "") return;
        if (Model.PresetExists(name)) { await Messages.Tell(Texts.Get("Rules.Preset.Exists"), DialogIcon.Error); return; }
        Model.NewPreset(name);
    }

    /// <summary>
    /// The Files tab's "New Rule Set" on a file's row: opens the mod here and asks for the new rule set's name, the
    /// file's name to begin with, so it applies to that file.
    /// </summary>
    public async Task NewRuleSetIn(Mod mod, string fileName)
    {
        Model.OpenModNamed(mod.Name);
        string name = await Messages.AskName(Texts.Get("Rules.Preset.NewName"), fileName);
        if (name == "") return;
        if (Model.PresetExists(name)) { await Messages.Tell(Texts.Get("Rules.Preset.Exists"), DialogIcon.Error); return; }
        Model.NewPreset(name);
    }

    private async void RenamePresetClicked(object sender, RoutedEventArgs e)
    {
        // an Armory preset is named after its part of the Armory
        if (Model.OpenPreset is not ModPreset preset || preset.IsArmoryPreset) return;
        string name = await Messages.AskName(Texts.Get("Rules.Preset.Rename"), preset.Name);
        if (name == "" || name == preset.Name) return;
        if (Model.PresetExists(name)) { await Messages.Tell(Texts.Get("Rules.Preset.Exists"), DialogIcon.Error); return; }
        Model.RenamePreset(name);
    }

    private void DuplicatePresetClicked(object sender, RoutedEventArgs e) => Model.DuplicatePresets();

    private async void DeletePresetClicked(object sender, RoutedEventArgs e) => await DeleteSelectedPresets();

    /// <summary>Deletes the selected presets once the user agrees, saying how many files use them. Returns whether they were deleted.</summary>
    private async Task<bool> DeleteSelectedPresets()
    {
        IReadOnlyList<ModPreset> picked = Model.SelectedPresets;
        if (picked.Count == 0) return false;
        int used = picked.Sum(FilesUsing);
        string question = picked.Count == 1
            ? Texts.Get("Rules.Preset.DeleteAsk", ("preset", picked[0].Name))
            : Texts.Get("Rules.Preset.DeleteAskSeveral", ("count", picked.Count));
        if (used > 0) question += " " + Texts.Count(picked.Count == 1 ? "Rules.Preset.FilesUseIt" : "Rules.Preset.FilesUseThem", used);
        // an Armory preset holds the Armory's changes: deleting it takes them all back
        List<ModPreset> armory = [.. picked.Where(preset => preset.IsArmoryPreset && preset.Rules.Any(ArmoryPresets.IsLocked))];
        List<JsonNode?> armoryRules = [.. armory.SelectMany(preset => preset.Rules).Where(ArmoryTakeBack.IsRule)];
        ArmoryTakeBack? plan = null;
        if (armory.Count > 0)
        {
            if (!MainView.Of(this).UnitsTab.CanMakeEditableIn(Model.OpenMod))
            {
                await Messages.Tell(MainView.Of(this).UnitsTab.ArmoryRulesBlockedReason ?? Texts.Get("Rules.Locked.ArmoryNotRead"), DialogIcon.Error);
                return false;
            }
            // only the Armory's own rules: the same question as for deleting them one by one, with each change listed
            if (armory.Count == picked.Count && armory.Sum(preset => preset.Rules.Count(rule => (string?)rule?["Kind"] != "Group")) == armoryRules.Count)
            {
                plan = await AskTakeBack(armoryRules, others: 0);
                if (plan is null) return false;
            }
            else
            {
                // deleting only the Battlegroups preset empties battlegroups; the divisions stay
                bool onlyBattlegroups = armory.All(preset => preset.ArmoryPart == ArmoryPart.Battlegroups);
                question += " " + Texts.Get(onlyBattlegroups ? "Rules.Locked.BattlegroupsDeleteAsk" : "Rules.Locked.PresetDeleteAsk");
            }
        }
        if (plan is null && !await Messages.Confirm(question, Texts.Get("Rules.Delete"), DialogIcon.Warning)) return false;
        if (armory.Count > 0) MainView.Of(this).UnitsTab.TakeBack(plan ?? MainView.Of(this).UnitsTab.PlanTakeBack(armoryRules, Model.OpenMod), Model.OpenMod);
        Model.DeletePresets(picked);
        MainView.Of(this).UnitsTab.HandRulesDeleted(Model.OpenMod);
        return true;
    }

    /// <summary>
    /// "Copy" and Ctrl+C: the selected presets go to the clipboard, as the HTML app copies them, so they can be pasted
    /// there too. Returns whether they were copied; a Cut (<paramref name="say"/> false) says so itself, in one message.
    /// </summary>
    private bool CopyPresets(bool say = true)
    {
        IReadOnlyList<ModPreset> picked = Model.SelectedPresets;
        if (picked.Count == 0) { Model.Say(Texts.Get("Rules.Preset.SelectToCopy"), NoticeKind.Caution); return false; }
        if (!CopyToClipboard(RulesModel.TextOf(Model.OpenMod, picked))) return false;
        Model.ForgetCut();
        if (say) Model.Say(Texts.Get("Rules.Copied", ("what", RulesModel.Count(picked.Count))));
        return true;
    }

    /// <summary>"Paste": presets on the clipboard become presets of the open mod; rules go in after the selected rule.</summary>
    private void PasteClicked(object sender, RoutedEventArgs e) => PasteFromClipboard();

    /// <summary>Pastes what is on the clipboard.</summary>
    public void PasteFromClipboard() => Paste(ClipboardText());

    /// <summary>
    /// Puts text on the clipboard; false, and the status says so, when another program has the clipboard open, which
    /// Windows reports as an error.
    /// </summary>
    private bool CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Model.Say(Texts.Get("Rules.ClipboardBusy"), NoticeKind.Caution);
            return false;
        }
    }

    /// <summary>The text on the clipboard; empty when it holds none, or another program has it open (the status says so).</summary>
    private string ClipboardText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : "";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Model.Say(Texts.Get("Rules.ClipboardBusy"), NoticeKind.Caution);
            return "";
        }
    }

    /// <summary>Pastes text from the clipboard; presets it adds may be given to files without one. Returns whether presets were added.</summary>
    public bool Paste(string text)
    {
        bool presetsAdded = Model.PasteOrMove(text);
        if (presetsAdded) AppData.Current.TellModsChanged(new ModsChange(PresetsAdded: true));
        return presetsAdded;
    }

    // ---- rules ----

    /// <summary>The rule clicked last, so a second click on it, as part of a double-click, opens it.</summary>
    private int? lastClickedRule;

    /// <summary>
    /// The line the left button went down on. A click counts only when it is let go on the same line: a press that
    /// closed a window or a menu by landing outside it never reaches the list, so letting go over a line does nothing.
    /// </summary>
    private int? pressedRuleIndex;

    /// <summary>
    /// Whether that press was the second of a double-click, as Windows counts it (by its own double-click time, from
    /// one press to the next): timing the clicks here instead, as they were handled, missed double-clicks while the
    /// app was busy.
    /// </summary>
    private bool pressedTwice;

    private void RulePressed(object sender, MouseButtonEventArgs e)
    {
        pressedRuleIndex = sender is FrameworkElement { DataContext: RuleRow row } ? row.Index : null;
        pressedTwice = e.ClickCount == 2;
    }

    private void RuleClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RuleRow row }) return;
        bool pressedHere = pressedRuleIndex == row.Index;
        pressedRuleIndex = null;
        if (!pressedHere) return;
        ModifierKeys keys = Keyboard.Modifiers;
        bool control = keys.HasFlag(ModifierKeys.Control), shift = keys.HasFlag(ModifierKeys.Shift);
        bool twice = !control && !shift && pressedTwice && lastClickedRule == row.Index;
        lastClickedRule = twice || control || shift ? null : row.Index;
        Model.ClickRule(row.Index, control, shift);
        // the click selects the line, which draws the list's lines anew, the one under the mouse too: WPF is told to
        // look again at what the mouse is over, or the second click of a double-click goes to the line that is gone
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Mouse.Synchronize);
        if (twice) OpenRuleWindow();
    }

    /// <summary>A click on a rule's type symbol opens it at once, as a click on an icon does.</summary>
    private void SymbolClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RuleRow row }) return;
        e.Handled = true;
        Model.SelectOnly(row.Index);
        Model.Refresh();
        OpenRuleWindow();
    }


    /// <summary>Shows a rule on this tab: its mod and rule set open, the rule picked. One that has gone since leaves the tab as it is, with a word about it.</summary>
    public void ShowRule(Mod mod, System.Text.Json.Nodes.JsonNode rule)
    {
        MainView view = MainView.Of(this);
        if (view.RefusedForOpenRule()) return;
        // the mod's rules may have been made again since: then the one of the same name
        (ModPreset Preset, int Index)? place = null;
        foreach (ModPreset preset in mod.Presets)
            for (int at = 0; at < preset.Rules.Count; at++)
                if (ReferenceEquals(preset.Rules[at], rule)) place = (preset, at);
                else if (place is null && (string?)rule["Kind"] == (string?)preset.Rules[at]?["Kind"] && IsNamed(preset.Rules[at], (string?)rule["Name"] ?? "")) place = (preset, at);
        view.ShowTab(view.RulesTabItem);
        Model.OpenModNamed(mod.Name);
        if (Model.OpenMod.Name != mod.Name) return;
        if (place is not var (found, index))
        {
            Notices.Say(Texts.Get("Files.Details.RuleGone"), NoticeKind.Caution);
            return;
        }
        if (found.IsArmoryPreset) Model.OpenArmoryPart(found.ArmoryPart!.Value);
        else PickPreset(found, control: false, shift: false);
        BringToRule(index);
    }

    private void BringToRule(int index)
    {
        Model.GoToRule(index);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            int line = Model.RuleRows.ToList().FindIndex(row => row.Index == index);
            if (line >= 0) BringLineIntoView(RuleLines, line);
        });
    }

    /// <summary>
    /// Open Rule in Details: this tab, with the mod and rule set a rule of a file's last run came from open, the rule
    /// picked, and its window open. The mod's rules may have changed since the run: then the rule is looked for by its
    /// name, and if it has gone the rule set stays open, with a word about it. A double-click on the rule's line in
    /// Details only shows it (<paramref name="openWindow"/> false).
    /// </summary>
    public void OpenRuleOfRun(RunRecord run, int ruleIndex, FileEntry entry, bool openWindow = true)
    {
        RuleSource? source = run.RuleSources.FirstOrDefault(each => ruleIndex >= each.First && ruleIndex < each.First + each.Count);
        if (source is null) return;
        MainView view = MainView.Of(this);
        // a rule already open keeps its place: another is opened once it is done
        if (view.RefusedForOpenRule()) return;
        view.ShowTab(view.RulesTabItem);
        Model.OpenModNamed(source.Mod);
        if (Model.OpenMod.Name != source.Mod) return;
        string name = run.Result.Stats[ruleIndex].Name;
        int place = ruleIndex - source.First;
        (ModPreset? preset, int index) = source.RuleSet is string ruleSet
            ? (Model.OpenMod.Presets.FirstOrDefault(each => each.Name == ruleSet), place)
            : DivisionChangeRules.SourceOf(Model.OpenMod, entry, place);
        if (preset is null)
        {
            Notices.Say(Texts.Get("Files.Details.RuleGone"), NoticeKind.Caution);
            return;
        }
        if (preset.IsArmoryPreset) Model.OpenArmoryPart(preset.ArmoryPart!.Value);
        else PickPreset(preset, control: false, shift: false);
        if (index >= preset.Rules.Count || !IsNamed(preset.Rules[index], name))
        {
            index = -1;
            for (int each = 0; each < preset.Rules.Count && index < 0; each++)
                if (IsNamed(preset.Rules[each], name)) index = each;
        }
        if (index < 0)
        {
            Notices.Say(Texts.Get("Files.Details.RuleGone"), NoticeKind.Caution);
            return;
        }
        BringToRule(index);
        if (openWindow) OpenRuleWindow();
    }

    private static bool IsNamed(System.Text.Json.Nodes.JsonNode? rule, string name)
    {
        string? own = (string?)rule?["Name"];
        return (string.IsNullOrEmpty(own) ? "(unnamed)" : own) == name;
    }

    /// <summary>Opens the rule window on the selected rule (the HTML app's <c>ruleOpen</c>).</summary>
    /// <param name="several">Whether it opens on all the selected rules as one.</param>
    public void OpenRuleWindow(bool several = false)
    {
        if (Model.OpenRule is null || History is null) return;
        activeList = KeyList.None;
        MainView view = MainView.Of(this);
        view.PlaceRuleLayer();
        view.RuleWindow.Open(Model, History, several);
    }

    /// <summary>The rule window closed: the rule list takes the keys and the keyboard again, its edge in the accent colour.</summary>
    public void RuleWindowClosed()
    {
        SetActiveList(KeyList.Rules);
        RuleBox.Focus();
        if (listOfLeftOut is not null) ShowLeftOutAgain();
    }

    private void RuleSwitchClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: RuleRow row } box) return;
        Model.SetRuleOn(row.Index, box.IsChecked == true);
        // a rule made from the Armory is refused (with its notice) and stays as it is: the switch shows that again, as
        // the list, unchanged, is not drawn again and the switch was left looking switched off
        box.IsChecked = row.Index < Model.Rules.Count && !JsonValues.IsFalse(Model.Rules[row.Index]?["Enabled"]);
    }

    /// <summary>A group heading's button folds or unfolds its rules; with Alt held, every group's.</summary>
    private void RuleButtonClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RuleRow row }) return;
        if (IsForEveryFolder) Model.FoldAllGroups(collapsed: !row.IsFolded);
        else Model.ToggleFold(row.Index);
    }

    /// <summary>"New rule ▾": the menu of rule types opens above the button.</summary>
    private void NewRuleClicked(object sender, RoutedEventArgs e) => Menus.ShowAbove(NewRuleButton, NewRuleChoices());

    /// <summary>
    /// The rule types, in the order of the old dropdown, each with its symbol, and a tooltip on what it does; Group and
    /// Variable, which organise the others, after a line.
    /// </summary>
    internal IEnumerable<MenuChoice?> NewRuleChoices()
    {
        foreach ((string kind, string label) in RuleLoading.Kinds)
        {
            if (kind == "Check") yield return Menus.Line;
            (string symbol, string colour) = RuleRow.SymbolOf(kind);
            yield return new MenuChoice(RuleKindNames.Of(kind), () => AddRule(kind), Key: kind == "Edit" ? "Ctrl+N" : "",
                Tip: RuleRow.SummaryOf(kind), Symbol: symbol, SymbolColour: colour);
        }
    }

    /// <summary>
    /// The Units tab's "New Rule for This Unit" and the like: an Edit rule for some descriptors, one condition each
    /// ("Descriptor Title", "Is Equal To"), any of which it matches. It is added below the selected rule, this tab
    /// comes to the front, and the rule opens, to choose what it changes.
    /// </summary>
    /// <param name="name">The rule's name, such as the unit's.</param>
    /// <param name="descriptors">The descriptors' names, such as "Descriptor_Unit_M1A1_Abrams_US".</param>
    /// <param name="file">The file the descriptors are in: a rule set made to hold the rule applies to it.</param>
    public void AddRuleFor(string name, IReadOnlyList<string> descriptors, string? file = null)
    {
        // a rule already open keeps its place: another is made once it is done
        if (MainView.Of(this).RefusedForOpenRule()) return;
        JsonObject rule = RuleLoading.NewRule("Edit");
        rule["Name"] = name;
        var conditions = new JsonArray();
        foreach (string descriptor in descriptors)
        {
            JsonObject condition = RuleLoading.NewCondition();
            condition["Operator"] = "Is Equal To";
            condition["Value"] = descriptor;
            conditions.Add(condition);
        }
        rule["Conditions"] = conditions;
        Model.AddRule(rule, file);
        MainView view = MainView.Of(this);
        view.ShowTab(view.RulesTabItem);
        OpenRuleWindow();
    }

    /// <summary>Adds a rule of a type below the selected one, and opens it.</summary>
    private void AddRule(string kind)
    {
        Model.NewRule(kind);
        OpenRuleWindow();
    }


    /// <summary>"Copy" and Ctrl+C: the selected rules go to the clipboard, each marked as a rule. Returns whether they were copied; a Cut (<paramref name="say"/> false) says so itself, in one message.</summary>
    private bool CopyRules(bool say = true)
    {
        IReadOnlyList<int> picked = Model.SelectedRules;
        if (picked.Count == 0) { Model.Say(Texts.Get("Rules.Rule.SelectToCopy"), NoticeKind.Caution); return false; }
        if (!CopyToClipboard(RulesModel.TextOf(picked.Select(place => Model.Rules[place])))) return false;
        Model.ForgetCut();
        if (say) Model.Say(Texts.Get("Rules.Copied", ("what", RulesModel.CountRules(picked.Count))));
        return true;
    }
}
