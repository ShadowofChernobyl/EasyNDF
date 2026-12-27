using System.Globalization;
using EasyNdf.Engine.Ndf;

namespace EasyNdf.Engine.Editing;

/// <summary>What is wrong with a value the File Editor marks.</summary>
public enum ValueProblemKind
{
    /// <summary>A value of the wrong kind: 1.5 in an int, 1 in a boolean, text in a float.</summary>
    WrongKind,

    /// <summary>A choice its list doesn't have: EProjectileType/NotAChoice.</summary>
    NoSuchChoice,

    /// <summary>A number outside a limit that stops mod generation.</summary>
    OutsideLimit,

    /// <summary>A name set a second time in the same object.</summary>
    WrittenTwice,

    /// <summary>A number on the wrong side of another value of the same object: a minimum range above the maximum.</summary>
    BrokenComparison,

    /// <summary>A warning, not an error: a negative number in a whole number of 0 or more, which becomes a very large one.</summary>
    NegativeInZeroOrMore,

    /// <summary>A weapon set (TWeaponManagerModuleDescriptor) whose Salves holds no ammo box. WARNO v210942 on refuses it.</summary>
    NoAmmoBox,

    /// <summary>An ammo box of Salves with 0 salvos or fewer. WARNO v210942 on refuses it.</summary>
    EmptyAmmoBox,

    /// <summary>
    /// A veterancy level of NumberOfUnitInPackXPMultiplier that is offered but gives the card no unit: NumberOfUnitInPack
    /// times it rounds to 0. WARNO v210942 on refuses it; 0 leaves the level out.
    /// </summary>
    EmptyPack,

    /// <summary>
    /// A mounted weapon (TMountedWeaponDescriptor) with no Name, in a file whose mounted weapons carry their names: from
    /// WARNO v210942 on a weapon's name is its mounted weapon's, not its ammunition's, and the game refuses one without.
    /// </summary>
    MountWithoutName,

    /// <summary>
    /// An ammunition's ImpactHappening that MimeticImpactMapping.ndf does not map, letter case and all: mod generation
    /// works, but the game crashes when the ammunition is fired ("requested and missing in Mimetic World Descriptor").
    /// </summary>
    NoSuchImpact,

    /// <summary>
    /// A value mod generation can't do without, left out or set to nil ("Property 'LobbyFullSound' must be defined"), as
    /// a test confirmed; for some, only while another value of the object is True.
    /// </summary>
    MissingValue,

    /// <summary>
    /// An object of an older or other form of a class the game's files use, such as TUIResourceTexture_Common, which
    /// WARNO renamed TUIResourceTexture: mod generation stops on it ("Unknown class"). Only Export's check finds it, from
    /// the classes of the game's own files; Value is the game's class.
    /// </summary>
    UnknownClass,

    /// <summary>
    /// A number for deck codes given to two names in one MAP of DeckSerializer.ndf (TDeckSerializerEntries): two
    /// divisions, or two units, with one number. The game refuses it ("Division ID '391' conflict in DeckSerializer").
    /// It comes about when a mod's division or unit keeps the number it was made with and a game update, or another
    /// mod, gives that number to its own. Name is the MAP, Value the number, OtherValue the name that has it first and
    /// Key the one marked.
    /// </summary>
    NumberGivenTwice,

    /// <summary>
    /// A bare word given to a name that takes a number or True/False, which no file read declares: "HeightInMeters =
    /// abc". A warning, as the word may be declared in a file not read. Expected is the kind the name takes.
    /// </summary>
    UnknownName,

    /// <summary>
    /// A number that must be 0 while a True/False of the same object is False, or above 0 while it is True, as tests and
    /// mods showed: NbSalvosShootOnPosition with CanShootOnPosition ("failed condition 'FNbSalvosShootOnPosition == 0'").
    /// OtherValue is the True/False's name, Key what it is written as.
    /// </summary>
    BrokenWhileFlag,

    /// <summary>A key given twice in a MAP ("Duplicated key 'squad_EZ_…'"). Name is the MAP, Value the key.</summary>
    KeyGivenTwice,

    /// <summary>
    /// A weapon firing from an ammo box its loadout does not have (AmmoBoxIndex, from 0, against the boxes of Salves).
    /// Index is the box, OtherValue how many there are.
    /// </summary>
    NoSuchAmmoBox,

    // ---- a turret of a loadout: Index is its number, its YulBoneOrdinal ----

    /// <summary>A fixed turret (TTurretUnitDescriptor) set on another (MasterTurretYulBoneOrdinal).</summary>
    FixedTurretOnAnother,

    /// <summary>A turret set on one its loadout does not have (MasterTurretYulBoneOrdinal). Value is that one's number.</summary>
    NoSuchMasterTurret,

    /// <summary>A turret set on one that is set on another itself. Value is that one's number.</summary>
    MasterTurretOnAnother,

    /// <summary>A turret without its name (Tag).</summary>
    TurretWithoutTag,

    /// <summary>A turret with a weapon without ammunition beside one that has some.</summary>
    MixedAmmunition,

    /// <summary>A turret without ammunition set on another.</summary>
    DryTurretOnAnother,

    /// <summary>A loadout with weapons, none of which has ammunition.</summary>
    NoAmmunition,

    /// <summary>One thing given twice in an array that takes each once: an ability, or a division's unit. Value is the thing.</summary>
    ItemGivenTwice,

