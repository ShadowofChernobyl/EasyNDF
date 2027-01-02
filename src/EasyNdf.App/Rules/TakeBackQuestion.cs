using System.Text.Json.Nodes;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.App.Weapons;
using EasyNdf.Data;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Rules;

/// <summary>
/// The question before rules the Armory made are deleted: which change in the Armory they come from, what Delete does, and
/// what goes with it. Up to three units, values or weapons are named in its text; more are listed under it, in a list that
/// scrolls, so the pop-up stays as large as for a few. For several rules of more than one thing it lists the changes, each
/// with its units folded under it. A rule that can't go alone says when it goes away, and has no Delete.
/// </summary>
public sealed class TakeBackQuestion
{
    /// <summary>The most names or values written in the text.</summary>
    private const int MostNamed = 3;

    private readonly ArmoryTakeBack plan;
    private readonly Mod mod;
    private readonly UnitCatalog game;
    private readonly List<JsonNode?> rules;
    private readonly Dictionary<string, Unit> units;
    private readonly Dictionary<string, Weapon> weapons;

    /// <summary>What it says: where the rules come from, then what Delete does; the second is empty when the first says it all.</summary>
    public string Text { get; }

    /// <inheritdoc cref="Text"/>
    public string Then { get; private set; } = "";

    /// <summary>What is listed under it; empty for no list.</summary>
    public IReadOnlyList<ListedRow> Rows { get; private set; } = [];

    /// <summary>Whether deleting takes the rules away.</summary>
    public bool CanDelete { get; private set; } = true;

    /// <summary>What Show in Armory shows: the unit, weapon or division the rule comes from; null for no such button.</summary>
    public ArmorySubject? Shows { get; private set; }

    /// <param name="plan">What deleting them takes back.</param>
    /// <param name="picked">The Armory's rules to be deleted.</param>
    /// <param name="others">How many rules of the user's own are deleted with them.</param>
    /// <param name="mod">The mod they are in.</param>
    /// <param name="game">The game's units and weapons, before the mod's changes.</param>
    public TakeBackQuestion(ArmoryTakeBack plan, IReadOnlyList<JsonNode?> picked, int others, Mod mod, UnitCatalog game)
    {
        this.plan = plan;
        this.mod = mod;
        this.game = game;
        rules = [.. picked.Where(ArmoryTakeBack.IsRule)];
        units = ByName(game.Units, unit => unit.Descriptor);
        weapons = ByName(game.Weapons ?? [], weapon => weapon.Descriptor);
        List<ArmorySubject> subjects = [.. rules.Select(ArmoryTakeBack.SubjectOf).OfType<ArmorySubject>().Distinct()];
        if (plan.IsNothing(rules.Count))
        {
            CanDelete = false;
            Shows = subjects.Count == 1 ? subjects[0] : null;
            Text = WhyItStays();
            return;
        }
        Text = plan.Changes.Count == 1 && subjects.Count <= 1 ? OfOne(plan.Changes[0], subjects.FirstOrDefault()) : OfSeveral();
        if (plan.Staying.Count > 0) AddToThen(Texts.Count("Rules.TakeBack.Stay", plan.Staying.Count));
        if (others > 0) AddToThen(Texts.Count("Rules.TakeBack.Others", others));
    }

    private static Dictionary<string, T> ByName<T>(IEnumerable<T> all, Func<T, string> nameOf)
    {
        var found = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (T each in all) found.TryAdd(nameOf(each), each);
        return found;
    }

    /// <summary>A sentence more; before the one that ends with the list's colon, which stays the last.</summary>
    private void AddToThen(string sentence) => Then = Rows.Count > 0 ? Joined(sentence, Then) : Joined(Then, sentence);

    /// <summary>Sentences one after the other; Chinese and Japanese put no space between them.</summary>
    private static string Joined(params IEnumerable<string> sentences) =>
        sentences.Where(sentence => sentence != "").Aggregate("", (all, sentence) => all == "" || all[^1] is '。' or '：' ? all + sentence : all + " " + sentence);

    // ---- one change ----

