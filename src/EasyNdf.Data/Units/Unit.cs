namespace EasyNdf.Data.Units;

/// <summary>A unit's armour on each side, as the game's armour levels (0 for none); null where the game gives none.</summary>
public sealed record UnitArmor(int? Front, int? Sides, int? Rear, int? Top);

/// <summary>
/// The armour family of each side of a unit, as WARNO names them, such as "ResistanceFamily_blindage" (tanks) or
/// "ResistanceFamily_helico"; null where the game gives none (Steel Division 2 has no families).
/// </summary>
public sealed record UnitArmorFamilies(string? Front, string? Sides, string? Rear, string? Top);

/// <summary>One of a unit's weapons, with the numbers from its ammunition.</summary>
/// <param name="Name">The weapon's name, made from its ammunition's: "Ammo_Canon_AP_120_mm_L52_M68" is "Canon AP 120 mm L52 M68".</param>
/// <param name="Count">How many of it the unit has (its NbWeapons), 1 at least.</param>
/// <param name="DamageFamily">Its kind of damage, as the game names it: "ap", "he", "fmballe" (WARNO), "AP", "HE", "Balle" (Steel Division 2).</param>
/// <param name="DamageLevel">The level of that damage, such as 32 for AP 32; 0 when the game gives none.</param>
/// <param name="Range">Its longest range, against ground, helicopters or planes, in the game's range unit.</param>
/// <param name="Damage">Its physical damage.</param>
/// <param name="Suppression">Its suppression damage.</param>
/// <param name="SalvoSeconds">The seconds between two salvos.</param>
/// <param name="Ammunition">The ammunition's descriptor, such as "Ammo_Canon_AP_120_mm_L52_M68".</param>
/// <param name="AmmunitionFile">The file it is in: "Ammunition.ndf", or "AmmunitionMissiles.ndf" for WARNO's missiles.</param>
/// <param name="Missile">The missile's descriptor in MissileDescriptors.ndf, for a missile; otherwise null.</param>
public sealed record UnitWeapon(
    string Name, int Count, string DamageFamily, int DamageLevel, double? Range, double? Damage, double? Suppression,
    double? SalvoSeconds, string Ammunition, string? AmmunitionFile, string? Missile)
{
    /// <summary>Its sort and its tab when the game's own word gives its kind (<see cref="Weapons.Weapon.ClassFromGame"/>); null to work them out from its name and damage.</summary>
    public WeaponKind? Sort { get; init; }

    /// <inheritdoc cref="Sort"/>
    public Weapons.WeaponCategory? Category { get; init; }
}

/// <summary>A unit, with what the Units tab shows of it.</summary>
public sealed class Unit
{
    /// <summary>Its descriptor, such as "Descriptor_Unit_M1A1_Abrams_US".</summary>
    public required string Descriptor { get; init; }

    /// <summary>
    /// The file it is in: UniteDescriptor.ndf, or BuildingDescriptors.ndf for a unit that is a building, such as an FOB.
    /// </summary>
    public string File { get; init; } = "UniteDescriptor.ndf";

    private string name = "";

    /// <summary>Its in-game name; when the game has none, a name made from its descriptor.</summary>
    public required string Name { get => name; init => name = value; }

    /// <summary>Its side: "NATO" or "PACT" (WARNO), "Allied" or "Axis" (Steel Division 2).</summary>
    public string Side { get; init; } = "";

    /// <summary>Its nation's code, such as "US" or "SOV".</summary>
    public string Nation { get; init; } = "";

    /// <summary>The factory it is bought from, such as "Tanks" or "Infantry".</summary>
    public string Factory { get; init; } = "";

    /// <summary>Its role, such as "armor" (WARNO) or "TArmor" (Steel Division 2); empty when it has none.</summary>
    public string Role { get; init; } = "";

    /// <summary>
    /// What the game counts it as in its strategic tallies (TypeStrategicCount), such as "Armor_Heavy"; empty when it
    /// has none. Tells apart units that share a role, such as light and heavy tanks.
    /// </summary>
    public string StrategicType { get; init; } = "";

    /// <summary>Whether it flies (a helicopter or a plane, whatever its category): it finds its way as an aircraft.</summary>
    public bool Flies { get; init; }

