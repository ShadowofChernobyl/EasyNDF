using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// New Trait and Edit Trait, opened beside the Weapon Traits pop-up (its + and a trait's menu): the trait's icon, as wide as the
/// game's and on the colour of its weapon card, its name, code name and description, whether the game's Weapon filter lists it,
/// and what it does: to the weapon's values (Weapon), to every unit that has the weapon (Units), and to the units near each hit
/// (Impact). The icon is a game trait's (Game's…, a grid of them) or a picture of the user's own (Picture…, or dropped on it).
/// The code name follows the name until it is typed over. Create or Done keeps it in Weapon Traits, while what is missing is
/// said at their left; Cancel or Esc closes it without, asking first when something was changed. For one of WARNO's own, its
/// lists start with a line for what WARNO does with it, marked Game.
/// </summary>
public sealed class WeaponTraitPopup
{
    /// <summary>The pop-up's width, the Weapon Traits pop-up's.</summary>
    private const double Width = 419;

    /// <summary>The files the weapons are in: the missiles have one of their own.</summary>
    public const string WeaponsFile = "Ammunition.ndf", MissilesFile = "AmmunitionMissiles.ndf";

    /// <summary>The icon's frame, and the icon in it, as big as its picture.</summary>
    private const double FrameWidth = 112, FrameHeight = 64;

    /// <summary>The colour of the game's weapon card, which a trait's icon is drawn on.</summary>
    private static readonly Brush CardColour = Frozen(0x86, 0x7a, 0x5e), CardHover = Frozen(0xa3, 0x96, 0x73);

    private static SolidColorBrush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    /// <summary>A game trait's icon offered: its name, its texture and its picture.</summary>
    public sealed record GameIcon(string Title, string Texture, string PictureSource);

    private readonly IReadOnlySet<string> takenNames;
    private readonly IReadOnlyList<GameIcon> gameIcons;
    private readonly Func<ModWeaponTrait, string?, string?> keep;
    private readonly Action back, done;
    private readonly Action<ModWeaponTrait>? delete;
    private readonly SpecialtyPopup.AbilityHost host;
    private readonly Func<string, IReadOnlyList<string>> choicesOf;
    private readonly WeaponTrait? game;

    /// <summary>The trait being changed; null for a new one.</summary>
    public ModWeaponTrait? Editing { get; }

