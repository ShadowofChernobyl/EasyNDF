using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;

namespace EasyNdf.App.Divisions;

/// <summary>How the Divisions tab names and counts what the game writes as codes and lists.</summary>
public static class DivisionNames
{
    /// <summary>WARNO's division types, by their key (TypeToken), with the app's text for each.</summary>
    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal)
    {
        ["ARMORED"] = "Divisions.Type.Armored",
        ["MECHANIZ"] = "Divisions.Type.Mechanized",
        ["MOTORIZD"] = "Divisions.Type.Motorized",
        ["AIRBORNE"] = "Divisions.Type.Airborne",
        ["AIRMOBIL"] = "Divisions.Type.Airmobile",
        ["DIVNAVAL"] = "Divisions.Type.Naval",
        ["INFANREG"] = "Divisions.Type.Territorial",
        ["ARMORREC"] = "Divisions.Type.Cavalry",
    };

    /// <summary>A division's type: "ARMORED" is "Armored"; a key the app does not know is shown as it is; empty for none.</summary>
    public static string Type(string token) => Types.TryGetValue(token, out string? key) ? Texts.Get(key) : token;

    /// <summary>
    /// The units in one card at each veterancy level, from the lowest: the units per card times that level's share,
    /// at least one, and 0 where the level is not offered. Steel Division 2 counts units by phase: there, the units in
    /// the first phase the card can be taken in, as its phase letter says. Empty when the division gives no count.
    /// </summary>
    public static IReadOnlyList<int> UnitsAtEachVeterancy(DivisionUnit unit)
    {
        int? perCard = unit.UnitsPerCard ?? (unit.UnitsPerCardByPhase.Count > 0 ? unit.UnitsPerCardByPhase.FirstOrDefault(count => count > 0) : null);
        if (perCard is not int units) return [];
        return [.. unit.VeterancyMultipliers.Select(share => UnitsAt(units, share))];
    }

    /// <summary>
    /// Each level's tooltip on a Steel Division 2 tile's strip: its units per card in each phase, "Veterancy level 2:
    /// 6 / 12 / 0 units per card in phases A / B / C". Null for a game with one number per card, whose tooltips say it.
    /// </summary>
    public static IReadOnlyList<string>? VeterancyTipsByPhase(DivisionUnit unit) =>
        unit.UnitsPerCard is not null || unit.UnitsPerCardByPhase.Count == 0 ? null
            : [.. unit.VeterancyMultipliers.Select((share, level) => Texts.Get("Divisions.Veterancy.CountByPhase.Tip",
                ("level", Texts.Number(level + 1)), ("units", UnitsAtByPhase(unit.UnitsPerCardByPhase, share))))];

    /// <summary>The units in one card at a level with this share in each phase: "6 / 12 / 0".</summary>
    public static string UnitsAtByPhase(IReadOnlyList<int> unitsByPhase, double share) =>
        string.Join(" / ", unitsByPhase.Select(count => Texts.Number(count == 0 ? 0 : UnitsAt(count, share))));

    /// <summary>The units in one card at a level with this share: the units per card times it, at least one; 0 for a level not offered.</summary>
    public static int UnitsAt(int unitsPerCard, double share) =>
        share == 0 ? 0 : Math.Max(1, (int)Math.Round(unitsPerCard * share, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Whether a WARNO card at a level with this share holds no unit although the level is offered: the units per card
    /// times the share rounds to 0 (halves away from 0). From v210942 on, the game refuses to generate a mod with one.
    /// </summary>
    public static bool IsEmptyPack(int unitsPerCard, double share) =>
        share != 0 && Math.Round(unitsPerCard * share, MidpointRounding.AwayFromZero) == 0;

    /// <summary>The smallest share, to two decimals, at which a WARNO card still holds a unit: 0.13 for 4 units per card.</summary>
    public static double LeastShare(int unitsPerCard)
    {
        if (unitsPerCard <= 0) return 0;
        double least = Math.Ceiling(50.0 / unitsPerCard) / 100;
        while (least < 1 && IsEmptyPack(unitsPerCard, least)) least = Math.Round(least + 0.01, 2);
        return Math.Min(least, 1);
    }

    /// <summary>
    /// A share a WARNO card can be given: one that would leave the card with no unit is raised to <see cref="LeastShare"/>;
    /// 0 (the level not offered) and every other share are kept.
    /// </summary>
    public static double HoldingAUnit(int unitsPerCard, double share) => IsEmptyPack(unitsPerCard, share) ? LeastShare(unitsPerCard) : share;

    /// <summary>
    /// The share nearest to one now, to two decimals, at which a card holds more units, or fewer: with 9 units per card,
    /// 0.34 makes 3 units, 0.39 is the nearest that makes 4, and 0.27 the nearest that makes 2. 1 when no higher one
    /// makes more; 0, the level not offered, when no lower one still makes a unit.
    /// </summary>
    /// <param name="unitsPerCard">The units per card; in Steel Division 2 those of each phase, where one of them changing is enough.</param>
    /// <param name="share">The share now, from 0 to 1.</param>
    /// <param name="up">Whether to look for more units, or for fewer.</param>
    public static double NextShare(IReadOnlyList<int> unitsPerCard, double share, bool up)
    {
        static int Rounded(int perCard, double at) => (int)Math.Round(perCard * at, MidpointRounding.AwayFromZero);
        bool IsEmpty(double at) => unitsPerCard.All(perCard => Rounded(perCard, at) == 0);
        int Held(int perCard, double at) => perCard == 0 || IsEmpty(at) ? 0 : UnitsAt(perCard, at);
        int from = up ? (int)Math.Floor(share * 100 + 1e-6) + 1 : (int)Math.Ceiling(share * 100 - 1e-6) - 1;
        for (int hundredths = from; hundredths is > 0 and < 100; hundredths += up ? 1 : -1)
        {
            double at = hundredths / 100.0;
            // the game keeps the share less exactly, so 0.35 of 10 could be 3 units there instead of 4: not one of those
            if (unitsPerCard.Any(perCard => Rounded(perCard, at) != Rounded(perCard, (float)at))) continue;
            if (!up && IsEmpty(at)) return 0;
            if (unitsPerCard.Any(perCard => up ? Held(perCard, at) > Held(perCard, share) : Held(perCard, at) < Held(perCard, share))) return at;
        }
        return up ? 1 : 0;
    }

    /// <summary>The units in one card: "4"; in Steel Division 2, by phase, "6 / 12 / 0".</summary>
    public static string UnitsPerCard(DivisionUnit unit) =>
        unit.UnitsPerCard is int perCard ? Texts.Number(perCard) : string.Join(" / ", unit.UnitsPerCardByPhase.Select(count => Texts.Number(count)));
}
