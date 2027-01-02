using System.Text.Json.Nodes;

namespace EasyNdf.Data.Units;

/// <summary>
/// A unit the mod adds, made in the Armory: a copy of another unit (its 3D model, weapons, values and all), given a
/// name of its own and whatever the user changes. Nothing of the copy is taken away: a unit missing something its model
/// expects (its weapons, for one) can stop the game loading, so only the values the user gives are changed. A duplicate
/// is the same, made with Duplicate Unit…, where only the name is given. The mod keeps what it gives the unit; the Armory
/// presets' rules write it into the game's files.
/// </summary>
public sealed class ModUnit : UnitValues
{
    /// <summary>The prefix of every unit descriptor the app makes, so the game's own are never taken.</summary>
    public const string DescriptorPrefix = "Descriptor_Unit_EZ_";

    /// <summary>Its descriptor, such as "Descriptor_Unit_EZ_Abrams_Hunter_US"; it stays the same when the unit is renamed.</summary>
    public string Descriptor { get; set; } = "";

    /// <summary>The unit it is made from, by descriptor: everything not given here is that unit's.</summary>
    public string MadeFrom { get; set; } = "";

    /// <summary>Whether it was made with Duplicate Unit… rather than New Unit…; its rule is named after it.</summary>
    public bool IsDuplicate { get; set; }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Its number for deck codes, given when it is made.</summary>
    public int? DeckNumber { get; set; }

    /// <summary>
    /// The unit as the Armory shows it, and as the game will have it: the unit it is made from with what this one
    /// gives it. Kept the same as what the rules write (<see cref="UnitChangeRules"/>).
    /// </summary>
    /// <param name="madeFrom">The unit it is made from, as the game has it.</param>
    public Unit Apply(Unit madeFrom) =>
        Over(madeFrom, Descriptor, Name, UnitReader.IsUnitsFile(madeFrom.File) || UnitChangeRules.IsSteelDivisionDefence(madeFrom.Descriptor) ? madeFrom.File : UnitChangeRules.UnitsFile,
            DeckNumber, divisions: []);

