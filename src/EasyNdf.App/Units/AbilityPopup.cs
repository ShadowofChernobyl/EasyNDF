using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// New Ability and Edit Ability, opened from New or Edit Specialty over it, in the middle: the ability's name, then its
/// tabs. Targets: how far it reaches, whose units, which tags, the zone and the range circle. When: how it starts, its
/// delay and length, how it stacks and what its unit must be. Button, for one that starts on order: its button's text,
/// tooltip and spot in the order panel. Effects: what it does to each target and to its unit.
/// Create or Done keeps it, while what is missing is said at their left; Cancel or Esc closes it without, asking first
/// when something was changed. One of WARNO's own opens on its effects, and only their numbers can be changed.
/// </summary>
public sealed class AbilityPopup
{
    private const double Width = 419, LabelWidth = 96;

    /// <summary>Tags offered for targets and conditions; any other can be typed.</summary>
    private static readonly string[] Tags =
    [
        "GroundUnits", "Infanterie", "Char_Standard", "Artillerie", "Reco", "Helo", "Avion", "UAV", "Gunship", "Unite_transportable", "Infanterie_CMD",
        "Infanterie_AA", "Infanterie_IFV", "Infanterie_Reco", "AA_radar", "reco_radar", "isGSR", "noSIGINT", "Inf_instructed", "CBR_cible",
    ];

    /// <summary>Tags the game raises on units as things happen (a unit is suppressed, routs, bails out), for conditions and effects.</summary>
    private static readonly string[] RaisedTags =
    [
        "Bailed_Out", "Courage", "GroundUnit_Engaged", "GroundUnit_Stressed", "GroundUnit_Suppressed", "Hors_Transport", "Infanterie_Engaged",
        "Infanterie_Stressed", "Infanterie_Suppressed", "Panique", "RadioJammed", "Stunned", "choc_ok", "snipe_ok", "xp_elite", "xp_regular", "xp_veteran",
    ];

    private readonly ModAbility? editing;
    private readonly IReadOnlySet<string> takenNames;
    private readonly Func<ModAbility, string?> keep;
    private readonly Action back;
    private readonly Action<ModAbility>? delete;

    /// <summary>The ability as WARNO has it, when it is one of WARNO's; null for the mod's own.</summary>
    private readonly GameAbilityParts? game;

    private readonly TextBox nameBox = new();
    private readonly TextBox rangeBox = new() { Width = 70 }, delayBox = new() { Width = 70 }, lastsBox = new() { Width = 70 };
    private readonly ComboBox affects = new(), onlyTag = new(), neverTag = new(), zone = new();
    private readonly ComboBox circle = new(), circleColor = new() { Width = 90, Margin = new Thickness(6, 0, 0, 0) };
    private readonly ComboBox starts = new(), stacking = new();
    private readonly TextBox buttonBox = new(), buttonTipBox = new();
    private readonly ComboBox buttonSpot = new();
    private readonly TextBlock[] spotNames = [new(), new(), new(), new()];
    private readonly Border[] spotFrames = [new(), new(), new(), new()];
    private readonly TabItem buttonTab;
    private readonly Func<ModAbility, ButtonPlace> placeOf;
    private readonly CheckBox itselfToo = new(), inBuildings = new(), inTransports = new(), unitsItCarries = new(), onlySeen = new(), fromTransport = new();
    private readonly TextBlock problem = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button create = new();

    private readonly List<AbilityCondition> conditions;
    private readonly EffectList targetEffects, selfEffects;
    private readonly ItemList conditionList;

    /// <summary>The pop-up, built, for the owner to show.</summary>
    public FrameworkElement Box { get; }

    /// <param name="editing">The ability to change; null for a new one.</param>
    /// <param name="takenNames">The code names the mod's other abilities have.</param>
    /// <param name="parent">Where it goes back to: "New Specialty" or "Edit Specialty", for its breadcrumb.</param>
    /// <param name="keep">Create or Done: the ability; what went wrong, or null.</param>
    /// <param name="back">Cancel or Esc.</param>
    /// <param name="delete">Delete…, for an ability being changed; null for a new one.</param>
    /// <param name="placeOf">Where an ability's button is, and which of the game's orders its units have buttons for.</param>
    /// <param name="list">The pop-up its parent was opened from, for its breadcrumb; null for Specialties.</param>
    /// <param name="game">For one of WARNO's abilities, it as WARNO has it: only its effects' numbers can be changed.</param>
    public AbilityPopup(ModAbility? editing, IReadOnlySet<string> takenNames, string parent, Func<ModAbility, string?> keep, Action back, Action<ModAbility>? delete,
        Func<ModAbility, ButtonPlace> placeOf, string? list = null, GameAbilityParts? game = null)
    {
        this.game = game;
        this.placeOf = placeOf;
        this.editing = editing;
        this.takenNames = takenNames;
        this.keep = keep;
        this.back = back;
        this.delete = delete;
        ModAbility start = editing ?? new ModAbility();
        conditions = [.. start.Conditions];
        targetEffects = new EffectList(start.TargetEffects, ShowProblem, game?.OnTargets);
        selfEffects = new EffectList(start.SelfEffects, ShowProblem, game?.OnItself);
        conditionList = new ItemList(() => conditions.Select(ConditionText).ToList(), at =>
        {
            conditions.RemoveAt(at);
        });

        string title = Texts.Get(editing is null ? "Units.Ability.New.Title" : "Units.Ability.Edit.Title");
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.Bold };
        var crumb = new TextBlock { Text = (list ?? Texts.Get("Units.Pane.Specialties")) + " › " + parent + " › " + title, FontSize = 11, Margin = new Thickness(0, 0, 0, 7), TextTrimming = TextTrimming.CharacterEllipsis };
        crumb.SetResourceReference(TextBlock.ForegroundProperty, "muted");

        var nameRow = Fields();
        nameBox.Text = game is null ? start.Title : SpecialtyPopup.GameAbilityLabel(start.Name);
        nameBox.Tag = Texts.Get("Units.Ability.Name.Hint");
        nameBox.ToolTip = game is null ? Texts.Get("Units.Ability.Name.Tip") : OnlyNumbers;
        nameBox.IsReadOnly = game is not null;
        nameBox.TextChanged += (_, _) =>
        {
            ShowProblem();
            ShowButton();
        };
        AddField(nameRow, "Units.Specialty.Name", nameBox);

        var tabs = new TabControl { Margin = new Thickness(0, 8, 0, 0), Height = 330 };
        tabs.SetResourceReference(FrameworkElement.StyleProperty, "SheetTabs");
        tabs.Items.Add(Tab("Units.Ability.Targets", OnlyShown(TargetsPage(start))));
        tabs.Items.Add(Tab("Units.Ability.When", OnlyShown(WhenPage(start))));
        tabs.Items.Add(buttonTab = Tab("Units.Ability.Button", ButtonPage(start)));
        tabs.Items.Add(Tab("Units.Ability.Effects", EffectsPage()));
        if (game is not null)
        {
            tabs.SelectedIndex = tabs.Items.Count - 1;
            // its color is WARNO's, which the list of colors may not have
            circleColor.Visibility = Visibility.Collapsed;
        }
        starts.SelectionChanged += (_, _) =>
        {
            ShowButton();
            ShowProblem();
        };

