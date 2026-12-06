using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text.Json.Nodes;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.Game;
using EasyNdf.Engine.Export;

namespace EasyNdf.App.Dialogs;

/// <summary>What a mod's Properties were left at by OK: its name, its game, its Armory order and its watermark.</summary>
/// <param name="Name">The name typed, trimmed.</param>
/// <param name="Game">The game chosen.</param>
/// <param name="ArmoryFirst">Whether its Armory changes run before its rule sets (<see cref="Mod.ArmoryFirst"/>).</param>
/// <param name="Watermark">Its watermark as the Watermark tab left it.</param>
public sealed record ModProperties(string Name, GameTitle Game, bool ArmoryFirst, ModWatermark Watermark);

/// <summary>
/// A mod's Properties, on two tabs. General: its name, its game and whether its Armory changes run before its rule sets.
/// Watermark: its watermark, as the Watermark window shows it. OK gives back what both tabs were left at; Cancel, ×,
/// Escape or a click outside give nothing back.
/// </summary>
public partial class ModPropertiesWindow : UserControl
{
    private TaskCompletionSource<ModProperties?>? answer;
    private Mod? mod;
    private bool showing;

    /// <summary>Builds the window, closed.</summary>
    public ModPropertiesWindow()
    {
        InitializeComponent();
        PreviewKeyDown += KeyPressed;
        Backdrop.SizeChanged += (_, _) => DialogFit.Keep(Box, Backdrop, 416);
    }

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>The app's version, which the "Edited with EasyNDF" line names (set by the main view).</summary>
    public string AppVersion { get; set; } = "";