    private readonly TextBox nameBox = new(), codeBox = new();
    private readonly TextBox descriptionBox = SpecialtyPopup.TextArea();
    private readonly Grid iconPlace = new() { Width = WeaponTraitChangeRules.IconWidth, Height = WeaponTraitChangeRules.IconHeight };
    private readonly Border frame = new() { Width = FrameWidth, Height = FrameHeight, BorderThickness = new Thickness(1), AllowDrop = true };
    private readonly Border iconGrid = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private readonly CheckBox inFilter = new() { Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox listInTooltip = new() { Margin = new Thickness(0, 9, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock problem = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button create = new();

    // what it does: the weapon's values, its units' values and abilities, the abilities where it hits
    private readonly Picked<TraitValue> values;
    private readonly Picked<SpecialtyValue> unitValues;
    private readonly Picked<string> unitAbilities;
    private readonly Picked<TraitImpact> impact;
    private readonly TabItem weaponTab = new(), unitsTab = new(), impactTab = new();

    private readonly ComboBox valueField = new(), valueHow = new() { Margin = new Thickness(6, 0, 0, 0) }, valueChoice = new() { Width = 150, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBox valueAmount = Amount("1.2");
    private readonly ComboBox unitField = new(), unitHow = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBox unitAmount = Amount("10");
    private readonly ComboBox unitAbility = new(), impactAbility = new();
    private readonly TextBox impactSeconds = Amount("10");
    private readonly List<(Picked<string>? Units, Button Edit, Button Delete)> abilityButtons = [];

    /// <summary>Whether the code name was typed over, so it no longer follows the name.</summary>
    private bool codeTyped, settingCode;

    /// <summary>The icon: a game texture, or a picture of the user's own (the one it has, or one chosen here, not kept yet).</summary>
    private string? gameTexture, ownPicture, chosenPicture;

    /// <summary>What it was opened with, to tell whether something was changed.</summary>
    private readonly string asOpened;

    /// <summary>The pop-up, built, for the owner to show.</summary>
    public FrameworkElement Box { get; }

    /// <param name="editing">The trait to change; null for a new one.</param>
    /// <param name="takenNames">The code names the game's traits and the others have.</param>
    /// <param name="gameIcons">The game's traits' icons, for Game's….</param>
    /// <param name="keep">Create or Done: the trait, and the picture chosen for its icon to keep (null when none was chosen); what went wrong, or null.</param>
    /// <param name="back">Cancel or Esc: back to Weapon Traits.</param>
    /// <param name="done">Done with nothing of the trait changed: back to Weapon Traits too, with what was changed of its abilities.</param>
    /// <param name="delete">Delete…, for a trait being changed; null for a new one.</param>
    /// <param name="host">The mod's own abilities, and New, Edit and Delete Ability.</param>
    /// <param name="choicesOf">What a switch or choice of a weapon can be set to, as the file writes it.</param>
    /// <param name="game">For one of the game's traits: it as the game has it, so its name and text are kept in every language while unchanged.</param>
    /// <param name="weaponFile">The file of the weapon it is opened for.</param>
    public WeaponTraitPopup(ModWeaponTrait? editing, IReadOnlySet<string> takenNames, IReadOnlyList<GameIcon> gameIcons, Func<ModWeaponTrait, string?, string?> keep, Action back, Action done,
        Action<ModWeaponTrait>? delete, SpecialtyPopup.AbilityHost host, Func<string, IReadOnlyList<string>> choicesOf, WeaponTrait? game, string weaponFile)
    {
        editsAsOpened = host.Game?.Edits ?? [];
        Editing = editing;
        this.takenNames = takenNames;
        this.gameIcons = gameIcons;
        this.keep = keep;
        this.back = back;
        this.done = done;
        this.delete = delete;
        this.host = host;
        this.choicesOf = choicesOf;
        this.game = game;
        gameTexture = editing?.GameTexture;
        ownPicture = editing?.PictureFile is string file ? ModFolders.FindPicture(file) ?? file : null;
        codeTyped = editing is not null;
        // what WARNO does with one of its own: a line in each list it has something in
        string trait = editing is { EditsGame: true } ? editing.Name : "", title = game?.Name ?? trait;
        List<EffectTip.Line> sets = [.. TraitWorkings.Sets(trait).Select(set => new EffectTip.Line(SetLabel(set.Field), SetText(set)))], unitSets = [.. UnitsGet(trait)];
        string setsFile = TraitWorkings.OfMissiles.Contains(trait) ? MissilesFile : weaponFile, unitFile = trait == TraitWorkings.SmokeShells ? OnOrder.OrdersFile : UnitReader.TacticalUnitsFile;
        values = new(editing?.Values, value => (WeaponPane.ValueLabel(value.Field), AmountText(value)), ShowCounts) { Given = sets.Count == 0 ? null : (title, () => EffectTip.Of(title, [], sets, setsFile)) };
        unitValues = new(editing?.UnitValues, value => (SpecialtyPopup.StatLabel(value.Field), SpecialtyPopup.AmountText(value)), ShowCounts)
        {
            Given = unitSets.Count == 0 ? null : (title, () => EffectTip.Of(title, [], unitSets, unitFile)),
        };
        unitAbilities = new(editing?.UnitAbilities, name => (AbilityLabel(name, host.All), null), ShowCounts)
        {
            TipOf = name => host.TipOf(name, AbilityLabel(name, host.All)), IsStarred = name => ModMarks.AreShown && host.Game?.IsChanged(name) == true,
        };
        impact = new(editing?.Impact, ImpactLine, ShowCounts);

        var parts = new StackPanel();
        parts.Children.Add(Title());
        parts.Children.Add(Top());
        parts.Children.Add(iconGrid);
        descriptionBox.Height = 62;
        // the game's texts have several lines; Enter starts one
        descriptionBox.AcceptsReturn = true;
        parts.Children.Add(SpecialtyPopup.TextField(descriptionBox, editing?.Description ?? "", "Units.Specialty.Description", "Weapons.Trait.Description.Hint", "Weapons.Trait.Description.Tip", 8));
        Toggle(inFilter, "Weapons.Trait.Filter", "Weapons.Trait.Filter.Tip", editing?.InFilter ?? true);
        parts.Children.Add(inFilter);
        var heading = new TextBlock { Text = Texts.Get("Units.Specialty.Effects"), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 9, 0, 5) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        parts.Children.Add(heading);
        parts.Children.Add(Tabs());
        Toggle(listInTooltip, "Units.Specialty.ListInTooltip", "Weapons.Trait.ListInTooltip.Tip", editing?.ListInTooltip ?? true);
        parts.Children.Add(listInTooltip);
        problem.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        parts.Children.Add(Foot());

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        Box = box;
        ShowIcon();
        ShowCounts();
        ShowProblem();
        asOpened = Text(Current());
        // the keyboard goes to the name, so typing names the trait at once
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        });
    }

    private static void Toggle(CheckBox toggle, string text, string tip, bool on)
    {
        toggle.Style = (Style)Application.Current.FindResource("Toggle");
        toggle.Content = Texts.Get(text);
        toggle.ToolTip = Texts.Get(tip);
        toggle.IsChecked = on;
    }

    private static TextBox Amount(string text) => new() { Width = 52, Text = text, Margin = new Thickness(6, 0, 0, 0) };

    // ---- the head: icon, name, code name ----

    /// <summary>The title in bold, and where it is under it: "Weapon Traits › New Trait".</summary>
    private StackPanel Title()
    {
        string title = Texts.Get(Editing is null ? "Weapons.Trait.New.Title" : "Weapons.Trait.Edit.Title");
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = Texts.Get("Weapons.Traits.Title") + " › " + title, FontSize = 11, Margin = new Thickness(0, 0, 0, 7), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { heading, sub } };
    }

    /// <summary>The icon in its frame with ✎ on its corner; the name and the code name at its right.</summary>
    private Grid Top()
    {
        frame.Child = iconPlace;
        frame.ToolTip = Texts.Get("Weapons.Trait.Icon.Tip");
        frame.SetResourceReference(Border.BorderBrushProperty, "line");
        frame.DragOver += (_, e) =>
        {
            e.Effects = SpecialtyPopup.DroppedPicture(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        };
        frame.Drop += (_, e) =>
        {
            if (SpecialtyPopup.DroppedPicture(e) is string dropped) UsePicture(dropped);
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
                Tip: Texts.Get("Weapons.Trait.Icon.Game.Tip")),
            new MenuChoice(Texts.Get("Units.Specialty.Icon.Picture"), ChoosePicture,
                Tip: Texts.Get("Weapons.Trait.Icon.Picture.Tip", ("width", WeaponTraitChangeRules.IconWidth), ("height", WeaponTraitChangeRules.IconHeight))),
        ]);
        var icon = new Grid { Width = FrameWidth, Height = FrameHeight, VerticalAlignment = VerticalAlignment.Top, Children = { frame, pencil } };

        var fields = new Grid { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        nameBox.Text = Editing?.Title ?? "";
        nameBox.Tag = Texts.Get("Weapons.Trait.Name.Hint");
        nameBox.ToolTip = Texts.Get("Weapons.Trait.Name.Tip");
        nameBox.TextChanged += (_, _) =>
        {
            if (!codeTyped)
            {
                settingCode = true;
                codeBox.Text = ModWeaponTrait.NameFrom(nameBox.Text);
                settingCode = false;
            }
            ShowProblem();
        };
        codeBox.Text = Editing?.Name ?? "";
        codeBox.Tag = Texts.Get("Weapons.Trait.Code.Hint");
        codeBox.ToolTip = Texts.Get(Editing?.EditsGame == true ? "Weapons.Trait.Code.Game.Tip" : "Weapons.Trait.Code.Tip");
        // a game trait keeps its code name: weapons name it so
        codeBox.IsReadOnly = Editing?.EditsGame == true;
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

    private static void AddField(Grid fields, int row, string label, FrameworkElement value)
    {
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new TextBlock { Text = Texts.Get(label), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        value.Margin = new Thickness(0, row == 0 ? 0 : 6, 0, 0);
        name.Margin = new Thickness(0, row == 0 ? 0 : 6, 8, 0);
        Grid.SetRow(name, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        fields.Children.Add(name);
        fields.Children.Add(value);
    }

    /// <summary>Game's…: the game's traits' icons in a grid on the colour of its weapon card; a click takes one.</summary>
    private void BuildIconGrid()
    {
        var icons = new WrapPanel();
        foreach (GameIcon each in gameIcons)
        {
            var cell = new Border { Width = 52, Height = 32, Margin = new Thickness(0, 0, 2, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = each.Title, Child = new SpecialtyIcon(each.PictureSource, 48, WeaponTraitChangeRules.IconWidth) { Height = 24 } };
            System.Windows.Automation.AutomationProperties.SetName(cell, each.Title);
            cell.MouseEnter += (_, _) => cell.Background = CardHover;
            cell.MouseLeave += (_, _) => cell.Background = Brushes.Transparent;
            void Take()
            {
                gameTexture = each.Texture;
                (ownPicture, chosenPicture) = (null, null);
                iconGrid.Visibility = Visibility.Collapsed;
                ShowIcon();
            }
            cell.MouseLeftButtonUp += (_, _) => Take();
            KeyPick.Make(cell, Take, "icon:" + each.Texture);
            icons.Children.Add(cell);
        }
        // three rows of icons, then it scrolls
        var scroller = new ScrollViewer { Content = icons, Height = 106, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(3, 3, 1, 1) };
        var well = new Bevel { Child = scroller, Background = CardColour };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        iconGrid.Child = well;
    }

    /// <summary>Picture…: a picture of the user's own, kept when the trait is.</summary>
    private void ChoosePicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Texts.Get("Units.Specialty.Icon.Picture.Title"),
            Filter = Texts.Get("Divisions.Pane.Emblem.Picture.Filter") + "|" + string.Join(";", SpecialtyPopup.PictureTypes.Select(type => "*" + type)),
        };
        if (dialog.ShowDialog(Window.GetWindow(Box)) == true) UsePicture(dialog.FileName);
    }

    private void UsePicture(string file)
    {
        (chosenPicture, ownPicture, gameTexture) = (file, file, null);
        ShowIcon();
    }

    /// <summary>The icon in its frame, on the colour of the game's weapon card: the picture of the user's own, else the game icon, else a dashed outline.</summary>
    private void ShowIcon()
    {
        iconPlace.Children.Clear();
        ImageSource? own = ownPicture is string file ? SpecialtyIcon.OwnPicture(file) : null;
        GameIcon? taken = own is null && gameTexture is string texture ? gameIcons.FirstOrDefault(icon => string.Equals(icon.Texture, texture, StringComparison.OrdinalIgnoreCase)) : null;
        if (own is not null) iconPlace.Children.Add(new Image { Source = own, Stretch = Stretch.Uniform });
        else if (taken is not null) iconPlace.Children.Add(new SpecialtyIcon(taken.PictureSource, WeaponTraitChangeRules.IconWidth, WeaponTraitChangeRules.IconWidth) { Height = WeaponTraitChangeRules.IconHeight });
        else
        {
            var outline = new System.Windows.Shapes.Rectangle { StrokeDashArray = [3, 3], StrokeThickness = 1 };
            outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "muted");
            iconPlace.Children.Add(outline);
        }
        if (own is null && taken is null) frame.SetResourceReference(Border.BackgroundProperty, "well");
        else frame.Background = CardColour;
        ShowProblem();
    }

    // ---- the effects ----

    /// <summary>A list of changes with one selected: what a click on a row picks, and − removes.</summary>
    private sealed class Picked<T>(IEnumerable<T>? items, Func<T, (string Name, string? Amount)> text, Action changed)
    {
        private readonly StackPanel rows = new();

        /// <summary>The changes, in the order they were added.</summary>
        public List<T> Items { get; } = [.. items ?? []];

        /// <summary>The one selected; -1 for none.</summary>
        public int At { get; private set; } = -1;

        public bool HasSelected => At >= 0 && At < Items.Count;

        /// <summary>− under the list, off while none is selected.</summary>
        public Button Remove { get; } = new();

        /// <summary>The line for what WARNO does with its own trait, before the changes: its name, and its tooltip, which says what; null for none.</summary>
        public (string Name, Func<ToolTip> Tip)? Given { get; init; }

        /// <summary>How many lines the list has.</summary>
        public int Count => Items.Count + Before;

        private int Before => Given is null ? 0 : 1;

        /// <summary>A line's tooltip; null for none.</summary>
        public Func<T, ToolTip?>? TipOf { get; init; }

        /// <summary>Whether a line has the star of a changed value.</summary>
        public Func<T, bool>? IsStarred { get; init; }

        public Bevel List(double height) => SpecialtyPopup.SunkenList(rows, height);

        /// <summary>Adds a change in place of one like it, and selects it.</summary>
        public void Put(T item, Func<T, bool> same)
        {
            int found = Items.FindIndex(each => same(each));
            if (found >= 0) Items[found] = item;
            else Items.Add(item);
            At = found >= 0 ? found : Items.Count - 1;
            Show();
            ((FrameworkElement)rows.Children[Before + At]).BringIntoView();
            changed();
        }

        public void RemoveSelected()
        {
            if (!HasSelected) return;
            Items.RemoveAt(At);
            At = Math.Min(At, Items.Count - 1);
            Show();
            changed();
        }

        /// <summary>The changes that no longer are, taken out.</summary>
        public void RemoveAll(Predicate<T> gone)
        {
            Items.RemoveAll(gone);
            At = Math.Min(At, Items.Count - 1);
            Show();
            changed();
        }

        /// <summary>The rows again: what WARNO does, then for each change the name, and its amount in the code font at the right; "None" when there are none.</summary>
        public void Show()
        {
            rows.Children.Clear();
            if (Given is (string title, Func<ToolTip> says))
            {
                Border row = SpecialtyPopup.ListRow(SpecialtyPopup.GameLine(new TextBlock { Text = title }, null, isGame: true, marks: true), false, () => { });
                row.ToolTip = says();
                rows.Children.Add(row);
            }
            for (int index = 0; index < Items.Count; index++)
            {
                (string name, string? amount) = text(Items[index]);
                var line = new TextBlock { Text = name };
                if (IsStarred?.Invoke(Items[index]) == true) line.Inlines.Add(ModMarks.Star());
                int at = index;
                Border row = SpecialtyPopup.ListRow(SpecialtyPopup.GameLine(line, amount, isGame: false, marks: Given is not null), index == At, () =>
                {
                    At = at;
                    Show();
                    changed();
                });
                row.ToolTip = TipOf?.Invoke(Items[index]);
                rows.Children.Add(row);
            }
            if (Count == 0) rows.Children.Add(SpecialtyPopup.NoneRow());
            Remove.IsEnabled = HasSelected;
        }
    }

    /// <summary>What a tab says: its name, how many effects it has ("" for none), and its tooltip, which its page does not have.</summary>
    public sealed record TabName(string Name, string Count, string Tip);

    /// <summary>A tab's name with its count small and raised after it, in the colours the tab style gives the name.</summary>
    private static readonly DataTemplate TabTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(
        "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><StackPanel Orientation=\"Horizontal\" Background=\"Transparent\" ToolTip=\"{Binding Tip}\"><TextBlock Text=\"{Binding Name}\"/>"
        + "<TextBlock Text=\"{Binding Count}\" FontSize=\"9.5\" FontWeight=\"Normal\" Margin=\"3,-2,0,0\" VerticalAlignment=\"Top\" Foreground=\"{DynamicResource accent}\"/></StackPanel></DataTemplate>");

    private void ShowCounts()
    {
        static void Show(TabItem tab, string name, int number, string tip) => tab.Header = new TabName(Texts.Get(name), number == 0 ? "" : Texts.Number(number), tip);
        Show(weaponTab, "Weapons.Trait.Tab.Weapon", values.Count, Texts.Get("Weapons.Trait.Tab.Weapon.Tip", ("file", WeaponsFile)));
        Show(unitsTab, "Weapons.Trait.Tab.Units", unitValues.Count + unitAbilities.Count, Texts.Get("Weapons.Trait.Tab.Units.Tip", ("file", UnitReader.TacticalUnitsFile)));
        Show(impactTab, "Weapons.Trait.Tab.Impact", impact.Items.Count, Texts.Get("Weapons.Trait.Tab.Impact.Tip"));
        ShowAddable();
        ShowAbilityButtons();
    }

    /// <summary>What it does, in three tabs: to the weapon, to its units, and where it hits.</summary>
    private TabControl Tabs()
    {
        var tabs = new TabControl { Height = 332 };
        tabs.SetResourceReference(FrameworkElement.StyleProperty, "SheetTabs");
        void Tab(TabItem tab, string name, StackPanel page)
        {
            tab.HeaderTemplate = TabTemplate;
            tab.Content = page;
            // a page takes its text's colour from its tab, which has none of the theme's
            page.SetResourceReference(TextElement.ForegroundProperty, "ink");
            tab.SetResourceReference(FrameworkElement.StyleProperty, "SheetTab");
            System.Windows.Automation.AutomationProperties.SetName(tab, Texts.Get(name));
            tabs.Items.Add(tab);
        }
        Tab(weaponTab, "Weapons.Trait.Tab.Weapon", WeaponPage());
        Tab(unitsTab, "Weapons.Trait.Tab.Units", UnitsPage());
        Tab(impactTab, "Weapons.Trait.Tab.Impact", ImpactPage());
        return tabs;
    }

    private static TextBlock Label(string key, double gapAbove = 3)
    {
        var label = new TextBlock { Text = Texts.Get(key), Margin = new Thickness(0, gapAbove, 0, 3) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return label;
    }

    private static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return note;
    }

    /// <summary>A + or − button beside a list's fields.</summary>
    private static Button IconButton(Button button, string sign, string tip, Action click)
    {
        button.Content = sign;
        button.Style = (Style)Application.Current.FindResource("IconButton");
        button.ToolTip = Texts.Get(tip);
        button.Margin = new Thickness(6, 0, 0, 0);
        ToolTipService.SetShowOnDisabled(button, true);
        System.Windows.Automation.AutomationProperties.SetName(button, Texts.Get(tip));
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A row of fields under a list: the first as wide as is left, the others at its right.</summary>
    private static DockPanel Row(FrameworkElement wide, params FrameworkElement[] others)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (FrameworkElement part in others.Reverse())
        {
            DockPanel.SetDock(part, Dock.Right);
            row.Children.Add(part);
        }
        row.Children.Add(wide);
        return row;
    }

    private static void FillHow(ComboBox how, string first, Action changed)
    {
        foreach (string each in (string[])[SpecialtyValue.Multiply, SpecialtyValue.Add, SpecialtyValue.Set]) how.Items.Add(new ComboBoxItem { Content = SpecialtyPopup.HowLabel(each), Tag = each });
        how.SelectedItem = how.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == first);
        how.SelectionChanged += (_, _) => changed();
        // as wide as its longest word in the language, so it stays that wide whichever is chosen
        double widest = 0;
        foreach (string each in (string[])[SpecialtyValue.Multiply, SpecialtyValue.Add, SpecialtyValue.Set])
        {
            var word = new TextBlock { Text = SpecialtyPopup.HowLabel(each) };
            word.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, word.DesiredSize.Width);
        }
        how.Width = Math.Max(92, Math.Ceiling(widest) + 34);
    }

