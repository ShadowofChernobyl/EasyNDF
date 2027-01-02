using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.App.Controls;
using EasyNdf.App.Files;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.App.Weapons;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Pages;

/// <summary>
/// The units' specialties: the Specialties pop-up (<see cref="SpecialtiesPopup"/>), opened from the Unit pane's
/// Specialties… button and a unit card's menu, for the unit or for the units shown. Each unit's whole list is kept in
/// the open mod (<see cref="UnitValues.Specialties"/>), as its other values are; a list set back to the unit's own lets
/// go of the change. WARNO only: Steel Division 2's units have no specialties. The open mod's own specialties
/// (<see cref="ModSpecialty"/>), made and changed in the pop-up, are listed with the others as they are in the mod.
/// </summary>
public partial class UnitsPage
{
    /// <inheritdoc/>
    public IReadOnlyList<UnitSpecialty> Specialties
    {
        get
        {
            IReadOnlyList<UnitSpecialty> described = loaded?.Catalog.Specialties ?? [];
            // those whose rules were made editable are listed as the rules make them, their own picture from the mod's files
            if (KeptSpecialties is { Count: > 0 } kept)
                described = [.. described.Select(specialty => specialty.PictureSource is null && kept.FirstOrDefault(each => each.Name == specialty.Name) is ModSpecialty byHand
                    ? specialty with { PictureSource = AsListed(byHand).PictureSource } : specialty)];
            if (OwnSpecialtiesShown.Count == 0 || described.Count == 0) return described;
            // the open mod's as it has them now, in place of what its rules gave when the mods were last applied: a game
            // one it changes in its place, one it deletes left out, its own at the end
            Dictionary<string, ModSpecialty> own = new(StringComparer.Ordinal);
            foreach (ModSpecialty specialty in OwnSpecialtiesShown) own[specialty.Name] = specialty;
            List<UnitSpecialty> listed = [];
            foreach (UnitSpecialty specialty in described)
            {
                if (!own.TryGetValue(specialty.Name, out ModSpecialty? changed)) listed.Add(specialty);
                else if (changed.EditsGame && !changed.Removed) listed.Add(AsListed(changed));
            }
            HashSet<string> names = [.. listed.Select(specialty => specialty.Name)];
            listed.AddRange(own.Values.Where(specialty => !specialty.Removed && !names.Contains(specialty.Name)).Select(AsListed));
            return listed;
        }
    }

    /// <summary>
    /// The open mod's specialties the Armory makes the rules of, when the mod is for the source's game and that game takes
    /// them (WARNO). Those made editable (<see cref="ModSpecialty.KeptByHand"/>) are its rules' own, no longer changed here.
    /// </summary>
    private IReadOnlyList<ModSpecialty> OwnSpecialtiesShown => Game != GameTitle.Warno || OpenMod.Game != Game ? []
        : KeptSpecialties.Count == 0 ? OpenMod.Specialties : [.. OpenMod.Specialties.Where(specialty => !specialty.KeptByHand)];

    /// <summary>The open mod's specialties whose rules were made editable.</summary>
    private IReadOnlyList<ModSpecialty> KeptSpecialties => OpenMod.Specialties.Any(specialty => specialty.KeptByHand) ? [.. OpenMod.Specialties.Where(specialty => specialty.KeptByHand)] : [];

    /// <summary>The game's specialties' icons, once each, for New Specialty's Game's….</summary>
    private List<SpecialtyPopup.GameIcon> GameSpecialtyIcons() =>
        [.. (gameUnits?.Catalog.Specialties ?? []).Where(specialty => specialty.Texture is not null && specialty.PictureSource is not null)
            .DistinctBy(specialty => specialty.Texture).Select(specialty => new SpecialtyPopup.GameIcon(specialty.Title, specialty.Texture!, specialty.PictureSource!))];

