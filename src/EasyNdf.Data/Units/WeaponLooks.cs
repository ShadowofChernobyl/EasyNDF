using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Units;

/// <summary>
/// How WARNO shows the weapons units carry, where the weapon has a model of its own, so a unit given another weapon can
/// show it, fire it and hold it as the game's own units with it do.
/// <para>
/// Infantry: a squad (its key, the unit's BlackHoleKey, SoldierBlackHoleKey and TransportedSoldier) is an entry of
/// DepictionInfantry.ndf's TTransportedInfantryCatalogEntries, naming its soldiers' depiction (UnitMimetic). That names
/// the squad's weapon depictions (SubDepictions): one fires each weapon (an operator with its FireEffectTag, by
/// "WeaponShootData_0_N") and names the held models (Alternatives: a model for each 'WeaponAlternative_N'); the
/// soldiers' depiction gives a weapon its pose (ConditionalTags: ('mmg', 'WeaponAlternative_2')). N is the weapon's
/// number, its mount's HandheldEquipmentKey.
/// </para>
/// <para>
/// Aircraft: an aircraft's depiction (DepictionAerialUnits.ndf, an unnamed registration under its BlackHoleKey) has an
/// operator for each weapon, by its mount's WeaponShootDataPropertyName ("WeaponShootData_0_N"), with the weapon's
/// FireEffectTag ("weapon_effet_tag3"), which its Actions map to the fire effect; a weapon hung on the carriage has its
/// WeaponIndex there too. A plane's depiction names its carriage depiction (MissileCarriageDepiction.ndf: the bombs and
/// missiles it hangs, by WeaponIndex), which names its carriage (MissileCarriage.ndf: each weapon's kind and mounting).
/// Its placement ghost (DepictionGhosts.ndf) and showroom (DepictionAerialUnitsShowroom.ndf, "showroom_" and its key)
/// are registered under its key too. Rocket pods are hung by the pylons, from the carriage's mounting alone. A
/// helicopter names no carriage depiction: what it carries is part of its own model, and only its fire effects follow.
/// </para>
/// A unit given another weapon gets copies of these under a key of its own (<see cref="CopySquad"/>,
/// <see cref="CopyAircraft"/>), so no unit sharing its look changes.
/// </summary>
public sealed partial class WeaponLooks
{
    /// <summary>The files the looks are in, as rules name them.</summary>
    public const string InfantryFile = "DepictionInfantry.ndf", AircraftFile = "DepictionAerialUnits.ndf", AircraftShowroomFile = "DepictionAerialUnitsShowroom.ndf",
        GhostsFile = "DepictionGhosts.ndf", CarriageFile = "MissileCarriage.ndf", CarriageDepictionFile = "MissileCarriageDepiction.ndf";

    private const string Folder = "Generated/Gameplay/Gfx/";

    /// <summary>A top-level declaration: its name, and its text as the file has it.</summary>
    public sealed record Block(string Name, string Text);

    /// <summary>A squad's look.</summary>
    /// <param name="Identifier">Its key, such as "AeroRifles_US".</param>
    /// <param name="Entry">Its TTransportedInfantryEntry, as the catalog has it.</param>
    /// <param name="Soldier">Its soldiers' depiction (UnitMimetic), with the weapons' poses.</param>
    /// <param name="Weapons">Its held models, by weapon number.</param>
    /// <param name="Fire">Its weapons' firing, by weapon number.</param>
    /// <param name="Backpack">Its weapons carried on the back; null when it has none.</param>
    /// <param name="Ghost">Its placement ghost's name (UnitMimeticGhost), which the copies are placed after.</param>
    public sealed record Squad(string Identifier, string Entry, Block Soldier, Block Weapons, Block Fire, Block? Backpack, string Ghost);

    /// <summary>How soldiers hold and fire a weapon: its model's reference, its FireEffectTag and its pose tag ("mmg"); the last two null when none.</summary>
    public sealed record Held(string Model, string? Fire, string? Pose);

    /// <summary>An aircraft's look, under its key.</summary>
    /// <param name="Registration">Its depiction's registration.</param>
    /// <param name="Operators">Its operators that name its carriage, each copied with the carriage.</param>
    /// <param name="Shots">Its weapons' fire effect tags, and WeaponIndex on the carriage (null for none), by the N of their WeaponShootData_0_N.</param>
    /// <param name="Carriage">Its carriage; null when it has none.</param>
    /// <param name="Generator">Its carriage depiction; null when it has none, as helicopters.</param>
    /// <param name="ShowroomCarriage">Its showroom's carriage; null when it has none.</param>
    /// <param name="ShowroomGenerator">Its showroom's carriage depiction; null when it has none.</param>
    /// <param name="Ghost">Its placement ghost's registration; null when it has none.</param>
    /// <param name="Showroom">Its showroom's registration; null when it has none.</param>
    public sealed record Aircraft(string Key, string Registration, IReadOnlyList<Block> Operators, IReadOnlyDictionary<int, (string Tag, int? Index)> Shots, Block? Carriage, Block? Generator,
        Block? ShowroomCarriage, Block? ShowroomGenerator, string? Ghost, string? Showroom);

