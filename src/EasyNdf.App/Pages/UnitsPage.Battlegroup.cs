using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.Data;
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
        battlegroupDrawnOf = OpenMod;
        battlegroupColumns = CardRowView.ColumnsFor(RoomIn(BattlegroupScroller));
        if (onlyCardsChange && cardsTried.Count == 0 && BattlegroupContent.Content is StackPanel drawn
            && BattlegroupView.Update(drawn, WithTabRows(chosenDivision), unitsByDescriptor, Game, selection, battlegroupColumns, this,
                (button, type) => _ = OpenAddCard(type), foldedBattlegroupCategories, BattlegroupFoldClicked, TabsShown()))
        {
            KeepBattlegroupTilesSoon();
            return;
        }
        bool hasPlace = chosenDivision.Battlegroup is not null || IsNewInMod(chosenDivision);
        BattlegroupContent.Content = BattlegroupView.Build(WithTabRows(chosenDivision), unitsByDescriptor, Game, selection, battlegroupColumns, this,
            (button, type) => _ = OpenAddCard(type),
            foldedBattlegroupCategories, BattlegroupFoldClicked, hasPlace, cardsTried, WhyChosen, TabsShown());
        KeepBattlegroupTilesSoon();
    }

    /// <summary>
    /// While a change to nothing but the battlegroup's cards is made (<see cref="ChangeCards"/>), and its view was up to
    /// date before it: the view is then brought up to date in place (<see cref="BattlegroupView.Update"/>).
    /// </summary>
    private bool onlyCardsChange;

    /// <summary>The mod the battlegroup's view was drawn for: Undo puts another in its place, and leaves this one as it was.</summary>
    private Mod? battlegroupDrawnOf;

    /// <summary>Whether all a change to cards leaves as it is was up to date just now: the view, the division list and what is counted from the divisions.</summary>
    private bool IsBattlegroupUpToDate => !drawIsWaiting && battlegroupDrawnFor == DrawnForNow()
        && ReferenceEquals(divisionListOf?.Item1, divisions) && ReferenceEquals(unitDivisions?.From, divisions);

    /// <summary>Whether two states of a mod differ, in all the Armory shows, in nothing but the cards of battlegroups.</summary>
    private static bool DifferOnlyInCards(Mod one, Mod other)
    {
        static string Told(Mod mod)
        {
            var text = new System.Text.StringBuilder(mod.Name).Append('|').Append(mod.Game.Id).Append('|').AppendJoin(',', mod.TabOrder ?? []);
            foreach (ModDivision division in mod.Divisions)
            {
                System.Text.Json.Nodes.JsonObject json = division.ToJson();
                // whether there are cards of its own at all is told: without, the game's are shown
                if (json["Battlegroup"] is System.Text.Json.Nodes.JsonObject battlegroup && battlegroup.ContainsKey("Cards")) battlegroup["Cards"] = true;
                text.Append('\n').Append(json.ToJsonString());
            }
            foreach (ModTab tab in mod.Tabs) text.Append('\n').Append(tab.ToJson().ToJsonString());
            foreach (ModNation nation in mod.Nations) text.Append('\n').Append(nation.ToJson().ToJsonString());
            return text.ToString();
        }
        return Told(one) == Told(other);
    }

    /// <summary>The categories folded away in the Battlegroups view, by code; kept apart from the Divisions view's.</summary>
    private readonly HashSet<string> foldedBattlegroupCategories = [];

    /// <summary>A category's fold button clicked: its cards fold away or come back.</summary>
    private void BattlegroupFoldClicked(string factory)
    {
        if (RulesPage.IsForEveryFolder)
        {
            FoldWholeBattlegroup(!foldedBattlegroupCategories.Contains(factory));
            return;
        }
        if (!foldedBattlegroupCategories.Remove(factory)) foldedBattlegroupCategories.Add(factory);
        DrawBattlegroup();
        // as for a division's categories
        selection.KeepOnly(UnitsInOrder());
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
        onlyCardsChange = IsBattlegroupUpToDate;
        try { return ChangeDivisions(mod => DivisionChanges.ChangeDetails(mod, GameDivisions, descriptor, entry => entry.BattlegroupCards = [.. cards], MadeBefore(descriptor)), division: descriptor); }
        finally { onlyCardsChange = false; }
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
            }, MadeBefore(descriptor));
        }, division: descriptor);
    }

    // ---- the cards that go with a change to the division ----

    /// <summary>
    /// A change to a division, made with what follows from it for its Official Battlegroup: the cards it leaves no place for
    /// are taken out (<see cref="BattlegroupFit"/>), as WARNO's generation stops on them. One change, so Undo puts both back.
    /// </summary>
    /// <returns>What is said of the cards taken out; "" for none.</returns>
    private string ChangeWithItsCards(Mod mod, Action<Mod> change, string division)
    {
        Division? Shown() => DivisionChanges.ApplyTo(division, DivisionsBeforeArmoryChanges, mod, Rosters, GameDivisions, DivisionCopies);
        Division? before = Shown();
        change(mod);
        if (before is null || Shown() is not Division after || BattlegroupFit.NoLongerFitting(before, after, TypeOfUnit) is not { Count: > 0 } gone) return "";
        var taken = new CardsTakenOut(after, gone);
        TakeOut(mod, taken, MadeBefore(division));
        return CardsGoneText([taken], TypeOfUnit, isNamed: false);
    }

    /// <summary>
    /// What a change to units' tabs, to the tabs' cost rows or to several divisions leaves no place for in any Official Battlegroup
    /// is taken out (<see cref="BattlegroupFit"/>): of units moved, their own cards before any other unit's. In the same change,
    /// so Undo puts all of it back.
    /// </summary>
    /// <param name="before">The mod as it was before the change.</param>
    /// <param name="mod">The mod with the change made.</param>
    /// <param name="isShown">Whether the Armory shows the mod's changes: the open mod or its copy, not another one open on the Mods tab.</param>
    /// <returns>The cards taken out, and what is said of them; none and "" when every card still has its place.</returns>
    private (IReadOnlyList<CardsTakenOut> Taken, string Said) TakeOutCardsWithoutPlace(Mod before, Mod mod, bool isShown = true)
    {
        Dictionary<string, string> gameTabs = GameUnits.GroupBy(unit => unit.Descriptor).ToDictionary(group => group.Key, group => group.First().Factory, StringComparer.Ordinal);
        Dictionary<string, string> tabsBefore = TabsGivenBy(before), tabsNow = TabsGivenBy(mod);
        string? TabBefore(string unit) => isShown ? TypeOfUnit(unit) : tabsBefore.GetValueOrDefault(unit) ?? gameTabs.GetValueOrDefault(unit);
        string? TabNow(string unit) =>
            tabsNow.GetValueOrDefault(unit) == tabsBefore.GetValueOrDefault(unit) ? TabBefore(unit) : tabsNow.GetValueOrDefault(unit) ?? gameTabs.GetValueOrDefault(unit);
        Dictionary<string, Division> divisionsBefore = WithBattlegroups(before, TabBefore, isShown).ToDictionary(division => division.Descriptor, StringComparer.Ordinal);
        var taken = new List<CardsTakenOut>();
        foreach (Division after in WithBattlegroups(mod, TabNow, isShown))
        {
            if (!divisionsBefore.TryGetValue(after.Descriptor, out Division? was) || BattlegroupFit.NoLongerFitting(was, after, TabNow, TabBefore) is not { Count: > 0 } gone) continue;
            taken.Add(new CardsTakenOut(after, gone));
            TakeOut(mod, taken[^1], isShown ? MadeBefore(after.Descriptor) : null);
        }
        return (taken, taken.Count == 0 ? "" : CardsGoneText(taken, TabNow, isNamed: true));
    }

    /// <summary>Whether a change puts units in other tabs or changes the tabs' cost rows, which every battlegroup goes by.</summary>
    private static bool ChangesTabs(Mod before, Mod after)
    {
        static IEnumerable<string> Rows(Mod mod) => mod.Tabs.Select(tab => tab.Factory + System.Text.Json.JsonSerializer.Serialize(tab.Slots) + System.Text.Json.JsonSerializer.Serialize(tab.SlotsFor));
        static IEnumerable<(string, string)> Moved(Mod mod) => mod.UnitEdits.Where(edit => edit.Factory is not null).Select(edit => (edit.Descriptor, edit.Factory!)).Order();
        // a unit the mod makes or deletes is no move: a new one is on no card, and a deleted one's cards are gone with it
        return !Moved(before).SequenceEqual(Moved(after)) || !Rows(before).SequenceEqual(Rows(after))
            || after.Units.Any(unit => before.Units.Find(each => each.Descriptor == unit.Descriptor) is ModUnit was && was.Factory != unit.Factory);
    }

    /// <summary>The tabs a mod puts units in: its own units', and those of the game's it moves.</summary>
    private static Dictionary<string, string> TabsGivenBy(Mod mod)
    {
        var tabs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (UnitEdit edit in mod.UnitEdits)
            if (edit.Factory is string tab) tabs[edit.Descriptor] = tab;
        foreach (ModUnit added in mod.Units) tabs[added.Descriptor] = added.Factory;
        return tabs;
    }

    /// <summary>The divisions a mod can change whose Official Battlegroup has cards of its own, as they are with its changes and its tabs' cost rows.</summary>
    private List<Division> WithBattlegroups(Mod mod, Func<string, string?> tabOf, bool isShown)
    {
        HashSet<string> its = [.. GameDivisions.Select(division => division.Descriptor), .. mod.Divisions.Select(entry => entry.Descriptor)];
        return [.. DivisionChanges.Apply(isShown ? DivisionsBeforeArmoryChanges : GameDivisions, mod, Rosters, GameDivisions, isShown ? DivisionCopies : null)
            .Where(division => division.Battlegroup is { Generated: null, Cards.Count: > 0 } && its.Contains(division.Descriptor))
            .Select(division => WithTabRows(division, mod, tabOf))];
    }

    /// <summary>Takes cards out of a division's Official Battlegroup, in a mod.</summary>
    /// <param name="madeBefore">The division as the mod's other rules make it (<see cref="MadeBefore(string)"/>); null for a mod the Armory doesn't show.</param>
    private void TakeOut(Mod mod, CardsTakenOut taken, Division? madeBefore)
    {
        HashSet<int> places = [.. taken.Gone.Select(card => card.Place)];
        DivisionChanges.ChangeDetails(mod, GameDivisions, taken.Division.Descriptor, entry => entry.BattlegroupCards = [.. taken.Division.Battlegroup!.Cards.Where((_, place) => !places.Contains(place))], madeBefore);
    }

    /// <summary>The cards a change takes out of a division's Official Battlegroup.</summary>
    /// <param name="Division">The division after the change, with all of its battlegroup's cards.</param>
    private sealed record CardsTakenOut(Division Division, IReadOnlyList<BattlegroupCardGone> Gone);

    /// <summary>The most names in a list of <see cref="CardsGoneText"/>; the rest are counted ("and 4 more").</summary>
    private const int CardsGoneNamed = 3;

    /// <summary>
    /// "KONKURS was taken out of the battlegroup. It is no longer in the division."; of a unit with several cards, how many
    /// went: "1 of 2 KONKURS". Cards that go for different reasons are said one reason after the other. Of several
    /// battlegroups only the units and the divisions are named, and the reason when it is the same for all.
    /// </summary>
    /// <param name="tabOf">The tab each unit is in now.</param>
    /// <param name="isNamed">Whether the division is named: when it need not be the one looked at.</param>
    private string CardsGoneText(IReadOnlyList<CardsTakenOut> taken, Func<string, string?> tabOf, bool isNamed)
    {
        static string Named(IReadOnlyList<string> names)
        {
            string first = string.Join(", ", names.Take(CardsGoneNamed));
            return names.Count <= CardsGoneNamed ? first : Texts.Get("Files.Conflicts.NamesAndMore", ("names", first), ("count", Texts.Number(names.Count - CardsGoneNamed)));
        }

        // Chinese and Japanese put no space between sentences
        static string Joined(string first, string second) => first.EndsWith('。') ? first + second : first + " " + second;

        // no room in one tab, which is then named
        string? TabWithoutRoom(IEnumerable<BattlegroupCardGone> gone) =>
            gone.Select(card => tabOf(card.Unit)).Distinct().ToList() is [string tab] && gone.All(card => card.Reason == BattlegroupCardReason.NoRoom) ? UnitNames.Factory(tab) : null;

        if (taken.Count > 1)
        {
            List<BattlegroupCardGone> all = [.. taken.SelectMany(each => each.Gone)];
            string said = Texts.Get("Divisions.Battlegroup.Gone.OfSeveral", ("units", Named([.. all.Select(card => UnitNameOf(card.Unit)).Distinct()])),
                ("count", Texts.Number(taken.Count)), ("divisions", Named([.. taken.Select(each => each.Division.Name)])));
            return TabWithoutRoom(all) is string full ? Joined(said, Texts.Count("Divisions.Battlegroup.Gone.Why.RoomIn", 2, ("tab", full))) : said;
        }
        (Division division, IReadOnlyList<BattlegroupCardGone> goneHere) = taken[0];
        IReadOnlyList<BattlegroupCard> cards = division.Battlegroup!.Cards;
        return goneHere.GroupBy(card => card.Reason).OrderBy(reason => reason.Key).Select(reason =>
        {
            int count = reason.Count() == 1 ? 1 : 2;
            string units = Named([.. reason.GroupBy(card => card.Unit).Select(unit => (Name: UnitNameOf(unit.Key), Gone: unit.Count(), Had: cards.Count(card => card.Unit == unit.Key)))
                .Select(unit => unit.Had == 1 ? unit.Name : Texts.Get("Divisions.Battlegroup.Gone.Some", ("gone", Texts.Number(unit.Gone)), ("had", Texts.Number(unit.Had)), ("unit", unit.Name)))]);
            string said = isNamed ? Texts.Count("Divisions.Battlegroup.Gone.Of", count, ("units", units), ("division", division.Name)) : Texts.Count("Divisions.Battlegroup.Gone", count, ("units", units));
            string why = reason.Key switch
            {
                BattlegroupCardReason.UnitGone => Texts.Count("Divisions.Battlegroup.Gone.Why.Unit", count),
                BattlegroupCardReason.TransportGone => Texts.Count("Divisions.Battlegroup.Gone.Why.Transport", count),
                BattlegroupCardReason.NeedsTransport => Texts.Count("Divisions.Battlegroup.Gone.Why.NeedsTransport", count),
                BattlegroupCardReason.VeterancyGone => Texts.Count("Divisions.Battlegroup.Gone.Why.Veterancy", count),
                _ when isNamed && TabWithoutRoom(reason) is string full => Texts.Count("Divisions.Battlegroup.Gone.Why.RoomIn", count, ("tab", full)),
                _ => Texts.Count("Divisions.Battlegroup.Gone.Why.Room", count),
            };
            return Joined(said, why);
        }).Aggregate(Joined);
    }

    /// <summary>A unit's type (its factory, "Tanks"); null for a unit the source does not have.</summary>
    private string? TypeOfUnit(string unit) => unitsByDescriptor.GetValueOrDefault(unit)?.Factory;

    /// <summary>A division's battlegroup's name: its own, or, for one with none yet, one made from the division's.</summary>
    private static string BattlegroupName(Division division) =>
        division.Battlegroup is { Name: { Length: > 0 } name } ? name : Texts.Get("Divisions.Battlegroup.DefaultName", ("division", division.Name));
}
