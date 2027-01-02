using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Mods;
using EasyNdf.App.Rules;
using EasyNdf.App.Text;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Rules tab's keys and right-click menus. The keys act on the list clicked last (the HTML app's <c>active</c>): the
/// preset list, the Armory Changes list or the rule list, whose edge then shows in the accent colour.
/// </summary>
public partial class RulesPage
{
    /// <summary>The lists the keys can act on. Armory is the Armory Changes list: its keys act on presets too.</summary>
    private enum KeyList { None, Mods, Presets, Armory, Rules }

    private KeyList activeList;

    /// <summary>"Do not ask again" for deleting group headings, until the app is closed.</summary>
    private static bool groupHeadingsNeedNoQuestion;

    /// <summary>
    /// A click anywhere on the tab says which list the keys act on: the rule list or its Copy and Paste buttons, the
    /// preset list or its buttons, or neither.
    /// </summary>
    private void PageMouseDown(object sender, MouseButtonEventArgs e)
    {
        // a right-click picks the list without lighting its edge, as in the HTML app, where only a click does that
        if (e.ChangedButton != MouseButton.Left) return;
        var clicked = e.OriginalSource as DependencyObject;
        KeyList list = IsInside(clicked, RuleBox) ? KeyList.Rules
            : IsInside(clicked, PresetBox, NewPresetButton, RenamePresetButton, DuplicatePresetButton, DeletePresetButton) ? KeyList.Presets
            : IsInside(clicked, ArmoryBox) ? KeyList.Armory
            : IsInside(clicked, ModBox, RenameModButton, ExportModButton, WatermarkButton, DeleteModButton) ? KeyList.Mods
            : KeyList.None;
        SetActiveList(list);
        // a click on a line gives its list the keyboard, so the arrow keys go on from there; a switch or button keeps it
        if (BoxOf(list) is Bevel box && IsInside(clicked, box) && !IsInControl(clicked)) box.Focus();
    }

    /// <summary>The sunken box of a list that takes the keyboard; null for the Armory Changes list and for none.</summary>
    private Bevel? BoxOf(KeyList list) => list switch
    {
        KeyList.Mods => ModBox,
        KeyList.Presets => PresetBox,
        KeyList.Rules => RuleBox,
        _ => null,
    };

