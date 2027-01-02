using System.Text.RegularExpressions;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Units;

/// <summary>
/// The names of a unit's values that the Armory shows, by which a changed value is found: the stats by their keys in
/// <see cref="UnitStat"/>, a weapon's values by its place in the unit's list.
/// </summary>
public static class UnitField
{
    /// <summary>The name.</summary>
    public const string Name = "Name";

    /// <summary>The nation (and with it the side), and the role.</summary>
    public const string Nation = "Nation", Role = "Role";

    /// <summary>The Armory tab it is in.</summary>
    public const string Factory = "Factory";

    /// <summary>The card picture.</summary>
    public const string Picture = "Picture";

    /// <summary>The cost in command points.</summary>
    public const string Cost = "Cost";

    /// <summary>The strength (its health).</summary>
    public const string Strength = "Strength";

    /// <summary>The armour on each side.</summary>
    public const string FrontArmor = "FrontArmor", SideArmor = "SideArmor", RearArmor = "RearArmor", TopArmor = "TopArmor";

    /// <summary>The speed, and on roads.</summary>
    public const string Speed = "Speed", RoadSpeed = "RoadSpeed";

    /// <summary>The optics, vision, stealth and fuel.</summary>
    public const string Optics = "Optics", Vision = "Vision", Stealth = "Stealth", Fuel = "Fuel";

    /// <summary>How long a full tank lasts (<see cref="Unit.Autonomy"/>).</summary>
    public const string Autonomy = "Autonomy";

    /// <summary>The supply a supply unit carries (<see cref="Unit.Supply"/>).</summary>
    public const string Supply = "Supply";

    /// <summary>How far outside the deployment zones a unit may be placed (<see cref="Unit.ForwardDeploy"/>).</summary>
    public const string ForwardDeploy = "ForwardDeploy";

    /// <summary>The ECM (<see cref="Unit.Ecm"/>).</summary>
    public const string Ecm = "Ecm";

    /// <summary>A squad's soldiers (<see cref="Unit.Soldiers"/>).</summary>
    public const string Soldiers = "Soldiers";

    /// <summary>The longest range of its weapons.</summary>
    public const string LongestRange = "LongestRange";

    /// <summary>How many weapons it has.</summary>
    public const string Weapons = "Weapons";

    /// <summary>The specialties, and the divisions it is in.</summary>
    public const string Specialties = "Specialties", Divisions = "Divisions";

    /// <summary>The values of a weapon, after its place in the list.</summary>
    public const string WeaponName = "Name", WeaponCount = "Count", WeaponRange = "Range", WeaponDamage = "Damage",
        WeaponSuppression = "Suppression", WeaponSalvo = "Salvo";

    /// <summary>A weapon's value, by the weapon's place in the unit's list: "Weapon 2 Range".</summary>
    public static string OfWeapon(int index, string value) => "Weapon " + index + " " + value;
}

/// <summary>
/// How a unit's values differ between the game's files and the files as a mod's rules make them: which of its values
/// changed, the unit as the game has it, and which of the mod's rules made each change.
/// </summary>
public sealed class UnitChange
{
    private readonly Dictionary<string, IReadOnlyList<RuleOfMod>> rulesByField;

    internal UnitChange(Unit? game, Dictionary<string, IReadOnlyList<RuleOfMod>> rulesByField, string? addedBy = null)
    {
        Game = game;
        this.rulesByField = rulesByField;
        AddedBy = addedBy;
    }

    /// <summary>The mod whose rule adds the unit; null for one of the game's, and for one the open mod adds in the Armory.</summary>
    public string? AddedBy { get; }

    /// <summary>The unit as the game has it; null for a unit the mod adds.</summary>
    public Unit? Game { get; }

    /// <summary>Whether the mod adds the unit (a clone, for one): every value it has is the mod's.</summary>
    public bool IsNew => Game is null;

    /// <summary>The values that changed.</summary>
    public IEnumerable<string> Fields => rulesByField.Keys;

    /// <summary>Whether a value changed (any value, for a unit the mod adds).</summary>
    public bool Changed(string field) => IsNew || rulesByField.ContainsKey(field);

    /// <summary>The rules that changed a value, each with its mod, as best the edit log shows it; empty when not known.</summary>
    public IReadOnlyList<RuleOfMod> RulesFor(string field) => rulesByField.GetValueOrDefault(field) ?? [];
}