    /// <summary>A specialty of the open mod's as the Armory lists it: its icon a game one's, or its own picture's file.</summary>
    private UnitSpecialty AsListed(ModSpecialty specialty)
    {
        string? picture = specialty.PictureFile is string file ? ModFolders.FindPicture(file) ?? file
            : (gameUnits?.Catalog.Specialties ?? []).FirstOrDefault(game => game.Texture == specialty.GameTexture)?.PictureSource;
        return new UnitSpecialty(specialty.Name, specialty.Title, specialty.Description, picture) { Texture = specialty.GameTexture };
    }

    /// <inheritdoc/>
    public bool CanChangeSpecialties(Unit unit) =>
        Specialties.Count > 0 && CanChangeUnit(unit) && WhyValueCannotChange(unit, UnitField.Specialties) is null
        // Steel Division 2's defences have no list of them to write to
        && !UnitChangeRules.IsSteelDivisionDefence(unit.Descriptor);

    /// <inheritdoc/>
    public void OpenSpecialties(Unit unit, FrameworkElement at) => OpenSpecialties([unit], unit.Name, at);

    /// <summary>A unit's card or table row inside the element a menu was opened on (the list); the element itself when there is none.</summary>
    private static FrameworkElement PlaceOf(Unit unit, FrameworkElement at) =>
        (FrameworkElement?)WeaponsArmory.VisualsIn<UnitTile>(at).FirstOrDefault(tile => ReferenceEquals(tile.Unit, unit))
        ?? WeaponsArmory.VisualsIn<UnitTableRowView>(at).FirstOrDefault(row => ReferenceEquals(row.Unit, unit))
        ?? at;

    /// <summary>"Specialties…" and "Specialties for the Units Shown…" for a unit's menu; none where specialties cannot change.</summary>
    private MenuChoice?[] SpecialtiesChoices(Unit unit, FrameworkElement at)
    {
        if (Specialties.Count == 0) return [];
        List<Unit> changeable = [.. shown.Where(CanChangeSpecialties)];
        return
        [
            CanChangeSpecialties(unit) ? new MenuChoice(Texts.Get("Units.Specialties.Menu"), () => OpenSpecialties(unit, PlaceOf(unit, at)), Tip: Texts.Get("Units.Specialties.Menu.Tip")) : null,
            new MenuChoice(Texts.Get("Units.Specialties.MenuShown"), () => OpenSpecialties(changeable, Texts.Count("Units.Specialties.UnitsShown", changeable.Count), PlaceOf(unit, at)),
                IsEnabled: view != UnitView.Compare && changeable.Count > 0, Tip: Texts.Get("Units.Specialties.MenuShown.Tip")),
        ];
    }

    /// <summary>Specialties… for the units selected, those whose specialties can be changed; null when there are none.</summary>
    private MenuChoice? SpecialtiesOfAll(Unit clicked, IReadOnlyList<Unit> units, FrameworkElement at)
    {
        List<Unit> changeable = [.. units.Where(CanChangeSpecialties)];
        return Specialties.Count == 0 || changeable.Count == 0 ? null
            : new MenuChoice(Texts.Get("Units.Specialties.Button"), () => OpenSpecialties(changeable, Texts.Count("Units.Menu.Selected", changeable.Count), PlaceOf(clicked, at)));
    }

    /// <summary>
    /// Opens the pop-up on some units, beside the unit clicked's card (or table row) when the menu came from the list;
    /// Done gives and takes the specialties clicked, in the open mod, with one Undo.
    /// </summary>
    private void OpenSpecialties(IReadOnlyList<Unit> units, string what, FrameworkElement at)
    {
        if (units.Count == 0 || RefusedBeforeOpening()) return;
        SpecialtiesPopup.Making? making = Game == GameTitle.Warno && OpenMod.Game == Game && WhyChangesCannotBeMade() is null
            ? new SpecialtiesPopup.Making(OpenMod.Name, OwnSpecialtiesShown, GameSpecialtyIcons(), chosen => KeepPicture(chosen, WriteSpecialtyIcon),
                [.. OpenMod.Abilities.Where(ability => !ability.KeptByHand)], gameUnits?.Catalog.Specialties, StillHaveSpecialty, UnitsGivenBack, [.. AllUnits],
                KeptSpecialties, [.. OpenMod.Abilities.Where(ability => ability.KeptByHand)])
            {
                Traits = GameTraitsLearned, GameAbilities = gameUnits?.Catalog.Abilities ?? new Dictionary<string, GameAbilityParts>(), EffectEdits = OpenMod.EffectEdits,
                AbilitiesByRules = AbilitiesByRules,
            }
            : null;
        SpecialtiesPopup.Workings? workings = Game != GameTitle.Warno || OpenMod.Game != Game ? null : new(CanHaveEffect, HasEffect, UnitBeforeChanges);
        SpecialtiesPopup.Open(at, units, what + " · " + OpenMod.Name, Specialties, SpecialtySource, making, workings, changes => ChangeSpecialties(units, changes));
    }

