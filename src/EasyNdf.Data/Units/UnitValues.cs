using System.Text.Json.Nodes;

namespace EasyNdf.Data.Units;

/// <summary>
/// The values the Armory lets the user give a unit: its nation, role, card picture and stats. Each is null to keep the
/// value of the unit it is given to, so only what the user changes is written. Shared by the units a mod adds
/// (<see cref="ModUnit"/>) and its changes to the game's own units (<see cref="UnitEdit"/>).
/// </summary>
public abstract class UnitValues
{
    /// <summary>Its nation's code, such as "US"; null to keep the unit's.</summary>
    public string? Nation { get; set; }

    /// <summary>Its side, "NATO" or "PACT"; null to keep the unit's.</summary>
    public string? Side { get; set; }

    /// <summary>Its role, such as "armor"; null to keep the unit's.</summary>
    public string? Role { get; set; }

    /// <summary>
    /// The Armory tab it is in (WARNO's FactoryType, without "Factory/"), such as "Support"; null to keep the unit's.
    /// Each division that offers the unit needs a cost row for the tab (<see cref="Divisions.TabRows"/>).
    /// </summary>
    public string? Factory { get; set; }

    /// <summary>A card picture of the user's own, kept with the app's data; null for the unit's own picture.</summary>
    public string? PictureFile { get; set; }

    /// <summary>A 3D model of the user's own (<see cref="Units.OwnModel"/>); null to keep the unit's.</summary>
    public OwnModel? OwnModel { get; set; }

    /// <summary>
    /// The name prefix (Settings › Armory) when it was made, which the names made for it take (its own loadout, look,
    /// picture); null for "EZ", and for anything made before the prefix was kept, so its names stay as they were.
    /// </summary>
    public string? Prefix { get; set; }

    /// <summary>The prefix its names take: <see cref="Prefix"/>, else "EZ".</summary>
    public string NamePrefix => Prefix ?? ModUnit.DefaultNamePrefix;

    /// <summary>
    /// The prefix a unit's names take in the mod: that of the mod's new unit or change to it, else the one a change
    /// made now would get (<see cref="ModUnit.PrefixForNew"/>), or <paramref name="otherwise"/> when given.
    /// </summary>
    public static string PrefixOf(Mod mod, string descriptor, string? otherwise = null) =>
        mod.Units.FirstOrDefault(unit => unit.Descriptor == descriptor)?.NamePrefix ?? UnitEdit.Of(mod, descriptor)?.NamePrefix ?? otherwise ?? ModUnit.PrefixForNew();

    /// <summary>The prefix as kept in <see cref="Prefix"/>: null for "EZ".</summary>
    public static string? Kept(string prefix) => prefix == ModUnit.DefaultNamePrefix ? null : prefix;

    /// <summary>Its cost in command points; null to keep the unit's.</summary>
    public int? Cost { get; set; }

    /// <summary>Its strength; null to keep the unit's.</summary>
    public int? Strength { get; set; }

    /// <summary>Its armour levels on each side; null to keep the unit's.</summary>
    public int? FrontArmor { get; set; }

    /// <inheritdoc cref="FrontArmor"/>
    public int? SideArmor { get; set; }

    /// <inheritdoc cref="FrontArmor"/>
    public int? RearArmor { get; set; }

    /// <inheritdoc cref="FrontArmor"/>
    public int? TopArmor { get; set; }

    /// <summary>Its speed off road, in km/h: a whole number in WARNO, with decimals in Steel Division 2; null to keep the unit's.</summary>
    public double? Speed { get; set; }

    /// <summary>Its speed on roads, in km/h; null to keep the unit's, which a new <see cref="Speed"/> can take along (<see cref="RoadSpeedOn"/>).</summary>
    public int? RoadSpeed { get; set; }

    /// <summary>Its fuel; null to keep the unit's.</summary>
    public int? Fuel { get; set; }

    /// <summary>How many seconds a full tank lasts (<see cref="Unit.Autonomy"/>); null to keep the unit's.</summary>
    public int? Autonomy { get; set; }

    /// <summary>The supply it carries; null to keep the unit's.</summary>
    public int? Supply { get; set; }

    /// <summary>Its optics; null to keep the unit's.</summary>
    public double? Optics { get; set; }

    /// <summary>How far it sees; null to keep the unit's.</summary>
    public double? Vision { get; set; }

