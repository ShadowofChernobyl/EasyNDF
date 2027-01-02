using System.Text;
using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;
using EasyNdf.Engine;
using EasyNdf.Engine.Mods;
using EasyNdf.Engine.Rules;

namespace EasyNdf.Data.Tests;

/// <summary>
/// Weapon traits with what stands behind them: the game's, given and taken with their ticks, and the mod's own, on the weapons,
/// on the units that carry them and where the weapons hit. The rules are run on made-up game files, and what those then say
/// is what the Armory shows.
/// </summary>
public class WeaponTraitTests
{
    internal const string Gun = "Ammo_Canon_AP_1", Shell = "Ammo_Canon_HE_1", Missile = "Ammo_ATGM_1", NearShell = "Ammo_Canon_HE_2", FarShell = "Ammo_Howz_1", Tank = "Descriptor_Unit_Tank_US", OtherTank = "Descriptor_Unit_Other_US", Howitzer = "Descriptor_Unit_Howitzer_US";

    /// <summary>The missile without Fire and forget, and the far shell as an artillery piece fires it.</summary>
    private const string OldMissile = "missile", Guided = "guided";

    private static string Ammunition(string name, string family, int level, string kind, bool pierces, bool moves, string more = "") => $$"""

        {{name}} is TAmmunitionDescriptor
        (
            Arme = TDamageTypeRTTI(Family={{family}} Index={{level}})
            ProjectileType = EProjectileType/{{kind}}
            PhysicalDamages = 2.0
            SuppressDamages = 100.0
            MaximumRangeGRU = 2000
            HitRollRuleDescriptor = TDiceHitRollRuleDescriptor
            (
                BaseHitValueModifiers = [ (EBaseHitValueModifier/Idling, 60), (EBaseHitValueModifier/Moving, {{(moves ? 45 : 0)}}) ]
            )
            AimingTime = 2.0
            TimeBetweenTwoSalvos = 10.0
            ShotsCountPerSalvo = 1
            SupplyCost = 5.0
            CanShootWhileMoving = {{(moves ? "True" : "False")}}
            HasDeploymentTime = False
            PiercingWeapon = {{(pierces ? "True" : "False")}}
            TandemCharge = False
            DamageTypeEvolutionOverRangeDescriptor = nil
            FireDescriptor = nil
            SmokeDescriptor = nil
            TirIndirect = False
            MinMaxCategory = MinMax_CanonAP
            {{more}}
        )
        """;

    private static readonly string AmmunitionText = Ammunition(Gun, "DamageFamily_ap", 20, "Obus", pierces: true, moves: false) + Ammunition(Shell, "DamageFamily_he", 1, "Obus", pierces: false, moves: true)
        + Ammunition("Ammo_Canon_AP_2", "DamageFamily_ap_missile", 12, "Obus", pierces: true, moves: true)
        + Ammunition(Missile, "DamageFamily_ap_missile", 15, "GuidedMissile", pierces: true, moves: false, "IsFireAndForget = True\n            MissileDescriptor = ~/Descriptor_Missile_One") + Ammunition(TraitZone.BurnMadeFrom, "DamageFamily_flamme", 1, "Fake", false, true)
        + Ammunition(NearShell, "DamageFamily_he", 1, "Obus", pierces: false, moves: true, "MinimumRangeGRU = 35\n            CanShootOnPosition = False")
        + Ammunition(FarShell, "DamageFamily_he", 1, "Obus", pierces: false, moves: false, "MinimumRangeGRU = 2000\n            CanShootOnPosition = True\n            NbSalvosShootOnPosition = 1");

    private static string Unit(string name, params string[] tags) => $$"""

        export {{name}} is TEntityDescriptor
        (
            ModulesDescriptors = [
                TTypeUnitModuleDescriptor( Coalition = TWargameCoalition/NATO MotherCountry = 'US' ),
                TTagsModuleDescriptor( TagSet = [{{string.Join(", ", tags.Select(tag => "\"" + tag + "\""))}}] ),
                TGenericMovementModuleDescriptor( MaxSpeedInKmph = 60 ), TLandMovementModuleDescriptor( SpeedBonusFactorOnRoad = 1.0 ),
                $/GFX/Weapon/{{name.Replace("Descriptor_Unit", "WeaponDescriptor")}},
                TOrderableModuleDescriptor( ValidOrders = ~/{{name.Replace("Descriptor_Unit", "Descriptor_OrderAvailability")}} ),
                TOrderConfigModuleDescriptor( UnlockableOrders = ~/{{name.Replace("Descriptor_Unit", "Descriptor_OrderAvailability")}} ),
                TProductionModuleDescriptor( FactoryType = Factory/Tanks ProductionRessourcesNeeded = MAP [ ($/GFX/Resources/Resource_CommandPoints, 200) ] ),
            ]
        )
        """;

    private static string Mounted(string weapon, string traits) =>
        $"TMountedWeaponDescriptor( Ammunition = $/GFX/Weapon/{weapon} NbWeapons = 1 Name = 'GUNNAME' InterfaceWeaponTexture = 'Texture_Interface_Weapon_X' TraitsToken = [{traits}] ), ";

    private static string Loadout(string name, params string[] mounts) => $$"""

        export {{name}} is TWeaponManagerModuleDescriptor
        (
            Salves = [ 10, 10 ]
            TurretDescriptorList = [ TTurretTwoAxisDescriptor( MountedWeaponDescriptorList = [ {{string.Concat(mounts)}} ] ) ]
        )
        """;

    internal static Dictionary<string, string> Files() => new()
    {
        ["Generated/Gameplay/TacticalUnits.ndf"] = Unit(Tank, "Char") + Unit(OtherTank, "Char") + Unit("Descriptor_Unit_Radar_US", "AA_radar") + Unit(Howitzer, "Artillerie"),
        ["Generated/Gameplay/Gfx/OrderAvailability_Tactic.ndf"] = string.Join("\n", new[] { "Tank_US", "Other_US", "Radar_US" }.Select(unit => $"Descriptor_OrderAvailability_{unit} is [EOrderType/Stop, EOrderType/Move]"))
            + "\nDescriptor_OrderAvailability_Howitzer_US is [EOrderType/Stop, EOrderType/ShootOnPositionSmoke]\n",
        ["Generated/Gameplay/Gfx/WeaponDescriptor.ndf"] = Loadout("WeaponDescriptor_Tank_US", Mounted(Gun, "\"STAT\", \"KINETIC\""), Mounted(Shell, "\"MOTION\""))
            + Loadout("WeaponDescriptor_Other_US", Mounted(Gun, "\"STAT\", \"KINETIC\"")) + Loadout("WeaponDescriptor_Radar_US", Mounted(Missile, "\"STAT\", \"HEAT\", \"F&F\""), Mounted("Ammo_Canon_AP_2", "\"MOTION\", \"HEAT\"")) + Loadout("WeaponDescriptor_Howitzer_US", Mounted(FarShell, "\"STAT\"")),
        ["Generated/Gameplay/Gfx/Ammunition.ndf"] = AmmunitionText,
        ["Generated/Gameplay/Gfx/AmmunitionMissiles.ndf"] = "",
        ["Generated/Gameplay/Gfx/DamageResistance.ndf"] = """
            private DamageResistanceParams is TGameplayDamageResistanceContainer
            (
                DamageFamilyCounts = [ (DamageFamily_ap, 40), (DamageFamily_ap_missile, 40), (DamageFamily_he, 1), (DamageFamily_thermobarique, 1), (DamageFamily_flamme, 1) ]
            )
            """,
        ["Generated/Gameplay/Gfx/CapaciteList.ndf"] = "", ["Generated/Gameplay/Gfx/FireDescriptor.ndf"] = "", ["Generated/Gameplay/Effects/EffetsSurUnite.ndf"] = "",
        ["Generated/Gameplay/Gfx/ConditionsDescriptor.ndf"] = "",
        ["Generated/UserInterface/WeaponTraits.ndf"] = "WeaponTraits is TWeaponTraitsContainer\n(\n    Descriptors = MAP\n    [\n"
            + string.Join("", new[] { "STAT", "MOTION", "KINETIC", "HEAT", "F&F", "RADAR" }.Select(trait => $"        (\n            \"{trait}\",\n            TWeaponTraitDescriptor\n            (\n                TraitTextureName = \"Texture_Trait_Icon_{trait.Replace("&", "")}\"\n                TraitHintTitleToken = \"T{trait.Replace("&", "")}\"\n                TraitHintBodyToken = \"B{trait.Replace("&", "")}\"\n                ShowAsFilterInShowroom = True\n            )\n        ),\n")) + "    ]\n)",
        ["UserInterface/Use/Common/BUCKTextureBank.ndf"] = "Base_AdditionalTextureBank is TBUCKToolAdditionalTextureBank\n(\n    Textures = MAP [\n        (\"Texture_Trait_Icon_STAT\", MAP [(~/ComponentState/Normal, TUIResourceTexture( FileName='GameData:/Assets/2D/Interface/Common/traits/STAT.png' )), ] ),\n    ]\n)",
        ["UserInterface/Use/InGame/UISpecificUnitInfoSingleWeaponPanelView.ndf"] = """
            WeaponTraitList is BUCKRackDescriptor
            (
                BladeDescriptor = BUCKContainerDescriptor
                (
                    ComponentFrame = TUIFramePropertyRTTI( RelativeWidthHeight = [0.0, 1.0] MagnifiableWidthHeight = [SingleWeaponColumnWidth div 3.0, 0.0] )
                    Components = [ BUCKTextureDescriptor( ElementName = "WeaponTraitIconTexture" TextureFrame = TUIFramePropertyRTTI( RelativeWidthHeight = [1.0, 1.0] ) ) ]
                )
                ForegroundComponents = [ BUCKListDescriptor( Elements = [ BUCKListElementDescriptor( A = 1 ), BUCKListElementDescriptor( A = 2 ), BUCKListElementDescriptor( A = 3 ) ] ) ]
            )
            """,
    };