/// <summary>A rule that changed a value, and the mod it is in: with mods running together, another mod's rule can change a value the Armory shows.</summary>
/// <param name="Mod">The mod's name.</param>
/// <param name="Rule">The rule's name.</param>
public sealed record RuleOfMod(string Mod, string Rule);

/// <summary>A division rules change.</summary>
/// <param name="IsNew">Whether they add it: the game has none of its descriptor.</param>
/// <param name="Rules">The rules, each with its mod, in the order they ran.</param>
public sealed record DivisionChange(bool IsNew, IReadOnlyList<RuleOfMod> Rules);

/// <summary>One edit a rule made, as its log gives it: the rule's name, where it changed, the property, and the rule's mod.</summary>
/// <param name="Rule">The rule's name.</param>
/// <param name="Descriptor">The descriptor changed, as the log names it: "Descriptor_Unit_X", or "Descriptor_Unit_X > TModule" inside it.</param>
/// <param name="Target">The property the rule changed.</param>
/// <param name="Mod">The rule's mod; empty when it is the mod the changes are compared for.</param>
public sealed partial record RuleEdit(string Rule, string Descriptor, string Target, string Mod = "")
{
    /// <summary>
    /// The edits of a run, from its log, each with its rule's name and the mod given; with the rules, one too for each more
    /// unit or division an Add rule's text has, as its log only names the first.
    /// </summary>
    public static IEnumerable<RuleEdit> From(RunResult result, string mod = "", IReadOnlyList<Rule?>? rules = null)
    {
        for (int rule = 0; rule < result.Stats.Count && rule < result.Logs.Count; rule++)
        {
            foreach (EditLogEntry entry in result.Logs[rule])
                yield return new RuleEdit(result.Stats[rule].Name, entry.Descriptor, entry.Target, mod);
            if (rule >= (rules?.Count ?? 0) || rules![rule] is not { Kind: "Add" } add || result.Stats[rule].Edits == 0) continue;
            foreach (Match declared in Declared().Matches((string?)add.Params?.GetValueOrDefault("Text") ?? ""))
                if (!result.Logs[rule].Any(entry => entry.Descriptor == declared.Groups[1].Value))
                    yield return new RuleEdit(result.Stats[rule].Name, declared.Groups[1].Value, "Add", mod);
        }
    }

    /// <summary>A unit or division declared: "export Descriptor_Unit_X is TEntityDescriptor".</summary>
    [GeneratedRegex(@"^[ \t]*(?:(?:export|public|private)[ \t]+)?(Descriptor_(?:Unit|Deck_Division)_\w+)[ \t]+is\b", RegexOptions.Multiline)]
    private static partial Regex Declared();

    /// <summary>The rule, with its mod: the mod given when the edit names none.</summary>
    public RuleOfMod Of(string modName) => new(Mod == "" ? modName : Mod, Rule);
}

/// <summary>
/// The units a mod's rules change, against the game's: for each unit whose values differ (or that the mod adds),
/// which values, and which rules.
/// </summary>
public sealed class UnitChanges
{
    private readonly Dictionary<string, UnitChange> byDescriptor;
    private readonly Dictionary<string, DivisionChange> divisions;

    private UnitChanges(string modName, Dictionary<string, UnitChange> byDescriptor, Dictionary<string, DivisionChange> divisions)
    {
        ModName = modName;
        this.byDescriptor = byDescriptor;
        this.divisions = divisions;
    }

    /// <summary>No changes: the open mod changes nothing the Armory shows.</summary>
    public static UnitChanges None { get; } = new("", [], []);

    /// <summary>The mod whose rules made the changes.</summary>
    public string ModName { get; }

    /// <summary>How many units changed or were added.</summary>
    public int Count => byDescriptor.Count;

    /// <summary>How a unit changed; null when it did not.</summary>
    public UnitChange? Of(Unit unit) => byDescriptor.GetValueOrDefault(unit.Descriptor);

    /// <summary>
    /// What the rules do to a division, by its name, as a unit's list of divisions has it; null when none touches it. A unit's
    /// divisions change in the divisions' own descriptors, so the rules are the division's, not the unit's.
    /// </summary>
    public DivisionChange? OfDivision(string name) => divisions.GetValueOrDefault(name);

