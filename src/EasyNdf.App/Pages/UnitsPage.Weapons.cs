using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Weapons;
using EasyNdf.Data;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The Armory's Weapons sub-tab (<see cref="WeaponsArmory"/>): it shows the weapons of the units this tab has read, as
/// the open mod makes them, and asks this tab to show a weapon in the File Editor, to make a rule for it, to show a
/// unit that carries it, or to change it. A change to one of the source's weapons is a change of the mod's
/// (<see cref="WeaponEdit"/>), which only keeps what differs from the weapon as the game has it; a copy
/// (<see cref="ModWeapon"/>) takes its values itself. Each goes through <see cref="ChangeDivisions"/>, as every Armory
/// change does: refused when a file it is written into is not on the Files tab, otherwise saved in the mod as locked
/// rules in its Weapons preset, with Undo. Steel Division 2's weapons are changed with its own properties
/// (<see cref="SteelDivisionAmmunition"/>); what the Armory cannot write for it (its missing values, new weapons and
/// copies) is switched off with the reason.
/// </summary>
public partial class UnitsPage : IWeaponActions
{
    /// <summary>The weapons of the units shown, in the Weapons sub-tab; nothing before a source is read.</summary>
    private void ShowWeapons()
    {
        if (loaded is null) return;
        WeaponsView.Show(loaded.Catalog with { Traits = TraitsShown }, loaded.Source.Name, this, gameUnits?.VanillaWeapons ?? new HashSet<string>());
    }

    /// <inheritdoc/>
    public bool CanShowInEditor(Weapon weapon) => CanShowInEditor(weapon.File);

    /// <inheritdoc/>
    public void ShowInEditor(Weapon weapon) => ShowInEditor(weapon.Descriptor, weapon.File);

    /// <inheritdoc/>
    public void NewRuleFor(Weapon weapon) => NewRule(weapon.Name, [weapon.Descriptor], weapon.File);

    /// <inheritdoc/>
    public void ShowUnit(string descriptor)
    {
        if (loaded?.Catalog.Units.FirstOrDefault(unit => unit.Descriptor == descriptor) is Unit unit) ShowInUnits(unit);
    }

    // ---- changing weapons ----

    /// <summary>The source's weapons before the open mod's rules, which its weapon changes are made on.</summary>
    private IReadOnlyList<Weapon> GameWeapons => gameUnits?.Catalog.Weapons ?? [];

    /// <inheritdoc/>
    public bool CanChangeWeapon(Weapon weapon) => IsCopy(weapon) || GameWeapons.Any(each => each.Descriptor == weapon.Descriptor);

    /// <inheritdoc/>
    public string? WhyValueCannotChange(Weapon weapon, string field)
    {
        if (!WeaponChangeRules.Writes(Game, field)) return Texts.Get("Weapons.Pane.Off.NotInGame", ("game", Game.Name));
        if (!WeaponChangeRules.Writes(Game, field, weapon)) return Texts.Get("Weapons.Pane.Off.NoLevel", ("game", Game.Name));
        // a speed kept in the missile is changed there, which every weapon firing that missile shares
        if (MissileSpeeds.WhyNotChanged(weapon, field, IsCopy(weapon), GameWeapons) is string key) return Texts.Get(key);
        return null;
    }

    /// <inheritdoc/>
    public string? WhyWeaponsCannotBeAdded =>
        WeaponChangeRules.AddsWeapons(Game) ? null : Texts.Get("Weapons.New.NotHere", ("game", Game.Name));

    /// <inheritdoc/>
    public bool IsCopy(Weapon weapon) => OpenMod.Weapons.Any(copy => copy.Descriptor == weapon.Descriptor);

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, int>? DamageLevels => gameUnits?.Catalog.ArmorLevels;