    /// <summary>How far outside the deployment zones it may be placed; null to keep the unit's.</summary>
    public double? ForwardDeploy { get; set; }

    /// <summary>Its stealth; null to keep the unit's.</summary>
    public double? Stealth { get; set; }

    /// <summary>Its ECM (<see cref="Unit.Ecm"/>); null to keep the unit's.</summary>
    public double? Ecm { get; set; }

    /// <summary>A squad's soldiers (<see cref="Unit.Soldiers"/>); null to keep the unit's.</summary>
    public int? Soldiers { get; set; }

    /// <summary>
    /// Its specialties (<see cref="Unit.Specialties"/>), the whole list as its SpecialtiesList is to have it; null to
    /// keep the unit's.
    /// </summary>
    public IReadOnlyList<string>? Specialties { get; set; }

    /// <summary>
    /// The game's traits whose effect the unit is given (<see cref="GameTraits"/>), by code name, whether or not its card shows
    /// them (<see cref="Specialties"/>); null for none. A tick made before 1.3.3 is not among them: it only shows the icon, as
    /// it did then.
    /// </summary>
    public IReadOnlyList<string>? EffectsGiven { get; set; }

    /// <summary>The game's traits whose effect is taken from the unit, by code name; null for none.</summary>
    public IReadOnlyList<string>? EffectsTaken { get; set; }

    /// <summary>Whether it gives or takes the effect of any trait.</summary>
    public bool ChangesEffects => EffectsGiven is { Count: > 0 } || EffectsTaken is { Count: > 0 };

    /// <summary>
    /// The changes to its weapons (swapped, taken off, added), by their places in the loadout of the unit it is given to;
    /// none to keep its weapons. With any, the unit gets a loadout of its own (<see cref="Weapons.LoadoutRules"/>).
    /// </summary>
    public List<Weapons.LoadoutChange> LoadoutChanges { get; set; } = [];

    /// <summary>
    /// The loadout the weapon changes are made on, by descriptor (the unit's, or for a unit the mod adds, its model's),
    /// kept with them: with the mod's own export as the Armory's source, the unit already has its own loadout there,
    /// and the changes' places are in this one.
    /// </summary>
    public string? LoadoutFrom { get; set; }

    /// <summary>
    /// The weapons <see cref="LoadoutFrom"/> had at each place when the weapon changes were made
    /// (<see cref="Weapons.LoadoutPlaces.TextOf"/>): after a game update that moved them, the changes follow their weapons
    /// (<see cref="Weapons.LoadoutPlaces"/>). Null for changes made before it was kept, until the Armory next saves them.
    /// </summary>
    public string? LoadoutWas { get; set; }

    /// <summary>A stat given, by its field (<see cref="UnitField"/>); null when it is not given, or is not a stat.</summary>
    public double? Given(string field) => field switch
    {
        UnitField.Cost => Cost,
        UnitField.Strength => Strength,
        UnitField.FrontArmor => FrontArmor,
        UnitField.SideArmor => SideArmor,
        UnitField.RearArmor => RearArmor,
        UnitField.TopArmor => TopArmor,
        UnitField.Speed => Speed,
        UnitField.RoadSpeed => RoadSpeed,
        UnitField.Fuel => Fuel,
        UnitField.Autonomy => Autonomy,
        UnitField.Supply => Supply,
        UnitField.Optics => Optics,
        UnitField.Vision => Vision,
        UnitField.ForwardDeploy => ForwardDeploy,
        UnitField.Stealth => Stealth,
        UnitField.Ecm => Ecm,
        UnitField.Soldiers => Soldiers,
        _ => null,
    };

    /// <summary>
    /// Gives a stat, by its field (<see cref="UnitField"/>), or takes it back with null. The values the game writes as
    /// whole numbers are rounded to one.
    /// </summary>
    public void Give(string field, double? value)
    {
        int? whole = value is double number ? (int)Math.Round(number) : null;
        switch (field)
        {
            case UnitField.Cost: Cost = whole; break;
            case UnitField.Strength: Strength = whole; break;
            case UnitField.FrontArmor: FrontArmor = whole; break;
            case UnitField.SideArmor: SideArmor = whole; break;
            case UnitField.RearArmor: RearArmor = whole; break;
            case UnitField.TopArmor: TopArmor = whole; break;
            case UnitField.Speed: Speed = value; break;
            case UnitField.RoadSpeed: RoadSpeed = whole; break;
            case UnitField.Fuel: Fuel = whole; break;
            case UnitField.Autonomy: Autonomy = whole; break;
            case UnitField.Supply: Supply = whole; break;
            case UnitField.Optics: Optics = value; break;
            case UnitField.Vision: Vision = value; break;
            case UnitField.ForwardDeploy: ForwardDeploy = value; break;
            case UnitField.Stealth: Stealth = value; break;
            case UnitField.Ecm: Ecm = value; break;
            case UnitField.Soldiers: Soldiers = whole; break;
        }
    }