    /// <summary>How an aircraft shows a weapon: its fire effect, its carriage's weapon info, and its carriage depictions' entries (in game and in the showroom); each null when none.</summary>
    public sealed record Ordnance(string? Fire, string? Info, string? Hung, string? Shown);

    private readonly Dictionary<string, Squad> squads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Aircraft> aircraft = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Ordnance> ordnance = new(StringComparer.Ordinal);

    /// <summary>A squad's look, by its key; null when it is not known.</summary>
    public Squad? SquadOf(string? key) => key is not null && squads.TryGetValue(key, out Squad? squad) ? squad : null;

    /// <summary>An aircraft's look, by its key; null when it is not known.</summary>
    public Aircraft? AircraftOf(string? key) => key is not null && aircraft.TryGetValue(key, out Aircraft? plane) ? plane : null;

    /// <summary>How soldiers hold a weapon, by its ammunition's descriptor: as the first squad carrying it does; null when none does.</summary>
    public Held? HeldOf(string ammunition) => held.GetValueOrDefault(ammunition);

    /// <summary>How aircraft show a weapon, by its ammunition's descriptor: as the first carrying it on its carriage does; null when none carries it.</summary>
    public Ordnance? OrdnanceOf(string ammunition) => ordnance.GetValueOrDefault(ammunition);

    /// <summary>The looks of the game's squads and aircraft, and of the weapons they carry.</summary>
    /// <param name="files">The game's files.</param>
    /// <param name="units">The game's units, which say which squad or aircraft carries which loadout.</param>
    /// <param name="loadouts">The game's loadouts, by descriptor.</param>
    public static WeaponLooks Read(GameDataFiles files, IReadOnlyList<Unit> units, IReadOnlyDictionary<string, Loadout> loadouts)
    {
        var looks = new WeaponLooks();
        looks.ReadSquads(files.Read(Folder + "Infanterie/" + InfantryFile));
        looks.ReadAircraft(files.Read(Folder + "Depictions/" + AircraftFile), files.Read(Folder + "Depictions/" + AircraftShowroomFile),
            files.Read(Folder + "Depictions/" + GhostsFile), files.Read(Folder + CarriageFile), files.Read(Folder + CarriageDepictionFile));
        foreach (Unit unit in units)
        {
            if (unit.WeaponSet is not string set || !loadouts.TryGetValue(set, out Loadout? loadout)) continue;
            if (looks.SquadOf(unit.Look?.Depiction) is Squad squad)
                foreach (LoadoutMount mount in loadout.Mounts)
                {
                    if (mount.WeaponNumber > 0 && !looks.held.ContainsKey(mount.Ammunition) && HeldIn(squad, mount.WeaponNumber) is Held hold)
                        looks.held[mount.Ammunition] = hold;
                }
            else if (looks.AircraftOf(unit.Look?.Depiction) is Aircraft plane)
                foreach (LoadoutMount mount in loadout.Mounts)
                {
                    Ordnance shown = OrdnanceIn(plane, mount.ShootNumber);
                    // one hung on a carriage is the better: it has a model
                    if (!looks.ordnance.TryGetValue(mount.Ammunition, out Ordnance? known) || (known.Info is null && shown.Info is not null))
                        if (shown.Fire is not null || shown.Info is not null) looks.ordnance[mount.Ammunition] = shown;
                }
        }
        return looks;
    }

    // ---- infantry ----