    private static string Chosen(ComboBox choice) => (choice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    private readonly Button addValue = new(), addUnitValue = new(), addUnitAbility = new(), addImpact = new();

    /// <summary>Weapon: the changes to the weapon's values, by the names and in the sections of the Weapon pane.</summary>
    private StackPanel WeaponPage()
    {
        foreach ((string section, IReadOnlyList<string> fields) in WeaponPane.ChangeableValues)
        {
            var heading = new ComboBoxItem { Content = section, IsEnabled = false, FontWeight = FontWeights.Bold };
            valueField.Items.Add(heading);
            foreach (string field in fields) valueField.Items.Add(new ComboBoxItem { Content = WeaponPane.ValueLabel(field), Tag = field });
        }
        valueField.SelectedItem = valueField.Items.OfType<ComboBoxItem>().First(item => item.Tag as string == WeaponField.Damage);
        valueField.ToolTip = Texts.Get("Weapons.Trait.Value.Tip");
        valueField.SelectionChanged += (_, _) => ShowValueKind();
        FillHow(valueHow, SpecialtyValue.Multiply, () =>
        {
            valueAmount.Text = Chosen(valueHow) switch { SpecialtyValue.Multiply => "1.2", SpecialtyValue.Add => "1", _ => "" };
            ShowAddable();
        });
        valueAmount.TextChanged += (_, _) => ShowAddable();
        IconButton(addValue, "+", "Weapons.Trait.Value.Add.Tip", AddValue);
        IconButton(values.Remove, "−", "Weapons.Trait.Value.Remove.Tip", values.RemoveSelected);
        values.Show();
        ShowValueKind();
        return new StackPanel { Children = { Label("Units.Specialty.Values"), values.List(172), Row(valueField, valueHow, valueAmount, valueChoice, addValue, values.Remove), Note(Texts.Get("Weapons.Trait.Values.Note")) } };
    }

    /// <summary>The name of a value a trait of WARNO's sets, as the Weapon pane has it under its section's heading; the accuracy on the move as the units' effects name it.</summary>
    private static string SetLabel(string field) => field == WeaponField.AccuracyMoving ? Texts.Get("Units.Ability.Effect.AccuracyMoving") : WeaponPane.ValueName(field);

    /// <summary>What a trait of WARNO's sets a value to: "Yes", "AP", "0.25", "100 or more".</summary>
    private static string SetText(TraitSet set) => set switch
    {
        { Written: string written } => WeaponPane.ChoiceText(set.Field, written),
        { Number: double number, IsLeast: true } => Texts.Get("Weapons.Trait.Sets.Least", ("number", WeaponNames.Number(number, 3))),
        { Number: double number } => WeaponNames.Number(number, 3),
        _ => Texts.Get("Weapons.Trait.Sets.Usual"),
    };

    /// <summary>What the units with a weapon get from a trait of WARNO's it has.</summary>
    private static IEnumerable<EffectTip.Line> UnitsGet(string trait) => trait switch
    {
        TraitWorkings.Radar => [new(Texts.Get("Units.Gives.Tag"), GameTraits.RadarOn)],
        TraitWorkings.AntiRadar => [new(Texts.Get("Weapons.Trait.Units.SeesRadars"), Texts.Get("Units.Ability.Yes"))],
        TraitWorkings.SmokeShells => [new(Texts.Get("Units.Gives.Order"), Texts.Get("Weapons.Trait.Units.SmokePos"))],
        _ => [],
    };

    /// <summary>The fields for the value chosen: how and an amount for a number, a list of what it can be for a switch or choice.</summary>
    private void ShowValueKind()
    {
        string field = Chosen(valueField);
        bool isNumber = WeaponStat.Of(field) is not null;
        valueHow.Visibility = valueAmount.Visibility = isNumber ? Visibility.Visible : Visibility.Collapsed;
        valueChoice.Visibility = isNumber ? Visibility.Collapsed : Visibility.Visible;
        if (!isNumber)
        {
            valueChoice.Items.Clear();
            foreach (string written in choicesOf(field)) valueChoice.Items.Add(new ComboBoxItem { Content = WeaponPane.ChoiceText(field, written), Tag = written });
            if (valueChoice.Items.Count > 0) valueChoice.SelectedIndex = 0;
        }
        ShowAddable();
    }

    /// <summary>The number typed, as the file has it: an angle in degrees as the file's radians, a percentage as it is.</summary>
    private double? ValueTyped()
    {
        if (Data.TypedNumber.Read(valueAmount.Text.Trim().TrimEnd('%', '°').Trim(), Texts.Catalog.Culture) is not double amount) return null;
        return Chosen(valueHow) == SpecialtyValue.Multiply ? amount : amount / (WeaponStat.Of(Chosen(valueField))?.ShownTimes ?? 1);
    }

    private void AddValue()
    {
        if (!addValue.IsEnabled) return;
        string field = Chosen(valueField), how = Chosen(valueHow);
        if (WeaponStat.Of(field) is null) values.Put(new TraitValue(field, SpecialtyValue.Set, 0, Chosen(valueChoice)), each => each.Field == field);
        else if (ValueTyped() is double amount) values.Put(new TraitValue(field, how, amount), each => each.Field == field && each.How == how);
    }

    /// <summary>Units: the changes to the values of every unit that has the weapon, and the abilities they get.</summary>
    private StackPanel UnitsPage()
    {
        foreach (EditableStat stat in EditableStat.All) unitField.Items.Add(new ComboBoxItem { Content = SpecialtyPopup.StatLabel(stat.Field), Tag = stat.Field });
        unitField.SelectedIndex = 0;
        unitField.ToolTip = Texts.Get("Weapons.Trait.UnitValue.Tip");
        unitField.SelectionChanged += (_, _) => ShowAddable();
        FillHow(unitHow, SpecialtyValue.Add, () =>
        {
            unitAmount.Text = Chosen(unitHow) switch { SpecialtyValue.Multiply => "0.9", SpecialtyValue.Add => "10", _ => "" };
            ShowAddable();
        });
        unitAmount.TextChanged += (_, _) => ShowAddable();
        IconButton(addUnitValue, "+", "Weapons.Trait.UnitValue.Add.Tip", AddUnitValue);
        IconButton(unitValues.Remove, "−", "Weapons.Trait.Value.Remove.Tip", unitValues.RemoveSelected);
        unitAbility.ToolTip = Texts.Get("Weapons.Trait.Ability.Tip");
        unitAbility.SelectionChanged += (_, _) => ShowAddable();
        IconButton(addUnitAbility, "+", "Weapons.Trait.Ability.Add.Tip", () =>
        {
            string name = Chosen(unitAbility);
            unitAbilities.Put(name, each => each == name);
        });
        IconButton(unitAbilities.Remove, "−", "Weapons.Trait.Ability.Remove.Tip", unitAbilities.RemoveSelected);
        FillAbilities();
        unitValues.Show();
        unitAbilities.Show();
        return new StackPanel
        {
            Children =
            {
                Label("Units.Specialty.Values"), unitValues.List(66), Row(unitField, unitHow, unitAmount, addUnitValue, unitValues.Remove),
                Label("Units.Specialty.Abilities", 8), unitAbilities.List(66), Row(unitAbility, addUnitAbility, unitAbilities.Remove), AbilityButtons(unitAbilities),
            },
        };
    }

    private double? UnitValueTyped()
    {
        if (Data.TypedNumber.Read(unitAmount.Text.Trim().TrimEnd('%').Trim(), Texts.Catalog.Culture) is not double amount) return null;
        return EditableStat.Of(Chosen(unitField))?.IsPercent == true && Chosen(unitHow) != SpecialtyValue.Multiply ? amount / 100 : amount;
    }

    private void AddUnitValue()
    {
        if (!addUnitValue.IsEnabled || UnitValueTyped() is not double amount) return;
        string field = Chosen(unitField), how = Chosen(unitHow);
        unitValues.Put(new SpecialtyValue(field, how, amount), each => each.Field == field && each.How == how);
    }

    /// <summary>Impact: the mod's abilities the units near each hit get, each for some seconds.</summary>
    private StackPanel ImpactPage()
    {
        impactAbility.ToolTip = Texts.Get("Weapons.Trait.Impact.Tip");
        impactAbility.SelectionChanged += (_, _) => ShowAddable();
        impactSeconds.ToolTip = Texts.Get("Weapons.Trait.Impact.Seconds.Tip");
        impactSeconds.TextChanged += (_, _) => ShowAddable();
        var unit = new TextBlock { Text = Texts.Get("Units.Ability.Delay.Unit"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
        unit.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        IconButton(addImpact, "+", "Weapons.Trait.Impact.Add.Tip", AddImpact);
        IconButton(impact.Remove, "−", "Weapons.Trait.Ability.Remove.Tip", impact.RemoveSelected);
        impact.Show();
        return new StackPanel
        {
            Children =
            {
                Label("Weapons.Trait.Impact.Label"), impact.List(66), Row(impactAbility, impactSeconds, unit, addImpact, impact.Remove), AbilityButtons(null), Note(Texts.Get("Weapons.Trait.Impact.Note")),
            },
        };
    }

    private double? SecondsTyped() => Data.TypedNumber.Read(impactSeconds.Text.Trim(), Texts.Catalog.Culture) is double and > 0 and double seconds ? seconds : null;

    private void AddImpact()
    {
        if (!addImpact.IsEnabled || SecondsTyped() is not double seconds) return;
        string name = Chosen(impactAbility);
        impact.Put(new TraitImpact(name, seconds), each => each.Ability == name);
    }

    /// <summary>"Jammed", "150 m · 10 s": how far the ability reaches from the hit, and how long.</summary>
    private (string Name, string? Amount) ImpactLine(TraitImpact each)
    {
        ModAbility? ability = host.All.FirstOrDefault(own => own.Name == each.Ability);
        return (ability?.Title ?? each.Ability, Texts.Get("Weapons.Trait.Impact.Line", ("range", Texts.Number(ability?.RangeGru ?? 0)), ("seconds", UnitNumbers.Of(each.Seconds, 1))));
    }

    /// <summary>New Ability…, Edit… and Delete…, for the mod's own abilities: under the units' list, or the hit's.</summary>
    private StackPanel AbilityButtons(Picked<string>? units)
    {
        var add = new Button { Content = Texts.Get("Units.Ability.New"), ToolTip = Texts.Get("Weapons.Trait.Ability.New.Tip") };
        add.Click += (_, _) =>
        {
            addsTo = units is not null;
            host.Open(null);
        };
        var edit = new Button { Content = Texts.Get("Units.Ability.Edit"), Margin = new Thickness(6, 0, 0, 0) };
        edit.Click += (_, _) =>
        {
            if (SelectedAbility(units) is string selected) host.Edit(selected);
        };
        var remove = new Button { Content = Texts.Get("Units.Ability.Delete"), Margin = new Thickness(6, 0, 0, 0) };
        remove.Click += (_, _) =>
        {
            if (SelectedOwn(units) is ModAbility own) host.Delete(own);
        };
        ToolTipService.SetShowOnDisabled(edit, true);
        ToolTipService.SetShowOnDisabled(remove, true);
        abilityButtons.Add((units, edit, remove));
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { add, edit, remove } };
    }

    /// <summary>Whether New Ability… was pressed for the units; else for the hit.</summary>
    private bool addsTo;

    private string? SelectedAbility(Picked<string>? units) => units is not null ? units.HasSelected ? units.Items[units.At] : null : impact.HasSelected ? AbilityChangeRules.Prefix + impact.Items[impact.At].Ability : null;

    /// <summary>The ability selected in a list when it is one of the mod's own; null otherwise.</summary>
    private ModAbility? SelectedOwn(Picked<string>? units) => SelectedAbility(units) is string name ? host.Own().FirstOrDefault(ability => ability.AbilityName == name) : null;

    /// <summary>Edit for an ability of the mod's or one of WARNO's with a number, Delete only for one the mod being edited made; each says why not.</summary>
    private void ShowAbilityButtons()
    {
        foreach ((Picked<string>? units, Button edit, Button remove) in abilityButtons)
        {
            bool own = SelectedOwn(units) is not null;
            string? selected = SelectedAbility(units);
            (bool canEdit, string editTip) = selected is null ? (false, Texts.Get("Units.Ability.SelectFirst")) : host.EditOf(selected);
            (edit.IsEnabled, edit.ToolTip) = (canEdit, editTip == "" ? null : editTip);
            remove.IsEnabled = own;
            remove.ToolTip = own ? Texts.Get("Weapons.Trait.Ability.Delete.Tip") : selected is null ? Texts.Get("Units.Ability.SelectFirst") : host.WhyNotDelete(selected);
        }
    }

    /// <summary>The abilities offered: for the units the game's and, under a heading, the mod's own; for a hit those of the mod's own that do something to other units.</summary>
    private void FillAbilities()
    {
        void Choose(ComboBox choice, string was)
        {
            List<ComboBoxItem> items = [.. choice.Items.OfType<ComboBoxItem>().Where(item => item.IsEnabled)];
            choice.SelectedItem = items.FirstOrDefault(item => item.Tag as string == was) ?? items.FirstOrDefault();
        }
        string unitWas = Chosen(unitAbility), hitWas = Chosen(impactAbility);
        unitAbility.Items.Clear();
        foreach (SpecialtyAbilities.GameAbility ability in SpecialtyAbilities.All) unitAbility.Items.Add(new ComboBoxItem { Content = SpecialtyPopup.GameAbilityLabel(ability.Name), Tag = ability.Name });
        List<ModAbility> own = [.. host.All];
        if (own.Count > 0) unitAbility.Items.Add(new ComboBoxItem { Content = host.ModName, IsEnabled = false, FontWeight = FontWeights.Bold });
        foreach (ModAbility ability in own) unitAbility.Items.Add(new ComboBoxItem { Content = ability.Title, Tag = ability.AbilityName });
        Choose(unitAbility, unitWas);

        impactAbility.Items.Clear();
        foreach (ModAbility ability in own.Where(TraitZone.CanBeLeft)) impactAbility.Items.Add(new ComboBoxItem { Content = ability.Title, Tag = ability.Name });
        impactAbility.IsEnabled = impactAbility.Items.Count > 0;
        if (impactAbility.Items.Count == 0) impactAbility.Items.Add(new ComboBoxItem { Content = Texts.Get("Weapons.Trait.Impact.None"), Tag = "" });
        Choose(impactAbility, hitWas);
    }

    /// <summary>
    /// Back from New, Edit or Delete Ability: the mod's abilities again, one deleted taken off the trait, and a new one given
    /// to it where New Ability… was pressed.
    /// </summary>
    /// <param name="added">The ability just made, to give; null for none.</param>
    public void AbilitiesChanged(string? added)
    {
        HashSet<string> known = [.. SpecialtyAbilities.All.Select(ability => ability.Name), .. host.All.Select(ability => ability.AbilityName)];
        FillAbilities();
        unitAbilities.RemoveAll(name => !known.Contains(name));
        impact.RemoveAll(each => !known.Contains(AbilityChangeRules.Prefix + each.Ability));
        if (added is not null && host.All.FirstOrDefault(ability => ability.AbilityName == added) is ModAbility made)
        {
            if (addsTo) unitAbilities.Put(made.AbilityName, each => each == made.AbilityName);
            else if (TraitZone.CanBeLeft(made))
            {
                impactAbility.SelectedItem = impactAbility.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag as string == made.Name);
                impact.Put(new TraitImpact(made.Name, SecondsTyped() ?? 10), each => each.Ability == made.Name);
            }
        }
        ShowCounts();
    }

    /// <summary>Each + is off without an amount, for one that changes nothing (+0, ×1), and for an ability given already; its tooltip says why.</summary>
    private void ShowAddable()
    {
        static string? WhyNot(double? amount, string how) => amount is not double number ? Texts.Get("Units.Ability.Amount.Number")
            : how == SpecialtyValue.Multiply && (number == 1 || number < 0) || how == SpecialtyValue.Add && number == 0 ? Texts.Get("Units.Ability.Amount.NoChange") : null;
        static void Show(Button add, string? why, string tip)
        {
            add.IsEnabled = why is null;
            add.ToolTip = why ?? Texts.Get(tip);
        }
        Show(addValue, WeaponStat.Of(Chosen(valueField)) is null ? (valueChoice.SelectedItem is null ? "" : null) : WhyNot(ValueTyped(), Chosen(valueHow)), "Weapons.Trait.Value.Add.Tip");
        Show(addUnitValue, WhyNot(UnitValueTyped(), Chosen(unitHow)), "Weapons.Trait.UnitValue.Add.Tip");
        addUnitAbility.IsEnabled = Chosen(unitAbility) is { Length: > 0 } ability && !unitAbilities.Items.Contains(ability);
        Show(addImpact, Chosen(impactAbility) == "" ? Texts.Get("Weapons.Trait.Impact.None") : SecondsTyped() is null ? Texts.Get("Units.Ability.Amount.Number") : null, "Weapons.Trait.Impact.Add.Tip");
    }

    // ---- how the effects are said ----

    /// <summary>A change to a weapon's value as the list shows it: "×1.2", "+10%", "= 5", "= Yes".</summary>
    private static string AmountText(TraitValue value)
    {
        if (value.Choice is string written) return "= " + WeaponPane.ChoiceText(value.Field, written);
        WeaponStat? stat = WeaponStat.Of(value.Field);
        string Number(double number) => number.ToString("0.###", Texts.Catalog.Culture);
        double shown = value.Amount * (stat?.ShownTimes ?? 1);
        string unit = stat switch { { Highest: 100 } => "%", { ShownTimes: not 1 } => "°", _ => "" };
        return value.How switch
        {
            SpecialtyValue.Add => (shown < 0 ? "−" : "+") + Number(Math.Abs(shown)) + unit,
            SpecialtyValue.Multiply => "×" + Number(value.Amount),
            _ => "= " + (shown < 0 ? "−" : "") + Number(Math.Abs(shown)) + unit,
        };
    }

    private static string AbilityLabel(string name, IEnumerable<ModAbility> own) => own.FirstOrDefault(ability => ability.AbilityName == name)?.Title ?? SpecialtyPopup.GameAbilityLabel(name);

    /// <summary>What a trait does, a line for each effect: "Damage ×1.2", "Cost +10", "Shock", "Jammed near the hit (10 s)".</summary>
    public static IEnumerable<string> LinesOf(ModWeaponTrait trait, IReadOnlyList<ModAbility> abilities) =>
    [
        .. trait.Values.Select(value => WeaponPane.ValueLabel(value.Field) + " " + AmountText(value)), .. trait.UnitValues.Select(value => SpecialtyPopup.StatLabel(value.Field) + " " + SpecialtyPopup.AmountText(value)),
        .. trait.UnitAbilities.Select(name => AbilityLabel(name, abilities)),
        .. trait.Impact.Select(impact => Texts.Get("Weapons.Traits.NearHit", ("ability", abilities.FirstOrDefault(ability => ability.Name == impact.Ability)?.Title ?? impact.Ability), ("seconds", UnitNumbers.Of(impact.Seconds, 1)))),
    ];

    // ---- closing ----

    /// <summary>Delete… at the left (Edit Trait), then what is missing, then Create or Done and Cancel at the right.</summary>
    private DockPanel Foot()
    {
        create.Content = Texts.Get(Editing is null ? "Units.Nation.Create" : "Units.Nation.Done");
        create.SetResourceReference(FrameworkElement.StyleProperty, "GoButton");
        create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => Keep();
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => _ = Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(create, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { cancel, create } };
        if (Editing is not null && delete is not null)
        {
            var remove = new Button { Content = Texts.Get("Units.Specialty.Delete"), Margin = new Thickness(0, 0, 8, 0) };
            remove.SetResourceReference(Control.ForegroundProperty, "warn");
            remove.Click += (_, _) => delete(Editing);
            DockPanel.SetDock(remove, Dock.Left);
            foot.Children.Add(remove);
        }
        foot.Children.Add(problem);
        return foot;
    }

    /// <summary>What keeps the trait from being made, said at the left of Create; "" when nothing does.</summary>
    private string Problem()
    {
        string code = codeBox.Text.Trim();
        bool isGame = Editing?.EditsGame == true;
        if (nameBox.Text.Trim() == "") return Texts.Get("Units.Specialty.Problem.Name");
        if (!isGame && !ModWeaponTrait.IsName(code)) return Texts.Get("Units.Specialty.Problem.Code");
        if (takenNames.Contains(code)) return Texts.Get("Units.Specialty.Problem.Taken", ("code", code));
        // two of the game's own have no icon
        if (!isGame && ownPicture is null && gameTexture is null) return Texts.Get("Units.Specialty.Problem.Icon");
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

    /// <summary>Esc goes back; Enter adds the change whose amount is typed, starts a line in the description, and keeps the trait elsewhere.</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (OpenList.Takes(e)) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _ = Cancel();
            return;
        }
        if (e.Key != Key.Enter || e.OriginalSource is ComboBox || e.OriginalSource == descriptionBox) return;
        e.Handled = true;
        if (e.OriginalSource == valueAmount) AddValue();
        else if (e.OriginalSource == unitAmount) AddUnitValue();
        else if (e.OriginalSource == impactSeconds) AddImpact();
        else Keep();
    }