    /// <summary>
    /// Takes the values another gives where this one keeps the unit's (null): a new unit made from a game unit the mod
    /// changes starts from that unit as the mod has it. Its weapon changes are left alone: they are by places in the
    /// loadout, and the New Unit window starts its own from the other's.
    /// </summary>
    public void TakeWhereKept(UnitValues other)
    {
        Nation ??= other.Nation;
        Side ??= other.Side;
        Role ??= other.Role;
        Factory ??= other.Factory;
        PictureFile ??= other.PictureFile;
        OwnModel ??= other.OwnModel;
        Cost ??= other.Cost;
        Strength ??= other.Strength;
        FrontArmor ??= other.FrontArmor;
        SideArmor ??= other.SideArmor;
        RearArmor ??= other.RearArmor;
        TopArmor ??= other.TopArmor;
        Speed ??= other.Speed;
        RoadSpeed ??= other.RoadSpeed;
        Fuel ??= other.Fuel;
        Autonomy ??= other.Autonomy;
        Supply ??= other.Supply;
        Optics ??= other.Optics;
        Vision ??= other.Vision;
        ForwardDeploy ??= other.ForwardDeploy;
        Stealth ??= other.Stealth;
        Ecm ??= other.Ecm;
        Soldiers ??= other.Soldiers;
        Specialties ??= other.Specialties;
        EffectsGiven ??= other.EffectsGiven;
        EffectsTaken ??= other.EffectsTaken;
    }

    /// <summary>Files its model of the user's own under a key of its own (<see cref="Units.OwnModel.KeyFor"/>), as a model the user gives the unit has; the key.</summary>
    public string GiveModelOwnKey(string descriptor)
    {
        // a copy of the model: the unit it was taken from may still hold it
        OwnModel = OwnModel!.Copy();
        return OwnModel.Key = Units.OwnModel.KeyFor(descriptor, NamePrefix);
    }

    /// <summary>The fields of the values given (<see cref="UnitField"/>), for the marks that show them as changed.</summary>
    public IEnumerable<string> FieldsGiven()
    {
        if (LoadoutChanges.Count > 0) yield return UnitField.Weapons;
        if (Nation is not null) yield return UnitField.Nation;
        if (Role is not null) yield return UnitField.Role;
        if (Factory is not null) yield return UnitField.Factory;
        if (Specialties is not null || ChangesEffects) yield return UnitField.Specialties;
        foreach (EditableStat stat in EditableStat.All)
            if (Given(stat.Field) is not null) yield return stat.Field;
    }

    /// <summary>Whether it gives any value at all.</summary>
    public bool GivesAnything => Nation is not null || Side is not null || Role is not null || Factory is not null || PictureFile is not null || OwnModel is not null || LoadoutChanges.Count > 0
        || Specialties is not null || ChangesEffects
        || EditableStat.All.Any(stat => Given(stat.Field) is not null);

    /// <summary>The road speed a unit has with these values, as its card shows it: the one given, else what <see cref="RoadSpeedAt"/> says.</summary>
    public double? RoadSpeedOn(Unit unit) => RoadSpeed ?? RoadSpeedAt(Speed, unit);

    /// <summary>
    /// The road speed a unit has with another speed: its own, which the speed takes along once it passes it, as no vehicle of
    /// either game is slower on roads than off them. WARNO's squads that are (18 km/h, 16 on roads) keep that share of it.
    /// </summary>
    /// <param name="speed">The new speed; null for the unit's own.</param>
    /// <param name="unit">The unit.</param>
    public static double? RoadSpeedAt(double? speed, Unit unit) =>
        speed is double given && unit is { RoadSpeed: double road, Speed: > 0 and double own } ? Math.Max(road, Math.Round(given * Math.Min(1, road / own))) : unit.RoadSpeed;