    /// <summary>
    /// The same changes with the units the mod adds in the Armory (<see cref="ModUnit"/>), which no rule run made:
    /// every value of each is the mod's.
    /// </summary>
    /// <param name="modName">The mod's name, for the tooltips.</param>
    /// <param name="descriptors">The units added, by descriptor.</param>
    public UnitChanges WithAdded(string modName, IEnumerable<string> descriptors)
    {
        var all = new Dictionary<string, UnitChange>(byDescriptor, StringComparer.Ordinal);
        foreach (string descriptor in descriptors) all[descriptor] = new UnitChange(null, []);
        return new UnitChanges(modName, all, divisions);
    }

    /// <summary>
    /// The same changes with the open mod's changes to the game's units made in the Armory (<see cref="UnitEdit"/>),
    /// which no rule run made: a value the change gives is named as changed by its rule; a value the mod's other rules
    /// change keeps their names.
    /// </summary>
    /// <param name="modName">The mod's name, for the tooltips.</param>
    /// <param name="edited">Each unit changed: as the game has it, as it is shown, the fields the change gives and its rule's name.</param>
    public UnitChanges WithEdited(string modName, IEnumerable<(Unit Game, Unit Shown, IReadOnlyCollection<string> Fields, string Rule)> edited)
    {
        var all = new Dictionary<string, UnitChange>(byDescriptor, StringComparer.Ordinal);
        foreach ((Unit game, Unit shown, IReadOnlyCollection<string> fieldsGiven, string rule) in edited)
        {
            UnitChange? byOtherRules = all.GetValueOrDefault(shown.Descriptor);
            var rules = new Dictionary<string, IReadOnlyList<RuleOfMod>>(StringComparer.Ordinal);
            foreach (string field in FieldsChanged(game, shown))
                rules[field] = fieldsGiven.Contains(field) ? [new RuleOfMod(modName, rule)] : byOtherRules?.RulesFor(field) ?? [];
            if (rules.Count == 0) all.Remove(shown.Descriptor);
            else all[shown.Descriptor] = new UnitChange(game, rules);
        }
        return new UnitChanges(modName, all, divisions);
    }

    /// <summary>
    /// Compares the units as the mod makes them with the game's.
    /// </summary>
    /// <param name="modName">The mod's name, for the tooltips.</param>
    /// <param name="game">The units as the game has them.</param>
    /// <param name="changed">The same units read from the files as the mod's rules make them.</param>
    /// <param name="edits">The edits the rules made, to tell which rule changed what.</param>
    public static UnitChanges Between(string modName, UnitCatalog game, UnitCatalog changed, IReadOnlyList<RuleEdit> edits)
    {
        Dictionary<string, List<RuleEdit>> editsByDescriptor = ByDescriptor(edits);
        var gameUnits = new Dictionary<string, Unit>(StringComparer.Ordinal);
        foreach (Unit unit in game.Units) gameUnits.TryAdd(unit.Descriptor, unit);
        var found = new Dictionary<string, UnitChange>(StringComparer.Ordinal);
        var named = new RulesNamed(modName, edits);
        foreach (Unit unit in changed.Units)
        {
            if (!gameUnits.TryGetValue(unit.Descriptor, out Unit? before))
            {
                string? by = editsByDescriptor.GetValueOrDefault(unit.Descriptor)?[0].Mod;
                found[unit.Descriptor] = new UnitChange(null, [], string.IsNullOrEmpty(by) ? null : by);
                continue;
            }
            List<string> fields = FieldsChanged(before, unit);
            if (fields.Count == 0) continue;
            var rules = new Dictionary<string, IReadOnlyList<RuleOfMod>>(StringComparer.Ordinal);
            foreach (string field in fields) rules[field] = RulesThatChanged(named, unit, field, editsByDescriptor);
            found[unit.Descriptor] = new UnitChange(before, rules);
        }
        return new UnitChanges(modName, found, named.Divisions(game, changed));
    }

