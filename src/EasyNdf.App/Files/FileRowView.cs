using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Data;
using EasyNdf.App.Controls;
using EasyNdf.App.Rules;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.App.Text;

namespace EasyNdf.App.Files;

/// <summary>
/// One row of the file list on screen (the HTML app's <c>rowHtml</c>): a cell for each shown column, in their order,
/// then the row's buttons. Its look follows the styles in Pages/FilesPage.xaml (selected, off, status colours).
/// Buttons carry a <see cref="FrameworkElement.Tag"/> saying what they do; the page acts on their clicks.
/// </summary>
/// <remarks>
/// The list reuses its rows while it scrolls, giving each another file. A row's cells are bound to its file, so they
/// follow it without being built again; they are built again only when the columns or the language change.
/// </remarks>
public sealed class FileRowView : Decorator
{
    /// <summary>The list the row belongs to: its columns, widths and preset choices.</summary>
    public static readonly DependencyProperty ListProperty = DependencyProperty.Register(nameof(List), typeof(FileListModel), typeof(FileRowView),
        new PropertyMetadata(null, (view, _) => ((FileRowView)view).Build()));

    /// <summary>What the Remove button, Save anyway and the export folder's Browse button say they do, in their Tag.</summary>
    public const string RemoveAction = "remove", SaveAnywayAction = "save", ChooseFolderAction = "dir", DetailsAction = "details", FixRemovedAction = "fixremoved";

    /// <summary>What an Armory column letter's Tag starts with, before the part it opens: "armory:Units".</summary>
    public const string ArmoryAction = "armory:";

    /// <summary>Makes an empty row; it fills itself in once it has its list and its <see cref="FileRow"/>.</summary>
    public FileRowView() => DataContextChanged += ShowOtherFile;

    /// <inheritdoc cref="ListProperty"/>
    public FileListModel? List { get => (FileListModel?)GetValue(ListProperty); set => SetValue(ListProperty, value); }

    /// <summary>The Mods cell, when the Mods column is shown.</summary>
    private ModsCell? modsCell;