    /// <summary>The road speed to write on its card: the one given, or the one its new speed takes along; null when it keeps its own.</summary>
    public int? NewRoadSpeed(Unit unit) => RoadSpeed ?? (RoadSpeedOn(unit) is double road && road != unit.RoadSpeed ? (int)road : null);

    /// <summary>
    /// The road factor a WARNO unit has with these values, as the rules write it: its own while neither of its speeds is given.
    /// Steel Division 2's is left as it is, as nothing shows it.
    /// </summary>
    private double? RoadFactorOn(Unit unit) =>
        unit is { SpeedScale: 1, RoadFactor: not null } && (RoadSpeed ?? Speed) is not null && RoadSpeedOn(unit) is double road && (Speed ?? unit.Speed) is > 0 and double speed
            ? Unit.RoadFactorFor(road, speed, Game.GameTitle.Warno) : unit.RoadFactor;

    /// <summary>
    /// A unit as it is with these values: <paramref name="unit"/> with the values given in place of its own, and
    /// everything else (weapons, model) its own.
    /// </summary>
    /// <param name="unit">The unit the values are given to.</param>
    /// <param name="descriptor">The descriptor of the unit made.</param>
    /// <param name="name">Its name.</param>
    /// <param name="file">The file it is in.</param>
    /// <param name="deckNumber">Its number for deck codes, or null for none.</param>
    /// <param name="divisions">The divisions it is in.</param>
    protected Unit Over(Unit unit, string descriptor, string name, string file, int? deckNumber, IReadOnlyList<string> divisions) => GameTraits.On(new Unit
    {
        Descriptor = descriptor,
        File = file,
        Name = name,
        Side = Side ?? unit.Side,
        Nation = Nation ?? unit.Nation,
        Factory = Factory ?? unit.Factory,
        Role = Role ?? unit.Role,
        // the role's name in the game's own words goes with the game's role only
        RoleName = Role is null ? unit.RoleName : null,
        UpgradesFrom = unit.UpgradesFrom,
        Cost = Cost ?? unit.Cost,
        Strength = Strength ?? unit.Strength,
        ArmorFamilies = unit.ArmorFamilies,
        Armor = new UnitArmor(FrontArmor ?? unit.Armor.Front, SideArmor ?? unit.Armor.Sides, RearArmor ?? unit.Armor.Rear, TopArmor ?? unit.Armor.Top),
        Speed = Speed ?? unit.Speed,
        SpeedScale = unit.SpeedScale,
        SpeedIsInFlight = unit.SpeedIsInFlight,
        OpticsInFlight = unit.OpticsInFlight,
        RoadSpeed = RoadSpeedOn(unit),
        RoadFactor = RoadFactorOn(unit),
        Optics = Optics ?? unit.Optics,
        Vision = Vision ?? unit.Vision,
        ForwardDeploy = ForwardDeploy ?? unit.ForwardDeploy,
        MetresScale = unit.MetresScale,
        Stealth = Stealth ?? unit.Stealth,
        Fuel = Fuel ?? unit.Fuel,
        Autonomy = Autonomy ?? unit.Autonomy,
        Supply = Supply ?? unit.Supply,
        Ecm = Ecm ?? unit.Ecm,
        Soldiers = Soldiers ?? unit.Soldiers,
        Specialties = Specialties ?? unit.Specialties,
        Abilities = unit.Abilities,
        SpecialOrders = unit.SpecialOrders,
        OrderList = unit.OrderList,
        Tags = unit.Tags,
        CarriesTags = unit.CarriesTags,
        Seats = unit.Seats,
        SeatsTaken = unit.SeatsTaken,
        HasDeckNumber = deckNumber is not null,
        DeckNumber = deckNumber,
        Weapons = unit.Weapons,
        WeaponSet = unit.WeaponSet,
        Divisions = divisions,
        PictureSource = PictureFile ?? unit.PictureSource,
        // its model: a model of the user's own is filed under a key of its own (MimeticName, BlackHoleKey, ReferenceMesh, see
        // UnitChangeRules.OwnModelActions); else the unit's, as a copy keeps it
        Look = OwnModel is OwnModel own
            ? (unit.Look ?? new UnitLook(null, null, null)) with { Mesh = own.Resource("High"), Mimetic = own.Key, Depiction = own.Key }
            : unit.Look,
        AttackStrategies = unit.AttackStrategies,
        Build = unit.Build,
    }, EffectsGiven, EffectsTaken, Strength is not null, ForwardDeploy is not null);

