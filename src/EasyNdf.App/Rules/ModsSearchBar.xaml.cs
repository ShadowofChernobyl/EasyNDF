using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using EasyNdf.App.Text;
using EasyNdf.App.Theming;
using EasyNdf.Data.Finding;
using EasyNdf.Engine.Mods;

namespace EasyNdf.App.Rules;

/// <summary>
/// The search bar over the Mods tab's three lists. Typing searches after a short pause, a choice in the filter and the
/// { } button at once. Each choice of the filter says how many rules it would show.
/// </summary>
public partial class ModsSearchBar : UserControl
{
    private RulesModel? model;

    /// <summary>The filter's choices; the words and { } are the box's and the button's.</summary>
    private RuleQuery chosen = new();

    /// <summary>Waits for a pause in typing before searching, as the Files tab's search box does.</summary>
    private readonly DispatcherTimer pause = new() { Interval = TimeSpan.FromMilliseconds(160) };

    /// <summary>What is kept to search quickly goes once nothing was searched for in a while.</summary>
    private readonly DispatcherTimer letGo = new() { Interval = TimeSpan.FromMinutes(1) };

    /// <summary>Whether the boxes are being filled here, when their changes are not the user's.</summary>
    private bool filling;

    /// <summary>Marks each choice of the filter as chosen or not, with its count.</summary>
    private readonly List<Action<FilterCounts?>> choices = [];

    /// <summary>Builds the bar.</summary>
    public ModsSearchBar()
    {
        InitializeComponent();
        pause.Tick += (_, _) => Ask();
        letGo.Tick += (_, _) =>
        {
            letGo.Stop();
            model?.LetGoOfSearch();
        };
        MakeChoices();
        Texts.LanguageChanged += () =>
        {
            MakeChoices();
            ShowFound();
        };
    }

    /// <summary>The tab's data, which searches.</summary>
    public void Use(RulesModel model)
    {
        this.model = model;
        model.FoundChanged += ShowFound;
        model.SearchEnded += () =>
        {
            pause.Stop();
            chosen = new RuleQuery();
            Fill();
        };
        ShowFound();
    }

