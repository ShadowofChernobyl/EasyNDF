using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Text;
using EasyNdf.Data;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// "Maps..." on the launch line, and the Map Mods window it opens beside the Export window: the map mods WARNO's Mod
/// Center would let the user tick with the mod (see <see cref="MapMods"/>), from the local mod folder and the Workshop
/// downloads, with a search box and Select All. The ticked ones start with the mod when the game is launched, and are
/// remembered for each mod folder exported to. Those made for an older version of the game stand last, gray, with the reason.
/// </summary>
public partial class ExportWindow
{
    /// <summary>The gap between the Export window and the Map Mods window, as between the rule popup and its row window.</summary>
    private const double MapsGap = 32;

    /// <summary>How strongly the name of a map mod that can't start is drawn.</summary>
    private const double GrayedOut = 0.5;

    /// <summary>The map mods ticked for the mod exported to (by name), as Done left them.</summary>
    private List<string> chosenMaps = [];

    /// <summary>The mod folder <see cref="chosenMaps"/> was read for.</summary>
    private string? mapsFolder;

    /// <summary>While the Map Mods window is open: the map mods it offers, and the ones ticked there (kept only by Done).</summary>
    private List<MapMod> offeredMaps = [];
    private readonly HashSet<string> tickingMaps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the Map Mods window is open.</summary>
    private bool MapsOpen => MapsBox.Visibility == Visibility.Visible;

    /// <summary>The map mods kept for each mod folder: settings "launchMaps", { folder: [names] }.</summary>
    private static JsonObject KeptMaps()
    {
        JsonObject settings = AppData.Current.Settings;
        if (settings["launchMaps"] is not JsonObject kept) settings["launchMaps"] = kept = [];
        return kept;
    }

    /// <summary>
    /// The launch line's Maps... button: on with Launch ticked (WARNO only), and the line under it says how many map mods
    /// start with the mod. The ticked ones are read again when the files go into another mod.
    /// </summary>
    private void ShowMaps()
    {
        string? folder = generateMod?.Folder;
        if (!string.Equals(folder, mapsFolder, StringComparison.OrdinalIgnoreCase))
        {
            mapsFolder = folder;
            chosenMaps = folder is not null && KeptMaps()[folder] is JsonArray names ? [.. names.Select(name => (string?)name).OfType<string>()] : [];
        }
        bool on = DevTick.IsEnabled;
        MapsButton.IsEnabled = on;
        Controls.OffReason.SetText(MapsButton, generateMod?.IsSteelDivision2 == true ? Texts.Get("Files.Export.Launch.WarnoOnly")
            : on ? null : Texts.Get("Files.Export.Maps.Off"));
        if (!on && MapsOpen) CloseMaps();
        if (on && chosenMaps.Count > 0 && generateMod is not null)
            PipelineHint.Text += " · " + Texts.Count("Files.Export.Maps.With", chosenMaps.Count);
    }

    /// <summary>The map mods to start with the mod, for the export's answer; none when the game is not launched.</summary>
    private List<string> MapsToLaunch(bool launch) => launch && MapsButton.IsEnabled ? [.. chosenMaps] : [];

    /// <summary>Keeps the ticked map mods for the mod folder, with the other settings, on Export.</summary>
    private void SaveMaps()
    {
        if (mapsFolder is null || !DevTick.IsEnabled) return;
        if (chosenMaps.Count == 0) KeptMaps().Remove(mapsFolder);
        else KeptMaps()[mapsFolder] = new JsonArray([.. chosenMaps.Select(name => (JsonNode?)JsonValue.Create(name))]);
    }

    private async void MapsClicked(object sender, RoutedEventArgs e)
    {
        if (generateMod is not GameModFolder mod) return;
        tickingMaps.Clear();
        tickingMaps.UnionWith(chosenMaps);
        MapsSearch.Text = "";
        offeredMaps = [];
        MapsPatternsWarning.Visibility = Visibility.Collapsed;
        MapsList.Children.Clear();
        MapsBox.Visibility = Visibility.Visible;
        PlaceMaps();
        // dozens of mod folders and their Config.ini files are read: in the background
        (offeredMaps, IReadOnlyList<string> loosePatterns) = await Task.Run(() => (MapMods.WithOldFor(mod), MapMods.PatternsUnderGameDecorSets(mod.GameName)));
        if (!MapsOpen) return;
        MapsPatternsWarning.Text = loosePatterns.Count == 0 ? "" : Texts.Get("Files.Export.Maps.LoosePatterns", ("sets", string.Join(", ", loosePatterns)));
        MapsPatternsWarning.Visibility = loosePatterns.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShowMapList();
        MapsSearch.Focus();
    }

