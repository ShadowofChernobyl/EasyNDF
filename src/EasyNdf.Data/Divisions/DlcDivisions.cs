namespace EasyNdf.Data.Divisions;

/// <summary>
/// The divisions that come with a DLC pack, by descriptor, with the pack's name as the game shows it. The game's files
/// do not say which divisions are DLC, so this list is kept by hand from the game's own division picker (WARNO and Steel
/// Division 2, with Display Non-Owned DLCs on); add a new pack's divisions when it comes out.
/// </summary>
public static class DlcDivisions
{
    private static readonly Dictionary<string, string> Warno = new(StringComparer.Ordinal)
    {
        ["Descriptor_Deck_Division_BEL_16e_Mecanisee_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_BRZ_3a_Divisao_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_CAN_1st_Canadian_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_CUB_1a_Division_Tankes_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_DK_Jyske_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_DK_Ostre_Landkommando_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_ESP_Division_Brunete_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_ESP_Division_Guzman_multi"] = "Nemesis #5: Southern Flank",
        ["Descriptor_Deck_Division_FR_152e_Infanterie_multi"] = "Nemesis #2: Plateau d'Albion",
        ["Descriptor_Deck_Division_FR_6e_Blindee_Legere_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_FR_Division_du_Rhin_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_FR_ZdD_Paris_multi"] = "Nemesis #7: State of Emergency",
        ["Descriptor_Deck_Division_NATO_Garnison_Berlin_multi"] = "Early Access Pack",
        ["Descriptor_Deck_Division_NL_4e_Divisie_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_POL_15_Zmechanizowana_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_POL_20_Pancerna_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_POL_4_Zmechanizowana_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_POL_Korpus_Desantowy_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_RDA_20_MSD_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_RDA_9_Panzer_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_RDA_Rugen_Gruppierung"] = "Early Access Pack",
        ["Descriptor_Deck_Division_RFA_1_Luftlande_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_RFA_6_PzGrenadier_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_RFA_VTK_42_multi"] = "Nemesis #8: School's Out!",
        ["Descriptor_Deck_Division_SOV_157_Rifle_multi"] = "Nemesis #3: Home Front",
        ["Descriptor_Deck_Division_SOV_17_Gds_Tank_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_SOV_1_Gds_Rifle_multi"] = "Nemesis #6: The Magdeburg Counterstrike",
        ["Descriptor_Deck_Division_SOV_25_Tank_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_SOV_27_Gds_Rifle_multi"] = "Early Access Pack",
        ["Descriptor_Deck_Division_SOV_2_Gds_Rifle_multi"] = "Nemesis #4: Capital Defence",
        ["Descriptor_Deck_Division_SOV_31_Tank_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_SOV_336_Naval_Brigade_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_SOV_56_AirAslt_Brig_multi"] = "Nemesis #1: Air Assault",
        ["Descriptor_Deck_Division_SOV_6IndMSBrig_multi"] = "Early Access Pack",
        ["Descriptor_Deck_Division_SOV_71_Tank_multi"] = "Nemesis #8: School's Out!",
        ["Descriptor_Deck_Division_SOV_76_VDV_multi"] = "Nemesis #2: Plateau d'Albion",
        ["Descriptor_Deck_Division_SOV_94_Gds_Rifle_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_SOV_DON_100_multi"] = "Nemesis #7: State of Emergency",
        ["Descriptor_Deck_Division_TCH_19_MSD_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_TCH_1_Tank_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_TCH_2_MSD_multi"] = "Nemesis #5: Southern Flank",
        ["Descriptor_Deck_Division_TCH_303_Tank_multi"] = "SOUTHAG",
        ["Descriptor_Deck_Division_UK_4th_Armoured_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_UK_5th_Airborne_Brigade_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_UK_London_HDR_multi"] = "Nemesis #4: Capital Defence",
        ["Descriptor_Deck_Division_US_101st_Airmobile_multi"] = "Nemesis #1: Air Assault",
        ["Descriptor_Deck_Division_US_1st_Cavalry_multi"] = "Nemesis #6: The Magdeburg Counterstrike",
        ["Descriptor_Deck_Division_US_24th_Inf_multi"] = "Early Access Pack",
        ["Descriptor_Deck_Division_US_2nd_Marine_multi"] = "LANDJUT",
        ["Descriptor_Deck_Division_US_35th_Inf_multi"] = "Early Access Pack",
        ["Descriptor_Deck_Division_US_4th_Marine_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_US_6th_Light_multi"] = "Nemesis #3: Home Front",
        ["Descriptor_Deck_Division_US_7th_Light_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_US_9th_Mot_multi"] = "NORTHAG",
        ["Descriptor_Deck_Division_VEN_1a_Division_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_VEN_4a_Division_multi"] = "Tropic Storm",
        ["Descriptor_Deck_Division_WP_Unternehmen_Zentrum_multi"] = "Early Access Pack",    };

