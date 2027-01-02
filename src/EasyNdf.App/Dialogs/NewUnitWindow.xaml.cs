using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.App.Weapons;

namespace EasyNdf.App.Dialogs;

/// <summary>A unit's line in the New Unit window's Table view of units.</summary>
/// <param name="Unit">The unit whose model unit it offers.</param>
/// <param name="Window">The window, which knows which model unit is chosen.</param>
public sealed record ModelLine(Unit Unit, NewUnitWindow Window);

/// <summary>
/// The New Unit window, in four steps listed at the top. 1, Model: the unit the new one is a copy of, picked as on the
/// Armory's Units sub-tab, with what comes with it at the right. 2, Name and Nation: its name, nation, role and card
/// picture, with its tile as it will look. 3, Stats: a box for each of its values, where an empty box keeps the model
/// unit's value. 4, Weapons: the model unit's weapons turret by turret, as the Unit pane's editor shows them, to swap,
/// change, take off or add; left as they are, the unit keeps its model's. Nothing of the copy is taken away unless the
/// user takes it off, as a unit missing what its model expects can stop the game loading.
/// It closes with ×, Cancel, Escape or a click outside it.
/// </summary>
public partial class NewUnitWindow : UserControl
{
    /// <summary>The steps, in order.</summary>
    private enum Step { Model, OwnModel, NameAndNation, Stats, Weapons }

    /// <summary>
    /// A value the Stats step asks for: its name, how the model unit's is read, whether it is a whole number (as the game
    /// writes it), what it is in (km/h), and where the new unit keeps it.
    /// </summary>
    /// <param name="Family">For an armour side, its armour family, which sets the levels the game allows; null for other values.</param>
    /// <param name="IsPercent">Whether it is shown and typed as a percentage (ECM), from -100% to 100%.</param>
    /// <param name="OneOrMore">Whether it takes 1 or more rather than 0 or more (a squad's soldiers).</param>
    private sealed record StatField(string Name, Func<Unit, double?> Read, bool IsWhole, string? In, Action<ModUnit, double> Give,
        Func<UnitArmorFamilies, string?>? Family = null, bool IsPercent = false, bool OneOrMore = false);

    private IReadOnlyList<Unit> units = [];
    private GameTitle game = GameTitle.Warno;
    private IReadOnlyCollection<string> takenDescriptors = [];

    /// <summary>How many armour levels each armour family has, from the source's DamageResistance.ndf.</summary>
    private IReadOnlyDictionary<string, int>? armorLevels;
    private Func<string?> choosePicture = () => null;
    private Func<ModUnit, IReadOnlyList<ModWeapon>, bool> create = (_, _) => false;

    /// <summary>What the Weapons step asks of the Armory tab: the model unit's loadout and the weapons editor.</summary>
    private INewUnitWeapons? weaponsSource;

    /// <summary>The Weapons step's changes and copies, kept until the unit is created.</summary>
    private readonly PendingLoadout pendingWeapons = new();

    /// <summary>The model unit the Weapons step's changes are for; they are let go of when another is chosen.</summary>
    private Unit? weaponsFor;

    private Step step;
    private Step furthest;
    private readonly UnitFilter filter = new();
    private bool fillingLists;

    /// <summary>The model unit chosen; null until one is.</summary>
    private Unit? modelUnit;

    /// <summary>The model unit chosen, for the Cards view's tiles, which show it selected.</summary>
    private readonly UnitSelection chosenTile = new();

    /// <summary>Whether the units show as the Armory's tiles rather than as rows; kept from one opening to the next.</summary>
    private bool showsCards = (string?)AppData.Current.State["newUnitView"] != "table";

    /// <summary>How many tiles fit across the list when it was last filled in the Cards view.</summary>
    private int cardColumns;

    /// <summary>A card picture of the user's own, kept with the app's data; null for the model unit's.</summary>
    private string? pictureFile;

    /// <summary>The Stats step's boxes, each with the value it asks for.</summary>
    private readonly List<(StatField Field, TextBox Box)> statBoxes = [];

    /// <summary>The model unit the Name and Nation step was last filled for, whose role chosen stays.</summary>
    private Unit? nameStepFilledFor;

    /// <summary>The new unit's tile, as it will model unit, beside the Name and Stats steps.</summary>
    private UnitTile? preview;

    /// <summary>Where the units are read from, for the 3D Model step's models; null where models of the user's own are not taken.</summary>
    private UnitSource? unitSource;

    /// <summary>Keeps a file of a model of the user's own with the app's pictures, under a name; returns where.</summary>
    private Func<byte[], string, string> keepModelFile = (_, name) => name;

    /// <summary>The unit copied the 3D Model step was made for; what it chose is kept while the same unit stays chosen.</summary>
    private Unit? ownModelFor;

    /// <summary>
    /// Whether the new unit can take a model of the user's own, with its source known: WARNO's units; Steel Division 2's,
    /// another game unit's model (the 3D Model step offers no model files for it), but its defences'.
    /// </summary>
    private bool TakesOwnModels => (game == GameTitle.Warno || (game == GameTitle.SteelDivision2 && !UnitChangeRules.IsSteelDivisionDefence(modelUnit?.Descriptor ?? "")))
        && unitSource is not null;

    /// <summary>The step after one, past the 3D Model step where it is not taken.</summary>
    private Step After(Step each) => each + 1 == Step.OwnModel && !TakesOwnModels ? Step.NameAndNation : each + 1;

    /// <summary>The step before one, past the 3D Model step where it is not taken.</summary>
    private Step Before(Step each) => each - 1 == Step.OwnModel && !TakesOwnModels ? Step.Model : each - 1;

    /// <summary>A step's number at the top, counting the 3D Model step only where it is taken.</summary>
    private int NumberOf(Step each) => (int)each + 1 - (!TakesOwnModels && each > Step.OwnModel ? 1 : 0);

    private void OwnModelChanged()
    {
        if (step == Step.OwnModel) ShowButtons();
    }