    /// <summary>
    /// A descriptor for a unit named <paramref name="name"/>: its letters and digits, with "_" between words, then its
    /// nation, as the game names its own: "Abrams Hunter" of the US is "Descriptor_Unit_EZ_Abrams_Hunter_US".
    /// When <paramref name="taken"/> has it already, the number goes on the EZ: "Descriptor_Unit_EZ2_Abrams_Hunter_US".
    /// </summary>
    /// <param name="kind">How the game names this kind of unit: "Descriptor_Unit_", or a Steel Division 2 defence's "Descriptor_Production_".</param>
    public static string NewDescriptor(string name, string nation, IReadOnlyCollection<string> taken, string prefix = DefaultNamePrefix, string kind = "Descriptor_Unit_")
    {
        var letters = new System.Text.StringBuilder();
        foreach (char letter in name.Trim())
            letters.Append(char.IsAsciiLetterOrDigit(letter) ? letter : '_');
        string words = string.Join("_", letters.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (words == "") words = "Unit";
        string rest = words + (nation == "" ? "" : "_" + nation);
        string descriptor = kind + prefix + "_" + rest;
        for (int number = 2; taken.Contains(descriptor); number++)
            descriptor = kind + prefix + number + "_" + rest;
        return descriptor;
    }

    /// <summary>
    /// A new unit's descriptor without "Descriptor_Unit_EZ_": "Abrams_Hunter_US"; a numbered one keeps its number,
    /// "EZ2_Abrams_Hunter_US", so two units' names never meet.
    /// </summary>
    public static string ShortName(string descriptor, string prefix = DefaultNamePrefix) =>
        descriptor.StartsWith("Descriptor_Unit_" + prefix + "_", StringComparison.Ordinal) ? descriptor[("Descriptor_Unit_" + prefix + "_").Length..]
        : descriptor.StartsWith("Descriptor_Unit_", StringComparison.Ordinal) ? descriptor["Descriptor_Unit_".Length..]
        : descriptor.StartsWith(UnitChangeRules.SteelDivisionDefencePrefix + prefix + "_", StringComparison.Ordinal) ? descriptor[(UnitChangeRules.SteelDivisionDefencePrefix + prefix + "_").Length..]
        : descriptor.StartsWith(UnitChangeRules.SteelDivisionDefencePrefix, StringComparison.Ordinal) ? descriptor[UnitChangeRules.SteelDivisionDefencePrefix.Length..]
        : descriptor;

    /// <summary>The kind of name a unit made from <paramref name="model"/> gets: a Steel Division 2 defence's copy is a defence too.</summary>
    public static string KindOf(string model) => UnitChangeRules.IsSteelDivisionDefence(model) ? UnitChangeRules.SteelDivisionDefencePrefix : "Descriptor_Unit_";

    /// <summary>
    /// The setting (Settings › Armory) for the prefix new units, weapons and 3D models get in their names, such as "EZ"
    /// in "Descriptor_Unit_EZ_Hunter_US". Names already made keep theirs.
    /// </summary>
    public const string NamePrefixSetting = "namePrefix";

    /// <summary>The prefix when none is set.</summary>
    public const string DefaultNamePrefix = "EZ";

    /// <summary>The prefix set now (<see cref="NamePrefixSetting"/>), which what the mod makes now keeps; the app gives it at start.</summary>
    public static Func<string> PrefixForNew { get; set; } = () => DefaultNamePrefix;

    /// <summary>Whether a prefix can be used in names: 1 to 10 letters and digits (A-Z, 0-9, no spaces), starting with a letter.</summary>
    public static bool IsNamePrefix(string prefix) =>
        prefix.Length is >= 1 and <= 10 && char.IsAsciiLetter(prefix[0]) && prefix.All(char.IsAsciiLetterOrDigit);

    /// <summary>
    /// The next deck number free for a unit: the first free one from the first number (Settings › Armory, or
    /// <see cref="DefaultFirstDeckNumber"/> when none is set), below the 16-bit limit of deck codes.
    /// </summary>
    /// <param name="firstNumber">The first number new units get; 0 for the default.</param>
    public static int NextDeckNumber(IEnumerable<Unit> game, Mod mod, int firstNumber = 0)
    {
        IEnumerable<int> inUse = game.Select(unit => unit.DeckNumber ?? 0).Concat(mod.Units.Select(unit => unit.DeckNumber ?? 0));
        return CountFrom(inUse, FirstDeckNumber(firstNumber), MostDeckNumber) + 1;
    }

    /// <summary>The setting for the first deck number new units get (Settings › Armory); 0 or missing for the default.</summary>
    public const string FirstDeckNumberSetting = "firstDeckNumber";

    /// <summary>
    /// The first deck number new units get when the setting is empty: well above the game's own (12 to 5021 in
    /// December 2026), so a game update's new units never take a number a mod's unit has.
    /// </summary>
    public const int DefaultFirstDeckNumber = 10000;

    /// <summary>The highest number deck codes hold (16 bits).</summary>
    public const int MostDeckNumber = 65535;

    /// <summary>The first deck number new units get: the setting's, or <see cref="DefaultFirstDeckNumber"/> when it is 0 or missing.</summary>
    public static int FirstDeckNumber(int setting) => setting > 0 ? setting : DefaultFirstDeckNumber;

    /// <summary>The setting that lets Export give a unit the mod adds a free number when another unit has its number. On unless switched off.</summary>
    public const string MoveClashingSetting = "moveClashingDeckNumbers";

    /// <summary>
    /// The number to count up from for the next deck number: the highest in use below <paramref name="below"/>, or,
    /// with a first number, the highest in use from it on, and never less than one before it. A number the game gives
    /// its own new units in an update then never meets one given to a mod's units, while the game stays below it.
    /// </summary>
    /// <param name="inUse">The numbers in use.</param>
    /// <param name="firstNumber">The first number new units get; 0 for none.</param>
    /// <param name="below">Numbers from this one on are left out (a mod's far-off number, such as 99999).</param>
    public static int CountFrom(IEnumerable<int> inUse, int firstNumber, int below)
    {
        int highest = inUse.Where(number => number < below && (firstNumber <= 0 || number >= firstNumber)).DefaultIfEmpty(0).Max();
        return firstNumber > 0 ? Math.Max(firstNumber - 1, highest) : highest;
    }

    /// <summary>
    /// Takes a unit the mod adds out of the mod: the unit, and every place the mod's divisions use it (their units,
    /// signature units, transports and battlegroup cards). Left there, they would point at a unit no longer made,
    /// and the game does not start with such a reference. A game division changed in nothing else is let go of.
    /// </summary>
    public static void RemoveFrom(Mod mod, string descriptor)
    {
        if (mod.Units.FirstOrDefault(unit => unit.Descriptor == descriptor) is { LoadoutChanges.Count: > 0 } gone)
            Weapons.ModWeapon.LetGoOfOwnLoadout(mod, Weapons.LoadoutRules.OwnLoadoutName(descriptor, gone.NamePrefix));
        mod.Units.RemoveAll(unit => unit.Descriptor == descriptor);
        foreach (Divisions.ModDivision division in mod.Divisions)
        {
            division.Added.RemoveAll(unit => unit.Unit == descriptor);
            for (int i = 0; i < division.Added.Count; i++)
                if (division.Added[i].Transports.Contains(descriptor))
                    division.Added[i] = division.Added[i] with { Transports = [.. division.Added[i].Transports.Where(transport => transport != descriptor)] };
            division.StandoutUnits?.Remove(descriptor);
            division.BattlegroupCards?.RemoveAll(card => card.Unit == descriptor || card.Transport == descriptor);
        }
        mod.Divisions.RemoveAll(division => division.ChangesNothing);
    }

    /// <summary>A copy that shares nothing with this one, so changing one leaves the other as it was.</summary>
    public ModUnit Copy() => FromJson(ToJson());

    // ---- the mod file ----

    /// <summary>The unit as an entry of the mod file's <c>Units</c>; the values it keeps from the unit it is made from are left out.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["Descriptor"] = Descriptor,
            ["MadeFrom"] = MadeFrom,
            ["IsDuplicate"] = IsDuplicate,
            ["Name"] = Name,
        };
        AddIfGiven(json, "DeckNumber", DeckNumber);
        WriteValues(json);
        return json;
    }

    /// <summary>Reads an entry of the mod file's <c>Units</c>; what it does not have is kept from the unit it is made from.</summary>
    public static ModUnit FromJson(JsonObject json)
    {
        var unit = new ModUnit
        {
            Descriptor = JsonValues.AsText(json["Descriptor"]),
            MadeFrom = JsonValues.AsText(json["MadeFrom"]),
            IsDuplicate = JsonValues.IsTruthy(json["IsDuplicate"]),
            Name = JsonValues.AsText(json["Name"]),
            DeckNumber = WholeNumber(json["DeckNumber"]),
        };
        unit.ReadValues(json);
        return unit;
    }
}
