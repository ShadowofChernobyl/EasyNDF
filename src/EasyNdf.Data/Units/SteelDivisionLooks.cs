using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EasyNdf.Data.Models;

namespace EasyNdf.Data.Units;

/// <summary>
/// How Steel Division 2 shows the weapons its vehicles and aircraft fire, for the turrets the Armory adds: each unit's
/// depiction (Gfx_X) takes its weapons' effects from a list of its own, Weapons_X, which gives each weapon number
/// ('weapon_effet_tagN') a block that fires the weapon's flash (FXWeapon_W, from a point of the model) and its sound
/// (SFXWeapon_W), W being its ammunition's name; its turrets turn by the operators of its list Operators_X. Read from the
/// generated files once, when the units are read.
/// </summary>
public sealed partial class SteelDivisionLooks
{
    /// <summary>The files a turret added writes to: the weapons' blocks, the units' lists of them, their operators.</summary>
    public const string BlocksFile = "GeneratedDepictionWeaponBlock.ndf", ListsFile = "GeneratedDepictionUnitWeaponBlock.ndf",
        OperatorsFile = "GeneratedDepictionUnitOperatorBlock.ndf";

    private const string Generated = "Generated/Gameplay/Gfx/";

    private readonly HashSet<string> lists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> operators = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> fired = new(StringComparer.Ordinal);
    private readonly HashSet<string> effects = new(StringComparer.Ordinal);
    private readonly HashSet<string> sounds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(string Tag, string Kind, string Count, string Block)>> entriesOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> blockText = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string File, string Text)> depictions = new(StringComparer.Ordinal);

    /// <summary>The files the game's generated depictions are in, by kind of unit: their copies under a unit's own key go in the same.</summary>
    private static readonly string[] DepictionFiles = ["GeneratedDepictionVehicles.ndf", "GeneratedDepictionAerialUnits.ndf", "GeneratedDepictionCarriableUnits.ndf"];

    /// <summary>Reads the lists, operators and effects from the game's files (a game mod's own copies first).</summary>
    public static SteelDivisionLooks Read(GameDataFiles files)
    {
        var looks = new SteelDivisionLooks();
        string units = files.Read(Generated + ListsFile) ?? "";
        string blocks = files.Read(Generated + BlocksFile) ?? "";
        // each block's weapon, by the block's name
        var weaponOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match block in BlockWeapon().Matches(blocks)) weaponOf.TryAdd(block.Groups[1].Value, block.Groups[2].Value);
        // how the game's vehicles fire each weapon: a shot ('tir') or a stream ('tir_c'), the commoner when both
        var ways = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        MatchCollection listStarts = WeaponList().Matches(units);
        for (int i = 0; i < listStarts.Count; i++)
        {
            looks.lists.Add(listStarts[i].Groups[1].Value);
            int end = i + 1 < listStarts.Count ? listStarts[i + 1].Index : units.Length;
            looks.entriesOf[listStarts[i].Groups[1].Value] = [.. FullEntry().Matches(units[listStarts[i].Index..end])
                .Select(entry => (entry.Groups[1].Value, entry.Groups[2].Value, entry.Groups[3].Value, entry.Groups[4].Value))];
        }
        foreach (Match block in BlockStart().Matches(blocks))
            if (Closing(blocks, block.Index + block.Length - 1) is int close) looks.blockText.TryAdd(block.Groups[1].Value, blocks[block.Index..(close + 1)]);
        foreach (string file in DepictionFiles)
        {
            string text = files.Read(Generated + "Depictions/" + file) ?? "";
            foreach (Match depiction in DepictionStart().Matches(text))
                if (Closing(text, depiction.Index + depiction.Length - 1) is int close) looks.depictions.TryAdd(depiction.Groups[1].Value, (file, text[depiction.Index..(close + 1)]));
        }
        foreach (Match entry in ListEntry().Matches(units))
            if (weaponOf.TryGetValue(entry.Groups[2].Value, out string? weapon))
            {
                Dictionary<string, int> counts = ways.TryGetValue(weapon, out Dictionary<string, int>? found) ? found : ways[weapon] = [];
                counts[entry.Groups[1].Value] = counts.GetValueOrDefault(entry.Groups[1].Value) + 1;
            }
        foreach ((string weapon, Dictionary<string, int> counts) in ways) looks.fired[weapon] = counts.MaxBy(pair => pair.Value).Key;
        foreach (Match effect in EffectTemplate().Matches(files.Read(Generated + "GeneratedDepictionFXWeapons.ndf") ?? "")) looks.effects.Add(effect.Groups[1].Value);
        foreach (Match sound in SoundHappening().Matches(files.Read("Generated/Sound/WeaponSoundHappenings.ndf") ?? "")) looks.sounds.Add(sound.Groups[1].Value);
        string operatorText = files.Read(Generated + OperatorsFile) ?? "";
        MatchCollection starts = OperatorList().Matches(operatorText);
        for (int i = 0; i < starts.Count; i++)
        {
            int end = i + 1 < starts.Count ? starts[i + 1].Index : operatorText.Length;
            string body = operatorText[starts[i].Index..end];
            looks.operators[starts[i].Groups[1].Value] = [.. OperatorId().Matches(body).Select(match => match.Groups[1].Value)];
        }
        return looks;
    }

    /// <summary>The name a unit's depiction gives its own lists: "Gfx_M4A1_76_US_Autogen" gives "M4A1_76_US".</summary>
    public static string? KeyOf(string? depiction)
    {
        if (depiction is null || !depiction.StartsWith("Gfx_", StringComparison.Ordinal)) return null;
        string key = depiction[4..];
        return key.EndsWith("_Autogen", StringComparison.Ordinal) ? key[..^"_Autogen".Length] : key;
    }

    /// <summary>Whether a unit's depiction has a list of its weapons' effects, which a turret added can add to.</summary>
    public bool HasList(string? depiction) => KeyOf(depiction) is string key && lists.Contains("Weapons_" + key);

    /// <summary>A weapon added to a turret added: its number ('weapon_effet_tagN'), ammunition and the turret's number and point.</summary>
    public sealed record Added(int Number, string Ammunition, int Turret, string Point);

    /// <summary>A turning turret added that its part of the model aims (Tourelle_0N, and Axe_Canon_0N for up and down).</summary>
    public sealed record Aimed(int Turret, bool Pitches, double Arc, double Up, double Down);

    /// <summary>
    /// What a unit's turrets added write: the blocks, the entries of its list (Weapons_&lt;ListKey&gt;), its operators
    /// (Operators_&lt;Key&gt;); and the weapons with no effect.
    /// </summary>
    public sealed record Look(string Key, string Blocks, IReadOnlyList<string> Entries, IReadOnlyList<string> Operators, IReadOnlyList<string> Unseen, string ListKey);

    /// <summary>
    /// The look of a unit's weapons added to turrets added, and of those turrets' aim: each weapon fires its own flash
    /// and sound from its turret's point, as the game's vehicles fire it; one the game has no effect for fires unseen.
    /// A turning turret whose part of the model has no operator yet gets one, turning within its arc, pitching within
    /// its aim when the model has a gun part for it. Null when the depiction has no list of its own.
    /// </summary>
    /// <param name="listKey">The key of the unit's own copy of its depiction's list (<see cref="ModelFor"/>), which its weapons go in; null when it has none.</param>
    /// <param name="prefix">The unit's name prefix (<see cref="UnitValues.NamePrefix"/>), for the blocks' names without a list of its own.</param>
    public Look? LookFor(string? depiction, IReadOnlyList<Added> weapons, IReadOnlyList<Aimed> aimed, string? listKey = null, string prefix = ModUnit.DefaultNamePrefix)
    {
        if (KeyOf(depiction) is not string key || !lists.Contains("Weapons_" + key)) return null;
        var blocks = new StringBuilder();
        var entries = new List<string>();
        var unseen = new List<string>();
        foreach (Added weapon in weapons)
        {
            string name = weapon.Ammunition.StartsWith("Ammo_", StringComparison.Ordinal) ? weapon.Ammunition[5..] : weapon.Ammunition;
            if (!effects.Contains(name))
            {
                unseen.Add(weapon.Ammunition);
                continue;
            }
            string n = Number(weapon.Number);
            string block = listKey is null ? "Weapon_" + prefix + "_" + key + "_weapon" + n : "Weapon_" + listKey + "_added" + n;
            // the game's points are "Fx_tourelleN_tir_NN"; the model's names are read in lower case
            string point = weapon.Point.StartsWith("fx_", StringComparison.Ordinal) ? "Fx_" + weapon.Point[3..] : weapon.Point;
            // the game's blocks give the number of the turret the point is on
            string turret = PointTurret().Match(weapon.Point) is { Success: true } on ? on.Groups[1].Value : Number(weapon.Turret);
            blocks.Append(Block(block, name, [(point, turret)]));
            entries.Add("( [ 'weapon_effet_tag" + n + "', '" + fired.GetValueOrDefault(name, "tir") + "', '1' ], " + block + " )");
        }
        var ops = new List<string>();
        HashSet<string> has = operators.GetValueOrDefault("Operators_" + key) ?? [];
        if (operators.ContainsKey("Operators_" + key))
            foreach (Aimed turret in aimed.Where(turret => !has.Contains("tourelle" + Number(turret.Turret))))
                ops.Add(TurretOperator(turret));
        return entries.Count == 0 && ops.Count == 0 && unseen.Count == 0 ? null : new Look(key, blocks.ToString(), entries, ops, unseen, listKey ?? key);
    }

    /// <summary>
    /// A unit given another unit's model, under a key of its own (<see cref="OwnModel.Key"/>): the depiction to add
    /// to its file (DepictionFile), a copy of the model's, named Gfx_&lt;key&gt;, which turns, moves and wrecks as the
    /// model's but takes its weapons' effects from Weapons_&lt;key&gt; (List); and that list's blocks (Blocks): the
    /// unit's own weapons' flashes and sounds, each fired from the model's point on the same turret, or its first. Kept:
    /// the weapon numbers swapped for a weapon the game has no flash for, which fire the one they had.
    /// </summary>
    public sealed record Model(string DepictionFile, string Depiction, string Blocks, string List, IReadOnlyList<int> Kept);

    /// <summary>
    /// The depiction a unit given another unit's model, or swapping a weapon its look shows, is drawn with (see
    /// <see cref="Model"/>); null when the model's is not read.
    /// </summary>
    /// <param name="ownDepiction">The depiction the unit has, whose weapons it fires.</param>
    /// <param name="modelDepiction">The depiction whose model it has: its own when only its weapons change.</param>
    /// <param name="key">The unit's own key, naming the copy.</param>
    /// <param name="swaps">The weapons swapped, by weapon number ('weapon_effet_tagN'): each fires the new weapon's flash and sound from the points the old one did.</param>
    public Model? ModelFor(string? ownDepiction, string? modelDepiction, string key, IReadOnlyDictionary<int, string>? swaps = null)
    {
        if (KeyOf(modelDepiction) is not string modelKey || !depictions.TryGetValue(modelKey, out (string File, string Text) model)) return null;
        // the points the model's own weapons fire from: the unit's are moved to them
        List<string> points = [.. (entriesOf.GetValueOrDefault("Weapons_" + modelKey) ?? [])
            .SelectMany(entry => Anchor().Matches(blockText.GetValueOrDefault(entry.Block) ?? "").Select(match => match.Groups[1].Value)).Distinct()];
        string PointFor(string point)
        {
            if (points.Count == 0 || points.Contains(point)) return point;
            string? turret = PointTurret().Match(point) is { Success: true } on ? on.Groups[1].Value : null;
            return points.FirstOrDefault(each => turret is not null && PointTurret().Match(each) is { Success: true } other && other.Groups[1].Value == turret) ?? points[0];
        }
        var blocks = new StringBuilder();
        var list = new StringBuilder("Weapons_" + key + " is MAP\n[\n");
        List<(string Tag, string Kind, string Count, string Block)> own = KeyOf(ownDepiction) is string ownKey ? entriesOf.GetValueOrDefault("Weapons_" + ownKey) ?? [] : [];
        var kept = new List<int>();
        for (int i = 0; i < own.Count; i++)
        {
            if (blockText.GetValueOrDefault(own[i].Block) is not string text) continue;
            string name = "Weapon_" + key + "_weapon" + Number(i + 1);
            string kind = own[i].Kind;
            int number = int.Parse(own[i].Tag["weapon_effet_tag".Length..], CultureInfo.InvariantCulture);
            List<(string Point, string Turret)> fires = [.. AnchorAndTurret().Matches(text).Select(match =>
            {
                string point = PointFor(match.Groups[1].Value);
                return (point, PointTurret().Match(point) is { Success: true } on ? on.Groups[1].Value : match.Groups[3].Value);
            })];
            string? swapped = swaps?.GetValueOrDefault(number) is string weapon ? (weapon.StartsWith("Ammo_", StringComparison.Ordinal) ? weapon[5..] : weapon) : null;
            if (swapped is not null && !effects.Contains(swapped))
            {
                kept.Add(number);
                swapped = null;
            }
            if (swapped is not null && fires.Count > 0)
            {
                // the new weapon's flash and sound from each point the old one fired from, fired as the game's units fire it
                // (a weapon number with more than one way of firing keeps its ways)
                text = Block(name, swapped, fires);
                if (own.Count(each => each.Tag == own[i].Tag) == 1) kind = fired.GetValueOrDefault(swapped, kind);
            }
            else
            {
                text = BlockName().Replace(text, "private " + name + " is", 1);
                text = AnchorAndTurret().Replace(text, match =>
                {
                    string point = PointFor(match.Groups[1].Value);
                    string turret = PointTurret().Match(point) is { Success: true } on ? on.Groups[1].Value : match.Groups[3].Value;
                    return "Anchor = '" + point + "'" + match.Groups[2].Value + "TurretIndexAsString = '" + turret + "'";
                });
                text += "\n";
            }
            blocks.Append(text);
            list.Append("    ( [ '").Append(own[i].Tag).Append("', '").Append(kind).Append("', '").Append(own[i].Count).Append("' ], ").Append(name).Append(" ),\n");
        }
        string depiction = DepictionStart().Replace(model.Text, "Gfx_" + key + " is TTimelyReceiverFactoryCarrier\n(", 1);
        depiction = Regex.Replace(depiction, @"\bWeapons_" + Regex.Escape(modelKey) + @"\b", "Weapons_" + key);
        return new Model(model.File, depiction, blocks.ToString(), list.Append(']').ToString(), [.. kept.Distinct()]);
    }

    /// <summary>
    /// A block firing a weapon's flash from each of its points, and its sound, as the game writes its own; the sound is
    /// left out when the game has none for the weapon (or its sounds are not read).
    /// </summary>
    private string Block(string name, string weapon, IReadOnlyList<(string Point, string Turret)> points)
    {
        var text = new StringBuilder("private ").Append(name).Append(" is TCompositeHappening\n(\n    SubHappenings =\n    [\n");
        foreach ((string point, string turret) in points)
            text.Append("        FXWeapon_").Append(weapon).Append("\n        (\n            Anchor = '").Append(point).Append("'\n")
                .Append("            TurretIndexAsString = '").Append(turret).Append("'\n        ),\n");
        if (sounds.Count == 0 || sounds.Contains(weapon)) text.Append("        SFXWeapon_").Append(weapon).Append('\n');
        return text.Append("    ]\n)\n").ToString();
    }

    /// <summary>Where the bracket opened at <paramref name="open"/> closes; null when it does not.</summary>
    private static int? Closing(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return i;
        }
        return null;
    }

    /// <summary>A turret's operator, as the game writes its own: it turns its part of the model, and pitches its gun part.</summary>
    private static string TurretOperator(Aimed turret)
    {
        string n = Number(turret.Turret), part = turret.Turret.ToString("00", CultureInfo.InvariantCulture);
        static string Angle(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        var text = new StringBuilder("TCosmeticTurretOperatorDesc\n(\n")
            .Append("    OperatorId = 'tourelle").Append(n).Append("'\n")
            .Append("    ZAxisNode = 'Tourelle_").Append(part).Append("'\n")
            .Append("    ZAxisPhysicalPropertyName = 'tourelle").Append(n).Append("'\n")
            .Append("    ZAxisAbsolutePhysicalPropertyName = 'tourelle").Append(n).Append("absolute'\n")
            .Append("    ZAxisHasTargetPhysicalPropertyName = 'tourelle").Append(n).Append("target'\n")
            .Append("    GameplayAssumePitchYawControlPhysicalPropertyName = 'tourelle").Append(n).Append("control'\n");
        // one turning all the way round has no limits
        if (turret.Arc < Math.PI - 0.001) text.Append("    MinZAngle = ").Append(Angle(-turret.Arc)).Append("\n    MaxZAngle = ").Append(Angle(turret.Arc)).Append('\n');
        if (turret.Pitches)
            text.Append("    YAxisNode = 'Axe_Canon_").Append(part).Append("'\n")
                .Append("    YAxisPhysicalPropertyName = 'tourelle").Append(n).Append("axe'\n")
                .Append("    MinYAngle = ").Append(Angle(-turret.Down)).Append("\n    MaxYAngle = ").Append(Angle(turret.Up)).Append('\n');
        return text.Append(')').ToString();
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?m)^(Weapons_\w+) is MAP")]
    private static partial Regex WeaponList();

    [GeneratedRegex(@"\[\s*'weapon_effet_tag\d+'\s*,\s*'(\w+)'\s*,\s*'\d+'\s*\]\s*,\s*(\w+)\s*\)")]
    private static partial Regex ListEntry();

    [GeneratedRegex(@"(?m)^private (\w+) is (?:TCompositeHappening\s*\(\s*SubHappenings\s*=\s*\[\s*)?FXWeapon_(\w+)")]
    private static partial Regex BlockWeapon();

    [GeneratedRegex(@"(?m)^template FXWeapon_(\w+)")]
    private static partial Regex EffectTemplate();

    [GeneratedRegex(@"\[\s*'(weapon_effet_tag\d+)'\s*,\s*'(\w+)'\s*,\s*'(\d+)'\s*\]\s*,\s*(\w+)\s*\)")]
    private static partial Regex FullEntry();

    // a block is a flash and a sound (TCompositeHappening), or a flash alone
    [GeneratedRegex(@"(?m)^private (\w+) is (?:TCompositeHappening|FXWeapon_\w+)\s*\(")]
    private static partial Regex BlockStart();

    [GeneratedRegex(@"(?m)^private \w+ is")]
    private static partial Regex BlockName();

    [GeneratedRegex(@"(?m)^export SFXWeapon_(\w+) is TSoundHappening")]
    private static partial Regex SoundHappening();

    [GeneratedRegex(@"(?m)^Gfx_(\w+)_Autogen is TTimelyReceiverFactoryCarrier\s*\(")]
    private static partial Regex DepictionStart();

    [GeneratedRegex(@"Anchor\s*=\s*'(\w+)'")]
    private static partial Regex Anchor();

    [GeneratedRegex(@"Anchor\s*=\s*'(\w+)'(\s*)TurretIndexAsString\s*=\s*'(\d+)'")]
    private static partial Regex AnchorAndTurret();

    [GeneratedRegex(@"(?m)^(Operators_\w+) is \[")]
    private static partial Regex OperatorList();

    [GeneratedRegex(@"^fx_tourelle0*(\d+)_tir_", RegexOptions.IgnoreCase)]
    private static partial Regex PointTurret();

    [GeneratedRegex(@"OperatorId\s*=\s*'(\w+)'")]
    private static partial Regex OperatorId();
}