    /// <summary>The list reuses the row for another file: its cells follow, and the Mods cell is filled in again.</summary>
    private void ShowOtherFile(object sender, DependencyPropertyChangedEventArgs e)
    {
        // a weak handler: the file row lives on after the list has done with this row
        if (e.OldValue is FileRow oldRow) PropertyChangedEventManager.RemoveHandler(oldRow, RowChanged, "");
        if (e.NewValue is FileRow newRow) PropertyChangedEventManager.AddHandler(newRow, RowChanged, "");
        Build();
        ShowMods();
        ShowArmory();
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (null or "" or nameof(FileRow.Mods))) return;
        ShowMods();
        ShowArmory();
    }

    /// <summary>The list, columns and language the cells were built for.</summary>
    private (FileListModel List, string Columns, object? Language)? builtFor;

    private void Build()
    {
        if (List is not FileListModel list || DataContext is not FileRow) return;
        IReadOnlyList<FileColumn> shown = list.Columns.Shown;
        var layout = (list, string.Join(",", shown), (object?)Texts.Catalog.Language);
        if (builtFor == layout) return;
        builtFor = layout;
        modsCell = null;
        armoryLetters = null;
        var grid = new Grid();
        grid.SetResourceReference(TextElement.ForegroundProperty, "ink");
        for (int place = 0; place < shown.Count; place++)
        {
            var definition = new ColumnDefinition();
            definition.SetBinding(ColumnDefinition.WidthProperty, new Binding("[" + shown[place] + "]") { Source = list.Columns });
            grid.ColumnDefinitions.Add(definition);
            UIElement cell = CellFor(shown[place], list);
            Grid.SetColumn(cell, place);
            grid.Children.Add(cell);
        }
        var buttonsColumn = new ColumnDefinition();
        buttonsColumn.SetBinding(ColumnDefinition.WidthProperty, new Binding(nameof(ColumnWidths.Buttons)) { Source = list.Columns });
        grid.ColumnDefinitions.Add(buttonsColumn);
        UIElement buttons = ButtonsCell(list);
        Grid.SetColumn(buttons, shown.Count);
        grid.Children.Add(buttons);
        SetBinding(WidthProperty, new Binding(nameof(ColumnWidths.RowWidth)) { Source = list.Columns });
        // tbody tr: a line under it, in the selection colour when selected
        Child = new Bevel { Style = (Style)FindResource("FileListRow"), Child = grid };
        ShowMods();
        ShowArmory();
    }

    private UIElement CellFor(FileColumn column, FileListModel list) => column switch
    {
        FileColumn.On => OnCell(),
        FileColumn.Number => TextCell(nameof(FileRow.Number)),
        FileColumn.File => FileCell(),
        FileColumn.Size => TextCell(nameof(FileRow.SizeText)),
        FileColumn.Lines => TextCell(nameof(FileRow.LinesText)),
        FileColumn.Modified => TextCell(nameof(FileRow.ModifiedText)),
        FileColumn.Mods => modsCell = new ModsCell(),
        FileColumn.Armory => ArmoryCell(),
        FileColumn.ExportFolder => ExportFolderCell(),
        _ => StatusCell(),
    };

    /// <summary>The On checkbox, 5 pixels lower than the middle: a web page sets a checkbox 2 pixels under the text's baseline.</summary>
    private static UIElement OnCell()
    {
        var box = new CheckBox
        {
            Style = (Style)Application.Current.FindResource("Tick"),
            Margin = new Thickness(7, 8, 7, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Texts.Get("Files.Row.On.Tip"),
        };
        box.SetBinding(CheckBox.IsCheckedProperty, nameof(FileRow.IsOn));
        return box;
    }

    private static TextBlock TextCell(string property)
    {
        var text = Controls.ListText.Follow(new TextBlock { Style = (Style)Application.Current.FindResource("Cell") });
        text.SetBinding(TextBlock.TextProperty, property);
        return text;
    }

    /// <summary>The name in the code font, and under it its folder, and its size and date when another row has the same file.</summary>
    private UIElement FileCell()
    {
        var name = new TextBlock { Style = (Style)FindResource("FileName") };
        name.SetBinding(TextBlock.TextProperty, nameof(FileRow.NameText));
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.SetBinding(MarginProperty, nameof(FileRow.NameMargin));
        stack.Children.Add(new DockPanel { Children = { ExportedTag(), name } });
        stack.Children.Add(SubLine(nameof(FileRow.FolderLine), nameof(FileRow.HasFolderLine)));
        stack.Children.Add(SubLine(nameof(FileRow.DuplicateLine), nameof(FileRow.HasDuplicateLine)));
        return stack;
    }

    /// <summary>"✎ edited", small, in the caution colour, after the name of a file EasyNDF exported before.</summary>
    private static Border ExportedTag()
    {
        var text = new TextBlock { Text = Texts.Get("Files.Exported"), FontSize = 10.5, LineHeight = 14, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        text.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        var tag = new Border { Child = text, BorderThickness = new Thickness(1), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        tag.SetResourceReference(Border.BorderBrushProperty, "caution");
        tag.SetBinding(ToolTipProperty, nameof(FileRow.ExportedTip));
        tag.SetBinding(VisibilityProperty, new Binding(nameof(FileRow.WasExported)) { Converter = (IValueConverter)Application.Current.FindResource("ShowWhenTrue") });
        DockPanel.SetDock(tag, Dock.Right);
        return tag;
    }

    private static TextBlock SubLine(string textProperty, string showProperty)
    {
        var line = new TextBlock { Style = (Style)Application.Current.FindResource("SubLine") };
        line.SetBinding(TextBlock.TextProperty, textProperty);
        line.SetBinding(VisibilityProperty, new Binding(showProperty) { Converter = (IValueConverter)Application.Current.FindResource("ShowWhenTrue") });
        return line;
    }

    /// <summary>Shows the row's file's mods in the Mods cell.</summary>
    private void ShowMods()
    {
        if (modsCell is null || DataContext is not FileRow row) return;
        modsCell.Show(row.Entry);
    }

    // ---- the Armory column ----

    /// <summary>The Armory's parts, in the order their presets run, as the column's letters show them.</summary>
    private static readonly ArmoryPart[] ArmoryParts = [ArmoryPart.Divisions, ArmoryPart.Battlegroups, ArmoryPart.Units, ArmoryPart.Weapons];

    /// <summary>The Armory column's letters, when it is shown.</summary>
    private Button[]? armoryLetters;

    /// <summary>
    /// The Armory column: a letter for each part of the Armory (D B U W), lit where the open mod's changes in that
    /// part run on the file, dim where they don't. Each is a button that opens that part's preset on the Rules tab.
    /// </summary>
    private UIElement ArmoryCell()
    {
        var letters = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 3, 7, 3), VerticalAlignment = VerticalAlignment.Center };
        armoryLetters = [.. ArmoryParts.Select(part => new Button
        {
            Style = (Style)FindResource("ArmoryLetter"), Content = ArmoryLetterTexts.Letter(part), Tag = ArmoryAction + part,
            Margin = new Thickness(part == ArmoryParts[0] ? 0 : 2, 0, 0, 0),
        })];
        foreach (Button letter in armoryLetters) letters.Children.Add(letter);
        return letters;
    }

    /// <summary>Lights the letters of the parts with changes for the row's file, and says in each tooltip what it stands for.</summary>
    private void ShowArmory()
    {
        if (armoryLetters is null || DataContext is not FileRow row) return;
        IReadOnlyDictionary<ArmoryPart, int> counts = FileRunner.ArmoryRuleCountsFor(row.Entry);
        for (int at = 0; at < ArmoryParts.Length; at++)
        {
            ArmoryPart part = ArmoryParts[at];
            int count = counts.GetValueOrDefault(part);
            Button letter = armoryLetters[at];
            letter.Tag = ArmoryAction + part;
            letter.IsEnabled = true;
            letter.Opacity = count > 0 ? 1 : 0.35;
            letter.FontWeight = count > 0 ? FontWeights.Bold : FontWeights.Normal;
            if (count > 0) letter.SetResourceReference(Control.ForegroundProperty, "accent");
            else letter.SetResourceReference(Control.ForegroundProperty, "muted");
            letter.ToolTip = count > 0
                ? Texts.Count("Files.Armory.Has.Tip", count, ("part", ArmoryPartTexts.Name(part)))
                : Texts.Get("Files.Armory.None.Tip", ("part", ArmoryPartTexts.Name(part)));
        }
    }

    /// <summary>
    /// td.dir: "Browse..." while the file has no export folder, else the folder's name, ending in "…" when the column is
    /// too narrow for it. The rest is in its right-click menu (see FilesPage.Menus), which its Tag tells apart.
    /// </summary>
    private static UIElement ExportFolderCell()
    {
        var cell = new Grid { Margin = new Thickness(7, 3, 7, 3), VerticalAlignment = VerticalAlignment.Center, Tag = FileColumn.ExportFolder, Background = System.Windows.Media.Brushes.Transparent };
        var browse = new Button { Content = Texts.Get("Files.Row.Browse"), Tag = ChooseFolderAction, ToolTip = Texts.Get("Files.Row.Browse.Tip"), HorizontalAlignment = HorizontalAlignment.Left };
        browse.SetBinding(VisibilityProperty, new Binding(nameof(FileRow.HasNoExportFolder)) { Converter = (IValueConverter)Application.Current.FindResource("ShowWhenTrue") });
        cell.Children.Add(browse);
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetBinding(TextBlock.TextProperty, nameof(FileRow.ExportFolderText));
        name.SetBinding(ToolTipProperty, nameof(FileRow.ExportFolderTip));
        name.SetBinding(VisibilityProperty, new Binding(nameof(FileRow.HasExportFolder)) { Converter = (IValueConverter)Application.Current.FindResource("ShowWhenTrue") });
        cell.Children.Add(name);
        return cell;
    }

    /// <summary>
    /// The Status column: its text; where the run left something to look at (its caution or warning text), the text is
    /// a link that opens Details on the row.
    /// </summary>
    private UIElement StatusCell()
    {
        var status = new TextBlock { Style = (Style)FindResource("FileStatusPlain") };
        status.SetBinding(TextBlock.TextProperty, nameof(FileRow.StatusText));
        var link = new Button { Style = (Style)FindResource("FileStatusLink"), Tag = DetailsAction };
        link.SetBinding(ToolTipProperty, nameof(FileRow.StatusTip));
        // Fix for This WARNO Version…, at the right of the status, where the run found names the game no longer has
        var fix = new Button { Style = (Style)FindResource("FileFixLink"), Tag = FixRemovedAction, Content = Texts.Get("Files.Run.RemovedNames.Fix"), Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(fix, Dock.Right);
        return new DockPanel { LastChildFill = true, Children = { fix, new Grid { Children = { status, link } } } };
    }

    /// <summary>td.acts: "Save anyway" when the result was held back, then the × that removes the row, on the well colour.</summary>
    private UIElement ButtonsCell(FileListModel list)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var saveAnyway = new Button { Content = Texts.Get("Files.SaveAnyway"), Tag = SaveAnywayAction, ToolTip = Texts.Get("Files.Row.SaveAnyway.Tip") };
        // the gap between the buttons is a space, as between two buttons in a line of text
        saveAnyway.SetBinding(MarginProperty, new Binding(nameof(ColumnWidths.ButtonGap)) { Source = list.Columns });
        saveAnyway.SetBinding(VisibilityProperty, new Binding(nameof(FileRow.HasHeldOutput)) { Converter = (IValueConverter)Application.Current.FindResource("ShowWhenTrue") });
        buttons.Children.Add(saveAnyway);
        var remove = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Content = "×", Tag = RemoveAction, ToolTip = Texts.Get("Files.Row.Remove.Tip") };
        System.Windows.Automation.AutomationProperties.SetName(remove, Texts.Get("Files.Row.Remove.Tip"));
        buttons.Children.Add(remove);
        // it stays at the list's right edge while the list scrolls sideways (see ColumnWidths.ButtonsOffset)
        return new Border { Style = (Style)FindResource("FileButtonsCell"), Child = buttons, RenderTransform = list.Columns.ButtonsOffset };
    }
}