    /// <summary>Rules for one thing, from one change: why it has them, when the change was made to something else, and what goes with it.</summary>
    private string OfOne(ArmoryChange change, ArmorySubject? subject)
    {
        string name = NameOf(change);
        bool isOwn = subject is null || subject.Name == change.Name;
        Shows = change.Kind == ArmoryChangeKind.TraitOnWeapon ? new(ArmorySubjectKind.Weapon, change.Name) : subject;
        string does = change.Kind switch
        {
            ArmoryChangeKind.TraitOnWeapon => Texts.Get("Rules.TakeBack.Does.TraitOnWeapon"),
            ArmoryChangeKind.Unit or ArmoryChangeKind.Weapon or ArmoryChangeKind.Effects => AsGame(name),
            ArmoryChangeKind.Specialty or ArmoryChangeKind.WeaponTrait when !IsOwn(change) => AsGame(name),
            ArmoryChangeKind.Battlegroup => Texts.Get("Rules.TakeBack.Does.Battlegroup", ("name", name)),
            ArmoryChangeKind.Division or ArmoryChangeKind.Tab or ArmoryChangeKind.TabOrder or ArmoryChangeKind.DeckNumber => Texts.Get("Rules.TakeBack.Does.Change"),
            _ => Texts.Get("Rules.TakeBack.Does.Removed", ("name", name)),
        };
        string goes = GoesWith(change);
        // the change was made to the unit or weapon itself: what changes back of it, then what goes with it
        if (isOwn)
        {
            if (change.Kind is ArmoryChangeKind.Unit or ArmoryChangeKind.Weapon) Then = WithValues(change, name, goes);
            else Then = change.Kind is ArmoryChangeKind.Division or ArmoryChangeKind.Tab or ArmoryChangeKind.TabOrder or ArmoryChangeKind.DeckNumber ? LineOf(change) : goes;
            return does;
        }
        Then = Joined(does, goes);
        string who = NameOf(subject!);
        return change.Kind switch
        {
            ArmoryChangeKind.TraitOnWeapon => Texts.Get("Rules.TakeBack.Why.TraitOnWeapon", ("name", who), ("weapon", name), ("trait", TraitName(change.Part))),
            ArmoryChangeKind.Specialty => Texts.Get(ModSpecialty.Of(mod, change.Name) is { Removed: true } ? "Rules.TakeBack.Why.SpecialtyDeleted" : "Rules.TakeBack.Why.SpecialtyChanged", ("name", who), ("specialty", name)),
            _ => Texts.Get(ModWeaponTrait.Of(mod, change.Name) is { Removed: true } ? "Rules.TakeBack.Why.TraitDeleted" : "Rules.TakeBack.Why.TraitChanged", ("name", who), ("trait", name)),
        };
    }

    private string AsGame(string name) => Texts.Get("Rules.TakeBack.Does.AsGame", ("name", name), ("game", mod.Game.Name));

    /// <summary>What goes with one change: named when there are few, else counted, and listed.</summary>
    private string GoesWith(ArmoryChange change)
    {
        IReadOnlyList<ArmoryAffected> others = plan.Others();
        List<ArmorySubject> going = [.. others.Where(each => each.Goes && each.Subject.Kind != ArmorySubjectKind.Division).Select(each => each.Subject)];
        List<ArmorySubject> staying = [.. others.Where(each => !each.Goes && each.Subject.Kind != ArmorySubjectKind.Division).Select(each => each.Subject)];
        List<ArmorySubject> divisions = change.Kind == ArmoryChangeKind.NewUnit ? [.. others.Where(each => each.Subject.Kind == ArmorySubjectKind.Division).Select(each => each.Subject)] : [];
        var said = new List<string>();
        string? listed = null;
        // the list is for the longer of the two: a new unit has units of its own to name only as a weapon's
        void Say(List<ArmorySubject> all, Func<string, string> named, Func<string> counted)
        {
            if (all.Count == 0) return;
            all = [.. Sorted(all)];
            if (all.Count <= MostNamed || Rows.Count > 0)
            {
                said.Add(named(all.Count <= MostNamed ? Named(all.Select(NameOf)) : Texts.Get("Files.Conflicts.NamesAndMore", ("names", string.Join(", ", all.Take(MostNamed).Select(NameOf))), ("count", Texts.Number(all.Count - MostNamed)))));
                return;
            }
            Rows = [.. all.Select(RowOf)];
            listed = counted();
        }
        int count = going.Count, ofWeapons = going.Count(each => each.Kind == ArmorySubjectKind.Weapon);
        Say(going, names => change.Kind switch
        {
            ArmoryChangeKind.TraitOnWeapon => Texts.Count("Rules.TakeBack.SameWeapon", count, ("names", names)),
            ArmoryChangeKind.Specialty when ofWeapons == 0 => Texts.Count("Rules.TakeBack.HaveIt", count, ("names", names)),
            _ => Texts.Get("Rules.TakeBack.GoToo", ("names", names)),
        }, () => change.Kind switch
        {
            ArmoryChangeKind.TraitOnWeapon => Texts.CountWide("Rules.TakeBack.SameWeapon.List", count),
            ArmoryChangeKind.Specialty when ofWeapons == 0 => Texts.CountWide("Rules.TakeBack.HaveIt.List", count),
            _ => Texts.CountWide(ofWeapons == 0 ? "Rules.TakeBack.GoToo.Units" : ofWeapons == count ? "Rules.TakeBack.GoToo.Weapons" : "Rules.TakeBack.GoToo.Both", count),
        });
        Say(divisions, names => Texts.Get("Rules.TakeBack.OutOf", ("names", names)), () => Texts.CountWide("Rules.TakeBack.OutOf.List", divisions.Count));
        if (staying.Count > 0) said.Add(staying.Count <= MostNamed ? Texts.Count("Rules.TakeBack.KeepOwn", staying.Count, ("names", Named(Sorted(staying).Select(NameOf)))) : Texts.CountWide("Rules.TakeBack.KeepOwn.Many", staying.Count));
        if (listed is not null) said.Add(listed);
        return Joined(said);
    }