    /// <summary>The values that differ between the game's unit and the mod's.</summary>
    public static List<string> FieldsChanged(Unit game, Unit changed)
    {
        var fields = new List<string>();
        void Compare(string field, object? before, object? after)
        {
            if (!Equals(before, after)) fields.Add(field);
        }
        Compare(UnitField.Name, game.Name, changed.Name);
        Compare(UnitField.Nation, game.Nation, changed.Nation);
        Compare(UnitField.Role, game.Role, changed.Role);
        Compare(UnitField.Cost, game.Cost, changed.Cost);
        Compare(UnitField.Strength, game.Strength, changed.Strength);
        Compare(UnitField.Soldiers, game.Soldiers, changed.Soldiers);
        Compare(UnitField.FrontArmor, game.Armor.Front, changed.Armor.Front);
        Compare(UnitField.SideArmor, game.Armor.Sides, changed.Armor.Sides);
        Compare(UnitField.RearArmor, game.Armor.Rear, changed.Armor.Rear);
        Compare(UnitField.TopArmor, game.Armor.Top, changed.Armor.Top);
        Compare(UnitField.Speed, game.Speed, changed.Speed);
        Compare(UnitField.RoadSpeed, game.RoadSpeed, changed.RoadSpeed);
        Compare(UnitField.Optics, game.Optics, changed.Optics);
        Compare(UnitField.Vision, game.Vision, changed.Vision);
        Compare(UnitField.Stealth, game.Stealth, changed.Stealth);
        Compare(UnitField.Fuel, game.Fuel, changed.Fuel);
        Compare(UnitField.Autonomy, game.Autonomy, changed.Autonomy);
        Compare(UnitField.Supply, game.Supply, changed.Supply);
        Compare(UnitField.ForwardDeploy, game.ForwardDeploy, changed.ForwardDeploy);
        Compare(UnitField.Ecm, game.Ecm, changed.Ecm);
        Compare(UnitField.LongestRange, game.LongestRange, changed.LongestRange);
        Compare(UnitField.Weapons, game.Weapons.Count, changed.Weapons.Count);
        // lists are compared as their items joined, in order
        Compare(UnitField.Specialties, string.Join("\n", game.Specialties), string.Join("\n", changed.Specialties));
        Compare(UnitField.Divisions, string.Join("\n", game.Divisions), string.Join("\n", changed.Divisions));
        for (int index = 0; index < changed.Weapons.Count; index++)
        {
            UnitWeapon after = changed.Weapons[index];
            UnitWeapon? before = index < game.Weapons.Count ? game.Weapons[index] : null;
            Compare(UnitField.OfWeapon(index, UnitField.WeaponName), before?.Name, after.Name);
            Compare(UnitField.OfWeapon(index, UnitField.WeaponCount), before?.Count, after.Count);
            Compare(UnitField.OfWeapon(index, UnitField.WeaponRange), before?.Range, after.Range);
            Compare(UnitField.OfWeapon(index, UnitField.WeaponDamage), before?.Damage, after.Damage);
            Compare(UnitField.OfWeapon(index, UnitField.WeaponSuppression), before?.Suppression, after.Suppression);
            Compare(UnitField.OfWeapon(index, UnitField.WeaponSalvo), before?.SalvoSeconds, after.SalvoSeconds);
        }
        return fields;
    }

    /// <summary>
    /// The rules that changed a value: those whose edits are in the descriptors the value comes from (the unit's own,
    /// or for a weapon its ammunition and the unit's weapon set). Where some of those edits are to the properties the
    /// value is read from, only their rules are named.
    /// </summary>
    private static IReadOnlyList<RuleOfMod> RulesThatChanged(RulesNamed named, Unit unit, string field, Dictionary<string, List<RuleEdit>> editsByDescriptor)
    {
        // a unit's divisions change in the divisions' own descriptors (UnitChanges.OfDivision)
        if (field == UnitField.Divisions) return [];
        List<RuleEdit> inThem = [.. DescriptorsOf(unit, field).Distinct(StringComparer.Ordinal).SelectMany(descriptor => editsByDescriptor.GetValueOrDefault(descriptor) ?? [])];
        return named.Of(Narrowed(inThem, PropertiesOf(field, unit)));
    }

    /// <summary>Where some of the edits are to the properties a value is read from, only those; else all of them.</summary>
    private static List<RuleEdit> Narrowed(List<RuleEdit> inThem, string[] properties)
    {
        List<RuleEdit> toProperties = inThem.Where(edit => properties.Contains(LastPart(edit.Target), StringComparer.Ordinal)).ToList();
        return toProperties.Count > 0 ? toProperties : inThem;
    }

    /// <summary>
    /// The rules named for the changes of one comparison. Tuned for memory: each rule is one <see cref="RuleOfMod"/>
    /// shared by every value it changed, and the rules that changed the divisions are kept once for each division, not for
    /// each unit. A mod changing thousands of divisions' descriptors (WARNO ACTUAL) gave each of some 3,000 units its own
    /// list of those thousands of rules: 18 million names, about 750 MB. Keep it that way when tidying.
    /// </summary>
    private sealed class RulesNamed(string modName, IReadOnlyList<RuleEdit> edits)
    {
        private readonly Dictionary<(string Mod, string Rule), RuleOfMod> rules = [];

