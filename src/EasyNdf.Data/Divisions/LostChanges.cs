using System.Text.Json.Nodes;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Divisions;

/// <summary>What the game no longer has that a mod changes or makes from.</summary>
/// <param name="Descriptor">Its descriptor.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Own">The mod's own things that are lost with it, by descriptor: itself for a change to it, a unit or weapon made from it.</param>
public sealed record LostThing(string Descriptor, LostKind Kind, List<string> Own);

/// <summary>The kinds of <see cref="LostThing"/>.</summary>
public enum LostKind { Unit, Weapon, Division, Loadout }

/// <summary>
/// What a mod changes, or makes from, that the Armory's source does not have: a unit, weapon, division or loadout a game
/// update took out or renamed. No rule can be made for these changes, so the ones made while the game had them are kept
/// as they are when the Armory presets are made again (<see cref="ArmoryPresets.Update"/>), and the rest of the mod is
/// changed as ever. Each can be deleted or made editable on the Mods tab.
/// </summary>
/// <param name="Units">The mod's units and unit changes that are lost, by the unit's descriptor.</param>
/// <param name="Weapons">The mod's weapons and weapon changes that are lost, by the weapon's descriptor.</param>
/// <param name="Divisions">The mod's divisions and division changes that are lost, by the division's descriptor.</param>
/// <param name="DivisionUnits">Units a division the game still has had, that the mod changes there, and the game no longer has: made again, the change would put the unit in.</param>
/// <param name="Missing">What the source does not have, each once.</param>
public sealed record LostChanges(IReadOnlySet<string> Units, IReadOnlySet<string> Weapons, IReadOnlySet<string> Divisions,
    IReadOnlySet<(string Division, string Unit)> DivisionUnits, IReadOnlyList<LostThing> Missing)
{
    /// <summary>Whether nothing is lost.</summary>
    public bool IsEmpty => Units.Count == 0 && Weapons.Count == 0 && Divisions.Count == 0 && DivisionUnits.Count == 0;

    /// <summary>What of a mod's changes is lost with a source.</summary>
    /// <param name="mod">The mod, with the Armory presets it has.</param>
    /// <param name="divisions">The source's divisions.</param>
    /// <param name="units">The source's units.</param>
    /// <param name="weapons">The source's weapons.</param>
    /// <param name="loadouts">The source's loadouts; null when not known.</param>
    public static LostChanges Of(Mod mod, IReadOnlyList<Division> divisions, IReadOnlyList<Unit> units, IReadOnlyList<Weapon> weapons, IReadOnlyDictionary<string, Loadout>? loadouts)
    {
        var missing = new List<LostThing>();
        void Lose(string descriptor, LostKind kind, string own)
        {
            if (missing.FirstOrDefault(thing => thing.Descriptor == descriptor) is LostThing known) known.Own.Add(own);
            else missing.Add(new LostThing(descriptor, kind, [own]));
        }

        HashSet<string> haveUnits = [.. units.Select(unit => unit.Descriptor)];
        var lostDivisions = new HashSet<string>(StringComparer.Ordinal);
        var divisionUnits = new HashSet<(string, string)>();
        if (mod.Divisions.Count > 0)
        {
            var have = new Dictionary<string, Division>(StringComparer.Ordinal);
            foreach (Division division in divisions) have.TryAdd(division.Descriptor, division);
            foreach (ModDivision entry in mod.Divisions)
            {
                if (!have.TryGetValue(entry.StartsFrom, out Division? start))
                {
                    lostDivisions.Add(entry.Descriptor);
                    Lose(entry.StartsFrom, LostKind.Division, entry.Descriptor);
                    continue;
                }
                if (entry.IsNew) continue;
                foreach (string unit in entry.Added.Select(rule => rule.Unit).Where(unit => !haveUnits.Contains(unit) && start.Units.All(each => each.Unit != unit)))
                {
                    // one the mod put in itself keeps being put in; one it changed there has a rule for each value (a cap on the
                    // transports it brought in is no value of it: in Steel Division 2 one put in has that too)
                    if (!ArmoryPresets.RulesOf(mod).Any(rule => IsChangeOf(rule, entry.Descriptor, unit) && !IsTransportCap(rule))) continue;
                    divisionUnits.Add((entry.Descriptor, unit));
                    Lose(unit, LostKind.Unit, unit);
                }
            }
        }

        var lostUnits = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModUnit unit in mod.Units)
            if (!haveUnits.Contains(unit.MadeFrom))
            {
                lostUnits.Add(unit.Descriptor);
                Lose(unit.MadeFrom, LostKind.Unit, unit.Descriptor);
            }
        foreach (UnitEdit edit in mod.UnitEdits)
            if (!haveUnits.Contains(edit.Descriptor))
            {
                lostUnits.Add(edit.Descriptor);
                Lose(edit.Descriptor, LostKind.Unit, edit.Descriptor);
            }
        foreach ((string descriptor, UnitValues values) in mod.Units.Select(unit => (unit.Descriptor, (UnitValues)unit)).Concat(mod.UnitEdits.Select(edit => (edit.Descriptor, (UnitValues)edit))))
            if (values.LoadoutChanges.Count > 0 && values.LoadoutFrom is string from && loadouts?.ContainsKey(from) != true && lostUnits.Add(descriptor))
                Lose(from, LostKind.Loadout, descriptor);

        var lostWeapons = new HashSet<string>(StringComparer.Ordinal);
        if (mod.Weapons.Count > 0 || mod.WeaponEdits.Count > 0)
        {
            HashSet<string> have = [.. weapons.Select(weapon => weapon.Descriptor)];
            foreach (WeaponEdit edit in mod.WeaponEdits.Where(edit => !have.Contains(edit.Descriptor)))
            {
                lostWeapons.Add(edit.Descriptor);
                Lose(edit.Descriptor, LostKind.Weapon, edit.Descriptor);
            }
            // a copy of a copy is lost with the copy it is made from
            HashSet<string> own = [.. mod.Weapons.Select(weapon => weapon.Descriptor)];
            foreach (ModWeapon copy in mod.Weapons.Where(copy => !own.Contains(copy.MadeFrom) && !have.Contains(copy.MadeFrom)))
            {
                lostWeapons.Add(copy.Descriptor);
                Lose(copy.MadeFrom, LostKind.Weapon, copy.Descriptor);
            }
            while (mod.Weapons.Any(copy => lostWeapons.Contains(copy.MadeFrom) && !have.Contains(copy.MadeFrom) && lostWeapons.Add(copy.Descriptor))) { }
        }
        return new LostChanges(lostUnits, lostWeapons, lostDivisions, divisionUnits, missing);
    }

    /// <summary>Whether a rule changes one of a division's values of a unit the division has ("Unit:Descriptor_Unit_X:Cards").</summary>
    private static bool IsChangeOf(JsonNode? rule, string division, string unit) =>
        ArmoryPresets.IsLocked(rule) && rule?[DivisionChangeRules.ArmoryKey] is JsonObject armory && (string?)armory[DivisionChangeRules.DivisionKey] == division
        && ((string?)armory[DivisionChangeRules.ChangeKey])?.StartsWith("Unit:" + unit + ":", StringComparison.Ordinal) == true;

    private static bool IsTransportCap(JsonNode? rule) => ((string?)rule?[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ChangeKey])?.Split(':') is ["Unit", _, "TransportCap", ..];

    /// <summary>Whether a rule the Armory made is for a change that is lost.</summary>
    public bool Holds(JsonNode? rule)
    {
        if (rule?[DivisionChangeRules.ArmoryKey] is not JsonObject armory) return false;
        // a number for deck codes is written for any unit, whatever the source has
        if ((string?)armory[UnitChangeRules.UnitKey] is string unit) return Units.Contains(unit) && (string?)armory[DivisionChangeRules.ChangeKey] != UnitChangeRules.DeckNumberChange;
        if ((string?)armory[WeaponChangeRules.WeaponKey] is string weapon) return Weapons.Contains(weapon);
        return (string?)armory[DivisionChangeRules.DivisionKey] is string division
            && (Divisions.Contains(division) || DivisionUnits.Any(pair => pair.Division == division && IsChangeOf(rule, division, pair.Unit)));
    }

    /// <summary>Whether a rule just made would put a unit the game no longer has in a division that had it (see <see cref="DivisionUnits"/>).</summary>
    private bool PutsBack(JsonNode? rule) =>
        rule?[DivisionChangeRules.ArmoryKey] is JsonObject armory && (string?)armory[DivisionChangeRules.DivisionKey] is string division
        && (string?)armory[DivisionChangeRules.ChangeKey] is string change && change.StartsWith("UnitIn:", StringComparison.Ordinal) && DivisionUnits.Contains((division, change["UnitIn:".Length..]));

    /// <summary>
    /// Puts the rules a preset has for what is lost among those just made for it: each in the group of its heading's name,
    /// else under a copy of its heading, at the end.
    /// </summary>
    /// <param name="made">The rules just made for the preset.</param>
    /// <param name="preset">The preset as it was.</param>
    public void KeepIn(JsonArray made, ModPreset? preset)
    {
        if (IsEmpty) return;
        foreach (JsonNode? wrong in made.Where(PutsBack).ToList()) made.Remove(wrong);
        JsonNode? heading = null;
        foreach (JsonNode? rule in preset?.Rules ?? [])
        {
            if (rule is null) continue;
            if ((string?)rule["Kind"] == "Group")
            {
                heading = rule;
                continue;
            }
            if (JsonValues.IsTruthy(rule["OutOfGroup"])) heading = null;
            if (!ArmoryPresets.IsLocked(rule) || !Holds(rule)) continue;
            string name = (string?)heading?["Name"] ?? "";
            int at = made.ToList().FindLastIndex(each => (string?)each?["Kind"] == "Group" && (string?)each["Name"] == name);
            if (at < 0 && heading is not null)
            {
                JsonNode copy = heading.DeepClone();
                // a rule kept by hand may have left its heading kept by hand too: this one is the Armory's again
                if (copy[DivisionChangeRules.ArmoryKey] is JsonObject armory) armory.Remove(DivisionChangeRules.LockedKey);
                made.Add(copy);
                at = made.Count - 1;
            }
            int end = at < 0 ? made.Count : at + 1;
            while (end < made.Count && (string?)made[end]?["Kind"] != "Group") end++;
            made.Insert(end, rule.DeepClone());
        }
        // a heading whose only rules were left out
        for (int at = made.Count - 1; at >= 0; at--)
            if ((string?)made[at]?["Kind"] == "Group" && (at == made.Count - 1 || (string?)made[at + 1]?["Kind"] == "Group")) made.RemoveAt(at);
    }
}
