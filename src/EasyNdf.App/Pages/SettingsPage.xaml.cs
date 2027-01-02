using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Theming;
using EasyNdf.Data;
using EasyNdf.Data.Themes;
using Microsoft.Win32;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Settings tab (the HTML app's <c>renderSettings</c> and the handlers of its boxes). Each setting is saved as soon
/// as it is changed, under the HTML app's own names, so the app reads it where it is used.
/// </summary>
public partial class SettingsPage : UserControl
{
    /// <summary>Whether the page is filling its boxes, which is not a change.</summary>
    private bool showing;

    private static JsonObject Settings => AppData.Current.Settings;

    /// <summary>Builds the tab, showing the settings as they are.</summary>
    public SettingsPage()
    {
        InitializeComponent();
        ListCategories();
        MarkCategory("Results");
        Show();
        // the Export window changes the Export settings too: the tab shows them as they are now each time it opens
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) Show();
        };
    }

    private MainView View => MainView.Of(this);

    // ---- the categories ----

    /// <summary>
    /// The cards, each by its name: the English name in its Tag, which stays the same whatever language the headings
    /// are shown in.
    /// </summary>
    private IEnumerable<(string Name, FrameworkElement Card)> CardsByName =>
        Cards.Children.OfType<FrameworkElement>().Select(card => ((string)card.Tag, card));

    /// <summary>A card's heading: the text in the heading strip at its top.</summary>
    private static TextBlock HeadingOf(FrameworkElement card) =>
        card is Controls.Bevel { Child: StackPanel { Children: [Controls.Bevel { Child: TextBlock heading }, ..] } } ? heading : new TextBlock();

    /// <summary>The list on the left: a line for each card, in their order, showing the card's heading.</summary>
    private void ListCategories()
    {
        foreach ((string name, FrameworkElement card) in CardsByName)
        {
            // the line shows the heading's text, so it changes with the language
            var title = new TextBlock();
            title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = HeadingOf(card) });
            var line = new System.Windows.Controls.Primitives.ToggleButton
            {
                Style = (Style)FindResource("WikiNavItem"),
                Content = title,
                Tag = name,
            };
            line.Click += (_, _) => ShowCategory(name);
            // as tall as its rows, across the whole width
            card.VerticalAlignment = VerticalAlignment.Top;
            Categories.Children.Add(line);
        }
    }

    /// <summary>Scrolls a category's card to the top of the page.</summary>
    public void ShowCategory(string name)
    {
        if (CardsByName.FirstOrDefault(c => c.Name == name).Card is not FrameworkElement card) return;
        UpdateLayout();
        chosenCategory = name;
        CardScroller.ScrollToVerticalOffset(TopOf(card));
        MarkCategory(name);
    }

    /// <summary>
    /// The category last clicked in the list: at the page's end, where its card cannot reach the top, it stays marked
    /// while it shows, rather than the last card.
    /// </summary>
    private string? chosenCategory;

    /// <summary>Where a card starts on the page, from the page's top.</summary>
    private double TopOf(FrameworkElement card) => card.TranslatePoint(new Point(0, 0), Cards).Y;

    /// <summary>The page scrolled: the list marks the category at the top of what is in view.</summary>
    private void CardsScrolled(object sender, ScrollChangedEventArgs e)
    {
        // a card counts as in view once its heading is within 40 pixels of the top; the last card, once the page is at its end
        var shown = CardsByName.Where(c => c.Card.Visibility == Visibility.Visible).ToList();
        if (shown.Count == 0) return;
        string inView = shown[0].Name;
        foreach ((string name, FrameworkElement card) in shown)
            if (TopOf(card) - CardScroller.VerticalOffset <= 40) inView = name;
        if (CardScroller.VerticalOffset >= CardScroller.ScrollableHeight - 1 && CardScroller.ScrollableHeight > 0)
        {
            inView = shown[^1].Name;
            // the category clicked, scrolled as far as the page goes: still marked while its card shows
            if (shown.FirstOrDefault(c => c.Name == chosenCategory).Card is FrameworkElement clicked
                && TopOf(clicked) - CardScroller.VerticalOffset < CardScroller.ViewportHeight) inView = chosenCategory!;
        }
        else chosenCategory = null;
        MarkCategory(inView);
    }

    // ---- the search box ----

    /// <summary>
    /// The search box: only the settings whose name, note or section holds every word typed are shown, with the sections
    /// that have any, in the page and in the list.
    /// </summary>
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        string[] words = SettingsSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Matches(string text) => words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
        bool anyShown = false;
        foreach ((string name, FrameworkElement card) in CardsByName)
        {
            bool cardShown = false;
            foreach (Controls.SettingRow row in RowsOf(card))
            {
                // the Theme row also holds the Theme Designer… button, so it is found by the designer's words too
                string extra = row == ThemeRow ? " " + Texts.Get("Settings.Designer.SearchWords") : "";
                bool rowShown = Matches(HeadingOf(card).Text + " " + row.Label + " " + row.Note + extra);
                row.Visibility = rowShown ? Visibility.Visible : Visibility.Collapsed;
                cardShown |= rowShown;
            }
            card.Visibility = cardShown ? Visibility.Visible : Visibility.Collapsed;
            foreach (var line in Categories.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Where(l => (string)l.Tag == name))
                line.Visibility = card.Visibility;
            anyShown |= cardShown;
        }
        NoMatch.Visibility = anyShown ? Visibility.Collapsed : Visibility.Visible;
        CardScroller.ScrollToTop();
    }

    /// <summary>Escape in the search box empties it.</summary>
    private void SearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || SettingsSearch.Text == "") return;
        e.Handled = true;
        SettingsSearch.Text = "";
    }

    /// <summary>The setting rows of a card, in each of its setting grids.</summary>
    private static IEnumerable<Controls.SettingRow> RowsOf(FrameworkElement card) =>
        card is Controls.Bevel { Child: StackPanel parts }
            ? parts.Children.OfType<Controls.SettingGrid>().SelectMany(grid => grid.Children.OfType<Controls.SettingRow>())
            : [];

    /// <summary>Marks one category in the list on the left.</summary>
    private void MarkCategory(string name)
    {
        foreach (var line in Categories.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>())
            line.IsChecked = (string)line.Tag == name;
    }

    /// <summary>Shows every setting as it is (the HTML app's <c>renderSettings</c>).</summary>
    public void Show()
    {
        showing = true;
        try
        {
            CapBox.Text = Number("logCap", 500).ToString(System.Globalization.CultureInfo.InvariantCulture);
            CapRow.Note = Texts.Get("Settings.CapRow.Note");
            ShowFonts();
            CapRow.NoteIsWarning = false;
            DecimalsBox.Text = Number("decimals", 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
            DecimalsRow.Note = Texts.Get("Settings.DecimalsRow.Note");
            DecimalsRow.NoteIsWarning = false;
            int firstDeck = Number(EasyNdf.Data.Units.ModUnit.FirstDeckNumberSetting, 0);
            FirstDeckBox.Text = firstDeck > 0 ? firstDeck.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            FirstDeckRow.Note = Texts.Get("Settings.FirstDeckNumber.Note");
            FirstDeckRow.NoteIsWarning = false;
            NamePrefixBox.Text = AppData.Current.NamePrefix;
            NamePrefixRow.Note = Texts.Get("Settings.NamePrefix.Note");
            NamePrefixRow.NoteIsWarning = false;
            foreach (CheckBox toggle in new[] { CommentsSwitch, StampSwitch, WrapSwitch, FolderTreeSwitch, FitSwitch, AssignSwitch, ConfirmSwitch, SessionSwitch, SourceFilesSwitch, PanesScaleSwitch, GuidesSwitch, PairsSwitch,
                AskFolderSwitch, StructureSwitch, ZipSwitch, HoldBackSwitch, WatermarkFirstSwitch, RememberFolderSwitch, BackupSwitch, OpenFolderSwitch, GenerateSwitch, LaunchSwitch, DevModeSwitch, SkipIntroSwitch, LineNumbersSwitch, MinimapSwitch, WordWrapSwitch, ReopenFileSwitch, TooltipsSwitch, WindowSwitch, TreeAllSwitch, ArmoryMarksSwitch,
                ArmoryFileNamesSwitch, ArmoryFiltersSwitch, MoveClashingSwitch, MonitorScalingSwitch, UsageSwitch, LogSwitch, UpdatesSwitch, AskBundledModSwitch, ExportLogSwitch })
                toggle.IsChecked = IsOn((string)toggle.Tag);
            // greyed out until a Preview or Export has written one
            OpenExportLogButton.IsEnabled = Files.ExportLog.FilePath is string exportLog && System.IO.File.Exists(exportLog);
            foreach (ComboBox choice in new[] { LineEndChoice, ScopeChoice, FolderChoice, DuplicateChoice, RemoveUnmodifiedChoice, UndoChoice, ScaleChoice, UsageEveryChoice, LogKeepChoice })
            {
                string current = (string?)Settings[(string)choice.Tag] ?? "";
                choice.SelectedItem = choice.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? choice.Items[0];
            }
            ShowTextSizes();
            ShowThemes();
            ShowLanguages();
            Dialogs.ThemeDesignerWindow.Current?.Designer.Show();
            BevelSwitch.IsChecked = Settings["bevel"]?.GetValue<bool>() ?? true;
            TreadSwitch.IsChecked = Settings["treadScrollbars"]?.GetValue<bool>() ?? true;
            DataNote.Text = AppData.Current.Folders is { } folders
                ? Texts.Get("Settings.DataNote.Folder", ("folder", folders.Root))
                : Texts.Get("Settings.DataNote.InMemory");
        }
        finally { showing = false; }
    }

    /// <summary>
    /// Whether a switch is on. The HTML app's settings that start off are off unless set; the others are on unless set
    /// off (as its <c>settings.x !== false</c>).
    /// </summary>
    /// <summary>Whether a switch's setting is on; a setting not saved yet takes its default.</summary>
    private static bool IsOn(string key) => (Settings[key] ?? SettingsStore.DefaultSettings()[key])?.GetValue<bool>() == true;

    private static int Number(string key, int otherwise) => Settings[key] is JsonValue value && value.TryGetValue(out int number) ? number : otherwise;

    // ---- switches and dropdowns ----

    /// <summary>A switch: its setting (named in its Tag) is saved; what depends on it follows.</summary>
    private async void SwitchClicked(object sender, RoutedEventArgs e)
    {
        if (showing || sender is not CheckBox { Tag: string key } toggle) return;
        // every time the "Edited with EasyNDF" comment is turned off, the user is told what it costs, and can keep it
        if (key == "stamp" && toggle.IsChecked != true
            && !await View.Messages.Confirm(Texts.Get("Settings.StampOff.Ask"), Texts.Get("Settings.StampOff.TurnOff"), DialogIcon.Warning))
        {
            toggle.IsChecked = true;
            return;
        }
        Settings[key] = toggle.IsChecked == true;
        AppData.Current.SaveSettings();
        if (key == "wrapRows") Controls.ListText.ApplySaved();
        // which files each rule set applies to changes: the Files tab works out the mods on each file again
        if (key == "autoAssign") AppData.Current.TellModsChanged();
        // switched on with a source chosen, its files are listed now; either way Add Its Files shows or hides
        if (key == "addSourceFiles") View.FilesTab.SourceFilesSettingChanged();
        View.SettingsChanged(key);
    }

    /// <summary>The File Editor's text sizes, with the one in use chosen (Ctrl+scroll can make it any size from 7 to 36).</summary>
    private void ShowTextSizes()
    {
        // the saved size, as the page is filled before it is inside the main view
        int current = (int)(AppData.Current.Settings["edZoom"]?.GetValue<double>() ?? 12);
        var sizes = new SortedSet<int> { 10, 11, 12, 13, 14, 16, 18, 20, current };
        TextSizeChoice.ItemsSource = sizes.ToList();
        TextSizeChoice.SelectedItem = current;
    }

    private void TextSizeChosen(object sender, SelectionChangedEventArgs e)
    {
        if (showing || TextSizeChoice.SelectedItem is not int size) return;
        View.EditorTab.ChangeTextSize(size);
    }

    /// <summary>
    /// Opens the last Preview's or Export's Export log in the default text editor: it is kept zipped, so it is unzipped
    /// to the temporary folder first, off the window's thread as a large mod's log is large.
    /// </summary>
    private async void OpenExportLogClicked(object sender, RoutedEventArgs e)
    {
        if (Files.ExportLog.FilePath is not string path || !System.IO.File.Exists(path))
        {
            OpenExportLogButton.IsEnabled = false;
            return;
        }
        try
        {
            string text = await Task.Run(Files.ExportLog.Unzipped);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(text) { UseShellExecute = true });
        }
        catch (Exception problem) when (problem is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.IO.InvalidDataException)
        {
            _ = View.Messages.Tell(problem.Message, DialogIcon.Error);
        }
    }

    /// <summary>Open Log Folder: the session logs' folder in File Explorer, made first when no log was kept yet.</summary>
    private void OpenLogFolderClicked(object sender, RoutedEventArgs e)
    {
        if (SessionLog.Folder is not string folder) return;
        try
        {
            System.IO.Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }
        catch (Exception problem) when (problem is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _ = View.Messages.Tell(problem.Message, DialogIcon.Error);
        }
    }

    /// <summary>A dropdown: the value of its choice (in the choice's Tag) is saved under its setting (in its own Tag).</summary>
    private void ChoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (showing || sender is not ComboBox { Tag: string key, SelectedItem: ComboBoxItem { Tag: string value } }) return;
        Settings[key] = value;
        AppData.Current.SaveSettings();
        View.SettingsChanged(key);
    }

    // ---- the two number boxes ----

    /// <summary>Enter in a number box takes the number, as leaving the box does.</summary>
    private void BoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (sender == CapBox) TakeCap();
        else if (sender == FirstDeckBox) TakeFirstDeck();
        else if (sender == NamePrefixBox) TakeNamePrefix();
        else TakeDecimals();
    }

    private void CapLeft(object sender, KeyboardFocusChangedEventArgs e) => TakeCap();

    private void DecimalsLeft(object sender, KeyboardFocusChangedEventArgs e) => TakeDecimals();

    private void FirstDeckLeft(object sender, KeyboardFocusChangedEventArgs e) => TakeFirstDeck();

    private void NamePrefixLeft(object sender, KeyboardFocusChangedEventArgs e) => TakeNamePrefix();

    /// <summary>
    /// "Prefix for new names": 1 to 10 letters and digits, starting with a letter; empty goes back to "EZ". Anything
    /// else is refused and the old prefix kept. Names already made keep theirs.
    /// </summary>
    private void TakeNamePrefix()
    {
        string typed = NamePrefixBox.Text.Trim();
        string before = AppData.Current.NamePrefix;
        if (typed == before) return;
        if (typed != "" && !EasyNdf.Data.Units.ModUnit.IsNamePrefix(typed))
        {
            NamePrefixBox.Text = before;
            NamePrefixRow.Note = Texts.Get("Settings.NamePrefix.Refused");
            NamePrefixRow.NoteIsWarning = true;
            return;
        }
        if (typed == "" || typed == EasyNdf.Data.Units.ModUnit.DefaultNamePrefix) Settings.Remove(EasyNdf.Data.Units.ModUnit.NamePrefixSetting);
        else Settings[EasyNdf.Data.Units.ModUnit.NamePrefixSetting] = typed;
        AppData.Current.SaveSettings();
        Show();
    }

    /// <summary>
    /// "First deck number for new units": a whole number from 1 to 65535 (deck codes keep it in 16 bits), or empty for
    /// none (one after the highest in use); anything else is refused and the old value kept.
    /// </summary>
    private void TakeFirstDeck()
    {
        string typed = FirstDeckBox.Text.Trim().Replace(",", "", StringComparison.Ordinal);
        int before = Number(EasyNdf.Data.Units.ModUnit.FirstDeckNumberSetting, 0);
        string shownBefore = before > 0 ? before.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        if (typed == shownBefore) return;
        if (typed != "" && (!typed.All(char.IsAsciiDigit) || !int.TryParse(typed, out int number) || number < 1 || number > 65535))
        {
            FirstDeckBox.Text = shownBefore;
            FirstDeckRow.Note = Texts.Get("Settings.FirstDeckNumber.Refused");
            FirstDeckRow.NoteIsWarning = true;
            return;
        }
        if (typed == "") Settings.Remove(EasyNdf.Data.Units.ModUnit.FirstDeckNumberSetting);
        else Settings[EasyNdf.Data.Units.ModUnit.FirstDeckNumberSetting] = int.Parse(typed, System.Globalization.CultureInfo.InvariantCulture);
        AppData.Current.SaveSettings();
        Show();
    }

    /// <summary>"Edits listed per rule": a whole number from 0 to 20000; anything else is refused and the old number kept.</summary>
    private void TakeCap()
    {
        string typed = CapBox.Text.Trim();
        int before = Number("logCap", 500);
        if (typed == before.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
        if (typed == "" || !typed.All(char.IsAsciiDigit) || !int.TryParse(typed, out int cap) || cap > 20000)
        {
            CapBox.Text = before.ToString(System.Globalization.CultureInfo.InvariantCulture);
            CapRow.Note = Texts.Get("Settings.CapRow.Refused", ("before", before.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
            CapRow.NoteIsWarning = true;
            return;
        }
        Settings["logCap"] = cap;
        AppData.Current.SaveSettings();
        Show();
    }

    /// <summary>"Decimal places": a whole number of at most two digits, at most 12; empty means 0, no limit.</summary>
    private void TakeDecimals()
    {
        string typed = DecimalsBox.Text.Trim();
        int before = Number("decimals", 0);
        if (typed == before.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
        if (typed != "" && (typed.Length > 2 || !typed.All(char.IsAsciiDigit)))
        {
            DecimalsRow.Note = Texts.Get("Settings.DecimalsRow.Refused");
            DecimalsRow.NoteIsWarning = true;
            DecimalsBox.Text = before.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return;
        }
        Settings["decimals"] = Math.Min(12, typed == "" ? 0 : int.Parse(typed, System.Globalization.CultureInfo.InvariantCulture));
        AppData.Current.SaveSettings();
        Show();
    }

    // ---- appearance ----

    /// <summary>The theme dropdown: Automatic, the built-in themes in the HTML app's order, then the user's own (the HTML app's "Your themes").</summary>
    private void ShowThemes()
    {
        ThemeDesigner.FillThemeChoice(ThemeChoice);
    }

    private void ThemeChosen(object sender, SelectionChangedEventArgs e)
    {
        if (showing || ThemeChoice.SelectedItem is not Rules.ChoiceOption { Value: string id }) return;
        Settings["theme"] = id;
        AppData.Current.SaveSettings();
        ThemeManager.ApplySaved();
        Show();
    }

    /// <summary>
    /// "Theme Designer…": its window, which stays open beside the app while the app is used. Themes it adds, renames or
    /// deletes are shown in the Theme dropdown at once.
    /// </summary>
    private void DesignerClicked(object sender, RoutedEventArgs e)
    {
        var window = Dialogs.ThemeDesignerWindow.Open(Window.GetWindow(this), View.CaptionButtons.Visibility != Visibility.Visible);
        window.Designer.ThemesChanged -= Show;
        window.Designer.ThemesChanged += Show;
    }

    /// <summary>"Fonts...": the Fonts window; the note under the row names the fonts in use afterwards.</summary>
    private async void FontsClicked(object sender, RoutedEventArgs e)
    {
        if (await View.FontWindow.Edit()) ShowFonts();
    }

    /// <summary>The fonts in use, beside the Fonts button, and whether they are the theme's.</summary>
    private void ShowFonts()
    {
        static string Named(bool isCode)
        {
            string chosen = ThemeManager.ChosenFont(isCode);
            return chosen != "" ? chosen : Texts.Get("Settings.FontsRow.ThemeFont", ("font", ThemeManager.ThemeFontName(isCode)));
        }
        FontsValue.Text = Texts.Get("Settings.FontsRow.Note", ("interface", Named(false)), ("code", Named(true)));
    }

    private void BevelClicked(object sender, RoutedEventArgs e)
    {
        if (showing) return;
        Settings["bevel"] = BevelSwitch.IsChecked == true;
        AppData.Current.SaveSettings();
        ThemeManager.ApplySaved();
    }

    private void TreadClicked(object sender, RoutedEventArgs e)
    {
        if (showing) return;
        Settings["treadScrollbars"] = TreadSwitch.IsChecked == true;
        AppData.Current.SaveSettings();
        ThemeManager.ApplySaved();
    }

    /// <summary>"Reset column widths": every column fits itself again.</summary>
    private void ResetColumnsClicked(object sender, RoutedEventArgs e)
    {
        Files.FileListModel files = View.FilesTab.Model;
        bool had = files.HasColumnWidthsByHand;
        files.FitColumnsAgain();
        ColumnsNote.Text = had ? Texts.Get("Settings.ColumnsReset") : Texts.Get("Settings.NothingToReset");
        DataNote.Text = Texts.Get("Settings.ColumnsReset");
    }

    // ---- data ----

    /// <summary>
    /// "Clean Up Mod Files...": the files no mod uses any more (the folders of deleted mods, files no File rule carries,
    /// pictures no mod names), with the room they take, taken away once the user agrees. Nothing is ever cleaned up
    /// without asking.
    /// </summary>
    private async void CleanUpClicked(object sender, RoutedEventArgs e)
    {
        if (ModFolders.Views is not Data.ModFileViews views) return;
        var mods = AppData.Current.Mods.Select(mod => (Stem: AppData.Current.ModStore.FileStemOf(mod), Text: ModFiles.StoredText(mod)))
            .Where(mod => mod.Stem is not null).Select(mod => (mod.Stem!, mod.Text)).ToList();
        Data.ModFileViews.CleanUp found = await Task.Run(() => views.FindUnused(mods));
        if (found.IsEmpty)
        {
            DataNote.Text = Texts.Get("Settings.ModFiles.CleanUp.Nothing");
            return;
        }
        List<string> what = [];
        if (found.Files.Count > 0) what.Add(Texts.Count("Settings.ModFiles.CleanUp.Files", found.Files.Count, ("count", Texts.Number(found.Files.Count))));
        if (found.Folders.Count > 0) what.Add(Texts.Count("Settings.ModFiles.CleanUp.Folders", found.Folders.Count, ("count", Texts.Number(found.Folders.Count))));
        string question = Texts.Get("Settings.ModFiles.CleanUp.Ask", ("what", string.Join(Texts.Get("Settings.ModFiles.CleanUp.And"), what)),
            ("size", Data.FileList.FileStatus.Size(found.Bytes)));
        if (!await View.Messages.Confirm(question, Texts.Get("Settings.ModFiles.CleanUp.Delete"), DialogIcon.Warning)) return;
        await Task.Run(() => views.Remove(found));
        DataNote.Text = Texts.Get("Settings.ModFiles.CleanUp.Done", ("size", Data.FileList.FileStatus.Size(found.Bytes)));
    }

    /// <summary>"Back up all mods": every preset of every mod in one file.</summary>
    /// <summary>Check Now: looks for a newer version at once, and says what it found.</summary>
    private void CheckUpdatesClicked(object sender, RoutedEventArgs e) => Updates.CheckNow();

    /// <summary>Whether a backup is being written.</summary>
    internal bool IsBackingUp => !BackupButton.IsEnabled;

    /// <summary>
    /// "Back Up All Mods": every mod's package in one .zip (<see cref="ModBackup"/>), written in the background: the app stays
    /// in use, the note under the buttons saying how far it is.
    /// </summary>
    private async void BackupClicked(object sender, RoutedEventArgs e)
    {
        int presets = AppData.Current.Mods.Sum(m => m.Presets.Count);
        if (presets == 0)
        {
            DataNote.Text = Texts.Get("Settings.Backup.NoPresets");
            return;
        }
        var dialog = new SaveFileDialog { Title = Texts.Get("Settings.BackUpAllMods"), FileName = "EasyNDF Mods Backup" + ModBackup.Extension, Filter = Texts.Get("Settings.Backup.Filter") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        List<(Data.Mod Mod, bool IsOn)> mods = [.. Mods.ModStack.Ordered.Select(mod => (mod, Mods.ModStack.IsOn(mod)))];
        string path = dialog.FileName;
        Data.ModFileStore store = AppData.Current.ModFileStore;
        string Step(int at) => Texts.Get("Settings.Backup.Working", ("mod", mods[at].Mod.Name), ("number", at + 1), ("count", mods.Count));
        BackupButton.IsEnabled = false;
        using Work.Job job = Work.Start(Step(0));
        var progress = new Progress<int>(at =>
        {
            if (BackupButton.IsEnabled) return;
            DataNote.Text = Step(at);
            job.Rename(Step(at));
        });
        try { await Task.Run(() => ModBackup.Write(path, mods, store, Mods.ModPictures.Read, ((IProgress<int>)progress).Report)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OutOfMemoryException or InvalidOperationException)
        {
            DataNote.Text = "";
            _ = View.Messages.Tell(Texts.Get("Settings.Backup.NotSaved", ("reason", error.Message)), DialogIcon.Error);
            return;
        }
        finally { BackupButton.IsEnabled = true; }
        DataNote.Text = Texts.Get("Settings.Backup.Done", ("mods", Texts.Count("Settings.Backup.Mods", mods.Count)), ("file", Path.GetFileName(path)));
        Notices.Say(DataNote.Text);
        TellLeftOut();
    }

    /// <summary>After a backup: names the mods that are not in it because their files can't be read. They are in no list, so nothing else would say so.</summary>
    private void TellLeftOut()
    {
        List<string> left = [.. AppData.Current.ModStore.Unreadable.Select(file => file.Mod).Distinct()];
        if (left.Count > 0) _ = View.Messages.Tell(Texts.Count("Settings.Backup.LeftOut", left.Count, ("mods", string.Join(", ", left))), DialogIcon.Warning);
    }

    /// <summary>"Restore backup...": the mods in it are added on the Rules tab, as Import mod adds them.</summary>
    private async void RestoreClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Texts.Get("Settings.Restore.Title"), Filter = Texts.Get("Settings.ModFilesAndPackages"), Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        View.ShowTab(View.RulesTabItem);
        await View.RulesTab.ImportModFiles(dialog.FileNames);
    }

    /// <summary>"Reset settings": every setting as at first, the theme too. Mods, rules and files are kept.</summary>
    private async void ResetClicked(object sender, RoutedEventArgs e)
    {
        if (!await View.Messages.Confirm(Texts.Get("Settings.Reset.Ask"), Texts.Get("Settings.ResetSettings"), DialogIcon.Warning)) return;
        AppData.Current.ResetSettings();
        ThemeManager.ApplySaved();
        Text.Texts.UseSaved();
        View.SettingsChanged("");
        Show();
        DataNote.Text = Texts.Get("Settings.Reset.Done");
    }

    /// <summary>
    /// "Reset look and layout": asks first, listing what goes back to its default and what is kept, with a box to delete
    /// the themes the user made too (only when there are some); then the app starts again, as pane sizes and the
    /// window's place are read when it starts.
    /// </summary>
    private async void ResetLookClicked(object sender, RoutedEventArgs e)
    {
        bool hasOwnThemes = AppData.Current.Themes.Themes.Count > 0;
        DialogAnswer answer = await View.Messages.Ask(Texts.Get("Settings.ResetLook.Ask"), new DialogOptions
        {
            Icon = DialogIcon.Warning,
            Ok = Texts.Get("Settings.ResetLook.Go"),
            Extra = ResetLookLists(),
            CheckText = hasOwnThemes ? Texts.Get("Settings.ResetLook.DeleteThemes") : null,
        });
        if (answer.Choice != DialogChoice.Ok) return;
        // the restart closes the app: what closing would lose (unsaved File Editor edits, a rule's changes not yet
        // Done, an export running) is asked about first, as closing the window asks; No leaves everything as it is
        if (!await View.AskBeforeClosing()) return;
        (Application.Current.MainWindow as MainWindow)?.CloseAsked();
        AppData.Current.ResetLook(deleteOwnThemes: hasOwnThemes && answer.IsChecked);
        // the app starts again, as after Clear all data
        Windowing.OpenCopy.MakeWay();
        if (Environment.ProcessPath is string app) Process.Start(app);
        Application.Current.Shutdown();
    }

    /// <summary>The two lists the question shows side by side: what goes back to its default, and what is kept.</summary>
    private static Grid ResetLookLists()
    {
        var lists = new Grid { Margin = new Thickness(0, 6, 0, 4) };
        lists.ColumnDefinitions.Add(new ColumnDefinition());
        lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        lists.ColumnDefinitions.Add(new ColumnDefinition());
        lists.Children.Add(BulletList(Texts.Get("Settings.ResetLook.ResetHeading"), Texts.Get("Settings.ResetLook.ResetList"), column: 0));
        lists.Children.Add(BulletList(Texts.Get("Settings.ResetLook.KeptHeading"), Texts.Get("Settings.ResetLook.KeptList"), column: 2));
        return lists;
    }

    /// <summary>A heading in the accent colour over dim bullet points, one for each line of <paramref name="lines"/>.</summary>
    private static StackPanel BulletList(string heading, string lines, int column)
    {
        var list = new StackPanel { MaxWidth = 270 };
        var title = new TextBlock { Text = heading, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        list.Children.Add(title);
        foreach (string line in lines.Split('\n'))
        {
            // the bullet in a column of its own, so a line that wraps carries on under its text, not under the bullet
            var bullet = new TextBlock { Text = "•", FontSize = 11.5, Width = 12 };
            var text = new TextBlock { Text = line, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            bullet.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            text.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            DockPanel.SetDock(bullet, Dock.Left);
            list.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 2), Children = { bullet, text } });
        }
        Grid.SetColumn(list, column);
        return list;
    }

    /// <summary>
    /// "Clear all data": everything the app has kept is deleted, and the app starts again with the mods it comes with.
    /// Files elsewhere on the disk are not touched.
    /// </summary>
    private async void ClearClicked(object sender, RoutedEventArgs e)
    {
        if (!await View.Messages.Confirm(Texts.Get("Settings.Clear.Ask"), Texts.Get("Settings.Clear.Confirm"), DialogIcon.Warning)) return;
        // the restart closes the app: what closing would lose is asked about first, as for Reset look and layout
        if (!await View.AskBeforeClosing()) return;
        (Application.Current.MainWindow as MainWindow)?.CloseAsked();
        try { AppData.Current.ClearAll(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await View.Messages.Tell(Texts.Get("Settings.Clear.NotAll", ("reason", error.Message)), DialogIcon.Error);
        }
        // the app starts again, as the HTML app reloads its page
        Windowing.OpenCopy.MakeWay();
        if (Environment.ProcessPath is string app) Process.Start(app);
        Application.Current.Shutdown();
    }
}