        /// <summary>The rules of these edits, each once, in the order the edits were made.</summary>
        public IReadOnlyList<RuleOfMod> Of(IEnumerable<RuleEdit> made)
        {
            var named = new List<RuleOfMod>();
            var seen = new HashSet<RuleOfMod>(ReferenceEqualityComparer.Instance);
            foreach (RuleEdit edit in made)
            {
                string mod = edit.Mod == "" ? modName : edit.Mod;
                if (!rules.TryGetValue((mod, edit.Rule), out RuleOfMod? rule)) rules[(mod, edit.Rule)] = rule = new RuleOfMod(mod, edit.Rule);
                if (seen.Add(rule)) named.Add(rule);
            }
            return named;
        }

        /// <summary>The divisions the rules changed or added, by name, each with the rules that did: those on its descriptor, and on its rule in DivisionRules.ndf.</summary>
        public Dictionary<string, DivisionChange> Divisions(UnitCatalog game, UnitCatalog changed)
        {
            const string ofRule = "_Rule";
            var its = new Dictionary<string, List<RuleEdit>>(StringComparer.Ordinal);
            foreach ((string descriptor, List<RuleEdit> made) in ByDescriptor([.. edits.Where(edit => edit.Descriptor.StartsWith("Descriptor_Deck_", StringComparison.Ordinal))]))
            {
                string division = descriptor.EndsWith(ofRule, StringComparison.OrdinalIgnoreCase) ? descriptor[..^ofRule.Length] : descriptor;
                if (its.TryGetValue(division, out List<RuleEdit>? more)) more.AddRange(made);
                else its[division] = made;
            }
            HashSet<string> had = [.. game.Divisions.Select(division => division.Descriptor)];
            var found = new Dictionary<string, DivisionChange>(StringComparer.Ordinal);
            foreach (Divisions.Division division in changed.Divisions)
                if (its.TryGetValue(division.Descriptor, out List<RuleEdit>? made)) found.TryAdd(division.Name, new DivisionChange(!had.Contains(division.Descriptor), Of(made)));
            return found;
        }
    }

    /// <summary>
    /// The edits by the descriptor they are in ("Descriptor_Unit_X > TModule" is in Descriptor_Unit_X), each
    /// descriptor's in the order they were made, so each unit's (or weapon's) are found at once among the thousands a
    /// mod can make.
    /// </summary>
    internal static Dictionary<string, List<RuleEdit>> ByDescriptor(IReadOnlyList<RuleEdit> edits)
    {
        var byDescriptor = new Dictionary<string, List<RuleEdit>>(StringComparer.Ordinal);
        foreach (RuleEdit edit in edits)
        {
            int inside = edit.Descriptor.IndexOf(" > ", StringComparison.Ordinal);
            string descriptor = inside < 0 ? edit.Descriptor : edit.Descriptor[..inside];
            if (!byDescriptor.TryGetValue(descriptor, out List<RuleEdit>? list)) byDescriptor[descriptor] = list = [];
            list.Add(edit);
        }
        return byDescriptor;
    }

    /// <summary>The descriptors a value comes from.</summary>
    private static List<string> DescriptorsOf(Unit unit, string field)
    {
        var descriptors = new List<string> { unit.Descriptor };
        bool isAboutWeapons = field.StartsWith("Weapon", StringComparison.Ordinal) || field == UnitField.LongestRange;
        if (!isAboutWeapons) return descriptors;
        if (unit.WeaponSet is not null) descriptors.Add(unit.WeaponSet);
        foreach (UnitWeapon weapon in unit.Weapons)
        {
            descriptors.Add(weapon.Ammunition);
            if (weapon.Missile is not null) descriptors.Add(weapon.Missile);
        }
        return descriptors;
    }

    /// <summary>
    /// The property of a game's files a value is in, as the Armory's panes show it under the value's name: the
    /// game's own name for it (Steel Division 2's "Maxspeed" for the speed); null for a value with none.
    /// </summary>
    /// <param name="unit">The unit whose value it is, as a plane's speed is in another property than a land unit's.</param>
    public static string? FileNameOf(string field, Game.GameTitle game, Unit? unit = null)
    {
        bool isSteelDivision = game == Game.GameTitle.SteelDivision2;
        if (IsSpeedInFlight(field, unit)) return isSteelDivision ? SteelDivisionFlightSpeed : WarnoFlightSpeed;
        return (isSteelDivision ? SteelDivisionPropertiesOf(field) : WarnoPropertiesOf(field)).FirstOrDefault();
    }

