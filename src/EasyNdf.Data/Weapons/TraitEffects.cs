using EasyNdf.Data.Units;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// The weapons of a mod with what their traits do: those of the game ticked in the Weapon Traits pop-up
/// (<see cref="TraitWorkings"/>), and the mod's own and its changes to the game's (<see cref="ModWeaponTrait"/>). A weapon's
/// values are set first, then added to, then multiplied, by every trait whose effect it has. A value the user gave the
/// weapon in the Armory keeps the user's, and one the weapon does not have stays away. A copy has the effects of the weapon
/// it is made from, but for those it is given or loses itself.
/// </summary>
public sealed class TraitEffects
{
    /// <summary>The kind of projectile, which other choices depend on.</summary>
    private const string Kind = "ProjectileType";

    private readonly Mod mod;
    private readonly IReadOnlyList<ModWeapon> copies;
    private readonly Dictionary<string, Weapon> game = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<Weapon> weapons;
    private readonly IReadOnlyDictionary<string, int>? levels;
    private readonly Dictionary<string, ModWeaponTrait> own;
    private readonly HashSet<string> removed;
    private readonly Dictionary<string, State?> states = new(StringComparer.Ordinal);

    /// <summary>The traits whose effect is in a weapon's rule the user made editable, by the weapon: it is not written a second time, and the units still have theirs.</summary>
    private readonly ILookup<string, string> inRulesByHand, takenByHand;

    /// <summary>Whether the game has the ammunition a zone where a weapon hits is made with (<see cref="TraitZone.BurnMadeFrom"/>).</summary>
    private readonly bool hasBurn;

    /// <summary>What the game's own traits stand for.</summary>
    public TraitWorkings Workings { get; }

    /// <summary>A weapon as it is: without its traits' effects, with them, and which traits' effects those are.</summary>
    private sealed record State(Weapon Root, Weapon Plain, Weapon With, IReadOnlyList<string> Given, IReadOnlyList<string> Taken)
    {
        /// <summary>Those whose effect only a rule kept by hand writes.</summary>
        public IReadOnlyList<string> ByHand { get; init; } = [];

        /// <summary>The values typed in for it, or for the weapon it is copied from, by field: no trait it had by then changes them.</summary>
        public IReadOnlyDictionary<string, object> Typed { get; init; } = new Dictionary<string, object>();

        /// <summary>What it leaves where it hits.</summary>
        public TraitZone? Zone { get; init; }
    }

    /// <param name="mod">The mod.</param>
    /// <param name="weapons">The game's weapons, before the mod's changes.</param>
    /// <param name="levels">How many levels each kind of damage has; null when not known.</param>
    /// <param name="workings">What the game's own traits stand for, when it is known already; made from the weapons otherwise.</param>
    public TraitEffects(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, int>? levels = null, TraitWorkings? workings = null)
    {
        this.mod = mod;
        this.weapons = weapons;
        this.levels = levels;
        foreach (Weapon weapon in weapons) game.TryAdd(weapon.Descriptor, weapon);
        removed = [.. mod.WeaponTraits.Where(trait => trait.Removed).Select(trait => trait.Name)];
        hasBurn = game.ContainsKey(TraitZone.BurnMadeFrom);
        copies = WeaponChangeRules.WeaponsOf(mod);
        own = mod.WeaponTraits.Where(trait => trait.HasEffect).GroupBy(trait => trait.Name).ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
        inRulesByHand = WeaponChangeRules.TraitsInRulesByHand(mod);
        takenByHand = WeaponChangeRules.TraitsTakenByHand(mod);
        Workings = workings ?? new TraitWorkings(weapons, levels);
    }

    /// <summary>Whether a mod gives any weapon a trait's effect, so its weapons differ from what is given them.</summary>
    public static bool Any(Mod mod) => mod.WeaponTraits.Any(trait => trait.HasEffect) || mod.WeaponEdits.Any(edit => edit.ChangesEffects)
        || WeaponChangeRules.WeaponsOf(mod).Any(copy => copy.ChangesEffects) || WeaponChangeRules.TraitsInRulesByHand(mod).Count > 0;