    /// <summary>The game's abilities as the rules of the mods that are on make them, for what they add to its specialties; null while none have run.</summary>
    private AbilitiesByRules? AbilitiesByRules => unitsByRules is ModUnits made ? new(made.Catalog.Abilities, made.EffectMods) : null;

    // ---- what stands behind the game's traits ----

    /// <summary>What WARNO gives with its own traits, as learned from its units; null for another game, or while they are not read.</summary>
    private GameTraits? GameTraitsLearned => GameUnits.Select(unit => unit.Build?.Traits).FirstOrDefault(traits => traits is not null);

    /// <summary>Whether a unit has what stands behind one of the game's traits (<see cref="GameTraits"/>), whatever its card shows.</summary>
    private static bool HasEffect(Unit unit, string name) => unit.Build?.Traits.IsOn(name, unit) == true;

    /// <summary>Whether a unit can be given what stands behind one of the game's traits, or have it taken; smoke launchers also need a turret of their own.</summary>
    private bool CanHaveEffect(Unit unit, string name) => unit.Build?.Traits.Fits(name, unit) == true
        && (name != GameTraits.SmokeLaunchers || (OriginalLoadoutOf(unit) is not null && (HasEffect(unit, name) || CanAddTurret(unit))));

    /// <summary>The effects a unit is given and loses, kept with its values: those it comes without, and those it comes with.</summary>
    /// <param name="values">The unit's values in the mod.</param>
    /// <param name="unit">The unit, as shown.</param>
    /// <param name="before">The unit without the mod's change (<see cref="UnitBeforeChanges"/>).</param>
    /// <param name="effects">The traits whose effect changes, each with whether the unit is to have it.</param>
    private void KeepEffects(UnitValues values, Unit unit, Unit? before, IReadOnlyList<(string Name, bool On)> effects)
    {
        List<string> given = [.. values.EffectsGiven ?? []], taken = [.. values.EffectsTaken ?? []];
        foreach ((string name, bool on) in effects)
        {
            given.Remove(name);
            taken.Remove(name);
            bool had = before is not null && HasEffect(before, name);
            if (on != had) (on ? given : taken).Add(name);
        }
        // a unit made from another keeps what that one was given, even once that one has it no longer
        if (values is ModUnit added && GameUnits.FirstOrDefault(each => each.Descriptor == added.MadeFrom) is Unit madeFrom)
            given.AddRange(unit.Specialties.Where(name => !given.Contains(name) && !effects.Any(each => each.Name == name) && HasEffect(unit, name) && !HasEffect(madeFrom, name)));
        (values.EffectsGiven, values.EffectsTaken) = (given.Count > 0 ? given : null, taken.Count > 0 ? taken : null);
    }