    /// <summary>A nil in an array that takes none.</summary>
    EmptyItem,

    /// <summary>A text key that is none: longer than 10 characters, or with one that is no letter, digit or _.</summary>
    BadTextKey,

    /// <summary>A number that must be a multiple of another (OtherValue).</summary>
    NotAMultiple,

    /// <summary>A number that must be 0, or OtherValue at least.</summary>
    TooSmall,
}

/// <summary>A value the File Editor marks, and what is wrong with it.</summary>
/// <param name="Position">Where the value starts in the text.</param>
/// <param name="Length">How many characters the value takes.</param>
/// <param name="Kind">What is wrong.</param>
/// <param name="Name">The name the value is given to: "ShotsCountPerSalvo".</param>
/// <param name="Value">The value as written: "1.5".</param>
public sealed record ValueProblem(int Position, int Length, ValueProblemKind Kind, string Name, string Value)
{
    /// <summary>For <see cref="ValueProblemKind.WrongKind"/>: the kind the name takes, "int", "float" or "boolean".</summary>
    public string Expected { get; init; } = "";

    /// <summary>For <see cref="ValueProblemKind.WrongKind"/>: the kind the value is, "int", "float", "string" or "boolean".</summary>
    public string Found { get; init; } = "";

    /// <summary>For <see cref="ValueProblemKind.NoSuchChoice"/>: the choices it has, as written.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>For <see cref="ValueProblemKind.OutsideLimit"/>: what the value must be, in words.</summary>
    public IReadOnlyList<string> Rules { get; init; } = [];

    /// <summary>For <see cref="ValueProblemKind.WrittenTwice"/>: where the name's first value starts.</summary>
    public int FirstPosition { get; init; }

    /// <summary>For <see cref="ValueProblemKind.BrokenComparison"/>: the comparison broken, and the other value as written.</summary>
    public ValueComparison? Comparison { get; init; }

    /// <summary>For <see cref="ValueProblemKind.BrokenComparison"/>: the other value as written: "1925". For <see cref="ValueProblemKind.EmptyPack"/>: NumberOfUnitInPack.</summary>
    public string OtherValue { get; init; } = "";

    /// <summary>For <see cref="ValueProblemKind.EmptyAmmoBox"/> and <see cref="ValueProblemKind.EmptyPack"/>: the place in the array, from 0. For a loadout's turret, its number.</summary>
    public int Index { get; init; }

    /// <summary>For <see cref="ValueProblemKind.NumberGivenTwice"/>: the name the marked number is given to; <see cref="OtherValue"/> has it first.</summary>
    public string Key { get; init; } = "";

    /// <summary>Whether this is a warning (mod generation works) rather than an error (it fails).</summary>
    public bool IsWarning => Kind is ValueProblemKind.NegativeInZeroOrMore or ValueProblemKind.UnknownName;

    /// <summary>Whether this error lets mod generation work but crashes the game in play.</summary>
    public bool CrashesGame => Kind == ValueProblemKind.NoSuchImpact;
}

/// <summary>
/// The File Editor's value check: in every object of a type the <see cref="ValueGuide"/> knows, each value whose type
/// is certain is checked against its kind (an int, a float, a boolean), its choices (when the list is complete), and
/// the limits tests showed stop mod generation; a name set twice in one object is marked too, and, given the names
/// MimeticImpactMapping.ndf maps, an ammunition's ImpactHappening it doesn't. References, constants and calculations are
/// never marked, as they can't be judged from the text.
/// </summary>
public static partial class ValueChecker
{
    /// <summary>The most problems listed, as for the syntax check.</summary>
    public const int MostProblems = NdfChecker.MostProblems * 10;

    /// <summary>The problems in a read text, in the order of the text; <paramref name="shift"/> is added to every position.</summary>
    /// <param name="mountsNamed">
    /// Whether the file the text is from gives its mounted weapons their names (<see cref="NamesMountedWeapons"/>), so a
    /// mounted weapon without one is marked; an older file's have none, which is right for it.
    /// </param>
    /// <param name="impacts">The impact names the file's MimeticImpactMapping.ndf maps; null checks no ImpactHappening.</param>
    /// <param name="isDeclared">
    /// Whether a word is a name some file declares; given, a bare word in a number or True/False that isn't is marked
    /// (<see cref="ValueProblemKind.UnknownName"/>). Null marks no word.
    /// </param>
    public static List<ValueProblem> Check(NdfDocument document, ValueGuide guide, int shift = 0, bool mountsNamed = false, IReadOnlySet<string>? impacts = null,
        Func<string, bool>? isDeclared = null)
    {
        var problems = new List<ValueProblem>();
        var context = new CheckContext(guide, shift, mountsNamed, impacts, isDeclared);
        foreach (Declaration declaration in document.Declarations)
        {
            CheckValue(declaration.Value, context, problems, declaration.Name);
            if (problems.Count >= MostProblems) break;
        }
        problems.Sort((a, b) => a.Position.CompareTo(b.Position));
        return problems;
    }

