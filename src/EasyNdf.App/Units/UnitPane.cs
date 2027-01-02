using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The Unit pane beside or below the list: the selected unit's picture, name and what it is, a ⋯ menu to show it in
/// the File Editor, make a rule for it, compare or duplicate it, then its sections, each folding as the Division
/// pane's do: Unit (name, nation, role), Stats, Armor, Weapons, Specialties, Divisions and Files. On the Armory tab a
/// value reads as text, and a click on it changes it (<see cref="ClickToChange"/>); the change is saved in the open mod.
/// </summary>
public static class UnitPane
{
    /// <summary>The widest the unit's picture is drawn: about the pane's width beside the list.</summary>
    private const double PictureWidth = 330;

    /// <summary>What the folding of the pane's sections is kept under, apart from the Division pane's.</summary>
    private const string FoldsKey = "unitPane";

    /// <summary>The pane's content for a unit; for none, a line saying to click one.</summary>
    public static FrameworkElement Build(Unit? unit, IUnitActions actions)
    {
        if (unit is null) return Muted(Texts.Get("Units.Pane.ClickAUnit"), new Thickness(10));
        return new WideOrStacked(() => Stacked(unit, actions), () => Wide(unit, actions));
    }

    /// <summary>
    /// The pane beside the list, or below it when it is narrow: the picture as wide as the pane (up to
    /// <see cref="PictureWidth"/>), the name with its ⋯, then every section one under the other, the whole pane wide.
    /// From 560 pixels (<see cref="PaneLayout"/>) the picture sits beside the name, and the sections two
    /// side by side, the weapons across the whole width.
    /// </summary>
    private static StackPanel Stacked(Unit unit, IUnitActions actions)
    {
        var pane = new StackPanel();
        pane.Children.Add(Head(unit, actions, PictureWidth));
        var sections = new SectionColumns();
        sections.Children.Add(IdentitySection(unit, actions));
        sections.Children.Add(StatsSection(unit, actions));
        sections.Children.Add(ArmorSection(unit, actions));
        FoldSection weapons = WeaponsSection(unit, actions, narrow: true);
        SectionColumns.SetFullWidth(weapons, true);
        sections.Children.Add(weapons);
        AddSpecialtiesAndDivisions(sections, unit, actions);
        sections.Children.Add(FilesSection(unit, actions));
        if (InfoSection(unit, actions) is FoldSection info)
        {
            SectionColumns.SetFullWidth(info, true);
            sections.Children.Add(info);
        }
        pane.Children.Add(sections);
        return pane;
    }