    /// <summary>Whether an element is a button, switch, text box or scroll bar, or inside one, which takes the keyboard itself.</summary>
    private static bool IsInControl(DependencyObject? element)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.Primitives.ScrollBar) return true;
            if (at is Bevel) return false;
        }
        return false;
    }

    /// <summary>A list got the keyboard, by a click or by Tab: the keys act on it, and its edge shows in the accent colour.</summary>
    private void ListGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        KeyList list = sender == ModBox ? KeyList.Mods : sender == PresetBox ? KeyList.Presets : KeyList.Rules;
        if (activeList != list) SetActiveList(list);
    }

    /// <summary>
    /// The keys of the list that has the keyboard: Up and Down move to the line above or below (Shift with them selects
    /// on, in the rule set and rule lists), Home and End go to the first or last line, Enter opens the line (a rule opens
    /// its window; a rule set hands the keyboard to its rules) and Space switches a mod or the selected rules on or off.
    /// The other keys go on to the tab's shortcuts.
    /// </summary>
    private void ListKeyDown(object sender, KeyEventArgs e)
    {
        // a switch or button in a line takes Space and Enter itself (Space presses it); the arrows still move the list
        bool fromLine = !ReferenceEquals(e.OriginalSource, sender);
        if (fromLine && e.Key is Key.Space or Key.Enter) return;
        ModifierKeys keys = Keyboard.Modifiers;
        if (keys.HasFlag(ModifierKeys.Control) || keys.HasFlag(ModifierKeys.Alt)) return;
        bool shift = keys.HasFlag(ModifierKeys.Shift);
        bool handled = sender == ModBox ? ModListKey(e.Key)
            : sender == PresetBox ? PresetListKey(e.Key, shift)
            : RuleListKey(e.Key, shift);
        if (!handled) return;
        e.Handled = true;
        // the lines are made again as the selection moves, the switch that had the keyboard with them: the list takes it
        if (fromLine) ((UIElement)sender).Focus();
    }

    /// <summary>Where a key moves to in a list of a number of lines from a line (-1 for none): the line above, below, first or last; null for any other key.</summary>
    private static int? StepTo(Key key, int at, int count) => key switch
    {
        Key.Up => Math.Max(0, at - 1),
        Key.Down => Math.Min(count - 1, at + 1),
        Key.Home => 0,
        Key.End => count - 1,
        _ => null,
    };

    /// <summary>A key in the mod list: the arrows open the mod above or below; Space switches the open mod on or off.</summary>
    private bool ModListKey(Key key)
    {
        IReadOnlyList<Mod> mods = [.. ModStack.Ordered.Where(Model.Shows)];
        if (mods.Count == 0 || Model.HasNoMod) return false;
        int at = mods.ToList().IndexOf(Model.OpenMod);
        if (key == Key.Space)
        {
            ModStack.SetOn(Model.OpenMod, !ModStack.IsOn(Model.OpenMod));
            ShowMods();
            return true;
        }
        // a mod opens as soon as it is chosen: Enter hands the keyboard on to its rule sets
        if (key == Key.Enter)
        {
            PresetBox.Focus();
            return true;
        }
        if (StepTo(key, at, mods.Count) is not int to) return false;
        if (to != at) Model.OpenModNamed(mods[to].Name);
        BringLineIntoView(ModLines, LineOf(ModLines, line => (line as ModLine)?.Mod == mods[to]));
        return true;
    }

    /// <summary>A key in the rule set list: the arrows open the rule set above or below; Enter hands the keyboard to its rules.</summary>
    private bool PresetListKey(Key key, bool shift)
    {
        IReadOnlyList<ModPreset> presets = Model.ShownPresets;
        if (presets.Count == 0) return false;
        int at = Model.OpenPreset is ModPreset open ? presets.ToList().IndexOf(open) : -1;
        if (key == Key.Enter)
        {
            RuleBox.Focus();
            return true;
        }
        if (StepTo(key, at, presets.Count) is not int to) return false;
        PickPreset(presets[to], control: false, shift: shift);
        BringLineIntoView(PresetLines, LineOf(PresetLines, line => (line as PresetLine)?.Preset == presets[to]));
        return true;
    }

    /// <summary>The place of a line in a list whose groups' headings are lines too; -1 for one folded away.</summary>
    private static int LineOf(System.Windows.Controls.ItemsControl list, Func<object, bool> isIt) => list.Items.Cast<object>().ToList().FindIndex(line => isIt(line));

    /// <summary>A key in the rule list: the arrows select the rule above or below; Enter opens it; Space switches the selected rules on or off.</summary>
    private bool RuleListKey(Key key, bool shift)
    {
        IReadOnlyList<RuleRow> rows = Model.RuleRows;
        if (rows.Count == 0) return false;
        int at = rows.ToList().FindIndex(row => row.Index == Model.CurrentRule);
        switch (key)
        {
            case Key.Enter:
                if (Model.SelectedRules.Count == 1) { Model.SelectOnly(Model.SelectedRules[0]); OpenRuleWindow(); }
                else if (Model.RulesToConfigure.Count > 1) OpenRuleWindow(several: true);
                return true;
            case Key.Space:
                if (at >= 0) Model.SetSelectedRulesOn(!rows[at].IsOn);
                return true;
        }
        if (StepTo(key, at, rows.Count) is not int to) return false;
        Model.ClickRule(rows[to].Index, control: false, shift: shift);
        BringLineIntoView(RuleLines, to);
        return true;
    }

    /// <summary>
    /// Scrolls a list so a line shows. The rule list makes only the lines in view, so a line not made yet is brought in
    /// by its panel, which makes it.
    /// </summary>
    internal static void BringLineIntoView(System.Windows.Controls.ItemsControl list, int index)
    {
        list.UpdateLayout();
        // a line the list does not hold (yet): asked for after the list was given fewer lines, as a Details list
        // showing another file's run, scrolling to it threw
        if (index < 0 || index >= list.Items.Count) return;
        if (list.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement line) { line.BringIntoView(); return; }
        if (PanelOf(list) is System.Windows.Controls.VirtualizingStackPanel panel) panel.BringIndexIntoViewPublic(index);
    }

    /// <summary>The panel that holds a list's lines.</summary>
    private static System.Windows.Controls.VirtualizingStackPanel? PanelOf(DependencyObject element)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(element, i);
            if (child is System.Windows.Controls.VirtualizingStackPanel panel) return panel;
            if (PanelOf(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>Whether an element is one of the areas given, or inside one.</summary>
    private static bool IsInside(DependencyObject? element, params FrameworkElement[] areas)
    {
        for (DependencyObject? at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (areas.Contains(at)) return true;
        return false;
    }

    /// <summary>Makes a list the one the keys act on; its edge shows in the accent colour (#ruleList.active).</summary>
    private void SetActiveList(KeyList list)
    {
        activeList = list;
        ShowActive(ModBox, list == KeyList.Mods);
        ShowActive(PresetBox, list == KeyList.Presets);
        ShowActive(ArmoryBox, list == KeyList.Armory);
        ShowActive(RuleBox, list == KeyList.Rules);
    }

    private static void ShowActive(Bevel box, bool isActive)
    {
        if (isActive)
        {
            box.SetResourceReference(Bevel.TopLeftProperty, "accent");
            box.SetResourceReference(Bevel.BottomRightProperty, "accent");
        }
        else
        {
            // back to the sunken edges the list's style gives
            box.ClearValue(Bevel.TopLeftProperty);
            box.ClearValue(Bevel.BottomRightProperty);
        }
    }

    /// <summary>A key the focused control did not take (see <see cref="MainView.HandleShortcut"/>).</summary>
    public void HandleShortcut(KeyEventArgs e)
    {
        // Ctrl+F: the search box, from anywhere on the tab
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            SearchBar.FocusBox();
            return;
        }
        // Keys typed in a text box or a dropdown are theirs.
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox or System.Windows.Controls.ComboBox or System.Windows.Controls.ComboBoxItem) return;
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool plain = Keyboard.Modifiers == ModifierKeys.None;

        // Paste works anywhere on the tab; the rest acts on the list clicked last, except the fold keys below.
        if (control && e.Key == Key.V)
        {
            e.Handled = true;
            if (ClipboardText() is { Length: > 0 } text) Paste(text);
            return;
        }
        // as do Expand all and Collapse all: a preset clicked last still has its rule list's groups shown beside it
        if (IsCollapseAllKey(e) || IsExpandAllKey(e))
        {
            e.Handled = true;
            Model.FoldAllGroups(collapsed: IsCollapseAllKey(e));
            return;
        }
        // where the search found nothing, nothing is selected to act on
        if (activeList == KeyList.Mods && Model.HasNoMod || activeList is KeyList.Presets or KeyList.Armory && Model.ShownPreset is null) return;
        if (activeList == KeyList.Mods)
        {
            // the open mod moves up or down: the mods run in the list's order
            if (control && e.Key == Key.Up) { e.Handled = true; MoveOpenMod(-1); }
            else if (control && e.Key == Key.Down) { e.Handled = true; MoveOpenMod(+1); }
            else if (plain && e.Key == Key.F2) { e.Handled = true; RenameModClicked(this, e); }
            else if (e.Key == Key.Delete && KeyboardHelp.NoneOrShift()) { e.Handled = true; DeleteModClicked(this, e); }
        }
        // Escape: what was cut stays where it is
        if (plain && e.Key == Key.Escape && Model.CancelCut())
        {
            e.Handled = true;
            return;
        }
        if (activeList is KeyList.Presets or KeyList.Armory)
        {
            // a rule set moves up or down among those of its group: the rule sets run in the list's order; the Armory's parts are one at a time
            // a group whose heading was clicked last moves among the groups instead
            if (control && e.Key is Key.Up or Key.Down && activeList == KeyList.Presets)
            {
                e.Handled = true;
                int direction = e.Key == Key.Up ? -1 : +1;
                MovePresets(direction);
            }
            else if (control && e.Key == Key.A && activeList == KeyList.Presets) { e.Handled = true; Model.SelectAllPresets(); }
            else if (control && e.Key == Key.C) { e.Handled = true; CopyPresets(); }
            else if (control && e.Key == Key.X) { e.Handled = true; _ = CutPresets(); }
            else if (e.Key == Key.Delete && KeyboardHelp.NoneOrShift()) { e.Handled = true; DeletePresetClicked(this, e); }
        }
        else if (activeList == KeyList.Rules)
        {
            if (control && e.Key == Key.Up) { e.Handled = true; MoveSelectedRules(-1); }
            else if (control && e.Key == Key.Down) { e.Handled = true; MoveSelectedRules(+1); }
            else if (control && e.Key == Key.A) { e.Handled = true; Model.SelectAllRules(); }
            else if (control && e.Key == Key.C) { e.Handled = true; CopyRules(); }
            else if (control && e.Key == Key.X) { e.Handled = true; _ = CutRules(); }
            else if (control && e.Key == Key.N) { e.Handled = true; AddRule("Edit"); }
            else if (e.Key == Key.Delete && KeyboardHelp.NoneOrShift()) { e.Handled = true; _ = DeleteSelectedRules(); }
            else if (plain && e.Key == Key.Enter && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase)
            {
                e.Handled = true;
                if (Model.SelectedRules.Count == 1) { Model.SelectOnly(Model.SelectedRules[0]); OpenRuleWindow(); }
                else if (Model.RulesToConfigure.Count > 1) OpenRuleWindow(several: true);
            }
        }
    }

    /// <summary>
    /// Moves the group whose heading was clicked last, else the selected rule sets, up or down: past the next one shown
    /// while a search shows some of them.
    /// </summary>
    private void MovePresets(int direction)
    {
        if (keyGroup is string group && Model.PresetGroupExists(group)) MovePresetGroup(group, direction);
        else if (Model.NarrowsRuleSets)
        {
            List<ModPreset> picked = [.. Model.ShownPresets.Where(Model.IsSelected)];
            foreach (ModPreset preset in direction < 0 ? picked : Enumerable.Reverse(picked))
                MoveAmongShown(PresetLines, line => (line as PresetLine)?.Preset == preset, direction, (line, target, spot) =>
                {
                    // one held at the end by another stays below or above it
                    if (target is not PresetLine other || !picked.Contains(other.Preset)) DropRuleSet(line, target, spot);
                });
        }
        else Model.MoveSelectedPresets(direction);
    }

    /// <summary>Moves a group of rule sets above or below another: the next one shown, while a search shows some of them.</summary>
    private void MovePresetGroup(string name, int direction)
    {
        if (!Model.NarrowsRuleSets) { Model.MovePresetGroup(name, direction); return; }
        List<PresetGroupLine> shown = [.. PresetLines.Items.OfType<PresetGroupLine>()];
        int at = shown.FindIndex(line => line.Name == name), to = at + direction;
        if (at >= 0 && to >= 0 && to < shown.Count) DropRuleSet(shown[at], shown[to], direction < 0 ? DropSpot.Before : DropSpot.After);
    }

    // ---- acting on the selected rules ----

    /// <summary>Moves the selected rules up or down; with a group heading among them, whole groups move.</summary>
    private void MoveSelectedRules(int direction)
    {
        if (Model.SelectedRules.Count == 0) return;
        if (Model.NarrowsRuleSets) Model.MoveSelectedAmongShown(direction);
        else if (Model.SelectionHasGroupHeading) Model.MoveSelectedGroups(direction);
        else Model.MoveSelectedRules(direction);
    }

    /// <summary>
    /// Deletes the selected rules (the HTML app's <c>opDelete</c>). Deleting a group heading without its rules asks
    /// about that; otherwise the "Ask before deleting" setting asks. Returns whether they were deleted.
    /// </summary>
    private async Task<bool> DeleteSelectedRules()
    {
        IReadOnlyList<int> picked = Model.SelectedRules;
        if (picked.Count == 0) return false;
        if (picked.Any(Model.IsLocked)) return await TakeBackArmoryRules(picked);
        // the rules themselves, to find them again after the question
        List<JsonNode?> rules = [.. picked.Select(place => Model.Rules[place])];
        if (Model.DeletingLeavesGroupRulesBehind)
        {
            if (!await MayDeleteGroupHeading()) return false;
        }
        else if (AppData.Current.Settings["confirmDelete"]?.GetValue<bool>() != false)
        {
            string question = picked.Count == 1 ? Texts.Get("Rules.Rule.DeleteAsk", ("rule", Model.RuleName(picked[0]))) : Texts.Get("Rules.Rule.DeleteAskSeveral", ("count", picked.Count));
            if (!await Messages.Confirm(question, Texts.Get("Rules.Delete"), DialogIcon.Warning)) return false;
        }
        List<int> places = [.. rules.Select(rule => Model.Rules.IndexOf(rule)).Where(place => place >= 0).Order()];
        if (places.Count == 0) return false;
        Model.DeleteRules(places);
        MainView.Of(this).UnitsTab.HandRulesDeleted(Model.OpenMod);
        return true;
    }

    /// <summary>
    /// Deleting rules the Armory made takes back the changes they come from: it asks first, saying which and what goes with
    /// them, then the Armory gives those values back as the game has them (a new division is deleted whole), and its rules
    /// go with them. A group heading of an Armory preset stands for every rule under it. Other rules selected with them are
    /// deleted as usual.
    /// </summary>
    private async Task<bool> TakeBackArmoryRules(IReadOnlyList<int> picked)
    {
        List<JsonNode?> armoryRules = [.. Model.WithRulesUnderGroups(picked).Where(Model.IsLocked).Select(place => Model.Rules[place])];
        List<JsonNode?> otherRules = [.. picked.Where(place => !Model.IsLocked(place)).Select(place => Model.Rules[place])];
        MainView view = MainView.Of(this);
        if (!view.UnitsTab.CanMakeEditableIn(Model.OpenMod))
        {
            await Messages.Tell(view.UnitsTab.ArmoryRulesBlockedReason ?? Texts.Get("Rules.Locked.ArmoryNotRead"), DialogIcon.Error);
            return false;
        }
        if (await AskTakeBack(armoryRules, otherRules.Count(rule => (string?)rule?["Kind"] != "Group")) is not ArmoryTakeBack plan) return false;
        List<int> places = [.. otherRules.Select(rule => Model.Rules.IndexOf(rule)).Where(place => place >= 0).Order()];
        if (places.Count > 0) Model.DeleteRules(places);
        view.UnitsTab.TakeBack(plan, Model.OpenMod);
        return true;
    }

    /// <summary>
    /// The question before rules the Armory made are deleted (<see cref="TakeBackQuestion"/>), with Show in Armory at its
    /// left. Returns what deleting them takes back; null when the user doesn't want it, or they can't go alone.
    /// </summary>
    /// <param name="rules">The rules, all of them the Armory's.</param>
    /// <param name="others">How many rules of the user's own are deleted with them.</param>
    private async Task<ArmoryTakeBack?> AskTakeBack(IReadOnlyList<JsonNode?> rules, int others)
    {
        MainView view = MainView.Of(this);
        ArmoryTakeBack plan = view.UnitsTab.PlanTakeBack(rules, Model.OpenMod);
        TakeBackQuestion question = view.UnitsTab.QuestionFor(plan, rules, others, Model.OpenMod);
        ArmorySubject? shown = null;
        question.ShowThis = subject =>
        {
            shown = subject;
            Messages.Close(DialogChoice.Cancel);
        };
        Button? show = null;
        if (question.Shows is ArmorySubject subject)
        {
            show = new Button { Content = Texts.Get("Rules.Locked.ShowInArmory"), ToolTip = Texts.Get("Rules.Locked.ShowInArmory.Tip"), HorizontalAlignment = HorizontalAlignment.Left };
            show.Click += (_, _) => question.ShowThis(subject);
        }
        DialogAnswer answer = await Messages.Ask(question.Text, new DialogOptions
        {
            Icon = DialogIcon.Warning, Then = question.Then, BesideButtons = show, ShiftSkips = true, InfoOnly = !question.CanDelete,
            Extra = question.Rows.Count > 0 ? FoldingList.Make(question.Rows, Texts.Get("Rules.TakeBack.List")) : null,
            Ok = Texts.Get(question.CanDelete ? "Common.Menu.Delete" : "Common.Cancel"), OkTip = question.CanDelete ? null : Texts.Get("Common.Message.Cancel.Tip"),
        });
        if (shown is not null)
        {
            view.ShowTab(view.UnitsTabItem);
            view.UnitsTab.Show(shown);
            return null;
        }
        return question.CanDelete && answer.Choice == DialogChoice.Ok ? plan : null;
    }

    /// <summary>
    /// Asks before a group heading is deleted without its rules, since they then belong to the group above, or to none
    /// (the HTML app's <c>groupAsk</c>).
    /// </summary>
    private async Task<bool> MayDeleteGroupHeading()
    {
        if (groupHeadingsNeedNoQuestion) return true;
        DialogAnswer answer = await Messages.Ask(Texts.Get("Rules.Group.DeleteAsk"), new DialogOptions { Icon = DialogIcon.Question, Ok = Texts.Get("Common.Menu.Delete"), CheckText = Texts.Get("Rules.Group.DoNotAskAgain") });
        if (answer.Choice != DialogChoice.Ok) return false;
        if (answer.IsChecked) groupHeadingsNeedNoQuestion = true;
        return true;
    }

    /// <summary>
    /// Ctrl+X: the selected rules go to the clipboard and fade, as Windows Explorer cuts files; a paste moves them,
    /// Escape leaves them. Rules the Armory made are cut as before (copied, then deleted, which takes their changes back).
    /// </summary>
    private async Task CutRules()
    {
        IReadOnlyList<int> picked = Model.SelectedRules;
        if (picked.Count == 0) { Model.Say(Texts.Get("Rules.Rule.SelectToCut"), NoticeKind.Caution); return; }
        int count = picked.Count;
        // nothing is cut when the copy failed, as when another program has the clipboard open
        if (!CopyRules(say: false)) return;
        if (picked.Any(Model.IsLocked))
        {
            if (await DeleteSelectedRules()) Model.Say(Texts.Get("Rules.Cut", ("what", RulesModel.CountRules(count))));
            return;
        }
        Model.CutSelectedRules(ClipboardText());
    }

    /// <summary>Ctrl+X: the selected rule sets go to the clipboard and fade; a paste in another mod moves them there.</summary>
    private Task CutPresets()
    {
        if (Model.SelectedPresets.Count == 0 || !CopyPresets(say: false)) return Task.CompletedTask;
        Model.CutSelectedPresets(ClipboardText());
        return Task.CompletedTask;
    }

    // ---- right-click menus ----

    /// <summary>A right-click in the rule list: the menu for the rule under the mouse, or for the list.</summary>
    private void RuleListRightClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Menus.Show((FrameworkElement)sender, RuleMenu(RowUnder(e.OriginalSource)));
    }

    /// <summary>
    /// The rule list's right-click menu: for a rule, which is selected first unless it is already; or, with no rule under
    /// the mouse, for the list.
    /// </summary>
    internal IEnumerable<MenuChoice?> RuleMenu(RuleRow? row)
    {
        IEnumerable<MenuChoice?> tail =
        [
            new MenuChoice(Texts.Get("Rules.Menu.CreateNewRule"), () => Menus.Show(RuleBox, NewRuleChoices())),
            new MenuChoice(Texts.Get("Common.Menu.Paste"), () => PasteClicked(this, new RoutedEventArgs()), Key: "Ctrl+V"),
            .. FoldChoices(),
            .. UndoChoices(),
        ];
        if (Model.OpenPreset is null) return tail;
        activeList = KeyList.Rules;
        if (row is null) return tail;

        if (!Model.SelectedRules.Contains(row.Index))
        {
            Model.SelectOnly(row.Index);
            Model.Refresh();
        }
        int count = Model.SelectedRules.Count;
        bool isOn = row.IsOn;
        // several rules are configured as one; those the Armory made are left out
        int together = Model.RulesToConfigure.Count;
        return
        [
            count > 1
                ? new MenuChoice(Texts.Get("Common.Menu.ConfigureSeveral", ("what", RulesModel.CountRules(Math.Max(together, 2)))), () => OpenRuleWindow(several: true), IsEnabled: together > 1, Key: "Enter")
                : new MenuChoice(Texts.Get("Common.Menu.Configure"), () => { Model.SelectOnly(row.Index); OpenRuleWindow(); }, Key: "Enter"),
            new MenuChoice(Texts.Get("Common.Menu.Duplicate"), Model.DuplicateSelectedRules),
            new MenuChoice(Texts.Get("Common.Menu.MoveUp"), () => MoveSelectedRules(-1), Key: "Ctrl+Up"),
            new MenuChoice(Texts.Get("Common.Menu.MoveDown"), () => MoveSelectedRules(+1), Key: "Ctrl+Down"),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.CutSeveral", ("what", RulesModel.CountRules(count))) : Texts.Get("Common.Menu.Cut"), () => _ = CutRules(), Key: "Ctrl+X"),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.CopySeveral", ("what", RulesModel.CountRules(count))) : Texts.Get("Common.Menu.Copy"), () => CopyRules(), Key: "Ctrl+C"),
            new MenuChoice(isOn ? Texts.Get("Common.Menu.Disable") : Texts.Get("Common.Menu.Enable"), () => Model.SetSelectedRulesOn(!isOn)),
            // a rule or group heading the Armory made, as the rule popup has it
            row.IsLocked && count == 1 ? new MenuChoice(Texts.Get("Rules.Locked.MakeEditable"), () => _ = MakeEditable(row.Index)) : null,
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.DeleteSeveral", ("what", RulesModel.CountRules(count))) : Texts.Get("Common.Menu.Delete"), () => _ = DeleteSelectedRules(), Key: "Delete"),
            Menus.Line,
            .. tail,
        ];
    }

    /// <summary>
    /// Make Editable from the rule list (its right-click menu, or a click on its lock), as the rule popup has it: asked
    /// first, then the rule's change, or every change under a group heading, is kept by hand from now on.
    /// </summary>
    internal async Task MakeEditable(int place)
    {
        if (place < 0 || place >= Model.Rules.Count || Model.Rules[place] is not JsonNode rule || !Model.IsLocked(place)) return;
        MainView view = MainView.Of(this);
        if (view.RefusedForOpenRule()) return;
        // said before asking: the Armory remakes the rules, so it must have read the mod's game
        if (!view.UnitsTab.CanMakeEditableIn(Model.OpenMod))
        {
            await Messages.Tell(view.UnitsTab.ArmoryRulesBlockedReason ?? Texts.Get("Rules.Locked.ArmoryNotRead"), DialogIcon.Error);
            return;
        }
        if (!await Messages.Confirm(Texts.Get("Rules.Locked.MakeEditable.Ask"), Texts.Get("Rules.Locked.MakeEditable"), DialogIcon.Warning)) return;
        await view.UnitsTab.MakeEditable(rule, Model.OpenMod);
    }

    /// <summary>A click on a rule's lock: Make Editable, asked first.</summary>
    private void LockClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RuleRow row }) return;
        e.Handled = true;
        _ = MakeEditable(row.Index);
    }

    /// <summary>
    /// A right-click in the preset list or the Armory Changes list: the menu for the preset under the mouse, or for the
    /// list. An Armory preset is named after its part, so it cannot be renamed.
    /// </summary>
    private void PresetListRightClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var owner = (FrameworkElement)sender;
        activeList = sender == ArmoryBox ? KeyList.Armory : KeyList.Presets;
        IEnumerable<MenuChoice?> tail =
        [
            // a new rule set first, the most used
            new MenuChoice(Texts.Get("Rules.Menu.CreateNewPreset"), () => NewPresetClicked(this, e)),
            new MenuChoice(Texts.Get("Rules.Menu.NewGroup"), () => NewPresetGroup(withSelected: false)),
            new MenuChoice(Texts.Get("Common.Menu.Paste"), () => PasteClicked(this, e), Key: "Ctrl+V"),
            .. UndoChoices(),
        ];
        if (UnderMouse<PresetGroupLine>(e.OriginalSource) is PresetGroupLine heading)
        {
            keyGroup = heading.Name;
            Model.Refresh();
            Menus.Show(owner,
            [
                new MenuChoice(Texts.Get("Common.Menu.MoveUp"), () => MovePresetGroup(heading.Name, -1), Key: "Ctrl+Up"),
                new MenuChoice(Texts.Get("Common.Menu.MoveDown"), () => MovePresetGroup(heading.Name, +1), Key: "Ctrl+Down"),
                new MenuChoice(Texts.Get(heading.IsFolded ? "Rules.Menu.UnfoldGroup" : "Rules.Menu.FoldGroup"), () => Model.FoldPresetGroup(heading.Name, !heading.IsFolded)),
                new MenuChoice(Texts.Get("Rules.Menu.RenameGroup"), () => RenamePresetGroup(heading.Name)),
                new MenuChoice(Texts.Get("Rules.Menu.DeleteGroup"), () => Model.DeletePresetGroup(heading.Name), Tip: Texts.Get("Rules.Menu.DeleteGroup.Tip")),
                Menus.Line,
                .. tail,
            ]);
            return;
        }
        if (PresetUnder(e.OriginalSource) is not ModPreset preset) { Menus.Show(owner, tail); return; }

        if (!Model.IsSelected(preset)) PickPreset(preset, control: false, shift: false);
        int count = Model.SelectedPresets.Count;
        string several = RulesModel.Count(count);
        Menus.Show(owner,
        [
            new MenuChoice(Texts.Get("Common.Menu.Rename"), () => RenamePresetClicked(this, e), IsEnabled: count == 1 && !preset.IsArmoryPreset),
            new MenuChoice(Texts.Get("Rules.Menu.AppliesTo"), () => OpenAppliesTo(preset), IsEnabled: count == 1 && !preset.IsArmoryPreset),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.DuplicateSeveral", ("what", several)) : Texts.Get("Common.Menu.Duplicate"), Model.DuplicatePresets),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.CopySeveral", ("what", several)) : Texts.Get("Common.Menu.Copy"), () => CopyPresets(), Key: "Ctrl+C"),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.CutSeveral", ("what", several)) : Texts.Get("Common.Menu.Cut"), () => _ = CutPresets(), Key: "Ctrl+X"),
            new MenuChoice(count > 1 ? Texts.Get("Common.Menu.DeleteSeveral", ("what", several)) : Texts.Get("Common.Menu.Delete"), () => DeletePresetClicked(this, e), Key: "Delete"),
            Menus.Line,
            // up or down among those of its group: the rule sets run in the list's order
            new MenuChoice(Texts.Get("Common.Menu.MoveUp"), () => MovePresets(-1), IsEnabled: !preset.IsArmoryPreset, Key: "Ctrl+Up"),
            new MenuChoice(Texts.Get("Common.Menu.MoveDown"), () => MovePresets(+1), IsEnabled: !preset.IsArmoryPreset, Key: "Ctrl+Down"),
            // the groups to move it to, its own ticked; a new one; or none
            MenuChoice.Submenu(Texts.Get("Rules.Menu.MoveToGroup"),
            [
                .. Model.PresetGroups.Select(group => (MenuChoice?)new MenuChoice(group.Name, () => Model.MovePresetsToGroup(group.Name),
                    IsEnabled: preset.Group != group.Name || count > 1, Symbol: preset.Group == group.Name ? "✓" : "")),
                Model.PresetGroups.Count > 0 ? Menus.Line : null,
                new MenuChoice(Texts.Get("Rules.Menu.NewGroup"), () => NewPresetGroup(withSelected: true)),
                new MenuChoice(Texts.Get("Rules.Menu.NoGroup"), () => Model.MovePresetsToGroup(null), IsEnabled: preset.Group is not null || count > 1),
            ]) with { IsEnabled = !preset.IsArmoryPreset },
            Menus.Line,
            .. tail,
        ]);
    }

    /// <summary>Ctrl+Shift+[ collapses every group of the rule list, as VS Code folds with it; the file list's folders use it too.</summary>
    internal static bool IsCollapseAllKey(KeyEventArgs e) =>
        e.Key == Key.OemOpenBrackets && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift);

    /// <summary>Ctrl+Shift+] expands every group again.</summary>
    internal static bool IsExpandAllKey(KeyEventArgs e) =>
        e.Key == Key.OemCloseBrackets && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift);

    /// <summary>Alt held at a click on a folder's arrow: every folder of the list opens or closes with it, as with the keys above.</summary>
    internal static bool IsForEveryFolder => Keyboard.Modifiers == ModifierKeys.Alt;

    /// <summary>"Expand all" and "Collapse all" in the rule list's menu, when the preset has groups.</summary>
    private IEnumerable<MenuChoice?> FoldChoices()
    {
        if (Model.OpenPreset is null || !Model.HasGroups) return [];
        return
        [
            new MenuChoice(Texts.Get("Files.ExpandAll"), () => Model.FoldAllGroups(collapsed: false), Key: "Ctrl+Shift+]"),
            new MenuChoice(Texts.Get("Files.CollapseAll"), () => Model.FoldAllGroups(collapsed: true), Key: "Ctrl+Shift+["),
        ];
    }

    /// <summary>Undo and Redo at the end of the lists' menus, as there are no buttons for them.</summary>
    private IEnumerable<MenuChoice?> UndoChoices() =>
    [
        Menus.Line,
        new MenuChoice(Texts.Get("Common.Menu.Undo"), () => MainView.Of(this).Undo(), History?.CanUndo == true, "Ctrl+Z"),
        new MenuChoice(Texts.Get("Common.Menu.Redo"), () => MainView.Of(this).Redo(), History?.CanRedo == true, "Ctrl+Y"),
    ];

    /// <summary>
    /// A right-click on the mod list: on a mod, it opens, and the menu acts on it; on the list's empty part, the menu
    /// has only New and Import.
    /// </summary>
    private void ModListRightClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var onMod = new List<MenuChoice?>();
        if (UnderMouse<ModGroupLine>(e.OriginalSource) is ModGroupLine heading)
        {
            ModGroup group = heading.Group;
            IReadOnlyList<ModGroup> groups = [.. ModStack.Layout.OfType<ModGroup>()];
            onMod =
            [
                new MenuChoice(Texts.Get(group.IsOn ? "Rules.Menu.ModOff" : "Rules.Menu.ModOn"), () => { ModStack.ChangeGroup(group.Name, group with { IsOn = !group.IsOn }); ShowMods(); }),
                new MenuChoice(Texts.Get(heading.IsFolded ? "Rules.Menu.UnfoldGroup" : "Rules.Menu.FoldGroup"), () => FoldModGroup(heading)),
                new MenuChoice(Texts.Get("Rules.Menu.MoveModUp"), () => { ModStack.MoveGroup(group.Name, -1); ShowMods(); }, IsEnabled: groups[0].Name != group.Name),
                new MenuChoice(Texts.Get("Rules.Menu.MoveModDown"), () => { ModStack.MoveGroup(group.Name, +1); ShowMods(); }, IsEnabled: groups[^1].Name != group.Name),
                Menus.Line,
                new MenuChoice(Texts.Get("Rules.Menu.RenameGroup"), () => RenameModGroup(group)),
                new MenuChoice(Texts.Get("Rules.Menu.DeleteGroup"), () => { ModStack.DeleteGroup(group.Name); ShowMods(); }, Tip: Texts.Get("Rules.Menu.DeleteGroup.Tip")),
                Menus.Line,
            ];
        }
        else if (ModUnder(e.OriginalSource) is Mod mod)
        {
            Model.OpenModNamed(mod.Name);
            IReadOnlyList<Mod> ordered = ModStack.Ordered;
            bool isOn = ModStack.IsOn(mod);
            onMod =
            [
                new MenuChoice(Texts.Get("Rules.Menu.Properties"), () => _ = EditModProperties(mod)),
                Menus.Line,
                new MenuChoice(Texts.Get("Rules.Menu.MoveModUp"), () => MoveOpenMod(-1), IsEnabled: !ReferenceEquals(ordered[0], mod), Key: "Ctrl+↑"),
                new MenuChoice(Texts.Get("Rules.Menu.MoveModDown"), () => MoveOpenMod(+1), IsEnabled: !ReferenceEquals(ordered[^1], mod), Key: "Ctrl+↓"),
                // the groups to move it to, its own ticked; a new one, its heading above the mod; or none
                MenuChoice.Submenu(Texts.Get("Rules.Menu.MoveToGroup"),
                [
                    .. ModStack.Layout.OfType<ModGroup>().Select(group => (MenuChoice?)new MenuChoice(group.Name, () => { ModStack.MoveToGroup(mod, group.Name); ShowMods(); },
                        IsEnabled: ModStack.GroupOf(mod)?.Name != group.Name, Symbol: ModStack.GroupOf(mod)?.Name == group.Name ? "✓" : "")),
                    ModStack.Layout.OfType<ModGroup>().Any() ? Menus.Line : null,
                    new MenuChoice(Texts.Get("Rules.Menu.NewGroup"), () => NewModGroup(mod)),
                    new MenuChoice(Texts.Get("Rules.Menu.NoGroup"), () => { ModStack.MoveToGroup(mod, null); ShowMods(); }, IsEnabled: ModStack.GroupOf(mod) is not null),
                ]),
                Menus.Line,
                // the switch, the game, the name and the watermark are in Properties (and the switch on the line itself)
                new MenuChoice(Texts.Get("Rules.Menu.MakeCopy"), () => CopyModClicked(this, e)),
                MenuChoice.Submenu(Texts.Get("Rules.ExportMod"),
                [
                    new MenuChoice(Texts.Get("Rules.Menu.ToFile"), () => ExportModClicked(this, e)),
                    new MenuChoice(Texts.Get("Rules.Menu.ToClipboard"), () => CopyModToClipboardClicked(this, e), Tip: Texts.Get("Rules.Menu.ToClipboard.Tip")),
                    new MenuChoice(Texts.Get("Rules.Menu.ToClipboardJson"), () => CopyModJsonToClipboardClicked(this, e), Tip: Texts.Get("Rules.Menu.ToClipboardJson.Tip")),
                ]),
                new MenuChoice(Texts.Get("Rules.Menu.DeleteMod"), () => DeleteModClicked(this, e), Key: "Del"),
                Menus.Line,
            ];
        }
        Menus.Show((FrameworkElement)sender,
        [
            .. onMod,
            new MenuChoice(Texts.Get("Rules.Menu.CreateNewMod"), () => NewModClicked(this, e)),
            MenuChoice.Submenu(Texts.Get("Rules.Mod.ImportTitle"),
            [
                new MenuChoice(Texts.Get("Rules.Menu.FromFile"), () => ImportModClicked(this, e)),
                new MenuChoice(Texts.Get("Rules.Menu.FromClipboard"), () => ImportModFromClipboardClicked(this, e)),
            ]),
            new MenuChoice(Texts.Get("Rules.Menu.NewGroup"), () => NewModGroup(null)),
        ]);
    }

    /// <summary>The line of a kind an element is on, such as a group's heading; null when it is on none.</summary>
    private static T? UnderMouse<T>(object source) where T : class
    {
        for (DependencyObject? at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is FrameworkElement { DataContext: T line }) return line;
        return null;
    }

    /// <summary>The mod of the line an element is on, in the mod list; null when none is.</summary>
    private static Mod? ModUnder(object source)
    {
        for (DependencyObject? at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { DataContext: ModLine line }) return line.Mod;
            if (at is FrameworkElement { DataContext: ModLetter letter }) return letter.Mod;
        }
        return null;
    }

    /// <summary>The rule line an element is on, if any.</summary>
    private static RuleRow? RowUnder(object source)
    {
        for (DependencyObject? at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is FrameworkElement { DataContext: RuleRow row }) return row;
        return null;
    }

    /// <summary>The preset of the line an element is on, in the preset list or the Armory Changes list; null when none is.</summary>
    private static ModPreset? PresetUnder(object source)
    {
        for (DependencyObject? at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { DataContext: PresetLine line }) return line.Preset;
            if (at is FrameworkElement { DataContext: ArmoryLine armoryLine }) return armoryLine.Preset;
        }
        return null;
    }
}
