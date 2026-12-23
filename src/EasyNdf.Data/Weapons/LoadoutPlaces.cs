using EasyNdf.Data.Units;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// Weapon changes (<see cref="LoadoutChange"/>) are kept by places in a loadout the game made. A game update can put
/// other weapons in those places (WARNO v217301 swapped the BS-3's two shells, and gave other units another weapon or a
/// turret more), and the changes would then hit the wrong weapon without a word. So a unit's values keep the weapons its
/// loadout had (<see cref="UnitValues.LoadoutWas"/>), and after an update its changes follow them to their new places.
/// </summary>
public static class LoadoutPlaces
{
    /// <summary>A loadout's weapons by place, each with its ammo box: "Ammo_A#0,Ammo_B#1|Ammo_C#2", a turret between bars.</summary>
    public static string TextOf(Loadout loadout) =>
        string.Join("|", loadout.Turrets.Select(turret => string.Join(",", turret.Mounts.Select(mount => mount.Ammunition + "#" + mount.AmmoBox.ToString(System.Globalization.CultureInfo.InvariantCulture)))));

    private static List<List<(string Ammunition, int Box)>> Read(string text) =>
        [.. text.Split('|').Select(turret => turret.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(mount =>
        {
            int at = mount.LastIndexOf('#');
            return at < 0 ? (mount, 0) : (mount[..at], int.TryParse(mount[(at + 1)..], out int box) ? box : 0);
        }).ToList())];

    /// <summary>What following a unit's weapons did to its changes.</summary>
    /// <param name="Descriptor">The unit, by descriptor.</param>
    /// <param name="Weapons">Its weapons whose changes moved or were let go of, each once.</param>
    public sealed record Followed(string Descriptor, IReadOnlyList<WeaponMove> Weapons);

    /// <summary>A weapon whose changes moved with it, or were let go of as the unit no longer has it.</summary>
    /// <param name="Weapon">The weapon, by its ammunition's descriptor; "" for a turret's own change.</param>
    /// <param name="Turret">Its turret's place before.</param>
    /// <param name="Place">Its place on the turret before.</param>
    /// <param name="NowTurret">Its turret's place now; null when it is gone.</param>
    /// <param name="NowPlace">Its place on the turret now.</param>
    public sealed record WeaponMove(string Weapon, int Turret, int Place, int? NowTurret, int NowPlace)
    {
        /// <summary>Whether the unit no longer has it, so its change was let go of.</summary>
        public bool IsGone => NowTurret is null;
    }

    /// <summary>Keeps the weapons of the loadouts a mod's weapon changes are made on, for those that do not have them yet. Returns whether any was added.</summary>
    public static bool Remember(Mod mod, IReadOnlyDictionary<string, Loadout>? loadouts)
    {
        bool added = false;
        foreach ((_, UnitValues values) in ValuesOf(mod))
        {
            if (values.LoadoutChanges.Count == 0 || values.LoadoutWas is not null || values.LoadoutFrom is not string from || loadouts?.GetValueOrDefault(from) is not Loadout loadout) continue;
            values.LoadoutWas = TextOf(loadout);
            added = true;
        }
        return added;
    }

    private static IEnumerable<(string Descriptor, UnitValues Values)> ValuesOf(Mod mod) =>
        mod.Units.Select(unit => (unit.Descriptor, (UnitValues)unit)).Concat(mod.UnitEdits.Select(edit => (edit.Descriptor, (UnitValues)edit)));