    /// <summary>
    /// Its role's in-game name, when the game gives one: Steel Division 2's roles are text keys of the game's own
    /// (TypeSpecificToken). Null for WARNO, whose roles are codes the app names itself.
    /// </summary>
    public string? RoleName { get; init; }

    /// <summary>
    /// The unit it upgrades from (UpgradeFromUnit), by descriptor, such as the M1A1 Abrams's "Descriptor_Unit_M1A1_Abrams_CMD_US";
    /// null when it upgrades from none. The game's deck builder puts each chain of upgrades on a row of its own.
    /// </summary>
    public string? UpgradesFrom { get; init; }

    /// <summary>Its cost in command points.</summary>
    public double? Cost { get; init; }

    /// <summary>Its strength: how much damage it takes to destroy it.</summary>
    public double? Strength { get => strength; init => strength = value; }

    private double? strength;

    /// <summary>A squad's soldiers (SoldierCount); null for a unit that is not a squad.</summary>
    public int? Soldiers { get; init; }

    /// <summary>Its armour.</summary>
    public UnitArmor Armor { get; init; } = new(null, null, null, null);

    /// <summary>Its armour family on each side, which sets the levels its armour can have (<see cref="ArmorLevels"/>).</summary>
    public UnitArmorFamilies ArmorFamilies { get; init; } = new(null, null, null, null);

    /// <summary>
    /// Its speed off road, in km/h as the game shows it; for a plane, its speed in flight. Steel Division 2's files
    /// write it in their own unit, <see cref="SpeedScale"/> times larger; when that is not known, it is the files' number.
    /// </summary>
    public double? Speed { get; init; }

    /// <summary>
    /// How many of the files' speed units make one km/h as the game shows it: 1 for WARNO, whose files give km/h;
    /// in Steel Division 2, the speed's "fake factor" (UnitDescriptorResource.ndf's SpeedFakeFactorVehicle,
    /// SpeedFakeFactorInfantry, SpeedFakeFactorAir), by which the game divides Maxspeed's number to show km/h. Null
    /// when it is not known: <see cref="Speed"/> is then the files' own number.
    /// </summary>
    public double? SpeedScale { get; init; } = 1;

    /// <summary>
    /// Whether its speed is a plane's in flight, so a change is written where it was read: WARNO's SpeedInKmph (beside the
    /// MaxSpeedInKmph every unit has), Steel Division 2's TAirplaneMovementModuleDescriptor's Speed (a land unit has
    /// Maxspeed instead).
    /// </summary>
    public bool SpeedIsInFlight { get; init; }

    /// <summary>Its speed on roads, in km/h, as its card shows it.</summary>
    public double? RoadSpeed { get; init; }

    /// <summary>
    /// How many times its speed a unit drives on roads (WARNO's SpeedBonusFactorOnRoad, Steel Division 2's 1 +
    /// SpeedBonusOnRoad); null without one. <see cref="RoadSpeed"/> is only what the card says: a change to it changes this
    /// one too (<see cref="RoadFactorFor"/>).
    /// </summary>
    public double? RoadFactor { get; init; }

    /// <summary>
    /// The <see cref="RoadFactor"/> that goes with a road speed: every ground unit of WARNO drives 1.25 times what its card
    /// says there, and the cards of Steel Division 2 say 0.312 of the files' speed. WARNO stops at one below 1, so a unit is
    /// never slower on roads than off them.
    /// </summary>
    /// <param name="roadSpeed">The speed on roads, as the card shows it.</param>
    /// <param name="speed">The unit's speed, as the files have it.</param>
    /// <param name="game">The game the unit is from.</param>
    public static double RoadFactorFor(double roadSpeed, double speed, Game.GameTitle game) =>
        Math.Max(1, Math.Round(roadSpeed / speed * (game == Game.GameTitle.SteelDivision2 ? 1 / 0.312 : 1.25), 3));

    /// <summary>How fast it speeds up, in the game's GRU a second each second (WARNO's MaxAccelerationGRU); null when not given.</summary>
    public double? AccelerationGru { get; init; }

    /// <summary>How fast it slows down, in the game's GRU a second each second (WARNO's MaxDecelerationGRU); null when not given.</summary>
    public double? DecelerationGru { get; init; }

    /// <summary>Its optics: how well it spots.</summary>
    public double? Optics { get; init; }

