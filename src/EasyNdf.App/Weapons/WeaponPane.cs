using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// The Weapon pane beside or below the weapons, the Unit pane's twin, laid out as the mock's: the selected weapon's
/// picture (✎ gives it another weapon's), name and what it is, buttons to show it in the File Editor, make a rule for
/// it, compare it or copy it, the box saying how many units share it, then its sections, folding as the Unit pane's
/// do: every value of its ammunition (WeaponPane.Values.cs), Used By and Files. Where the tab lets it, a click on a
/// value changes it (<see cref="ClickToChange"/>), for every unit carrying the weapon, which the pane says first;
/// ticking units under Used By gives them a copy of their own instead.
/// </summary>
public static partial class WeaponPane
{
    /// <summary>What the folding of the pane's sections is kept under.</summary>
    private const string FoldsKey = "weaponPane";

    /// <summary>The widest the weapon's picture is drawn.</summary>
    private const double PictureWidth = 300;

    /// <summary>The pane's content for a weapon; for none, a line saying to click one.</summary>
    /// <param name="weapon">The weapon, as the open mod makes it.</param>
    /// <param name="units">The units, by descriptor, to name those carrying it.</param>
    /// <param name="actions">What the tab does with a weapon.</param>
    /// <param name="compare">Puts the weapon on the sub-tab's Compare.</param>
    public static FrameworkElement Build(Weapon? weapon, IReadOnlyDictionary<string, Unit> units, IWeaponActions actions, Action<Weapon> compare)
    {
        if (weapon is null) return UnitPane.Muted(Texts.Get("Weapons.Pane.ClickAWeapon"), new Thickness(10));
        var pane = new StackPanel();
        (FoldSection usedBy, TextBox? copyName) = UsedBy(weapon, units, actions);
        // Copy...: Used By opened, with the copy's name ready to type
        void OpenCopy()
        {
            usedBy.Open();
            if (copyName is null) return;
            copyName.Focus();
            copyName.SelectAll();
        }
        pane.Children.Add(Head(weapon, actions, compare, OpenCopy));
        // two side by side from 560 pixels (PaneLayout)
        var sections = new SectionColumns();
        foreach (ValueSection section in ValueSections) sections.Children.Add(ValuesSection(section, weapon, actions));
        sections.Children.Add(usedBy);
        sections.Children.Add(Files(weapon, actions));
        pane.Children.Add(sections);
        return pane;
    }

    /// <summary>
    /// The head, as the mock's: the picture (with its ✎ where it can be changed), the name, what the weapon is ("Gun ·
    /// Kinetic [its traits' pictures] · its descriptor"), its ⋯, and, when it can be changed and more than one
    /// unit carries it, a box in the caution colour saying a change reaches all of them; 10 pixels in.
    /// </summary>
    private static PictureBeside Head(Weapon weapon, IWeaponActions actions, Action<Weapon> compare, Action openCopy)
    {
        var name = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        WeaponMarks.Show(name, weapon, WeaponField.Name, weapon.Name, each => each.Name);
        var nameCell = new Bevel { Child = name };
        // a copy of the mod's own is renamed here; the game's weapons keep the name made from their descriptor
        if (actions.IsCopy(weapon))
            ClickToChange.WithBox(nameCell, weapon.Name, typed => typed.Trim() != "", typed => actions.ChangeWeapon(weapon, WeaponField.Name, typed), Texts.Get("Weapons.Pane.Name.Tip"));
        DockPanel title = MoreBeside.Title(new StackPanel { Children = { nameCell, What(weapon, actions) } }, Texts.Get("Weapons.Compare.More.Tip"), () => Choices(weapon, actions, compare, openCopy));
        title.Margin = new Thickness(0, 8, 0, 0);
        // from 560 pixels wide, the picture beside the rest
        var head = new PictureBeside
        {
            Margin = new Thickness(10, 10, 10, 10), SideWidth = PictureWidth,
            Children = { PictureWithPencil(weapon, actions), title },
        };
        if (actions.CanChangeWeapon(weapon) && weapon.Users.Count > 1) head.Children.Add(SharedBox(weapon, openCopy, canCopy: actions.WhyWeaponsCannotBeAdded is null));
        return head;
    }