    private void ReadSquads(string? text)
    {
        if (text is null) return;
        var named = new Dictionary<string, Block>(StringComparer.Ordinal);
        string? catalog = null;
        foreach ((string? name, string type, string block) in Blocks(text))
        {
            if (name is not null) named.TryAdd(name, new Block(name, block));
            else if (type == "TTransportedInfantryCatalogEntries") catalog ??= block;
        }
        if (catalog is null) return;
        foreach (string entry in Objects(catalog, "TTransportedInfantryEntry"))
        {
            string? identifier = Field(entry, "Identifier"), mimetic = Field(entry, "UnitMimetic"), ghost = Field(entry, "UnitMimeticGhost");
            if (identifier is null || mimetic is null || !named.TryGetValue(mimetic, out Block? soldier)) continue;
            Block? fire = null, backpack = null;
            if (ListAfter(soldier.Text, "SubDepictions") is string parts)
                foreach (Match part in Word().Matches(parts))
                {
                    if (!named.TryGetValue(part.Value, out Block? depiction)) continue;
                    string head = FirstLine(depiction.Text);
                    if (head.Contains("TemplateAllSubWeaponDepiction", StringComparison.Ordinal)) fire ??= depiction;
                    else if (head.Contains("TemplateAllSubBackpackWeaponDepiction", StringComparison.Ordinal)) backpack ??= depiction;
                }
            if (fire is null || Field(fire.Text, "Alternatives") is not string weaponsName || !named.TryGetValue(weaponsName, out Block? weapons)) continue;
            squads.TryAdd(identifier, new Squad(identifier, entry, soldier, weapons, fire, backpack, ghost ?? soldier.Name));
        }
    }

    /// <summary>How a squad holds its weapon of a number; null when it has no model for it.</summary>
    private static Held? HeldIn(Squad squad, int number)
    {
        Match model = HeldModel(number).Match(squad.Weapons.Text);
        if (!model.Success) return null;
        string? fire = FireOperators(squad.Fire.Text).Select(op => op.Text).FirstOrDefault(op => FiresNumber(op, number)) is string found
            ? FireEffectTag().Match(found) is { Success: true } tag ? tag.Groups[1].Value : null
            : null;
        Match pose = PoseOf(number).Match(squad.Soldier.Text);
        return new Held(model.Groups[1].Value, fire, pose.Success ? pose.Groups[1].Value : null);
    }

    /// <summary>A squad's copy under a key of its own: what is added to DepictionInfantry.ndf, after the squad's ghost, and its catalog entry.</summary>
    public sealed record SquadCopy(string Identifier, string Added, string After, string Entry);