    /// <summary>
    /// The pane below the list when it is wide, in three columns: the picture and name at the left, with the
    /// Unit and Files sections under them; the Stats and Armor sections in the middle; the weapons across the rest,
    /// with the specialties and divisions under them.
    /// </summary>
    private static Grid Wide(Unit unit, IUnitActions actions)
    {
        var identity = new StackPanel { Children = { Head(unit, actions, double.PositiveInfinity), IdentitySection(unit, actions), FilesSection(unit, actions) } };
        var stats = new StackPanel { Children = { StatsSection(unit, actions), ArmorSection(unit, actions) } };
        var rest = new StackPanel { Children = { WeaponsSection(unit, actions, narrow: false) } };
        AddSpecialtiesAndDivisions(rest, unit, actions);
        if (InfoSection(unit, actions) is FoldSection info) rest.Children.Add(info);

        // the sections' headers line up with the top of the picture
        stats.Margin = new Thickness(WideGap, 10, 0, 0);
        rest.Margin = new Thickness(WideGap, 10, 0, 0);
        var grid = new Grid { Margin = new Thickness(0, 0, 10, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WideIdentityWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WideStatsWidth + WideGap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(stats, 1);
        Grid.SetColumn(rest, 2);
        grid.Children.Add(identity);
        grid.Children.Add(stats);
        grid.Children.Add(rest);
        return grid;
    }

    /// <summary>
    /// The picture (with its ✎ where it can be changed), the name and what the unit is, with its ⋯, 10 pixels in
    /// from the pane's sides; from 560 pixels wide, the picture beside the rest (<see cref="PictureBeside"/>).
    /// </summary>
    private static PictureBeside Head(Unit unit, IUnitActions actions, double widest)
    {
        // larger than the game's picture, so it is enlarged sharply
        var picture = new UnitPicture { Source = unit.PictureSource, Factory = unit.Factory, EnlargesSharply = true };
        var head = new PictureBeside
        {
            Margin = new Thickness(10, 10, 10, 12), SideWidth = 300,
            Children = { WithPencil(picture, unit, actions, widest), Title(unit, actions) },
        };
        return head;
    }

    /// <summary>The Info section, last in the pane: what else a change to the unit can reach (<see cref="LinkedTo"/>).</summary>
    private static FoldSection? InfoSection(Unit unit, IUnitActions actions) =>
        LinkedTo(unit, actions) is Border links ? new FoldSection("info", Texts.Get("Units.Pane.Info"), "", links, FoldsKey) : null;

    /// <summary>
    /// "Linked To": what else a change to the unit can reach, before it is made. The divisions it is in; the units
    /// sharing its loadout (a unit made in the Armory shares its model unit's), which carry the same weapons; and its
    /// weapons other units carry too, which a change on the Weapons sub-tab changes for all of them. Nothing when the
    /// tab does not know the other units.
    /// </summary>
    private static Border? LinkedTo(Unit unit, IUnitActions actions)
    {
        if (!actions.KnowsOtherUnits) return null;
        var lines = new StackPanel();
        // a name that ends the sentence with its own full stop ("9th Guards Cavalry Div.") takes no second one
        void Line(string text) => lines.Children.Add(new TextBlock
        {
            Text = text.EndsWith("..", StringComparison.Ordinal) && !text.EndsWith("...", StringComparison.Ordinal) ? text[..^1] : text,
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
        });
        IReadOnlyList<string> divisions = actions.DivisionsOf(unit);
        Line(divisions.Count == 0 ? Texts.Get("Units.Pane.Linked.NoDivision") : Texts.Count("Units.Pane.Linked.Divisions", divisions.Count));
        if (divisions.Count > 0)
        {
            // the divisions by name, one a line; a unit in many: the first ones, then how many more
            const int namedInTip = 20;
            IEnumerable<string> names = divisions.Take(namedInTip);
            if (divisions.Count > namedInTip) names = names.Append(Texts.Get("Files.Mods.AndMore", ("count", Texts.Number(divisions.Count - namedInTip))));
            ((TextBlock)lines.Children[^1]).ToolTip = string.Join("\n", names);
        }
        IReadOnlyList<(string Division, IReadOnlyList<string> Carries)> transportIn = actions.TransportDivisionsOf(unit);
        if (transportIn.Count > 0)
        {
            Line(Texts.Count("Units.Pane.Linked.Transport", transportIn.Count, ("divisions", string.Join(", ", transportIn.Select(each => each.Division)))));
            // a truck in 50 divisions made a tip taller than the screen, cut off: the first ones, then how many more
            const int shownInTip = 8;
            IEnumerable<string> tipLines = transportIn.Take(shownInTip).Select(each =>
                Texts.Get("Units.Pane.Linked.Transport.Tip", ("division", each.Division), ("units", string.Join(", ", each.Carries))));
            if (transportIn.Count > shownInTip) tipLines = tipLines.Append(Texts.Get("Files.Mods.AndMore", ("count", Texts.Number(transportIn.Count - shownInTip))));
            ((TextBlock)lines.Children[^1]).ToolTip = string.Join("\n", tipLines);
        }
        IReadOnlyList<Unit> sharing = actions.UnitsSharingLoadout(unit);
        if (sharing.Count > 0) Line(Texts.Get("Units.Pane.Linked.SharedLoadout", ("units", string.Join(", ", sharing.Select(other => other.Name)))));
        var sharedWeapons = new List<string>();
        foreach (UnitWeapon weapon in unit.Weapons.DistinctBy(weapon => weapon.Ammunition))
        {
            int carriers = actions.CarriersOf(weapon.Ammunition);
            if (carriers > 1) sharedWeapons.Add(Texts.Count("Units.Pane.Linked.Carriers", carriers, ("weapon", weapon.Name)));
        }
        if (sharedWeapons.Count > 0) Line(Texts.Get("Units.Pane.Linked.SharedWeapons", ("weapons", string.Join(", ", sharedWeapons))));
        var title = new TextBlock { Text = Texts.Get("Units.Pane.Linked"), FontWeight = FontWeights.Bold, FontSize = 12 };
        var box = new Border
        {
            Child = new StackPanel { Children = { title, lines } },
            BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 6),
        };
        box.SetResourceReference(Border.BorderBrushProperty, "line");
        box.SetResourceReference(Border.BackgroundProperty, "panel");
        return box;
    }

    /// <summary>
    /// The unit's picture, at most <paramref name="widest"/> wide; for a unit whose picture the tab can change, with a
    /// small ✎ on its bottom right corner, as a division's emblem has, whose menu offers a picture of the user's own
    /// or the unit's own picture again.
    /// </summary>
    private static FrameworkElement WithPencil(UnitPicture picture, Unit unit, IUnitActions actions, double widest)
    {
        var holder = new Grid { MaxWidth = widest, HorizontalAlignment = HorizontalAlignment.Left, Children = { picture } };
        if (!actions.CanChangePicture(unit)) return holder;
        var pencil = new Button
        {
            Content = "✎", Style = (Style)Application.Current.FindResource("HeadingButton"), Padding = new Thickness(0), Width = 18, MinWidth = 18, MinHeight = 18, Height = 18,
            FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 4),
            ToolTip = Texts.Get("Units.Pane.Picture.Tip"),
        };
        pencil.Click += (_, _) => actions.OpenPictureMenu(unit, pencil);
        holder.Children.Add(pencil);
        return holder;
    }

    /// <summary>The wide pane's left column (picture, name), its stats column, and the gap after each.</summary>
    private const double WideIdentityWidth = 220, WideStatsWidth = 330, WideGap = 16;

    /// <summary>The pane is this wide at least to be laid out wide: room for the weapons beside the stats, as on Compare.</summary>
    private const double WidestStacked = 900;

    /// <summary>
    /// Shows the wide layout or the stacked one, by the width the pane gives (never by the content's own size, so it
    /// cannot flip back and forth). Each is built when it is first shown, and hidden while the other shows. Tuned for
    /// speed: both built for every unit selected took twice the time for one that is seldom seen. Keep it that way when tidying.
    /// </summary>
    /// <param name="buildStacked">Builds the stacked layout of the unit.</param>
    /// <param name="buildWide">Builds its wide one.</param>
    internal sealed class WideOrStacked(Func<FrameworkElement> buildStacked, Func<FrameworkElement> buildWide) : Grid
    {
        private FrameworkElement? stacked, wide;

        /// <summary>Whether the wide layout is the one shown.</summary>
        internal bool IsWide => wide?.Visibility == Visibility.Visible;