    /// <summary>A mod's weapons with what their traits do; null for a mod whose traits do nothing, or of a game the Armory gives no traits in.</summary>
    /// <inheritdoc cref="TraitEffects(Mod, IReadOnlyList{Weapon}, IReadOnlyDictionary{string, int}, TraitWorkings)"/>
    public static TraitEffects? For(Mod mod, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, int>? levels = null, TraitWorkings? workings = null) =>
        mod.Game == Game.GameTitle.Warno && Any(mod) ? new TraitEffects(mod, weapons, levels, workings) : null;

    /// <summary>The mod's traits whose effect a weapon has, its own and its changes to the game's, in the order the mod keeps them.</summary>
    public IReadOnlyList<ModWeaponTrait> On(string descriptor) =>
        own.Count == 0 || StateOf(descriptor) is not State state ? [] : [.. own.Values.Where(trait => state.Given.Contains(trait.Name) || state.ByHand.Contains(trait.Name))];

    /// <summary>The traits whose effect a weapon is given, by token: those ticked for it, and those of the game's the mod changes.</summary>
    public IReadOnlyList<string> Given(string descriptor) => StateOf(descriptor) is not State state ? [] : state.ByHand.Count == 0 ? state.Given : [.. state.Given, .. state.ByHand];

    /// <summary>Those of them a copy of the weapon has from it: not those only a rule kept by hand writes, which are the weapon's alone.</summary>
    public IReadOnlyList<string> GivenToCopies(string descriptor) => StateOf(descriptor)?.Given ?? [];

    /// <summary>The traits whose effect a weapon loses, by token.</summary>
    public IReadOnlyList<string> Taken(string descriptor) => StateOf(descriptor)?.Taken ?? [];

    /// <summary>The game's weapon a weapon is, or is made from; null for one neither the game nor the mod has.</summary>
    public Weapon? RootOf(string descriptor) => StateOf(descriptor)?.Root;

    /// <summary>Whether a trait stands for anything besides its icon: one of the game's with values behind it, or one the mod gives an effect.</summary>
    public bool HasEffect(string trait) => own.ContainsKey(trait) || TraitWorkings.Names.Contains(trait);

    /// <summary>Whether the mod gives a trait an effect of its own.</summary>
    public bool ChangesOf(string trait) => own.ContainsKey(trait);

    /// <summary>Whether a trait's effect is on a weapon: what the game's stands for, and what the mod gives it.</summary>
    public bool Works(string trait, string descriptor) =>
        (!own.ContainsKey(trait) || Given(descriptor).Contains(trait)) && (!TraitWorkings.Names.Contains(trait) || IsOn(trait, descriptor) || own.ContainsKey(trait));

    /// <summary>
    /// Whether a weapon has the effect of one of the game's traits: as the game made it, or ticked, and not taken away. Used for
    /// what the units with the weapon need (<see cref="TraitWorkings.Radar"/>).
    /// </summary>
    public bool IsOn(string trait, string descriptor) => StateOf(descriptor) is State state && (state.ByHand.Contains(trait) || Workings.IsOn(trait, state.With));

    /// <summary>
    /// Whether it is the mod that gives a weapon the effect of one of the game's traits. Not for a weapon of the game's that had
    /// it, also when the mod changes what the trait does: the units that carry it have from the game what goes with it, or not.
    /// </summary>
    public bool IsGivenByMod(string trait, string descriptor) =>
        Given(descriptor).Contains(trait) && IsOn(trait, descriptor) && RootOf(descriptor) is Weapon root && !Workings.IsOn(trait, root);

    /// <summary>A weapon without its traits' effects, with the mod's own values; null for one neither the game nor the mod has.</summary>
    public Weapon? PlainOf(string descriptor) => StateOf(descriptor)?.Plain;

    /// <summary>What a weapon leaves where it hits; null for nothing.</summary>
    public TraitZone? ZoneOf(string descriptor) => StateOf(descriptor)?.Zone;

    /// <summary>What a weapon's rules made editable leave where it hits: they name it, and it still has to be made; null for nothing.</summary>
    public TraitZone? ZoneInRulesByHand(string descriptor) =>
        hasBurn && StateOf(descriptor) is { ByHand.Count: > 0 } state ? TraitZone.Of(mod, own.Values.Where(trait => state.ByHand.Contains(trait.Name))) : null;

