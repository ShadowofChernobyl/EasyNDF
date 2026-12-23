using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data.Divisions;

namespace EasyNdf.App.Units;

/// <summary>
/// The pop-up for a nation the open mod adds, opened beside the Nations list's + (New Nation) or from a mod nation's
/// menu (Edit Nation): its name, code, side and flag. The code is locked once the nation is made, as units and
/// divisions name it by it; New Nation says so under it. A flag is a picture of the user's own (chosen, or dropped on
/// the flag) or a game nation's. Create or Done keeps it, while what is missing is said above them; Cancel, Esc or a
/// click outside leaves it.
/// </summary>
public sealed class NationPopup
{
    /// <summary>The pop-up's width: the table's rows, the flag's with its list and Import…, fit it.</summary>
    private const double Width = 340;

    /// <summary>The size of the game's flags, which a picture of the user's own is made.</summary>
    public const int FlagWidth = 80, FlagHeight = 48;

    /// <summary>The pictures a flag can be made from.</summary>
    private static readonly string[] PictureTypes = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"];

    private readonly FloatingPanel floating;
    private readonly ModNation? editing;
    private readonly IReadOnlySet<string> takenCodes;
    private readonly Action<ModNation, string?> keep;

    private readonly TextBox nameBox = new();
    private readonly TextBox codeBox = new() { Width = 52, CharacterCasing = CharacterCasing.Upper, MaxLength = 4 };
    private readonly ToggleButton nato = new(), pact = new();
    /// <summary>The flag small, 80 × 48 at a button's height with its frame (26), so its row is as tall as the others.</summary>
    private readonly Image flag = new() { Width = 40, Height = 24, Stretch = Stretch.Fill };
    private readonly TextBlock noFlag = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 10 };
    private readonly ComboBox gameFlagChoice = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock problem = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button create = new();

    /// <summary>The picture of the user's own chosen or dropped in this pop-up, not kept yet; null when none was.</summary>
    private string? chosenPicture;

    /// <summary>The flag shown: a picture of the user's own (the one the nation has, or one chosen), or a game nation's by code.</summary>
    private string? ownFlag, gameFlag;

    private string side;

    /// <summary>Opens the pop-up beside an element.</summary>
    /// <param name="at">The element clicked: the pop-up opens at its right.</param>
    /// <param name="modName">The mod the nation is for, under the title.</param>
    /// <param name="editing">The nation to change; null for a new one.</param>
    /// <param name="startSide">A new nation's side at first.</param>
    /// <param name="takenCodes">The codes the game's nations and the mod's others have.</param>
    /// <param name="gameNations">The game's nations, by code and name, for a game flag.</param>
    /// <param name="keep">Create or Done: the nation, and the picture chosen for its flag to keep (null when none was chosen).</param>
    public static void Open(FrameworkElement at, string modName, ModNation? editing, string startSide, IReadOnlySet<string> takenCodes,
        IReadOnlyList<(string Code, string Name)> gameNations, Action<ModNation, string?> keep) =>
        _ = new NationPopup(at, modName, editing, startSide, takenCodes, gameNations, keep);

    private NationPopup(FrameworkElement at, string modName, ModNation? editing, string startSide, IReadOnlySet<string> takenCodes,
        IReadOnlyList<(string Code, string Name)> gameNations, Action<ModNation, string?> keep)
    {
        this.editing = editing;
        this.takenCodes = takenCodes;
        this.keep = keep;
        floating = MainView.Of(at).Floating;
        side = editing?.Side ?? startSide;
        ownFlag = editing?.FlagFile;
        gameFlag = editing?.GameFlag;

        var parts = new StackPanel();
        parts.Children.Add(Title(editing is null ? Texts.Get("Units.Nation.New.Title") : Texts.Get("Units.Nation.Edit.Title"), modName));
        // the four values in one sunken table, as the Unit pane's: names at the left on the panel colour, a line under each row
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fields.ColumnDefinitions.Add(new ColumnDefinition());

        nameBox.Text = editing?.Name ?? "";
        nameBox.ToolTip = Texts.Get("Units.Nation.Name.Tip");
        nameBox.TextChanged += (_, _) => ShowProblem();
        AsDivisionPaneBox(nameBox);
        AddRow(fields, "Units.Nation.Name", nameBox);

        codeBox.Text = editing?.Code ?? "";
        codeBox.TextChanged += (_, _) => ShowProblem();
        AsDivisionPaneBox(codeBox);
        var code = new StackPanel { Orientation = Orientation.Horizontal, Children = { codeBox } };
        if (editing is null)
        {
            codeBox.ToolTip = Texts.Get("Units.Nation.Code.Tip");
            // made once: units and divisions name the nation by its code
            var locked = new TextBlock { Text = Texts.Get("Units.Nation.Code.Locked"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = Texts.Get("Units.Nation.Code.Tip") };
            locked.SetResourceReference(TextBlock.ForegroundProperty, "caution");
            code.Children.Add(locked);
        }
        else
        {
            codeBox.IsReadOnly = true;
            codeBox.ToolTip = Texts.Get("Units.Nation.Code.Kept.Tip");
            codeBox.SetResourceReference(Control.ForegroundProperty, "muted");
        }
        AddRow(fields, "Units.Nation.Code", code);

        AddRow(fields, "Units.Nation.Side", Sides());
        AddRow(fields, "Units.Nation.Flag", Flag(gameNations), lastRow: true);
        var table = new Bevel { Child = fields };
        table.SetResourceReference(Bevel.TopLeftProperty, "lo");
        table.SetResourceReference(Bevel.BottomRightProperty, "hi");
        table.SetResourceReference(Bevel.BackgroundProperty, "well");
        parts.Children.Add(table);

        problem.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        parts.Children.Add(Foot());

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        ShowSide();
        ShowFlag();
        ShowProblem();
        floating.Show(box, at);
        // the keyboard goes to the name, so typing names the nation at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        });
    }

    /// <summary>The title in bold, in the accent colour, and the mod dim under it.</summary>
    private static StackPanel Title(string title, string subtitle)
    {
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 13 };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var sub = new TextBlock { Text = subtitle, FontSize = 11, Margin = new Thickness(0, 0, 0, 7), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { heading, sub } };
    }

    /// <summary>A row of the table: its name dim on the panel colour at the left, the value at the right, a line under it but the last.</summary>
    private static void AddRow(Grid fields, string label, FrameworkElement value, bool lastRow = false)
    {
        int row = fields.RowDefinitions.Count;
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new TextBlock { Text = Texts.Get(label), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var nameCell = new Bevel { Child = name, Padding = new Thickness(7, 0, 7, 0), MinWidth = 52, Edges = new Thickness(0, 0, 1, lastRow ? 0 : 1) };
        nameCell.SetResourceReference(Bevel.BottomRightProperty, "line");
        nameCell.SetResourceReference(Bevel.BackgroundProperty, "panel");
        // every row the same height: a 26-pixel button or box with 3 above and below, and the line under it
        var valueCell = new Bevel { Child = value, Padding = new Thickness(4, 3, 4, 3), Height = lastRow ? 32 : 33, Edges = new Thickness(0, 0, 0, lastRow ? 0 : 1) };
        valueCell.SetResourceReference(Bevel.BottomRightProperty, "line");
        value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(nameCell, row);
        Grid.SetRow(valueCell, row);
        Grid.SetColumn(valueCell, 1);
        fields.Children.Add(nameCell);
        fields.Children.Add(valueCell);
    }

    /// <summary>The app's sunken text box, as the Division pane's (its <see cref="Divisions.EditBox"/>es).</summary>
    private static void AsDivisionPaneBox(TextBox box)
    {
        box.Padding = new Thickness(2, 0, 2, 0);
        box.HorizontalAlignment = double.IsNaN(box.Width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
    }

    /// <summary>NATO and PACT, pressed in as the Armory's side filter.</summary>
    private StackPanel Sides()
    {
        foreach ((ToggleButton button, string code) in new[] { (nato, "NATO"), (pact, "PACT") })
        {
            button.SetResourceReference(FrameworkElement.StyleProperty, "PressedToggle");
            button.Content = UnitNames.Side(code);
            button.Click += (_, _) =>
            {
                side = code;
                ShowSide();
            };
        }
        pact.Margin = new Thickness(-1, 0, 0, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { nato, pact } };
    }

    private void ShowSide()
    {
        nato.IsChecked = side == "NATO";
        pact.IsChecked = side == "PACT";
    }

    /// <summary>The flag small in a frame, which takes a dropped picture; the game's flags and Import… beside it, on one line.</summary>
    private DockPanel Flag(IReadOnlyList<(string Code, string Name)> gameNations)
    {
        noFlag.Text = Texts.Get("Units.Nation.Flag.None");
        noFlag.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var frame = new Bevel { Child = new Grid { Width = 40, Height = 24, Children = { noFlag, flag } }, Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, AllowDrop = true };
        frame.SetResourceReference(Bevel.TopLeftProperty, "line");
        frame.SetResourceReference(Bevel.BottomRightProperty, "line");
        // drawn, so a drop anywhere on it is taken
        frame.SetResourceReference(Bevel.BackgroundProperty, "well");
        frame.ToolTip = Texts.Get("Units.Nation.Flag.Tip", ("width", FlagWidth), ("height", FlagHeight));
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

        var choose = new Button { Content = Texts.Get("Units.Nation.Flag.Choose"), ToolTip = Texts.Get("Units.Nation.Flag.Choose.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        choose.Click += (_, _) => ChoosePicture();
        gameFlagChoice.ToolTip = Texts.Get("Units.Nation.Flag.Game.Tip");
        gameFlagChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Nation.Flag.Game"), Tag = "" });
        foreach ((string code, string name) in gameNations)
        {
            var mark = new NationMark(code, true) { Margin = new Thickness(0, 0, 6, 0) };
            var item = new ComboBoxItem { Tag = code, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } } } };
            TextSearch.SetText(item, name);
            gameFlagChoice.Items.Add(item);
        }
        gameFlagChoice.SelectedIndex = Math.Max(0, gameNations.ToList().FindIndex(nation => nation.Code == gameFlag) + 1);
        gameFlagChoice.SelectionChanged += (_, _) =>
        {
            if ((gameFlagChoice.SelectedItem as ComboBoxItem)?.Tag is not string { Length: > 0 } code) return;
            gameFlag = code;
            ownFlag = null;
            chosenPicture = null;
            ShowFlag();
        };
        // the standard height, not the row's, which the flag makes taller
        choose.VerticalAlignment = VerticalAlignment.Center;
        gameFlagChoice.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(frame, Dock.Left);
        DockPanel.SetDock(choose, Dock.Right);
        return new DockPanel { Children = { frame, choose, gameFlagChoice } };
    }

    /// <summary>The picture file dropped, when it is one picture a flag can be made from; null otherwise.</summary>
    private static string? DroppedPicture(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && PictureTypes.Contains(Path.GetExtension(files[0]).ToLowerInvariant()) ? files[0] : null;

    /// <summary>"Import…": a picture of the user's own, kept when the nation is.</summary>
    private void ChoosePicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Texts.Get("Units.Nation.Flag.Choose.Title"),
            Filter = Texts.Get("Divisions.Pane.Emblem.Picture.Filter") + "|" + string.Join(";", PictureTypes.Select(type => "*" + type)),
        };
        if (dialog.ShowDialog(Window.GetWindow(nameBox)) == true) UsePicture(dialog.FileName);
    }

    private void UsePicture(string file)
    {
        chosenPicture = file;
        ownFlag = file;
        gameFlag = null;
        gameFlagChoice.SelectedIndex = 0;
        ShowFlag();
    }

    /// <summary>The flag in its frame: the picture of the user's own, else the game nation's, else "None".</summary>
    private async void ShowFlag()
    {
        flag.Source = null;
        // a kept picture may have moved into its mod's folder since
        if (ownFlag is string file) flag.Source = ReadPicture(chosenPicture ?? ModFolders.FindPicture(file) ?? file);
        else if (gameFlag is string code && UnitPictureLibrary.Current is { } library && library.FlagSourceOf(code) is string source)
        {
            ImageSource? picture = await library.GetAsync(source, FlagWidth);
            // another flag may be shown by now
            if (gameFlag == code && ownFlag is null) flag.Source = picture;
        }
        noFlag.Visibility = flag.Source is null && ownFlag is null && gameFlag is null ? Visibility.Visible : Visibility.Collapsed;
        ShowProblem();
    }

    /// <summary>A picture file read in full and let go of; null when it cannot be read.</summary>
    private static BitmapSource? ReadPicture(string path)
    {
        try
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            picture.UriSource = new Uri(path);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Create (New Nation) or Done (Edit Nation), then Cancel at its right.</summary>
    private DockPanel Foot()
    {
        create.Content = Texts.Get(editing is null ? "Units.Nation.Create" : "Units.Nation.Done");
        create.SetResourceReference(FrameworkElement.StyleProperty, "GoButton");
        create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => Keep();
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => floating.Close();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(create, Dock.Right);
        // what keeps Create off, at the left of the buttons
        return new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { cancel, create, problem } };
    }

    /// <summary>What keeps the nation from being made, said at the left of Create; "" when nothing does.</summary>
    private string Problem()
    {
        string code = codeBox.Text.Trim();
        if (nameBox.Text.Trim() == "") return Texts.Get("Units.Nation.Problem.Name");
        if (editing is null && !ModNation.IsCode(code)) return Texts.Get("Units.Nation.Problem.Code");
        if (editing is null && takenCodes.Contains(code)) return Texts.Get("Units.Nation.Problem.Taken", ("code", code));
        if (ownFlag is null && gameFlag is null) return Texts.Get("Units.Nation.Problem.Flag");
        if (ownFlag is not null && flag.Source is null) return Texts.Get("Units.Nation.Problem.Picture");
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

    /// <summary>Esc leaves the nation; Enter keeps it when it can be.</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (OpenList.Takes(e)) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            floating.Close();
        }
        else if (e.Key == Key.Enter && e.OriginalSource is not ComboBox)
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>Create or Done: the nation kept, with the picture chosen for its flag.</summary>
    private void Keep()
    {
        if (Problem() != "") return;
        floating.Close();
        var nation = new ModNation
        {
            Code = editing?.Code ?? codeBox.Text.Trim(),
            Name = nameBox.Text.Trim(),
            Side = side,
            FlagFile = chosenPicture is null ? ownFlag : null,
            GameFlag = gameFlag,
        };
        keep(nation, chosenPicture);
    }
}
