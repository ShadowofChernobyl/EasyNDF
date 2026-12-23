namespace EasyNdf.Data.Units;

/// <summary>
/// The game's abilities a specialty of the mod's own can give units (those units carry, in their
/// TCapaciteModuleDescriptor's DefaultSkillList), each with the helper abilities the game always gives with it, and
/// how a specialty's abilities are written into a unit.
/// </summary>
public static class SpecialtyAbilities
{
    /// <summary>What the game's ability descriptors' names start with: "Capacite_Choc".</summary>
    public const string Prefix = "Capacite_";

    /// <summary>An ability offered: its name as the game names it, its name in English, and the helpers that go with it.</summary>
    public sealed record GameAbility(string Name, string Title, IReadOnlyList<string> Helpers);

    /// <summary>The abilities offered, in the order the list shows them.</summary>
    public static IReadOnlyList<GameAbility> All { get; } =
    [
        new("Choc", "Shock", ["Choc_feedback"]),
        new("resolute", "Resolute", []),
        new("reserviste", "Reservist", []),
        new("militia", "Militia", []),
        new("security", "Security", []),
        new("MilitaryPolice", "Military Police", ["MilitaryPolice_feedback"]),
        new("IFV", "IFV", []),
        new("sniper", "Sniper", ["sniper_feedback", "sniper_no_snipe"]),
        new("Instructor_INF", "Instructor (infantry)", []),
        new("Instructor_TNK", "Instructor (tanks)", []),
        new("GSR", "Ground Surveillance Radar", []),
        new("Counter_Battery_Radar", "Counter-Battery Radar", []),
        new("sigint_close", "SIGINT (close)", ["sigint_feedback"]),
        new("sigint_far", "SIGINT (far)", ["sigint_feedback"]),
        new("electronic_warfare", "Electronic Warfare", []),
        new("jammer", "Jammer", []),
        new("jammer_arty", "Jammer (artillery)", []),
        new("jammer_gsr", "Jammer (radar)", []),
        new("UAV", "UAV", []),
        new("eo_dazzler", "Electro-optical Dazzler", []),
        new("gunship_plane", "Gunship", []),
        new("Artillerie_tag_on_shoot", "Marked When Firing", []),
    ];

    /// <summary>The ability of a name; null for one not offered.</summary>
    public static GameAbility? Of(string name) => All.FirstOrDefault(ability => ability.Name == name);

    /// <summary>
    /// The abilities a unit is to be given for the mod's specialties it has (<see cref="SpecialtyEffects.Of"/> gives
    /// those that change something), with their helpers, that it does not have yet; in order, each once.
    /// </summary>
    /// <param name="values">The mod's values for the unit.</param>
    /// <param name="start">The game unit it starts from.</param>
    /// <param name="specialties">The mod's specialties, by code name.</param>
    public static List<string> ToAdd(UnitValues values, Unit start, IReadOnlyDictionary<string, ModSpecialty> specialties)
    {
        var has = new HashSet<string>(start.Abilities ?? [], StringComparer.Ordinal);
        var added = new List<string>();
        foreach (string name in (values.Specialties ?? start.Specialties).Distinct())
        {
            if (!specialties.TryGetValue(name, out ModSpecialty? specialty)) continue;
            foreach (string ability in specialty.Abilities)
                foreach (string each in (Of(ability)?.Helpers ?? []).Prepend(ability))
                    if (has.Add(each)) added.Add(each);
        }
        return added;
    }

    /// <summary>An ability as a unit's DefaultSkillList names it: "$/GFX/EffectCapacity/Capacite_Choc".</summary>
    public static string Reference(string name) => "$/GFX/EffectCapacity/" + Prefix + name;

    /// <summary>The abilities module a unit without one is given: "TCapaciteModuleDescriptor(DefaultSkillList = [...])".</summary>
    public static string Module(IEnumerable<string> abilities) =>
        "TCapaciteModuleDescriptor(DefaultSkillList = [" + string.Join(", ", abilities.Select(Reference)) + "])";
}