    /// <summary>The properties of the game's files a unit's value is read from or written to, in either game (see <see cref="UnitReader"/>).</summary>
    private static string[] PropertiesOf(string field, Unit? unit) =>
        IsSpeedInFlight(field, unit) ? [WarnoFlightSpeed, SteelDivisionFlightSpeed] : [.. WarnoPropertiesOf(field), .. SteelDivisionPropertiesOf(field)];

    /// <summary>What a plane flies at, in each game: the one property its speed is read from.</summary>
    private const string WarnoFlightSpeed = "SpeedInKmph", SteelDivisionFlightSpeed = "Speed";

    private static bool IsSpeedInFlight(string field, Unit? unit) => field == UnitField.Speed && unit is { SpeedIsInFlight: true };

    /// <summary>WARNO's properties a value is in, the one shown first.</summary>
    private static string[] WarnoPropertiesOf(string field) => field switch
    {
        UnitField.Name => ["NameToken"],
        UnitField.Nation => ["MotherCountry", "Coalition"],
        UnitField.Role => ["UnitRole"],
        UnitField.Cost => ["ProductionRessourcesNeeded", "Resource_CommandPoints"],
        UnitField.Strength => ["MaxPhysicalDamages"],
        UnitField.Soldiers => ["SoldierCount"],
        UnitField.FrontArmor => ["ResistanceFront", "Index"],
        UnitField.SideArmor => ["ResistanceSides", "Index"],
        UnitField.RearArmor => ["ResistanceRear", "Index"],
        UnitField.TopArmor => ["ResistanceTop", "Index"],
        UnitField.Speed => ["MaxSpeedInKmph"],
        UnitField.RoadSpeed => ["DisplayRoadSpeedInKmph", "SpeedBonusFactorOnRoad"],
        UnitField.Optics => ["OpticalStrengths"],
        UnitField.Vision => ["VisionRangesGRU"],
        UnitField.Stealth => ["UnitConcealmentBonus"],
        UnitField.Fuel => ["FuelCapacity"],
        UnitField.Autonomy => ["FuelMoveDuration"],
        UnitField.Supply => ["SupplyCapacity"],
        UnitField.ForwardDeploy => ["DeploymentShiftGRU"],
        UnitField.Ecm => ["HitRollECM"],
        UnitField.Specialties => ["SpecialtiesList"],
        _ => [],
    };

    /// <summary>
    /// Steel Division 2's properties a value is in, the one shown first: those <see cref="UnitChangeRules"/> writes,
    /// such as the copy of the strength the HUD shows (MaxHPForHUD).
    /// </summary>
    private static string[] SteelDivisionPropertiesOf(string field) => field switch
    {
        UnitField.Name => ["NameToken", "UnitName"],
        UnitField.Nation => ["MotherCountry", "Nationalite", "CountryTexture"],
        UnitField.Role => ["TypeSpecificToken"],
        UnitField.Cost => ["ProductionRessourcesNeeded", "~/Resource_CommandPoints"],
        UnitField.Strength => ["MaxDamages", "MaxHPForHUD"],
        UnitField.FrontArmor => ["ArmorDescriptorFront", "PlatingValue"],
        UnitField.SideArmor => ["ArmorDescriptorSides"],
        UnitField.RearArmor => ["ArmorDescriptorRear"],
        UnitField.TopArmor => ["ArmorDescriptorTop"],
        UnitField.Speed => ["Maxspeed", "VitesseCombat"],
        UnitField.RoadSpeed => ["RealRoadSpeed", "SpeedBonusOnRoad"],
        UnitField.Optics => ["OpticalStrength"],
        UnitField.Vision => ["PorteeVision"],
        UnitField.Stealth => ["UnitConcealmentBonus"],
        UnitField.Fuel => ["FuelCapacity"],
        UnitField.Autonomy => ["FuelMoveDuration"],
        UnitField.Ecm => ["HitRollECM"],
        UnitField.Specialties => ["SpecialtiesList"],
        _ => [],
    };

    /// <summary>The last part of a target path ("A > B" gives "B"), or the target itself.</summary>
    private static string LastPart(string target)
    {
        int at = target.LastIndexOf(ActionApplier.PathSeparator, StringComparison.Ordinal);
        return at < 0 ? target : target[(at + ActionApplier.PathSeparator.Length)..];
    }
}
