namespace EasyNdf.Data.Weapons;

/// <summary>How a trait stands with a weapon in the Weapon Traits pop-up.</summary>
public enum TraitState
{
    /// <summary>Not ticked, and without its effect.</summary>
    Off,

    /// <summary>Ticked: its icon, with what stands behind it where it stands for something.</summary>
    On,

    /// <summary>Only its icon, by choice.</summary>
    IconOnly,

    /// <summary>Only its icon, as the weapon can't have the effect.</summary>
    CannotHave,

    /// <summary>Only its effect, without the icon.</summary>
    EffectOnly,
}

/// <summary>
/// The traits of one weapon as the Weapon Traits pop-up ticks them: those it shows, those of them that are only the icon, and
/// those that are only the effect. Read from the mod (<see cref="Of"/>), changed by clicks, and written back into it
/// (<see cref="WriteTo"/>) as what differs from the game's weapon, or for a copy, from the weapon it is made from.
/// </summary>
public sealed class TraitTicks
{
    /// <summary>The weapon, by its ammunition's descriptor.</summary>
    public string Weapon { get; }

    /// <summary>The traits it shows without the mod's change to it, and those whose effect it has then.</summary>
    private IReadOnlyList<string> nativeShown;
    private IReadOnlySet<string> nativeEffects;

    private readonly List<string> shown;
    private readonly HashSet<string> iconOnly = new(StringComparer.Ordinal), effectOnly = new(StringComparer.Ordinal);

    /// <summary>The traits it shows, in the order the game will: its own first, then those ticked after.</summary>
    public IReadOnlyList<string> Shown => shown;

    private TraitTicks(string weapon, IReadOnlyList<string> nativeShown, IReadOnlySet<string> nativeEffects, IEnumerable<string> shown)
    {
        Weapon = weapon;
        this.nativeShown = nativeShown;
        this.nativeEffects = nativeEffects;
        this.shown = [.. shown.Distinct()];
    }

    /// <summary>A copy, to change without changing this one.</summary>
    public TraitTicks Copy()
    {
        var copy = new TraitTicks(Weapon, nativeShown, nativeEffects, shown);
        copy.iconOnly.UnionWith(iconOnly);
        copy.effectOnly.UnionWith(effectOnly);
        return copy;
    }

    /// <summary>What a weapon's ticks are now.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="weapon">The weapon, by its descriptor: one of the game's, or one the mod adds.</param>
    /// <param name="effects">The mod's weapons with what their traits do.</param>
    /// <returns>Null for a weapon neither the game nor the mod has.</returns>
    public static TraitTicks? Of(Mod mod, string weapon, TraitEffects effects)
    {
        if (effects.RootOf(weapon) is not Weapon root) return null;
        ModWeapon? copy = root.Descriptor == weapon ? null : WeaponChangeRules.WeaponsOf(mod).FirstOrDefault(each => each.Descriptor == weapon);
        WeaponValues? values = copy is not null ? copy : WeaponEdit.Of(mod, weapon);
        IReadOnlyList<string> native = copy is null ? root.Traits : ShownBy(mod, copy.MadeFrom, root);
        HashSet<string> effective = copy is null ? [.. root.Traits] : [.. root.Traits.Where(trait => !effects.Taken(copy.MadeFrom).Contains(trait)).Concat(effects.GivenToCopies(copy.MadeFrom))];
        var ticks = new TraitTicks(weapon, native, effective, values?.Traits ?? native);
        foreach (string trait in ticks.shown.Where(trait => effects.HasEffect(trait) && !effects.Works(trait, weapon)))
            // one the game itself shows on it without what it stands for is as the game has it
            if (!(native.Contains(trait) && effective.Contains(trait) && values?.EffectsTaken?.Contains(trait) != true)) ticks.iconOnly.Add(trait);
        ticks.effectOnly.UnionWith((values?.EffectsGiven ?? []).Where(trait => !ticks.shown.Contains(trait)));
        // one of the game's traits the mod changes still works on a weapon it was only taken off by name
        ticks.effectOnly.UnionWith(effective.Where(trait => !ticks.shown.Contains(trait) && values?.EffectsTaken?.Contains(trait) != true && native.Contains(trait)));
        return ticks;
    }