    /// <inheritdoc/>
    public bool ChangeWeapon(Weapon weapon, string field, string typed)
    {
        string descriptor = weapon.Descriptor;
        if (field != WeaponField.Name && WhyValueCannotChange(weapon, field) is not null) return false;
        if (field == WeaponField.Name)
        {
            string name = typed.Trim();
            if (name == "" || !IsCopy(weapon)) return false;
            return ChangeDivisions(mod =>
            {
                if (CopyIn(mod, descriptor) is ModWeapon copy) copy.Name = name;
            });
        }
        if (WeaponChoice.Of(field) is WeaponChoice choice) return Choose(weapon, choice, typed);
        if (WeaponStat.Of(field) is not WeaponStat stat || stat.ValueOf(typed, weapon, DamageLevels, Texts.Catalog.Culture, Game) is not double value) return false;
        // a game that keeps the level inside the kind of damage (Steel Division 2's AP_26) is given the kind with the level
        if (field == WeaponField.DamageLevel && WeaponChangeRules.LevelAsDamageType(Game, weapon, (int)value) is string damageType)
            return ChooseNow(weapon, WeaponChoice.Of(WeaponFileValues.DamageFamily)!, damageType);
        if (IsCopy(weapon))
        {
            // a copy's value back to its original's is let go of, so only what differs is written
            double? original = WithoutOwn(weapon, field) is Weapon from ? stat.Read(from) : null;
            return ChangeDivisions(mod => CopyIn(mod, descriptor)?.Give(field, value == original ? null : value, Game));
        }
        double? before = WithoutOwn(weapon, field) is Weapon beforeChanges ? stat.Read(beforeChanges) : null;
        return ChangeDivisions(mod =>
        {
            WeaponEdit.For(mod, descriptor).Give(field, value == before ? null : value, Game);
            WeaponEdit.LetGoOfIfEmpty(mod, descriptor);
        });
    }

    /// <summary>
    /// Gives a weapon a switch or choice, as the file writes it: one of those offered only, and only where its
    /// ammunition has the value, which a rule can change. One set back to the weapon's own is let go of.
    /// </summary>
    private bool Choose(Weapon weapon, WeaponChoice choice, string written)
    {
        if (choice.Read(weapon) is null || !ChoicesFor(weapon, choice.Field).Contains(written)) return false;
        List<string> cannotDeploy = CarriersThatCannotDeploy(weapon, choice, written);
        if (cannotDeploy.Count > 0 && !riskyChoicesAllowed)
        {
            // the pane's switch goes back; it is set again if the user goes on
            _ = ChooseAfterWarning(weapon, choice, written, cannotDeploy);
            return false;
        }
        return ChooseNow(weapon, choice, written);
    }

    /// <summary>"Don't ask again during this session" was ticked in the warning before a risky choice: it is not shown again until the app restarts.</summary>
    private bool riskyChoicesAllowed;

    /// <summary>
    /// The units that carry a weapon and would have to deploy to fire it if Must deploy were switched on, but carry no
    /// other weapon that must deploy: the Swap window refuses such a weapon, and the game may not take it (tanks that
    /// stop to deploy their main gun). Names, in the order the units are listed; empty for any other choice.
    /// </summary>
    private List<string> CarriersThatCannotDeploy(Weapon weapon, WeaponChoice choice, string written)
    {
        if (choice.Field != WeaponFileValues.HasDeploymentTime || written != WeaponChoice.On || weapon.MustDeploy || loaded is null) return [];
        HashSet<string> deployingWeapons = [.. (loaded.Catalog.Weapons ?? []).Where(each => each.MustDeploy).Select(each => each.Descriptor)];
        var carriers = new HashSet<string>(weapon.Users, StringComparer.Ordinal);
        return [.. loaded.Catalog.Units
            .Where(unit => carriers.Contains(unit.Descriptor))
            .Where(unit => !unit.Weapons.Any(each => each.Ammunition != weapon.Descriptor && deployingWeapons.Contains(each.Ammunition)))
            .Select(unit => unit.Name)];
    }

