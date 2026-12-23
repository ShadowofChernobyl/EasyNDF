using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyNdf.Data.Weapons;

/// <summary>Weapons sharing an ammo box whose ammunitions fire different numbers of shots a salvo.</summary>
/// <param name="Loadout">The weapon set, "WeaponDescriptor_M1A1_Abrams_US".</param>
/// <param name="Box">The ammo box (AmmoBoxIndex, from 0).</param>
/// <param name="Shots">Each ammunition on the box, with its ShotsCountPerSalvo.</param>
public sealed record MixedShotsBox(string Loadout, int Box, IReadOnlyList<(string Ammunition, double Shots)> Shots);

/// <summary>A squad with fewer weapons (NbWeapons added up) than soldiers (SoldierCount).</summary>
public sealed record ShortSquad(string Unit, string Loadout, int Weapons, int Soldiers);

/// <summary>
/// Checks across WARNO's weapon files that stop mod generation, which no single object shows:
/// weapons sharing an ammo box must fire the same number of shots a salvo ("Two ammunitions used by weapons on ammo box
/// '2' don't have the same ShotCountPerSalvo"), and a squad needs a weapon for each soldier ("Too few weapons: squad has
/// 4 weapons, but has 5 soldiers"). The texts are read by their lines, not parsed, as the files are large and the
/// check runs after every export.
/// </summary>
public static partial class GenerationChecks
{
    /// <summary>Each ammunition's ShotsCountPerSalvo, by name, from Ammunition.ndf and AmmunitionMissiles.ndf's texts.</summary>
    public static Dictionary<string, double> ShotsPerSalvo(IEnumerable<string> ammunitionTexts)
    {
        var shots = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string text in ammunitionTexts)
            foreach ((string name, string body) in Declarations(text, "TAmmunitionDescriptor"))
                if (ShotsLine().Match(body) is { Success: true } line && double.TryParse(line.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double count))
                    shots[name] = count;
        return shots;
    }

    /// <summary>The ammo boxes of WeaponDescriptor.ndf's weapon sets whose ammunitions don't fire the same shots a salvo; ammunitions not in <paramref name="shots"/> are passed over.</summary>
    public static List<MixedShotsBox> MixedShots(string weaponText, IReadOnlyDictionary<string, double> shots)
    {
        var found = new List<MixedShotsBox>();
        foreach ((string loadout, string body) in Declarations(weaponText, "TWeaponManagerModuleDescriptor"))
            foreach (IGrouping<int, Mount> box in MountsOf(body).GroupBy(mount => mount.Box))
            {
                List<(string, double)> known = [.. box.Select(mount => mount.Ammunition).Distinct().Where(shots.ContainsKey).Select(ammunition => (ammunition, shots[ammunition]))];
                if (known.Select(each => each.Item2).Distinct().Count() > 1) found.Add(new MixedShotsBox(loadout, box.Key, known));
            }
        return found;
    }

    /// <summary>Each weapon set's turrets, by its name: the biggest NbWeapons on each, as the weapons of one turret share its soldiers.</summary>
    public static Dictionary<string, IReadOnlyList<int>> WeaponCounts(string weaponText)
    {
        var counts = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach ((string loadout, string body) in Declarations(weaponText, "TWeaponManagerModuleDescriptor"))
            counts[loadout] = [.. TurretStart().Split(body).Skip(1).Select(turret => MountsOf(turret).Select(mount => mount.Count).DefaultIfEmpty(0).Max())];
        return counts;
    }

    /// <summary>
    /// The weapons a squad's soldiers have, as WARNO's generation counts them: each turret's biggest number of a weapon,
    /// no more than the soldiers, added up. Fewer than the soldiers, or more than <see cref="MostWeaponsASoldier"/>
    /// for each, stops it.
    /// </summary>
    public static int Carried(IEnumerable<int> turrets, int soldiers) => turrets.Sum(weapons => Math.Min(weapons, soldiers));

    /// <summary>The weapons a squad's soldiers have (<see cref="Carried(IEnumerable{int}, int)"/>) with a loadout.</summary>
    public static int Carried(Loadout loadout, int soldiers) =>
        Carried(loadout.Turrets.Select(turret => turret.Mounts.Select(mount => mount.Count).DefaultIfEmpty(0).Max()), soldiers);

    /// <summary>The squads of a units file (TacticalUnits.ndf) whose weapon set has fewer weapons than they have soldiers.</summary>
    public static List<ShortSquad> TooFewWeapons(string unitsText, IReadOnlyDictionary<string, IReadOnlyList<int>> weaponCounts)
    {
        var found = new List<ShortSquad>();
        foreach ((string unit, string body) in Declarations(unitsText, "TEntityDescriptor"))
        {
            if (SoldierLine().Match(body) is not { Success: true } soldiers || WeaponSetUse().Match(body) is not { Success: true } set) continue;
            int count = int.Parse(soldiers.Groups[1].Value, CultureInfo.InvariantCulture);
            if (weaponCounts.TryGetValue(set.Groups[1].Value, out IReadOnlyList<int>? turrets) && Carried(turrets, count) is int weapons && weapons < count)
                found.Add(new ShortSquad(unit, set.Groups[1].Value, weapons, count));
        }
        return found;
    }

    /// <summary>The most weapons a soldier carries: a squad's are at most this many times its soldiers.</summary>
    public const int MostWeaponsASoldier = 2;

    /// <summary>The squads of a units file whose weapon set has more weapons than their soldiers can carry (<see cref="MostWeaponsASoldier"/>).</summary>
    public static List<ShortSquad> TooManyWeapons(string unitsText, IReadOnlyDictionary<string, IReadOnlyList<int>> weaponCounts)
    {
        var found = new List<ShortSquad>();
        foreach ((string unit, string body) in Declarations(unitsText, "TEntityDescriptor"))
        {
            if (SoldierLine().Match(body) is not { Success: true } soldiers || WeaponSetUse().Match(body) is not { Success: true } set) continue;
            int count = int.Parse(soldiers.Groups[1].Value, CultureInfo.InvariantCulture);
            if (count > 0 && weaponCounts.TryGetValue(set.Groups[1].Value, out IReadOnlyList<int>? turrets) && Carried(turrets, count) is int weapons && weapons > count * MostWeaponsASoldier)
                found.Add(new ShortSquad(unit, set.Groups[1].Value, weapons, count));
        }
        return found;
    }

    /// <summary>The ammunitions of a weapon set's text, by name.</summary>
    internal static IEnumerable<string> AmmunitionIn(string body) => MountsOf(body).Select(mount => mount.Ammunition);

    /// <summary>The weapon set a unit's text names; null for a unit without weapons.</summary>
    internal static string? WeaponSetIn(string body) => WeaponSetUse().Match(body) is { Success: true } set ? set.Groups[1].Value : null;

    private sealed record Mount(int Box, string Ammunition, int Count);

    /// <summary>The mounted weapons (TMountedWeaponDescriptor) of a weapon set's text, each up to the next.</summary>
    private static IEnumerable<Mount> MountsOf(string body)
    {
        MatchCollection starts = MountStart().Matches(body);
        for (int index = 0; index < starts.Count; index++)
        {
            int start = starts[index].Index, end = index + 1 < starts.Count ? starts[index + 1].Index : body.Length;
            string mount = body[start..end];
            if (AmmunitionLine().Match(mount) is not { Success: true } ammunition) continue;
            int box = BoxLine().Match(mount) is { Success: true } boxLine ? int.Parse(boxLine.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            int count = CountLine().Match(mount) is { Success: true } countLine ? int.Parse(countLine.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
            yield return new Mount(box, ammunition.Groups[1].Value, count);
        }
    }

    /// <summary>A text's declarations of a type, each with its name and its text up to the next declaration.</summary>
    internal static IEnumerable<(string Name, string Body)> Declarations(string text, string type)
    {
        MatchCollection all = DeclarationStart().Matches(text);
        for (int index = 0; index < all.Count; index++)
        {
            if (all[index].Groups[2].Value != type) continue;
            int end = index + 1 < all.Count ? all[index + 1].Index : text.Length;
            yield return (all[index].Groups[1].Value, text[all[index].Index..end]);
        }
    }

    [GeneratedRegex(@"^(?:export\s+|private\s+)?(\w+)\s+is\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex DeclarationStart();

    [GeneratedRegex(@"^\s*ShotsCountPerSalvo\s*=\s*(\d+(?:\.\d+)?)", RegexOptions.Multiline)]
    private static partial Regex ShotsLine();

    [GeneratedRegex(@"\bTMountedWeaponDescriptor\b")]
    private static partial Regex MountStart();

    [GeneratedRegex(@"^\s*Ammunition\s*=\s*\$/GFX/Weapon/(\w+)", RegexOptions.Multiline)]
    private static partial Regex AmmunitionLine();

    [GeneratedRegex(@"^\s*AmmoBoxIndex\s*=\s*(\d+)", RegexOptions.Multiline)]
    private static partial Regex BoxLine();

    [GeneratedRegex(@"^\s*NbWeapons\s*=\s*(\d+)", RegexOptions.Multiline)]
    private static partial Regex CountLine();

    [GeneratedRegex(@"^\s*SoldierCount\s*=\s*(\d+)", RegexOptions.Multiline)]
    private static partial Regex SoldierLine();

    [GeneratedRegex(@"\bTTurret\w+Descriptor\b")]
    internal static partial Regex TurretStart();

    [GeneratedRegex(@"\$/GFX/Weapon/(WeaponDescriptor_\w+)")]
    private static partial Regex WeaponSetUse();
}
