using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using EasyNdf.App.Controls;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.App.Text;

namespace EasyNdf.App.Rules;

/// <summary>
/// Builds what the rule window shows for a rule (the HTML app's <c>renderEditor</c>): its name and switch, then the
/// settings of its type, one method per type, and its lists of conditions and actions. Every change is written into the
/// rule straight away (the window saves it on Done); a change that alters what is shown (another scope, another
/// position) builds it again.
/// </summary>
public sealed class RuleEditor
{
    /// <summary>A list's starting height, 7.5rem; lists share what is left of the window's height.</summary>
    private const double ListHeight = 120;

    // a list's height, heading included, in a window only as tall as the rule: about 8 rows
    private const double FixedListHeight = 210;

    private readonly RulesModel model;
    private readonly ScanLists scan;
    private readonly Action changed;
    private readonly Action rebuild;
    private readonly List<UIElement> parts = [];
    private JsonObject rule = [];
    private JsonObject parameters = [];

    /// <summary>The lists of rows built, so the window can draw them again after a change.</summary>
    public List<RowListView> Lists { get; } = [];

    /// <summary>
    /// Opens a text in its own popup over the window: its title, the text, whether it is NDF (the File Editor's text box)
    /// and what Done does with the text (null: read only); set by the window.
    /// </summary>
    public Action<string, string, bool, Action<string>?>? PopOut { get; set; }

    /// <summary>A rule the Armory made: its big texts still open in their own popup, to read and copy only.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Marks a big text's label line (<see cref="AddTextHead"/>), which stays on in a read-only rule.</summary>
    private static readonly object TextHeadTag = new();

    /// <summary>Whether a part is a big text's label line, with the button that opens the text in its own popup.</summary>
    public static bool IsTextHead(UIElement part) => part is FrameworkElement { Tag: var tag } && ReferenceEquals(tag, TextHeadTag);

    /// <summary>Whether the conditions and actions lists keep one fixed height, for a window only as tall as the rule.</summary>
    public bool ListsFitRows { get; init; }

    /// <summary>The rule's name box, for the tutorial to point at.</summary>
    internal TextBox? NameBox { get; private set; }

    /// <summary>The "Applies to" line, for the tutorial to point at; null for a rule type without it.</summary>
    internal FrameworkElement? ScopeRow { get; private set; }

    /// <summary>The conditions' Any / All dropdown, for the tutorial to point at.</summary>
    internal ComboBox? GateBox { get; private set; }

    /// <param name="model">The Rules tab's data.</param>
    /// <param name="scan">The property names, descriptor names and types of the scanned file, for the dropdowns of scanned names.</param>
    /// <param name="changed">Tells the window the rule was changed.</param>
    /// <param name="rebuild">Builds the window again, after a change that alters what it shows.</param>
    public RuleEditor(RulesModel model, ScanLists scan, Action changed, Action rebuild)
    {
        this.model = model;
        this.scan = scan;
        this.changed = changed;
        this.rebuild = rebuild;
    }

    /// <summary>The rule types that apply to one kind of object, or to the constants, as well as to descriptors.</summary>
    private static readonly HashSet<string> ScopedKinds = ["Edit", "Replace", "Scale", "Formula", "Check", "Remove"];

    /// <summary>The operand and target choices every descriptor has, before the scanned property names.</summary>
    public static readonly string[] SpecialOperands = ["Entire Descriptor", "Descriptor Title", "Descriptor Type"];

    /// <summary>The window's title for a rule type: "Rule" for Edit, otherwise the type's name in title case.</summary>
    public static string TitleOf(string kind) =>
        kind == "Edit" ? Texts.Get("Rules.Editor.Title") : Text.TitleCase.Of(RuleKindNames.Of(kind));

    /// <summary>A rule's type, or Edit for one this app does not know.</summary>
    public static string KindOf(JsonObject rule) =>
        (string?)rule["Kind"] is { } kind && EasyNdf.Engine.Mods.RuleLoading.Kinds.ContainsKey(kind) ? kind : "Edit";

    /// <summary>Builds the parts for a rule, in order.</summary>
    public IReadOnlyList<UIElement> Build(JsonObject openRule)
    {
        rule = openRule;
        if (rule["Params"] is not JsonObject found) rule["Params"] = found = [];
        parameters = found;
        parts.Clear();
        howTo.Clear();
        Lists.Clear();
        ScopeRow = null;
        GateBox = null;

        string kind = KindOf(rule);
        // several rules as one: what a change does, and what "..." stands for
        if (model.IsConfiguringSeveral) AddNote(Note("Rules.Mass.Note", ("count", model.SeveralCount)));
        AddHeader();
        if (Mixed.Is(rule["Kind"]))
        {
            // rules of different types share only their name and switch
            AddNote(Note("Rules.Mass.Types"));
            return parts;
        }
        // (a Lookup rule has it too, under "Descriptors to edit in this file": BuildLookup)
        if (ScopedKinds.Contains(kind)) AddScope(kind);
        switch (kind)
        {
            case "Edit": BuildEdit(); break;
            case "Group": BuildGroup(); break;
            case "Variable": BuildVariable(); break;
            case "Add": BuildAdd(); break;
            case "Clone": BuildClone(); break;
            case "Remove": BuildRemove(); break;
            case "Replace": BuildReplace(); break;
            case "Scale": BuildScale(); break;
            case "Formula": BuildFormula(); break;
            case "Table": BuildTable(); break;
            case "Lookup": BuildLookup(); break;
            case "Check": BuildCheck(); break;
            case "Text": BuildText(); break;
            case "File": BuildFile(); break;
        }
        return parts;
    }

    // ---- one method per rule type ----

    private static string EveryDescriptor => Texts.Get("Rules.Editor.EveryDescriptor");

    private void BuildEdit()
    {
        AddConditions(Texts.Get("Rules.Editor.Conditions"), EveryDescriptor);
        AddActions(Texts.Get("Rules.Editor.Actions"));
    }

    private void BuildGroup()
    {
        AddHowTo(() => Note("Rules.Editor.Group.Note"));
        AddConditions(Texts.Get("Rules.Editor.SharedConditions"), null);
    }