    /// <summary>
    /// What changes back of the unit or weapon a change was made to, and what goes with it: its values are written when there
    /// are few, else listed; where the list is that of the units going with it, the first of them are written.
    /// </summary>
    private string WithValues(ArmoryChange change, string name, string goes)
    {
        IReadOnlyList<ValueChange> values = DifferencesOf(change);
        if (values.Count == 0) return goes;
        if (values.Count > MostNamed && Rows.Count == 0)
        {
            Rows = [.. values.Select(value => new ListedRow(value.Name, value.Part, () => value.Values))];
            return goes == "" ? Texts.CountWide("Rules.TakeBack.Values.List", values.Count) : Joined(goes, Texts.CountWide("Rules.TakeBack.Values.ListOf", values.Count, ("name", name)));
        }
        string few = string.Join(", ", values.Take(MostNamed).Select(value => value.Short));
        if (values.Count > MostNamed) few = Texts.Get("Files.Conflicts.NamesAndMore", ("names", few), ("count", Texts.Number(values.Count - MostNamed)));
        string back = values.Count == 1 && values[0].Name == Texts.Get("Units.Stat.Cost") ? Texts.Get("Rules.TakeBack.Cost", ("was", values[0].Was), ("will", values[0].Will)) : Texts.Get("Rules.TakeBack.Values", ("values", few));
        return Joined(back, goes);
    }

    private IReadOnlyList<ValueChange> DifferencesOf(ArmoryChange change)
    {
        var found = new List<ValueChange>(DifferencesOf(new ArmorySubject(change.Kind == ArmoryChangeKind.Unit ? ArmorySubjectKind.Unit : ArmorySubjectKind.Weapon, change.Name)));
        // what has nothing to compare: a picture, a model and the weapons of the user's own
        if (change.Kind != ArmoryChangeKind.Unit || UnitEdit.Of(mod, change.Name) is not UnitEdit edit) return found;
        string unit = Texts.Get("Units.Pane.Title");
        if (edit.LoadoutChanges.Count > 0) found.Add(new(Texts.Get("Units.Weapons"), unit));
        if (edit.PictureFile is not null) found.Add(new(Texts.Get("Weapons.Pane.Picture"), unit));
        if (edit.OwnModel is not null) found.Add(new(Texts.Get("Units.OwnModel.Heading"), unit));
        return found;
    }

    private IReadOnlyList<ValueChange> DifferencesOf(ArmorySubject subject) => subject.Kind switch
    {
        ArmorySubjectKind.Unit when plan.Before.UnitMade(subject.Name) is Unit was && plan.After.UnitMade(subject.Name) is Unit will => UnitPane.Differences(was, will),
        ArmorySubjectKind.Weapon when plan.Before.WeaponMade(subject.Name) is Weapon was && plan.After.WeaponMade(subject.Name) is Weapon will => WeaponPane.Differences(was, will),
        _ => [],
    };

    // ---- several ----