    /// <summary>A weapon with its traits' effects, as the mod makes it; null for one neither the game nor the mod has.</summary>
    public Weapon? With(string descriptor) => StateOf(descriptor)?.With;

    /// <summary>The game's weapons whose values change though the mod does not change the weapon itself: those with a game trait it changes.</summary>
    public IEnumerable<Weapon> ChangedByTraitAlone()
    {
        HashSet<string> edited = [.. mod.WeaponEdits.Select(edit => edit.Descriptor)];
        HashSet<string> traits = [.. own.Values.Where(trait => trait.EditsGame && (trait.Values.Count > 0 || trait.Impact.Count > 0)).Select(trait => trait.Name)];
        return traits.Count == 0 ? [] : game.Values.Where(weapon => !edited.Contains(weapon.Descriptor) && weapon.Traits.Any(trait => traits.Contains(trait) && !inRulesByHand[weapon.Descriptor].Contains(trait) && !takenByHand[weapon.Descriptor].Contains(trait)));
    }

    /// <summary>The mod's change to one of the game's weapons, or an empty one, with what the weapon's traits do as values given; the change itself when they do nothing.</summary>
    public WeaponEdit Of(WeaponEdit? edit, Weapon weapon)
    {
        edit ??= new WeaponEdit { Descriptor = weapon.Descriptor };
        return StateOf(weapon.Descriptor, edit) is State state ? Given(edit, weapon, state.With, each => each.Copy()) : edit;
    }

    /// <summary>A weapon the mod adds with what its traits do as values given, over the weapon it is copied from as that one's traits leave it.</summary>
    public ModWeapon Of(ModWeapon copy) =>
        StateOf(copy.MadeFrom) is State from && StateOf(copy.Descriptor) is State state ? Given(copy, from.With, state.With, each => each.Copy()) : copy;

    private State? StateOf(string descriptor, WeaponEdit? edit = null, int depth = 0)
    {
        if (edit is null && states.TryGetValue(descriptor, out State? known)) return known;
        State? made = null;
        if (game.TryGetValue(descriptor, out Weapon? weapon))
        {
            edit ??= WeaponEdit.Of(mod, descriptor);
            // a game trait the mod changes works on every weapon that has it
            IEnumerable<string> native = weapon.Traits.Where(trait => own.TryGetValue(trait, out ModWeaponTrait? change) && change.EditsGame && !takenByHand[descriptor].Contains(trait));
            IReadOnlyList<string> byHand = inRulesByHand.Contains(descriptor) ? [.. inRulesByHand[descriptor].Where(trait => edit?.EffectsGiven?.Contains(trait) != true)] : [];
            made = Made(weapon, edit is null ? weapon : edit.Over(weapon), edit, [.. native.Except(byHand)], []) with { ByHand = byHand };
        }
        else if (depth <= copies.Count && copies.FirstOrDefault(each => each.Descriptor == descriptor) is ModWeapon copy && StateOf(copy.MadeFrom, null, depth + 1) is State from)
            made = Made(from.Root, copy.Apply(from.Plain), copy, from.Given, from.Taken, from.Typed);
        states[descriptor] = made;
        return made;
    }