    /// <summary>
    /// Whether its optics are a plane's, spotting from the air: WARNO's planes keep 0 under EOpticalStrength/Standard
    /// and their optics under LowAltitude and HighAltitude (the same number in every plane of the game), so
    /// <see cref="Optics"/> is read from LowAltitude and a change is written to both.
    /// </summary>
    public bool OpticsInFlight { get; init; }

    /// <summary>
    /// How far it sees: in WARNO's GRU; in Steel Division 2, in metres as the game shows them (see
    /// <see cref="MetresScale"/>).
    /// </summary>
    public double? Vision { get; init; }

    /// <summary>
    /// How many of the files' distance units make one metre as the game shows it: in Steel Division 2, whose files
    /// write ((N) * Metre), 1 / GDConstantes.ndf's MultiplicateurMetreRTSVersDistanceFeedbackTactique (5: the game
    /// shows 12500 as 2,500 m). Null when the game's distances are not in metres (WARNO's GRU), or the scale is not
    /// known: <see cref="Vision"/> is then the files' own number.
    /// </summary>
    public double? MetresScale { get; init; }

    /// <summary>Its stealth: how hard it is to spot.</summary>
    public double? Stealth { get; init; }

    /// <summary>Its fuel.</summary>
    public double? Fuel { get; init; }

    /// <summary>How long a full tank lasts while it drives or flies, in seconds (FuelMoveDuration), however much fuel that is.</summary>
    public double? Autonomy { get; init; }

    /// <summary>
    /// How far some seconds of driving take a WARNO unit, in whole kilometers as its card shows them for a full tank: off
    /// roads, and on roads for one that drives there faster (a helicopter has the one number). Null for a plane, whose card
    /// shows the seconds, and for Steel Division 2.
    /// </summary>
    /// <param name="seconds">The seconds, such as its <see cref="Autonomy"/>.</param>
    public (int OffRoads, int? OnRoads)? KilometersIn(double seconds)
    {
        if (SpeedIsInFlight || SpeedScale != 1 || Speed is not double speed) return null;
        // the game has 2.92198967 GRU to a meter (LBUToGRUConversionFactor) and shows a thousand of them as a kilometer, the rest cut off
        double offRoads = seconds * speed / 3.6 * 2.92198967 / 1000;
        return ((int)Math.Floor(offRoads + 1e-6), RoadFactor is double factor ? (int)Math.Floor(offRoads * factor + 1e-6) : null);
    }

    /// <summary>The supply a supply unit carries (WARNO's SupplyCapacity); null for a unit that carries none.</summary>
    public double? Supply { get; init; }

    /// <summary>
    /// How far outside its side's deployment zones it may be placed (WARNO's DeploymentShiftGRU, which the game shows
    /// as metres); null for a unit without it, which deploys only inside them.
    /// </summary>
    public double? ForwardDeploy { get => forwardDeploy; init => forwardDeploy = value; }

    private double? forwardDeploy;

    /// <summary>
    /// Its ECM: a guided missile's chance to hit it is multiplied by (1 + ECM), so -0.3 leaves 70% of it; WARNO's
    /// HitRollECM, in Steel Division 2 too. 0 for most units; null where a unit has none.
    /// </summary>
    public double? Ecm { get; init; }

    /// <summary>Its specialties, as the game names them.</summary>
    public IReadOnlyList<string> Specialties { get => specialties; init => specialties = value; }

    private IReadOnlyList<string> specialties = [];

    /// <summary>The same unit with other specialties on its card; this one stays as it is.</summary>
    internal Unit WithSpecialties(IReadOnlyList<string> shown)
    {
        var copy = (Unit)MemberwiseClone();
        copy.specialties = shown;
        return copy;
    }

    /// <summary>
    /// The abilities it has (TCapaciteModuleDescriptor's DefaultSkillList), each without "Capacite_": "Choc",
    /// "resolute"; null when it has no abilities module.
    /// </summary>
    public IReadOnlyList<string>? Abilities { get => abilities; init => abilities = value; }

    private IReadOnlyList<string>? abilities;

    /// <summary>The orders of the order panel's Special column it can be given (smoke, unload, sell), for where an ability's button goes.</summary>
    public SpecialOrders SpecialOrders { get => specialOrders; init => specialOrders = value; }

