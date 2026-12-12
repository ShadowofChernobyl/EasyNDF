using EasyNdf.Data.Units;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// What a weapon is, more exactly than its <see cref="WeaponCategory"/>: the kind the Armory names, with an icon, where
/// a weapon is picked (the Unit pane's weapons, New Unit's Weapons step, the Swap popup). One kind per weapon.
/// </summary>
public enum WeaponClass
{
    Rifle, RifleGrenade, SubMachineGun, SniperRifle, Shotgun, LightMachineGun, MachineGun, GrenadeLauncher, RocketLauncher,
    GuidedMissile, AntiAirMissile, Grenade, SatchelCharge, SmokeGrenade, Flamethrower,
    Gun, Autocannon, AntiAirGun, Howitzer, Mortar, RocketArtillery, Bomb, AirRockets, AirMissile, VehicleSmoke,
}

/// <summary>
/// A weapon's <see cref="WeaponClass"/>. The game names its ammunition by what it is ("Ammo_FM_AK_74",
/// "Ammo_Grenade_Satchel_Charge"), so the words after "Ammo_" say it. Steel Division 2 names it by the weapon
/// ("Ammo_Breda_30_LMG"), and says the kind in its WeaponDescriptionToken ('WTYP_FMINF'); a weapon with neither goes by
/// its category.
/// </summary>
public static class WeaponClasses
{
    /// <summary>The first word after "Ammo_" and its kind, in any case ("HMG" and "hmg" are both in the game).</summary>
    private static readonly Dictionary<string, WeaponClass> ByWord = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FM"] = WeaponClass.Rifle,
        // rifle grenades: anti-tank grenades fired from a rifle
        ["FAL"] = WeaponClass.RifleGrenade, ["G3"] = WeaponClass.RifleGrenade, ["FAMAS"] = WeaponClass.RifleGrenade, ["MAS36"] = WeaponClass.RifleGrenade,
        ["PM"] = WeaponClass.SubMachineGun,
        ["Sniper"] = WeaponClass.SniperRifle, ["SniperHvy"] = WeaponClass.SniperRifle,
        ["SHOT"] = WeaponClass.Shotgun,
        ["SAW"] = WeaponClass.LightMachineGun,
        ["MMG"] = WeaponClass.MachineGun, ["HMG"] = WeaponClass.MachineGun,
        ["Lance"] = WeaponClass.GrenadeLauncher,
        ["RocketInf"] = WeaponClass.RocketLauncher,
        ["ATGM"] = WeaponClass.GuidedMissile, ["Javelin"] = WeaponClass.GuidedMissile, ["M47"] = WeaponClass.GuidedMissile, ["GGM"] = WeaponClass.GuidedMissile,
        ["MANPAD"] = WeaponClass.AntiAirMissile, ["SAM"] = WeaponClass.AntiAirMissile, ["Mistral"] = WeaponClass.AntiAirMissile,
        ["Starstreak"] = WeaponClass.AntiAirMissile, ["RBS70"] = WeaponClass.AntiAirMissile,
        ["flamethrower"] = WeaponClass.Flamethrower,
        ["Canon"] = WeaponClass.Gun,
        ["AutoCanon"] = WeaponClass.Autocannon, ["Gatling"] = WeaponClass.Autocannon, ["GatlingAir"] = WeaponClass.Autocannon,
        ["AutocanonAir"] = WeaponClass.Autocannon, ["Pod"] = WeaponClass.Autocannon, ["Pave"] = WeaponClass.Autocannon,
        ["DCA"] = WeaponClass.AntiAirGun,
        ["Howz"] = WeaponClass.Howitzer, ["HowzAir"] = WeaponClass.Howitzer,
        ["Mortier"] = WeaponClass.Mortar,
        ["RocketArt"] = WeaponClass.RocketArtillery, ["MLRS"] = WeaponClass.RocketArtillery,
        ["Bomb"] = WeaponClass.Bomb, ["KMGU"] = WeaponClass.Bomb, ["MW1"] = WeaponClass.Bomb,
        ["RocketAir"] = WeaponClass.AirRockets,
        ["AGM"] = WeaponClass.AirMissile, ["AA"] = WeaponClass.AirMissile,
        ["SMOKE"] = WeaponClass.VehicleSmoke,
    };

    /// <summary>Steel Division 2's WeaponDescriptionToken and its kind. Aircraft machine guns are machine guns; aircraft cannons, autocannons.</summary>
    private static readonly Dictionary<string, WeaponClass> ByToken = new(StringComparer.Ordinal)
    {
        ["WTYP_RIFLE"] = WeaponClass.Rifle, ["WTYP_CARB"] = WeaponClass.Rifle, ["WTYP_ARINF"] = WeaponClass.Rifle,
        ["WTYP_SMG"] = WeaponClass.SubMachineGun,
        ["WTYP_SR"] = WeaponClass.SniperRifle, ["WTYP_ATR"] = WeaponClass.SniperRifle,
        ["WTYP_FMINF"] = WeaponClass.LightMachineGun,
        ["WTYP_MGINF"] = WeaponClass.MachineGun, ["WTYP_MGTK"] = WeaponClass.MachineGun, ["WTYP_GPMG"] = WeaponClass.MachineGun, ["WTYP_MGAIR"] = WeaponClass.MachineGun,
        ["WTYP_BAZ"] = WeaponClass.RocketLauncher,
        ["WTYP_FT"] = WeaponClass.Flamethrower,
        ["WTYP_SATCH"] = WeaponClass.SatchelCharge, ["WTYP_GAMON"] = WeaponClass.Grenade, ["WTYP_WP"] = WeaponClass.Grenade, ["WTYP_SMOKE"] = WeaponClass.SmokeGrenade,
        ["WTYP_MAIN"] = WeaponClass.Gun, ["WTYP_GUN"] = WeaponClass.Gun,
        ["WTYP_AUTO"] = WeaponClass.Autocannon, ["WTYP_GUNAI"] = WeaponClass.Autocannon, ["WTYP_ATAIR"] = WeaponClass.Autocannon,
        ["WTYP_SPAAG"] = WeaponClass.AntiAirGun, ["WTYP_MGAA"] = WeaponClass.AntiAirGun,
        ["WTYP_HOW"] = WeaponClass.Howitzer, ["WTYP_OFFMP"] = WeaponClass.Howitzer,
        ["WTYP_MORT"] = WeaponClass.Mortar,
        ["WTYP_MLR"] = WeaponClass.RocketArtillery,
        ["WTYP_BOMB"] = WeaponClass.Bomb,
        ["WTYP_RKTAI"] = WeaponClass.AirRockets,
    };

    /// <summary>Steel Division 2's TypeArme and its kind, for a weapon whose description token is empty or unknown (its grenades).</summary>
    private static readonly Dictionary<string, WeaponClass> ByTypeArme = new(StringComparer.Ordinal)
    {
        ["Grenade"] = WeaponClass.Grenade, ["Flame"] = WeaponClass.Flamethrower, ["LAW"] = WeaponClass.RocketLauncher,
        ["SMG"] = WeaponClass.SubMachineGun, ["Rifle"] = WeaponClass.Rifle, ["MMG"] = WeaponClass.MachineGun, ["HMG"] = WeaponClass.MachineGun,
        ["Mortar"] = WeaponClass.Mortar,
    };

    /// <summary>
    /// Where each kind's icon comes from: the game weapon whose picture stands for it (chosen 2026-12-09), or for
    /// vehicle smoke the game's smoke launcher picture (<see cref="VehicleSmokePicture"/>).
    /// </summary>
    public static readonly IReadOnlyDictionary<WeaponClass, string> PicturedBy = new Dictionary<WeaponClass, string>
    {
        [WeaponClass.Rifle] = "Ammo_FM_AK_74", [WeaponClass.RifleGrenade] = "Ammo_FM_AK_74",
        [WeaponClass.SubMachineGun] = "Ammo_PM_uzi", [WeaponClass.SniperRifle] = "Ammo_Sniper_SVD_Dragunov",
        [WeaponClass.Shotgun] = "Ammo_SHOT_KS_23", [WeaponClass.LightMachineGun] = "Ammo_SAW_RPK_74_5_56mm",
        [WeaponClass.MachineGun] = "Ammo_MMG_PKM_7_62mm", [WeaponClass.GrenadeLauncher] = "Ammo_Lance_grenade_Mk19_40mm",
        [WeaponClass.RocketLauncher] = "Ammo_RocketInf_RPG7", [WeaponClass.GuidedMissile] = "Ammo_ATGM_BGM71C_ITOW",
        [WeaponClass.AntiAirMissile] = "Ammo_MANPAD_FIM92", [WeaponClass.Grenade] = "Ammo_Grenade_Flashbang",
        [WeaponClass.SatchelCharge] = "Ammo_Grenade_Satchel_Charge", [WeaponClass.SmokeGrenade] = "Ammo_Grenade_SMOKE",
        [WeaponClass.Flamethrower] = "Ammo_flamethrower_M2", [WeaponClass.Gun] = "Ammo_Canon_AP_120mm_L44_late",
        [WeaponClass.Autocannon] = "Ammo_AutoCanon_AP_30mm_24A2", [WeaponClass.AntiAirGun] = "Ammo_Gatling_M61_Vulcan_20mm_TOWED",
        [WeaponClass.Howitzer] = "Ammo_Howz_Canon_2A64_152mm", [WeaponClass.Mortar] = "Ammo_Mortier_81mm_TOWED",
        [WeaponClass.RocketArtillery] = "Ammo_MLRS_140mm_towed", [WeaponClass.Bomb] = "Ammo_Bomb_Mk82_250kg_x4",
        [WeaponClass.AirRockets] = "Ammo_RocketAir_B8_80mm_x20", [WeaponClass.AirMissile] = "Ammo_AGM_AGM65B_Maverick",
    };

    /// <summary>The Steel Division 2 weapon whose picture stands for each kind, as <see cref="PicturedBy"/> for WARNO.</summary>
    public static readonly IReadOnlyDictionary<WeaponClass, string> PicturedBySteelDivision = new Dictionary<WeaponClass, string>
    {
        [WeaponClass.Rifle] = "Ammo_Lee_Enfield_x2", [WeaponClass.RifleGrenade] = "Ammo_MAS36_x3", [WeaponClass.SubMachineGun] = "Ammo_MP40_x2",
        [WeaponClass.SniperRifle] = "Ammo_Kar98_Scope", [WeaponClass.LightMachineGun] = "Ammo_MG26t",
        [WeaponClass.MachineGun] = "Ammo_MG34_Vehicule", [WeaponClass.RocketLauncher] = "Ammo_Panzerschreck",
        [WeaponClass.Grenade] = "Ammo_Grenade_US_mk2", [WeaponClass.SatchelCharge] = "Ammo_Explosif_GER",
        [WeaponClass.SmokeGrenade] = "Ammo_Grenade_SMOKE", [WeaponClass.Flamethrower] = "Ammo_LPO_Lance_Flamme",
        [WeaponClass.Gun] = "Ammo_Canon_M3_late_75mmL_AP", [WeaponClass.Autocannon] = "Ammo_MG151_20mm_x2_Wings_AirAir",
        [WeaponClass.AntiAirGun] = "Ammo_Flak_38_20mm_AA", [WeaponClass.Howitzer] = "Ammo_Howz_ZIS3_76_2mm_AP",
        [WeaponClass.Mortar] = "Ammo_Mortier_GrW_34_81mm", [WeaponClass.RocketArtillery] = "Ammo_Roquettes_Vielfachwerfer_82mm_x48",
        [WeaponClass.Bomb] = "Ammo_Bomb_AN_M64_227kg_x2", [WeaponClass.AirRockets] = "Ammo_82mm_RBS82_AP_Rocket_x8",
    };

    /// <summary>The picture that stands for vehicle smoke: WARNO's smoke launcher specialty (Texture_Speciality_Icon_smoke_launcher).</summary>
    public const string VehicleSmokePicture = "GameData:/Assets/2D/Interface/Common/UnitsIcons/Specialties/smoke_launcher.png";

    /// <summary>A weapon's kind, from its description token or TypeArme (Steel Division 2's), else its descriptor's first word after "Ammo_", else its category; null for none.</summary>
    /// <param name="descriptor">The ammunition's descriptor, such as "Ammo_FM_AK_74".</param>
    /// <param name="category">Its category, for a descriptor named otherwise.</param>
    /// <param name="descriptionToken">Its WeaponDescriptionToken (Steel Division 2's 'WTYP_FMINF'), if it has one.</param>
    /// <param name="typeArme">Its TypeArme (Steel Division 2's 'Grenade'), for when the token says nothing.</param>
    public static WeaponClass? Of(string descriptor, WeaponCategory category, string? descriptionToken = null, string? typeArme = null)
    {
        const string Prefix = "Ammo_";
        string[] words = (descriptor.StartsWith(Prefix, StringComparison.Ordinal) ? descriptor[Prefix.Length..] : descriptor).Split('_');
        // the game's "Mort_" and "Degats_" are deaths and burning, not weapons
        if (words[0] is "Mort" or "Degats") return null;
        // the game's own word for the kind comes first: Steel Division 2's MAS 36 is a rifle, though WARNO's names
        // read "MAS36" as a rifle grenade
        if (Told(descriptionToken, typeArme) is WeaponClass told) return told;
        if (words[0].Equals("Grenade", StringComparison.OrdinalIgnoreCase))
        {
            string next = words.Length > 1 ? words[1] : "";
            return next.Equals("Satchel", StringComparison.OrdinalIgnoreCase) ? WeaponClass.SatchelCharge
                : next.Equals("SMOKE", StringComparison.OrdinalIgnoreCase) ? WeaponClass.SmokeGrenade : WeaponClass.Grenade;
        }
        if (ByWord.TryGetValue(words[0], out WeaponClass known)) return known;
        return category switch
        {
            WeaponCategory.Gun => WeaponClass.Gun,
            WeaponCategory.Autocannon => WeaponClass.Autocannon,
            WeaponCategory.MachineGun => WeaponClass.MachineGun,
            WeaponCategory.SmallArms => WeaponClass.Rifle,
            WeaponCategory.AntiTankMissile => WeaponClass.GuidedMissile,
            WeaponCategory.Rocket => WeaponClass.RocketLauncher,
            WeaponCategory.AntiAir => WeaponClass.AntiAirMissile,
            WeaponCategory.Artillery => WeaponClass.Howitzer,
            WeaponCategory.Air => WeaponClass.Bomb,
            WeaponCategory.Smoke => WeaponClass.VehicleSmoke,
            _ => null,
        };
    }

    /// <summary>
    /// The kind the game's own word gives: Steel Division 2's WeaponDescriptionToken ('WTYP_FMINF'), else its TypeArme
    /// ('Grenade'); null when neither names one (WARNO's tokens are text keys, which name none).
    /// </summary>
    public static WeaponClass? Told(string? descriptionToken, string? typeArme) =>
        descriptionToken is not null && ByToken.TryGetValue(descriptionToken, out WeaponClass told) ? told
        : typeArme is not null && ByTypeArme.TryGetValue(typeArme, out WeaponClass typed) ? typed
        : null;

    /// <summary>
    /// The Weapons sub-tab's tab for a weapon whose kind is the game's own word: the tab WARNO's weapons of that kind are
    /// in (LMGs and machine guns under Machine Guns, AA guns under Anti-Air); an aircraft's cannon
    /// ('WTYP_ATAIR', 'WTYP_GUNAI') under Air, as WARNO's.
    /// </summary>
    public static WeaponCategory CategoryOf(WeaponClass kind, string? descriptionToken) => kind switch
    {
        WeaponClass.LightMachineGun or WeaponClass.MachineGun => WeaponCategory.MachineGun,
        WeaponClass.GrenadeLauncher or WeaponClass.Howitzer or WeaponClass.Mortar => WeaponCategory.Artillery,
        WeaponClass.RocketLauncher or WeaponClass.RocketArtillery => WeaponCategory.Rocket,
        WeaponClass.GuidedMissile => WeaponCategory.AntiTankMissile,
        WeaponClass.AntiAirMissile or WeaponClass.AntiAirGun => WeaponCategory.AntiAir,
        WeaponClass.Gun => WeaponCategory.Gun,
        WeaponClass.Autocannon => descriptionToken is "WTYP_ATAIR" or "WTYP_GUNAI" ? WeaponCategory.Air : WeaponCategory.Autocannon,
        WeaponClass.Bomb or WeaponClass.AirRockets or WeaponClass.AirMissile => WeaponCategory.Air,
        WeaponClass.VehicleSmoke => WeaponCategory.Smoke,
        _ => WeaponCategory.SmallArms,
    };

    /// <summary>
    /// The weapon tables' sort for a weapon whose kind is the game's own word, as WARNO's of that kind: its damage's sort
    /// (<paramref name="byDamage"/>), except that rocket launchers and rocket artillery are rockets, and an autocannon or
    /// AA gun firing bullets (Steel Division 2's "BalleAA", "BalleDCA") is high-explosive, not small arms.
    /// </summary>
    public static WeaponKind SortOf(WeaponClass kind, WeaponKind byDamage) => kind switch
    {
        WeaponClass.RocketLauncher or WeaponClass.RocketArtillery or WeaponClass.AirRockets when byDamage != WeaponKind.Smoke => WeaponKind.Rocket,
        WeaponClass.Autocannon or WeaponClass.AntiAirGun when byDamage == WeaponKind.SmallArms => WeaponKind.HighExplosive,
        _ => byDamage,
    };
}
