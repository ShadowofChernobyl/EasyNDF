using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// New Specialty and Edit Specialty, opened from the Specialties pop-up (its + and a mod specialty's menu) beside it: the specialty's icon, name, code name and description. The icon is a game specialty's (Game's…, a grid of
/// them) or a picture of the user's own (Picture…, or dropped on it). The code name follows the name until it is typed
/// over. Create or Done keeps it in Specialties, while what is missing is said at their left; Cancel or Esc
/// closes it without, asking first when something was changed. A click outside does nothing. Nothing reaches the mod until Done in Specialties.
/// For one of WARNO's own, its lists start with what WARNO gives by itself, marked Game.
/// </summary>
public sealed class SpecialtyPopup
{
    /// <summary>The pop-up's width, the Specialties pop-up's.</summary>
    private const double Width = 419;

    /// <summary>The icon's frame, and the icon in it, as big as the game's are drawn at most.</summary>
    private const double FrameSize = 64, IconSize = 48;

    /// <summary>The pictures an icon can be made from.</summary>
    internal static readonly string[] PictureTypes = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"];

    /// <summary>A game specialty's icon offered: its name, its texture and its picture.</summary>
    public sealed record GameIcon(string Title, string Texture, string PictureSource);

    /// <summary>
    /// The mod's own abilities, and what New Ability…, Edit Ability… and Delete Ability… do: each opens its pop-up over
    /// this one, which then takes what changed (<see cref="AbilitiesChanged"/>).
    /// </summary>
    /// <param name="ModName">The mod being edited, for the tooltip of a game ability's Edit and Delete.</param>
    /// <param name="Own">The mod's abilities, as they are now.</param>
    /// <param name="Open">New Ability (null) or Edit Ability.</param>
    /// <param name="Delete">Delete Ability.</param>
    /// <param name="Kept">The mod's abilities whose rules were made editable: offered with its others, but not changed here.</param>
    public sealed record AbilityHost(string ModName, Func<IReadOnlyList<ModAbility>> Own, Action<ModAbility?> Open, Action<ModAbility> Delete, IReadOnlyList<ModAbility> Kept)
    {
        /// <summary>All the mod's abilities, those kept by hand after the others.</summary>
        public IEnumerable<ModAbility> All => Own().Concat(Kept);

        /// <summary>WARNO's own abilities, with the numbers changed in them; null where they are not known.</summary>
        public GameAbilityEdits? Game { get; init; }

        /// <summary>Edit Ability for one of WARNO's.</summary>
        public Action<string>? OpenGame { get; init; }

        /// <summary>The tooltip of a line for one of WARNO's abilities; null for one of the mod's.</summary>
        internal ToolTip? TipOf(string ability, string title) => Game?.Of(ability) is GameAbilityParts parts ? EffectTip.Of(title, parts, Game.Now(ability)!, Game.RulesOf(ability)) : null;

        /// <summary>Whether Edit… works for an ability, why not when it doesn't, and what it does: one of the mod's own, or one of WARNO's with a number to change.</summary>
        internal (bool IsOn, string Tip) EditOf(string ability) =>
            Own().Any(own => own.AbilityName == ability) || Game?.Of(ability)?.HasNumbers == true ? (true, Texts.Get("Units.Ability.Edit.Tip"))
            // one kept by hand is the mod's too, changed on the Mods tab: the reason for a game one would be wrong
            : Kept.Any(kept => kept.AbilityName == ability) ? (false, "") : (false, Texts.Get("Units.Ability.NoNumber.Tip"));

        /// <summary>Why an ability that is none the mod being edited made can't be deleted; null for one of the mod's kept by hand, which the Mods tab has.</summary>
        internal string? WhyNotDelete(string ability) => Kept.Any(kept => kept.AbilityName == ability) ? null : Texts.Get("Units.Ability.NotOwn.Delete.Tip", ("mod", ModName));

        /// <summary>Opens Edit Ability for an ability <see cref="EditOf"/> says it works for.</summary>
        internal void Edit(string ability)
        {
            if (Own().FirstOrDefault(own => own.AbilityName == ability) is ModAbility own) Open(own);
            else if (Game?.Of(ability)?.HasNumbers == true) OpenGame?.Invoke(ability);
        }
    }

    /// <summary>What WARNO gives the units with the specialty by itself; nothing for one of the mod's own.</summary>
    private readonly GameGives gives;

    private readonly ModSpecialty? editing;

    /// <summary>The specialty being changed; null for a new one.</summary>
    public ModSpecialty? Editing => editing;
    private readonly IReadOnlySet<string> takenNames;
    private readonly (string Title, string Description, string More)? gameTexts;
    private readonly IReadOnlyList<GameIcon> gameIcons;
    private readonly Func<ModSpecialty, string?, string?> keep;
    private readonly Action back;
    private readonly Action<ModSpecialty>? delete;

    private readonly TextBox nameBox = new();
    private readonly TextBox codeBox = new();
    private readonly TextBox descriptionBox = TextArea(), moreBox = TextArea();
    private readonly Grid iconPlace = new() { Width = IconSize, Height = IconSize };
    private readonly Border iconGrid = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock problem = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button create = new();
    private readonly StackPanel valueRows = new();

