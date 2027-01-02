using System.Windows;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.App.Weapons;
using EasyNdf.Data;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The weapons' traits: the Weapon Traits pop-up (<see cref="WeaponTraitsPopup"/>), opened from the Weapon pane and a weapon
/// card's menu, for the weapon or for the weapons shown. What a weapon's ticks change of it is kept in the open mod with its
/// other changes (<see cref="WeaponValues.Traits"/>, <see cref="WeaponValues.EffectsGiven"/>), and the mod's own traits, made and
/// changed in the pop-up, beside its specialties (<see cref="Mod.WeaponTraits"/>). WARNO only: Steel Division 2 has none.
/// </summary>
public partial class UnitsPage
{
    /// <summary>
    /// The open mod's traits the Armory makes the rules of, when the mod is for the source's game and that game has them
    /// (WARNO). Those made editable (<see cref="ModWeaponTrait.KeptByHand"/>) are its rules' own, no longer changed here.
    /// </summary>
    private IReadOnlyList<ModWeaponTrait> OwnTraitsShown => Game != GameTitle.Warno || OpenMod.Game != Game ? [] : [.. OpenMod.WeaponTraits.Where(trait => !trait.KeptByHand)];

    /// <summary>The open mod's traits whose rules were made editable.</summary>
    private IReadOnlyList<ModWeaponTrait> KeptTraits => [.. OpenMod.WeaponTraits.Where(trait => trait.KeptByHand)];

    /// <summary>
    /// The traits the Armory names and draws, by token: those the game and the mods that are on describe, the open mod's as it
    /// has them now, in place of what its rules gave when the mods were last applied.
    /// </summary>
    private IReadOnlyDictionary<string, WeaponTrait> TraitsShown
    {
        get
        {
            IReadOnlyDictionary<string, WeaponTrait> described = loaded?.Catalog.Traits ?? new Dictionary<string, WeaponTrait>();
            if (described.Count == 0 || (OwnTraitsShown.Count == 0 && KeptTraits.Count == 0)) return described;
            var shown = new Dictionary<string, WeaponTrait>(described, StringComparer.Ordinal);
            IReadOnlyList<WeaponTraitPopup.GameIcon> icons = GameTraitIcons();
            // a kept one is as its rules make it, but for its own picture, which only the mod's files have
            foreach (ModWeaponTrait kept in KeptTraits)
                if (shown.TryGetValue(kept.Name, out WeaponTrait? ruled) && ruled.PictureSource is null) shown[kept.Name] = ruled with { PictureSource = WeaponTraitsPopup.IconOf(kept, icons) };
            foreach (ModWeaponTrait trait in OwnTraitsShown)
                if (trait.Removed) shown.Remove(trait.Name);
                else shown[trait.Name] = new WeaponTrait(trait.Name, trait.Title, WeaponTraitsPopup.IconOf(trait, icons)) { Description = trait.Description, Texture = trait.GameTexture, InFilter = trait.InFilter };
            return shown;
        }
    }

    /// <summary>The game's traits' icons, once each, for New Trait's Game's….</summary>
    private List<WeaponTraitPopup.GameIcon> GameTraitIcons() =>
        [.. (gameUnits?.Catalog.Traits ?? new Dictionary<string, WeaponTrait>()).Values.Where(trait => trait.Texture is not null && trait.PictureSource is not null)
            .DistinctBy(trait => trait.Texture, StringComparer.OrdinalIgnoreCase).Select(trait => new WeaponTraitPopup.GameIcon(trait.Name, trait.Texture!, trait.PictureSource!))];

    /// <summary>Where a trait is from: "Game" for the source's own, else the mods whose rules describe it.</summary>
    private string TraitSource(string name)
    {
        if (gameUnits?.Catalog.Traits?.ContainsKey(name) == true) return Texts.Get("Units.Specialties.Game");
        if (OpenMod.WeaponTraits.Any(trait => trait.Name == name)) return OpenMod.Name;
        IReadOnlyList<string> mods = unitsByRules?.TraitMods ?? [];
        return mods.Count == 0 ? Texts.Get("Units.Specialties.Game") : string.Join(", ", mods);
    }