    /// <summary>
    /// Warns that a choice may not work in the game, naming the units it may not work on, and makes it only when the
    /// user says they know what they are doing. Nothing is ever refused here: the user decides.
    /// </summary>
    private async Task ChooseAfterWarning(Weapon weapon, WeaponChoice choice, string written, List<string> cannotDeploy)
    {
        const int Named = 8;
        string units = string.Join(", ", cannotDeploy.Take(Named));
        if (cannotDeploy.Count > Named) units += " " + Texts.Get("Weapons.Risky.More", ("count", cannotDeploy.Count - Named));
        DialogAnswer answer = await MainView.Of(this).Messages.Ask(
            Texts.Get("Weapons.Risky.MustDeploy", ("weapon", weapon.Name), ("count", Texts.Number(cannotDeploy.Count)), ("units", units)),
            new DialogOptions { Icon = DialogIcon.Warning, Ok = Texts.Get("Weapons.Risky.GoOn"), CheckText = Texts.Get("Weapons.Risky.HideForSession") });
        if (answer.Choice != DialogChoice.Ok) return;
        if (answer.IsChecked) riskyChoicesAllowed = true;
        ChooseNow(weapon, choice, written);
    }

    /// <summary>Makes a choice of the Weapon pane, after any warning: in the mod's copy, or as a change of the source's weapon.</summary>
    private bool ChooseNow(Weapon weapon, WeaponChoice choice, string written)
    {
        string descriptor = weapon.Descriptor;
        if (IsCopy(weapon))
        {
            Weapon? original = WithoutOwn(weapon, choice.Field);
            return ChangeDivisions(mod => ChooseIn(CopyIn(mod, descriptor), original, choice.Field, written));
        }
        Weapon? before = WithoutOwn(weapon, choice.Field);
        return ChangeDivisions(mod =>
        {
            ChooseIn(WeaponEdit.For(mod, descriptor), before, choice.Field, written);
            WeaponEdit.LetGoOfIfEmpty(mod, descriptor);
        });
    }