    private State Made(Weapon root, Weapon plain, WeaponValues? values, IReadOnlyList<string> given, IReadOnlyList<string> taken, IReadOnlyDictionary<string, object>? typedBefore = null)
    {
        // a trait of the game's the mod deletes gives nothing more
        IReadOnlyList<string> gives = removed.Count == 0 ? values?.EffectsGiven ?? [] : [.. (values?.EffectsGiven ?? []).Where(trait => !removed.Contains(trait))], takes = values?.EffectsTaken ?? [];
        List<string> on = [.. given.Concat(gives).Where(trait => !takes.Contains(trait)).Distinct()], off = [.. taken.Where(trait => !gives.Contains(trait)).Concat(takes).Distinct()];
        (Weapon now, TraitZone? zone) = Worked(root, plain, on, off);
        var typed = new Dictionary<string, object>();
        if (typedBefore is { Count: > 0 })
        {
            // those of the weapon it is copied from stay against the traits it has from there; one ticked on the copy itself works on them
            Weapon copied = typedBefore.Aggregate(plain, (weapon, value) => WithValue(weapon, value.Key, value.Value));
            List<string> ticked = [.. gives.Where(trait => !given.Contains(trait) && !takes.Contains(trait))];
            if (ticked.Count > 0) copied = Worked(root, copied, ticked, []).Now;
            foreach (string field in typedBefore.Keys)
                if (ValueOf(copied, field) is object value) typed[field] = value;
        }
        // the user's own values stay, whatever the traits do
        foreach (string field in values?.FieldsGiven() ?? [])
            if (ValueOf(plain, field) is object value) typed[field] = value;
        foreach ((string field, object value) in typed) now = WithValue(now, field, value);
        return new State(root, plain, now, on, off) { Zone = zone, Typed = typed };
    }

    private static object? ValueOf(Weapon weapon, string field) =>
        WeaponStat.Of(field) is WeaponStat stat ? stat.Read(weapon) is double number ? (object)number : null : WeaponChoice.Of(field)?.Read(weapon);

    private static Weapon WithValue(Weapon weapon, string field, object value) =>
        value is double number ? WeaponStat.Of(field)!.Set(weapon, number) : WeaponChoice.Of(field)!.Set(weapon, (string)value);

    /// <summary>What traits make of a weapon, and what those leave where it hits.</summary>
    /// <param name="root">The game's weapon it is or is copied from.</param>
    /// <param name="on">The traits whose effect it has.</param>
    /// <param name="off">Those whose effect it loses.</param>
    private (Weapon Now, TraitZone? Zone) Worked(Weapon root, Weapon plain, List<string> on, List<string> off)
    {
        Weapon now = plain;
        foreach (string trait in TraitWorkings.Names.Where(off.Contains)) now = Workings.Take(trait, now, root);
        foreach (string trait in TraitWorkings.Names.Where(on.Contains)) now = Workings.Give(trait, now);
        List<ModWeaponTrait> its = [.. own.Values.Where(trait => on.Contains(trait.Name))];
        List<TraitValue> changes = [.. its.SelectMany(trait => trait.Values)];
        // the kind of projectile first: other choices only go with one kind
        foreach (TraitValue choice in changes.Where(change => change.Choice is not null).OrderBy(change => change.Field == Kind ? 0 : 1)) now = Chosen(now, choice);
        foreach (string how in new[] { SpecialtyValue.Set, SpecialtyValue.Add, SpecialtyValue.Multiply })
            foreach (TraitValue change in changes.Where(change => change.Choice is null && change.How == how)) now = Changed(now, change);
        now = Within(Whole(now), plain);
        // what is left where it hits comes with a fire that shows nothing, in place of the weapon's own
        TraitZone? zone = hasBurn ? TraitZone.Of(mod, its) : null;
        if (zone is not null)
            now = WeaponStat.Of("FireTriggeringProbability")!.Set(now.WithFileValue("FireDescriptor", zone.Fire).WithFileValue("IgnoreInflammabilityConditions", WeaponChoice.On), 1);
        return (now, zone);
    }

    /// <summary>A weapon with one number changed; as it is when it does not have the number, or the change leads to one WARNO does not take.</summary>
    private static Weapon Changed(Weapon weapon, TraitValue change)
    {
        if (WeaponStat.Of(change.Field) is not WeaponStat stat || stat.Read(weapon) is not double now) return weapon;
        // a number the weapon has no use for (no range against planes) is only given one by Set
        if (now == 0 && change.How != SpecialtyValue.Set) return weapon;
        double value = change.How switch { SpecialtyValue.Add => now + change.Amount, SpecialtyValue.Multiply => now * change.Amount, _ => change.Amount };
        return stat.Set(weapon, Math.Round(Math.Clamp(value, stat.Lowest, stat.Highest ?? double.MaxValue), 6));
    }

