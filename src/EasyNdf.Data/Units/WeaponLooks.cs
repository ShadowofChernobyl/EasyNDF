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
        GhostsFile = "DepictionGhosts.ndf", CarriageFile = "MissileCarriage.ndf", CarriageDepictionFile = "MissileCarriageDepiction.ndf",
        VehicleFile = "DepictionVehicles.ndf", HumansFile = "DepictionHumans.ndf";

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
    /// <param name="Showroom">
    /// Its squad's depiction in TUnitMimeticRegistration, the value of ('squad_' and its key, ...), which the unit's
    /// ShowRoomBlackHoleIdentifier names; null when it has none.
    /// </param>
    public sealed record Squad(string Identifier, string Entry, Block Soldier, Block Weapons, Block Fire, Block? Backpack, string Ghost, string? Showroom = null)
    {
        /// <summary>The models its backpack depiction hangs on the back (its own Alternatives); null when it has none.</summary>
        public Block? BackWeapons { get; init; }

        /// <summary>
        /// The bone its backpack depiction hangs them on: the template's arme_2, or the first of the Anchors a
        /// depiction of a mod's own gives (a TSubDepiction on 'bip01 spine1' does not turn with the arm).
        /// </summary>
        public string BackAnchor { get; init; } = "arme_2";

        /// <summary>Its soldiers' models (the list its soldiers' depiction names as Alternatives); null when it is not found.</summary>
        public Block? Models { get; init; }

        /// <summary>Its placement ghost's depiction (<see cref="Ghost"/>'s block); null when it is not found.</summary>
        public Block? GhostBlock { get; init; }
    }

    /// <summary>
    /// A squad's own list of soldier models (<see cref="OwnModel.SquadModels"/>): each a model descriptor such as
    /// "Modele_AeroRifles_US_02", in order, the far-away one, and how many soldiers from the first keep their own.
    /// </summary>
    public sealed record SquadList(IReadOnlyList<string> High, string Low, int Unique);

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
    /// <param name="Showroom">Its showroom's registration when it hangs weapons there (a carriage depiction); null when not.</param>
    /// <param name="ShowroomRegistration">Its showroom's registration, whatever it shows; null when it has none.</param>
    public sealed record Aircraft(string Key, string Registration, IReadOnlyList<Block> Operators, IReadOnlyDictionary<int, (string Tag, int? Index)> Shots, Block? Carriage, Block? Generator,
        Block? ShowroomCarriage, Block? ShowroomGenerator, string? Ghost, string? Showroom, string? ShowroomRegistration = null)
    {
        /// <summary>Whether it is a helicopter: its depiction turns rotors.</summary>
        public bool IsHelicopter => Registration.Contains("DepictionOperator_Rotors", StringComparison.Ordinal);

        /// <summary>The first point of the model each weapon fired from a point fires from (fx_tourelle1_tir_01), by its shoot number; none for one hung on the carriage.</summary>
        public IReadOnlyDictionary<int, string> Anchors { get; init; } = new Dictionary<int, string>();

        /// <summary>
        /// How many weapons its carriage hangs each way: air-to-air ones (eAAM, on the model's mounts aa_1_*, aa_2_*...)
        /// and others (on as_1_*, as_2_*...), the k-th of a way on its k-th mounts; both 0 when it has no carriage.
        /// </summary>
        public (int Others, int AirToAir) Hung => Carriage is null ? (0, 0)
            : (InfoList().Matches(Carriage.Text).Count(info => !info.Value.Contains("eAAM", StringComparison.Ordinal)),
               InfoList().Matches(Carriage.Text).Count(info => info.Value.Contains("eAAM", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A weapon added to an aircraft, by its number in the unit (the N of its WeaponShootData_0_N), with the fire
    /// effect its fire is shown with: fired from a point of the model (<paramref name="Anchor"/>), or from the
    /// carriage's weapon of an index (<paramref name="Index"/>), the place of one of its own weapons, or a new one hung
    /// on the model's next free mounts (<paramref name="Mounts"/>: "as" or "aa") as another aircraft hangs it
    /// (<paramref name="Look"/>).
    /// </summary>
    public sealed record AircraftAdded(int Number, string Effect, string? Anchor, int? Index = null, string? Mounts = null, Ordnance? Look = null, int? Carried = null);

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

    /// <summary>
    /// Whether a unit shows a weapon put in its loadout as that weapon (true) or as the one whose place it takes (false):
    /// a squad holds and fires one any squad carries as that squad does, and an aircraft fires one any aircraft carries
    /// with its own flash. Null when its look does not say (a vehicle, or an aircraft with no such weapon): its turret
    /// keeps its model, and the weapon fires as the one it replaces.
    /// </summary>
    /// <param name="unit">The game's unit whose look it has.</param>
    /// <param name="ammunition">The weapon's descriptor; a copy's original's.</param>
    public bool? ShowsOwn(Unit unit, string ammunition)
    {
        if (SquadOf(unit.Look?.Depiction) is not null) return HeldOf(ammunition) is not null;
        if (AircraftOf(unit.Look?.Depiction) is not null && OrdnanceOf(ammunition)?.Fire is not null) return true;
        return null;
    }

    /// <summary>
    /// The files a unit's look is copied into when its weapons change: DepictionInfantry.ndf for a squad, the aircraft
    /// depiction files it has for an aircraft; none for another unit.
    /// </summary>
    public IReadOnlyList<string> FilesOf(Unit unit)
    {
        if (SquadOf(unit.Look?.Depiction) is not null) return [InfantryFile];
        if (VehicleOf(unit.Look?.Depiction) is Vehicle vehicle)
            return [VehicleFile, .. vehicle.Ghost is null ? Array.Empty<string>() : [GhostsFile], .. vehicle.Crew is null ? Array.Empty<string>() : [HumansFile]];
        if (AircraftOf(unit.Look?.Depiction) is not Aircraft plane) return [];
        List<string> files = [AircraftFile];
        if (plane.Carriage is not null) files.AddRange([CarriageFile, CarriageDepictionFile]);
        if (plane.Showroom is not null) files.Add(AircraftShowroomFile);
        if (plane.Ghost is not null) files.Add(GhostsFile);
        return files;
    }

    /// <summary>The looks of the game's squads and aircraft, without their weapons'.</summary>
    public static WeaponLooks ReadLooks(GameDataFiles files) => Read(files, [], new Dictionary<string, Loadout>());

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
        looks.ReadVehicles(files.Read(Folder + "Depictions/" + VehicleFile), files.Read(Folder + "Depictions/" + GhostsFile), files.Read(Folder + "Depictions/" + HumansFile));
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
            else if (looks.VehicleOf(unit.Look?.Depiction) is Vehicle vehicle)
                foreach (LoadoutMount mount in loadout.Mounts)
                {
                    if (looks.gunfire.ContainsKey(mount.Ammunition) || !vehicle.Fire.TryGetValue(mount.ShootNumber, out Block? op) || !AnchorList().IsMatch(op.Text)) continue;
                    string? effect = FireEffectTag().Match(op.Text) is { Success: true } tag && ActionOf(tag.Groups[1].Value).Match(vehicle.Registration) is { Success: true } action
                        ? action.Groups[1].Value : null;
                    if (effect is not null) looks.gunfire[mount.Ammunition] = new Gunfire(op.Name, op.Text, effect);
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
        var showrooms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string? name, string type, string block) in Blocks(text))
        {
            if (name is not null) named.TryAdd(name, new Block(name, block));
            else if (type == "TTransportedInfantryCatalogEntries") catalog ??= block;
            else if (type == "TUnitMimeticRegistration")
                foreach (Match squadShown in SquadMimetic().Matches(block)) showrooms.TryAdd(squadShown.Groups[1].Value, squadShown.Groups[2].Value.TrimEnd());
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
                    else if (head.Contains("TemplateAllSubBackpackWeaponDepiction", StringComparison.Ordinal)
                        // a mod's own backpack depiction: a plain sub-depiction with the backpack's selector (on another bone)
                        || (head.Contains("TSubDepiction", StringComparison.Ordinal) && depiction.Text.Contains("BackpackWeapon", StringComparison.Ordinal)))
                        backpack ??= depiction;
                }
            if (fire is null || Field(fire.Text, "Alternatives") is not string weaponsName || !named.TryGetValue(weaponsName, out Block? weapons)) continue;
            Block? backWeapons = backpack is not null && (Field(backpack.Text, "Alternatives") ?? Field(backpack.Text, "DepictionAlternatives")) is string backName
                && named.TryGetValue(backName, out Block? onBack) ? onBack : null;
            string backAnchor = backpack is not null && BackpackAnchor().Match(backpack.Text) is { Success: true } anchor ? anchor.Groups[1].Value : "arme_2";
            Block? models = Field(soldier.Text, "Alternatives") is string modelsName && named.TryGetValue(modelsName, out Block? list) ? list : null;
            Block? ghostBlock = ghost is not null && named.TryGetValue(ghost, out Block? shadow) ? shadow : null;
            squads.TryAdd(identifier, new Squad(identifier, entry, soldier, weapons, fire, backpack, ghost ?? soldier.Name, showrooms.GetValueOrDefault(identifier))
            { BackWeapons = backWeapons, BackAnchor = backAnchor, Models = models, GhostBlock = ghostBlock });
        }
    }

    /// <summary>How a squad holds its weapon of a number (its mount's WeaponAlternative_N); null when it has no model for it.</summary>
    public static Held? HeldBy(Squad squad, int number) => HeldIn(squad, number);

    /// <summary>
    /// The model a squad hangs on a soldier's back for its weapon of a number (its backpack's WeaponAlternative_N, which a
    /// mod may point at a model of its own); null when its backpack has none for it.
    /// </summary>
    public static string? BackBy(Squad squad, int number) =>
        squad.BackWeapons is Block back && HeldModel(number).Match(back.Text) is { Success: true } model ? model.Groups[1].Value : null;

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

    /// <summary>The start of a squad's key in TUnitMimeticRegistration and in a unit's ShowRoomBlackHoleIdentifier.</summary>
    public const string SquadShowroomPrefix = "squad_";

    /// <summary>
    /// A squad's copy under a key of its own: what is added to DepictionInfantry.ndf, after the squad's ghost, its
    /// catalog entry, and its entry in TUnitMimeticRegistration ("('squad_Key', ...)"; null when the squad has none).
    /// </summary>
    public sealed record SquadCopy(string Identifier, string Added, string After, string Entry, string? Showroom = null);

    /// <summary>
    /// A copy of a squad's look under a new key, with the weapons of some numbers held, fired and posed as given: a
    /// number the squad has is changed, one it has not is added. The soldiers and their ghost stay the squad's.
    /// </summary>
    /// <param name="squad">The squad.</param>
    /// <param name="key">The copy's key.</param>
    /// <param name="weapons">The weapons by number, each as soldiers hold it (<see cref="HeldOf"/>).</param>
    /// <param name="soldiersOf">
    /// Another squad whose soldiers the copy has (another game unit's model): its soldiers' models and how many kinds
    /// it picks from, in battle, riding and as a ghost; the copy's weapons stay its own. Null for the squad's own soldiers.
    /// </param>
    /// <param name="dropped">
    /// The numbers of weapons the unit no longer carries (taken off): their models, firing and poses are taken out of
    /// the copy, so its soldiers do not show or fire a weapon the unit does not have.
    /// </param>
    /// <param name="list">
    /// A list of soldier models of the squad's own (<see cref="OwnModel.SquadModels"/>): the copy gets a models list and
    /// a selector of its own, its ghost follows, and its catalog entry names the same models; null for none.
    /// </param>
    public static SquadCopy CopySquad(Squad squad, string key, IReadOnlyDictionary<int, Held> weapons, Squad? soldiersOf = null, IReadOnlyCollection<int>? dropped = null,
        SquadList? list = null)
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
        foreach (int number in (dropped ?? []).Where(number => !weapons.ContainsKey(number)).OrderBy(number => number))
        {
            if (HeldModel(number).Match(models) is { Success: true } model
                && models.LastIndexOf("TDepictionVisual", model.Index, StringComparison.Ordinal) is int start and >= 0
                && models.IndexOf('(', start) is int open and >= 0 && CloseOf(models, open) is int close and > 0 && close >= model.Index)
                models = WithoutEntry(models, start, close + 1);
            if (FireOperators(fire).FirstOrDefault(each => FiresNumber(each.Text, number)) is { Text.Length: > 0 } op)
                fire = WithoutEntry(fire, op.Start, op.Start + op.Text.Length);
            soldier = WithPose(soldier, number, null);
        }
        var added = new StringBuilder();
        added.Append(Renamed(models, names));
        added.Append(Renamed(fire, names));
        if (squad.Backpack is Block backpack) added.Append(Renamed(backpack.Text, names));
        soldier = Renamed(soldier, names);
        string entry = Regex.Replace(Renamed(squad.Entry, names), @"(\bIdentifier\s*=\s*)""[^""]*""", "${1}\"" + key + "\"");
        if (soldiersOf is not null)
        {
            foreach (string field in new[] { "Alternatives", "Selector" })
                if (WordField(field).Match(soldiersOf.Soldier.Text) is { Success: true } theirs)
                    soldier = WordField(field).Replace(soldier, match => match.Groups[1].Value + theirs.Groups[2].Value, 1);
            // how many kinds of soldier it picks from, and how many of them are one of a kind: the other squad's
            foreach (string field in new[] { "Count", "UniqueCount" })
                if (WordField(field).Match(soldiersOf.Entry) is { Success: true } count)
                    entry = WordField(field).Replace(entry, match => match.Groups[1].Value + count.Groups[2].Value, 1);
            if (ListValue(soldiersOf.Entry, "Meshes") is string meshes && ListValue(entry, "Meshes") is string own)
                entry = entry.Replace(own, meshes, StringComparison.Ordinal);
            entry = WordField("UnitMimeticGhost").Replace(entry, match => match.Groups[1].Value + soldiersOf.Ghost, 1);
        }
        if (list is not null && list.High.Count > 0 && squad.Models is Block models0)
        {
            const string Resources = "$/GFX/DepictionResources/";
            string modelsName = Renamed(models0.Name, squad.Identifier, key), selectorName = "InfantrySelectorTactic_" + key;
            // the soldiers' skeleton stays the squad's: its animations are made for it
            string skeleton = Regex.Match(models0.Text, @"TMeshlessDepictionDescriptor\s*\([^)]*\)") is { Success: true } meshless ? "  " + meshless.Value + ",\n" : "";
            var written = new StringBuilder(modelsName + " is [\n");
            for (int i = 0; i < list.High.Count; i++)
                written.Append("  TDepictionVisual( SelectorId = [LOD_High, '" + (i + 1).ToString("00", CultureInfo.InvariantCulture) + "'] MeshDescriptor = " + Resources + list.High[i] + " ),\n");
            written.Append("  TDepictionVisual( SelectorId = [LOD_Low]  MeshDescriptor = " + Resources + list.Low + " ),\n").Append(skeleton).Append("]\n");
            int unique = Math.Clamp(list.Unique, 0, list.High.Count);
            written.Append(selectorName + " is TemplateInfantrySelectorTactic( Surrogates=TacticDepiction_" + list.High.Count.ToString("00", CultureInfo.InvariantCulture)
                + "_Surrogates UniqueCount=" + unique.ToString(CultureInfo.InvariantCulture) + " )\n");
            added.Append(written);
            soldier = WordField("Alternatives").Replace(soldier, match => match.Groups[1].Value + modelsName, 1);
            soldier = WordField("Selector").Replace(soldier, match => match.Groups[1].Value + selectorName, 1);
            // its placement ghost shows the same soldiers
            if (squad.GhostBlock is Block ghost)
            {
                string ghostName = Renamed(ghost.Name, squad.Identifier, key);
                string ghostText = Regex.Replace(ghost.Text, @"^\s*" + Regex.Escape(ghost.Name) + @"\b", ghostName);
                ghostText = WordField("Alternatives").Replace(ghostText, match => match.Groups[1].Value + modelsName, 1);
                ghostText = WordField("Selector").Replace(ghostText, match => match.Groups[1].Value + selectorName, 1);
                soldier = soldier.TrimEnd('\n') + "\n" + ghostText.TrimEnd('\n') + "\n";
                entry = WordField("UnitMimeticGhost").Replace(entry, match => match.Groups[1].Value + ghostName, 1);
            }
            entry = WordField("Count").Replace(entry, match => match.Groups[1].Value + list.High.Count.ToString(CultureInfo.InvariantCulture), 1);
            entry = WordField("UniqueCount").Replace(entry, match => match.Groups[1].Value + unique.ToString(CultureInfo.InvariantCulture), 1);
            if (ListValue(entry, "Meshes") is string meshes)
                entry = entry.Replace(meshes, "[\n" + string.Concat(list.High.Select(model => "                " + Resources + model + ",\n")) + "            ]", StringComparison.Ordinal);
        }
        added.Append(soldier);
        string? showroom = squad.Showroom is string shown ? "('" + SquadShowroomPrefix + key + "', " + shown + ")" : null;
        return new SquadCopy(key, added.ToString().TrimEnd('\n') + "\n", squad.Ghost, entry, showroom);
    }

    /// <summary>
    /// A list's text with the entry from <paramref name="start"/> to <paramref name="end"/> taken out, with its comma,
    /// and its line when nothing else is on it.
    /// </summary>
    private static string WithoutEntry(string text, int start, int end)
    {
        while (end < text.Length && text[end] is ' ' or '\t') end++;
        if (end < text.Length && text[end] == ',') end++;
        int lineStart = start;
        while (lineStart > 0 && text[lineStart - 1] is ' ' or '\t') lineStart--;
        int lineEnd = end;
        while (lineEnd < text.Length && text[lineEnd] is ' ' or '\t' or '\r') lineEnd++;
        if ((lineStart == 0 || text[lineStart - 1] == '\n') && lineEnd < text.Length && text[lineEnd] == '\n') return text[..lineStart] + text[(lineEnd + 1)..];
        return text[..start] + text[end..];
    }

    /// <summary>A field whose value is a word (Alternatives = TacticDepiction_X_Alternatives, Count = 3): what comes before the value (group 1), the value (group 2).</summary>
    private static Regex WordField(string field) => new(@"(\b" + Regex.Escape(field) + @"\s*=\s*)([A-Za-z0-9_]+)");

    /// <summary>A list a field is given, from its opening bracket to its closing one; null when it is not a list.</summary>
    private static string? ListValue(string text, string field)
    {
        Match found = Regex.Match(text, @"\b" + Regex.Escape(field) + @"\s*=\s*\[");
        if (!found.Success) return null;
        int open = found.Index + found.Length - 1, close = CloseOf(text, open);
        return close < 0 ? null : text[open..(close + 1)];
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
            var anchors = new Dictionary<int, string>();
            if (ListAfter(registration, "Operators") is string listed)
                foreach (Match word in Word().Matches(listed))
                {
                    if (!named.TryGetValue(word.Value, out Block? op) || FireEffectTag().Match(op.Text) is not { Success: true } tag) continue;
                    bool hangs = op.Text.Contains("Connoisseur", StringComparison.Ordinal);
                    if (!hangs && AnchorList().Match(op.Text) is { Success: true } list && Regex.Match(list.Groups[1].Value, @"[""']([^""']+)[""']") is { Success: true } point)
                        foreach (Match fired in ShootNumber().Matches(op.Text)) anchors.TryAdd(int.Parse(fired.Groups[1].Value, CultureInfo.InvariantCulture), point.Groups[1].Value);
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
                shownGenerator is null ? null : showroom, showroom) { Anchors = anchors });
        }
    }

    // ---- ground vehicles ----

    /// <summary>
    /// A ground vehicle's look (DepictionVehicles.ndf, an unnamed TacticVehicleDepictionRegistration under its key): its
    /// operators firing its weapons, by the N of their WeaponShootData_0_N, each with the points of the model it fires
    /// from (Anchors) and its FireEffectTag, which its Actions map to the fire effect; and its placement ghost's
    /// registration (DepictionGhosts.ndf) and its crew's entry in the crews' catalog (DepictionHumans.ndf's
    /// TTransportedInfantryEntry under its key), each null when it has none.
    /// </summary>
    public sealed record Vehicle(string Key, string Registration, IReadOnlyDictionary<int, Block> Fire, string? Ghost, string? Crew = null)
    {
        /// <summary>The points of the model a weapon of a shoot number fires from (fx_tourelle1_tir_01...); none when it names none.</summary>
        public IReadOnlyList<string> AnchorsOf(int shoot) =>
            Fire.TryGetValue(shoot, out Block? op) && AnchorList().Match(op.Text) is { Success: true } list
                ? [.. Regex.Matches(list.Groups[1].Value, @"[""']([^""']+)[""']").Select(anchor => anchor.Groups[1].Value)] : [];
    }

    /// <summary>How a ground vehicle fires a weapon: its operator (its name and its text, as the depiction has it), and the fire effect its Actions give it.</summary>
    public sealed record Gunfire(string Name, string Operator, string Effect);

    private readonly Dictionary<string, Vehicle> vehicles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Gunfire> gunfire = new(StringComparer.Ordinal);

    /// <summary>A ground vehicle's look, by its key; null when it is not known.</summary>
    public Vehicle? VehicleOf(string? key) => key is not null && vehicles.TryGetValue(key, out Vehicle? vehicle) ? vehicle : null;

    /// <summary>How ground vehicles fire a weapon, by its ammunition's descriptor: as the first carrying it does; null when none does.</summary>
    public Gunfire? GunfireOf(string ammunition) => gunfire.GetValueOrDefault(ammunition);

    private void ReadVehicles(string? text, string? ghosts, string? humans)
    {
        if (text is null) return;
        var named = new Dictionary<string, Block>(StringComparer.Ordinal);
        var registrations = new List<string>();
        foreach ((string? name, string type, string block) in Blocks(text))
        {
            if (name is not null) named.TryAdd(name, new Block(name, block));
            else if (type == "TacticVehicleDepictionRegistration") registrations.Add(block);
        }
        Dictionary<string, string> ghostOf = UnnamedByKey(ghosts, "GhostVehicleDepictionRegistration");
        var crewOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string? name, string type, string block) in Blocks(humans ?? ""))
            if (name is null && type == "TTransportedInfantryCatalogEntries")
                foreach (string entry in Objects(block, "TTransportedInfantryEntry"))
                    if (Field(entry, "Identifier") is string identifier) crewOf.TryAdd(identifier, entry);
        foreach (string registration in registrations)
        {
            if (BlackHoleKey().Match(registration) is not { Success: true } key) continue;
            var fire = new Dictionary<int, Block>();
            if (ListAfter(registration, "Operators") is string listed)
                foreach (Match word in Word().Matches(listed))
                {
                    if (!named.TryGetValue(word.Value, out Block? op) || !FireEffectTag().IsMatch(op.Text)) continue;
                    foreach (Match shot in ShootNumber().Matches(op.Text)) fire.TryAdd(int.Parse(shot.Groups[1].Value, CultureInfo.InvariantCulture), op);
                }
            string k = key.Groups[2].Value;
            vehicles.TryAdd(k, new Vehicle(k, registration, fire, ghostOf.GetValueOrDefault(k), crewOf.GetValueOrDefault(k)));
        }
    }

    /// <summary>A weapon a ground vehicle is given: its number in the unit, how it fires, and the point of the model it fires from.</summary>
    public sealed record VehicleWeapon(int Number, Gunfire Fire, string Anchor);

    /// <summary>A ground vehicle's copy under a key of its own: what is added to each file, at its end, and its crew's entry in the crews' catalog (null when it has none).</summary>
    public sealed record VehicleCopy(string Key, IReadOnlyList<(string File, string Text)> Added, string? Crew = null);

    /// <summary>
    /// A copy of a ground vehicle's look under a new key, for weapons added to it and turrets added that turn: each
    /// weapon fired by a copy of the game's operator for it, under a name of the copy's own, firing that weapon number's
    /// shots from its point with an effect tag of its own that the copy's Actions give the weapon's fire effect; each
    /// turret aimed by the game's operator for its number. Its ghost and its crew's entry are copied under the key too.
    /// Null when nothing would change.
    /// </summary>
    /// <param name="vehicle">The vehicle's look.</param>
    /// <param name="key">The copy's key, such as "EZ_UAZ_469_SPG9_DDR".</param>
    /// <param name="weapons">The weapons added.</param>
    /// <param name="aimed">The numbers of the turrets added that turn (the N of their tourelleN), each 5 at most.</param>
    /// <param name="prefix">The unit's name prefix (<see cref="UnitValues.NamePrefix"/>), on a fire tag the look has already.</param>
    public static VehicleCopy? CopyVehicle(Vehicle vehicle, string key, IReadOnlyList<VehicleWeapon> weapons, IReadOnlyList<int> aimed, string prefix = ModUnit.DefaultNamePrefix)
    {
        var declarations = new StringBuilder();
        var operators = new List<string>();
        var actions = new List<string>();
        foreach (VehicleWeapon weapon in weapons)
        {
            string n = Number(weapon.Number);
            string tag = "weapon_effet_tag" + n;
            if (vehicle.Registration.Contains("\"" + tag + "\"", StringComparison.Ordinal)) tag += "_" + prefix;
            string name = "DepictionOperator_" + key + "_Weapon" + n;
            int at = weapon.Fire.Operator.IndexOf(weapon.Fire.Name, StringComparison.Ordinal);
            string text = at < 0 ? weapon.Fire.Operator : weapon.Fire.Operator[..at] + name + weapon.Fire.Operator[(at + weapon.Fire.Name.Length)..];
            text = FireEffectTag().Replace(text, "FireEffectTag = \"" + tag + "\"", 1);
            text = AnchorList().Replace(text, "Anchors = [\"" + weapon.Anchor + "\"]", 1);
            text = FxCount().Replace(text, "${1}1", 1);
            text = ShootNumber().Replace(text, match => match.Value[..^match.Groups[1].Length] + n);
            text = Regex.Replace(text, @"WeaponActiveAndCanShoot_\d+", "WeaponActiveAndCanShoot_" + n);
            declarations.Append(text.TrimEnd()).Append('\n');
            operators.Add(name);
            actions.Add("(\"" + tag + "\", " + weapon.Fire.Effect + ")");
        }
        foreach (int turret in aimed)
            if (turret is >= 1 and <= 5 && !vehicle.Registration.Contains("DepictionOperator_Turret_" + Number(turret) + "_Aim", StringComparison.Ordinal))
                operators.Add("DepictionOperator_Turret_" + Number(turret) + "_Aim");
        if (operators.Count == 0) return null;
        string registration = BlackHoleKey().Replace(vehicle.Registration, "${1}" + key + "${3}", 1);
        registration = AtListEnd(registration, "Operators", operators);
        registration = AtListEnd(registration, "Actions", actions);
        var added = new List<(string File, string Text)> { (VehicleFile, declarations + registration.TrimEnd('\n') + "\n") };
        if (vehicle.Ghost is string ghost) added.Add((GhostsFile, BlackHoleKey().Replace(ghost, "${1}" + key + "${3}", 1).TrimEnd('\n') + "\n"));
        string? crew = vehicle.Crew is null ? null : Regex.Replace(vehicle.Crew, @"(\bIdentifier\s*=\s*[""'])[^""']*([""'])", "${1}" + key + "${2}");
        return new VehicleCopy(key, added, crew);
    }

    /// <summary>A text with entries added at the end of the list after a field ("Operators = [ ... ]", "Actions = MAP[ ... ]"), each on a line of its own.</summary>
    private static string AtListEnd(string text, string field, IReadOnlyList<string> entries)
    {
        if (entries.Count == 0) return text;
        Match found = Regex.Match(text, @"\b" + Regex.Escape(field) + @"\s*=\s*(?:MAP\s*)?\[");
        if (!found.Success) return text;
        int close = CloseOf(text, found.Index + found.Length - 1);
        if (close < 0) return text;
        string before = text[..close].TrimEnd();
        string comma = before.EndsWith('[') || before.EndsWith(',') ? "" : ",";
        return before + comma + "\n" + string.Concat(entries.Select(entry => "        " + entry + ",\n")) + "    " + text[close..];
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

    /// <summary>
    /// A weapon of an aircraft to show as another: its shoot number (the N of its WeaponShootData_0_N), how the other is
    /// shown, and how many the aircraft carries of it (null to keep the count its carriage has).
    /// </summary>
    public sealed record AircraftWeapon(int Shoot, Ordnance Look, int? Carried = null);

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
    /// <param name="modelOf">
    /// Another aircraft whose model the copy has (another game unit's model): its detail levels, in battle, as a ghost
    /// and in the showroom, and its model for the carriage to hang weapons on; null for the aircraft's own. The copy is
    /// then always made, with its carriage.
    /// </param>
    /// <param name="modelMesh">That aircraft's model up close, such as "$/GFX/DepictionResources/Modele_A10_Thunderbolt_II_US".</param>
    /// <param name="adds">Weapons added to it (<see cref="AircraftAdded"/>), each fired by an operator of the copy's own; none for none.</param>
    /// <param name="aimed">The numbers of turning turrets added to a helicopter (the N of their tourelleN), each aimed by the game's operator for it.</param>
    /// <param name="prefix">The unit's name prefix (<see cref="UnitValues.NamePrefix"/>), on a fire tag the look has already.</param>
    public static AircraftCopy? CopyAircraft(Aircraft plane, string key, IReadOnlyList<AircraftWeapon> weapons, Aircraft? modelOf = null, string? modelMesh = null,
        IReadOnlyList<AircraftAdded>? adds = null, IReadOnlyList<int>? aimed = null, string prefix = ModUnit.DefaultNamePrefix)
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
            // bombs, rockets in pods and missiles hang as many as the aircraft carries (Mk 84 x4: four; Hydra x19 twice: 38),
            // as every one of the game's carriages does, whatever its carriage hung before
            if (weapon.Carried is int carried) count = carried.ToString(CultureInfo.InvariantCulture);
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
        // weapons added: each fired by an operator of its own, from a point or from the carriage; one hung anew gets the carriage's next mounts
        const string CarriageBlank = "\u0001carriage\u0001";
        var addedOperators = new StringBuilder();
        var operatorNames = new List<string>();
        var actions = new List<string>();
        foreach (AircraftAdded weapon in adds ?? [])
        {
            string n = Number(weapon.Number);
            string tag = "weapon_effet_tag" + n;
            if (registration.Contains("\"" + tag + "\"", StringComparison.Ordinal)) tag += "_" + prefix;
            string name = "Op_" + key + "_Weapon" + n;
            if (weapon.Anchor is string anchor)
                addedOperators.Append(name).Append(" is DepictionOperator_WeaponContinuousFire\n(\n    Anchors = [\"").Append(anchor).Append("\"]\n    FireEffectTag = \"").Append(tag)
                    .Append("\"\n    NbFX = 1\n    WeaponActiveAndCanShootPropertyName = \"WeaponActiveAndCanShoot_").Append(n)
                    .Append("\"\n    WeaponShootDataPropertyName = \"WeaponShootData_0_").Append(n).Append("\"\n)\n");
            else if (weapon.Index is int index && carriage is not null)
            {
                if (weapon.Mounts is string mounts && weapon.Look?.Info is string otherInfo)
                {
                    Match countOf = InfoCount().Match(otherInfo);
                    string count = weapon.Carried is int carried ? carried.ToString(CultureInfo.InvariantCulture) : countOf.Success ? countOf.Groups[1].Value : "1";
                    // the way it hangs decides the mounts it takes: aa_ for air-to-air, as_ for others
                    string type = mounts == "aa" ? "eAAM" : InfoField(otherInfo, "MissileType") is string other && other != "eAAM" ? other : "eAGM";
                    string info = "TMissileCarriageWeaponInfo( MissileCount=" + count + " MissileType=" + type
                        + (InfoField(otherInfo, "MountingType") is string mounting ? " MountingType=" + mounting : "") + " WeaponIndex=" + Number(index) + " )";
                    carriage = AtListEnd(carriage, "WeaponInfos", [info]);
                    if (generator is not null) generator = WithEntry(generator, index, weapon.Look.Hung, count);
                    if (shownGenerator is not null) shownGenerator = WithEntry(shownGenerator, index, weapon.Look.Shown, count);
                    hung = true;
                }
                addedOperators.Append(name).Append(" is DepictionOperator_WeaponMissileCarriageFire\n(\n    Connoisseur = ").Append(CarriageBlank)
                    .Append("\n    FireEffectTag = \"").Append(tag).Append("\"\n    NbProj = 1\n    WeaponIndex = ").Append(Number(index))
                    .Append("\n    WeaponShootDataPropertyName = [\"WeaponShootData_0_").Append(n).Append("\"]\n)\n");
            }
            else continue;
            operatorNames.Add(name);
            actions.Add("(\"" + tag + "\", " + weapon.Effect + ")");
        }
        foreach (int turret in aimed ?? [])
            if (turret is >= 1 and <= 5 && !registration.Contains("DepictionOperator_Turret_" + Number(turret) + "_Aim", StringComparison.Ordinal))
                operatorNames.Add("DepictionOperator_Turret_" + Number(turret) + "_Aim");
        registration = AtListEnd(AtListEnd(registration, "Operators", operatorNames), "Actions", actions);

        bool model = modelOf is not null && modelMesh is not null;
        if (!fired && !hung && !model && operatorNames.Count == 0) return kept.Count == 0 ? null : new AircraftCopy(key, [], null, false, kept);

        // another aircraft's model: its detail levels, and its model for the carriage to hang the weapons on
        string? theirAlternatives = model ? AlternativesOf().Match(modelOf!.Registration) is { Success: true } found ? found.Groups[2].Value : null : null;
        string WithTheirs(string text) => theirAlternatives is null ? text : AlternativesOf().Replace(text, "${1}" + theirAlternatives, 1);
        if (model)
        {
            // what hangs on the model's own points (rotors, flares, engine smoke, pilots) is the other aircraft's: the
            // game will not load a look whose effects name a point the model lacks (the A-10's two flare points on an A-37)
            registration = WithModelParts(WithTheirs(registration), modelOf!.Registration);
            if (carriage is not null) carriage = MeshField("MeshDescriptor").Replace(carriage, "${1}" + modelMesh, 1);
            if (generator is not null) generator = MeshField("ReferenceMesh").Replace(generator, "${1}" + modelMesh, 1);
            if (shownGenerator is not null) shownGenerator = MeshField("ReferenceMesh").Replace(shownGenerator, "${1}" + modelMesh, 1);
        }

        // the carriage and what names it are copied only when what it hangs, or the model it hangs on, changes
        bool copyCarriage = (hung || model) && carriage is not null;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (copyCarriage)
            foreach (Block block in plane.Operators.Concat(new[] { plane.Carriage, plane.Generator, plane.ShowroomCarriage, plane.ShowroomGenerator }.OfType<Block>()))
                names[block.Name] = Renamed(block.Name, plane.Key, key);
        registration = Renamed(BlackHoleKey().Replace(registration, "${1}" + key + "${3}", 1), names);
        var added = new List<(string File, string Text, string? After)>();
        if (copyCarriage)
        {
            added.Add((CarriageFile, Renamed(carriage!, names) + (plane.ShowroomCarriage is Block shownCarriage ? Renamed(shownCarriage.Text, names) : ""),
                (plane.ShowroomCarriage ?? plane.Carriage)!.Name));
            if (generator is not null)
                added.Add((CarriageDepictionFile, Renamed(generator, names) + (shownGenerator is null ? "" : Renamed(shownGenerator, names)), (plane.ShowroomGenerator ?? plane.Generator)!.Name));
        }
        string carriageName = copyCarriage ? names[plane.Carriage!.Name] : plane.Carriage?.Name ?? "";
        added.Add((AircraftFile, (copyCarriage ? string.Concat(plane.Operators.Select(op => Renamed(op.Text, names))) : "")
            + addedOperators.ToString().Replace(CarriageBlank, carriageName, StringComparison.Ordinal) + registration,
            copyCarriage && plane.Operators.Count > 0 ? plane.Operators[^1].Name : null));
        if (plane.Ghost is string ghost) added.Add((GhostsFile, WithTheirs(BlackHoleKey().Replace(ghost, "${1}" + key + "${3}", 1)), null));
        // the showroom: its own when what it hangs changes; with another's model, whatever it shows, with that model
        string? shownRegistration = model ? plane.ShowroomRegistration : hung && plane.ShowroomGenerator is not null ? plane.Showroom : null;
        if (shownRegistration is not null)
        {
            string shown = BlackHoleKey().Replace(shownRegistration, "${1}showroom_" + key + "${3}", 1);
            if (model)
            {
                shown = WithTheirs(MeshField("MeshDescriptor").Replace(shown, "${1}" + modelMesh, 1));
                // its landing gear and the like are the other aircraft's too
                if (modelOf!.ShowroomRegistration is string theirShown) shown = WithField(shown, theirShown, "SubDepictions");
            }
            added.Add((AircraftShowroomFile, Renamed(shown, names), null));
        }
        return new AircraftCopy(key, [.. added.Select(add => (add.File, add.Text.TrimEnd('\n') + "\n", add.After))], copyCarriage ? names[plane.Carriage!.Name] : null,
            shownRegistration is not null, kept);
    }

    /// <summary>A field naming a model (MeshDescriptor = $/GFX/DepictionResources/Modele_X): what comes before it (group 1).</summary>
    private static Regex MeshField(string field) => new(@"(\b" + Regex.Escape(field) + @"\s*=\s*)\$/GFX/DepictionResources/[A-Za-z0-9_]+");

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
        // a list on one line (Missiles = []) is opened onto lines of its own
        if (lineStart <= missiles.Index) return generator[..close].TrimEnd() + "\n        " + written + ",\n    " + generator[close..];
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

    /// <summary>
    /// An aircraft's registration with what belongs to another aircraft's model taken from that aircraft's (theirs):
    /// its operators other than the weapons' fire, the turrets' aim and the sound (rotors, flares, parts), its actions
    /// other than the weapons' (rotor blur), the effect lists added to them (flares, engine smoke) and its
    /// sub-depictions (pilots). The weapons and the sound stay this one's.
    /// </summary>
    private static string WithModelParts(string ours, string theirs)
    {
        static bool Weapon(string item) => WeaponOperator().IsMatch(item.Trim());
        static bool WeaponAction(string item) => item.Contains("weapon_effet_tag", StringComparison.Ordinal);
        if (ListItems(ours, "Operators") is ({ } ourOps, int opOpen, int opClose) && ListItems(theirs, "Operators") is ({ } theirOps, _, _))
            ours = WithItems(ours, opOpen, opClose, [.. ourOps.Where(Weapon), .. theirOps.Where(item => !Weapon(item))]);
        if (ListItems(ours, "Actions") is ({ } ourActions, int open, int close) && ListItems(theirs, "Actions") is ({ } theirActions, _, int theirClose))
        {
            // the lists added after the MAP: from its end to the next field
            int ourEnd = TailEnd(ours, close + 1), theirEnd = TailEnd(theirs, theirClose + 1);
            ours = ours[..(close + 1)] + theirs[(theirClose + 1)..theirEnd] + ours[ourEnd..];
            ours = WithItems(ours, open, close, [.. ourActions.Where(WeaponAction), .. theirActions.Where(item => !WeaponAction(item))]);
        }
        return WithField(ours, theirs, "SubDepictions");
    }

    /// <summary>A text with a field ("SubDepictions = [ ... ]") as another text has it: replaced, added before the end, or taken away when the other has none.</summary>
    private static string WithField(string ours, string theirs, string field)
    {
        (int Start, int End)? Span(string text)
        {
            Match found = Regex.Match(text, @"(?m)^[ \t]*" + Regex.Escape(field) + @"\s*=\s*\[");
            if (!found.Success) return null;
            int close = CloseOf(text, found.Index + found.Length - 1);
            return close < 0 ? null : (found.Index, close + 1);
        }
        (int Start, int End)? mine = Span(ours), other = Span(theirs);
        string? written = other is (int s, int e) ? theirs[s..e] : null;
        if (mine is (int start, int end))
        {
            if (written is not null) return ours[..start] + written + ours[end..];
            while (end < ours.Length && ours[end] is ' ' or '\t' or '\r') end++;
            if (end < ours.Length && ours[end] == '\n') end++;
            return ours[..start] + ours[end..];
        }
        if (written is null) return ours;
        int last = ours.LastIndexOf(')');
        return last < 0 ? ours : ours[..last].TrimEnd() + "\n" + written + "\n" + ours[last..];
    }

    /// <summary>The entries of the list after a field ("Operators = [ ... ]", "Actions = MAP[ ... ]"), split at its own commas, with its brackets; null when it has none.</summary>
    private static (List<string> Items, int Open, int Close)? ListItems(string text, string field)
    {
        Match found = Regex.Match(text, @"\b" + Regex.Escape(field) + @"\s*=\s*(?:MAP\s*)?\[");
        if (!found.Success) return null;
        int open = found.Index + found.Length - 1, close = CloseOf(text, open);
        if (close < 0) return null;
        var items = new List<string>();
        int depth = 0, from = open + 1;
        char? quote = null;
        for (int i = open + 1; i < close; i++)
        {
            char c = text[i];
            if (quote is not null) { if (c == quote) quote = null; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth--;
            else if (c == ',' && depth == 0) { items.Add(text[from..i]); from = i + 1; }
        }
        items.Add(text[from..close]);
        return ([.. items.Select(item => item.Trim()).Where(item => item.Length > 0)], open, close);
    }

    /// <summary>A text with the list between two brackets made of these entries, each on a line of its own.</summary>
    private static string WithItems(string text, int open, int close, IReadOnlyList<string> items) =>
        text[..(open + 1)] + "\n" + string.Concat(items.Select(item => "        " + item + ",\n")) + "    " + text[close..];

    /// <summary>Where what follows a list ("+ DepictionAction_Flare_Double" lines) ends: at the next field's line, or the closing bracket of what holds it.</summary>
    private static int TailEnd(string text, int from)
    {
        int depth = 0;
        char? quote = null;
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            if (quote is not null) { if (c == quote) quote = null; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c is '(' or '[') depth++;
            else if (c is ')' or ']') { if (--depth < 0) return i; }
            else if (c == '\n' && depth == 0 && FieldLine().Match(text, i + 1) is { Success: true } line && line.Index == i + 1) return i + 1;
        }
        return text.Length;
    }

    /// <summary>An operator of a look that is a weapon's or the sound's, not the model's: Op_X_Weapon2, DepictionOperator_Turret_1_Aim, $/GFX/Sound/...</summary>
    [GeneratedRegex(@"\A(?:Op_\w+_Weapon\d+|DepictionOperator_Turret_\d+_Aim|\$/GFX/Sound/\w+)\z")]
    private static partial Regex WeaponOperator();

    /// <summary>A line starting a field (SubDepictions = ...).</summary>
    [GeneratedRegex(@"\G[ \t]*[A-Za-z_]\w*\s*=")]
    private static partial Regex FieldLine();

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

    /// <summary>A squad's entry in TUnitMimeticRegistration, one a line: its key (after "squad_") and its depiction.</summary>
    [GeneratedRegex(@"^\s*\(\s*'squad_([^']+)'\s*,\s*(.+)\)\s*,?\s*$", RegexOptions.Multiline)]
    private static partial Regex SquadMimetic();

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

    [GeneratedRegex(@"(\bAlternatives\s*=\s*)(Alternatives_[A-Za-z0-9_]+)")]
    private static partial Regex AlternativesOf();

    /// <summary>A sub-depiction's first anchor (Anchors = ['bip01 spine1']): the bone (group 1).</summary>
    [GeneratedRegex(@"\bAnchors\s*=\s*\[\s*'([^']+)'")]
    private static partial Regex BackpackAnchor();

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

    [GeneratedRegex(@"TMissileCarriageWeaponInfo\s*\([^)]*\)")]
    private static partial Regex InfoList();

    [GeneratedRegex(@"WeaponShootData_\d+_(\d+)")]
    private static partial Regex ShootNumber();

    [GeneratedRegex(@"\bAnchors\s*=\s*\[([^\]]*)\]")]
    private static partial Regex AnchorList();

    [GeneratedRegex(@"(\bNbFX\s*=\s*)\d+")]
    private static partial Regex FxCount();
}
