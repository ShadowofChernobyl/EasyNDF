using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.App.Controls;
using EasyNdf.App.Models;
using EasyNdf.App.Text;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;
using EasyNdf.Data.Models.Fbx;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The 3D Model panel for an infantry squad: the squad's soldier models as a list of its own, changed one model at a
/// time. At the left, the Models tab lists them in order (soldier 1 to N each always use the model of their number,
/// N set under the list, see <see cref="OwnModel.SquadUnique"/>), the far-away model last (Low), and the selected
/// model's parts under them; the Checks tab has the checks. At the right, the game's squads as cards on top, and
/// the models of the one picked under them: + on a model, ← Add or a drag onto the left list adds it at the end. One
/// model is selected at a time, on either side, and the 3D view shows it; the Squad switch under it shows them all
/// standing together. Each model has a small picture, drawn once and kept for the session.
/// </summary>
public partial class OwnModelPanel
{
    /// <summary>A model of the squad's list: its descriptor ("Modele_AeroRifles_US_02") and the unit it came from, null for the squad's own.</summary>
    private sealed record SquadEntry(string Model, string? From);

    /// <summary>Which list the selected model is in.</summary>
    private enum SquadSide { Left, Right }

    /// <summary>The selection's index for the far-away model.</summary>
    private const int LowIndex = -1;

    /// <summary>The most soldier models the game picks from (its selectors' surrogates stop at TacticDepiction_10_Surrogates).</summary>
    private const int MostSquadModels = 10;

    private bool squadMode;
    private Task<SquadModelLibrary?>? squadLibrary;
    private readonly List<SquadEntry> squadModels = [];
    private SquadEntry? squadLow;
    private int squadUnique;

    /// <summary>The squad's own list as the game has it, to tell whether it was changed.</summary>
    private SquadModelList? squadOwn;

    /// <summary>The model the unit has when the window opens, read once the panel knows it is a squad.</summary>
    private OwnModel? opened;

    /// <summary>The unit picked at the right, and its models; null before one is picked.</summary>
    private Unit? squadSource;
    private SquadModelList? squadSourceList;

    private SquadSide squadSide = SquadSide.Left;
    private int squadIndex;
    private bool squadView;

    /// <summary>The models read, by descriptor (null for one that can't be read), for the view and the checks.</summary>
    private readonly Dictionary<string, (ModelMesh Mesh, List<MaterialPictures> Pictures)?> squadRead = new(StringComparer.Ordinal);

    /// <summary>The models' small pictures, by game folder and descriptor, kept while the app runs.</summary>
    private static readonly Dictionary<string, ImageSource?> SquadPictures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Counts the selections: a slow model's read, finishing after another was selected, is not shown.</summary>
    private int squadShowing;

    /// <summary>Where the heights the grips leave are kept.</summary>
    private const string SquadListHeightKey = "ownModelSquadListHeight", SquadCardsHeightKey = "ownModelSquadCardsHeight";

    /// <summary>Whether the panel shows a squad's list of models: the window is narrower then.</summary>
    public bool IsSquad => squadMode;

    /// <summary>Raised when the panel starts or stops showing a squad's list.</summary>
    public event Action? SquadModeChanged;

    /// <summary>The squad's name in the captions: the unit's own (a duplicate's, not the unit it was copied from).</summary>
    private string SquadName => unitName ?? copied?.Name ?? "";

    private string GameFolder => source?.GameFolder ?? "";

    // ---- starting and stopping ----

    /// <summary>Shows the squad's list, once the panel knows the unit is a squad: its own list, or the one it was given.</summary>
    private void EnterSquad()
    {
        if (squadMode || source is null || copied?.Look?.Depiction is not string key) return;
        squadMode = true;
        UnitSource from = source;
        squadLibrary = Task.Run(() =>
        {
            try { return SquadModelLibrary.Open(from); }
            catch (Exception problem) when (problem is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException)
            {
                SessionLog.Write("Error", problem.ToString());
                return (SquadModelLibrary?)null;
            }
        });
        squadModels.Clear();
        squadLow = null;
        squadSource = null;
        squadSourceList = null;
        squadSide = SquadSide.Left;
        squadIndex = 0;
        squadView = false;
        SquadViewSwitch.IsChecked = false;
        squadRead.Clear();
        LeftDock.Visibility = Visibility.Collapsed;
        SquadTabs.Visibility = Visibility.Visible;
        SquadTabs.SelectedIndex = 0;
        CardsGrip.Visibility = SourceHeading.Visibility = SourceBox.Visibility = AddButton.Visibility = SquadViewSwitch.Visibility = TPoseSwitch.Visibility = UniqueRow.Visibility = Visibility.Visible;
        ImportButton.Visibility = Visibility.Collapsed;
        LevelSwitch.Visibility = CheckFixes.Visibility = Visibility.Collapsed;
        SourceTitle.Text = Texts.Get("Units.OwnModel.Squad.PickUnit");
        SourceList.Children.Clear();
        CardsRow.Height = GridLength.Auto;
        SourceRow.Height = new GridLength(1, GridUnitType.Star);
        SquadListGrip.Target = SquadListBox;
        SquadListGrip.HeightChosen -= ChooseSquadListHeight;
        SquadListGrip.HeightChosen += ChooseSquadListHeight;
        SquadListGrip.HeightSettled -= KeepSquadListHeight;
        SquadListGrip.HeightSettled += KeepSquadListHeight;
        CardsGrip.Target = CardsBox;
        CardsGrip.HeightChosen -= ChooseCardsHeight;
        CardsGrip.HeightChosen += ChooseCardsHeight;
        CardsGrip.HeightSettled -= KeepCardsHeight;
        CardsGrip.HeightSettled += KeepCardsHeight;
        heightsPlaced = false;
        placeTries = 0;
        Dispatcher.BeginInvoke(PlaceSquadHeights, System.Windows.Threading.DispatcherPriority.Loaded);
        SquadModeChanged?.Invoke();
        _ = LoadSquadList(key);
    }

    /// <summary>Back to the panel as it is for a vehicle, when the window closes or opens for another unit.</summary>
    private void ExitSquad()
    {
        if (!squadMode) return;
        squadMode = false;
        squadShowing++;
        squadLibrary?.ContinueWith(task => task.Result?.Dispose(), TaskScheduler.Default);
        squadLibrary = null;
        squadRead.Clear();
        StopPictures();
        StopMoving();
        squadScene = null;
        squadPose = null;
        LeftDock.Visibility = Visibility.Visible;
        SquadTabs.Visibility = Visibility.Collapsed;
        CardsGrip.Visibility = SourceHeading.Visibility = SourceBox.Visibility = AddButton.Visibility = SquadViewSwitch.Visibility = TPoseSwitch.Visibility = UniqueRow.Visibility = Visibility.Collapsed;
        ImportButton.Visibility = Visibility.Visible;
        LevelSwitch.Visibility = Visibility.Visible;
        CardsBox.Height = double.NaN;
        CardsRow.Height = new GridLength(1, GridUnitType.Star);
        SourceRow.Height = GridLength.Auto;
        CaptionHost.Height = double.NaN;
        SquadModeChanged?.Invoke();
    }