    /// <summary>
    /// The picture, at most 300 wide; for a weapon whose values can be changed, with a small ✎ on its bottom right
    /// corner, as a unit's picture has, whose menu gives it another weapon's picture or its own again.
    /// </summary>
    private static FrameworkElement PictureWithPencil(Weapon weapon, IWeaponActions actions)
    {
        var picture = new WeaponPicture { Source = weapon.PictureSource };
        var holder = new Grid { MaxWidth = PictureWidth, HorizontalAlignment = HorizontalAlignment.Left, Children = { picture } };
        // a weapon with no picture of its own has no texture for a rule to change
        if (!actions.CanChangeWeapon(weapon) || weapon.PictureTexture is null) return holder;
        var pencil = new Button
        {
            Content = "✎", Style = (Style)Application.Current.FindResource("HeadingButton"), Padding = new Thickness(0), Width = 18, MinWidth = 18, MinHeight = 18, Height = 18,
            FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 4),
            ToolTip = Texts.Get("Weapons.Picture.Tip"),
        };
        pencil.Click += (_, _) => WeaponPicturePicker.OpenMenu(pencil, actions.WeaponPictures, actions.HasOtherPicture(weapon), texture => actions.ChangePicture(weapon, texture));
        holder.Children.Add(pencil);
        // another weapon's picture: the asterisk at the picture's top right, and the tooltip naming the mod and the game's picture
        if (WeaponMarks.Changes.Of(weapon) is WeaponChange change && change.Changed(WeaponField.Picture))
        {
            holder.ToolTip = WeaponMarks.TipFor(change, WeaponField.Picture, each => each.PictureTexture ?? UnitNumbers.None);
            if (ModMarks.AreShown)
                holder.Children.Add(new TextBlock { Inlines = { ModMarks.Star() }, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 6, 0) });
        }
        return holder;
    }

    /// <summary>
    /// What the weapon is, dim, in three lines: its kind and its traits by name ("Gun · MOTION, Kinetic"), the traits' pictures,
    /// and its descriptor in the code font. Where the traits can change, a click on the pictures opens Weapon Traits.
    /// </summary>
    private static StackPanel What(Weapon weapon, IWeaponActions actions)
    {
        var lines = new StackPanel();
        TextElement.SetFontSize(lines, 12);
        lines.SetResourceReference(TextElement.ForegroundProperty, "muted");
        var kind = new TextBlock { TextWrapping = TextWrapping.Wrap };
        string names = weapon.Traits.Count == 0 ? "" : " · " + TraitIcon.NamesOf(weapon);
        WeaponMarks.Show(kind, weapon, WeaponField.Traits, WeaponNames.Kind(weapon) + names, each => each.Traits.Count == 0 ? UnitNumbers.None : TraitIcon.NamesOf(each));
        lines.Children.Add(kind);
        if (IconsLine(weapon, actions) is FrameworkElement icons) lines.Children.Add(icons);
        var descriptor = new TextBlock { Text = weapon.Descriptor, TextWrapping = TextWrapping.Wrap };
        descriptor.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
        lines.Children.Add(descriptor);
        return lines;
    }

    /// <summary>The traits' pictures, which open Weapon Traits where the traits can change ("No traits…" for a weapon with none); null for nothing to show.</summary>
    private static FrameworkElement? IconsLine(Weapon weapon, IWeaponActions actions)
    {
        StackPanel icons = TraitIcon.RowFor(weapon, 17);
        bool canChange = TraitIcon.Known.Count > 0 && actions.CanChangeWeapon(weapon) && actions.WhyValueCannotChange(weapon, WeaponField.Traits) is null;
        if (!canChange) return icons.Children.Count == 0 ? null : icons;
        if (icons.Children.Count == 0) icons.Children.Add(new TextBlock { Text = Texts.Get("Weapons.Traits.None"), VerticalAlignment = VerticalAlignment.Center });
        // one tooltip for them all: what a click does; the names stand above
        foreach (FrameworkElement icon in icons.Children) icon.ToolTip = null;
        var line = new Border { Child = icons, Padding = new Thickness(2), Margin = new Thickness(-2, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = Texts.Get("Weapons.Traits.Open.Tip") };
        line.MouseEnter += (_, _) => line.SetResourceReference(Border.BackgroundProperty, "sel");
        line.MouseLeave += (_, _) => line.Background = Brushes.Transparent;
        void Open() => actions.OpenTraits([weapon], null, line);
        line.MouseLeftButtonUp += (_, _) => Open();
        KeyPick.Make(line, Open, "traits:" + weapon.Descriptor);
        System.Windows.Automation.AutomationProperties.SetName(line, Texts.Get("Weapons.Traits.Title"));
        return line;
    }

    /// <summary>
    /// The box saying the weapon is shared: "⚠ 3 units carry it: a change here changes all of them. Copy... makes one
    /// of your own for chosen units.", with a border and a faint background in the caution colour; "Copy..." opens
    /// Used By with its copy's name. Where weapons cannot be copied (<paramref name="canCopy"/>), the first sentence only.
    /// </summary>
    private static Border SharedBox(Weapon weapon, Action openCopy, bool canCopy)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        string sentence = canCopy
            ? Texts.Get("Weapons.Pane.Shared", ("units", "\u0001"), ("copy", "\u0002"))
            : Texts.Get("Weapons.Pane.Shared.NoCopy", ("units", "\u0001"));
        // the sentence with its two places: the units in bold, and Copy... as a link
        string[] pieces = sentence.Split('\u0001', '\u0002');
        int at = 0;
        for (int index = 0; index < pieces.Length; index++)
        {
            text.Inlines.Add(new Run(pieces[index]));
            if (index == pieces.Length - 1) break;
            at += pieces[index].Length;
            char marker = sentence[at];
            at++;
            if (marker == '\u0001') text.Inlines.Add(new Bold(new Run(Texts.Count("Weapons.UnitCount", weapon.Users.Count))));
            else text.Inlines.Add(CopyLink(openCopy));
        }
        var sign = new TextBlock { Text = "⚠", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 8, 0) };
        sign.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        DockPanel.SetDock(sign, Dock.Left);
        var box = new Border { Child = new DockPanel { Children = { sign, text } }, BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 8, 0, 0) };
        box.SetResourceReference(Border.BorderBrushProperty, "caution");
        box.Background = FaintCaution(box);
        return box;
    }

    /// <summary>"Copy...", underlined, as a link: it opens Used By with its copy's name.</summary>
    private static Hyperlink CopyLink(Action openCopy)
    {
        var link = new Hyperlink(new Run(Texts.Get("Weapons.Pane.Copy"))) { ToolTip = Texts.Get("Weapons.Pane.Copy.Tip") };
        link.SetResourceReference(TextElement.ForegroundProperty, "ink");
        link.Click += (_, _) => openCopy();
        return link;
    }

    /// <summary>The caution colour, faint, as the shared box's background; it follows the theme.</summary>
    private static Brush FaintCaution(FrameworkElement owner)
    {
        var brush = new SolidColorBrush { Opacity = 0.12 };
        void Recolour() => brush.Color = (owner.TryFindResource("caution") as SolidColorBrush)?.Color ?? Colors.Goldenrod;
        owner.Loaded += (_, _) => Recolour();
        Recolour();
        return brush;
    }

    /// <summary>The ⋯ menu: Show in File Editor (dim while its file is not on the Files tab), Show Units (dim when no unit carries it), New Rule…, Compare and, where the weapon can be changed, Copy….</summary>
    private static IEnumerable<MenuChoice?> Choices(Weapon weapon, IWeaponActions actions, Action<Weapon> compare, Action openCopy)
    {
        bool canShow = actions.CanShowInEditor(weapon), isCarried = weapon.Users.Count > 0;
        // dim, with the reason, for a game the Armory does not add weapons to yet
        string? noCopies = actions.WhyWeaponsCannotBeAdded;
        return
        [
            new MenuChoice(Texts.Get("Units.Pane.ShowInEditor"), () => actions.ShowInEditor(weapon), canShow,
                Tip: canShow ? Texts.Get("Weapons.Pane.ShowInEditor.Tip") : Texts.Get("Units.Menu.NotLoaded.Tip", ("file", weapon.File))),
            new MenuChoice(Texts.Get("Weapons.Pane.ShowUnits"), () => actions.ShowUnitsUsing(weapon), isCarried, Tip: Texts.Get(isCarried ? "Weapons.Pane.ShowUnits.Tip" : "Weapons.Pane.CarriedByNone")),
            new MenuChoice(Texts.Get("Units.Pane.NewRule"), () => actions.NewRuleFor(weapon), Tip: Texts.Get("Weapons.Pane.NewRule.Tip")),
            new MenuChoice(Texts.Get("Units.Compare"), () => compare(weapon), Tip: Texts.Get("Weapons.Pane.Compare.Tip")),
            actions.CanChangeWeapon(weapon) ? new MenuChoice(Texts.Get("Weapons.Pane.Copy"), openCopy, noCopies is null, Tip: noCopies ?? Texts.Get("Weapons.Pane.Copy.Tip")) : null,
        ];
    }

    /// <summary>A folding section of the pane.</summary>
    private static FoldSection Section(string key, string titleKey, UIElement contents, string summary = "", bool foldedAtFirst = false) =>
        new(key, Texts.Get(titleKey), summary, contents, FoldsKey, foldedAtFirst);

    /// <summary>
    /// Used By: the units that carry the weapon, as links that show each on the Units sub-tab; folded, how many. Where
    /// the tab lets it, a tick before each loadout (the units sharing one go together), and what to do with the units
    /// ticked: give them a copy of their own, give them one of the mod's copies already made, or for a copy, give them
    /// the weapon it was copied from again. With the section, the box of the copy's name, which Copy... goes to.
    /// </summary>
    private static (FoldSection Section, TextBox? CopyName) UsedBy(Weapon weapon, IReadOnlyDictionary<string, Unit> units, IWeaponActions actions)
    {
        var contents = new StackPanel();
        TextBox? copyName = null;
        // the ticks give units copies, which a game the Armory does not add weapons to cannot have
        if (!actions.CanChangeWeapon(weapon) || weapon.Users.Count == 0 || actions.WhyWeaponsCannotBeAdded is not null)
        {
            contents.Children.Add(UserLinks(weapon.Users, units, actions));
        }
        else
        {
            var ticked = new List<string>();
            (StackPanel controls, Action sayHowMany, copyName) = CopyControls(weapon, ticked, actions);
            var ticks = new StackPanel();
            foreach ((string loadout, List<Unit> sharing) in Loadouts(weapon, units))
                ticks.Children.Add(LoadoutTick(loadout, sharing, ticked, sayHowMany, actions));
            contents.Children.Add(UnitPane.Muted(Texts.Get(actions.IsCopy(weapon) ? "Weapons.Pane.TickForCopy" : "Weapons.Pane.Tick"), new Thickness(0, 0, 0, 6)));
            contents.Children.Add(UnitPane.Boxed(ticks));
            contents.Children.Add(controls);
            List<string> withoutLoadout = [.. weapon.Users.Where(user => units.TryGetValue(user, out Unit? unit) && unit.WeaponSet is null)];
            if (withoutLoadout.Count > 0) contents.Children.Add(UserLinks(withoutLoadout, units, actions));
        }
        return (Section("users", "Weapons.Pane.CarriedBy", contents, Texts.Count("Weapons.UnitCount", weapon.Users.Count)), copyName);
    }

    /// <summary>The units carrying the weapon as links that show each on the Units sub-tab.</summary>
    private static FrameworkElement UserLinks(IEnumerable<string> users, IReadOnlyDictionary<string, Unit> units, IWeaponActions actions)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string descriptor in users)
            names.TryAdd(units.TryGetValue(descriptor, out Unit? unit) ? unit.Name : descriptor, descriptor);
        FrameworkElement tags = UnitPane.Tags(names.Keys, Texts.Get("Weapons.Pane.CarriedByNone"), clicked: name => actions.ShowUnit(names[name]));
        foreach (Bevel tag in (tags as Panel)?.Children.OfType<Bevel>() ?? [])
            if (tag.Child is TextBlock text) text.ToolTip = Texts.Get("Weapons.Pane.Unit.Tip", ("unit", text.Text));
        return tags;
    }

    /// <summary>The loadouts of the units carrying the weapon, each with the units that share it, in the order the units are listed.</summary>
    private static List<(string Loadout, List<Unit> Sharing)> Loadouts(Weapon weapon, IReadOnlyDictionary<string, Unit> units)
    {
        var loadouts = new List<(string, List<Unit>)>();
        foreach (string user in weapon.Users)
        {
            if (!units.TryGetValue(user, out Unit? unit) || unit.WeaponSet is not string loadout) continue;
            int at = loadouts.FindIndex(each => each.Item1 == loadout);
            if (at < 0) loadouts.Add((loadout, [unit]));
            else loadouts[at].Item2.Add(unit);
        }
        return loadouts;
    }

    /// <summary>
    /// A loadout's row: its tick, and the units sharing it, each a link to the Units sub-tab. Units sharing a loadout
    /// (a unit the mod adds shares its model's) can only carry the same weapons, so they are ticked together.
    /// </summary>
    /// <param name="loadout">The loadout, by descriptor.</param>
    /// <param name="sharing">The units with it.</param>
    /// <param name="ticked">The loadouts ticked, which the tick adds itself to or takes itself out of.</param>
    /// <param name="tickedChanged">Tells the buttons below how many are ticked now.</param>
    /// <param name="actions">What the tab does with a weapon.</param>
    private static Bevel LoadoutTick(string loadout, List<Unit> sharing, List<string> ticked, Action tickedChanged, IWeaponActions actions)
    {
        var tick = new CheckBox { Style = (Style)Application.Current.FindResource("Tick"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        tick.ToolTip = sharing.Count > 1 ? Texts.Get("Weapons.Pane.Tick.Shared.Tip", ("units", string.Join(", ", sharing.Select(unit => unit.Name)))) : Texts.Get("Weapons.Pane.Tick.Tip");
        tick.Click += (_, _) =>
        {
            ticked.Remove(loadout);
            if (tick.IsChecked == true) ticked.Add(loadout);
            tickedChanged();
        };
        var names = new WrapPanel();
        foreach (Unit unit in sharing)
        {
            var link = new TextBlock { Text = unit.Name, Margin = new Thickness(0, 0, 10, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = Texts.Get("Weapons.Pane.Unit.Tip", ("unit", unit.Name)) };
            link.MouseEnter += (_, _) => link.SetResourceReference(TextBlock.ForegroundProperty, "accent");
            link.MouseLeave += (_, _) => link.ClearValue(TextBlock.ForegroundProperty);
            link.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                actions.ShowUnit(unit.Descriptor);
            };
            // Tab reaches the link, Enter or Space follows it as a click does
            Units.KeyPick.Make(link, () => actions.ShowUnit(unit.Descriptor));
            System.Windows.Automation.AutomationProperties.SetName(link, unit.Name);
            names.Children.Add(link);
        }
        // how many units the row stands for, at its right, as the nations' rows have
        var count = new TextBlock { Text = Texts.Number(sharing.Count), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var row = new Bevel { Child = new DockPanel { Children = { tick, count, names } }, Padding = new Thickness(7, 2, 7, 2), Edges = new Thickness(0, 0, 0, 1) };
        DockPanel.SetDock(tick, Dock.Left);
        DockPanel.SetDock(count, Dock.Right);
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        return row;
    }

    /// <summary>
    /// Under the ticks: the new copy's name and "Copy for N units"; "Give to X" for each copy the mod has already made
    /// of the weapon; for a copy, "Give back X", the weapon it was copied from. Each is dim until a unit is ticked,
    /// but the copy, which can be made for none (to give units later). A note says what a copy is. Given back with
    /// what makes the buttons say how many units are ticked, which the ticks call.
    /// </summary>
    private static (StackPanel Controls, Action SayHowMany, TextBox NameBox) CopyControls(Weapon weapon, List<string> ticked, IWeaponActions actions)
    {
        var nameBox = new TextBox { Text = Texts.Get("Weapons.Copy.DefaultName", ("weapon", weapon.Name)), ToolTip = Texts.Get("Weapons.Copy.Name.Tip"), MinWidth = 160 };
        var copy = new Button { Style = (Style)Application.Current.FindResource("GoButton"), ToolTip = Texts.Get("Weapons.Copy.Tip") };
        copy.Click += (_, _) =>
        {
            if (nameBox.Text.Trim() != "") actions.CopyWeapon(weapon, nameBox.Text.Trim(), [.. ticked]);
        };
        var buttons = new WrapRow { Margin = new Thickness(0, 6, 0, 0) };
        var others = new List<(Button Button, string Key, string Name)>();
        foreach (Weapon made in actions.CopiesOf(weapon))
        {
            var give = new Button { ToolTip = Texts.Get("Weapons.GiveTo.Tip", ("weapon", made.Name)) };
            give.Click += (_, _) => actions.GiveCopy(made, weapon, [.. ticked]);
            others.Add((give, "Weapons.GiveTo", made.Name));
        }
        if (actions.OriginalOf(weapon) is Weapon original)
        {
            var giveBack = new Button { ToolTip = Texts.Get("Weapons.GiveBack.Tip", ("weapon", original.Name)) };
            giveBack.Click += (_, _) => actions.GiveCopy(original, weapon, [.. ticked]);
            others.Add((giveBack, "Weapons.GiveBack", original.Name));
        }
        void SayHowMany()
        {
            copy.Content = ticked.Count == 0 ? Texts.Get("Weapons.Copy.ForNone") : Texts.Count("Weapons.Copy.For", ticked.Count);
            foreach ((Button button, string key, string name) in others)
            {
                button.Content = Texts.Count(key, ticked.Count, ("weapon", name));
                button.IsEnabled = ticked.Count > 0;
            }
        }
        SayHowMany();
        buttons.Children.Add(copy);
        foreach ((Button button, _, _) in others) buttons.Children.Add(button);
        var nameRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        TextBlock label = UnitPane.Muted(Texts.Get("Weapons.Copy.Named"), new Thickness(0, 0, 6, 0));
        label.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(label, Dock.Left);
        nameRow.Children.Add(label);
        nameRow.Children.Add(nameBox);
        return (new StackPanel { Children = { nameRow, buttons, UnitPane.Muted(Texts.Get("Weapons.Copy.Note"), new Thickness(0, 6, 0, 0)) } }, SayHowMany, nameBox);
    }

    /// <summary>
    /// Where the weapon is in the game's files: its descriptor, its file, its GUID, and the keys of its texts in the
    /// game's dictionaries (its name, category, caliber and description). Folded at first.
    /// </summary>
    private static FoldSection Files(Weapon weapon, IWeaponActions actions)
    {
        // the descriptor and file show the weapon in the File Editor; the other names are copied
        var values = new List<FileValue>
        {
            new(Texts.Get("Units.Pane.Descriptor"), weapon.Descriptor, () => actions.ShowInEditor(weapon), actions.CanShowInEditor(weapon), weapon.File),
            new(Texts.Get("Units.Pane.File"), weapon.File, () => actions.ShowInEditor(weapon), actions.CanShowInEditor(weapon), weapon.File),
        };
        void Add(string nameKey, string? value)
        {
            if (value is not null) values.Add(new(Texts.Get(nameKey), value));
        }
        Add("Weapons.Pane.Guid", weapon.FileValue("DescriptorId"));
        Add("Weapons.Pane.NameText", Unquoted(weapon.FileValue("Name")));
        Add("Weapons.Pane.CategoryText", Unquoted(weapon.FileValue("TypeCategoryName")));
        Add("Weapons.Pane.CaliberText", Unquoted(weapon.FileValue("Caliber")));
        Add("Weapons.Pane.DescriptionText", Unquoted(weapon.FileValue("WeaponDescriptionToken")));
        return Section("files", "Units.Pane.Files", FileValueRows.Build(values), foldedAtFirst: true);
    }

    /// <summary>A text as its file writes it, without its quotes; null for none.</summary>
    private static string? Unquoted(string? written) => written?.Trim('\'', '"');
}
