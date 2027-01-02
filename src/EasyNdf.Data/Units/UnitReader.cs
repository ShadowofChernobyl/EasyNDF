using System.Text.RegularExpressions;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine.Ndf;
using static EasyNdf.Data.Units.NdfValues;

namespace EasyNdf.Data.Units;

/// <summary>
/// Reads a game's (or mod's) units from its GameData files: each unit from UniteDescriptor.ndf, its weapons from
/// WeaponDescriptor.ndf and the ammunition files, the multiplayer divisions it is in, and where its picture is. The two
/// games keep the same fields under different names and nestings; each field is looked for under both.
/// </summary>
public static class UnitReader
{
    private const string UnitPrefix = "Descriptor_Unit_";

    /// <summary>
    /// The start of the name of Steel Division 2's defences (barbed wire, bunkers, nests), which its divisions list as
    /// units: "Descriptor_Production_Bunker". They are in DefenseProductionsDescriptors.ndf.
    /// </summary>
    private const string DefencePrefix = "Descriptor_Production_";

    /// <summary>Whether a declaration's name is that of a unit or a defence the game's divisions can list.</summary>
    private static bool IsUnitName(string name) =>
        name.StartsWith(UnitPrefix, StringComparison.Ordinal) || name.StartsWith(DefencePrefix, StringComparison.Ordinal);

    /// <summary>
    /// The files units are read from, in order: UniteDescriptor.ndf, then BuildingDescriptors.ndf, where WARNO keeps
    /// the units that are buildings, such as each nation's FOB (in the Logistics category), then
    /// DefenseProductionsDescriptors.ndf, where Steel Division 2 keeps the defences its divisions list (in the Defense
    /// category). Only the first must exist.
    /// </summary>
    private static readonly (string File, bool MustExist)[] UnitFilesRead =
        [(UnitsFile, true), ("BuildingDescriptors.ndf", false), ("DefenseProductionsDescriptors.ndf", false)];

    /// <summary>
    /// The units file's name before WARNO v210942 (and in Steel Division 2), in Generated/Gameplay/Gfx; and its name
    /// from v210942 on, in Generated/Gameplay.
    /// </summary>
    public const string UnitsFile = "UniteDescriptor.ndf", TacticalUnitsFile = "TacticalUnits.ndf";