    /// <summary>The change selected in the list; -1 for none.</summary>
    private int valueAt = -1;
    private readonly ComboBox valueField = new(), valueHow = new() { Width = 108, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBox valueAmount = new() { Width = 56, Text = "1", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button addValue = new(), removeValue = new();
    private readonly CheckBox listInTooltip = new() { Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>What it does to the units' values, as shown in the list.</summary>
    private readonly List<SpecialtyValue> values;

    private readonly StackPanel abilityRows = new();
    private readonly ComboBox abilityChoice = new();
    private readonly Button addAbility = new(), removeAbility = new();
    private readonly Button editAbility = new(), deleteAbility = new();
    private readonly AbilityHost? host;

    /// <summary>The abilities the mod makes it give, as shown in their list after those WARNO gives.</summary>
    private readonly List<string> abilities;

    /// <summary>The line selected in the abilities' list, WARNO's counted first; -1 for none.</summary>
    private int abilityAt = -1;

    /// <summary>Whether the code name was typed over, so it no longer follows the name.</summary>
    private bool codeTyped;

    /// <summary>The icon: a game texture, or a picture of the user's own (the one it has, or one chosen here, not kept yet).</summary>
    private string? gameTexture, ownPicture, chosenPicture;

    /// <summary>The pop-up, built, for the owner to show.</summary>
    public FrameworkElement Box { get; }

    /// <param name="editing">The specialty to change; null for a new one.</param>
    /// <param name="takenNames">The code names the game's specialties and the others have.</param>
    /// <param name="gameIcons">The game's specialties' icons, for Game's….</param>
    /// <param name="keep">Create or Done: the specialty, and the picture chosen for its icon to keep (null when none was chosen); what went wrong, or null.</param>
    /// <param name="back">Cancel or Esc: back to Specialties.</param>
    /// <param name="delete">Delete…, for a specialty being changed; null for a new one.</param>
    /// <param name="host">The mod's own abilities, and New, Edit and Delete Ability; null to offer the game's only.</param>
    /// <param name="gameTexts">For a game specialty: its name, description and longer text as the game has them, so they are kept in every language while unchanged.</param>
    /// <param name="gives">For a game specialty: what WARNO gives its units by itself.</param>
    public SpecialtyPopup(ModSpecialty? editing, IReadOnlySet<string> takenNames, IReadOnlyList<GameIcon> gameIcons,
        Func<ModSpecialty, string?, string?> keep, Action back, Action<ModSpecialty>? delete, AbilityHost? host = null, (string Title, string Description, string More)? gameTexts = null, GameGives? gives = null)
    {
        this.host = host;
        this.gives = gives ?? GameGives.Nothing;
        editsAsOpened = host?.Game?.Edits ?? [];
        this.gameTexts = gameTexts;
        this.editing = editing;
        this.takenNames = takenNames;
        this.gameIcons = gameIcons;
        this.keep = keep;
        this.back = back;
        this.delete = delete;
        gameTexture = editing?.GameTexture;
        ownPicture = editing?.PictureFile is string file ? ModFolders.FindPicture(file) ?? file : null;
        codeTyped = editing is not null;
        values = [.. editing?.Values ?? []];
        abilities = [.. editing?.Abilities ?? []];

        var parts = new StackPanel();
        parts.Children.Add(Title());
        parts.Children.Add(Top());
        parts.Children.Add(iconGrid);
        parts.Children.Add(TextField(descriptionBox, editing?.Description ?? "", "Units.Specialty.Description", "Units.Specialty.Description.Hint", "Units.Specialty.Description.Tip", 8));
        // a game one's longer text as the game has it, until the mod gives it its own
        parts.Children.Add(TextField(moreBox, editing?.More ?? gameTexts?.More ?? "", "Units.Tabs.Field.TipMore", "Units.Specialty.More.Hint", "Units.Specialty.More.Tip", 0));
        parts.Children.Add(Effects());
        problem.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        parts.Children.Add(Foot());

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        Box = box;
        ShowIcon();
        ShowProblem();
        asOpened = Text(Current());
        // the keyboard goes to the name, so typing names the specialty at once
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        });
    }

    /// <summary>The title in bold, and where it is under it: "Specialties › New Specialty".</summary>
    private StackPanel Title()
    {
        string title = Texts.Get(editing is null ? "Units.Specialty.New.Title" : "Units.Specialty.Edit.Title");
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = Texts.Get("Units.Pane.Specialties") + " › " + title, FontSize = 11, Margin = new Thickness(0, 0, 0, 7), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { heading, sub } };
    }

