using System.Globalization;
using System.Text.RegularExpressions;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine.Ndf;
using EasyNdf.Engine.Writing;

namespace EasyNdf.Data.Units;

/// <summary>What sort of unit one is, by how it moves: what a trait does to it goes by that.</summary>
public enum UnitSort
{
    /// <summary>One that does not move, such as an FOB, or one of a game that builds its units another way.</summary>
    Other,

    /// <summary>A squad of soldiers.</summary>
    Squad,

    /// <summary>A weapon its crew moves on foot: a towed gun, a mortar.</summary>
    Gun,

    /// <summary>A ground vehicle.</summary>
    Vehicle,

    /// <summary>A helicopter.</summary>
    Helicopter,

    /// <summary>A plane.</summary>
    Plane,
}

/// <summary>What of a WARNO unit its traits rest on (<see cref="GameTraits"/>), besides its tags, abilities and seats.</summary>
/// <param name="Sort">What sort of unit it is.</param>
/// <param name="Traits">The traits of the game it is from.</param>
public sealed record UnitBuild(UnitSort Sort, GameTraits Traits)
{
    /// <summary>Its veterancy levels: "~/ExperienceLevelsPackDescriptor_XP_pack_simple_v3".</summary>
    public string? Levels { get; init; }

    /// <summary>How each terrain slows it: "$/GFX/Terrains/InfantryTerrainSpeedFactors".</summary>
    public string? Terrain { get; init; }

    /// <summary>Where it can go: "$/Pathfind/PathfindTypes/AmphibiousVehicle".</summary>
    public string? Paths { get; init; }

    /// <summary>Which panel of the interface shows it in battle: "VehiculeTransporter".</summary>
    public string? InfoPanel { get; init; }

    /// <summary>Whether it has reactive armor (ExplosiveReactiveArmor).</summary>
    public bool ReactiveArmor { get; init; }

    /// <summary>Its modules that are a trait (<see cref="GameTraits.ModulesKept"/>), by their type, each as text.</summary>
    public IReadOnlyDictionary<string, string> Modules { get; init; } = NoModules;

    /// <summary>How well it sees radars (its optics' AntiRadar), which a plane needs to find what its anti-radar missiles go for; null for one that does not.</summary>
    public double? SeesRadars { get; init; }

    /// <summary>The orders it takes, as its list has them ("Stop", "Load"); empty when they are not known.</summary>
    public IReadOnlyList<string> Orders { get; init; } = [];

    private static readonly IReadOnlyDictionary<string, string> NoModules = new Dictionary<string, string>();
}

/// <summary>The parts of a unit its traits give and take, as they are at one time.</summary>
/// <param name="Build">What it is built of.</param>
/// <param name="Abilities">Its abilities, without "Capacite_"; null for a unit with no abilities module.</param>
/// <param name="Tags">Its tags.</param>
/// <param name="Carries">As a transport, the tags of the units it carries; null for one that is none.</param>
/// <param name="SeatsTaken">How many seats it takes in a transport; null for one that cannot ride in any.</param>
/// <param name="Ways">A plane's ways to attack, by priority; null for a unit with none.</param>
/// <param name="Strength">Its strength.</param>
/// <param name="ForwardDeploy">How far in front of the deployment zone it may be placed; null for one that may not.</param>
/// <param name="Weapons">The weapons it carries, by their ammunition's descriptor.</param>
/// <param name="Role">Its role, such as "AT".</param>
public sealed record UnitParts(
    UnitBuild Build, IReadOnlyList<string>? Abilities, IReadOnlyList<string> Tags, IReadOnlyList<string>? Carries, double? SeatsTaken,
    IReadOnlyList<string>? Ways, double? Strength, double? ForwardDeploy, IReadOnlyList<string> Weapons, string Role)
{
    /// <summary>What sort of unit it is.</summary>
    public UnitSort Sort => Build.Sort;

    /// <summary>A unit's parts; null for one whose build is not known (another game's).</summary>
    public static UnitParts? Of(Unit unit) => unit.Build is not UnitBuild build ? null
        : new UnitParts(build, unit.Abilities, unit.Tags, unit.CarriesTags, unit.SeatsTaken, unit.AttackStrategies, unit.Strength, unit.ForwardDeploy,
            [.. unit.Weapons.Select(weapon => weapon.Ammunition)], unit.Role);

    /// <summary>The parts with some orders its list lacks; as they are when its orders are not known.</summary>
    internal UnitParts WithOrders(params string[] orders) =>
        Build.Orders.Count == 0 || orders.All(Build.Orders.Contains) ? this : this with { Build = Build with { Orders = [.. Build.Orders, .. orders.Except(Build.Orders)] } };

    /// <summary>The parts without some orders.</summary>
    internal UnitParts WithoutOrders(params string[] orders) =>
        !orders.Any(Build.Orders.Contains) ? this : this with { Build = Build with { Orders = [.. Build.Orders.Except(orders)] } };

    /// <summary>The parts with a module, or without it.</summary>
    internal UnitParts WithModule(string type, string? text)
    {
        var modules = new Dictionary<string, string>(Build.Modules, StringComparer.Ordinal);
        if (text is null) modules.Remove(type);
        else modules[type] = text;
        return this with { Build = Build with { Modules = modules } };
    }
}

/// <summary>What a trait gives a unit besides abilities, for the app to name (<see cref="GameTraits.GiftsOf"/>).</summary>
public enum GiftKind
{
    /// <summary>It carries infantry.</summary>
    CarriesInfantry,

    /// <summary>It carries infantry and towed guns.</summary>
    CarriesInfantryAndGuns,

    /// <summary>It carries units with Airlift.</summary>
    CarriesAirlifted,