    /// <summary>A weapon with one switch or choice set, and the values that go with it (<see cref="WeaponPartners"/>); its level within what a new kind of damage has.</summary>
    private Weapon Chosen(Weapon weapon, TraitValue choice)
    {
        if (WeaponChoice.Of(choice.Field)?.Read(weapon) == choice.Choice) return weapon;
        // every guided missile of WARNO's has a missile, and no other weapon
        if (choice.Field == "MissileDescriptor" && WeaponLimits.KindOf(weapon.FileValue(Kind) ?? "") != "GuidedMissile") return weapon;
        var values = new WeaponEdit();
        values.PutIn(choice.Field);
        WeaponPartners.Choose(values, weapon, choice.Field, choice.Choice!, weapons);
        Weapon made = values.Over(weapon);
        // a weapon the choice can't go with stays as it is
        return WeaponLimits.CannotGoTogether(made) && !WeaponLimits.CannotGoTogether(weapon) ? weapon : made;
    }

    /// <summary>
    /// A weapon with every number the traits changed one WARNO takes: held to its limits (<see cref="WeaponStat.LimitsNow"/>)
    /// where there is a nearest number, and left as it was where there is none. The mod's generation stops on any other.
    /// </summary>
    /// <param name="plain">The weapon without its traits' effects.</param>
    private Weapon Within(Weapon weapon, Weapon plain)
    {
        if (ArmorLevels.RangeOf(levels, "DamageFamily_" + weapon.DamageFamily) is (int least, int most) && (weapon.DamageLevel < least || weapon.DamageLevel > most))
            weapon = WeaponStat.Of(WeaponField.DamageLevel)!.Set(weapon, Math.Clamp(weapon.DamageLevel, least, most));
        // one number's limit can be another's value: twice sees to those too
        for (int pass = 0; pass < 2; pass++)
            foreach (WeaponStat stat in WeaponStat.All)
            {
                if (stat.Read(weapon) is not double value || stat.Read(plain) is not double was || value == was || stat.LimitsNow(weapon) is not NumberLimits limits || limits.Allow(value)) continue;
                double near = Math.Max(Math.Min(value, limits.AtMost ?? value), limits.AtLeast ?? double.MinValue);
                if (limits.Step is double step) near = Math.Round(near / step) * step;
                near = Math.Round(near, 6);
                weapon = stat.Set(weapon, limits.Allow(near) && !(stat.IsWhole && near != Math.Floor(near)) ? near : was);
            }
        // shots fired at the same moment come out of one salvo
        return weapon.FileNumber(WeaponFileValues.SimultaneousShots) is double atOnce && weapon.ShotsPerSalvo is double salvo && atOnce > salvo
            ? WeaponStat.Of(WeaponFileValues.SimultaneousShots)!.Set(weapon, salvo) : weapon;
    }

    /// <summary>The whole numbers rounded once, after every trait has done its part.</summary>
    private static Weapon Whole(Weapon weapon)
    {
        foreach (WeaponStat stat in WeaponStat.All)
            if (stat.IsWhole && stat.Read(weapon) is double value && value != Math.Floor(value)) weapon = stat.Set(weapon, Math.Round(value, MidpointRounding.AwayFromZero));
        return weapon;
    }

    /// <summary>Values that make one weapon of another: those given, and every value in which the two still differ.</summary>
    private static T Given<T>(T values, Weapon from, Weapon to, Func<T, T> copy) where T : WeaponValues
    {
        Weapon now = values.Over(from);
        T? given = null;
        foreach (WeaponStat stat in WeaponStat.All)
        {
            double? wanted = stat.Read(to), has = stat.Read(now);
            if (wanted == has) continue;
            given ??= copy(values);
            if (wanted is double value) given.Give(stat.Field, value);
            else given.TakeOut(stat.Field);
        }
        foreach (WeaponChoice choice in WeaponChoice.All)
        {
            string? wanted = choice.Read(to), has = choice.Read(now);
            if (wanted == has) continue;
            given ??= copy(values);
            if (wanted is null) given.TakeOut(choice.Field);
            else
            {
                given.Choose(choice.Field, wanted);
                if (has is null) given.PutIn(choice.Field);
            }
        }
        return given ?? values;
    }
}