    /// <summary>Builds the window, closed.</summary>
    public NewUnitWindow()
    {
        InitializeComponent();
        ModelList.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(ModelPressed), handledEventsToo: true);
        ListZoom.Attach(ModelList, "newUnitZoom", scale =>
        {
            modelScale = scale;
            ListZoom.ScaleItems(ModelList, scale);
            // in the Cards view, fewer or more tiles fit across
            if (showsCards && IsOpen) FillModelList();
        });
    }

    /// <summary>The model list's zoom as a scale (Ctrl+wheel over it), 1 at 100%.</summary>
    private double modelScale = 1;

    /// <summary>The list's width for its rows, at the zoom: the room beside the scrollbar, which takes 14 pixels when it shows.</summary>
    private double ZoomedModelWidth => Math.Max(0, ModelList.ActualWidth - 14) / modelScale;

    /// <summary>Raised when the model unit chosen changes, for the rows to show it.</summary>
    public event Action? ModelChanged;

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>Whether a unit is the model unit chosen.</summary>
    public bool IsChosen(Unit unit) => ReferenceEquals(unit, modelUnit);

    /// <summary>Whether a unit is on the game's first side (NATO, the Allies), for its nation's mark.</summary>
    public bool IsFirstSide(Unit unit) => unit.Side == UnitNames.SidesOf(game)[0];

    /// <summary>Opens the window on its first step, with nothing chosen and every box empty.</summary>
    /// <param name="units">The units whose units can be taken: the source's own.</param>
    /// <param name="fromGame">The game they are from, for its sides, types and nations.</param>
    /// <param name="taken">The unit descriptors in use, so the new one gets a name of its own.</param>
    /// <param name="pickPicture">Asks for a card picture of the user's own and keeps it; null when none was chosen or it could not be kept.</param>
    /// <param name="createUnit">Makes the unit, with the copies of weapons it mounts; false when it was refused (a file missing), which keeps the window open.</param>
    /// <param name="levels">How many armour levels each armour family has, for the armour boxes (<see cref="UnitCatalog.ArmorLevels"/>).</param>
    /// <param name="weapons">The model unit's loadout and the weapons editor, for the Weapons step.</param>
    /// <param name="heldBy">A squad's soldiers' weapons, for the 3D Model step's view, as Change 3D Model shows them; null for none.</param>
    public void Open(IReadOnlyList<Unit> models, GameTitle fromGame, IReadOnlyCollection<string> taken, Func<string?> pickPicture,
        Func<ModUnit, IReadOnlyList<ModWeapon>, bool> createUnit, IReadOnlyDictionary<string, int>? levels, INewUnitWeapons weapons, Action<Unit>? showModel = null,
        UnitSource? source = null, Func<byte[], string, string>? keepFile = null, Func<Unit, IReadOnlyList<Models.ModelViewer.HeldWeapon>?>? heldBy = null)
    {
        // Tuned for speed: the 3D step's shaders are made while the user picks the unit. Keep it that way when tidying.
        if (Models.ModelViewer.CanShow(fromGame)) Models.ModelRenderer.Warm();
        isFullSize = false;
        this.heldBy = heldBy;
        unitSource = keepFile is null ? null : source;
        keepModelFile = keepFile ?? ((_, name) => name);
        ownModelFor = null;
        this.showModel = showModel;
        weaponsSource = weapons;
        pendingWeapons.Clear();
        weaponsFor = null;
        armorLevels = levels;
        units = models;
        game = fromGame;
        takenDescriptors = taken;
        choosePicture = pickPicture;
        create = createUnit;
        modelUnit = null;
        chosenTile.SetAll([]);
        pictureFile = null;
        // nothing of the unit made before is kept: a new unit starts from scratch
        nameStepFilledFor = null;
        NationChoice.Items.Clear();
        RoleChoice.Items.Clear();
        statBoxes.Clear();
        StatsPanel.Children.Clear();
        fillingLists = true;
        SearchBox.Text = "";
        filter.Text = "";
        filter.Side = "";
        filter.Nations.Clear();
        filter.Role = "";
        // every type at first: the model may be of any type, whatever the Armory shows
        filter.Factory = "";
        FillRoleFilter();
        NameBox.Text = "";
        ModelPictureChoice.IsChecked = true;
        OwnPictureChoice.IsChecked = false;
        fillingLists = false;
        furthest = Step.Model;
        ShowStep(Step.Model);
        FillModels();
        Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => SearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    // ---- the steps ----

    /// <summary>Shows a step: its part of the window, the steps at the top, the hint and the buttons at the foot.</summary>
    private void ShowStep(Step shown)
    {
        step = shown;
        if (shown > furthest) furthest = shown;
        ModelStep.Visibility = shown == Step.Model ? Visibility.Visible : Visibility.Collapsed;
        OwnModelStep.Visibility = shown == Step.OwnModel ? Visibility.Visible : Visibility.Collapsed;
        DetailsSteps.Visibility = shown is Step.Model or Step.OwnModel ? Visibility.Collapsed : Visibility.Visible;
        NameStep.Visibility = shown == Step.NameAndNation ? Visibility.Visible : Visibility.Collapsed;
        StatsStep.Visibility = shown == Step.Stats ? Visibility.Visible : Visibility.Collapsed;
        WeaponsStep.Visibility = shown == Step.Weapons ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = shown == Step.Model ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Visibility = shown == Step.Weapons ? Visibility.Collapsed : Visibility.Visible;
        CreateButton.Visibility = shown == Step.Weapons ? Visibility.Visible : Visibility.Collapsed;
        FitWidth();
        FillStepStrip();
        if (shown is not Step.Model and not Step.OwnModel) ShowPreview();
        ShowButtons();
        if (shown == Step.NameAndNation) Dispatcher.BeginInvoke(() => NameBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        if (shown == Step.Stats && statBoxes.Count > 0) Dispatcher.BeginInvoke(() => statBoxes[0].Box.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// The steps at the top: a numbered circle and the step's name, joined by a line. The step shown is filled in the
    /// accent colour; one done shows a tick, and a click on it goes back to it; one still to come is dim.
    /// </summary>
    private void FillStepStrip()
    {
        StepStrip.Children.Clear();
        (Step Step, string Name)[] steps =
        [
            (Step.Model, Texts.Get("Units.New.Step.Model")),
            (Step.OwnModel, Texts.Get("Units.New.Step.OwnModel")),
            (Step.NameAndNation, Texts.Get("Units.New.Step.NameAndNation")),
            (Step.Stats, Texts.Get("Units.New.Step.Stats")),
            (Step.Weapons, Texts.Get("Units.New.Step.Weapons")),
        ];
        foreach ((Step each, string name) in steps.Where(each => each.Step != Step.OwnModel || TakesOwnModels))
        {
            if (StepStrip.Children.Count > 0)
            {
                var join = new Border { Width = 28, Height = 1, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                join.SetResourceReference(Border.BackgroundProperty, "line");
                StepStrip.Children.Add(join);
            }
            StepStrip.Children.Add(StepMark(each, name, steps.Length - (TakesOwnModels ? 0 : 1)));
        }
    }

    /// <summary>One step at the top: its circle and its name.</summary>
    /// <summary>
    /// A step's number or tick as a shape centred on its own outline: a text block centres its line, whose room under
    /// the baseline left the digits sitting high in the circle and the tick off to one side.
    /// </summary>
    private System.Windows.Shapes.Path CentredGlyph(string text)
    {
        var font = (FontFamily)(TryFindResource("ui-font") ?? new FontFamily("Segoe UI"));
        var formatted = new FormattedText(text, Texts.Catalog.Culture, FlowDirection.LeftToRight,
            new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 11, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        Geometry shape = formatted.BuildGeometry(new Point(0, 0));
        Rect ink = shape.Bounds;
        // moved so its outline starts at the corner: the shape's size is then its outline's, and centring it centres that
        if (!ink.IsEmpty) shape.Transform = new TranslateTransform(-ink.X, -ink.Y);
        return new System.Windows.Shapes.Path { Data = shape, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    private FrameworkElement StepMark(Step each, string name, int count)
    {
        bool isShown = each == step, isDone = each < step || (each <= furthest && each != step);
        var number = CentredGlyph(isDone ? "✓" : NumberOf(each).ToString(Texts.Catalog.Culture));
        var circle = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Child = number, Margin = new Thickness(0, 0, 6, 0) };
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
        if (isShown)
        {
            circle.SetResourceReference(Border.BackgroundProperty, "accent");
            circle.SetResourceReference(Border.BorderBrushProperty, "accent");
            number.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "panel");
        }
        else
        {
            string colour = isDone ? "accent" : "muted";
            circle.SetResourceReference(Border.BorderBrushProperty, colour);
            number.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
            label.SetResourceReference(TextBlock.ForegroundProperty, isDone ? "ink" : "muted");
        }
        var mark = new StackPanel
        {
            Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Children = { circle, label },
            ToolTip = Texts.Get("Units.New.Step.Tip", ("number", NumberOf(each)), ("count", count), ("step", name)),
        };
        // a step done can be gone back to with a click
        if (isDone && CanShow(each))
        {
            mark.Cursor = Cursors.Hand;
            mark.MouseLeftButtonUp += (_, _) => GoTo(each);
        }
        return mark;
    }

    /// <summary>
    /// Whether a step can be shown: the ones after Model need a model unit; Stats needs a name too; Weapons, every
    /// value typed one the game takes.
    /// </summary>
    private bool CanShow(Step each) => each switch
    {
        Step.Model => true,
        Step.OwnModel => modelUnit is not null && TakesOwnModels,
        Step.NameAndNation => modelUnit is not null && !OwnModelStep.Blocks,
        Step.Stats => modelUnit is not null,
        _ => modelUnit is not null && StatsAreValid(),
    };

    /// <summary>Next, usable once the step shown is done; Create, once every stat is given; the hint says what is left.</summary>
    private void ShowButtons()
    {
        NextButton.IsEnabled = step != Step.Weapons && CanShow(After(step));
        CreateButton.IsEnabled = step == Step.Weapons && StatsAreValid();
        // why Next or Create is off, as its tooltip while it is
        string? wrongStat = StatsAreValid() ? null : Texts.Get("Units.New.Off.Stats");
        OffReason.SetText(NextButton, modelUnit is null ? Texts.Get("Units.New.Off.Model") : wrongStat);
        OffReason.SetText(CreateButton, wrongStat);
        HintText.Text = step switch
        {
            Step.Model => modelUnit is null ? Texts.Get("Units.New.Hint.Model") : Texts.Get("Units.New.Hint.ModelChosen", ("unit", modelUnit.Name)),
            Step.OwnModel => OwnModelStep.Hint,
            Step.NameAndNation => NameBox.Text.Trim() == "" ? Texts.Get("Units.New.Hint.Name") : "",
            Step.Weapons => Texts.Get("Units.New.Hint.Weapons", ("unit", modelUnit?.Name ?? "")),
            _ => StatsAreValid() ? Texts.Get("Units.New.Hint.Stats", ("unit", modelUnit?.Name ?? "")) : WrongStatHint(),
        };
        // a value the game does not take is the one thing stopping Next: the hint says so in the caution colour
        if (step == Step.Stats && !StatsAreValid()) HintText.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        else HintText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
    }

    /// <summary>The first value typed that the game does not take, by name, and what it takes: "Front: helicopter armor takes 1 to 3."</summary>
    private string WrongStatHint()
    {
        (StatField field, TextBox _) = statBoxes.First(each => each.Box.Text.Trim() != "" && ValueOf(each.Box.Text, each.Field) is null);
        return Texts.Get("Units.New.Hint.StatWrong", ("stat", Texts.Get(field.Name)), ("takes", WhatItTakes(field)));
    }

    /// <summary>What a stat's box takes, in a few words: "helicopter armor takes 1 to 3", "a whole number, 0 or more", "a percentage from -100% to 100%".</summary>
    private string WhatItTakes(StatField field)
    {
        if (FamilyOf(field) is string family && ArmorLevels.RangeOf(armorLevels, family) is (int lowest, int highest))
            return Texts.Get("Units.New.Takes.Armor", ("family", UnitNames.ArmorFamily(family)), ("lowest", lowest), ("highest", highest));
        if (field.IsPercent) return Texts.Get("Units.New.Takes.Percent");
        if (field.OneOrMore) return Texts.Get("Units.New.Takes.OneOrMore");
        return Texts.Get(field.IsWhole ? "Units.New.Takes.Whole" : "Units.New.Takes.Decimal");
    }

    private void NextClicked(object sender, RoutedEventArgs e) => GoOn();

    /// <summary>The next step, when the one shown is done.</summary>
    private void GoOn()
    {
        if (!NextButton.IsEnabled || step == Step.Weapons) return;
        GoTo(After(step));
    }

    /// <summary>
    /// Shows a step, made for the model unit chosen: leaving the Model step fills the Name and Nation step, and the Stats step
    /// is made each time it shows, as another model unit may have other values.
    /// </summary>
    private void GoTo(Step target)
    {
        if (target != Step.Model && step == Step.Model) FillNameStep();
        // the 3D Model step is made for the unit copied; it keeps what was chosen while that stays the same
        if (target == Step.OwnModel && modelUnit is not null && !ReferenceEquals(ownModelFor, modelUnit) && unitSource is not null)
        {
            ownModelFor = modelUnit;
            OwnModelStep.AwaitsName = true;
            OwnModelStep.Descriptor = DescriptorSoFar();
            // the soldiers hold the unit copied's weapons, as in Change 3D Model; without them they stood unarmed
            OwnModelStep.Held = heldBy?.Invoke(modelUnit);
            OwnModelStep.Open(modelUnit, unitSource, null, units, null);
        }
        if (target == Step.Stats) FillStatsStep();
        if (target == Step.Weapons) FillWeaponsStep();
        ShowStep(target);
    }

    private void BackClicked(object sender, RoutedEventArgs e)
    {
        if (step != Step.Model) ShowStep(Before(step));
    }

    // ---- step 1: the model unit ----

    /// <summary>The roles the units have, by name, with "All roles" first.</summary>
    private void FillRoleFilter()
    {
        RoleFilter.Items.Clear();
        RoleFilter.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.AllRoles"), Tag = "" });
        foreach ((string code, string name) in RolesOf(units)) RoleFilter.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        RoleFilter.SelectedIndex = 0;
    }

    /// <summary>The roles some units have, each once, by name.</summary>
    private static IEnumerable<(string Code, string Name)> RolesOf(IEnumerable<Unit> units) =>
        units.Where(unit => unit.Role != "").GroupBy(unit => unit.Role).Select(group => (group.Key, UnitNames.RoleOf(group.First())))
            .OrderBy(role => role.Item2, StringComparer.Create(Texts.Catalog.Culture, true));

    /// <summary>The filters and the units, as the filters leave them.</summary>
    private void FillModels()
    {
        FillSideChoices();
        FillNationList();
        FillFactoryTabs();
        FillModelList();
        ShowModelDetails();
        ShowButtons();
    }

    /// <summary>Both, and each side, as buttons that stay pressed.</summary>
    private void FillSideChoices()
    {
        SideChoices.Children.Clear();
        foreach (string choice in new[] { "" }.Concat(UnitNames.SidesOf(game)))
        {
            var button = new ToggleButton
            {
                Content = choice == "" ? Texts.Get("Units.BothSides") : UnitNames.Side(choice), IsChecked = filter.Side == choice,
                Style = (Style)FindResource("PressedToggle"), Margin = new Thickness(SideChoices.Children.Count == 0 ? 0 : -1, 0, 0, 0),
            };
            button.Click += (_, _) =>
            {
                filter.Side = choice;
                FillModels();
            };
            SideChoices.Children.Add(button);
        }
    }

    /// <summary>The nations of the side chosen, each with its tick, mark, name and how many units it has; ticking nations shows only them.</summary>
    private void FillNationList()
    {
        NationList.Children.Clear();
        nationCountTexts.Clear();
        foreach (string side in UnitNames.SidesOf(game).Where(side => filter.Side == "" || filter.Side == side))
        {
            Dictionary<string, int> counts = filter.NationCounts(units, side);
            IEnumerable<string> nations = units.Where(unit => unit.Side == side).Select(unit => unit.Nation).Distinct()
                .OrderBy(UnitNames.Nation, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
            foreach (string nation in nations) NationList.Children.Add(NationRow(nation, side, counts.GetValueOrDefault(nation)));
        }
    }

    /// <summary>A nation's row: its tick, mark, name and count; a click ticks or unticks it.</summary>
    private Bevel NationRow(string nation, string side, int count)
    {
        var tick = new CheckBox { Style = (Style)FindResource("Tick"), IsChecked = filter.Nations.Contains(nation), IsHitTestVisible = false, Focusable = false, Margin = new Thickness(0, 0, 6, 0) };
        var mark = new NationMark(nation, side == UnitNames.SidesOf(game)[0]) { Margin = new Thickness(0, 0, 6, 0) };
        var countText = new TextBlock { Text = Texts.Number(count), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        countText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        nationCountTexts[(side, nation)] = countText;
        var name = new TextBlock { Text = UnitNames.Nation(nation), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(tick, Dock.Left);
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(countText, Dock.Right);
        var row = new Bevel { Child = new DockPanel { Children = { tick, mark, countText, name } }, Padding = new Thickness(8, 3, 8, 3), Edges = new Thickness(0, 0, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.MouseEnter += (_, _) => row.SetResourceReference(Bevel.BackgroundProperty, "sel");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        void Tick()
        {
            if (!filter.Nations.Remove(nation)) filter.Nations.Add(nation);
            FillModels();
        }
        row.MouseLeftButtonUp += (_, _) => Tick();
        // Tab, the arrows and Space tick nations as clicks do
        KeyPick.Make(row, Tick, "nation:" + side + nation);
        System.Windows.Automation.AutomationProperties.SetName(row, UnitNames.Nation(nation));
        return row;
    }

    /// <summary>The type tabs, as the Armory's: ALL, then each type of the game, each with how many units it would show.</summary>
    private void FillFactoryTabs()
    {
        FactoryTabs.Children.Clear();
        factoryCountTexts.Clear();
        Dictionary<string, int> counts = filter.FactoryCounts(units);
        FactoryTabs.Children.Add(FactoryTab("", Texts.Get("Units.Factory.All.Short"), Texts.Get("Units.Factory.All"), counts.Values.Sum()));
        foreach (string factory in UnitNames.FactoriesOf(game, units))
            FactoryTabs.Children.Add(FactoryTab(factory, UnitNames.FactoryShort(factory), UnitNames.Factory(factory), counts.GetValueOrDefault(factory)));
    }

    private ToggleButton FactoryTab(string factory, string shortName, string name, int count)
    {
        var countText = new System.Windows.Documents.Run(" " + Texts.Number(count)) { FontWeight = FontWeights.Normal, FontSize = 11 };
        countText.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "muted");
        factoryCountTexts[factory] = countText;
        var label = new TextBlock { Inlines = { new System.Windows.Documents.Run(shortName), countText } };
        var tab = new ToggleButton { Content = label, Style = (Style)FindResource("FactoryTab"), IsChecked = filter.Factory == factory, ToolTip = name };
        tab.Click += (_, _) =>
        {
            filter.Factory = factory;
            FillModels();
        };
        return tab;
    }

    /// <summary>The units that pass the filters, in the game's order: as rows of tiles in the Cards view, as many across as fit, or as rows.</summary>
    private void FillModelList()
    {
        CardsViewButton.IsChecked = showsCards;
        TableViewButton.IsChecked = !showsCards;
        List<Unit> matching = filter.Apply(units);
        if (matching.Count == 0) ModelList.ItemsSource = new object[] { new EmptyLine(Texts.Get("Units.NoneMatch")) };
        else if (showsCards) ModelList.ItemsSource = CardRows(matching);
        else ModelList.ItemsSource = matching.Select(unit => (object)new ModelLine(unit, this)).ToList();
        ModelCountText.Text = Texts.CountWide("Units.New.Models", matching.Count);
    }

    /// <summary>The units as rows of tiles, as many across as fit.</summary>
    private List<object> CardRows(List<Unit> matching)
    {
        cardColumns = CardRowView.ColumnsFor(ZoomedModelWidth);
        var rows = new List<object>();
        for (int start = 0; start < matching.Count; start += cardColumns)
        {
            List<Unit> row = matching.GetRange(start, Math.Min(cardColumns, matching.Count - start));
            rows.Add(new CardRowLine(row, cardColumns, IsLast: start + cardColumns >= matching.Count, chosenTile, IsFirstSide));
        }
        return rows;
    }

    /// <summary>
    /// The model unit chosen, at the right: its picture larger, its name, nation and role, then what comes with the model unit and
    /// what the new unit starts without, so nobody expects the model unit's values.
    /// </summary>
    private void ShowModelDetails()
    {
        if (modelUnit is null)
        {
            var none = new TextBlock { Text = Texts.Get("Units.New.ClickAModel"), TextWrapping = TextWrapping.Wrap };
            none.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            ModelDetails.Content = none;
            return;
        }
        var name = new TextBlock { Text = modelUnit.Name, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var what = new TextBlock { Text = UnitNames.Nation(modelUnit.Nation) + " · " + UnitNames.RoleOf(modelUnit), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        what.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var nationLine = new DockPanel { Children = { new NationMark(modelUnit.Nation, IsFirstSide(modelUnit)) { Margin = new Thickness(0, 0, 6, 0) }, what } };
        var details = new StackPanel
        {
            Children =
            {
                PictureWithModelButton(modelUnit),
                name,
                nationLine,
                ListHeading(Texts.Get("Units.New.ComesWith")),
            },
        };
        foreach (string comes in ComesWithModel(modelUnit)) details.Children.Add(ListLine("✓", comes, "ok"));
        details.Children.Add(ListHeading(Texts.Get("Units.New.Kept")));
        details.Children.Add(ListLine("✓", Texts.Get("Units.New.Kept.Values"), "ok"));
        details.Children.Add(ListLine("✓", Texts.Get("Units.New.Kept.Weapons"), "ok"));
        details.Children.Add(ListHeading(Texts.Get("Units.New.NotCopied")));
        details.Children.Add(ListLine("–", Texts.Get("Units.New.NotCopied.Divisions"), "muted"));
        ModelDetails.Content = details;
    }

    /// <summary>Opens the 3D model viewer on a model unit; null when the viewer cannot show this game's models.</summary>
    private Action<Unit>? showModel;

    /// <summary>The weapons a squad's soldiers hold in the 3D Model step's view; null for none.</summary>
    private Func<Unit, IReadOnlyList<Models.ModelViewer.HeldWeapon>?>? heldBy;

    /// <summary>
    /// The model unit's picture, larger, with "Show 3D Model…" over its bottom right corner, to see the model the new unit
    /// takes. The button is left out when the viewer cannot show the unit's model.
    /// </summary>
    private FrameworkElement PictureWithModelButton(Unit unit)
    {
        var picture = new UnitPicture { Source = unit.PictureSource, Factory = unit.Factory, EnlargesSharply = true };
        if (showModel is null || unit.Look is null) return picture;
        var button = new Button { Content = Texts.Get("Units.Model.Menu.Show"), ToolTip = Texts.Get("Units.Model.Menu.Show.Tip"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 6) };
        Action<Unit> open = showModel;
        button.Click += (_, _) => open(unit);
        return new Grid { Children = { picture, button } };
    }

    /// <summary>What a new unit takes from its model unit: its model, showroom view, card picture, type, and its row in the deck builder when it has one.</summary>
    private List<string> ComesWithModel(Unit chosen)
    {
        List<string> comes =
        [
            Texts.Get("Units.New.ComesWith.Model"),
            Texts.Get("Units.New.ComesWith.Showroom"),
            Texts.Get("Units.New.ComesWith.Picture"),
            Texts.Get("Units.New.ComesWith.Type", ("type", UnitNames.Factory(chosen.Factory))),
        ];
        if (chosen.UpgradesFrom is string upgrade)
            comes.Add(Texts.Get("Units.New.ComesWith.Upgrade", ("unit", units.FirstOrDefault(unit => unit.Descriptor == upgrade)?.Name ?? upgrade)));
        return comes;
    }

    /// <summary>A heading of the model unit's details: bold, in the accent colour, with a line under it.</summary>
    private static Bevel ListHeading(string text)
    {
        var words = new TextBlock { Text = text, FontWeight = FontWeights.Bold };
        words.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var heading = new Bevel { Child = words, Edges = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 2), Margin = new Thickness(0, 12, 0, 4) };
        heading.SetResourceReference(Bevel.BottomRightProperty, "line");
        return heading;
    }

    /// <summary>A line of the model unit's details: a mark (✓ or –) in its colour, then the words.</summary>
    private static DockPanel ListLine(string mark, string text, string markColour)
    {
        var markText = new TextBlock { Text = mark, Width = 14 };
        markText.SetResourceReference(TextBlock.ForegroundProperty, markColour);
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (markColour == "muted") words.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new DockPanel { Margin = new Thickness(0, 1, 0, 1), Children = { markText, words } };
    }

    /// <summary>A click on a model unit chooses it; a double-click chooses it and goes on.</summary>
    private void ModelPressed(object sender, MouseButtonEventArgs e)
    {
        if (ModelAt(e.OriginalSource) is not Unit unit) return;
        e.Handled = true;
        ChooseModel(unit);
        if (e.ClickCount == 2) GoOn();
    }

    /// <summary>Chooses a model unit: the list shows it chosen, and the details show it.</summary>
    private void ChooseModel(Unit unit)
    {
        modelUnit = unit;
        chosenTile.SetAll([unit]);
        ModelChanged?.Invoke();
        ShowModelDetails();
        ShowButtons();
    }

    /// <summary>The unit of the row or tile under the mouse; null elsewhere.</summary>
    private static Unit? ModelAt(object? source)
    {
        for (DependencyObject? at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is ModelRow { Unit: Unit inRow }) return inRow;
            if (at is UnitTile tile) return tile.Unit;
        }
        return null;
    }

    /// <summary>Waits for a pause in the typing before the units are found, as the Armory's Find does: each letter no longer redraws the list.</summary>
    private readonly System.Windows.Threading.DispatcherTimer searchPause = new() { Interval = TimeSpan.FromMilliseconds(160) };

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (searchPause.Tag is null)
        {
            searchPause.Tag = true;
            searchPause.Tick += (_, _) =>
            {
                searchPause.Stop();
                if (filter.Text == SearchBox.Text.Trim()) return;
                filter.Text = SearchBox.Text.Trim();
                ShowFound();
            };
        }
        searchPause.Stop();
        if (fillingLists) return;
        searchPause.Start();
    }

    /// <summary>
    /// The units found, after the text typed changed: the list, and how many units each nation and type tab would show.
    /// </summary>
    /// <remarks>
    /// Tuned for speed: the nations' rows and the type tabs stay as they are, and only their counts are written again.
    /// Building them anew at each change took most of the time a letter typed took to show. Keep it that way when tidying.
    /// </remarks>
    private void ShowFound()
    {
        ShowCounts();
        FillModelList();
        ShowModelDetails();
        ShowButtons();
    }

    /// <summary>Each nation's count in the nation list, by side and nation, and each type tab's, by type ("" for ALL): written again as the text typed changes.</summary>
    private readonly Dictionary<(string Side, string Nation), TextBlock> nationCountTexts = [];
    private readonly Dictionary<string, System.Windows.Documents.Run> factoryCountTexts = [];

    /// <summary>Writes the counts in the nation list and on the type tabs again, as the filters leave them now.</summary>
    private void ShowCounts()
    {
        foreach (IGrouping<string, KeyValuePair<(string Side, string Nation), TextBlock>> side in nationCountTexts.GroupBy(row => row.Key.Side))
        {
            Dictionary<string, int> counts = filter.NationCounts(units, side.Key);
            foreach (KeyValuePair<(string Side, string Nation), TextBlock> row in side) row.Value.Text = Texts.Number(counts.GetValueOrDefault(row.Key.Nation));
        }
        Dictionary<string, int> byFactory = filter.FactoryCounts(units);
        foreach ((string factory, System.Windows.Documents.Run count) in factoryCountTexts)
            count.Text = " " + Texts.Number(factory == "" ? byFactory.Values.Sum() : byFactory.GetValueOrDefault(factory));
    }

    private void RoleFilterChosen(object sender, SelectionChangedEventArgs e)
    {
        if (fillingLists) return;
        filter.Role = (RoleFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        FillModels();
    }

    /// <summary>Cards or Table clicked: the units are shown that way, and are the next time the window opens.</summary>
    private void ViewClicked(object sender, RoutedEventArgs e)
    {
        showsCards = ReferenceEquals(sender, CardsViewButton);
        AppData.Current.State["newUnitView"] = showsCards ? "cards" : "table";
        AppData.Current.SaveState();
        FillModelList();
    }

    /// <summary>The list was resized: in the Cards view, the rows are made again when a different number of tiles fits across.</summary>
    private void ModelListResized(object sender, SizeChangedEventArgs e)
    {
        if (showsCards && IsOpen && CardRowView.ColumnsFor(ZoomedModelWidth) != cardColumns) FillModelList();
    }

    // ---- step 2: name and nation ----

    /// <summary>
    /// The Name and Nation step, for the model unit chosen: the nations of the game, the model unit's chosen at first (a name
    /// typed and a picture chosen stay); the roles, the model unit's chosen at first.
    /// </summary>
    private void FillNameStep()
    {
        if (modelUnit is null) return;
        fillingLists = true;
        string nationBefore = ChosenNation() ?? modelUnit.Nation;
        NationChoice.Items.Clear();
        foreach (string side in UnitNames.SidesOf(game))
            foreach (string nation in units.Where(unit => unit.Side == side).Select(unit => unit.Nation).Distinct().OrderBy(UnitNames.Nation, StringComparer.Create(Texts.Catalog.Culture, true)))
            {
                // the nation's mark shows on the tile beside it
                var item = new ComboBoxItem { Tag = nation, Content = UnitNames.Nation(nation) + " (" + UnitNames.Side(side) + ")" };
                NationChoice.Items.Add(item);
                if (nation == nationBefore) NationChoice.SelectedItem = item;
            }
        // the role chosen stays while the model unit does; another model unit starts on its own role
        string roleBefore = ReferenceEquals(nameStepFilledFor, modelUnit) ? ChosenRole() ?? modelUnit.Role : modelUnit.Role;
        nameStepFilledFor = modelUnit;
        RoleChoice.Items.Clear();
        foreach ((string code, string name) in RolesOf(units))
        {
            var item = new ComboBoxItem { Content = name, Tag = code };
            RoleChoice.Items.Add(item);
            if (code == roleBefore) RoleChoice.SelectedItem = item;
        }
        fillingLists = false;
        // named after the unit, so it is plain whose picture it is
        ModelPictureChoice.Content = Texts.Get("Units.New.Picture.Model", ("unit", modelUnit.Name));
        ModelOfText.Text = Texts.Get("Units.New.ModelOf", ("type", UnitNames.Factory(modelUnit.Factory)), ("unit", modelUnit.Name));
    }

    private string? ChosenNation() => (NationChoice.SelectedItem as ComboBoxItem)?.Tag as string;

    private string? ChosenRole() => (RoleChoice.SelectedItem as ComboBoxItem)?.Tag as string;

    /// <summary>A nation's side, as its units have it.</summary>
    private string SideOf(string nation) => units.FirstOrDefault(unit => unit.Nation == nation)?.Side ?? modelUnit?.Side ?? "";

    private void NameChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsOpen) return;
        ShowPreview();
        ShowButtons();
        // the 3D Model step names the folder its files go into after the unit
        OwnModelStep.Descriptor = DescriptorSoFar();
        OwnModelStep.ShowDestination();
    }

    /// <summary>The new unit's descriptor as the name typed so far makes it; null while there is no name.</summary>
    private string? DescriptorSoFar() =>
        modelUnit is not null ? ModUnit.NewDescriptor(ChosenName(), ChosenNation() ?? modelUnit.Nation, takenDescriptors, AppData.Current.NamePrefix, ModUnit.KindOf(modelUnit.Descriptor)) : null;

    /// <summary>The name typed, or the one the box shows greyed while it is empty ("NEW UNIT").</summary>
    private string ChosenName() => NameBox.Text.Trim() is { Length: > 0 } typed ? typed : Texts.Get("Units.New.Unnamed");

    private void DetailChosen(object sender, SelectionChangedEventArgs e)
    {
        if (!fillingLists && IsOpen) ShowPreview();
    }

    /// <summary>"The model unit's": the model unit's card picture again.</summary>
    private void ModelPictureClicked(object sender, RoutedEventArgs e)
    {
        pictureFile = null;
        ModelPictureChoice.IsChecked = true;
        OwnPictureChoice.IsChecked = false;
        ShowPreview();
    }

    /// <summary>"My own…": a picture of the user's own, kept as a .png the game's tools read; when none is chosen, the model unit's stays.</summary>
    private void OwnPictureClicked(object sender, RoutedEventArgs e)
    {
        string? kept = choosePicture();
        if (kept is not null) pictureFile = kept;
        OwnPictureChoice.IsChecked = pictureFile is not null;
        ModelPictureChoice.IsChecked = pictureFile is null;
        ShowPreview();
    }

    /// <summary>The new unit's tile as it will model unit: its picture, name, nation and, once given, cost; and the picture file chosen.</summary>
    private void ShowPreview()
    {
        if (modelUnit is null) return;
        string nation = ChosenNation() ?? modelUnit.Nation;
        var unit = new Unit
        {
            Descriptor = "Descriptor_Unit_" + AppData.Current.NamePrefix + "_",
            Name = ChosenName(),
            Nation = nation,
            Side = SideOf(nation),
            Factory = modelUnit.Factory,
            Role = ChosenRole() ?? modelUnit.Role,
            // an empty box keeps the model unit's cost
            Cost = StatGiven("Units.Stat.Cost") ?? modelUnit.Cost,
            PictureSource = pictureFile ?? modelUnit.PictureSource,
        };
        bool firstSide = IsFirstSide(unit);
        if (preview is null) preview = new UnitTile(unit, firstSide, new UnitSelection()) { Cursor = Cursors.Arrow };
        else preview.Show(unit, firstSide);
        PreviewSlot.Content = preview;
        PictureFileText.Text = pictureFile is null ? "" : System.IO.Path.GetFileName(pictureFile);
        PictureFileText.ToolTip = pictureFile;
    }

    // ---- step 3: the stats ----

    /// <summary>The values the Stats step asks for, by category, as the Unit pane shows them.</summary>
    private static IReadOnlyList<(string Category, StatField[] Fields)> StatCategories(GameTitle game)
    {
        string? speedIn = game == GameTitle.Warno ? Texts.Get("Units.New.KilometresPerHour") : null;
        return
        [
            (Texts.Get("Units.Pane.Overview"),
            [
                new("Units.Stat.Cost", unit => unit.Cost, true, null, (made, value) => made.Cost = (int)value),
                new("Units.Stat.Strength", unit => unit.Strength, true, null, (made, value) => made.Strength = (int)value),
                // squads only
                new("Units.Stat.Soldiers", unit => unit.Soldiers, true, null, (made, value) => made.Soldiers = (int)value, OneOrMore: true),
                new("Units.Stat.Speed", unit => unit.Speed, game == GameTitle.Warno, speedIn, (made, value) => made.Speed = value),
                new("Units.Stat.RoadSpeed", unit => unit.RoadSpeed, true, Texts.Get("Units.New.KilometresPerHour"), (made, value) => made.RoadSpeed = (int)value),
                new("Units.Stat.Optics", unit => unit.Optics, false, null, (made, value) => made.Optics = value),
                new("Units.Stat.Stealth", unit => unit.Stealth, false, null, (made, value) => made.Stealth = value),
                new("Units.Pane.Fuel", unit => unit.Fuel, true, null, (made, value) => made.Fuel = (int)value),
                new("Units.Pane.Autonomy", unit => unit.Autonomy, true, Texts.Get("Units.New.Seconds"), (made, value) => made.Autonomy = (int)value, OneOrMore: true),
                new("Units.Pane.Vision", unit => unit.Vision, false, null, (made, value) => made.Vision = value),
                // aircraft only, in percent: -30 is the game's -0.3
                new("Units.Stat.Ecm", unit => unit.Flies ? unit.Ecm : null, false, null, (made, value) => made.Ecm = value, IsPercent: true),
            ]),
            (Texts.Get("Units.Pane.Armor"),
            [
                new("Units.Pane.Front", unit => unit.Armor.Front, true, null, (made, value) => made.FrontArmor = (int)value, families => families.Front),
                new("Units.Pane.Sides", unit => unit.Armor.Sides, true, null, (made, value) => made.SideArmor = (int)value, families => families.Sides),
                new("Units.Pane.Rear", unit => unit.Armor.Rear, true, null, (made, value) => made.RearArmor = (int)value, families => families.Rear),
                new("Units.Pane.Top", unit => unit.Armor.Top, true, null, (made, value) => made.TopArmor = (int)value, families => families.Top),
            ]),
        ];
    }

    /// <summary>
    /// The Stats step, for the model unit chosen: a box for each value the model unit has (a unit without fuel, say, is not asked
    /// for it), under the Unit pane's categories, each empty, with the model unit's value in it, dim: an empty box
    /// keeps that value. Values already typed stay when the model unit is the same.
    /// </summary>
    private void FillStatsStep()
    {
        if (modelUnit is null) return;
        Dictionary<string, string> typed = statBoxes.ToDictionary(each => each.Field.Name, each => each.Box.Text);
        statBoxes.Clear();
        StatsPanel.Children.Clear();
        foreach ((string category, StatField[] fields) in StatCategories(game))
        {
            StatField[] asked = [.. fields.Where(field => field.Read(modelUnit) is not null)];
            if (asked.Length == 0) continue;
            var heading = new Bevel { Style = (Style)FindResource("Heading"), Child = new TextBlock { Text = category }, Margin = new Thickness(0, StatsPanel.Children.Count == 0 ? 0 : 10, 0, 0) };
            StatsPanel.Children.Add(heading);
            var grid = new Grid();
            foreach (GridLength width in new[] { new GridLength(130), new GridLength(110), new GridLength(50) })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            foreach (StatField field in asked) AddStatRow(grid, field, typed.GetValueOrDefault(field.Name) ?? "");
            StatsPanel.Children.Add(grid);
        }
        ShowRoadSpeedKept();
    }

    /// <summary>The road speed an empty box keeps: the base unit's, or the one the speed typed takes along (<see cref="UnitValues.RoadSpeedAt"/>).</summary>
    private void ShowRoadSpeedKept()
    {
        if (modelUnit is not null && statBoxes.FirstOrDefault(each => each.Field.Name == "Units.Stat.RoadSpeed").Box is TextBox box)
            box.Tag = UnitNumbers.Of(UnitValues.RoadSpeedAt(StatGiven("Units.Stat.Speed"), modelUnit), 0);
    }

    /// <summary>A value's row: its name, and its box, with the model unit's value in it, dim, while it is empty; then what it is in.</summary>
    private void AddStatRow(Grid grid, StatField field, string text)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new TextBlock { Text = Texts.Get(field.Name), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        string modelValue = field.IsPercent ? UnitNumbers.Percent(field.Read(modelUnit!))
            : field.IsWhole ? UnitNumbers.Of(field.Read(modelUnit!), 0) : UnitNumbers.Of(field.Read(modelUnit!), 2);
        // the text box's hint (its Tag) shows the value an empty box keeps
        var box = new TextBox { Text = text, Tag = modelValue, Margin = new Thickness(0, 3, 0, 3), ToolTip = StatTip(field) };
        box.TextChanged += (_, _) => StatTyped(box, field);
        var unitText = new TextBlock { Text = field.In ?? "", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        unitText.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        Place(grid, name, row, 0);
        Place(grid, box, row, 1);
        Place(grid, unitText, row, 2);
        statBoxes.Add((field, box));
        ShowStatBox(box, field);
    }

    private static void Place(Grid grid, UIElement cell, int row, int column)
    {
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    /// <summary>A value typed: its box shows whether it is one the game takes, and Create follows.</summary>
    private void StatTyped(TextBox box, StatField field)
    {
        ShowStatBox(box, field);
        if (field.Name == "Units.Stat.Cost") ShowPreview();
        if (field.Name == "Units.Stat.Speed") ShowRoadSpeedKept();
        ShowButtons();
    }

    /// <summary>A box with text that is not a value the game takes is outlined in the caution colour.</summary>
    private void ShowStatBox(TextBox box, StatField field)
    {
        bool wrong = box.Text.Trim() != "" && ValueOf(box.Text, field) is null;
        // two pixels wide, so the box stands out among the others
        if (wrong)
        {
            box.SetResourceReference(BorderBrushProperty, "caution");
            box.BorderThickness = new Thickness(2);
        }
        else
        {
            box.ClearValue(BorderBrushProperty);
            box.ClearValue(BorderThicknessProperty);
        }
    }

    /// <summary>
    /// A value typed, when the game takes it: 0 or more, and for a value the game writes as a whole number, a whole
    /// number; for an armour side, a level its armour family allows (<see cref="ArmorLevels"/>). Typed as the app
    /// writes numbers in its language, or with a "." for the decimals.
    /// </summary>
    private double? ValueOf(string text, StatField field)
    {
        // the minus sign the app shows ("−20%") is taken as well as the keyboard's
        string trimmed = text.Trim().Replace('−', '-');
        if (field.IsPercent && trimmed.EndsWith('%')) trimmed = trimmed[..^1].TrimEnd();
        if (Data.TypedNumber.Read(trimmed, Texts.Catalog.Culture) is not double value) return null;
        // a percentage from -100% to 100%, kept as the game's fraction
        if (field.IsPercent) return value is < -100 or > 100 ? null : Math.Round(value / 100, 10);
        if (value < (field.OneOrMore ? 1 : 0)) return null;
        // generation stops on a WARNO unit with no stealth
        if (value == 0 && field.Name == "Units.Stat.Stealth" && game != Data.Game.GameTitle.SteelDivision2) return null;
        if (field.IsWhole && (value != Math.Floor(value) || value > int.MaxValue)) return null;
        if (FamilyOf(field) is string family && !ArmorLevels.Allows(armorLevels, family, (int)value)) return null;
        return value;
    }

    /// <summary>The model unit's armour family for an armour side's box; null for other values.</summary>
    private string? FamilyOf(StatField field) => field.Family is null || modelUnit is null ? null : field.Family(modelUnit.ArmorFamilies);

    /// <summary>
    /// A box's tooltip: what it takes; for an armour side, the levels its armour family allows, as the game's
    /// DamageResistance.ndf gives them.
    /// </summary>
    private string StatTip(StatField field)
    {
        if (FamilyOf(field) is string family && ArmorLevels.RangeOf(armorLevels, family) is (int lowest, int highest))
            return Texts.Get("Units.New.Stat.Armor.Tip", ("family", UnitNames.ArmorFamily(family)), ("lowest", lowest), ("highest", highest));
        if (field.IsPercent) return Texts.Get("Units.New.Stat.Percent.Tip");
        if (field.OneOrMore) return Texts.Get("Units.New.Stat.OneOrMore.Tip");
        return Texts.Get(field.IsWhole ? "Units.New.Stat.Whole.Tip" : "Units.New.Stat.Decimal.Tip");
    }

    /// <summary>Whether every value typed is one the game takes; an empty box keeps the model unit's value.</summary>
    private bool StatsAreValid() => statBoxes.All(each => each.Box.Text.Trim() == "" || ValueOf(each.Box.Text, each.Field) is not null);

    /// <summary>A value given in the Stats step, by its name; null when it is not (yet).</summary>
    private double? StatGiven(string name) =>
        statBoxes.Where(each => each.Field.Name == name).Select(each => ValueOf(each.Box.Text, each.Field)).FirstOrDefault();

    // ---- step 4: the weapons ----

    /// <summary>
    /// The Weapons step: the model unit's loadout in the weapons editor, with the changes made so far; another model
    /// unit chosen since starts it again, as the changes are by places in its model's loadout.
    /// </summary>
    private void FillWeaponsStep()
    {
        if (modelUnit is null || weaponsSource is null) return;
        if (!ReferenceEquals(weaponsFor, modelUnit))
        {
            pendingWeapons.Clear();
            // a unit the open mod changes: the new one starts with the mod's changes to its weapons
            pendingWeapons.Changes.AddRange(weaponsSource.ModChangesOf(modelUnit));
            weaponsFor = modelUnit;
        }
        pendingWeapons.UnitName = ChosenName();
        pendingWeapons.Soldiers = (int?)StatGiven("Units.Stat.Soldiers");
        pendingWeapons.UnitDescriptor = ModUnit.NewDescriptor(ChosenName(), ChosenNation() ?? modelUnit.Nation, takenDescriptors, AppData.Current.NamePrefix, ModUnit.KindOf(modelUnit.Descriptor));
        // a unit with no weapons (a supply truck) says so, as the Unit pane does, rather than that its loadout can't be read
        WeaponsPanel.Content = weaponsSource.WeaponsEditorFor(modelUnit, pendingWeapons, FillWeaponsStep)
            ?? (object)Units.UnitPane.Muted(modelUnit.Weapons.Count == 0 ? Texts.Get("Units.NoWeapons")
                : Texts.Get("Units.New.Weapons.NotKnown", ("unit", modelUnit.Name)), new Thickness(0));
        WeaponChecksPanel.Content = weaponsSource.WeaponChecksFor(modelUnit, pendingWeapons, FillWeaponsStep);
    }

    // ---- making it ----

    private void CreateClicked(object sender, RoutedEventArgs e) => Create();

    /// <summary>The unit made from what the steps give; the window closes unless it was refused.</summary>
    private void Create()
    {
        if (!CreateButton.IsEnabled || modelUnit is null) return;
        string name = ChosenName();
        string nation = ChosenNation() ?? modelUnit.Nation;
        string role = ChosenRole() ?? modelUnit.Role;
        // only what the user changed is kept: the rest stays the model unit's
        var made = new ModUnit
        {
            Descriptor = ModUnit.NewDescriptor(name, nation, takenDescriptors, AppData.Current.NamePrefix, ModUnit.KindOf(modelUnit.Descriptor)),
            Prefix = UnitValues.Kept(AppData.Current.NamePrefix),
            MadeFrom = modelUnit.Descriptor,
            Name = name,
            Nation = nation == modelUnit.Nation ? null : nation,
            Side = nation == modelUnit.Nation ? null : SideOf(nation),
            Role = role == modelUnit.Role ? null : role,
            PictureFile = pictureFile,
        };
        // a model of the user's own, its files kept with the app's pictures; those kept now go again if the unit is refused
        var keptNow = new List<string>();
        if (TakesOwnModels && ReferenceEquals(ownModelFor, modelUnit) && OwnModelStep.UsesOwn)
        {
            try
            {
                made.OwnModel = OwnModelStep.Keep(made.Descriptor, (bytes, fileName) =>
                {
                    string kept = keepModelFile(bytes, fileName);
                    keptNow.Add(kept);
                    return kept;
                });
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                HintText.Text = Texts.Get("Units.OwnModel.NotKept", ("problem", problem.Message));
                HintText.SetResourceReference(TextBlock.ForegroundProperty, "warn");
                DeleteKept(keptNow);
                return;
            }
        }
        foreach ((StatField field, TextBox box) in statBoxes)
            if (ValueOf(box.Text, field) is double value) field.Give(made, value);
        // the weapons changed in the Weapons step, for this model unit; none when it was not shown for it
        if (ReferenceEquals(weaponsFor, modelUnit) && pendingWeapons.Changes.Count > 0)
        {
            made.LoadoutChanges = [.. pendingWeapons.Changes];
            made.LoadoutFrom = weaponsSource?.LoadoutOfModel(modelUnit)?.Descriptor;
        }
        // the Weapons step not shown for it: the mod's changes to the model unit's weapons still come with it
        else if (!ReferenceEquals(weaponsFor, modelUnit) && weaponsSource?.ModChangesOf(modelUnit) is { Count: > 0 } modChanges)
        {
            made.LoadoutChanges = [.. modChanges];
            made.LoadoutFrom = weaponsSource.LoadoutOfModel(modelUnit)?.Descriptor;
        }
        List<ModWeapon> copies = ReferenceEquals(weaponsFor, modelUnit) ? [.. pendingWeapons.Copies] : [];
        if (create(made, copies)) Close();
        // refused (a file missing on the Files tab): each try would otherwise leave another copy of the model's files behind
        else DeleteKept(keptNow);
    }

    /// <summary>Deletes the model files kept for a unit that was not made after all.</summary>
    private static void DeleteKept(List<string> files)
    {
        foreach (string file in files)
        {
            try { File.Delete(file); }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Closes the window, letting go of its cards and preview, which hold the units' pictures: nothing of a closed
    /// window is on screen, and opening it fills everything again.
    /// </summary>
    private void Close()
    {
        Visibility = Visibility.Collapsed;
        ModelList.ItemsSource = null;
        PreviewSlot.Content = null;
        preview = null;
        units = [];
        OwnModelStep.Close();
        ownModelFor = null;
    }

    // ---- for the workbench's checks, which drive the window without a mouse ----

    /// <summary>Chooses a model unit, as a click on it does.</summary>
    internal void ChooseModelNow(Unit unit) => ChooseModel(unit);

    /// <summary>Next, as its button does.</summary>
    internal void GoOnNow() => GoOn();

    /// <summary>Types the unit's name.</summary>
    internal void TypeNameNow(string name) => NameBox.Text = name;

    /// <summary>Types the same value into every box of the Stats step; how many boxes there are.</summary>
    internal int GiveEveryStatNow(string value)
    {
        foreach ((_, TextBox box) in statBoxes) box.Text = value;
        return statBoxes.Count;
    }

    /// <summary>Whether Next and Create can be clicked now.</summary>
    internal (bool Next, bool Create) ButtonsNow => (NextButton.IsEnabled, CreateButton.IsEnabled);

    /// <summary>Create, as its button does; from the Stats step, through the Weapons step, its weapons left as they are.</summary>
    internal void CreateNow()
    {
        if (step == Step.Stats) GoOn();
        Create();
    }

    private void CancelClicked(object sender, RoutedEventArgs e) => _ = CloseAsking();

    /// <summary>Whether a question about dropping the entries is open, so a second click or key does not ask again.</summary>
    private bool askingToClose;

    /// <summary>
    /// Closes the window by Cancel, ×, Escape or a click outside it: once a unit to copy is chosen or a name typed, it
    /// asks first, as the rule window does, since a stray click would otherwise drop all five steps' entries.
    /// </summary>
    private async Task CloseAsking()
    {
        if (askingToClose || !IsOpen) return;
        bool begun = modelUnit is not null || NameBox.Text.Trim() != "";
        if (begun)
        {
            askingToClose = true;
            try
            {
                if (!await MainView.Of(this).Messages.Confirm(Texts.Get("Rules.DiscardChanges"), Texts.Get("Rules.Discard"), DialogIcon.Warning)) return;
            }
            finally { askingToClose = false; }
        }
        Close();
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _ = CloseAsking();
        }
        else if (e.Key == Key.Enter && step == Step.Weapons && CreateButton.IsEnabled)
        {
            e.Handled = true;
            Create();
        }
        else if (e.Key == Key.Enter && step != Step.Weapons && NextButton.IsEnabled)
        {
            e.Handled = true;
            GoOn();
        }
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Backdrop)) _ = CloseAsking();
    }

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    /// <summary>1000 pixels wide, or 96% of the window when it is narrower.</summary>
    private void BackdropResized(object sender, SizeChangedEventArgs e) => FitWidth();

    /// <summary>
    /// The widest the window is made on the steps with lists to look through (Model, Weapons), about twice the first
    /// window's size; on the steps with a few boxes (Name and Nation, Stats), as wide as the first; and the tallest its
    /// steps are.
    /// </summary>
    private const double WidestWindow = 1600, WidestForBoxes = 1000, TallestStep = 760;

    /// <summary>The room the title, the steps and the foot take above and below a step.</summary>
    private const double TitleAndFoot = 130;

    /// <summary>
    /// The window's size: 1600 pixels wide for Model and Weapons, 1000 for Name and Nation and Stats, which have only a
    /// few boxes; steps up to 760 tall; less in a smaller main window (96% of its width, and of its height with the
    /// title and foot).
    /// </summary>
    private void FitWidth()
    {
        if (Backdrop.ActualWidth <= 0) return;
        ShowFullSizeButton();
        if (isFullSize)
        {
            // as large as the app's window, on every step: the steps take all the height the title and foot leave
            Box.Width = Backdrop.ActualWidth;
            Box.MaxHeight = Backdrop.ActualHeight;
            double all = Math.Max(LeastStepHeight, Backdrop.ActualHeight - TitleAndFoot);
            ModelStep.Height = WeaponsStep.Height = OwnModelStep.Height = all;
            StatsStep.MaxHeight = all;
            FitSideColumns(Box.Width - Box.Padding.Left - Box.Padding.Right);
            return;
        }
        double widest = step is Step.Model or Step.OwnModel or Step.Weapons ? WidestWindow : WidestForBoxes;
        Box.Width = Math.Min(widest, (Backdrop.ActualWidth + 20) * 0.96);
        // never higher than the main window: the step gives up height, so the buttons at the foot always show
        Box.MaxHeight = Backdrop.ActualHeight * 0.96;
        double stepHeight = Math.Max(LeastStepHeight, Math.Min(TallestStep, Backdrop.ActualHeight * 0.96 - TitleAndFoot));
        ModelStep.Height = stepHeight;
        StatsStep.MaxHeight = stepHeight;
        WeaponsStep.Height = stepHeight;
        OwnModelStep.Height = Math.Max(stepHeight, Math.Min(TallestStep + 80, Backdrop.ActualHeight * 0.96 - TitleAndFoot));
        FitSideColumns(Box.Width - Box.Padding.Left - Box.Padding.Right);
    }

    /// <summary>Whether the window fills the app's window, chosen with its full-size button; never kept, so it always opens at its usual size.</summary>
    private bool isFullSize;

    /// <summary>The button as Windows draws a title bar's: "maximize" at the usual size, "restore" at full size.</summary>
    private void ShowFullSizeButton()
    {
        FullSizeButton.Content = isFullSize ? "\uE923" : "\uE922";
        FullSizeButton.ToolTip = Texts.Get(isFullSize ? "Main.Restore.Tip" : "Main.Maximize.Tip");
        System.Windows.Automation.AutomationProperties.SetName(FullSizeButton, (string)FullSizeButton.ToolTip);
    }

    private void FullSizeClicked(object sender, RoutedEventArgs e)
    {
        isFullSize = !isFullSize;
        FitWidth();
    }

    /// <summary>The least height a step is given, in a very small main window.</summary>
    private const double LeastStepHeight = 160;

    /// <summary>The room the Model step's list of units keeps before its side columns give up any.</summary>
    private const double ListRoom = 360;

    /// <summary>
    /// The Model step's side columns (the filters, 220 wide, and the unit chosen, 320) as wide as they are while the list
    /// between them has <see cref="ListRoom"/>; in a smaller window they narrow first, each in its share, down to a
    /// third of their width. The new unit's tile on the later steps narrows the same way.
    /// </summary>
    private void FitSideColumns(double inside)
    {
        const double filters = 220, details = 320, gaps = 24;
        double spare = Math.Max(0, inside - gaps - ListRoom);
        double share = Math.Clamp(spare / (filters + details), 1.0 / 3, 1);
        ModelFiltersColumn.Width = new GridLength(Math.Floor(filters * share));
        ModelDetailsColumn.Width = new GridLength(Math.Floor(details * share));
        PreviewColumn.Width = new GridLength(Math.Floor(Math.Clamp(inside * 0.4, 230.0 / 2, 230)));
    }
}

/// <summary>
/// A model unit's row in the New Unit window's Table view: its picture, nation's mark, name, role and cost. Under the mouse
/// it takes the selection colour; the model unit chosen, the hover colour.
/// </summary>
public sealed class ModelRow : Bevel
{
    private readonly Grid cells = new();
    private ModelLine? line;

    /// <summary>Builds the row when the list gives it its line.</summary>
    public ModelRow()
    {
        Edges = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(6, 2, 6, 2);
        SetResourceReference(BottomRightProperty, "line");
        Child = cells;
        Cursor = Cursors.Hand;
        foreach (GridLength width in new[] { new GridLength(54), GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(130), new GridLength(44) })
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        DataContextChanged += (_, _) => Build();
        MouseEnter += (_, _) => ShowState();
        MouseLeave += (_, _) => ShowState();
        Loaded += (_, _) => { if (line is not null) line.Window.ModelChanged += ShowState; ShowState(); };
        Unloaded += (_, _) => { if (line is not null) line.Window.ModelChanged -= ShowState; };
    }

    /// <summary>The unit shown.</summary>
    public Unit? Unit => line?.Unit;

    private void Build()
    {
        if (line is not null && IsLoaded) line.Window.ModelChanged -= ShowState;
        cells.Children.Clear();
        line = DataContext as ModelLine;
        if (line is null) return;
        if (IsLoaded) line.Window.ModelChanged += ShowState;
        Unit unit = line.Unit;
        var name = new TextBlock { Text = unit.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var role = new TextBlock { Text = UnitNames.RoleOf(unit), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        role.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var cost = new TextBlock { Text = unit.Cost is null ? "" : UnitNumbers.Of(unit.Cost), FontSize = 12, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        cost.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
        Place(new UnitPicture { Source = unit.PictureSource, Factory = unit.Factory, Width = 54 }, 0, 0);
        Place(new NationMark(unit.Nation, line.Window.IsFirstSide(unit)), 1, 8);
        Place(name, 2, 8);
        Place(role, 3, 8);
        Place(cost, 4, 8);
        // the whole name first, as it is cut short in a narrow window, then the descriptor
        ToolTip = unit.Name + "\n" + unit.Descriptor;
        ShowState();
    }

    /// <summary>Puts a cell in its column, some pixels after the one before.</summary>
    private void Place(FrameworkElement cell, int column, double gapBefore)
    {
        cell.Margin = new Thickness(gapBefore, 0, 0, 0);
        Grid.SetColumn(cell, column);
        cells.Children.Add(cell);
    }

    /// <summary>The hover colour when chosen, the selection colour under the mouse, else none.</summary>
    private void ShowState()
    {
        if (line is null) return;
        if (line.Window.IsChosen(line.Unit)) SetResourceReference(BackgroundProperty, "hover");
        else if (IsMouseOver) SetResourceReference(BackgroundProperty, "sel");
        else Background = Brushes.Transparent;
    }
}
