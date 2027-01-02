using System.Globalization;
using System.Text.RegularExpressions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// A unit's changes to its weapons (<see cref="LoadoutChange"/>): what they make of its loadout, as the Armory shows it,
/// which swaps the game takes, and the actions that make them in the unit's own loadout. The changes are by places in
/// the loadout as the game has it, so the actions go in an order that keeps those places right: the weapons taken off
/// first (each found by its text), then the swaps and the numbers of weapons (each place less the weapons taken off
/// before it on its turret), then the ammo boxes' salvos, then the weapons added, each after its turret's own, with an
/// ammo box of its own. Steel Division 2's loadouts are written with its own names and forms: ammunition named "~/Ammo_X",
/// the box as SalvoStockIndex, in the first of the places its list of 29 leaves unused (-1), with an entry of
/// SalvoIsMainSalvo for it; it has no number of a weapon at one place (NbWeapons), which is part of the weapon itself
/// there ("Ammo_Thompson_x2").
/// </summary>
public static class LoadoutRules
{
    /// <summary>Where the game keeps its loadouts and ammunition, as a unit and a loadout name them.</summary>
    public const string ReferencePrefix = "$/GFX/Weapon/";

    /// <summary>
    /// How Steel Division 2 names them: a unit its loadout as "$/GFX/Everything/WeaponDescriptor_X", a loadout its
    /// ammunition as "~/Ammo_X" (see the Steel Division 2 notes, sections 2.1 and 3.1).
    /// </summary>
    private const string SteelDivisionLoadoutPrefix = "$/GFX/Everything/", SteelDivisionAmmunitionPrefix = "~/";

    /// <summary>A loadout as a unit names it in a game: "$/GFX/Weapon/X" in WARNO, "$/GFX/Everything/X" in Steel Division 2.</summary>
    public static string LoadoutReference(string loadout, GameTitle? game) =>
        (game == GameTitle.SteelDivision2 ? SteelDivisionLoadoutPrefix : ReferencePrefix) + loadout;

    /// <summary>An ammunition as a loadout names it in a game: "$/GFX/Weapon/X" in WARNO, "~/X" in Steel Division 2.</summary>
    public static string AmmunitionReference(string ammunition, GameTitle? game) =>
        (game == GameTitle.SteelDivision2 ? SteelDivisionAmmunitionPrefix : ReferencePrefix) + ammunition;

    /// <summary>
    /// Whether a kind of change (<see cref="LoadoutChange"/>) can be written for a game: all of them for WARNO; for
    /// Steel Division 2 all but the number of a weapon at one place, which it does not keep in the loadout.
    /// </summary>
    public static bool Writes(GameTitle game, string kind) => game != GameTitle.SteelDivision2 || kind != LoadoutChange.Count;

    /// <summary>What a weapon added writes for its ammo box and its number, filled in when the rules are made.</summary>
    public const string AmmoBoxBlank = "{AmmoBox}", NumberBlank = "{Number}";

    private const string Separator = ActionApplier.PathSeparator;

    /// <summary>
    /// The name of a unit's own loadout, made from its descriptor as the game names its own:
    /// "Descriptor_Unit_M1A1_Abrams_US" has "WeaponDescriptor_EZ_M1A1_Abrams_US", and a unit the mod adds,
    /// "Descriptor_Unit_EZ_Hunter_US", has "WeaponDescriptor_EZ_Hunter_US" ("Descriptor_Unit_EZ2_Hunter_US",
    /// "WeaponDescriptor_EZ2_Hunter_US"). The EZ is the unit's prefix (<see cref="Units.UnitValues.NamePrefix"/>).
    /// </summary>
    public static string OwnLoadoutName(string unitDescriptor, string prefix = Units.ModUnit.DefaultNamePrefix)
    {
        string rest = unitDescriptor.StartsWith("Descriptor_Unit_", StringComparison.Ordinal) ? unitDescriptor["Descriptor_Unit_".Length..] : unitDescriptor;
        if (rest.StartsWith(prefix + "_", StringComparison.Ordinal)) rest = rest[(prefix.Length + 1)..];
        else if (System.Text.RegularExpressions.Regex.IsMatch(rest, "^" + prefix + @"\d+_")) return "WeaponDescriptor_" + rest;
        return "WeaponDescriptor_" + prefix + "_" + rest;
    }

    /// <summary>
    /// A loadout with the changes made, under another name: the weapons taken off gone, the swapped ones and the
    /// numbers changed, the boxes' salvos changed, the turrets added after the unit's own, and the weapons added after
    /// their turret's own, each with an ammo box of its own and the next weapon number, in the order they were added, as
    /// the rules number them (<see cref="ActionsFor"/>).
    /// </summary>
    public static Loadout Changed(Loadout loadout, IReadOnlyList<LoadoutChange> changes, string name)
    {
        var boxes = new List<int>(loadout.AmmoBoxes);
        foreach (LoadoutChange salvos in changes.Where(change => change.Kind == LoadoutChange.Salvos && change.Mount < boxes.Count))
            boxes[salvos.Mount] = salvos.Number;
        int number = loadout.HighestWeaponNumber;
        using IEnumerator<int> freeBoxes = FreeBoxes(loadout).GetEnumerator();
        var added = new List<(LoadoutChange Add, int Box, int Number)>();
        foreach (LoadoutChange add in changes.Where(change => change.Kind == LoadoutChange.Add))
        {
            freeBoxes.MoveNext();
            int box = freeBoxes.Current;
            if (box < boxes.Count) boxes[box] = add.Number;
            else boxes.Add(add.Number);
            added.Add((add, box, ++number));
        }
        var turrets = new List<LoadoutTurret>();
        foreach (LoadoutTurret turret in loadout.Turrets.Concat(AddedTurrets(changes)))
        {
            var mounts = new List<LoadoutMount>();
            foreach (LoadoutMount mount in turret.Mounts)
            {
                if (changes.Any(change => change.Kind == LoadoutChange.Remove && change.Turret == turret.Index && change.Mount == mount.Index)) continue;
                LoadoutChange? swap = LastAt(changes, LoadoutChange.Swap, mount);
                LoadoutChange? count = LastAt(changes, LoadoutChange.Count, mount);
                mounts.Add(mount with { Index = mounts.Count, Ammunition = swap?.Ammunition ?? mount.Ammunition, Count = count?.Number ?? mount.Count });
            }
            foreach ((LoadoutChange add, int box, int weapon) in added.Where(each => each.Add.Turret == turret.Index))
                mounts.Add(new LoadoutMount(turret.Index, mounts.Count, add.Ammunition, box, AddedCount(add), "", weapon));
            turrets.Add(turret with { Mounts = mounts, Motion = AimedMotion(turret, changes) });
        }
        return loadout with { Descriptor = name, AmmoBoxes = boxes, Turrets = turrets };
    }

    // ---- turrets added ----

    /// <summary>The kinds of turret one can add: one that does not turn, one that turns and raises its gun, and a squad's.</summary>
    public const string FixedTurret = "TTurretUnitDescriptor", TurningTurret = "TTurretTwoAxisDescriptor", SquadTurret = "TTurretInfanterieDescriptor",
        BombTurret = "TTurretBombardierDescriptor";

    /// <summary>The turrets the changes add (<see cref="LoadoutChange.NewTurret"/>), in their order, with no weapons yet.</summary>
    public static IEnumerable<LoadoutTurret> AddedTurrets(IReadOnlyList<LoadoutChange> changes) =>
        changes.Where(change => change.Kind == LoadoutChange.NewTurret).Select(TurretOf);

    /// <summary>
    /// The turrets the changes add that have a weapon added to them: only these are written, as WARNO's mod
    /// generation crashes on a turret with no weapons (MountedWeaponDescriptorList = []).
    /// </summary>
    public static IEnumerable<LoadoutChange> ArmedNewTurrets(IReadOnlyList<LoadoutChange> changes) =>
        changes.Where(change => change.Kind == LoadoutChange.NewTurret
            && changes.Any(add => add.Kind == LoadoutChange.Add && add.Turret == change.Turret));