    private void BuildVariable()
    {
        // "Variable name", as the rule's own name is in the box above it
        TextBox nameBox = TextField("VarName", Texts.Get("Rules.Editor.VarNameHint.ForExampleRangeMultiplier"), mono: true);
        // a data file gives the variables instead, one a row: the name and value boxes then have no say
        bool fromFile = JsonValues.AsText(parameters["DataFile"]).Trim() != "";
        nameBox.IsEnabled = !fromFile;
        TextBox valueBox = TextField("Value", Texts.Get("Rules.Editor.ValueHint.ForExample2"), mono: true);
        valueBox.IsEnabled = !fromFile;
        // the name and its value side by side
        AddSideBySide(RowOf(Texts.Get("Rules.Editor.VariableName"), nameBox), RowOf(Texts.Get("Rules.Editor.Value"), valueBox), firstWidth: null);
        AddDataFileRow("Rules.Editor.DataFile.VariableNote");
        // where it can be used: its own rule set unless said otherwise; the note under it follows the choice
        AddRow(Texts.Get("Rules.Editor.Variable.Scope"), Choice("VarScope",
        [
            (Files.SharedVariables.RuleSetScope, Texts.Get("Rules.Editor.Variable.Scope.RuleSet")),
            (Files.SharedVariables.ModScope, Texts.Get("Rules.Editor.Variable.Scope.Mod")),
            (Files.SharedVariables.AllModsScope, Texts.Get("Rules.Editor.Variable.Scope.AllMods")),
        ], rebuildAfter: true));
        string scope = Files.SharedVariables.ScopeOf(rule);

        // a name another variable in reach has already: said at once, as nothing runs while two share a name
        var taken = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        taken.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        void ShowWhetherTaken()
        {
            Files.SharedVariables.Definition? other = model.OpenPreset is Data.ModPreset ruleSet
                ? Files.SharedVariables.TakenBy(nameBox.Text, scope, model.OpenMod, ruleSet, rule, Mods.ModStack.Running)
                : null;
            taken.Visibility = other is null ? Visibility.Collapsed : Visibility.Visible;
            if (other is not null)
                taken.Text = Texts.Get("Rules.Editor.Variable.Taken", ("name", other.Name),
                    ("where", Texts.Get("Files.Run.Variables.Where", ("mod", other.Mod.Name), ("ruleSet", other.RuleSet.Name))));
        }
        nameBox.TextChanged += (_, _) => ShowWhetherTaken();
        ShowWhetherTaken();
        parts.Add(taken);

        string name = JsonValues.AsText(parameters["VarName"]);
        string noteKey = scope == Files.SharedVariables.ModScope ? "Rules.Editor.Variable.Note.Mod"
            : scope == Files.SharedVariables.AllModsScope ? "Rules.Editor.Variable.Note.AllMods" : "Rules.Editor.Variable.Note";
        AddHowTo(() => Note(noteKey, ("variable", "{" + (name != "" ? name : Texts.Get("Rules.Editor.Name")) + "}")));
    }

    private void BuildAdd()
    {
        AddRow(Texts.Get("Rules.Editor.DescriptorName"), TextField("Name", Texts.Get("Rules.Editor.NameHint.NameOfThe"), mono: true));
        var where = new List<FrameworkElement?> { Choice("Position", [("end", Texts.Get("Rules.Editor.Choice.End.AtTheEnd")), ("after", Texts.Get("Rules.Editor.Choice.After.AfterADescriptor"))], rebuildAfter: true) };
        CheckBox? afterCustom = null;
        if (JsonValues.AsText(parameters["Position"]) == "after")
        {
            // one field: the scanned descriptors as a dropdown, or with Custom on, a text box for a name typed
            FrameworkElement after = PickField("After", scan.Titles, Texts.Get("Rules.Editor.AfterHint.DescriptorToAdd"), out CheckBox custom);
            FlexRow.SetGrow(after, 1);
            custom.VerticalAlignment = VerticalAlignment.Center;
            where.Add(after);
            afterCustom = custom;
        }
        AddRow(Texts.Get("Rules.Editor.Where"), [.. where, afterCustom]);
        // .rcm: the descriptor's text, in the File Editor's editor, 12rem tall at least and taking the room left
        var text = new Editor.NdfTextBox(JsonValues.AsText(parameters["Text"]), parameters)
        {
            ToolTip = Texts.Get("Rules.Editor.Add.Text.Tip"),
            MinHeight = 192,
        };
        text.TextChanged += typed => { parameters["Text"] = typed; changed(); };
        FlexColumn.SetGrowBasis(text, 192);
        AddTextHead(Texts.Get("Rules.Editor.Add.Text"), text, () => text.Text, text.Replace, ndf: true);
        parts.Add(text);
        // "Only add when": always (the default, as rules made before it), or only when a descriptor passes the
        // conditions, or only when none does; the conditions show for the last two
        AddRow(Texts.Get("Rules.Editor.Add.When"), Choice("When",
        [
            ("always", Texts.Get("Rules.Editor.Add.When.Always")),
            ("pass", Texts.Get("Rules.Editor.Add.When.Pass")),
            ("none", Texts.Get("Rules.Editor.Add.When.None")),
        ], rebuildAfter: true));
        if (JsonValues.AsText(parameters["When"]) is "pass" or "none") AddConditions(Texts.Get("Rules.Editor.Conditions"), null);
        AddHowTo(() => Note("Rules.Editor.Add.Note"));
    }

    private void BuildClone()
    {
        // "Copy": one descriptor named (the default, as rules made before it), or each descriptor that passes the
        // conditions, named by a pattern
        AddRow(Texts.Get("Rules.Editor.Clone.Copy"), Choice("CopyMode",
        [
            ("one", Texts.Get("Rules.Editor.Clone.Copy.One")),
            ("each", Texts.Get("Rules.Editor.Clone.Copy.Each")),
        ], rebuildAfter: true));
        bool each = JsonValues.AsText(parameters["CopyMode"]) == "each";
        if (!each) AddPick(Texts.Get("Rules.Editor.DescriptorToCopy"), "Source", scan.Titles, Texts.Get("Rules.Editor.SourceHint.ExistingDescriptorName"));
        AddRow(Texts.Get("Rules.Editor.NameOfTheCopy"), TextField("NewName",
            each ? Texts.Get("Rules.Editor.Clone.PatternHint", ("title", EasyNdf.Engine.Rules.RuleRunner.TitleToken)) : Texts.Get("Rules.Editor.NewNameHint.NewDescriptorName"), mono: true));
        AddRow(Texts.Get("Rules.Editor.IDs"), Tick("NewIds", Texts.Get("Rules.Editor.NewIds")));
        if (each) AddConditions(Texts.Get("Rules.Editor.Conditions"), null);
        AddActions(Texts.Get("Rules.Editor.ActionsAppliedToThe"));
        AddHowTo(() => Note(each ? "Rules.Editor.Clone.EachNote" : "Rules.Editor.Clone.Note", ("title", EasyNdf.Engine.Rules.RuleRunner.TitleToken)));
    }

    private void BuildRemove()
    {
        AddHowTo(() => Note("Rules.Editor.Remove.Note"));
        AddConditions(Texts.Get("Rules.Editor.Conditions"), null);
    }