    /// <summary>The orders to load and unload.</summary>
    TransportOrders,

    /// <summary>A helicopter with Airlifter can carry it.</summary>
    CanBeAirlifted,

    /// <summary>How many seats it takes in a transport: the detail.</summary>
    SeatTaken,

    /// <summary>It crosses water.</summary>
    CrossesWater,

    /// <summary>How each terrain slows it: the detail, "$/GFX/Terrains/MountaineerTerrainSpeedFactors".</summary>
    Terrain,

    /// <summary>More strength, by the detail.</summary>
    Strength,

    /// <summary>Reactive armor.</summary>
    ReactiveArmor,

    /// <summary>SIGINT does not notice it.</summary>
    HiddenFromSigint,

    /// <summary>What veterancy gives it: the detail, "~/ExperienceLevelsPackDescriptor_XP_pack_SF_v2".</summary>
    Levels,

    /// <summary>How far in front of the deployment zone it may be placed: the detail.</summary>
    ForwardDeployment,

    /// <summary>It takes zones.</summary>
    TakesZones,

    /// <summary>It drops its bombs in a dive.</summary>
    DiveBombs,

    /// <summary>It drops its bombs in level flight.</summary>
    LevelBombs,

    /// <summary>Smoke launchers, whose ammunition is the detail.</summary>
    SmokeWeapon,

    /// <summary>The order that fires them.</summary>
    SmokeOrder,

    /// <summary>A tag: the detail.</summary>
    Tag,

    /// <summary>A tag only soldiers get: the detail.</summary>
    SoldiersTag,
}

/// <summary>One thing a trait gives a unit besides abilities.</summary>
public sealed record TraitGift(GiftKind Kind, string Detail = "");

/// <summary>
/// What stands behind WARNO's own traits. A unit's SpecialtiesList only names the icons on its card; what a trait does is
/// elsewhere in the unit: abilities ("_choc"), tags ("_falseflag"), modules and orders ("_transport1", "_leader"), another
/// value ("_amphibie") or a weapon ("_smoke_launcher"). It is learned from the game's units that have the trait, so a trait
/// is given to a unit the way the game's own have it, and one whose workings an update moves elsewhere gives nothing.
/// </summary>
public sealed partial class GameTraits
{
    private const string Transportable = "TTransportableModuleDescriptor";

    /// <summary>The module of a unit that carries others.</summary>
    internal const string Transporter = "TTransporterModuleDescriptor";

    /// <summary>The module of a unit that may be placed in front of the deployment zone.</summary>
    internal const string Deployment = "TDeploymentShiftModuleDescriptor";

    /// <summary>The modules that make a unit a command unit.</summary>
    private static readonly string[] Commanding = ["TCommanderModuleDescriptor", "TInfluenceMapModuleDescriptor", "TInfluenceScoutModuleDescriptor"];

    /// <summary>The modules kept of each unit, as a trait gives or takes them whole.</summary>
    internal static IReadOnlyList<string> ModulesKept { get; } = [Transporter, Transportable, Deployment, .. Commanding];

    /// <summary>The order that comes with every abilities module: a unit has both or neither.</summary>
    internal const string AbilityOrder = "UseCapacite";

    /// <summary>The order that fires a vehicle's smoke, and the one artillery fires its smoke with, in whose place it goes.</summary>
    internal const string SmokeOrder = "ShootDefensiveSmoke", ArtillerySmokeOrder = "ShootOnPositionSmoke";

    private static readonly string[] UnloadOrders = ["UnloadFromTransport", "UnloadAtPosition"];

    private const string LoadOrder = "Load", Crew = "Crew", Towed = "Unite_transportable", Lifted = "CanBeAirlifted", Unheard = "noSIGINT", Scout = "Reco";

    /// <summary>The trait of units with smoke launchers, whose weapon is added to the unit's loadout (<see cref="SmokeWeapon"/>).</summary>
    public const string SmokeLaunchers = "_smoke_launcher";

    /// <summary>The weapon traits a unit needs something for, by token (<see cref="TraitWorkings"/>).</summary>
    public static IReadOnlyList<string> OfWeapons { get; } = [TraitWorkings.Radar, TraitWorkings.AntiRadar, TraitWorkings.SmokeShells];

    private const string SeadPlane = "Avion_SEAD";

    /// <summary>The tag of the units that fire with a radar.</summary>
    public const string RadarOn = "AA_radar";

    /// <summary>One thing a trait is: whether a unit has it, and the unit with it and without it.</summary>
    private sealed record Part(Func<UnitParts, bool> IsOn, Func<UnitParts, UnitParts> Give, Func<UnitParts, UnitParts> Take);

    /// <summary>A trait: the units it works on, and what it is on one of them.</summary>
    private sealed record Trait(Func<UnitParts, bool> Fits, Func<UnitParts, IReadOnlyList<Part>> On)
    {
        public bool IsOn(UnitParts unit) => On(unit).All(part => part.IsOn(unit));

        /// <summary>Its abilities, by the sort of unit that has them.</summary>
        public IReadOnlyDictionary<UnitSort, IReadOnlyList<string>> Abilities { get; init; } = NoAbilities;

        /// <summary>What else it is, to be named.</summary>
        public IReadOnlyList<TraitGift> Gifts { get; init; } = [];

        private static readonly IReadOnlyDictionary<UnitSort, IReadOnlyList<string>> NoAbilities = new Dictionary<UnitSort, IReadOnlyList<string>>();
    }

