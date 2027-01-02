using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The pop-up for units' specialties, opened from the Unit pane's Specialties… button and a unit card's menu: every
/// specialty the game and the mods that are on describe, each with its picture, name, file name and where it is from,
/// in folding groups (traits, roles, grades), with a search box, a source filter, an order and Ticked Only. A click
/// on a row ticks or unticks it. For several units (the units shown), a specialty only some of them have shows a
/// part tick and how many have it: a click gives it to all, a second takes it from all, and the specialties not
/// clicked stay as each unit has them. For a WARNO mod, + opens New Specialty beside it, as the rule popup's conditions
/// open, and a specialty of the mod's or the game's has Edit Specialty… and Delete Specialty… on its menu; nothing
/// reaches the mod until Done. Done or Enter keeps the changes; Cancel, Esc or a click
/// outside leaves them, new specialties too. In WARNO, what stands behind a trait of the game goes with its tick
/// (<see cref="GameTraits"/>); a row says Icon Only or Effect Only where the two part, which its menu chooses.
/// </summary>
public sealed class SpecialtiesPopup
{
    /// <summary>What lets the pop-up make specialties: the open mod's name and own specialties, the game's icons, and where a chosen picture is kept.</summary>
    /// <param name="KeepPicture">Keeps a chosen picture as an icon the size of the game's; its path, or null when it cannot be read or written.</param>
    /// <param name="Game">The game's own specialties, as the game has them: these can be changed and deleted too.</param>
    /// <param name="StillHave">How many units keep a specialty once it is deleted: those whose specialties the mod does not set.</param>
    /// <param name="Units">Every unit, as the mod makes it, for where the buttons of abilities on order go.</param>
    /// <param name="GivenBack">The units a deleted game specialty is given back to when it is restored, by descriptor: those Delete took it off.</param>
    /// <param name="KeptSpecialties">The mod's specialties whose rules were made editable: not changed here, but their names are taken and they give their abilities.</param>
    /// <param name="KeptAbilities">Its abilities whose rules were made editable: given and taken as the others, not changed here.</param>
    public sealed record Making(string ModName, IReadOnlyList<ModSpecialty> Own, IReadOnlyList<SpecialtyPopup.GameIcon> GameIcons, Func<string, string?> KeepPicture,
        IReadOnlyList<ModAbility>? Abilities = null, IReadOnlyList<UnitSpecialty>? Game = null, Func<string, int>? StillHave = null, Func<string, IReadOnlySet<string>>? GivenBack = null,
        IReadOnlyList<Unit>? Units = null, IReadOnlyList<ModSpecialty>? KeptSpecialties = null, IReadOnlyList<ModAbility>? KeptAbilities = null)
    {
        /// <summary>What WARNO gives with its own specialties, as learned from its units; null where that is not known.</summary>
        public GameTraits? Traits { get; init; }

        /// <summary>WARNO's own abilities, by name.</summary>
        public IReadOnlyDictionary<string, GameAbilityParts> GameAbilities { get; init; } = new Dictionary<string, GameAbilityParts>();

        /// <summary>The numbers the mod changes in them.</summary>
        public IReadOnlyList<EffectEdit> EffectEdits { get; init; } = [];

        /// <summary>Them as the rules of the mods that are on make them; null when no rules were run.</summary>
        public AbilitiesByRules? AbilitiesByRules { get; init; }
    }

    /// <summary>What tells the pop-up about the effects of the game's traits.</summary>
    /// <param name="CanHave">Whether a unit can be given a trait's effect.</param>
    /// <param name="Has">Whether it has it.</param>
    /// <param name="Before">The unit without the mod's change; null when there is none.</param>
    public sealed record Workings(Func<Unit, string, bool> CanHave, Func<Unit, string, bool> Has, Func<Unit, Unit?> Before);

    /// <summary>
    /// What Done keeps: the specialties given to all the units, then those taken from all; the mod's own specialties
    /// as they are now (null when unchanged), those renamed (by the name they had) and those deleted.
    /// </summary>
    /// <param name="Abilities">The mod's own abilities as they are now; null when unchanged.</param>
    /// <param name="TakenOffAll">Those of the deleted taken off every unit that has them, not only the units of this mod's changes.</param>
    /// <param name="EffectAfter">Whether a unit is to have the effect of one of the game's traits; null where they have none.</param>
    public sealed record Changes(IReadOnlyList<string> Given, IReadOnlyList<string> Taken, IReadOnlyList<ModSpecialty>? Own,
        IReadOnlyDictionary<string, string> Renamed, IReadOnlySet<string> Deleted, IReadOnlyList<ModAbility>? Abilities = null, IReadOnlySet<string>? TakenOffAll = null,
        Func<Unit, string, bool>? EffectAfter = null)
    {
        /// <summary>The game's traits whose effect changes on some of the units.</summary>
        public IReadOnlyList<string> Effects { get; init; } = [];

        /// <summary>The numbers changed in WARNO's own abilities as they are now; null when unchanged.</summary>
        public IReadOnlyList<EffectEdit>? EffectEdits { get; init; }
    }

    /// <summary>The pop-up's width, and the most its list grows to before it scrolls, as the Transports pop-up's.</summary>
    private const double Width = 419, ListHeight = 495;

    /// <summary>Whether the units have a specialty: all of them, none, or some (as they had it when the pop-up opened).</summary>
    private enum Held { All, None, Some }

    private readonly FloatingPanel floating;
    private readonly IReadOnlyList<Unit> units;
    private readonly Func<string, string> sourceOf;
    private readonly Action<Changes> keep;
    private readonly Making? making;
    private readonly Workings? workings;
    private readonly IReadOnlyList<UnitSpecialty> described;
    private readonly Bevel box;

    /// <summary>The mod's own specialties as changed here; null when the pop-up cannot make them.</summary>
    private readonly List<ModSpecialty>? own;

    /// <summary>The mod's own abilities as changed here; null when the pop-up cannot make them.</summary>
    private readonly List<ModAbility>? abilities;

    private bool abilitiesChanged;

    /// <summary>WARNO's own abilities, with the numbers changed in them here; null when the pop-up cannot change them.</summary>
    private readonly GameAbilityEdits? gameAbilities;