    /// <summary>Rules for several things, or from several changes: how many changes they come from, and those as the list.</summary>
    private string OfSeveral()
    {
        int changes = plan.Changes.Count;
        // what changes the most comes first
        Rows = [.. plan.Changes.Select(ChangeRow).OrderByDescending(row => row.Under.Count)];
        Then = changes switch { 1 => Texts.Get("Rules.TakeBack.All.One"), 2 => Texts.Get("Rules.TakeBack.All.Two"), _ => Texts.CountWide("Rules.TakeBack.All", changes) };
        return rules.Count == 1 ? Texts.Count("Rules.TakeBack.From.One", changes, ("changes", Texts.Number(changes)))
            : changes == 1 ? Texts.CountWide("Rules.TakeBack.From.Same", rules.Count) : Texts.CountWide("Rules.TakeBack.From.Several", rules.Count, ("changes", Texts.Number(changes)));
    }

    /// <summary>A change as a row: what it was made to, and what goes with it, folded under it.</summary>
    private ListedRow ChangeRow(ArmoryChange change)
    {
        List<ArmorySubject> with = [.. plan.Of(change).Select(each => each.Subject).Where(subject => subject.Name != change.Name)];
        string Counts(string before = "")
        {
            IEnumerable<string> parts = new[] { (ArmorySubjectKind.Unit, "Main.BundledMod.Removes.Units"), (ArmorySubjectKind.Weapon, "Main.BundledMod.Removes.Weapons"), (ArmorySubjectKind.Division, "Main.BundledMod.Removes.Divisions") }
                .Select(kind => (Key: kind.Item2, Count: with.Count(subject => subject.Kind == kind.Item1))).Where(kind => kind.Count > 0).Select(kind => Texts.CountWide(kind.Key, kind.Count));
            return string.Join(", ", parts.Prepend(before).Where(part => part != ""));
        }
        string? what = change.Kind switch
        {
            ArmoryChangeKind.TraitOnWeapon => Counts(TraitName(change.Part)),
            ArmoryChangeKind.Division => DivisionValueOf(change),
            // worked out when the row is drawn
            ArmoryChangeKind.Unit or ArmoryChangeKind.Weapon => null,
            ArmoryChangeKind.Battlegroup => Texts.Get("Rules.TakeBack.Emptied"),
            _ when IsOwn(change) => Counts(Texts.Get("Rules.TakeBack.Deleted")),
            _ => Counts(),
        };
        return new ListedRow(NameOf(change), KindOf(change.Kind), () => what ?? Counts(InShort(DifferencesOf(change)))) { Under = [.. Sorted(with).Select(RowOf)] };
    }

    /// <summary>Which of a division's values a change is, as its rule names it, without the division: "activation points 50 → 70", "LEOPARD 2A4: cards 1 → 2".</summary>
    private string DivisionValueOf(ArmoryChange change)
    {
        string rule = LineOf(change), division = NameOf(change);
        foreach (string between in new[] { ": ", " · " })
            if (rule.StartsWith(division + between, StringComparison.Ordinal)) return rule[(division.Length + between.Length)..];
        return rule;
    }

    /// <summary>
    /// A change as its own rule names it, "Armored: activation points 50 → 70", also when the rule picked only follows from it,
    /// as a transport's limit does from the unit put in; the name of the rule picked where it has none.
    /// </summary>
    private string LineOf(ArmoryChange change)
    {
        bool IsItsOwn(JsonNode? rule) => ArmoryPresets.IsLocked(rule) && rule![DivisionChangeRules.ArmoryKey] is JsonObject armory
            && (string?)armory[DivisionChangeRules.DivisionKey] == change.Name && (string?)armory[DivisionChangeRules.ChangeKey] == change.Part;
        return (string?)(ArmoryPresets.RulesOf(mod).FirstOrDefault(IsItsOwn) ?? rules.FirstOrDefault(rule => plan.Before.Of(rule).Contains(change)))?["Name"] ?? NameOf(change);
    }

    /// <summary>Whether a change is something the mod adds, which goes whole.</summary>
    private bool IsOwn(ArmoryChange change) => change.Kind switch
    {
        ArmoryChangeKind.Specialty => ModSpecialty.Of(mod, change.Name) is { EditsGame: false },
        ArmoryChangeKind.WeaponTrait => ModWeaponTrait.Of(mod, change.Name) is { EditsGame: false },
        ArmoryChangeKind.NewUnit or ArmoryChangeKind.NewWeapon or ArmoryChangeKind.NewDivision or ArmoryChangeKind.Ability or ArmoryChangeKind.Nation => true,
        _ => false,
    };

