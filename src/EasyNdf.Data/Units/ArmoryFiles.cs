using EasyNdf.Data.Divisions;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Units;

/// <summary>
/// The WARNO files the Armory's rules are made from besides the units' and divisions' own. With one gone from the game, the
/// rules for it would be left out, or written wrong (armor levels), when a mod's rules are made again: so a mod that needs
/// it is not changed until the app knows where its values went.
/// </summary>
public static class ArmoryFiles
{
    private const string Decks = "Generated/Gameplay/Decks/", Gfx = "Generated/Gameplay/Gfx/";

    private const string DivisionRules = "DivisionRules.ndf", CostMatrix = "DivisionCostMatrix.ndf", DecksFile = "Decks.ndf", CardsFile = "DeckPacks.ndf",
        Serializer = "DeckSerializer.ndf", Resistance = "DamageResistance.ndf", Ammunition = "Ammunition.ndf", Missiles = "AmmunitionMissiles.ndf";

    private const string Interface = "Generated/UserInterface/";

    private static readonly string[] All =
        [Decks + DivisionRules, Decks + CostMatrix, Decks + DecksFile, Decks + CardsFile, Decks + Serializer, Gfx + Resistance, Gfx + UnitChangeRules.LoadoutsFile, Gfx + Ammunition, Gfx + Missiles, Gfx + OnOrder.OrdersFile, Interface + Weapons.WeaponTraitChangeRules.TraitsFile];

    /// <summary>Those the game's files do not have, by name.</summary>
    public static IReadOnlyList<string> MissingFrom(GameDataFiles files) => [.. All.Where(path => !files.Has(path)).Select(path => Path.GetFileName(path))];

    /// <summary>Those a mod's Armory changes are written with, by name.</summary>
    public static IReadOnlySet<string> NeededBy(Mod mod)
    {
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModDivision division in mod.Divisions)
        {
            if (division.IsNew || division.Added.Count > 0 || division.Removed.Count > 0) needed.Add(DivisionRules);
            if (division.IsNew || division.Costs is not null) needed.Add(CostMatrix);
            if (division.IsNew) needed.Add(Serializer);
            if (division.BattlegroupCards is not null || division.BattlegroupName != "" || division.BattlegroupOff || division.BattlegroupGeneration is not null) needed.UnionWith([DecksFile, CardsFile]);
        }
        if (mod.Units.Count > 0) needed.Add(Serializer);
        foreach (UnitValues values in mod.Units.Cast<UnitValues>().Concat(mod.UnitEdits))
        {
            if (values.FrontArmor is not null || values.SideArmor is not null || values.RearArmor is not null || values.TopArmor is not null) needed.Add(Resistance);
            if (values.LoadoutChanges.Count > 0) needed.UnionWith([UnitChangeRules.LoadoutsFile, Ammunition, Missiles]);
            // a trait's effect comes with orders: a transport that can't be told to unload is none
            if (values.ChangesEffects) needed.Add(OnOrder.OrdersFile);
        }
        if (mod.WeaponEdits.Count > 0 || mod.Weapons.Count > 0) needed.UnionWith([Ammunition, Missiles]);
        if (mod.WeaponTraits.Count > 0) needed.Add(Weapons.WeaponTraitChangeRules.TraitsFile);
        return needed;
    }
}