    /// <summary>Reads the squad's own list, and starts from the list it was given, or from its own.</summary>
    private async Task LoadSquadList(string key)
    {
        int attempt = reading;
        SquadModelLibrary? library = squadLibrary is null ? null : await squadLibrary;
        SquadModelList? own = library is null ? null : await Task.Run(() => library.ListOf(key));
        // a squad given another squad's soldiers whole starts from that squad's list
        SquadModelList? whole = opened is { IsSquadList: false, ModelOfKey: string theirs } && library is not null ? await Task.Run(() => library.ListOf(theirs)) : null;
        if (attempt != reading || !squadMode) return;
        squadOwn = own;
        squadModels.Clear();
        if (opened is { IsSquadList: true } given)
        {
            for (int i = 0; i < given.SquadModels.Count; i++) squadModels.Add(new SquadEntry(given.SquadModels[i], i < given.SquadFrom.Count ? given.SquadFrom[i] : null));
            squadLow = given.SquadLow is string low ? new SquadEntry(low, given.SquadLowFrom) : own?.Low is string ownLow ? new SquadEntry(ownLow, null) : null;
            squadUnique = given.SquadUnique;
        }
        else if (whole is not null)
        {
            string? name = opened?.ModelOfName;
            squadModels.AddRange(whole.High.Select(model => new SquadEntry(model, name)));
            squadLow = whole.Low is string low ? new SquadEntry(low, name) : null;
            squadUnique = whole.Unique;
        }
        else if (own is not null)
        {
            squadModels.AddRange(own.High.Select(model => new SquadEntry(model, null)));
            squadLow = own.Low is string low ? new SquadEntry(low, null) : null;
            squadUnique = own.Unique;
        }
        squadSide = SquadSide.Left;
        squadIndex = 0;
        squadUndo.Clear();
        squadRedo.Clear();
        restoring = true;
        UniqueBox.Text = squadUnique.ToString(Texts.Catalog.Culture);
        restoring = false;
        ShowAll();
        _ = ReadSquadModels();
    }

    /// <summary>Reads every model of the list in the background, one at a time, for their pictures and checks.</summary>
    private async Task ReadSquadModels()
    {
        List<string> wanted = [.. squadModels.Select(entry => entry.Model).Concat(squadLow is null ? [] : [squadLow.Model]).Distinct()];
        foreach (string model in wanted)
            if (await ReadSquadModel(model) is null && !squadMode) return;
        if (squadMode) ShowAll();
    }

    /// <summary>A model, read once; null when it can't be read or the panel moved on.</summary>
    private async Task<(ModelMesh Mesh, List<MaterialPictures> Pictures)?> ReadSquadModel(string model)
    {
        if (squadRead.TryGetValue(model, out var known)) return known;
        SquadModelLibrary? library = squadLibrary is null ? null : await squadLibrary;
        if (library is null || !squadMode) return null;
        var read = await Task.Run(() => library.Read(model));
        if (!squadMode) return null;
        squadRead[model] = read;
        QueuePicture(model);
        return read;
    }

    // ---- what the window asks ----

    /// <summary>
    /// The choice as text, to tell whether it changed since a moment: the squad's list and far-away model, or the
    /// model chosen (the unit's own, a game unit's, or a file of the user's own).
    /// </summary>
    public string ChoiceKey => squadMode
        ? "squad\n" + string.Join("\n", squadModels.Select(entry => entry.Model)) + "\nlow " + squadLow?.Model + "\nunique " + squadUnique
        : "model\n" + own + "\n" + picked?.File + "\n" + gameUnit?.Descriptor + "\n" + midFile + "\n" + lowFile + "\n" + gameMid + "\n" + gameLow;

    /// <summary>Whether the list differs from the squad's own as the game has it.</summary>
    private bool SquadChanged =>
        squadOwn is null ? squadModels.Count > 0
            : !squadModels.Select(entry => entry.Model).SequenceEqual(squadOwn.High) || squadLow?.Model != squadOwn.Low || squadUnique != squadOwn.Unique;