    private static string Text(ModWeaponTrait trait) => trait.ToJson().ToJsonString();

    /// <summary>The numbers changed in WARNO's abilities when it opened.</summary>
    private readonly IReadOnlyList<EffectEdit> editsAsOpened;

    /// <summary>Whether something was changed since it opened.</summary>
    public bool IsChanged => IsTraitChanged || host.Game?.AreThe(editsAsOpened) == false;

    /// <summary>Whether something of the trait itself was, rather than a number of one of WARNO's abilities.</summary>
    private bool IsTraitChanged => chosenPicture is not null || Text(Current()) != asOpened;

    /// <summary>Takes back the numbers of WARNO's abilities changed since it opened, as it closes without its changes.</summary>
    public void Discard() => host.Game?.Reset(editsAsOpened);

    /// <summary>Cancel or Esc: closes it without its changes, asking first when there are any, as the rule popup does.</summary>
    public async Task Cancel()
    {
        if (await MayDiscard()) back();
    }

    /// <summary>Whether its changes, if any, may be thrown away: asked when there are some.</summary>
    public async Task<bool> MayDiscard() => !IsChanged || await MainView.Of(Box).Floating.MayDiscard();

    /// <summary>Create or Done: the trait, with the picture chosen for its icon. False when something is missing.</summary>
    public bool Keep()
    {
        if (Problem() != "")
        {
            nameBox.Focus();
            return false;
        }
        // nothing of it changed: the list as it was
        if (Editing is not null && !IsTraitChanged)
        {
            done();
            return true;
        }
        if (keep(Current(), chosenPicture) is not string why) return true;
        problem.Text = why;
        problem.ToolTip = why;
        problem.Visibility = Visibility.Visible;
        return false;
    }