    /// <summary>Whether a file is the units file, under either name (<see cref="UnitsFile"/>, <see cref="TacticalUnitsFile"/>).</summary>
    public static bool IsUnitsFile(string? name) =>
        string.Equals(name, UnitsFile, StringComparison.OrdinalIgnoreCase) || string.Equals(name, TacticalUnitsFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether two file names are the same file for a rule: the same name in any capitals, or the units file under its
    /// two names, so rules made for UniteDescriptor.ndf run on WARNO v210942's TacticalUnits.ndf, and the other way round.
    /// </summary>
    public static bool SameFile(string? ruleFile, string? fileName) =>
        string.Equals(ruleFile, fileName, StringComparison.OrdinalIgnoreCase) || (IsUnitsFile(ruleFile) && IsUnitsFile(fileName));

    /// <summary>
    /// A set of file names that rules are for, given the units file's other name when it holds one (<see cref="SameFile"/>),
    /// so a file of either name is found in it.
    /// </summary>
    public static HashSet<string> WithUnitsFileUnderBothNames(HashSet<string> files)
    {
        if (files.Any(file => IsUnitsFile(file))) files.UnionWith([UnitsFile, TacticalUnitsFile]);
        return files;
    }

    /// <summary>
    /// Where a file of <see cref="UnitFilesRead"/> is, and its name: the units file is TacticalUnits.ndf in
    /// Generated/Gameplay where the files have it (WARNO v210942 on), else UniteDescriptor.ndf; the others are in
    /// Generated/Gameplay/Gfx. A mod made before v210942, with its own UniteDescriptor.ndf and no TacticalUnits.ndf of its
    /// own, keeps its units in UniteDescriptor.ndf whichever version the game is now.
    /// </summary>
    private static (string Path, string File) WhereIs(GameDataFiles files, string file)
    {
        const string tactical = "Generated/Gameplay/" + TacticalUnitsFile, older = "Generated/Gameplay/Gfx/" + UnitsFile;
        if (file != UnitsFile) return ("Generated/Gameplay/Gfx/" + file, file);
        bool olderMod = files.HasOwn(older) && !files.HasOwn(tactical);
        return !olderMod && files.Has(tactical) ? (tactical, TacticalUnitsFile) : (older, UnitsFile);
    }

    /// <summary>
    /// The names of the files whose values the units and divisions show (pictures and flags aside): an EasyNDF mod's
    /// rules on these change what the Armory shows. Kept up to date with the files <see cref="Read"/> and
    /// <see cref="DivisionReader"/> read.
    /// </summary>
    public static IReadOnlyList<string> FilesWithValues { get; } =
    [
        "UniteDescriptor.ndf", "TacticalUnits.ndf", "BuildingDescriptors.ndf", "DefenseProductionsDescriptors.ndf", "WeaponDescriptor.ndf", "Ammunition.ndf", "AmmunitionMissiles.ndf", "DeckSerializer.ndf",
        // where a guided missile's speed and acceleration are from WARNO v217301 on
        MissileSpeeds.File,
        "Divisions.ndf", "DivisionList.ndf", "DivisionRules.ndf", "DivisionCostMatrix.ndf", "Decks.ndf", "DeckPacks.ndf",
        // where the units' pictures and the divisions' emblems are: a mod's new units and divisions name their own
        "ButtonTexturesUnites.ndf", "DefenseTextures.ndf", "DivisionTextures.ndf",
        // where the weapons' pictures are: a mod's new weapon pictures are named there
        "WeaponTextures.ndf",
        // the unit specialties and their pictures: a mod's new specialties are named there
        UnitSpecialtyReader.File, UnitSpecialtyReader.TexturesFile,
        // the weapon traits and their icons, likewise: those another mod makes, and the open mod's whose rules were made editable
        WeaponTraitChangeRules.TraitsFile, WeaponTraitChangeRules.TexturesFile,
        // the squads' looks: the soldiers of a mod's new squad hold their weapons in the 3D viewer
        WeaponLooks.InfantryFile,
        // what the specialties' abilities do, when and to whom
        AbilityChangeRules.AbilitiesFile, AbilityChangeRules.EffectsFile, AbilityChangeRules.ConditionsFile,
        // the order of the Armory's tabs, as the game's armory screen lists them
        "UISpecificShowRoomArmoryComponent.ndf",
    ];

    /// <summary>The armory screen's file, which lists its tabs in order (FactoryDisplayOrder).</summary>
    private const string ArmoryScreenFile = "UserInterface/Use/ShowRoom/Views/UISpecificShowRoomArmoryComponent.ndf";

    /// <summary>
    /// The tabs in the order the armory screen lists them, without "Factory/" (WARNO) or "EDefaultFactories/" (Steel Division 2) and without the all-units tab; empty when
    /// the source has no such list (another game, or a file that cannot be read).
    /// </summary>
    public static IReadOnlyList<string> ReadTabOrder(GameDataFiles files)
    {
        string text = files.Read(ArmoryScreenFile) ?? "";
        Match list = Regex.Match(text, @"FactoryDisplayOrder\s*=\s*\[(?<tabs>[^\]]*)\]");
        if (!list.Success) return [];
        string tabs = Regex.Replace(list.Groups["tabs"].Value, @"//[^
]*|/\*.*?\*/", "", RegexOptions.Singleline);
        return [.. Regex.Matches(tabs, @"(?:EDefaultFactories|Factory)/(\w+)").Select(tab => tab.Groups[1].Value).Where(tab => tab != "UniversalFactory").Distinct()];
    }

    /// <summary>Reads every unit. What cannot be read is listed in the catalogue's problems; the rest is still read.</summary>
    /// <param name="files">The game's files.</param>
    /// <param name="game">The game they are of.</param>
    /// <param name="texts">The game's texts.</param>
    /// <param name="knownFlags">
    /// The nations' flags when they were read before, for a source read again: no rule changes them, and finding them
    /// means reading every file of the interface.
    /// </param>
    public static UnitCatalog Read(GameDataFiles files, GameTitle game, GameTexts texts, IReadOnlyDictionary<string, string>? knownFlags = null)
    {
        var problems = new List<string>();
        DivisionReader.RulesRead divisionRules = DivisionReader.StartRules(files);
        Dictionary<string, Loadout> loadouts = [];
        Dictionary<string, ObjectValue> firstMounts = new(StringComparer.Ordinal);
        Dictionary<string, string> weaponPictures = ReadWeaponPictures(files);
        Dictionary<string, List<(string Ammunition, int Count)>> weaponSets = ReadWeaponSets(files, problems, loadouts, firstMounts, weaponPictures);
        Scales scales = ReadScales(files);
        Dictionary<string, Weapon> ammunition = ReadAmmunition(files, problems, weaponPictures, scales, firstMounts);
        var battlegroupCards = new HashSet<string>(StringComparer.Ordinal);
        List<Division> allDivisions = DivisionReader.Read(files, texts, problems, battlegroupCards, divisionRules);
        Dictionary<string, List<string>> divisions = DivisionsOfEachUnit(allDivisions);
        Dictionary<string, string> pictures = ReadPictureSources(files);
        IReadOnlyDictionary<string, string> flags = knownFlags ?? ReadFlagSources(files);
        Dictionary<string, int> deckNumbers = ReadDeckNumbers(files);
        Dictionary<string, int> armorLevels = ReadArmorLevels(files);
        Dictionary<string, IReadOnlyList<string>> orders = game == GameTitle.Warno ? OnOrder.ReadOrders(files.Read("Generated/Gameplay/Gfx/OrderAvailability_Tactic.ndf") ?? "") : [];
        GameTraits? traits = game == GameTitle.Warno ? new GameTraits() : null;

        var units = new List<Unit>();
        // each unit's weapon set, for a Steel Division 2 defence's bunker (the units file is read first)
        var unitWeaponSets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string fileRead, bool mustExist) in UnitFilesRead)
        {
            (string path, string file) = WhereIs(files, fileRead);
            foreach (Declaration declaration in Declarations(files, path, IsUnitName, problems, mustExist))
            {
                if (declaration.Value is not ObjectValue unit) continue;
                Unit read = ReadUnit(declaration.Name, file, unit, texts, weaponSets, ammunition, divisions, pictures, deckNumbers, scales, unitWeaponSets, orders, traits);
                units.Add(read);
                if (read.WeaponSet is string set) unitWeaponSets[read.Descriptor] = set;
            }
        }
        traits?.Learn(units);
        return new UnitCatalog(game, units, flags, problems, allDivisions, battlegroupCards, armorLevels, Weapon.WithUsersAmong(ammunition.Values, units), loadouts,
            WeaponTraitReader.Read(files, texts), weaponPictures, ReadTabOrder(files))
        {
            Specialties = UnitSpecialtyReader.Read(files, texts),
            Abilities = game == GameTitle.Warno ? GameAbilities.Read(files) : [],
            MissingFiles = game == GameTitle.Warno ? ArmoryFiles.MissingFrom(files) : [],
        };
    }

    /// <summary>
    /// Some units as the files have them, without reading the rest: the weapons they carry are those of their loadouts in units
    /// read whole, and their divisions, pictures and deck numbers are left out.
    /// </summary>
    /// <param name="names">The units, by descriptor.</param>
    /// <param name="whole">The units read whole, from these files or later ones.</param>
    internal static List<Unit> ReadSome(GameDataFiles files, GameTitle game, GameTexts texts, IReadOnlySet<string> names, UnitCatalog whole)
    {
        var some = new List<Unit>();
        Scales scales = ReadScales(files);
        Dictionary<string, IReadOnlyList<string>> orders = game == GameTitle.Warno ? OnOrder.ReadOrders(files.Read("Generated/Gameplay/Gfx/OrderAvailability_Tactic.ndf") ?? "") : [];
        GameTraits? traits = whole.Units.Select(unit => unit.Build?.Traits).FirstOrDefault(known => known is not null);
        var weapons = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in whole.Weapons ?? []) weapons.TryAdd(weapon.Descriptor, weapon);
        foreach ((string fileRead, _) in UnitFilesRead)
        {
            (string path, string file) = WhereIs(files, fileRead);
            foreach (Declaration declaration in Declarations(files, path, names.Contains, [], mustExist: false))
            {
                if (declaration.Value is not ObjectValue unit) continue;
                Unit read = ReadUnit(declaration.Name, file, unit, texts, [], [], [], [], [], scales, new Dictionary<string, string>(), orders, traits);
                some.Add(read.WeaponSet is string set && whole.Loadouts?.GetValueOrDefault(set) is Loadout loadout ? read.WithLoadout(set, LoadoutRules.WeaponsOf(loadout, weapons)) : read);
            }
        }
        return some;
    }

    // ---- one unit ----

    private static Unit ReadUnit(
        string descriptor, string file, ObjectValue unit, GameTexts texts,
        Dictionary<string, List<(string Ammunition, int Count)>> weaponSets, Dictionary<string, Weapon> ammunition,
        Dictionary<string, List<string>> divisions, Dictionary<string, string> pictures, Dictionary<string, int> deckNumbers, Scales scales,
        IReadOnlyDictionary<string, string> unitWeaponSets, IReadOnlyDictionary<string, IReadOnlyList<string>> orders, GameTraits? traits)
    {
        // what transports go by: the unit's tags; as a transport, the tags it carries and its seats; the seats it takes in one
        var fields = new UnitFields(unit);
        ObjectValue? tags = fields.ModuleOf("TTagsModuleDescriptor");
        // a plane (TAirplaneModuleDescriptor; helicopters have none) spots from the air: its optics are LowAltitude's
        NdfValue? optics = fields.Find("OpticalStrengths");
        bool opticsInFlight = fields.ModuleOf("TAirplaneModuleDescriptor") is not null && NumberFor(optics, "LowAltitude") is not null;
        ObjectValue? transporter = fields.ModuleOf("TTransporterModuleDescriptor");
        ObjectValue? transportable = fields.ModuleOf("TTransportableModuleDescriptor");
        // a Steel Division 2 defence has its name token and picture in its TDefenseUIModuleDescriptor (Name, Vignette)
        ObjectValue? defenceInterface = fields.ModuleOf("TDefenseUIModuleDescriptor");
        string nation = Text(fields.Find("MotherCountry")) ?? "";
        string? weaponSet = FirstReference(unit, "WeaponDescriptor_");
        // a Steel Division 2 defence has no weapons of its own: its bunker unit (TBunkerModuleDescriptor's
        // BunkerDescriptor, in BunkerDescriptors.ndf, which is not read) carries them, in the weapon set named after it
        // (all 72 of the game's: Descriptor_Unit_Bunker_X has WeaponDescriptor_Bunker_X). Shown with the defence,
        // which keeps no weapon set: they are the bunker's to change
        string? bunkerSet = weaponSet is null && fields.ModuleOf("TBunkerModuleDescriptor") is ObjectValue bunkerModule && FirstReference(bunkerModule, "Descriptor_Unit_") is string bunker
            ? unitWeaponSets.GetValueOrDefault(bunker) ?? "WeaponDescriptor_" + bunker["Descriptor_Unit_".Length..] : null;
        string? pictureKey = Text(fields.Find("ButtonTexture")) ?? (defenceInterface is null ? null : Text(Own(defenceInterface, "Vignette")));
        string? nameToken = Text(fields.Find("NameToken")) ?? (defenceInterface is null ? null : Text(Own(defenceInterface, "Name")));
        string? orderList = orders.Count > 0 && fields.Find("ValidOrders") is ScalarValue { Kind: ScalarKind.Reference } list ? LastPart(list.Text) : null;
        Speeds speed = SpeedOf(fields, scales);
        (double? vision, double? metresScale) = VisionOf(fields, scales);
        return new Unit
        {
            Descriptor = descriptor,
            File = file,
            Name = texts.Get(nameToken) ?? NameFromDescriptor(descriptor, nation),
            // WARNO: Coalition = TWargameCoalition/NATO; Steel Division 2: Nationalite = ENationalite/Allied
            Side = Text(fields.Find("Coalition")) ?? Text(fields.Find("Nationalite")) ?? "",
            Nation = nation,
            Factory = Text(fields.Find("FactoryType")) ?? Text(fields.Find("Factory")) ?? "",
            Role = Text(fields.Find("UnitRole")) ?? Text(fields.Find("TypeSpecificToken")) ?? "",
            RoleName = texts.Get(Text(fields.Find("TypeSpecificToken"))),
            StrategicType = Text(fields.Find("TypeStrategicCount")) ?? "",
            // Steel Division 2's planes are told by their tag
            Flies = Text(fields.Find("PathfindType"))?.EndsWith("Flying", StringComparison.Ordinal) == true || (tags is not null && ItemsOf(Own(tags, "TagSet")).Any(tag => Text(tag) == "Avion")),
            Cost = CommandPoints(fields),
            UpgradesFrom = Text(fields.Find("UpgradeFromUnit")),
            Strength = Number(fields.Find("MaxPhysicalDamages")) ?? Number(fields.Find("MaxDamages")),
            Soldiers = Number(fields.Find("SoldierCount")) is double soldiers ? (int)soldiers : null,
            Armor = ArmorOf(fields),
            ArmorFamilies = ArmorFamiliesOf(fields),
            Speed = speed.Shown,
            SpeedScale = speed.Scale,
            SpeedIsInFlight = speed.IsInFlight,
            RoadSpeed = Number(fields.Find("DisplayRoadSpeedInKmph")) ?? Number(fields.Find("RealRoadSpeed")),
            RoadFactor = Number(fields.Find("SpeedBonusFactorOnRoad")) ?? 1 + Number(fields.Find("SpeedBonusOnRoad")),
            AccelerationGru = Number(fields.Find("MaxAccelerationGRU")),
            DecelerationGru = Number(fields.Find("MaxDecelerationGRU")),
            Optics = opticsInFlight ? NumberFor(optics, "LowAltitude") : NumberFor(optics, "Standard") ?? Number(fields.Find("OpticalStrength")),
            OpticsInFlight = opticsInFlight,
            Vision = vision,
            MetresScale = metresScale,
            Stealth = Number(fields.Find("UnitConcealmentBonus")),
            Fuel = Number(fields.Find("FuelCapacity")),
            Autonomy = Number(fields.Find("FuelMoveDuration")),
            Supply = Number(fields.Find("SupplyCapacity")),
            ForwardDeploy = Number(fields.Find("DeploymentShiftGRU")),
            Ecm = Number(fields.Find("HitRollECM")),
            Specialties = ItemsOf(fields.Find("SpecialtiesList")).Select(Text).OfType<string>().Where(s => s != "").ToList(),
            Abilities = fields.Find("DefaultSkillList") is NdfValue skills
                ? [.. ItemsOf(skills).OfType<ScalarValue>().Where(item => item.Kind == ScalarKind.Reference).Select(item => LastPart(item.Text)).OfType<string>()
                    .Select(name => name.StartsWith(SpecialtyAbilities.Prefix, StringComparison.Ordinal) ? name[SpecialtyAbilities.Prefix.Length..] : name)]
                : null,
            OrderList = orderList,
            SpecialOrders = orderList is not null && orders.TryGetValue(orderList, out IReadOnlyList<string>? taken) ? OnOrder.SpecialIn(taken) : default,
            WeaponSet = weaponSet,
            Weapons = (weaponSet ?? bunkerSet) is string carried && weaponSets.TryGetValue(carried, out var mounts)
                ? mounts.Select(mount => WeaponOf(mount.Ammunition, mount.Count, ammunition)).ToList()
                : [],
            Divisions = divisions.TryGetValue(descriptor, out List<string>? inDivisions) ? inDivisions : [],
            PictureSource = pictureKey is not null && pictures.TryGetValue(pictureKey, out string? source) ? source : null,
            Tags = tags is null ? [] : TextsOf(Own(tags, "TagSet")),
            CarriesTags = transporter is null ? null : TextsOf(Own(transporter, "TransportableTagSet")),
            Seats = transporter is null ? null : Number(Own(transporter, "NbSeatsAvailable")),
            // a unit that can ride in a transport takes one seat when the game does not say
            SeatsTaken = transportable is null ? null : Number(Own(transportable, "NbSeatsOccupied")) ?? 1,
            HasDeckNumber = deckNumbers.ContainsKey(descriptor),
            DeckNumber = deckNumbers.TryGetValue(descriptor, out int number) ? number : null,
            Look = LookOf(unit, fields),
            // a way written as an object (TRotateAroundAttackStrategyDescriptor ( ... )) by its type
            AttackStrategies = fields.Find("AttackStrategiesDescriptorsSortedByPriority") is ListValue strategies
                ? [.. ItemsOf(strategies).Select(way => way is ObjectValue written ? written.TypeName : Text(way)).OfType<string>()] : null,
            Build = traits is null ? null : BuildOf(fields, traits, orderList is null ? null : orders.GetValueOrDefault(orderList)),
        };
    }

    /// <summary>What of a WARNO unit the game's traits rest on (<see cref="GameTraits"/>).</summary>
    private static UnitBuild BuildOf(UnitFields fields, GameTraits traits, IReadOnlyList<string>? orders)
    {
        string? Named(string field) => fields.Find(field) is ScalarValue value ? value.Text.Trim('\'', '"') : null;
        string? paths = Named("PathfindType");
        UnitSort sort = fields.ModuleOf("TInfantrySquadModuleDescriptor") is not null ? UnitSort.Squad
            : fields.ModuleOf("TAirplaneModuleDescriptor") is not null ? UnitSort.Plane
            : fields.ModuleOf("THelicopterMovementModuleDescriptor") is not null ? UnitSort.Helicopter
            : fields.ModuleOf("TLandMovementModuleDescriptor") is null ? UnitSort.Other
            : paths?.EndsWith("/Infantry", StringComparison.Ordinal) == true ? UnitSort.Gun : UnitSort.Vehicle;
        Dictionary<string, string>? modules = null;
        foreach (string type in GameTraits.ModulesKept)
            if (fields.ModuleOf(type) is ObjectValue module) (modules ??= new(StringComparer.Ordinal))[type] = traits.Shared(GameTraits.TextOf(module));
        var build = new UnitBuild(sort, traits)
        {
            Levels = Named("ExperienceLevelsPackDescriptor"), Terrain = Named("TerrainSpeedFactors"), Paths = paths, InfoPanel = Named("InfoPanelConfigurationToken"),
            ReactiveArmor = string.Equals(Named("ExplosiveReactiveArmor"), "true", StringComparison.OrdinalIgnoreCase), Orders = orders ?? [],
            SeesRadars = NumberFor(fields.Find("OpticalStrengths"), "AntiRadar"),
        };
        return modules is null ? build : build with { Modules = modules };
    }

    /// <summary>How the unit names its 3D model (see <see cref="UnitLook"/>); null when it names none.</summary>
    private static UnitLook? LookOf(ObjectValue unit, UnitFields fields)
    {
        // the apparence's ReferenceMesh, whatever a mod names it; else the first Modele_ the unit names
        string? mesh = fields.Find("ReferenceMesh") is ScalarValue { Kind: ScalarKind.Reference } reference ? LastPart(reference.Text) : FirstReference(unit, "Modele_");
        string? mimetic = Text(fields.Find("MimeticName"));
        string? depiction = Text(fields.Find("BlackHoleKey"));
        // Steel Division 2's apparence names its depiction (~/Gfx_...), which names the models
        // and its squads name their soldiers' (GfxWeaponModels = ~/Gfx_..._Squad)
        string? gfx = DepictionOf("Depiction") ?? DepictionOf("GfxWeaponModels");
        string? DepictionOf(string field) => fields.Find(field) is ScalarValue { Kind: ScalarKind.Reference } named && LastPart(named.Text) is string last
            && last.StartsWith("Gfx_", StringComparison.Ordinal) ? last : null;
        // a defence is a pattern of scenery, with its weapons in the unit it puts down
        string? pattern = fields.ModuleOf("TDefenseModuleDescriptor") is ObjectValue defence && Text(Own(defence, "PatternName")) is { Length: > 0 } named ? named : null;
        string? bunker = fields.Find("BunkerDescriptor") is ScalarValue { Kind: ScalarKind.Reference } put ? LastPart(put.Text) : null;
        return mesh is null && mimetic is null && depiction is null && gfx is null && pattern is null ? null : new UnitLook(mesh, mimetic, depiction, gfx, pattern, bunker);
    }

    /// <summary>
    /// A unit's fields by name and its modules by type, found in one pass over the unit: each name's first property
    /// and each type's first object, in the order <see cref="NdfValues.Find"/> and <see cref="NdfValues.AllObjects"/>
    /// look through a unit, so each field is the one they would find. A unit is asked for some forty fields, many of
    /// which it does not have, and looking through the whole unit again for each took a quarter of reading the units.
    /// </summary>
    private sealed class UnitFields
    {
        private readonly Dictionary<string, NdfValue> firstByName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ObjectValue> firstByType = new(StringComparer.Ordinal);

        public UnitFields(ObjectValue unit)
        {
            foreach (ObjectValue each in AllObjects(unit))
            {
                firstByType.TryAdd(each.TypeName, each);
                foreach (Property property in each.Properties) firstByName.TryAdd(property.Name, property.Value);
            }
        }

        /// <summary>The first property of this name anywhere in the unit (<see cref="NdfValues.Find"/>); null when it has none.</summary>
        public NdfValue? Find(string name) => firstByName.GetValueOrDefault(name);

        /// <summary>The unit's module of a type, such as TTagsModuleDescriptor; null when it has none.</summary>
        public ObjectValue? ModuleOf(string type) => firstByType.GetValueOrDefault(type);
    }

    /// <summary>The texts of a list, such as a TagSet's.</summary>
    private static List<string> TextsOf(NdfValue? list) => [.. ItemsOf(list).Select(Text).OfType<string>()];

    /// <summary>
    /// The units' deck-code numbers: each ($/GFX/Unit/Descriptor_Unit_X, 123) of DeckSerializer.ndf. The file
    /// has no declaration name ("unnamed TDeckSerializerEntries"), so its lines are looked through rather than parsed.
    /// The divisions' numbers in the same file are named Descriptor_Deck_..., so they are not taken.
    /// </summary>
    private static Dictionary<string, int> ReadDeckNumbers(GameDataFiles files)
    {
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        using TextReader? reader = files.Open("Generated/Gameplay/Decks/DeckSerializer.ndf");
        if (reader is null) return numbers;
        while (reader.ReadLine() is string line)
            if (DeckNumberLine.Match(line) is { Success: true } match && int.TryParse(match.Groups[2].Value, out int number))
                numbers.TryAdd(match.Groups[1].Value, number);
        return numbers;
    }

    /// <summary>
    /// The descriptors of the units in a game's (or mod's) files, found from their declaration lines alone
    /// ("export Descriptor_Unit_X is TEntityDescriptor"), without reading the units: quick, for telling vanilla units
    /// from a mod's.
    /// </summary>
    public static HashSet<string> UnitDescriptorsIn(GameDataFiles files)
    {
        var descriptors = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string file, _) in UnitFilesRead)
        {
            using TextReader? reader = files.Open(WhereIs(files, file).Path);
            if (reader is null) continue;
            while (reader.ReadLine() is string line)
                if (UnitDeclarationLine.Match(line) is { Success: true } match) descriptors.Add(match.Groups[1].Value);
        }
        return descriptors;
    }

    /// <summary>
    /// The descriptors of every weapon in the files (their ammunition in Ammunition.ndf and AmmunitionMissiles.ndf),
    /// found from their declaration lines alone: quick, for telling the game's own weapons from a mod's.
    /// </summary>
    public static HashSet<string> AmmunitionDescriptorsIn(GameDataFiles files)
    {
        var descriptors = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in new[] { "Ammunition.ndf", "AmmunitionMissiles.ndf" })
        {
            using TextReader? reader = files.Open("Generated/Gameplay/Gfx/" + file);
            if (reader is null) continue;
            while (reader.ReadLine() is string line)
                if (AmmunitionDeclarationLine.Match(line) is { Success: true } match) descriptors.Add(match.Groups[1].Value);
        }
        return descriptors;
    }

    // "export Ammo_Canon_AP_120mm is TAmmunitionDescriptor", at the start of a line
    private static readonly Regex AmmunitionDeclarationLine = new(@"^(?:export[ 	]+|private[ 	]+|public[ 	]+)?(Ammo_[A-Za-z0-9_]+)[ 	]+is[ 	]", RegexOptions.Compiled);

    // "export Descriptor_Unit_M1A1_Abrams_US is TEntityDescriptor", at the start of a line
    private static readonly Regex UnitDeclarationLine = new(@"^(?:export[ 	]+|private[ 	]+|public[ 	]+)?(Descriptor_(?:Unit|Production)_[A-Za-z0-9_]+)[ 	]+is[ 	]", RegexOptions.Compiled);

    // "($/GFX/Unit/Descriptor_Unit_M1A1_Abrams_US, 123)", or with "~/" in front, as Steel Division 2 writes it; its
    // defences are "(Descriptor_Production_Bunker, 1366)"
    private static readonly Regex DeckNumberLine = new(@"\([ 	]*[$~/A-Za-z]*?(Descriptor_(?:Unit|Production)_[A-Za-z0-9_]+)[ 	]*,[ 	]*([0-9]+)[ 	]*\)", RegexOptions.Compiled);

    /// <summary>
    /// A name for a unit the game has no name for: its descriptor without "Descriptor_Unit_" (a defence's without
    /// "Descriptor_Production_") and its nation, with spaces: "Descriptor_Unit_M1A1_Abrams_US" is "M1A1 Abrams".
    /// </summary>
    public static string NameFromDescriptor(string descriptor, string nation)
    {
        string name = descriptor;
        if (descriptor.StartsWith(UnitPrefix, StringComparison.Ordinal)) name = descriptor[UnitPrefix.Length..];
        else if (descriptor.StartsWith(DefencePrefix, StringComparison.Ordinal)) name = descriptor[DefencePrefix.Length..];
        if (nation != "" && name.EndsWith("_" + nation, StringComparison.Ordinal) && name.Length > nation.Length + 1)
            name = name[..^(nation.Length + 1)];
        return name.Replace('_', ' ');
    }

    /// <summary>The cost: the command points in ProductionRessourcesNeeded.</summary>
    private static double? CommandPoints(UnitFields unit)
    {
        foreach (var (key, value) in PairsOf(unit.Find("ProductionRessourcesNeeded")))
            if (Text(key) == "Resource_CommandPoints") return Number(value);
        return null;
    }

    // ---- Steel Division 2's units of speed and distance ----

    /// <summary>
    /// What turns Steel Division 2's numbers into those the game shows. Its files write distances as ((N) * Metre),
    /// N being <see cref="MetresScale"/> times the metres shown; and speeds as ((N) * Metre) too, N being a "fake
    /// factor" times the km/h shown, the factor set by the unit's kind (SpeedFakefactorType). Each is missing where
    /// the game's files do not give it (WARNO has neither).
    /// </summary>
    /// <param name="MetresScale">The files' distance units in one metre shown: 1 / MultiplicateurMetreRTSVersDistanceFeedbackTactique.</param>
    /// <param name="SpeedFactors">The fake factor of each kind of unit, by its name ("Vehicle", "Infantry", "Air").</param>
    private sealed record Scales(double? MetresScale, IReadOnlyDictionary<string, double> SpeedFactors)
    {
        /// <summary>A distance of the files in metres as the game shows them; the files' number when the scale is not known.</summary>
        public double? InMetres(double? distance) => distance is double number && MetresScale is double scale ? number / scale : distance;
    }

    /// <summary>
    /// Steel Division 2's scales, from its constants: GDConstantes.ndf's
    /// "MultiplicateurMetreRTSVersDistanceFeedbackTactique = 1.0 div 5.0", and UnitDescriptorResource.ndf's
    /// "SpeedFakeFactorVehicle = 2.0" and the like, whose comment gives the game's formula (the speed's number,
    /// divided by the factor, "and we say it is km/h"). None for a game without these files.
    /// </summary>
    private static Scales ReadScales(GameDataFiles files)
    {
        double? metresScale = null;
        Match multiplier = MetresMultiplier.Match(files.Read("Gameplay/Constantes/GDConstantes.ndf") ?? "");
        if (multiplier.Success && ParsedNumber(multiplier.Groups[1].Value) is double top && top > 0)
        {
            double bottom = multiplier.Groups[2].Success ? ParsedNumber(multiplier.Groups[2].Value) ?? 0 : 1;
            if (bottom > 0) metresScale = bottom / top;
        }
        var factors = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match factor in SpeedFakeFactor.Matches(files.Read("Gameplay/Gfx/UnitDescriptorResource.ndf") ?? ""))
            if (ParsedNumber(factor.Groups[2].Value) is double value && value > 0) factors.TryAdd(factor.Groups[1].Value, value);
        return new Scales(metresScale, factors);
    }

    // "MultiplicateurMetreRTSVersDistanceFeedbackTactique = 1.0 div 5.0", or a plain number
    private static readonly Regex MetresMultiplier = new(@"MultiplicateurMetreRTSVersDistanceFeedbackTactique[ \t]*=[ \t]*([0-9.]+)(?:[ \t]*div[ \t]*([0-9.]+))?", RegexOptions.Compiled);

    // "SpeedFakeFactorVehicle  = 2.0"
    private static readonly Regex SpeedFakeFactor = new(@"\bSpeedFakeFactor([A-Za-z]+)[ \t]*=[ \t]*([0-9.]+)", RegexOptions.Compiled);

    /// <summary>A number as the files write it ("2.0", "5."); null when it is not one.</summary>
    private static double? ParsedNumber(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number) ? number : null;

    /// <summary>A unit's speed as shown, the scale it was turned by (null when not known), and whether it is a plane's in flight.</summary>
    private sealed record Speeds(double? Shown, double? Scale, bool IsInFlight);

    /// <summary>
    /// A unit's speed: WARNO's MaxSpeedInKmph as it is, for a plane its SpeedInKmph, which it flies at and its card in the
    /// game shows (its MaxSpeedInKmph, the same number in the game's files, does neither); Steel Division 2's Maxspeed (a
    /// land unit) or its TAirplaneMovementModuleDescriptor's Speed (a plane), divided by its kind's fake factor
    /// (SpeedFakefactorType, Vehicle or Infantry; a plane's is Air), as the game shows it. When the factor is not known,
    /// the files' number, with no scale.
    /// </summary>
    private static Speeds SpeedOf(UnitFields unit, Scales scales)
    {
        NdfValue? inFlight = unit.Find("SpeedInKmph");
        if ((Number(inFlight) ?? Number(unit.Find("MaxSpeedInKmph"))) is double kilometresPerHour) return new Speeds(kilometresPerHour, 1, inFlight is not null);
        double? landSpeed = Number(unit.Find("Maxspeed"));
        ObjectValue? flight = landSpeed is null ? unit.ModuleOf("TAirplaneMovementModuleDescriptor") : null;
        double? speed = landSpeed ?? (flight is null ? null : Number(Own(flight, "Speed")));
        if (speed is null) return new Speeds(null, 1, false);
        string kind = flight is not null ? "Air" : Text(unit.Find("SpeedFakefactorType")) ?? "";
        double? factor = scales.SpeedFactors.TryGetValue(kind, out double found) ? found : null;
        return new Speeds(factor is double scale ? speed / scale : speed, factor, flight is not null);
    }

    /// <summary>
    /// How far a unit sees: WARNO's standard VisionRangesGRU as it is; Steel Division 2's PorteeVision, in metres
    /// as the game shows them, with the scale it was turned by (none when not known).
    /// </summary>
    private static (double? Vision, double? MetresScale) VisionOf(UnitFields unit, Scales scales)
    {
        if (NumberFor(unit.Find("VisionRangesGRU"), "Standard") is double gru) return (gru, null);
        double? vision = Number(unit.Find("PorteeVision"));
        return vision is null ? (null, null) : (scales.InMetres(vision), scales.MetresScale);
    }

    /// <summary>
    /// The armour on each side. WARNO writes ResistanceFront = TResistanceTypeRTTI(Family=... Index=18); Steel
    /// Division 2 writes ArmorDescriptorFront = ArmorDescriptor_Blindage_22, where the number is the level and a
    /// name without one (such as ArmorDescriptor_Toit_Lourd) is 0.
    /// </summary>
    private static UnitArmor ArmorOf(UnitFields unit)
    {
        int? Side(string side)
        {
            if (unit.Find("Resistance" + side) is ObjectValue resistance) return (int?)Number(Find(resistance, "Index"));
            if (Text(unit.Find("ArmorDescriptor" + side)) is string armor)
            {
                Match level = Regex.Match(armor, "_([0-9]+)\\z");
                return level.Success ? int.Parse(level.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            }
            return null;
        }
        return new UnitArmor(Side("Front"), Side("Sides"), Side("Rear"), Side("Top"));
    }

    /// <summary>
    /// The armour family of each side: WARNO's TResistanceTypeRTTI Family; for Steel Division 2, the kind of its
    /// ArmorDescriptor without the level: "Blindage" (armour plate) for ArmorDescriptor_Blindage_22, "Toit_Lourd" for
    /// ArmorDescriptor_Toit_Lourd. Only Blindage has levels (<see cref="ReadArmorLevels"/>).
    /// </summary>
    private static UnitArmorFamilies ArmorFamiliesOf(UnitFields unit)
    {
        string? Side(string side)
        {
            if (unit.Find("Resistance" + side) is ObjectValue resistance) return Text(Find(resistance, "Family"));
            if (Text(unit.Find("ArmorDescriptor" + side)) is not string armor || !armor.StartsWith(ArmorDescriptorPrefix, StringComparison.Ordinal)) return null;
            return ArmorLevelEnd.Replace(armor[ArmorDescriptorPrefix.Length..], "");
        }
        return new UnitArmorFamilies(Side("Front"), Side("Sides"), Side("Rear"), Side("Top"));
    }

    /// <summary>What Steel Division 2's armour descriptors' names start with: "ArmorDescriptor_Blindage_22".</summary>
    public const string ArmorDescriptorPrefix = "ArmorDescriptor_";

    /// <summary>Steel Division 2's armour family whose descriptors have levels: ArmorDescriptor_Blindage_1 to _60.</summary>
    public const string ArmorPlateFamily = "Blindage";

    // the level at the end of an armour descriptor's name: "_22" of "Blindage_22"
    private static readonly Regex ArmorLevelEnd = new("_[0-9]+\\z", RegexOptions.Compiled);

    /// <summary>
    /// How many levels each armour family has, and each kind of weapon damage: WARNO's DamageResistance.ndf's
    /// ResistanceFamilyCounts and DamageFamilyCounts, such as "(ResistanceFamily_helico, 3)" and "(DamageFamily_ap, 40)".
    /// Steel Division 2 has no such file: its armour plates' levels are the ArmorDescriptor_Blindage_N its
    /// ArmorDescriptor.ndf declares, 1 to the highest with none missing below it (60); its other armour kinds have none.
    /// </summary>
    private static Dictionary<string, int> ReadArmorLevels(GameDataFiles files)
    {
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        string text = files.Read("Generated/Gameplay/Gfx/DamageResistance.ndf") ?? "";
        foreach (Match count in ArmorLevelCount.Matches(text))
            if (int.TryParse(count.Groups[2].Value, out int number)) levels.TryAdd(count.Groups[1].Value, number);
        var plates = new HashSet<int>();
        foreach (Match plate in ArmorPlateDeclaration.Matches(files.Read("Generated/Gameplay/Gfx/ArmorDescriptor.ndf") ?? ""))
            if (int.TryParse(plate.Groups[1].Value, out int level)) plates.Add(level);
        int highest = 0;
        while (plates.Contains(highest + 1)) highest++;
        if (highest > 0) levels.TryAdd(ArmorPlateFamily, highest);
        // Steel Division 2's AP levels: the EArmeType/AP_N its weapon-against-armour table has, 1 to the highest with none missing
        var apLevels = new HashSet<int>();
        foreach (Match type in ApDamageType.Matches(files.Read("Generated/Gameplay/Gfx/ArmesArmures.ndf") ?? ""))
            if (int.TryParse(type.Groups[1].Value, out int level)) apLevels.Add(level);
        int highestAp = 0;
        while (apLevels.Contains(highestAp + 1)) highestAp++;
        if (highestAp > 0) levels.TryAdd("DamageFamily_" + SteelDivisionAmmunition.LevelledFamily, highestAp);
        return levels;
    }

    // "EArmeType/AP_26," as ArmesArmures.ndf's table names a kind of damage (AP_26_Missile is another kind)
    private static readonly Regex ApDamageType = new(@"EArmeType/AP_([0-9]+)[ \t]*,", RegexOptions.Compiled);

    // "export ArmorDescriptor_Blindage_22 is TArmorDescriptor", at the start of a line
    private static readonly Regex ArmorPlateDeclaration = new(@"(?m)^(?:export[ \t]+)?ArmorDescriptor_Blindage_([0-9]+)[ \t]+is[ \t]", RegexOptions.Compiled);

    // "(ResistanceFamily_helico, 3)", "(DamageFamily_ap, 40)"
    private static readonly Regex ArmorLevelCount = new(@"\([ 	]*((?:Resistance|Damage)Family_[A-Za-z0-9_]+)[ 	]*,[ 	]*([0-9]+)[ 	]*\)", RegexOptions.Compiled);

    /// <summary>The first reference inside a value whose last part starts with <paramref name="prefix"/>.</summary>
    private static string? FirstReference(NdfValue value, string prefix)
    {
        foreach (ObjectValue o in AllObjects(value))
            foreach (Property property in o.Properties)
                foreach (NdfValue candidate in ItemsOf(property.Value).Prepend(property.Value))
                    if (candidate is ScalarValue { Kind: ScalarKind.Reference } reference
                        && LastPart(reference.Text) is string name && name.StartsWith(prefix, StringComparison.Ordinal))
                        return name;
        return null;
    }

    // ---- weapons and ammunition ----

    /// <summary>
    /// Each weapon set in WeaponDescriptor.ndf: its weapons' ammunition, and how many of each. Each is also read as a
    /// loadout, turret by turret, into <paramref name="loadouts"/>, for the Armory's weapons editor. The first mounted
    /// weapon of each ammunition goes into <paramref name="firstMounts"/>: from WARNO v210942 on, a weapon's name,
    /// picture and traits are written there, not in its ammunition.
    /// </summary>
    private static Dictionary<string, List<(string Ammunition, int Count)>> ReadWeaponSets(
        GameDataFiles files, List<string> problems, Dictionary<string, Loadout> loadouts, Dictionary<string, ObjectValue> firstMounts,
        IReadOnlyDictionary<string, string> pictures)
    {
        var sets = new Dictionary<string, List<(string, int)>>(StringComparer.Ordinal);
        foreach (Declaration declaration in Declarations(files, "Generated/Gameplay/Gfx/WeaponDescriptor.ndf", name => name.StartsWith("WeaponDescriptor_", StringComparison.Ordinal), problems))
        {
            if (declaration.Value is ObjectValue manager && LoadoutOf(declaration.Name, manager, pictures) is Loadout loadout) loadouts[declaration.Name] = loadout;
            var mounts = new List<(string, int)>();
            // each mounted weapon (TMountedWeaponDescriptor) names its Ammunition, and how many (NbWeapons, 1 when not given)
            foreach (ObjectValue weapon in AllObjects(declaration.Value))
            {
                if (Own(weapon, "Ammunition") is not NdfValue ammunition || Text(ammunition) is not string name) continue;
                firstMounts.TryAdd(name, weapon);
                int count = (int)(Number(Own(weapon, "NbWeapons")) ?? 1);
                mounts.Add((name, Math.Max(1, count)));
            }
            sets[declaration.Name] = mounts;
        }
        return sets;
    }

    /// <summary>
    /// A weapon set as a loadout: its ammo boxes (Salves), and each turret of TurretDescriptorList with the weapons of its
    /// MountedWeaponDescriptorList. Null when it has a mounted weapon outside them, which the editor could not place.
    /// </summary>
    private static Loadout? LoadoutOf(string descriptor, ObjectValue manager, IReadOnlyDictionary<string, string> pictures)
    {
        var turrets = new List<LoadoutTurret>();
        IReadOnlyList<NdfValue> turretList = ItemsOf(Own(manager, "TurretDescriptorList"));
        for (int turretIndex = 0; turretIndex < turretList.Count; turretIndex++)
        {
            if (turretList[turretIndex] is not ObjectValue turret) return null;
            var mounts = new List<LoadoutMount>();
            IReadOnlyList<NdfValue> mountList = ItemsOf(Own(turret, "MountedWeaponDescriptorList"));
            for (int mountIndex = 0; mountIndex < mountList.Count; mountIndex++)
            {
                if (mountList[mountIndex] is not ObjectValue mount || Text(Own(mount, "Ammunition")) is not string ammunition) return null;
                // Steel Division 2 names the box SalvoStockIndex, and numbers its weapons by their effect tag only
                string effectTag = Text(Own(mount, "EffectTag")) ?? "";
                mounts.Add(new LoadoutMount(turretIndex, mountIndex, ammunition,
                    AmmoBox: (int)(Number(Own(mount, "AmmoBoxIndex") ?? Own(mount, "SalvoStockIndex")) ?? 0),
                    Count: Math.Max(1, (int)(Number(Own(mount, "NbWeapons")) ?? 1)),
                    EffectTag: effectTag,
                    WeaponNumber: Text(Own(mount, "HandheldEquipmentKey")) is string key ? WeaponNumberOf(key) : EffectTagNumberOf(effectTag))
                {
                    ShootNumber = ShootNumberOf(Own(mount, "WeaponShootDataPropertyName")),
                    // WARNO v210942 on: the picture is the mount's own, so two units firing one ammunition can show different weapons
                    PictureSource = Text(Own(mount, "InterfaceWeaponTexture")) is string texture ? pictures.GetValueOrDefault(texture) : null,
                    IsHidden = Own(mount, "HideInInterface") is ScalarValue { Text: "True" or "true" },
                });
            }
            turrets.Add(new LoadoutTurret(turretIndex, Text(Own(turret, "Tag")) ?? "", turret.TypeName ?? "", mounts)
            {
                Motion = MotionOf(turret),
                Bone = Number(Own(turret, "YulBoneOrdinal")) is double bone ? (int)bone : null,
                Master = Number(Own(turret, "MasterTurretYulBoneOrdinal")) is double master ? (int)master : null,
                TagText = Own(turret, "Tag") is ScalarValue tag ? tag.Text : null,
                HasTargetPosition = Own(turret, LoadoutRules.TargetPositionProperty) is not null,
            });
        }
        int mountsInTurrets = turrets.Sum(turret => turret.Mounts.Count);
        if (mountsInTurrets != AllObjects(manager).Count(each => Own(each, "Ammunition") is not null)) return null;
        List<int> boxes = [.. ItemsOf(Own(manager, "Salves")).Select(box => (int)(Number(box) ?? 0))];
        int? mainSalvos = Own(manager, "SalvoIsMainSalvo") is NdfValue main ? ItemsOf(main).Count : null;
        return new Loadout(descriptor, boxes, turrets, mainSalvos) { HasBombTrajectory = Own(manager, "BombTrajectoryConfig") is not null };
    }

    /// <summary>How far and how fast a turret turns, in radians, as its descriptor says; null when it says none of it.</summary>
    private static TurretMotion? MotionOf(ObjectValue turret)
    {
        double? turn = Number(Own(turret, "AngleRotationMax"));
        double? lowest = Number(Own(turret, "AngleRotationMinPitch"));
        double? highest = Number(Own(turret, "AngleRotationMaxPitch"));
        double? speed = Number(Own(turret, "VitesseRotation"));
        return turn is null && lowest is null && highest is null && speed is null ? null : new TurretMotion(turn, lowest, highest, speed, Number(Own(turret, "AngleRotationBase")))
        {
            BasePitch = Number(Own(turret, "AngleRotationBasePitch")),
        };
    }

    /// <summary>The N of a mount's WeaponShootDataPropertyName, "WeaponShootData_0_N" or a list of one; 0 when it is not one.</summary>
    private static int ShootNumberOf(NdfValue? names)
    {
        string? name = Text(names) ?? ItemsOf(names).Select(Text).FirstOrDefault(each => each is not null);
        Match number = name is null ? Match.Empty : Regex.Match(name, @"^WeaponShootData_\d+_(\d+)$");
        return number.Success && int.TryParse(number.Groups[1].Value, out int n) ? n : 0;
    }

    /// <summary>The N of Steel Division 2's "weapon_effet_tagN"; 0 when it is not one.</summary>
    private static int EffectTagNumberOf(string effectTag)
    {
        const string Prefix = "weapon_effet_tag";
        return effectTag.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(effectTag[Prefix.Length..], out int number) ? number : 0;
    }

    /// <summary>The N of "WeaponAlternative_N"; 0 when there is none.</summary>
    private static int WeaponNumberOf(string? key)
    {
        const string Prefix = "WeaponAlternative_";
        return key is not null && key.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(key[Prefix.Length..], out int number) ? number : 0;
    }

    /// <summary>
    /// Every ammunition, from Ammunition.ndf and (WARNO's missiles) AmmunitionMissiles.ndf, as the weapons the Weapons
    /// sub-tab shows, by descriptor, in the files' order. <paramref name="firstMounts"/> gives each one's first mounted
    /// weapon, where WARNO v210942 on writes its name, picture and traits.
    /// </summary>
    private static Dictionary<string, Weapon> ReadAmmunition(
        GameDataFiles files, List<string> problems, Dictionary<string, string> pictures, Scales scales, Dictionary<string, ObjectValue> firstMounts)
    {
        var all = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (string file in new[] { "Ammunition.ndf", "AmmunitionMissiles.ndf" })
        {
            foreach (Declaration declaration in Declarations(files, "Generated/Gameplay/Gfx/" + file, name => name.StartsWith("Ammo_", StringComparison.Ordinal), problems, mustExist: file == "Ammunition.ndf"))
                if (declaration.Value is ObjectValue ammunition)
                    all[declaration.Name] = WeaponOf(declaration.Name, ammunition, file, pictures, scales, firstMounts.GetValueOrDefault(declaration.Name));
        }
        // WARNO v217301 on: a guided missile's speed and acceleration are only in its missile; only those missiles are parsed
        HashSet<string> wanted = [.. all.Values.Where(MissileSpeeds.NeedsMissile).Select(weapon => MissileSpeeds.DescriptorOf(weapon.Missile!))];
        if (wanted.Count == 0) return all;
        var missiles = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (Declaration declaration in Declarations(files, "Generated/Gameplay/Gfx/" + MissileSpeeds.File, wanted.Contains, problems, mustExist: false))
            if (declaration.Value is ObjectValue missile) missiles[declaration.Name] = MissileSpeeds.Read(missile);
        foreach (string descriptor in all.Keys.ToList()) all[descriptor] = MissileSpeeds.WithMissileValues(all[descriptor], missiles);
        return all;
    }

    /// <summary>
    /// An ammunition as a weapon. WARNO's names first, then Steel Division 2's for the values it keeps under others
    /// (<see cref="SteelDivisionAmmunition"/>): its distances in metres as the game shows them, with the scale they were
    /// turned by; its aiming time, shots a salvo and time between salvos. Its picture, traits, name and text keys are
    /// the ammunition's, or (WARNO v210942 on, where the ammunition has none) those of <paramref name="mount"/>, the
    /// first mounted weapon that fires it.
    /// </summary>
    private static Weapon WeaponOf(string descriptor, ObjectValue ammunition, string file, Dictionary<string, string> pictures, Scales scales, ObjectValue? mount = null)
    {
        double? Metres(string property) => scales.InMetres(Number(Own(ammunition, property)));
        NdfValue? Shown(string property) => Own(ammunition, property) ?? (mount is null ? null : Own(mount, property));
        (string family, int level) = DamageOf(Own(ammunition, "Arme"));
        string name = Weapon.NameOf(descriptor);
        string? missile = Text(Own(ammunition, "MissileDescriptor"));
        NdfValue? hitChances = Find(ammunition, "BaseHitValueModifiers");
        string? texture = Text(Shown("InterfaceWeaponTexture"));
        WeaponKind kind = WeaponKinds.Of(name, family, file, missile);
        WeaponCategory category = WeaponCategories.Of(descriptor, kind);
        string? token = Text(Own(ammunition, "WeaponDescriptionToken"));
        WeaponClass? told = WeaponClasses.Told(token, Text(Own(ammunition, "TypeArme")));
        WeaponClass? weaponClass = WeaponClasses.Of(descriptor, category, token, Text(Own(ammunition, "TypeArme")));
        // the game's own word for its kind (Steel Division 2's) sets its tab and sort, as WARNO's weapons of that kind have
        bool fromGame = told is not null && weaponClass == told;
        return new Weapon
        {
            Descriptor = descriptor,
            File = file,
            // WARNO v210942 on: its name, picture and traits are its mounted weapons', not its ammunition's
            ShownOnMount = mount is not null && Own(ammunition, "Name") is null && Own(mount, "Name") is not null,
            Name = name,
            Kind = fromGame ? WeaponClasses.SortOf(told!.Value, kind) : kind,
            Category = fromGame ? WeaponClasses.CategoryOf(told!.Value, token) : category,
            Class = weaponClass,
            ClassFromGame = fromGame,
            DamageFamily = family,
            DamageLevel = level,
            Damage = Number(Own(ammunition, "PhysicalDamages")),
            DamageRadius = Number(Own(ammunition, "RadiusSplashPhysicalDamagesGRU")) ?? Metres("RadiusSplashPhysicalDamages"),
            Suppression = Number(Own(ammunition, "SuppressDamages")),
            SuppressionRadius = Number(Own(ammunition, "RadiusSplashSuppressDamagesGRU")) ?? Metres("RadiusSplashSuppressDamages"),
            Range = Number(Own(ammunition, "MaximumRangeGRU")) ?? Metres("PorteeMaximale"),
            MinimumRange = Number(Own(ammunition, "MinimumRangeGRU")) ?? Metres("PorteeMinimale"),
            HelicopterRange = Number(Own(ammunition, "MaximumRangeHelicopterGRU")) ?? Metres("PorteeMaximaleHA"),
            PlaneRange = Number(Own(ammunition, "MaximumRangeAirplaneGRU")) ?? Metres("PorteeMaximaleTBA"),
            // a game whose ammunition gives its distances ((N) * Metre) shows them in metres
            MetresScale = Own(ammunition, "PorteeMaximale") is null ? null : scales.MetresScale,
            AccuracyStopped = hitChances is null ? null : NumberFor(hitChances, "Idling"),
            AccuracyMoving = hitChances is null ? null : NumberFor(hitChances, "Moving"),
            DispersionFar = Number(Own(ammunition, "DispersionAtMaxRangeGRU")) ?? Metres("DispersionAtMaxRange"),
            DispersionNear = Number(Own(ammunition, "DispersionAtMinRangeGRU")) ?? Metres("DispersionAtMinRange"),
            AimingTime = Number(Own(ammunition, "AimingTime")) ?? Number(Own(ammunition, "TempsDeVisee")),
            Reload = Number(Own(ammunition, "TimeBetweenTwoSalvos")) ?? Number(Own(ammunition, "TempsEntreDeuxSalves")),
            ShotsPerSalvo = Number(Own(ammunition, "ShotsCountPerSalvo")) ?? Number(Own(ammunition, "NbTirParSalves")),
            SupplyCost = Number(Own(ammunition, "SupplyCost")),
            Traits = [.. ItemsOf(Shown("TraitsToken")).Select(Text).OfType<string>()],
            PictureTexture = texture,
            PictureSource = texture is null ? null : pictures.GetValueOrDefault(texture),
            Missile = missile,
            MustDeploy = Text(Own(ammunition, "HasDeploymentTime")) == "True",
            FileValues = WeaponFileValues.Read(ammunition, scales.InMetres, mount),
            OnEveryMount = mount is null ? [] : [.. Weapon.EveryMountSays.Where(property => Own(mount, property) is ScalarValue).Select(property => (property, ((ScalarValue)Own(mount, property)!).Text))],
        };
    }

    /// <summary>
    /// The weapons' pictures, by texture name, from the game's list (WeaponTextures.ndf):
    /// "Texture_Interface_Weapon_M68_120 is TUIResourceTexture_Common ( FileName = "GameData:/.../M68_120.png" )".
    /// </summary>
    private static Dictionary<string, string> ReadWeaponPictures(GameDataFiles files)
    {
        string text = (files.Read("WeaponTextures.ndf") ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match texture in Regex.Matches(text, @"(?m)^(?:export |private |public )?(Texture_Interface_Weapon_[A-Za-z0-9_]+) is [A-Za-z0-9_]+\n\((.*?)\n\)", RegexOptions.Singleline))
        {
            Match file = Regex.Match(texture.Groups[2].Value, @"FileName\s*=\s*['""]([^'""]+)['""]");
            if (file.Success) sources[texture.Groups[1].Value] = GamePictures.Normalised(file.Groups[1].Value);
        }
        // the bank's entries that give their texture in place, not by a name above (as mods add them):
        // ("Texture_Interface_Weapon_X", MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = "GameData:/...png"))])
        foreach (Match entry in Regex.Matches(text, @"\(\s*[""'](Texture_Interface_Weapon_[A-Za-z0-9_]+)[""']\s*,\s*MAP\s*\[\s*\(\s*~/ComponentState/Normal\s*,\s*[A-Za-z0-9_]+\s*\(\s*FileName\s*=\s*[""']([^""']+)[""']"))
            sources.TryAdd(entry.Groups[1].Value, GamePictures.Normalised(entry.Groups[2].Value));
        return sources;
    }

    /// <summary>
    /// The damage family and level: WARNO's Arme = TDamageTypeRTTI(Family=DamageFamily_ap Index=32) is ("ap", 32);
    /// Steel Division 2's Arme = EArmeType/AP_14 is ("AP", 14), and EArmeType/Roquette is ("Roquette", 0).
    /// </summary>
    private static (string Family, int Level) DamageOf(NdfValue? arme)
    {
        if (arme is ObjectValue damage)
        {
            string family = Text(Find(damage, "Family")) ?? "";
            if (family.StartsWith("DamageFamily_", StringComparison.Ordinal)) family = family["DamageFamily_".Length..];
            return (family, (int)(Number(Find(damage, "Index")) ?? 0));
        }
        return Text(arme) is string written ? SteelDivisionAmmunition.DamageOf(written) : ("", 0);
    }

    /// <summary>
    /// One of a unit's weapons, with the numbers of its ammunition: its longest range of the ground's, helicopters' and
    /// planes'.
    /// </summary>
    private static UnitWeapon WeaponOf(string ammunition, int count, Dictionary<string, Weapon> all)
    {
        string name = Weapon.NameOf(ammunition);
        if (!all.TryGetValue(ammunition, out Weapon? weapon))
            return new UnitWeapon(name, count, "", 0, null, null, null, null, ammunition, null, null);
        return weapon.ForUnit(count);
    }

    // ---- divisions ----

    /// <summary>
    /// The multiplayer divisions each unit is in (by the unit's descriptor), by their names as the game shows them,
    /// sorted: the divisions tagged DEFAULT, and the units their rules list.
    /// </summary>
    public static Dictionary<string, List<string>> DivisionsOfEachUnit(IEnumerable<Division> divisions)
    {
        var unitsIn = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (Division division in divisions.Where(d => d.IsForMultiplayer))
            foreach (DivisionUnit unit in division.Units)
            {
                if (!unitsIn.TryGetValue(unit.Unit, out List<string>? list)) unitsIn[unit.Unit] = list = [];
                if (!list.Contains(division.Name)) list.Add(division.Name);
            }
        foreach (List<string> list in unitsIn.Values) list.Sort(StringComparer.CurrentCultureIgnoreCase);
        return unitsIn;
    }

    /// <summary>
    /// The multiplayer divisions each unit is offered in as a transport (by the unit's descriptor), with the units it
    /// carries there: a unit with no card of its own is still fielded with the units it carries.
    /// </summary>
    public static Dictionary<string, List<(string Division, List<string> Carries)>> TransportDivisionsOfEachUnit(IEnumerable<Division> divisions)
    {
        var transportIn = new Dictionary<string, List<(string Division, List<string> Carries)>>(StringComparer.Ordinal);
        foreach (Division division in divisions.Where(d => d.IsForMultiplayer))
            foreach (DivisionUnit unit in division.Units)
                foreach (string transport in unit.Transports)
                {
                    if (!transportIn.TryGetValue(transport, out List<(string Division, List<string> Carries)>? list)) transportIn[transport] = list = [];
                    int at = list.FindIndex(each => each.Division == division.Name);
                    if (at < 0) list.Add((division.Name, [unit.Unit]));
                    else if (!list[at].Carries.Contains(unit.Unit)) list[at].Carries.Add(unit.Unit);
                }
        foreach (List<(string Division, List<string> Carries)> list in transportIn.Values) list.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Division, b.Division));
        return transportIn;
    }

    /// <summary>A division's name when the game gives none: "Descriptor_Deck_Division_US_3rd_Arm_multi" is "US 3rd Arm".</summary>
    public static string DivisionNameFromDescriptor(string descriptor)
    {
        string name = descriptor.StartsWith("Descriptor_Deck_Division_", StringComparison.Ordinal) ? descriptor["Descriptor_Deck_Division_".Length..] : descriptor;
        if (name.EndsWith("_multi", StringComparison.Ordinal)) name = name[..^"_multi".Length];
        return name.Replace('_', ' ');
    }

    // ---- pictures and flags ----

    /// <summary>
    /// Each unit picture's path, by the key units give it (their ButtonTexture), from ButtonTexturesUnites.ndf, as a
    /// "GameData:/....png" path. WARNO writes ("Texture_Button_Unit_X", MAP [(~/ComponentState/Normal,
    /// TUIResourceTexture(FileName = "GameData:/....png"))]); Steel Division 2 writes
    /// export Texture_Button_Unit_X is ...( FileName = 'Assets\...\X.png' ). Its defences' pictures are in
    /// DefenseTextures.ndf, written as WARNO writes its units' but in single quotes:
    /// ('Texture_Defense_Bunker_vignette', MAP [(~/ComponentState/Normal, TUIResourceTexture_Common (FileName = '...'))]).
    /// </summary>
    private static Dictionary<string, string> ReadPictureSources(GameDataFiles files)
    {
        string text = ((files.Read("ButtonTexturesUnites.ndf") ?? "") + "\n" + (files.Read("DefenseTextures.ndf") ?? "")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match entry in Regex.Matches(text, @"\(\s*[""']([A-Za-z0-9_]+)[""']\s*,\s*MAP\s*\[\s*\(\s*~/ComponentState/Normal\s*,\s*[A-Za-z0-9_]+\s*\(\s*FileName\s*=\s*[""']([^""']+)[""']"))
            sources[entry.Groups[1].Value] = GamePictures.Normalised(entry.Groups[2].Value);
        foreach (Match texture in Regex.Matches(text, @"(?m)^(?:export |private |public )?(Texture_Button_Unit_[A-Za-z0-9_]+) is [A-Za-z0-9_]+\n\((.*?)\n\)", RegexOptions.Singleline))
        {
            Match file = Regex.Match(texture.Groups[2].Value, @"FileName\s*=\s*['""]([^'""]+)['""]");
            if (file.Success) sources[texture.Groups[1].Value] = GamePictures.Normalised(file.Groups[1].Value);
        }
        return sources;
    }

    /// <summary>
    /// Each nation's flag, by the nation's code as units use it ("US", "SOV", "CZ"): the "..._FLAG.png" pictures of the
    /// interface's Flags folder. A nation with no such flag (Poland in Steel Division 2) gets the first picture of its
    /// animated division flag instead.
    /// </summary>
    private static Dictionary<string, string> ReadFlagSources(GameDataFiles files)
    {
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var divisionFlags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // the files that list the interface's pictures: under UserInterface, or the UI's Resources/Textures
        bool IsTextureList(string path) =>
            path.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase)
            && (path.Contains("/UserInterface/", StringComparison.OrdinalIgnoreCase) || path.Contains("/UI/Resources/Textures/", StringComparison.OrdinalIgnoreCase));
        // a nation a mod adds names its flag's texture, whatever its picture is called: YSM's "TextureYSM_CountryFlag"
        // is y-country-flag.png, so the name alone missed it
        var textures = new Dictionary<string, string>(StringComparer.Ordinal);
        var countryTextures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in files.PathsWhere(IsTextureList))
        {
            string text = files.ReadPath(path) ?? "";
            foreach (Match flag in Regex.Matches(text, @"FileName\s*=\s*[""']([^""']*[\\/]Flags[\\/](?:Normal[\\/])?([A-Za-z]+)_FLAG\.png)[""']", RegexOptions.IgnoreCase))
                flags.TryAdd(flag.Groups[2].Value.ToUpperInvariant(), GamePictures.Normalised(flag.Groups[1].Value));
            foreach (Match flag in Regex.Matches(text, @"FileName\s*=\s*[""']([^""']*[\\/]Division[\\/]Flags[\\/]([A-Za-z]+)[\\/][A-Za-z]+_flag_00000\.png)[""']", RegexOptions.IgnoreCase))
                divisionFlags.TryAdd(flag.Groups[2].Value.ToUpperInvariant(), GamePictures.Normalised(flag.Groups[1].Value));
            if (text.Contains("TUISpecificCountryInfos", StringComparison.Ordinal))
                foreach (Match country in Regex.Matches(text, @"TUISpecificCountryInfos\s*\([^()]*\)"))
                {
                    Match texture = Regex.Match(country.Value, @"FlagTexture\s*=\s*[""']?(\w+)"), code = Regex.Match(country.Value, @"\bCountry\s*=\s*[""']?(\w+)");
                    if (texture.Success && code.Success) countryTextures[code.Groups[1].Value] = texture.Groups[1].Value;
                }
            if (text.Contains("TUIResourceTexture", StringComparison.Ordinal))
                foreach (Match texture in Regex.Matches(text, @"(\w+)\s+is\s+TUIResourceTexture\w*\s*\(\s*FileName\s*=\s*[""']([^""']+)[""']"))
                    textures[texture.Groups[1].Value] = texture.Groups[2].Value;
        }
        foreach (var (code, path) in divisionFlags) flags.TryAdd(code, path);
        foreach (var (code, texture) in countryTextures)
            if (textures.TryGetValue(texture, out string? file)) flags.TryAdd(code, GamePictures.Normalised(file));
        return flags;
    }

    // ---- reading files ----

    /// <summary>
    /// The declarations of a file whose names <paramref name="wanted"/> picks, each parsed on its own as the file is read
    /// line by line. Steel Division 2's UniteDescriptor.ndf is over 100 MB: read and parsed whole, it takes well over a
    /// gigabyte of memory; this way only a few are held at a time, and the ones not wanted are not parsed. Tuned for
    /// speed: those few are parsed side by side, and given in the file's order. Keep it that way when tidying.
    /// A declaration that is not valid NDF is noted in <paramref name="problems"/> and left out. Nothing, with a
    /// problem noted, when the file is missing and <paramref name="mustExist"/>.
    /// </summary>
    internal static IEnumerable<Declaration> Declarations(GameDataFiles files, string endOfPath, Func<string, bool> wanted, List<string> problems, bool mustExist = true) =>
        Declarations(() => files.Open(endOfPath), endOfPath, wanted, problems, mustExist);

    /// <summary>The same, of a file opened already; null for one that is missing.</summary>
    internal static IEnumerable<Declaration> Declarations(TextReader? opened, string endOfPath, Func<string, bool> wanted, List<string> problems, bool mustExist = true) =>
        Declarations(() => opened, endOfPath, wanted, problems, mustExist);

    private static IEnumerable<Declaration> Declarations(Func<TextReader?> open, string endOfPath, Func<string, bool> wanted, List<string> problems, bool mustExist)
    {
        using TextReader? reader = open();
        if (reader is null)
        {
            if (mustExist) problems.Add(Path.GetFileName(endOfPath) + ": not found");
            yield break;
        }
        var few = new List<(string Name, string Text)>();
        int length = 0;
        foreach (var (name, text) in DeclarationTexts(reader))
        {
            if (!wanted(name)) continue;
            few.Add((name, text));
            length += text.Length;
            if (length < ParsedAtOnce) continue;
            foreach (Declaration declaration in Parsed(few, endOfPath, problems)) yield return declaration;
            few.Clear();
            length = 0;
        }
        foreach (Declaration declaration in Parsed(few, endOfPath, problems)) yield return declaration;
    }

    /// <summary>How much text of a file's declarations is parsed at once, in characters: some 100 of WARNO's units.</summary>
    private const int ParsedAtOnce = 1_000_000;

    private static IEnumerable<Declaration> Parsed(List<(string Name, string Text)> few, string endOfPath, List<string> problems)
    {
        if (few.Count == 0) yield break;
        var parsed = new (List<Declaration>? Declarations, NdfParseException? Problem)[few.Count];
        void Parse(int at)
        {
            try { parsed[at] = (Parser.Parse(few[at].Text).Declarations, null); }
            catch (NdfParseException problem) { parsed[at] = (null, problem); }
        }
        if (few.Count == 1) Parse(0);
        else Parallel.For(0, few.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(6, Environment.ProcessorCount) }, Parse);
        for (int at = 0; at < parsed.Length; at++)
        {
            if (parsed[at].Problem is { } problem) problems.Add(Path.GetFileName(endOfPath) + ", " + few[at].Name + ": " + problem.Message);
            foreach (Declaration declaration in parsed[at].Declarations ?? []) yield return declaration;
            // read by now: the memory of one need not wait for the others
            parsed[at] = default;
        }
    }

    // a line that starts a top-level declaration: "export Name is", "Name is", "private Name is"...
    private static readonly Regex DeclarationStart = new(@"\A(?:(?:export|private|public|template)[ \t]+)*([A-Za-z_][A-Za-z0-9_]*)[ \t]+is\b", RegexOptions.Compiled);

    /// <summary>
    /// Each top-level declaration of a game file, with its name and text: from a line that starts one to the next such
    /// line. The game's generated files start every top-level declaration at the start of a line and indent
    /// everything inside one. What comes before the first declaration (the file's opening comments) is left out.
    /// </summary>
    public static IEnumerable<(string Name, string Text)> DeclarationTexts(TextReader reader)
    {
        var text = new System.Text.StringBuilder();
        string? name = null;
        while (reader.ReadLine() is string line)
        {
            Match start = line.Length > 0 && !char.IsWhiteSpace(line[0]) ? DeclarationStart.Match(line) : Match.Empty;
            if (start.Success)
            {
                if (name is not null) yield return (name, text.ToString());
                name = start.Groups[1].Value;
                text.Clear();
            }
            if (name is not null) text.Append(line).Append('\n');
        }
        if (name is not null) yield return (name, text.ToString());
    }
}