    private SpecialOrders specialOrders;

    /// <summary>The list of the orders it takes (its ValidOrders): "Descriptor_OrderAvailability_AMX_30_FR"; null when it names none.</summary>
    public string? OrderList { get; init; }

    /// <summary>Its tags (TTagsModuleDescriptor's TagSet), such as "Infanterie" or "Crew": what a transport looks at.</summary>
    public IReadOnlyList<string> Tags { get => tags; init => tags = value; }

    private IReadOnlyList<string> tags = [];

    /// <summary>
    /// Whether it is a command unit: the game tags those "Commandant" (they have a commander module too). A deck
    /// needs one to be valid.
    /// </summary>
    public bool IsCommandUnit => Tags.Contains("Commandant");

    /// <summary>Whether it is a plane or a helicopter.</summary>
    public bool IsAircraft => Tags.Contains("Avion") || Tags.Contains("Helo");

    /// <summary>
    /// As a transport, the tags of the units it can carry (its TTransporterModuleDescriptor's TransportableTagSet), such
    /// as "Crew"; null for a unit that is not a transport.
    /// </summary>
    public IReadOnlyList<string>? CarriesTags { get => carriesTags; init => carriesTags = value; }

    private IReadOnlyList<string>? carriesTags;

    /// <summary>As a transport, how many seats it has (NbSeatsAvailable); null for a unit that is not one.</summary>
    public double? Seats { get => seats; init => seats = value; }

    private double? seats;

    /// <summary>
    /// How many seats it takes in a transport (its TTransportableModuleDescriptor's NbSeatsOccupied); null for a unit
    /// that cannot ride in one, such as a tank.
    /// </summary>
    public double? SeatsTaken { get => seatsTaken; init => seatsTaken = value; }

    private double? seatsTaken;

    /// <summary>
    /// Whether the game gives it a number for deck codes (DeckSerializer.ndf's UnitIds). A unit without one cannot be
    /// in a deck, so it is never offered as a transport.
    /// </summary>
    public bool HasDeckNumber { get; init; }

    /// <summary>Its number for deck codes (DeckSerializer.ndf's UnitIds); null when it has none.</summary>
    public int? DeckNumber { get; init; }

    private IReadOnlyList<UnitWeapon> weapons = [];

    /// <summary>Its weapons, in the order its weapon set lists them.</summary>
    public IReadOnlyList<UnitWeapon> Weapons { get => weapons; init => weapons = value; }

    /// <summary>The same unit carrying other weapons, as a mod's weapon changes make it; this one stays as it is.</summary>
    public Unit WithWeapons(IReadOnlyList<UnitWeapon> carried)
    {
        var copy = (Unit)MemberwiseClone();
        copy.weapons = carried;
        return copy;
    }

    /// <summary>
    /// The same unit with a loadout of its own (another weapon set) and the weapons it carries, as a mod's changes to
    /// its weapons make it; this one stays as it is.
    /// </summary>
    public Unit WithLoadout(string loadout, IReadOnlyList<UnitWeapon> carried)
    {
        var copy = (Unit)MemberwiseClone();
        copy.weapons = carried;
        copy.weaponSet = loadout;
        return copy;
    }

    private string? weaponSet;

    /// <summary>Its weapon set in WeaponDescriptor.ndf, such as "WeaponDescriptor_M1A1_Abrams_US"; null when it has none.</summary>
    public string? WeaponSet { get => weaponSet; init => weaponSet = value; }

    /// <summary>The names of the multiplayer divisions it is in.</summary>
    public IReadOnlyList<string> Divisions { get; init; } = [];

    private string? pictureSource;

    /// <summary>Its picture's path in the game, such as "GameData:/Assets/2D/Interface/Common/UnitsIcons/NATO/M1A1_Abrams_US.png".</summary>
    public string? PictureSource { get => pictureSource; init => pictureSource = value; }

    /// <summary>
    /// How the game names its 3D model, for the model viewer; null for a unit that names none. A unit made from another
    /// keeps its model unit's, as it keeps its model.
    /// </summary>
    public UnitLook? Look { get => look; init => look = value; }

    private UnitLook? look;

    /// <summary>
    /// A plane's ways to attack, by priority (AttackStrategiesDescriptorsSortedByPriority), such as
    /// "DogfightAttackStrategyDescriptor"; null for a unit with none.
    /// </summary>
    public IReadOnlyList<string>? AttackStrategies { get => attackStrategies; init => attackStrategies = value; }