    /// <summary>
    /// The unit's own turrets the changes leave with no weapon: each of their weapons taken off, and none added. They
    /// are taken out whole (<see cref="ActionsFor"/>), as WARNO's mod generation crashes on a turret with no weapons.
    /// </summary>
    public static IEnumerable<LoadoutTurret> EmptiedTurrets(Loadout loadout, IReadOnlyList<LoadoutChange> changes) =>
        loadout.Turrets.Where(turret => turret.Mounts.Count > 0
            && turret.Mounts.All(mount => changes.Any(change => change.Kind == LoadoutChange.Remove && change.Turret == turret.Index && change.Mount == mount.Index))
            && !changes.Any(change => change.Kind == LoadoutChange.Add && change.Turret == turret.Index));

    /// <summary>Whether taking a weapon off leaves its turret, one of the unit's own, with none (<see cref="EmptiedTurrets"/>).</summary>
    public static bool EmptiesTurret(Loadout loadout, IReadOnlyList<LoadoutChange> changes, LoadoutMount mount) =>
        EmptiedTurrets(loadout, [.. changes, new LoadoutChange(LoadoutChange.Remove, mount.Turret, mount.Index)]).Any(turret => turret.Index == mount.Turret);

    /// <summary>A turret added, as its text says: its kind, tag and how far it turns and aims.</summary>
    public static LoadoutTurret TurretOf(LoadoutChange added)
    {
        string text = added.MountText;
        string type = Regex.Match(text, @"^\s*(\w+)").Groups[1].Value;
        string tag = Regex.Match(text, @"(?m)^\s*Tag\s*=\s*[""']([^""']*)[""']") is { Success: true } found ? found.Groups[1].Value : "";
        double? Value(string property) => Regex.Match(text, @"(?m)^\s*" + property + @"\s*=\s*(-?[0-9.eE+-]+)") is { Success: true } match
            && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
        TurretMotion? motion = type == SquadTurret ? null
            : new TurretMotion(Value("AngleRotationMax"), Value("AngleRotationMinPitch"), Value("AngleRotationMaxPitch"), Value("VitesseRotation"), Value("AngleRotationBase"));
        return new LoadoutTurret(added.Turret, tag, type, []) { Motion = motion, FiresFrom = added.FiresFrom };
    }

    /// <summary>
    /// The number a turret added to a loadout takes, for its tag ("tourelle3") and its part of the model
    /// (YulBoneOrdinal): the one after the highest of the loadout's turrets and those added before it.
    /// </summary>
    public static int NextTurretNumber(Loadout loadout, IReadOnlyList<LoadoutChange> changes)
    {
        int highest = loadout.Turrets.Count + changes.Count(change => change.Kind == LoadoutChange.NewTurret);
        foreach (LoadoutTurret turret in loadout.Turrets.Concat(AddedTurrets(changes)))
            if (TurretNumber(turret.Tag) is int tagged && tagged > highest) highest = tagged;
        return highest + 1;
    }