    /// <summary>
    /// A copy of a squad's look under a new key, with the weapons of some numbers held, fired and posed as given: a
    /// number the squad has is changed, one it has not is added. The soldiers and their ghost stay the squad's.
    /// </summary>
    /// <param name="squad">The squad.</param>
    /// <param name="key">The copy's key.</param>
    /// <param name="weapons">The weapons by number, each as soldiers hold it (<see cref="HeldOf"/>).</param>
    public static SquadCopy CopySquad(Squad squad, string key, IReadOnlyDictionary<int, Held> weapons)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Block block in new[] { squad.Weapons, squad.Fire, squad.Backpack, squad.Soldier }.OfType<Block>())
            names[block.Name] = Renamed(block.Name, squad.Identifier, key);

        string models = squad.Weapons.Text, fire = squad.Fire.Text, soldier = squad.Soldier.Text;
        foreach ((int number, Held weapon) in weapons.OrderBy(pair => pair.Key))
        {
            Match model = HeldModel(number).Match(models);
            models = model.Success
                ? models[..model.Groups[1].Index] + weapon.Model + models[(model.Groups[1].Index + model.Groups[1].Length)..]
                : BeforeListEnd(models, "  TDepictionVisual( SelectorId = ['WeaponAlternative_" + Number(number) + "'] MeshDescriptor = " + weapon.Model + " ),\n", "TMeshlessDepictionDescriptor");
            if (weapon.Fire is string effect)
            {
                (int Start, string Text)? op = FireOperators(fire).FirstOrDefault(each => FiresNumber(each.Text, number)) is { Text.Length: > 0 } found ? found : null;
                fire = op is (int start, string text)
                    ? fire[..start] + FireEffectTag().Replace(text, "FireEffectTag = \"" + effect + "\"", 1) + fire[(start + text.Length)..]
                    : BeforeOperatorsEnd(fire, "    DepictionOperator_WeaponInstantFireInfantry\n    (\n      FireEffectTag = \"" + effect + "\"\n"
                        + "      WeaponShootDataPropertyName = \"WeaponShootData_0_" + Number(number) + "\"\n    ),\n");
            }
            soldier = WithPose(soldier, number, weapon.Pose);
        }
        var added = new StringBuilder();
        added.Append(Renamed(models, names));
        added.Append(Renamed(fire, names));
        if (squad.Backpack is Block backpack) added.Append(Renamed(backpack.Text, names));
        added.Append(Renamed(soldier, names));
        string entry = Regex.Replace(Renamed(squad.Entry, names), @"(\bIdentifier\s*=\s*)""[^""]*""", "${1}\"" + key + "\"");
        return new SquadCopy(key, added.ToString().TrimEnd('\n') + "\n", squad.Ghost, entry);
    }

    /// <summary>The name a squad's or aircraft's depiction is given in a copy: its key in it changed to the copy's, or the copy's key after it.</summary>
    private static string Renamed(string name, string key, string copyKey) =>
        name.Contains(key, StringComparison.Ordinal) ? name.Replace(key, copyKey, StringComparison.Ordinal) : name + "_" + copyKey;

    /// <summary>A text with each name given its new name, as a whole word.</summary>
    private static string Renamed(string text, IReadOnlyDictionary<string, string> names) =>
        names.Count == 0 ? text : Regex.Replace(text, @"\b(?:" + string.Join("|", names.Keys.OrderByDescending(name => name.Length).Select(Regex.Escape)) + @")\b",
            match => names[match.Value]);

    /// <summary>
    /// The soldiers' depiction with the pose of a weapon number changed: its ConditionalTags' pair for the number taken
    /// away, and the pose given added; the depiction as it is when its poses are not written the game's way.
    /// </summary>
    private static string WithPose(string soldier, int number, string? pose)
    {
        Match line = PoseLine().Match(soldier);
        if (!line.Success) return soldier;
        var poses = PoseTag().Matches(line.Groups[1].Value).Select(tag => (Tag: tag.Groups[1].Value, Key: tag.Groups[2].Value))
            .Where(tag => tag.Key != "WeaponAlternative_" + Number(number)).ToList();
        if (pose is not null) poses.Add((pose, "WeaponAlternative_" + Number(number)));
        string written = poses.Count == 0
            ? "DepictionOperator_SkeletalAnimation2_Default()"
            : "DepictionOperator_SkeletalAnimation2_Default( ConditionalTags = [ " + string.Join(", ", poses.Select(tag => "('" + tag.Tag + "', '" + tag.Key + "')")) + " ] )";
        return soldier[..line.Index] + "Operators = [" + written + "]" + soldier[(line.Index + line.Length)..];
    }

    /// <summary>A squad's firing operators, each with where it starts in the text.</summary>
    private static IEnumerable<(int Start, string Text)> FireOperators(string fire)
    {
        foreach (Match op in FireOperator().Matches(fire))
        {
            int open = fire.IndexOf('(', op.Index + op.Length - 1);
            int close = open < 0 ? -1 : CloseOf(fire, open);
            if (close > open) yield return (op.Index, fire[op.Index..(close + 1)]);
        }
    }

    /// <summary>Whether a firing operator fires the weapon of a number ("WeaponShootData_0_N").</summary>
    private static bool FiresNumber(string op, int number) =>
        Regex.IsMatch(op, "\"WeaponShootData_\\d+_" + Number(number) + "\"");

    // ---- aircraft ----

    private void ReadAircraft(string? depictions, string? showrooms, string? ghosts, string? carriages, string? carriageDepictions)
    {
        if (depictions is null) return;
        var named = new Dictionary<string, Block>(StringComparer.Ordinal);
        foreach (string? text in new[] { depictions, carriages, carriageDepictions })
            foreach ((string? name, _, string block) in Blocks(text ?? ""))
                if (name is not null) named.TryAdd(name, new Block(name, block));
        Dictionary<string, string> showroomOf = UnnamedByKey(showrooms, "ShowroomAerialDepictionRegistration");
        Dictionary<string, string> ghostOf = UnnamedByKey(ghosts, "GhostAerialDepictionRegistration");
        foreach ((string key, string registration) in UnnamedByKey(depictions, "TacticAerialDepictionRegistration"))
        {
            List<Block> operators = [];
            var shots = new Dictionary<int, (string Tag, int? Index)>();
            if (ListAfter(registration, "Operators") is string listed)
                foreach (Match word in Word().Matches(listed))
                {
                    if (!named.TryGetValue(word.Value, out Block? op) || FireEffectTag().Match(op.Text) is not { Success: true } tag) continue;
                    bool hangs = op.Text.Contains("Connoisseur", StringComparison.Ordinal);
                    if (hangs && !operators.Contains(op)) operators.Add(op);
                    int? index = hangs && Regex.Match(op.Text, @"\bWeaponIndex\s*=\s*(\d+)") is { Success: true } at ? int.Parse(at.Groups[1].Value, CultureInfo.InvariantCulture) : null;
                    foreach (Match shot in ShootNumber().Matches(op.Text)) shots.TryAdd(int.Parse(shot.Groups[1].Value, CultureInfo.InvariantCulture), (tag.Groups[1].Value, index));
                }
            // a plane hangs its weapons by its carriage depiction; a helicopter names none
            Block? generator = ListAfter(registration, "SubDepictionGenerators") is string generators && Word().Match(generators) is { Success: true } first
                && named.TryGetValue(first.Value, out Block? found) ? found : null;
            string? carriageName = generator is not null ? Field(generator.Text, "MissileCarriageConnoisseur") : operators.Select(op => Field(op.Text, "Connoisseur")).FirstOrDefault(name => name is not null);
            Block? carriage = carriageName is not null && named.TryGetValue(carriageName, out Block? hung) ? hung : null;
            Block? shownGenerator = null, shownCarriage = null;
            string? showroom = showroomOf.GetValueOrDefault("showroom_" + key);
            if (generator is not null && showroom is not null && ListAfter(showroom, "SubDepictionGenerators") is string shownList && Word().Match(shownList) is { Success: true } shownFirst
                && named.TryGetValue(shownFirst.Value, out shownGenerator) && Field(shownGenerator.Text, "MissileCarriageConnoisseur") is string shownName)
                named.TryGetValue(shownName, out shownCarriage);
            aircraft.TryAdd(key, new Aircraft(key, registration, operators, shots, carriage, generator, shownCarriage, shownGenerator, ghostOf.GetValueOrDefault(key),
                shownGenerator is null ? null : showroom));
        }
    }

    /// <summary>A file's unnamed registrations (of a type, or any) by their BlackHoleKey.</summary>
    private static Dictionary<string, string> UnnamedByKey(string? text, string? type)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (text is null) return found;
        foreach ((string? name, string kind, string block) in Blocks(text))
            if (name is null && (type is null || kind == type) && BlackHoleKey().Match(block) is { Success: true } key) found.TryAdd(key.Groups[2].Value, block);
        return found;
    }

    /// <summary>How an aircraft shows its weapon of a shoot number (the N of its WeaponShootData_0_N).</summary>
    private static Ordnance OrdnanceIn(Aircraft plane, int shoot)
    {
        if (!plane.Shots.TryGetValue(shoot, out (string Tag, int? Index) shot)) return new Ordnance(null, null, null, null);
        string? fire = ActionOf(shot.Tag).Match(plane.Registration) is { Success: true } action ? action.Groups[1].Value : null;
        if (shot.Index is not int n || plane.Generator is null || plane.Carriage is null) return new Ordnance(fire, null, null, null);
        string? info = InfoOf(n).Match(plane.Carriage.Text) is { Success: true } found ? found.Value : null;
        return new Ordnance(fire, info, EntryOf(plane.Generator.Text, n), plane.ShowroomGenerator is null ? null : EntryOf(plane.ShowroomGenerator.Text, n));
    }

    /// <summary>A carriage depiction's entry for a WeaponIndex; null when it has none (rockets in pods, shown by the pylons).</summary>
    private static string? EntryOf(string generator, int index) => Entries(generator).Select(entry => entry.Text).FirstOrDefault(entry => IndexOf(entry) == index);

    /// <summary>A carriage depiction's entries (TStaticMissileCarriageSubDepictionMissileInfo, TShowroomMissileCarriageSubDepictionMissileInfo), each with where it starts.</summary>
    private static IEnumerable<(int Start, string Text)> Entries(string generator)
    {
        foreach (Match entry in CarriageEntry().Matches(generator))
        {
            int open = generator.IndexOf('(', entry.Index + entry.Length - 1);
            int close = open < 0 ? -1 : CloseOf(generator, open);
            if (close > open) yield return (entry.Index, generator[entry.Index..(close + 1)]);
        }
    }

    private static int? IndexOf(string entry) =>
        EntryIndex().Match(entry) is { Success: true } index ? int.Parse(index.Groups[2].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>A weapon of an aircraft to show as another: its shoot number (the N of its WeaponShootData_0_N), and how the other is shown.</summary>
    public sealed record AircraftWeapon(int Shoot, Ordnance Look);

    /// <summary>
    /// An aircraft's copy under a key of its own: what is added to each file (with the declaration it goes after, or
    /// none for the end), its carriage's name (null when the copy keeps the aircraft's), and whether it has a showroom
    /// of its own.
    /// </summary>
    /// <param name="Kept">The shoot numbers of the weapons that keep their model, having no carriage look to take.</param>
    public sealed record AircraftCopy(string Key, IReadOnlyList<(string File, string Text, string? After)> Added, string? Carriage, bool HasShowroom, IReadOnlyList<int> Kept);

    /// <summary>
    /// A copy of an aircraft's look under a new key, with some of its weapons shown as others: each fired with the
    /// other's fire effect, and one hung on its carriage given the other's carriage info (kind, mounting) and model, its
    /// count kept unless it is hung another way. Null when nothing would change.
    /// </summary>
    public static AircraftCopy? CopyAircraft(Aircraft plane, string key, IReadOnlyList<AircraftWeapon> weapons)
    {
        string registration = plane.Registration;
        string? carriage = plane.Carriage?.Text, generator = plane.Generator?.Text, shownGenerator = plane.ShowroomGenerator?.Text;
        bool fired = false, hung = false;
        List<int> kept = [];
        foreach (AircraftWeapon weapon in weapons)
        {
            if (!plane.Shots.TryGetValue(weapon.Shoot, out (string Tag, int? Index) shot)) continue;
            if (weapon.Look.Fire is string fire && ActionOf(shot.Tag).Match(registration) is { Success: true } action && action.Groups[1].Value != fire)
            {
                registration = registration[..action.Groups[1].Index] + fire + registration[(action.Groups[1].Index + action.Groups[1].Length)..];
                fired = true;
            }
            // what a helicopter carries is part of its model
            if (shot.Index is not int index || generator is null || carriage is null || InfoOf(index).Match(carriage) is not { Success: true } info) continue;
            if (weapon.Look.Info is not string otherInfo) { kept.Add(weapon.Shoot); continue; }
            // the count it has, unless it is hung another way (bombs for rocket pods): then the other's, which its pods are sized by
            Match countOf = InfoCount().Match(InfoField(otherInfo, "MountingType") == InfoField(info.Value, "MountingType") ? info.Value : otherInfo);
            string count = countOf.Success ? countOf.Groups[1].Value : "1";
            string written = "TMissileCarriageWeaponInfo( MissileCount=" + count
                + (InfoField(otherInfo, "MissileType") is string type ? " MissileType=" + type : "")
                + (InfoField(otherInfo, "MountingType") is string mounting ? " MountingType=" + mounting : "")
                + " WeaponIndex=" + Number(index) + " )";
            if (written == info.Value && EntryOf(generator, index) == WithIndex(weapon.Look.Hung, index, count)) continue;
            carriage = carriage[..info.Index] + written + carriage[(info.Index + info.Length)..];
            generator = WithEntry(generator, index, weapon.Look.Hung, count);
            shownGenerator = shownGenerator is null ? null : WithEntry(shownGenerator, index, weapon.Look.Shown, count);
            hung = true;
        }
        if (!fired && !hung) return kept.Count == 0 ? null : new AircraftCopy(key, [], null, false, kept);

        // the carriage and what names it are copied only when what it hangs changes
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (hung)
            foreach (Block block in plane.Operators.Concat(new[] { plane.Carriage, plane.Generator, plane.ShowroomCarriage, plane.ShowroomGenerator }.OfType<Block>()))
                names[block.Name] = Renamed(block.Name, plane.Key, key);
        registration = Renamed(BlackHoleKey().Replace(registration, "${1}" + key + "${3}", 1), names);
        var added = new List<(string File, string Text, string? After)>();
        if (hung)
        {
            added.Add((CarriageFile, Renamed(carriage!, names) + (plane.ShowroomCarriage is Block shownCarriage ? Renamed(shownCarriage.Text, names) : ""),
                (plane.ShowroomCarriage ?? plane.Carriage)!.Name));
            added.Add((CarriageDepictionFile, Renamed(generator!, names) + (shownGenerator is null ? "" : Renamed(shownGenerator, names)), (plane.ShowroomGenerator ?? plane.Generator)!.Name));
        }
        added.Add((AircraftFile, (hung ? string.Concat(plane.Operators.Select(op => Renamed(op.Text, names))) : "") + registration,
            hung && plane.Operators.Count > 0 ? plane.Operators[^1].Name : null));
        if (plane.Ghost is string ghost) added.Add((GhostsFile, BlackHoleKey().Replace(ghost, "${1}" + key + "${3}", 1), null));
        bool showroom = hung && plane.Showroom is not null && plane.ShowroomGenerator is not null;
        if (showroom) added.Add((AircraftShowroomFile, Renamed(BlackHoleKey().Replace(plane.Showroom!, "${1}showroom_" + key + "${3}", 1), names), null));
        return new AircraftCopy(key, [.. added.Select(add => (add.File, add.Text.TrimEnd('\n') + "\n", add.After))], hung ? names[plane.Carriage!.Name] : null, showroom, kept);
    }

    /// <summary>Another aircraft's carriage depiction entry made this one's: its index, count and physical property; null for none.</summary>
    private static string? WithIndex(string? other, int index, string count) => other is null ? null
        : EntryIndex().Replace(EntryCount().Replace(MissileCountProperty().Replace(other, "\"Tourelle" + Number(index) + "_MissileCount\""), "${1}" + count), "${1}" + Number(index));

    /// <summary>
    /// A carriage depiction with its entry for a WeaponIndex replaced by another aircraft's (its index, count and
    /// physical property made this one's), or taken away when the other has none (rockets in pods).
    /// </summary>
    private static string WithEntry(string generator, int index, string? other, string count)
    {
        string? written = WithIndex(other, index, count);
        (int Start, string Text)? own = Entries(generator).FirstOrDefault(entry => IndexOf(entry.Text) == index) is { Text.Length: > 0 } found ? found : null;
        if (own is (int start, string text))
        {
            int end = start + text.Length;
            // the entry's comma and line go with it
            if (written is null)
            {
                if (end < generator.Length && generator[end] == ',') end++;
                while (start > 0 && generator[start - 1] is ' ' or '\t') start--;
                if (end < generator.Length && generator[end] == '\n') end++;
                return generator[..start] + generator[end..];
            }
            return generator[..start] + written + generator[end..];
        }
        if (written is null) return generator;
        // after the list's last entry
        Match missiles = Regex.Match(generator, @"\bMissiles\s*=\s*\[");
        if (!missiles.Success) return generator;
        int close = CloseOf(generator, missiles.Index + missiles.Length - 1);
        if (close < 0) return generator;
        int lineStart = generator.LastIndexOf('\n', close) + 1;
        return generator[..lineStart] + "        " + written + ",\n" + generator[lineStart..];
    }

    // ---- reading text ----

    /// <summary>
    /// A file's top-level declarations: each name (null for an unnamed one), type and text, from a line that starts one
    /// to the next. The game's generated files start each at the start of a line; lines of comments between them are left out.
    /// </summary>
    private static IEnumerable<(string? Name, string Type, string Text)> Blocks(string text)
    {
        string? name = null, type = null;
        var block = new StringBuilder();
        foreach (string line in text.Split('\n'))
        {
            string bare = line.TrimEnd('\r');
            if (bare.Length > 0 && !char.IsWhiteSpace(bare[0]))
            {
                if (bare.StartsWith("//", StringComparison.Ordinal)) continue;
                Match start = DeclarationStart().Match(bare);
                Match unnamed = start.Success ? Match.Empty : UnnamedStart().Match(bare);
                if (start.Success || unnamed.Success)
                {
                    if (type is not null) yield return (name, type, block.ToString());
                    name = start.Success ? start.Groups[1].Value : null;
                    type = start.Success ? start.Groups[2].Value : unnamed.Groups[1].Value;
                    block.Clear();
                }
            }
            if (type is not null) block.Append(bare).Append('\n');
        }
        if (type is not null) yield return (name, type, block.ToString());
    }

    /// <summary>The objects of a type in a text, each from its type's name to its closing bracket.</summary>
    private static IEnumerable<string> Objects(string text, string type)
    {
        foreach (Match found in Regex.Matches(text, @"\b" + Regex.Escape(type) + @"\s*\("))
        {
            int close = CloseOf(text, found.Index + found.Length - 1);
            if (close > 0) yield return text[found.Index..(close + 1)];
        }
    }

    /// <summary>A field's value: a word, a reference's last part, or a quoted text's content; null when the text has none.</summary>
    private static string? Field(string text, string field) =>
        Regex.Match(text, @"\b" + Regex.Escape(field) + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|[~$]?/?(?:[\w/]*/)?(\w+))") is { Success: true } found
            ? found.Groups[1].Success ? found.Groups[1].Value : found.Groups[2].Success ? found.Groups[2].Value : found.Groups[3].Value
            : null;

    /// <summary>A carriage weapon info's field (MissileType=eAGM); null when it has none.</summary>
    private static string? InfoField(string info, string field) =>
        Regex.Match(info, @"\b" + field + @"\s*=\s*(\w+)") is { Success: true } found ? found.Groups[1].Value : null;

    /// <summary>The text inside the list a field is given (Operators = [ ... ]); null when it is not a list.</summary>
    private static string? ListAfter(string text, string field)
    {
        Match found = Regex.Match(text, @"\b" + Regex.Escape(field) + @"\s*=\s*\[");
        if (!found.Success) return null;
        int close = CloseOf(text, found.Index + found.Length - 1);
        return close < 0 ? null : text[(found.Index + found.Length)..close];
    }

    /// <summary>A list declaration with a line added before its closing bracket, or before its first line naming <paramref name="before"/>.</summary>
    private static string BeforeListEnd(string list, string line, string before)
    {
        int at = list.IndexOf(before, StringComparison.Ordinal);
        if (at < 0) at = list.LastIndexOf(']');
        if (at < 0) return list;
        int lineStart = list.LastIndexOf('\n', at) + 1;
        return list[..lineStart] + line + list[lineStart..];
    }

    /// <summary>A weapon depiction with an operator added at the end of its Operators.</summary>
    private static string BeforeOperatorsEnd(string fire, string op)
    {
        Match found = Regex.Match(fire, @"\bOperators\s*=\s*\[");
        if (!found.Success) return fire;
        int close = CloseOf(fire, found.Index + found.Length - 1);
        if (close < 0) return fire;
        int lineStart = fire.LastIndexOf('\n', close) + 1;
        return fire[..lineStart] + op + fire[lineStart..];
    }

    /// <summary>The bracket closing the one at <paramref name="open"/>, past quoted texts; -1 when there is none.</summary>
    private static int CloseOf(string text, int open)
    {
        int depth = 0;
        char? quote = null;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (quote is not null) { if (c == quote) quote = null; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c is '(' or '[') depth++;
            else if (c is ')' or ']' && --depth == 0) return i;
        }
        return -1;
    }

    private static string FirstLine(string text) => text.IndexOf('\n') is int end and >= 0 ? text[..end] : text;

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static Regex HeldModel(int number) =>
        new(@"SelectorId\s*=\s*\[\s*'WeaponAlternative_" + Number(number) + @"'\s*\]\s*MeshDescriptor\s*=\s*([^\s,)]+)");

    private static Regex PoseOf(int number) => new(@"\(\s*'(\w+)'\s*,\s*'WeaponAlternative_" + Number(number) + @"'\s*\)");

    private static Regex ActionOf(string effectTag) => new(@"\(\s*""" + Regex.Escape(effectTag) + @"""\s*,\s*([^\s)]+)\s*\)");

    private static Regex InfoOf(int index) => new(@"TMissileCarriageWeaponInfo\s*\([^)]*\bWeaponIndex\s*=\s*" + Number(index) + @"\b[^)]*\)");

    [GeneratedRegex(@"\A(?:(?:export|private|public|template)[ \t]+)*([A-Za-z_][A-Za-z0-9_]*)[ \t]+is\b[ \t]*([A-Za-z_][A-Za-z0-9_]*)?")]
    private static partial Regex DeclarationStart();

    [GeneratedRegex(@"\Aunnamed[ \t]+([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex UnnamedStart();

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Word();

    [GeneratedRegex(@"\bDepictionOperator_WeaponInstantFireInfantry\s*\(")]
    private static partial Regex FireOperator();

    [GeneratedRegex(@"FireEffectTag\s*=\s*""([^""]*)""")]
    private static partial Regex FireEffectTag();

    [GeneratedRegex(@"Operators\s*=\s*\[\s*DepictionOperator_SkeletalAnimation2_Default\s*\(\s*(?:ConditionalTags\s*=\s*\[([^\]]*)\]\s*)?\)\s*\]")]
    private static partial Regex PoseLine();

    [GeneratedRegex(@"\(\s*'(\w+)'\s*,\s*'(\w+)'\s*\)")]
    private static partial Regex PoseTag();

    [GeneratedRegex(@"(\bBlackHoleKey\s*=\s*['""])([^'""]*)(['""])")]
    private static partial Regex BlackHoleKey();

    [GeneratedRegex(@"\bT(?:Static|Showroom)MissileCarriageSubDepictionMissileInfo\s*\(")]
    private static partial Regex CarriageEntry();

    [GeneratedRegex(@"(\bWeaponIndex\s*=\s*)(\d+)")]
    private static partial Regex EntryIndex();

    [GeneratedRegex(@"(\bMissileCount\s*=\s*)(\d+)")]
    private static partial Regex EntryCount();

    [GeneratedRegex(@"""Tourelle\d+_MissileCount""")]
    private static partial Regex MissileCountProperty();

    [GeneratedRegex(@"\bMissileCount\s*=\s*(\d+)")]
    private static partial Regex InfoCount();

    [GeneratedRegex(@"WeaponShootData_\d+_(\d+)")]
    private static partial Regex ShootNumber();
}