    /// <summary>
    /// A choice given to a weapon's changes, let go of when it is the weapon's own; for WARNO with the values that go
    /// with it (<see cref="WeaponPartners"/>), so one Undo takes back them all.
    /// </summary>
    private void ChooseIn(WeaponValues? changes, Weapon? own, string field, string written)
    {
        if (changes is null) return;
        if (own is not null && Game == Data.Game.GameTitle.Warno) WeaponPartners.Choose(changes, own, field, written, GameWeapons);
        else changes.Choose(field, written == own?.FileValue(field) ? null : written);
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ChoicesFor(Weapon weapon, string field) =>
        WeaponChoice.Of(field)?.Offered(weapon, GameWeapons, DamageLevels) ?? [];

    /// <inheritdoc/>
    public bool ShowsValue(string field) => WeaponFileValues.IsShownIn(field, Game, GameWeapons);

    /// <inheritdoc/>
    public string SavedInLine => OtherGameReason is null
        ? Texts.Get("Weapons.SavedIn", ("mod", OpenMod.Name))
        : Texts.Get("Weapons.SavedIn.OtherGame", ("mod", OpenMod.Name), ("modGame", OpenMod.Game.Name));

    /// <inheritdoc/>
    public void NewWeapon()
    {
        if (WhyWeaponsCannotBeAdded is string reason)
        {
            _ = TellWhyNot(reason);
            return;
        }
        Dictionary<string, Weapon> weapons = ShownWeapons();
        List<SwapChoice> choices = [.. weapons.Values.Select(weapon => new SwapChoice(weapon, LoadoutRules.Fit.Fits, ""))];
        MainView.Of(this).SwapWeapon.Open(Texts.Get("Weapons.New.Title"), Texts.Get("Weapons.New.Where"), null, choices, IsCopy, offerCopy: false,
            (weapon, _) => CopyWeapon(weapon, Texts.Get("Weapons.Copy.DefaultName", ("weapon", weapon.Name)), []), SwapKind.New);
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> WeaponPictures => gameUnits?.Catalog.WeaponPictures ?? new Dictionary<string, string>();

    /// <inheritdoc/>
    public bool ChangePicture(Weapon weapon, string? texture)
    {
        string descriptor = weapon.Descriptor;
        if (WhyValueCannotChange(weapon, WeaponField.Picture) is not null) return false;
        if (IsCopy(weapon))
        {
            // a copy given its original's picture again keeps its original's
            string? original = OriginalOf(weapon)?.PictureTexture;
            return ChangeDivisions(mod =>
            {
                if (CopyIn(mod, descriptor) is ModWeapon copy) copy.Picture = texture == original ? null : texture;
            });
        }
        string? before = WeaponBeforeChanges(descriptor)?.PictureTexture;
        return ChangeDivisions(mod =>
        {
            WeaponEdit.For(mod, descriptor).Picture = texture == before ? null : texture;
            WeaponEdit.LetGoOfIfEmpty(mod, descriptor);
        });
    }

    /// <inheritdoc/>
    public bool HasOtherPicture(Weapon weapon) =>
        (CopyIn(OpenMod, weapon.Descriptor)?.Picture ?? WeaponEdit.Of(OpenMod, weapon.Descriptor)?.Picture) is not null;

    /// <summary>A weapon as the mod's rules make it, without its Armory changes: what a value typed back to is let go of against.</summary>
    private Weapon? WeaponBeforeChanges(string descriptor) =>
        unitsByRules?.Catalog.Weapons?.FirstOrDefault(each => each.Descriptor == descriptor) ?? GameWeapons.FirstOrDefault(each => each.Descriptor == descriptor);

    /// <summary>
    /// A weapon without the mod's own word on one of its values: what a value typed back to is let go of against. That is the
    /// value its traits make, where they change it, so the game's own value typed over theirs is kept.
    /// </summary>
    private Weapon? WithoutOwn(Weapon weapon, string field)
    {
        Weapon? before = IsCopy(weapon) ? OriginalOf(weapon) : WeaponBeforeChanges(weapon.Descriptor);
        if (before is null || !TraitEffects.Any(OpenMod)) return before;
        var trial = new Mod
        {
            Name = OpenMod.Name, Game = OpenMod.Game, Presets = OpenMod.Presets, WeaponTraits = OpenMod.WeaponTraits, Abilities = OpenMod.Abilities,
            WeaponEdits = [.. OpenMod.WeaponEdits.Select(edit => edit.Descriptor == weapon.Descriptor ? edit.Copy() : edit)], Weapons = [.. OpenMod.Weapons.Select(copy => copy.Descriptor == weapon.Descriptor ? copy.Copy() : copy)],
        };
        WeaponValues? own = (WeaponValues?)CopyIn(trial, weapon.Descriptor) ?? WeaponEdit.Of(trial, weapon.Descriptor);
        own?.Give(field, null);
        own?.Choose(field, null);
        var effects = new TraitEffects(trial, GameWeapons, DamageLevels);
        if (effects.With(weapon.Descriptor) is not Weapon with || effects.PlainOf(weapon.Descriptor) is not Weapon plain) return before;
        if (WeaponStat.Of(field) is WeaponStat stat) return stat.Read(with) is double made && made != stat.Read(plain) ? stat.Set(before, made) : before;
        return WeaponChoice.Of(field) is WeaponChoice choice && choice.Read(with) is string written && written != choice.Read(plain) ? choice.Set(before, written) : before;
    }

    /// <summary>A copy of the mod given, by its descriptor: changes are made on the mod they are given, a trial copy first.</summary>
    private static ModWeapon? CopyIn(Mod mod, string descriptor) => mod.Weapons.FirstOrDefault(copy => copy.Descriptor == descriptor);

    /// <inheritdoc/>
    public void CopyWeapon(Weapon weapon, string name, IReadOnlyList<string> loadouts)
    {
        if (WhyWeaponsCannotBeAdded is string reason)
        {
            _ = TellWhyNot(reason);
            return;
        }
        IEnumerable<string> taken = (loaded?.Catalog.Weapons ?? []).Select(each => each.Descriptor).Concat(OpenMod.Weapons.Select(copy => copy.Descriptor));
        string descriptor = ModWeapon.NewDescriptor(name, [.. taken], AppData.Current.NamePrefix);
        bool made = ChangeDivisions(mod =>
        {
            var copy = new ModWeapon { Descriptor = descriptor, MadeFrom = weapon.Descriptor, File = weapon.File, Name = name };
            mod.Weapons.Add(copy);
            ModWeapon.GiveTo(mod, copy, loadouts);
        });
        if (made) WeaponsView.SelectWhenShown(descriptor);
    }

    /// <inheritdoc/>
    public IReadOnlyList<Weapon> CopiesOf(Weapon weapon)
    {
        var descriptors = OpenMod.Weapons.Where(copy => copy.MadeFrom == weapon.Descriptor).Select(copy => copy.Descriptor).ToHashSet(StringComparer.Ordinal);
        return [.. (loaded?.Catalog.Weapons ?? []).Where(each => descriptors.Contains(each.Descriptor))];
    }

    /// <inheritdoc/>
    public Weapon? OriginalOf(Weapon weapon) =>
        CopyIn(OpenMod, weapon.Descriptor) is ModWeapon copy ? loaded?.Catalog.Weapons?.FirstOrDefault(each => each.Descriptor == copy.MadeFrom) : null;

    /// <inheritdoc/>
    public void GiveCopy(Weapon to, Weapon from, IReadOnlyList<string> loadouts)
    {
        if (loadouts.Count == 0 || WhyWeaponsCannotBeAdded is not null) return;
        string toDescriptor = to.Descriptor, fromDescriptor = from.Descriptor;
        ChangeDivisions(mod =>
        {
            // back to the weapon a copy was made from: the copy lets go of the loadouts
            if (CopyIn(mod, fromDescriptor) is ModWeapon fromCopy && fromCopy.MadeFrom == toDescriptor) ModWeapon.TakeBack(mod, fromCopy, loadouts);
            else if (CopyIn(mod, toDescriptor) is ModWeapon toCopy) ModWeapon.GiveTo(mod, toCopy, loadouts);
        });
    }

    /// <inheritdoc/>
    public Task DeleteWeapon(Weapon weapon) => DeleteWeapons([weapon]);

    /// <inheritdoc/>
    public async Task DeleteWeapons(IReadOnlyList<Weapon> weapons)
    {
        List<Weapon> copies = [.. weapons.Where(IsCopy)];
        List<Weapon> changed = [.. weapons.Where(weapon => !IsCopy(weapon) && WeaponEdit.Of(OpenMod, weapon.Descriptor) is not null)];
        if (copies.Count == 0 && changed.Count == 0)
        {
            await MainView.Of(this).Messages.Tell(weapons.Count == 1 ? Texts.Get("Weapons.Delete.GameWeapon", ("weapon", weapons[0].Name)) : Texts.Get("Weapons.Delete.GameWeapons"), DialogIcon.Error);
            return;
        }
        var question = new List<string>();
        if (copies.Count > 0) question.Add(copies.Count == 1 ? Texts.Get("Weapons.Delete.AskCopy", ("weapon", copies[0].Name)) : Texts.Count("Weapons.Delete.AskCopies", copies.Count));
        if (changed.Count > 0) question.Add(changed.Count == 1 ? Texts.Get("Weapons.Delete.AskChanged", ("weapon", changed[0].Name)) : Texts.Count("Weapons.Delete.AskChangedMany", changed.Count));
        int left = weapons.Count - copies.Count - changed.Count;
        if (left > 0) question.Add(Texts.Count("Weapons.Delete.Kept", left));
        if (!await MainView.Of(this).Messages.Confirm(string.Join("\n\n", question), Texts.Get("Units.Delete.Ok"), DialogIcon.Warning)) return;
        ChangeDivisions(mod =>
        {
            foreach (Weapon copy in copies) ModWeapon.RemoveFrom(mod, copy.Descriptor);
            foreach (Weapon weapon in changed) mod.WeaponEdits.RemoveAll(edit => edit.Descriptor == weapon.Descriptor);
        });
    }
}
