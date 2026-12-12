using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The Source list of the Files and Units tabs: "Choose a Source…" until one is chosen, then the games, the
/// mods under a heading of their own, and "Choose a Game Folder…" for a game Steam did not find. Every list shows the
/// main window's one <see cref="SourceSelection"/>, so choosing in one chooses in all.
/// </summary>
public sealed class SourceChoice : ComboBox
{
    private SourceSelection? selection;

    /// <summary>While the list is being filled, its choice is not a user's.</summary>
    private bool filling;

    /// <summary>Builds the list; <see cref="Selection"/> gives it the sources.</summary>
    public SourceChoice()
    {
        // the app's dropdown look: a style set for ComboBox does not reach a class made from it by itself
        SetResourceReference(StyleProperty, typeof(ComboBox));
        SelectionChanged += Chosen;
        DropDownOpened += (_, _) => selection?.LookAgain();
        // the games are looked for the first time any Source list is shown
        IsVisibleChanged += (_, _) => { if (IsVisible) _ = selection?.LookOnceAsync(); };
        ToolTip = Texts.Get("Units.SourceChoice.Tip");
        Texts.LanguageChanged += Fill;
        SizeChanged += (_, _) => FitNames();
        PreviewMouseWheel += WheelPassesBy;
    }

    /// <summary>
    /// The mouse wheel over the closed list scrolls the page, as over anything else, and never changes the source. A
    /// ComboBox that has keyboard focus takes the wheel as "the next or previous item", and the list keeps focus after
    /// a source is chosen in it: scrolling up over it went back from Steel Division 2 to WARNO, the item above, and read
    /// that game again, with no sign of why.
    /// </summary>
    private void WheelPassesBy(object sender, MouseWheelEventArgs e)
    {
        if (IsDropDownOpen) return;
        e.Handled = true;
        if (VisualTreeHelper.GetParent(this) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
    }

    /// <summary>The room the dropdown's arrow and edges take beside the name shown in the box.</summary>
    private const double ArrowRoom = 30;

    /// <summary>The mods' names in the list, cut short to the box's width (see <see cref="FitNames"/>).</summary>
    private readonly List<TextBlock> modNames = [];

    /// <summary>
    /// The box shows a picture of the item chosen, as wide as the item: it starts at the left, as the text of the other
    /// items does, in place of the middle of the box.
    /// </summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("SelectionBox") is ContentPresenter box) box.HorizontalAlignment = HorizontalAlignment.Left;
    }

    /// <summary>
    /// A mod's name, with its game, no wider than the box: the box shows a picture of the item chosen, so a longer one
    /// ran past the arrow and was cut off with no way to read it. Cut short with "…", it shows whole on hover, and the
    /// box's tooltip names it whole.
    /// </summary>
    private void FitNames()
    {
        double room = Math.Max(40, ActualWidth - ArrowRoom);
        foreach (TextBlock name in modNames) name.MaxWidth = room;
    }

    /// <summary>The box's tooltip: the source chosen, whole, its folder, then what the list is for.</summary>
    private void ShowTip()
    {
        UnitSource? chosen = selection?.Chosen;
        string what = Texts.Get("Units.SourceChoice.Tip");
        ToolTip = chosen is null ? what : (chosen.Mod is null ? chosen.Name : chosen.Name + "  " + chosen.Game.Name) + "\n" + chosen.Folder + "\n" + what;
    }

    /// <summary>
    /// The name of a source about to be chosen again, shown with a reading mark until it is (Reopen Last List reads the
    /// list's files first); null for none.
    /// </summary>
    public string? Coming
    {
        get => coming;
        set
        {
            if (coming == value) return;
            coming = value;
            Fill();
        }
    }
    private string? coming;

    /// <summary>The sources the list shows and chooses from.</summary>
    public SourceSelection? Selection
    {
        get => selection;
        set
        {
            if (selection is not null) selection.Changed -= Fill;
            selection = value;
            if (selection is not null) selection.Changed += Fill;
            Fill();
        }
    }