    private static readonly Dictionary<string, string> SteelDivision = new(StringComparer.Ordinal)
    {
        ["Descriptor_Deck_Division_SOV_10CCharGd_multi"] = "Nemesis: Lvov Offensive", ["Descriptor_Deck_Division_GR_20_PzGren_multi"] = "Nemesis: Lvov Offensive",
        ["Descriptor_Deck_Division_SOV_19CChar_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_SOV_43A_Reserve_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_SOV_GM_Fedyunkin_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_SOV_7DFus_Esto_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_GR_Pzverbande_Strachwitz_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_GR_11SS_Panzergrenadier_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_GR_Grossdeutschland_multi"] = "Burning Baltics", ["Descriptor_Deck_Division_GR_52_Sicherungs_multi"] = "Burning Baltics",
        ["Descriptor_Deck_Division_SOV_7CMech_multi"] = "Black Sunday", ["Descriptor_Deck_Division_SOV_3VDV_multi"] = "Black Sunday", ["Descriptor_Deck_Division_ROU_1_Blindata_multi"] = "Black Sunday", ["Descriptor_Deck_Division_ROU_4_Munte_multi"] = "Black Sunday", ["Descriptor_Deck_Division_ROU_5_CavMot_multi"] = "Black Sunday", ["Descriptor_Deck_Division_SOV_NavalGroup_Bakthin"] = "Black Sunday",
        ["Descriptor_Deck_Division_SOV_VyborgReserve_multi"] = "The Fate of Finland", ["Descriptor_Deck_Division_SOV_126CFusMont_multi"] = "The Fate of Finland", ["Descriptor_Deck_Division_SOV_358DFusGd_multi"] = "The Fate of Finland", ["Descriptor_Deck_Division_GR_122_Infanterie_multi"] = "The Fate of Finland", ["Descriptor_Deck_Division_FIN_Panssaridivisioona_multi"] = "The Fate of Finland", ["Descriptor_Deck_Division_FIN_Gr_Raappana_multi"] = "The Fate of Finland",
        ["Descriptor_Deck_Division_SOV_242Gorno_multi"] = "Battle of Dukla Pass", ["Descriptor_Deck_Division_CSSR_1CSAK_multi"] = "Battle of Dukla Pass", ["Descriptor_Deck_Division_CSSR_SNP_multi"] = "Battle of Dukla Pass", ["Descriptor_Deck_Division_GR_18SS_Panzergrenadier_multi"] = "Battle of Dukla Pass", ["Descriptor_Deck_Division_GR_208_Inf_multi"] = "Battle of Dukla Pass", ["Descriptor_Deck_Division_HO_13_Infanterie_multi"] = "Battle of Dukla Pass",
        ["Descriptor_Deck_Division_YUG_NOV_multi"] = "Nemesis: Drvar", ["Descriptor_Deck_Division_GR_Rosselsprung_multi"] = "Nemesis: Drvar",
        ["Descriptor_Deck_Division_US_4th_Armored_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_US_1st_Infantry_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_US_101st_Airborne_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_FR_DBSAS_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_UK_Guards_Armoured_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_UK_7th_Armoured_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_CAN_4th_Armoured_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_2_Panzer_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_9_Panzer_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_1SS_Panzer_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_16_Luftwaffe_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_91_Luftlande_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_716_Infanterie_multi"] = "Tribute to Normandy '44", ["Descriptor_Deck_Division_GR_Festung_GrossParis_multi"] = "Tribute to Normandy '44",
        ["Descriptor_Deck_Division_US_2nd_Infantry_multi"] = "Tribute to D-Day", ["Descriptor_Deck_Division_UK_6_Airborne_multi"] = "Tribute to D-Day", ["Descriptor_Deck_Division_GR_12SS_Panzer_multi"] = "Tribute to D-Day", ["Descriptor_Deck_Division_GR_17SS_Panzergrenadier_multi"] = "Tribute to D-Day", ["Descriptor_Deck_Division_GR_3_Fallschirmjager_multi"] = "Tribute to D-Day", ["Descriptor_Deck_Division_POL_1_Pancera_multi"] = "Tribute to D-Day",
        ["Descriptor_Deck_Division_US_1st_ATF_multi"] = "Men of Steel", ["Descriptor_Deck_Division_FR_Groupement_Dody_multi"] = "Men of Steel", ["Descriptor_Deck_Division_UK_1st_SSB_multi"] = "Men of Steel", ["Descriptor_Deck_Division_BUL_Sofia_Brigade_multi"] = "Men of Steel", ["Descriptor_Deck_Division_GR_KG_Tettau_multi"] = "Men of Steel", ["Descriptor_Deck_Division_GR_715_Infanteri_multi"] = "Men of Steel", ["Descriptor_Deck_Division_HO_1_Panzer_multi"] = "Men of Steel", ["Descriptor_Deck_Division_FIN_17_Division_multi"] = "Men of Steel",
        ["Descriptor_Deck_Division_US_TF_45_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_UK_8Indian_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_SA_6SAAD_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_ITA_CIL_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_GR_26_Panzer_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_GR_4_Fallschirmjager_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_GR_5_Gebirgs_multi"] = "Tribute to the Liberation of Italy", ["Descriptor_Deck_Division_RSI_Monterosa_multi"] = "Tribute to the Liberation of Italy",
        ["Descriptor_Deck_Division_FR_1e_DFL_multi"] = "Nemesis: Storming Toulon", ["Descriptor_Deck_Division_GR_Verteidigungsbereich_Toulon_multi"] = "Nemesis: Storming Toulon",
        ["Descriptor_Deck_Division_UK_43Wessex_multi"] = "Nemesis: Hell's Highway", ["Descriptor_Deck_Division_GR_KG_Walther_multi"] = "Nemesis: Hell's Highway",
        ["Descriptor_Deck_Division_NZ_2nd_NZ_multi"] = "Nemesis: Battle of Rimini", ["Descriptor_Deck_Division_GR_1_Fallschirmjager_multi"] = "Nemesis: Battle of Rimini",
        ["Descriptor_Deck_Division_CSSR_1_CIABG_multi"] = "Nemesis: Siege of Dunkirk", ["Descriptor_Deck_Division_GR_Festung_Dunkirk_multi"] = "Nemesis: Siege of Dunkirk",
        ["Descriptor_Deck_Division_ROU2_8_CavMot_multi"] = "Blood Feud in Transylvania", ["Descriptor_Deck_Division_ROU2_9_Infanterie_multi"] = "Blood Feud in Transylvania", ["Descriptor_Deck_Division_ROU2_Corp6T_multi"] = "Blood Feud in Transylvania", ["Descriptor_Deck_Division_GR_Sperr_Kessel_multi"] = "Blood Feud in Transylvania", ["Descriptor_Deck_Division_HO_2_Panzer_multi"] = "Blood Feud in Transylvania", ["Descriptor_Deck_Division_HO_25_Infanterie_multi"] = "Blood Feud in Transylvania",
        ["Descriptor_Deck_Division_POL_1DI_AWP_multi"] = "Death on the Vistula", ["Descriptor_Deck_Division_POL_ArmiaKrajowa_multi"] = "Death on the Vistula", ["Descriptor_Deck_Division_GR_Panzer_HG_multi"] = "Death on the Vistula", ["Descriptor_Deck_Division_GR_5SS_Panzer_multi"] = "Death on the Vistula",
    };

