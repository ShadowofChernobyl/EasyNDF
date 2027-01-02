using System.Text;
using System.Text.Json.Nodes;
using EasyNdf.Data.Units;
using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Divisions;

/// <summary>What the Armory's rules for one thing are about: a unit, a weapon or a division.</summary>
public enum ArmorySubjectKind { Unit, Weapon, Division }

/// <summary>A unit, a weapon or a division with rules of the Armory's.</summary>
/// <param name="Kind">Which of them.</param>
/// <param name="Name">Its descriptor.</param>
public sealed record ArmorySubject(ArmorySubjectKind Kind, string Name);

/// <summary>A unit, a weapon or a division whose rules change when some changes are taken back.</summary>
/// <param name="Subject">It.</param>
/// <param name="Goes">Whether it has no rule left; false for one that keeps a rule for another change.</param>
public sealed record ArmoryAffected(ArmorySubject Subject, bool Goes);

/// <summary>
/// What deleting some of a mod's locked rules takes back, and what goes with it, for the question before it. It is tried on a
/// copy of the mod: the changes the rules come from are taken back there and the copy's rules made again, so what is said is
/// what happens, whatever the rules come from. Nothing is changed in the mod before <see cref="Apply"/>.
/// </summary>
public sealed class ArmoryTakeBack
{
    private readonly Mod mod;
    private readonly HashSet<ArmorySubject> picked;
    private readonly List<ArmoryAffected> affected = [];
    private Dictionary<ArmoryChange, List<ArmoryAffected>>? byChange;

    /// <summary>The changes taken back, each once, in the order of the rules picked.</summary>
    public IReadOnlyList<ArmoryChange> Changes { get; }

    /// <summary>The rules picked that are there again without these changes: they only follow from others.</summary>
    public IReadOnlyList<JsonNode?> Staying { get; }

    /// <summary>The mod as it is, and as it is without these changes.</summary>
    public ArmoryOrigins Before { get; }

    /// <inheritdoc cref="Before"/>
    public ArmoryOrigins After { get; }

    /// <param name="mod">The mod.</param>
    /// <param name="rules">The rules picked; headings and rules that are not the Armory's count for nothing.</param>
    /// <param name="originsOf">Reads where a mod's rules come from, with the game's units and weapons.</param>
    /// <param name="update">Makes a mod's Armory presets again.</param>
    public ArmoryTakeBack(Mod mod, IReadOnlyList<JsonNode?> rules, Func<Mod, ArmoryOrigins> originsOf, Action<Mod> update)
    {
        this.mod = mod;
        List<JsonNode?> locked = [.. rules.Where(IsRule)];
        picked = [.. locked.Select(SubjectOf).OfType<ArmorySubject>()];
        Before = originsOf(mod);
        Changes = [.. locked.SelectMany(Before.Of).Distinct()];
        Mod copy = mod.DeepCopy();
        Before.TakeBack(copy, Changes);
        update(copy);
        After = originsOf(copy);
        HashSet<string> left = [.. ArmoryPresets.RulesOf(copy).Where(IsRule).Select(Key)];
        Staying = [.. locked.Where(rule => left.Contains(Key(rule)))];
        Dictionary<ArmorySubject, string> was = TextBySubject(mod), now = TextBySubject(copy);
        foreach ((ArmorySubject subject, string text) in was)
            if (!now.TryGetValue(subject, out string? then)) affected.Add(new(subject, true));
            else if (then != text) affected.Add(new(subject, false));
    }

    /// <summary>Whether deleting takes nothing back that would make any of the rules picked go.</summary>
    public bool IsNothing(int rulesPicked) => Changes.Count == 0 || Staying.Count >= rulesPicked;

    /// <summary>Whether a rule is one of the Armory's, and no heading.</summary>
    public static bool IsRule(JsonNode? rule) => ArmoryPresets.IsLocked(rule) && (string?)rule?["Kind"] != "Group";

    /// <summary>What else changes, besides the rules picked and what the changes were made to.</summary>
    public IReadOnlyList<ArmoryAffected> Others()
    {
        HashSet<ArmorySubject> own = [.. picked, .. Changes.Select(change => change.Kind switch
        {
            ArmoryChangeKind.Unit or ArmoryChangeKind.NewUnit or ArmoryChangeKind.DeckNumber => new ArmorySubject(ArmorySubjectKind.Unit, change.Name),
            ArmoryChangeKind.Weapon or ArmoryChangeKind.NewWeapon or ArmoryChangeKind.TraitOnWeapon => new(ArmorySubjectKind.Weapon, change.Name),
            ArmoryChangeKind.Division or ArmoryChangeKind.NewDivision or ArmoryChangeKind.Battlegroup => new(ArmorySubjectKind.Division, change.Name),
            _ => null,
        }).OfType<ArmorySubject>()];
        return [.. affected.Where(each => !own.Contains(each.Subject))];
    }

