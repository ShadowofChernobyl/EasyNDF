using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Weapons;

/// <summary>
/// The pop-up for weapons' traits, as the Specialties one is for units: opened from the trait icons under a weapon's name, its
/// Traits value and a weapon card's menu, for the weapon or for the weapons shown. Every trait the game and the mods that are
/// on have, each with its icon, name, file name and where it is from, in two folding groups: those with an effect and those
/// that are only icons. A click ticks a trait, and what stands behind it goes with the tick (<see cref="TraitWorkings"/>,
/// <see cref="ModWeaponTrait"/>), while those it can't be together with lose theirs; a row says Icon Only or Effect Only where
/// the two part, which its menu chooses. + opens New Trait beside it, and a trait of the mod's or the game's has Edit Trait…
/// and Delete Trait… on its menu. Nothing reaches the mod until Done or Enter; Cancel, Esc or a click outside leaves it.
/// </summary>
public sealed class WeaponTraitsPopup
{
    /// <summary>What the pop-up knows of the open mod and the game.</summary>
    /// <param name="ModName">The mod's name.</param>
    /// <param name="Own">The traits the mod adds, and its changes to the game's.</param>
    /// <param name="Abilities">The mod's abilities, for a trait to give.</param>
    /// <param name="GameIcons">The game's traits' icons, for Game's….</param>
    /// <param name="KeepPicture">Keeps a chosen picture as an icon the size of the game's; its path, or null when it cannot be read or written.</param>
    /// <param name="Game">The game's own traits, as the game has them: these can be changed and deleted too.</param>
    /// <param name="StillHave">How many weapons keep a trait once it is deleted: those the mod does not change, but for the ones the pop-up is open for.</param>
    /// <param name="Effects">The weapons with what their traits do, for the traits, abilities and ticks given.</param>
    /// <param name="ChoicesOf">What a switch or choice of a weapon can be set to, as the file writes it.</param>
    /// <param name="PlaceOf">Where the button of an ability on order goes, among the others given.</param>
    /// <param name="Kept">The mod's traits whose rules were made editable: not changed here, but their names are taken.</param>
    /// <param name="KeptAbilities">Its abilities whose rules were made editable: given and taken as the others, not changed here.</param>
    public sealed record Host(string ModName, IReadOnlyList<ModWeaponTrait> Own, IReadOnlyList<ModAbility> Abilities, IReadOnlyList<WeaponTraitPopup.GameIcon> GameIcons, Func<string, string?> KeepPicture,
        IReadOnlyDictionary<string, WeaponTrait> Game, Func<string, int> StillHave, Func<IReadOnlyList<ModWeaponTrait>, IReadOnlyList<ModAbility>, IReadOnlyList<TraitTicks>, TraitEffects> Effects,
        Func<string, IReadOnlyList<string>> ChoicesOf, Func<ModAbility, IReadOnlyList<ModAbility>, AbilityPopup.ButtonPlace> PlaceOf, IReadOnlyList<ModWeaponTrait> Kept, IReadOnlyList<ModAbility> KeptAbilities)
    {
        /// <summary>WARNO's own abilities, by name, and the numbers the mod changes in them.</summary>
        public IReadOnlyDictionary<string, GameAbilityParts> GameAbilities { get; init; } = new Dictionary<string, GameAbilityParts>();

        /// <inheritdoc cref="GameAbilities"/>
        public IReadOnlyList<EffectEdit> EffectEdits { get; init; } = [];

        /// <summary>Them as the rules of the mods that are on make them; null when no rules were run.</summary>
        public AbilitiesByRules? AbilitiesByRules { get; init; }

        /// <summary>The file a weapon is in.</summary>
        public Func<string, string> FileOf { get; init; } = _ => WeaponTraitPopup.WeaponsFile;
    }

    /// <summary>What Done keeps.</summary>
    /// <param name="Ticks">The weapons whose ticks changed.</param>
    /// <param name="Own">The mod's own traits, and its changes to the game's, as they are now; null when unchanged.</param>
    /// <param name="Renamed">The new code name of each of the mod's own whose code name changed, by the one it had.</param>
    /// <param name="Deleted">The traits deleted, by the name they had, each with whether the weapons the mod does not change lose it too.</param>
    /// <param name="Restored">The game's traits that were deleted before and are back.</param>
    /// <param name="Abilities">The mod's own abilities as they are now; null when unchanged.</param>
    public sealed record Changes(IReadOnlyList<TraitTicks> Ticks, IReadOnlyList<ModWeaponTrait>? Own, IReadOnlyDictionary<string, string> Renamed, IReadOnlyDictionary<string, bool> Deleted,
        IReadOnlyList<string> Restored, IReadOnlyList<ModAbility>? Abilities)
    {
        /// <summary>The numbers changed in WARNO's own abilities as they are now; null when unchanged.</summary>
        public IReadOnlyList<EffectEdit>? EffectEdits { get; init; }
    }

    /// <summary>The pop-up's width, and the most its list grows to before it scrolls, as the Specialties pop-up's.</summary>
    private const double Width = 419, ListHeight = 495;

    /// <summary>How big a trait's icon is in the list: as high as this, and twice as wide.</summary>
    private const double IconHeight = 30;

    private readonly FloatingPanel floating;
    private readonly Host host;
    private readonly Action<Changes> keep;
    private readonly IReadOnlyList<WeaponTrait> described;
    private readonly Func<string, string> sourceOf;
    private readonly Bevel box;

    /// <summary>The weapons' ticks as changed here, and as they were when the pop-up opened.</summary>
    private readonly List<TraitTicks> ticks, before;