        problem.SetResourceReference(TextBlock.ForegroundProperty, "warn");
        var parts = new StackPanel { Children = { heading, crumb, nameRow, tabs, Foot() } };
        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        Box = box;
        ShowProblem();
        ShowButton();
        asOpened = Text(Current());
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (game is not null)
            {
                box.Focus();
                return;
            }
            nameBox.Focus();
            nameBox.SelectAll();
        });
    }

    /// <summary>Why the rest of one of WARNO's abilities is off.</summary>
    private static string OnlyNumbers => Texts.Get("Units.Ability.OnlyNumbers.Tip");

    /// <summary>A page of one of WARNO's abilities: to be read, with the reason over all of it.</summary>
    private StackPanel OnlyShown(StackPanel page)
    {
        if (game is null) return page;
        page.IsEnabled = false;
        page.Background = Brushes.Transparent;
        page.ToolTip = OnlyNumbers;
        ToolTipService.SetShowOnDisabled(page, true);
        return page;
    }

    private static TabItem Tab(string header, UIElement content)
    {
        var page = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) };
        // the page's text in the usual colour, not the tab header's
        page.SetResourceReference(TextElement.ForegroundProperty, "ink");
        var tab = new TabItem { Header = Texts.Get(header), Content = page };
        tab.SetResourceReference(FrameworkElement.StyleProperty, "SheetTab");
        return tab;
    }

    // ---- Targets ----

    private StackPanel TargetsPage(ModAbility start)
    {
        var fields = Fields();
        rangeBox.Text = start.RangeGru.ToString(Texts.Catalog.Culture);
        rangeBox.TextChanged += (_, _) => ShowProblem();
        AddField(fields, "Units.Ability.Range", WithUnit(rangeBox, Texts.Get("Units.Ability.Range.Unit")), "Units.Ability.Range.Tip");
        Fill(affects, [(ModAbility.Enemy, "Units.Ability.Affects.Enemy"), (ModAbility.Allied, "Units.Ability.Affects.Allied"), (ModAbility.Own, "Units.Ability.Affects.Own"), (ModAbility.AnySide, "Units.Ability.Affects.Any")], start.Affects);
        AddField(fields, "Units.Ability.Affects", affects);
        FillTags(onlyTag, Texts.Get("Units.Ability.AnyUnit"), Tags, start.OnlyTag);
        AddField(fields, "Units.Ability.OnlyTagged", onlyTag, "Units.Ability.OnlyTagged.Tip");
        FillTags(neverTag, Texts.Get("Units.Ability.NoTag"), Tags, start.NeverTag);
        AddField(fields, "Units.Ability.NeverTagged", neverTag, "Units.Ability.NeverTagged.Tip");
        ShowZones(start.Zone);
        affects.SelectionChanged += (_, _) => ShowZones(Chosen(zone));
        AddField(fields, "Units.Ability.Zone", zone, "Units.Ability.Zone.Tip");

        var checks = new UniformGrid2(2) { Margin = new Thickness(LabelWidth, 6, 0, 6) };
        foreach ((CheckBox check, string text, string tip, bool on) in (ValueTuple<CheckBox, string, string, bool>[])
        [
            (itselfToo, "Units.Ability.ItselfToo", "Units.Ability.ItselfToo.Tip", start.ItselfToo),
            (inBuildings, "Units.Ability.InBuildings", "Units.Ability.InBuildings.Tip", start.InBuildings),
            (inTransports, "Units.Ability.InTransports", "Units.Ability.InTransports.Tip", start.InTransports),
            (unitsItCarries, "Units.Ability.UnitsItCarries", "Units.Ability.UnitsItCarries.Tip", start.UnitsItCarries),
            (onlySeen, "Units.Ability.OnlySeen", "Units.Ability.OnlySeen.Tip", start.OnlySeen),
            (fromTransport, "Units.Ability.FromTransport", "Units.Ability.FromTransport.Tip", start.FromTransport),
        ])
        {
            check.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
            check.Content = Texts.Get(text);
            check.ToolTip = Texts.Get(tip);
            check.IsChecked = on;
            check.Margin = new Thickness(0, 0, 0, 4);
            checks.Add(check);
        }
        // a unit is never its own enemy: the box is off with Enemy units, its tick back with any other choice
        bool itselfTicked = start.ItselfToo;
        ToolTipService.SetShowOnDisabled(itselfToo, true);
        void ShowItself()
        {
            bool enemy = Chosen(affects) == ModAbility.Enemy;
            if (enemy && itselfToo.IsEnabled) itselfTicked = itselfToo.IsChecked == true;
            if (enemy) itselfToo.IsChecked = false;
            else if (!itselfToo.IsEnabled) itselfToo.IsChecked = itselfTicked;
            (itselfToo.IsEnabled, itselfToo.Opacity) = (!enemy, enemy ? 0.6 : 1);
            itselfToo.ToolTip = Texts.Get(enemy ? "Units.Ability.ItselfToo.Enemy.Tip" : "Units.Ability.ItselfToo.Tip");
        }
        affects.SelectionChanged += (_, _) => ShowItself();
        ShowItself();

        var circleRow = Fields();
        Fill(circle, [("Selected", "Units.Ability.Circle.Selected"), ("SelectedAlone", "Units.Ability.Circle.SelectedAlone"), ("Never", "Units.Ability.Circle.Never")], start.Circle);
        Fill(circleColor, [("Yellow", "Units.Ability.Color.Yellow"), ("White", "Units.Ability.Color.White"), ("Red", "Units.Ability.Color.Red"), ("Green", "Units.Ability.Color.Green"),
            ("Blue", "Units.Ability.Color.Blue")], start.CircleColor);
        var both = new DockPanel();
        DockPanel.SetDock(circleColor, Dock.Right);
        both.Children.Add(circleColor);
        both.Children.Add(circle);
        AddField(circleRow, "Units.Ability.Circle", both, "Units.Ability.Circle.Tip");
        return new StackPanel { Children = { fields, checks.Panel, circleRow } };
    }

    /// <summary>
    /// The zones a target can be in, named from the player's side: the game keeps whose zone it is as the target sees it,
    /// so an enemy in the player's zone is in its enemy's. A neutral zone, which an earlier version offered, is no check.
    /// </summary>
    private void ShowZones(string chosen)
    {
        string side = Chosen(affects) switch { ModAbility.Enemy => "Enemy", ModAbility.AnySide => "Any", _ => "Own" };
        zone.Items.Clear();
        // the player's side first
        string[] kinds = side == "Own" ? ["Allied", "Own", "Enemy"] : ["Enemy", "Allied", "Own"];
        Fill(zone, [("None", "Units.Ability.Zone.None"), ("Any", "Units.Ability.Zone.Any"),
            .. kinds.Select(kind => (kind, ZoneText(side, kind)))], chosen == "Neutral" ? "None" : chosen);
    }

    private static string ZoneText(string side, string kind) => (side, kind) switch
    {
        ("Enemy", "Enemy") or ("Own", "Allied") => "Units.Ability.Zone.Yours",
        ("Enemy", "Allied") or ("Own", "Enemy") => "Units.Ability.Zone.Theirs",
        ("Enemy", _) => "Units.Ability.Zone.TheirsAlone",
        ("Own", _) => "Units.Ability.Zone.YoursAlone",
        (_, "Enemy") => "Units.Ability.Zone.ItsEnemys",
        (_, "Allied") => "Units.Ability.Zone.ItsSides",
        _ => "Units.Ability.Zone.ItsSidesAlone",
    };

    // ---- When ----

    private StackPanel WhenPage(ModAbility start)
    {
        var fields = Fields();
        Fill(starts, [("Auto", "Units.Ability.Starts.Auto"), ("Order", "Units.Ability.Starts.Order")], start.Starts);
        ((ComboBoxItem)starts.Items[1]).ToolTip = Texts.Get("Units.Ability.Starts.Order.Tip");
        AddField(fields, "Units.Ability.Starts", starts, "Units.Ability.Starts.Tip");
        delayBox.Text = start.Delay.ToString("0.##", Texts.Catalog.Culture);
        delayBox.TextChanged += (_, _) => ShowProblem();
        AddField(fields, "Units.Ability.Delay", WithUnit(delayBox, Texts.Get("Units.Ability.Delay.Unit")), "Units.Ability.Delay.Tip");
        lastsBox.Text = start.Lasts is double lasts ? lasts.ToString("0.##", Texts.Catalog.Culture) : "";
        lastsBox.Tag = Texts.Get("Units.Ability.Lasts.Hint");
        lastsBox.TextChanged += (_, _) => ShowProblem();
        AddField(fields, "Units.Ability.Lasts", WithUnit(lastsBox, Texts.Get("Units.Ability.Seconds")), "Units.Ability.Lasts.Tip");
        Fill(stacking, [("Once", "Units.Ability.Stacking.Once"), ("EachUnit", "Units.Ability.Stacking.EachUnit"), ("Always", "Units.Ability.Stacking.Always")], start.Stacking);
        AddField(fields, "Units.Ability.Stacking", stacking, "Units.Ability.Stacking.Tip");

        var label = Muted(Texts.Get("Units.Ability.Conditions"), new Thickness(0, 8, 0, 3));
        var kind = new ComboBox();
        Fill(kind, [(AbilityCondition.NotMoving, "Units.Ability.Condition.NotMoving"), (AbilityCondition.Moving, "Units.Ability.Condition.Moving"),
            (AbilityCondition.AfterFiring, "Units.Ability.Condition.AfterFiring"), (AbilityCondition.HasTag, "Units.Ability.Condition.HasTag"),
            (AbilityCondition.HasNotTag, "Units.Ability.Condition.HasNotTag")], AbilityCondition.NotMoving);
        var seconds = new TextBox { Width = 46, Text = "15", Margin = new Thickness(6, 0, 0, 0) };
        var tag = new ComboBox { Width = 150, Margin = new Thickness(6, 0, 0, 0) };
        foreach (string each in RaisedTags.Concat(Tags)) tag.Items.Add(each);
        tag.SelectedIndex = 0;
        void Shown()
        {
            string chosen = Chosen(kind);
            seconds.Visibility = chosen == AbilityCondition.AfterFiring ? Visibility.Visible : Visibility.Collapsed;
            tag.Visibility = chosen is AbilityCondition.HasTag or AbilityCondition.HasNotTag ? Visibility.Visible : Visibility.Collapsed;
        }
        kind.SelectionChanged += (_, _) => Shown();
        Shown();
        StackPanel add = conditionList.AddRow([kind, seconds, tag], "Units.Ability.Condition.Add.Tip", "Units.Ability.Condition.Remove.Tip", () => Chosen(kind) != AbilityCondition.AfterFiring ? null
            : Number(seconds.Text) is not double typed ? Texts.Get("Units.Ability.Amount.Number") : typed < AbilityCondition.LeastSeconds ? Texts.Get("Units.Ability.Condition.Seconds") : null, () =>
        {
            string chosen = Chosen(kind);
            AbilityCondition? made = chosen switch
            {
                AbilityCondition.AfterFiring => Number(seconds.Text) is double time && time >= 0 ? new AbilityCondition(chosen, time) : null,
                AbilityCondition.HasTag or AbilityCondition.HasNotTag => tag.SelectedItem is string name ? new AbilityCondition(chosen, null, name) : null,
                _ => new AbilityCondition(chosen),
            };
            if (made is null) return false;
            conditions.Add(made);
            return true;
        });
        return new StackPanel { Children = { fields, label, conditionList.Box, add } };
    }

    /// <summary>Whose units an ability affects, as its list says it.</summary>
    internal static string AffectsText(string affects) => affects switch
    {
        ModAbility.Enemy => Texts.Get("Units.Ability.Affects.Enemy"),
        ModAbility.Allied => Texts.Get("Units.Ability.Affects.Allied"),
        ModAbility.Own => Texts.Get("Units.Ability.Affects.Own"),
        _ => Texts.Get("Units.Ability.Affects.Any"),
    };

    /// <summary>A condition as its list shows it; one of WARNO's that is none of these by its name in the files.</summary>
    internal static string ConditionText(AbilityCondition condition) => condition.Kind switch
    {
        AbilityCondition.NotMoving => Texts.Get("Units.Ability.Condition.NotMoving"),
        AbilityCondition.Moving => Texts.Get("Units.Ability.Condition.Moving"),
        AbilityCondition.AfterFiring => Texts.Get("Units.Ability.Condition.AfterFiring.Line", ("seconds", (condition.Seconds ?? 0).ToString("0.##", Texts.Catalog.Culture))),
        AbilityCondition.HasTag => Texts.Get("Units.Ability.Condition.HasTag") + ": " + condition.Tag,
        AbilityCondition.HasNotTag => Texts.Get("Units.Ability.Condition.HasNotTag") + ": " + condition.Tag,
        _ => condition.Kind,
    };

    // ---- Button ----

    /// <summary>Where an ability's button is (1 to 4), and which of the game's orders the units with it have.</summary>
    public sealed record ButtonPlace(int Spot, SpecialOrders Orders);

    /// <summary>The colors of the game's order panel.</summary>
    private static readonly Brush PanelBack = Color("#14566a"), PanelEdge = Color("#4d8a9b"), PanelText = Color("#dfeef0"),
        SpotBack = Color("#3a7484"), SpotEdge = Color("#5e93a1"), OwnBack = Color("#5a96a6"), OwnEdge = Color("#e6cf55");

    private static Brush Color(string code)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// The button's text (the ability's name when left empty), its tooltip and its spot; then the order panel's Special
    /// column as the game draws it, with what its units have there, where a click moves the button.
    /// </summary>
    private StackPanel ButtonPage(ModAbility start)
    {
        var fields = Fields();
        buttonBox.Text = start.ButtonText;
        buttonBox.TextChanged += (_, _) => ShowButton();
        AddField(fields, "Units.Ability.Button.Text", buttonBox, "Units.Ability.Button.Text.Tip");
        buttonTipBox.Text = start.ButtonTip;
        buttonTipBox.Tag = Texts.Get("Units.Ability.Button.Tooltip.Hint");
        AddField(fields, "Units.Ability.Button.Tooltip", buttonTipBox, "Units.Ability.Button.Tooltip.Tip");
        void AddSpot(int spot, string name, string what)
        {
            // the spot, and dim after it the game's order there, in the box as in the list
            var line = new FrameworkElementFactory(typeof(StackPanel));
            line.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var place = new FrameworkElementFactory(typeof(TextBlock));
            place.SetValue(TextBlock.TextProperty, name);
            var dim = new FrameworkElementFactory(typeof(TextBlock));
            dim.SetValue(TextBlock.TextProperty, what);
            dim.SetValue(TextBlock.FontWeightProperty, FontWeights.Normal);
            dim.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            dim.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            line.AppendChild(place);
            line.AppendChild(dim);
            var item = new ComboBoxItem { Content = name, ContentTemplate = new DataTemplate { VisualTree = line }, Tag = spot.ToString(CultureInfo.InvariantCulture) };
            System.Windows.Automation.AutomationProperties.SetName(item, name + ", " + what);
            buttonSpot.Items.Add(item);
        }
        AddSpot(0, Texts.Get("Units.Ability.Button.Automatic"), Texts.Get("Units.Ability.Button.Automatic.Free"));
        string[] places = [Texts.Get("Units.Ability.Button.Spot.1"), Texts.Get("Units.Ability.Button.Spot.2"), Texts.Get("Units.Ability.Button.Spot.3"), Texts.Get("Units.Ability.Button.Spot.4")];
        for (int spot = 1; spot <= OnOrder.Spots; spot++) AddSpot(spot, places[spot - 1], OrderName(OnOrder.OrderInSpot[spot - 1]));
        buttonSpot.SelectedIndex = start.ButtonSpot;
        buttonSpot.SelectionChanged += (_, _) => ShowButton();
        AddField(fields, "Units.Ability.Button.Spot", buttonSpot, "Units.Ability.Button.Spot.Tip");

        var column = new StackPanel();
        column.Children.Add(new TextBlock { Text = Texts.Get("Units.Ability.Button.Special"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = PanelText, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
        var words = new StackPanel { Margin = new Thickness(14, 24, 0, 0) };
        for (int at = 0; at < OnOrder.Spots; at++)
        {
            int spot = at + 1;
            TextBlock name = spotNames[at];
            (name.FontWeight, name.FontSize, name.TextTrimming) = (FontWeights.Bold, 12, TextTrimming.CharacterEllipsis);
            (name.HorizontalAlignment, name.VerticalAlignment, name.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(4, 0, 4, 0));
            Border frame = spotFrames[at];
            (frame.Child, frame.Height, frame.Margin, frame.CornerRadius, frame.Cursor) = (name, 30, new Thickness(0, at == 0 ? 0 : 4, 0, 0), new CornerRadius(3), Cursors.Hand);
            frame.ToolTip = Texts.Get("Units.Ability.Button.Move.Tip");
            frame.MouseLeftButtonUp += (_, _) => buttonSpot.SelectedIndex = spot;
            column.Children.Add(frame);
            TextBlock what = Muted(OrderName(OnOrder.OrderInSpot[at]) + (spot == 2 ? ", " + Texts.Get("Units.Ability.Button.Evacuate") : ""), new Thickness(0));
            what.VerticalAlignment = VerticalAlignment.Center;
            what.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(new Border { Child = what, Height = 30, Margin = frame.Margin });
        }
        var panel = new Border { Child = column, Width = 148, Padding = new Thickness(7, 5, 7, 6), Background = PanelBack, BorderBrush = PanelEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) };
        var both = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        both.Children.Add(panel);
        both.Children.Add(words);
        return new StackPanel { Children = { fields, both } };
    }

    /// <summary>The name of one of the game's orders of the Special column.</summary>
    internal static string OrderName(SpecialOrders order) => Texts.Get(order switch
    {
        SpecialOrders.Smoke => "Units.Ability.Button.Smoke",
        SpecialOrders.UnloadAtPosition => "Units.Ability.Button.UnloadAt",
        SpecialOrders.Unload => "Units.Ability.Button.Unload",
        _ => "Units.Ability.Button.Sell",
    });

    /// <summary>The Button tab while the ability starts on order, and in it the panel with the button where it goes.</summary>
    private void ShowButton()
    {
        // called as the pages are made too
        if (buttonTab is null) return;
        bool onOrder = Chosen(starts) == ModAbility.Order;
        buttonTab.Visibility = onOrder ? Visibility.Visible : Visibility.Collapsed;
        if (!onOrder) return;
        buttonBox.Tag = nameBox.Text.Trim();
        ModAbility now = Current();
        ButtonPlace place = placeOf(now);
        for (int at = 0; at < OnOrder.Spots; at++)
        {
            bool isOwn = place.Spot == at + 1, isTaken = place.Orders.HasFlag(OnOrder.OrderInSpot[at]);
            spotNames[at].Text = isOwn ? now.ButtonLabel.ToUpper(Texts.Catalog.Culture) : isTaken ? OrderName(OnOrder.OrderInSpot[at]).ToUpper(Texts.Catalog.Culture) : "";
            spotNames[at].Foreground = isOwn ? Brushes.White : PanelText;
            Border frame = spotFrames[at];
            frame.Background = isOwn ? OwnBack : isTaken ? SpotBack : Brushes.Transparent;
            frame.BorderBrush = isOwn ? OwnEdge : SpotEdge;
            frame.BorderThickness = new Thickness(isOwn ? 2 : 1);
            frame.Opacity = isOwn ? 1 : 0.45;
        }
    }

    // ---- Effects ----

    private StackPanel EffectsPage() => new()
    {
        Children =
        {
            Muted(Texts.Get("Units.Ability.OnTargets"), new Thickness(0, 0, 0, 3)), targetEffects.Box, targetEffects.Adder,
            Muted(Texts.Get("Units.Ability.OnItself"), new Thickness(0, 10, 0, 3)), selfEffects.Box, selfEffects.Adder,
        },
    };

    // ---- foot, checks, keeping ----

    private DockPanel Foot()
    {
        create.Content = Texts.Get(editing is null ? "Units.Nation.Create" : "Units.Nation.Done");
        create.SetResourceReference(FrameworkElement.StyleProperty, "GoButton");
        create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => Keep();
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Units.Ability.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => _ = Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(create, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { cancel, create } };
        if (editing is not null && delete is not null)
        {
            var remove = new Button { Content = Texts.Get("Units.Specialty.Delete"), ToolTip = Texts.Get("Units.Ability.Delete.Tip"), Margin = new Thickness(0, 0, 8, 0) };
            remove.SetResourceReference(Control.ForegroundProperty, "warn");
            remove.Click += (_, _) => delete(editing);
            DockPanel.SetDock(remove, Dock.Left);
            foot.Children.Add(remove);
        }
        foot.Children.Add(problem);
        return foot;
    }

    private string Code => editing?.Name ?? ModAbility.NameFrom(nameBox.Text, takenNames);

    private string Problem()
    {
        // a number being typed into an effect
        if ((targetEffects.Problem ?? selfEffects.Problem) is string number) return number;
        if (game is not null) return "";
        if (nameBox.Text.Trim() == "" || !ModSpecialty.IsName(Code)) return Texts.Get("Units.Specialty.Problem.Name");
        if (takenNames.Contains(Code)) return Texts.Get("Units.Ability.Problem.Taken");
        if (Number(rangeBox.Text) is not double range || range < 0) return Texts.Get("Units.Ability.Problem.Range");
        if (Number(delayBox.Text) is not double delay || delay < 0) return Texts.Get("Units.Ability.Problem.Delay");
        if (lastsBox.Text.Trim() != "" && (Number(lastsBox.Text) is not double lasts || lasts <= 0)) return Texts.Get("Units.Ability.Problem.Lasts");
        if (targetEffects.Effects.Count == 0 && selfEffects.Effects.Count == 0) return Texts.Get("Units.Ability.Problem.Effect");
        // the two are two abilities, and a button gives one
        if (Chosen(starts) == ModAbility.Order && targetEffects.Effects.Count > 0 && selfEffects.Effects.Count > 0) return Texts.Get("Units.Ability.Problem.OrderBoth");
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

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (OpenList.Takes(e)) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _ = Cancel();
        }
        else if (e.Key == Key.Enter && e.OriginalSource is not ComboBox && e.OriginalSource is not TextBox { AcceptsReturn: true } && e.OriginalSource is not TextBox { Name: ItemList.AddBoxName })
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>What it was opened with, to tell whether something was changed.</summary>
    private readonly string asOpened;

    private static string Text(ModAbility ability) => ability.ToJson().ToJsonString();

    /// <summary>Cancel or Esc: closes it without its changes, asking first when there are any, as the rule popup does.</summary>
    public async Task Cancel()
    {
        if (Text(Current()) == asOpened || await MainView.Of(Box).Floating.MayDiscard()) back();
    }

    private void Keep()
    {
        if (Problem() != "" || keep(Current()) is not string why) return;
        problem.Text = why;
        problem.Visibility = Visibility.Visible;
    }

    /// <summary>The ability as the pop-up has it now.</summary>
    private ModAbility Current()
    {
        string? Tag(ComboBox box) => box.SelectedIndex <= 0 ? null : box.SelectedItem as string;
        return new ModAbility
        {
            Name = Code, Title = nameBox.Text.Trim(), RangeGru = (int)Math.Round(Number(rangeBox.Text) ?? 0), Affects = Chosen(affects),
            OnlyTag = Tag(onlyTag), NeverTag = Tag(neverTag), Zone = Chosen(zone),
            ItselfToo = itselfToo.IsChecked == true, InBuildings = inBuildings.IsChecked == true, InTransports = inTransports.IsChecked == true,
            UnitsItCarries = unitsItCarries.IsChecked == true, OnlySeen = onlySeen.IsChecked == true, FromTransport = fromTransport.IsChecked == true,
            Circle = Chosen(circle), CircleColor = Chosen(circleColor), Starts = Chosen(starts), Delay = Number(delayBox.Text) ?? 0,
            Lasts = lastsBox.Text.Trim() == "" ? null : Number(lastsBox.Text), Stacking = Chosen(stacking),
            ButtonText = buttonBox.Text.Trim(), ButtonTip = buttonTipBox.Text.Trim(), ButtonSpot = Math.Max(0, buttonSpot.SelectedIndex),
            Conditions = [.. conditions], TargetEffects = [.. targetEffects.Effects], SelfEffects = [.. selfEffects.Effects],
        };
    }

    // ---- small parts ----

    /// <summary>A number typed as the app writes numbers, or with a "." for the decimals; null when it is none.</summary>
    internal static double? Number(string text) => Data.TypedNumber.Read(text.Trim().TrimEnd('%'), Texts.Catalog.Culture);

    private static Grid Fields()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        return grid;
    }

    private static void AddField(Grid fields, string label, FrameworkElement value, string? tip = null)
    {
        int row = fields.RowDefinitions.Count;
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = Muted(Texts.Get(label), new Thickness(0, row == 0 ? 0 : 6, 0, 0));
        name.VerticalAlignment = VerticalAlignment.Center;
        value.Margin = new Thickness(0, row == 0 ? 0 : 6, 0, 0);
        if (tip is not null) value.ToolTip ??= Texts.Get(tip);
        Grid.SetRow(name, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        fields.Children.Add(name);
        fields.Children.Add(value);
    }

    private static StackPanel WithUnit(TextBox box, string unit)
    {
        var after = Muted(unit, new Thickness(6, 0, 0, 0));
        after.VerticalAlignment = VerticalAlignment.Center;
        after.TextTrimming = TextTrimming.CharacterEllipsis;
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { box, after } };
    }

    internal static TextBlock Muted(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, Margin = margin };
        block.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return block;
    }

    /// <summary>A drop-down of choices, each its value and its text's name, the one given chosen.</summary>
    internal static void Fill(ComboBox box, IEnumerable<(string Value, string Text)> choices, string chosen)
    {
        foreach ((string value, string text) in choices) box.Items.Add(new ComboBoxItem { Content = Texts.Get(text), Tag = value });
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == chosen) ?? box.Items[0];
    }

    internal static string Chosen(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    private static void FillTags(ComboBox box, string none, IEnumerable<string> tags, string? chosen)
    {
        box.Items.Add(none);
        foreach (string tag in tags) box.Items.Add(tag);
        if (chosen is not null && !box.Items.Contains(chosen)) box.Items.Add(chosen);
        box.SelectedItem = chosen ?? none;
    }

    /// <summary>A panel of two columns, filled row by row.</summary>
    private sealed class UniformGrid2(int columns)
    {
        public Grid Panel { get; } = MakeGrid(columns);

        public Thickness Margin { set => Panel.Margin = value; }

        private static Grid MakeGrid(int columns)
        {
            var grid = new Grid();
            for (int column = 0; column < columns; column++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            return grid;
        }

        public void Add(UIElement element)
        {
            int count = Panel.Children.Count, columns = Panel.ColumnDefinitions.Count;
            if (count % columns == 0) Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(element, count / columns);
            Grid.SetColumn(element, count % columns);
            Panel.Children.Add(element);
        }
    }

    /// <summary>A sunken list three rows high with a selected row, and an add row under it with + and −.</summary>
    internal sealed class ItemList
    {
        private readonly Func<IReadOnlyList<string>> lines;
        private readonly Action<int> remove;
        private readonly StackPanel rows = new();
        private readonly Button removeButton = new();
        private int at = -1;

        /// <summary>Told of the line clicked.</summary>
        public Action<int>? Clicked { get; init; }

        /// <summary>Whether a line has the star of a changed value.</summary>
        public Func<int, bool>? IsStarred { get; init; }

        /// <summary>Why no line can be taken out; null where they can.</summary>
        public string? WhyNotRemove { get; init; }

        /// <summary>The name of the add row's text boxes, where Enter adds to the list.</summary>
        public const string AddBoxName = "AddRowBox";

        public Bevel Box { get; }

        public ItemList(Func<IReadOnlyList<string>> lines, Action<int> remove)
        {
            this.lines = lines;
            this.remove = remove;
            Box = new Bevel { Child = new ScrollViewer { Content = rows, Height = 66, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(2) } };
            Box.SetResourceReference(Bevel.TopLeftProperty, "lo");
            Box.SetResourceReference(Bevel.BottomRightProperty, "hi");
            Box.SetResourceReference(Bevel.BackgroundProperty, "well");
            Show();
        }

        /// <summary>The add row: the parts given, then + (which adds when <paramref name="add"/> says it did) and −.</summary>
        public StackPanel AddRow(IReadOnlyList<FrameworkElement> parts, string addTip, string removeTip, Func<string?> whyNot, Func<bool> add)
        {
            var plus = IconButton("+", addTip);
            void AddOne()
            {
                if (whyNot() is not null || !add()) return;
                at = lines().Count - 1;
                Show();
                ((FrameworkElement)rows.Children[at]).BringIntoView();
            }
            plus.Click += (_, _) => AddOne();
            // + is off while the row's amount cannot be added, and says why
            void ShowAddable()
            {
                string? why = whyNot();
                plus.IsEnabled = why is null;
                plus.ToolTip = why ?? Texts.Get(addTip);
            }
            foreach (ComboBox choice in parts.OfType<ComboBox>()) choice.SelectionChanged += (_, _) => ShowAddable();
            foreach (TextBox box in parts.OfType<TextBox>()) box.TextChanged += (_, _) => ShowAddable();
            // Enter in a box of the row adds what it says, not the whole ability
            foreach (TextBox box in parts.OfType<TextBox>())
            {
                box.Name = AddBoxName;
                box.KeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    AddOne();
                };
            }
            IconButtonSetup(removeButton, "−", removeTip);
            if (WhyNotRemove is not null) removeButton.ToolTip = WhyNotRemove;
            removeButton.Click += (_, _) =>
            {
                if (at < 0 || at >= lines().Count) return;
                remove(at);
                at = Math.Min(at, lines().Count - 1);
                Show();
            };
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(removeButton, Dock.Right);
            DockPanel.SetDock(plus, Dock.Right);
            row.Children.Add(removeButton);
            row.Children.Add(plus);
            for (int index = parts.Count - 1; index >= 1; index--)
            {
                DockPanel.SetDock(parts[index], Dock.Right);
                row.Children.Add(parts[index]);
            }
            row.Children.Add(parts[0]);
            Show();
            ShowAddable();
            return new StackPanel { Children = { row } };
        }

        public void Show()
        {
            rows.Children.Clear();
            IReadOnlyList<string> all = lines();
            for (int index = 0; index < all.Count; index++)
            {
                int each = index;
                var text = new TextBlock { Text = all[index], TextTrimming = TextTrimming.CharacterEllipsis };
                if (IsStarred?.Invoke(index) == true) text.Inlines.Add(ModMarks.Star());
                var line = new Border { Child = text, Padding = new Thickness(4, 2, 4, 2), Background = Brushes.Transparent };
                if (index == at) line.SetResourceReference(Border.BackgroundProperty, "sel");
                line.MouseLeftButtonDown += (_, _) =>
                {
                    at = each;
                    Show();
                    Clicked?.Invoke(each);
                };
                rows.Children.Add(line);
            }
            if (all.Count == 0) rows.Children.Add(Muted(Texts.Get("Units.Specialty.Values.None"), new Thickness(4, 2, 4, 2)));
            removeButton.IsEnabled = WhyNotRemove is null && at >= 0 && at < all.Count;
        }

        private static Button IconButton(string text, string tip)
        {
            var button = new Button();
            IconButtonSetup(button, text, tip);
            return button;
        }

        private static void IconButtonSetup(Button button, string text, string tip)
        {
            button.Content = text;
            button.Style = (Style)Application.Current.FindResource("IconButton");
            button.ToolTip = Texts.Get(tip);
            button.Margin = new Thickness(6, 0, 0, 0);
            ToolTipService.SetShowOnDisabled(button, true);
            System.Windows.Automation.AutomationProperties.SetName(button, Texts.Get(tip));
        }
    }

    /// <summary>
    /// A list of effects with its add row: the effect, then what it takes (how and an amount, a damage type, a side, a tag, an icon, yes or no).
    /// The row takes an effect clicked in the list, and a number typed then is that effect's, until another kind is chosen, one is
    /// added or Enter is pressed. For one of WARNO's abilities that is all it does.
    /// </summary>
    internal sealed class EffectList
    {
        private readonly ComboBox kind = new(), how = new() { Width = 104, Margin = new Thickness(6, 0, 0, 0) }, option = new() { Width = 104, Margin = new Thickness(6, 0, 0, 0) };
        private readonly TextBox amount = new() { Width = 46, Text = "0", Margin = new Thickness(6, 0, 0, 0) };
        private readonly ItemList list;
        private readonly Action changed;

        /// <summary>The effects as WARNO has them, for one of its abilities; null for the mod's own.</summary>
        private readonly IReadOnlyList<GameEffect>? game;

        /// <summary>The effect whose number the add row changes; -1 while the row is for a new one.</summary>
        private int editing = -1;

        /// <summary>Whether the number typed last was wrong, and so holds Done back: told from the row no more once another kind is chosen in it.</summary>
        private bool isWrong;

        /// <summary>While the add row takes an effect clicked: what that sets is no choice of the user's.</summary>
        private bool isTaking;

        public List<AbilityEffect> Effects { get; }

        /// <summary>What is wrong with the number being typed into an effect; null when nothing is.</summary>
        public string? Problem => editing < 0 ? null : WhyNotNumber();

        public Bevel Box => list.Box;

        public StackPanel Adder { get; }

        public EffectList(IEnumerable<AbilityEffect> start, Action changed, IReadOnlyList<GameEffect>? game = null)
        {
            this.changed = changed;
            this.game = game;
            Effects = [.. start];
            list = new ItemList(() => Effects.Select(Line).ToList(), at =>
            {
                editing = -1;
                Effects.RemoveAt(at);
                changed();
            })
            {
                Clicked = Take, WhyNotRemove = game is null ? null : OnlyNumbers,
                IsStarred = game is null ? null : at => ModMarks.AreShown && Effects[at].Amount != game[at].Effect.Amount,
            };
            foreach (AbilityEffects.Kind each in AbilityEffects.Values.Concat(AbilityEffects.Others))
                kind.Items.Add(new ComboBoxItem { Content = KindText(each.Name), Tag = each.Name });
            kind.SelectedIndex = 0;
            kind.SelectionChanged += (_, _) =>
            {
                LetGo();
                Shown();
            };
            Fill(how, [(AbilityEffect.AddPercent, "Units.Ability.How.AddPercent"), (AbilityEffect.Add, "Units.Specialty.How.Add"), (AbilityEffect.Multiply, "Units.Specialty.How.Multiply"),
                (AbilityEffect.Set, "Units.Specialty.How.Set")], AbilityEffect.AddPercent);
            how.SelectionChanged += (_, _) =>
            {
                LetGo();
                amount.Text = Chosen(how) == AbilityEffect.Multiply ? "1" : "0";
            };
            option.SelectionChanged += (_, _) => LetGo();
            amount.TextChanged += (_, _) => Typed();
            Adder = list.AddRow([kind, how, option, amount], "Units.Ability.Effect.Add.Tip", "Units.Ability.Effect.Remove.Tip", () => game is null ? WhyNot() : OnlyNumbers, () =>
            {
                if (Made() is not AbilityEffect made) return false;
                editing = -1;
                Effects.Add(made);
                changed();
                return true;
            });
            // Enter ends the change of a number; the next one typed is a new effect's
            amount.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || editing < 0) return;
                e.Handled = true;
                if (game is null && Problem is null) editing = -1;
            };
            Shown();
            if (game is null) return;
            foreach (ComboBox choice in new[] { kind, how, option }) (choice.IsEnabled, choice.ToolTip) = (false, OnlyNumbers);
            foreach (Control part in new Control[] { kind, how, option, amount }) ToolTipService.SetShowOnDisabled(part, true);
            amount.IsEnabled = false;
        }

        private static ComboBoxItem? ItemOf(ComboBox box, string value) => box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag as string == value);

        /// <summary>A click on an effect in the list: the add row takes it, its number ready to be typed over.</summary>
        private void Take(int at)
        {
            AbilityEffect effect = Effects[at];
            StopEditing();
            if (game is not null) amount.IsEnabled = false;
            if (ItemOf(kind, effect.Kind) is not ComboBoxItem its) return;
            isTaking = true;
            kind.SelectedItem = its;
            if (effect.How is string way && how.Visibility == Visibility.Visible) how.SelectedItem = ItemOf(how, way);
            if (effect.Option is string chosen)
            {
                // several tags at once are none of the list's
                if (ItemOf(option, chosen) is null) option.Items.Add(new ComboBoxItem { Content = OptionText(chosen), Tag = chosen });
                option.SelectedItem = ItemOf(option, chosen);
            }
            if (effect.Amount is double number) amount.Text = number.ToString("0.####", Texts.Catalog.Culture);
            // damage taken multiplied, as WARNO's Reservist has it, is no percentage
            amount.ToolTip = effect is { Kind: "DamageTaken", How: not AbilityEffect.AddPercent } ? null : AmountTip();
            isTaking = false;
            if (effect.Amount is null || game is not null && game[at].Field is null) return;
            editing = at;
            amount.IsEnabled = true;
            // after the click, which gives the list the keyboard
            amount.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                amount.Focus();
                amount.SelectAll();
            });
        }

        /// <summary>Another kind, way or option chosen: the row is for a new effect again.</summary>
        private void LetGo()
        {
            if (!isTaking) StopEditing();
        }

        /// <summary>The row lets go of the effect whose number it has; one typed wrong, which the effect did not take, no longer holds Done back.</summary>
        private void StopEditing()
        {
            bool wasWrong = isWrong;
            (editing, isWrong) = (-1, false);
            if (wasWrong) changed();
        }

        /// <summary>A number typed: the effect's the row took, as long as it is one.</summary>
        private void Typed()
        {
            if (isTaking || editing < 0) return;
            isWrong = WhyNotNumber() is not null;
            if (!isWrong && Number(amount.Text) is double typed)
            {
                Effects[editing] = Effects[editing] with { Amount = Kind.Takes == AbilityEffects.Takes.Armor || AbilityEffects.IsWhole(Kind) ? Math.Round(typed) : typed };
                list.Show();
            }
            changed();
        }

        private AbilityEffects.Kind Kind => AbilityEffects.Of(Chosen(kind))!;

        /// <summary>The add row's parts for the effect chosen.</summary>
        private void Shown()
        {
            AbilityEffects.Takes takes = Kind.Takes;
            // a long name does not fit the box
            kind.ToolTip = KindText(Kind.Name);
            how.Visibility = takes == AbilityEffects.Takes.Value ? Visibility.Visible : Visibility.Collapsed;
            amount.Visibility = takes is AbilityEffects.Takes.Value or AbilityEffects.Takes.DamagePerSecond or AbilityEffects.Takes.Armor ? Visibility.Visible : Visibility.Collapsed;
            option.Visibility = takes is AbilityEffects.Takes.Value or AbilityEffects.Takes.Nothing ? Visibility.Collapsed : Visibility.Visible;
            option.Items.Clear();
            IEnumerable<string> options = takes switch
            {
                AbilityEffects.Takes.DamagePerSecond => AbilityEffects.DamageTypes,
                AbilityEffects.Takes.Armor => AbilityEffects.ArmorSides,
                AbilityEffects.Takes.Tag => RaisedTags.Concat(Tags),
                AbilityEffects.Takes.Icon => AbilityEffects.Icons,
                AbilityEffects.Takes.YesNo => ["Yes", "No"],
                _ => [],
            };
            foreach (string each in options) option.Items.Add(new ComboBoxItem { Content = OptionText(each), Tag = each });
            option.SelectedIndex = option.Items.Count > 0 ? 0 : -1;
            option.Width = takes is AbilityEffects.Takes.Tag or AbilityEffects.Takes.Icon or AbilityEffects.Takes.YesNo ? 156 : 104;
            amount.Text = takes switch { AbilityEffects.Takes.Armor => "1", AbilityEffects.Takes.DamagePerSecond => "2", _ => Chosen(how) == AbilityEffect.Multiply ? "1" : "0" };
            amount.ToolTip = AmountTip();
        }

        /// <summary>What the amount is, for the kinds that need it said.</summary>
        private string? AmountTip() => Kind.Takes switch
        {
            AbilityEffects.Takes.DamagePerSecond when Kind.Name == "Heal" => Texts.Get("Units.Ability.Amount.Heal.Tip"),
            AbilityEffects.Takes.DamagePerSecond => Texts.Get("Units.Ability.Amount.DamageTaken.Tip"),
            AbilityEffects.Takes.Armor => Texts.Get("Units.Ability.Amount.Armor.Tip"),
            _ => null,
        };

        /// <summary>What is wrong with the amount for the effect chosen; null when nothing is.</summary>
        private string? WhyNotNumber()
        {
            if (kind.SelectedItem is null || Kind.Takes is not (AbilityEffects.Takes.Value or AbilityEffects.Takes.DamagePerSecond or AbilityEffects.Takes.Armor)) return null;
            if (Number(amount.Text) is not double typed) return Texts.Get("Units.Ability.Amount.Number");
            if (Kind.Takes == AbilityEffects.Takes.Armor && Math.Round(typed) is < AbilityEffects.LowestArmor or > AbilityEffects.HighestArmor)
                return Texts.Get("Units.Ability.Amount.Armor.Range", ("lowest", AbilityEffects.LowestArmor), ("highest", AbilityEffects.HighestArmor));
            return Kind.Name == "Heal" && typed <= 0 ? Texts.Get("Units.Ability.Amount.Heal.Least") : null;
        }

        /// <summary>Why the effect chosen cannot be added with its amount; null when it can.</summary>
        private string? WhyNot()
        {
            if (kind.SelectedItem is null || Kind.Takes is not (AbilityEffects.Takes.Value or AbilityEffects.Takes.DamagePerSecond or AbilityEffects.Takes.Armor)) return null;
            if (WhyNotNumber() is string why) return why;
            // +0, +0% and ×1 do nothing (a whole-number value as it is kept: +0.4 is +0)
            return Kind.Takes != AbilityEffects.Takes.Armor && Made() is { } made
                && (made.How == AbilityEffect.Multiply ? made.Amount == 1 : made.How != AbilityEffect.Set && made.Amount == 0) ? Texts.Get("Units.Ability.Amount.NoChange") : null;
        }

        private AbilityEffect? Made()
        {
            AbilityEffects.Kind chosen = Kind;
            string? picked = (option.SelectedItem as ComboBoxItem)?.Tag as string;
            switch (chosen.Takes)
            {
                case AbilityEffects.Takes.Value:
                    // a whole-number value is listed as it is written
                    return Number(amount.Text) is double value ? new AbilityEffect(chosen.Name, Chosen(how), AbilityEffects.IsWhole(chosen) ? Math.Round(value) : value) : null;
                case AbilityEffects.Takes.DamagePerSecond:
                    return Number(amount.Text) is double damage ? new AbilityEffect(chosen.Name, AbilityEffect.AddPercent, damage, picked) : null;
                case AbilityEffects.Takes.Armor:
                    return Number(amount.Text) is double level && level >= 0 ? new AbilityEffect(chosen.Name, null, Math.Round(level), picked) : null;
                case AbilityEffects.Takes.Nothing:
                    return new AbilityEffect(chosen.Name);
                default:
                    return string.IsNullOrWhiteSpace(picked) ? null : new AbilityEffect(chosen.Name, null, null, picked);
            }
        }

        /// <summary>An effect as its list shows it: "Accuracy (moving)  −20%", "Add a tag  Panique".</summary>
        internal static string Line(AbilityEffect effect) => KindText(effect.Kind) + "   " + AmountText(effect);

        /// <summary>How much of it, or which: "−20%", "Suppression ×1.5", "Suppression 0.5/s", "Panique"; "" for one that takes nothing.</summary>
        /// <param name="effect">The effect.</param>
        /// <param name="withOption">Whether the damage type, side, tag or icon is said too.</param>
        internal static string AmountText(AbilityEffect effect, bool withOption = true)
        {
            string option = withOption && effect.Option is string its ? OptionText(its) : "", number = "";
            if (effect.Amount is double amount)
            {
                // every digit that is written
                string Digits(double value) => value.ToString("0.####", Texts.Catalog.Culture);
                string signed = (amount < 0 ? "−" : "+") + Digits(Math.Abs(amount));
                number = effect switch
                {
                    { Kind: "Heal" } => Digits(amount) + "/s",
                    { Kind: "ReplaceArmor" } => Digits(amount),
                    { How: AbilityEffect.AddPercent } => signed + "%",
                    { How: AbilityEffect.Multiply } => "×" + Digits(amount),
                    { How: AbilityEffect.Set } => "= " + Digits(amount),
                    _ => signed,
                };
            }
            return option != "" && number != "" ? option + " " + number : option + number;
        }

        private static string OptionText(string option) => option switch
        {
            "Suppress" => Texts.Get("Units.Ability.Damage.Suppress"),
            "Physical" => Texts.Get("Units.Ability.Damage.Physical"),
            "Stun" => Texts.Get("Units.Ability.Damage.Stun"),
            "Default" => Texts.Get("Units.Ability.Side.All"),
            "Front" => Texts.Get("Units.Ability.Side.Front"),
            "Sides" => Texts.Get("Units.Ability.Side.Sides"),
            "Rear" => Texts.Get("Units.Ability.Side.Rear"),
            "Top" => Texts.Get("Units.Ability.Side.Top"),
            "Yes" => Texts.Get("Units.Ability.Yes"),
            "No" => Texts.Get("Units.Ability.No"),
            _ => option,
        };

        /// <summary>An effect kind's name in the app's language.</summary>
        internal static string KindText(string kind) => kind switch
        {
            "AccuracyMoving" => Texts.Get("Units.Ability.Effect.AccuracyMoving"),
            "AccuracyStopped" => Texts.Get("Units.Ability.Effect.AccuracyStopped"),
            "AccuracyAgainst" => Texts.Get("Units.Ability.Effect.AccuracyAgainst"),
            "AimTime" => Texts.Get("Units.Ability.Effect.AimTime"),
            "Concealment" => Texts.Get("Units.Ability.Effect.Concealment"),
            "Damage" => Texts.Get("Units.Ability.Effect.Damage"),
            "Dispersion" => Texts.Get("Units.Ability.Effect.Dispersion"),
            "DispersionMaxRange" => Texts.Get("Units.Ability.Effect.DispersionMaxRange"),
            "Ecm" => Texts.Get("Units.Stat.Ecm"),
            "Fatigue" => Texts.Get("Units.Ability.Effect.Fatigue"),
            "Optics" => Texts.Get("Units.Stat.Optics"),
            "RangeGround" => Texts.Get("Units.Ability.Effect.RangeGround"),
            "RangeHelicopters" => Texts.Get("Units.Ability.Effect.RangeHelicopters"),
            "RangePlanes" => Texts.Get("Units.Ability.Effect.RangePlanes"),
            "RangeMissiles" => Texts.Get("Units.Ability.Effect.RangeMissiles"),
            "RangeSmoke" => Texts.Get("Units.Ability.Effect.RangeSmoke"),
            "Speed" => Texts.Get("Units.Stat.Speed"),
            "Threat" => Texts.Get("Units.Ability.Effect.Threat"),
            "SalvoTime" => Texts.Get("Units.Ability.Effect.SalvoTime"),
            "ShotTime" => Texts.Get("Units.Ability.Effect.ShotTime"),
            "Seats" => Texts.Get("Units.Ability.Effect.Seats"),
            "TurnSpeed" => Texts.Get("Units.Ability.Effect.TurnSpeed"),
            "TurretSpeed" => Texts.Get("Units.Ability.Effect.TurretSpeed"),
            "Veterancy" => Texts.Get("Units.Ability.Effect.Veterancy"),
            "Vision" => Texts.Get("Units.Pane.Vision"),
            "Influence" => Texts.Get("Units.Ability.Effect.Influence"),
            "InfluenceMin" => Texts.Get("Units.Ability.Effect.InfluenceMin"),
            "SupplyPenalty" => Texts.Get("Units.Ability.Effect.SupplyPenalty"),
            "DamageTaken" => Texts.Get("Units.Ability.Effect.DamageTaken"),
            "Heal" => Texts.Get("Units.Ability.Effect.Heal"),
            "ReplaceArmor" => Texts.Get("Units.Ability.Effect.ReplaceArmor"),
            "AddTag" => Texts.Get("Units.Ability.Effect.AddTag"),
            "Icon" => Texts.Get("Units.Ability.Effect.Icon"),
            "ChangeOwner" => Texts.Get("Units.Ability.Effect.ChangeOwner"),
            "LeaveGroups" => Texts.Get("Units.Ability.Effect.LeaveGroups"),
            "Selectable" => Texts.Get("Units.Ability.Effect.Selectable"),
            "Reveal" => Texts.Get("Units.Ability.Effect.Reveal"),
            "StopWithInertia" => Texts.Get("Units.Ability.Effect.StopWithInertia"),
            "Rout" => Texts.Get("Units.Ability.Effect.Rout"),
            "Remove" => Texts.Get("Units.Ability.Effect.Remove"),
            "Kill" => Texts.Get("Units.Ability.Effect.Kill"),
            "Evacuate" => Texts.Get("Units.Ability.Effect.Evacuate"),
            _ => kind,
        };
    }
}