    /// <summary>The list as the unit keeps it; null when it is the squad's own.</summary>
    private OwnModel? KeepSquad(string descriptor)
    {
        if (!SquadChanged || SquadBlocks || copied?.Look?.Depiction is not string ownKey || squadLow is null) return null;
        return new OwnModel
        {
            Key = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix), CopiedKey = ownKey, Kind = OwnModel.SquadKind,
            SquadModels = [.. squadModels.Select(entry => entry.Model)], SquadFrom = [.. squadModels.Select(entry => entry.From)],
            SquadLow = squadLow.Model, SquadLowFrom = squadLow.From, SquadUnique = squadUnique,
        };
    }

    private bool SquadBlocks => squadModels.Count == 0 || squadLow is null || SquadChecks().Any(check => check.Level == CheckLevel.Problem);

    // ---- showing ----

    private void ShowSquad()
    {
        ShowSquadList();
        ShowSourceList();
        ShowParts();
        ShowChecks();
        ShowSquadModel();
    }

    private void ShowSquadList()
    {
        SquadList.Children.Clear();
        for (int i = 0; i < squadModels.Count; i++) SquadList.Children.Add(SquadRow(squadModels[i], i, SquadSide.Left));
        if (squadLow is not null) SquadList.Children.Add(SquadRow(squadLow, LowIndex, SquadSide.Left));
        SquadCountText.Text = Texts.Number(squadModels.Count);
        RemeasureSquadTabs();
    }

    private void ShowSourceList()
    {
        SourceList.Children.Clear();
        AddButton.IsEnabled = squadSide == SquadSide.Right && squadSourceList is not null;
        if (squadSource is null) return;
        SourceTitle.Text = Texts.Get("Units.OwnModel.Squad.SourceTitle", ("unit", squadSource.Name));
        if (squadSourceList is null)
        {
            SourceList.Children.Add(new TextBlock { Text = Texts.Get("Units.OwnModel.Squad.NoList"), Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("muted") });
            return;
        }
        for (int i = 0; i < squadSourceList.High.Count; i++) SourceList.Children.Add(SquadRow(new SquadEntry(squadSourceList.High[i], null), i, SquadSide.Right));
        if (squadSourceList.Low is string low) SourceList.Children.Add(SquadRow(new SquadEntry(low, null), LowIndex, SquadSide.Right));
    }

    /// <summary>
    /// A model's row: its small picture, "Model 3" (or "Far away" with its Low tag) and where it came from, its
    /// descriptor under; × at the left (+ at the right) shows under the mouse.
    /// </summary>
    private FrameworkElement SquadRow(SquadEntry entry, int index, SquadSide side)
    {
        bool low = index == LowIndex;
        var grid = new Grid { Margin = new Thickness(4, 3, 4, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        var picture = new Border { Width = 30, Height = 45, BorderThickness = new Thickness(1), Child = new Image { Source = PictureOf(entry.Model), Stretch = Stretch.UniformToFill } };
        picture.SetResourceReference(Border.BorderBrushProperty, "lo");
        picture.SetResourceReference(Border.BackgroundProperty, "well");
        grid.Children.Add(picture);
        var text = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        name.Inlines.Add(new System.Windows.Documents.Run(low ? Texts.Get("Units.OwnModel.Squad.Low") : Texts.Get("Units.OwnModel.Squad.Model", ("number", index + 1))));
        if (low)
        {
            var tag = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(6, 0, 0, 0),
                Child = new TextBlock { Text = Texts.Get("Units.OwnModel.Squad.LowTag"), FontSize = 11 } };
            tag.SetResourceReference(Border.BorderBrushProperty, "caution");
            ((TextBlock)tag.Child).SetResourceReference(TextBlock.ForegroundProperty, "caution");
            name.Inlines.Add(new System.Windows.Documents.InlineUIContainer(tag) { BaselineAlignment = BaselineAlignment.Center });
        }
        if (entry.From is string from)
        {
            var came = new System.Windows.Documents.Run(" " + Texts.Get("Units.OwnModel.Squad.From", ("unit", from)));
            came.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "caution");
            name.Inlines.Add(came);
        }
        text.Children.Add(name);
        var code = new TextBlock { Text = entry.Model, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        code.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        text.Children.Add(code);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        // the left's × takes a model off (never the far-away one: the squad needs one); the right's + adds it
        Button? action = null;
        if (side == SquadSide.Right || !low)
        {
            action = new Button { Content = side == SquadSide.Left ? "×" : "+", Style = (Style)FindResource("IconButton"), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Texts.Get(side == SquadSide.Left ? "Units.OwnModel.Squad.Remove.Tip" : "Units.OwnModel.Squad.AddOne.Tip"), Visibility = Visibility.Hidden };
            action.Click += (_, _) =>
            {
                if (side == SquadSide.Left) RemoveSquadModel(index);
                else AddFromSource(index);
            };
            Grid.SetColumn(action, 2);
            grid.Children.Add(action);
        }
        bool selected = squadSide == side && squadIndex == index;
        var row = new Border { Child = grid, BorderThickness = new Thickness(0, low ? 1 : 0, 0, 1),
            Background = Brushes.Transparent, Tag = index, ToolTip = low ? Texts.Get("Units.OwnModel.Squad.Low.Tip") : null };
        row.SetResourceReference(Border.BorderBrushProperty, "line");
        if (selected)
        {
            row.SetResourceReference(Border.BackgroundProperty, "sel");
            // the accent line at its left marks the one selected
            grid.Margin = new Thickness(2, 3, 4, 3);
            var marker = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-2, -3, 0, -3) };
            marker.SetResourceReference(Border.BackgroundProperty, "accent");
            grid.Children.Add(marker);
        }
        row.MouseEnter += (_, _) => { if (action is not null) action.Visibility = Visibility.Visible; };
        row.MouseLeave += (_, _) => { if (action is not null) action.Visibility = Visibility.Hidden; };
        row.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject at && FindButton(at) is not null) return;
            SelectSquad(side, index);
            if (side == SquadSide.Left)
            {
                SquadList.Focus();
                if (!low) StartReorder(row, index, e);
            }
            else sourcePress = (row, index, e.GetPosition(this));
            e.Handled = true;
        };
        if (side == SquadSide.Right)
        {
            row.MouseMove += (_, e) =>
            {
                // by its place: the row pressed is drawn again as it is selected
                if (e.LeftButton != MouseButtonState.Pressed || sourcePress is not var (_, at, start) || at != index) return;
                Point now = e.GetPosition(this);
                if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                sourcePress = null;
                DragDrop.DoDragDrop(row, new DataObject(SquadDragFormat, at), DragDropEffects.Copy);
            };
            row.MouseLeftButtonUp += (_, _) => sourcePress = null;
        }
        else
        {
            row.MouseRightButtonUp += (_, e) =>
            {
                SelectSquad(SquadSide.Left, index);
                // on the list: the row itself is drawn again as it is selected
                Menus.Show(SquadList, [
                    new MenuChoice(Texts.Get("Units.OwnModel.Squad.SetLow"), () => SetAsLow(index), IsEnabled: !low),
                    new MenuChoice(Texts.Get("Units.OwnModel.Squad.Remove"), () => RemoveSquadModel(index), IsEnabled: !low && squadModels.Count > 1),
                ]);
                e.Handled = true;
            };
        }
        return row;
    }

    private static Button? FindButton(DependencyObject at)
    {
        for (DependencyObject? each = at; each is not null; each = each is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(each) : LogicalTreeHelper.GetParent(each))
            if (each is Button button) return button;
        return null;
    }

    /// <summary>The model a press on the right started on, for a drag onto the left list.</summary>
    private (Border Row, int Index, Point At)? sourcePress;

    private const string SquadDragFormat = "EasyNdf.SquadModel";

    // ---- choosing ----

    private void SelectSquad(SquadSide side, int index)
    {
        squadSide = side;
        squadIndex = index;
        if (squadView)
        {
            squadView = false;
            SquadViewSwitch.IsChecked = false;
        }
        ShowAll();
    }

    /// <summary>A unit's card picked at the right: its models show under the cards.</summary>
    private async Task PickSource(Unit unit)
    {
        squadSource = unit;
        squadSourceList = null;
        chosenCard.Selected = unit;
        if (squadSide == SquadSide.Right) (squadSide, squadIndex) = (SquadSide.Left, 0);
        ShowAll();
        SquadModelLibrary? library = squadLibrary is null ? null : await squadLibrary;
        // a squad a mod makes with soldier models of its own shows those, not the list of the unit it is made from
        SquadModelList? ownList = OwnLists?.GetValueOrDefault(unit.Descriptor);
        if (library is null || ownList is null && unit.Look?.Depiction is null) return;
        SquadModelList? list = ownList ?? await Task.Run(() => library.ListOf(unit.Look!.Depiction!));
        if (!ReferenceEquals(squadSource, unit) || !squadMode) return;
        squadSourceList = list;
        ShowAll();
        foreach (string model in list?.High.Concat(list.Low is null ? [] : [list.Low]).Distinct() ?? [])
            if (await ReadSquadModel(model) is null && !squadMode) return;
    }

    private void AddClicked(object sender, RoutedEventArgs e)
    {
        if (squadSide == SquadSide.Right) AddFromSource(squadIndex);
    }

    /// <summary>
    /// Puts one of the right's models in the squad's list: where it was dropped, or at the end (the far-away one comes as
    /// a model like the others).
    /// </summary>
    /// <param name="index">The model on the right.</param>
    /// <param name="at">The place in the list it goes to; null for the end.</param>
    private void AddFromSource(int index, int? at = null)
    {
        if (squadSourceList is null || squadSource is null) return;
        string? model = index == LowIndex ? squadSourceList.Low : index < squadSourceList.High.Count ? squadSourceList.High[index] : null;
        if (model is null) return;
        Remember();
        int place = Math.Clamp(at ?? squadModels.Count, 0, squadModels.Count);
        squadModels.Insert(place, new SquadEntry(model, squadSource.Name));
        squadSide = SquadSide.Left;
        squadIndex = place;
        squadView = false;
        SquadViewSwitch.IsChecked = false;
        Touch();
        ShowAll();
        if (place == squadModels.Count - 1) SquadListScroller.ScrollToBottom();
        else if (SquadList.Children.Count > place) ((FrameworkElement)SquadList.Children[place]).BringIntoView();
        // the rows were drawn again, a + pressed among them: the list keeps the keyboard, so Escape and Ctrl+Up/Down work
        SquadList.Focus();
        _ = ReadSquadModel(model);
    }

    /// <summary>Takes a model off the squad's list; the squad keeps one at least.</summary>
    private void RemoveSquadModel(int index)
    {
        if (index < 0 || index >= squadModels.Count || squadModels.Count <= 1) return;
        Remember();
        squadModels.RemoveAt(index);
        if (squadSide == SquadSide.Left && squadIndex >= squadModels.Count) squadIndex = squadModels.Count - 1;
        Touch();
        ShowAll();
        // the × pressed went with its row, and the keyboard with it: the list takes it, so Escape still closes the popup
        SquadList.Focus();
    }

    /// <summary>Makes a model the far-away one; the one that was becomes a model at the end of the list (it may be a full model).</summary>
    private void SetAsLow(int index)
    {
        if (index < 0 || index >= squadModels.Count) return;
        Remember();
        SquadEntry chosen = squadModels[index];
        squadModels.RemoveAt(index);
        if (squadLow is not null) squadModels.Add(squadLow);
        squadLow = chosen;
        squadSide = SquadSide.Left;
        squadIndex = LowIndex;
        Touch();
        ShowAll();
    }

    /// <summary>Tells the window the user changed something (its Done keeps it).</summary>
    private void Touch() => SquadTouched?.Invoke();

    /// <summary>Raised when the squad's list is changed by a drag, a menu or a key the window's own watch may miss.</summary>
    public event Action? SquadTouched;

    // ---- moving models in the list ----

    private Border? reorderRow;
    private int reorderFrom;
    private Point reorderStart;
    private bool reordering;
    private SquadEntry? reorderEntry;

    /// <summary>Whether the list as it was before this drag is on the Undo stack already: a drag is one step.</summary>
    private bool reorderRemembered;

    /// <summary>A press on a model of the left list: dragged up or down, it moves in place and the list follows.</summary>
    private void StartReorder(Border row, int index, MouseButtonEventArgs e)
    {
        reorderRow = row;
        reorderFrom = index;
        reorderEntry = squadModels[index];
        reorderStart = e.GetPosition(SquadList);
        reordering = false;
        reorderRemembered = false;
        SquadList.CaptureMouse();
        SquadList.MouseMove -= ReorderMoved;
        SquadList.MouseMove += ReorderMoved;
        SquadList.MouseLeftButtonUp -= ReorderEnded;
        SquadList.MouseLeftButtonUp += ReorderEnded;
        SquadList.LostMouseCapture -= ReorderLost;
        SquadList.LostMouseCapture += ReorderLost;
    }

    private void ReorderMoved(object sender, MouseEventArgs e)
    {
        if (reorderEntry is null || e.LeftButton != MouseButtonState.Pressed) return;
        Point at = e.GetPosition(SquadList);
        if (!reordering && Math.Abs(at.Y - reorderStart.Y) < 4) return;
        reordering = true;
        // its place: before the first model whose middle is under the pointer, among the models (the far-away one stays last)
        int to = squadModels.Count - 1;
        for (int i = 0; i < squadModels.Count && i < SquadList.Children.Count; i++)
        {
            var each = (FrameworkElement)SquadList.Children[i];
            Point top = each.TranslatePoint(new Point(0, 0), SquadList);
            if (at.Y < top.Y + each.ActualHeight / 2) { to = i; break; }
        }
        int from = squadModels.IndexOf(reorderEntry);
        if (to == from) return;
        if (!reorderRemembered)
        {
            Remember();
            reorderRemembered = true;
        }
        squadModels.RemoveAt(from);
        squadModels.Insert(to, reorderEntry);
        squadIndex = to;
        ShowAll();
    }

    private void ReorderEnded(object sender, MouseButtonEventArgs e) => SquadList.ReleaseMouseCapture();

    private void ReorderLost(object sender, MouseEventArgs e)
    {
        SquadList.MouseMove -= ReorderMoved;
        SquadList.MouseLeftButtonUp -= ReorderEnded;
        SquadList.LostMouseCapture -= ReorderLost;
        if (reordering && reorderEntry is not null && squadModels.IndexOf(reorderEntry) != reorderFrom) Touch();
        reordering = false;
        reorderEntry = null;
        reorderRow = null;
    }

    /// <summary>Ctrl+Up and Ctrl+Down move the selected model one place; Delete takes it off, as its × does.</summary>
    private void SquadListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && squadSide == SquadSide.Left && squadIndex >= 0)
        {
            e.Handled = true;
            RemoveSquadModel(squadIndex);
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control || e.Key is not (Key.Up or Key.Down) || squadSide != SquadSide.Left || squadIndex < 0) return;
        int to = squadIndex + (e.Key == Key.Up ? -1 : 1);
        e.Handled = true;
        if (to < 0 || to >= squadModels.Count) return;
        Remember();
        (squadModels[squadIndex], squadModels[to]) = (squadModels[to], squadModels[squadIndex]);
        squadIndex = to;
        Touch();
        ShowAll();
        if (SquadList.Children.Count > to) ((FrameworkElement)SquadList.Children[to]).BringIntoView();
    }

    private void SquadListDragOver(object sender, DragEventArgs e)
    {
        bool ours = e.Data.GetDataPresent(SquadDragFormat);
        e.Effects = ours ? DragDropEffects.Copy : DragDropEffects.None;
        if (ours)
        {
            SquadListBox.SetResourceReference(Bevel.BackgroundProperty, "sel");
            MarkDrop(DropPlace(e.GetPosition(SquadList)));
        }
        e.Handled = true;
    }

    private void SquadListDragLeave(object sender, DragEventArgs e)
    {
        SquadListBox.SetResourceReference(Bevel.BackgroundProperty, "well");
        MarkDrop(null);
    }

    /// <summary>A model dragged from the right onto the list: it goes where the line showed, between the models.</summary>
    private void SquadListDropped(object sender, DragEventArgs e)
    {
        SquadListBox.SetResourceReference(Bevel.BackgroundProperty, "well");
        int place = DropPlace(e.GetPosition(SquadList));
        MarkDrop(null);
        if (e.Data.GetData(SquadDragFormat) is int index) AddFromSource(index, place);
        e.Handled = true;
    }

    /// <summary>The line drawn between two models while a model is dragged over the list, where it will go.</summary>
    private Border? dropLine;

    /// <summary>
    /// Where a model dropped at a point of the list goes: before the first model whose middle is under it, else after the
    /// last (the far-away one stays last).
    /// </summary>
    private int DropPlace(Point at)
    {
        int model = 0;
        foreach (UIElement child in SquadList.Children)
        {
            if (ReferenceEquals(child, dropLine)) continue;
            if (model >= squadModels.Count) break;
            var each = (FrameworkElement)child;
            Point top = each.TranslatePoint(new Point(0, 0), SquadList);
            if (at.Y < top.Y + each.ActualHeight / 2) return model;
            model++;
        }
        return squadModels.Count;
    }

    /// <summary>Draws the accent line at a place in the list (before that model); null takes it away.</summary>
    private void MarkDrop(int? place)
    {
        if (dropLine is not null && (place is null || SquadList.Children.IndexOf(dropLine) != place))
        {
            SquadList.Children.Remove(dropLine);
            if (place is null) return;
        }
        if (place is not int at || dropLine is not null && SquadList.Children.Contains(dropLine)) return;
        if (dropLine is null)
        {
            // drawn over the rows' edge, so the rows don't move under the pointer
            dropLine = new Border { Height = 2, Margin = new Thickness(0, -1, 0, -1), IsHitTestVisible = false };
            dropLine.SetResourceReference(Border.BackgroundProperty, "accent");
            Panel.SetZIndex(dropLine, 1);
        }
        SquadList.Children.Insert(Math.Min(at, SquadList.Children.Count), dropLine);
    }

    // ---- undo and redo ----

    /// <summary>The squad's list as it was, for Undo and Redo in the window.</summary>
    private sealed record SquadState(List<SquadEntry> Models, SquadEntry? Low, int Unique, SquadSide Side, int Index);

    private readonly Stack<SquadState> squadUndo = new();
    private readonly Stack<SquadState> squadRedo = new();

    /// <summary>True while a state is put back, so the count box's change is not a step of its own.</summary>
    private bool restoring;

    private SquadState CurrentSquad() => new([.. squadModels], squadLow, squadUnique, squadSide, squadIndex);

    /// <summary>Keeps the list as it is before a change, for Undo; a new change ends what Redo could bring back.</summary>
    private void Remember()
    {
        if (restoring) return;
        squadUndo.Push(CurrentSquad());
        squadRedo.Clear();
    }

    /// <summary>
    /// Ctrl+Z and Ctrl+Y (or Ctrl+Shift+Z) in the window: the squad's list a step back or forward. Only the window's own
    /// changes; the app under it is left alone. False when there was nothing to take back or bring back.
    /// </summary>
    public bool UndoSquad(bool redo)
    {
        if (!squadMode) return false;
        Stack<SquadState> from = redo ? squadRedo : squadUndo, to = redo ? squadUndo : squadRedo;
        if (from.Count == 0) return false;
        to.Push(CurrentSquad());
        SquadState back = from.Pop();
        squadModels.Clear();
        squadModels.AddRange(back.Models);
        squadLow = back.Low;
        squadSide = back.Side;
        squadIndex = back.Side == SquadSide.Left && back.Index >= squadModels.Count ? squadModels.Count - 1 : back.Index;
        bool uniqueChanged = squadUnique != back.Unique;
        squadUnique = back.Unique;
        restoring = true;
        if (uniqueChanged) UniqueBox.Text = squadUnique.ToString(Texts.Catalog.Culture);
        restoring = false;
        Touch();
        ShowAll();
        SquadList.Focus();
        return true;
    }

    // ---- the unique count ----

    private void UniqueChanged(object sender, TextChangedEventArgs e)
    {
        bool read = int.TryParse(UniqueBox.Text.Trim(), System.Globalization.NumberStyles.Integer, Texts.Catalog.Culture, out int unique) && unique >= 0;
        // text that is not a count is outlined in the caution colour, as the app's other value boxes are; the count
        // kept is the last one typed right
        if (read || UniqueBox.Text.Trim() == "")
        {
            UniqueBox.ClearValue(BorderBrushProperty);
            UniqueBox.ClearValue(BorderThicknessProperty);
        }
        else
        {
            UniqueBox.SetResourceReference(BorderBrushProperty, "caution");
            UniqueBox.BorderThickness = new Thickness(2);
        }
        if (!squadMode || !read) return;
        if (unique == squadUnique) return;
        Remember();
        squadUnique = unique;
        Touch();
        ShowParts();
        ShowChecks();
        // the squad shown takes its models again, soldier by soldier
        if (squadView) ShowSquadModel();
        Changed?.Invoke();
    }

    // ---- the grips ----

    private bool heightsPlaced;
    private int placeTries;

    /// <summary>The lists' heights as the grips left them, or the first time: the models list three quarters of its tab, the cards half of the right.</summary>
    private void PlaceSquadHeights()
    {
        if (!squadMode || heightsPlaced) return;
        // not laid out yet (the window opening): tried again once it is
        if (SquadModelsArea.ActualHeight <= 0 || SplitRoom <= 0)
        {
            if (placeTries++ < 20) Dispatcher.BeginInvoke(PlaceSquadHeights, System.Windows.Threading.DispatcherPriority.Background);
            return;
        }
        heightsPlaced = true;
        double listRoom = SquadModelsArea.ActualHeight - SquadListGrip.ActualHeight - 30;
        SquadListBox.Height = AppData.Current.State[SquadListHeightKey]?.GetValue<double>() is double list && list >= LeastListHeight
            ? Math.Min(list, Math.Max(LeastListHeight, listRoom - LeastListHeight)) : Math.Max(LeastListHeight, listRoom * 0.75);
        double cardsRoom = SplitRoom - 80;
        CardsBox.Height = AppData.Current.State[SquadCardsHeightKey]?.GetValue<double>() is double cards && cards >= 120
            ? Math.Min(cards, Math.Max(120, cardsRoom - LeastListHeight)) : Math.Max(120, cardsRoom / 2);
        FitCaption();
    }

    private void SquadModelsAreaResized(object sender, SizeChangedEventArgs e)
    {
        if (!heightsPlaced) PlaceSquadHeights();
        FitCaption();
    }

    /// <summary>The caption over the view as tall as the tabs' strip, so the view's top is level with the line the tabs sit on.</summary>
    private void FitCaption()
    {
        if (!squadMode || SquadTabs.Template.FindName("Strip", SquadTabs) is not FrameworkElement strip || strip.ActualHeight <= 0) return;
        CaptionHost.Height = strip.ActualHeight;
    }

    private void ChooseSquadListHeight(double? height)
    {
        double most = Math.Max(LeastListHeight, SquadModelsArea.ActualHeight - SquadListGrip.ActualHeight - 30 - LeastListHeight);
        SquadListBox.Height = height is double asked ? Math.Clamp(asked, LeastListHeight, most) : Math.Max(LeastListHeight, (SquadModelsArea.ActualHeight - SquadListGrip.ActualHeight - 30) * 0.75);
    }

    private void KeepSquadListHeight()
    {
        AppData.Current.State[SquadListHeightKey] = SquadListBox.Height;
        AppData.Current.SaveState();
    }

    /// <summary>
    /// The height the cards and the models under them share: what the right pane leaves under Find and the switch. (Not
    /// the split's own height: with the cards' row sized to them it is as tall as all the cards.)
    /// </summary>
    private double SplitRoom => CardsArea.ActualHeight - FindBox.ActualHeight - MissingSwitch.ActualHeight - 12;

    private void ChooseCardsHeight(double? height)
    {
        double room = SplitRoom - 80;
        CardsBox.Height = height is double asked ? Math.Clamp(asked, 120, Math.Max(120, room - LeastListHeight)) : Math.Max(120, room / 2);
    }

    private void KeepCardsHeight()
    {
        AppData.Current.State[SquadCardsHeightKey] = CardsBox.Height;
        AppData.Current.SaveState();
    }

    // ---- the checks ----

    /// <summary>The squad's checks: its unique count against its models, the most it can have, each model's weapon points, and its far-away model's weight.</summary>
    private List<FitCheck> SquadChecks()
    {
        var checks = new List<FitCheck>();
        int count = squadModels.Count;
        if (count > MostSquadModels) checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.Squad.TooMany", [("count", count)]));
        if (squadUnique > count) checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.Squad.UniqueTooMany", [("unique", squadUnique), ("count", count)]));
        else if (squadUnique == count && copied?.Soldiers is int soldiers && soldiers > squadUnique)
            checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.Squad.NoShared", [("unique", squadUnique)]));
        else if (squadUnique > 0) checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Squad.Unique", [("unique", squadUnique)]));
        else checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Squad.AllShare", [("count", count)]));
        checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Squad.Riding", []));
        // each model has the weapon points the squad's soldiers hold their weapons by
        if (copiedModel?.Mesh is ModelMesh own)
        {
            List<ExpectedPart> expected = ModelFit.ExpectedOf(own);
            bool all = true, known = true;
            for (int i = 0; i < count; i++)
            {
                if (!squadRead.TryGetValue(squadModels[i].Model, out var read)) { known = false; continue; }
                if (read is not var (mesh, _))
                {
                    checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.Squad.Unreadable", [("number", i + 1), ("model", squadModels[i].Model)]));
                    all = false;
                    continue;
                }
                foreach (ExpectedPart part in ModelFit.MissingIn(expected, mesh.Nodes.Select(node => node.Name)))
                {
                    checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.Squad.MissingPart", [("number", i + 1), ("part", PartName(part))]));
                    all = false;
                }
            }
            if (all && known && expected.Count > 0) checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Squad.AllParts", []));
        }
        // the far-away model is drawn for every soldier at once: it should be the lightest
        if (squadLow is not null && squadRead.TryGetValue(squadLow.Model, out var far) && far is var (lowMesh, _))
        {
            int heaviest = -1;
            for (int i = 0; i < count; i++)
                if (squadRead.TryGetValue(squadModels[i].Model, out var each) && each is var (mesh, _) && mesh.TriangleCount <= lowMesh.TriangleCount
                    && (heaviest < 0 || mesh.TriangleCount < ((squadRead[squadModels[heaviest].Model]?.Mesh.TriangleCount) ?? int.MaxValue)))
                    heaviest = i;
            if (heaviest >= 0 && squadRead[squadModels[heaviest].Model] is var (lighter, _))
                checks.Add(new FitCheck(CheckLevel.Caution, "Units.OwnModel.Check.Squad.LowHeavy",
                    [("low", Texts.Number(lowMesh.TriangleCount)), ("number", heaviest + 1), ("high", Texts.Number(lighter.TriangleCount))]));
            else if (count > 0) checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Squad.LowLight", []));
        }
        return checks;
    }

    /// <summary>The selected model's node names, for the parts list; null when none is read yet.</summary>
    private List<string>? SelectedSquadNodes() =>
        SelectedSquadModel() is string model && squadRead.TryGetValue(model, out var read) && read is var (mesh, _) ? [.. mesh.Nodes.Select(node => node.Name)] : null;

    /// <summary>The selected model's descriptor; null when nothing is selected.</summary>
    private string? SelectedSquadModel()
    {
        if (squadSide == SquadSide.Left)
            return squadIndex == LowIndex ? squadLow?.Model : squadIndex >= 0 && squadIndex < squadModels.Count ? squadModels[squadIndex].Model : null;
        if (squadSourceList is null) return null;
        return squadIndex == LowIndex ? squadSourceList.Low : squadIndex >= 0 && squadIndex < squadSourceList.High.Count ? squadSourceList.High[squadIndex] : null;
    }

    // ---- the 3D view ----

    /// <summary>A squad's soldiers' weapons, one for each soldier, as the Armory's 3D view has them; null when not known.</summary>
    public IReadOnlyList<ModelViewer.HeldWeapon>? Held { get; set; }

    /// <summary>The squads the mods make with soldier models of their own, by descriptor: Game Units shows those lists.</summary>
    public IReadOnlyDictionary<string, SquadModelList>? OwnLists { get; set; }

    /// <summary>Whether the soldiers stand straight with arms out and hold nothing (T-Pose), rather than moving as in the game, holding their weapons.</summary>
    private bool tPose;

    /// <summary>The soldiers shown, moving; null for none.</summary>
    private SquadScene? squadScene;

    /// <summary>Where each node of the soldiers shown has moved to, filled each frame.</summary>
    private Matrix4x4[]? squadPose;

    private readonly System.Diagnostics.Stopwatch squadClock = new();
    private bool squadMoving;

    private void SquadViewClicked(object sender, RoutedEventArgs e)
    {
        squadView = SquadViewSwitch.IsChecked == true;
        ShowAll();
    }

    private void TPoseClicked(object sender, RoutedEventArgs e)
    {
        tPose = TPoseSwitch.IsChecked == true;
        ShowSquadModel();
    }

    /// <summary>The squad's soldiers: one for each weapon they hold, else as many as it has, else one for each model.</summary>
    private int SoldierCount => Held is { Count: > 0 } held ? held.Count : copied?.Soldiers is int soldiers and > 0 ? soldiers : squadModels.Count;

    /// <summary>
    /// The model a soldier is shown on: soldiers 1 to N (the unique count) each the model of their number, the others the
    /// models after those, in turn (all the models in turn when none is left after them).
    /// </summary>
    private int ModelOfSoldier(int soldier)
    {
        int count = squadModels.Count, unique = Math.Clamp(squadUnique, 0, count);
        if (soldier < unique) return soldier;
        int shared = count - unique;
        return shared > 0 ? unique + (soldier - unique) % shared : soldier % count;
    }

    /// <summary>The weapon a soldier holds; null in T-Pose, or when not known.</summary>
    private ModelViewer.HeldWeapon? WeaponOf(int soldier) => !tPose && Held is { Count: > 0 } held ? held[soldier % held.Count] : null;

    /// <summary>Draws the selected model, or the whole squad, and says which over the view.</summary>
    private void ShowSquadModel()
    {
        int attempt = ++squadShowing;
        string? model = SelectedSquadModel();
        if (squadView)
        {
            int soldiers = SoldierCount;
            CaptionText.Text = Texts.Count("Units.OwnModel.Squad.Caption.Squad", soldiers, ("squad", SquadName), ("count", soldiers));
            List<(string, ModelViewer.HeldWeapon?, int)> all = [];
            for (int k = 0; k < soldiers && squadModels.Count > 0; k++) all.Add((squadModels[ModelOfSoldier(k)].Model, WeaponOf(k), k));
            _ = ShowSoldiers(all, attempt);
            return;
        }
        if (model is null)
        {
            CaptionText.Text = SquadName;
            DrawSquadMesh(null, [], null);
            return;
        }
        CaptionText.Text = squadSide == SquadSide.Right
            ? Texts.Get("Units.OwnModel.Squad.Caption.Preview", ("unit", squadSource?.Name ?? ""), ("model", model))
            : squadIndex == LowIndex ? Texts.Get("Units.OwnModel.Squad.Caption.Low", ("squad", SquadName), ("model", model))
            : Texts.Get("Units.OwnModel.Squad.Caption.Model", ("squad", SquadName), ("number", squadIndex + 1), ("model", model));
        // one soldier: the one with the model's number holds his weapon (the first soldier's for a model from elsewhere)
        int place = squadSide == SquadSide.Left && squadIndex >= 0 ? squadIndex : 0;
        _ = ShowSoldiers([(model, WeaponOf(place), place)], attempt);
    }

    /// <summary>
    /// Reads the soldiers in the background, each on his model holding his weapon and playing his animation (none in
    /// T-Pose), then draws them standing as the Armory's 3D view stands a squad, moving.
    /// </summary>
    private async Task ShowSoldiers(List<(string Model, ModelViewer.HeldWeapon? Weapon, int Place)> soldiers, int attempt)
    {
        try
        {
            await ReadAndShowSoldiers(soldiers, attempt);
        }
        catch (Exception problem) when (problem is not OutOfMemoryException)
        {
            // said under the view, not lost with the task
            SessionLog.Write("Error", problem.ToString());
            if (attempt == squadShowing && squadMode) StatusText.Text = Texts.Get("Units.OwnModel.CannotRead", ("problem", problem.Message));
        }
    }

    private async Task ReadAndShowSoldiers(List<(string Model, ModelViewer.HeldWeapon? Weapon, int Place)> soldiers, int attempt)
    {
        StatusText.Text = Texts.Get("Units.OwnModel.Reading");
        // the parts list and the checks read the models as they are, without weapons
        foreach (string model in soldiers.Select(each => each.Model).Distinct())
        {
            await ReadSquadModel(model);
            if (attempt != squadShowing || !squadMode) return;
        }
        SquadModelLibrary? library = squadLibrary is null ? null : await squadLibrary;
        if (attempt != squadShowing || !squadMode) return;
        bool moving = !tPose;
        (ModelMesh Mesh, List<MaterialPictures> Pictures, SquadScene Scene)? built = library is null ? null : await Task.Run(() =>
        {
            var members = new List<(ModelMesh, int, int, List<MaterialPictures>, SkeletalAnimation?)>();
            foreach ((string model, ModelViewer.HeldWeapon? weapon, int place) in soldiers)
            {
                if (attempt != squadShowing) return null;
                if (library.Soldier(model, weapon, place, moving) is var (mesh, pictures, bones, animation)) members.Add((mesh, place, bones, pictures, animation));
            }
            return members.Count == 0 ? ((ModelMesh, List<MaterialPictures>, SquadScene)?)null : SquadScene.Build(members[0].Item1.Path, members);
        });
        if (attempt != squadShowing || !squadMode) return;
        if (built is var (whole, wholePictures, scene)) DrawSquadMesh(whole, wholePictures, scene);
        else DrawSquadMesh(null, [], null);
        ShowParts();
        ShowChecks();
    }

    /// <summary>Draws the soldiers in the view (none: an empty view), with their size and triangles under it, moving when they play animations.</summary>
    private void DrawSquadMesh(ModelMesh? mesh, List<MaterialPictures> pictures, SquadScene? scene)
    {
        StopMoving();
        squadScene = null;
        squadPose = null;
        if (mesh is null)
        {
            shownMesh = null;
            Picture.Source = null;
            Marks.Children.Clear();
            SizeText.Text = "";
            TriangleText.Text = "";
            StatusText.Text = SelectedSquadModel() is null && !squadView ? "" : Texts.Get("Units.Model.NoModel");
            return;
        }
        StatusText.Text = "";
        string? why = null;
        if (renderer is null && (renderer = ModelRenderer.Create(out why)) is not null)
        {
            renderer.PictureBack += Draw;
            renderer.ShowsFloor = false;
            renderer.ShowsGrid = true;
            renderer.ShowsWireframe = WireframeSwitch.IsChecked == true;
        }
        if (renderer is null)
        {
            StatusText.Text = Texts.Get("Units.Model.CannotDraw", ("problem", why ?? ""));
            return;
        }
        // every node is kept: each soldier's parts are posed from his own first node on
        renderer.Load(mesh, pictures);
        shownMesh = mesh;
        squadScene = scene;
        if (scene is not null)
        {
            squadPose = new Matrix4x4[Math.Max(1, mesh.Nodes.Count)];
            Array.Fill(squadPose, Matrix4x4.Identity);
        }
        Vector3 size = (mesh.High - mesh.Low) / FbxScene.GameUnitsAMetre;
        SizeText.Text = Texts.Get("Units.OwnModel.Size", ("length", Math.Round(size.X, 1)), ("width", Math.Round(size.Y, 1)), ("height", Math.Round(size.Z, 1)));
        TriangleText.Text = Texts.Count("Units.OwnModel.Triangles", mesh.TriangleCount, ("count", mesh.TriangleCount.ToString("N0", Texts.Catalog.Culture)));
        ViewResizedNow();
        if (scene?.Moves == true) StartMoving();
    }

    /// <summary>The soldiers' pose now, for <see cref="Draw"/>; null when no soldiers are shown.</summary>
    private Matrix4x4[]? SquadPoseNow(ModelMesh mesh)
    {
        if (squadScene is null || squadPose is null || squadPose.Length != Math.Max(1, mesh.Nodes.Count)) return null;
        squadScene.Fill(squadPose);
        return squadPose;
    }

    private void StartMoving()
    {
        if (squadMoving) return;
        squadMoving = true;
        squadClock.Restart();
        CompositionTarget.Rendering += SquadFrame;
    }

    private void StopMoving()
    {
        if (!squadMoving) return;
        squadMoving = false;
        CompositionTarget.Rendering -= SquadFrame;
    }

    /// <summary>Moves the soldiers on by the time since the last frame, and draws them.</summary>
    private void SquadFrame(object? sender, EventArgs e)
    {
        if (!squadMode || squadScene is null || !IsVisible)
        {
            StopMoving();
            return;
        }
        double seconds = squadClock.Elapsed.TotalSeconds;
        squadClock.Restart();
        squadScene.Step(Math.Min(seconds, 0.1));
        Draw();
    }

    // ---- the small pictures ----

    /// <summary>The models whose small pictures are asked for and not drawn yet.</summary>
    private readonly HashSet<string> picturesAsked = new(StringComparer.Ordinal);

    /// <summary>The models to draw small pictures of, for the drawing thread; null while it is not running.</summary>
    private System.Collections.Concurrent.BlockingCollection<string>? pictureWork;

    /// <summary>A model's small picture; null until it is drawn (it is asked for then).</summary>
    private ImageSource? PictureOf(string model)
    {
        if (SquadPictures.TryGetValue(GameFolder + "|" + model, out ImageSource? known)) return known;
        QueuePicture(model);
        return null;
    }

    /// <summary>
    /// Asks for a model's small picture. Tuned for speed: they are read and drawn on a thread of their own, off screen,
    /// so the window opens and answers while they are made (drawn on the window's thread, each took it from the user,
    /// and in software as long as 0.1 s).
    /// </summary>
    private void QueuePicture(string model)
    {
        if (squadLibrary is null || SquadPictures.ContainsKey(GameFolder + "|" + model) || !picturesAsked.Add(model)) return;
        if (pictureWork is null)
        {
            var work = pictureWork = new System.Collections.Concurrent.BlockingCollection<string>();
            Task<SquadModelLibrary?> library = squadLibrary;
            string folder = GameFolder;
            var thread = new Thread(() => DrawPictures(work, library, folder)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Squad pictures" };
            thread.Start();
        }
        pictureWork.Add(model);
    }

    /// <summary>
    /// The drawing thread: draws each model asked for, standing, seen as the view first sees it, 60 by 90 pixels (30 by
    /// 45 shown, sharp at twice the size), and hands it to the window; stops when the window lets the squad go.
    /// </summary>
    private void DrawPictures(System.Collections.Concurrent.BlockingCollection<string> work, Task<SquadModelLibrary?> libraryTask, string folder)
    {
        ModelRenderer? drawer = null;
        try
        {
            SquadModelLibrary? library = libraryTask.Result;
            foreach (string model in work.GetConsumingEnumerable())
            {
                ImageSource? drawn = null;
                if (library?.Read(model) is var (mesh, pictures))
                {
                    drawer ??= ModelRenderer.Create(out _, offscreen: true);
                    if (drawer is not null) drawn = DrawPicture(drawer, mesh, pictures);
                }
                Dispatcher.BeginInvoke(() => TakePicture(folder, model, drawn));
            }
        }
        catch (Exception problem)
        {
            SessionLog.Write("Error", problem.ToString());
        }
        finally
        {
            drawer?.Dispose();
        }
    }

    private static BitmapSource? DrawPicture(ModelRenderer drawer, ModelMesh mesh, List<MaterialPictures> pictures)
    {
        drawer.ShowsFloor = false;
        drawer.ShowsGrid = false;
        const int Width = 60, Height = 90;
        drawer.Resize(Width, Height);
        drawer.Load(mesh, pictures);
        var look = new ModelCamera { Yaw = 330, Pitch = 8, Fit = 1 };
        Vector3 centre = (mesh.Low + mesh.High) / 2;
        float radius = RadiusOf(mesh);
        look.Aim(centre, radius, Width, Height);
        // as large as it fits, as the view fits a tall model
        double most = 0;
        for (int corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) != 0 ? mesh.High.X : mesh.Low.X, (corner & 2) != 0 ? mesh.High.Y : mesh.Low.Y, (corner & 4) != 0 ? mesh.High.Z : mesh.Low.Z);
            (double x, double y, _) = look.Project(point);
            if (!double.IsNaN(x)) most = Math.Max(most, Math.Max(Math.Abs(x - Width / 2.0) / (Width / 2.0), Math.Abs(y - Height / 2.0) / (Height / 2.0)));
        }
        look.Fit = most > 0 ? 0.95 / most : 1;
        look.Aim(centre, radius, Width, Height);
        var pose = new Matrix4x4[Math.Max(1, mesh.Nodes.Count)];
        Array.Fill(pose, Matrix4x4.Identity);
        drawer.Draw(new FrameView(look.ViewProjection, look.Eye, look.Far, 0, Vector3.Zero), pose);
        return drawer.Snapshot();
    }

    /// <summary>A small picture drawn: kept, and given to the rows showing its model.</summary>
    private void TakePicture(string folder, string model, ImageSource? drawn)
    {
        SquadPictures[folder + "|" + model] = drawn;
        picturesAsked.Remove(model);
        foreach (Panel list in new Panel[] { SquadList, SourceList })
            foreach (Border row in list.Children.OfType<Border>())
                if (row.Child is Grid grid && grid.Children[1] is StackPanel text && text.Children.Count > 1 && text.Children[1] is TextBlock code && code.Text == model
                    && grid.Children[0] is Border frame && frame.Child is Image image)
                    image.Source = drawn;
    }

    /// <summary>Stops the drawing thread (it lets its renderer go as it ends).</summary>
    private void StopPictures()
    {
        pictureWork?.CompleteAdding();
        pictureWork = null;
        picturesAsked.Clear();
    }
}