    /// <summary>The weapons with these ticks in them, for what a trait does and whether a weapon can have it.</summary>
    private TraitEffects effects;

    private readonly List<ModWeaponTrait> own;
    private readonly List<ModAbility> abilities;
    private bool ownChanged, abilitiesChanged;

    /// <summary>WARNO's own abilities, with the numbers changed in them here.</summary>
    private readonly GameAbilityEdits gameAbilities;

    private bool NumbersChanged => !gameAbilities.AreThe(host.EffectEdits);

    /// <summary>The name each of the mod's own traits had when the pop-up opened, by its name now.</summary>
    private readonly Dictionary<string, string> firstName = new(StringComparer.Ordinal);

    /// <summary>The traits deleted here, by the name they had when the pop-up opened, each with whether the weapons the mod does not change lose it too; and which of the weapons lost their tick by it.</summary>
    private readonly Dictionary<string, bool> deleted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TraitTicks>> tookTickOff = new(StringComparer.Ordinal);

    /// <summary>The trait just made, drawn in the selection colour until a trait is ticked; null for none.</summary>
    private string? justMade;

    /// <summary>Every trait offered: those described with the mod's own as they are now, then any the weapons have that are not.</summary>
    private List<WeaponTrait> offered = [];

    private readonly TextBox search = new() { Margin = new Thickness(0, 0, 0, 5) };
    private readonly ComboBox sourceChoice = new();
    private readonly ComboBox orderChoice = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly CheckBox tickedOnly = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock room = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Background = Brushes.Transparent };
    private readonly StackPanel list = new();

    /// <summary>The groups folded, the order and Ticked Only as the pop-up was last left, while the app runs.</summary>
    private static readonly HashSet<bool> folded = [];
    private static bool byName;
    private static bool onlyTicked;

    /// <summary>Opens the pop-up in the middle of the window, over the app dimmed.</summary>
    /// <param name="at">The element clicked, whose window it opens in.</param>
    /// <param name="ticks">The weapons' ticks: one weapon's, or those of the weapons shown.</param>
    /// <param name="subtitle">The second line: the weapon's name, or how many weapons, and the mod being edited.</param>
    /// <param name="described">The traits the game and the mods that are on describe, in the game's order.</param>
    /// <param name="sourceOf">Where a trait is from: "Game", or the mod's name.</param>
    /// <param name="host">What it knows of the mod and the game.</param>
    /// <param name="keep">Done: what changed.</param>
    public static void Open(FrameworkElement at, IReadOnlyList<TraitTicks> ticks, string subtitle, IReadOnlyList<WeaponTrait> described, Func<string, string> sourceOf, Host host, Action<Changes> keep) =>
        _ = new WeaponTraitsPopup(at, ticks, subtitle, described, sourceOf, host, keep);

    private WeaponTraitsPopup(FrameworkElement at, IReadOnlyList<TraitTicks> given, string subtitle, IReadOnlyList<WeaponTrait> described, Func<string, string> sourceOf, Host host, Action<Changes> keep)
    {
        before = [.. given];
        ticks = [.. given.Select(each => each.Copy())];
        this.described = described;
        this.sourceOf = sourceOf;
        this.host = host;
        this.keep = keep;
        floating = MainView.Of(at).Floating;
        own = [.. host.Own.Select(trait => trait.Copy())];
        abilities = [.. host.Abilities.Select(ability => ability.Copy())];
        gameAbilities = new GameAbilityEdits(host.GameAbilities, host.EffectEdits) { ByRules = host.AbilitiesByRules };
        foreach (ModWeaponTrait trait in own) firstName[trait.Name] = trait.Name;
        effects = host.Effects(own, abilities, ticks);
        Offer();

        var parts = new StackPanel();
        parts.Children.Add(Title(subtitle));
        search.Tag = Texts.Get("Weapons.Traits.Search.Hint");
        search.ToolTip = Texts.Get("Weapons.Traits.Search.Tip");
        search.TextChanged += (_, _) => ShowList();
        parts.Children.Add(search);
        parts.Children.Add(Filters());
        parts.Children.Add(Tools());
        var scroller = new ScrollViewer { Content = list, Height = ListHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ListZoom.Attach(scroller, "weaponTraitsZoom", scale => list.LayoutTransform = ListZoom.Scale(scale));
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
        // the keyboard goes to the search box, so typing finds a trait at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => search.Focus());
    }

    // ---- what is offered ----

    /// <summary>
    /// The traits offered again: those described, a game one the mod changes or deletes in its place with the mod's changes,
    /// the mod's own as they are now, then any the weapons have that none describes, so it can be taken away.
    /// </summary>
    private void Offer()
    {
        HashSet<string> ownFirst = [.. host.Own.Select(trait => trait.Name)];
        Dictionary<string, ModWeaponTrait> mine = new(StringComparer.Ordinal);
        foreach (ModWeaponTrait trait in own) mine[trait.Name] = trait;
        offered = [];
        HashSet<string> named = new(StringComparer.Ordinal);
        void Add(WeaponTrait trait)
        {
            if (named.Add(trait.Token)) offered.Add(trait);
        }
        // the game's, each in its place whatever the mod does to it
        foreach (WeaponTrait game in host.Game.Values) Add(mine.TryGetValue(game.Token, out ModWeaponTrait? changed) ? AsRow(changed) : game);
        // those of the other mods that are on; the open mod's own as it has them now
        foreach (WeaponTrait trait in described.Where(trait => !ownFirst.Contains(trait.Token) && !mine.ContainsKey(trait.Token))) Add(trait);
        foreach (ModWeaponTrait trait in own) Add(AsRow(trait));
        foreach (string trait in ticks.SelectMany(each => each.Shown).Distinct()) Add(new WeaponTrait(trait, trait, null));
    }

    /// <summary>A trait of the mod's own, or its change to one of the game's, as the list shows it: its icon a game one's, or its own picture's file.</summary>
    private WeaponTrait AsRow(ModWeaponTrait trait) => new(trait.Name, trait.Title, IconOf(trait, host.GameIcons)) { Description = trait.Description, Texture = trait.GameTexture, InFilter = trait.InFilter };

    /// <summary>Where a trait's picture is: a file of the user's own, or the game icon's; null for none.</summary>
    public static string? IconOf(ModWeaponTrait trait, IReadOnlyList<WeaponTraitPopup.GameIcon> gameIcons) => trait.PictureFile is string file ? ModFolders.FindPicture(file) ?? file
        : gameIcons.FirstOrDefault(icon => string.Equals(icon.Texture, trait.GameTexture, StringComparison.OrdinalIgnoreCase))?.PictureSource;

    private ModWeaponTrait? OwnOf(string name) => own.FirstOrDefault(trait => trait.Name == name);

    /// <summary>Whether a trait is a game one the open mod deletes, listed only to be restored.</summary>
    private bool IsDeleted(string name) => OwnOf(name)?.Removed == true;

    /// <summary>Whether a trait is one of the game's the mod changes: its name, icon, texts or effects.</summary>
    private bool IsChanged(string name) => OwnOf(name) is { EditsGame: true, Removed: false };

    private bool IsGame(string name) => host.Game.ContainsKey(name);

    /// <summary>Whether a trait can be changed and deleted here: the mod's own, or the game's; not another mod's.</summary>
    private bool CanMake(string name) => OwnOf(name) is not null || IsGame(name);

    /// <summary>Where a trait is from: the game, the open mod, or another mod that is on.</summary>
    private string SourceOf(string name) => IsGame(name) ? Texts.Get("Units.Specialties.Game") : OwnOf(name) is not null ? host.ModName : sourceOf(name);

    /// <summary>The mod's entry for a trait, a game one's made when the mod has none yet: its name, text and icon as the game has them.</summary>
    private ModWeaponTrait EntryFor(string name)
    {
        if (OwnOf(name) is not ModWeaponTrait mine) return ModWeaponTrait.FromGame(host.Game[name]);
        if (mine.EditsGame && host.Game.TryGetValue(name, out WeaponTrait? now)) (mine.HasNoTitleLine, mine.HasNoDescriptionLine) = (now.HasNoTitleLine, now.HasNoDescriptionLine);
        return mine;
    }

    /// <summary>Whether a trait does anything besides showing its icon.</summary>
    private bool HasEffect(string name) => effects.HasEffect(name) || OwnOf(name)?.HasEffect == true;

    // ---- the parts of the pop-up ----

    private static StackPanel Title(string subtitle)
    {
        var title = new TextBlock { Text = Texts.Get("Weapons.Traits.Title"), FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = subtitle, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new StackPanel { Children = { title, sub } };
    }

    /// <summary>The source filter (all, the game, then each mod with traits of its own) and the order, side by side.</summary>
    private Grid Filters()
    {
        sourceChoice.Items.Add(new ComboBoxItem { Content = Texts.Get("Units.Specialties.AllSources"), Tag = "" });
        AddSources();
        sourceChoice.SelectedIndex = 0;
        sourceChoice.ToolTip = Texts.Get("Weapons.Traits.Sources.Tip");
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

    /// <summary>The sources of the traits offered that the source filter does not list yet, the open mod's always.</summary>
    private void AddSources()
    {
        HashSet<string> listed = [.. sourceChoice.Items.OfType<ComboBoxItem>().Select(item => item.Tag as string ?? "")];
        foreach (string source in offered.Select(trait => SourceOf(trait.Token)).Append(host.ModName).Distinct().Where(listed.Add))
            sourceChoice.Items.Add(new ComboBoxItem { Content = source, Tag = source });
    }

    /// <summary>How many are ticked, then Ticked Only, which hides the rest, then + (New Trait).</summary>
    private DockPanel Tools()
    {
        summary.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        tickedOnly.Style = (Style)Application.Current.FindResource("Toggle");
        tickedOnly.Content = Texts.Get("Weapons.Traits.TickedOnly");
        tickedOnly.ToolTip = Texts.Get("Weapons.Traits.TickedOnly.Tip");
        tickedOnly.IsChecked = onlyTicked;
        tickedOnly.Click += (_, _) =>
        {
            onlyTicked = tickedOnly.IsChecked == true;
            ShowList();
        };
        var add = new Button { Content = "+", Style = (Style)Application.Current.FindResource("IconButton"), ToolTip = Texts.Get("Weapons.Trait.New.Title"), Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(add, (string)add.ToolTip);
        add.Click += (_, _) => _ = OpenTrait(null);
        DockPanel.SetDock(add, Dock.Right);
        DockPanel.SetDock(tickedOnly, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 5), Children = { add, tickedOnly, summary } };
    }

    /// <summary>What to know once a weapon shows more icons than the game has room for; then Done and Cancel.</summary>
    private DockPanel Foot()
    {
        room.SetResourceReference(TextBlock.ForegroundProperty, "caution");
        room.Text = Texts.Get("Weapons.Traits.Room", ("count", Texts.Number(WeaponTraitChangeRules.RoomMade)));
        room.ToolTip = new TextBlock { Text = Texts.Get("Weapons.Traits.Room.Tip"), TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done"), Margin = new Thickness(8, 0, 0, 0) };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, its changes left
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => _ = Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(done, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { cancel, done, room } };
    }

    // ---- the list ----

    /// <summary>How many of the weapons show a trait.</summary>
    private int TickedOn(string name) => IsDeleted(name) ? 0 : ticks.Count(each => each.Shows(name));

    /// <summary>The traits the search, the source filter and Ticked Only let through, in the order chosen.</summary>
    private List<WeaponTrait> Shown()
    {
        string wanted = search.Text.Trim();
        string source = (sourceChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        IEnumerable<WeaponTrait> shown = offered.Where(trait =>
            (wanted == "" || trait.Name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) || trait.Token.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            && (source == "" || SourceOf(trait.Token) == source) && (!onlyTicked || TickedOn(trait.Token) > 0));
        if (byName) shown = shown.OrderBy(trait => trait.Name, StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true));
        return [.. shown];
    }

    /// <summary>The list again: each group's heading, then its traits unless it is folded away.</summary>
    private void ShowList()
    {
        list.Children.Clear();
        List<WeaponTrait> shown = Shown();
        foreach (IGrouping<bool, WeaponTrait> group in shown.GroupBy(trait => HasEffect(trait.Token)).OrderBy(group => group.Key ? 0 : 1))
        {
            list.Children.Add(GroupHeading(group.Key));
            if (folded.Contains(group.Key)) continue;
            foreach (WeaponTrait trait in group) list.Children.Add(Row(trait));
        }
        if (shown.Count == 0)
        {
            var note = new TextBlock { Text = Texts.Get("Weapons.Traits.NoneFound"), Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
            note.SetResourceReference(TextBlock.ForegroundProperty, "muted");
            list.Children.Add(note);
        }
        summary.Text = Ticked(offered);
        HashSet<string> withIcon = [.. offered.Where(trait => trait.PictureSource is not null && !IsDeleted(trait.Token)).Select(trait => trait.Token)];
        room.Visibility = ticks.Count > 0 && ticks.Max(each => each.Shown.Count(withIcon.Contains)) > WeaponTraitChangeRules.RoomMade ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>"3 of 33 ticked": those all the weapons show, of some traits.</summary>
    private string Ticked(IEnumerable<WeaponTrait> traits)
    {
        List<WeaponTrait> all = [.. traits.Where(trait => !IsDeleted(trait.Token))];
        return Texts.Get("Weapons.Traits.Ticked", ("ticked", Texts.Number(all.Count(trait => TickedOn(trait.Token) == ticks.Count))), ("total", Texts.Number(all.Count)));
    }

    /// <summary>A group's heading: the fold button, its name in bold and how many of it are ticked. A click folds it.</summary>
    private Bevel GroupHeading(bool withEffects)
    {
        bool isFolded = folded.Contains(withEffects);
        void Fold()
        {
            if (!folded.Remove(withEffects)) folded.Add(withEffects);
            ShowList();
        }
        var fold = new Button
        {
            Content = isFolded ? "▸" : "▾", Style = (Style)Application.Current.FindResource("IconButton"),
            ToolTip = Texts.Get(isFolded ? "Divisions.Heading.Unfold.Tip" : "Divisions.Heading.Fold.Tip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(fold, (string)fold.ToolTip);
        fold.Click += (_, _) => Fold();
        var name = new TextBlock { Text = Texts.Get(withEffects ? "Weapons.Traits.Group.Effects" : "Weapons.Traits.Group.Icons"), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var count = new TextBlock { Text = Ticked(offered.Where(trait => HasEffect(trait.Token) == withEffects)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var words = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { name, count }, ToolTip = fold.ToolTip };
        words.MouseLeftButtonUp += (_, _) => Fold();
        var bar = new Bevel { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { fold, words } }, Padding = new Thickness(2, 2, 6, 2), Edges = new Thickness(0, 1, 0, 1) };
        bar.SetResourceReference(Bevel.TopLeftProperty, "hi");
        bar.SetResourceReference(Bevel.BottomRightProperty, "lo");
        bar.SetResourceReference(Bevel.BackgroundProperty, "panel");
        return bar;
    }

    /// <summary>How a trait stands with the weapons that show it, or shown by none, with all of them: where the icon and the effect part on every one.</summary>
    private TraitState StateOf(string name)
    {
        List<TraitTicks> with = [.. ticks.Where(each => each.Shows(name))];
        bool shown = with.Count > 0;
        if (!shown) with = ticks;
        TraitState first = with.Count == 0 ? TraitState.Off : with[0].StateOf(name, effects);
        if (first == (shown ? TraitState.On : TraitState.Off)) return first;
        // can't have it on one, only the icon by choice on another: only the icon
        bool Same(TraitState state) => state == first || (shown && state is TraitState.IconOnly or TraitState.CannotHave && first is TraitState.IconOnly or TraitState.CannotHave);
        if (!with.Skip(1).All(each => Same(each.StateOf(name, effects)))) return shown ? TraitState.On : TraitState.Off;
        return first == TraitState.CannotHave && with.Any(each => each.StateOf(name, effects) == TraitState.IconOnly) ? TraitState.IconOnly : first;
    }

    /// <summary>
    /// A trait's row: its tick, icon, name and file name (dim), and where it is from; for several weapons, how many have it
    /// while only some do. A click ticks or unticks it. A game one the mod changes says Changed, one it deletes is struck
    /// through and says Deleted, each with ↶ to restore it.
    /// </summary>
    private Bevel Row(WeaponTrait trait)
    {
        string token = trait.Token;
        int on = TickedOn(token);
        bool all = on == ticks.Count, isDeleted = IsDeleted(token), isChanged = IsChanged(token);
        TraitState state = isDeleted ? TraitState.Off : StateOf(token);
        var tick = new CheckBox { IsThreeState = true, IsChecked = all && !isDeleted ? true : on == 0 ? false : null, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        tick.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        name.Inlines.Add(new Run(trait.Name) { TextDecorations = isDeleted ? TextDecorations.Strikethrough : null });
        if (isChanged && ModMarks.AreShown) name.Inlines.Add(ModMarks.Star());
        var code = new Run(" " + token) { FontSize = 11 };
        code.SetResourceReference(TextElement.FontFamilyProperty, "mono");
        code.SetResourceReference(TextElement.ForegroundProperty, "muted");
        name.Inlines.Add(code);
        if (on == 0) name.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        bool isApart = state is TraitState.IconOnly or TraitState.CannotHave or TraitState.EffectOnly;
        string from = SourceOf(token);
        string where = isDeleted ? Texts.Get("Weapons.Traits.Deleted")
            : on > 0 && !all ? Texts.Get("Units.Specialties.HaveIt", ("count", Texts.Number(on)), ("total", Texts.Number(ticks.Count)))
            : isApart ? Texts.Get(state == TraitState.EffectOnly ? "Units.Specialties.EffectOnly" : "Units.Specialties.IconOnly")
            : isChanged ? Texts.Get("Weapons.Traits.Changed") : from;
        var source = new TextBlock { Text = where, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 120, TextTrimming = TextTrimming.CharacterEllipsis };
        source.SetResourceReference(TextBlock.ForegroundProperty, isDeleted || isChanged || isApart || (on > 0 && !all) ? "accent" : "muted");

        var cells = new Grid();
        foreach (GridLength width in new[] { new GridLength(18), new GridLength(IconHeight * 2 + 2), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Place(cells, tick, 0, 0);
        if (trait.PictureSource is string picture) Place(cells, TraitIcon.From(picture, IconHeight), 1, 2);
        Place(cells, name, 2, 6);
        Place(cells, source, 3, 6);
        if (isDeleted)
            foreach (UIElement cell in cells.Children) cell.Opacity = 0.5;
        string? restoreTip = isDeleted ? Texts.Get("Weapons.Traits.Restore.Deleted.Tip", ("trait", trait.Name)) : isChanged ? Texts.Get("Weapons.Traits.Restore.Changed.Tip") : null;
        if (restoreTip is not null)
        {
            var restore = new Button { Style = (Style)Application.Current.FindResource("UndoButton"), ToolTip = restoreTip };
            System.Windows.Automation.AutomationProperties.SetName(restore, restoreTip);
            restore.Click += (_, _) => _ = Restore(token);
            Place(cells, restore, 4, 6);
        }

        var row = new Bevel { Tag = token, Child = cells, Padding = new Thickness(4, 2, 4, 2), MinHeight = 45, Edges = new Thickness(0, 0, 0, 1), Cursor = isDeleted ? null : Cursors.Hand };
        row.SetResourceReference(Bevel.BottomRightProperty, "line");
        row.ToolTip = Tip(trait, state);
        ToolTipService.SetInitialShowDelay(row, 300);
        // ticked rows on the hover colour, as the Specialties pop-up's; the selection colour under the mouse
        void ShowState()
        {
            if (token == justMade) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else if (all && !isDeleted) row.SetResourceReference(Bevel.BackgroundProperty, "hover");
            else if (row.IsMouseOver) row.SetResourceReference(Bevel.BackgroundProperty, "sel");
            else row.Background = Brushes.Transparent;
        }
        row.MouseEnter += (_, _) => ShowState();
        row.MouseLeave += (_, _) => ShowState();
        row.MouseLeftButtonUp += (_, _) => Flip(token);
        row.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenMenu(row, trait, state, all, restoreTip);
        };
        // Tab and the arrows reach the traits, Space ticks one as a click does; Enter keeps the pop-up's changes (see KeyPressed)
        KeyPick.Make(row, () => Flip(token), "trait:" + token);
        System.Windows.Automation.AutomationProperties.SetName(row, trait.Name);
        ShowState();
        return row;
    }

    /// <summary>A trait's menu: whether its icon and its effect go together, then Edit Trait… and Delete Trait… for one of the mod's or the game's.</summary>
    private void OpenMenu(FrameworkElement row, WeaponTrait trait, TraitState state, bool all, string? restoreTip)
    {
        string token = trait.Token;
        bool isDeleted = IsDeleted(token), canPart = !isDeleted && HasEffect(token) && state != TraitState.CannotHave;
        MenuChoice Part(string name, string tip, bool isOn, Action<TraitTicks> change) => new(Texts.Get(name), () =>
        {
            foreach (TraitTicks each in ticks) change(each);
            ShowChanged();
        }, Tip: Texts.Get(tip), Symbol: isOn ? "✓" : "", SymbolColour: "accent");
        bool canMake = !isDeleted && CanMake(token);
        MenuChoice?[] items =
        [
            Menus.Heading(trait.Name),
            canPart && all ? Part("Units.Specialties.IconOnly", "Weapons.Traits.IconOnly.Tip", state == TraitState.IconOnly, each => each.SetIconOnly(token, state != TraitState.IconOnly, effects)) : null,
            // a game trait the weapon can't be without is there already
            canPart && (!all || state == TraitState.On) ? Part("Units.Specialties.EffectOnly", "Weapons.Traits.EffectOnly.Tip", state == TraitState.EffectOnly, each => each.SetEffectOnly(token, state != TraitState.EffectOnly, effects)) : null,
            canPart && canMake ? Menus.Line : null,
            canMake ? new MenuChoice(Texts.Get("Weapons.Trait.Menu.Edit"), () => _ = OpenTrait(EntryFor(token))) : null,
            canMake ? new MenuChoice(Texts.Get("Weapons.Trait.Menu.Delete"), () => _ = AskDelete(EntryFor(token))) : null,
            restoreTip is null ? null : new MenuChoice(Texts.Get("Units.Specialties.Restore"), () => _ = Restore(token), Tip: restoreTip),
        ];
        if (items.Count(item => item is not null) > 1) Menus.Show(row, items);
    }

    /// <summary>A row's tooltip: the trait's name in bold, the game's text under it, and what it does to the weapon, dim.</summary>
    private ToolTip Tip(WeaponTrait trait, TraitState state)
    {
        var text = new TextBlock { MaxWidth = 320, TextWrapping = TextWrapping.Wrap };
        text.Inlines.Add(new Run(trait.Name) { FontWeight = FontWeights.Bold });
        if (trait.Description != "") text.Inlines.Add(new Run("\n" + trait.Description));
        foreach (string line in Says(trait.Token, state))
        {
            var said = new Run("\n" + line);
            said.SetResourceReference(TextElement.ForegroundProperty, "muted");
            text.Inlines.Add(said);
        }
        return new ToolTip { Content = text };
    }

    /// <summary>What a trait does, or why it is only an icon.</summary>
    private IEnumerable<string> Says(string name, TraitState state)
    {
        ModWeaponTrait? mine = OwnOf(name);
        if (TraitWorkings.Names.Contains(name))
        {
            string lacks = ticks.Count == 1 && effects.With(ticks[0].Weapon) is Weapon now && !effects.Workings.IsOn(name, now) ? effects.Workings.Lacks(name, now) : "";
            yield return lacks != "" ? Texts.Get(lacks) : Does(name);
        }
        else if (IsGame(name) && mine?.HasEffect != true) yield return Texts.Get(TraitWorkings.NeedsAnotherWeapon.Contains(name) ? "Weapons.Traits.NeedsAnother" : "Weapons.Traits.AsInGame");
        if (mine is { HasEffect: true }) yield return string.Join(", ", WeaponTraitPopup.LinesOf(mine, [.. abilities, .. host.KeptAbilities]));
    }

    /// <summary>The values a trait of the game's stands for, as the Weapon pane names them.</summary>
    public static string Does(string name) => Texts.Get(name switch
    {
        "MOTION" => "Weapons.Traits.Does.MOTION",
        "STAT" => "Weapons.Traits.Does.STAT",
        "KINETIC" => "Weapons.Traits.Does.KINETIC",
        "HEAT" => "Weapons.Traits.Does.HEAT",
        "TANDEM" => "Weapons.Traits.Does.TANDEM",
        "F&F" => "Weapons.Traits.Does.FireAndForget",
        "manual" or "SACLOS" or "semiAuto" => "Weapons.Traits.Does.ByHand",
        TraitWorkings.Radar => "Weapons.Traits.Does.RADAR",
        TraitWorkings.AntiRadar => "Weapons.Traits.Does.sead",
        "thermobaric" => "Weapons.Traits.Does.thermobaric",
        "CLGP" => "Weapons.Traits.Does.CLGP",
        "OTA" => "Weapons.Traits.Does.OTA",
        "napalm" => "Weapons.Traits.Does.napalm",
        TraitWorkings.SmokeShells => "Weapons.Traits.Does.smoke",
        _ => "Weapons.Traits.AsInGame",
    });

    /// <summary>Puts a cell in its column, with a gap before it.</summary>
    private static void Place(Grid cells, FrameworkElement cell, int column, double gapBefore)
    {
        cell.Margin = new Thickness(gapBefore, cell.Margin.Top, cell.Margin.Right, cell.Margin.Bottom);
        Grid.SetColumn(cell, column);
        cells.Children.Add(cell);
    }

    /// <summary>
    /// A click on a trait: ticked for all of the weapons, or unticked on all once all show it; the weapon's own that gave way to it
    /// are then back, so a second click leaves the weapon as it was.
    /// </summary>
    private void Flip(string name)
    {
        if (IsDeleted(name)) return;
        justMade = null;
        bool untick = TickedOn(name) == ticks.Count;
        foreach (TraitTicks each in ticks)
            if (untick) each.TakeBack(name, effects);
            else each.Tick(name, effects);
        ShowChanged();
    }

    /// <summary>The list again, once the ticks or the traits changed: what the weapons are with them is worked out anew.</summary>
    private void ShowChanged()
    {
        effects = host.Effects(own, abilities, ticks);
        ShowList();
    }

    // ---- closing ----

    /// <summary>
    /// Cancel or Esc: closes it without its changes, asking first when a trait or an ability was made, changed or deleted, or
    /// New or Edit Trait has something typed; ticks alone are not asked about, as in the other lists.
    /// </summary>
    private async Task Cancel()
    {
        if ((ownChanged || abilitiesChanged || NumbersChanged || beside?.IsChanged == true) && !await floating.MayDiscard()) return;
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

    /// <summary>Done: the ticks that changed, and the mod's own traits and abilities when those did.</summary>
    private void Keep()
    {
        // what New or Edit Trait beside it has is kept too; with something missing there, it says what
        if (beside?.IsChanged == true && !beside.Keep()) return;
        floating.Close();
        List<TraitTicks> changed = [.. ticks.Where((each, at) => !each.SameAs(before[at]))];
        if (changed.Count == 0 && !ownChanged && !abilitiesChanged && !NumbersChanged) return;
        Dictionary<string, string> renamed = firstName.Where(pair => pair.Key != pair.Value).ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        List<string> restored = [.. host.Own.Where(was => was.Removed && !IsDeleted(was.Name)).Select(was => was.Name)];
        keep(new Changes(changed, ownChanged ? own : null, renamed, deleted, restored, abilitiesChanged ? abilities : null) { EffectEdits = NumbersChanged ? gameAbilities.Edits : null });
    }

    // ---- the mod's own traits ----

    /// <summary>New or Edit Trait, open beside the list; null while it is closed.</summary>
    private WeaponTraitPopup? beside;

    /// <summary>Closes New or Edit Trait: the list has the keyboard again.</summary>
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

    /// <summary>The list scrolled to the trait just made, whatever the search, the filters and the folds hid.</summary>
    private void ShowMade(string name)
    {
        justMade = name;
        folded.Remove(HasEffect(name));
        search.Text = "";
        sourceChoice.SelectedIndex = 0;
        AddSources();
        ShowChanged();
        box.UpdateLayout();
        if (list.Children.OfType<FrameworkElement>().FirstOrDefault(row => row.Tag as string == name) is FrameworkElement at) at.BringIntoView();
    }

    /// <summary>
    /// New Trait (<paramref name="editing"/> null) or Edit Trait, beside this pop-up, which stays in use. One open already
    /// gives way to it, asking first when something was changed in it.
    /// </summary>
    private async Task OpenTrait(ModWeaponTrait? editing)
    {
        if (beside is not null && !await beside.MayDiscard()) return;
        CloseBeside();
        // a name the game, the mods that are on or the mod's other traits have is taken (whatever its capitals: their icons' files would be the same)
        HashSet<string> taken = new(offered.Select(trait => trait.Token).Concat(own.Concat(host.Kept).Select(trait => trait.Name)).Where(name => name != editing?.Name), StringComparer.OrdinalIgnoreCase);
        WeaponTraitPopup? popup = null;
        var made = new SpecialtyPopup.AbilityHost(host.ModName, () => abilities, ability => OpenAbility(popup!, editing, ability), ability => _ = AskDeleteAbility(popup!, ability, null), host.KeptAbilities)
        {
            Game = gameAbilities, OpenGame = ability => OpenGameAbility(popup!, editing, ability),
        };
        popup = new WeaponTraitPopup(editing, taken, host.GameIcons, (trait, chosen) =>
        {
            if (chosen is not null)
            {
                if (host.KeepPicture(chosen) is not string kept) return Texts.Get("Units.Nation.Problem.Picture");
                trait.PictureFile = kept;
            }
            Made(editing, trait);
            CloseBeside(isKept: true);
            ShowMade(trait.Name);
            return null;
        }, CloseBeside, () => CloseBeside(isKept: true), editing is null ? null : trait => _ = AskDelete(trait), made, host.ChoicesOf, editing is { EditsGame: true } ? host.Game.GetValueOrDefault(editing.Name) : null,
            host.FileOf(ticks[0].Weapon));
        beside = popup;
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>New Ability (<paramref name="ability"/> null) or Edit Ability, over New or Edit Trait; back to it after, a new ability given to the trait.</summary>
    private void OpenAbility(WeaponTraitPopup trait, ModWeaponTrait? editingTrait, ModAbility? ability)
    {
        HashSet<string> taken = [.. abilities.Concat(host.KeptAbilities).Select(each => each.Name)];
        if (ability is not null) taken.Remove(ability.Name);
        AbilityPopup? popup = null;
        void Back(string? added)
        {
            floating.CloseNested(popup!.Box);
            trait.AbilitiesChanged(added);
        }
        popup = new AbilityPopup(ability, taken, Texts.Get(editingTrait is null ? "Weapons.Trait.New.Title" : "Weapons.Trait.Edit.Title"), made =>
        {
            abilitiesChanged = true;
            int index = ability is null ? -1 : abilities.FindIndex(each => each.Name == ability.Name);
            if (index >= 0) abilities[index] = made;
            else abilities.Add(made);
            Back(ability is null ? made.AbilityName : null);
            return null;
        }, () => Back(null), ability is null ? null : each => _ = AskDeleteAbility(trait, each, () => Back(null)),
            each => host.PlaceOf(each, [.. abilities.Where(other => other.Name != each.Name), .. host.KeptAbilities]), Texts.Get("Weapons.Traits.Title"));
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>Edit Ability for one of WARNO's own, over New or Edit Trait: its numbers are kept with the pop-up's other changes.</summary>
    private void OpenGameAbility(WeaponTraitPopup trait, ModWeaponTrait? editingTrait, string ability)
    {
        if (gameAbilities.Of(ability) is not GameAbilityParts game) return;
        AbilityPopup? popup = null;
        void Back()
        {
            floating.CloseNested(popup!.Box);
            trait.AbilitiesChanged(null);
        }
        popup = new AbilityPopup(gameAbilities.Now(ability)!.Ability, new HashSet<string>(), Texts.Get(editingTrait is null ? "Weapons.Trait.New.Title" : "Weapons.Trait.Edit.Title"), made =>
        {
            gameAbilities.Keep(ability, made.TargetEffects, made.SelfEffects);
            Back();
            return null;
        }, Back, null, each => host.PlaceOf(each, []), Texts.Get("Weapons.Traits.Title"), game);
        floating.ShowNested(popup.Box, () => _ = popup.Cancel());
    }

    /// <summary>Delete Ability…: asked first, then taken out of the mod and off every trait that gives it; off the specialties once the changes are kept.</summary>
    /// <param name="closeAbility">Closes Edit Ability, when it was asked from there.</param>
    private async Task AskDeleteAbility(WeaponTraitPopup trait, ModAbility ability, Action? closeAbility)
    {
        DialogAnswer answer = await floating.Ask(Texts.Get("Weapons.Trait.Ability.Delete.Ask", ("ability", ability.Title)),
            new DialogOptions { Title = Texts.Get("Units.Ability.Delete.Title"), Icon = DialogIcon.Warning, Ok = Texts.Get("Units.Nation.Delete.Ok") });
        if (answer.Choice != DialogChoice.Ok) return;
        abilitiesChanged = true;
        abilities.RemoveAll(each => each.Name == ability.Name);
        foreach (ModWeaponTrait each in own)
        {
            string was = each.ToJson().ToJsonString();
            each.LetGoOfAbility(ability.Name);
            ownChanged |= was != each.ToJson().ToJsonString();
        }
        if (closeAbility is not null) closeAbility();
        else trait.AbilitiesChanged(null);
    }

    /// <summary>A trait made (ticked on the weapons) or changed (a new code name moves its ticks with it).</summary>
    private void Made(ModWeaponTrait? editing, ModWeaponTrait made)
    {
        ownChanged = true;
        if (editing is null)
        {
            own.Add(made);
            effects = host.Effects(own, abilities, ticks);
            foreach (TraitTicks each in ticks) each.Tick(made.Name, effects);
            Offer();
            return;
        }
        int at = own.FindIndex(each => each.Name == editing.Name);
        if (at < 0) own.Add(made);
        else own[at] = made;
        if (made.Name != editing.Name)
        {
            if (firstName.Remove(editing.Name, out string? first)) firstName[made.Name] = first;
            foreach (TraitTicks each in ticks) each.Rename(editing.Name, made.Name);
        }
        Offer();
    }

    /// <summary>Delete Trait…: asked first, then taken out of the list and off the weapons.</summary>
    private async Task AskDelete(ModWeaponTrait trait)
    {
        // weapons the mod does not take it off still have it, and the game closes when its Armory is opened while any weapon has one not in its list
        int still = trait.EditsGame ? host.StillHave(trait.Name) : 0;
        CheckBox? takeOff = null;
        if (still > 0)
        {
            takeOff = new CheckBox { IsChecked = true, Content = Texts.Count("Weapons.Trait.Delete.TakeOff", still), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(43, 0, 0, 0) };
            takeOff.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
        }
        string ask = Texts.Get("Weapons.Trait.Delete.Ask", ("trait", trait.Title));
        DialogAnswer answer = await floating.Ask(still > 0 ? ask + "\n\n" + Texts.Count("Weapons.Trait.Delete.Still", still) : ask, new DialogOptions
        {
            Title = Texts.Get("Weapons.Trait.Delete.Title"),
            Icon = still > 0 ? DialogIcon.Error : DialogIcon.Warning,
            Ok = Texts.Get("Units.Nation.Delete.Ok"),
            Extra = takeOff,
        });
        if (answer.Choice != DialogChoice.Ok) return;
        if (beside?.Editing?.Name == trait.Name) CloseBeside();
        Delete(trait, takeOff?.IsChecked != false);
        ShowChanged();
    }

    private void Delete(ModWeaponTrait trait, bool fromOthers)
    {
        ownChanged = true;
        List<TraitTicks> had = [.. ticks.Where(each => each.Shows(trait.Name))];
        if (!trait.EditsGame)
        {
            foreach (TraitTicks each in ticks) each.Untick(trait.Name);
            own.RemoveAll(each => each.Name == trait.Name);
            if (firstName.Remove(trait.Name, out string? first)) deleted[first] = true;
            Offer();
            return;
        }
        // a game one stays in the mod, as deleted: its rules take it out of the game's list. What the game gave a weapon with it stays the weapon's
        foreach (TraitTicks each in had) each.TakeIconOff(trait.Name);
        tookTickOff[trait.Name] = had;
        ModWeaponTrait gone = trait.Copy();
        gone.Removed = true;
        int at = own.FindIndex(each => each.Name == trait.Name);
        if (at < 0) own.Add(gone);
        else own[at] = gone;
        deleted[trait.Name] = fromOthers;
        Offer();
    }

    /// <summary>
    /// Restore: a deleted game trait is back in the list, and on the weapons Delete took it off, with the mod's changes to it
    /// if it had any; a changed one is as the game has it again.
    /// </summary>
    private async Task Restore(string name)
    {
        if (OwnOf(name) is not ModWeaponTrait mine) return;
        // its Edit Trait, open beside the list, has what is let go of here
        if (beside?.Editing?.Name == name)
        {
            if (!await beside.MayDiscard()) return;
            CloseBeside();
        }
        ownChanged = true;
        if (mine.Removed)
        {
            deleted.Remove(name);
            HashSet<string> off = [.. mine.TakenFrom ?? []];
            foreach (TraitTicks each in tookTickOff.Remove(name, out List<TraitTicks>? had) ? had : ticks.Where(each => off.Contains(each.Weapon))) each.GiveIconBack(name);
        }
        if (mine.Removed && !mine.IsAsGame)
        {
            ModWeaponTrait back = mine.Copy();
            (back.Removed, back.TakenFrom) = (false, null);
            own[own.IndexOf(mine)] = back;
        }
        else own.Remove(mine);
        Offer();
        ShowChanged();
    }
}