    /// <summary>Opens the window on a mod, on its General tab; answers what OK kept, or null for Cancel.</summary>
    /// <param name="mod">The mod.</param>
    public Task<ModProperties?> Edit(Mod mod)
    {
        answer?.TrySetResult(null);
        answer = new TaskCompletionSource<ModProperties?>();
        this.mod = mod;
        Title.Text = Texts.Get("Rules.Properties.Title", ("mod", mod.Name));
        NameLabel.Text = Texts.WithColon(Texts.Get("Rules.Properties.Name"));
        GameLabel.Text = Texts.WithColon(Texts.Get("Rules.Properties.Game"));
        NameBox.Text = mod.Name;
        GameChoice.ItemsSource = GameTitle.All.Select(game => game.Name).ToList();
        GameChoice.SelectedIndex = Math.Max(0, GameTitle.All.ToList().IndexOf(mod.Game));
        AuthorLabel.Text = Texts.WithColon(Texts.Get("Rules.Watermark.Author"));
        VersionLabel.Text = Texts.WithColon(Texts.Get("Rules.Watermark.ModVersion"));
        GameVersionLabel.Text = Texts.WithColon(Texts.Get("Rules.Watermark.GameVersion"));
        ModWatermark mark = WatermarkWindow.WatermarkOf(mod);
        showing = true;
        ArmoryFirstSwitch.IsChecked = mod.ArmoryFirst;
        MarkSwitch.IsChecked = mark.On;
        AuthorBox.Text = mark.Author;
        VersionBox.Text = mark.Version;
        GameVersionBox.Text = mark.Game;
        AskTick.IsChecked = mark.Ask;
        showing = false;
        Sheets.SelectedItem = GeneralTab;
        DrawOrder();
        DrawMark();
        Visibility = Visibility.Visible;
        DialogFit.Keep(Box, Backdrop, 416);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, EvenHeights);
        Dispatcher.BeginInvoke(() => { NameBox.Focus(); NameBox.SelectAll(); });
        return answer.Task;
    }

    /// <summary>
    /// Both tabs as tall as the taller, as in Windows' Properties windows, so the window keeps its size when the tab
    /// changes. Measured each time it opens: the texts' language and the interface size change the heights.
    /// </summary>
    private void EvenHeights()
    {
        double width = GeneralPage.ActualWidth;
        if (width <= 0) return;
        GeneralPage.MinHeight = WatermarkPage.MinHeight = 0;
        GeneralPage.Measure(new Size(width, double.PositiveInfinity));
        WatermarkPage.Measure(new Size(width, double.PositiveInfinity));
        GeneralPage.MinHeight = WatermarkPage.MinHeight = Math.Max(GeneralPage.DesiredSize.Height, WatermarkPage.DesiredSize.Height);
    }

    /// <summary>Closes the window without keeping the changes, as Cancel does.</summary>
    public void Cancel() => Close(null);

    /// <summary>For the UI checks: switches the Armory order on or off and clicks OK.</summary>
    internal void SetArmoryFirstAndOk(bool on)
    {
        ArmoryFirstSwitch.IsChecked = on;
        OkClicked(this, new RoutedEventArgs());
    }

    /// <summary>The watermark as the Watermark tab shows it.</summary>
    private ModWatermark Mark() => ModWatermark.FromJson(new JsonObject
    {
        ["on"] = MarkSwitch.IsChecked == true,
        ["author"] = AuthorBox.Text,
        ["ver"] = VersionBox.Text,
        ["game"] = GameVersionBox.Text,
        ["ask"] = AskTick.IsChecked == true,
    });

    /// <summary>Which runs first, as the switch says: the Armory's changes or the rule sets.</summary>
    private void DrawOrder()
    {
        bool armoryFirst = ArmoryFirstSwitch.IsChecked == true;
        string armory = Texts.Get("Rules.Properties.Order.Armory"), ruleSets = Texts.Get("Rules.Properties.Order.RuleSets");
        FirstText.Text = armoryFirst ? armory : ruleSets;
        SecondText.Text = armoryFirst ? ruleSets : armory;
        // the Armory's box in the accent colour, wherever it is
        Paint(FirstBox, FirstText, armory: armoryFirst);
        Paint(SecondBox, SecondText, armory: !armoryFirst);
        OrderNote.Text = Texts.Get(armoryFirst ? "Rules.Properties.Order.ArmoryFirstNote" : "Rules.Properties.Order.OldNote");
    }

    private static void Paint(Border box, TextBlock text, bool armory)
    {
        box.SetResourceReference(Border.BorderBrushProperty, armory ? "accent" : "line");
        text.SetResourceReference(TextBlock.ForegroundProperty, armory ? "accent" : "ink");
    }

    /// <summary>
    /// The Watermark tab as the Watermark window shows it: the boxes can be used only while it is on, and the preview has
    /// only the lines an export would write.
    /// </summary>
    private void DrawMark()
    {
        if (mod is null) return;
        ModWatermark values = Mark();
        AuthorBox.IsEnabled = VersionBox.IsEnabled = GameVersionBox.IsEnabled = AskTick.IsEnabled = values.On;
        var lines = new List<string>();
        if (AppData.Current.Settings["stamp"]?.GetValue<bool>() != false) lines.Add("// Edited with EasyNDF " + AppVersion);
        string name = NameBox.Text.Trim() is { Length: > 0 } typed ? typed : mod.Name;
        if (values.On) lines.Add("// Mod: " + ExportFinishing.WatermarkLine(name, new Watermark(true, values.Author, values.Version, values.Game)));
        Preview.Text = string.Join("\n", lines);
        PreviewBox.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OrderChanged(object sender, RoutedEventArgs e) => DrawOrder();

    private void MarkChanged(object sender, RoutedEventArgs e)
    {
        if (!showing) DrawMark();
    }

    private void OkClicked(object sender, RoutedEventArgs e)
    {
        GameTitle game = GameTitle.All.ElementAtOrDefault(GameChoice.SelectedIndex) ?? GameTitle.Warno;
        Close(new ModProperties(NameBox.Text.Trim(), game, ArmoryFirstSwitch.IsChecked == true, Mark()));
    }

    private void CancelClicked(object sender, RoutedEventArgs e) => Close(null);

    private void Close(ModProperties? kept)
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        answer?.TrySetResult(kept);
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(null); }
        else if (e.Key == Key.Enter && e.OriginalSource is TextBox) { e.Handled = true; OkClicked(this, e); }
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Backdrop)) Close(null);
    }

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