    /// <summary>Smoke launchers put on a unit, or taken off it, in its weapon changes (<see cref="LoadoutRules.WithSmoke"/>).</summary>
    private void KeepSmoke(Mod mod, UnitValues values, Unit unit, bool on)
    {
        if (OriginalLoadoutOf(unit) is not Loadout original || unit.Build?.Traits.SmokeWeapon is not string smoke) return;
        bool first = values.LoadoutChanges.Count == 0;
        (int salvos, string effect) = HowGameCarries(smoke);
        values.LoadoutChanges = on ? LoadoutRules.WithSmoke(original, values.LoadoutChanges, smoke, salvos, effect)
            : LoadoutRules.WithoutSmoke(original, values.LoadoutChanges, ammunition => ammunition == smoke || mod.Weapons.Any(copy => copy.Descriptor == ammunition && copy.MadeFrom == smoke),
                mount => LoadedFile(UnitChangeRules.LoadoutsFile) is FileEntry file ? LoadoutRules.MountText(new StringReader(FileContent.Text(file)), original.Descriptor, mount.Turret, mount.Index) : null);
        string own = LoadoutRules.OwnLoadoutName(unit.Descriptor, UnitValues.PrefixOf(mod, unit.Descriptor));
        if (values.LoadoutChanges.Count == 0)
        {
            values.LoadoutFrom = null;
            if (!first) ModWeapon.LetGoOfOwnLoadout(mod, own);
        }
        else
        {
            values.LoadoutFrom ??= original.Descriptor;
            if (first) ModWeapon.FollowOwnLoadout(mod, original.Descriptor, own);
        }
    }

    /// <summary>Writes a picture as a specialty icon the size of the game's (<see cref="SpecialtyChangeRules.IconSize"/> square), a plain .png.</summary>
    private static bool WriteSpecialtyIcon(string source, string target) => WriteIcon(source, target, SpecialtyChangeRules.IconSize, SpecialtyChangeRules.IconSize);