    /// <summary>The icon in its frame with ✎ on its corner; the name and the code name at its right.</summary>
    private Grid Top()
    {
        var frame = new Border { Width = FrameSize, Height = FrameSize, BorderThickness = new Thickness(1), AllowDrop = true, Child = iconPlace, ToolTip = Texts.Get("Units.Specialty.Icon.Tip") };
        frame.SetResourceReference(Border.BorderBrushProperty, "line");
        frame.SetResourceReference(Border.BackgroundProperty, "well");
        frame.DragOver += (_, e) =>
        {
            e.Effects = DroppedPicture(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        };
        frame.Drop += (_, e) =>
        {
            if (DroppedPicture(e) is string dropped) UsePicture(dropped);
            e.Handled = true;
        };
        var pencil = new Button
        {
            // as small as the one on a unit's picture and a division's emblem
            Content = "✎", Style = (Style)Application.Current.FindResource("HeadingButton"), Padding = new Thickness(0), Width = 18, MinWidth = 18, MinHeight = 18, Height = 18,
            FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -4, -4),
            ToolTip = Texts.Get("Units.Specialty.Icon.Change"),
        };
        System.Windows.Automation.AutomationProperties.SetName(pencil, (string)pencil.ToolTip);
        pencil.Click += (_, _) => Menus.ShowBelow(pencil,
        [
            new MenuChoice(Texts.Get("Units.Specialty.Icon.Game"), () => iconGrid.Visibility = iconGrid.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible,
                Tip: Texts.Get("Units.Specialty.Icon.Game.Tip")),
            new MenuChoice(Texts.Get("Units.Specialty.Icon.Picture"), ChoosePicture, Tip: Texts.Get("Units.Specialty.Icon.Picture.Tip", ("size", SpecialtyChangeRules.IconSize))),
        ]);
        var icon = new Grid { Width = FrameSize, Height = FrameSize, VerticalAlignment = VerticalAlignment.Top, Children = { frame, pencil } };

        var fields = new Grid { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        nameBox.Text = editing?.Title ?? "";
        nameBox.Tag = Texts.Get("Units.Specialty.Name.Hint");
        nameBox.ToolTip = Texts.Get("Units.Specialty.Name.Tip");
        nameBox.TextChanged += (_, _) =>
        {
            if (!codeTyped) SetCode(ModSpecialty.NameFrom(nameBox.Text));
            ShowProblem();
        };
        codeBox.Text = editing?.Name ?? "";
        codeBox.Tag = Texts.Get("Units.Specialty.Code.Hint");
        codeBox.ToolTip = Texts.Get(editing is null ? "Units.Specialty.Code.Tip" : editing.EditsGame ? "Units.Specialty.Code.Game.Tip" : "Units.Specialty.Code.Edit.Tip");
        // a game specialty keeps its code name: units name it so
        codeBox.IsReadOnly = editing?.EditsGame == true;
        codeBox.MaxLength = ModSpecialty.LongestName;
        codeBox.SetResourceReference(Control.FontFamilyProperty, "mono");
        codeBox.TextChanged += (_, _) =>
        {
            if (!settingCode) codeTyped = codeBox.Text != "";
            ShowProblem();
        };
        AddField(fields, 0, "Units.Specialty.Name", nameBox);
        AddField(fields, 1, "Units.Specialty.Code", codeBox);

        var top = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(fields, 1);
        top.Children.Add(icon);
        top.Children.Add(fields);
        BuildIconGrid();
        return top;
    }

    private bool settingCode;

    /// <summary>The code name made from the name, while it follows it.</summary>
    private void SetCode(string code)
    {
        settingCode = true;
        codeBox.Text = code;
        settingCode = false;
    }

    private static void AddField(Grid fields, int row, string label, FrameworkElement value)
    {
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new TextBlock { Text = Texts.Get(label), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        value.Margin = new Thickness(0, row == 0 ? 0 : 6, 0, 0);
        name.Margin = value.Margin;
        Grid.SetRow(name, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        fields.Children.Add(name);
        fields.Children.Add(value);
    }

    /// <summary>Game's…: the game's specialties' icons in a sunken grid; a click takes one.</summary>
    private void BuildIconGrid()
    {
        var icons = new WrapPanel();
        foreach (GameIcon each in gameIcons)
        {
            var button = new Button
            {
                Width = 40, Height = 40, Padding = new Thickness(2), Margin = new Thickness(0, 0, 2, 2), ToolTip = each.Title,
                Content = new SpecialtyIcon(each.PictureSource, 32),
            };
            System.Windows.Automation.AutomationProperties.SetName(button, each.Title);
            button.Click += (_, _) =>
            {
                gameTexture = each.Texture;
                ownPicture = null;
                chosenPicture = null;
                iconGrid.Visibility = Visibility.Collapsed;
                ShowIcon();
            };
            icons.Children.Add(button);
        }
        // three rows of icons, then it scrolls
        var scroller = new ScrollViewer { Content = icons, Height = 3 * 42 + 4, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(3, 3, 1, 1) };
        var well = new Bevel { Child = scroller };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        iconGrid.Child = well;
    }

    internal static TextBox TextArea() => new()
    {
        AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Height = 78, VerticalContentAlignment = VerticalAlignment.Top,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    /// <summary>A text's name above its box, the box the pop-up's width, and how many characters under it.</summary>
    internal static StackPanel TextField(TextBox box, string text, string name, string hint, string tip, double gapAbove)
    {
        var label = new TextBlock { Text = Texts.Get(name), Margin = new Thickness(0, gapAbove, 0, 3) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var characters = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) };
        characters.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        void ShowCount() => characters.Text = Texts.Count("Units.Specialty.Characters", box.Text.Length);
        box.Text = text;
        box.Tag = Texts.Get(hint);
        box.ToolTip = Texts.Get(tip);
        System.Windows.Automation.AutomationProperties.SetName(box, Texts.Get(name));
        box.TextChanged += (_, _) => ShowCount();
        ShowCount();
        return new StackPanel { Children = { label, box, characters } };
    }

    /// <summary>
    /// Effects: the changes to the values of every unit with the specialty, in a list, with a value, how and an amount
    /// under it to add one (+) and − to take the one selected off; then List in Tooltip.
    /// </summary>
    private StackPanel Effects()
    {
        var heading = new TextBlock { Text = Texts.Get("Units.Specialty.Effects"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 3) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var label = new TextBlock { Text = Texts.Get("Units.Specialty.Values"), Margin = new Thickness(0, 0, 0, 3) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var valueList = SunkenList(valueRows);

        foreach (EditableStat stat in EditableStat.All) valueField.Items.Add(new ComboBoxItem { Content = StatLabel(stat.Field), Tag = stat.Field });
        valueField.SelectedIndex = 0;
        valueField.ToolTip = Texts.Get("Units.Specialty.Value.Tip");
        foreach (string how in (string[])[SpecialtyValue.Multiply, SpecialtyValue.Add, SpecialtyValue.Set])
            valueHow.Items.Add(new ComboBoxItem { Content = HowLabel(how), Tag = how });
        valueHow.SelectedIndex = 0;
        // a new change starts where it does nothing: times 1, plus 0
        valueHow.SelectionChanged += (_, _) =>
        {
            valueAmount.Text = HowChosen switch { SpecialtyValue.Multiply => "1", SpecialtyValue.Add => "0", _ => "" };
            ShowAddable();
        };
        valueAmount.TextChanged += (_, _) => ShowAddable();
        foreach ((Button button, string text, string tip, Action click) in (ValueTuple<Button, string, string, Action>[])
            [(addValue, "+", "Units.Specialty.Value.Add.Tip", AddValue), (removeValue, "−", "Units.Specialty.Value.Remove.Tip", RemoveValue),
             (addAbility, "+", "Units.Specialty.Ability.Add.Tip", AddAbility), (removeAbility, "−", "Units.Specialty.Ability.Remove.Tip", RemoveAbility)])
        {
            button.Content = text;
            button.Style = (Style)Application.Current.FindResource("IconButton");
            button.ToolTip = Texts.Get(tip);
            button.Margin = new Thickness(6, 0, 0, 0);
            ToolTipService.SetShowOnDisabled(button, true);
            System.Windows.Automation.AutomationProperties.SetName(button, Texts.Get(tip));
            button.Click += (_, _) => click();
        }
        var add = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (FrameworkElement part in (FrameworkElement[])[removeValue, addValue, valueAmount, valueHow])
        {
            DockPanel.SetDock(part, Dock.Right);
            add.Children.Add(part);
        }
        add.Children.Add(valueField);
        var note = new TextBlock { Text = Texts.Get("Units.Specialty.Values.Note"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "muted");

        listInTooltip.Style = (Style)Application.Current.FindResource("Toggle");
        listInTooltip.Content = Texts.Get("Units.Specialty.ListInTooltip");
        listInTooltip.ToolTip = Texts.Get("Units.Specialty.ListInTooltip.Tip");
        listInTooltip.IsChecked = editing?.ListInTooltip ?? true;
        ShowValues();

        var abilityLabel = new TextBlock { Text = Texts.Get("Units.Specialty.Abilities"), Margin = new Thickness(0, 8, 0, 3) };
        abilityLabel.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var abilityList = SunkenList(abilityRows);
        FillAbilityChoice();
        abilityChoice.ToolTip = Texts.Get("Units.Specialty.Ability.Tip");
        abilityChoice.SelectionChanged += (_, _) => ShowAbilities();
        var addOne = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (FrameworkElement part in (FrameworkElement[])[removeAbility, addAbility])
        {
            DockPanel.SetDock(part, Dock.Right);
            addOne.Children.Add(part);
        }
        addOne.Children.Add(abilityChoice);
        var parts = new StackPanel { Children = { heading, label, valueList, add, note, abilityLabel, abilityList, addOne } };
        if (host is not null)
        {
            // the mod's own abilities: made here, changed and deleted only in the mod that made them
            var newAbility = new Button { Content = Texts.Get("Units.Ability.New"), ToolTip = Texts.Get("Units.Ability.New.Tip") };
            newAbility.Click += (_, _) => host.Open(null);
            editAbility.Content = Texts.Get("Units.Ability.Edit");
            editAbility.Margin = new Thickness(6, 0, 0, 0);
            editAbility.Click += (_, _) =>
            {
                if (SelectedAbility is string selected) host.Edit(selected);
            };
            deleteAbility.Content = Texts.Get("Units.Ability.Delete");
            deleteAbility.Margin = new Thickness(6, 0, 0, 0);
            deleteAbility.Click += (_, _) =>
            {
                if (SelectedOwn() is ModAbility own) host.Delete(own);
            };
            ToolTipService.SetShowOnDisabled(editAbility, true);
            ToolTipService.SetShowOnDisabled(deleteAbility, true);
            parts.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { newAbility, editAbility, deleteAbility } });
        }
        parts.Children.Add(listInTooltip);
        ShowAbilities();
        return parts;
    }

    /// <summary>A sunken list three rows high, scrolling past that.</summary>
    /// <param name="rows">Its rows.</param>
    /// <param name="height">How high it is.</param>
    internal static Bevel SunkenList(StackPanel rows, double height = 66)
    {
        var list = new Bevel { Child = new ScrollViewer { Content = rows, Height = height, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(2) } };
        list.SetResourceReference(Bevel.TopLeftProperty, "lo");
        list.SetResourceReference(Bevel.BottomRightProperty, "hi");
        list.SetResourceReference(Bevel.BackgroundProperty, "well");
        return list;
    }

    /// <summary>A row of a sunken list, selected when <paramref name="selected"/>; a click selects it.</summary>
    internal static Border ListRow(UIElement content, bool selected, Action select)
    {
        var line = new Border { Child = content, Padding = new Thickness(4, 2, 4, 2), Background = Brushes.Transparent };
        if (selected) line.SetResourceReference(Border.BackgroundProperty, "sel");
        line.MouseLeftButtonDown += (_, _) => select();
        return line;
    }

    /// <summary>A line of a list that has WARNO's own in it: what, how much in a column of its own, and "Game" at the right edge of WARNO's.</summary>
    /// <param name="name">What it is.</param>
    /// <param name="amount">How much of it, or which; null for an ability.</param>
    /// <param name="isGame">Whether WARNO gives it by itself.</param>
    /// <param name="marks">Whether any line of the list has the mark, for which the others leave room.</param>
    internal static Grid GameLine(TextBlock name, string? amount, bool isGame, bool marks)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        line.Children.Add(name);
        if (amount is not null)
        {
            var much = new TextBlock { Text = amount, Margin = new Thickness(10, 0, 0, 0) };
            much.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
            Grid.SetColumn(much, 1);
            line.Children.Add(much);
        }
        if (!marks) return line;
        var mark = new TextBlock { Text = isGame ? Texts.Get("Units.Specialties.Game") : "", FontSize = 11, MinWidth = 32, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        Grid.SetColumn(mark, 2);
        line.Children.Add(mark);
        return line;
    }

    /// <summary>"None" in an empty list.</summary>
    internal static TextBlock NoneRow()
    {
        var none = new TextBlock { Text = Texts.Get("Units.Specialty.Values.None"), Margin = new Thickness(4, 2, 4, 2) };
        none.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return none;
    }

    private string AbilityChosen => (string)((ComboBoxItem)abilityChoice.SelectedItem).Tag;

    private void AddAbility()
    {
        if (!addAbility.IsEnabled) return;
        abilities.Add(AbilityChosen);
        abilityAt = AbilitiesListed - 1;
        ShowAbilities();
        ((FrameworkElement)abilityRows.Children[abilityAt]).BringIntoView();
    }

    private void RemoveAbility()
    {
        if (!removeAbility.IsEnabled) return;
        abilities.RemoveAt(abilityAt - gives.Abilities.Count);
        abilityAt = Math.Min(abilityAt, AbilitiesListed - 1);
        ShowAbilities();
    }

    /// <summary>How many lines the abilities' list has: WARNO's, then those the mod makes it give.</summary>
    private int AbilitiesListed => gives.Abilities.Count + abilities.Count;

    /// <summary>The ability selected in the list; null for none.</summary>
    private string? SelectedAbility => abilityAt < 0 || abilityAt >= AbilitiesListed ? null
        : abilityAt < gives.Abilities.Count ? gives.Abilities[abilityAt].Ability : abilities[abilityAt - gives.Abilities.Count];

    /// <summary>The abilities in their list, those WARNO gives first; "None" when there are none. + is off for one it gives already.</summary>
    private void ShowAbilities()
    {
        abilityRows.Children.Clear();
        bool marks = gives.Abilities.Count > 0;
        for (int index = 0; index < AbilitiesListed; index++)
        {
            int at = index;
            bool isGame = index < gives.Abilities.Count;
            string ability = isGame ? gives.Abilities[index].Ability : abilities[index - gives.Abilities.Count];
            string title = isGame ? LabelFor(ability, gives.Abilities[index].OnInfantry) : AbilityLabel(ability);
            var name = new TextBlock { Text = title };
            if (host?.Game?.IsChanged(ability) == true && ModMarks.AreShown) name.Inlines.Add(ModMarks.Star());
            Border row = ListRow(GameLine(name, null, isGame, marks), index == abilityAt, () =>
            {
                abilityAt = at;
                ShowAbilities();
            });
            row.ToolTip = host?.TipOf(ability, title);
            abilityRows.Children.Add(row);
        }
        if (AbilitiesListed == 0) abilityRows.Children.Add(NoneRow());
        // what WARNO gives by itself is not the mod's to take off
        removeAbility.IsEnabled = abilityAt >= gives.Abilities.Count && abilityAt < AbilitiesListed;
        bool byGame = abilityChoice.SelectedItem is ComboBoxItem && gives.Abilities.Any(given => given.Ability == AbilityChosen);
        addAbility.IsEnabled = abilityChoice.SelectedItem is ComboBoxItem { IsEnabled: true } && !byGame && !abilities.Contains(AbilityChosen);
        addAbility.ToolTip = Texts.Get(byGame ? "Units.Ability.Given.Tip" : "Units.Specialty.Ability.Add.Tip");
        if (host is null) return;
        string? selected = SelectedAbility;
        (bool canEdit, string editTip) = selected is null ? (false, Texts.Get("Units.Ability.SelectFirst")) : host.EditOf(selected);
        (editAbility.IsEnabled, editAbility.ToolTip) = (canEdit, editTip == "" ? null : editTip);
        // only an ability the mod being edited made can be deleted
        bool own = SelectedOwn() is not null;
        deleteAbility.IsEnabled = own;
        deleteAbility.ToolTip = own ? Texts.Get("Units.Ability.Delete.Tip") : selected is null ? Texts.Get("Units.Ability.SelectFirst") : host.WhyNotDelete(selected);
    }

    /// <summary>The ability selected in the list when it is one of the mod's own; null otherwise.</summary>
    private ModAbility? SelectedOwn() =>
        SelectedAbility is string selected && host is not null ? host.Own().FirstOrDefault(ability => ability.AbilityName == selected) : null;

    /// <summary>An ability's name in the list of those WARNO gives, with the units that get it where only some do and it does not say so itself: "IFV (vehicles)".</summary>
    private static string LabelFor(string ability, bool? onInfantry)
    {
        string name = GameAbilityLabel(ability);
        return onInfantry is not bool infantry || name.Contains('(') || name.Contains('（') ? name
            : Texts.Get(infantry ? "Units.Ability.OnInfantry" : "Units.Ability.OnVehicles", ("ability", name));
    }

    /// <summary>The game's abilities, then under a heading the mod's own.</summary>
    private void FillAbilityChoice()
    {
        string? was = abilityChoice.SelectedItem is ComboBoxItem { Tag: string tag } ? tag : null;
        abilityChoice.Items.Clear();
        foreach (SpecialtyAbilities.GameAbility ability in SpecialtyAbilities.All)
            abilityChoice.Items.Add(new ComboBoxItem { Content = AbilityLabel(ability.Name), Tag = ability.Name });
        IReadOnlyList<ModAbility> own = [.. host?.All ?? []];
        if (own.Count > 0)
        {
            var heading = new ComboBoxItem { Content = host!.ModName, IsEnabled = false, FontWeight = FontWeights.Bold };
            abilityChoice.Items.Add(heading);
            foreach (ModAbility ability in own) abilityChoice.Items.Add(new ComboBoxItem { Content = ability.Title, Tag = ability.AbilityName });
        }
        abilityChoice.SelectedItem = abilityChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(item => was is not null && item.Tag as string == was) ?? abilityChoice.Items[0];
    }

    /// <summary>
    /// Back from New, Edit or Delete Ability: the mod's abilities again, an ability renamed or deleted followed in the
    /// list, and a new one given to this specialty.
    /// </summary>
    /// <param name="added">The ability just made, to give; null for none.</param>
    public void AbilitiesChanged(string? added)
    {
        HashSet<string> known = [.. SpecialtyAbilities.All.Select(ability => ability.Name), .. (host?.All ?? []).Select(ability => ability.AbilityName)];
        abilities.RemoveAll(name => !known.Contains(name));
        if (added is not null && !abilities.Contains(added))
        {
            abilities.Add(added);
            abilityAt = AbilitiesListed - 1;
        }
        abilityAt = Math.Min(abilityAt, AbilitiesListed - 1);
        FillAbilityChoice();
        ShowAbilities();
    }

    /// <summary>An ability's name: a game one's in the app's language, the mod's own by its name.</summary>
    private string AbilityLabel(string ability) =>
        host?.All.FirstOrDefault(own => own.AbilityName == ability)?.Title ?? GameAbilityLabel(ability);

    /// <summary>A game ability's name in the app's language.</summary>
    internal static string GameAbilityLabel(string ability) => ability switch
    {
        "Choc" => Texts.Get("Units.Ability.Choc"),
        "resolute" => Texts.Get("Units.Ability.resolute"),
        "reserviste" => Texts.Get("Units.Ability.reserviste"),
        "militia" => Texts.Get("Units.Ability.militia"),
        "security" => Texts.Get("Units.Ability.security"),
        "MilitaryPolice" => Texts.Get("Units.Ability.MilitaryPolice"),
        "IFV" => Texts.Get("Units.Ability.IFV"),
        "sniper" => Texts.Get("Units.Ability.sniper"),
        "Instructor_INF" => Texts.Get("Units.Ability.InstructorINF"),
        "Instructor_TNK" => Texts.Get("Units.Ability.InstructorTNK"),
        "GSR" => Texts.Get("Units.Ability.GSR"),
        "Counter_Battery_Radar" => Texts.Get("Units.Ability.CounterBatteryRadar"),
        "sigint_close" => Texts.Get("Units.Ability.SigintClose"),
        "sigint_far" => Texts.Get("Units.Ability.SigintFar"),
        "electronic_warfare" => Texts.Get("Units.Ability.ElectronicWarfare"),
        "jammer" => Texts.Get("Units.Ability.jammer"),
        "jammer_arty" => Texts.Get("Units.Ability.JammerArty"),
        "jammer_gsr" => Texts.Get("Units.Ability.JammerGsr"),
        "UAV" => Texts.Get("Units.Ability.UAV"),
        "eo_dazzler" => Texts.Get("Units.Ability.EoDazzler"),
        "gunship_plane" => Texts.Get("Units.Ability.GunshipPlane"),
        "Artillerie_tag_on_shoot" => Texts.Get("Units.Ability.ArtillerieTagOnShoot"),
        _ => ability,
    };

    private string HowChosen => (string)((ComboBoxItem)valueHow.SelectedItem).Tag;

    private string FieldChosen => (string)((ComboBoxItem)valueField.SelectedItem).Tag;

    /// <summary>The amount typed, as the game takes it (a percentage set or added as its fraction); null when it is not a number.</summary>
    private double? AmountTyped()
    {
        string text = valueAmount.Text.Trim().TrimEnd('%').Trim();
        if (Data.TypedNumber.Read(text, Texts.Catalog.Culture) is not double amount) return null;
        return EditableStat.Of(FieldChosen)?.IsPercent == true && HowChosen != SpecialtyValue.Multiply ? amount / 100 : amount;
    }

    /// <summary>+ is off without an amount, and for one that changes nothing (+0, ×1); its tooltip says why.</summary>
    private void ShowAddable()
    {
        string? why = AmountTyped() is not double amount ? Texts.Get("Units.Ability.Amount.Number")
            : HowChosen == SpecialtyValue.Multiply && amount == 1 || HowChosen == SpecialtyValue.Add && amount == 0 ? Texts.Get("Units.Ability.Amount.NoChange") : null;
        addValue.IsEnabled = why is null;
        addValue.ToolTip = why ?? Texts.Get("Units.Specialty.Value.Add.Tip");
    }

    private void AddValue()
    {
        if (!addValue.IsEnabled || AmountTyped() is not double amount) return;
        values.Add(new SpecialtyValue(FieldChosen, HowChosen, amount));
        valueAt = values.Count - 1;
        ShowValues();
        ((FrameworkElement)valueRows.Children[gives.Values.Count + valueAt]).BringIntoView();
    }

    private void RemoveValue()
    {
        if (valueAt < 0 || valueAt >= values.Count) return;
        values.RemoveAt(valueAt);
        valueAt = Math.Min(valueAt, values.Count - 1);
        ShowValues();
    }

    /// <summary>What WARNO gives, then the changes, in the list: "Strength   +1   Game", "Cost   +10", "Speed   ×0.9"; "None" when there is nothing.</summary>
    private void ShowValues()
    {
        valueRows.Children.Clear();
        bool marks = gives.Values.Count > 0;
        foreach ((string name, string amount) in gives.Values) valueRows.Children.Add(ListRow(GameLine(new TextBlock { Text = name }, amount, isGame: true, marks), false, () => { }));
        for (int index = 0; index < values.Count; index++)
        {
            SpecialtyValue value = values[index];
            int at = index;
            valueRows.Children.Add(ListRow(GameLine(new TextBlock { Text = StatLabel(value.Field) }, AmountText(value), isGame: false, marks), index == valueAt, () =>
            {
                valueAt = at;
                ShowValues();
            }));
        }
        if (valueRows.Children.Count == 0) valueRows.Children.Add(NoneRow());
        removeValue.IsEnabled = valueAt >= 0 && valueAt < values.Count;
        ShowAddable();
    }

    /// <summary>The change as the list shows it: "+10", "−5", "×0.9", "= 50", a percentage with "%".</summary>
    internal static string AmountText(SpecialtyValue value)
    {
        bool percent = EditableStat.Of(value.Field)?.IsPercent == true && value.How != SpecialtyValue.Multiply;
        double shown = percent ? value.Amount * 100 : value.Amount;
        string number = Math.Abs(shown).ToString("0.###", Texts.Catalog.Culture) + (percent ? "%" : "");
        return value.How switch
        {
            SpecialtyValue.Add => (shown < 0 ? "−" : "+") + number,
            SpecialtyValue.Multiply => "×" + (shown < 0 ? "−" : "") + number,
            _ => "= " + (shown < 0 ? "−" : "") + number,
        };
    }

    internal static string HowLabel(string how) => Texts.Get(how switch
    {
        SpecialtyValue.Multiply => "Units.Specialty.How.Multiply",
        SpecialtyValue.Add => "Units.Specialty.How.Add",
        _ => "Units.Specialty.How.Set",
    });

    /// <summary>A value's name, as the Unit pane shows it.</summary>
    internal static string StatLabel(string field) => Texts.Get(field switch
    {
        UnitField.Cost => "Units.Stat.Cost",
        UnitField.Strength => "Units.Stat.Strength",
        UnitField.Soldiers => "Units.Stat.Soldiers",
        UnitField.Speed => "Units.Stat.Speed",
        UnitField.RoadSpeed => "Units.Stat.RoadSpeed",
        UnitField.Optics => "Units.Stat.Optics",
        UnitField.Stealth => "Units.Stat.Stealth",
        UnitField.Ecm => "Units.Stat.Ecm",
        UnitField.FrontArmor => "Units.Stat.FrontArmor",
        UnitField.SideArmor => "Units.Stat.SideArmor",
        UnitField.RearArmor => "Units.Stat.RearArmor",
        UnitField.TopArmor => "Units.Stat.TopArmor",
        UnitField.Fuel => "Units.Pane.Fuel",
        UnitField.Autonomy => "Units.Pane.Autonomy",
        UnitField.Supply => "Units.Pane.Supply",
        UnitField.Vision => "Units.Pane.Vision",
        _ => "Units.Pane.ForwardDeploy",
    });

    /// <summary>Delete… at the left (Edit Specialty), then what is missing, then Create or Done and Cancel at the right.</summary>
    private DockPanel Foot()
    {
        create.Content = Texts.Get(editing is null ? "Units.Nation.Create" : "Units.Nation.Done");
        create.SetResourceReference(FrameworkElement.StyleProperty, "GoButton");
        create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => Keep();
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Units.Specialty.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => _ = Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(create, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { cancel, create } };
        if (editing is not null && delete is not null)
        {
            var remove = new Button { Content = Texts.Get("Units.Specialty.Delete"), ToolTip = Texts.Get("Units.Specialty.Delete.Tip"), Margin = new Thickness(0, 0, 8, 0) };
            remove.SetResourceReference(Control.ForegroundProperty, "warn");
            remove.Click += (_, _) => delete(editing);
            DockPanel.SetDock(remove, Dock.Left);
            foot.Children.Add(remove);
        }
        foot.Children.Add(problem);
        return foot;
    }

    /// <summary>The picture file dropped, when it is one picture an icon can be made from; null otherwise.</summary>
    internal static string? DroppedPicture(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && PictureTypes.Contains(Path.GetExtension(files[0]).ToLowerInvariant()) ? files[0] : null;

    /// <summary>Picture…: a picture of the user's own, kept when the specialty is.</summary>
    private void ChoosePicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Texts.Get("Units.Specialty.Icon.Picture.Title"),
            Filter = Texts.Get("Divisions.Pane.Emblem.Picture.Filter") + "|" + string.Join(";", PictureTypes.Select(type => "*" + type)),
        };
        if (dialog.ShowDialog(Window.GetWindow(Box)) == true) UsePicture(dialog.FileName);
    }

    private void UsePicture(string file)
    {
        chosenPicture = file;
        ownPicture = file;
        gameTexture = null;
        ShowIcon();
    }

    /// <summary>The icon in its frame: the picture of the user's own, else the game icon, else a dashed outline.</summary>
    private void ShowIcon()
    {
        iconPlace.Children.Clear();
        if (ownPicture is string file && SpecialtyIcon.OwnPicture(file) is ImageSource picture)
            iconPlace.Children.Add(new Image { Source = picture, Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform });
        else if (gameTexture is string texture && gameIcons.FirstOrDefault(icon => icon.Texture == texture) is GameIcon game)
            iconPlace.Children.Add(new SpecialtyIcon(game.PictureSource, IconSize));
        else
        {
            var outline = new System.Windows.Shapes.Rectangle { StrokeDashArray = [3, 3], StrokeThickness = 1, Width = IconSize, Height = IconSize };
            outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "muted");
            iconPlace.Children.Add(outline);
        }
        ShowProblem();
    }

    /// <summary>What keeps the specialty from being made, said at the left of Create; "" when nothing does.</summary>
    private string Problem()
    {
        string code = codeBox.Text.Trim();
        if (nameBox.Text.Trim() == "") return Texts.Get("Units.Specialty.Problem.Name");
        if (!ModSpecialty.IsName(code)) return Texts.Get("Units.Specialty.Problem.Code");
        if (takenNames.Contains(code)) return Texts.Get("Units.Specialty.Problem.Taken", ("code", code));
        if (ownPicture is null && gameTexture is null) return Texts.Get("Units.Specialty.Problem.Icon");
        if (ownPicture is not null && SpecialtyIcon.OwnPicture(ownPicture) is null) return Texts.Get("Units.Nation.Problem.Picture");
        return "";
    }

    private void ShowProblem()
    {
        string why = Problem();
        problem.Text = why;
        problem.ToolTip = why == "" ? null : why;
        problem.Visibility = why == "" ? Visibility.Collapsed : Visibility.Visible;
        create.IsEnabled = why == "";
    }

    /// <summary>Esc goes back; Enter keeps the specialty when it can be (its texts are one line each).</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (OpenList.Takes(e)) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _ = Cancel();
        }
        else if (e.Key == Key.Enter && e.OriginalSource == valueAmount)
        {
            // Enter in the amount adds the change, not the specialty
            e.Handled = true;
            AddValue();
        }
        else if (e.Key == Key.Enter && e.OriginalSource is not ComboBox)
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>What it was opened with, to tell whether something was changed.</summary>
    private readonly string asOpened;

    private static string Text(ModSpecialty specialty) => specialty.ToJson().ToJsonString();

    /// <summary>The numbers changed in WARNO's abilities when it opened.</summary>
    private IReadOnlyList<EffectEdit> editsAsOpened;

    /// <summary>Whether something was changed since it opened.</summary>
    public bool IsChanged => IsSpecialtyChanged || host?.Game?.AreThe(editsAsOpened) == false;

    /// <summary>Whether something of the specialty itself was, rather than a number of one of WARNO's abilities.</summary>
    public bool IsSpecialtyChanged => chosenPicture is not null || Text(Current()) != asOpened;

    /// <summary>Cancel or Esc: closes it without its changes, asking first when there are any, as the rule popup does.</summary>
    public async Task Cancel()
    {
        if (await MayDiscard()) back();
    }

    /// <summary>Takes back the numbers of WARNO's abilities changed since it opened, as it closes without its changes.</summary>
    public void Discard() => host?.Game?.Reset(editsAsOpened);

    /// <summary>Numbers of abilities the list beside it has let go of meanwhile (Restore of another specialty): Cancel here does not bring them back.</summary>
    public void NumbersLetGo(IReadOnlyCollection<string> abilities) => editsAsOpened = host?.Game?.Without(editsAsOpened, abilities) ?? [];

    /// <summary>Whether its changes, if any, may be thrown away: asked when there are some.</summary>
    public async Task<bool> MayDiscard() =>
        !IsChanged || await MainView.Of(Box).Floating.MayDiscard();

    /// <summary>Create or Done: the specialty, with the picture chosen for its icon. False when something is missing.</summary>
    public bool Keep()
    {
        if (Problem() != "")
        {
            nameBox.Focus();
            return false;
        }
        if (keep(Current(), chosenPicture) is not string why) return true;
        problem.Text = why;
        problem.ToolTip = why;
        problem.Visibility = Visibility.Visible;
        return false;
    }

    /// <summary>The specialty as the pop-up has it now.</summary>
    private ModSpecialty Current()
    {
        var specialty = new ModSpecialty
        {
            Name = codeBox.Text.Trim(),
            Title = nameBox.Text.Trim(),
            Description = descriptionBox.Text.Trim(),
            Values = [.. values],
            Abilities = [.. abilities],
            ListInTooltip = listInTooltip.IsChecked == true,
            GameTexture = ownPicture is null ? gameTexture : null,
            PictureFile = ownPicture is not null && chosenPicture is null ? editing?.PictureFile : null,
            EditsGame = editing?.EditsGame == true,
            HasNoTitleLine = editing?.HasNoTitleLine == true,
            HasNoDescriptionLine = editing?.HasNoDescriptionLine == true,
            HasNoMoreLine = editing?.HasNoMoreLine == true,
        };
        // the game's own longer text left as it is stays the game's, in every language; a new one without any has no line
        string more = moreBox.Text.Trim();
        specialty.More = more == (gameTexts?.More.Trim() ?? "") ? null : more;
        specialty.KeepsTexts = specialty.EditsGame && (gameTexts is not (string title, string description, _)
            ? editing!.KeepsTexts && specialty.Title == editing.Title && specialty.Description == editing.Description
            : specialty.Title == title.Trim() && specialty.Description == description.Trim());
        return specialty;
    }
}
