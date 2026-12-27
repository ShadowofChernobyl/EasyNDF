using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Battlegroups sub-tab: the chosen division's Official Battlegroup in the centre (<see cref="BattlegroupView"/>),
/// its name in the heading with a link back to its division, and the Unit pane at the right for the card clicked. Its
/// changes go through <see cref="ChangeDivisions"/>, as every division change does: saved in the open mod's Divisions
/// preset, refused when Decks.ndf or DeckPacks.ndf is not on the Files tab.
/// </summary>
public partial class UnitsPage : IBattlegroupEditing
{
    /// <summary>How many tiles a battlegroup's rows had across when they were last made.</summary>
    private int battlegroupColumns;

    /// <summary>Draws the chosen division's battlegroup, as many tiles across as fit.</summary>
    private void DrawBattlegroup()
    {
        if (chosenDivision is null) return;
        battlegroupColumns = CardRowView.ColumnsFor(RoomIn(BattlegroupScroller));
        bool hasPlace = chosenDivision.Battlegroup is not null || IsNewInMod(chosenDivision);
        BattlegroupContent.Content = BattlegroupView.Build(WithTabRows(chosenDivision), unitsByDescriptor, Game, selection, battlegroupColumns, this,
            (button, type) => _ = OpenAddCard(type),
            foldedBattlegroupCategories, BattlegroupFoldClicked, hasPlace, cardsTried, WhyChosen, TabsShown());
        KeepBattlegroupTilesSoon();
    }

    /// <summary>The categories folded away in the Battlegroups view, by code; kept apart from the Divisions view's.</summary>
    private readonly HashSet<string> foldedBattlegroupCategories = [];

    /// <summary>A category's fold button clicked: its cards fold away or come back.</summary>
    private void BattlegroupFoldClicked(string factory)
    {
        if (!foldedBattlegroupCategories.Remove(factory)) foldedBattlegroupCategories.Add(factory);
        DrawBattlegroup();
    }

    /// <summary>The view was resized: the rows are made again when a different number of tiles fits across.</summary>
    private void BattlegroupResized(object sender, SizeChangedEventArgs e)
    {
        if (!ShowsBattlegroup || drawIsWaiting || Controls.LayoutDrag.IsUnderWay || CardRowView.ColumnsFor(RoomIn(BattlegroupScroller)) == battlegroupColumns) return;
        DrawBattlegroup();
    }

    /// <summary>The units of the battlegroup's cards, row by row, as they are on screen, for Shift+Click and Ctrl+A.</summary>
    private List<Unit> BattlegroupTilesInOrder()
    {
        var units = new List<Unit>();
        if (BattlegroupContent.Content is not StackPanel rows) return units;
        foreach (UniformGrid tiles in rows.Children.OfType<UniformGrid>())
            units.AddRange(tiles.Children.OfType<UIElement>().Select(BattlegroupView.TileIn).OfType<UnitTile>().Select(tile => tile.Unit));
        return units;
    }

    /// <summary>How many cards the battlegroup has, for the foot of the tab.</summary>
    private string BattlegroupCountText() => Texts.Count("Divisions.Battlegroup.CardCount", chosenDivision?.Battlegroup?.Cards.Count ?? 0);

    /// <summary>
    /// The heading on the Battlegroups sub-tab: the battlegroup's name (made from the division's when it has none
    /// yet), then "of 3RD ARMORED", a link that opens the division on the Divisions sub-tab.
    /// </summary>
    private void ShowBattlegroupTitle(Division division)
    {
        TitleText.Inlines.Clear();
        TitleText.Inlines.Add(new Run(BattlegroupName(division)));
        ShowBattlegroupChanges(division);
        SummaryText.Inlines.Clear();
        var link = new Hyperlink(new Run(division.Name)) { Style = (Style)FindResource("CrumbLink"), ToolTip = Texts.Get("Divisions.Battlegroup.Of.Tip") };
        link.Click += (_, _) => ShowDivisionOfBattlegroup();
        string words = Texts.Get("Divisions.Battlegroup.Of", ("division", "\u0001"));
        // the words around the division's name, which is the link
        string[] parts = words.Split('\u0001');
        SummaryText.Inlines.Add(new Run(parts[0]));
        SummaryText.Inlines.Add(link);
        if (parts.Length > 1) SummaryText.Inlines.Add(new Run(parts[1]));
    }