    /// <summary>Writes a picture as an icon of a size, a plain .png: the whole picture fitted in the middle, the rest clear.</summary>
    private static bool WriteIcon(string source, string target, int across, int high)
    {
        try
        {
            BitmapFrame picture;
            using (FileStream file = File.OpenRead(source))
            {
                picture = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                picture.Freeze();
            }
            double scale = Math.Min(across / (double)picture.PixelWidth, high / (double)picture.PixelHeight);
            double width = picture.PixelWidth * scale, height = picture.PixelHeight * scale;
            var drawn = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(drawn, BitmapScalingMode.HighQuality);
            using (DrawingContext drawing = drawn.RenderOpen())
                drawing.DrawImage(picture, new Rect((across - width) / 2, (high - height) / 2, width, height));
            var icon = new RenderTargetBitmap(across, high, 96, 96, PixelFormats.Pbgra32);
            icon.Render(drawn);
            var encoder = new PngBitmapEncoder { Interlace = PngInterlaceOption.Off };
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0)));
            using FileStream written = File.Create(target);
            encoder.Save(written);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// How many units keep a specialty once the open mod deletes it: those that have it and whose specialties the mod
    /// does not set (the game's, other mods', and the mod's new units that take their maker's).
    /// </summary>
    private int StillHaveSpecialty(string name)
    {
        HashSet<string> set = [.. OpenMod.UnitEdits.Where(edit => edit.Specialties is not null).Select(edit => edit.Descriptor),
            .. OpenMod.Units.Where(unit => unit.Specialties is not null).Select(unit => unit.Descriptor)];
        return AllUnits.Count(unit => !set.Contains(unit.Descriptor) && unit.Specialties.Contains(name, StringComparer.Ordinal));
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> HiddenOrders(Unit unit)
    {
        if (Game != GameTitle.Warno || OpenMod.Game != Game || !OpenMod.Abilities.Any(OnOrder.Is)) return [];
        // the traits of its weapons can bring it an ability too, as the export places the buttons
        UnitEffects effects = EffectsOnUnits();
        return [.. OnOrder.HiddenOn(unit, OpenMod, OnOrder.SpotsOf(OpenMod, GameUnits, effects), effects).Select(hidden => Texts.Get("Units.Pane.HidesOrder",
            ("button", hidden.Button.ButtonLabel), ("order", hidden.Other?.ButtonLabel ?? AbilityPopup.OrderName(hidden.Order))))];
    }

    /// <summary>
    /// The units a game specialty the open mod deletes is given back to when it is restored: those Delete took it off;
    /// for one deleted before that was kept, those that had it and whose specialties the mod sets without it.
    /// </summary>
    private IReadOnlySet<string> UnitsGivenBack(string name) =>
        ModSpecialty.Of(OpenMod, name)?.TakenFrom is { } taken ? taken.ToHashSet()
        : AllUnits.Where(unit => !unit.Specialties.Contains(name) && UnitBeforeChanges(unit)?.Specialties.Contains(name) == true).Select(unit => unit.Descriptor).ToHashSet();

    /// <summary>Where a specialty is from: "Game" for the source's own, else the mods whose rules describe it.</summary>
    private string SpecialtySource(string name)
    {
        if (OwnSpecialtiesShown.Any(specialty => specialty.Name == name)) return OpenMod.Name;
        if (gameUnits?.Catalog.Specialties.Any(specialty => specialty.Name == name) != false) return Texts.Get("Units.Specialties.Game");
        IReadOnlyList<string> mods = unitsByRules?.SpecialtyMods ?? [];
        return mods.Count == 0 ? Texts.Get("Units.Specialties.Game") : string.Join(", ", mods);
    }

    /// <summary>
    /// Gives some specialties to units and takes others from them, in the open mod, with what stands behind them where the
    /// pop-up says so. Each unit keeps its own specialties' order; those given come after them, in the game's order. A unit given its own list back lets go of the change.
    /// The mod's own specialties made, changed or deleted in the pop-up are kept first: a new code name replaces the old
    /// in every unit of the mod that has it, and one deleted is taken off them; a game one restored is given back to the
    /// units Delete took it off.
    /// </summary>
    private bool ChangeSpecialties(IReadOnlyList<Unit> units, SpecialtiesPopup.Changes popup)
    {
        IReadOnlyList<string> given = popup.Given, taken = popup.Taken;
        // the units' lists as they are once the renames and deletions are made
        List<string> Now(IEnumerable<string> names) =>
            [.. names.Where(name => !popup.Deleted.Contains(name)).Select(name => popup.Renamed.GetValueOrDefault(name, name)).Distinct()];
        Dictionary<string, IReadOnlySet<string>> restored = popup.Own is null ? []
            : OwnSpecialtiesShown.Where(was => was.Removed && !popup.Own.Any(now => now.Name == was.Name && now.Removed)).ToDictionary(was => was.Name, was => UnitsGivenBack(was.Name));
        var changes = new List<(Unit Unit, List<string> Specialties, IReadOnlyList<string>? Before, IReadOnlyList<(string Name, bool On)> Effects)>();
        HashSet<string> chosen = [.. units.Select(unit => unit.Descriptor)];
        foreach (Unit unit in units.Concat(AllUnits.Where(unit => !chosen.Contains(unit.Descriptor) && restored.Values.Any(back => back.Contains(unit.Descriptor)) && CanChangeSpecialties(unit))))
        {
            List<string> current = Now(unit.Specialties);
            foreach ((string name, IReadOnlySet<string> back) in restored)
                if (back.Contains(unit.Descriptor)) current = ModSpecialty.WithBack(current, name, UnitBeforeChanges(unit)?.Specialties);
            List<string> specialties = !chosen.Contains(unit.Descriptor) ? current
                : [.. current.Where(name => !taken.Contains(name)), .. given.Where(name => !current.Contains(name))];
            // the effects that go with the ticks, or were chosen apart from them
            List<(string Name, bool On)> effects = popup.EffectAfter is not { } after || !chosen.Contains(unit.Descriptor) ? []
                : [.. popup.Effects.Select(name => (Name: name, On: after(unit, name))).Where(each => each.On != HasEffect(unit, each.Name))];
            if (specialties.SequenceEqual(unit.Specialties, StringComparer.Ordinal) && effects.Count == 0) continue;
            changes.Add((unit, specialties, UnitBeforeChanges(unit)?.Specialties, effects));
        }
        // a deleted one taken off the units this mod does not change yet, too
        if (popup.TakenOffAll is { Count: > 0 } off)
        {
            HashSet<string> done = [.. changes.Select(change => change.Unit.Descriptor)];
            foreach (Unit unit in AllUnits.Where(unit => !done.Contains(unit.Descriptor) && unit.Specialties.Any(off.Contains) && CanChangeSpecialties(unit)))
                changes.Add((unit, [.. Now(unit.Specialties)], UnitBeforeChanges(unit)?.Specialties, []));
        }
        if (changes.Count == 0 && popup.Own is null && popup.EffectEdits is null) return false;
        // which units each game specialty deleted now is taken off, for Restore
        HashSet<string> setByMod = [.. OpenMod.UnitEdits.Where(edit => edit.Specialties is not null).Select(edit => edit.Descriptor),
            .. OpenMod.Units.Where(unit => unit.Specialties is not null).Select(unit => unit.Descriptor), .. changes.Select(change => change.Unit.Descriptor)];
        Dictionary<string, List<string>> takenFrom = (popup.Own ?? []).Where(specialty => specialty.Removed && popup.Deleted.Contains(specialty.Name))
            .ToDictionary(specialty => specialty.Name, specialty => AllUnits.Where(unit => setByMod.Contains(unit.Descriptor) && unit.Specialties.Contains(specialty.Name))
                .Select(unit => unit.Descriptor)
                // restored in the pop-up and deleted again: the units it was taken off then are still to have it back
                .Union(OwnSpecialtiesShown.FirstOrDefault(was => was.Removed && was.Name == specialty.Name)?.TakenFrom ?? [], StringComparer.Ordinal).ToList());
        return ChangeDivisions(mod =>
        {
            if (popup.EffectEdits is { } numbers) mod.EffectEdits = [.. numbers];
            if (popup.Own is not null)
            {
                // those kept by hand stay as they are, unless the popup made a change to the same game one
                mod.Specialties = [.. popup.Own.Select(specialty => specialty.Copy()), .. mod.Specialties.Where(kept => kept.KeptByHand && !popup.Own.Any(own => own.Name == kept.Name))];
                foreach (ModSpecialty gone in mod.Specialties)
                    if (takenFrom.TryGetValue(gone.Name, out List<string>? from)) gone.TakenFrom = from;
                if (popup.Abilities is not null)
                {
                    mod.Abilities = [.. popup.Abilities.Select(ability => ability.Copy()), .. mod.Abilities.Where(ability => ability.KeptByHand)];
                    // the weapon traits that give one deleted there lose it too
                    AbilityChangeRules.LetGoOfMissing(mod);
                }
                if (popup.Renamed.Count > 0 || popup.Deleted.Count > 0)
                {
                    foreach (UnitEdit edit in mod.UnitEdits.Where(edit => edit.Specialties is not null).ToList())
                    {
                        List<string> left = Now(edit.Specialties!);
                        // the unit's own list again is no change
                        edit.Specialties = BeforeChanges(edit.Descriptor)?.Specialties.SequenceEqual(left, StringComparer.Ordinal) == true ? null : left;
                        UnitEdit.LetGoOfIfEmpty(mod, edit.Descriptor);
                    }
                    foreach (ModUnit added in mod.Units.Where(added => added.Specialties is not null)) added.Specialties = Now(added.Specialties!);
                }
            }
            foreach ((Unit unit, List<string> specialties, IReadOnlyList<string>? before, IReadOnlyList<(string Name, bool On)> effects) in changes)
            {
                UnitValues values = (UnitValues?)mod.Units.FirstOrDefault(each => each.Descriptor == unit.Descriptor) ?? UnitEdit.For(mod, unit.Descriptor);
                values.Specialties = before is not null && specialties.SequenceEqual(before, StringComparer.Ordinal) ? null : specialties;
                if (effects.Count > 0) KeepEffects(values, unit, UnitBeforeChanges(unit), effects);
                foreach ((_, bool on) in effects.Where(each => each.Name == GameTraits.SmokeLaunchers)) KeepSmoke(mod, values, unit, on);
                if (values is UnitEdit) UnitEdit.LetGoOfIfEmpty(mod, unit.Descriptor);
            }
        });
    }
}