    private static string KindOf(ArmoryChangeKind kind) => Texts.Get(kind switch
    {
        ArmoryChangeKind.Unit => "Units.Pane.Title",
        ArmoryChangeKind.NewUnit => "Rules.TakeBack.Kind.NewUnit",
        ArmoryChangeKind.DeckNumber => "Rules.TakeBack.Kind.DeckNumber",
        ArmoryChangeKind.Weapon => "Weapons.Pane.Title",
        ArmoryChangeKind.NewWeapon => "Rules.TakeBack.Kind.NewWeapon",
        ArmoryChangeKind.TraitOnWeapon or ArmoryChangeKind.WeaponTrait => "Rules.TakeBack.Kind.Trait",
        ArmoryChangeKind.Specialty => "Rules.TakeBack.Kind.Specialty",
        ArmoryChangeKind.Ability or ArmoryChangeKind.Effects => "Armory.Update.Ability",
        ArmoryChangeKind.Division => "Divisions.Pane.Title",
        ArmoryChangeKind.NewDivision => "Rules.TakeBack.Kind.NewDivision",
        ArmoryChangeKind.Battlegroup => "Rules.TakeBack.Kind.Battlegroup",
        ArmoryChangeKind.Tab => "Units.Tabs.Field.Tab",
        ArmoryChangeKind.TabOrder => "Divisions.Tabs.Rule.Order",
        _ => "Units.Table.Nation",
    });

    // ---- a rule that can't go alone ----