    /// <summary>
    /// Back to the Game's shows for a game division's battlegroup the mod changed, and ⚙ Generation Settings… for a
    /// generated division's; the title's tooltip says what the game's has.
    /// </summary>
    private void ShowBattlegroupChanges(Division division)
    {
        ModDivision? entry = DivisionChanges.EntryOf(OpenMod, division.Descriptor);
        bool changed = entry is { IsNew: false } && (entry.BattlegroupCards is not null || entry.BattlegroupName != "");
        RevertBattlegroupButton.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
        GenerationSettingsButton.Visibility = EntryShown(division.Descriptor) is { IsGenerated: true } ? Visibility.Visible : Visibility.Collapsed;
        Division? game = GameDivisions.FirstOrDefault(each => each.Descriptor == division.Descriptor);
        // the whole name first, as the title is cut short in a narrow window; with no change, the name alone when cut (TrimmedTip)
        if (changed && game?.Battlegroup is Battlegroup before)
            TitleText.ToolTip = BattlegroupName(division) + "\n"
                + Texts.Get("Divisions.Battlegroup.Changed.Tip", ("mod", OpenMod.Name), ("cards", Texts.Count("Divisions.Battlegroup.CardCount", before.Cards.Count)));
        else TitleText.ClearValue(ToolTipProperty);
    }

    /// <summary>Back to the Game's: asked first, the mod's changes to the battlegroup are taken back.</summary>
    private async void RevertBattlegroupClicked(object sender, RoutedEventArgs e)
    {
        if (chosenDivision is not Division division) return;
        string ask = Texts.Get("Divisions.Battlegroup.Revert.Ask", ("battlegroup", BattlegroupName(division)), ("mod", OpenMod.Name));
        if (!await MainView.Of(this).Messages.Confirm(ask, Texts.Get("Divisions.Battlegroup.Revert.Do"), DialogIcon.Warning)) return;
        string descriptor = division.Descriptor;
        ChangeDivisions(mod => DivisionChanges.ChangeDetails(mod, GameDivisions, descriptor, entry =>
        {
            entry.BattlegroupCards = null;
            entry.BattlegroupName = "";
        }), division: descriptor);
    }

    // ---- the battlegroup's changes ----

    /// <summary>A row's +: Add a Card for its type, once the battlegroup is one whose cards are changed by hand.</summary>
    private async Task OpenAddCard(string type)
    {
        if (chosenDivision is not Division division) return;
        if (QuestionBeforeChange(division) is not null)
        {
            string descriptor = division.Descriptor;
            if (!await MayMakeByHand(division)
                || !ChangeDivisions(mod => DivisionChanges.MakeBattlegroupByHand(mod, GameDivisions, descriptor, Rosters), division: descriptor)) return;
        }
        MainView.Of(this).AddCard.Open(type, () => chosenDivision, unitsByDescriptor, ((IUnitActions)this).IsFirstSide, Game, this);
    }

    /// <summary>
    /// What is asked before a battlegroup's cards are changed by hand, and the button that says yes: a generated one's
    /// cards are chosen again at each export, so a change by hand would be lost; a disabled one shows no cards, so a
    /// change would go unseen. Null for one whose cards are changed by hand already.
    /// </summary>
    private (string Question, string Yes)? QuestionBeforeChange(Division division)
    {
        ModDivision? entry = EntryShown(division.Descriptor);
        bool off = entry is { BattlegroupOff: true };
        if (entry is { BattlegroupGeneration: not null } || division.Battlegroup?.Generated is not null)
            return (Texts.Get(off ? "Divisions.Battlegroup.Generation.MakeFixedAsk.Off" : "Divisions.Battlegroup.Generation.MakeFixedAsk"), Texts.Get("Divisions.Battlegroup.Generation.MakeFixed"));
        return off ? (Texts.Get("Divisions.Battlegroup.EnableAsk"), Texts.Get("Divisions.Menu.Battlegroup.Enable")) : null;
    }

    /// <summary>Asks the question <see cref="QuestionBeforeChange"/> gives for a battlegroup.</summary>
    private async Task<bool> MayMakeByHand(Division division) =>
        QuestionBeforeChange(division) is not (string question, string yes) || await MainView.Of(this).Messages.Confirm(question, yes, DialogIcon.Warning);