    /// <summary>The traits a weapon shows as the mod leaves it.</summary>
    private static IReadOnlyList<string> ShownBy(Mod mod, string weapon, Weapon root)
    {
        IReadOnlyList<ModWeapon> copies = WeaponChangeRules.WeaponsOf(mod);
        for (int step = 0; step <= copies.Count && weapon != root.Descriptor; step++)
        {
            if (copies.FirstOrDefault(copy => copy.Descriptor == weapon) is not ModWeapon made) break;
            if (made.Traits is IReadOnlyList<string> its) return its;
            weapon = made.MadeFrom;
        }
        return WeaponEdit.Of(mod, root.Descriptor)?.Traits ?? root.Traits;
    }

    /// <summary>Whether the weapon shows a trait.</summary>
    public bool Shows(string trait) => shown.Contains(trait);

    /// <summary>Whether the weapon is to have a trait's effect: ticked and not only the icon, or only the effect.</summary>
    private bool Wants(string trait) => shown.Contains(trait) ? !iconOnly.Contains(trait) : effectOnly.Contains(trait);

    /// <summary>How a trait stands with the weapon.</summary>
    /// <param name="trait">The trait.</param>
    /// <param name="effects">The mod's weapons with these ticks in it.</param>
    public TraitState StateOf(string trait, TraitEffects effects)
    {
        if (!shown.Contains(trait))
            // one the weapon can't be without: Kinetic is its kind of damage, until another takes its place
            return effectOnly.Contains(trait) || (nativeShown.Contains(trait) && !effects.Workings.CanTake(trait) && !effects.Workings.IsQuiet(trait) && effects.IsOn(trait, Weapon)) ? TraitState.EffectOnly : TraitState.Off;
        if (iconOnly.Contains(trait)) return CannotHave(trait, effects) ? TraitState.CannotHave : TraitState.IconOnly;
        // ticked for an effect the weapon can't have after all
        return !nativeShown.Contains(trait) && CannotHave(trait, effects) ? TraitState.CannotHave : TraitState.On;
    }

    private bool CannotHave(string trait, TraitEffects effects) =>
        TraitWorkings.Names.Contains(trait) && !effects.ChangesOf(trait) && effects.With(Weapon) is Weapon now && !effects.Workings.Fits(trait, now) && !effects.Workings.IsOn(trait, now);

    // ---- clicks ----

    /// <summary>Ticks a trait, with its effect, and unticks those it can't be together with; nothing for one ticked already.</summary>
    /// <param name="trait">The trait.</param>
    /// <param name="effects">The mod's weapons with these ticks in it, as they are before.</param>
    public void Tick(string trait, TraitEffects effects)
    {
        effectOnly.Remove(trait);
        if (shown.Contains(trait)) return;
        iconOnly.Remove(trait);
        GiveWay(trait, effects);
        shown.Add(trait);
        InOrder();
    }

    /// <summary>Unticks a trait: neither its icon nor its effect.</summary>
    public void Untick(string trait)
    {
        shown.Remove(trait);
        iconOnly.Remove(trait);
        effectOnly.Remove(trait);
    }

    /// <summary>Takes a tick back: the trait is off again, and those the weapon had before that gave way to it are on, unless another ticked trait still rules them out.</summary>
    /// <param name="trait">The trait.</param>
    /// <param name="effects">The mod's weapons with these ticks in it, as they are before.</param>
    public void TakeBack(string trait, TraitEffects effects)
    {
        bool cameOn = Wants(trait) && !nativeEffects.Contains(trait);
        Untick(trait);
        if (!cameOn) return;
        HashSet<string> ruledOut = [.. shown.Where(Wants).SelectMany(effects.Workings.RuledOutBy)];
        foreach (string other in effects.Workings.RuledOutBy(trait).Where(other => nativeShown.Contains(other) && !shown.Contains(other) && !ruledOut.Contains(other))) shown.Add(other);
        InOrder();
    }