    /// <summary>The N of a turret's tag "tourelleN"; null for another tag.</summary>
    public static int? TurretNumber(string tag) =>
        tag.StartsWith("tourelle", StringComparison.Ordinal) && int.TryParse(tag["tourelle".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>
    /// A turret added to a loadout, as NDF, with no weapon yet: a fixed one fires within its arc each way of straight
    /// ahead (<see cref="FixedTurret"/>); a turning one turns that far at its speed (<see cref="TurningTurret"/>); a
    /// squad's has neither (<see cref="SquadTurret"/>). Its tag and part of the model are its number.
    /// </summary>
    /// <param name="type">Its kind: <see cref="FixedTurret"/>, <see cref="TurningTurret"/> or <see cref="SquadTurret"/>.</param>
    /// <param name="number">Its number (<see cref="NextTurretNumber"/>).</param>
    /// <param name="arc">How far it fires or turns each way, in radians (π for all the way round).</param>
    /// <param name="up">How far its weapons aim up, in radians.</param>
    /// <param name="down">How far they aim down, in radians, as a positive number.</param>
    /// <param name="speed">How fast a turning one turns, in radians a second.</param>
    /// <param name="game">The game it is for: Steel Division 2 writes its turrets its own way (<see cref="SteelDivisionTurretText"/>).</param>
    public static string NewTurretText(string type, int number, double arc = 0, double up = 0, double down = 0, double speed = 0, GameTitle? game = null)
    {
        if (game == GameTitle.SteelDivision2) return SteelDivisionTurretText(type, number, arc, up, down, speed);
        static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        string ordinal = number.ToString(CultureInfo.InvariantCulture);
        if (type == SquadTurret)
            return type + "\n(\n    MountedWeaponDescriptorList = []\n    YulBoneOrdinal = " + ordinal + "\n)";
        // a plane's bomb bay has no arc or aim: it drops its bombs
        if (type == BombTurret)
            return type + "\n(\n    MountedWeaponDescriptorList = []\n    Tag = \"tourelle" + ordinal + "\"\n    YulBoneOrdinal = " + ordinal + "\n)";
        var text = new System.Text.StringBuilder(type).Append("\n(\n");
        if (type == TurningTurret) text.Append("    AngleRotationBase = 0\n    AngleRotationBasePitch = 0\n");
        text.Append("    AngleRotationMax = ").Append(Number(arc)).Append('\n')
            .Append("    AngleRotationMaxPitch = ").Append(Number(Pitch(up))).Append('\n')
            .Append("    AngleRotationMinPitch = ").Append(Number(Pitch(-down))).Append('\n')
            .Append("    MountedWeaponDescriptorList = []\n");
        if (type == TurningTurret) text.Append("    OutOfRangeTrackingDuration = 3.5\n");
        text.Append("    Tag = \"tourelle").Append(ordinal).Append("\"\n");
        if (type == TurningTurret) text.Append("    VitesseRotation = ").Append(Number(speed)).Append('\n');
        return text.Append("    YulBoneOrdinal = ").Append(ordinal).Append("\n)").ToString();
    }

    /// <summary>
    /// A turret added to a Steel Division 2 loadout, as the game writes its own: its tag, its index for the model's
    /// points and the names its aim is kept under all take its number; a fixed one turns the whole unit to fire.
    /// </summary>
    private static string SteelDivisionTurretText(string type, int number, double arc, double up, double down, double speed)
    {
        static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        string n = number.ToString(CultureInfo.InvariantCulture);
        if (type == SquadTurret) return type + "\n(\n    MountedWeaponDescriptorList = []\n    NbFX = 1\n)";
        var text = new System.Text.StringBuilder(type).Append("\n(\n");
        if (type == TurningTurret) text.Append("    AngleRotationBase = 0.0\n    AngleRotationBasePitch = 0.0\n");
        text.Append("    AngleRotationMax = ").Append(Number(arc)).Append('\n')
            .Append("    AngleRotationMaxPitch = ").Append(Number(up)).Append('\n')
            .Append("    AngleRotationMinPitch = ").Append(Number(-down)).Append('\n')
            .Append("    FlyingTimeAndHitPhysicalPropertyName = 'FlyingTimeAndHit").Append(n).Append("'\n")
            .Append("    MountedWeaponDescriptorList = []\n")
            .Append("    NbFX = 1\n");
        if (type == FixedTurret) text.Append("    OwnerTurnHisChassisVerticallyToAttack = True\n");
        text.Append("    Tag = 'tourelle").Append(n).Append("'\n")
            .Append("    TagIndex = ").Append(n).Append('\n')
            .Append("    TagIndexForMissileStart = ").Append(n).Append('\n')
            .Append("    TargetPositionPhysicalPropertyName = 'TargetPositionTurret").Append(n).Append("'\n");
        if (type == TurningTurret) text.Append("    VitesseRotation = ").Append(Number(speed)).Append('\n');
        return text.Append(')').ToString();
    }

    /// <summary>
    /// Takes a turret added out of a unit's changes, with the weapons added to it; the turrets added after it, and the
    /// weapons added to them, move up one place.
    /// </summary>
    public static void RemoveAddedTurret(List<LoadoutChange> changes, int turret)
    {
        changes.RemoveAll(change => change.Kind is LoadoutChange.NewTurret or LoadoutChange.Add && change.Turret == turret);
        for (int i = 0; i < changes.Count; i++)
            if (changes[i].Kind is LoadoutChange.NewTurret or LoadoutChange.Add && changes[i].Turret > turret)
                changes[i] = changes[i] with { Turret = changes[i].Turret - 1 };
    }

    // ---- a swap, and the salvos it brings ----

    /// <summary>
    /// The salvos units carry of a weapon: the number most places with as many of it have; where none has as many, what most
    /// have for each, as a squad's box grows with its weapons (26 for each M16). A box other weapons fire from too only counts
    /// where the weapon never has one of its own. Null when none of the loadouts has the weapon.
    /// </summary>
    /// <param name="loadouts">The game's loadouts.</param>
    /// <param name="ammunition">The weapon.</param>
    /// <param name="count">How many of it the place has.</param>
    public static int? UsualSalvos(IEnumerable<Loadout> loadouts, string ammunition, int count)
    {
        var places = new List<(int Count, int Salvos, bool IsShared)>();
        foreach (Loadout loadout in loadouts)
            foreach (LoadoutMount mount in loadout.Mounts)
                if (mount.Ammunition == ammunition && mount.AmmoBox < loadout.AmmoBoxes.Count && loadout.AmmoBoxes[mount.AmmoBox] > 0)
                    places.Add((Math.Max(1, mount.Count), loadout.AmmoBoxes[mount.AmmoBox], loadout.Mounts.Count(other => other.AmmoBox == mount.AmmoBox) > 1));
        if (places.Exists(place => !place.IsShared)) places.RemoveAll(place => place.IsShared);
        if (places.Count == 0) return null;
        static double MostUsual(IEnumerable<double> numbers) => numbers.GroupBy(number => number).MaxBy(group => group.Count())!.Key;
        List<double> asMany = [.. places.Where(place => place.Count == count).Select(place => (double)place.Salvos)];
        return asMany.Count > 0 ? (int)MostUsual(asMany) : Math.Max(1, (int)Math.Round(MostUsual(places.Select(place => (double)place.Salvos / place.Count)) * count));
    }

    /// <summary>
    /// Puts a weapon in a place of a loadout, kept in its changes: the loadout's own weapon there again lets go of the swap. It
    /// brings the salvos the game's units carry of it, as a weapon added does; a number of salvos typed in stays, and so does
    /// that of a box other weapons fire from too.
    /// </summary>
    /// <param name="loadout">The loadout the changes are made on.</param>
    /// <param name="changes">The changes so far.</param>
    /// <param name="mount">The place, in the loadout.</param>
    /// <param name="ammunition">The weapon put there.</param>
    /// <param name="usualSalvos">The salvos the game's units carry of a weapon, for as many of it (<see cref="UsualSalvos"/>).</param>
    public static void Swap(Loadout loadout, List<LoadoutChange> changes, LoadoutMount mount, string ammunition, Func<string, int, int?> usualSalvos)
    {
        string was = LastAt(changes, LoadoutChange.Swap, mount)?.Ammunition ?? mount.Ammunition;
        changes.RemoveAll(change => change.Kind == LoadoutChange.Swap && change.Turret == mount.Turret && change.Mount == mount.Index);
        bool isOwn = ammunition == mount.Ammunition;
        if (!isOwn) changes.Add(new LoadoutChange(LoadoutChange.Swap, mount.Turret, mount.Index, ammunition));
        if (mount.AmmoBox >= loadout.AmmoBoxes.Count || Changed(loadout, changes, "").Mounts.Count(each => each.AmmoBox == mount.AmmoBox) > 1) return;
        int count = LastAt(changes, LoadoutChange.Count, mount)?.Number ?? mount.Count;
        bool IsOfBox(LoadoutChange change) => change.Kind == LoadoutChange.Salvos && change.Mount == mount.AmmoBox;
        // typed in: another number than the weapon before brought
        if (changes.LastOrDefault(IsOfBox) is LoadoutChange given && given.Number != usualSalvos(was, count) && given.Number != usualSalvos(was, mount.Count)) return;
        changes.RemoveAll(IsOfBox);
        if (!isOwn && usualSalvos(ammunition, count) is int salvos && salvos != loadout.AmmoBoxes[mount.AmmoBox]) changes.Add(new LoadoutChange(LoadoutChange.Salvos, 0, mount.AmmoBox, Number: salvos));
    }

    /// <summary>
    /// Takes a change back: a turret added goes with the weapons added to it (<see cref="RemoveAddedTurret"/>), and
    /// with the last weapon added to it, as a turret is never left with no weapon; a swap with the salvos it brought (<see cref="Swap"/>).
    /// </summary>
    /// <param name="loadout">The loadout the changes are made on.</param>
    /// <param name="usualSalvos">The salvos the game's units carry of a weapon.</param>
    public static void TakeBack(List<LoadoutChange> changes, LoadoutChange taken, Loadout loadout, Func<string, int, int?> usualSalvos)
    {
        if (taken.Kind == LoadoutChange.Swap && loadout.Mounts.FirstOrDefault(mount => mount.Turret == taken.Turret && mount.Index == taken.Mount) is LoadoutMount place)
        {
            Swap(loadout, changes, place, place.Ammunition, usualSalvos);
            return;
        }
        TakeBack(changes, taken);
    }

    /// <summary>Takes a change that is no swap back.</summary>
    private static void TakeBack(List<LoadoutChange> changes, LoadoutChange taken)
    {
        if (taken.Kind == LoadoutChange.NewTurret)
        {
            RemoveAddedTurret(changes, taken.Turret);
            return;
        }
        changes.Remove(taken);
        if (taken.Kind == LoadoutChange.Add && changes.Any(change => change.Kind == LoadoutChange.NewTurret && change.Turret == taken.Turret)
            && !changes.Any(change => change.Kind == LoadoutChange.Add && change.Turret == taken.Turret))
            RemoveAddedTurret(changes, taken.Turret);
    }

    /// <summary>
    /// A unit's weapon changes with smoke launchers, as every vehicle of the game that has them carries them: on a fixed turret
    /// of their own after the others, and left out of the weapons shown in battle, as the order panel has a button for them.
    /// The unit's own, taken off before, are back instead.
    /// </summary>
    /// <param name="loadout">The loadout the changes are made on.</param>
    /// <param name="changes">The unit's changes to it.</param>
    /// <param name="smoke">The smoke grenades, by their ammunition's descriptor.</param>
    /// <param name="salvos">How many salvos the game's units carry of them.</param>
    /// <param name="effectTag">The flash and sound the game gives them.</param>
    public static List<LoadoutChange> WithSmoke(Loadout loadout, IReadOnlyList<LoadoutChange> changes, string smoke, int salvos, string effectTag)
    {
        if (loadout.Mounts.FirstOrDefault(mount => mount.Ammunition == smoke) is LoadoutMount own)
            return [.. changes.Where(change => !(change.Kind is LoadoutChange.Remove or LoadoutChange.Swap && change.Turret == own.Turret && change.Mount == own.Index))];
        int place = loadout.Turrets.Count + changes.Count(change => change.Kind == LoadoutChange.NewTurret);
        string turret = NewTurretText(FixedTurret, NextTurretNumber(loadout, changes), 2 * Math.PI / 3, Math.PI / 2, Math.PI / 2);
        string mount = NewMountText(smoke, effectTag);
        return
        [
            .. changes, new LoadoutChange(LoadoutChange.NewTurret, place, 0, MountText: turret),
            new LoadoutChange(LoadoutChange.Add, place, 0, smoke, mount.Insert(mount.IndexOf("    NbWeapons", StringComparison.Ordinal), "    HideInInterface = True\n"), salvos),
        ];
    }

    /// <summary>A unit's weapon changes without its smoke launchers: those added taken back, the unit's own taken off.</summary>
    /// <param name="isSmoke">Whether a weapon, by its ammunition's descriptor, is the smoke grenades or a copy of them.</param>
    /// <param name="textOf">The text of one of the loadout's mounts as the file has it (<see cref="MountText"/>), for launchers whose turret was given another weapon.</param>
    public static List<LoadoutChange> WithoutSmoke(Loadout loadout, IReadOnlyList<LoadoutChange> changes, Func<string, bool> isSmoke, Func<LoadoutMount, string?>? textOf = null)
    {
        List<LoadoutChange> left = [.. changes];
        while (left.FirstOrDefault(change => change.Kind == LoadoutChange.Add && isSmoke(change.Ammunition)) is LoadoutChange added) TakeBack(left, added);
        foreach (LoadoutMount mount in loadout.Mounts.Where(mount => isSmoke(mount.Ammunition)))
        {
            if (left.Any(change => change.Kind == LoadoutChange.Remove && change.Turret == mount.Turret && change.Mount == mount.Index)) continue;
            left.RemoveAll(change => change.Kind is LoadoutChange.Swap or LoadoutChange.Count && change.Turret == mount.Turret && change.Mount == mount.Index);
            // alone on its turret in all of the game's loadouts, so the turret goes whole and the mount's text is not needed,
            // unless a weapon was added to it
            bool staysArmed = left.Any(change => change.Kind == LoadoutChange.Add && change.Turret == mount.Turret);
            left.Add(new LoadoutChange(LoadoutChange.Remove, mount.Turret, mount.Index, MountText: staysArmed ? textOf?.Invoke(mount) ?? "" : ""));
        }
        return left;
    }

    /// <summary>
    /// The ammo boxes the weapons added get, in the order they are added: the places the loadout's list leaves unused
    /// (-1, as Steel Division 2 fills its list of 29), then new places after its last.
    /// </summary>
    public static IEnumerable<int> FreeBoxes(Loadout loadout)
    {
        for (int box = 0; box < loadout.AmmoBoxes.Count; box++)
            if (loadout.AmmoBoxes[box] == -1) yield return box;
        for (int box = loadout.AmmoBoxes.Count; ; box++) yield return box;
    }

    /// <summary>The ammo box a weapon added gets (<see cref="FreeBoxes"/>), by its place among the weapons added.</summary>
    public static int BoxOf(Loadout loadout, IReadOnlyList<LoadoutChange> changes, LoadoutChange add) =>
        FreeBoxes(loadout).ElementAt(changes.Where(change => change.Kind == LoadoutChange.Add).TakeWhile(change => change != add).Count());

    /// <summary>
    /// Puts a change in the place of another in a unit's list of changes: with no <paramref name="old"/> one, the new
    /// one is added; with no <paramref name="updated"/> one, the old one is taken out. The list's order is kept, as the
    /// weapons added are given their boxes and numbers in it.
    /// </summary>
    public static void Replace(List<LoadoutChange> changes, LoadoutChange? old, LoadoutChange? updated)
    {
        int place = old is null ? -1 : changes.IndexOf(old);
        if (place < 0)
        {
            if (updated is not null) changes.Add(updated);
        }
        else if (updated is null) changes.RemoveAt(place);
        else changes[place] = updated;
    }

    /// <summary>The last change of a kind at a place in the game's loadout; null when there is none.</summary>
    private static LoadoutChange? LastAt(IReadOnlyList<LoadoutChange> changes, string kind, LoadoutMount mount) =>
        changes.LastOrDefault(change => change.Kind == kind && change.Turret == mount.Turret && change.Mount == mount.Index);

    /// <summary>How many of a weapon added are mounted, as its text says ("NbWeapons = 2").</summary>
    public static int AddedCount(LoadoutChange add)
    {
        const string key = "NbWeapons = ";
        int start = add.MountText.IndexOf(key, StringComparison.Ordinal);
        if (start < 0) return 1;
        start += key.Length;
        int end = start;
        while (end < add.MountText.Length && char.IsAsciiDigit(add.MountText[end])) end++;
        return int.TryParse(add.MountText[start..end], NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : 1;
    }

    /// <summary>A loadout's weapons as a unit's list shows them, turret by turret, as the game's files are read.</summary>
    public static List<UnitWeapon> WeaponsOf(Loadout loadout, IReadOnlyDictionary<string, Weapon> weapons)
    {
        var carried = new List<UnitWeapon>();
        foreach (LoadoutMount mount in loadout.Mounts)
        {
            if (weapons.TryGetValue(mount.Ammunition, out Weapon? weapon)) carried.Add(weapon.ForUnit(mount.Count));
            else carried.Add(new UnitWeapon(Weapon.NameOf(mount.Ammunition), mount.Count, "", 0, null, null, null, null, mount.Ammunition, null, null));
        }
        return carried;
    }

    // ---- what can go where ----

    /// <summary>How well a weapon fits a place: as well as the weapon there, another kind of weapon, or not at all.</summary>
    public enum Fit { Fits, OtherKind, CannotGoThere }

    /// <summary>
    /// Whether a weapon can take the place of the one mounted somewhere, and why not: a missile needs a missile launcher
    /// (a place a missile is mounted); a weapon that must deploy to fire needs a place one is mounted; and weapons sharing
    /// an ammo box must fire the same number of shots a salvo (not in Steel Division 2, whose own units mix them). A weapon of another kind fires with the flash and sound
    /// of the one it replaces, unless the unit's look shows it as itself (<paramref name="showsOwn"/>).
    /// </summary>
    /// <param name="loadout">The unit's loadout, as its changes make it.</param>
    /// <param name="mount">The place, in that loadout.</param>
    /// <param name="candidate">The weapon to put there.</param>
    /// <param name="weapons">Every weapon by descriptor, for those mounted now.</param>
    /// <param name="showsOwn">Whether the unit shows a weapon as itself (<see cref="Units.WeaponLooks.ShowsOwn"/>); none for a vehicle.</param>
    /// <param name="sharedBoxesMayDiffer">Whether weapons sharing an ammo box may fire different numbers per salvo, as Steel Division 2's own units do (a fighter's air and ground cannon rounds).</param>
    /// <param name="aircraft">Whether the unit is a WARNO plane or helicopter, which takes no artillery shells or grenades (<see cref="HasArc"/>).</param>
    /// <returns>How it fits, and for one that cannot go there, the text key of the reason, with what the reason names.</returns>
    public static (Fit Fit, string Reason, string Other, double? Shots) FitOf(Loadout loadout, LoadoutMount mount, Weapon candidate, IReadOnlyDictionary<string, Weapon> weapons,
        Func<Weapon, bool?>? showsOwn = null, bool sharedBoxesMayDiffer = false, bool aircraft = false)
    {
        Weapon? now = weapons.GetValueOrDefault(mount.Ammunition);
        if (candidate.Missile is not null && now?.Missile is null) return (Fit.CannotGoThere, "Weapons.Swap.NeedsLauncher", "", null);
        if (candidate.MustDeploy && now?.MustDeploy != true) return (Fit.CannotGoThere, "Weapons.Swap.MustDeploy", "", null);
        if (aircraft && HasArc(candidate)) return (Fit.CannotGoThere, "Weapons.Swap.NoArc", "", null);
        if (DropsBombsOnly(loadout.Turrets.FirstOrDefault(turret => turret.Index == mount.Turret)) && !IsBomb(candidate))
            return (Fit.CannotGoThere, "Weapons.Swap.BombsOnly", "", null);
        foreach (LoadoutMount sharing in loadout.Mounts.Where(other => !sharedBoxesMayDiffer && other != mount && other.AmmoBox == mount.AmmoBox))
        {
            if (weapons.GetValueOrDefault(sharing.Ammunition) is Weapon shared && shared.ShotsPerSalvo != candidate.ShotsPerSalvo)
                return (Fit.CannotGoThere, "Weapons.Swap.SharedBox", shared.Name, shared.ShotsPerSalvo);
        }
        return (ShowsAsOther(now, candidate, showsOwn?.Invoke(candidate)) ? Fit.OtherKind : Fit.Fits, "", "", null);
    }

    /// <summary>
    /// Whether a weapon put in another's place is shown and fired as that one: a squad's that no squad carries, any
    /// other unit's of another kind, unless its look shows it as itself (an aircraft's that another aircraft carries).
    /// </summary>
    /// <param name="was">The weapon there before; null for none.</param>
    /// <param name="now">The weapon put there.</param>
    /// <param name="showsOwn">Whether the unit shows it as itself (<see cref="Units.WeaponLooks.ShowsOwn"/>).</param>
    public static bool ShowsAsOther(Weapon? was, Weapon now, bool? showsOwn) =>
        was is not null && showsOwn != true && (showsOwn == false || !SameKind(was, now));

    /// <summary>
    /// Whether two weapons are of one kind: the same kind where the game names both (Steel Division 2's
    /// WeaponDescriptionToken, so an SMG is not an LMG's kind), else the same sort.
    /// </summary>
    public static bool SameKind(Weapon a, Weapon b) => a.ClassFromGame && b.ClassFromGame ? a.Class == b.Class : a.Kind == b.Kind;

    /// <summary>
    /// Whether a weapon can be added to a turret, and why not: a missile only where a missile is mounted, and a weapon
    /// that must deploy only where one that must is.
    /// </summary>
    /// <param name="addedTurret">Whether the turret is one added to the unit: it takes a missile, firing from the point it was given.</param>
    /// <param name="aircraft">Whether the unit is a WARNO plane or helicopter, which takes no artillery shells or grenades (<see cref="HasArc"/>).</param>
    /// <returns>The text key of the reason; null when it can.</returns>
    public static string? WhyNotAdd(LoadoutTurret turret, Weapon candidate, IReadOnlyDictionary<string, Weapon> weapons, bool addedTurret = false, bool aircraft = false)
    {
        IEnumerable<Weapon> mounted = turret.Mounts.Select(mount => weapons.GetValueOrDefault(mount.Ammunition)).OfType<Weapon>();
        if (!addedTurret && candidate.Missile is not null && !mounted.Any(weapon => weapon.Missile is not null)) return "Weapons.Add.NeedsLauncher";
        if (candidate.MustDeploy && !mounted.Any(weapon => weapon.MustDeploy)) return "Weapons.Add.MustDeploy";
        if (aircraft && HasArc(candidate)) return "Weapons.Swap.NoArc";
        if (DropsBombsOnly(turret) && !IsBomb(candidate)) return "Weapons.Add.BombsOnly";
        // WARNO's generation stops on a bomb bay with more than one weapon
        if (DropsBombsOnly(turret) && turret.Mounts.Count > 0) return "Weapons.Add.OneBomb";
        return null;
    }

    /// <summary>
    /// Whether a turret drops bombs (TTurretBombardierDescriptor): WARNO refuses to generate a mod with any other weapon
    /// on one.
    /// </summary>
    private static bool DropsBombsOnly(LoadoutTurret? turret) => turret?.Type == BombTurret;

    /// <summary>Whether a weapon fires in an arc, as artillery shells and grenades do: WARNO refuses to generate a mod with one on a plane or a helicopter.</summary>
    public static bool HasArc(Weapon weapon) => WeaponLimits.Arcing.Contains(WeaponLimits.KindOf(weapon.FileValue("ProjectileType") ?? ""));

    /// <summary>Whether a weapon is a bomb (ProjectileType EProjectileType/Bombe).</summary>
    public static bool IsBomb(Weapon weapon) => weapon.FileValue("ProjectileType") is string type && type.EndsWith("/Bombe", StringComparison.Ordinal);

    /// <summary>A plane's way to attack (<see cref="AttackStrategyFor"/>): its name, the other that does as well (null for none), and where it goes in the plane's list.</summary>
    public sealed record AttackStrategy(string Name, string? Or, string Place);

    /// <summary>The list of a plane's ways to attack, by priority.</summary>
    public const string AttackStrategiesProperty = "AttackStrategiesDescriptorsSortedByPriority";

    /// <summary>
    /// The way a plane attacks with a weapon, as the game's planes that carry such weapons have it: a bomb by bombing
    /// (or dive bombing), a guided missile that reaches the ground by firing at the ground (or in a dive), one that
    /// reaches only aircraft by dogfighting, anything else that reaches the ground by diving. Each goes where the game's
    /// planes mostly have it: dogfighting first, bombing before diving, diving before ground missiles, ground missiles
    /// last. Null for a weapon that needs none.
    /// </summary>
    public static AttackStrategy? AttackStrategyFor(Weapon weapon)
    {
        const string Dive = "DiveAttackStrategyDescriptor", GroundMissile = "AirGroundMissileAttackStrategyDescriptor";
        string type = weapon.FileValue("ProjectileType") ?? "";
        bool reachesGround = weapon.Range > 0;
        if (type.EndsWith("/Bombe", StringComparison.Ordinal)) return new("BombAttackStrategyDescriptor", "DiveBombAttackStrategyDescriptor", "Before " + Dive);
        if (type.EndsWith("/GuidedMissile", StringComparison.Ordinal))
            return reachesGround ? new(GroundMissile, "DiveMissileAttackStrategyDescriptor", "LastIndex")
                : weapon.PlaneRange > 0 ? new("DogfightAttackStrategyDescriptor", null, "FirstIndex") : null;
        return reachesGround ? new(Dive, null, "Before " + GroundMissile) : null;
    }

    /// <summary>
    /// Whether a plane can have a way to attack with the weapons it carries: bombing needs a bomb and firing missiles at
    /// the ground a guided missile of any kind, or WARNO's generation stops; the others (dogfighting, diving) need none.
    /// </summary>
    /// <param name="way">The way, such as "BombAttackStrategyDescriptor".</param>
    /// <param name="projectiles">Its weapons' kinds of projectile (ProjectileType).</param>
    public static bool CanAttack(string way, IEnumerable<string> projectiles) => way switch
    {
        "BombAttackStrategyDescriptor" or "DiveBombAttackStrategyDescriptor" => projectiles.Any(kind => kind.EndsWith("/Bombe", StringComparison.Ordinal)),
        "AirGroundMissileAttackStrategyDescriptor" => projectiles.Any(kind => kind.EndsWith("/GuidedMissile", StringComparison.Ordinal)),
        _ => true,
    };

    /// <summary>
    /// A weapon added to a loadout, as NDF: a mounted weapon of its own ammo box and the loadout's next weapon number
    /// (filled in when the rules are made, from <see cref="AmmoBoxBlank"/> and <see cref="NumberBlank"/>), firing with
    /// the flash and sound the game gives the weapon elsewhere.
    /// </summary>
    /// <param name="ammunition">The weapon, by its ammunition's descriptor.</param>
    /// <param name="effectTag">Its flash and sound, from another unit carrying it.</param>
    /// <param name="count">How many of the weapon are mounted.</param>
    public static string NewMountText(string ammunition, string effectTag, int count = 1) =>
        "TMountedWeaponDescriptor\n(\n"
        + "    AmmoBoxIndex = " + AmmoBoxBlank + "\n"
        + "    Ammunition = " + ReferencePrefix + ammunition + "\n"
        + "    AnimateOnlyOneSoldier = True\n"
        + "    EffectTag = \"" + effectTag + "\"\n"
        + "    HandheldEquipmentKey = \"WeaponAlternative_" + NumberBlank + "\"\n"
        + "    NbWeapons = " + count.ToString(CultureInfo.InvariantCulture) + "\n"
        + "    ShowDispersion = False\n"
        + "    WeaponActiveAndCanShootPropertyName = \"WeaponActiveAndCanShoot_" + NumberBlank + "\"\n"
        + "    WeaponIgnoredPropertyName = \"WeaponIgnored_" + NumberBlank + "\"\n"
        + "    WeaponShootDataPropertyName = [\"WeaponShootData_0_" + NumberBlank + "\"]\n"
        + ")";

    /// <summary>
    /// A unit's changes to its weapons with the mod's copies its own loadout is given in place of the weapons it adds and
    /// swaps in: an added weapon is put in as one text, which the copies' own rules do not look into. Those left as they were
    /// are the copies' rules' to change (<see cref="WeaponChangeRules"/>).
    /// </summary>
    /// <param name="changes">The unit's changes.</param>
    /// <param name="copies">The weapons the mod adds.</param>
    /// <param name="own">The unit's own loadout, by its descriptor.</param>
    /// <param name="game">The game the rules are for.</param>
    public static IReadOnlyList<LoadoutChange> WithCopies(IReadOnlyList<LoadoutChange> changes, IReadOnlyList<ModWeapon> copies, string own, GameTitle? game)
    {
        if (!copies.Any(copy => copy.Loadouts.Contains(own))) return changes;
        return [.. changes.Select(change => change.Kind is LoadoutChange.Add or LoadoutChange.Swap && ModWeapon.CarriedIn(copies, change.Ammunition, own) is var now && now != change.Ammunition
            ? change with { Ammunition = now, MountText = Regex.Replace(change.MountText, Regex.Escape(AmmunitionReference(change.Ammunition, game)) + @"\b", AmmunitionReference(now, game).Replace("$", "$$", StringComparison.Ordinal)) }
            : change)];
    }

    /// <summary>
    /// A weapon added to a Steel Division 2 loadout, as NDF: the game's own mount of the weapon in another loadout, as
    /// the engine writes it, so it is shown and fires there as it does elsewhere (when it moves, at a position...); one
    /// with the game's plain values when no loadout has the weapon. It is given the weapon, the ammo box filled in when
    /// the rules are made (<see cref="AmmoBoxBlank"/>, in its SalvoStockIndex, and in SalvoStockIndex_ForInterface
    /// unless the game hides the weapon's box there with -1), and the effect tag of the turret's own weapon, a firing
    /// point the unit's model has.
    /// </summary>
    /// <param name="gameMount">The game's mount of the weapon (<see cref="MountTextOf"/>); null when none has it.</param>
    /// <param name="ammunition">The weapon, by its ammunition's descriptor.</param>
    /// <param name="effectTag">The effect tag of the turret's own weapon, such as "weapon_effet_tag1".</param>
    public static string SteelDivisionMountText(string? gameMount, string ammunition, string effectTag)
    {
        string text = gameMount ?? SteelDivisionPlainMount;
        text = Regex.Replace(text, @"(?m)^([ \t]*Ammunition[ \t]*=[ \t]*)[^ \t\r\n]+", "${1}" + SteelDivisionAmmunitionPrefix + ammunition);
        text = Regex.Replace(text, @"(?m)^([ \t]*EffectTag[ \t]*=[ \t]*)(['""])[^'""]*['""]", "${1}${2}" + effectTag + "${2}");
        text = Regex.Replace(text, @"(?m)^([ \t]*SalvoStockIndex[ \t]*=[ \t]*)-?[0-9]+", "${1}" + AmmoBoxBlank);
        // a colour on one line, as the game writes it: D3DRGBA[0,0,0,0]
        text = Regex.Replace(text, @"D3DRGBA\[\s*([0-9]+),\s*([0-9]+),\s*([0-9]+),\s*([0-9]+),?\s*\]", "D3DRGBA[$1,$2,$3,$4]");
        return Regex.Replace(text, @"(?m)^([ \t]*SalvoStockIndex_ForInterface[ \t]*=[ \t]*)[0-9]+", "${1}" + AmmoBoxBlank);
    }

    /// <summary>A Steel Division 2 mount with the game's plain values, as its loadouts write one that shows nothing extra.</summary>
    private const string SteelDivisionPlainMount = """
        TMountedWeaponDescriptor
        (
            Ammunition = ~/Ammo
            AnimateOnlyOneSoldier = False
            DispersionRadiusOffColor = D3DRGBA[0,0,0,0]
            DispersionRadiusOffThickness = -0.1
            DispersionRadiusOnColor = D3DRGBA[0,0,0,0]
            DispersionRadiusOnThickness = -0.1
            EffectTag = 'weapon_effet_tag1'
            IgnoreFriendlyFireOnMoveAndAttack = False
            IgnoreFriendlyFireOnReflexShoot = False
            MaxRangeDisplay_Color = D3DRGBA[0,0,0,0]
            MaxRangeDisplay_Thickness = -0.1
            MinRangeDisplay_Color = D3DRGBA[0,0,0,0]
            MinRangeDisplay_Thickness = -0.1
            OverwritedTrait_ForInterface = 0
            PowerIcon = ""
            Power_ForInterface = 0
            SalvoStockIndex = 0
            SalvoStockIndex_ForInterface = 0
            ShowDispersion = False
            ShowMaximumRange = False
            ShowMaximumRange_HA = False
            ShowMaximumRange_Projectile = False
            ShowMaximumRange_SuperWeapon = False
            ShowMaximumRange_TBA = False
            ShowMinimumRange = False
            ShowMinimumRange_HA = False
            ShowMinimumRange_Projectile = False
            ShowMinimumRange_SuperWeapon = False
            ShowMinimumRange_TBA = False
            ShowSplashRadius = False
            SplashRadiusOffColor = D3DRGBA[0,0,0,0]
            SplashRadiusOffThickness = -0.1
            SplashRadiusOnColor = D3DRGBA[0,0,0,0]
            SplashRadiusOnThickness = -0.1
            TirEnMouvement = True
            TirSurPosition = False
            WeaponNumber_ForInterface = 1
        )
        """;

    /// <summary>
    /// The first mount of a weapon in any loadout of WeaponDescriptor.ndf, written as the engine writes it: how the game
    /// mounts it, for a weapon added to a Steel Division 2 loadout (<see cref="SteelDivisionMountText"/>). Only the
    /// loadouts whose text names the weapon are read. Null when none has it.
    /// </summary>
    /// <param name="file">The file's text, read line by line.</param>
    /// <param name="ammunition">The weapon, by its ammunition's descriptor.</param>
    public static string? MountTextOf(TextReader file, string ammunition)
    {
        foreach ((string _, string text) in UnitReader.DeclarationTexts(file))
        {
            if (!text.Contains(ammunition, StringComparison.Ordinal)) continue;
            foreach (Engine.Ndf.Declaration declaration in Engine.Ndf.Parser.Parse(text).Declarations)
                foreach (Engine.Ndf.ObjectValue mount in NdfValues.AllObjects(declaration.Value))
                    if (NdfValues.Text(NdfValues.Own(mount, "Ammunition")) is string named && named == ammunition)
                        return Engine.Writing.CanonicalWriter.Write(mount).Trim();
        }
        return null;
    }

    /// <summary>
    /// A mounted weapon as WeaponDescriptor.ndf has it, written as the engine writes it: what a rule taking it out finds
    /// it by. Read from the file on the Files tab, the one the rule runs on, when the user takes the weapon off. Null when
    /// the file has no such loadout or place.
    /// </summary>
    /// <param name="file">The file's text, read line by line.</param>
    /// <param name="loadout">The loadout, by descriptor.</param>
    /// <param name="turret">The turret's place in it.</param>
    /// <param name="mount">The weapon's place on the turret.</param>
    public static string? MountText(TextReader file, string loadout, int turret, int mount)
    {
        foreach ((string name, string text) in UnitReader.DeclarationTexts(file))
        {
            if (name != loadout) continue;
            foreach (Engine.Ndf.Declaration declaration in Engine.Ndf.Parser.Parse(text).Declarations)
            {
                if (declaration.Value is not Engine.Ndf.ObjectValue manager) continue;
                IReadOnlyList<Engine.Ndf.NdfValue> turrets = NdfValues.ItemsOf(NdfValues.Own(manager, "TurretDescriptorList"));
                if (turret >= turrets.Count || turrets[turret] is not Engine.Ndf.ObjectValue turretObject) return null;
                IReadOnlyList<Engine.Ndf.NdfValue> mounts = NdfValues.ItemsOf(NdfValues.Own(turretObject, "MountedWeaponDescriptorList"));
                return mount < mounts.Count ? Engine.Writing.CanonicalWriter.Write(mounts[mount]).Trim() : null;
            }
        }
        return null;
    }

    /// <summary>
    /// The mounted weapons of several loadouts as <see cref="MountText"/> writes one, by loadout, turret and place: the
    /// file is read once for all of them.
    /// </summary>
    public static Dictionary<string, List<List<string>>> MountTexts(TextReader file, IReadOnlySet<string> loadouts)
    {
        var found = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
        foreach ((string name, string text) in UnitReader.DeclarationTexts(file))
        {
            if (!loadouts.Contains(name)) continue;
            foreach (Engine.Ndf.Declaration declaration in Engine.Ndf.Parser.Parse(text).Declarations)
                if (declaration.Value is Engine.Ndf.ObjectValue manager)
                    found[name] = [.. NdfValues.ItemsOf(NdfValues.Own(manager, "TurretDescriptorList")).Select(turret => turret is not Engine.Ndf.ObjectValue own ? new List<string>()
                        : [.. NdfValues.ItemsOf(NdfValues.Own(own, "MountedWeaponDescriptorList")).Select(mount => Engine.Writing.CanonicalWriter.Write(mount).Trim())])];
        }
        return found;
    }

    // ---- the rules' actions ----

    /// <summary>One action of the rule that changes a unit's own loadout: its target (a path), operator and value.</summary>
    public sealed record LoadoutAction(string Target, string Operator, string Value);

    /// <summary>
    /// The actions that make the changes in the unit's own loadout, a copy of <paramref name="loadout"/>, in the order
    /// that keeps the places right (see the class's summary), as the game writes its loadouts.
    /// </summary>
    /// <param name="loadout">The loadout the changes are made on.</param>
    /// <param name="changes">The unit's changes to it.</param>
    /// <param name="game">The game the rules are for; WARNO when not given.</param>
    /// <param name="mountValues">
    /// What a mounted weapon of a weapon is given besides its ammunition, by the weapon's descriptor: from WARNO v210942
    /// on, its name, text keys, picture and traits (<see cref="Weapon.MountValues"/>). A weapon put in a place, or added,
    /// is given them, so it shows as itself. None when not given.
    /// </param>
    /// <param name="isBomb">Whether a weapon, by its descriptor, is a bomb; none known when not given.</param>
    /// <param name="changedValues">
    /// The picture and traits the mod gives a weapon of the game's (<see cref="WeaponChangeRules.MountChangesFor"/>): the
    /// weapons left as they were are given them here, as the rules of the weapons only reach the game's own loadouts.
    /// </param>
    public static List<LoadoutAction> ActionsFor(Loadout loadout, IReadOnlyList<LoadoutChange> changes, GameTitle? game = null,
        Func<string, IReadOnlyList<(string Property, string Value)>>? mountValues = null, Func<string, bool>? isBomb = null,
        Func<string, IReadOnlyList<(string Property, string Value)>>? changedValues = null)
    {
        var actions = new List<LoadoutAction>();
        foreach (LoadoutChange remove in changes.Where(change => change.Kind == LoadoutChange.Remove && change.MountText != ""))
            actions.Add(new LoadoutAction(MountListPath(remove.Turret), "Remove [array]", remove.MountText));
        foreach (LoadoutChange swap in LastOfEachPlace(changes, LoadoutChange.Swap))
        {
            actions.Add(new LoadoutAction(MountPath(changes, swap) + Separator + "Ammunition", SetTo, AmmunitionReference(swap.Ammunition, game)));
            // traits are a list, which plain Set To leaves as it was
            IReadOnlyList<(string Property, string Value)> shows = mountValues?.Invoke(swap.Ammunition) ?? [];
            // what the weapon it replaces is shown with; none when that one is not known
            List<string> had = shows.Count > 0 && loadout.Mounts.FirstOrDefault(mount => mount.Turret == swap.Turret && mount.Index == swap.Mount) is LoadoutMount place
                ? [.. mountValues!(place.Ammunition).Select(value => value.Property)] : [];
            foreach ((string property, string value) in shows)
                actions.Add(new LoadoutAction(MountPath(changes, swap) + Separator + property, had.Count > 0 && !had.Contains(property) ? "Add Property" : property == Weapon.TraitsProperty ? SetWhole : SetTo, value));
            // what only the weapon it replaces is shown with goes with that one: a flamethrower has no caliber
            foreach (string property in had.Except(shows.Select(value => value.Property)))
                actions.Add(new LoadoutAction(MountPath(changes, swap) + Separator + property, ActionApplier.RemovePropertyOperator, ""));
        }
        foreach (LoadoutMount mount in changedValues is null ? [] : loadout.Mounts.Where(mount => LastAt(changes, LoadoutChange.Remove, mount) is null && LastAt(changes, LoadoutChange.Swap, mount) is null))
            foreach ((string property, string value) in changedValues!(mount.Ammunition))
                actions.Add(new LoadoutAction(MountPath(changes, new LoadoutChange("", mount.Turret, mount.Index)) + Separator + property, property == Weapon.TraitsProperty ? SetWhole : SetTo, value));
        // a game with no number of a weapon at one place gets none written
        IEnumerable<LoadoutChange> counts = Writes(game ?? GameTitle.Warno, LoadoutChange.Count) ? LastOfEachPlace(changes, LoadoutChange.Count) : [];
        foreach (LoadoutChange count in counts)
            actions.Add(new LoadoutAction(MountPath(changes, count) + Separator + "NbWeapons", SetTo, count.Number.ToString(CultureInfo.InvariantCulture)));
        // a turret's arc and aim, each value changed: one the game's turret does not say is added to it
        foreach (LoadoutChange aim in changes.Where(change => change.Kind == LoadoutChange.Aim && change.Turret < loadout.Turrets.Count)
                     .GroupBy(change => change.Turret).Select(group => group.Last()))
            foreach ((string property, double value, bool had) in AimValues(loadout.Turrets[aim.Turret], aim))
                actions.Add(new LoadoutAction(TurretPath(aim.Turret) + Separator + property, had ? SetTo : "Add Property", Decimal(value)));
        foreach (LoadoutChange salvos in changes.Where(change => change.Kind == LoadoutChange.Salvos && change.Mount < loadout.AmmoBoxes.Count)
                     .GroupBy(change => change.Mount).Select(group => group.Last()))
            actions.Add(new LoadoutAction("Salves" + Separator + "Index" + salvos.Mount.ToString(CultureInfo.InvariantCulture), SetTo, salvos.Number.ToString(CultureInfo.InvariantCulture)));
        // a turret added is written with the weapons added to it, as an object inserted whole is not walked into; one
        // with none is left out (ArmedNewTurrets)
        IReadOnlyList<LoadoutChange> turrets = Writes(game ?? GameTitle.Warno, LoadoutChange.NewTurret)
            ? [.. ArmedNewTurrets(changes)] : [];
        var turretMounts = turrets.ToDictionary(turret => turret.Turret, _ => new List<string>());
        var mountActions = new List<LoadoutAction>();
        int number = loadout.HighestWeaponNumber;
        int mainSalvos = loadout.MainSalvoCount ?? 0;
        using IEnumerator<int> freeBoxes = FreeBoxes(loadout).GetEnumerator();
        foreach (LoadoutChange add in changes.Where(change => change.Kind == LoadoutChange.Add))
        {
            number++;
            freeBoxes.MoveNext();
            int box = freeBoxes.Current;
            string salvos = add.Number.ToString(CultureInfo.InvariantCulture);
            // a place the list leaves unused (-1) is filled; a list with none gets a place after its last
            if (box < loadout.AmmoBoxes.Count) actions.Add(new LoadoutAction("Salves" + Separator + "Index" + box.ToString(CultureInfo.InvariantCulture), SetTo, salvos));
            else actions.Add(new LoadoutAction("Salves", "Insert [array]", "LastIndex: " + salvos));
            // Steel Division 2 keeps an entry of SalvoIsMainSalvo for each box in use
            if (loadout.MainSalvoCount is not null)
                for (; mainSalvos <= box; mainSalvos++) actions.Add(new LoadoutAction("SalvoIsMainSalvo", "Insert [array]", "LastIndex: False"));
            string mount = WithMountValues(add.MountText, mountValues?.Invoke(add.Ammunition) ?? [])
                .Replace(AmmoBoxBlank, box.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace(NumberBlank, number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            if (turretMounts.TryGetValue(add.Turret, out List<string>? onAdded)) onAdded.Add(mount);
            else mountActions.Add(new LoadoutAction(MountListPath(add.Turret), "Insert [array]", "LastIndex: " + mount));
        }
        foreach (LoadoutChange turret in turrets)
            actions.Add(new LoadoutAction("TurretDescriptorList", "Insert [array]", "LastIndex: " + WithMounts(WithinRightAngle(turret.MountText), turretMounts[turret.Turret])));
        actions.AddRange(mountActions);
        // Steel Division 2's generation stops on a turret with a weapon that fires without a break and no name for the place of
        // its target: one given its first such weapon is given the two names all of the game's have
        if (game == GameTitle.SteelDivision2)
            foreach (LoadoutTurret turret in loadout.Turrets.Where(turret => !turret.HasTargetPosition
                && changes.Where(change => change.Kind == LoadoutChange.Add).Concat(LastOfEachPlace(changes, LoadoutChange.Swap)).Any(change => change.Turret == turret.Index && FiresWithoutBreak(change))))
            {
                string own = NumberInNames(turret).ToString(CultureInfo.InvariantCulture);
                actions.Add(new LoadoutAction(TurretPath(turret.Index) + Separator + "FlyingTimeAndHitPhysicalPropertyName", "Add Property", "'FlyingTimeAndHit" + own + "'"));
                actions.Add(new LoadoutAction(TurretPath(turret.Index) + Separator + TargetPositionProperty, "Add Property", "'TargetPositionTurret" + own + "'"));
            }
        // WARNO refuses a loadout holding bombs that does not say how they fall: one given its first gets the game's own
        if ((game ?? GameTitle.Warno) == GameTitle.Warno && !loadout.HasBombTrajectory && isBomb is not null
            && changes.Any(change => change.Kind is LoadoutChange.Add or LoadoutChange.Swap && isBomb(change.Ammunition)))
            actions.Add(new LoadoutAction(BombTrajectoryProperty, "Add Property", DefaultBombTrajectory));
        // a turret of the unit's own left with no weapon is taken out whole, last, so the places above stay right; it is
        // found by its tag, or with none (a squad's), by its part of the model, which no other turret of the loadout has;
        // a squad's of Steel Division 2 has neither: by its place, the last of them first
        foreach (LoadoutTurret emptied in EmptiedTurrets(loadout, changes).Reverse())
        {
            string? key = emptied.TagText ?? emptied.Bone?.ToString(CultureInfo.InvariantCulture);
            actions.Add(new LoadoutAction(key is not null ? "TurretDescriptorList" + Separator + "[" + key + "]" : TurretPath(emptied.Index), ActionApplier.RemovePropertyOperator, ""));
        }
        return actions;

        bool FiresWithoutBreak(LoadoutChange change) => Regex.IsMatch(change.MountText, @"\b" + Weapon.FiresWithoutBreak + @"\s*=\s*True")
            || mountValues?.Invoke(change.Ammunition).Contains((Weapon.FiresWithoutBreak, "True")) == true;
    }

    /// <summary>A Steel Division 2 turret's name for the place of its target, with its number.</summary>
    internal const string TargetPositionProperty = "TargetPositionPhysicalPropertyName";

    /// <summary>The number the game gives a turret in such names: its own ("tourelle2"), and for a squad's, which has none, that of its first weapon's effect tag.</summary>
    private static int NumberInNames(LoadoutTurret turret) =>
        TurretNumber(turret.Tag) ?? (turret.Mounts.Count > 0 && turret.Mounts[0].WeaponNumber > 0 ? turret.Mounts[0].WeaponNumber : turret.Index + 1);

    /// <summary>The loadout's setting for how its bombs fall, and the game's own value of it, which 191 of its loadouts use.</summary>
    public const string BombTrajectoryProperty = "BombTrajectoryConfig", DefaultBombTrajectory = "$/GFX/Weapon/DefaultBombTrajectory";

    /// <summary>A turret added's text with its weapons in its list of mounted weapons, each indented under it.</summary>
    private static string WithMounts(string turretText, IReadOnlyList<string> mounts)
    {
        if (mounts.Count == 0) return turretText;
        string list = "[\n" + string.Concat(mounts.Select(mount => "        " + mount.Replace("\n", "\n        ", StringComparison.Ordinal) + ",\n")) + "    ]";
        return turretText.Replace("MountedWeaponDescriptorList = []", "MountedWeaponDescriptorList = " + list, StringComparison.Ordinal);
    }

    private const string SetTo = "Set To [int, float, string, boolean]";
    private const string SetWhole = "Set To [list, object]";

    /// <summary>
    /// A mounted weapon's text given the values <paramref name="values"/> it does not have yet, each on a line of its
    /// own before its closing bracket (see <see cref="ActionsFor"/>'s mountValues).
    /// </summary>
    private static string WithMountValues(string mountText, IReadOnlyList<(string Property, string Value)> values)
    {
        int end = mountText.LastIndexOf(')');
        if (end < 0 || values.Count == 0) return mountText;
        var lines = new System.Text.StringBuilder();
        foreach ((string property, string value) in values)
            if (!Regex.IsMatch(mountText, @"(?m)^\s*" + Regex.Escape(property) + @"\s*="))
                lines.Append("    ").Append(property).Append(" = ").Append(value).Append('\n');
        if (lines.Length == 0) return mountText;
        string before = mountText[..end].TrimEnd(' ', '\t');
        return before + (before.EndsWith('\n') ? "" : "\n") + lines + mountText[end..];
    }

    /// <summary>
    /// The changes of a kind that still count: the last of each place, and none of a place whose weapon is taken off.
    /// </summary>
    private static IEnumerable<LoadoutChange> LastOfEachPlace(IReadOnlyList<LoadoutChange> changes, string kind) =>
        changes.Where(change => change.Kind == kind)
            .GroupBy(change => (change.Turret, change.Mount)).Select(group => group.Last())
            .Where(last => !changes.Any(change => change.Kind == LoadoutChange.Remove && change.Turret == last.Turret && change.Mount == last.Mount));

    /// <summary>
    /// The path to a mounted weapon in the unit's own loadout, once the weapons taken off are gone: its place less those
    /// taken off before it on its turret.
    /// </summary>
    private static string MountPath(IReadOnlyList<LoadoutChange> changes, LoadoutChange at)
    {
        int removedBefore = changes.Count(change => change.Kind == LoadoutChange.Remove && change.Turret == at.Turret && change.Mount < at.Mount);
        return MountListPath(at.Turret) + Separator + "Index" + (at.Mount - removedBefore).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The path to a turret's list of mounted weapons: "TurretDescriptorList > Index1 > MountedWeaponDescriptorList".</summary>
    private static string MountListPath(int turret) => TurretPath(turret) + Separator + "MountedWeaponDescriptorList";

    /// <summary>The path to a turret of a loadout: "TurretDescriptorList > Index0".</summary>
    private static string TurretPath(int turret) => "TurretDescriptorList" + Separator + "Index" + turret.ToString(CultureInfo.InvariantCulture);

    private static string Decimal(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    // ---- a turret's arc and aim changed ----

    /// <summary>The properties of a turret's arc and aim: how far it fires or turns each way, how far up, how far down (below zero).</summary>
    public const string ArcProperty = "AngleRotationMax", UpProperty = "AngleRotationMaxPitch", DownProperty = "AngleRotationMinPitch";

    /// <summary>
    /// A turret's values changed (<see cref="LoadoutChange.Aim"/>), as NDF lines: only those given, in radians; how far
    /// down below zero, as the game writes it.
    /// </summary>
    public static string AimText(double? arc, double? up, double? down)
    {
        var lines = new List<string>();
        if (arc is double turns) lines.Add(ArcProperty + " = " + Decimal(turns));
        if (up is double raised) lines.Add(UpProperty + " = " + Decimal(raised));
        if (down is double lowered) lines.Add(DownProperty + " = " + Decimal(-lowered));
        return string.Join("\n", lines);
    }

    /// <summary>The values an aim change gives its turret, each with whether the game's turret says it already.</summary>
    private static IEnumerable<(string Property, double Value, bool Had)> AimValues(LoadoutTurret turret, LoadoutChange aim)
    {
        foreach ((string property, double? had) in new[] { (ArcProperty, turret.Motion?.TurnLimit), (UpProperty, turret.Motion?.HighestPitch), (DownProperty, turret.Motion?.LowestPitch) })
            if (AimValue(aim.MountText, property) is double value) yield return (property, property == ArcProperty ? value : Pitch(value), had is not null);
    }

    /// <summary>
    /// An aim up or down held to a right angle: WARNO's generation stops above it, and 90° rounded to 4 decimals (1.5708)
    /// is above it.
    /// </summary>
    private static double Pitch(double angle) => Math.Clamp(angle, -Math.PI / 2, Math.PI / 2);

    /// <summary>A turret added's text with its aim held to a right angle (<see cref="Pitch"/>), as a mod made before may have it above.</summary>
    private static string WithinRightAngle(string turretText) =>
        Regex.Replace(turretText, @"(?m)^(\s*AngleRotationM(?:ax|in)Pitch\s*=\s*)(-?[0-9.]+)", line =>
            double.TryParse(line.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double angle) && Math.Abs(angle) > Math.PI / 2
                ? line.Groups[1].Value + Decimal(Pitch(angle)) : line.Value);

    private static double? AimValue(string text, string property) =>
        Regex.Match(text, @"(?m)^\s*" + property + @"\s*=\s*(-?[0-9.eE+-]+)") is { Success: true } match
            && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    /// <summary>How a turret turns and aims once its last aim change is made; as it was when none is.</summary>
    public static TurretMotion? AimedMotion(LoadoutTurret turret, IReadOnlyList<LoadoutChange> changes)
    {
        if (changes.LastOrDefault(change => change.Kind == LoadoutChange.Aim && change.Turret == turret.Index) is not { } aim) return turret.Motion;
        TurretMotion motion = turret.Motion ?? new TurretMotion(null, null, null, null);
        return motion with
        {
            TurnLimit = AimValue(aim.MountText, ArcProperty) ?? motion.TurnLimit,
            HighestPitch = AimValue(aim.MountText, UpProperty) ?? motion.HighestPitch,
            LowestPitch = AimValue(aim.MountText, DownProperty) ?? motion.LowestPitch,
        };
    }

    /// <summary>The path to a property of a mounted weapon of a loadout, as the game has it: "TurretDescriptorList > Index0 > MountedWeaponDescriptorList > Index1 > Name".</summary>
    public static string MountPropertyPath(LoadoutMount mount, string property) =>
        MountListPath(mount.Turret) + Separator + "Index" + mount.Index.ToString(CultureInfo.InvariantCulture) + Separator + property;
}
