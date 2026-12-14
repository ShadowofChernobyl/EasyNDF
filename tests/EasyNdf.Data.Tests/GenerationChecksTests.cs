using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

public class GenerationChecksTests
{
    private const string Ammunition = """
        Ammo_Rifle is TAmmunitionDescriptor
        (
            ShotsCountPerSalvo                = 7
        )
        Ammo_Grenade is TAmmunitionDescriptor
        (
            ShotsCountPerSalvo                = 1
        )

        """;

    private const string Weapons = """
        export WeaponDescriptor_Squad_US is TWeaponManagerModuleDescriptor
        (
            TurretDescriptorList = [
                TTurretInfanterieDescriptor
                (
                    MountedWeaponDescriptorList = [
                        TMountedWeaponDescriptor
                        (
                            AmmoBoxIndex = 0
                            Ammunition = $/GFX/Weapon/Ammo_Rifle
                            NbWeapons = 3
                        ),
                        TMountedWeaponDescriptor
                        (
                            AmmoBoxIndex = 0
                            Ammunition = $/GFX/Weapon/Ammo_Grenade
                            NbWeapons = 1
                        ),
                    ]
                ),
            ]
        )

        """;

    private const string Units = """
        export Descriptor_Unit_Squad_US is TEntityDescriptor
        (
            ModulesDescriptors = [
                TInfantrySquadModuleDescriptor
                (
                    SoldierCount = 5
                ),
                TModuleSelector ( Default = $/GFX/Weapon/WeaponDescriptor_Squad_US ),
            ]
        )
        export Descriptor_Unit_Other_US is TEntityDescriptor
        (
            ModulesDescriptors = [ $/GFX/Weapon/WeaponDescriptor_Squad_US ]
        )

        """;

    [Fact]
    public void Weapons_sharing_a_box_with_other_shots_a_salvo_are_found_with_their_ammunitions()
    {
        MixedShotsBox box = Assert.Single(GenerationChecks.MixedShots(Weapons, GenerationChecks.ShotsPerSalvo([Ammunition])));
        Assert.Equal(("WeaponDescriptor_Squad_US", 0), (box.Loadout, box.Box));
        Assert.Equal([("Ammo_Rifle", 7d), ("Ammo_Grenade", 1d)], box.Shots);
        Assert.Empty(GenerationChecks.MixedShots(Weapons.Replace("AmmoBoxIndex = 0\n                    Ammunition = $/GFX/Weapon/Ammo_Grenade", "AmmoBoxIndex = 1\n                    Ammunition = $/GFX/Weapon/Ammo_Grenade", StringComparison.Ordinal),
            GenerationChecks.ShotsPerSalvo([Ammunition])));
    }

    [Fact]
    public void A_squad_with_fewer_weapons_than_soldiers_is_found_and_a_unit_with_no_soldiers_is_not()
    {
        ShortSquad squad = Assert.Single(GenerationChecks.TooFewWeapons(Units, GenerationChecks.WeaponCounts(Weapons)));
        Assert.Equal(new ShortSquad("Descriptor_Unit_Squad_US", "WeaponDescriptor_Squad_US", 4, 5), squad);
        Assert.Empty(GenerationChecks.TooFewWeapons(Units.Replace("SoldierCount = 5", "SoldierCount = 4", StringComparison.Ordinal), GenerationChecks.WeaponCounts(Weapons)));
    }

    [Fact]
    public void The_games_own_files_have_none_of_these_problems()
    {
        const string gameplay = @"E:\Steam\steamapps\common\WARNO212400\Mods\ArmaMarshall\GameData\Generated\Gameplay";
        if (!Directory.Exists(gameplay)) return;
        string weapons = File.ReadAllText(Path.Combine(gameplay, "Gfx", "WeaponDescriptor.ndf"));
        Dictionary<string, double> shots = GenerationChecks.ShotsPerSalvo([File.ReadAllText(Path.Combine(gameplay, "Gfx", "Ammunition.ndf")), File.ReadAllText(Path.Combine(gameplay, "Gfx", "AmmunitionMissiles.ndf"))]);
        Assert.True(shots.Count > 1000);
        Assert.Empty(GenerationChecks.MixedShots(weapons, shots));
        Dictionary<string, int> counts = GenerationChecks.WeaponCounts(weapons);
        Assert.True(counts.Count > 1000);
        Assert.Empty(GenerationChecks.TooFewWeapons(File.ReadAllText(Path.Combine(gameplay, "TacticalUnits.ndf")), counts));
    }
}