    /// <summary>The trait as the pop-up has it now.</summary>
    private ModWeaponTrait Current()
    {
        var trait = new ModWeaponTrait
        {
            Name = codeBox.Text.Trim(), Title = nameBox.Text.Trim(), Description = descriptionBox.Text.ReplaceLineEndings("\n").Trim(),
            GameTexture = ownPicture is null ? gameTexture : null, PictureFile = ownPicture is not null && chosenPicture is null ? Editing?.PictureFile : null,
            InFilter = inFilter.IsChecked == true, ListInTooltip = listInTooltip.IsChecked == true,
            Values = [.. values.Items], UnitValues = [.. unitValues.Items], UnitAbilities = [.. unitAbilities.Items], Impact = [.. impact.Items],
            EditsGame = Editing?.EditsGame == true, HasNoTitleLine = Editing?.HasNoTitleLine == true, HasNoDescriptionLine = Editing?.HasNoDescriptionLine == true,
        };
        if (!trait.EditsGame) return trait;
        trait.KeepsTexts = game is null ? Editing!.KeepsTexts && trait.Title == Editing.Title && trait.Description == Editing.Description : trait.Title == game.Name.Trim() && trait.Description == game.Description.Trim();
        trait.IsAsGame = game is not null && trait.KeepsTexts && trait.PictureFile is null && chosenPicture is null && trait.GameTexture == game.Texture && trait.InFilter == game.InFilter && !trait.HasEffect;
        return trait;
    }
}