    private void BuildReplace()
    {
        AddRow(Texts.Get("Rules.Editor.Find"), TextField("Find", Texts.Get("Rules.Editor.FindHint.ValueToLook"), mono: true));
        AddRow(Texts.Get("Rules.Editor.ReplaceWith"), TextField("Replace", Texts.Get("Rules.Editor.ReplaceHint.NewValue"), mono: true));
        AddRow(Texts.Get("Rules.Editor.Match"), Choice("Mode", [("whole", Texts.Get("Rules.Editor.Choice.Whole.WholeValueOnly")), ("part", Texts.Get("Rules.Editor.Choice.Part.AnyPartOf"))]));
        AddCommentRow();
        AddHowTo(() => Note("Rules.Editor.Replace.Note"));
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), EveryDescriptor);
    }

    private void BuildScale()
    {
        AddPick(Texts.Get("Rules.Editor.Target"), "Target", scan.Names, Texts.Get("Rules.Editor.TargetHint.PropertyNameOr"), RuleTextKind.Path);
        AddRow(Texts.Get("Rules.Editor.Operation"),
            Choice("Op", [("Multiply", Texts.Get("Rules.Editor.Choice.Multiply.MultiplyBy")), ("Add", Texts.Get("Rules.Editor.Choice.Add.Add")), ("Subtract", Texts.Get("Rules.Editor.Choice.Subtract.Subtract")), ("Divide", Texts.Get("Rules.Editor.Choice.Divide.DivideBy")), ("None", Texts.Get("Rules.Editor.Choice.None.NoneOnlyRound"))]),
            TextField("Value", Texts.Get("Rules.Editor.ValueHint.Number"), mono: true));
        AddRow(Texts.Get("Rules.Editor.RoundToAStep"), TextField("Step", Texts.Get("Rules.Editor.StepHint.ForExample5"), mono: true),
            Choice("RoundMode", [("nearest", Texts.Get("Rules.Editor.Choice.Nearest.Nearest")), ("down", Texts.Get("Rules.Editor.Choice.Down.Down")), ("up", Texts.Get("Rules.Editor.Choice.Up.Up"))]));
        AddRow(Texts.Get("Rules.Editor.Limits"), TextField("Min", Texts.Get("Rules.Editor.MinHint.MinimumEmptyFor"), mono: true), TextField("Max", Texts.Get("Rules.Editor.MaxHint.MaximumEmptyFor"), mono: true));
        AddCommentRow();
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), EveryDescriptor);
    }

    private void BuildFormula()
    {
        AddPick(Texts.Get("Rules.Editor.Target"), "Target", scan.Names, Texts.Get("Rules.Editor.TargetHint.PropertyNameOr"), RuleTextKind.Path);
        TextBox formula = Coloured(TextField("Expression", Texts.Get("Rules.Editor.FormulaHint", ("sample", "round(0.8 * MaximumRangeGRU, 25)")), mono: true), RuleTextKind.Formula);
        Suggestions.Attach(formula, RuleSuggestions.Formula(scan.Names, () => RuleSuggestions.VariablesOf(model)));
        AddRow(Texts.Get("Rules.Editor.Formula"), formula);
        AddFormulaProblem(formula);
        AddCommentRow();
        AddHowTo(() => Note("Rules.Editor.Formula.Note"));
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), EveryDescriptor);
    }

    private void BuildTable()
    {
        AddRow(Texts.Get("Rules.Editor.EachValueIs"), Choice("Op", [("Set To", Texts.Get("Rules.Editor.Choice.SetTo.SetAsThe")), ("Multiply", Texts.Get("Rules.Editor.Choice.Multiply.MultipliedIntoThe")), ("Add", Texts.Get("Rules.Editor.Choice.Add.AddedToThe"))]));
        AddCommentRow();
        // textarea rows="12": twelve lines of the code font, 4 pixels in at the top and bottom
        AddDataFileRow("Rules.Editor.DataFile.TableNote");
        var table = TextArea("Text", "Name,MaxSpeedInKmph,FuelCapacity\nDescriptor_Unit_A,70,500\nDescriptor_Unit_B,,650");
        table.Height = 12 * 17.390625 + 8 + 2;
        // a data file gives the table instead: the box keeps its text, unused
        table.IsEnabled = JsonValues.AsText(parameters["DataFile"]).Trim() == "";
        AddTextHead(Texts.Get("Rules.Editor.Table.Text"), table, () => table.Text, typed => table.Text = typed, ndf: false);
        parts.Add(table);
        AddHowTo(() => Note("Rules.Editor.Table.Note"));
        // a row is applied only to a descriptor that also meets these
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), Texts.Get("Rules.Editor.Table.NoConditions"));
    }

    private void BuildLookup()
    {
        // the scanned files, each stored by the shortest name no other answers to; the one the rule names keeps its name
        string sourceFile = JsonValues.AsText(parameters["SourceFile"]);
        var files = new List<ChoiceOption> { new("", Texts.Get(scan.SourceFiles.Count == 0 && scan.NewFunnel is not null ? "Rules.Editor.Lookup.NoneListed" : "Rules.Editor.Lookup.ChooseFile")) };
        files.AddRange(scan.SourceFiles);
        if (sourceFile != "" && !scan.SourceFileIsScanned && files.All(file => file.Value != sourceFile))
            files.Add(new(sourceFile, Texts.Get("Rules.Editor.Lookup.NotScanned", ("file", sourceFile))));
        AddHowTo(() => Note("Rules.Editor.Lookup.Note"));
        // the other file's settings, then this file's, each framed under a bar naming the file (FrameSection)
        int sourceStart = parts.Count;
        ComboBox otherFile = Choice("SourceFile", files, rebuildAfter: true);
        if (scan.NewFunnel is null) AddRow(Texts.Get("Rules.Editor.Lookup.File"), otherFile);
        else
        {
            // the file filter's funnel joined to the dropdown's right, as on the Editor tab: the same filter
            Controls.FileFilterFunnel funnel = scan.NewFunnel();
            funnel.Margin = new Thickness(-1, 0, 0, 0);
            void Refill()
            {
                IReadOnlyList<ChoiceOption> listed = scan.SourceFilesNow?.Invoke() ?? scan.SourceFiles;
                // nothing passes the filter: the first line says so, in place of "(choose a file)" over an empty list
                var now = new List<ChoiceOption> { listed.Count == 0 ? new("", Texts.Get("Rules.Editor.Lookup.NoneListed")) : files[0] };
                now.AddRange(listed);
                string chosen = JsonValues.AsText(parameters["SourceFile"]);
                if (chosen != "" && now.All(file => file.Value != chosen) && files.FirstOrDefault(file => file.Value == chosen) is ChoiceOption kept) now.Add(kept);
                otherFile.Tag = Refilling;
                otherFile.ItemsSource = now;
                otherFile.SelectedIndex = Math.Max(0, now.FindIndex(file => file.Value == chosen));
                otherFile.Tag = null;
                funnel.ShowButton();
            }
            funnel.Changed += () => { Refill(); scan.FilterChanged?.Invoke(); };
            RefillFiles = Refill;
            var joined = new DockPanel { MinWidth = 218 };
            DockPanel.SetDock(funnel, Dock.Right);
            joined.Children.Add(funnel);
            joined.Children.Add(otherFile);
            otherFile.ToolTip ??= Texts.Get("Rules.Editor.Lookup.File");
            AddRow(Texts.Get("Rules.Editor.Lookup.File"), joined);
        }
        // what is read there: each descriptor, each object of one type, or the constants, as on this file's side
        AddScope("Lookup", "Source", scan.SourceTypes ?? []);
        AddList(RulesModel.SourceConditions, Texts.Get("Rules.Editor.Conditions"), Gate("SourceGate", inParams: true), Texts.Get("Rules.Editor.ACondition"), Texts.Get("Rules.Editor.NoConditions") + " " + Texts.Get("Rules.Editor.PressPlus"));
        AddPick(Texts.Get("Rules.Editor.Lookup.Collect"), "Collect", ["Descriptor Title", .. scan.SourceNames]);
        FrameSection(sourceStart, Texts.Get("Rules.Editor.Lookup.SourceFile"), sourceFile, edited: false);

        int thisStart = parts.Count;
        // what is edited here: each descriptor, each object of one type, or the constants, as an Edit rule's
        AddScope("Lookup");
        AddPick(Texts.Get("Rules.Editor.Lookup.MatchOn"), "MatchOn", ["Descriptor Title", .. scan.Names]);
        AddHowTo(() => Note("Rules.Editor.Lookup.ReferenceNote"));
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), null);
        AddActions(Texts.Get("Rules.Editor.Actions"));
        FrameSection(thisStart, Texts.Get("Rules.Editor.Lookup.ThisFile"), ThisFileName(), edited: true);
    }

    /// <summary>The file the open rule set applies to, for the This File bar: its first, and how many more; "" for none.</summary>
    private string ThisFileName()
    {
        IReadOnlyList<string> files = model.OpenPreset is EasyNdf.Data.ModPreset ruleSet ? EasyNdf.Data.FileList.RuleSetFiles.Named(ruleSet) : [];
        return files.Count switch
        {
            0 => "",
            1 => files[0],
            _ => files[0] + " " + Texts.Count("Rules.AppliesTo.Others", files.Count - 1, ("count", Texts.Number(files.Count - 1))),
        };
    }

    /// <summary>
    /// Frames the parts built since <paramref name="start"/> as one section: a raised bar with its heading, the file it
    /// is about, and whether the rule only reads that file or edits it; then the parts in a sunken frame under it. Each
    /// part is framed on its own, its frame reaching over the gap to the next, so a list in it still grows with the window.
    /// </summary>
    private void FrameSection(int start, string heading, string file, bool edited)
    {
        var title = new TextBlock { Text = heading, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center }.Themed(TextBlock.ForegroundProperty, "accent");
        var name = new TextBlock { Text = file, Margin = new Thickness(8, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 12, ToolTip = file == "" ? null : file }.Themed(TextBlock.ForegroundProperty, "muted");
        name.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
        var role = new TextBlock { Text = Texts.Get(edited ? "Rules.Editor.Lookup.Edited" : "Rules.Editor.Lookup.ReadOnly"), ToolTip = Texts.Get(edited ? "Rules.Editor.Lookup.Edited.Tip" : "Rules.Editor.Lookup.ReadOnly.Tip"), VerticalAlignment = VerticalAlignment.Center }.Themed(TextBlock.ForegroundProperty, edited ? "caution" : "ok");
        var line = new DockPanel();
        DockPanel.SetDock(title, Dock.Left);
        DockPanel.SetDock(role, Dock.Right);
        line.Children.Add(title);
        line.Children.Add(role);
        line.Children.Add(name);
        var bar = new Controls.Bevel { Padding = new Thickness(8, 4, 8, 4), Child = line };
        bar.SetResourceReference(Controls.Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Controls.Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Controls.Bevel.BackgroundProperty, "sel");
        // the bar is the frame's top; the gap under it is the frame's too
        var top = new Controls.Bevel { Child = bar, Margin = new Thickness(0, 4, 0, -6), Edges = new Thickness(1, 1, 1, 0) };
        top.SetResourceReference(Controls.Bevel.TopLeftProperty, "lo");
        top.SetResourceReference(Controls.Bevel.BottomRightProperty, "hi");

        int end = parts.Count;
        for (int i = start; i < end; i++)
        {
            UIElement part = parts[i];
            bool last = i == end - 1;
            var frame = new Controls.Bevel
            {
                Child = part,
                Edges = new Thickness(1, 0, 1, last ? 1 : 0),
                // the frame covers the gap to the next part, so the sides run on without a break
                Padding = new Thickness(8, i == start ? 8 : 0, 8, last ? 8 : 6),
                Margin = new Thickness(0, 0, 0, last ? 0 : -6),
            };
            frame.SetResourceReference(Controls.Bevel.TopLeftProperty, "lo");
            frame.SetResourceReference(Controls.Bevel.BottomRightProperty, "hi");
            double basis = FlexColumn.GetGrowBasis(part);
            if (!double.IsNaN(basis)) FlexColumn.SetGrowBasis(frame, basis + frame.Padding.Top + frame.Padding.Bottom + (last ? 1 : 0));
            parts[i] = frame;
        }
        parts.Insert(start, top);
    }

    private void BuildText()
    {
        AddHowTo(() => Note("Rules.Editor.Text.Note"));
        // as tall as the Table rule's box: twelve lines of the code font
        var lines = TextArea(FileAndTextRules.LinesKey, "MYMOD_UNIT_NAME;Long Range Patrol\nMYMOD_WEAPON_NAME;81 mm Mortar");
        lines.Height = 12 * 17.390625 + 8 + 2;
        AddTextHead(Texts.Get("Rules.Editor.Text.Lines"), lines, () => lines.Text, typed => lines.Text = typed, ndf: false);
        parts.Add(lines);
        int count = FileAndTextRules.LinesOf(JsonValues.AsText(parameters[FileAndTextRules.LinesKey])).Count;
        AddNote(Plain(Texts.Count("Rules.Editor.Text.Count", count)));
    }

    private void BuildFile()
    {
        AddHowTo(() => Note("Rules.Editor.File.Note"));
        var choose = new Button { Content = Texts.Get("Rules.Editor.File.Choose"), ToolTip = Texts.Get("Rules.Editor.File.Choose.Tip") };
        choose.Click += (_, _) => ChooseCarriedFile();
        var destination = TextField(FileAndTextRules.DestinationKey, Texts.Get("Rules.Editor.File.DestinationHint"), mono: true);
        FlexRow.SetGrow(destination, 1);
        // the file and where it goes side by side, the path taking the room left
        AddSideBySide(RowOf(Texts.Get("Rules.Editor.File.File"), choose, CarriedFileText()),
            RowOf(Texts.Get("Rules.Editor.File.Destination"), destination), firstWidth: 250);
    }

    /// <summary>What the File rule carries: the chosen file's name and size, or that none is chosen, or that the app no longer has it.</summary>
    private TextBlock CarriedFileText()
    {
        string stored = JsonValues.AsText(parameters[FileAndTextRules.StoredKey]);
        string chosen = JsonValues.AsText(parameters[FileAndTextRules.ChosenNameKey]);
        long size = parameters[FileAndTextRules.SizeKey] is JsonValue value && value.TryGetValue(out long bytes) ? bytes : 0;
        string text = Mixed.Is(parameters[FileAndTextRules.StoredKey]) ? Mixed.Mark
            // one the Armory made names the files its change carries, which are kept with the change and not here
            : stored == "" && DivisionChangeRules.IsFromArmory(rule) && chosen != "" ? chosen
            : stored == "" ? Texts.Get("Rules.Editor.File.NoneChosen")
            : AppData.Current.ModFileStore.PathOf(stored) is null ? Texts.Get("Rules.Editor.File.Missing", ("file", chosen))
            : Texts.Get("Rules.Editor.File.Chosen", ("file", chosen), ("size", SizeText(size)));
        var block = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, stored != "" && AppData.Current.ModFileStore.PathOf(stored) is null ? "caution" : "muted");
        return block;
    }

    /// <summary>A size as people read it: "820 KB", "7.7 MB".</summary>
    private static string SizeText(long bytes) =>
        bytes >= 1024 * 1024 ? (bytes / 1024.0 / 1024.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " MB"
        : Math.Max(1, (bytes + 1023) / 1024) + " KB";

    /// <summary>
    /// "Choose File...": the file is kept in the app's data (a later change to the chosen file does not change the
    /// mod), and a rule with no place yet gets one under GameData named after it.
    /// </summary>
    private void ChooseCarriedFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Rules.Editor.File.Choose.Title") };
        if (dialog.ShowDialog(parts.Count > 0 ? Window.GetWindow(parts[0]) : null) != true) return;
        byte[] content;
        string stored;
        try
        {
            content = System.IO.File.ReadAllBytes(dialog.FileName);
            stored = AppData.Current.ModFileStore.Keep(content, dialog.FileName);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
        {
            parameters[FileAndTextRules.StoredKey] = "";
            parameters[FileAndTextRules.ChosenNameKey] = System.IO.Path.GetFileName(dialog.FileName) + " (" + error.Message + ")";
            changed();
            rebuild();
            return;
        }
        string name = System.IO.Path.GetFileName(dialog.FileName);
        parameters[FileAndTextRules.StoredKey] = stored;
        parameters[FileAndTextRules.ChosenNameKey] = name;
        parameters[FileAndTextRules.SizeKey] = content.LongLength;
        if (JsonValues.AsText(parameters[FileAndTextRules.DestinationKey]).Trim() == "") parameters[FileAndTextRules.DestinationKey] = "GameData/" + name;
        changed();
        rebuild();
    }

    private void BuildCheck()
    {
        AddHowTo(() => Note("Rules.Editor.Check.Note"));
        var expect = new List<FrameworkElement?> { Choice("Expect", [("atLeast", Texts.Get("Rules.Editor.Choice.AtLeast.AtLeastThis")), ("exactly", Texts.Get("Rules.Editor.Choice.Exactly.ExactlyThisMany")), ("atMost", Texts.Get("Rules.Editor.Choice.AtMost.AtMostThis")), ("none", Texts.Get("Rules.Editor.Choice.None.NoneAtAll"))], rebuildAfter: true) };
        if (JsonValues.AsText(parameters["Expect"]) != "none") expect.Add(TextField("Count", Texts.Get("Rules.Editor.ValueHint.Number"), mono: true));
        AddRow(Texts.Get("Rules.Editor.Expect"), [.. expect]);
        AddRow(Texts.Get("Rules.Editor.MessageWhenItFails"), TextField("Message", Texts.Get("Rules.Editor.MessageHint.OptionalNoteTo"), mono: false));
        CheckBox stop = Tick("StopExport", Texts.Get("Rules.Editor.StopExport"));
        stop.ToolTip = Texts.Get("Rules.Editor.StopExport.Tip");
        AddRow(Texts.Get("Rules.Editor.WhenItFails"), stop);
        AddConditions(Texts.Get("Rules.Editor.ConditionsOptional"), EveryDescriptor);
    }

    // ---- the parts every rule has ----

    /// <summary>.rhead: "Name:" with the Enabled switch at the right, and the name under them.</summary>
    private void AddHeader()
    {
        var enabled = new CheckBox { Content = Texts.Get("Rules.Editor.Enabled"), IsChecked = Mixed.Is(rule["Enabled"]) ? null : !JsonValues.IsFalse(rule["Enabled"]), ToolTip = Texts.Get("Rules.Editor.Enabled.Tip") };
        enabled.SetResourceReference(FrameworkElement.StyleProperty, "Toggle");
        enabled.Click += (_, _) => { rule["Enabled"] = enabled.IsChecked == true; changed(); };
        var label = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        DockPanel.SetDock(enabled, Dock.Right);
        label.Children.Add(enabled);
        label.Children.Add(Label(Texts.Get("Rules.Editor.Name")));

        var name = new TextBox { Text = JsonValues.AsText(rule["Name"]), Tag = Texts.Get("Rules.Editor.RuleName.Hint"), ToolTip = null };
        name.TextChanged += (_, _) => { rule["Name"] = name.Text; changed(); };
        NameBox = name;
        var header = new StackPanel();
        header.Children.Add(label);
        header.Children.Add(name);
        parts.Add(header);
    }

    /// <summary>.rscope: what the rule applies to: each descriptor, each object of one type, the top-level constants together, or each on its own.</summary>
    /// <param name="kind">The rule's type.</param>
    /// <param name="prefix">"Source" for a Lookup rule's other file, whose settings are SourceScope and SourceScopeType.</param>
    /// <param name="types">The types to choose among; the scanned file's when null.</param>
    private void AddScope(string kind, string prefix = "", IReadOnlyList<string>? types = null)
    {
        string scope = JsonValues.AsText(parameters[prefix + "Scope"]);
        if (scope is not ("constants" or "constant" or "type")) scope = "";
        var row = new FlexRow { Gap = 8, LineGap = 4 };
        row.Children.Add(new TextBlock { Text = Texts.Get("Rules.Editor.AppliesTo") }.Themed(TextBlock.ForegroundProperty, "muted"));
        ComboBox choice = Choice(prefix + "Scope", [("", Texts.Get("Rules.Editor.Choice.None.EachDescriptor")), ("type", Texts.Get("Rules.Editor.Choice.Type.EachObjectOf")), ("constants", Texts.Get("Rules.Editor.Choice.Constants.TopLevelConstants")), ("constant", Texts.Get("Rules.Editor.Choice.Constant.EachConstant"))], rebuildAfter: true);
        FlexRow.SetGrow(choice, 1);
        row.Children.Add(choice);
        if (scope == "type")
        {
            // one field: the types as a dropdown, or with Custom on, a text box for one typed
            FrameworkElement type = PickField(prefix + "ScopeType", types ?? scan.Types, Texts.Get("Rules.Editor.ScopeTypeHint.ObjectTypeFor"), out CheckBox custom);
            custom.Margin = new Thickness(8, 0, 0, 0);
            custom.VerticalAlignment = VerticalAlignment.Center;
            var line = new DockPanel();
            DockPanel.SetDock(custom, Dock.Right);
            line.Children.Add(custom);
            line.Children.Add(type);
            FlexRow.SetBasis(line, FlexRow.FullLine);
            row.Children.Add(line);
        }
        parts.Add(row);
        if (prefix == "") ScopeRow = row;
        if (scope == "type")
            AddHowTo(() => Note(kind == "Remove" ? "Rules.Editor.Scope.RemoveTypeNote" : "Rules.Editor.Scope.TypeNote"));
        else if (scope == "constants")
            AddHowTo(() => Note("Rules.Editor.Scope.ConstantsNote"));
        else if (scope == "constant")
            AddHowTo(() => Note("Rules.Editor.Scope.ConstantNote"));
    }

    /// <summary>"Comment on each edit": the comment's text, and whether it includes the original value.</summary>
    private void AddCommentRow() =>
        AddRow(Texts.Get("Rules.Editor.CommentOnEachEdit"), TextField("CommentText", Texts.Get("Rules.Editor.CommentTextHint.EmptyForNone"), mono: false), Tick("CommentOriginal", Texts.Get("Rules.Editor.CommentOriginal")));

    private void AddConditions(string title, string? emptyHint) =>
        AddList(RulesModel.Conditions, title, Gate("LogicGate", inParams: false), Texts.Get("Rules.Editor.ACondition"), (emptyHint ?? Texts.Get("Rules.Editor.NoConditions")) + " " + Texts.Get("Rules.Editor.PressPlus"));

    private void AddActions(string title) => AddList(RulesModel.Actions, title, null, Texts.Get("Rules.Editor.AnAction"), Texts.Get("Rules.Editor.NoActions") + " " + Texts.Get("Rules.Editor.PressPlus"));

    private void AddList(string list, string title, FrameworkElement? gate, string what, string empty)
    {
        var view = new RowListView(model, list, title, gate, what, empty);
        // in a window that fits the rule, a list keeps one fixed height (its empty space below the rows takes clicks and the
        // right-click menu); else it fills the room
        if (ListsFitRows) view.Height = FixedListHeight;
        else FlexColumn.SetGrowBasis(view, ListHeight);
        Lists.Add(view);
        parts.Add(view);
    }

    /// <summary>The Any/All dropdown of a list of conditions.</summary>
    private ComboBox Gate(string field, bool inParams)
    {
        JsonObject owner = inParams ? parameters : rule;
        var gate = new ComboBox { ToolTip = Texts.Get("Rules.Editor.Gate.Tip") };
        gate.Items.Add(new ComboBoxItem { Content = Texts.Get("Rules.Editor.Gate.Any"), Tag = "Any" });
        gate.Items.Add(new ComboBoxItem { Content = Texts.Get("Rules.Editor.Gate.All"), Tag = "All" });
        gate.SelectedIndex = JsonValues.AsText(owner[field]) == "All" ? 1 : 0;
        if (Mixed.Is(owner[field]))
        {
            gate.Items.Add(new ComboBoxItem { Content = Mixed.Mark, Tag = Mixed.Mark });
            gate.SelectedIndex = 2;
        }
        gate.SelectionChanged += (_, _) => { owner[field] = (string)((ComboBoxItem)gate.SelectedItem).Tag; changed(); };
        GateBox ??= gate;
        return gate;
    }

    // ---- fields bound to the rule's Params ----

    /// <summary>A text box for a setting; mono for names and values written in the game's files.</summary>
    private TextBox TextField(string key, string placeholder, bool mono)
    {
        var box = new TextBox { Text = JsonValues.AsText(parameters[key]), Tag = placeholder, ToolTip = TipOrNone(placeholder) };
        if (mono) box.SetResourceReference(FrameworkElement.StyleProperty, "MonoBox");
        FlexRow.SetGrow(box, 1);
        FlexRow.SetBasis(box, 144);
        box.TextChanged += (_, _) => { parameters[key] = box.Text; changed(); };
        return box;
    }

    /// <summary>
    /// "Read from a file": a data file (.csv, .tsv or .txt) the rule reads at every run instead of its own text, typed
    /// or chosen with Browse…, and a note on what it holds. A file inside the Mods folder is kept by its path below it.
    /// </summary>
    private void AddDataFileRow(string noteKey)
    {
        TextBox file = TextField("DataFile", Texts.Get("Rules.Editor.DataFile.Hint"), mono: true);
        string shown = file.Text;
        file.LostKeyboardFocus += (_, _) => { if (file.Text != shown) rebuild(); };
        var browse = new Button { Content = Texts.Get("Rules.Editor.DataFile.Browse"), ToolTip = Texts.Get("Rules.Editor.DataFile.Browse.Tip") };
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Rules.Editor.DataFile.Title"), Filter = Texts.Get("Rules.Editor.DataFile.Filter") + "|*.csv;*.tsv;*.txt" };
            if (dialog.ShowDialog(Window.GetWindow(browse)) != true) return;
            parameters["DataFile"] = Files.DataFiles.PathToKeep(dialog.FileName);
            changed();
            rebuild();
        };
        AddRow(Texts.Get("Rules.Editor.DataFile"), file, browse);
        string path = shown.Trim();
        // a file that cannot be read is said here; how the file is used goes behind ?
        if (path != "" && Files.DataFiles.Read(path) is null) AddNote(Note("Rules.Editor.DataFile.NotRead"));
        else AddHowTo(() => Note(noteKey));
    }

    /// <summary>A text box coloured as what it holds: a formula or a property name. A property name gets suggestions too.</summary>
    private TextBox Coloured(TextBox box, RuleTextKind kind)
    {
        Controls.ColouredTextBox.SetKind(box, kind);
        if (kind == RuleTextKind.Path) Suggestions.Attach(box, RuleSuggestions.Path(scan.Names, () => RuleSuggestions.VariablesOf(model)));
        return box;
    }

    /// <summary>A text box's placeholder as its tooltip, so it can still be read once the box has text; none when empty.</summary>
    private static string? TipOrNone(string placeholder) => placeholder == "" ? null : placeholder;

    /// <summary>A text box of several lines in the code font, for a setting.</summary>
    private TextBox TextArea(string key, string placeholder)
    {
        // the lines shown while the box is empty are an example: its tooltip says so, on a line of its own above them
        var box = new TextBox { Text = JsonValues.AsText(parameters[key]), Tag = placeholder, ToolTip = placeholder == "" ? null : Texts.Get("Rules.Editor.Example", ("sample", placeholder)) };
        box.SetResourceReference(FrameworkElement.StyleProperty, "TextArea");
        box.TextChanged += (_, _) => { parameters[key] = box.Text; changed(); };
        return box;
    }

    /// <summary>A dropdown for a setting; with <paramref name="rebuildAfter"/>, a choice changes what the window shows.</summary>
    private ComboBox Choice(string key, IReadOnlyList<(string Value, string Label)> options, bool rebuildAfter = false) =>
        Choice(key, [.. options.Select(o => new ChoiceOption(o.Value, o.Label))], rebuildAfter);

    /// <summary>Marks a dropdown whose choices are being listed again, in its Tag.</summary>
    private static readonly object Refilling = new();

    /// <summary>Lists a Lookup rule's other file's choices again, after the file filter changed elsewhere; null without one.</summary>
    public Action? RefillFiles { get; private set; }

    /// <summary>A dropdown for a setting, whose entries may have a dimmed part (a file's folder).</summary>
    private ComboBox Choice(string key, IReadOnlyList<ChoiceOption> options, bool rebuildAfter)
    {
        // a long choice (a file's path) is cut with "…", named whole in the tooltip, and its list stays inside the window
        ComboBox choice = NarrowChoices.OfOptions(new ComboBox { ItemsSource = options }, tipShowsChoice: true);
        // a value that is none of the choices shows the first, as a web page's dropdown does
        string current = JsonValues.AsText(parameters[key]);
        // several rules that do not share the choice: "..." until one is chosen for them all
        if (Mixed.Is(parameters[key]))
        {
            options = [new ChoiceOption(Mixed.Mark, Mixed.Mark), .. options];
            choice.ItemsSource = options;
        }
        int at = options.ToList().FindIndex(o => o.Value == current);
        choice.SelectedIndex = Math.Max(0, at);
        choice.SelectionChanged += (_, _) =>
        {
            // its choices are being listed again (the file filter changed): not the user's choice
            if (ReferenceEquals(choice.Tag, Refilling) || choice.SelectedItem is not ChoiceOption) return;
            parameters[key] = ((ChoiceOption)choice.SelectedItem).Value;
            changed();
            if (rebuildAfter) rebuild();
        };
        return choice;
    }

    /// <summary>A checkbox for a setting.</summary>
    private CheckBox Tick(string key, string label)
    {
        var tick = new CheckBox { Content = label, IsChecked = Mixed.Checked(parameters[key]), ToolTip = label };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        tick.Click += (_, _) => { parameters[key] = tick.IsChecked == true; changed(); };
        return tick;
    }


    /// <summary>A setting chosen from the scanned names, under a label with Custom at its right, as the action popup's Target is.</summary>
    private void AddPick(string label, string key, IReadOnlyList<string> names, string? hint = null, RuleTextKind? colour = null)
    {
        FrameworkElement field = PickField(key, names, hint ?? Texts.Get("Rules.Editor.CollectHint.DescriptorTitleOr"), out CheckBox custom, colour);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        DockPanel.SetDock(custom, Dock.Right);
        head.Children.Add(custom);
        head.Children.Add(Label(label));
        field.ToolTip ??= label;
        var row = new StackPanel();
        row.Children.Add(head);
        row.Children.Add(field);
        parts.Add(row);
    }

    /// <summary>
    /// One field for a name: a dropdown of the scanned names, where a name the scan does not have stays chosen, marked
    /// "(not in scan)"; or, with its Custom tick on (the setting's key + "Custom"), a text box to type one. A rule from
    /// before Custom had a tick starts with it on when its name is not among the scanned ones, as it was typed.
    /// </summary>
    /// <param name="colour">How a typed name is coloured, as a property path is in a Target; plain when null.</param>
    private FrameworkElement PickField(string key, IReadOnlyList<string> names, string hint, out CheckBox custom, RuleTextKind? colour = null)
    {
        string current = JsonValues.AsText(parameters[key]);
        bool typed = parameters[key + "Custom"] is null
            ? current != "" && names.Count > 1 && !names.Contains(current) && !Mixed.Is(parameters[key])
            : Mixed.IsOn(parameters[key + "Custom"]);
        var tick = new CheckBox { Content = Texts.Get("Rules.Row.Custom"), IsChecked = Mixed.Is(parameters[key + "Custom"]) ? null : typed, ToolTip = Texts.Get("Rules.Row.Custom.Tip") };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        tick.Click += (_, _) => { parameters[key + "Custom"] = tick.IsChecked == true; changed(); rebuild(); };
        custom = tick;
        // nothing scanned to choose among: the name is typed
        if (typed || names.Count == 0) return colour is RuleTextKind kind ? Coloured(TextField(key, hint, mono: true), kind) : TextField(key, hint, mono: true);
        var options = names.Select(name => new ChoiceOption(name, name)).ToList();
        if (current != "" && !Mixed.Is(parameters[key]) && !names.Contains(current)) options.Add(new ChoiceOption(current, current, Texts.Get("Rules.Row.NotInScan")));
        // none chosen yet (a new Scale rule's Target): an empty first line, dim with the hint, rather than a name the rule never had
        if (current == "" && !Mixed.Is(parameters[key])) options.Insert(0, new ChoiceOption("", "", hint));
        ComboBox choice = Choice(key, options, rebuildAfter: false);
        choice.SetResourceReference(Control.FontFamilyProperty, "mono");
        return choice;
    }

    // ---- text ----

    /// <summary>
    /// A label over a big text box, with the four-corners button at its right that opens the text in its own popup, as a
    /// row's Value has; Ctrl+E in the box does too. Done in the popup puts its text back in the box.
    /// </summary>
    private void AddTextHead(string label, Control box, Func<string> read, Action<string> write, bool ndf)
    {
        void Open()
        {
            if (ReadOnly) PopOut?.Invoke(label, read(), ndf, null);
            else if (box.IsEnabled) PopOut?.Invoke(label, read(), ndf, write);
        }
        Button pop = PopOutButton.Make(Texts.Get("Rules.Editor.TextPopup.Open.Tip"), Open);
        pop.IsEnabled = ReadOnly || box.IsEnabled;
        var head = new DockPanel { Tag = TextHeadTag };
        DockPanel.SetDock(pop, Dock.Right);
        head.Children.Add(pop);
        TextBlock text = Label(label);
        text.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(text);
        parts.Add(head);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.E || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            e.Handled = true;
            Open();
        };
    }

    /// <summary>.prow: a label, then its controls on a wrapping line, 3 pixels under it.</summary>
    private void AddRow(string label, params FrameworkElement?[] controls) => parts.Add(RowOf(label, controls));

    /// <summary>Two rows side by side, 10 pixels apart: the first as wide as given (half when null), the second taking the rest.</summary>
    private void AddSideBySide(FrameworkElement first, FrameworkElement second, double? firstWidth)
    {
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = firstWidth is double width ? new GridLength(width) : new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        second.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(second, 1);
        both.Children.Add(first);
        both.Children.Add(second);
        parts.Add(both);
    }

    /// <summary>A row's label with its controls under it, not yet placed.</summary>
    private StackPanel RowOf(string label, params FrameworkElement?[] controls)
    {
        var row = new StackPanel();
        var text = Label(label);
        text.Margin = new Thickness(0, 0, 0, 3);
        row.Children.Add(text);
        var line = new FlexRow { Gap = 6, LineGap = 6 };
        foreach (FrameworkElement? control in controls)
        {
            if (control is null) continue;
            // a control without a tooltip of its own is named by its row's label, as the browser's labels do
            control.ToolTip ??= label;
            line.Children.Add(control);
        }
        row.Children.Add(line);
        return row;
    }

    /// <summary>
    /// A note right under the Formula box saying what is wrong with the formula typed, shown after a short pause in the
    /// typing (and at once for a formula saved broken). Done still saves it: the export says the rule was not run.
    /// </summary>
    private void AddFormulaProblem(TextBox formula)
    {
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, -4, 0, 0) };
        problem.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        parts.Add(problem);
        var pause = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        pause.Tick += (_, _) =>
        {
            pause.Stop();
            ShowFormulaProblem(problem, formula.Text);
        };
        formula.TextChanged += (_, _) =>
        {
            problem.Visibility = Visibility.Collapsed;
            pause.Stop();
            pause.Start();
        };
        formula.Unloaded += (_, _) => pause.Stop();
        ShowFormulaProblem(problem, formula.Text);
    }

    /// <summary>Shows what is wrong with a formula, or hides the note when it reads well or is still empty.</summary>
    private static void ShowFormulaProblem(TextBlock problem, string text)
    {
        string? message = FormulaProblemOf(text);
        problem.Text = message ?? "";
        problem.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>What is wrong with a formula, in the user's language; null when it reads well or is empty.</summary>
    internal static string? FormulaProblemOf(string text)
    {
        // {variables} are filled in when the rule runs: any number stands in for them here
        string formula = System.Text.RegularExpressions.Regex.Replace(text, @"\{[^{}]*\}", "0");
        if (formula.Trim() == "") return null;
        try
        {
            EasyNdf.Engine.Rules.Formula.Compile(formula);
            return null;
        }
        catch (EasyNdf.Engine.Rules.FormulaException wrong)
        {
            string key = wrong.Problem switch
            {
                EasyNdf.Engine.Rules.FormulaProblem.CannotRead => "Rules.Editor.Formula.Problem.CannotRead",
                EasyNdf.Engine.Rules.FormulaProblem.Empty => "Rules.Editor.Formula.Problem.Empty",
                EasyNdf.Engine.Rules.FormulaProblem.TextAtEnd => "Rules.Editor.Formula.Problem.TextAtEnd",
                EasyNdf.Engine.Rules.FormulaProblem.EndsEarly => "Rules.Editor.Formula.Problem.EndsEarly",
                EasyNdf.Engine.Rules.FormulaProblem.MissingBracket => "Rules.Editor.Formula.Problem.MissingBracket",
                EasyNdf.Engine.Rules.FormulaProblem.Unexpected => "Rules.Editor.Formula.Problem.Unexpected",
                _ => "Rules.Editor.Formula.Problem.UnknownFunction",
            };
            return Texts.Get(key, ("text", wrong.Detail));
        }
        catch (FormatException wrong)
        {
            return wrong.Message;
        }
    }

    /// <summary>A label in the dim colour, with the colon the HTML app's style adds.</summary>
    private static TextBlock Label(string text) => new TextBlock { Text = Texts.WithColon(text) }.Themed(TextBlock.ForegroundProperty, "muted");

    /// <summary>How the rule kind works, shown by the popup's ? above its Help page rather than under the boxes.</summary>
    private readonly List<Func<Inline[]>> howTo = [];

    /// <summary>A how-to note for the ? button (see <see cref="HowTo"/>).</summary>
    private void AddHowTo(Func<Inline[]> text) => howTo.Add(text);

    /// <summary>The rule's how-to notes as the ? popup shows them, one paragraph each; null when the rule has none.</summary>
    public FrameworkElement? HowTo()
    {
        if (howTo.Count == 0) return null;
        var notes = new StackPanel();
        foreach (Func<Inline[]> text in howTo)
        {
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            note.Inlines.AddRange(text());
            notes.Children.Add(note);
        }
        return notes;
    }

    /// <summary>.note: dim text, wrapped, made of plain, code and caution parts.</summary>
    private void AddNote(params Inline[] text)
    {
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        note.Inlines.AddRange(text);
        parts.Add(note);
    }

    private static Run Plain(string text) => new(text);

    /// <summary>A note's text by name, its `code` in the code font and its **warnings** in the caution colour.</summary>
    private static Inline[] Note(string name, params (string Name, object? Value)[] blanks) =>
        Text.RichText.Pieces(Texts.Get(name, blanks), bold: Caution, code: Mono, plain: Plain);

    /// <summary>span.mono: code, in the code font at 12 pixels.</summary>
    private static Run Mono(string text)
    {
        // a web page does not break a line after a slash in a path; WPF would, unless a word joiner holds it
        var run = new Run(text.Replace("/", "/\u2060")) { FontSize = 12 };
        run.SetResourceReference(TextElement.FontFamilyProperty, "mono");
        return run;
    }

    /// <summary>span.caut: a warning, in the caution colour.</summary>
    private static Run Caution(string text)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, "caution");
        return run;
    }
}