    /// <summary>
    /// The game's weapons with the traits they show before the mod's Armory changes: a rule of the user's own may give a weapon
    /// others, which its ticks then start from.
    /// </summary>
    private List<Weapon> WeaponsBeforeTicks()
    {
        Dictionary<string, Weapon> byRules = new(StringComparer.Ordinal);
        foreach (Weapon weapon in unitsByRules?.Catalog.Weapons ?? []) byRules.TryAdd(weapon.Descriptor, weapon);
        return [.. GameWeapons.Select(weapon => byRules.TryGetValue(weapon.Descriptor, out Weapon? ruled) && !ruled.Traits.SequenceEqual(weapon.Traits, StringComparer.Ordinal) ? weapon with { Traits = ruled.Traits } : weapon)];
    }

    /// <inheritdoc/>
    public void OpenTraits(IReadOnlyList<Weapon> weapons, string? what, FrameworkElement at)
    {
        List<Weapon> changeable = [.. weapons.Where(weapon => CanChangeWeapon(weapon) && WhyValueCannotChange(weapon, WeaponField.Traits) is null)];
        if (changeable.Count == 0 || TraitsShown.Count == 0 || RefusedBeforeOpening()) return;
        List<Weapon> game = WeaponsBeforeTicks();
        var workings = new TraitWorkings(game, DamageLevels);
        var now = new TraitEffects(OpenMod, game, DamageLevels, workings);
        List<TraitTicks> ticks = [.. changeable.Select(weapon => TraitTicks.Of(OpenMod, weapon.Descriptor, now)).OfType<TraitTicks>()];
        if (ticks.Count == 0) return;
        HashSet<string> chosen = [.. ticks.Select(each => each.Weapon)];

        // the weapons as they would be with what the pop-up has now: only what it changes is copied
        TraitEffects EffectsWith(IReadOnlyList<ModWeaponTrait> own, IReadOnlyList<ModAbility> abilities, IReadOnlyList<TraitTicks> changed)
        {
            var trial = new Mod
            {
                Name = OpenMod.Name, Game = OpenMod.Game, Presets = OpenMod.Presets, WeaponTraits = [.. own, .. KeptTraits], Abilities = [.. abilities, .. OpenMod.Abilities.Where(ability => ability.KeptByHand)],
                WeaponEdits = [.. OpenMod.WeaponEdits.Select(edit => chosen.Contains(edit.Descriptor) ? edit.Copy() : edit)], Weapons = [.. OpenMod.Weapons.Select(copy => chosen.Contains(copy.Descriptor) ? copy.Copy() : copy)],
            };
            foreach (TraitTicks each in changed) each.WriteTo(trial);
            return new TraitEffects(trial, game, DamageLevels, workings);
        }

        var host = new WeaponTraitsPopup.Host(OpenMod.Name, OwnTraitsShown, [.. OpenMod.Abilities.Where(ability => !ability.KeptByHand)], GameTraitIcons(), picture => KeepPicture(picture, WriteTraitIcon),
            gameUnits?.Catalog.Traits ?? new Dictionary<string, WeaponTrait>(),
            name => GameWeapons.Count(weapon => weapon.Traits.Contains(name) && !chosen.Contains(weapon.Descriptor) && WeaponEdit.Of(OpenMod, weapon.Descriptor) is null), EffectsWith,
            field => WeaponChoice.Of(field)?.Used(GameWeapons) ?? [], (ability, others) => ButtonPlaceOf(ability, others, changeable), KeptTraits, [.. OpenMod.Abilities.Where(ability => ability.KeptByHand)])
        {
            GameAbilities = gameUnits?.Catalog.Abilities ?? new Dictionary<string, GameAbilityParts>(), EffectEdits = OpenMod.EffectEdits,
            AbilitiesByRules = AbilitiesByRules,
            FileOf = weapon => changeable.FirstOrDefault(each => each.Descriptor == weapon)?.File ?? WeaponTraitPopup.WeaponsFile,
        };
        string subtitle = (what ?? changeable[0].Name) + " · " + OpenMod.Name;
        WeaponTraitsPopup.Open(at, ticks, subtitle, [.. TraitsShown.Values], TraitSource, host, ChangeTraits);
    }