    internal static readonly GameTexts Words = GameTexts.FromPairs([("TKINETIC", "Kinetic"), ("BKINETIC", "Pierces armor.\\nWeaker with range.")]);

    private static UnitCatalog Read(string zip, IReadOnlyList<ChangedFile>? changed = null)
    {
        using var files = new GameDataFiles(zip, null, changed);
        return UnitReader.Read(files, GameTitle.Warno, Words);
    }

    private static (string Zip, UnitCatalog Game) Game(TemporaryFolder temp, Dictionary<string, string>? files = null)
    {
        string zip = Path.Combine(temp.Path, "base.zip");
        GameFileWriters.BaseZip(zip, files ?? Files());
        return (zip, Read(zip));
    }

    internal static void Update(Mod mod, UnitCatalog game) => ArmoryPresets.Update(mod, [], new TextCatalog(), unit => unit, part => part.ToString(), gameUnits: game.Units, gameWeapons: game.Weapons,
        gameLoadouts: game.Loadouts, armorLevels: game.ArmorLevels, gameTraits: game.Traits);

    /// <summary>The mod's rules run on the game's files, as the export does, and the files read again.</summary>
    private static (UnitCatalog Catalog, Dictionary<string, string> Files) Exported(Mod mod, string zip, UnitCatalog game, Dictionary<string, string>? files = null)
    {
        Update(mod, game);
        var rules = new JsonArray([.. ArmoryPresets.RulesOf(mod).Select(rule => rule!.DeepClone())]);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var changed = new List<ChangedFile>();
        foreach ((string path, string text) in files ?? Files())
        {
            JsonArray own = DivisionChangeRules.ForFile(rules, Path.GetFileName(path));
            texts[Path.GetFileName(path)] = text;
            if (own.Count == 0) continue;
            var engine = new NdfEngine();
            engine.Load(text);
            RunResult result = engine.Run(RuleLoading.LoadForEngine(own), new RunOptions());
            Assert.Equal("", result.ParseError);
            Assert.All(result.Stats.Where(rule => rule.Kind is "Edit" or "Clone" or "Replace"), rule => Assert.True(rule.Matched > 0 && rule.Skipped == 0, rule.Name + " matched " + rule.Matched));
            texts[Path.GetFileName(path)] = result.Text!;
            changed.Add(new ChangedFile("C:/Mod/GameData/" + path, result.Text!));
        }
        return (Read(zip, changed), texts);
    }

    internal static Weapon Of(UnitCatalog catalog, string weapon) => catalog.Weapons!.Single(each => each.Descriptor == weapon);

    private static Unit UnitOf(UnitCatalog catalog, string unit) => catalog.Units.Single(each => each.Descriptor == unit);

    private static string Describe(Weapon weapon) => string.Join(" ", weapon.DamageFamily, weapon.DamageLevel, weapon.Damage, weapon.Suppression, weapon.AccuracyStopped, weapon.AccuracyMoving, weapon.AimingTime, weapon.Reload,
        weapon.Kind, "[" + string.Join(",", weapon.Traits) + "]", string.Join("|", weapon.FileValues.Where(value => value.Key != "DescriptorId").OrderBy(value => value.Key, StringComparer.Ordinal).Select(value => value.Key + "=" + value.Value)));

    internal static WeaponEdit Ticked(Mod mod, UnitCatalog game, string weapon, string[] traits, string[]? given = null, string[]? taken = null)
    {
        WeaponEdit edit = WeaponEdit.For(mod, weapon);
        edit.Traits = traits.SequenceEqual(Of(game, weapon).Traits) ? null : traits;
        (edit.EffectsGiven, edit.EffectsTaken) = (given, taken);
        return edit;
    }

    // ---- the game's traits ----

    [Fact]
    public void A_game_trait_ticked_brings_its_values_and_those_the_files_then_have_are_the_ones_shown()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        // High-explosive Anti-tank in place of Kinetic, Motion in place of Static, Radar, which the weapon has no line for; Fire and forget off the missile
        Ticked(mod, game, Gun, ["HEAT", "MOTION", "RADAR"], given: ["HEAT", "MOTION", "RADAR"], taken: ["STAT", "KINETIC"]);
        Ticked(mod, game, Missile, ["STAT", "HEAT"], taken: ["F&F"]);

        UnitCatalog exported = Exported(mod, zip, game).Catalog;
        UnitCatalog shown = ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog;