    /// <summary>
    /// Moves a mod's weapon changes to where the game has their weapons now, and to the loadout the unit has now when the
    /// one they were made on is gone. Only from the game itself: with a mod's folder as the source, the unit has the
    /// loadout of its own there.
    /// </summary>
    /// <param name="mod">The mod, changed in place.</param>
    /// <param name="units">The game's units.</param>
    /// <param name="loadouts">The game's loadouts.</param>
    /// <param name="mountText">A mount's text as the game's file has it now, by loadout, turret and place, for the rule that takes it off; null when not found.</param>
    /// <returns>The units whose changes moved or were let go of.</returns>
    public static List<Followed> Follow(Mod mod, IReadOnlyList<Unit> units, IReadOnlyDictionary<string, Loadout>? loadouts, Func<string, int, int, string?> mountText)
    {
        var followed = new List<Followed>();
        if (loadouts is null) return followed;
        Dictionary<string, Unit>? byDescriptor = null;
        foreach ((string descriptor, UnitValues values) in ValuesOf(mod).ToList())
        {
            if (values.LoadoutChanges.Count == 0 || values.LoadoutWas is not string was || values.LoadoutFrom is not string from) continue;
            // the loadout the unit (or its model) has now, which an update may have renamed; else the one the changes were made on
            byDescriptor ??= units.GroupBy(unit => unit.Descriptor, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            string gameUnit = values is ModUnit added ? added.MadeFrom : descriptor;
            if (byDescriptor.GetValueOrDefault(gameUnit)?.WeaponSet is not string set || !loadouts.TryGetValue(set, out Loadout? now))
                if (!loadouts.TryGetValue(from, out now)) continue;
            if (now.Descriptor == from && TextOf(now) == was) continue;
            (List<LoadoutChange> changes, List<WeaponMove> moves) = Move(values.LoadoutChanges, Read(was), now, (turret, mount) => mountText(now.Descriptor, turret, mount));
            values.LoadoutChanges = changes;
            values.LoadoutFrom = changes.Count > 0 ? now.Descriptor : null;
            values.LoadoutWas = changes.Count > 0 ? TextOf(now) : null;
            if (moves.Count > 0) followed.Add(new Followed(descriptor, [.. moves.Distinct()]));
        }
        return followed;
    }

    /// <summary>
    /// The texts of the weapons a mod's changes take off, as the game's file has them now: the rule finds each by its whole
    /// text, which an update changes when it gives every mounted weapon a value more. Returns whether any was different.
    /// </summary>
    public static bool RefreshTexts(Mod mod, Func<string, int, int, string?> mountText)
    {
        bool changed = false;
        foreach ((_, UnitValues values) in ValuesOf(mod))
            for (int at = 0; at < values.LoadoutChanges.Count; at++)
            {
                LoadoutChange change = values.LoadoutChanges[at];
                if (change.Kind != LoadoutChange.Remove || values.LoadoutFrom is not string from) continue;
                if (mountText(from, change.Turret, change.Mount) is not string text || text == change.MountText) continue;
                values.LoadoutChanges[at] = change with { MountText = text };
                changed = true;
            }
        return changed;
    }

    /// <summary>The changes with their places in <paramref name="now"/>, and the weapons whose changes moved or had no place left.</summary>
    private static (List<LoadoutChange> Changes, List<WeaponMove> Moves) Move(IReadOnlyList<LoadoutChange> changes, List<List<(string Ammunition, int Box)>> was, Loadout now, Func<int, int, string?> mountText)
    {
        Dictionary<(int, int), LoadoutMount> places = PlacesNow(was, now);
        var result = new List<LoadoutChange>();
        var moves = new List<WeaponMove>();
        int? TurretNow(int turret)
        {
            if (turret >= was.Count) return now.Turrets.Count + turret - was.Count; // one the mod adds, after the unit's own
            foreach (int mount in Enumerable.Range(0, was[turret].Count))
                if (places.TryGetValue((turret, mount), out LoadoutMount? at)) return at.Turret;
            return null;
        }
        foreach (LoadoutChange change in changes)
        {
            LoadoutChange? there = null;
            switch (change.Kind)
            {
                case LoadoutChange.Swap or LoadoutChange.Count or LoadoutChange.Remove:
                    if (places.TryGetValue((change.Turret, change.Mount), out LoadoutMount? mount))
                    {
                        there = change with { Turret = mount.Turret, Mount = mount.Index };
                        if (change.Kind == LoadoutChange.Remove) there = mountText(mount.Turret, mount.Index) is string text ? there with { MountText = text } : null;
                        // the update mounts the very weapon the mod did
                        if (change.Kind == LoadoutChange.Swap && change.Ammunition == mount.Ammunition) continue;
                    }
                    break;
                case LoadoutChange.Salvos:
                    // the box of a weapon that drew from it
                    var drawing = places.Where(place => was[place.Key.Item1][place.Key.Item2].Box == change.Mount).Select(place => (int?)place.Value.AmmoBox).ToList();
                    if (drawing.Count > 0) there = change with { Mount = drawing[0]!.Value };
                    break;
                case LoadoutChange.Add:
                    if (TurretNow(change.Turret) is int turretOfAdd)
                    {
                        int before = change.Turret < was.Count ? was[change.Turret].Count : 0;
                        int own = turretOfAdd < now.Turrets.Count ? now.Turrets[turretOfAdd].Mounts.Count : 0;
                        there = change with { Turret = turretOfAdd, Mount = own + Math.Max(0, change.Mount - before) };
                    }
                    break;
                default:
                    if (TurretNow(change.Turret) is int turretNow) there = change with { Turret = turretNow };
                    break;
            }
            if (there is not null) result.Add(there);
            // said by weapon: an ammo box's change goes with the weapons that draw from it, a turret's own with the turret
            if (change.Kind is LoadoutChange.Swap or LoadoutChange.Count or LoadoutChange.Remove)
            {
                string weapon = was[change.Turret][change.Mount].Ammunition;
                if (there is null) moves.Add(new WeaponMove(weapon, change.Turret, change.Mount, null, 0));
                else if ((there.Turret, there.Mount) != (change.Turret, change.Mount)) moves.Add(new WeaponMove(weapon, change.Turret, change.Mount, there.Turret, there.Mount));
            }
            else if (there is null) moves.Add(new WeaponMove(change.Kind == LoadoutChange.Add ? change.Ammunition : "", change.Turret, change.Mount, null, 0));
            else if (there with { MountText = change.MountText } != change && change.Kind == LoadoutChange.Salvos)
            {
                ((int Turret, int Mount) from, LoadoutMount to) = places.Where(place => was[place.Key.Item1][place.Key.Item2].Box == change.Mount).Select(place => (place.Key, place.Value)).First();
                if ((to.Turret, to.Index) != from) moves.Add(new WeaponMove(was[from.Turret][from.Mount].Ammunition, from.Turret, from.Mount, to.Turret, to.Index));
            }
        }
        Renumber(result, now);
        return (result, moves);
    }

    /// <summary>
    /// Gives a turret the mod adds the next free number when the game's loadout now has a turret of that number: two of
    /// one number stop mod generation. One that turns keeps its own, as it names a part of the model.
    /// </summary>
    private static void Renumber(List<LoadoutChange> changes, Loadout now)
    {
        HashSet<int> taken = [.. now.Turrets.Select(turret => turret.Bone ?? LoadoutRules.TurretNumber(turret.Tag)).OfType<int>()];
        for (int at = 0; at < changes.Count; at++)
        {
            if (changes[at].Kind != LoadoutChange.NewTurret || System.Text.RegularExpressions.Regex.Match(changes[at].MountText, @"(?m)^\s*YulBoneOrdinal\s*=\s*(\d+)") is not { Success: true } found) continue;
            int number = int.Parse(found.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (taken.Add(number) || LoadoutRules.TurretOf(changes[at]).Type == LoadoutRules.TurningTurret) continue;
            string old = found.Groups[1].Value, next = LoadoutRules.NextTurretNumber(now, changes).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string text = changes[at].MountText.Replace("YulBoneOrdinal = " + old, "YulBoneOrdinal = " + next, StringComparison.Ordinal).Replace("\"tourelle" + old + "\"", "\"tourelle" + next + "\"", StringComparison.Ordinal);
            changes[at] = changes[at] with { MountText = text };
            taken.Add(int.Parse(next, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Where each weapon is now: at its old place when it is still there, else the one place of its name not taken by
    /// another (on its own turret first); else its old place, when a weapon the loadout did not have stands there
    /// instead (the game renamed it, or gave the unit another). A weapon found nowhere is left out.
    /// </summary>
    private static Dictionary<(int, int), LoadoutMount> PlacesNow(List<List<(string Ammunition, int Box)>> was, Loadout now)
    {
        var places = new Dictionary<(int, int), LoadoutMount>();
        var taken = new HashSet<(int, int)>();
        LoadoutMount? At(int turret, int mount) => turret < now.Turrets.Count && mount < now.Turrets[turret].Mounts.Count ? now.Turrets[turret].Mounts[mount] : null;
        void Give(int turret, int mount, LoadoutMount place)
        {
            places[(turret, mount)] = place;
            taken.Add((place.Turret, place.Index));
        }
        IEnumerable<(int Turret, int Mount)> all = [.. was.SelectMany((turret, at) => turret.Select((_, mount) => (at, mount)))];
        foreach ((int turret, int mount) in all)
            if (At(turret, mount) is LoadoutMount same && same.Ammunition == was[turret][mount].Ammunition) Give(turret, mount, same);
        foreach ((int turret, int mount) in all.Where(place => !places.ContainsKey(place)))
        {
            string name = was[turret][mount].Ammunition;
            LoadoutMount? found = now.Mounts.Where(each => each.Ammunition == name && !taken.Contains((each.Turret, each.Index))).OrderBy(each => each.Turret == turret ? 0 : 1).FirstOrDefault();
            if (found is not null) Give(turret, mount, found);
        }
        HashSet<string> had = [.. was.SelectMany(turret => turret).Select(mount => mount.Ammunition)];
        foreach ((int turret, int mount) in all.Where(place => !places.ContainsKey(place)))
            if (At(turret, mount) is LoadoutMount other && !taken.Contains((turret, mount)) && !had.Contains(other.Ammunition)) Give(turret, mount, other);
        return places;
    }
}