    /// <summary>
    /// The abilities the game gives its units with a trait, each with whether only soldiers get it (true), only the others
    /// (false) or all of them (null): an IFV's for the infantry near it is another than that infantry's.
    /// </summary>
    public IReadOnlyList<(string Ability, bool? OnSoldiers)> AbilitiesOf(string name)
    {
        if (!traits.TryGetValue(name, out Trait? trait)) return [];
        return [.. trait.Abilities.OrderBy(sort => sort.Key is UnitSort.Vehicle ? 0 : 1).SelectMany(sort => sort.Value).Distinct().Select(ability =>
        {
            List<bool> soldiers = [.. trait.Abilities.Where(sort => sort.Value.Contains(ability)).Select(sort => sort.Key is UnitSort.Squad or UnitSort.Gun).Distinct()];
            return (ability, soldiers.Count == 1 && trait.Abilities.Any(sort => !sort.Value.Contains(ability)) ? soldiers[0] : (bool?)null);
        })];
    }

    /// <summary>What else than abilities the game gives its units with a trait; none for one that is only an icon.</summary>
    public IReadOnlyList<TraitGift> GiftsOf(string name) => traits.TryGetValue(name, out Trait? trait) ? trait.Gifts : [];

    private readonly Dictionary<string, Trait> traits = new(StringComparer.Ordinal);

    /// <summary>The smoke grenades every vehicle with smoke launchers carries, by their ammunition's descriptor; null when not known.</summary>
    public string? SmokeWeapon { get; private set; }

    private readonly Dictionary<string, string> modulesSeen = new(StringComparer.Ordinal);

    /// <summary>A module's text, the one kept for every unit whose module says the same.</summary>
    internal string Shared(string text) => modulesSeen.TryGetValue(text, out string? kept) ? kept : modulesSeen[text] = text;

    /// <summary>The traits whose workings are known, by code name.</summary>
    public IReadOnlyCollection<string> Names => traits.Keys;

    /// <summary>Whether a trait has an effect a unit can be given.</summary>
    public bool Fits(string name, Unit unit) => traits.TryGetValue(name, out Trait? trait) && UnitParts.Of(unit) is UnitParts parts && trait.Fits(parts);

    /// <summary>Whether a unit has what stands behind a trait, whatever its card shows.</summary>
    public bool IsOn(string name, Unit unit) =>
        traits.TryGetValue(name, out Trait? trait) && UnitParts.Of(unit) is UnitParts parts && trait.Fits(parts) && trait.IsOn(parts);

    /// <summary>A unit with the effects of some traits given to it, and of others taken from it.</summary>
    /// <param name="unit">The unit, with the specialties and values the mod gives it.</param>
    /// <param name="given">The traits whose effect it is given (<see cref="UnitValues.EffectsGiven"/>).</param>
    /// <param name="taken">Those whose effect it loses (<see cref="UnitValues.EffectsTaken"/>).</param>
    /// <param name="keepsStrength">Whether the mod gives the unit a strength of its own, which stays.</param>
    /// <param name="keepsDeploy">Whether it gives it a forward deployment of its own.</param>
    public static Unit On(Unit unit, IReadOnlyCollection<string>? given, IReadOnlyCollection<string>? taken, bool keepsStrength = false, bool keepsDeploy = false)
    {
        if (given is not { Count: > 0 } && taken is not { Count: > 0 } || UnitParts.Of(unit) is not UnitParts start) return unit;
        UnitParts end = start.Build.Traits.After(start, unit.Specialties, given ?? [], taken ?? []);
        if (ReferenceEquals(end, start)) return unit;
        if (keepsStrength) end = end with { Strength = start.Strength };
        if (keepsDeploy) end = end with { ForwardDeploy = start.ForwardDeploy };
        return unit.With(end);
    }

    private UnitParts After(UnitParts start, IReadOnlyList<string> shown, IReadOnlyCollection<string> given, IReadOnlyCollection<string> taken)
    {
        UnitParts now = start;
        foreach (string name in taken.Where(name => !given.Contains(name)))
            if (traits.TryGetValue(name, out Trait? trait) && trait.Fits(now))
                now = trait.On(now).Aggregate(now, (unit, part) => part.Take(unit));
        // what one of those taken shares with one the unit still shows is given back, then come those given
        foreach (string name in shown.Where(name => !given.Contains(name) && !taken.Contains(name)).Concat(given).Distinct())
            if (traits.TryGetValue(name, out Trait? trait) && trait.Fits(now) && (given.Contains(name) || trait.IsOn(start)))
                now = trait.On(now).Aggregate(now, (unit, part) => part.IsOn(unit) ? unit : part.Give(unit));
        return now;
    }

    // ---- learning them from the game ----

