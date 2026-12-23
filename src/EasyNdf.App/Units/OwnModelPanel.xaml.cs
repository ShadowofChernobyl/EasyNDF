using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using EasyNdf.App.Controls;
using EasyNdf.App.Models;
using EasyNdf.App.Text;
using EasyNdf.Data.Game;
using EasyNdf.Data.Models;
using EasyNdf.Data.Models.Fbx;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The 3D Model panel: the copied unit's own model, another game unit's model (picked from the game units' cards at
/// the right), or an .fbx file of the user's own for it (see <see cref="OwnModel"/>). A file picked is read with its pictures and shown in 3D as the copy the mod will carry
/// (parts renamed, points added, scaled), with the fine print that it is the file as picked. The copied unit's parts
/// that turn, fire or move are listed with the file's part for each, found by name; the checks say what is missing or
/// wrong, each with its fix where there is one. Only a model that cannot fit (a soldier's for a vehicle), or a unit
/// whose look is not a ground vehicle's, stops it being used.
/// </summary>
public partial class OwnModelPanel : UserControl
{
    private Unit? copied;
    private UnitSource? source;
    private CopiedModel? copiedModel;
    private PickedModel? picked;
    private ModelFit? fit;
    /// <summary>The farther levels' files of the user's own: for their own model, and for a game model (the unit's own, or a game unit's).</summary>
    private string? midFile, lowFile, gameMid, gameLow;

    /// <summary>The level the 3D view shows: High, Mid or Low.</summary>
    private string shownLevel = "High";
    private bool own, texturesOpen, problemsOpenTextures;
    private int reading;

    /// <summary>The game units whose cards show at the right.</summary>
    private IReadOnlyList<Unit> gameUnits = [];

    /// <summary>Those that are ground vehicles with a model, each with the first part its model lacks; null while they are read.</summary>
    private List<GameUnitModel>? gameModels;

    /// <summary>Stops the reading of the game units' models when the panel closes or opens for another unit.</summary>
    private CancellationTokenSource? gameModelsStop;

    /// <summary>The game unit whose model is chosen; null for the copied unit's own or a file.</summary>
    private Unit? gameUnit;

    /// <summary>The chosen game unit's model, once read.</summary>
    private CopiedModel? gameModel;

    /// <summary>Counts the game units chosen: a slow model's read, finishing after another was chosen, is dropped.</summary>
    private int gameReading;

    /// <summary>The card shown chosen: the copied unit's for its own model, the game unit's for its model, none for a file.</summary>
    private readonly UnitSelection chosenCard = new();

    private int cardColumns;

    /// <summary>The copied unit's kind (<see cref="GameUnitModels.Vehicle"/> or an <see cref="OwnModel.Kind"/>), once the game units are read; null before, or for none of these.</summary>
    private string? kind;

    private ModelRenderer? renderer;
    private readonly ModelCamera camera = new();
    private ModelMesh? shownMesh;

    public OwnModelPanel()
    {
        InitializeComponent();
        ListZoom.Attach(UnitCards, "ownModelCardsZoom", scale =>
        {
            cardsScale = scale;
            ListZoom.ScaleItems(UnitCards, scale);
            // fewer or more tiles fit across
            if (gameModels is not null) ShowCards();
        });
        wantedTexturesHeight = AppData.Current.State[TexturesHeightKey]?.GetValue<double>() is double kept and >= LeastListHeight ? kept : TexturesHeight;
        TexturesBox.Height = wantedTexturesHeight;
        PartsGrip.Target = PartsBox;
        PartsGrip.HeightChosen += ChoosePartsHeight;
        PartsGrip.HeightSettled += () =>
        {
            AppData.Current.State[PartsHeightKey] = PartsBox.Height;
            AppData.Current.SaveState();
        };
        if (AppData.Current.State[PartsHeightKey]?.GetValue<double>() is double keptParts && keptParts >= LeastListHeight) PartsBox.Height = keptParts;
        UnitCards.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(CardPressed), handledEventsToo: true);
        TexturesGrip.Target = TexturesBox;
        TexturesGrip.HeightChosen += ChooseTexturesHeight;
        TexturesGrip.HeightSettled += () =>
        {
            AppData.Current.State[TexturesHeightKey] = TexturesBox.Height;
            AppData.Current.SaveState();
        };
    }

    /// <summary>Where the parts list's height is kept, as the grip under it leaves it.</summary>
    private const string PartsHeightKey = "ownModelPartsHeight";

    /// <summary>The parts list's own height, which a double-click on the grip gives back.</summary>
    private const double PartsHeight = 230;

    /// <summary>
    /// The grip between the parts and the checks: the parts list takes the height asked for, from the checks under
    /// it, each keeping a few rows; a double-click gives it its own height back.
    /// </summary>
    private void ChoosePartsHeight(double? height)
    {
        double most = Math.Max(LeastListHeight, PartsBox.ActualHeight + ChecksScroller.ActualHeight - LeastListHeight);
        PartsBox.Height = height is double asked ? Math.Clamp(asked, LeastListHeight, most) : PartsHeight;
    }

    /// <summary>What the window puts in the foot's left cell, under the parts and checks.</summary>
    public object? FootLeft
    {
        get => GetValue(FootLeftProperty);
        set => SetValue(FootLeftProperty, value);
    }

    public static readonly DependencyProperty FootLeftProperty = DependencyProperty.Register(nameof(FootLeft), typeof(object), typeof(OwnModelPanel));

    /// <summary>What the window puts in the foot's right cell, under the game units: its Done and Cancel.</summary>
    public object? FootRight
    {
        get => GetValue(FootRightProperty);
        set => SetValue(FootRightProperty, value);
    }

    public static readonly DependencyProperty FootRightProperty = DependencyProperty.Register(nameof(FootRight), typeof(object), typeof(OwnModelPanel));

    /// <summary>Where the textures list's height is kept, as its grip leaves it.</summary>
    private const string TexturesHeightKey = "ownModelTexturesHeight";

    /// <summary>The textures list's own height, and the least either list keeps while the grip shares the room.</summary>
    private const double TexturesHeight = 130, LeastListHeight = 48;

    /// <summary>
    /// The grip under the textures: the list takes the height asked for, from the parts list under it, each keeping a
    /// few rows; a double-click gives it its own height back.
    /// </summary>
    private void ChooseTexturesHeight(double? height)
    {
        double most = Math.Max(LeastListHeight, TexturesBox.ActualHeight + PartsBox.ActualHeight - LeastListHeight);
        TexturesBox.Height = height is double asked ? Math.Clamp(asked, LeastListHeight, most) : TexturesHeight;
        wantedTexturesHeight = TexturesBox.Height;
    }

    /// <summary>The textures list's height as the grip left it; it is shown lower while the panel has no room for it.</summary>
    private double wantedTexturesHeight;

    private void SideResized(object sender, SizeChangedEventArgs e) => FitListsSoon();

    private void FitListsSoon() => Dispatcher.BeginInvoke(FitLists, System.Windows.Threading.DispatcherPriority.Loaded);

    /// <summary>
    /// Keeps a few rows of the parts list in view: a height kept for the textures list in a large window left the
    /// parts list none at all in a small one. The textures list gives up what the parts list is short of, and takes
    /// its own height back when there is room again.
    /// </summary>
    private void FitLists()
    {
        if (TexturesBox.Visibility != Visibility.Visible || !IsVisible) return;
        double height = TexturesBox.Height, room = PartsBox.ActualHeight - LeastListHeight;
        double fitted = room < -0.5 ? Math.Max(LeastListHeight, height + room)
            : room > 0.5 && height < wantedTexturesHeight ? Math.Min(wantedTexturesHeight, height + room) : height;
        if (Math.Abs(fitted - height) < 0.5) return;
        TexturesBox.Height = fitted;
        // a parts list with no height at all hides how much it is short of: looked at again once laid out
        FitListsSoon();
    }

    /// <summary>Raised when the choice or its checks change, for the window's buttons and hint.</summary>
    public event Action? Changed;

    /// <summary>Whether a model other than the copied unit's is chosen: a game unit's, or a file of the user's own (see <see cref="Keep"/>).</summary>
    public bool UsesOwn => squadMode ? SquadChanged : own || gameUnit is not null || (GameLevelsOpen && (gameMid is not null || gameLow is not null));

    /// <summary>
    /// Whether the choice cannot be used: a file of the user's own not picked, not read, or that cannot fit the unit;
    /// a game unit's model not read yet, or lacking a part the unit uses.
    /// </summary>
    public bool Blocks => squadMode ? SquadChanged && SquadBlocks : own ? picked is null || fit is null || fit.Blocks || copiedModel?.Look is null || copiedModel?.Mesh is null
        : gameUnit is not null && (gameModel?.Mesh is null || copiedModel?.Mesh is null || GameMissing().Count > 0
            // a ground vehicle's look is copied as the game has it; a squad's or aircraft's when the rules are made
            // (Steel Division 2's depiction is copied when the rules are made, SteelDivisionLooks.ModelFor)
            || (kind == GameUnitModels.Vehicle ? !SteelDivision && (gameModel.Look is null || copiedModel.Look is null || copiedModel.Key is null)
                : kind is null || gameUnit.Look?.Depiction is null || copied?.Look?.Depiction is null));

    private bool SteelDivision => source?.Game == GameTitle.SteelDivision2;

    /// <summary>The copied unit's single parts the chosen game unit's model lacks.</summary>
    private List<ExpectedPart> GameMissing() =>
        copiedModel?.Mesh is ModelMesh copiedMesh && gameModel?.Mesh is ModelMesh theirs
            ? ModelFit.MissingIn(ModelFit.ExpectedOf(copiedMesh), theirs.Nodes.Select(node => node.Name)) : [];

    /// <summary>The parts and points the file of the user's own lacks that WARNO won't start without; empty when none.</summary>
    public IReadOnlyList<string> MissingParts => !squadMode && own && fit is not null ? fit.MissingRequired : [];

    /// <summary>What the window's foot says of the choice.</summary>
    public string Hint
    {
        get
        {
            if (squadMode) return Texts.Get(!SquadChanged ? "Units.OwnModel.Hint.Copied" : SquadBlocks ? "Units.OwnModel.Hint.Blocked" : "Units.OwnModel.Hint.SquadList");
            if (gameUnit is not null) return Texts.Get(Blocks ? "Units.OwnModel.Hint.Blocked" : "Units.OwnModel.Hint.GameUnit", ("unit", gameUnit.Name));
            if (!own) return Texts.Get("Units.OwnModel.Hint.Copied");
            if (picked is null) return Texts.Get("Units.OwnModel.Hint.Pick");
            if (Blocks) return Texts.Get("Units.OwnModel.Hint.Blocked");
            int problems = fit?.Checks(picked.Mesh).Count(check => check.Level == CheckLevel.Problem) ?? 0;
            return problems > 0 ? Texts.Count("Units.OwnModel.Hint.Problems", problems, ("count", problems)) : Texts.Get("Units.OwnModel.Hint.Rules");
        }
    }

    /// <summary>The name of the unit changed, as the caption shows it; null for a new unit.</summary>
    private string? unitName;

    /// <summary>Shows the panel for a unit: its own model, or the model of the user's own it has.</summary>
    /// <param name="unit">The unit copied (for a new unit) or changed: its model's parts are the ones a file must have.</param>
    /// <param name="from">Where its model is read from.</param>
    /// <param name="current">The model of the user's own it has; null for its own.</param>
    /// <param name="units">The game's units, whose models the unit can take; their cards show at the right.</param>
    /// <param name="caption">The unit's name over the model; null for none (a new unit, with no name yet).</param>
    public void Open(Unit unit, UnitSource from, OwnModel? current, IReadOnlyList<Unit> units, string? caption)
    {
        ExitSquad();
        copied = unit;
        unitName = caption;
        source = from;
        opened = current;
        // Steel Division 2's vehicles take another game unit's model; a model of the user's own is not written for it yet
        bool steelDivision = from.Game == GameTitle.SteelDivision2;
        ImportButton.IsEnabled = !steelDivision;
        ImportButton.ToolTip = Texts.Get(steelDivision ? "Units.OwnModel.Own.SteelDivision.Tip" : "Units.OwnModel.Own.Tip");
        ToolTipService.SetShowOnDisabled(ImportButton, true);
        copiedModel = null;
        picked = null;
        fit = null;
        gameUnits = units;
        gameModels = null;
        gameModelsStop?.Cancel();
        gameModel = null;
        gameReading++;
        kind = null;
        // the game unit whose model the unit has, found by its descriptor; its card shows chosen
        // (a squad's own list of soldier models is shown once the unit is known to be a squad)
        gameUnit = current?.ModelOf is string modelOf ? units.FirstOrDefault(each => each.Descriptor == modelOf) : null;
        CaptionText.Text = caption ?? "";
        CaptionText.Visibility = caption is null ? Visibility.Collapsed : Visibility.Visible;
        FindBox.Text = "";
        // "Reading the game units' models…" until they are read
        ShowCards();
        keptName = current?.Model("High")?.Name;
        // a file of the user's own up close; else a game model, maybe with farther levels of the user's own
        own = current is not null && current.ModelOf is null && !current.IsSquadList && current.Model("High") is not null;
        midFile = own ? Found(current?.Model("Mid")?.Kept) : null;
        lowFile = own ? Found(current?.Model("Low")?.Kept) : null;
        gameMid = own || current is { IsSquadList: true } ? null : Found(current?.Model("Mid")?.Kept);
        gameLow = own || current is { IsSquadList: true } ? null : Found(current?.Model("Low")?.Kept);
        shownLevel = "High";
        levelModels.Clear();
        // the switch starts off each time: the units that can be picked first
        MissingSwitch.IsChecked = false;
        texturesOpen = false;
        problemsOpenTextures = false;
        camera.Yaw = 310;
        camera.Pitch = 18;
        camera.Zoom = 1;
        camera.Pan = Vector3.Zero;
        StatusText.Text = Texts.Get("Units.OwnModel.Reading");
        ShowAll();
        int attempt = ++reading;
        // a squad is laid out as one at once (its soldiers' list, a narrower window), not when the game units are read:
        // the window changed size and layout under the user as it opened
        if (!steelDivision && unit.Look is { Mesh: null, Mimetic: not null }) EnterSquad();
        _ = ReadCopied(unit, from, attempt);
        // a kept model's pictures carry the app's names: each is found by the name the model gives it
        keptPictures = current is null ? null : current.Files.Where(file => file.Level is null)
            .GroupBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => Found(group.First().Kept)!, StringComparer.OrdinalIgnoreCase);
        if (Found(current?.Model("High")?.Kept) is string kept) _ = ReadPicked(kept, attempt);
        if (gameUnit is not null) _ = ReadGameModel(gameUnit, from);
    }

    /// <summary>The name the model the unit has goes into the mod under; null once another file is picked.</summary>
    private string? keptName;

    /// <summary>The pictures of the model the unit has, by the names the model gives them; null once another file is picked.</summary>
    private Dictionary<string, string>? keptPictures;

    /// <summary>
    /// Where a kept file is now: at its path, or, once the app has moved it into its mod's folder (as it does a unit's
    /// pictures), found there by its name; the path as kept when it is in neither, so reading it says so.
    /// </summary>
    private static string? Found(string? kept)
    {
        if (kept is null || File.Exists(kept)) return kept;
        return ModFolders.FindPicture(System.IO.Path.GetFileName(kept)) ?? kept;
    }

    /// <summary>The descriptor of the unit the model is for, once known, for the folder its files go into.</summary>
    public string? Descriptor { get; set; }

    /// <summary>
    /// Whether the unit is still being made and has no name yet (the New Unit window, whose 3D Model step comes before
    /// its Name step): the folder is then shown with the name to come, not with the copied unit's, which it never is.
    /// </summary>
    public bool AwaitsName { get; set; }

    /// <summary>Shows the folder the model's files go into again, after <see cref="Descriptor"/> changed.</summary>
    public void ShowDestination()
    {
        if (!squadMode) ShowFileBox();
    }

    /// <summary>Lets go of the 3D view and the files read, when the window closes.</summary>
    public void Close()
    {
        ExitSquad();
        reading++;
        gameReading++;
        gameModelsStop?.Cancel();
        gameModels = null;
        gameModel = null;
        UnitCards.ItemsSource = null;
        renderer?.Dispose();
        renderer = null;
        Picture.Source = null;
        picked = null;
        fit = null;
        copiedModel = null;
        shownMesh = null;
        Marks.Children.Clear();
    }

    private async Task ReadCopied(Unit unit, UnitSource from, int attempt)
    {
        CopiedModel read;
        try
        {
            read = await Task.Run(() => CopiedModel.Read(unit, from));
        }
        catch (Exception problem)
        {
            // whatever stops the game's model being read is said, rather than "Reading…" left up for good
            SessionLog.Write("Error", problem.ToString());
            read = new CopiedModel(null, [], null, null, null, problem.Message);
        }
        if (attempt != reading) return;
        copiedModel = read;
        if (picked is not null && read.Mesh is not null) fit = new ModelFit(picked.Scene, read.Mesh);
        ShowAll();
        if (read.Mesh is not null) _ = ReadGameModels(ModelFit.ExpectedOf(read.Mesh), unit, from, attempt);
        else ShowCards();
    }

    /// <summary>Reads which game units' models the unit could take, for their cards (see <see cref="GameUnitModels"/>).</summary>
    private async Task ReadGameModels(List<ExpectedPart> expected, Unit unit, UnitSource from, int attempt)
    {
        gameModelsStop?.Cancel();
        var stop = gameModelsStop = new CancellationTokenSource();
        IReadOnlyList<Unit> units = gameUnits;
        List<GameUnitModel> read;
        string? readKind = null;
        try
        {
            GameUnitModelList list = await Task.Run(() => GameUnitModels.Read(unit, units, from, expected, stop.Token));
            (readKind, read) = (list.Kind, list.Units);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception problem)
        {
            SessionLog.Write("Error", problem.ToString());
            read = [];
        }
        if (attempt != reading || stop.IsCancellationRequested) return;
        kind = readKind;
        // a squad changes its soldier models one at a time, as a list of its own (see OwnModelPanel.Squad.cs)
        if (kind == OwnModel.SquadKind && !SteelDivision)
        {
            gameUnit = null;
            gameModel = null;
            gameReading++;
            EnterSquad();
        }
        else if (squadMode) ExitSquad();
        // the copied unit's own card first: its own model
        int at = read.FindIndex(each => each.Unit.Descriptor == unit.Descriptor);
        GameUnitModel ownCard = at >= 0 ? read[at] with { Missing = null } : new GameUnitModel(unit, null);
        if (at >= 0) read.RemoveAt(at);
        read.Insert(0, ownCard);
        // the game unit whose model the unit has comes next, so it shows chosen without scrolling
        if (gameUnit is not null && read.FindIndex(each => ReferenceEquals(each.Unit, gameUnit)) is int chosenAt and > 1)
        {
            GameUnitModel chosen = read[chosenAt];
            read.RemoveAt(chosenAt);
            read.Insert(1, chosen);
        }
        gameModels = read;
        if (!own && gameUnit is null) chosenCard.Selected = ownCard.Unit;
        ShowCards();
        // the kind is known now: a game unit's model chosen before can be kept
        if (gameUnit is not null) ShowAll();
    }

    /// <summary>Reads a game unit's model when its card is chosen.</summary>
    private async Task ReadGameModel(Unit unit, UnitSource from)
    {
        int attempt = ++gameReading;
        gameModel = null;
        CopiedModel read;
        try
        {
            read = await Task.Run(() => CopiedModel.Read(unit, from));
        }
        catch (Exception problem)
        {
            SessionLog.Write("Error", problem.ToString());
            read = new CopiedModel(null, [], null, null, null, problem.Message);
        }
        if (attempt != gameReading) return;
        gameModel = read;
        ShowAll();
    }

    /// <summary>Counts the files picked: a slow file's read, finishing after a file picked later, is dropped.</summary>
    private int picking;

    private async Task ReadPicked(string file, int attempt)
    {
        int pickedAttempt = ++picking;
        StatusText.Text = Texts.Get("Units.OwnModel.Reading");
        try
        {
            IReadOnlyDictionary<string, string>? known = keptPictures;
            PickedModel read = await Task.Run(() => PickedModel.Read(file, known));
            if (attempt != reading || picking != pickedAttempt) return;
            picked = read;
            fit = copiedModel?.Mesh is ModelMesh mesh ? new ModelFit(read.Scene, mesh) : null;
            // a model missing maps opens its pictures' list, so what is missing shows
            problemsOpenTextures = read.Materials.Any(material => material.Missing.Any());
            texturesOpen = problemsOpenTextures;
        }
        catch (Exception problem)
        {
            // any file may be picked: whatever stops it being read is said, rather than "Reading…" left up for good
            if (problem is not (IOException or InvalidDataException or UnauthorizedAccessException)) SessionLog.Write("Error", problem.ToString());
            if (attempt != reading || picking != pickedAttempt) return;
            picked = null;
            fit = null;
            StatusText.Text = Texts.Get("Units.OwnModel.CannotRead", ("problem", problem.Message));
        }
        ShowAll();
    }

    // ---- showing ----

    private void ShowAll()
    {
        if (squadMode)
        {
            chosenCard.Selected = squadSource;
            ShowSquad();
            Changed?.Invoke();
            return;
        }
        chosenCard.Selected = own ? null : gameUnit ?? (gameModels is { Count: > 0 } ? gameModels[0].Unit : copied);
        RealityText.Visibility = own && picked is not null && shownLevel == "High" ? Visibility.Visible : Visibility.Collapsed;
        ShowFileBox();
        ShowTextures();
        ShowParts();
        ShowChecks();
        ShowModel();
        Changed?.Invoke();
    }

    /// <summary>The folder the files go into under GameData: the copied model's army and kind, then the unit's own key.</summary>
    private string? Destination(string? key = null)
    {
        if (copiedModel?.Path is not string path) return null;
        string[] parts = path.Split('/');
        string folder = parts.Length >= 3 ? string.Join('/', parts[..^2]) : "Assets/3D/Units";
        key ??= AwaitsName ? AppData.Current.NamePrefix + "_" + Texts.Get("Units.OwnModel.NameToCome") : OwnModel.KeyFor("Descriptor_Unit_" + (copied?.Descriptor.Split("Descriptor_Unit_")[^1] ?? "Unit"), AppData.Current.NamePrefix);
        return folder + "/" + key + "/";
    }

    /// <summary>The look shown: the chosen game unit's, else the copied unit's; null while read, or for a look that is not a ground vehicle's.</summary>
    private (string Depiction, string Alternatives)? ShownLook => gameUnit is not null ? gameModel?.Look : copiedModel?.Look;

    /// <summary>The shown game model's level (High, Mid, Low) as its look has it; null when it has none.</summary>
    private LookLevel? GameLevel(string level) =>
        ShownLook is (_, string alternatives) ? OwnModel.LevelsOf(alternatives).FirstOrDefault(each => each.Level == level) : null;

    /// <summary>A level's file of the user's own: the own model's, or the game model's.</summary>
    private string? LevelFile(string level) => level switch
    {
        "Mid" => own ? midFile : gameMid,
        "Low" => own ? lowFile : gameLow,
        _ => own ? picked?.File : null,
    };

    /// <summary>Whether a game model (a ground vehicle's, in WARNO) can take farther levels of the user's own.</summary>
    private bool GameLevelsOpen => !own && !SteelDivision && ShownLook is not null && (gameUnit is null || kind == GameUnitModels.Vehicle);

    /// <summary>A model's name as the panel shows it: "M1A1HA_Abrams_US" for "Modele_M1A1HA_Abrams_US".</summary>
    private static string ShortName(string mesh) => mesh.StartsWith("Modele_", StringComparison.Ordinal) ? mesh["Modele_".Length..] : mesh;

    /// <summary>
    /// The 3D Model box: the file of the user's own (its name; its path and the folder it goes into are its tooltip),
    /// or the game model the unit has; under it, each farther level's file or game model.
    /// </summary>
    private void ShowFileBox()
    {
        FileBox.Visibility = Visibility.Visible;
        string? destination = Destination(Descriptor is null ? null : OwnModel.KeyFor(Descriptor, AppData.Current.NamePrefix));
        FileButton.IsEnabled = !SteelDivision;
        FileButton.ToolTip = Texts.Get(SteelDivision ? "Units.OwnModel.Own.SteelDivision.Tip" : "Units.OwnModel.Choose.Tip");
        ToolTipService.SetShowOnDisabled(FileButton, true);
        FileName.FontStyle = FontStyles.Normal;
        FileName.SetResourceReference(TextBlock.ForegroundProperty, "ink");
        if (own)
        {
            FileName.Text = picked is null ? Texts.Get("Units.OwnModel.NoFile") : System.IO.Path.GetFileName(picked.File);
            if (picked is null) FileName.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            FileNameBox.ToolTip = picked is null ? null : Tip(("Units.OwnModel.File", picked.File), ("Units.OwnModel.GoesTo", destination ?? "—"));
        }
        else if (GameLevel("High") is LookLevel high)
        {
            FileName.Text = ShortName(high.Mesh);
            FileNameBox.ToolTip = Tip(("Units.OwnModel.GameModel", high.Mesh), (null, Texts.Get("Units.OwnModel.Choose.Own")));
        }
        else
        {
            // a look that is not a ground vehicle's: its model's file, as the game has it
            string? path = gameUnit is not null ? gameModel?.Path : copiedModel?.Path;
            FileName.Text = path is null ? "" : System.IO.Path.GetFileNameWithoutExtension(path);
            FileNameBox.ToolTip = path is null ? null : Tip(("Units.OwnModel.GameModel", path), (null, Texts.Get("Units.OwnModel.Choose.Own")));
        }
        bool levels = own ? !SteelDivision : GameLevelsOpen;
        LevelsHeading.Visibility = levels ? Visibility.Visible : Visibility.Collapsed;
        LevelsGrid.Visibility = LevelsHeading.Visibility;
        ShowLevel("Mid", MidName, MidBox, MidClear, destination);
        ShowLevel("Low", LowName, LowBox, LowClear, destination);
        ShowLevelSwitch();
    }

    /// <summary>A farther level's row: its file of the user's own, the game's model for it, or "Main model" when the model up close is used.</summary>
    private void ShowLevel(string level, TextBlock name, Bevel box, Button clear, string? destination)
    {
        string? file = LevelFile(level);
        clear.IsEnabled = file is not null;
        name.FontStyle = FontStyles.Normal;
        name.SetResourceReference(TextBlock.ForegroundProperty, "ink");
        if (file is not null)
        {
            name.Text = System.IO.Path.GetFileName(file);
            box.ToolTip = own ? Tip(("Units.OwnModel.File", file), ("Units.OwnModel.GoesTo", destination ?? "—")) : Tip(("Units.OwnModel.File", file));
            return;
        }
        if (!own && GameLevel(level) is LookLevel game)
        {
            name.Text = ShortName(game.Mesh);
            box.ToolTip = game.Hidden.Count == 0 ? Tip(("Units.OwnModel.GameModel", game.Mesh))
                : Tip(("Units.OwnModel.GameModel", game.Mesh), (null, HiddenText(game.Hidden)));
            return;
        }
        name.Text = Texts.Get("Units.OwnModel.MainModel");
        name.FontStyle = FontStyles.Italic;
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        box.ToolTip = null;
    }

    /// <summary>"Turrets 2, 3 and 4 are hidden at this distance.", from a level's DisabledOperators.</summary>
    private static string HiddenText(IReadOnlyList<string> hidden)
    {
        List<string> names = [.. hidden.Select(name => name.StartsWith("tourelle", StringComparison.OrdinalIgnoreCase) ? name["tourelle".Length..] : name)];
        string joined = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " " + Texts.Get("Units.OwnModel.And") + " " + names[^1];
        return Texts.Count("Units.OwnModel.Level.Hidden", names.Count, ("turrets", joined));
    }

    /// <summary>A tooltip of lines, an empty line between each, each label dim: "File: C:\Models\Abrams.fbx".</summary>
    private static TextBlock Tip(params (string? Label, string Text)[] lines)
    {
        var block = new TextBlock();
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                block.Inlines.Add(new LineBreak());
                block.Inlines.Add(new LineBreak());
            }
            if (lines[i].Label is string label)
            {
                var run = new Run(Texts.WithColon(Texts.Get(label)) + " ");
                run.SetResourceReference(TextElement.ForegroundProperty, "muted");
                block.Inlines.Add(run);
            }
            block.Inlines.Add(new Run(lines[i].Text));
        }
        return block;
    }

    private void ShowTextures()
    {
        TexturesList.Children.Clear();
        CopiedModel? game = own ? null : gameUnit is not null ? gameModel : copiedModel;
        bool shown = own ? picked is not null : game?.Mesh is not null;
        TexturesButton.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        TexturesButton.IsChecked = shown && texturesOpen;
        TexturesBox.Visibility = shown && texturesOpen ? Visibility.Visible : Visibility.Collapsed;
        TexturesGrip.Visibility = TexturesBox.Visibility;
        FitListsSoon();
        if (!shown) return;
        if (own)
        {
            foreach (MaterialMaps material in picked!.Materials)
            {
                var chips = material.Maps.Select(map => MapChip(map.Suffix == "" ? Texts.Get("Units.OwnModel.Colour") : map.Suffix,
                    map.File ?? Texts.Get("Units.OwnModel.MapMissing"),
                    map.File is string file ? (System.IO.Path.GetFileName(file), () => ReadPicture(file)) : null));
                AddTextureRow(material.Material, chips);
            }
            return;
        }
        // the game's model: one row per material, with the pictures it is painted with
        var seen = new HashSet<(string?, string?)>();
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        ModelMesh mesh = game!.Mesh!;
        for (int i = 0; i < mesh.Parts.Count && i < game.Pictures.Count; i++)
        {
            ModelMaterial material = mesh.Parts[i].Material;
            if (!seen.Add((material.Colour, material.Normal))) continue;
            MaterialPictures maps = game.Pictures[i];
            string name = material.Colour is string colour ? System.IO.Path.GetFileNameWithoutExtension(colour) : "#" + seen.Count;
            // two materials painted from the same colour picture: numbered so the rows tell apart
            names[name] = names.GetValueOrDefault(name) + 1;
            if (names[name] > 1) name += " " + names[name];
            Border GameChip(string label, string suffix, Picture? picture) => MapChip(label,
                picture is null ? Texts.Get("Units.OwnModel.MapNone") : $"{picture.Width} × {picture.Height}",
                picture is null ? null : (name + suffix, () => ToBitmap(picture)));
            AddTextureRow(name, [GameChip(Texts.Get("Units.OwnModel.Colour"), "", maps.Colour), GameChip("_NM", "_NM", maps.Normal), GameChip("_O", "_O", maps.Surface)]);
        }
    }

    /// <summary>A row of the textures list: the material's name, its tags at the right.</summary>
    private void AddTextureRow(string material, IEnumerable<Border> chips)
    {
        var row = new DockPanel { Margin = new Thickness(6, 2, 6, 2) };
        var maps = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(maps, Dock.Right);
        foreach (Border chip in chips) maps.Children.Add(chip);
        row.Children.Add(maps);
        row.Children.Add(new TextBlock { Text = material, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = material });
        TexturesList.Children.Add(row);
    }

    /// <summary>A texture's tag: crossed out when it has no picture; a click on one that has shows it.</summary>
    private Border MapChip(string text, string tip, (string Name, Func<BitmapSource?> Read)? picture)
    {
        var label = new TextBlock { Text = text, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11 };
        if (picture is null) label.TextDecorations = TextDecorations.Strikethrough;
        label.SetResourceReference(TextBlock.ForegroundProperty, picture is null ? "caution" : "ok");
        var chip = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(3, 0, 0, 0), Child = label,
            ToolTip = tip, Background = Brushes.Transparent };
        chip.SetResourceReference(Border.BorderBrushProperty, "line");
        if (picture is (string name, Func<BitmapSource?> read))
        {
            // a click shows the picture; the tag stays lit while it shows
            chip.Cursor = Cursors.Hand;
            chip.MouseEnter += (_, _) => chip.SetResourceReference(Border.BorderBrushProperty, "accent");
            chip.MouseLeave += (_, _) => { if (!ReferenceEquals(chip, litChip)) chip.SetResourceReference(Border.BorderBrushProperty, "line"); };
            chip.Tag = (Action)(() => ShowPicture(chip, name, read));
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowPicture(chip, name, read);
            };
        }
        return chip;
    }

    /// <summary>A game picture as one the screen can show.</summary>
    private static BitmapSource ToBitmap(Picture picture)
    {
        var pixels = new byte[picture.Rgba.Length];
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            pixels[i] = picture.Rgba[i + 2];
            pixels[i + 1] = picture.Rgba[i + 1];
            pixels[i + 2] = picture.Rgba[i];
            pixels[i + 3] = picture.Rgba[i + 3];
        }
        BitmapSource bitmap = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Bgra32, null, pixels, picture.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The texture tag whose picture is shown; null when none is.</summary>
    private Border? litChip;

    /// <summary>
    /// A texture's picture in a pop-up in the middle of the window: the picture fitted, its file's name and a × to close
    /// it, nothing else. ×, Esc, a click outside or its tag again closes it; another tag shows that one instead.
    /// </summary>
    private void ShowPicture(Border chip, string fileName, Func<BitmapSource?> read)
    {
        BitmapSource? picture = read();
        if (picture is null) return;
        var floating = MainView.Of(this).Floating;
        litChip = chip;
        chip.SetResourceReference(Border.BorderBrushProperty, "accent");
        const double Most = 560;
        double scale = Math.Min(1, Most / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var image = new Image { Source = picture, Width = Math.Round(picture.PixelWidth * scale), Height = Math.Round(picture.PixelHeight * scale), Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var close = new Button { Content = "×", Style = (Style)FindResource("IconButton"), ToolTip = Texts.Get("Units.Model.Close") };
        close.Click += (_, _) => floating.Close();
        var name = new TextBlock { Text = fileName, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(name);
        var parts = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        parts.Children.Add(top);
        parts.Children.Add(image);
        var box = new Bevel { Child = parts, Padding = new Thickness(8), Focusable = true, FocusVisualStyle = null, Width = image.Width + 16 };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            floating.Close();
        };
        floating.ShowCentered(box, () =>
        {
            if (ReferenceEquals(litChip, chip)) litChip = null;
            chip.SetResourceReference(Border.BorderBrushProperty, "line");
        }, PictureTagClicked);
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => box.Focus());
    }

    /// <summary>
    /// A click outside the picture shown, on a texture tag: the tag shown closes it, another shows its own picture instead.
    /// Elsewhere the click is not taken, and the picture closes.
    /// </summary>
    private bool PictureTagClicked(MouseButtonEventArgs e)
    {
        foreach (UIElement row in TexturesList.Children)
        {
            if (row is not DockPanel { Children: [StackPanel maps, ..] }) continue;
            foreach (UIElement child in maps.Children)
            {
                if (child is not Border { Tag: Action show } chip || !chip.IsVisible) continue;
                Point at = e.GetPosition(chip);
                if (at.X < 0 || at.Y < 0 || at.X > chip.ActualWidth || at.Y > chip.ActualHeight) continue;
                if (ReferenceEquals(chip, litChip)) MainView.Of(this).Floating.Close();
                else show();
                return true;
            }
        }
        return false;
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

    /// <summary>The copied unit's parts, each with the file's part chosen for it (or, for its own model, its own).</summary>
    private void ShowParts()
    {
        Panel list = squadMode ? SquadPartsList : PartsList;
        Border header = squadMode ? SquadPartsHeader : PartsHeader;
        list.Children.Clear();
        List<ExpectedPart> expected = (own ? fit?.Expected : null) ?? (copiedModel?.Mesh is ModelMesh mesh ? ModelFit.ExpectedOf(mesh) : []);
        bool marks = own || squadMode || gameUnit is not null;
        header.Child = expected.Count == 0 ? null : PartsHeaderRow(marks);
        int firstWrong = -1;
        for (int i = 0; i < expected.Count; i++)
        {
            (FrameworkElement row, bool wrong) = PartRow(expected[i], i);
            list.Children.Add(row);
            if (wrong && firstWrong < 0) firstWrong = i;
        }
        // a model shown for the first time opens its list at its first problem; a choice made in the list keeps it where it is
        object? shownFor = squadMode ? null : own ? picked : gameUnit is not null ? gameModel : copiedModel;
        if (squadMode || ReferenceEquals(shownFor, partsShownFor)) return;
        partsShownFor = shownFor;
        double offset = firstWrong < 0 ? 0 : firstWrong * (PartRowHeight + 1);
        Dispatcher.BeginInvoke(() => PartsScroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>The model the parts list was last opened on, to open a new one at its first problem.</summary>
    private object? partsShownFor;

    /// <summary>Every parts row's height: one line each, with room for a dropdown (26) and a little round it.</summary>
    private const double PartRowHeight = 30;

    /// <summary>The columns of a parts row: the unit's part, the part for it, and the mark.</summary>
    private static Grid PartColumns(double height = PartRowHeight)
    {
        var row = new Grid { Margin = new Thickness(6, 0, 6, 0), Height = height };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        return row;
    }

    /// <summary>A plain-text Match cell's room at its left: its text where a dropdown's text sits.</summary>
    private static readonly Thickness MatchPadding = new(6, 0, 0, 0);

    /// <summary>What each column of the parts list is, in a word each, with a tooltip saying more.</summary>
    private Grid PartsHeaderRow(bool marks)
    {
        Grid row = PartColumns(22);
        (string Head, string Tip)[] heads = [
            ("Units.OwnModel.Parts.Part", "Units.OwnModel.Parts.Part.Tip"),
            ("Units.OwnModel.Parts.Match", own ? "Units.OwnModel.Parts.Match.Tip" : "Units.OwnModel.Parts.Match.GameTip"),
            ("Units.OwnModel.Parts.Status", "Units.OwnModel.Parts.Status.Tip")];
        for (int column = 0; column < (marks ? 3 : 2); column++)
        {
            var head = new TextBlock { Text = Texts.Get(heads[column].Head), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = column == 2 ? HorizontalAlignment.Right : HorizontalAlignment.Left, ToolTip = Texts.Get(heads[column].Tip),
                Padding = column == 1 ? MatchPadding : new Thickness(0), Background = Brushes.Transparent };
            head.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            Grid.SetColumn(head, column);
            row.Children.Add(head);
        }
        return row;
    }

    /// <summary>The header's columns stay over the rows' when the list gets a scrollbar: it gives up the scrollbar's width.</summary>
    private void PartsScrolled(object sender, ScrollChangedEventArgs e) =>
        PartsHeader.Padding = new Thickness(0, 0, Math.Max(0, PartsScroller.ActualWidth - PartsScroller.ViewportWidth), 0);

    /// <summary>A parts row: one line, the game's part name in its Part cell's tooltip.</summary>
    /// <returns>The row, and whether it shows a problem or caution (the list opens scrolled to the first).</returns>
    private (FrameworkElement Row, bool Wrong) PartRow(ExpectedPart part, int index)
    {
        Grid row = PartColumns();
        if (part.Role is PartRole.Turret or PartRole.Gun or PartRole.GunMount or PartRole.FiringPoint or PartRole.TurretBase)
        {
            row.Background = Brushes.Transparent;
            row.MouseEnter += (_, _) => LightTurret(part.Number);
            row.MouseLeave += (_, _) => LightTurret(-1);
        }
        var name = new TextBlock { Text = PartName(part), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            ToolTip = part.IsGroup ? Tip(("Units.OwnModel.GameParts", string.Join(", ", part.Names))) : Tip(("Units.OwnModel.GamePart", part.Names[0])) };
        row.Children.Add(name);
        var code = new TextBlock { Text = part.IsGroup ? Texts.Count("Units.OwnModel.Part.Count", part.Names.Count, ("count", part.Names.Count)) : part.Names[0],
            FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Padding = MatchPadding };
        // a squad's: the selected soldier model's; a game unit's model: each found in it or not
        List<string>? theirs = squadMode ? SelectedSquadNodes() : gameUnit is not null ? gameModel?.Mesh?.Nodes.Select(node => node.Name).ToList() : null;
        if (theirs is not null && part.IsGroup) code.Text = Texts.Get("Units.OwnModel.Part.Found", ("found", ModelFit.FoundIn(part, theirs)), ("count", part.Names.Count));
        else if (theirs is not null && ModelFit.MissingIn([part], theirs).Count > 0) code.Text = "—";
        if (!own)
        {
            // the model's own part beside each of the unit's, with nothing to pick
            if (part.IsGroup) code.ToolTip = string.Join(", ", part.Names);
            Grid.SetColumn(code, 1);
            row.Children.Add(code);
        }

        string mark;
        string colour;
        if (theirs is not null)
            (mark, colour) = ModelFit.MissingIn([part], theirs).Count > 0 ? ("✕", "warn")
                : !part.IsGroup || ModelFit.FoundIn(part, theirs) == part.Names.Count ? ("✓", "ok") : ("!", "caution");
        else if (!own || fit is null || picked is null) (mark, colour) = ("", "muted");
        else if (part.IsGroup)
        {
            int found = fit.FoundOf(part);
            var text = new TextBlock { Text = Texts.Get("Units.OwnModel.Part.Found", ("found", found), ("count", part.Names.Count)), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = string.Join(", ", part.Names), Padding = MatchPadding, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            // a point the game won't load the model without is a problem
            (mark, colour) = found == part.Names.Count ? ("✓", "ok")
                : part.Role == PartRole.Effects && fit.MissingNeeded.Count > 0 ? ("✕", "warn") : ("!", "caution");
        }
        else
        {
            var pick = new ComboBox { VerticalAlignment = VerticalAlignment.Center, MinWidth = 0, Height = 26, Style = (Style)FindResource("HoverCombo") };
            var none = new ComboBoxItem { Content = Texts.Get("Units.OwnModel.Part.None"), Tag = 0L };
            none.SetResourceReference(ForegroundProperty, "muted");
            pick.Items.Add(none);
            if (part.Role == PartRole.FiringPoint) pick.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.OwnModel.Part.GunsEnd"), Tag = -1L });
            foreach (FbxPart each in picked.Scene.Parts.OrderBy(each => each.Name, StringComparer.OrdinalIgnoreCase))
                pick.Items.Add(new ComboBoxItem { Content = each.Name, Tag = each.Id });
            long chosen = fit.AtGunsEnd.Contains(index) ? -1 : fit.Chosen.GetValueOrDefault(index);
            pick.SelectedItem = pick.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (long)item.Tag == chosen) ?? pick.Items[0];
            // "Not in the file" dim, as the list has it
            if (ReferenceEquals(pick.SelectedItem, none)) pick.SetResourceReference(ForegroundProperty, "muted");
            if (fit.BySimilarName.Contains(index)) pick.ToolTip = Texts.Get("Units.OwnModel.Part.Similar");
            pick.SelectionChanged += (_, _) =>
            {
                if (fit is null || pick.SelectedItem is not ComboBoxItem { Tag: long id }) return;
                fit.Chosen.Remove(index);
                fit.AtGunsEnd.Remove(index);
                fit.BySimilarName.Remove(index);
                if (id > 0) fit.Chosen[index] = id;
                else if (id == -1) fit.AtGunsEnd.Add(index);
                Dispatcher.BeginInvoke(ShowAll);
            };
            Grid.SetColumn(pick, 1);
            row.Children.Add(pick);
            bool met = fit.IsMet(index);
            bool problem = part.Role is PartRole.Hull or PartRole.FiringPoint || ModelFit.IsRequired(part);
            (mark, colour) = met ? ("✓", "ok") : problem ? ("✕", "warn") : ("!", "caution");
        }
        var sign = new TextBlock { Text = mark, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        sign.SetResourceReference(TextBlock.ForegroundProperty, colour);
        Grid.SetColumn(sign, 2);
        row.Children.Add(sign);
        var line = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
        line.SetResourceReference(Border.BorderBrushProperty, "line");
        return (line, colour is "warn" or "caution");
    }

    private static string PartName(ExpectedPart part) => part.Role switch
    {
        PartRole.Hull => Texts.Get("Units.OwnModel.Part.Hull"),
        PartRole.Turret => Texts.Get("Units.OwnModel.Part.Turret", ("number", part.Number)),
        PartRole.GunMount => Texts.Get("Units.OwnModel.Part.GunMount", ("number", part.Number)),
        PartRole.TurretBase => Texts.Get("Units.OwnModel.Part.TurretBase", ("number", part.Number)),
        PartRole.Gun => Texts.Get("Units.OwnModel.Part.Gun", ("number", part.Number)),
        PartRole.FiringPoint => Texts.Get("Units.OwnModel.Part.FiringPoint", ("number", part.Number)),
        PartRole.Wheels => Texts.Get("Units.OwnModel.Part.Wheels"),
        PartRole.Tracks => Texts.Get("Units.OwnModel.Part.Tracks"),
        PartRole.Skirts => Texts.Get("Units.OwnModel.Part.Skirts"),
        PartRole.Rotor => Texts.Get("Units.OwnModel.Part.Rotor", ("number", part.Number)),
        PartRole.WeaponPoint => Texts.Get("Units.OwnModel.Part.WeaponPoint", ("number", part.Number)),
        PartRole.Pylons => Texts.Get("Units.OwnModel.Part.Pylons"),
        _ => Texts.Get("Units.OwnModel.Part.Effects"),
    };

    /// <summary>The checks: what is right, what is worth knowing and what is wrong, each wrong one with its fix where there is one.</summary>
    private void ShowChecks()
    {
        Panel panel = squadMode ? SquadChecksPanel : ChecksPanel;
        panel.Children.Clear();
        var checks = new List<FitCheck>();
        if (squadMode) checks.AddRange(SquadChecks());
        else if (gameUnit is not null) checks.AddRange(GameChecks(gameUnit));
        else if (!own) checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Copied", [("unit", copied?.Name ?? "")]));
        else if (copiedModel is not null && copiedModel.Look is null) checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.NotVehicle", []));
        else if (copiedModel is not null && copiedModel.Mesh is null) checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.NoCopiedModel", [("unit", copied?.Name ?? "")]));
        else if (picked is not null && fit is not null)
        {
            checks.AddRange(fit.Checks(picked.Mesh));
            foreach (MaterialMaps material in picked.Materials.Where(material => material.Missing.Any()))
                checks.Add(new FitCheck(CheckLevel.Caution, "Units.OwnModel.Check.Maps", [("material", material.Material),
                    ("maps", string.Join(", ", material.Missing.Select(suffix => suffix == "" ? Texts.Get("Units.OwnModel.Colour") : suffix)))]));
            if (picked.Materials.Count > 0 && picked.Materials.All(material => !material.Missing.Any()))
                checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Textures", [("count", picked.Materials.Count)]));
            if (midFile is null && lowFile is null) checks.Add(new FitCheck(CheckLevel.Caution, "Units.OwnModel.Check.NoLevels", []));
            else checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.Levels", []));
        }
        // what is wrong first, then what is worth knowing, then what is right: a long list shows what needs doing at its top
        foreach (FitCheck check in checks.OrderByDescending(check => check.Level)) panel.Children.Add(CheckRow(check));
        // the fixes sit under the box, never in it: one button for each kind of fix
        if (!squadMode)
        {
            CheckFixes.Children.Clear();
            foreach (IGrouping<string, FitCheck> fixes in checks.OrderByDescending(check => check.Level).Where(check => check.Fix is not null && check.FixKind is not null)
                .GroupBy(check => check.FixKind!.Split(':')[0]))
                CheckFixes.Children.Add(FixButton([.. fixes]));
            CheckFixes.Visibility = CheckFixes.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        CheckCounts.Children.Clear();
        SquadTabCounts.Children.Clear();
        foreach (CheckLevel level in new[] { CheckLevel.Problem, CheckLevel.Caution, CheckLevel.Good })
        {
            int count = checks.Count(check => check.Level == level);
            if (count == 0) continue;
            var said = new TextBlock { Text = SignOf(level) + " " + Texts.Number(count), FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 0, 0) };
            said.SetResourceReference(TextBlock.ForegroundProperty, ColourOf(level));
            if (!squadMode)
            {
                CheckCounts.Children.Add(said);
                continue;
            }
            // the Checks tab says what its checks found: "Checks ✕1 ✓4"
            var onTab = new TextBlock { Text = SignOf(level) + Texts.Number(count), FontWeight = FontWeights.Normal, Margin = new Thickness(5, 0, 0, 0) };
            onTab.SetResourceReference(TextBlock.ForegroundProperty, ColourOf(level));
            SquadTabCounts.Children.Add(onTab);
        }
        if (squadMode) RemeasureSquadTabs();
    }

    /// <summary>
    /// The tabs' row keeps each tab as wide as it first measured: after a tab's words change (its counts), it is told
    /// to measure them again, or the new words are cut off.
    /// </summary>
    private void RemeasureSquadTabs()
    {
        if (VisualTreeHelper.GetParent(SquadChecksTab) is SnappedRow row) row.InvalidateMeasure();
    }

    /// <summary>
    /// The checks of a game unit's model: each of the unit's parts it lacks (the unit would not turn, aim or fire from
    /// it), the groups it has fewer of, and its length against the unit's own model's.
    /// </summary>
    private List<FitCheck> GameChecks(Unit unit)
    {
        var checks = new List<FitCheck>();
        if (gameModel is null || copiedModel?.Mesh is not ModelMesh copiedMesh) return checks;
        if (gameModel.Mesh is not ModelMesh theirs || (kind == GameUnitModels.Vehicle && gameModel.Look is null && !SteelDivision))
        {
            checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.NoCopiedModel", [("unit", unit.Name)]));
            return checks;
        }
        List<ExpectedPart> expected = ModelFit.ExpectedOf(copiedMesh);
        List<string> names = [.. theirs.Nodes.Select(node => node.Name)];
        List<ExpectedPart> missing = ModelFit.MissingIn(expected, names);
        foreach (ExpectedPart part in missing)
            checks.Add(new FitCheck(CheckLevel.Problem, "Units.OwnModel.Check.GameMissing", [("unit", unit.Name), ("part", PartName(part))]));
        if (missing.Count == 0)
        {
            int singles = expected.Count(part => !part.IsGroup);
            if (singles > 0) checks.Add(new FitCheck(CheckLevel.Good, "Units.OwnModel.Check.AllParts", [("count", singles)]));
        }
        foreach (ExpectedPart group in expected.Where(part => part.IsGroup && part.Role != PartRole.Effects && !missing.Contains(part)))
        {
            int found = ModelFit.FoundIn(group, names);
            if (found == group.Names.Count) continue;
            string key = group.Role switch
            {
                PartRole.Wheels => "Units.OwnModel.Check.Wheels", PartRole.Tracks => "Units.OwnModel.Check.Tracks", PartRole.Pylons => "Units.OwnModel.Check.Pylons",
                _ => "Units.OwnModel.Check.Skirts",
            };
            checks.Add(new FitCheck(CheckLevel.Caution, key, [("found", found), ("count", group.Names.Count)]));
        }
        double length = (theirs.High.X - theirs.Low.X) / FbxScene.GameUnitsAMetre, ownLength = (copiedMesh.High.X - copiedMesh.Low.X) / FbxScene.GameUnitsAMetre;
        // a soldier's length says nothing: soldiers stand
        if (ownLength > 0 && kind != OwnModel.SquadKind)
        {
            // "close to" only within a fifth either way; past that it says shorter or longer
            double ratio = length / ownLength;
            bool close = ratio is >= 0.8 and <= 1.2;
            checks.Add(new FitCheck(close ? CheckLevel.Good : CheckLevel.Caution,
                close ? "Units.OwnModel.Check.SizeOk" : ratio < 1 ? "Units.OwnModel.Check.SizeShorter" : "Units.OwnModel.Check.SizeLonger",
                [("length", Math.Round(length, 1)), ("theirs", Math.Round(ownLength, 1))]));
        }
        return checks;
    }

    private static string SignOf(CheckLevel level) => level switch { CheckLevel.Good => "✓", CheckLevel.Caution => "!", _ => "✕" };

    private static string ColourOf(CheckLevel level) => level switch { CheckLevel.Good => "ok", CheckLevel.Caution => "caution", _ => "warn" };

    private FrameworkElement CheckRow(FitCheck check)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var sign = new TextBlock { Text = SignOf(check.Level), Width = 18, FontWeight = FontWeights.Bold };
        sign.SetResourceReference(TextBlock.ForegroundProperty, ColourOf(check.Level));
        DockPanel.SetDock(sign, Dock.Left);
        row.Children.Add(sign);
        var body = new StackPanel();
        // a check that counts (its {count}) is said in the form its number takes: "The part was found.", "All 3 parts found."
        string said = check.Blanks.FirstOrDefault(blank => blank.Name == "count").Value is int count
            ? Texts.Count(check.Text, count, [.. check.Blanks]) : Texts.Get(check.Text, [.. check.Blanks]);
        body.Children.Add(new TextBlock { Text = said, TextWrapping = TextWrapping.Wrap });
        row.Children.Add(body);
        return row;
    }

    /// <summary>A fix's button under the checks' box: it fixes each check of its kind (every firing point a gun's end can give).</summary>
    private Button FixButton(List<FitCheck> checks)
    {
        FitCheck first = checks[0];
        var button = new Button { Content = Texts.Get(first.Fix!, [.. first.Blanks.Concat(FixBlanks(first.FixKind!))]), Margin = new Thickness(6, 6, 0, 0) };
        button.Click += (_, _) =>
        {
            foreach (FitCheck check in checks) TakeFix(check.FixKind!, show: false);
            ShowAll();
        };
        return button;
    }

    /// <summary>The blanks a fix's button fills: the length a scale gives.</summary>
    private IEnumerable<(string, object?)> FixBlanks(string kind)
    {
        if (kind.StartsWith("Scale:", StringComparison.Ordinal) && picked is not null && fit is not null
            && double.TryParse(kind[6..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double by))
            yield return ("scaled", Math.Round(fit.FileLength(picked.Mesh) * fit.Scale * by, 1));
    }

    private void TakeFix(string kind, bool show = true)
    {
        if (fit is null) return;
        if (kind.StartsWith("GunsEnd:", StringComparison.Ordinal) && int.TryParse(kind[8..], out int index)) fit.AtGunsEnd.Add(index);
        else if (kind.StartsWith("Scale:", StringComparison.Ordinal)
            && double.TryParse(kind[6..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double by)) fit.Scale *= by;
        if (show) ShowAll();
    }

    // ---- the 3D view ----

    /// <summary>Draws the model chosen: the copied unit's, or the copy of the file the mod will carry.</summary>
    private void ShowModel()
    {
        if (squadMode)
        {
            ShowSquadModel();
            return;
        }
        ModelMesh? mesh;
        List<MaterialPictures> pictures;
        RealityText.Visibility = own && picked is not null && shownLevel == "High" ? Visibility.Visible : Visibility.Collapsed;
        if (shownLevel != "High" && LevelSource(shownLevel) is (string key, Func<LevelModel> load))
        {
            // a farther level: read once, when first shown
            if (levelModels.TryGetValue(key, out LevelModel? level))
            {
                (mesh, pictures) = (level.Mesh, level.Pictures);
                if (mesh is null) StatusText.Text = level.Problem ?? "";
            }
            else
            {
                (mesh, pictures) = (null, []);
                StatusText.Text = Texts.Get("Units.OwnModel.Reading");
                _ = ReadLevel(key, load);
            }
        }
        else if (!own && gameUnit is not null)
        {
            mesh = gameModel?.Drawn ?? gameModel?.Mesh;
            pictures = gameModel?.DrawnPictures ?? gameModel?.Pictures ?? [];
            StatusText.Text = gameModel is null ? Texts.Get("Units.OwnModel.Reading")
                : mesh is null ? (gameModel.Problem is string problem ? Texts.Get("Units.OwnModel.CannotRead", ("problem", problem)) : Texts.Get("Units.Model.NoModel")) : "";
        }
        else if (!own)
        {
            mesh = copiedModel?.Drawn ?? copiedModel?.Mesh;
            pictures = copiedModel?.DrawnPictures ?? copiedModel?.Pictures ?? [];
            if (copiedModel is not null && mesh is null) StatusText.Text = copiedModel.Problem is string problem
                ? Texts.Get("Units.OwnModel.CannotRead", ("problem", problem)) : Texts.Get("Units.Model.NoModel");
        }
        else if (picked is null)
        {
            mesh = null;
            pictures = [];
            if (StatusText.Text == "" || StatusText.Text == Texts.Get("Units.OwnModel.Reading")) StatusText.Text = Texts.Get("Units.OwnModel.Hint.Pick");
        }
        else
        {
            byte[] copy = fit?.MakeCopy(picked.Bytes) ?? picked.Bytes;
            (mesh, pictures) = picked.Drawn(copy);
        }
        if (mesh is null)
        {
            shownMesh = null;
            Picture.Source = null;
            Marks.Children.Clear();
            SizeText.Text = "";
            TriangleText.Text = "";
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
        if (mesh.Nodes.Count > ModelRenderer.MostNodes) mesh = mesh with { Nodes = [.. mesh.Nodes.Take(ModelRenderer.MostNodes)] };
        renderer.Load(mesh, pictures);
        shownMesh = mesh;
        Vector3 size = (mesh.High - mesh.Low) / FbxScene.GameUnitsAMetre;
        SizeText.Text = Texts.Get("Units.OwnModel.Size", ("length", Math.Round(size.X, 1)), ("width", Math.Round(size.Y, 1)), ("height", Math.Round(size.Z, 1)));
        TriangleText.Text = Texts.Count("Units.OwnModel.Triangles", mesh.TriangleCount, ("count", mesh.TriangleCount.ToString("N0", Texts.Catalog.Culture)));
        ViewResizedNow();
    }

    /// <summary>A farther level's model as read for the view, or what stopped it being read.</summary>
    private sealed record LevelModel(ModelMesh? Mesh, List<MaterialPictures> Pictures, string? Problem);

    /// <summary>The farther levels' models read, by file or game model, so switching back is at once.</summary>
    private readonly Dictionary<string, LevelModel> levelModels = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where a farther level's model is read from: its file of the user's own, else the game's model; null when it has neither.</summary>
    private (string Key, Func<LevelModel> Load)? LevelSource(string level)
    {
        if (LevelFile(level) is string file)
        {
            IReadOnlyDictionary<string, string>? known = keptPictures;
            return (file, () =>
            {
                PickedModel read = PickedModel.Read(file, known);
                (ModelMesh mesh, List<MaterialPictures> pictures) = read.Drawn(read.Bytes);
                return new LevelModel(mesh, pictures, null);
            });
        }
        if (own || GameLevel(level) is not LookLevel game || source is not UnitSource from) return null;
        return ("game:" + game.Mesh, () => CopiedModel.ReadModel(from, game.Mesh) is (ModelMesh mesh, List<MaterialPictures> pictures)
            ? new LevelModel(mesh, pictures, null) : new LevelModel(null, [], Texts.Get("Units.Model.NoModel")));
    }

    private async Task ReadLevel(string key, Func<LevelModel> load)
    {
        LevelModel read;
        try
        {
            read = await Task.Run(load);
        }
        catch (Exception problem)
        {
            if (problem is not (IOException or InvalidDataException or UnauthorizedAccessException)) SessionLog.Write("Error", problem.ToString());
            read = new LevelModel(null, [], Texts.Get("Units.OwnModel.CannotRead", ("problem", problem.Message)));
        }
        levelModels[key] = read;
        if (shownLevel != "High" && LevelSource(shownLevel)?.Key == key) ShowModel();
    }

    /// <summary>
    /// High, Mid and Low under the view: the model used at each distance. A level with no model of its own (a file of
    /// the user's own without a Mid) cannot be pressed: the model up close is used there.
    /// </summary>
    private void ShowLevelSwitch()
    {
        if (squadMode) return;
        LevelSwitch.Visibility = Visibility.Visible;
        HighChoice.ToolTip = own ? picked is null ? null : Tip(("Units.OwnModel.File", picked.File))
            : GameLevel("High") is LookLevel high ? Tip(("Units.OwnModel.GameModel", high.Mesh)) : null;
        foreach ((string level, ToggleButton button) in new[] { ("Mid", MidChoice), ("Low", LowChoice) })
        {
            bool has = LevelSource(level) is not null;
            button.IsEnabled = has;
            ToolTipService.SetShowOnDisabled(button, true);
            button.ToolTip = LevelFile(level) is string file ? Tip(("Units.OwnModel.File", file))
                : !own && GameLevel(level) is LookLevel game
                    ? game.Hidden.Count == 0 ? Tip(("Units.OwnModel.GameModel", game.Mesh)) : Tip(("Units.OwnModel.GameModel", game.Mesh), (null, HiddenText(game.Hidden)))
                    : Texts.Get("Units.OwnModel.Level.NoModel", ("level", Texts.Get(level == "Mid" ? "Units.OwnModel.Mid" : "Units.OwnModel.Low")));
            if (!has && shownLevel == level) shownLevel = "High";
        }
        HighChoice.IsChecked = shownLevel == "High";
        MidChoice.IsChecked = shownLevel == "Mid";
        LowChoice.IsChecked = shownLevel == "Low";
    }

    /// <summary>High, Mid or Low pressed: the view shows that level's model; one is always pressed.</summary>
    private void LevelChoiceClicked(object sender, RoutedEventArgs e)
    {
        shownLevel = (string)((FrameworkElement)sender).Tag;
        ShowLevelSwitch();
        ShowModel();
    }

    private void ViewResized(object sender, SizeChangedEventArgs e) => ViewResizedNow();

    private void ViewResizedNow()
    {
        if (renderer is null || ViewFrame.ActualWidth <= 0 || ViewFrame.ActualHeight <= 0) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        renderer.Resize((int)Math.Round(ViewFrame.ActualWidth * dpi.DpiScaleX), (int)Math.Round(ViewFrame.ActualHeight * dpi.DpiScaleY));
        FitModel();
        Draw();
    }

    /// <summary>
    /// Narrows the view for a model too tall to fit (a soldier, a mast), as the Armory's viewer does: its bounding
    /// box's corners all inside 90% of the picture, seen as the view opens on it, at the view's size now.
    /// </summary>
    private void FitModel()
    {
        if (shownMesh is not ModelMesh mesh) return;
        double width = ViewFrame.ActualWidth, height = ViewFrame.ActualHeight;
        var start = new ModelCamera { Yaw = 310, Pitch = 18 };
        start.Aim((mesh.Low + mesh.High) / 2, RadiusOf(mesh), width, height);
        double most = 0;
        for (int corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) != 0 ? mesh.High.X : mesh.Low.X, (corner & 2) != 0 ? mesh.High.Y : mesh.Low.Y, (corner & 4) != 0 ? mesh.High.Z : mesh.Low.Z);
            (double x, double y, _) = start.Project(point);
            if (double.IsNaN(x)) continue;
            most = Math.Max(most, Math.Max(Math.Abs(x - width / 2) / (width / 2), Math.Abs(y - height / 2) / (height / 2)));
        }
        camera.Fit = most > 0 ? Math.Min(1, 0.9 / most) : 1;
    }

    /// <summary>The radius the camera stands back from: half the model's bounding box, corner to corner.</summary>
    private static float RadiusOf(ModelMesh mesh) => Math.Max(50, (mesh.High - mesh.Low).Length() / 2);

    private void Draw()
    {
        if (renderer is null || shownMesh is not ModelMesh mesh || ViewFrame.ActualWidth <= 0 || ViewFrame.ActualHeight <= 0) return;
        double width = ViewFrame.ActualWidth, height = ViewFrame.ActualHeight;
        Vector3 centre = (mesh.Low + mesh.High) / 2;
        camera.Aim(centre, RadiusOf(mesh), width, height);
        // a squad's soldiers move as they play their animations
        Matrix4x4[]? pose = SquadPoseNow(mesh);
        if (pose is null)
        {
            pose = new Matrix4x4[Math.Max(1, mesh.Nodes.Count)];
            Array.Fill(pose, Matrix4x4.Identity);
        }
        var view = new FrameView(camera.ViewProjection, camera.Eye, camera.Far, 0, Vector3.Zero);
        renderer.Draw(view, pose);
        if (!ReferenceEquals(Picture.Source, renderer.Picture)) Picture.Source = renderer.Picture;
        // which marks the model hides, as in the unit's 3D view: checked now and then while the view is dragged, and when it stops
        long now = Environment.TickCount64;
        if (Marks.Visibility == Visibility.Visible && (!dragging || now - lastHiddenCheck > 150))
        {
            lastHiddenCheck = now;
            (hiddenDistances, hiddenWidth, hiddenHeight) = renderer.Distances(view, pose);
        }
        PlaceMarks(mesh);
    }

    private long lastHiddenCheck;
    private float[]? hiddenDistances;
    private int hiddenWidth, hiddenHeight;

    /// <summary>Whether the marks are the firing points (or the turrets' centres), and the turret whose row is under the mouse.</summary>
    private bool showFiringPoints = true;
    private int litTurret = -1;

    /// <summary>
    /// The marks of the unit's 3D view (<see cref="ModelViewer.NumberDisc"/>): a round number, the turret's, on each
    /// firing point or on each turret's centre, as chosen under the view; those of the turret whose row is under the
    /// mouse are larger. Names beside the marks ran into each other on a model with several turrets: the Parts list
    /// names each one.
    /// </summary>
    private void PlaceMarks(ModelMesh mesh)
    {
        Marks.Children.Clear();
        foreach (ModelNode node in mesh.Nodes)
        {
            bool isFiringPoint = node.Name.StartsWith("fx_tourelle", StringComparison.Ordinal) && node.Name.Contains("_tir_", StringComparison.Ordinal);
            bool isTurret = node.Name.StartsWith("tourelle", StringComparison.Ordinal);
            if (showFiringPoints ? !isFiringPoint : !isTurret) continue;
            (double x, double y, double depth) = camera.Project(node.Place);
            if (double.IsNaN(x) || depth <= 0) continue;
            int turret = Number(node.Name);
            // dimmed when the model is in front of it, unless its turret's row is under the mouse; while the view is
            // dragged the last check stands until the next one
            bool hidden = false;
            if (hiddenDistances is float[] distances)
            {
                int px = (int)(x / Marks.ActualWidth * hiddenWidth), py = (int)(y / Marks.ActualHeight * hiddenHeight);
                if (px >= 0 && py >= 0 && px < hiddenWidth && py < hiddenHeight && Marks.ActualWidth > 0)
                    hidden = distances[py * hiddenWidth + px] * camera.Far < Vector3.Distance(node.Place, camera.Eye) - RadiusOf(mesh) * 0.06;
            }
            Border disc = ModelViewer.NumberDisc(turret, hidden && turret != litTurret ? 0.5 : 1);
            Canvas.SetLeft(disc, x - 9);
            Canvas.SetTop(disc, y - 9);
            if (turret == litTurret)
            {
                disc.RenderTransformOrigin = new Point(0.5, 0.5);
                disc.RenderTransform = new ScaleTransform(1.45, 1.45);
                Panel.SetZIndex(disc, 2);
            }
            Marks.Children.Add(disc);
        }
    }

    /// <summary>Firing Points or Turret Centres under the view: one is always pressed.</summary>
    private void MarkKindClicked(object sender, RoutedEventArgs e)
    {
        showFiringPoints = ReferenceEquals(sender, FiringPointsChoice);
        FiringPointsChoice.IsChecked = showFiringPoints;
        TurretCentresChoice.IsChecked = !showFiringPoints;
        Draw();
    }

    /// <summary>A part's row under the mouse: its turret's marks grow, as a turret's row does in the unit's 3D view.</summary>
    private void LightTurret(int turret)
    {
        if (litTurret == turret) return;
        litTurret = turret;
        if (shownMesh is ModelMesh mesh && Marks.Visibility == Visibility.Visible) PlaceMarks(mesh);
    }

    private static int Number(string name)
    {
        string digits = new([.. name.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit)]);
        return int.TryParse(digits, out int number) ? number : 1;
    }

    private bool dragging, panning;
    private Point lastPoint;

    /// <summary>
    /// A press on the view starts a drag, as in the unit's 3D view: the left button turns and tilts, the right or the
    /// wheel button moves the camera.
    /// </summary>
    private void ViewPressed(object sender, MouseButtonEventArgs e)
    {
        if (dragging) return;
        bool moves = e.ChangedButton is MouseButton.Right or MouseButton.Middle;
        if (!moves && e.ChangedButton != MouseButton.Left) return;
        panning = moves;
        dragging = ViewFrame.CaptureMouse();
        lastPoint = e.GetPosition(ViewFrame);
        ViewFrame.Cursor = moves ? Cursors.SizeAll : Cursors.Hand;
        e.Handled = true;
    }

    /// <summary>Dragging across turns the model and up and down tilts it; right-dragging moves the camera so the model follows the mouse.</summary>
    private void ViewDragged(object sender, MouseEventArgs e)
    {
        if (!dragging) return;
        Point point = e.GetPosition(ViewFrame);
        double across = point.X - lastPoint.X, down = point.Y - lastPoint.Y;
        if (panning) camera.Pan += camera.Right * (float)(-across * camera.UnitsAPixel) + camera.Up * (float)(down * camera.UnitsAPixel);
        else
        {
            camera.Yaw += across * 0.555;
            camera.Pitch = Math.Clamp(camera.Pitch + down * 0.2, -10, 85);
        }
        lastPoint = point;
        Draw();
    }

    private void ViewReleased(object sender, MouseButtonEventArgs e)
    {
        bool ends = panning ? e.ChangedButton is MouseButton.Right or MouseButton.Middle : e.ChangedButton == MouseButton.Left;
        if (!dragging || !ends) return;
        ViewFrame.ReleaseMouseCapture();
        e.Handled = true;
        Draw();
    }

    private void ViewCaptureLost(object sender, MouseEventArgs e)
    {
        dragging = panning = false;
        ViewFrame.Cursor = Cursors.Hand;
    }

    private void ViewScrolled(object sender, MouseWheelEventArgs e)
    {
        camera.Zoom = Math.Clamp(camera.Zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), ModelCamera.LeastZoom, ModelCamera.MostZoom);
        Draw();
        e.Handled = true;
    }

    private void ResetClicked(object sender, RoutedEventArgs e)
    {
        camera.Yaw = 310;
        camera.Pitch = 18;
        camera.Zoom = 1;
        camera.Pan = Vector3.Zero;
        Draw();
    }

    // ---- choosing ----

    private void OwnClicked(object sender, RoutedEventArgs e)
    {
        // a file picked before (and another model chosen since) comes back as it was; with none, or with it up already,
        // one is asked for, and closing that without a file changes nothing: the model up stays up
        if (picked is null || own)
        {
            PickFile();
            return;
        }
        own = true;
        gameUnit = null;
        shownLevel = "High";
        ShowAll();
    }

    // ---- the game units' cards ----

    /// <summary>
    /// The game units' cards, as many across as fit: the copied unit's first (its own model), then each ground vehicle
    /// with a model, those lacking a part the unit uses dim with what they lack, or hidden by the switch; those matching
    /// the words in Find only.
    /// </summary>
    private void ShowCards()
    {
        if (gameModels is null)
        {
            UnitCards.ItemsSource = new object[] { new EmptyLine(Texts.Get(copiedModel is null || copiedModel.Mesh is not null ? "Units.OwnModel.ReadingUnits" : "Units.OwnModel.NoUnits")) };
            return;
        }
        string find = FindBox.Text.Trim();
        bool showMissing = MissingSwitch.IsChecked == true;
        List<GameUnitModel> shown = [.. gameModels.Where(each => (showMissing || each.Missing is null)
            && (find.Length == 0 || each.Unit.Name.Contains(find, StringComparison.CurrentCultureIgnoreCase) || each.Unit.Descriptor.Contains(find, StringComparison.OrdinalIgnoreCase)))];
        missingOf = gameModels.Where(each => each.Missing is not null).ToDictionary(each => each.Unit, each => Texts.Get("Units.OwnModel.Missing", ("part", PartName(each.Missing!))), ReferenceEqualityComparer.Instance);
        if (shown.Count == 0)
        {
            UnitCards.ItemsSource = new object[] { new EmptyLine(Texts.Get("Units.NoneMatch")) };
            return;
        }
        cardColumns = CardRowView.ColumnsFor(ZoomedCardsWidth);
        GameTitle game = source?.Game ?? GameTitle.Warno;
        string firstSide = UnitNames.SidesOf(game)[0];
        var rows = new List<object>();
        for (int start = 0; start < shown.Count; start += cardColumns)
        {
            List<Unit> row = [.. shown.Skip(start).Take(cardColumns).Select(each => each.Unit)];
            rows.Add(new CardRowLine(row, cardColumns, IsLast: start + cardColumns >= shown.Count, chosenCard, each => each.Side == firstSide,
                tile => tile.ShowUnfit(missingOf.GetValueOrDefault(tile.Unit))));
        }
        UnitCards.ItemsSource = rows;
    }

    /// <summary>What each game unit's model lacks, as its card says: "No turret 1".</summary>
    private Dictionary<object, string> missingOf = new(ReferenceEqualityComparer.Instance);

    private void UnitCardsResized(object sender, SizeChangedEventArgs e)
    {
        if (gameModels is not null && CardRowView.ColumnsFor(ZoomedCardsWidth) != cardColumns) ShowCards();
    }

    /// <summary>The unit cards' zoom as a scale (Ctrl+wheel over them), 1 at 100%.</summary>
    private double cardsScale = 1;

    /// <summary>The cards' width for their rows, at the zoom: the room beside the scrollbar, which takes 14 pixels when it shows.</summary>
    private double ZoomedCardsWidth => Math.Max(0, UnitCards.ActualWidth - 14) / cardsScale;

    private void FindChanged(object sender, TextChangedEventArgs e) => ShowCards();

    private void MissingSwitchClicked(object sender, RoutedEventArgs e) => ShowCards();

    /// <summary>
    /// A card chosen: the copied unit's gives its own model back, another's shows its model with its checks; a card
    /// whose model lacks a part the unit uses cannot be chosen.
    /// </summary>
    private void CardPressed(object sender, MouseButtonEventArgs e)
    {
        Unit? unit = null;
        for (DependencyObject? at = e.OriginalSource as DependencyObject; at is not null && unit is null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is UnitTile tile) unit = tile.Unit;
        if (unit is null || source is null) return;
        // a squad's card shows its models under the cards, to take one at a time
        if (squadMode)
        {
            e.Handled = true;
            _ = PickSource(unit);
            return;
        }
        if (missingOf.ContainsKey(unit)) return;
        e.Handled = true;
        // levels of the user's own picked for another model go with it
        if (own || unit.Descriptor != (gameUnit ?? copied)?.Descriptor) gameMid = gameLow = null;
        shownLevel = "High";
        own = false;
        if (copied is not null && unit.Descriptor == copied.Descriptor)
        {
            gameUnit = null;
            gameModel = null;
            gameReading++;
        }
        else if (!ReferenceEquals(unit, gameUnit))
        {
            gameUnit = unit;
            _ = ReadGameModel(unit, source);
        }
        ShowAll();
    }

    private void BrowseClicked(object sender, RoutedEventArgs e) => PickFile();

    /// <summary>Asks for an .fbx file and reads it; false when none was picked.</summary>
    private bool PickFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Units.OwnModel.Pick.Title"), Filter = Texts.Get("Units.OwnModel.Pick.Filter") + "|*.fbx" };
        if (picked is not null) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(picked.File);
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return false;
        own = true;
        gameUnit = null;
        keptPictures = null;
        keptName = null;
        shownLevel = "High";
        string file = dialog.FileName;
        // detail levels beside it, named as the game's are (_MID, _LOW), here or in a LODS folder
        midFile = LevelBeside(file, "_MID") ?? midFile;
        lowFile = LevelBeside(file, "_LOW") ?? lowFile;
        _ = ReadPicked(file, reading);
        return true;
    }

    private static string? LevelBeside(string file, string suffix)
    {
        string folder = System.IO.Path.GetDirectoryName(file) ?? "", stem = System.IO.Path.GetFileNameWithoutExtension(file);
        foreach (string place in new[] { System.IO.Path.Combine(folder, stem + suffix + ".fbx"), System.IO.Path.Combine(folder, "LODS", stem + suffix + ".fbx"),
            System.IO.Path.Combine(folder, "LODS", stem, stem + suffix + ".fbx") })
            if (File.Exists(place)) return place;
        return null;
    }

    private void BrowseLevelClicked(object sender, RoutedEventArgs e)
    {
        string level = (string)((FrameworkElement)sender).Tag;
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Texts.Get("Units.OwnModel.PickLevel.Title"), Filter = Texts.Get("Units.OwnModel.Pick.Filter") + "|*.fbx" };
        if (picked is not null) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(picked.File);
        if (picked is null && LevelFile(level == "Mid" ? "Low" : "Mid") is string other) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(other);
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        SetLevelFile(level, dialog.FileName);
        ShowAll();
    }

    private void ClearLevelClicked(object sender, RoutedEventArgs e)
    {
        string level = (string)((FrameworkElement)sender).Tag;
        SetLevelFile(level, null);
        if (shownLevel == level) shownLevel = "High";
        ShowAll();
    }

    /// <summary>Gives a farther level a file of the user's own (null for none): the own model's, or the game model's.</summary>
    private void SetLevelFile(string level, string? file)
    {
        if (own && level == "Mid") midFile = file;
        else if (own) lowFile = file;
        else if (level == "Mid") gameMid = file;
        else gameLow = file;
    }

    /// <summary>The Parts switch under the view: shows or hides the marks on the model.</summary>
    /// <summary>The Wireframe switch under the view: the model's triangles drawn over it, as in the unit's 3D view.</summary>
    private void WireframeClicked(object sender, RoutedEventArgs e)
    {
        if (renderer is not null) renderer.ShowsWireframe = WireframeSwitch.IsChecked == true;
        Draw();
    }

    private void MarksSwitchClicked(object sender, RoutedEventArgs e)
    {
        Marks.Visibility = MarksSwitch.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Draw();
    }

    private void TexturesClicked(object sender, RoutedEventArgs e)
    {
        texturesOpen = !texturesOpen;
        ShowTextures();
    }

    // ---- keeping ----

    /// <summary>
    /// The model of the user's own for a unit, its files kept with the app's pictures (the .fbx as the copy the mod
    /// carries); null when the copied unit's model is kept. Throws when a file cannot be kept.
    /// </summary>
    /// <param name="descriptor">The unit's descriptor, which its look's key is made from.</param>
    /// <param name="keep">Keeps a file's bytes under a name, with the app's pictures; returns where.</param>
    /// <exception cref="IOException">A file could not be read or kept.</exception>
    public OwnModel? Keep(string descriptor, Func<byte[], string, string> keep)
    {
        if (squadMode) return KeepSquad(descriptor);
        // a game unit's model: its detail levels, and the copied unit's own depiction; no files
        if (!own && gameUnit is not null && kind is not null && kind != GameUnitModels.Vehicle)
        {
            // a squad's or aircraft's: the rules copy its look with the other's soldiers or model when made
            if (Blocks || copied?.Look?.Depiction is not string ownLookKey || gameUnit.Look?.Depiction is not string theirKey) return null;
            return new OwnModel
            {
                Key = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix), CopiedKey = ownLookKey, Kind = kind,
                ModelOf = gameUnit.Descriptor, ModelOfName = gameUnit.Name, ModelOfKey = theirKey,
                ModelOfMesh = kind != OwnModel.SquadKind && gameUnit.Look.Mesh is string mesh ? "$/GFX/DepictionResources/" + mesh : null,
            };
        }
        // Steel Division 2's: the rules copy the model's depiction when made (SteelDivisionLooks.ModelFor)
        if (!own && gameUnit is not null && source?.Game == GameTitle.SteelDivision2)
            return Blocks || kind != GameUnitModels.Vehicle ? null
                : new OwnModel { Key = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix), ModelOf = gameUnit.Descriptor, ModelOfName = gameUnit.Name };
        if (!own && gameUnit is not null)
        {
            if (Blocks || gameModel?.Look is not (string theirDepiction, string theirs) || copiedModel?.Look is not (string ownDepiction, _) || copiedModel.Key is not string ownKey) return null;
            string gameKey = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix);
            var game = new OwnModel
            {
                Key = gameKey, CopiedKey = ownKey, Depiction = ownDepiction, Alternatives = theirs,
                ModelOf = gameUnit.Descriptor, ModelOfName = gameUnit.Name, ModelOfParts = OwnModel.HungModels(theirDepiction),
            };
            // farther levels of the user's own, carried in the unit's own folder
            if (gameMid is not null || gameLow is not null)
            {
                game.Folder = (Destination(gameKey) ?? "Assets/3D/Units/" + gameKey + "/").TrimEnd('/');
                KeepFiles(game, gameKey, null, null, [], gameMid, gameLow, keep);
            }
            return game;
        }
        // the unit's own model, with farther levels of the user's own
        if (!own)
        {
            if ((gameMid is null && gameLow is null) || !GameLevelsOpen || copiedModel?.Look is not (string lookDepiction, string lookAlternatives) || copiedModel.Key is not string lookKey) return null;
            string levelKey = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix);
            var levels = new OwnModel
            {
                Key = levelKey, Folder = (Destination(levelKey) ?? "Assets/3D/Units/" + levelKey + "/").TrimEnd('/'), CopiedKey = lookKey,
                Depiction = lookDepiction, Alternatives = lookAlternatives,
            };
            KeepFiles(levels, levelKey, null, null, [], gameMid, gameLow, keep);
            return levels;
        }
        if (Blocks || picked is null || fit is null || copiedModel?.Look is not (string depiction, string alternatives) || copiedModel.Key is not string copiedKey) return null;
        string key = OwnModel.KeyFor(descriptor, AppData.Current.NamePrefix);
        var model = new OwnModel
        {
            Key = key, Folder = (Destination(key) ?? "Assets/3D/Units/" + key + "/").TrimEnd('/'), CopiedKey = copiedKey, Depiction = depiction, Alternatives = alternatives,
            // the export checks the model still has the points the game won't load it without
            NeededPoints = fit.NeededOfCopied,
        };
        // a kept file keeps the name the model was picked with
        KeepFiles(model, key, keptName ?? System.IO.Path.GetFileName(picked.File), fit.MakeCopy(picked.Bytes), picked.Materials, midFile, lowFile, keep);
        return model;
    }

    /// <summary>
    /// Keeps a model's files with the unit: the model up close (none for a game model), each farther level's file, and
    /// the pictures they name, a plain stand-in for each one not found.
    /// </summary>
    private void KeepFiles(OwnModel model, string key, string? name, byte[]? high, IEnumerable<MaterialMaps> highMaps, string? mid, string? low, Func<byte[], string, string> keep)
    {
        var named = new List<string>();
        var pictures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (name is not null && high is not null)
        {
            model.Files.Add(new OwnModelFile(keep(high, key + " - " + name), name, "High"));
            // the pictures the game's mod tools look for: those the model names, and each material's maps by their names
            named.AddRange(PickedModel.PicturesNamed(high).Concat(highMaps.SelectMany(material => material.MissingNames)));
            foreach (string file in highMaps.SelectMany(material => material.Found)) pictures.TryAdd(System.IO.Path.GetFileName(file), file);
        }
        foreach ((string level, string? file) in new[] { ("Mid", mid), ("Low", low) })
        {
            if (file is null) continue;
            string levelName = System.IO.Path.GetFileName(file);
            if (name is not null && string.Equals(levelName, name, StringComparison.OrdinalIgnoreCase)) levelName = System.IO.Path.GetFileNameWithoutExtension(name) + "_" + level.ToUpperInvariant() + ".fbx";
            byte[] levelBytes = File.ReadAllBytes(file);
            model.Files.Add(new OwnModelFile(keep(levelBytes, key + " - " + levelName), levelName, level));
            try
            {
                named.AddRange(PickedModel.PicturesNamed(levelBytes));
                List<MaterialMaps> levelMaps = PickedModel.MapsBeside(file, keptPictures);
                named.AddRange(levelMaps.SelectMany(material => material.MissingNames));
                foreach (string map in levelMaps.SelectMany(material => material.Found)) pictures.TryAdd(System.IO.Path.GetFileName(map), map);
            }
            catch (InvalidDataException) { }
        }
        // a kept picture keeps the name the model gives it
        foreach ((string given, string file) in keptPictures ?? []) if (pictures.Remove(System.IO.Path.GetFileName(file))) pictures[given] = file;
        // a picture the unit's model has already is used as it is kept
        var keptAlready = new HashSet<string>((IEnumerable<string>?)keptPictures?.Values ?? [], StringComparer.OrdinalIgnoreCase);
        // the game's mod tools stop at a picture a model names that is not carried with it: a plain stand-in is carried
        // in its place, so the material shows plain, as the checks say
        foreach (string missing in named.Where(picture => !pictures.ContainsKey(picture)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            keptAlready.Add(pictures[missing] = keep(PickedModel.StandIn(missing), key + " - " + missing));
        foreach ((string pictureName, string file) in pictures)
            model.Files.Add(new OwnModelFile(keptAlready.Contains(file) ? file : keep(File.ReadAllBytes(file), key + " - " + pictureName), pictureName));
    }
}