        /// <summary>Chooses the layout for the width given, then measures as a grid does.</summary>
        protected override Size MeasureOverride(Size available)
        {
            bool showWide = available.Width >= WidestStacked;
            if (showWide && wide is null) Children.Add(wide = buildWide());
            else if (!showWide && stacked is null) Children.Add(stacked = buildStacked());
            // setting the value it already has asks for no other measure
            if (wide is not null) wide.Visibility = showWide ? Visibility.Visible : Visibility.Collapsed;
            if (stacked is not null) stacked.Visibility = showWide ? Visibility.Collapsed : Visibility.Visible;
            return base.MeasureOverride(available);
        }
    }

    /// <summary>
    /// The unit's specialties and divisions, as sections at the foot of a column. Those the open mod adds are marked,
    /// as changed values are. Where the specialties are known (WARNO's Armory) each shows its picture and name, its
    /// tooltip the game's hint, and Specialties… opens the pop-up that changes them; elsewhere they are words, shown
    /// only when the unit has any. On the Armory tab a division is a link: a click opens it.
    /// </summary>
    private static void AddSpecialtiesAndDivisions(Panel column, Unit unit, IUnitActions actions)
    {
        if (actions.Specialties.Count > 0)
            column.Children.Add(new FoldSection("specialties", Texts.Get("Units.Pane.Specialties"), Texts.Number(unit.Specialties.Count),
                WithHiddenOrders(SpecialtyChips(unit, actions), unit, actions), FoldsKey));
        else if (unit.Specialties.Count > 0)
            column.Children.Add(new FoldSection("specialties", Texts.Get("Units.Pane.Specialties"), Texts.Number(unit.Specialties.Count),
                Tags(unit.Specialties.Select(SpecialtyName), "", AddedTags(unit, UnitField.Specialties, each => each.Specialties.Select(SpecialtyName))), FoldsKey));
        IReadOnlyList<string> divisions = actions.DivisionsOf(unit);
        Dictionary<string, string> added = AddedDivisions(unit);
        foreach ((string name, string tip) in actions.DivisionsByMod(unit)) added.TryAdd(name, tip);
        FrameworkElement tags = Tags(divisions, Texts.Get("Units.Pane.InNoDivision"), added, actions.CanShowDivisions ? actions.ShowDivisionCalled : null);
        IReadOnlyList<string> generated = actions.GeneratedDecksOf(unit);
        if (generated.Count > 0)
        {
            // decks of every unit of a side would list on every unit: one tag, its tooltip naming them
            var decks = new TextBlock { Text = Texts.Count("Units.Pane.GeneratedDecks", generated.Count), ToolTip = string.Join("\n", generated) };
            decks.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            var tag = new Bevel { Child = decks, Padding = new Thickness(6, 0, 6, 0), Background = Brushes.Transparent };
            tag.SetResourceReference(Bevel.TopLeftProperty, "line");
            tag.SetResourceReference(Bevel.BottomRightProperty, "line");
            if (tags is WrapRow row) row.Children.Add(tag);
            else tags = new StackPanel { Children = { tags, new WrapRow { Margin = new Thickness(0, 4, 0, 0), Children = { tag } } } };
        }
        column.Children.Add(new FoldSection("divisions", Texts.Get("Units.Pane.Divisions"), Texts.Number(divisions.Count), tags, FoldsKey));
    }

    /// <summary>
    /// The weapons. On the Armory tab, for a unit whose weapons can be changed, its loadout turret by turret, to swap,
    /// change, take off and add weapons (<see cref="Weapons.LoadoutEditor"/>); elsewhere, as Compare's cards list them.
    /// One section either way, as the two showed the same weapons twice.
    /// </summary>
    private static FoldSection WeaponsSection(Unit unit, IUnitActions actions, bool narrow)
    {
        var contents = new StackPanel();
        if (actions.LoadoutEditorFor(unit) is FrameworkElement editor)
        {
            contents.Children.Add(editor);
        }
        else contents.Children.Add(WeaponLedger.Build(unit, actions.Game.RangeUnit, narrow, bestRange: null, (weapon, at) => actions.OpenWeaponMenu(unit, weapon, at),
            weapon => actions.ShowWeaponInArmory(weapon.Ammunition), actions.MarkedWeapon));
        return new FoldSection("weapons", Texts.Get("Units.Weapons"), Texts.Count("Units.Pane.Weapons.Count", unit.Weapons.Count), contents, FoldsKey);
    }

    /// <summary>
    /// Where the unit is in the game's files: its descriptor, its file and its weapon set (<see cref="FileValueRows"/>):
    /// a click shows each in the File Editor. Folded at first.
    /// </summary>
    private static FoldSection FilesSection(Unit unit, IUnitActions actions)
    {
        List<FileValue> values =
        [
            new(Texts.Get("Units.Pane.Descriptor"), unit.Descriptor, () => actions.ShowInEditor(unit), actions.CanShowInEditor(unit), unit.File),
            new(Texts.Get("Units.Pane.File"), unit.File, () => actions.ShowInEditor(unit), actions.CanShowInEditor(unit), unit.File),
        ];
        if (unit.WeaponSet is string weaponSet)
            values.Add(new(Texts.Get("Units.Pane.WeaponSet"), weaponSet, () => actions.ShowInEditor(weaponSet, UnitFiles.WeaponSets),
                actions.CanShowInEditor(UnitFiles.WeaponSets), UnitFiles.WeaponSets));
        return new FoldSection("files", Texts.Get("Units.Pane.Files"), "", FileValueRows.Build(values), FoldsKey, foldedAtFirst: true);
    }