    /// <summary>Ctrl+F: the keyboard in the box, its text selected.</summary>
    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }

    /// <summary>Asks the model for what the bar says now.</summary>
    private void Ask()
    {
        pause.Stop();
        letGo.Stop();
        model?.Search(chosen with { Words = Box.Text.Trim(), InContents = ContentsButton.IsChecked == true });
    }

    private void WordsTyped(object sender, TextChangedEventArgs e)
    {
        if (filling) return;
        pause.Stop();
        // an emptied box shows everything at once
        if (Box.Text.Trim() == "") Ask();
        else pause.Start();
    }

    private void BoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Box.Text != "")
        {
            e.Handled = true;
            Box.Clear();
        }
        else if (e.Key == Key.Enter && pause.IsEnabled)
        {
            e.Handled = true;
            Ask();
        }
    }

    private void ContentsClicked(object sender, RoutedEventArgs e) => Ask();

    // ---- the filter ----

    private void FilterClicked(object sender, RoutedEventArgs e)
    {
        if (FilterPopup.IsOpen)
        {
            FilterPopup.IsOpen = false;
            return;
        }
        letGo.Stop();
        if (model is not null) model.WantsCounts = true;
        FilterPopup.IsOpen = true;
        ShowFilterButton();
        FileBox.Focus();
    }

    private void FilterClosed(object? sender, EventArgs e)
    {
        if (model is not null) model.WantsCounts = false;
        ShowFilterButton();
        LetGoLater();
    }

    /// <summary>Escape closes the panel, and gives the keyboard back to its button.</summary>
    private void PanelKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        FilterPopup.IsOpen = false;
        FilterButton.Focus();
    }

    private void FileTyped(object sender, TextChangedEventArgs e)
    {
        if (filling) return;
        chosen = chosen with { File = FileBox.Text.Trim() };
        pause.Stop();
        pause.Start();
    }

    /// <summary>× and Clear Filter: nothing chosen, and names alone looked in; the words stay.</summary>
    private void ClearClicked(object sender, RoutedEventArgs e)
    {
        chosen = new RuleQuery();
        filling = true;
        FileBox.Clear();
        ContentsButton.IsChecked = false;
        filling = false;
        Ask();
    }

    private void Choose(RuleQuery now)
    {
        chosen = now;
        Ask();
    }

    /// <summary>The filter's choices in the panel's two columns, each under its heading.</summary>
    private void MakeChoices()
    {
        choices.Clear();
        FirstColumn.Children.Clear();
        SecondColumn.Children.Clear();

        AddHeading(FirstColumn, "Rules.Filter.Kind");
        foreach (string kind in RuleLoading.Kinds.Keys)
            if (kind != "Group") AddTick(FirstColumn, RuleKindNames.Of(kind), Named(kind), () => chosen.Kinds.Contains(kind), () => Choose(chosen with { Kinds = Toggled(chosen.Kinds, kind) }), counts => counts.Kinds.GetValueOrDefault(kind));

        AddHeading(SecondColumn, "Rules.Mods");
        foreach (ModScope scope in Enum.GetValues<ModScope>())
        {
            var radio = new RadioButton { Style = (Style)FindResource("PopupRadio"), Content = ScopeName(scope), GroupName = "ModScope", Height = RowHeight };
            radio.Click += (_, _) => Choose(chosen with { Scope = scope });
            SecondColumn.Children.Add(radio);
            choices.Add(counts =>
            {
                radio.IsChecked = chosen.Scope == scope;
                radio.Tag = counts is null ? "" : Texts.Number(counts.Scopes.GetValueOrDefault(scope));
            });
        }
        AddHeading(SecondColumn, "Editor.FileFilter.Switch");
        foreach (bool isOn in new[] { true, false })
            AddTick(SecondColumn, SwitchName(isOn), null, () => chosen.Switches.Contains(isOn), () => Choose(chosen with { Switches = Toggled(chosen.Switches, isOn) }), counts => counts.Switches.GetValueOrDefault(isOn));
        AddHeading(SecondColumn, "Rules.Filter.MadeIn");
        foreach (bool inArmory in new[] { false, true })
            AddTick(SecondColumn, MadeInName(inArmory), null, () => chosen.MadeInArmory.Contains(inArmory), () => Choose(chosen with { MadeInArmory = Toggled(chosen.MadeInArmory, inArmory) }), counts => counts.MadeInArmory.GetValueOrDefault(inArmory));
        AddHeading(SecondColumn, "Editor.FileFilter.LastRun");
        foreach (RunOutcomes outcome in Outcomes)
            AddTick(SecondColumn, OutcomeName(outcome), null, () => chosen.LastRun.HasFlag(outcome), () => Choose(chosen with { LastRun = chosen.LastRun ^ outcome }), counts => counts.LastRun.GetValueOrDefault(outcome));
        ShowChoices();
    }

    /// <summary>Every choice as high as the others, whatever font its symbol comes from.</summary>
    private const double RowHeight = 22;

    private static void AddHeading(StackPanel column, string textName)
    {
        var heading = new TextBlock { Text = Texts.Get(textName), FontSize = 12, Margin = new Thickness(10, 5, 10, 2) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        column.Children.Add(heading);
    }

    /// <summary>A choice that adds up with others: its name, or something drawn in its place, and how many rules it would show.</summary>
    private void AddTick(StackPanel column, string name, UIElement? drawn, Func<bool> isChosen, Action toggle, Func<FilterCounts, int> count)
    {
        var tick = new CheckBox { Style = (Style)FindResource("PopupTick"), Content = drawn ?? (object)name, Height = RowHeight };
        System.Windows.Automation.AutomationProperties.SetName(tick, name);
        tick.Click += (_, _) => toggle();
        column.Children.Add(tick);
        choices.Add(counts =>
        {
            tick.IsChecked = isChosen();
            tick.Tag = counts is null ? "" : Texts.Number(count(counts));
        });
    }

    /// <summary>A rule type with its symbol, as the rule list has it.</summary>
    private static StackPanel Named(string kind)
    {
        (string symbol, string color) = RuleRow.SymbolOf(kind);
        var mark = new TextBlock { Text = symbol, Width = 18, TextAlignment = TextAlignment.Center, FontSize = 13, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        ThemeColour.SetForeground(mark, color);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, new TextBlock { Text = RuleKindNames.Of(kind), VerticalAlignment = VerticalAlignment.Center } } };
    }

    private static IReadOnlySet<T> Toggled<T>(IReadOnlySet<T> set, T choice)
    {
        var now = new HashSet<T>(set);
        if (!now.Remove(choice)) now.Add(choice);
        return now;
    }

    // ---- what it shows ----

    /// <summary>Shows what the model has: how much was found, what the filter holds, the choices' counts.</summary>
    private void ShowFound()
    {
        Box.Tag = Texts.Get(ContentsButton.IsChecked == true ? "Rules.Search.Hint.Contents" : "Rules.Search.Hint");
        FoundText.Text = HowMuch();
        ChosenText.Text = chosen.IsFilterOn ? Said(whole: false) : "";
        ChosenText.ToolTip = chosen.IsFilterOn ? Texts.Get("Rules.Filter.On.Tip", ("choices", Said(whole: true))) : null;
        ChosenText.Visibility = ClearButton.Visibility = chosen.IsFilterOn ? Visibility.Visible : Visibility.Collapsed;
        ShowFilterButton();
        ShowChoices();
        LetGoLater();
    }

    private void ShowFilterButton()
    {
        FilterButton.IsChecked = chosen.IsFilterOn || FilterPopup.IsOpen;
        FilterButton.ToolTip = chosen.IsFilterOn ? Texts.Get("Rules.Filter.On.Tip", ("choices", Said(whole: true))) : Texts.Get("Rules.Filter.Name");
    }

    private void ShowChoices()
    {
        foreach (Action<FilterCounts?> show in choices) show(model?.Counts);
        ClearAllButton.IsEnabled = chosen.IsFilterOn;
    }

    /// <summary>Puts the bar's state into its boxes and buttons, after the search ended without it.</summary>
    private void Fill()
    {
        filling = true;
        Box.Clear();
        FileBox.Clear();
        ContentsButton.IsChecked = false;
        filling = false;
    }

    private void LetGoLater()
    {
        letGo.Stop();
        if (model is { Found: null, WantsCounts: false }) letGo.Start();
    }

    /// <summary>"Showing 160 rules in 115 rule sets, 15 mods."; empty while everything shows.</summary>
    private string HowMuch()
    {
        if (model?.Found is not FoundRules found) return "";
        string mods = Texts.CountWide("Files.Conflicts.Mods", found.Mods);
        // the open mod only: its name is in the list, and needs no count
        bool inOneMod = found.Query.Scope == ModScope.Open;
        if (!found.Query.Narrows) return Texts.Get("Rules.Search.Showing", ("found", mods));
        if (found.Mods == 0 || (inOneMod && found.RuleSets == 0)) return Texts.Get("Rules.Search.Nothing");
        if (found.RuleSets == 0) return Texts.Get("Rules.Search.Showing", ("found", mods));
        string what = found.Rules > 0
            ? Texts.Get("Rules.Search.InMod", ("rules", RulesModel.CountRules(found.Rules)), ("inRuleSets", Texts.CountWide("Rules.Search.InRuleSets", found.RuleSets)))
            : RulesModel.Count(found.RuleSets);
        return inOneMod ? Texts.Get("Rules.Search.Showing", ("found", what)) : Texts.Get("Rules.Search.ShowingIn", ("found", what), ("mods", mods));
    }

    /// <summary>The filter's choices in words: short for the bar, whole for tooltips.</summary>
    private string Said(bool whole)
    {
        var said = new List<string>();
        if (chosen.Scope != ModScope.All) said.Add(whole ? ScopeName(chosen.Scope) : Texts.Get(chosen.Scope == ModScope.On ? "Rules.Filter.Scope.On.Short" : "Rules.Filter.Scope.Open.Short"));
        if (chosen.Kinds.Count > 0)
        {
            List<string> kinds = [.. RuleLoading.Kinds.Keys.Where(chosen.Kinds.Contains).Select(kind => whole ? RuleKindNames.Of(kind) : ShortName(kind))];
            said.Add(whole || kinds.Count <= MostKindsSaid ? string.Join(", ", kinds)
                : Texts.Get("Rules.Filter.More", ("names", string.Join(", ", kinds.Take(MostKindsSaid))), ("count", kinds.Count - MostKindsSaid)));
        }
        if (chosen.Switches.Count > 0)
        {
            string switches = string.Join(", ", new[] { true, false }.Where(chosen.Switches.Contains).Select(SwitchName));
            said.Add(whole ? Texts.WithColon(Texts.Get("Editor.FileFilter.Switch")) + " " + switches : switches);
        }
        if (chosen.MadeInArmory.Count > 0) said.Add(string.Join(", ", new[] { false, true }.Where(chosen.MadeInArmory.Contains).Select(MadeInName)));
        if (chosen.LastRun != RunOutcomes.None) said.Add(string.Join(", ", Outcomes.Where(outcome => chosen.LastRun.HasFlag(outcome)).Select(OutcomeName)));
        if (chosen.File != "") said.Add("“" + chosen.File + "”");
        return string.Join(whole ? "; " : " · ", said);
    }

    /// <summary>The most rule types the bar names; the rest are counted.</summary>
    private const int MostKindsSaid = 3;

    private static readonly RunOutcomes[] Outcomes = [RunOutcomes.Changed, RunOutcomes.ChangedNothing, RunOutcomes.ErrorsOrWarnings, RunOutcomes.HasConflicts];

    private static string ScopeName(ModScope scope) => Texts.Get(scope switch { ModScope.On => "Rules.Filter.Scope.On", ModScope.Open => "Rules.Filter.Scope.Open", _ => "Rules.Filter.Scope.All" });

    private static string SwitchName(bool isOn) => Texts.Get(isOn ? "Files.On" : "Files.Off");

    private static string MadeInName(bool inArmory) => Texts.Get(inArmory ? "Main.Units" : "Rules.Filter.MadeIn.Mods");

    private static string OutcomeName(RunOutcomes outcome) => Texts.Get(outcome switch
    {
        RunOutcomes.Changed => "Files.Changed",
        RunOutcomes.ChangedNothing => "Rules.Filter.ChangedNothing",
        RunOutcomes.ErrorsOrWarnings => "Files.ErrorsOrWarnings",
        _ => "Files.HasConflicts",
    });

    /// <summary>A rule type in one word: "Clone" for "Clone descriptor".</summary>
    private static string ShortName(string kind) => kind switch
    {
        "Edit" => Texts.Get("Rules.Kind.EditShort"),
        "Add" => Texts.Get("Rules.Filter.Kind.Add"),
        "Clone" => Texts.Get("Rules.Filter.Kind.Clone"),
        "Remove" => Texts.Get("Rules.Filter.Kind.Remove"),
        "Replace" => Texts.Get("Rules.Filter.Kind.Replace"),
        _ => RuleKindNames.Of(kind),
    };
}