    /// <summary>Learns the traits from the game's units, once they are all read.</summary>
    /// <remarks>What is learned is made into a trait by a method of its own, so that no trait keeps the units it was learned from.</remarks>
    internal void Learn(IReadOnlyList<Unit> units)
    {
        List<Known> all = [.. units.Where(unit => unit.Build is not null).Select(unit => new Known(unit.Specialties, UnitParts.Of(unit)!))];
        Dictionary<string, List<UnitParts>> with = all.SelectMany(each => each.Traits.Where(name => name.StartsWith('_')).Distinct().Select(name => (Name: name, each.Parts)))
            .GroupBy(each => each.Name, each => each.Parts, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        List<UnitParts> Having(string name) => with.GetValueOrDefault(name) ?? [];
        List<UnitParts> Without(string name) => [.. all.Where(each => !each.Traits.Contains(name)).Select(each => each.Parts)];

        LearnAbilities([.. all.Select(each => each.Parts)], with);
        LearnTransports([.. all.Select(each => each.Parts)], Having);
        LearnAirlift(Having("_canBeAirlifted"));
        LearnValue("_mountaineer", Having("_mountaineer"), Without("_mountaineer"), unit => unit.Build.Terrain, (unit, value) => unit with { Build = unit.Build with { Terrain = value } },
            unit => unit.Sort is UnitSort.Squad or UnitSort.Gun, fromUsualOnly: true, its => [new(GiftKind.Terrain, its)]);
        LearnValue("_amphibie", Having("_amphibie"), Without("_amphibie"), unit => unit.Build.Paths, (unit, value) => unit with { Build = unit.Build with { Paths = value } },
            unit => unit.Sort == UnitSort.Vehicle, fromUsualOnly: true, _ => [new(GiftKind.CrossesWater)]);
        // SIGINT does not notice the Special Forces, their helicopters aside, nor units under a false flag
        LearnValue("_sf", Having("_sf"), Without("_sf"), unit => unit.Build.Levels, (unit, value) => unit with { Build = unit.Build with { Levels = value } },
            unit => unit.Sort != UnitSort.Other, fromUsualOnly: false, its => [new(GiftKind.Levels, its), new(GiftKind.HiddenFromSigint)], Only(unit => unit.Sort is not (UnitSort.Helicopter or UnitSort.Plane), Tag(Unheard)));
        if (Having("_falseflag") is { Count: > 0 } flags && flags.All(unit => unit.Tags.Contains(Unheard))) traits["_falseflag"] = new Trait(unit => unit.Sort != UnitSort.Other, _ => [Tag(Unheard)]) { Gifts = [new(GiftKind.HiddenFromSigint)] };
        if (Having("_era") is { Count: > 0 } reactive && reactive.All(unit => unit.Build.ReactiveArmor)) traits["_era"] = new Trait(unit => unit.Sort == UnitSort.Vehicle, _ => [ReactiveArmor]) { Gifts = [new(GiftKind.Strength, "1"), new(GiftKind.ReactiveArmor)] };
        LearnForwardDeployment(Having("_para"), Without("_para"));
        LearnCommand(Having("_leader"), Without("_leader"));
        LearnBombRuns(Having("_dive_bomber"), Without("_dive_bomber"), Having("_level_bomber"), Without("_level_bomber"));
        LearnSmoke(Having(SmokeLaunchers), Without(SmokeLaunchers));
        LearnOfWeapons([.. all.Select(each => each.Parts)]);
    }

    /// <summary>
    /// What a unit needs for a weapon with one of WARNO's own weapon traits: Radar the tag electronic warfare looks for,
    /// Anti-radiation optics that see radars (and a plane the tag that says so), Smoke Shells the order that fires them.
    /// </summary>
    private void LearnOfWeapons(List<UnitParts> all)
    {
        if (all.Any(unit => unit.Tags.Contains(RadarOn)))
            traits[UnitEffects.OfWeapon + TraitWorkings.Radar] = new Trait(unit => unit.Sort is UnitSort.Vehicle or UnitSort.Gun or UnitSort.Squad, _ => [Tag(RadarOn)]);
        Dictionary<UnitSort, string> sees = all.Where(unit => unit.Build.SeesRadars is not null).GroupBy(unit => unit.Sort).ToDictionary(sort => sort.Key, sort => MostCommon(sort.Select(unit => Written(unit.Build.SeesRadars)))!);
        if (sees.Count > 0)
        {
            bool planesSay = all.Any(unit => unit.Sort == UnitSort.Plane && unit.Tags.Contains(SeadPlane));
            traits[UnitEffects.OfWeapon + TraitWorkings.AntiRadar] = SeadTrait(sees, planesSay);
        }
        List<UnitParts> firing = [.. all.Where(unit => unit.Build.Orders.Contains(ArtillerySmokeOrder))];
        if (firing.Count == 0) return;
        // all of these units have a second order with it, and no other unit has that one: the two go together
        string[] orders = [.. firing[0].Build.Orders.Where(order => firing.All(unit => unit.Build.Orders.Contains(order)) && !all.Except(firing).Any(unit => unit.Build.Orders.Contains(order)))];
        traits[UnitEffects.OfWeapon + TraitWorkings.SmokeShells] = new Trait(unit => unit.Sort != UnitSort.Other && unit.Build.Orders.Count > 0, _ => [new Part(unit => unit.Build.Orders.Contains(ArtillerySmokeOrder),
            unit => unit.WithOrders(orders), unit => unit.WithoutOrders(orders))]);
    }

    private static Trait SeadTrait(Dictionary<UnitSort, string> sees, bool planesSay) => new(unit => unit.Sort != UnitSort.Other, unit =>
    {
        double its = double.Parse(sees[Nearest(unit.Sort).First(sees.ContainsKey)], CultureInfo.InvariantCulture);
        var optics = new Part(each => each.Build.SeesRadars is not null, each => each with { Build = each.Build with { SeesRadars = its } }, each => each with { Build = each.Build with { SeesRadars = null } });
        return planesSay && unit.Sort == UnitSort.Plane ? [optics, Tag(SeadPlane)] : [optics];
    });

    /// <summary>A unit of the game: its traits, and what it is made of.</summary>
    private sealed record Known(IReadOnlyList<string> Traits, UnitParts Parts);

    /// <summary>
    /// The traits that are abilities: those every unit of a sort with the trait has, and hardly any without it. For a sort
    /// of unit the game gives the trait to none of, those of the sort nearest to it.
    /// </summary>
    private void LearnAbilities(List<UnitParts> all, Dictionary<string, List<UnitParts>> with)
    {
        Dictionary<string, int> total = all.SelectMany(unit => (unit.Abilities ?? []).Distinct()).GroupBy(name => name).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        foreach ((string name, List<UnitParts> having) in with)
        {
            var bySort = new Dictionary<UnitSort, IReadOnlyList<string>>();
            foreach (IGrouping<UnitSort, UnitParts> sort in having.GroupBy(unit => unit.Sort))
            {
                List<string> its = [.. (sort.First().Abilities ?? []).Where(ability => sort.All(unit => unit.Abilities?.Contains(ability) == true)
                    && (total[ability] - having.Count(unit => unit.Abilities?.Contains(ability) == true)) * 10 <= having.Count)];
                if (its.Count > 0) bySort[sort.Key] = its;
            }
            // two of them are a tag too, on soldiers: what the abilities of others look for
            if (bySort.Count > 0) traits[name] = AbilityTrait(bySort, name switch { "_ifv" => "Infanterie_IFV", "_gsr" => "isGSR", _ => null });
        }
    }

    private static Trait AbilityTrait(Dictionary<UnitSort, IReadOnlyList<string>> bySort, string? soldiersTag) => new(unit => unit.Sort != UnitSort.Other, unit =>
    {
        Part abilities = Abilities(bySort[Nearest(unit.Sort).First(bySort.ContainsKey)]);
        return soldiersTag is not null && unit.Sort is UnitSort.Squad or UnitSort.Gun ? [abilities, Tag(soldiersTag!)] : [abilities];
    }) { Abilities = bySort, Gifts = soldiersTag is null ? [] : [new(GiftKind.SoldiersTag, soldiersTag)] };

    /// <summary>The sorts of unit, those nearest to one first.</summary>
    private static UnitSort[] Nearest(UnitSort sort) => sort switch
    {
        UnitSort.Squad => [UnitSort.Squad, UnitSort.Gun, UnitSort.Vehicle, UnitSort.Helicopter, UnitSort.Plane, UnitSort.Other],
        UnitSort.Gun => [UnitSort.Gun, UnitSort.Squad, UnitSort.Vehicle, UnitSort.Helicopter, UnitSort.Plane, UnitSort.Other],
        UnitSort.Vehicle => [UnitSort.Vehicle, UnitSort.Helicopter, UnitSort.Squad, UnitSort.Gun, UnitSort.Plane, UnitSort.Other],
        UnitSort.Helicopter => [UnitSort.Helicopter, UnitSort.Vehicle, UnitSort.Plane, UnitSort.Squad, UnitSort.Gun, UnitSort.Other],
        _ => [UnitSort.Plane, UnitSort.Helicopter, UnitSort.Vehicle, UnitSort.Squad, UnitSort.Gun, UnitSort.Other],
    };

    /// <summary>Some abilities; the first a unit gets come with the order every unit with abilities has, and go with it.</summary>
    private static Part Abilities(IReadOnlyList<string> abilities) => new(
        unit => unit.Abilities is { } has && abilities.All(has.Contains),
        unit => (unit with { Abilities = [.. unit.Abilities ?? [], .. abilities.Except(unit.Abilities ?? [])] }).WithOrders(AbilityOrder),
        unit =>
        {
            if (unit.Abilities is not { } has || !has.Any(abilities.Contains)) return unit;
            List<string> left = [.. has.Except(abilities)];
            return left.Count > 0 ? unit with { Abilities = left } : (unit with { Abilities = null }).WithoutOrders(AbilityOrder);
        });

    private static Part Tag(string tag) => new(unit => unit.Tags.Contains(tag),
        unit => unit.Tags.Contains(tag) ? unit : unit with { Tags = [.. unit.Tags, tag] },
        unit => unit.Tags.Contains(tag) ? unit with { Tags = [.. unit.Tags.Where(each => each != tag)] } : unit);

    /// <summary>A part only some of the units the trait works on have.</summary>
    private static Part Only(Func<UnitParts, bool> some, Part part) =>
        new(unit => !some(unit) || part.IsOn(unit), unit => some(unit) ? part.Give(unit) : unit, unit => some(unit) ? part.Take(unit) : unit);

    /// <summary>A value the game's units with a trait have, where the others of their sort have another.</summary>
    /// <param name="fromUsualOnly">Whether only a unit with one of those two values can be given the trait: a vehicle with a map of its own keeps it.</param>
    /// <param name="gifts">What the trait is, to be named, from the value its units have.</param>
    private void LearnValue(string name, List<UnitParts> having, List<UnitParts> without, Func<UnitParts, string?> read, Func<UnitParts, string, UnitParts> write,
        Func<UnitParts, bool> fits, bool fromUsualOnly, Func<string, IReadOnlyList<TraitGift>> gifts, params Part[] more)
    {
        if (MostCommon(having.Select(read)) is not string its) return;
        Dictionary<UnitSort, string?> usual = without.GroupBy(unit => unit.Sort).ToDictionary(group => group.Key, group => MostCommon(group.Select(read)));
        if (!usual.ContainsValue(its)) traits[name] = ValueTrait(its, usual, read, write, fits, fromUsualOnly, more) with { Gifts = gifts(its) };
    }

    private static Trait ValueTrait(string its, Dictionary<UnitSort, string?> usual, Func<UnitParts, string?> read, Func<UnitParts, string, UnitParts> write,
        Func<UnitParts, bool> fits, bool fromUsualOnly, Part[] more)
    {
        var value = new Part(unit => read(unit) == its, unit => write(unit, its), unit => read(unit) == its && usual.GetValueOrDefault(unit.Sort) is string others ? write(unit, others) : unit);
        return new Trait(unit => read(unit) is string now && fits(unit) && (!fromUsualOnly || now == its || now == usual.GetValueOrDefault(unit.Sort)), _ => [value, .. more]);
    }

    /// <summary>Explosive Reactive Armor: the game's tanks with it have 11 strength where the others have 10.</summary>
    private static readonly Part ReactiveArmor = new(unit => unit.Build.ReactiveArmor,
        unit => unit with { Build = unit.Build with { ReactiveArmor = true }, Strength = unit.Strength + 1 },
        unit => !unit.Build.ReactiveArmor ? unit : unit with { Build = unit.Build with { ReactiveArmor = false }, Strength = unit.Strength is double strength ? Math.Max(1, strength - 1) : null });

    // ---- transports ----

    /// <summary>
    /// What the game's transports of a sort are: the module most have, the panel that shows who is aboard and the one the
    /// others have, and the tags the computer opponent knows them by, armed and not.
    /// </summary>
    private sealed record Carrier(string Module, string? Panel, string? UsualPanel, string? ArmedMark, string? Mark);

    /// <summary>Transport, Prime Mover and Airlifter: the transport module with the tags of what the unit carries. Nothing that flies like a plane carries.</summary>
    private void LearnTransports(List<UnitParts> all, Func<string, List<UnitParts>> having)
    {
        var carriers = new Dictionary<UnitSort, Carrier>();
        foreach (UnitSort sort in new[] { UnitSort.Vehicle, UnitSort.Helicopter })
        {
            List<UnitParts> its = [.. all.Where(unit => unit.Sort == sort && unit.Carries is not null)];
            if (MostCommon(its.Select(unit => unit.Build.Modules.GetValueOrDefault(Transporter))) is not string module) continue;
            string? Mark(bool armed) => MostCommon(its.Select(unit => unit.Tags.FirstOrDefault(tag => TransportTagName().IsMatch(tag) && tag.EndsWith("_Arme", StringComparison.Ordinal) == armed)));
            carriers[sort] = new Carrier(module, MostCommon(its.Select(unit => unit.Build.InfoPanel)),
                MostCommon(all.Where(unit => unit.Sort == sort && unit.Carries is null).Select(unit => unit.Build.InfoPanel)), Mark(true), Mark(false));
        }
        void LearnCarrier(string name, string[] gives, string[] takes, params TraitGift[] gifts)
        {
            if (having(name) is { Count: > 0 } its && its.All(unit => gives.All(tag => unit.Carries?.Contains(tag) == true))) traits[name] = CarrierTrait(carriers, gives, takes) with { Gifts = gifts };
        }
        // the game's helicopters with Transport may take towed guns too: without the trait they take neither
        LearnCarrier("_transport1", [Crew], [Crew, Towed], new(GiftKind.CarriesInfantry), new(GiftKind.TransportOrders));
        LearnCarrier("_transport2", [Crew, Towed], [Crew, Towed], new(GiftKind.CarriesInfantryAndGuns), new(GiftKind.TransportOrders));
        LearnCarrier("_airlift", [Lifted], [Lifted], new TraitGift(GiftKind.CarriesAirlifted));
    }

    private static Trait CarrierTrait(Dictionary<UnitSort, Carrier> carriers, string[] gives, string[] takes)
    {
        UnitParts Give(UnitParts unit)
        {
            Carrier sort = carriers[unit.Sort];
            IReadOnlyList<string> carries = [.. unit.Carries ?? [], .. gives.Except(unit.Carries ?? [])];
            UnitParts now = (unit with { Carries = carries }).WithOrders([LoadOrder, .. UnloadOrders]);
            if (unit.Carries is null)
            {
                now = now.WithModule(Transporter, sort.Module);
                if ((unit.Weapons.Count > 0 ? sort.ArmedMark : sort.Mark) is string mark && !now.Tags.Contains(mark)) now = now with { Tags = [.. now.Tags, mark] };
            }
            return sort.Panel is not null && now.Build.InfoPanel == sort.UsualPanel ? now with { Build = now.Build with { InfoPanel = sort.Panel } } : now;
        }
        UnitParts Take(UnitParts unit)
        {
            if (unit.Carries is not { } carries) return unit;
            Carrier sort = carriers[unit.Sort];
            List<string> left = [.. carries.Except(takes)];
            if (left.Count > 0) return unit with { Carries = left };
            // one that rides in a transport itself still gets aboard
            UnitParts now = (unit with { Carries = null, Tags = [.. unit.Tags.Where(tag => !TransportTagName().IsMatch(tag))] }).WithModule(Transporter, null)
                .WithoutOrders(unit.SeatsTaken is null ? [LoadOrder, .. UnloadOrders] : UnloadOrders);
            return sort.UsualPanel is not null && now.Build.InfoPanel == sort.Panel ? now with { Build = now.Build with { InfoPanel = sort.UsualPanel } } : now;
        }
        Part carrying = new(unit => unit.Carries is { } carries && gives.All(carries.Contains), Give, Take);
        return new Trait(unit => carriers.ContainsKey(unit.Sort), _ => [carrying]);
    }

    /// <summary>
    /// Airlift: the tag an Airlifter looks for, and a seat for a unit that does not ride in anything yet. The seat names the
    /// picture shown on the transport, which goes with the unit's role (an anti-tank gun's, a mortar's); a role none of the
    /// game's airlifted units has gets the picture of those that carry squads, a plain vehicle's.
    /// </summary>
    private void LearnAirlift(List<UnitParts> having)
    {
        if (having.Count == 0 || !having.All(unit => unit.Tags.Contains(Lifted) && unit.SeatsTaken is not null)) return;
        static string? SeatOf(IEnumerable<UnitParts> units) => MostCommon(units.Select(unit => unit.Build.Modules.GetValueOrDefault(Transportable)));
        if ((SeatOf(having.Where(unit => unit.Carries is { Count: > 0 })) ?? SeatOf(having)) is not string usual) return;
        Dictionary<string, string?> byRole = having.GroupBy(unit => unit.Role, StringComparer.Ordinal).ToDictionary(role => role.Key, SeatOf, StringComparer.Ordinal);
        traits["_canBeAirlifted"] = new Trait(unit => unit.Sort is UnitSort.Vehicle or UnitSort.Gun, unit => [Tag(Lifted), Seat(byRole.GetValueOrDefault(unit.Role) ?? usual)]) { Gifts = [new(GiftKind.CanBeAirlifted), new(GiftKind.SeatTaken, "1")] };
    }

    private static Part Seat(string module) => new(unit => unit.SeatsTaken is not null,
        unit => unit.SeatsTaken is not null ? unit : (unit with { SeatsTaken = 1 }).WithModule(Transportable, module).WithOrders(LoadOrder), unit => unit);

    // ---- the others ----

    /// <summary>Airborne: how far in front of the deployment zone the unit may be placed. Scouts have a distance of their own, which they keep without it.</summary>
    private void LearnForwardDeployment(List<UnitParts> having, List<UnitParts> without)
    {
        if (MostCommon(having.Select(unit => Written(unit.ForwardDeploy))) is not string text || !double.TryParse(text, CultureInfo.InvariantCulture, out double distance)) return;
        double? scouts = double.TryParse(MostCommon(without.Where(unit => unit.Tags.Contains(Scout)).Select(unit => Written(unit.ForwardDeploy))), CultureInfo.InvariantCulture, out double their) ? their : null;
        if (!(scouts >= distance)) traits["_para"] = DeploymentTrait(distance, scouts) with { Gifts = [new(GiftKind.ForwardDeployment, Written(distance)!)] };
    }

    private static Trait DeploymentTrait(double distance, double? scouts) => new(unit => unit.Sort is not (UnitSort.Plane or UnitSort.Other), _ => [new Part(
        unit => unit.Build.Modules.ContainsKey(Deployment) && unit.ForwardDeploy >= distance - 1,
        unit => (unit with { ForwardDeploy = distance }).WithModule(Deployment, unit.Build.Modules.GetValueOrDefault(Deployment) ?? DeploymentText(distance)),
        unit => !unit.Build.Modules.ContainsKey(Deployment) ? unit
            : unit.Tags.Contains(Scout) && scouts is not null ? unit with { ForwardDeploy = scouts }
            : (unit with { ForwardDeploy = null }).WithModule(Deployment, null))]);

    private static string DeploymentText(double distance) => Deployment + "(DeploymentShiftGRU = " + Written(distance) + ")";

    private static string? Written(double? number) => number?.ToString("0.0##############", CultureInfo.InvariantCulture);

    /// <summary>Leader: the modules of a command unit, and the tags every command unit of the sort has and no other unit.</summary>
    private void LearnCommand(List<UnitParts> having, List<UnitParts> without)
    {
        if (having.Count == 0 || !having.All(unit => unit.Build.Modules.ContainsKey(Commanding[0]))) return;
        List<(string Type, string Text)> modules = [.. Commanding.Where(type => having.All(unit => unit.Build.Modules.ContainsKey(type)))
            .Select(type => (type, MostCommon(having.Select(unit => unit.Build.Modules[type]))!))];
        HashSet<string> elsewhere = [.. without.SelectMany(unit => unit.Tags)];
        Dictionary<UnitSort, List<string>> tags = having.GroupBy(unit => unit.Sort).ToDictionary(sort => sort.Key,
            sort => sort.First().Tags.Where(tag => sort.Count() > 1 && !elsewhere.Contains(tag) && sort.All(unit => unit.Tags.Contains(tag))).ToList());
        traits["_leader"] = CommandTrait(modules, tags) with { Gifts = [new(GiftKind.TakesZones), .. tags.Values.First().Where(tag => tags.Values.All(its => its.Contains(tag))).Select(tag => new TraitGift(GiftKind.Tag, tag))] };
    }

    private static Trait CommandTrait(List<(string Type, string Text)> modules, Dictionary<UnitSort, List<string>> tags) => new(unit => tags.ContainsKey(unit.Sort), unit =>
        [.. modules.Select(module => new Part(each => each.Build.Modules.ContainsKey(module.Type),
            each => each.Build.Modules.ContainsKey(module.Type) ? each : each.WithModule(module.Type, module.Text), each => each.WithModule(module.Type, null))),
            .. tags[unit.Sort].Select(Tag)]);

    /// <summary>
    /// Dive Bomber and Level Bomber: how a plane drops its bombs, one or the other. Neither is taken without the other in its
    /// place, as a plane with no way to bomb never drops any; and a plane with neither has no such bombs, on which WARNO's
    /// generation stops ("No suitable weapon for BombAttackStrategyDescriptor").
    /// </summary>
    private void LearnBombRuns(List<UnitParts> diving, List<UnitParts> notDiving, List<UnitParts> level, List<UnitParts> notLevel)
    {
        static string? WayOf(List<UnitParts> having, List<UnitParts> without) => having.Count == 0 ? null
            : (having[0].Ways ?? []).FirstOrDefault(way => having.All(unit => unit.Ways?.Contains(way) == true) && !without.Any(unit => unit.Ways?.Contains(way) == true));
        if (WayOf(diving, notDiving) is not string dive || WayOf(level, notLevel) is not string flat) return;
        traits["_dive_bomber"] = BombRunTrait(dive, flat) with { Gifts = [new(GiftKind.DiveBombs)] };
        traits["_level_bomber"] = BombRunTrait(flat, dive) with { Gifts = [new(GiftKind.LevelBombs)] };
    }

    private static Trait BombRunTrait(string way, string other) => new(unit => unit is { Sort: UnitSort.Plane, Ways: { } ways } && (ways.Contains(way) || ways.Contains(other)),
        _ => [new Part(unit => unit.Ways!.Contains(way), unit => unit with { Ways = [.. unit.Ways!.Select(each => each == other ? way : each)] }, unit => unit)]);

    /// <summary>
    /// Smoke Launchers: the weapon all of the game's vehicles with them carry, and no other unit. It goes with the unit's
    /// loadout, so nothing of the unit itself is given or taken here.
    /// </summary>
    private void LearnSmoke(List<UnitParts> having, List<UnitParts> without)
    {
        if (having.Count == 0) return;
        SmokeWeapon = having[0].Weapons.FirstOrDefault(weapon => having.All(unit => unit.Weapons.Contains(weapon)) && !without.Any(unit => unit.Weapons.Contains(weapon)));
        if (SmokeWeapon is not string smoke) return;
        traits[SmokeLaunchers] = SmokeTrait(smoke) with { Gifts = [new(GiftKind.SmokeWeapon, smoke), new(GiftKind.SmokeOrder)] };
        // put on a vehicle as a weapon, without the specialty, they still need the order that fires them
        traits[UnitEffects.OfWeapon + SmokeLaunchers] = new Trait(unit => unit.Sort == UnitSort.Vehicle && unit.Build.Orders.Count > 0, _ => [new Part(unit => unit.Build.Orders.Contains(SmokeOrder) || unit.Build.Orders.Contains(ArtillerySmokeOrder),
            unit => unit.WithOrders(SmokeOrder), unit => unit.WithoutOrders(SmokeOrder))]);
    }

    /// <summary>The launchers are put on and taken off with the unit's weapons; the order that fires them goes with them, unless its guns' smoke shells have theirs.</summary>
    private static Trait SmokeTrait(string smoke) =>
        new(unit => unit.Sort == UnitSort.Vehicle && unit.Weapons.Count > 0, _ => [new Part(unit => unit.Weapons.Contains(smoke),
            unit => unit.Build.Orders.Contains(ArtillerySmokeOrder) ? unit : unit.WithOrders(SmokeOrder), unit => unit.WithoutOrders(SmokeOrder))]);

    private static string? MostCommon(IEnumerable<string?> values) =>
        values.OfType<string>().GroupBy(value => value, StringComparer.Ordinal).OrderByDescending(group => group.Count()).FirstOrDefault()?.Key;

    /// <summary>A module as text on one line, as the game's short ones are written: "TInfluenceScoutModuleDescriptor()".</summary>
    internal static string TextOf(ObjectValue module)
    {
        string text = Spaces().Replace(CanonicalWriter.Write(module), " ");
        text = Closing().Replace(Opening().Replace(text, "$1"), "$1");
        // the soldier drawn aboard is the unit itself, whose name is put in where the module is written
        return module.TypeName == Transportable ? Passenger().Replace(text, "$1'" + PassengerBlank + "'") : text;
    }

    /// <summary>Stands for the unit's own name in the module of a unit that rides (its TransportedSoldier).</summary>
    private const string PassengerBlank = "{unit}";

    /// <summary>One of a unit's modules as a rule puts it in: with what the unit carries, how far in front it may be placed, or its own figure.</summary>
    internal static string ModuleText(string type, Unit unit)
    {
        string text = unit.Build!.Modules[type];
        return type switch
        {
            Transporter => CarriedTags().Replace(text, "$1[" + string.Join(", ", (unit.CarriesTags ?? []).Select(tag => "\"" + tag + "\"")) + "]"),
            Deployment => DeploymentText(unit.ForwardDeploy ?? 0),
            Transportable => text.Replace(PassengerBlank, unit.Look?.Depiction ?? unit.Descriptor["Descriptor_Unit_".Length..], StringComparison.Ordinal),
            _ => text,
        };
    }

    /// <summary>
    /// What a module says besides another of its type that a unit has from an earlier mod, as actions on that one: the tags of
    /// what else a transport carries, or its own forward deployment. The others say the same for every unit.
    /// </summary>
    internal static IEnumerable<(string Property, string Operator, string Value)> SaidBesides(string had, string text)
    {
        if (text.StartsWith(Transporter, StringComparison.Ordinal))
        {
            string[] Tags(string module) => [.. QuotedTag().Matches(CarriedTags().Match(module).Value).Select(tag => tag.Value)];
            foreach (string tag in Tags(text).Except(Tags(had))) yield return ("TransportableTagSet", "Insert [array]", "LastIndex: " + tag);
        }
        else if (text.StartsWith(Deployment, StringComparison.Ordinal) && text != had && DeploymentDistance().Match(text) is { Success: true } distance)
            yield return ("DeploymentShiftGRU", "Set To [int, float, string, boolean]", distance.Groups[1].Value);
    }

    [GeneratedRegex(@"DeploymentShiftGRU\s*=\s*(-?[0-9.]+)")]
    private static partial Regex DeploymentDistance();

    [GeneratedRegex("\"[^\"]+\"")]
    private static partial Regex QuotedTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // "Module ( Property = [ 1" as "Module(Property = [1"
    [GeneratedRegex(@"(?:\s(?=\())?([(\[])\s")]
    private static partial Regex Opening();

    [GeneratedRegex(@",?\s?([)\]])")]
    private static partial Regex Closing();

    [GeneratedRegex(@"(\bTransportableTagSet\s*=\s*)\[[^\]]*\]")]
    private static partial Regex CarriedTags();

    [GeneratedRegex("""(\bTransportedSoldier\s*=\s*)(?:'[^']*'|"[^"]*")""")]
    private static partial Regex Passenger();

    [GeneratedRegex(@"\A(?:Vehicule|Helo)_Transport(?:_Arme)?\z")]
    private static partial Regex TransportTagName();
}