    /// <summary>The specialties, and under them a caution for each order the button of an ability they give hides on the unit.</summary>
    private static FrameworkElement WithHiddenOrders(FrameworkElement chips, Unit unit, IUnitActions actions)
    {
        IReadOnlyList<string> hidden = actions.HiddenOrders(unit);
        if (hidden.Count == 0) return chips;
        var parts = new StackPanel { Children = { chips } };
        foreach (string each in hidden)
        {
            var caution = new TextBlock { Text = "⚠ " + each, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), ToolTip = Texts.Get("Units.Pane.HidesOrder.Tip") };
            caution.SetResourceReference(TextBlock.ForegroundProperty, "caution");
            parts.Children.Add(caution);
        }
        return parts;
    }

    /// <summary>
    /// The unit's specialties as boxed pictures and names, wrapping, each with the game's hint as its tooltip; one the
    /// open mod adds is marked, as changed values are. Then Specialties…, which opens the pop-up that changes them,
    /// where the unit's can change; "None" before it when the unit has none.
    /// </summary>
    private static WrapRow SpecialtyChips(Unit unit, IUnitActions actions)
    {
        Dictionary<string, UnitSpecialty> known = [];
        foreach (UnitSpecialty specialty in actions.Specialties) known.TryAdd(specialty.Name, specialty);
        Dictionary<string, string> added = AddedTags(unit, UnitField.Specialties, each => each.Specialties);
        var row = new WrapRow();
        foreach (string name in unit.Specialties)
        {
            UnitSpecialty? specialty = known.GetValueOrDefault(name);
            var text = new TextBlock { Text = specialty?.Title ?? SpecialtyName(name), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var tip = new TextBlock { MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
            tip.Inlines.Add(new System.Windows.Documents.Run(text.Text) { FontWeight = FontWeights.Bold });
            if (specialty?.Description is { Length: > 0 } description) tip.Inlines.Add(new System.Windows.Documents.Run("\n" + description));
            if (added.GetValueOrDefault(name) is string changed)
            {
                tip.Inlines.Add(new System.Windows.Documents.Run("\n" + changed));
                if (ModMarks.AreShown) text.Inlines.Add(ModMarks.Star());
            }
            var parts = new StackPanel { Orientation = Orientation.Horizontal };
            if (specialty?.PictureSource is string picture) parts.Children.Add(new SpecialtyIcon(picture, 20) { Margin = new Thickness(0, 0, 5, 0) });
            parts.Children.Add(text);
            var chip = new Bevel { Child = parts, Padding = new Thickness(specialty?.PictureSource is null ? 6 : 3, 2, 7, 2), ToolTip = tip };
            chip.SetResourceReference(Bevel.TopLeftProperty, "line");
            chip.SetResourceReference(Bevel.BottomRightProperty, "line");
            chip.SetResourceReference(Bevel.BackgroundProperty, "well");
            row.Children.Add(chip);
        }
        if (unit.Specialties.Count == 0) row.Children.Add(Muted(Texts.Get("Units.Specialties.None"), new Thickness(0, 0, 6, 0)));
        if (actions.CanChangeSpecialties(unit))
        {
            var manage = new Button { Content = Texts.Get("Units.Specialties.Button"), ToolTip = Texts.Get("Units.Specialties.Button.Tip"), Style = (Style)Application.Current.FindResource("DashedButton") };
            manage.Click += (_, _) => actions.OpenSpecialties(unit, manage);
            row.Children.Add(manage);
        }
        return row;
    }

    /// <summary>
    /// The words of a list the open mod adds to the unit, each with its tooltip (the game's list); none when the mod
    /// does not change the list.
    /// </summary>
    private static Dictionary<string, string> AddedTags(Unit unit, string field, Func<Unit, IEnumerable<string>> read)
    {
        var added = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ModMarks.Changes.Of(unit) is not UnitChange change || !change.Changed(field)) return added;
        HashSet<string> before = change.Game is Unit game ? [.. read(game)] : [];
        string tip = ModMarks.TipFor(change, field, each => string.Join(", ", read(each)));
        foreach (string word in read(unit))
            if (!before.Contains(word)) added[word] = tip;
        return added;
    }

    /// <summary>The divisions a mod puts the unit in, each with what its tooltip says (<see cref="ModMarks.DivisionTip"/>).</summary>
    private static Dictionary<string, string> AddedDivisions(Unit unit)
    {
        var added = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ModMarks.Changes.Of(unit) is not UnitChange change || !change.Changed(UnitField.Divisions)) return added;
        HashSet<string> before = [.. change.Game?.Divisions ?? []];
        foreach (string division in unit.Divisions)
            if (!before.Contains(division)) added[division] = ModMarks.DivisionTip(change, unit, division);
        return added;
    }

    /// <summary>The name, 14 pixels and bold, and under it the nation, side, factory and role, dim.</summary>
    private static DockPanel Title(Unit unit, IUnitActions actions)
    {
        var name = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        ModMarks.Show(name, unit, UnitField.Name, unit.Name, game => game.Name);
        string what = string.Join(" · ", UnitNames.Nation(unit.Nation), UnitNames.Side(unit.Side), UnitNames.Factory(unit.Factory), UnitNames.RoleOf(unit));
        DockPanel title = MoreBeside.Title(new StackPanel { Children = { name, Muted(what, new Thickness(0)) } }, Texts.Get("Units.Compare.More.Tip"), () => Choices(unit, actions));
        title.Margin = new Thickness(0, 12, 0, 0);
        return title;
    }

    /// <summary>
    /// The Unit section: its name, nation (with its side) and role, one a row; folded, the name and nation. Each
    /// changes with a click where the tab lets it: the name in a box, the nation and role from lists.
    /// </summary>
    private static FoldSection IdentitySection(Unit unit, IUnitActions actions)
    {
        string NationOf(Unit each) => UnitNames.Nation(each.Nation) + " · " + UnitNames.Side(each.Side);
        var rows = new (string NameKey, string Field, Func<Unit, string> Write)[]
        {
            ("Units.Pane.Name", UnitField.Name, each => each.Name),
            ("Units.Pane.Nation", UnitField.Nation, NationOf),
            ("Units.Pane.Role", UnitField.Role, UnitNames.RoleOf),
        };
        // in a narrow pane each name sits over its value
        var grid = new NameValueGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int row = 0; row < rows.Length; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bool lastRow = row == rows.Length - 1;
            grid.Children.Add(Cell(Texts.Get(rows[row].NameKey), row, 0, isName: true, lastRow));
            Bevel value = Cell("", row, 1, isName: false, lastRow);
            var text = (TextBlock)value.Child;
            text.TextWrapping = TextWrapping.Wrap;
            ModMarks.Show(text, unit, rows[row].Field, rows[row].Write(unit), rows[row].Write);
            if (actions.CanChangeUnit(unit))
            {
                // a value the Armory cannot write for the unit's game says why, rather than take a change it would lose
                if (actions.WhyValueCannotChange(unit, rows[row].Field) is string why) text.ToolTip ??= why;
                else MakeChangeable(value, unit, rows[row].Field, actions);
            }
            grid.Children.Add(value);
        }
        return new FoldSection("unit", Texts.Get("Units.Pane.Title"), unit.Name + " · " + UnitNames.Nation(unit.Nation), Boxed(grid), FoldsKey);
    }

    /// <summary>A name, nation or role made changeable with a click: the name in a box, the others from a list.</summary>
    private static void MakeChangeable(Bevel cell, Unit unit, string field, IUnitActions actions)
    {
        Func<string, bool> keep = value => actions.ChangeUnit(unit, field, value);
        switch (field)
        {
            case UnitField.Name:
                ClickToChange.WithBox(cell, unit.Name, typed => typed != "", keep, Texts.Get("Units.Pane.Name.Tip"));
                break;
            case UnitField.Nation:
                ClickToChange.WithChoice(cell, actions.NationChoices, unit.Nation, keep);
                break;
            case UnitField.Role:
                ClickToChange.WithChoice(cell, actions.RoleChoices, unit.Role, keep);
                break;
        }
    }

    /// <summary>The ⋯ menu: Show in Units where the tab offers it, Show in File Editor (dim while the unit's file is not on the Files tab), New Rule…, Compare and, where the tab offers it, Duplicate….</summary>
    private static IEnumerable<MenuChoice?> Choices(Unit unit, IUnitActions actions)
    {
        bool canShow = actions.CanShowInEditor(unit);
        return
        [
            actions.OffersShowInUnits ? new MenuChoice(Texts.Get("Units.Pane.ShowInUnits"), () => actions.ShowInUnits(unit), Tip: Texts.Get("Units.Pane.ShowInUnits.Tip")) : null,
            // a dim item still shows why
            new MenuChoice(Texts.Get("Units.Pane.ShowInEditor"), () => actions.ShowInEditor(unit), canShow,
                Tip: canShow ? Texts.Get("Units.Pane.ShowInEditor.Tip") : Texts.Get("Units.Menu.NotLoaded.Tip", ("file", unit.File))),
            new MenuChoice(Texts.Get("Units.Pane.NewRule"), () => actions.NewRuleFor(unit), Tip: Texts.Get("Units.Pane.NewRule.Tip")),
            new MenuChoice(Texts.Get("Units.Pane.Compare"), () => actions.Compare(unit), Tip: Texts.Get("Units.Pane.Compare.Tip")),
            actions.CanDuplicate(unit) ? new MenuChoice(Texts.Get("Units.Pane.Duplicate"), () => actions.Duplicate(unit), Tip: Texts.Get("Units.Pane.Duplicate.Tip")) : null,
        ];
    }

    /// <summary>
    /// The Stats section: two pairs of name and value a row, the names dim on the panel colour. Speed is in km/h, as
    /// the game shows it (Steel Division 2's own unit when its scale is not known); Steel Division 2's vision is in
    /// metres as the game shows them. Where the tab lets it, a click on a value changes it.
    /// </summary>
    private static FoldSection StatsSection(Unit unit, IUnitActions actions)
    {
        List<(string Name, string Field, Func<Unit, string> Write)> pairs = Stats(unit);
        if (pairs.Count % 2 == 1) pairs.Add(("", "", _ => ""));

        bool canChange = actions.CanChangeUnit(unit);
        // one pair a row in a narrow pane
        var grid = new PairGrid();
        // the values at their own width, the names the rest: a narrow pane, or the names in the files under them, cuts
        // a name short (its file name whole in its tooltip), never a value
        foreach (GridLength width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        int rows = pairs.Count / 2;
        for (int at = 0; at < pairs.Count; at++)
        {
            int row = at / 2, column = at % 2 * 2;
            if (column == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bool lastRow = row == rows - 1;
            Bevel name = Cell(pairs[at].Name, row, column, isName: true, lastRow);
            var nameText = (TextBlock)name.Child;
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            AddFileName(nameText, UnitChanges.FileNameOf(pairs[at].Field, actions.Game, unit));
            if (ModMarks.ShowFileNames && UnitChanges.FileNameOf(pairs[at].Field, actions.Game, unit) is string property) nameText.ToolTip = property;
            grid.Children.Add(name);
            Bevel value = Cell("", row, column + 1, isName: false, lastRow);
            var valueText = (TextBlock)value.Child;
            ModMarks.Show(valueText, unit, pairs[at].Field, pairs[at].Write(unit), pairs[at].Write);
            if (pairs[at].Field == UnitField.Autonomy && DistanceIn(unit, unit.Autonomy) is string distance)
                foreach (TextBlock text in new[] { nameText, valueText }) text.ToolTip = text.ToolTip is string more ? distance + "\n" + more : distance;
            if (canChange && EditableStat.Of(pairs[at].Field) is EditableStat stat && stat.Read(unit) is not null)
            {
                MakeChangeable(value, unit, stat, actions);
                // the whole row takes the click, its name too
                ClickToChange.AlsoOpenedBy(name, value);
            }
            grid.Children.Add(value);
        }
        var contents = new StackPanel { Children = { Boxed(grid) } };
        if (canChange) contents.Children.Add(Muted(Texts.Get("Units.Pane.ClickToChange"), new Thickness(0, 6, 0, 0)));
        return new FoldSection("stats", Texts.Get("Units.Compare.Stats"), "", contents, FoldsKey);
    }

    /// <summary>The stats the pane shows of a unit, in its order: each with its name, its field, and how it is written, so the game's value is written the same way.</summary>
    private static List<(string Name, string Field, Func<Unit, string> Write)> Stats(Unit unit)
    {
        string KilometresPerHour(double? speed) => Texts.Get("Units.KilometresPerHour", ("speed", UnitNumbers.Of(speed)));
        string Metres(double? distance) => Texts.Get("Units.Metres", ("distance", UnitNumbers.Of(distance)));
        // each value with its field, and how to write it, so the game's value is written the same way
        var pairs = new List<(string Name, string Field, Func<Unit, string> Write)>();
        void Add(string key, string field, Func<Unit, double?> read, Func<double?, string>? write = null)
        {
            if (read(unit) is null) return;
            pairs.Add((Texts.Get(key), field, each => read(each) is null ? "" : write is null ? UnitNumbers.Of(read(each)) : write(read(each))));
        }
        Add("Units.Stat.Cost", UnitField.Cost, each => each.Cost);
        Add("Units.Stat.Strength", UnitField.Strength, each => each.Strength);
        // squads only: other units have none
        Add("Units.Stat.Soldiers", UnitField.Soldiers, each => each.Soldiers);
        Add("Units.Stat.Speed", UnitField.Speed, each => each.Speed, unit.SpeedScale is not null ? KilometresPerHour : null);
        Add("Units.Stat.RoadSpeed", UnitField.RoadSpeed, each => each.RoadSpeed, KilometresPerHour);
        Add("Units.Stat.Optics", UnitField.Optics, each => each.Optics);
        Add("Units.Stat.Stealth", UnitField.Stealth, each => each.Stealth);
        Add("Units.Pane.Fuel", UnitField.Fuel, each => each.Fuel);
        Add("Units.Pane.Autonomy", UnitField.Autonomy, each => each.Autonomy, seconds => UnitNumbers.Seconds(seconds, narrow: false));
        // supply units only: others carry none
        Add("Units.Pane.Supply", UnitField.Supply, each => each.Supply);
        // aircraft, and any other unit the game or a mod gives ECM; 0 on every other unit says nothing
        if (unit.Flies || unit.Ecm is not (0 or null)) Add("Units.Stat.Ecm", UnitField.Ecm, each => each.Ecm, UnitNumbers.Percent);
        Add("Units.Pane.Vision", UnitField.Vision, each => each.Vision, unit.MetresScale is not null ? Metres : null);
        // units that may deploy outside the deployment zones only; in metres, as the game shows the number
        Add("Units.Pane.ForwardDeploy", UnitField.ForwardDeploy, each => each.ForwardDeploy, distance => Metres(distance is double exact ? Math.Round(exact) : null));
        return pairs;
    }

    /// <summary>What a change makes another of a unit's values, in the pane's order.</summary>
    /// <param name="was">The unit as it is.</param>
    /// <param name="will">The unit as it is then.</param>
    internal static IReadOnlyList<ValueChange> Differences(Unit was, Unit will)
    {
        var found = new List<ValueChange>();
        string unit = Texts.Get("Units.Pane.Title"), stats = Texts.Get("Units.Compare.Stats"), armor = Texts.Get("Units.Pane.Armor");
        void Compare(string name, string part, string one, string other, string? label = null)
        {
            if (one != other) found.Add(new(name, part, one == "" ? UnitNumbers.None : one, other == "" ? UnitNumbers.None : other) { Label = label ?? name });
        }
        Compare(Texts.Get("Units.Pane.Name"), unit, was.Name, will.Name);
        Compare(Texts.Get("Units.Pane.Nation"), unit, UnitNames.Nation(was.Nation), UnitNames.Nation(will.Nation));
        Compare(Texts.Get("Units.Pane.Role"), unit, UnitNames.RoleOf(was), UnitNames.RoleOf(will));
        Compare(Texts.Get("Units.Tabs.Field.Tab"), unit, UnitNames.Factory(was.Factory), UnitNames.Factory(will.Factory));
        foreach ((string name, _, Func<Unit, string> write) in Stats(was).Concat(Stats(will)).DistinctBy(pair => pair.Field)) Compare(name, stats, write(was), write(will));
        foreach ((string key, string label, Func<UnitArmor, int?> read) in new (string, string, Func<UnitArmor, int?>)[]
        {
            ("Units.Pane.Front", "Units.Stat.FrontArmor", sides => sides.Front), ("Units.Pane.Sides", "Units.Stat.SideArmor", sides => sides.Sides),
            ("Units.Pane.Rear", "Units.Stat.RearArmor", sides => sides.Rear), ("Units.Pane.Top", "Units.Stat.TopArmor", sides => sides.Top),
        })
            Compare(Texts.Get(key), armor, read(was.Armor)?.ToString(Texts.Catalog.Culture) ?? "", read(will.Armor)?.ToString(Texts.Catalog.Culture) ?? "", Texts.Get(label));
        if (!was.Specialties.SequenceEqual(will.Specialties, StringComparer.Ordinal)) found.Add(new(Texts.Get("Units.Pane.Specialties"), unit));
        if (!(was.Abilities ?? []).SequenceEqual(will.Abilities ?? [], StringComparer.Ordinal)) found.Add(new(Texts.Get("Units.Specialty.Abilities"), unit));
        return found;
    }

    /// <summary>
    /// A stat made changeable with a click: a box with its value, outlined in the caution colour while what is typed
    /// is not a value the game takes (for an armour side, a level its armour family allows).
    /// </summary>
    private static void MakeChangeable(Bevel cell, Unit unit, EditableStat stat, IUnitActions actions)
    {
        if (stat.Read(unit) is not double value) return;
        string typedNow = (stat.IsPercent ? Math.Round(value * 100, 8) : value).ToString("0.##########", Texts.Catalog.Culture);
        double? Read(string typed) => stat.ValueOf(typed, unit, actions.ArmorLevels, Texts.Catalog.Culture, actions.Game);
        ClickToChange.WithBox(cell, typedNow, typed => Read(typed) is not null, typed => actions.ChangeUnit(unit, stat.Field, typed),
            StatTip(unit, stat, actions), stat.Field == UnitField.Autonomy ? typed => DistanceIn(unit, Read(typed)) : null);
    }

    /// <summary>How far some seconds take the unit, as its card in WARNO shows it for a full tank: "30 km off roads and 43 km on roads, …"; null for a plane, and Steel Division 2.</summary>
    private static string? DistanceIn(Unit unit, double? seconds)
    {
        if (seconds is not double given || unit.KilometersIn(given) is not (int offRoads, var onRoads)) return null;
        return onRoads is int roads
            ? Texts.Get("Units.Pane.Autonomy.Roads.Tip", ("off", UnitNumbers.Of(offRoads, 0)), ("on", UnitNumbers.Of(roads, 0)))
            : Texts.Get("Units.Pane.Autonomy.Tank.Tip", ("distance", UnitNumbers.Of(offRoads, 0)));
    }

    /// <summary>What a stat's box takes: a whole number, a number, or for an armour side the levels its family allows.</summary>
    private static string StatTip(Unit unit, EditableStat stat, IUnitActions actions)
    {
        if (stat.FamilyOf(unit) is string family && ArmorLevels.RangeOf(actions.ArmorLevels, family) is (int lowest, int highest))
            return Texts.Get("Units.Pane.Stat.Armor.Tip", ("family", UnitNames.ArmorFamily(family)), ("lowest", lowest), ("highest", highest));
        if (stat.Field == UnitField.Autonomy) return Texts.Get("Units.Pane.Stat.Seconds.Tip");
        if (stat.IsOneOrMore) return Texts.Get("Units.Pane.Stat.OneOrMore.Tip");
        if (stat.Range is (double least, double most))
            return stat.IsPercent
                ? Texts.Get("Units.Pane.Stat.Percent.Tip", ("lowest", UnitNumbers.Of(least * 100, 0)), ("highest", UnitNumbers.Of(most * 100, 0)))
                : Texts.Get("Units.Pane.Stat.Range.Tip", ("lowest", UnitNumbers.Of(least)), ("highest", UnitNumbers.Of(most)));
        if (stat.NeverZeroInWarno && actions.Game != Data.Game.GameTitle.SteelDivision2) return Texts.Get("Units.Pane.Stat.AboveZero.Tip");
        return Texts.Get(stat.IsWholeIn(actions.Game) ? "Units.Pane.Stat.Whole.Tip" : "Units.Pane.Stat.Decimal.Tip");
    }

    /// <summary>
    /// Under a value's name, the property the game's files keep it in, small and dim in the code font, when the
    /// setting "Show names in the files" is on; nothing for a value with no single property.
    /// </summary>
    internal static void AddFileName(TextBlock name, string? property)
    {
        if (!ModMarks.ShowFileNames || string.IsNullOrEmpty(property)) return;
        var fileName = new System.Windows.Documents.Run(property) { FontSize = 10 };
        fileName.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "mono");
        name.Inlines.Add(new System.Windows.Documents.LineBreak());
        name.Inlines.Add(fileName);
    }

    /// <summary>A cell of the overview: 2 by 7 pixels in, a line under it unless it is on the last row.</summary>
    internal static Bevel Cell(string text, int row, int column, bool isName, bool lastRow)
    {
        var block = new TextBlock { Text = text };
        if (isName) block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var cell = new Bevel { Child = block, Padding = new Thickness(7, 2, 7, 2), Edges = new Thickness(0, 0, 0, lastRow ? 0 : 1), KeepsTextStill = true };
        cell.SetResourceReference(Bevel.BottomRightProperty, "line");
        if (isName) cell.SetResourceReference(Bevel.BackgroundProperty, "panel");
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        return cell;
    }

    /// <summary>
    /// The Armor section: the armour on each side, in a row of four cells under their names; "–" for a side the game
    /// gives none. Folded, the four levels. Where the tab lets it, a click on a level changes it.
    /// </summary>
    private static FoldSection ArmorSection(Unit unit, IUnitActions actions)
    {
        var grid = new Grid();
        string[] names = [Texts.Get("Units.Pane.Front"), Texts.Get("Units.Pane.Sides"), Texts.Get("Units.Pane.Rear"), Texts.Get("Units.Pane.Top")];
        string[] fields = [UnitField.FrontArmor, UnitField.SideArmor, UnitField.RearArmor, UnitField.TopArmor];
        Func<UnitArmor, int?>[] sides = [armor => armor.Front, armor => armor.Sides, armor => armor.Rear, armor => armor.Top];
        bool canChange = actions.CanChangeUnit(unit);
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        for (int side = 0; side < 4; side++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var name = new TextBlock { Text = names[side], TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            AddFileName(name, UnitChanges.FileNameOf(fields[side], actions.Game));
            if (ModMarks.ShowFileNames && UnitChanges.FileNameOf(fields[side], actions.Game) is string property) name.ToolTip = property;
            var value = new TextBlock { TextAlignment = TextAlignment.Center, FontWeight = FontWeights.Bold, FontSize = 13.5 };
            Func<UnitArmor, int?> read = sides[side];
            string Write(Unit each) => read(each.Armor)?.ToString(Texts.Catalog.Culture) ?? UnitNumbers.None;
            ModMarks.Show(value, unit, fields[side], Write(unit), Write);
            grid.Children.Add(TableCell(name, 0, side, onPanel: true));
            Bevel valueCell = TableCell(value, 1, side, onPanel: false);
            EditableStat stat = EditableStat.Of(fields[side])!;
            // a side whose kind of armour has no levels (Steel Division 2's infantry, roofs, planes) cannot be given one
            if (canChange && ArmorLevels.HasNone(actions.ArmorLevels, stat.FamilyOf(unit)))
                value.ToolTip ??= Texts.Get("Units.Pane.Off.ArmorKind", ("kind", UnitNames.ArmorFamily(stat.FamilyOf(unit)!)));
            else if (canChange) MakeChangeable(valueCell, unit, stat, actions);
            grid.Children.Add(valueCell);
        }
        string summary = string.Join(" · ", sides.Select(read => read(unit.Armor)?.ToString(Texts.Catalog.Culture) ?? UnitNumbers.None));
        return new FoldSection("armor", Texts.Get("Units.Pane.Armor"), summary, grid, FoldsKey);
    }

    /// <summary>A cell of the armour table, with a line on every side, shared with its neighbours.</summary>
    private static Bevel TableCell(TextBlock text, int row, int column, bool onPanel)
    {
        // each cell draws its left and top lines; the last ones also their right and bottom lines
        var cell = new Bevel { Child = text, Padding = new Thickness(4, 2, 4, 2), Edges = new Thickness(1, 1, column == 3 ? 1 : 0, row == 1 ? 1 : 0) };
        cell.SetResourceReference(Bevel.TopLeftProperty, "line");
        cell.SetResourceReference(Bevel.BottomRightProperty, "line");
        if (onPanel) cell.SetResourceReference(Bevel.BackgroundProperty, "panel");
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        return cell;
    }

    /// <summary>
    /// Small boxed words, wrapping: the specialties, the divisions; <paramref name="none"/> when there are none. Words
    /// in <paramref name="added"/> (the open mod's) are marked as changed values are, with their tooltips. With
    /// <paramref name="clicked"/>, each word is a link: the accent colour under the mouse, and a click passes it on.
    /// </summary>
    internal static FrameworkElement Tags(IEnumerable<string> words, string none, IReadOnlyDictionary<string, string>? added = null, Action<string>? clicked = null)
    {
        var row = new WrapRow();
        foreach (string word in words)
        {
            // a word wider than the pane (a long division name) is cut short, its tooltip naming it whole
            var text = new TextBlock { Text = word, TextTrimming = TextTrimming.CharacterEllipsis };
            text.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            if (added?.GetValueOrDefault(word) is string tip)
            {
                text.ToolTip = word + "\n" + tip;
                if (ModMarks.AreShown) text.Inlines.Add(ModMarks.Star());
            }
            var tag = new Bevel { Child = text, Padding = new Thickness(6, 0, 6, 0) };
            tag.SetResourceReference(Bevel.TopLeftProperty, "line");
            tag.SetResourceReference(Bevel.BottomRightProperty, "line");
            if (clicked is not null) MakeLink(tag, text, word, clicked);
            row.Children.Add(tag);
        }
        return row.Children.Count == 0 ? Muted(none, new Thickness(0)) : row;
    }

    /// <summary>
    /// A boxed word as a link: under the mouse its edges and text in the accent colour, and a click passes the word on.
    /// Its tooltip says where it leads, unless it is a changed value's, which says what changed it.
    /// </summary>
    private static void MakeLink(Bevel tag, TextBlock text, string word, Action<string> clicked)
    {
        tag.Cursor = System.Windows.Input.Cursors.Hand;
        tag.Background = Brushes.Transparent;
        text.ToolTip ??= Texts.Get("Units.Pane.Division.Tip", ("division", word));
        tag.MouseEnter += (_, _) =>
        {
            tag.SetResourceReference(Bevel.TopLeftProperty, "accent");
            tag.SetResourceReference(Bevel.BottomRightProperty, "accent");
        };
        tag.MouseLeave += (_, _) =>
        {
            tag.SetResourceReference(Bevel.TopLeftProperty, "line");
            tag.SetResourceReference(Bevel.BottomRightProperty, "line");
        };
        tag.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            clicked(word);
        };
        // Tab reaches the link, Enter or Space follows it as a click does
        KeyPick.Make(tag, () => clicked(word));
        System.Windows.Automation.AutomationProperties.SetName(tag, word);
    }

    /// <summary>A specialty as the game names it, made readable: "_ifv" is "ifv", "reco_inf" is "reco inf".</summary>
    private static string SpecialtyName(string specialty) => specialty.TrimStart('_').Replace('_', ' ');

    /// <summary>A grid in a box of lines.</summary>
    internal static Bevel Boxed(UIElement content)
    {
        var box = new Bevel { Child = content };
        box.SetResourceReference(Bevel.TopLeftProperty, "line");
        box.SetResourceReference(Bevel.BottomRightProperty, "line");
        return box;
    }

    internal static TextBlock Muted(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return block;
    }
}