    /// <summary>
    /// The game's unit a mod's values start from, with what its ticks give it and take from it: what the mod's own specialties
    /// then change (<see cref="Units.SpecialtyEffects"/>).
    /// </summary>
    public Unit WithTraits(Unit unit) =>
        !ChangesEffects ? unit : GameTraits.On(Specialties is null ? unit : unit.WithSpecialties(Specialties), EffectsGiven, EffectsTaken);

    /// <summary>
    /// The armour levels given that the game does not allow for the sides' armour families (see <see cref="ArmorLevels"/>),
    /// each as its side's name and level; none when every one is allowed or the families are not known.
    /// </summary>
    /// <param name="unit">The unit the values are given to, whose armour families they are.</param>
    /// <param name="levels">The levels of each armour family, from the game's DamageResistance.ndf.</param>
    public List<(string Side, int Level, string Family)> ArmorOutOfRange(Unit unit, IReadOnlyDictionary<string, int>? levels)
    {
        var wrong = new List<(string, int, string)>();
        void Check(string side, int? level, string? family)
        {
            if (level is int given && family is not null && !ArmorLevels.Allows(levels, family, given)) wrong.Add((side, given, family));
        }
        Check("Front", FrontArmor, unit.ArmorFamilies.Front);
        Check("Sides", SideArmor, unit.ArmorFamilies.Sides);
        Check("Rear", RearArmor, unit.ArmorFamilies.Rear);
        Check("Top", TopArmor, unit.ArmorFamilies.Top);
        return wrong;
    }

    // ---- the mod file ----

    /// <summary>Adds the values given to an entry of the mod file; those not given are left out.</summary>
    protected void WriteValues(JsonObject json)
    {
        AddIfGiven(json, "Nation", Nation);
        AddIfGiven(json, "Side", Side);
        AddIfGiven(json, "Role", Role);
        AddIfGiven(json, "Factory", Factory);
        AddIfGiven(json, "PictureFile", PictureFile);
        AddIfGiven(json, "Cost", Cost);
        AddIfGiven(json, "Strength", Strength);
        AddIfGiven(json, "FrontArmor", FrontArmor);
        AddIfGiven(json, "SideArmor", SideArmor);
        AddIfGiven(json, "RearArmor", RearArmor);
        AddIfGiven(json, "TopArmor", TopArmor);
        AddIfGiven(json, "Speed", Speed);
        AddIfGiven(json, "RoadSpeed", RoadSpeed);
        AddIfGiven(json, "Fuel", Fuel);
        AddIfGiven(json, "Autonomy", Autonomy);
        AddIfGiven(json, "Supply", Supply);
        AddIfGiven(json, "Optics", Optics);
        AddIfGiven(json, "Vision", Vision);
        AddIfGiven(json, "ForwardDeploy", ForwardDeploy);
        AddIfGiven(json, "Stealth", Stealth);
        AddIfGiven(json, "Ecm", Ecm);
        AddIfGiven(json, "Soldiers", Soldiers);
        if (Specialties is not null) json["Specialties"] = new JsonArray([.. Specialties.Select(name => (JsonNode)name)]);
        if (EffectsGiven is { Count: > 0 }) json["EffectsGiven"] = new JsonArray([.. EffectsGiven.Select(name => (JsonNode)name)]);
        if (EffectsTaken is { Count: > 0 }) json["EffectsTaken"] = new JsonArray([.. EffectsTaken.Select(name => (JsonNode)name)]);
        if (LoadoutChanges.Count > 0) json["Loadout"] = new JsonArray([.. LoadoutChanges.Select(change => (JsonNode)change.ToJson())]);
        AddIfGiven(json, "LoadoutFrom", LoadoutFrom);
        if (LoadoutChanges.Count > 0) AddIfGiven(json, "LoadoutWas", LoadoutWas);
        AddIfGiven(json, "Prefix", Prefix);
        if (OwnModel is not null) json["OwnModel"] = OwnModel.ToJson();
    }