    /// <summary>
    /// Steel Division 2's other divisions that belong to a DLC for the game's generator, though its division picker shows them
    /// as the base game's: those of two free packs, and of the packs' historical battles. Each of the game's 170 playable
    /// divisions was given a card of a mod's (January 2027); it stops on these 38 and the 84 above, and takes one in the rest.
    /// </summary>
    private static readonly HashSet<string> SteelDivisionUntagged = new(StringComparer.Ordinal)
    {
        // Back to War and the pre-order pack
        "Descriptor_Deck_Division_CAN_3CID_Dv2", "Descriptor_Deck_Division_FR_2e_DB_multi", "Descriptor_Deck_Division_GR_116_Panzer_multi", "Descriptor_Deck_Division_GR_1_Skijager_multi",
        "Descriptor_Deck_Division_GR_21_Panzer_multi", "Descriptor_Deck_Division_GR_352_Infanterie_multi", "Descriptor_Deck_Division_GR_Panzer_Lehr_multi", "Descriptor_Deck_Division_SOV_3CCharGd_multi",
        "Descriptor_Deck_Division_UK_15Scot_multi", "Descriptor_Deck_Division_US_3rd_Armored_Dv2",
        // the historical battles of the DLC packs
        "Descriptor_Deck_Division_FIN_Bjorkman_Tali_HB", "Descriptor_Deck_Division_FIN_Ekman_Ilomantsi_HB", "Descriptor_Deck_Division_FIN_Forsberg_Tali_HB", "Descriptor_Deck_Division_FIN_JaegerBrig_Tali_HB",
        "Descriptor_Deck_Division_FIN_URR_Ilomantsi_HB", "Descriptor_Deck_Division_GR_102_Inf_Siedlce_HB", "Descriptor_Deck_Division_GR_3SS_Panzer_Siedlce_HB", "Descriptor_Deck_Division_GR_Felzmann_Brest_HB",
        "Descriptor_Deck_Division_GR_Grenadier_Brigade_1132_Vistula_HB", "Descriptor_Deck_Division_GR_KG17_Infanterie_Vistula_HB", "Descriptor_Deck_Division_GR_KGXXIII_Brest_HB", "Descriptor_Deck_Division_GR_KG_BOESE_Losice_HB",
        "Descriptor_Deck_Division_GR_KG_Hussard_Losice_HB", "Descriptor_Deck_Division_GR_Krampnitz_Battalion_Vistula_HB", "Descriptor_Deck_Division_POL_1DI_AWP_Vistula_HB", "Descriptor_Deck_Division_POL_2DI_AWP_Vistula_HB",
        "Descriptor_Deck_Division_POL_Support_Group_AWP_Vistula_HB", "Descriptor_Deck_Division_SOV_1046Polk_Ilomantsii_HB", "Descriptor_Deck_Division_SOV_110GRifleRgt_Brest_HB", "Descriptor_Deck_Division_SOV_113GRifleRgt_Brest_HB",
        "Descriptor_Deck_Division_SOV_12th_Guards_Cav_Losice_HB", "Descriptor_Deck_Division_SOV_20_Tank_Brig_Siedlce_HB", "Descriptor_Deck_Division_SOV_36_Tank_Brig_Siedlce_HB", "Descriptor_Deck_Division_SOV_3NavalBrig_Ilomantsii_HB",
        "Descriptor_Deck_Division_SOV_3rdMobileGr_Tali_HB", "Descriptor_Deck_Division_SOV_45GRD_Tali_HB", "Descriptor_Deck_Division_SOV_63GRD_Tali_HB", "Descriptor_Deck_Division_SOV_9th_Guards_Cav_Losice_HB",
    };

    /// <summary>The DLC pack a division comes with, such as "NORTHAG"; null for a division of the base game or a mod's own.</summary>
    public static string? PackOf(string descriptor) => Warno.GetValueOrDefault(descriptor) ?? SteelDivision.GetValueOrDefault(descriptor);

    /// <summary>
    /// Whether a division comes with one of Steel Division 2's DLC packs for the game's generator: those its division picker
    /// shows as a DLC's, and others it shows as the base game's (<see cref="SteelDivisionUntagged"/>).
    /// </summary>
    public static bool IsSteelDivisionDlc(string descriptor) => SteelDivision.ContainsKey(descriptor) || SteelDivisionUntagged.Contains(descriptor);
}