    /// <inheritdoc/>
    public bool AddCard(BattlegroupCard card) => ChangeCards(cards =>
    {
        // after the last card of its type, so its row keeps together; at the end when it is the first
        string? type = TypeOfUnit(card.Unit);
        int last = cards.FindLastIndex(each => TypeOfUnit(each.Unit) == type);
        cards.Insert(last < 0 ? cards.Count : last + 1, card);
    });

    /// <inheritdoc/>
    public bool ChangeCard(int place, BattlegroupCard card) => ChangeCards(cards =>
    {
        if (place >= 0 && place < cards.Count) cards[place] = card;
    });

    /// <inheritdoc/>
    public bool TakeOutCard(int place) => ChangeCards(cards =>
    {
        if (place >= 0 && place < cards.Count) cards.RemoveAt(place);
    });

    /// <summary>The place of the card pressed last, by either mouse button: the one the Delete key takes out.</summary>
    private int? cardPressed;

    /// <summary>A press on the battlegroup's view: a card's place is kept for the Delete key.</summary>
    private void BattlegroupPressed(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject pressed && BattlegroupView.PlaceOf(pressed) is int place) cardPressed = place;
    }

    /// <summary>
    /// The Delete key on this sub-tab: takes the selected units' cards out of the battlegroup
    /// (<see cref="Battlegroup.PlacesSelected"/>), as a card's × does, in one change. The division keeps the units.
    /// </summary>
    /// <returns>Whether the units selected have cards here.</returns>
    private bool TakeOutSelectedCards()
    {
        HashSet<string> selected = [.. selection.All.Select(unit => unit.Descriptor)];
        IReadOnlyList<int> places = Battlegroup.PlacesSelected(chosenDivision?.Battlegroup?.Cards ?? [], selected, cardPressed);
        if (places.Count == 0) return false;
        ChangeCards(cards =>
        {
            foreach (int place in places.OrderDescending()) cards.RemoveAt(place);
        });
        return true;
    }

    /// <inheritdoc/>
    public bool MoveCard(int from, int to) => ChangeCards(cards =>
    {
        if (from < 0 || from >= cards.Count || to < 0 || to >= cards.Count || from == to) return;
        BattlegroupCard moved = cards[from];
        cards.RemoveAt(from);
        cards.Insert(to, moved);
    });

    /// <summary>
    /// Changes the chosen division's battlegroup: its cards as they are now, changed by <paramref name="change"/>, kept
    /// in the mod (a game division's own cards given back let the change go). Returns whether it was saved; a generated
    /// battlegroup is asked about first (<see cref="ChangeCardsOnceByHand"/>), and is not saved yet.
    /// </summary>
    private bool ChangeCards(Action<List<BattlegroupCard>> change)
    {
        if (chosenDivision is not Division division) return false;
        if (QuestionBeforeChange(division) is not null)
        {
            _ = ChangeCardsOnceByHand(division, change);
            return false;
        }
        List<BattlegroupCard> cards = [.. division.Battlegroup?.Cards ?? []];
        change(cards);
        string descriptor = division.Descriptor;
        return ChangeDivisions(mod => DivisionChanges.ChangeDetails(mod, GameDivisions, descriptor, entry => entry.BattlegroupCards = [.. cards]), division: descriptor);
    }

    /// <summary>A change to a generated battlegroup's cards: once the user says so, it is made fixed with the cards it has, and changed, as one change.</summary>
    private async Task ChangeCardsOnceByHand(Division division, Action<List<BattlegroupCard>> change)
    {
        if (!await MayMakeByHand(division)) return;
        string descriptor = division.Descriptor;
        ChangeDivisions(mod =>
        {
            DivisionChanges.MakeBattlegroupByHand(mod, GameDivisions, descriptor, Rosters);
            DivisionChanges.ChangeDetails(mod, GameDivisions, descriptor, entry =>
            {
                List<BattlegroupCard> cards = [.. entry.BattlegroupCards ?? []];
                change(cards);
                entry.BattlegroupCards = cards;
            });
        }, division: descriptor);
    }

    /// <summary>A unit's type (its factory, "Tanks"); null for a unit the source does not have.</summary>
    private string? TypeOfUnit(string unit) => unitsByDescriptor.GetValueOrDefault(unit)?.Factory;

    /// <summary>A division's battlegroup's name: its own, or, for one with none yet, one made from the division's.</summary>
    private static string BattlegroupName(Division division) =>
        division.Battlegroup is { Name: { Length: > 0 } name } ? name : Texts.Get("Divisions.Battlegroup.DefaultName", ("division", division.Name));
}