    /// <summary>The list as the search box filters it, ticked rows marked, with the count under it.</summary>
    private void ShowMapList()
    {
        string search = MapsSearch.Text.Trim();
        List<MapMod> found = [.. offeredMaps.Where(map => search.Length == 0 || map.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))];
        List<MapMod> shown = [.. found.Where(CanStart)], usable = [.. offeredMaps.Where(CanStart)];
        MapsList.Children.Clear();
        if (usable.Count == 0 || found.Count == 0)
        {
            string text = usable.Count == 0 ? Texts.Get("Files.Export.Maps.None", ("mod", generateMod?.Name ?? "")) : Texts.Get("Files.Export.Maps.NoneFound");
            MapsList.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Note"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 8, 6) });
        }
        foreach (MapMod map in found) MapsList.Children.Add(MapRow(map));
        bool allTicked = shown.Count > 0 && shown.All(map => tickingMaps.Contains(map.Name));
        MapsAllButton.Content = Texts.Get(allTicked ? "Files.Export.Maps.SelectNone" : "Files.Export.Maps.SelectAll");
        MapsAllButton.ToolTip = Texts.Get(allTicked ? "Files.Export.Maps.SelectNone.Tip" : "Files.Export.Maps.SelectAll.Tip");
        MapsAllButton.IsEnabled = shown.Count > 0;
        MapsSummary.Text = Texts.Count("Files.Export.Maps.Summary", usable.Count, ("ticked", usable.Count(map => tickingMaps.Contains(map.Name))));
    }

    private static bool CanStart(MapMod map) => map.Age == MapAge.Current;

    /// <summary>
    /// One map mod: its tick, name, how many maps it has (and a warning when they must be generated again), and where it came from;
    /// a click anywhere on it ticks it. One made for an older version of the game is gray, says so, and can't be ticked.
    /// </summary>
    private Border MapRow(MapMod map)
    {
        bool canStart = CanStart(map), ticked = canStart && tickingMaps.Contains(map.Name);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tick = new CheckBox { Style = (Style)FindResource("Tick"), IsChecked = ticked, IsEnabled = canStart, VerticalAlignment = VerticalAlignment.Center, Focusable = false, IsHitTestVisible = false };
        var text = new StackPanel { Margin = new Thickness(6, 0, 8, 0) };
        text.Children.Add(new TextBlock { Text = map.Name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = canStart ? map.Name : null, Opacity = canStart ? 1 : GrayedOut });
        if (!canStart)
        {
            var why = new TextBlock { Text = Texts.Get(map.Age == MapAge.StopsTheGame ? "Files.Export.Maps.StopsGame" : "Files.Export.Maps.NotLoaded"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            why.SetResourceReference(TextBlock.ForegroundProperty, "warn");
            text.Children.Add(why);
        }
        else if (map.MapCount > 0)
        {
            var count = new TextBlock { Text = Texts.Count("Files.Export.Maps.MapCount", map.MapCount), FontSize = 11.5 };
            count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            text.Children.Add(count);
        }
        if (map.NeedsRegenerating)
        {
            var regenerate = new TextBlock { Text = Texts.Get("Files.Export.Maps.Regenerate"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            regenerate.SetResourceReference(TextBlock.ForegroundProperty, "warn");
            text.Children.Add(regenerate);
        }
        string root = System.IO.Path.GetDirectoryName(map.Folder) ?? map.Folder;
        var source = new TextBlock
        {
            Text = Texts.Get(map.Workshop ? "Files.Export.Maps.Workshop" : "Files.Export.Maps.Local"),
            ToolTip = Texts.Get(map.Workshop ? "Files.Export.Maps.Workshop.Tip" : "Files.Export.Maps.Local.Tip", ("folder", root)),
            FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Opacity = canStart ? 1 : GrayedOut,
        };
        source.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        Grid.SetColumn(text, 1);
        Grid.SetColumn(source, 2);
        grid.Children.Add(tick);
        grid.Children.Add(text);
        grid.Children.Add(source);
        var row = new Border { Child = grid, Padding = new Thickness(8, 4, 8, 4), Background = System.Windows.Media.Brushes.Transparent, Cursor = canStart ? Cursors.Hand : null };
        if (ticked) row.SetResourceReference(Border.BackgroundProperty, "sel");
        row.SetResourceReference(Border.BorderBrushProperty, "line");
        row.BorderThickness = new Thickness(0, 0, 0, 1);
        if (!canStart)
        {
            row.ToolTip = map.ModGenVersion > 0 ? Texts.Get("Files.Export.Maps.Old.Tip", ("version", map.ModGenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))) : Texts.Get("Files.Export.Maps.Old.Tip.NoVersion");
            return row;
        }
        row.MouseLeftButtonUp += (_, _) =>
        {
            if (!tickingMaps.Remove(map.Name)) tickingMaps.Add(map.Name);
            double offset = MapsScroller.VerticalOffset;
            ShowMapList();
            MapsScroller.ScrollToVerticalOffset(offset);
        };
        return row;
    }

    private void MapsSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (MapsOpen) ShowMapList();
    }

    /// <summary>Select All ticks every map mod shown; with all of them ticked it is Select None.</summary>
    private void MapsAllClicked(object sender, RoutedEventArgs e)
    {
        string search = MapsSearch.Text.Trim();
        List<string> shown = [.. offeredMaps.Where(CanStart).Where(map => search.Length == 0 || map.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)).Select(map => map.Name)];
        if (shown.All(tickingMaps.Contains)) tickingMaps.ExceptWith(shown);
        else tickingMaps.UnionWith(shown);
        ShowMapList();
    }

    /// <summary>Done keeps the ticked map mods (in the list's order); those no longer found are dropped.</summary>
    private void MapsDoneClicked(object sender, RoutedEventArgs e)
    {
        chosenMaps = [.. offeredMaps.Where(CanStart).Select(map => map.Name).Where(tickingMaps.Contains)];
        CloseMaps();
        ShowPipeline();
    }

    private void MapsCancelClicked(object sender, RoutedEventArgs e) => CloseMaps();

    /// <summary>Closes the Map Mods window; the Export window goes back to the middle.</summary>
    private void CloseMaps()
    {
        MapsBox.Visibility = Visibility.Collapsed;
        MapsList.Children.Clear();
        offeredMaps = [];
        Box.HorizontalAlignment = HorizontalAlignment.Center;
        Box.Margin = new Thickness();
        MapsButton.Focus();
    }

    /// <summary>
    /// The two windows side by side in the middle, 32 pixels apart; when the app is too narrow for both, the Map Mods
    /// window keeps 10 pixels from the right edge and covers part of the Export window.
    /// </summary>
    private void PlaceMaps()
    {
        if (!MapsOpen) return;
        double width = Backdrop.ActualWidth, box = Box.Width, maps = MapsBox.Width;
        double left = Math.Max(10, (width - (box + MapsGap + maps)) / 2);
        Box.HorizontalAlignment = HorizontalAlignment.Left;
        Box.Margin = new Thickness(left, 0, 0, 0);
        MapsBox.Margin = new Thickness(Math.Max(10, Math.Min(left + box + MapsGap, width - maps - 10)), 0, 0, 0);
        MapsBox.MaxHeight = Backdrop.ActualHeight * 0.96;
    }

    /// <summary>Esc and Enter while the Map Mods window is open: Cancel and Done there. True when handled.</summary>
    private bool MapsKey(Key key)
    {
        if (!MapsOpen) return false;
        if (key == Key.Escape) CloseMaps();
        else if (key == Key.Enter) MapsDoneClicked(this, new RoutedEventArgs());
        else return false;
        return true;
    }
}
