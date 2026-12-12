using System.Text.Json.Nodes;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// One change the user makes to a unit's weapons, in the Unit pane or the New Unit window's Weapons step, by its place
/// in the unit's loadout as the game has it (<see cref="Loadout"/>):
/// <list type="bullet">
/// <item><see cref="Swap"/>: the weapon mounted there is another, the mount keeping its turret, ammo box, flash and sound;</item>
/// <item><see cref="Count"/>: the mount has another number of the weapon (NbWeapons);</item>
/// <item><see cref="Salvos"/>: an ammo box holds another number of salvos (the loadout's Salves);</item>
/// <item><see cref="Remove"/>: the weapon mounted there is taken off;</item>
/// <item><see cref="Add"/>: a weapon is mounted on a turret, after its own, with an ammo box of its own;</item>
/// <item><see cref="NewTurret"/>: a turret is added after the unit's own, with no weapon until one is added to it.</item>
/// <item><see cref="Aim"/>: one of the unit's own turrets fires or turns within another arc, or aims higher or lower.</item>
/// </list>
/// The unit's rules give it a loadout of its own, a copy of the one it had, and make the changes there only
/// (<see cref="LoadoutRules"/>).
/// </summary>
/// <param name="Kind"><see cref="Swap"/>, <see cref="Count"/>, <see cref="Salvos"/>, <see cref="Remove"/>, <see cref="Add"/>, <see cref="NewTurret"/> or <see cref="Aim"/>.</param>
/// <param name="Turret">
/// The turret's place in the loadout; unused for <see cref="Salvos"/>. A turret added takes the place after the unit's
/// own and the turrets added before it.
/// </param>
/// <param name="Mount">
/// The mount's place on the turret; for <see cref="Add"/>, the place the new weapon takes after the turret's own; for
/// <see cref="Salvos"/>, the ammo box's place.
/// </param>
/// <param name="Ammunition">The weapon put there, by its ammunition's descriptor; empty for the others.</param>
/// <param name="MountText">
/// For <see cref="Remove"/>: the mount as the game's file has it, written as the engine writes it, which the rule finds
/// to take out. For <see cref="Add"/>: the new mount, as <see cref="LoadoutRules.NewMountText"/> writes it. For
/// <see cref="NewTurret"/>: the new turret, as <see cref="LoadoutRules.NewTurretText"/> writes it. For <see cref="Aim"/>:
/// the turret's values changed, as <see cref="LoadoutRules.AimText"/> writes them.
/// </param>
/// <param name="Number">
/// For <see cref="Count"/>: how many of the weapon; for <see cref="Salvos"/>: the box's salvos; for <see cref="Add"/>:
/// the salvos of the new weapon's own ammo box; for an aircraft's <see cref="NewTurret"/>: the turret part of its model
/// that turns it (the N of tourelle_0N), 0 when none does.
/// </param>
/// <param name="FiresFrom">
/// For <see cref="NewTurret"/>: the point of the unit's 3D model its weapons fire from, such as "fx_tourelle1_tir_01",
/// or an aircraft's next free mounts for hung weapons ("as", or "aa" for air-to-air); empty for a squad's, whose
/// soldiers fire.
/// </param>
public sealed record LoadoutChange(string Kind, int Turret, int Mount, string Ammunition = "", string MountText = "", int Number = 0, string FiresFrom = "")
{
    /// <summary>The kinds of change.</summary>
    public const string Swap = "Swap", Count = "Count", Salvos = "Salvos", Remove = "Remove", Add = "Add", NewTurret = "Turret", Aim = "Aim";

    /// <summary>The change as an entry of the mod file; what it does not need is left out.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["Kind"] = Kind, ["Turret"] = Turret, ["Mount"] = Mount };
        if (Ammunition != "") json["Ammunition"] = Ammunition;
        if (MountText != "") json["MountText"] = MountText;
        if (Number != 0) json["Number"] = Number;
        if (FiresFrom != "") json["FiresFrom"] = FiresFrom;
        return json;
    }

    /// <summary>Reads an entry of the mod file; null for one this version does not know.</summary>
    public static LoadoutChange? FromJson(JsonNode? node)
    {
        if (node is not JsonObject json) return null;
        string kind = JsonValues.AsText(json["Kind"]);
        if (kind is not (Swap or Count or Salvos or Remove or Add or NewTurret or Aim)) return null;
        // "Rounds" was the number's first name
        return new LoadoutChange(kind, WholeNumber(json["Turret"]), WholeNumber(json["Mount"]),
            JsonValues.AsText(json["Ammunition"]), JsonValues.AsText(json["MountText"]), WholeNumber(json["Number"] ?? json["Rounds"]),
            JsonValues.AsText(json["FiresFrom"]));
    }

    /// <summary>
    /// A whole number of an entry: one read from a mod file, or one just written (a copy made in memory keeps its numbers
    /// as whole numbers, which do not read as decimals).
    /// </summary>
    private static int WholeNumber(JsonNode? node)
    {
        if (node is not JsonValue value) return 0;
        if (value.TryGetValue(out int whole)) return whole;
        return value.TryGetValue(out double number) ? (int)Math.Round(number) : 0;
    }
}