    /// <summary>Whether a number of one of WARNO's abilities was changed here, or given back.</summary>
    private bool NumbersChanged => gameAbilities?.AreThe(making!.EffectEdits) == false;

    /// <summary>The name each of the mod's own specialties had when the pop-up opened, by its name now.</summary>
    private readonly Dictionary<string, string> firstName = new(StringComparer.Ordinal);

    /// <summary>The mod's own specialties deleted here, by the name they had when the pop-up opened.</summary>
    private readonly HashSet<string> deleted = new(StringComparer.Ordinal);

    /// <summary>Those of the deleted that "Take it off those units too" was ticked for.</summary>
    private readonly HashSet<string> takenOffAll = new(StringComparer.Ordinal);

    /// <summary>The specialty just made, drawn in the selection colour until a specialty is ticked; null for none.</summary>
    private string? justMade;

    private bool ownChanged;

    /// <summary>Every specialty offered: those described, then any the units have that are not.</summary>
    private List<UnitSpecialty> offered = [];

    /// <summary>How many of the units have each specialty, as they had it when the pop-up opened.</summary>
    private readonly Dictionary<string, int> haveIt = new(StringComparer.Ordinal);

    /// <summary>Each specialty's state now; changed by clicks, kept only by Done or Enter.</summary>
    private readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);

    /// <summary>The traits whose effect was chosen apart from the tick, each with whether the units are to have it; without one, a change of the tick brings or takes it.</summary>
    private readonly Dictionary<string, bool> effectChosen = new(StringComparer.Ordinal);

    private readonly TextBox search = new() { Margin = new Thickness(0, 0, 0, 5) };
    private readonly ComboBox sourceChoice = new();
    private readonly ComboBox orderChoice = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly CheckBox tickedOnly = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel list = new();

    /// <summary>The groups folded, the order and Ticked Only as the pop-up was last left, while the app runs.</summary>
    private static readonly HashSet<SpecialtyGroup> folded = [];
    private static bool byName;
    private static bool onlyTicked;

    /// <summary>Opens the pop-up in the middle of the window, over the app dimmed.</summary>
    /// <param name="at">The element clicked, whose window it opens in.</param>
    /// <param name="units">The units whose specialties are ticked: one, or the units shown.</param>
    /// <param name="subtitle">The second line: the unit's name, or how many units, and the mod being edited.</param>
    /// <param name="described">The specialties the game and the mods that are on describe, in the game's order.</param>
    /// <param name="sourceOf">Where a specialty is from: "Game", or the mod's name.</param>
    /// <param name="making">What lets it make specialties for the open mod; null where it cannot.</param>
    /// <param name="workings">What tells it about the traits' effects; null where a tick is the icon alone.</param>
    /// <param name="keep">Done: what changed.</param>
    public static void Open(FrameworkElement at, IReadOnlyList<Unit> units, string subtitle, IReadOnlyList<UnitSpecialty> described,
        Func<string, string> sourceOf, Making? making, Workings? workings, Action<Changes> keep) =>
        _ = new SpecialtiesPopup(at, units, subtitle, described, sourceOf, making, workings, keep);

    private SpecialtiesPopup(FrameworkElement at, IReadOnlyList<Unit> units, string subtitle, IReadOnlyList<UnitSpecialty> described,
        Func<string, string> sourceOf, Making? making, Workings? workings, Action<Changes> keep)
    {
        this.units = units;
        this.sourceOf = sourceOf;
        this.keep = keep;
        this.making = making;
        this.workings = workings;
        this.described = described;
        floating = MainView.Of(at).Floating;
        own = making is null ? null : [.. making.Own.Select(specialty => specialty.Copy())];
        abilities = making is null ? null : [.. (making.Abilities ?? []).Select(ability => ability.Copy())];
        gameAbilities = making is null ? null : new GameAbilityEdits(making.GameAbilities, making.EffectEdits) { ByRules = making.AbilitiesByRules };
        foreach (ModSpecialty specialty in own ?? []) firstName[specialty.Name] = specialty.Name;
        foreach (Unit unit in units)
            foreach (string name in unit.Specialties.Distinct())
                haveIt[name] = haveIt.GetValueOrDefault(name) + 1;
        Offer();

        var parts = new StackPanel();
        parts.Children.Add(Title(subtitle));
        search.Tag = Texts.Get("Units.Specialties.Search.Hint");
        search.ToolTip = Texts.Get("Units.Specialties.Search.Tip");
        search.TextChanged += (_, _) => ShowList();
        parts.Children.Add(search);
        parts.Children.Add(Filters());
        parts.Children.Add(Tools());
        var scroller = new ScrollViewer { Content = list, Height = ListHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ListZoom.Attach(scroller, "specialtiesZoom", scale => list.LayoutTransform = ListZoom.Scale(scale));
        var well = new Bevel { Child = scroller };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        parts.Children.Add(well);
        parts.Children.Add(Foot());

        box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += KeyPressed;
        ShowList();
        floating.ShowOverApp(box, () => _ = Cancel());
        // the keyboard goes to the search box, so typing finds a specialty at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => search.Focus());
    }

    /// <summary>
    /// The specialties offered again: those described (the mod's own as they are now, at the end), then any the units
    /// have that none describes, so it can be taken away. Each new one starts as the units have it.
    /// </summary>
    private void Offer()
    {
        HashSet<string> ownFirst = [.. making?.Own.Select(specialty => specialty.Name) ?? []];
        Dictionary<string, ModSpecialty> mine = new(StringComparer.Ordinal);
        foreach (ModSpecialty specialty in own ?? []) mine[specialty.Name] = specialty;
        offered = [];
        // a game specialty the mod changes stays in its place in the list
        foreach (UnitSpecialty specialty in described)
        {
            if (mine.TryGetValue(specialty.Name, out ModSpecialty? changed))
            {
                if (changed.EditsGame && !changed.Removed) offered.Add(OwnRow(changed));
            }
            else if (!ownFirst.Contains(specialty.Name)) offered.Add(specialty);
        }
        HashSet<string> named = [.. offered.Select(specialty => specialty.Name)];
        // a game one the mod deletes has its place too, for Restore, and one restored: after the game's one before it
        List<string> gameOrder = [.. (making?.Game ?? []).Select(specialty => specialty.Name)];
        IEnumerable<string> gone = (making?.Own ?? []).Concat(own ?? []).Where(specialty => specialty.EditsGame).Select(specialty => specialty.Name).Distinct();
        foreach (string name in gone.Where(name => !named.Contains(name)).OrderBy(gameOrder.IndexOf).ToList())
        {
            if ((mine.TryGetValue(name, out ModSpecialty? kept) ? OwnRow(kept) : GameOne(name)) is not UnitSpecialty row) continue;
            HashSet<string> before = [.. gameOrder.Take(Math.Max(0, gameOrder.IndexOf(name)))];
            offered.Insert(offered.FindLastIndex(specialty => before.Contains(specialty.Name)) + 1, row);
            named.Add(name);
            if (kept?.Removed == true) held[name] = Held.None;
        }
        offered.AddRange((own ?? []).Where(specialty => !specialty.Removed && !named.Contains(specialty.Name)).Select(OwnRow));
        named.UnionWith(offered.Select(specialty => specialty.Name));
        // a specialty a unit has that no file describes is still offered, so it can be taken away
        offered.AddRange(haveIt.Keys.Where(name => !named.Contains(name)).Select(name => new UnitSpecialty(name, UnitSpecialtyReader.Readable(name), "", null)));
        foreach (UnitSpecialty specialty in offered) held.TryAdd(specialty.Name, Before(specialty.Name));
    }

    /// <summary>A specialty of the mod's own as the list shows it, its icon a game one's or its own picture's file.</summary>
    private UnitSpecialty OwnRow(ModSpecialty specialty)
    {
        string? picture = specialty.PictureFile is string file ? ModFolders.FindPicture(file) ?? file
            : making?.GameIcons.FirstOrDefault(icon => icon.Texture == specialty.GameTexture)?.PictureSource;
        return new UnitSpecialty(specialty.Name, specialty.Title, specialty.Description, picture) { Texture = specialty.GameTexture };
    }

    /// <summary>Where a specialty is from: the open mod for its own, else as the page says.</summary>
    private string SourceOf(string name) => IsOwn(name) ? making!.ModName
        // a game one restored here is the game's again, though the mod itself still has its change
        : making?.Own.Any(specialty => specialty.Name == name && specialty.EditsGame) == true ? Texts.Get("Units.Specialties.Game") : sourceOf(name);

    /// <summary>Whether a specialty is one the open mod adds, so it can be changed or deleted here.</summary>
    private bool IsOwn(string name) => own?.Any(specialty => specialty.Name == name) == true;

    /// <summary>Whether a specialty is a game one the open mod deletes, listed only to be restored.</summary>
    private bool IsDeleted(string name) => own?.Any(specialty => specialty.Name == name && specialty.Removed) == true;

    /// <summary>The game's own specialty of a name, which the open mod can change or delete; null for any other.</summary>
    private UnitSpecialty? GameOne(string name) => own is null ? null : making?.Game?.FirstOrDefault(specialty => specialty.Name == name);

    /// <summary>The abilities WARNO gives with one of its specialties.</summary>
    private IEnumerable<string> GameAbilitiesOf(string name) => GameOne(name) is null ? [] : (making!.Traits?.AbilitiesOf(name) ?? []).Select(given => given.Ability);

    /// <summary>Whether the mod changes a number of one of them.</summary>
    private bool HasChangedNumbers(string name) => gameAbilities is not null && GameAbilitiesOf(name).Any(gameAbilities.IsChanged);

    /// <summary>The mod's entry for a specialty, a game one's made when the mod has none yet: its name, texts and icon as the game has them.</summary>
    private ModSpecialty EntryFor(string name)
    {
        if (own!.FirstOrDefault(each => each.Name == name) is ModSpecialty mine)
        {
            if (mine.EditsGame && GameOne(name) is UnitSpecialty now) (mine.HasNoTitleLine, mine.HasNoDescriptionLine, mine.HasNoMoreLine) = (now.HasNoTitleLine, now.HasNoDescriptionLine, now.HasNoMoreLine);
            return mine;
        }
        UnitSpecialty game = GameOne(name)!;
        return new ModSpecialty
        {
            Name = game.Name, Title = game.Title, Description = game.Description, GameTexture = game.Texture,
            EditsGame = true, KeepsTexts = true, ListInTooltip = false,
            HasNoTitleLine = game.HasNoTitleLine, HasNoDescriptionLine = game.HasNoDescriptionLine, HasNoMoreLine = game.HasNoMoreLine,
        };
    }

    /// <summary>Whether the units had a specialty when the pop-up opened.</summary>
    private Held Before(string name) => haveIt.GetValueOrDefault(name) switch
    {
        0 => Held.None,
        int count when count >= units.Count => Held.All,
        _ => Held.Some,
    };

    /// <summary>"Specialties" in bold, and the unit (or units) and the mod dim under it.</summary>
    private static StackPanel Title(string subtitle)
    {
        var title = new TextBlock { Text = Texts.Get("Units.Pane.Specialties"), FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = subtitle, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { title, sub } };
    }

    /// <summary>The source filter (all, the game, then each mod with specialties of its own) and the order, side by side.</summary>
    private Grid Filters()
    {
        sourceChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.AllSources"), Tag = "" });
        AddSources();
        sourceChoice.SelectedIndex = 0;
        sourceChoice.ToolTip = Texts.Get("Units.Specialties.Sources.Tip");
        orderChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.Order.Game") });
        orderChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.Order.Name") });
        orderChoice.SelectedIndex = byName ? 1 : 0;
        orderChoice.ToolTip = Texts.Get("Units.Specialties.Order.Tip");
        sourceChoice.SelectionChanged += (_, _) => ShowList();
        orderChoice.SelectionChanged += (_, _) =>
        {
            byName = orderChoice.SelectedIndex == 1;
            ShowList();
        };
        var filters = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(orderChoice, 1);
        filters.Children.Add(sourceChoice);
        filters.Children.Add(orderChoice);
        return filters;
    }

    /// <summary>The sources of the specialties offered that the source filter does not list yet.</summary>
    private void AddSources()
    {
        HashSet<string> listed = [.. sourceChoice.Items.OfType<ComboBoxItem>().Select(item => item.Tag as string ?? "")];
        foreach (string source in offered.Select(specialty => SourceOf(specialty.Name)).Distinct().Where(listed.Add))
            sourceChoice.Items.Add(new ComboBoxItem { Content = source, Tag = source });
    }

    /// <summary>How many are ticked, then Ticked Only, which hides the rest, then + (New Specialty) for a WARNO mod.</summary>
    private DockPanel Tools()
    {
        summary.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        tickedOnly.Style = (Style)Application.Current.FindResource("Toggle");
        tickedOnly.Content = Texts.Get("Units.Specialties.TickedOnly");
        tickedOnly.ToolTip = Texts.Get("Units.Specialties.TickedOnly.Tip");
        tickedOnly.IsChecked = onlyTicked;
        tickedOnly.Click += (_, _) =>
        {
            onlyTicked = tickedOnly.IsChecked == true;
            ShowList();
        };
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        if (making is not null)
        {
            var add = new Button { Content = "+", Style = (Style)Application.Current.FindResource("IconButton"), ToolTip = Texts.Get("Units.Specialty.New.Tip"), Margin = new Thickness(8, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(add, (string)add.ToolTip);
            add.Click += (_, _) => _ = OpenSpecialty(null);
            DockPanel.SetDock(add, Dock.Right);
            tools.Children.Add(add);
        }
        DockPanel.SetDock(tickedOnly, Dock.Right);
        tools.Children.Add(tickedOnly);
        tools.Children.Add(summary);
        return tools;
    }

    /// <summary>For several units, what a part tick means; then Done and Cancel.</summary>
    private DockPanel Foot()
    {
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done"), Margin = new Thickness(8, 0, 0, 0) };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, its changes left
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => _ = Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(done, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false, Children = { cancel, done } };
        if (units.Count > 1)
        {
            var some = new CheckBox { IsThreeState = true, IsChecked = null, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) };
            some.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
            var words = new TextBlock { Text = Texts.Get("Units.Specialties.SomeHave"), VerticalAlignment = VerticalAlignment.Center };
            words.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            foot.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, ToolTip = Texts.Get("Units.Specialties.SomeHave.Tip"), Background = Brushes.Transparent, Children = { words, some } });
        }
        return foot;
    }

    /// <summary>The specialties the search, the source filter and Ticked Only let through, in the order chosen.</summary>
    private List<UnitSpecialty> Shown()
    {
        string wanted = search.Text.Trim();
        string source = (sourceChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        IEnumerable<UnitSpecialty> shown = offered.Where(specialty =>
            (wanted == "" || specialty.Title.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) || specialty.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            && (source == "" || SourceOf(specialty.Name) == source)
            && (!onlyTicked || held[specialty.Name] != Held.None));
        if (byName) shown = shown.OrderBy(specialty => specialty.Title, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
        return [.. shown];
    }

    /// <summary>The list again: each group's heading, then its specialties unless it is folded away.</summary>
    private void ShowList()
    {
        list.Children.Clear();
        List<UnitSpecialty> shown = Shown();
        foreach (IGrouping<SpecialtyGroup, UnitSpecialty> group in shown.GroupBy(specialty => specialty.Group).OrderBy(group => group.Key))
        {
            list.Children.Add(GroupHeading(group.Key));
            if (folded.Contains(group.Key)) continue;
            foreach (UnitSpecialty specialty in group) list.Children.Add(Row(specialty));
        }
        if (shown.Count == 0)
        {
            var note = new TextBlock { Text = Texts.Get("Units.Specialties.NoneFound"), Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
            note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            list.Children.Add(note);
        }
        summary.Text = Ticked(offered);
    }

    /// <summary>"4 of 80 ticked": those all the units have, of some specialties.</summary>
    private string Ticked(IEnumerable<UnitSpecialty> specialties)
    {
        List<UnitSpecialty> all = [.. specialties.Where(specialty => !IsDeleted(specialty.Name))];
        return Texts.Get("Units.Specialties.Ticked", ("ticked", Texts.Number(all.Count(specialty => held[specialty.Name] == Held.All))), ("total", Texts.Number(all.Count)));
    }

    /// <summary>A group's heading: the fold button, its name in bold and how many of it are ticked. A click folds it.</summary>
    private Bevel GroupHeading(SpecialtyGroup group)
    {
        bool isFolded = folded.Contains(group);
        void Fold()
        {
            if (!folded.Remove(group)) folded.Add(group);
            ShowList();
        }
        var fold = new Button
        {
            Content = isFolded ? "▸" : "▾", Style = (Style)Application.Current.FindResource("IconButton"),
            ToolTip = Texts.Get(isFolded ? "Divisions.Heading.Unfold.Tip" : "Divisions.Heading.Fold.Tip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(fold, (string)fold.ToolTip);
        fold.Click += (_, _) => Fold();
        string heading = Texts.Get(group switch
        {
            SpecialtyGroup.Trait => "Units.Specialties.Group.Trait",
            SpecialtyGroup.Role => "Units.Specialties.Group.Role",
            _ => "Units.Specialties.Group.Grade",
        });
        var name = new TextBlock { Text = heading, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var count = new TextBlock { Text = Ticked(offered.Where(specialty => specialty.Group == group)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var words = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { name, count }, ToolTip = fold.ToolTip };
        words.MouseLeftButtonUp += (_, _) => Fold();
        var bar = new Bevel { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { fold, words } }, Padding = new Thickness(2, 2, 6, 2), Edges = new Thickness(0, 1, 0, 1) };
        bar.SetResourceReference(Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return bar;
    }

    /// <summary>
    /// A specialty's row: its tick, picture, name and file name (dim), and where it is from; for several units, how
    /// many have it while only some do. Its tooltip is its name and the game's hint. A click ticks or unticks it. A game
    /// one the mod changes says Changed, one it deletes is struck through and says Deleted, each with ↶ to restore it.
    /// </summary>
    private Bevel Row(UnitSpecialty specialty)
    {
        Held state = held[specialty.Name];
        bool isDeleted = IsDeleted(specialty.Name), isChanged = !isDeleted && (own?.Any(each => each.Name == specialty.Name && each.EditsGame) == true || HasChangedNumbers(specialty.Name));
        var tick = new CheckBox { IsThreeState = true, IsChecked = state switch { Held.All => true, Held.None => false, _ => null }, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        name.Inlines.Add(new Run(specialty.Title) { TextDecorations = isDeleted ? TextDecorations.Strikethrough : null });
        if (isChanged && ModMarks.AreShown) name.Inlines.Add(ModMarks.Star());
        var code = new Run(" " + specialty.Name) { FontSize = 11 };
        code.SetResourceReference(TextElement.FontFamilyProperty, "mono");
        code.SetResourceReference(TextElement.ForegroundProperty, "muted");
        name.Inlines.Add(code);
        if (state == Held.None) name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        // "Game" or "Mod", which game or mods in its tooltip
        string from = SourceOf(specialty.Name);
        bool isGame = from == Texts.Get("Units.Specialties.Game");
        string where = state == Held.Some
            ? Texts.Get("Units.Specialties.HaveIt", ("count", Texts.Number(haveIt.GetValueOrDefault(specialty.Name))), ("total", Texts.Number(units.Count)))
            : isDeleted ? Texts.Get("Units.Specialties.Deleted") : isChanged ? Texts.Get("Units.Specialties.Changed") : isGame ? from : Texts.Get("Units.Specialties.Mod");
        // where the icon and the effect part, that is said in place of where it is from
        Apart apart = isDeleted ? Apart.No : ApartOf(specialty.Name);
        if (apart != Apart.No) where = Texts.Get(apart == Apart.EffectOnly ? "Units.Specialties.EffectOnly" : "Units.Specialties.IconOnly");
        var source = new TextBlock
        {
            Text = where, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), MaxWidth = 165, TextTrimming = TextTrimming.CharacterEllipsis,
            Background = Brushes.Transparent, ToolTip = apart switch
            {
                Apart.IconOnly => Texts.Get("Units.Specialties.IconOnly.Tip"),
                Apart.CannotHave => Texts.Get("Units.Specialties.IconOnly.Cannot.Tip"),
                Apart.EffectOnly => Texts.Get("Units.Specialties.EffectOnly.Tip"),
                _ => isGame ? Texts.Get("Units.Specialties.Game.Tip") : from,
            },
        };
        source.SetResourceReference(TextBlock.ForegroundProperty, apart != Apart.No ? "accent" : "muted");

        var cells = new Grid();
        foreach (GridLength width in new[] { new GridLength(18), new GridLength(36), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Place(cells, tick, 0, 0);
        if (specialty.PictureSource is string picture) Place(cells, new SpecialtyIcon(picture, 36), 1, 2);
        Place(cells, name, 2, 6);
        Place(cells, source, 3, 6);
        if (isDeleted)
            foreach (UIElement cell in cells.Children) cell.Opacity = 0.5;
        string? restoreTip = !isDeleted && !isChanged ? null
            : Texts.Get(isChanged ? "Units.Specialties.Restore.Changed.Tip" : DiffersFromGame(specialty.Name) ? "Units.Specialties.Restore.DeletedChanged.Tip" : "Units.Specialties.Restore.Deleted.Tip",
                ("specialty", specialty.Title));
        if (restoreTip is not null)
        {
            var restore = new Button { Style = (Style)Application.Current.FindResource("UndoButton"), ToolTip = restoreTip };
            System.Windows.Automation.AutomationProperties.SetName(restore, restoreTip);
            restore.Click += (_, _) => _ = Restore(specialty.Name);
            Place(cells, restore, 4, 6);
        }

        var row = new Bevel { Tag = specialty.Name, Child = cells, Padding = new Thickness(4, 2, 4, 2), MinHeight = 45, Edges = new Thickness(0, 0, 0, 1), Cursor = isDeleted ? null : Cursors.Hand };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.ToolTip = Tip(specialty);
        ToolTipService.SetInitialShowDelay(row, 300);
        // ticked rows on the hover colour, as the Transports pop-up's; the selection colour under the mouse
        void ShowState()
        {
            if (specialty.Name == justMade) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else if (state == Held.All) row.SetResourceReference(Bevel.BackgroundProperty, "hover");
            else if (row.IsMouseOver) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else row.Background = Brushes.Transparent;
        }
        row.MouseEnter += (_, _) => ShowState();
        row.MouseLeave += (_, _) => ShowState();
        row.MouseLeftButtonUp += (_, _) => Flip(specialty.Name);
        // the mod's own and the game's: Edit Specialty… and Delete Specialty… on its menu; a trait with an effect: whether it goes with the tick
        if (IsOwn(specialty.Name) || GameOne(specialty.Name) is not null || EffectChoice(specialty.Name) is not null)
            row.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                string name = specialty.Name;
                bool canMake = IsOwn(name) || GameOne(name) is not null;
                Menus.Show(row,
                [
                    Menus.Heading(specialty.Title),
                    isDeleted ? null : EffectChoice(name),
                    isDeleted || !canMake ? null : new MenuChoice(Texts.Get("Units.Specialty.Menu.Edit"), () => _ = OpenSpecialty(EntryFor(name))),
                    isDeleted || !canMake ? null : new MenuChoice(Texts.Get("Units.Specialty.Menu.Delete"), () => _ = AskDelete(EntryFor(name))),
                    restoreTip is null ? null : new MenuChoice(Texts.Get("Units.Specialties.Restore"), () => _ = Restore(name), Tip: restoreTip),
                ]);
            };
        // Tab and the arrows reach the specialties, Space ticks one as a click does; Enter keeps the pop-up's changes (see KeyPressed)
        KeyPick.Make(row, () => Flip(specialty.Name), "specialty:" + specialty.Name);
        System.Windows.Automation.AutomationProperties.SetName(row, specialty.Title);
        ShowState();
        return row;
    }

    /// <summary>A row's tooltip: the specialty's name in bold, and the game's hint under it.</summary>
    private static ToolTip Tip(UnitSpecialty specialty)
    {
        var text = new TextBlock { MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
        text.Inlines.Add(new Run(specialty.Title) { FontWeight = FontWeights.Bold });
        if (specialty.Description != "") text.Inlines.Add(new Run("\n" + specialty.Description));
        return new ToolTip { Content = text };
    }

    /// <summary>Puts a cell in its column, with a gap before it.</summary>
    private static void Place(Grid cells, FrameworkElement cell, int column, double gapBefore)
    {
        cell.Margin = new Thickness(gapBefore, cell.Margin.Top, cell.Margin.Right, cell.Margin.Bottom);
        Grid.SetColumn(cell, column);
        cells.Children.Add(cell);
    }

    /// <summary>A click on a specialty: ticked for all of the units, or untick it from all once all have it.</summary>
    private void Flip(string name)
    {
        if (IsDeleted(name)) return;
        justMade = null;
        held[name] = held[name] == Held.All ? Held.None : Held.All;
        effectChosen.Remove(name);
        ShowList();
    }

    // ---- the effects of the game's traits ----

    /// <summary>Whether a trait's icon and its effect part on the units: the icon alone, by choice or as they can't have the effect, or the effect alone.</summary>
    private enum Apart { No, IconOnly, CannotHave, EffectOnly }

    /// <summary>Whether a unit has a specialty's icon once the changes are kept.</summary>
    private bool TickedAfter(Unit unit, string name) => held[name] switch { Held.All => true, Held.None => false, _ => unit.Specialties.Contains(name) };

    /// <summary>Whether a unit has a trait's effect once the changes are kept: as chosen on the menu, else with the tick where that changes, else as it is.</summary>
    private bool EffectAfter(Unit unit, string name)
    {
        if (workings?.CanHave(unit, name) != true) return false;
        bool had = workings.Has(unit, name), ticked = TickedAfter(unit, name);
        if (effectChosen.TryGetValue(name, out bool chosen)) return held[name] == Held.Some && !ticked ? had : chosen;
        return ticked == unit.Specialties.Contains(name) ? had : ticked;
    }

    /// <summary>
    /// Whether a trait's icon and effect part on every one of the units that shows it (or, shown by none, on every one of
    /// them), other than the game has it: some of its units have the one without the other.
    /// </summary>
    private Apart ApartOf(string name)
    {
        if (workings is null || units.Count == 0 || units[0].Build?.Traits.Names.Contains(name) != true) return Apart.No;
        bool shown = held[name] != Held.None;
        List<Unit> with = [.. units.Where(unit => TickedAfter(unit, name) == shown)];
        if (with.Count == 0 || with.Any(unit => EffectAfter(unit, name) == shown)
            || with.All(unit => workings.Before(unit) is Unit before && before.Specialties.Contains(name) == shown && workings.Has(before, name) != shown)) return Apart.No;
        return !shown ? Apart.EffectOnly : with.Any(unit => workings.CanHave(unit, name)) ? Apart.IconOnly : Apart.CannotHave;
    }

    /// <summary>
    /// Icon Only for a trait the units show, Effect Only for one they don't, ticked when it is so: whether the effect goes with
    /// the tick. None where no unit can have the effect.
    /// </summary>
    private MenuChoice? EffectChoice(string name)
    {
        if (workings is null || !held.TryGetValue(name, out Held state)) return null;
        bool shown = state != Held.None;
        List<Unit> with = [.. units.Where(unit => TickedAfter(unit, name) == shown && workings.CanHave(unit, name))];
        if (with.Count == 0) return null;
        bool isApart = with.All(unit => EffectAfter(unit, name) != shown);
        return new MenuChoice(Texts.Get(shown ? "Units.Specialties.IconOnly" : "Units.Specialties.EffectOnly"), () =>
        {
            effectChosen[name] = isApart == shown;
            ShowList();
        }, Tip: Texts.Get(shown ? "Units.Specialties.IconOnly.Menu.Tip" : "Units.Specialties.EffectOnly.Menu.Tip"), Symbol: isApart ? "✓" : "", SymbolColour: "accent");
    }

    /// <summary>
    /// Cancel or Esc: closes it without its changes, asking first when a specialty or an ability was made, changed or
    /// deleted, or New or Edit Specialty has something typed; ticks alone are not asked about, as in the other lists.
    /// </summary>
    private async Task Cancel()
    {
        if ((ownChanged || abilitiesChanged || NumbersChanged || beside?.IsChanged == true)
            && !await floating.MayDiscard()) return;
        floating.Close();
    }

    /// <summary>Esc leaves the changes; Enter keeps them.</summary>
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (OpenList.Takes(e)) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            // the one beside it closes first
            _ = beside is null ? Cancel() : beside.Cancel();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Keep();
        }
    }

    /// <summary>
    /// Done: the specialties clicked kept in the mod, when they changed: those ticked are given to every unit that lacks
    /// them, those unticked taken from every unit that has them. The others stay as each unit has them.
    /// </summary>
    private void Keep()
    {
        // what New or Edit Specialty beside it has is kept too; with something missing there, it says what
        if (beside?.IsChanged == true && !beside.Keep()) return;
        floating.Close();
        List<string> kept = [.. offered.Select(specialty => specialty.Name).Where(name => !IsDeleted(name))];
        List<string> given = [.. kept.Where(name => held[name] == Held.All && Before(name) != Held.All)];
        List<string> taken = [.. kept.Where(name => held[name] == Held.None && Before(name) != Held.None)];
        Dictionary<string, string> renamed = firstName.Where(pair => pair.Key != pair.Value).ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        List<string> effects = workings is null ? [] : [.. kept.Where(name => units.Any(unit => workings.CanHave(unit, name) && EffectAfter(unit, name) != workings.Has(unit, name)))];
        if (given.Count > 0 || taken.Count > 0 || ownChanged || abilitiesChanged || NumbersChanged || effects.Count > 0)
            keep(new Changes(given, taken, ownChanged || abilitiesChanged ? own : null, renamed, deleted, abilitiesChanged ? abilities : null, takenOffAll, workings is null ? null : EffectAfter)
            {
                Effects = effects, EffectEdits = NumbersChanged ? gameAbilities!.Edits : null,
            });
    }

    // ---- the mod's own specialties ----

    /// <summary>New or Edit Specialty, open beside the list; null while it is closed.</summary>
    private SpecialtyPopup? beside;

    /// <summary>Closes New or Edit Specialty: the list has the keyboard again.</summary>
    private void CloseBeside() => CloseBeside(isKept: false);

    /// <inheritdoc cref="CloseBeside()"/>
    /// <param name="isKept">Whether its changes were kept; else the numbers changed there in WARNO's abilities are as before.</param>
    private void CloseBeside(bool isKept)
    {
        if (beside is null) return;
        if (!isKept) beside.Discard();
        floating.CloseNested(beside.Box);
        beside = null;
        search.Focus();
    }

    /// <summary>The list again, after its specialties changed.</summary>
    private void ShowAgain()
    {
        AddSources();
        ShowList();
    }

    /// <summary>The list scrolled to the specialty just made, whatever the search, the filter and the folds hid.</summary>
    private void ShowMade(string name)
    {
        justMade = name;
        if (offered.FirstOrDefault(specialty => specialty.Name == name) is UnitSpecialty made) folded.Remove(made.Group);
        search.Text = "";
        sourceChoice.SelectedIndex = 0;
        ShowAgain();
        box.UpdateLayout();
        if (list.Children.OfType<FrameworkElement>().FirstOrDefault(row => row.Tag as string == name) is FrameworkElement at) at.BringIntoView();
    }

    /// <summary>
    /// New Specialty (<paramref name="editing"/> null) or Edit Specialty, beside this pop-up, which stays in use. One open
    /// already gives way to it, asking first when something was changed in it.
    /// </summary>
    private async Task OpenSpecialty(ModSpecialty? editing)
    {
        if (making is null || own is null || (beside is not null && !await beside.MayDiscard())) return;
        CloseBeside();
        // a name the game, the mods that are on or the mod's other specialties have is taken
        // (whatever its capitals: their icons' files would be the same)
        HashSet<string> taken = new(offered.Select(specialty => specialty.Name).Concat(own.Concat(making.KeptSpecialties ?? []).Select(specialty => specialty.Name)).Where(name => name != editing?.Name), StringComparer.OrdinalIgnoreCase);
        SpecialtyPopup? popup = null;
        var host = new SpecialtyPopup.AbilityHost(making.ModName, () => abilities!, ability => OpenAbility(popup!, editing, ability), ability => _ = AskDeleteAbility(popup!, ability, null), making.KeptAbilities ?? [])
        {
            Game = gameAbilities, OpenGame = ability => OpenGameAbility(popup!, editing, ability),
        };
        UnitSpecialty? game = editing is { EditsGame: true } ? GameOne(editing.Name) : null;
        popup = new SpecialtyPopup(editing, taken, making.GameIcons, (made, chosen) =>
        {
            if (chosen is not null)
            {
                if (making.KeepPicture(chosen) is not string kept) return Texts.Get("Units.Nation.Problem.Picture");
                made.PictureFile = kept;
            }
            // one of the game's with only its abilities' numbers changed, or nothing, is no change of its own
            if (editing is not { EditsGame: true } || popup!.IsSpecialtyChanged) Made(editing, made);
            CloseBeside(isKept: true);
            if (editing is null) ShowMade(made.Name);
            else ShowAgain();
            return null;
        }, CloseBeside, editing is null ? null : specialty => _ = AskDelete(specialty), host, game is null ? null : (game.Title, game.Description, game.More),
            game is null ? null : GameGives.Of(making.Traits, game.Name));
        beside = popup;
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>
    /// New Ability (<paramref name="ability"/> null) or Edit Ability, over New or Edit Specialty; back to it after, a new
    /// ability given to the specialty.
    /// </summary>
    private void OpenAbility(SpecialtyPopup specialty, ModSpecialty? editingSpecialty, ModAbility? ability)
    {
        HashSet<string> taken = [.. abilities!.Concat(making!.KeptAbilities ?? []).Select(each => each.Name)];
        if (ability is not null) taken.Remove(ability.Name);
        AbilityPopup? popup = null;
        void Back(string? added)
        {
            floating.CloseNested(popup!.Box);
            specialty.AbilitiesChanged(added);
        }
        string parent = Texts.Get(editingSpecialty is null ? "Units.Specialty.New.Title" : "Units.Specialty.Edit.Title");
        popup = new AbilityPopup(ability, taken, parent, made =>
        {
            abilitiesChanged = true;
            int index = ability is null ? -1 : abilities!.FindIndex(each => each.Name == ability.Name);
            if (index >= 0) abilities![index] = made;
            else abilities!.Add(made);
            Back(ability is null ? made.AbilityName : null);
            return null;
        }, () => Back(null), ability is null ? null : each => _ = AskDeleteAbility(specialty, each, () => Back(null)), PlaceOf);
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>Edit Ability for one of WARNO's own, over New or Edit Specialty: its numbers are kept with the pop-up's other changes.</summary>
    private void OpenGameAbility(SpecialtyPopup specialty, ModSpecialty? editingSpecialty, string ability)
    {
        if (gameAbilities?.Of(ability) is not GameAbilityParts game) return;
        AbilityPopup? popup = null;
        void Back()
        {
            floating.CloseNested(popup!.Box);
            specialty.AbilitiesChanged(null);
        }
        popup = new AbilityPopup(gameAbilities.Now(ability)!.Ability, new HashSet<string>(), Texts.Get(editingSpecialty is null ? "Units.Specialty.New.Title" : "Units.Specialty.Edit.Title"), made =>
        {
            gameAbilities.Keep(ability, made.TargetEffects, made.SelfEffects);
            Back();
            return null;
        }, Back, null, PlaceOf, game: game);
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>
    /// Where the button of an ability being made or changed goes, among the mod's others, and the game's orders its units
    /// have: the units the pop-up is open for, and every other one a specialty gives it.
    /// </summary>
    private AbilityPopup.ButtonPlace PlaceOf(ModAbility ability)
    {
        IReadOnlyCollection<Unit> UnitsOf(ModAbility each)
        {
            IReadOnlyCollection<Unit> with = OnOrder.UnitsWith(each, [.. own!, .. making!.KeptSpecialties ?? []], making.Units ?? []);
            return ReferenceEquals(each, ability) ? [.. units.Concat(with).DistinctBy(unit => unit.Descriptor)] : with;
        }
        IReadOnlyList<ModAbility> all = [.. abilities!.Where(each => each.Name != ability.Name), .. making!.KeptAbilities ?? [], ability];
        return new(OnOrder.SpotsOf(all, UnitsOf).GetValueOrDefault(ability.Name), UnitsOf(ability).Aggregate(SpecialOrders.None, (orders, unit) => orders | unit.SpecialOrders));
    }

    /// <summary>Delete Ability…: asked first, then taken out of the mod and off every specialty that gives it.</summary>
    /// <param name="closeAbility">Closes Edit Ability, when it was asked from there.</param>
    private async Task AskDeleteAbility(SpecialtyPopup specialty, ModAbility ability, Action? closeAbility)
    {
        DialogAnswer answer = await floating.Ask(Texts.Get("Units.Ability.Delete.Ask", ("ability", ability.Title)), new DialogOptions { Title = Texts.Get("Units.Ability.Delete.Title"), Icon = DialogIcon.Warning, Ok = Texts.Get("Units.Nation.Delete.Ok") });
        if (answer.Choice != DialogChoice.Ok) return;
        abilitiesChanged = true;
        abilities!.RemoveAll(each => each.Name == ability.Name);
        foreach (ModSpecialty each in own!)
            if (each.Abilities.Remove(ability.AbilityName)) ownChanged = true;
        if (closeAbility is not null) closeAbility();
        else specialty.AbilitiesChanged(null);
    }

    /// <summary>A specialty made (ticked for the units) or changed (a new code name moves its ticks with it).</summary>
    private void Made(ModSpecialty? editing, ModSpecialty made)
    {
        ownChanged = true;
        if (editing is null)
        {
            own!.Add(made);
            Offer();
            held[made.Name] = Held.All;
            return;
        }
        int at = own!.FindIndex(each => each.Name == editing.Name);
        if (at < 0) own.Add(made);
        else own[at] = made;
        if (made.Name != editing.Name)
        {
            if (firstName.Remove(editing.Name, out string? first)) firstName[made.Name] = first;
            if (held.Remove(editing.Name, out Held state)) held[made.Name] = state;
            if (haveIt.Remove(editing.Name, out int count)) haveIt[made.Name] = count;
        }
        Offer();
    }

    /// <summary>Delete Specialty…: asked first, then taken out of the list and off the units.</summary>
    private async Task AskDelete(ModSpecialty specialty)
    {
        // units the mod does not take it off still have it, and the game closes when its Armory is opened while any unit has one not in its list
        string unitsName = firstName.GetValueOrDefault(specialty.Name, specialty.Name);
        int still = making?.StillHave?.Invoke(unitsName) ?? 0;
        // so it is ticked at first
        CheckBox? takeOff = null;
        if (still > 0)
        {
            takeOff = new CheckBox { IsChecked = true, Content = Texts.Count("Units.Specialty.Delete.TakeOff", still), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(43, 0, 0, 0) };
            takeOff.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        }
        string ask = Texts.Get("Units.Specialty.Delete.Ask", ("specialty", specialty.Title));
        DialogAnswer answer = await floating.Ask(still > 0 ? Texts.Count("Units.Specialty.Delete.Still", still) + "\n\n" + ask : ask, new DialogOptions
        {
            Title = Texts.Get("Units.Specialty.Delete.Title"),
            Icon = still > 0 ? DialogIcon.Error : DialogIcon.Warning,
            Ok = Texts.Get("Units.Nation.Delete.Ok"),
            Extra = takeOff,
        });
        if (answer.Choice != DialogChoice.Ok) return;
        if (beside?.Editing?.Name == specialty.Name) CloseBeside();
        Delete(specialty);
        if (takeOff?.IsChecked == true) takenOffAll.Add(unitsName);
        ShowAgain();
    }

    /// <summary>Whether the mod's entry for a game specialty changes anything of it, besides deleting it.</summary>
    private bool DiffersFromGame(string name) =>
        own!.FirstOrDefault(each => each.Name == name) is ModSpecialty mine && GameOne(name) is UnitSpecialty game
        && (!mine.KeepsTexts || mine.More is not null || mine.PictureFile is not null || mine.GameTexture != game.Texture || mine.Values.Count > 0 || mine.Abilities.Count > 0);

    /// <summary>
    /// Restore: a deleted game specialty is back in the list, and on the units Delete took it off, with the mod's changes
    /// to it if it had any; a changed one is as the game has it again.
    /// </summary>
    private async Task Restore(string name)
    {
        ModSpecialty? mine = own!.FirstOrDefault(each => each.Name == name);
        if (mine is null && !HasChangedNumbers(name)) return;
        // its Edit Specialty, open beside the list, has what is let go of here
        if (beside?.Editing?.Name == name)
        {
            if (!await beside.MayDiscard()) return;
            CloseBeside();
        }
        // a deleted one comes back with the mod's changes, the numbers of its abilities too
        if (mine?.Removed != true)
        {
            List<string> abilitiesOfIt = [.. GameAbilitiesOf(name)];
            gameAbilities!.LetGo(abilitiesOfIt);
            beside?.NumbersLetGo(abilitiesOfIt);
        }
        if (mine is null)
        {
            ShowAgain();
            return;
        }
        ownChanged = true;
        if (mine.Removed && DiffersFromGame(name))
        {
            ModSpecialty back = mine.Copy();
            (back.Removed, back.TakenFrom) = (false, null);
            own![own.IndexOf(mine)] = back;
        }
        else own!.Remove(mine);
        if (mine.Removed)
        {
            deleted.Remove(name);
            takenOffAll.Remove(name);
            // deleted before the pop-up opened: the units it is given back to have it again
            if (making!.Own.Any(each => each.Name == name && each.Removed) && making.GivenBack?.Invoke(name) is { } units)
                haveIt[name] = this.units.Count(unit => units.Contains(unit.Descriptor) || unit.Specialties.Contains(name));
            held.Remove(name);
        }
        Offer();
        ShowAgain();
    }

    private void Delete(ModSpecialty specialty)
    {
        ownChanged = true;
        // a game one stays in the mod, as deleted: its rules take it out of the game's list
        if (specialty.EditsGame)
        {
            ModSpecialty gone = specialty.Copy();
            gone.Removed = true;
            int at = own!.FindIndex(each => each.Name == specialty.Name);
            if (at < 0) own.Add(gone);
            else own[at] = gone;
            deleted.Add(specialty.Name);
            held.Remove(specialty.Name);
            Offer();
            return;
        }
        own!.RemoveAll(each => each.Name == specialty.Name);
        if (firstName.Remove(specialty.Name, out string? first)) deleted.Add(first);
        held.Remove(specialty.Name);
        haveIt.Remove(specialty.Name);
        Offer();
    }
}