    /// <summary>Why the rules picked are there again when they are deleted, and when they go away.</summary>
    private string WhyItStays()
    {
        string change = (string?)rules.FirstOrDefault()?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] ?? "";
        if (rules.Any(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] != change)) return Texts.Get("Rules.TakeBack.Follows");
        if (change == WeaponTraitChangeRules.RoomChange && WeaponTraitChangeRules.NeedingRoom(mod, game.Weapons ?? [], game.Traits) is { Count: > 0 } four)
        {
            Shows = new(ArmorySubjectKind.Weapon, four[0].Weapon);
            Then = four.Count <= MostNamed ? Texts.Count("Rules.TakeBack.Room.Named", four.Count, ("names", Named(four.Select(each => WeaponName(each.Weapon))))) : Texts.CountWide("Rules.TakeBack.Room.List", four.Count);
            if (four.Count > MostNamed)
                Rows = [.. four.OrderBy(each => WeaponName(each.Weapon), NaturalOrder).Select(each => new ListedRow(WeaponName(each.Weapon), "", () => Texts.Get("Rules.TakeBack.Room.Fourth", ("trait", FourthOf(each.Weapon, each.Traits))))
                {
                    Open = () => ShowThis?.Invoke(new(ArmorySubjectKind.Weapon, each.Weapon)),
                })];
            return Texts.Get("Rules.TakeBack.Room");
        }
        if (change == "Order" && mod.Tabs.Count > 0) return Texts.Get("Rules.TakeBack.TabOrder", ("names", string.Join(", ", mod.Tabs.Select(tab => TabName(tab.Factory)).Distinct())));
        if (change == "Standout" && (string?)rules[0]?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] is string division) return Texts.Get("Rules.TakeBack.SignatureUnits", ("name", DivisionName(division)));
        return Texts.Get("Rules.TakeBack.Follows");
    }

    /// <summary>What a click on a listed weapon does: the pop-up closes, and the Armory shows it. Set by who asks.</summary>
    public Action<ArmorySubject>? ShowThis { get; set; }

    /// <summary>The trait that makes four: the last the mod gave the weapon, else its last.</summary>
    private string FourthOf(string weapon, IReadOnlyList<string> traits) =>
        TraitName(traits.LastOrDefault(trait => weapons.GetValueOrDefault(weapon)?.Traits.Contains(trait) != true) ?? traits[^1]);

    private string TabName(string tab) => ModTab.Of(mod, tab)?.Label is { Length: > 0 } label ? label : UnitNames.Factory(tab);

    // ---- names and rows ----

    private static readonly IComparer<string> NaturalOrder = Comparer<string>.Create((one, other) => string.Compare(one, other, Texts.Catalog.Culture, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.NumericOrdering));

    /// <summary>Units first, by name; then weapons and divisions.</summary>
    private IEnumerable<ArmorySubject> Sorted(IEnumerable<ArmorySubject> all) => all.OrderBy(subject => subject.Kind).ThenBy(NameOf, NaturalOrder);

    /// <summary>A unit, weapon or division as a row: its nation or kind, and what changes of it.</summary>
    private ListedRow RowOf(ArmorySubject subject) => new(NameOf(subject), subject.Kind switch
    {
        ArmorySubjectKind.Unit => UnitNames.Nation(NationOf(subject.Name)),
        ArmorySubjectKind.Weapon => Texts.Get("Weapons.Pane.Title"),
        _ => Texts.Get("Divisions.Pane.Title"),
    }, () => InShort(DifferencesOf(subject)));

    /// <summary>What changes, on one line: "Cost 45 → 35", "Cost 45 → 35 and 2 more".</summary>
    private static string InShort(IReadOnlyList<ValueChange> values) => values.Count switch
    {
        0 => "",
        1 => values[0].Short,
        _ => Texts.Get("Files.Conflicts.NamesAndMore", ("names", values[0].Short), ("count", Texts.Number(values.Count - 1))),
    };

    /// <summary>Names in a sentence: "A", "A and B", "A, B and C".</summary>
    private static string Named(IEnumerable<string> names)
    {
        List<string> all = [.. names];
        return all.Count < 2 ? string.Join("", all) : Texts.Get("Rules.TakeBack.And", ("names", string.Join(", ", all[..^1])), ("last", all[^1]));
    }

    private string NameOf(ArmoryChange change) => change.Kind switch
    {
        ArmoryChangeKind.Unit or ArmoryChangeKind.NewUnit or ArmoryChangeKind.DeckNumber => UnitName(change.Name),
        ArmoryChangeKind.Weapon or ArmoryChangeKind.NewWeapon or ArmoryChangeKind.TraitOnWeapon => WeaponName(change.Name),
        ArmoryChangeKind.WeaponTrait => TraitName(change.Name),
        ArmoryChangeKind.Specialty => ModSpecialty.Of(mod, change.Name)?.Title is { Length: > 0 } title ? title : game.Specialties.FirstOrDefault(each => each.Name == change.Name)?.Title is { Length: > 0 } own ? own : change.Name,
        ArmoryChangeKind.Ability => mod.Abilities.FirstOrDefault(each => each.Name == change.Name)?.Title is { Length: > 0 } title ? title : change.Name,
        ArmoryChangeKind.Effects => mod.EffectEdits.FirstOrDefault(each => each.Pack == change.Name)?.Ability is { Length: > 0 } ability ? SpecialtyAbilities.Of(ability)?.Title ?? ability : change.Name,
        ArmoryChangeKind.Division or ArmoryChangeKind.NewDivision or ArmoryChangeKind.Battlegroup => DivisionName(change.Name),
        ArmoryChangeKind.Tab => TabName(change.Name),
        ArmoryChangeKind.TabOrder => Texts.Get("Divisions.Tabs.Rule.Order"),
        _ => ModNation.Of(mod, change.Name)?.Name is { Length: > 0 } nation ? nation : UnitNames.Nation(change.Name),
    };

    private string NameOf(ArmorySubject subject) => subject.Kind switch
    {
        ArmorySubjectKind.Unit => UnitName(subject.Name),
        ArmorySubjectKind.Weapon => WeaponName(subject.Name),
        _ => DivisionName(subject.Name),
    };

    private string UnitName(string descriptor) => UnitEdit.Of(mod, descriptor)?.Name ?? mod.Units.FirstOrDefault(unit => unit.Descriptor == descriptor)?.Name
        ?? units.GetValueOrDefault(descriptor)?.Name ?? UnitReader.NameFromDescriptor(descriptor, "");

    private string NationOf(string unit) => UnitEdit.Of(mod, unit)?.Nation ?? (mod.Units.FirstOrDefault(each => each.Descriptor == unit) is ModUnit added ? added.Nation ?? units.GetValueOrDefault(added.MadeFrom)?.Nation : units.GetValueOrDefault(unit)?.Nation) ?? "";

    private string WeaponName(string descriptor) => mod.Weapons.FirstOrDefault(weapon => weapon.Descriptor == descriptor)?.Name is { Length: > 0 } own ? own : weapons.GetValueOrDefault(descriptor)?.Name ?? Weapon.NameOf(descriptor);

    private string TraitName(string trait) => ModWeaponTrait.Of(mod, trait)?.Title.Trim() is { Length: > 0 } title ? title : game.Traits?.GetValueOrDefault(trait)?.Name is { Length: > 0 } name ? name : trait;

    private string DivisionName(string descriptor) => DivisionChanges.EntryOf(mod, descriptor)?.Name is { Length: > 0 } own ? own
        : game.Divisions.FirstOrDefault(division => division.Descriptor == descriptor)?.Name ?? UnitReader.DivisionNameFromDescriptor(descriptor);
}