    /// <summary>
    /// Where the button of an ability being made or changed goes, among the mod's others, and the game's orders its units have:
    /// the units that carry the weapons the pop-up is open for, and every other one a specialty gives it.
    /// </summary>
    private AbilityPopup.ButtonPlace ButtonPlaceOf(ModAbility ability, IReadOnlyList<ModAbility> others, IReadOnlyList<Weapon> weapons)
    {
        HashSet<string> carriers = [.. weapons.SelectMany(weapon => weapon.Users)];
        List<Unit> own = [.. AllUnits.Where(unit => carriers.Contains(unit.Descriptor))];
        IReadOnlyCollection<Unit> UnitsOf(ModAbility each)
        {
            IReadOnlyCollection<Unit> with = OnOrder.UnitsWith(each, OpenMod.Specialties, AllUnits);
            return ReferenceEquals(each, ability) ? [.. own.Concat(with).DistinctBy(unit => unit.Descriptor)] : with;
        }
        return new(OnOrder.SpotsOf([.. others, ability], UnitsOf).GetValueOrDefault(ability.Name), UnitsOf(ability).Aggregate(SpecialOrders.None, (orders, unit) => orders | unit.SpecialOrders));
    }

    /// <summary>
    /// What Done in Weapon Traits keeps, with one Undo: the game's traits restored and those deleted, the mod's own made, changed,
    /// renamed or deleted, its abilities, and then the ticks of the weapons it was open for.
    /// </summary>
    private void ChangeTraits(WeaponTraitsPopup.Changes popup) => ChangeDivisions(mod =>
    {
        if (popup.EffectEdits is { } numbers) mod.EffectEdits = [.. numbers];
        foreach (string name in popup.Restored) ModWeaponTrait.Restore(mod, name, GameWeapons);
        if (popup.Abilities is not null) mod.Abilities = [.. popup.Abilities.Select(ability => ability.Copy()), .. mod.Abilities.Where(ability => ability.KeptByHand)];
        if (popup.Own is not null)
        {
            ModWeaponTrait.RenameAndDelete(mod, popup.Renamed, [.. popup.Deleted.Keys.Where(name => mod.WeaponTraits.Any(trait => trait.Name == name && !trait.EditsGame))], WeaponsBeforeTicks());
            // those kept by hand stay as they are, unless the pop-up made a change to the same game one
            Dictionary<string, ModWeaponTrait> before = mod.WeaponTraits.Where(trait => trait.Removed).ToDictionary(trait => trait.Name);
            mod.WeaponTraits = [.. popup.Own.Select(trait => trait.Copy()), .. mod.WeaponTraits.Where(kept => kept.KeptByHand && !popup.Own.Any(own => own.Name == kept.Name))];
            foreach (ModWeaponTrait trait in mod.WeaponTraits.Where(trait => trait.Removed).ToList())
            {
                // one deleted before keeps which weapons it was taken off
                List<string>? wasOn = before.GetValueOrDefault(trait.Name)?.TakenFrom;
                if (!popup.Deleted.TryGetValue(trait.Name, out bool fromOthers)) trait.TakenFrom = wasOn ?? trait.TakenFrom;
                else if (gameUnits?.Catalog.Traits?.GetValueOrDefault(trait.Name) is WeaponTrait game)
                {
                    ModWeaponTrait.Delete(mod, trait.Name, game, GameWeapons, fromOthers);
                    // restored in the pop-up and deleted again: the weapons it was taken off then are still to have it back
                    if (wasOn is not null) trait.TakenFrom = [.. wasOn.Union(trait.TakenFrom ?? [], StringComparer.Ordinal)];
                }
            }
        }
        foreach (TraitTicks ticks in popup.Ticks) ticks.WriteTo(mod);
        // an ability deleted there is no longer given by anything
        if (popup.Abilities is not null) AbilityChangeRules.LetGoOfMissing(mod);
    });

    /// <summary>Writes a picture as a trait icon the size of the game's, twice as wide as it is high, a plain .png.</summary>
    private static bool WriteTraitIcon(string source, string target) => WriteIcon(source, target, WeaponTraitChangeRules.IconWidth, WeaponTraitChangeRules.IconHeight);
}