        foreach (Weapon weapon in shown.Weapons!) Assert.Equal(Describe(weapon), Describe(Of(exported, weapon.Descriptor)));
        Weapon gun = Of(exported, Gun);
        Assert.Equal(("ap_missile", "True", "Guidance_Radar"), (gun.DamageFamily, gun.FileValue("CanShootWhileMoving"), gun.FileValue("Guidance")));
        // three quarters of its standing accuracy, as the game's guns that fire on the move keep
        Assert.Equal((60.0, 45.0), (gun.AccuracyStopped, gun.AccuracyMoving));
        Assert.Null(Of(exported, Missile).FileValue("IsFireAndForget"));
        // the units of a radar weapon get the tag electronic warfare looks for
        Assert.Contains("AA_radar", UnitOf(exported, Tank).Tags);
        Assert.Contains("AA_radar", UnitOf(exported, OtherTank).Tags);
    }

    [Theory]
    [InlineData("MOTION", Gun), InlineData("STAT", Shell), InlineData("KINETIC", "Ammo_Canon_AP_2"), InlineData("HEAT", Gun), InlineData("TANDEM", "Ammo_Canon_AP_2"), InlineData("F&F", OldMissile), InlineData("manual", Missile)]
    [InlineData("SACLOS", Missile), InlineData("semiAuto", Missile), InlineData("RADAR", Gun), InlineData("sead", OldMissile), InlineData("thermobaric", Shell), InlineData("CLGP", Guided), InlineData("OTA", Gun), InlineData("napalm", Shell), InlineData("smoke", NearShell)]
    public void What_a_trait_is_said_to_set_is_what_ticking_it_changes(string trait, string on)
    {
        using var temp = new TemporaryFolder();
        UnitCatalog game = Game(temp).Game;
        var workings = new TraitWorkings(game.Weapons!, game.ArmorLevels);
        Weapon before = on == OldMissile ? Of(game, Missile).WithoutFileValue("IsFireAndForget") : on == Guided ? Of(game, FarShell).WithFileValue("TirIndirect", "True").WithFileValue("ProjectileType", "EProjectileType/Artillerie") : Of(game, on);
        // what brings the trait's whole effect to light
        if (trait == "HEAT") before = before.WithFileValue("DamageTypeEvolutionOverRangeDescriptor", "~/DamageTypeEvolutionOverRangeDescriptor_AP1_1Km");
        Assert.True(workings.Fits(trait, before));
        Assert.False(workings.IsOn(trait, before));

        Weapon with = workings.Give(trait, before);

        string? Value(Weapon weapon, string field) => WeaponStat.Of(field) is WeaponStat stat ? stat.Read(weapon)?.ToString(System.Globalization.CultureInfo.InvariantCulture) : WeaponChoice.Of(field)?.IsSwitch == true ? weapon.FileValue(field) ?? WeaponChoice.Off : weapon.FileValue(field);
        IReadOnlyList<TraitSet> sets = TraitWorkings.Sets(trait);
        foreach (TraitSet set in sets)
        {
            string? now = Value(with, set.Field);
            if (set.Written is not null) Assert.Equal(set.Written, now);
            else if (set.Number is double number) Assert.Equal(number, double.Parse(now!, System.Globalization.CultureInfo.InvariantCulture));
            else Assert.Equal(workings.MovingAccuracy(before), with.AccuracyMoving);
        }
        // and nothing else changes, but for the salvos at a place, which the switch for it always brings along
        HashSet<string> said = [.. sets.Select(set => set.Field), "NbSalvosShootOnPosition"];
        Assert.Equal(before.FileValues.Where(value => !said.Contains(value.Key)).OrderBy(value => value.Key, StringComparer.Ordinal), with.FileValues.Where(value => !said.Contains(value.Key)).OrderBy(value => value.Key, StringComparer.Ordinal));
        Assert.All(WeaponStat.All.Where(stat => !said.Contains(stat.Field)), stat => Assert.Equal(stat.Read(before), stat.Read(with)));
    }

    [Fact]
    public void Every_trait_with_an_effect_says_what_it_sets()
    {
        Assert.All(TraitWorkings.Names, trait => Assert.NotEmpty(TraitWorkings.Sets(trait)));
        Assert.Empty(TraitWorkings.Sets("IND"));
    }

    [Fact]
    public void A_shell_given_smoke_can_be_fired_at_a_place_and_never_counts_as_a_smoke_launcher()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        foreach (string shell in new[] { NearShell, FarShell }) Ticked(mod, game, shell, ["smoke"], given: ["smoke"]);

        UnitCatalog exported = Exported(mod, zip, game).Catalog;

        // WARNO takes a smoke round that starts at 88 or nearer for the vehicle's own smoke, fired right in front of it
        Assert.Equal((100.0, "True", "1"), (Of(exported, NearShell).MinimumRange, Of(exported, NearShell).FileValue("CanShootOnPosition"), Of(exported, NearShell).FileValue("NbSalvosShootOnPosition")));
        Assert.Equal((2000.0, "True", "1"), (Of(exported, FarShell).MinimumRange, Of(exported, FarShell).FileValue("CanShootOnPosition"), Of(exported, FarShell).FileValue("NbSalvosShootOnPosition")));
        Assert.All(new[] { NearShell, FarShell }, shell => Assert.EndsWith("Smoke_Fumi120mm", Of(exported, shell).FileValue("SmokeDescriptor")));
    }

    /// <summary>The files with a smoke shell of the game's own, the far one: the howitzer has the two orders that fire it, which always go together.</summary>
    private static Dictionary<string, string> WithSmokeShell()
    {
        const string ammunition = "Generated/Gameplay/Gfx/Ammunition.ndf", orders = "Generated/Gameplay/Gfx/" + OnOrder.OrdersFile, none = "SmokeDescriptor = nil";
        Dictionary<string, string> files = Files();
        string text = files[ammunition];
        int at = text.IndexOf(none, text.IndexOf(FarShell + " is", StringComparison.Ordinal), StringComparison.Ordinal);
        files[ammunition] = text[..at] + "SmokeDescriptor = $/GFX/Weapon/Descriptor_Smoke_Test" + text[(at + none.Length)..];
        files[orders] = files[orders].Replace("EOrderType/ShootOnPositionSmoke]", "EOrderType/ShootOnPositionSmoke, EOrderType/ShootOnPositionWithoutCorrectionSmoke]", StringComparison.Ordinal);
        return files;
    }

    [Fact]
    public void A_smoke_weapon_put_on_a_unit_brings_the_orders_that_fire_it()
    {
        using var temp = new TemporaryFolder();
        Dictionary<string, string> files = WithSmokeShell();
        (string zip, UnitCatalog game) = Game(temp, files);
        UnitEdit Given(params LoadoutChange[] changes) => new() { Descriptor = OtherTank, LoadoutFrom = "WeaponDescriptor_Other_US", LoadoutChanges = [.. changes] };
        static LoadoutChange Added(string weapon) => new(LoadoutChange.Add, 0, 1, weapon, LoadoutRules.NewMountText(weapon, "FireEffect_X"), 5);
        IReadOnlyList<string> Orders(Mod mod, string unit = OtherTank) => UnitOf(Exported(mod, zip, game, files).Catalog, unit).Build!.Orders;
        string[] smoke = ["Stop", "Move", "ShootOnPositionSmoke", "ShootOnPositionWithoutCorrectionSmoke"];

        var mod = new Mod { Name = "My mod", UnitEdits = [Given(Added(FarShell))] };
        Assert.Equal(smoke, Orders(mod));
        Assert.Equal(["Stop", "Move"], Orders(mod, Tank));
        // kept by hand, they are not put in a second time
        MakeAllEditable(mod, game, UnitChangeRules.UnitKey);
        Assert.Equal(smoke, Orders(mod));

        Assert.Equal(smoke, Orders(new Mod { Name = "My mod", UnitEdits = [Given(new LoadoutChange(LoadoutChange.Swap, 0, 0, FarShell))] }));
        // a copy of it, and a weapon without smoke
        ModWeapon copy = new() { Descriptor = "Ammo_EZ_Smoke", MadeFrom = FarShell, File = "Ammunition.ndf", Name = "Smoke" };
        Assert.Equal(smoke, Orders(new Mod { Name = "My mod", Weapons = [copy], UnitEdits = [Given(Added("Ammo_EZ_Smoke"))] }));
        Assert.Equal(["Stop", "Move"], Orders(new Mod { Name = "My mod", UnitEdits = [Given(Added(Shell))] }));
        // the unit that has it from the game is left as it is
        Assert.Equal(["Stop", "ShootOnPositionSmoke", "ShootOnPositionWithoutCorrectionSmoke"], Orders(mod, Howitzer));
    }

    [Fact]
    public void A_trait_ticked_before_traits_had_effects_only_shows_its_icon()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        Ticked(mod, game, Gun, ["KINETIC", "MOTION"]);

        Weapon gun = Of(Exported(mod, zip, game).Catalog, Gun);

        Assert.Equal(["KINETIC", "MOTION"], gun.Traits);
        Assert.Equal("False", gun.FileValue("CanShootWhileMoving"));
    }

    [Fact]
    public void A_value_the_user_gave_the_weapon_stays_and_a_trait_it_cannot_have_does_nothing()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        WeaponEdit edit = Ticked(mod, game, Gun, ["KINETIC", "MOTION", "F&F"], given: ["MOTION", "F&F"]);
        edit.Give(WeaponField.AccuracyMoving, 25);

        Weapon gun = Of(Exported(mod, zip, game).Catalog, Gun);

        Assert.Equal((25.0, "True"), (gun.AccuracyMoving, gun.FileValue("CanShootWhileMoving")));
        // only guided missiles are fire and forget
        Assert.Null(gun.FileValue("IsFireAndForget"));
    }

    // ---- traits of the mod's own ----

    internal static ModWeaponTrait Overcharged() => new()
    {
        Name = "overcharged", Title = "Overcharged", Description = "A bigger charge", GameTexture = "Texture_Trait_Icon_HEAT",
        Values = [new(WeaponField.Damage, SpecialtyValue.Multiply, 1.5), new(WeaponField.Reload, SpecialtyValue.Add, 2), new(WeaponField.Damage, SpecialtyValue.Set, 4), new("TandemCharge", SpecialtyValue.Set, 0, "True")],
        UnitValues = [new(UnitField.Cost, SpecialtyValue.Add, 10)], UnitAbilities = ["Choc"],
    };

    [Fact]
    public void A_trait_of_the_mods_own_changes_its_weapon_and_every_unit_that_carries_it()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        // a value of the unit's own wins over the trait's
        mod.UnitEdits.Add(new UnitEdit { Descriptor = OtherTank, Cost = 250 });
        mod.Units.Add(new ModUnit { Descriptor = "Descriptor_Unit_EZ_Tank_US", Name = "EZ TANK", MadeFrom = Tank });

        (UnitCatalog exported, Dictionary<string, string> files) = Exported(mod, zip, game);
        UnitCatalog shown = ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog;

        Assert.Equal(Describe(Of(shown, Gun)), Describe(Of(exported, Gun)));
        // set first, then added to, then multiplied: 4 x 1.5
        Assert.Equal((6.0, 12.0, "True"), (Of(exported, Gun).Damage, Of(exported, Gun).Reload, Of(exported, Gun).FileValue("TandemCharge")));
        Assert.Equal((210, 250, 210, 200), (UnitOf(exported, Tank).Cost, UnitOf(exported, OtherTank).Cost, UnitOf(exported, "Descriptor_Unit_EZ_Tank_US").Cost, UnitOf(exported, "Descriptor_Unit_Radar_US").Cost));
        Assert.All(new[] { Tank, OtherTank, "Descriptor_Unit_EZ_Tank_US" }, unit => Assert.Equal(["Choc", "Choc_feedback"], UnitOf(exported, unit).Abilities));
        Assert.Contains("(\"overcharged\", TWeaponTraitDescriptor(TraitTextureName = \"Texture_Trait_Icon_HEAT\"", files["WeaponTraits.ndf"], StringComparison.Ordinal);
        var effects = new UnitEffects(mod, game.Units, game.Weapons, game.Loadouts, game.ArmorLevels);
        Assert.Equal(210, effects.GivenToUnit(null, UnitOf(game, Tank)).Apply(UnitOf(game, Tank)).Cost);
        Assert.Equal(210, effects.CopyMade(mod.Units[0], UnitOf(game, Tank)).Cost);
    }

    [Fact]
    public void A_missile_only_goes_on_a_guided_missile_which_the_same_trait_can_make_of_a_gun()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        Weapon Gun_with(params TraitValue[] values)
        {
            var mod = new Mod { Name = "My mod", WeaponTraits = [new ModWeaponTrait { Name = "rocket", Title = "Rocket", Values = [.. values] }] };
            Ticked(mod, game, Gun, ["KINETIC", "rocket"], given: ["rocket"]);
            return Effects(mod, game).With(Gun)!;
        }
        var missile = new TraitValue("MissileDescriptor", SpecialtyValue.Set, 0, "~/Descriptor_Missile_Two");
        var kind = new TraitValue("ProjectileType", SpecialtyValue.Set, 0, "EProjectileType/GuidedMissile");

        Assert.Null(Gun_with(missile).FileValue("MissileDescriptor"));
        Assert.Equal("~/Descriptor_Missile_Two", Gun_with(missile, kind).FileValue("MissileDescriptor"));
        // a kind alone brings the missile most of the game's have
        Assert.Equal("~/Descriptor_Missile_One", Gun_with(kind).FileValue("MissileDescriptor"));
    }

    [Fact]
    public void A_copy_has_the_effects_of_its_original_but_for_those_taken_from_it()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Same", MadeFrom = Gun, File = "Ammunition.ndf", Name = "SAME" });
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Plain", MadeFrom = Gun, File = "Ammunition.ndf", Name = "PLAIN", Traits = ["STAT", "KINETIC"], EffectsTaken = ["overcharged"], Loadouts = ["WeaponDescriptor_Other_US"] });

        UnitCatalog exported = Exported(mod, zip, game).Catalog;
        UnitCatalog shown = ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog;

        Assert.Equal((6.0, 2.0), (Of(exported, "Ammo_EZ_Same").Damage, Of(exported, "Ammo_EZ_Plain").Damage));
        foreach (string copy in new[] { "Ammo_EZ_Same", "Ammo_EZ_Plain" }) Assert.Equal(Of(shown, copy).Reload, Of(exported, copy).Reload);
        // the unit that carries the plain one is left as it was
        Assert.Equal((210, 200), (UnitOf(exported, Tank).Cost, UnitOf(exported, OtherTank).Cost));
        Assert.Equal(["STAT", "KINETIC"], Of(exported, "Ammo_EZ_Plain").Traits);
    }

    /// <summary>The unit's pane warns when a button hides another order: also for the buttons of abilities its weapons' traits bring.</summary>
    [Fact]
    public void A_button_a_weapon_trait_brings_is_known_to_hide_another()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        ModAbility[] buttons = [.. new[] { "one", "two" }.Select(name => new ModAbility { Name = name, Title = name, Starts = ModAbility.Order, ButtonSpot = 2, TargetEffects = [new AbilityEffect("Kill")] })];
        ModWeaponTrait trait = Overcharged();
        trait.UnitAbilities = [.. buttons.Select(button => button.AbilityName)];
        var mod = new Mod { Name = "My mod", Abilities = [.. buttons], WeaponTraits = [trait] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        var effects = new UnitEffects(mod, game.Units, game.Weapons, game.Loadouts, game.ArmorLevels);
        IReadOnlyDictionary<string, int> spots = OnOrder.SpotsOf(mod, game.Units, effects);

        Assert.Equal("one", Assert.Single(OnOrder.HiddenOn(UnitOf(game, Tank), mod, spots, effects)).Other?.Name);
        Assert.Empty(OnOrder.HiddenOn(UnitOf(game, Tank), mod, spots));
    }

    /// <summary>The value typed in for the original stays against the traits both have; one ticked on the copy itself works on it, and a copy of that one is the same.</summary>
    [Fact]
    public void A_value_typed_in_for_the_original_stays_in_its_copy_until_the_copy_has_a_trait_of_its_own()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        ModWeaponTrait doubled = new() { Name = "doubled", Title = "Doubled", GameTexture = "Texture_Icon", Values = [new(WeaponField.Damage, SpecialtyValue.Multiply, 2)] };
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged(), doubled] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]).Give(WeaponField.Damage, 5);
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Same", MadeFrom = Gun, File = "Ammunition.ndf", Name = "SAME" });
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Ticked", MadeFrom = Gun, File = "Ammunition.ndf", Name = "TICKED", Traits = ["STAT", "KINETIC", "overcharged", "doubled"], EffectsGiven = ["doubled"] });
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Third", MadeFrom = "Ammo_EZ_Ticked", File = "Ammunition.ndf", Name = "THIRD" });

        UnitCatalog exported = Exported(mod, zip, game).Catalog;
        UnitCatalog shown = ModWeaponView.Apply(mod, game, game, new TextCatalog()).Catalog;

        foreach (UnitCatalog each in new[] { exported, shown })
            Assert.Equal((5.0, 5.0, 10.0, 10.0), (Of(each, Gun).Damage, Of(each, "Ammo_EZ_Same").Damage, Of(each, "Ammo_EZ_Ticked").Damage, Of(each, "Ammo_EZ_Third").Damage));
    }

    [Fact]
    public void A_change_to_a_game_trait_reaches_every_weapon_that_has_it_and_their_units()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        ModWeaponTrait kinetic = ModWeaponTrait.FromGame(game.Traits!["KINETIC"]);
        (kinetic.IsAsGame, kinetic.Values, kinetic.UnitValues) = (false, [new(WeaponField.Damage, SpecialtyValue.Multiply, 2)], [new(UnitField.Cost, SpecialtyValue.Multiply, 1.1)]);
        kinetic.ListInTooltip = true;
        mod.WeaponTraits.Add(kinetic);

        (UnitCatalog exported, Dictionary<string, string> files) = Exported(mod, zip, game);

        Assert.Equal((4.0, 2.0), (Of(exported, Gun).Damage, Of(exported, Shell).Damage));
        Assert.Equal((220, 220, 200), (UnitOf(exported, Tank).Cost, UnitOf(exported, OtherTank).Cost, UnitOf(exported, "Descriptor_Unit_Radar_US").Cost));
        // the game's name keeps its line, and so every language; the text with the list is the mod's
        Assert.Contains("TraitHintTitleToken = \"TKINETIC\"", files["WeaponTraits.ndf"], StringComparison.Ordinal);
        Assert.Contains("TraitHintBodyToken = \"" + WeaponTraitChangeRules.BodyToken("KINETIC") + "\"", files["WeaponTraits.ndf"], StringComparison.Ordinal);
        Assert.Equal("Pierces armor.\nWeaker with range. Damage x2, Cost x1.1.", WeaponTraitChangeRules.BodyText(kinetic));
        ModWeaponView.Result shown = ModWeaponView.Apply(mod, game, game, new TextCatalog());
        Assert.Contains(shown.WeaponMarks, mark => mark.Shown.Descriptor == Gun && mark.RuleByField.ContainsKey(WeaponField.Damage));
    }

    // ---- where the weapon hits ----

    [Fact]
    public void Abilities_left_where_a_weapon_hits_are_written_once_each_with_its_own_time()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        ModAbility Ability(string name) => new() { Name = name, Title = name, RangeGru = 150, TargetEffects = [new AbilityEffect("Speed", AbilityEffect.Multiply, 0)] };
        ModWeaponTrait jam = new() { Name = "jam", Title = "Jam", GameTexture = "Texture_Trait_Icon_HEAT", Impact = [new("stop", 10), new("slow", 4), new("gone", 5)] };
        var mod = new Mod { Name = "My mod", Abilities = [Ability("stop"), Ability("slow")], WeaponTraits = [jam] };
        foreach (string weapon in new[] { Gun, Shell }) Ticked(mod, game, weapon, [.. Of(game, weapon).Traits, "jam"], given: ["jam"]);

        (UnitCatalog exported, Dictionary<string, string> files) = Exported(mod, zip, game);

        Assert.All(new[] { Gun, Shell }, weapon => Assert.Equal(("~/Descriptor_Fire_EZ_hit_jam", "1.0", "True"),
            (Of(exported, weapon).FileValue("FireDescriptor"), Of(exported, weapon).FileValue("FireTriggeringProbability"), Of(exported, weapon).FileValue("IgnoreInflammabilityConditions"))));
        Assert.Equal(["Capacite_EZ_hit_jam_stop", "Capacite_EZ_hit_jam_1_over", "Capacite_EZ_hit_jam_slow", "Capacite_EZ_hit_jam_end"],
            files["CapaciteList.ndf"].Split('\n').Where(line => line.StartsWith("export Capacite_EZ_hit", StringComparison.Ordinal)).Select(line => line.Split(' ')[1]));
        // the shorter one stops on a condition the zone's unit gets after its time
        Assert.Contains("ConditionEZ_hit_jam_1 is TConditionNot", files["ConditionsDescriptor.ndf"], StringComparison.Ordinal);
        Assert.Contains("SmokeDescriptor = ~/Descriptor_Unit_EZ_hit_jam", files["Ammunition.ndf"].Split("Ammo_EZ_hit_jam_burn is")[1], StringComparison.Ordinal);
        Assert.Equal("stop near the hit (10 s), slow near the hit (4 s), gone near the hit (5 s).", WeaponTraitChangeRules.BodyText(jam, mod.Abilities));
    }

    // ---- the list of traits ----

    [Fact]
    public void A_picture_of_the_users_own_goes_into_the_texture_bank_and_a_fourth_icon_gets_room()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        ModWeaponTrait own = Overcharged();
        (own.GameTexture, own.PictureFile, own.InFilter) = (null, @"C:\Pictures\bolt.png", false);
        var mod = new Mod { Name = "My mod", WeaponTraits = [own] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);

        Dictionary<string, string> three = Exported(mod, zip, game).Files;
        WeaponEdit.For(mod, Gun).Traits = ["STAT", "KINETIC", "overcharged", "RADAR"];
        Dictionary<string, string> four = Exported(mod, zip, game).Files;

        Assert.Contains("(\"Texture_Trait_Icon_EZ_overcharged\", MAP [(~/ComponentState/Normal, TUIResourceTexture(FileName = \"GameData:/Assets/2D/Interface/Common/traits/EZ_overcharged.png\"))])", three["BUCKTextureBank.ndf"], StringComparison.Ordinal);
        Assert.Contains("ShowAsFilterInShowroom = False", three["WeaponTraits.ndf"], StringComparison.Ordinal);
        JsonNode picture = ArmoryPresets.RulesOf(mod).First(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.PicturePathKey] is not null)!;
        Assert.Equal((@"C:\Pictures\bolt.png", ArmoryPart.Weapons), ((string?)picture[DivisionChangeRules.ArmoryKey]![DivisionChangeRules.PictureFileKey], DivisionChangeRules.PartOf(picture)));
        const string panel = "UISpecificUnitInfoSingleWeaponPanelView.ndf";
        Assert.Contains("div 3.0", three[panel], StringComparison.Ordinal);
        Assert.DoesNotContain("div 3.0", four[panel], StringComparison.Ordinal);
        Assert.Equal((5, 4), (four[panel].Split("div 4.0").Length - 1, four[panel].Split("BUCKListElementDescriptor").Length - 1));
        // the texts go into the interface's dictionaries
        List<string> written = [.. ArmoryPresets.RulesOf(mod).SelectMany(rule => ArmoryFileAndTextRules.FilesWrittenBy(rule)).Distinct()];
        Assert.Contains("INTERFACE_INGAME.csv", written);
    }

    [Fact]
    public void A_deleted_game_trait_is_taken_off_every_weapon_and_comes_back_whole()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        Ticked(mod, game, Shell, ["MOTION", "KINETIC"]);
        string before = ModFiles.ExportText(mod);

        ModWeaponTrait.Delete(mod, "KINETIC", game.Traits!["KINETIC"], game.Weapons!);
        UnitCatalog exported = Exported(mod, zip, game).Catalog;

        Assert.DoesNotContain("KINETIC", exported.Traits!.Keys);
        Assert.DoesNotContain(exported.Weapons!, weapon => weapon.Traits.Contains("KINETIC"));
        // what the game gave the weapon with it stays the weapon's
        Assert.Equal("ap", Of(exported, Gun).DamageFamily);

        ModWeaponTrait.Restore(mod, "KINETIC", game.Weapons!);
        Assert.Empty(mod.WeaponTraits);
        mod.Presets.Clear();
        Assert.Equal(before, ModFiles.ExportText(mod));
    }

    [Fact]
    public void A_unit_with_weapon_changes_of_its_own_shows_the_traits_the_mod_gives_the_weapons_it_keeps()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        // the gun is mounted twice on one tank, whose loadout then is a copy of the game's
        mod.UnitEdits.Add(new UnitEdit { Descriptor = Tank, LoadoutChanges = [new LoadoutChange(LoadoutChange.Count, 0, 0, Number: 2)] });
        ModWeaponTrait.Delete(mod, "KINETIC", game.Traits!["KINETIC"], game.Weapons!);

        string loadouts = Exported(mod, zip, game).Files["WeaponDescriptor.ndf"];

        Assert.Contains("WeaponDescriptor_EZ_Tank_US is", loadouts, StringComparison.Ordinal);
        // WARNO closes when its Armory shows a weapon with a trait the files don't have
        Assert.DoesNotContain("KINETIC", loadouts, StringComparison.Ordinal);
    }

    [Fact]
    public void Deleting_a_traits_rules_takes_an_own_one_off_its_weapons()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged"], given: ["overcharged"]);
        Update(mod, game);

        ArmoryPresets.TakeBack(mod, [], [.. ArmoryPresets.RulesOf(mod).Where(WeaponTraitChangeRules.IsTraitRule)]);

        Assert.Empty(mod.WeaponTraits);
        Assert.DoesNotContain("overcharged", WeaponEdit.Of(mod, Gun)?.Traits ?? []);
        Assert.False(TraitEffects.Any(mod));
    }

    // ---- the ticks of the pop-up ----

    private static TraitEffects Effects(Mod mod, UnitCatalog game) => new(mod, game.Weapons!, game.ArmorLevels);

    private static string States(Mod mod, UnitCatalog game, string weapon, params string[] traits)
    {
        TraitEffects effects = Effects(mod, game);
        TraitTicks ticks = TraitTicks.Of(mod, weapon, effects)!;
        return string.Join(" ", traits.Select(trait => ticks.StateOf(trait, effects)));
    }

    internal static void Click(Mod mod, UnitCatalog game, string weapon, Action<TraitTicks, TraitEffects> click)
    {
        TraitEffects effects = Effects(mod, game);
        TraitTicks ticks = TraitTicks.Of(mod, weapon, effects)!;
        click(ticks, effects);
        ticks.WriteTo(mod);
    }

    [Fact]
    public void A_tick_unticks_what_the_trait_rules_out_and_ticking_it_back_lets_go_of_the_change()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };

        Click(mod, game, Gun, (ticks, effects) => ticks.Tick("HEAT", effects));
        Assert.Equal(["STAT", "HEAT"], mod.WeaponEdits[0].Traits);
        Assert.Equal(["HEAT"], mod.WeaponEdits[0].EffectsGiven);
        Assert.Equal(["KINETIC"], mod.WeaponEdits[0].EffectsTaken);
        Assert.Equal("On On Off", States(mod, game, Gun, "STAT", "HEAT", "KINETIC"));
        Assert.Equal("ap_missile", Effects(mod, game).With(Gun)!.DamageFamily);

        Click(mod, game, Gun, (ticks, effects) => ticks.Tick("KINETIC", effects));
        // back in its place, and the weapon as the game has it
        Assert.Empty(mod.WeaponEdits);
    }

    [Fact]
    public void Icon_only_and_effect_only_are_kept_apart_from_the_tick()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };

        Click(mod, game, Gun, (ticks, effects) => { ticks.Tick("overcharged", effects); ticks.SetIconOnly("overcharged", true, effects); });
        Assert.Equal("IconOnly", States(mod, game, Gun, "overcharged"));
        Assert.Equal(2, Effects(mod, game).With(Gun)!.Damage);

        Click(mod, game, Gun, (ticks, effects) => ticks.SetEffectOnly("overcharged", true, effects));
        Assert.Equal("EffectOnly", States(mod, game, Gun, "overcharged"));
        Assert.Null(mod.WeaponEdits[0].Traits);
        Assert.Equal(6, Effects(mod, game).With(Gun)!.Damage);

        Click(mod, game, Gun, (ticks, effects) => ticks.SetEffectOnly("overcharged", false, effects));
        Assert.Empty(mod.WeaponEdits);

        // a gun can't be fire and forget: its icon only. Kinetic unticked is still its damage; Static unticked, it still can't fire on the move
        Click(mod, game, Gun, (ticks, effects) => { ticks.Tick("F&F", effects); ticks.Untick("KINETIC"); ticks.Untick("STAT"); });
        Assert.Equal("CannotHave EffectOnly EffectOnly Off", States(mod, game, Gun, "F&F", "KINETIC", "STAT", "MOTION"));
    }

    [Fact]
    public void Ticks_from_before_traits_had_effects_read_as_icon_only_and_stay_so()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "RADAR"]);

        Assert.Equal("On On IconOnly", States(mod, game, Gun, "STAT", "KINETIC", "RADAR"));
        string before = ModFiles.ExportText(mod);
        Click(mod, game, Gun, (_, _) => { });
        Assert.Equal(before, ModFiles.ExportText(mod));
    }

    [Fact]
    public void A_copys_ticks_are_told_from_those_of_the_weapon_it_is_made_from()
    {
        using var temp = new TemporaryFolder();
        (_, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        Click(mod, game, Gun, (ticks, effects) => ticks.Tick("overcharged", effects));
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Copy", MadeFrom = Gun, File = "Ammunition.ndf", Name = "COPY" });

        Assert.Equal("On On", States(mod, game, "Ammo_EZ_Copy", "KINETIC", "overcharged"));
        Click(mod, game, "Ammo_EZ_Copy", (ticks, _) => ticks.Untick("overcharged"));
        Assert.Equal(["STAT", "KINETIC"], mod.Weapons[0].Traits);
        Assert.Equal(["overcharged"], mod.Weapons[0].EffectsTaken);
        Assert.Equal((6.0, 2.0), (Effects(mod, game).With(Gun)!.Damage, Effects(mod, game).With("Ammo_EZ_Copy")!.Damage));
        Click(mod, game, "Ammo_EZ_Copy", (ticks, effects) => ticks.Tick("overcharged", effects));
        Assert.Null(mod.Weapons[0].Traits);
        Assert.Null(mod.Weapons[0].EffectsTaken);
    }

    // ---- kept by hand, and the mod file ----

    [Fact]
    public void Rules_made_editable_write_what_they_did_and_nothing_twice()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "overcharged", "RADAR"], given: ["overcharged", "RADAR"]);
        UnitCatalog before = Exported(mod, zip, game).Catalog;

        foreach (string key in new[] { UnitChangeRules.UnitKey, WeaponChangeRules.WeaponKey })
            while (ArmoryPresets.RulesOf(mod).FirstOrDefault(rule => ArmoryPresets.IsLocked(rule) && rule?[DivisionChangeRules.ArmoryKey]?[key] is not null) is JsonNode rule)
            {
                ArmoryPresets.MakeEditable(mod, [], rule, game.Units, game.ArmorLevels, game.Weapons, game.Loadouts);
                Update(mod, game);
            }
        UnitCatalog after = Exported(mod, zip, game).Catalog;

        Assert.Empty(mod.WeaponEdits);
        Assert.Equal(Describe(Of(before, Gun)), Describe(Of(after, Gun)));
        foreach (string unit in new[] { Tank, OtherTank })
        {
            Assert.Equal((UnitOf(before, unit).Cost, string.Join(",", UnitOf(before, unit).Abilities!), string.Join(",", UnitOf(before, unit).Tags)),
                (UnitOf(after, unit).Cost, string.Join(",", UnitOf(after, unit).Abilities!), string.Join(",", UnitOf(after, unit).Tags)));
            Assert.Single(UnitOf(after, unit).Tags, "AA_radar");
        }
    }

    /// <summary>WARNO has radar missiles on vehicles it gives no radar tag: a change to what the trait does is none to those vehicles.</summary>
    [Fact]
    public void A_changed_radar_trait_gives_the_tag_only_to_units_whose_weapon_the_mod_gives_it()
    {
        using var temp = new TemporaryFolder();
        UnitCatalog read = Game(temp).Game;
        Weapon ownRadar = new TraitWorkings(read.Weapons!, read.ArmorLevels).Give("RADAR", Of(read, FarShell)) with { Traits = ["STAT", "RADAR"] };
        UnitCatalog game = read with { Weapons = [.. read.Weapons!.Select(weapon => weapon.Descriptor == FarShell ? ownRadar : weapon)] };
        ModWeaponTrait radar = ModWeaponTrait.FromGame(game.Traits!["RADAR"]);
        (radar.IsAsGame, radar.Values) = (false, [new TraitValue(WeaponField.Suppression, SpecialtyValue.Add, 50)]);
        var mod = new Mod { Name = "My mod", WeaponTraits = [radar] };
        IReadOnlyList<string>? Needs(string unit) => new UnitEffects(mod, game.Units, game.Weapons, game.Loadouts, game.ArmorLevels).WithNeeds(null, unit).EffectsGiven;
        Assert.All(new[] { Tank, OtherTank, Howitzer }, unit => Assert.Null(Needs(unit)));

        Ticked(mod, game, Gun, ["STAT", "KINETIC", "RADAR"], given: ["RADAR"]);

        Assert.Equal([UnitEffects.OfWeapon + "RADAR"], Needs(Tank));
        Assert.Equal([UnitEffects.OfWeapon + "RADAR"], Needs(OtherTank));
        Assert.Null(Needs(Howitzer));
    }

    /// <summary>Makes every change with a key in its rules editable, one after the other, as Make Editable on the Mods tab does.</summary>
    private static void MakeAllEditable(Mod mod, UnitCatalog game, string key)
    {
        while (ArmoryPresets.RulesOf(mod).FirstOrDefault(rule => ArmoryPresets.IsLocked(rule) && rule?[DivisionChangeRules.ArmoryKey]?[key] is not null) is JsonNode rule)
        {
            ArmoryPresets.MakeEditable(mod, [], rule, game.Units, game.ArmorLevels, game.Weapons, game.Loadouts);
            Update(mod, game);
        }
    }

    [Fact]
    public void Weapon_rules_made_editable_keep_the_hit_the_icons_and_the_traits_taken_off()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        ModWeaponTrait kinetic = ModWeaponTrait.FromGame(game.Traits!["KINETIC"]);
        (kinetic.IsAsGame, kinetic.Values) = (false, [new TraitValue(WeaponField.Suppression, SpecialtyValue.Add, 50)]);
        var mod = new Mod
        {
            Name = "My mod", WeaponTraits = [new ModWeaponTrait { Name = "stopper", Title = "Stopper", Impact = [new("jammed", 6)] }, kinetic],
            Abilities = [new ModAbility { Name = "jammed", Title = "Jammed", RangeGru = 250, TargetEffects = [new AbilityEffect("Speed", AbilityEffect.Multiply, 0)] }],
            // a loadout of the tank's own, which the weapon's rules do not reach
            UnitEdits = [new UnitEdit { Descriptor = Tank, LoadoutChanges = [new LoadoutChange(LoadoutChange.Count, 0, 0, Number: 2)] }],
        };
        Ticked(mod, game, Gun, ["STAT", "HEAT", "stopper"], given: ["HEAT", "stopper"], taken: ["KINETIC"]);
        Dictionary<string, string> before = Exported(mod, zip, game).Files;

        MakeAllEditable(mod, game, WeaponChangeRules.WeaponKey);
        Dictionary<string, string> after = Exported(mod, zip, game).Files;

        Assert.Empty(mod.WeaponEdits);
        static IEnumerable<string> Lines(string text) => text.Split('\n').Select(line => line.Trim()).Where(line => line != "").Order(StringComparer.Ordinal);
        foreach (string file in before.Keys) Assert.Equal(Lines(before[file]), Lines(after[file]));
        Assert.Contains("EZ_hit_stopper", after["FireDescriptor.ndf"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_given_to_a_unit_with_weapons_of_its_own_is_carried_there_with_its_own_icons()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        string own = LoadoutRules.OwnLoadoutName(OtherTank);
        ModWeapon Given(string name, string from, string[] traits) => new() { Descriptor = "Ammo_EZ_" + name, MadeFrom = from, File = "Ammunition.ndf", Name = name, Loadouts = [own], Traits = traits };
        // the other tank has the gun, and is given the shell; then a copy of each
        var mod = new Mod
        {
            Name = "My mod", Weapons = [Given("Gun", Gun, ["KINETIC"]), Given("Shell", Shell, ["HEAT", "MOTION"])],
            UnitEdits = [new UnitEdit { Descriptor = OtherTank, LoadoutFrom = "WeaponDescriptor_Other_US", LoadoutChanges = [new(LoadoutChange.Add, 0, 1, Shell, LoadoutRules.NewMountText(Shell, "FireEffect_X"), 5)] }],
        };
        UnitCatalog exported = Exported(mod, zip, game).Catalog;

        Assert.Equal(["Ammo_EZ_Gun", "Ammo_EZ_Shell"], UnitOf(exported, OtherTank).Weapons.Select(weapon => weapon.Ammunition));
        Assert.Equal(["KINETIC"], Of(exported, "Ammo_EZ_Gun").Traits);
        Assert.Equal(["HEAT", "MOTION"], Of(exported, "Ammo_EZ_Shell").Traits);
        Assert.Equal([Gun, Shell], UnitOf(exported, Tank).Weapons.Select(weapon => weapon.Ammunition));
        // the added one is written as the copy, so no rule is left looking for the shell
        Assert.Equal(["Ammo_EZ_Gun"], ArmoryPresets.RulesOf(mod).Where(rule => (string?)rule?["Kind"] == "Replace" && rule[DivisionChangeRules.ArmoryKey]?[WeaponChangeRules.WeaponKey] is not null)
            .Select(rule => (string)rule![DivisionChangeRules.ArmoryKey]![WeaponChangeRules.WeaponKey]!));

        // and a copy of the copy takes its place, in a weapon swapped in too
        mod.Weapons.Add(new ModWeapon { Descriptor = "Ammo_EZ_Second", MadeFrom = "Ammo_EZ_Shell", File = "Ammunition.ndf", Name = "Second", Loadouts = [own] });
        mod.UnitEdits[0].LoadoutChanges.Add(new(LoadoutChange.Swap, 0, 0, Shell));
        exported = Exported(mod, zip, game).Catalog;
        Assert.Equal(["Ammo_EZ_Second", "Ammo_EZ_Second"], UnitOf(exported, OtherTank).Weapons.Select(weapon => weapon.Ammunition));
        Assert.Equal(["HEAT", "MOTION"], Of(exported, "Ammo_EZ_Second").Traits);

        // the first made editable, the second is still the one carried
        mod.UnitEdits[0].LoadoutChanges = [new(LoadoutChange.Add, 0, 1, "Ammo_EZ_Shell", LoadoutRules.NewMountText("Ammo_EZ_Shell", "FireEffect_X"), 5)];
        Update(mod, game);
        ArmoryPresets.MakeEditable(mod, [], ArmoryPresets.RulesOf(mod).First(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[WeaponChangeRules.WeaponKey] == "Ammo_EZ_Shell")!, game.Units, game.ArmorLevels, game.Weapons, game.Loadouts);
        Assert.Equal(["Ammo_EZ_Gun", "Ammo_EZ_Second"], UnitOf(Exported(mod, zip, game).Catalog, OtherTank).Weapons.Select(weapon => weapon.Ammunition));
    }

    /// <summary>A weapon's icons are not written on the units that carry a copy with icons of its own: made editable, they came after the copy's and took their place.</summary>
    [Fact]
    public void A_weapons_icons_made_editable_leave_those_of_its_copy()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod
        {
            Name = "My mod",
            Weapons = [new ModWeapon { Descriptor = "Ammo_EZ_Gun", MadeFrom = Gun, File = "Ammunition.ndf", Name = "Gun 2", Loadouts = ["WeaponDescriptor_Other_US"], Traits = ["KINETIC"] }],
            WeaponEdits = [new WeaponEdit { Descriptor = Gun, Traits = ["STAT", "HEAT"] }],
        };
        Dictionary<string, string> before = Exported(mod, zip, game).Files;
        void IsRight()
        {
            UnitCatalog exported = Exported(mod, zip, game).Catalog;
            Assert.Equal(["STAT", "HEAT"], Of(exported, Gun).Traits);
            Assert.Equal(["KINETIC"], Of(exported, "Ammo_EZ_Gun").Traits);
        }
        IsRight();

        ArmoryPresets.MakeEditable(mod, [], ArmoryPresets.RulesOf(mod).First(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[WeaponChangeRules.WeaponKey] == Gun)!, game.Units, game.ArmorLevels, game.Weapons, game.Loadouts);
        Assert.Empty(mod.WeaponEdits);
        IsRight();
        Assert.Equal(before["WeaponDescriptor.ndf"], Exported(mod, zip, game).Files["WeaponDescriptor.ndf"]);
    }

    [Fact]
    public void A_weapon_without_a_caliber_does_not_keep_the_one_of_the_weapon_it_replaces()
    {
        const string loadouts = "Generated/Gameplay/Gfx/WeaponDescriptor.ndf";
        using var temp = new TemporaryFolder();
        string zip = Path.Combine(temp.Path, "base.zip");
        Dictionary<string, string> files = Files();
        // the gun has a caliber, the shell has none
        files[loadouts] = files[loadouts].Replace($"$/GFX/Weapon/{Gun} ", $"$/GFX/Weapon/{Gun} Caliber = 'ONEHUNDRED' ", StringComparison.Ordinal);
        GameFileWriters.BaseZip(zip, files);
        UnitCatalog game = Read(zip);
        Assert.Equal("'ONEHUNDRED'", Of(game, Gun).FileValue("Caliber"));
        var mod = new Mod { Name = "My mod", UnitEdits = [new UnitEdit { Descriptor = OtherTank, LoadoutFrom = "WeaponDescriptor_Other_US", LoadoutChanges = [new(LoadoutChange.Swap, 0, 0, Shell)] }] };
        Update(mod, game);

        var engine = new NdfEngine();
        engine.Load(files[loadouts]);
        RunResult result = engine.Run(RuleLoading.LoadForEngine(DivisionChangeRules.ForFile([.. ArmoryPresets.RulesOf(mod)], "WeaponDescriptor.ndf")), new RunOptions());

        Assert.All(result.Stats, rule => Assert.Equal(0, rule.Skipped));
        string own = result.Text!.Split(LoadoutRules.OwnLoadoutName(OtherTank) + " is")[1];
        Assert.Contains(Shell, own, StringComparison.Ordinal);
        Assert.DoesNotContain("Caliber", own, StringComparison.Ordinal);
        Assert.Contains("ONEHUNDRED", result.Text.Split(LoadoutRules.OwnLoadoutName(OtherTank) + " is")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Rules_made_editable_keep_the_room_for_a_fourth_icon_and_no_effect_the_weapon_cannot_have()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod", WeaponTraits = [Overcharged()] };
        // the gun is no guided missile: Fire and forget is only its icon
        Ticked(mod, game, Gun, ["STAT", "KINETIC", "F&F", "overcharged"], given: ["F&F", "overcharged"]);
        Update(mod, game);
        bool HasRoom() => ArmoryPresets.RulesOf(mod).Any(rule => (string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey] == WeaponTraitChangeRules.RoomChange);
        Assert.True(HasRoom());
        Assert.False(new TraitEffects(mod, game.Weapons!, game.ArmorLevels).Works("F&F", Gun));

        MakeAllEditable(mod, game, WeaponChangeRules.WeaponKey);
        Update(mod, game);

        Assert.Empty(mod.WeaponEdits);
        Assert.True(HasRoom());
        var effects = new TraitEffects(mod, game.Weapons!, game.ArmorLevels);
        Assert.Equal(["overcharged"], effects.Given(Gun));
        Assert.False(effects.Works("F&F", Gun));
    }

    [Fact]
    public void A_unit_whose_weapon_only_needs_an_order_gets_no_empty_rule()
    {
        using var temp = new TemporaryFolder();
        (string zip, UnitCatalog game) = Game(temp);
        var mod = new Mod { Name = "My mod" };
        Ticked(mod, game, Shell, ["MOTION", "smoke"], given: ["smoke"]);
        IReadOnlyList<string> Orders() => UnitOf(Exported(mod, zip, game).Catalog, Tank).Build!.Orders;

        Assert.Equal(["Stop", "Move", "ShootOnPositionSmoke"], Orders());
        Assert.DoesNotContain(ArmoryPresets.RulesOf(mod), rule => (string?)rule?["Kind"] == "Edit" && rule["Actions"] is not JsonArray { Count: > 0 });
        // kept by hand, the order is not put in a second time
        MakeAllEditable(mod, game, UnitChangeRules.UnitKey);
        Assert.Equal(["Stop", "Move", "ShootOnPositionSmoke"], Orders());
    }

    [Fact]
    public void Traits_and_what_the_weapons_are_given_are_kept_in_the_mod_file()
    {
        ModWeaponTrait trait = Overcharged();
        (trait.PictureFile, trait.InFilter, trait.ListInTooltip, trait.Impact, trait.TakenFrom) = (@"C:\Pictures\bolt.png", false, false, [new("jam", 7.5)], ["Ammo_A"]);
        var mod = new Mod { Name = "My mod", WeaponTraits = [trait] };
        WeaponEdit edit = WeaponEdit.For(mod, Gun);
        (edit.EffectsGiven, edit.EffectsTaken) = (["overcharged"], ["STAT"]);

        Mod read = ModFiles.Read(Encoding.UTF8.GetBytes(ModFiles.ExportText(mod)), "My mod")[0];

        Assert.Equal(trait.ToJson().ToJsonString(), Assert.Single(read.WeaponTraits).ToJson().ToJsonString());
        Assert.Equal(["overcharged"], read.WeaponEdits[0].EffectsGiven);
        Assert.Equal(["STAT"], read.WeaponEdits[0].EffectsTaken);
        Assert.False(edit.ChangesNothing);
    }

    [Theory]
    [InlineData("Overcharged", "overcharged"), InlineData("Bigger Charge!", "bigger_charge"), InlineData("3rd Shell", "_3rd_shell"), InlineData("Зажигательный", "")]
    public void A_code_name_is_made_from_the_name(string title, string name) => Assert.Equal(name, ModWeaponTrait.NameFrom(title));

    [Fact]
    public void The_files_that_name_and_draw_traits_are_among_those_the_mods_rules_are_run_on()
    {
        // else a trait another mod makes, or one whose rules were made editable, is a code without an icon in the Armory
        Assert.Contains(WeaponTraitChangeRules.TraitsFile, UnitReader.FilesWithValues);
        Assert.Contains(WeaponTraitChangeRules.TexturesFile, UnitReader.FilesWithValues);
    }
}