    private IReadOnlyList<string>? attackStrategies;

    /// <summary>
    /// The same unit with the name and picture a mod gives it, where its own files cannot say them: a unit another mod
    /// that is on adds, whose name is in that mod's own texts and whose picture is the user's own file; this one stays
    /// as it is.
    /// </summary>
    /// <param name="shownName">Its name.</param>
    /// <param name="picture">Its picture's file; null to keep its own.</param>
    /// <summary>A copy of it with another look (the model it is shown with).</summary>
    public Unit WithLook(UnitLook? look)
    {
        var copy = (Unit)MemberwiseClone();
        copy.look = look;
        return copy;
    }

    public Unit WithNameAndPicture(string shownName, string? picture)
    {
        var copy = (Unit)MemberwiseClone();
        copy.name = shownName;
        if (picture is not null) copy.pictureSource = picture;
        return copy;
    }

    /// <summary>What of it the game's traits rest on; null for a unit of another game, or one not read from the game's files.</summary>
    public UnitBuild? Build { get => build; init => build = value; }

    private UnitBuild? build;

    /// <summary>The same unit with the parts its traits give it (<see cref="GameTraits.On"/>); this one stays as it is.</summary>
    internal Unit With(UnitParts parts)
    {
        var copy = (Unit)MemberwiseClone();
        (copy.build, copy.abilities, copy.tags, copy.carriesTags, copy.seatsTaken, copy.attackStrategies, copy.strength, copy.forwardDeploy) =
            (parts.Build, parts.Abilities, parts.Tags, parts.Carries, parts.SeatsTaken, parts.Ways, parts.Strength, parts.ForwardDeploy);
        // every transport of the game has one seat, and every unit that rides takes one
        copy.seats = parts.Carries is null ? null : seats ?? 1;
        if (parts.Build.Orders.Count > 0) copy.specialOrders = OnOrder.SpecialIn(parts.Build.Orders);
        return copy;
    }

    /// <summary>Its longest weapon range; null when it has no weapon with a range.</summary>
    public double? LongestRange => Weapons.Select(w => w.Range).Where(range => range > 0).DefaultIfEmpty().Max();
}

/// <summary>
/// How the game names a unit's 3D model, as its apparence module (VehicleApparenceModuleDescriptor,
/// InfantryApparenceModuleDescriptor and the like) gives it.
/// </summary>
/// <param name="Mesh">
/// Its model's descriptor in DepictionResources, such as "Modele_M1A1_Abrams_US"; null for infantry, whose soldiers'
/// models are listed in DepictionInfantry.ndf instead.
/// </param>
/// <param name="Mimetic">Its MimeticName, such as "M1A1_Abrams_US", or "squad_Airborne_Dragon_US" for infantry.</param>
/// <param name="Depiction">Its BlackHoleKey, the name its depiction is registered under; null when it has none.</param>
/// <param name="SteelDivisionDepiction">
/// Steel Division 2's: the depiction its TApparenceModelModuleDescriptor names (Depiction = ~/Gfx_Tiger_E), which
/// names its models, or a squad's (GfxWeaponModels = ~/Gfx_PzGrenadier_GR_Squad); null in WARNO, and when it names none.
/// </param>
/// <param name="Fortification">A Steel Division 2 defence's pattern of scenery (PatternName), such as "Defense_Bunker_AT_PaK_40"; null for other units.</param>
/// <param name="Bunker">The unit a Steel Division 2 defence puts down (BunkerDescriptor), which has its weapons; null when it has none.</param>
public sealed record UnitLook(string? Mesh, string? Mimetic, string? Depiction, string? SteelDivisionDepiction = null, string? Fortification = null, string? Bunker = null);

