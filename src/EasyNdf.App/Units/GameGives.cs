using System.Globalization;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>What one of WARNO's own specialties gives its units, as Edit Specialty lists it: one line for each value and each ability.</summary>
/// <param name="Values">What it gives besides abilities: its name, and how much of it or which.</param>
/// <param name="Abilities">Its abilities, each with whether only infantry gets it (true), only the other units (false), or all of them (null).</param>
public sealed record GameGives(IReadOnlyList<(string Name, string Amount)> Values, IReadOnlyList<(string Ability, bool? OnInfantry)> Abilities)
{
    /// <summary>Nothing: a specialty that is only an icon, or one of the mod's own.</summary>
    public static GameGives Nothing { get; } = new([], []);

    /// <summary>What WARNO gives the units with a specialty.</summary>
    /// <param name="traits">WARNO's specialties, as learned from its units; null where they are not known.</param>
    /// <param name="specialty">The specialty's code name.</param>
    public static GameGives Of(GameTraits? traits, string specialty) =>
        traits is null ? Nothing : new([.. traits.GiftsOf(specialty).Select(Words)], traits.AbilitiesOf(specialty));

    private static (string Name, string Amount) Words(TraitGift gift)
    {
        string yes = Texts.Get("Units.Ability.Yes");
        return gift.Kind switch
        {
            GiftKind.CarriesInfantry => (Texts.Get("Units.Gives.Carries"), Texts.Get("Units.Gives.Carries.Infantry")),
            GiftKind.CarriesInfantryAndGuns => (Texts.Get("Units.Gives.Carries"), Texts.Get("Units.Gives.Carries.Guns")),
            GiftKind.CarriesAirlifted => (Texts.Get("Units.Gives.Carries"), Texts.Get("Units.Gives.Carries.Airlift")),
            GiftKind.TransportOrders => (Texts.Get("Units.Gives.Orders"), Texts.Get("Units.Gives.Orders.Transport")),
            GiftKind.CanBeAirlifted => (Texts.Get("Units.Gives.CanBeAirlifted"), yes),
            GiftKind.SeatTaken => (Texts.Get("Units.Gives.SeatsTaken"), "= " + gift.Detail),
            GiftKind.CrossesWater => (Texts.Get("Units.Gives.CrossesWater"), yes),
            GiftKind.Terrain => (Texts.Get("Units.Gives.Terrain"), TerrainName(gift.Detail)),
            GiftKind.Strength => (Texts.Get("Units.Stat.Strength"), "+" + gift.Detail),
            GiftKind.ReactiveArmor => (Texts.Get("Units.Gives.ReactiveArmor"), yes),
            GiftKind.HiddenFromSigint => (Texts.Get("Units.Gives.HiddenFromSigint"), yes),
            GiftKind.Levels => (Texts.Get("Units.Gives.Levels"), Texts.Get("Units.Gives.Levels.SpecialForces")),
            GiftKind.ForwardDeployment => (Texts.Get("Units.Pane.ForwardDeploy"),
                "= " + Texts.Get("Units.Metres", ("distance", Texts.Number((long)Math.Round(double.Parse(gift.Detail, CultureInfo.InvariantCulture)))))),
            GiftKind.TakesZones => (Texts.Get("Units.Gives.TakesZones"), yes),
            GiftKind.DiveBombs => (Texts.Get("Units.Gives.Bombing"), Texts.Get("Units.Gives.Bombing.Dive")),
            GiftKind.LevelBombs => (Texts.Get("Units.Gives.Bombing"), Texts.Get("Units.Gives.Bombing.Level")),
            GiftKind.SmokeWeapon => (Texts.Get("Units.Gives.Weapon"), Texts.Get("Units.Gives.Weapon.Smoke")),
            GiftKind.SmokeOrder => (Texts.Get("Units.Gives.Order"), Texts.Get("Units.Ability.Button.Smoke")),
            GiftKind.SoldiersTag => (Texts.Get("Units.Gives.Tag.Infantry"), gift.Detail),
            _ => (Texts.Get("Units.Gives.Tag"), gift.Detail),
        };
    }

    /// <summary>A map of speeds by terrain as the game names it, without what every one's name has: "Mountaineer".</summary>
    private static string TerrainName(string reference)
    {
        string name = reference[(reference.LastIndexOf('/') + 1)..];
        const string end = "TerrainSpeedFactors";
        return name.EndsWith(end, StringComparison.Ordinal) ? name[..^end.Length] : name;
    }
}