    /// <summary>Reads the values of an entry of the mod file; what it does not have stays null, kept from the unit.</summary>
    protected void ReadValues(JsonObject json)
    {
        Nation = Text(json["Nation"]);
        Side = Text(json["Side"]);
        Role = Text(json["Role"]);
        Factory = Text(json["Factory"]);
        PictureFile = Text(json["PictureFile"]);
        Cost = WholeNumber(json["Cost"]);
        Strength = WholeNumber(json["Strength"]);
        FrontArmor = WholeNumber(json["FrontArmor"]);
        SideArmor = WholeNumber(json["SideArmor"]);
        RearArmor = WholeNumber(json["RearArmor"]);
        TopArmor = WholeNumber(json["TopArmor"]);
        Speed = Number(json["Speed"]);
        RoadSpeed = WholeNumber(json["RoadSpeed"]);
        Fuel = WholeNumber(json["Fuel"]);
        Autonomy = WholeNumber(json["Autonomy"]);
        Supply = WholeNumber(json["Supply"]);
        Optics = Number(json["Optics"]);
        Vision = Number(json["Vision"]);
        ForwardDeploy = Number(json["ForwardDeploy"]);
        Stealth = Number(json["Stealth"]);
        Ecm = Number(json["Ecm"]);
        Soldiers = WholeNumber(json["Soldiers"]);
        Specialties = json["Specialties"] is JsonArray specialties ? [.. specialties.Select(Text).OfType<string>()] : null;
        EffectsGiven = json["EffectsGiven"] is JsonArray { Count: > 0 } given ? [.. given.Select(Text).OfType<string>()] : null;
        EffectsTaken = json["EffectsTaken"] is JsonArray { Count: > 0 } taken ? [.. taken.Select(Text).OfType<string>()] : null;
        LoadoutChanges = [.. (json["Loadout"] as JsonArray ?? []).Select(Weapons.LoadoutChange.FromJson).OfType<Weapons.LoadoutChange>()];
        LoadoutFrom = Text(json["LoadoutFrom"]);
        LoadoutWas = Text(json["LoadoutWas"]);
        Prefix = Text(json["Prefix"]);
        OwnModel = OwnModel.FromJson(json["OwnModel"]);
    }

    /// <summary>
    /// A unit as it is with these changes to its weapons: with a loadout of its own (named for <paramref name="owner"/>)
    /// and the weapons the changes leave it. The same unit when there are none, or its loadout is not known.
    /// </summary>
    /// <param name="unit">The unit, its other values given already.</param>
    /// <param name="owner">The unit whose own loadout it is, by descriptor.</param>
    /// <param name="loadouts">The loadouts by descriptor, the unit's among them.</param>
    /// <param name="weapons">The weapons by descriptor, to show those it carries.</param>
    public Unit WithLoadoutChanges(Unit unit, string owner, IReadOnlyDictionary<string, Weapons.Loadout>? loadouts, IReadOnlyDictionary<string, Weapons.Weapon> weapons)
    {
        if (LoadoutChanges.Count == 0 || (LoadoutFrom ?? unit.WeaponSet) is not string set || loadouts?.GetValueOrDefault(set) is not Weapons.Loadout loadout) return unit;
        Weapons.Loadout changed = Weapons.LoadoutRules.Changed(loadout, LoadoutChanges, Weapons.LoadoutRules.OwnLoadoutName(owner, NamePrefix));
        return unit.WithLoadout(changed.Descriptor, Weapons.LoadoutRules.WeaponsOf(changed, weapons));
    }

    /// <summary>Adds a text to an entry of the mod file, when it is given.</summary>
    protected static void AddIfGiven(JsonObject json, string key, string? value)
    {
        if (value is not null) json[key] = value;
    }

    /// <summary>Adds a number to an entry of the mod file, when it is given.</summary>
    protected static void AddIfGiven(JsonObject json, string key, double? value)
    {
        if (value is double number) json[key] = number;
    }

    /// <summary>Adds a whole number to an entry of the mod file, when it is given.</summary>
    protected static void AddIfGiven(JsonObject json, string key, int? value)
    {
        if (value is int number) json[key] = number;
    }

    /// <summary>A text of the mod file; null where it has none.</summary>
    protected static string? Text(JsonNode? node) => node is null ? null : JsonValues.AsText(node);

    /// <summary>A whole number of the mod file; null where it has none.</summary>
    protected static int? WholeNumber(JsonNode? node) => Number(node) is double number ? (int)Math.Round(number) : null;

    /// <summary>
    /// A number, read from a file or made in code: a value made from a whole number in code is not read as a double,
    /// so it is tried as one first.
    /// </summary>
    private static double? Number(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        if (value.TryGetValue(out int whole)) return whole;
        return value.TryGetValue(out double number) ? number : null;
    }
}