/// <summary>The units of one game or mod, with what was read from where.</summary>
/// <param name="Game">The game the units are from.</param>
/// <param name="Units">The units, in the order of UniteDescriptor.ndf, then BuildingDescriptors.ndf.</param>
/// <param name="FlagSources">Each nation's flag picture, by the nation's code.</param>
/// <param name="Problems">What could not be read, each with what went wrong.</param>
/// <param name="Divisions">Every division, in the order of Divisions.ndf, multiplayer or not.</param>
/// <param name="BattlegroupCards">
/// The descriptor of every battlegroup card in DeckPacks.ndf, so a mod adds only the cards the game does not have.
/// </param>
/// <param name="Loadouts">The units' loadouts by descriptor (WeaponDescriptor.ndf), turret by turret, for the weapons editor.</param>
/// <param name="WeaponPictures">Every weapon picture the game lists (WeaponTextures.ndf): its file, by texture name.</param>
/// <param name="Traits">The weapon traits the game describes, by token, with their names and pictures; empty for none.</param>
/// <param name="ArmorLevels">How many levels each armour family has, and each kind of weapon damage ("DamageFamily_ap"), from DamageResistance.ndf; empty when it was not found.</param>
public sealed record UnitCatalog(
    Game.GameTitle Game, IReadOnlyList<Unit> Units, IReadOnlyDictionary<string, string> FlagSources, IReadOnlyList<string> Problems,
    IReadOnlyList<Divisions.Division> Divisions, IReadOnlySet<string>? BattlegroupCards = null, IReadOnlyDictionary<string, int>? ArmorLevels = null,
    IReadOnlyList<Weapons.Weapon>? Weapons = null, IReadOnlyDictionary<string, Weapons.Loadout>? Loadouts = null,
    IReadOnlyDictionary<string, Weapons.WeaponTrait>? Traits = null, IReadOnlyDictionary<string, string>? WeaponPictures = null,
    IReadOnlyList<string>? TabOrder = null)
{
    /// <summary>How the game shows the weapons its squads and aircraft carry (WARNO's; null for another game, or when not read).</summary>
    public WeaponLooks? Looks { get; init; }

    /// <summary>How Steel Division 2 shows the weapons its vehicles and aircraft fire (null for another game, or when not read).</summary>
    public SteelDivisionLooks? SteelDivisionLooks { get; init; }

    /// <summary>The unit specialties the game describes (UnitSpecialties.ndf), in its order; empty for none (Steel Division 2).</summary>
    public IReadOnlyList<UnitSpecialty> Specialties { get; init; } = [];

    /// <summary>The game's abilities, by name without "Capacite_", for what its specialties do; empty for none (Steel Division 2).</summary>
    public IReadOnlyDictionary<string, GameAbilityParts> Abilities { get; init; } = new Dictionary<string, GameAbilityParts>();

    /// <summary>The files the Armory's rules are made with that the game does not have (<see cref="ArmoryFiles"/>), by name; WARNO's only.</summary>
    public IReadOnlyList<string> MissingFiles { get; init; } = [];
}

/// <summary>
/// The armour levels the game allows: an armour family's levels run from 1 to the number DamageResistance.ndf gives it
/// (ResistanceFamilyCounts). GenerateMod stops with "Index must be between 1 and 4 for this family" on any other.
/// Steel Division 2's armour plates run from 1 to its last ArmorDescriptor_Blindage_N; its other kinds of armour
/// (infantry, roofs, planes) have no levels at all.
/// </summary>
public static class ArmorLevels
{
    /// <summary>The lowest and highest level of an armour family; null when the family or its count is not known.</summary>
    public static (int Lowest, int Highest)? RangeOf(IReadOnlyDictionary<string, int>? levels, string? family)
    {
        if (levels is null || family is null || !levels.TryGetValue(family, out int count) || count < 1) return null;
        return (1, count);
    }

    /// <summary>
    /// Whether a family is known to have no levels to choose from: the game's levels are known, and this family is not
    /// among them, as Steel Division 2's ArmorDescriptor_Toit_Lourd is not.
    /// </summary>
    public static bool HasNone(IReadOnlyDictionary<string, int>? levels, string? family) =>
        levels is { Count: > 0 } && family is not null && !levels.ContainsKey(family);

    /// <summary>
    /// Whether a level is one the family allows; any level when its range is not known (a kind of weapon damage the
    /// game gives no count for is still offered). A unit's armour side also needs its family to have levels at all
    /// (<see cref="HasNone"/>).
    /// </summary>
    public static bool Allows(IReadOnlyDictionary<string, int>? levels, string? family, int level) =>
        RangeOf(levels, family) is not (int lowest, int highest) || (level >= lowest && level <= highest);
}