    /// <summary>Icon Only for a trait that is ticked, on or off: off, its effect comes back.</summary>
    public void SetIconOnly(string trait, bool on, TraitEffects effects)
    {
        if (!shown.Contains(trait)) return;
        if (on) iconOnly.Add(trait);
        else if (iconOnly.Remove(trait)) GiveWay(trait, effects);
    }

    /// <summary>Effect Only for a trait, on or off: on, a ticked one loses its icon.</summary>
    public void SetEffectOnly(string trait, bool on, TraitEffects effects)
    {
        bool was = shown.Contains(trait);
        Untick(trait);
        if (!on) return;
        if (!was) GiveWay(trait, effects);
        effectOnly.Add(trait);
    }

    /// <summary>A trait deleted from the game's list: its icon is off, while what the weapon has with it stays.</summary>
    public void TakeIconOff(string trait)
    {
        if (Wants(trait)) effectOnly.Add(trait);
        shown.Remove(trait);
    }

    /// <summary>A deleted trait restored: its icon is back in its place.</summary>
    public void GiveIconBack(string trait)
    {
        effectOnly.Remove(trait);
        if (shown.Contains(trait)) return;
        shown.Add(trait);
        InOrder();
    }

    /// <summary>The traits a trait can't be together with lose their tick, where the weapon can have the trait's effect; those that are only the icon stay.</summary>
    private void GiveWay(string trait, TraitEffects effects)
    {
        if (effects.With(Weapon) is not Weapon now || !(effects.Workings.Fits(trait, now) || effects.Workings.IsOn(trait, now))) return;
        foreach (string other in effects.Workings.RuledOutBy(trait).Where(Wants)) Untick(other);
    }

    /// <summary>The weapon's own first, as the game lists them, then the others as they were ticked: ticking one again puts it back in its place.</summary>
    private void InOrder()
    {
        List<string> now = [.. nativeShown.Where(shown.Contains), .. shown.Where(trait => !nativeShown.Contains(trait))];
        shown.Clear();
        shown.AddRange(now);
    }

    /// <summary>A trait's new code name, wherever the old one stands.</summary>
    public void Rename(string old, string name)
    {
        // a copy's original shows it by its new name too
        string Now(string trait) => trait == old ? name : trait;
        nativeShown = [.. nativeShown.Select(Now)];
        nativeEffects = nativeEffects.Select(Now).ToHashSet(StringComparer.Ordinal);
        int at = shown.IndexOf(old);
        if (at >= 0) shown[at] = name;
        if (iconOnly.Remove(old)) iconOnly.Add(name);
        if (effectOnly.Remove(old)) effectOnly.Add(name);
    }

    // ---- into the mod ----

    /// <summary>Writes the ticks into the mod: only what differs from the weapon without the mod's change, so a weapon ticked back lets go of it.</summary>
    public void WriteTo(Mod mod)
    {
        ModWeapon? copy = mod.Weapons.FirstOrDefault(each => each.Descriptor == Weapon);
        WeaponValues values = copy is not null ? copy : WeaponEdit.For(mod, Weapon);
        values.Traits = shown.SequenceEqual(nativeShown, StringComparer.Ordinal) ? null : [.. shown];
        List<string> all = [.. nativeShown.Concat(nativeEffects).Concat(shown).Concat(effectOnly).Distinct()];
        List<string> given = [.. all.Where(trait => Wants(trait) && !nativeEffects.Contains(trait))], taken = [.. all.Where(trait => !Wants(trait) && nativeEffects.Contains(trait))];
        (values.EffectsGiven, values.EffectsTaken) = (given.Count > 0 ? given : null, taken.Count > 0 ? taken : null);
        if (copy is null) WeaponEdit.LetGoOfIfEmpty(mod, Weapon);
    }

    /// <summary>Whether two weapons' ticks are the same.</summary>
    public bool SameAs(TraitTicks other) => shown.SequenceEqual(other.shown, StringComparer.Ordinal) && iconOnly.SetEquals(other.iconOnly) && effectOnly.SetEquals(other.effectOnly);
}