    /// <summary>
    /// Whether a text's mounted weapons (TMountedWeaponDescriptor) carry their names, as WARNO's files do from v210942 on:
    /// one of the first few has a Name. Before v210942 the names were the ammunition's, and no mounted weapon had one.
    /// </summary>
    public static bool NamesMountedWeapons(string text)
    {
        int looked = 0;
        for (int at = text.IndexOf("TMountedWeaponDescriptor", StringComparison.Ordinal); at >= 0 && looked < 20;
             at = text.IndexOf("TMountedWeaponDescriptor", at + 1, StringComparison.Ordinal), looked++)
        {
            int next = text.IndexOf("TMountedWeaponDescriptor", at + 1, StringComparison.Ordinal);
            int end = next < 0 ? Math.Min(text.Length, at + 3000) : Math.Min(next, at + 3000);
            if (MountName().IsMatch(text.AsSpan(at, end - at))) return true;
        }
        return false;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\n\s*Name\s*=")]
    private static partial System.Text.RegularExpressions.Regex MountName();

    /// <summary>
    /// Checks a text one declaration at a time, so a large file never has all its values read at once; a declaration
    /// with a syntax problem is left to the syntax check. <paramref name="shift"/> is added to every position, for a
    /// stretch of a larger text.
    /// </summary>
    /// <param name="impacts">The impact names the file's MimeticImpactMapping.ndf maps; null checks no ImpactHappening.</param>
    /// <param name="isDeclared">Whether a word is a name some file declares; null marks no word (<see cref="ValueProblemKind.UnknownName"/>).</param>
    public static List<ValueProblem> Check(string text, ValueGuide guide, int shift = 0, IReadOnlySet<string>? impacts = null, Func<string, bool>? isDeclared = null)
    {
        var problems = new List<ValueProblem>();
        bool mountsNamed = NamesMountedWeapons(text);
        foreach ((int start, int end) in NdfChecker.DeclarationStretches(text))
        {
            try { problems.AddRange(Check(Parser.Parse(text[start..end]), guide, start + shift, mountsNamed, impacts, isDeclared)); }
            catch (NdfParseException) { }
            if (problems.Count >= MostProblems) break;
        }
        return problems;
    }

    /// <summary>
    /// What is wrong with one value given to a name in a type, as <see cref="Check(NdfDocument, ValueGuide, int, bool)"/>
    /// would mark it (a name set twice aside); null when nothing is, or when it can't be judged. Suggestions use it so
    /// they offer nothing the check would mark.
    /// </summary>
    public static ValueProblem? ProblemWith(string type, string name, string value, ValueGuide guide)
    {
        if (guide.Find(type, name) is not { IsTypeCertain: true } info) return null;
        return ProblemWith(info, name, ScalarOf(value.Trim()), 0, value.Trim().Length);
    }

    // ---- walking the values ----

    /// <summary>What a check goes by, the same for every value of a text.</summary>
    /// <param name="Guide">The values' types and limits.</param>
    /// <param name="Shift">What is added to every position.</param>
    /// <param name="MountsNamed">Whether the file gives its mounted weapons their names (<see cref="NamesMountedWeapons"/>).</param>
    /// <param name="Impacts">The impact names the file's MimeticImpactMapping.ndf maps; null checks no ImpactHappening.</param>
    /// <param name="IsDeclared">Whether a word is a name some file declares; null marks no word.</param>
    private sealed record CheckContext(ValueGuide Guide, int Shift, bool MountsNamed, IReadOnlySet<string>? Impacts, Func<string, bool>? IsDeclared = null);

    /// <summary>Checks a value and every value inside it.</summary>
    /// <param name="name">The name it is given to, or declared by.</param>
    private static void CheckValue(NdfValue value, CheckContext context, List<ValueProblem> problems, string name = "")
    {
        switch (value)
        {
            case ObjectValue item:
                CheckObject(item, context, problems);
                break;
            case ListValue list:
                if (list.TypeName == "MAP") CheckKeysGivenOnce(name, list, context.Shift, problems);
                foreach (NdfValue entry in list.Items) CheckValue(entry, context, problems, name);
                break;
            case PairValue pair:
                CheckValue(pair.First, context, problems);
                CheckValue(pair.Second, context, problems);
                break;
            case AssignValue assign:
                CheckValue(assign.Value, context, problems, assign.Name);
                break;
        }
    }

    /// <summary>
    /// Checks an object's values against its type's names, then the objects inside them. A name set twice is marked in
    /// any object, as mod generation fails on it whatever the type.
    /// </summary>
    private static void CheckObject(ObjectValue item, CheckContext context, List<ValueProblem> problems)
    {
        (ValueGuide guide, int shift) = (context.Guide, context.Shift);
        var firstSet = new Dictionary<string, NdfValue>(StringComparer.Ordinal);
        var marked = new HashSet<NdfValue>();
        foreach (Property property in item.Properties)
        {
            if (property.IsMemberDeclaration) continue;
            NdfValue value = property.Value;
            if (value.Start is int start && value.End is int end)
            {
                ValueProblem? problem = null;
                if (firstSet.TryGetValue(property.Name, out NdfValue? first) && first.Start is int firstStart)
                    problem = new ValueProblem(start + shift, end - start, ValueProblemKind.WrittenTwice, property.Name, "") { FirstPosition = firstStart + shift };
                else if (value is ScalarValue scalar && guide.Find(item.TypeName, property.Name) is { IsTypeCertain: true } info)
                    problem = ProblemWith(info, property.Name, scalar, start + shift, end - start) ?? UnknownWord(info, property.Name, scalar, start + shift, end - start, context.IsDeclared);
                if (problem is null && IsUnmappedImpact(item.TypeName, property.Name, value, context.Impacts))
                    problem = new ValueProblem(start + shift, end - start, ValueProblemKind.NoSuchImpact, property.Name, ((ScalarValue)value).Text);
                if (problem is not null)
                {
                    problems.Add(problem);
                    marked.Add(value);
                }
            }
            firstSet.TryAdd(property.Name, value);
            CheckValue(value, context, problems, property.Name);
        }
        CheckComparisons(item.TypeName, firstSet, marked, guide, shift, problems);
        CheckArrays(item.TypeName, firstSet, guide, shift, problems);
        CheckNumbersGivenOnce(item.TypeName, firstSet, shift, problems);
        CheckItemsGivenOnce(item.TypeName, firstSet, shift, problems);
        CheckLoadout(item, firstSet, shift, problems);
        CheckSupply(item.TypeName, firstSet, marked, shift, problems);
        CheckWhileFlags(item.TypeName, firstSet, marked, shift, problems);
        // WARNO v210942 on: a mounted weapon carries its weapon's name, and the game refuses one without ("Property
        // 'Name' must be defined"); marked on its type name, where its other values were written in the older way
        if (context.MountsNamed && item.TypeName == "TMountedWeaponDescriptor" && !firstSet.ContainsKey("Name") && item.Start is int at)
            problems.Add(new ValueProblem(at + shift, Math.Max(1, item.SourceTypeNameLength), ValueProblemKind.MountWithoutName, "Name", ""));
        CheckRequired(item, firstSet, guide, shift, problems);
    }

    /// <summary>The type of DeckSerializer.ndf's one object: every MAP in it gives names their numbers for deck codes.</summary>
    private const string DeckSerializerType = "TDeckSerializerEntries";

    /// <summary>
    /// DeckSerializer.ndf's numbers for deck codes: in each of its MAPs (the divisions', the units', and any the game
    /// adds later, as none is named here), a number is given to one name only. Each number given again is marked, with
    /// the name that had it first. No number, name or MAP is known beforehand: whatever the file holds is compared.
    /// </summary>
    private static void CheckNumbersGivenOnce(string type, Dictionary<string, NdfValue> firstSet, int shift, List<ValueProblem> problems)
    {
        if (type != DeckSerializerType) return;
        foreach ((string name, NdfValue value) in firstSet)
        {
            if (value is not ListValue map) continue;
            var firstWith = new Dictionary<double, string>();
            foreach (NdfValue entry in map.Items)
            {
                if (entry is not PairValue { First: ScalarValue key, Second: ScalarValue { Kind: ScalarKind.Number } number } || !TryReadNumber(number.Text, out double given)) continue;
                if (!firstWith.TryGetValue(given, out string? first)) firstWith[given] = key.Text;
                else if (number.Start is int start && number.End is int end)
                    problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.NumberGivenTwice, name, number.Text) { OtherValue = first, Key = key.Text });
            }
        }
    }

    /// <summary>Each key of a MAP given a second time, marked where it is given again: the game takes each once ("Duplicated key").</summary>
    private static void CheckKeysGivenOnce(string name, ListValue map, int shift, List<ValueProblem> problems)
    {
        // most have a few keys: a set is made only for more
        HashSet<string>? seen = map.Items.Count > 8 ? new HashSet<string>(map.Items.Count, StringComparer.Ordinal) : null;
        for (int at = 0; at < map.Items.Count; at++)
        {
            if (map.Items[at] is not PairValue { First: ScalarValue key }) continue;
            string given = WithoutQuotes(key.Text);
            bool again = false;
            if (seen is not null) again = !seen.Add(given);
            else for (int before = 0; before < at && !again; before++) again = map.Items[before] is PairValue { First: ScalarValue first } && WithoutQuotes(first.Text) == given;
            if (again && key.Start is int start && key.End is int end) problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.KeyGivenTwice, name, key.Text));
        }
    }

    private static string WithoutQuotes(string text) => text.Length >= 2 && text[0] is '\'' or '"' ? text[1..^1] : text;

    /// <summary>The arrays that take each thing once, by their object's type and name: a unit's abilities, a division's units (by their UnitDescriptor).</summary>
    private static readonly (string Type, string Name, string? By)[] ArraysWithOneOfEach =
        [("TCapaciteModuleDescriptor", "DefaultSkillList", null), ("TDeckDivisionRule", "UnitRuleList", "UnitDescriptor")];

    /// <summary>Checks <see cref="ArraysWithOneOfEach"/>: a thing given again is marked, and a nil.</summary>
    private static void CheckItemsGivenOnce(string type, Dictionary<string, NdfValue> firstSet, int shift, List<ValueProblem> problems)
    {
        foreach ((string owner, string name, string? by) in ArraysWithOneOfEach)
        {
            if (owner != type || !firstSet.TryGetValue(name, out NdfValue? value) || value is not ListValue list) continue;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (NdfValue item in list.Items)
            {
                if ((by is null ? item : (item as ObjectValue)?.Properties.Find(property => property.Name == by)?.Value) is not ScalarValue thing || thing.Start is not int start || thing.End is not int end) continue;
                if (thing.Kind == ScalarKind.Nil) problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.EmptyItem, name, "nil"));
                else if (!seen.Add(LastPart(thing.Text))) problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.ItemGivenTwice, name, LastPart(thing.Text)));
            }
        }
    }

    private static string LastPart(string reference) => reference[(reference.LastIndexOf('/') + 1)..];

    /// <summary>
    /// A loadout (TWeaponManagerModuleDescriptor) as a whole, which none of its values shows: its weapons fire from ammo
    /// boxes it has, its turrets carry names (Tag) and are set only on turrets it has that turn on their own, a fixed one
    /// on none; and each weapon has its ammunition and the look of its fire (EffectTag). A turret may have weapons without
    /// ammunition only when none has any, none has a value that goes with it, it is set on no other, and another turret
    /// has some.
    /// </summary>
    private static void CheckLoadout(ObjectValue loadout, Dictionary<string, NdfValue> firstSet, int shift, List<ValueProblem> problems)
    {
        if (loadout.TypeName != "TWeaponManagerModuleDescriptor") return;
        List<ObjectValue> turrets = firstSet.TryGetValue("TurretDescriptorList", out NdfValue? list) && list is ListValue each ? [.. each.Items.OfType<ObjectValue>()] : [];
        // left out, or written in another way: not judged; an empty one has no weapon at all
        if (list is ListValue { Items.Count: 0 }) { Mark(ValueProblemKind.MissingValue, loadout, "TurretDescriptorList", list); return; }
        int? boxes = firstSet.TryGetValue("Salves", out NdfValue? salves) && salves is ListValue { Items.Count: > 0 } all ? all.Items.Count : null;
        // on the empty value written, or else on the name of the object it is missing from
        void Mark(ValueProblemKind kind, ObjectValue owner, string name, NdfValue? written, int turret = 0)
        {
            if (written is { Start: int from, End: int to }) problems.Add(new ValueProblem(from + shift, to - from, kind, name, "nil") { Index = turret });
            else if (owner.Start is int at) problems.Add(new ValueProblem(at + shift, Math.Max(1, owner.SourceTypeNameLength), kind, name, "") { Index = turret });
        }
        static NdfValue? Of(ObjectValue owner, string name) => owner.Properties.Find(property => property.Name == name && !property.IsMemberDeclaration)?.Value;
        static bool IsNothing(NdfValue? value) => value is null or ScalarValue { Kind: ScalarKind.Nil } or ScalarValue { Text: "''" or "\"\"" } or ListValue { Items.Count: 0 };
        static int Ordinal(ObjectValue turret, string name) => NumberOf(Of(turret, name) ?? turret) is double number and > 0 ? (int)number : 0;
        static int Master(ObjectValue turret) => Ordinal(turret, MasterTurret);
        List<List<ObjectValue>> weapons = [.. turrets.Select(turret => (Of(turret, "MountedWeaponDescriptorList") as ListValue)?.Items.OfType<ObjectValue>().Where(weapon => weapon.TypeName == "TMountedWeaponDescriptor").ToList() ?? [])];
        bool anyFires = weapons.Any(mounted => mounted.Any(weapon => !IsNothing(Of(weapon, "Ammunition"))));
        // none has any: said once
        if (!anyFires && weapons.SelectMany(mounted => mounted).FirstOrDefault() is ObjectValue first) Mark(ValueProblemKind.NoAmmunition, first, "Ammunition", Of(first, "Ammunition"));
        for (int at = 0; at < turrets.Count; at++)
        {
            ObjectValue turret = turrets[at];
            int turretNumber = Ordinal(turret, "YulBoneOrdinal") is > 0 and int own ? own : at + 1;
            if (turret.TypeName is "TTurretUnitDescriptor" or "TTurretTwoAxisDescriptor" && IsNothing(Of(turret, "Tag"))) Mark(ValueProblemKind.TurretWithoutTag, turret, "Tag", Of(turret, "Tag"), turretNumber);
            if (Master(turret) is > 0 and int master && Of(turret, MasterTurret) is ScalarValue { Start: int from, End: int to } set)
            {
                List<ObjectValue> masters = [.. turrets.Where(other => Ordinal(other, "YulBoneOrdinal") == master)];
                ValueProblemKind? wrong = turret.TypeName == "TTurretUnitDescriptor" ? ValueProblemKind.FixedTurretOnAnother
                    : masters.Count == 0 ? ValueProblemKind.NoSuchMasterTurret : masters.Exists(other => Master(other) > 0) ? ValueProblemKind.MasterTurretOnAnother : null;
                if (wrong is ValueProblemKind kind) problems.Add(new ValueProblem(from + shift, to - from, kind, MasterTurret, set.Text) { Index = turretNumber });
            }
            List<ObjectValue> dry = weapons[at].FindAll(weapon => IsNothing(Of(weapon, "Ammunition")));
            if (anyFires)
                foreach (ObjectValue weapon in dry)
                {
                    // a value that goes only with ammunition asks for it even where the turret may do without
                    ValueProblemKind? wrong = dry.Count < weapons[at].Count ? ValueProblemKind.MixedAmmunition : Master(turret) > 0 ? ValueProblemKind.DryTurretOnAnother
                        : OnlyWithAmmunition.All(name => Of(weapon, name) is null or ScalarValue { Text: "False" or "false" } || IsNothing(Of(weapon, name))) ? null : ValueProblemKind.MissingValue;
                    if (wrong is ValueProblemKind kind) Mark(kind, weapon, "Ammunition", Of(weapon, "Ammunition"), turretNumber);
                }
            foreach (ObjectValue weapon in weapons[at].Except(dry))
            {
                if (IsNothing(Of(weapon, "EffectTag"))) Mark(ValueProblemKind.MissingValue, weapon, "EffectTag", Of(weapon, "EffectTag"));
                if (boxes is int count && Of(weapon, "AmmoBoxIndex") is ScalarValue { Start: int start, End: int end } box && NumberOf(box) is double index && (index < 0 || index >= count))
                    problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.NoSuchAmmoBox, "AmmoBoxIndex", box.Text) { Index = (int)index, OtherValue = count.ToString(CultureInfo.InvariantCulture) });
            }
        }
    }

    private const string MasterTurret = "MasterTurretYulBoneOrdinal";

    /// <summary>What a mounted weapon may have only with ammunition.</summary>
    private static readonly string[] OnlyWithAmmunition = ["ShowDispersion", "TraitsToken", "WeaponShootDataPropertyName", "WeaponActiveAndCanShootPropertyName", "WeaponIgnoredPropertyName"];

    /// <summary>What supply units give a second (TSupplyDescriptor): ammunition in steps, and the rest, and every cost, 0 or enough to count.</summary>
    private static void CheckSupply(string type, Dictionary<string, NdfValue> firstSet, HashSet<NdfValue> marked, int shift, List<ValueProblem> problems)
    {
        if (type != "TSupplyDescriptor") return;
        const int step = 10;
        const double least = 0.01;
        foreach ((string name, NdfValue value) in firstSet)
        {
            if (!name.EndsWith("BySecond", StringComparison.Ordinal) || marked.Contains(value) || NumberOf(value) is not double number || value.Start is not int start || value.End is not int end) continue;
            if (name == "AmmunitionSupplyBySecond" ? number % step != 0 : number != 0 && number < least)
                problems.Add(new ValueProblem(start + shift, end - start, name == "AmmunitionSupplyBySecond" ? ValueProblemKind.NotAMultiple : ValueProblemKind.TooSmall, name, ((ScalarValue)value).Text)
                    { OtherValue = (name == "AmmunitionSupplyBySecond" ? step : least).ToString(CultureInfo.InvariantCulture) });
        }
    }

    /// <summary>
    /// Numbers whose limit depends on a True/False of the same object (type, number, the True/False): 0 while it is
    /// False, above 0 while it is True. Both halves stopped mod generation in tests.
    /// </summary>
    private static readonly (string Type, string Name, string Flag)[] LimitsWhileFlag =
    [
        ("TAmmunitionDescriptor", "NbSalvosShootOnPosition", "CanShootOnPosition"),
    ];

    /// <summary>Checks <see cref="LimitsWhileFlag"/> when the True/False is written; a value already marked is not marked again.</summary>
    private static void CheckWhileFlags(string type, Dictionary<string, NdfValue> firstSet, HashSet<NdfValue> marked, int shift, List<ValueProblem> problems)
    {
        foreach ((string owner, string name, string flag) in LimitsWhileFlag)
        {
            if (owner != type || !firstSet.TryGetValue(name, out NdfValue? value) || marked.Contains(value) || NumberOf(value) is not double number
                || !firstSet.TryGetValue(flag, out NdfValue? flagValue) || flagValue is not ScalarValue { Kind: ScalarKind.Identifier } written || !IsBoolean(written.Text)
                || value.Start is not int start || value.End is not int end) continue;
            bool on = written.Text.Equals("True", StringComparison.OrdinalIgnoreCase);
            if (on ? number > 0 : number == 0) continue;
            problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.BrokenWhileFlag, name, ((ScalarValue)value).Text) { OtherValue = flag, Key = on ? "True" : "False" });
        }
    }

    /// <summary>
    /// The values of an object mod generation can't do without (<see cref="ValueInfo.IsRequired"/>): one left out is
    /// marked on the object's type name, as there is no value to underline; one set to nil, on the nil. A value
    /// required only while another is True (<see cref="ValueInfo.RequiredWhen"/>) is checked only when that other is
    /// written True.
    /// </summary>
    private static void CheckRequired(ObjectValue item, Dictionary<string, NdfValue> firstSet, ValueGuide guide, int shift, List<ValueProblem> problems)
    {
        foreach (string name in guide.RequiredNamesOf(item.TypeName))
        {
            if (guide.Find(item.TypeName, name)?.RequiredWhen is { } flag
                && !(firstSet.TryGetValue(flag, out NdfValue? on) && on is ScalarValue onText && onText.Text.Equals("True", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!firstSet.TryGetValue(name, out NdfValue? value))
            {
                if (item.Start is int at)
                    problems.Add(new ValueProblem(at + shift, Math.Max(1, item.SourceTypeNameLength), ValueProblemKind.MissingValue, name, ""));
            }
            else if (value is ScalarValue { Text: "nil" } && value.Start is int start && value.End is int end)
                problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.MissingValue, name, "nil"));
        }
    }

    /// <summary>
    /// Whether a value is an ammunition's ImpactHappening, written as a text, that the impact names don't have. The game
    /// looks the name up letter case and all: 'MIssileAASIDEWINDER' is not 'MissileAASIDEWINDER'.
    /// </summary>
    private static bool IsUnmappedImpact(string type, string name, NdfValue value, IReadOnlySet<string>? impacts) =>
        impacts is { Count: > 0 } && type == "TAmmunitionDescriptor" && name == "ImpactHappening"
        && value is ScalarValue { Kind: ScalarKind.String } text && text.Text.Length >= 2 && !impacts.Contains(text.Text[1..^1]);

    /// <summary>
    /// WARNO v210942's checks of arrays at mod generation, which no single value's limit can say (the game's messages:
    /// "At least one salvo must be defined", "Salves elements must be > 0", "XP multiplier ... leads to an empty pack"):
    /// a weapon set's Salves holds at least one ammo box, each with salvos above 0; and each veterancy level of
    /// NumberOfUnitInPackXPMultiplier is 0 (not offered) or gives the card at least one unit, NumberOfUnitInPack times it
    /// rounded to the nearest whole number (halves away from 0). Only for a type the guide knows the array of.
    /// </summary>
    private static void CheckArrays(string type, Dictionary<string, NdfValue> firstSet, ValueGuide guide, int shift, List<ValueProblem> problems)
    {
        if (firstSet.TryGetValue("Salves", out NdfValue? salves) && salves is ListValue boxes && guide.Find(type, "Salves") is not null
            && type == "TWeaponManagerModuleDescriptor" && salves.Start is int start && salves.End is int end)
        {
            if (boxes.Items.Count == 0) problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.NoAmmoBox, "Salves", "[]"));
            for (int index = 0; index < boxes.Items.Count; index++)
                if (boxes.Items[index] is ScalarValue { Kind: ScalarKind.Number } box && TryReadNumber(box.Text, out double salvos) && salvos <= 0
                    && box.Start is int boxStart && box.End is int boxEnd)
                    problems.Add(new ValueProblem(boxStart + shift, boxEnd - boxStart, ValueProblemKind.EmptyAmmoBox, "Salves", box.Text) { Index = index });
        }
        if (firstSet.TryGetValue("NumberOfUnitInPackXPMultiplier", out NdfValue? multipliers) && multipliers is ListValue levels
            && guide.Find(type, "NumberOfUnitInPackXPMultiplier") is not null
            && firstSet.TryGetValue("NumberOfUnitInPack", out NdfValue? pack) && pack is ScalarValue { Kind: ScalarKind.Number } units
            && TryReadNumber(units.Text, out double perPack))
        {
            for (int index = 0; index < levels.Items.Count; index++)
                if (levels.Items[index] is ScalarValue { Kind: ScalarKind.Number } level && TryReadNumber(level.Text, out double share)
                    && share != 0 && Math.Round(perPack * share, MidpointRounding.AwayFromZero) == 0 && level.Start is int levelStart && level.End is int levelEnd)
                    problems.Add(new ValueProblem(levelStart + shift, levelEnd - levelStart, ValueProblemKind.EmptyPack, "NumberOfUnitInPackXPMultiplier", level.Text)
                    {
                        OtherValue = units.Text, Index = index,
                    });
        }
    }

    /// <summary>
    /// Checks each number against the other values of its object it must compare with (a minimum range below the
    /// maximum), when both are plain numbers; a value already marked for something else is not marked again.
    /// </summary>
    private static void CheckComparisons(string type, Dictionary<string, NdfValue> firstSet, HashSet<NdfValue> marked, ValueGuide guide, int shift, List<ValueProblem> problems)
    {
        foreach ((string name, NdfValue value) in firstSet)
        {
            if (marked.Contains(value) || guide.Find(type, name) is not { Comparisons.Count: > 0 } info) continue;
            if (NumberOf(value) is not double number || value.Start is not int start || value.End is not int end) continue;
            foreach (ValueComparison comparison in info.Comparisons)
            {
                if (!firstSet.TryGetValue(comparison.Other, out NdfValue? other) || NumberOf(other) is not double otherNumber || comparison.Holds(number, otherNumber)) continue;
                // a comparison that holds only in some cases: not where its words say it doesn't apply
                if (otherNumber == comparison.UnlessOtherIs || (comparison.UnlessSet is { } unless && firstSet.ContainsKey(unless))) continue;
                problems.Add(new ValueProblem(start + shift, end - start, ValueProblemKind.BrokenComparison, name, ((ScalarValue)value).Text)
                {
                    Comparison = comparison,
                    OtherValue = ((ScalarValue)other).Text,
                });
                break;
            }
        }
    }

    /// <summary>A value's number when it is a plain decimal number; null for anything else (a constant, a calculation).</summary>
    private static double? NumberOf(NdfValue value) =>
        value is ScalarValue { Kind: ScalarKind.Number } scalar && TryReadNumber(scalar.Text, out double number) ? number : null;

    // ---- one value ----

    /// <summary>What is wrong with a single value given to a name; null when nothing is, or when it can't be judged.</summary>
    private static ValueProblem? ProblemWith(ValueInfo info, string name, ScalarValue value, int position, int length)
    {
        string type = info.BaseValueType;
        string found = KindOf(value);
        ValueProblem Problem(ValueProblemKind kind) => new(position, length, kind, name, value.Text);

        // the kind: only a value that is plainly of another kind (a number, a text, True or False) is marked
        string expected = type switch
        {
            "int" or "int (0 or more)" => "int",
            "float" => "float",
            "boolean" => "boolean",
            _ => "",
        };
        if (expected != "" && found != "" && !Fits(expected, found))
            return Problem(ValueProblemKind.WrongKind) with { Expected = expected, Found = found };

        if (type == "enum" && info.ChoicesAreComplete && ChoiceMember(value.Text) is { } member
            && !info.Choices.Any(choice => ChoiceMember(choice) == member))
            return Problem(ValueProblemKind.NoSuchChoice) with { Choices = info.Choices };

        if (value.Kind == ScalarKind.String && type.StartsWith("text key", StringComparison.Ordinal) && !IsTextKey(value.Text)) return Problem(ValueProblemKind.BadTextKey);

        if (value.Kind != ScalarKind.Number || !TryReadNumber(value.Text, out double number)) return null;
        if (info.Limits.Any(limit => limit.IsBrokenBy(number))) return Problem(ValueProblemKind.OutsideLimit) with { Rules = info.Rules };
        if (type == "int (0 or more)" && found == "int" && number < 0) return Problem(ValueProblemKind.NegativeInZeroOrMore);
        return null;
    }

    /// <summary>The most characters a text key has.</summary>
    public const int LongestTextKey = 10;

    /// <summary>Whether a quoted text can be a key into the game's texts: up to 10 letters, digits and _, or none at all.</summary>
    private static bool IsTextKey(string quoted) => quoted.Length < 2 || (quoted.Length - 2 <= LongestTextKey && quoted[1..^1].All(c => char.IsAsciiLetterOrDigit(c) || c == '_'));

    /// <summary>
    /// A bare word (not True or False, not a path) given to a name that takes a number or True/False, when no file
    /// declares it: <see cref="ValueProblemKind.UnknownName"/>; null otherwise, or without <paramref name="isDeclared"/>.
    /// </summary>
    private static ValueProblem? UnknownWord(ValueInfo info, string name, ScalarValue value, int position, int length, Func<string, bool>? isDeclared)
    {
        if (isDeclared is null || value.Kind != ScalarKind.Identifier || IsBoolean(value.Text) || value.Text.Contains('/', StringComparison.Ordinal)) return null;
        string expected = info.BaseValueType switch
        {
            "int" or "int (0 or more)" => "int",
            "float" => "float",
            "boolean" => "boolean",
            _ => "",
        };
        if (expected == "" || isDeclared(value.Text)) return null;
        return new ValueProblem(position, length, ValueProblemKind.UnknownName, name, value.Text) { Expected = expected };
    }

    /// <summary>Whether a value of one kind is right for a name taking another: an int fits a float.</summary>
    private static bool Fits(string expected, string found) => expected == found || (expected == "float" && found == "int");

    /// <summary>The kind a value plainly is: "int", "float", "string", "boolean", or "" for anything else.</summary>
    private static string KindOf(ScalarValue value) => value.Kind switch
    {
        ScalarKind.Number => IsWholeNumber(value.Text) ? "int" : "float",
        ScalarKind.String => "string",
        ScalarKind.Identifier when IsBoolean(value.Text) => "boolean",
        _ => "",
    };

    /// <summary>Whether a number has no decimal point and no exponent (0x1F counts as whole).</summary>
    private static bool IsWholeNumber(string text) =>
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.StartsWith("-0x", StringComparison.OrdinalIgnoreCase)
        || (!text.Contains('.', StringComparison.Ordinal) && !text.Contains('e', StringComparison.OrdinalIgnoreCase));

    private static bool IsBoolean(string text) =>
        string.Equals(text, "True", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "False", StringComparison.OrdinalIgnoreCase);

    /// <summary>A plain decimal number's value; hexadecimal numbers aren't checked against limits.</summary>
    private static bool TryReadNumber(string text, out double number) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out number);

    /// <summary>
    /// A choice's list and member, however it is written: "EProjectileType/Obus", "~/ListAxis/Horizontal" and
    /// "$/A/ListAxis/Horizontal" all give "ListAxis/Horizontal"; null for anything else.
    /// </summary>
    public static string? ChoiceMember(string text)
    {
        string[] parts = text.Split('/');
        if (parts.Length < 2) return null;
        string list = parts[^2], member = parts[^1];
        if (!IsName(list) || !IsName(member)) return null;
        // what comes before the list must be a reference's start: nothing, "~", or "$" and folders
        string start = parts[0];
        bool isReference = parts.Length == 2 || start == "~" || start == "$";
        return isReference ? list + "/" + member : null;
    }

    private static bool IsName(string text) =>
        text.Length > 0 && (char.IsAsciiLetter(text[0]) || text[0] == '_') && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>A value typed into a suggestion's place, read as the parser would read it.</summary>
    private static ScalarValue ScalarOf(string text)
    {
        if (TryReadNumber(text, out _) || text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return new ScalarValue(ScalarKind.Number, text);
        if (text.Length >= 2 && (text[0] == '\'' || text[0] == '"')) return new ScalarValue(ScalarKind.String, text);
        if (text == "nil") return new ScalarValue(ScalarKind.Nil, text);
        if (text.StartsWith("~/", StringComparison.Ordinal) || text.StartsWith("$/", StringComparison.Ordinal)) return new ScalarValue(ScalarKind.Reference, text);
        return new ScalarValue(text.Contains('/', StringComparison.Ordinal) ? ScalarKind.Path : ScalarKind.Identifier, text);
    }
}