    /// <summary>What changes because of one of the changes, the rules picked too: the units with a specialty or a weapon, the divisions a new unit is in.</summary>
    public IReadOnlyList<ArmoryAffected> Of(ArmoryChange change)
    {
        if (byChange is null)
        {
            byChange = [];
            void Add(ArmoryChange of, ArmoryAffected each)
            {
                if (!byChange!.TryGetValue(of, out List<ArmoryAffected>? its)) byChange[of] = its = [];
                if (!its.Contains(each)) its.Add(each);
            }
            Dictionary<ArmorySubject, ArmoryAffected> bySubject = affected.ToDictionary(each => each.Subject);
            HashSet<ArmorySubject> seen = [];
            foreach (JsonNode? rule in ArmoryPresets.RulesOf(mod).Where(IsRule))
                if (SubjectOf(rule) is ArmorySubject { Kind: not ArmorySubjectKind.Division } subject && bySubject.TryGetValue(subject, out ArmoryAffected? each) && seen.Add(subject))
                    foreach (ArmoryChange of in Before.Of(rule)) Add(of, each);
            foreach (ArmoryChange unit in Changes.Where(each => each.Kind == ArmoryChangeKind.NewUnit))
                foreach (ArmoryAffected division in affected.Where(each => each.Subject.Kind == ArmorySubjectKind.Division && Has(each.Subject.Name, unit.Name))) Add(unit, division);
        }
        return byChange.GetValueOrDefault(change) ?? [];
    }

    /// <summary>Takes the changes back in the mod itself. Its presets are the caller's to make again.</summary>
    public void Apply() => Before.TakeBack(mod, Changes);

    private bool Has(string division, string unit) => DivisionChanges.EntryOf(mod, division) is ModDivision entry
        && (entry.Added.Any(each => each.Unit == unit || each.Transports.Contains(unit)) || entry.BattlegroupCards?.Any(card => card.Unit == unit || card.Transport == unit) == true);

    /// <summary>What a rule is for, by which it is found again once the rules are made again.</summary>
    private static string Key(JsonNode? rule)
    {
        JsonNode armory = rule![DivisionChangeRules.ArmoryKey]!;
        // one the abilities with a button share is named after the first of them
        if (OnOrder.SharedPartOf(rule) is string shared) return (string?)armory[DivisionChangeRules.FileKey] + '|' + shared;
        return string.Join('|', new[] { DivisionChangeRules.FileKey, UnitChangeRules.UnitKey, WeaponChangeRules.WeaponKey, DivisionChangeRules.DivisionKey, DivisionChangeRules.ChangeKey }.Select(key => (string?)armory[key]));
    }

    /// <summary>The unit, weapon or division a rule is for; null for one that is for a specialty, a trait, a tab or a nation.</summary>
    public static ArmorySubject? SubjectOf(JsonNode? rule)
    {
        JsonNode? armory = rule?[DivisionChangeRules.ArmoryKey];
        return (string?)armory?[UnitChangeRules.UnitKey] is string unit ? new(ArmorySubjectKind.Unit, unit)
            : (string?)armory?[WeaponChangeRules.WeaponKey] is string weapon ? new(ArmorySubjectKind.Weapon, weapon)
            : (string?)armory?[DivisionChangeRules.DivisionKey] is string division ? new(ArmorySubjectKind.Division, division) : null;
    }

    private static Dictionary<ArmorySubject, string> TextBySubject(Mod mod)
    {
        var texts = new Dictionary<ArmorySubject, StringBuilder>();
        foreach (JsonNode? rule in ArmoryPresets.RulesOf(mod).Where(IsRule))
        {
            if (SubjectOf(rule) is not ArmorySubject subject) continue;
            if (!texts.TryGetValue(subject, out StringBuilder? text)) texts[subject] = text = new StringBuilder();
            text.Append(rule!.ToJsonString()).Append('\n');
        }
        return texts.ToDictionary(each => each.Key, each => each.Value.ToString());
    }
}