/// <summary>What a scanned file gives the rule window's dropdowns of scanned names.</summary>
/// <param name="Names">The open preset's scanned file's property names.</param>
/// <param name="Titles">Its descriptors' names.</param>
/// <param name="Types">Its objects' types.</param>
/// <param name="SourceFiles">Every scanned file, as the choices for a Lookup rule's other file.</param>
/// <param name="SourceFileIsScanned">Whether the file a Lookup rule names is scanned.</param>
/// <param name="SourceNames">The property names of a Lookup rule's other file.</param>
/// <param name="NewFunnel">Makes the file filter's funnel for the other file's dropdown; null for none.</param>
/// <param name="SourceFilesNow">The other file's choices again, after the file filter changed.</param>
/// <param name="FilterChanged">Tells the window the file filter changed in the editor's funnel.</param>
/// <param name="SourceTypes">The object types of a Lookup rule's other file, for its Applies to there.</param>
public sealed record ScanLists(IReadOnlyList<string> Names, IReadOnlyList<string> Titles, IReadOnlyList<string> Types,
    IReadOnlyList<ChoiceOption> SourceFiles, bool SourceFileIsScanned, IReadOnlyList<string> SourceNames,
    Func<Controls.FileFilterFunnel>? NewFunnel = null, Func<IReadOnlyList<ChoiceOption>>? SourceFilesNow = null, Action? FilterChanged = null,
    IReadOnlyList<string>? SourceTypes = null)
{
    /// <summary>No file scanned.</summary>
    public static readonly ScanLists None = new([], [], [], [], false, []);
}

/// <summary>A dropdown's entry: the value it stands for, its text, and a part shown dimmed after it ("" for none).</summary>
public sealed record ChoiceOption(string Value, string Label, string Dim = "")
{
    /// <summary>The dimmed part, after a space.</summary>
    public string DimText => Dim == "" ? "" : " " + Dim;
}

/// <summary>Small helpers for building the window in code.</summary>
internal static class ElementExtensions
{
    /// <summary>Gives a property a theme colour that follows the theme, and returns the element.</summary>
    public static T Themed<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }
}