    /// <summary>
    /// Fills the list: "Choose a Source…" until one is chosen, the games, then their mods under a heading, each mod with
    /// its game dimmed after it; last, "Choose a Game Folder…".
    /// </summary>
    private void Fill()
    {
        filling = true;
        Items.Clear();
        modNames.Clear();
        ShowTip();
        UnitSource? chosen = selection?.Chosen;
        IReadOnlyList<UnitSource> sources = selection?.Sources ?? [];
        // while a source is on its way back (Reopen Last List), its name with a reading mark, in place of "Choose a Source…"
        if (chosen is null) Items.Add(new ComboBoxItem { Content = coming is null ? Texts.Get("Units.ChooseSource") : Texts.Get("Units.ChooseSource.Coming", ("source", coming)), Tag = "none", IsEnabled = false });
        // two installs of one game read the same: each is then told apart by its folder, dimmed after the name as a
        // file's folder is beside another file of its name ("WARNO (WARNO212400\)")
        List<UnitSource> games = [.. sources.Where(source => source.Mod is null)];
        static string KeyOf(UnitSource game) => game.GameFolder.Replace('\\', '/').TrimEnd('/') + "/" + game.Game.Name;
        var names = new Rules.PropertyScans(new Dictionary<string, EasyNdf.Data.ScanInfo>(), [.. games.Select(KeyOf)]);
        string FolderOf(UnitSource game) => names.Folder(KeyOf(game)) is { Length: > 0 } folder ? " " + Rules.PropertyScans.FolderTag(folder) : "";
        foreach (UnitSource game in games)
        {
            string folder = FolderOf(game);
            if (folder == "")
            {
                Items.Add(new ComboBoxItem { Content = game.Name, Tag = game, ToolTip = game.Folder });
                continue;
            }
            var dimmed = new Run(folder);
            dimmed.SetResourceReference(TextElement.ForegroundProperty, "muted");
            var shown = new TextBlock { Inlines = { new Run(game.Name), dimmed }, FontWeight = FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left };
            modNames.Add(shown);
            Items.Add(new ComboBoxItem { Content = shown, Tag = game, ToolTip = game.Folder });
        }
        List<UnitSource> mods = [.. sources.Where(source => source.Mod is not null)];
        if (mods.Count > 0)
        {
            Items.Add(new ComboBoxItem { Content = CategoryHeading(Texts.Get("Units.Mods")), IsEnabled = false });
            // YuriWarnoToolkit's mods under its own heading, after the others
            List<UnitSource> toolkit = [.. mods.Where(mod => mod.Mod!.FromToolkit)];
            foreach (UnitSource mod in mods.Where(mod => !mod.Mod!.FromToolkit).Concat(toolkit))
            {
                if (ReferenceEquals(mod, toolkit.FirstOrDefault()))
                    Items.Add(new ComboBoxItem { Content = CategoryHeading(EasyNdf.Data.Game.GameInstall.ToolkitName), IsEnabled = false });
                // a mod of a game installed twice names which install it is in, as the game's own line does
                UnitSource? install = games.FirstOrDefault(each => each.GameFolder == mod.GameFolder);
                var game = new Run("  " + mod.Game.Name + (install is null ? "" : FolderOf(install)));
                game.SetResourceReference(TextElement.ForegroundProperty, "muted");
                // never bold: the box shows a picture of the chosen item, which the list draws bold while it is chosen
                var name = new TextBlock { Inlines = { new Run(mod.Name), game }, FontWeight = FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
                modNames.Add(name);
                Items.Add(new ComboBoxItem { Content = name, Tag = mod, ToolTip = mod.Folder });
            }
        }
        Items.Add(new ComboBoxItem { Content = Texts.Get("Units.ChooseGameFolder"), Tag = "choose", ToolTip = Texts.Get("Units.ChooseGameFolder.Tip") });
        SelectedItem = chosen is null ? Items[0] : ItemOf(chosen);
        FitNames();
        filling = false;
    }

    private ComboBoxItem? ItemOf(UnitSource source) =>
        Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is UnitSource listed && listed.Key == source.Key);

    private void Chosen(object sender, SelectionChangedEventArgs e)
    {
        if (filling || selection is null || SelectedItem is not ComboBoxItem item) return;
        if (item.Tag is UnitSource source)
        {
            selection.Choose(source);
            return;
        }
        if (item.Tag is "choose")
        {
            // the list goes back to the source chosen, whether or not a folder is picked
            Fill();
            ChooseFolder();
        }
    }

    /// <summary>
    /// "Choose a Game Folder…": for a game Steam did not find. The folder may be the game's, or a mod's in its Mods
    /// folder; the game and its mods are then listed, kept for next time, and the folder picked is chosen.
    /// </summary>
    public async void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Texts.Get("Units.ChooseGameFolder.Title") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || selection is null) return;
        if (await selection.AddFolder(dialog.FolderName)) return;
        // the game's folder without the file mods are made from (a Steam install missing it): say which file, and how to get it back
        string message = Data.Game.GameInstall.MissingBaseZip(dialog.FolderName) is string baseZip
            ? Texts.Get("Units.BaseZipMissing", ("game", Data.Game.GameTitle.OfFolder(GameFolderOfBaseZip(baseZip)).Name), ("file", baseZip))
            : Texts.Get("Units.NotAGameFolder", ("folder", dialog.FolderName));
        await MainView.Of(this).Messages.Tell(message, DialogIcon.Error);
    }

    /// <summary>The game's folder a base.zip path is in: three folders up (Mods\ModData\base.zip).</summary>
    private static string GameFolderOfBaseZip(string baseZip) =>
        System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(baseZip)))!;

    /// <summary>
    /// A category's heading in the list, such as "Mods": its name in the middle, bold and dim, with a dashed line on
    /// each side reaching the list's edges, so it reads as the start of a group rather than something to choose.
    /// </summary>
    private static Grid CategoryHeading(string name)
    {
        var heading = new Grid();
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var text = new TextBlock { Text = name, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 8, 0) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        Grid.SetColumn(text, 1);
        heading.Children.Add(text);
        foreach (int column in new[] { 0, 2 })
        {
            // one pixel row, dashed by a repeating mask: a dashed outline drew its top and bottom edges into one row
            // when the heading sat half a pixel down the list, and the dashes then read as a solid line
            var line = new System.Windows.Shapes.Rectangle
            {
                Height = 1, VerticalAlignment = VerticalAlignment.Center, MinWidth = 12, SnapsToDevicePixels = true,
                OpacityMask = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(5, 0), SpreadMethod = GradientSpreadMethod.Repeat,
                    GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 0.6), new GradientStop(Colors.Transparent, 0.6), new GradientStop(Colors.Transparent, 1) },
                },
            };
            line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "muted");
            Grid.SetColumn(line, column);
            heading.Children.Add(line);
        }
        return heading;
    }
}
