using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>
/// What WARNO asks of its files together when it makes a mod or shows it, which no single object shows: a unit needs the
/// modules its orders, abilities and weapons work with, a division's transports must be able to carry its units, a
/// battlegroup keeps to its division, and names, ids and pictures are given once. Every file of the game keeps to all of
/// it; a kind the game's own files break is not judged (<see cref="FindNew"/>), so a game update that changes what WARNO
/// asks never stops an export.
/// </summary>
public static class LoadChecks
{
    /// <summary>The most weapons with an ammo box of their own WARNO has room to show for a unit: it closes when one with more is selected.</summary>
    public const int MostWeaponsShown = 8;

    public const string UnitsFile = "Generated/Gameplay/TacticalUnits.ndf", WeaponSetsFile = "Generated/Gameplay/Gfx/WeaponDescriptor.ndf";
    private const string OrdersFile = "Generated/Gameplay/Gfx/OrderAvailability_Tactic.ndf", AbilitiesFile = "Generated/Gameplay/Gfx/CapaciteList.ndf",
        DamageFile = "Generated/Gameplay/Gfx/DamageResistance.ndf", TraitsFile = "Generated/UserInterface/WeaponTraits.ndf", SpecialtiesFile = "Generated/UserInterface/UnitSpecialties.ndf",
        BuildingsFile = "Generated/Gameplay/Gfx/BuildingDescriptors.ndf";
    private static readonly string[] AmmunitionFiles = ["Generated/Gameplay/Gfx/Ammunition.ndf", "Generated/Gameplay/Gfx/AmmunitionMissiles.ndf"];

    /// <summary>The files read, by their place under GameData.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        UnitsFile, BuildingsFile, WeaponSetsFile, OrdersFile, AbilitiesFile, DamageFile, TraitsFile, SpecialtiesFile, .. AmmunitionFiles, .. SharedModules.Files,
        .. DivisionChecks.Files.Select(PathOf), .. LookChecks.Files, .. LookChecks.TemplateFiles, .. PictureChecks.Files,
    ];

    /// <summary>The place under GameData of a file these checks read, by its folder and name on the Files tab; null for any other.</summary>
    public static string? PlaceOf(string folder, string name)
    {
        List<string> same = [.. Files.Where(file => file.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase))];
        // two files share the name ModulesStandard.ndf: the folder tells which it is
        string inFolder = "/" + folder.Replace('\\', '/').Trim('/') + "/" + name;
        return same.Count <= 1 ? same.FirstOrDefault() : same.OrderByDescending(file => file.Length).FirstOrDefault(file => inFolder.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase));
    }

    private static string PathOf(string divisionFile) => (divisionFile == DivisionChecks.TypesFile ? "Generated/UserInterface/" : "Generated/Gameplay/Decks/") + divisionFile;

    /// <summary>The problems in the files as the mods leave them, those of a kind the game's own files have left out.</summary>
    /// <param name="textOf">A file's text, by its place under GameData; null for one that is not known, and nothing that needs it is judged.</param>
    /// <param name="gameTextOf">The same, as the game has it: read only when something is found.</param>
    /// <param name="changed">Whether the mods change a file: what needs none of the changed ones is not looked at.</param>
    public static List<LoadProblem> FindNew(Func<string, string?> textOf, Func<string, string?> gameTextOf, Func<string, bool> changed)
    {
        List<LoadProblem> found = Find(textOf, changed);
        if (found.Count == 0) return found;
        HashSet<LoadFault> theGames = [.. Find(gameTextOf, file => changed(file)).Select(problem => problem.Fault)];
        return [.. found.Where(problem => !theGames.Contains(problem.Fault))];
    }

    /// <summary>The problems in the files (<see cref="FindNew"/>), whatever the game's own have.</summary>
    public static List<LoadProblem> Find(Func<string, string?> textOf, Func<string, bool> changed)
    {
        bool Any(params IEnumerable<string>[] files) => files.Any(group => group.Any(changed));
        string[] unitParts = [UnitsFile, WeaponSetsFile, OrdersFile, AbilitiesFile, .. SharedModules.Files];
        IEnumerable<string> divisionFiles = DivisionChecks.Files.Select(PathOf);
        // Tuned for speed: the units' file alone is 30 MB, so it is read only for what the mods can have changed, once for
        // every look, and beside the other files. Keep it that way when tidying.
        bool looksAtUnits = Any(unitParts, divisionFiles, LookChecks.Files, LookChecks.TemplateFiles, PictureChecks.Files, [DamageFile, SpecialtiesFile, BuildingsFile]);
        bool looksAtSets = Any(unitParts, PictureChecks.Files, [TraitsFile]);
        bool looksAtAmmunition = Any(AmmunitionFiles, [DamageFile]);

        Task<List<UnitFacts>?> units = Task.Run(() =>
        {
            if (!looksAtUnits || textOf(UnitsFile) is not string text) return null;
            Dictionary<string, string> shared = SharedModules.From(SharedModules.Files.Select(textOf).OfType<string>());
            return Reading.Of(text, declaration => UnitFacts.From(declaration, shared));
        });
        Task<Dictionary<string, WeaponSetFacts>?> sets = Task.Run(() => looksAtSets && textOf(WeaponSetsFile) is string text
            ? Reading.Of(text, WeaponSetFacts.From).GroupBy(set => set.Name).ToDictionary(same => same.Key, same => same.Last(), StringComparer.Ordinal) : null);
        Task<DivisionChecks?> divisions = Task.Run(() => Any(divisionFiles, [UnitsFile]) ? DivisionChecks.From(file => textOf(PathOf(file))) : null);
        Task<LookChecks?> looks = Task.Run(() => Any(LookChecks.Files, LookChecks.TemplateFiles, [UnitsFile]) ? LookChecks.From(textOf) : null);

        var found = new List<LoadProblem>();
        List<UnitFacts>? allUnits = units.GetAwaiter().GetResult();
        Dictionary<string, WeaponSetFacts>? allSets = sets.GetAwaiter().GetResult();
        string unitsName = Path.GetFileName(UnitsFile), setsName = Path.GetFileName(WeaponSetsFile);
        if (allUnits is not null && Any(unitParts))
        {
            Dictionary<string, IReadOnlyList<string>>? orders = textOf(OrdersFile) is string text
                ? Reading.Of(text, declaration => declaration.Value is ListValue list ? Tuple.Create(declaration.Name, (IReadOnlyList<string>)[.. list.Items.Select(Reading.Name).OfType<string>()]) : null)
                    .GroupBy(list => list.Item1).ToDictionary(same => same.Key, same => same.Last().Item2, StringComparer.Ordinal) : null;
            HashSet<string>? onItself = textOf(AbilitiesFile) is string abilities
                ? [.. Reading.Of(abilities, declaration => declaration.Value is ObjectValue ability && ability.Of("SelfEffect") is not null ? declaration.Name : null)] : null;
            found.AddRange(UnitChecks.Find(unitsName, allUnits, allSets, orders, onItself));
        }
        if (allUnits is not null && Any([UnitsFile, SpecialtiesFile]) && KeysIn(textOf(SpecialtiesFile)) is { Count: > 0 } specialties)
            found.AddRange(allUnits.SelectMany(unit => unit.Specialties.Where(specialty => !specialties.Contains(specialty)).Distinct()
                .Select(specialty => new LoadProblem(LoadFault.UnknownSpecialty, unitsName, unit.Name, specialty))));
        if (allSets is not null && Any([WeaponSetsFile, TraitsFile]) && KeysIn(textOf(TraitsFile)) is { Count: > 0 } traits)
            found.AddRange(allSets.Values.SelectMany(set => set.Traits.Where(trait => !traits.Contains(trait)).Select(trait => new LoadProblem(LoadFault.UnknownTrait, setsName, set.Name, trait))));
        if (Any(AmmunitionFiles, [DamageFile, UnitsFile]) && textOf(DamageFile) is string damage) found.AddRange(Levels(textOf, damage, looksAtAmmunition, allUnits, unitsName));
        if (divisions.GetAwaiter().GetResult() is DivisionChecks decks)
        {
            Dictionary<string, UnitFacts>? byName = allUnits?.GroupBy(unit => unit.Name).ToDictionary(same => same.Key, same => same.Last(), StringComparer.Ordinal);
            found.AddRange(decks.Find(byName));
        }
        if (looks.GetAwaiter().GetResult() is LookChecks registered) found.AddRange(registered.Find(unitsName, allUnits));
        if (Any(PictureChecks.Files, [UnitsFile, WeaponSetsFile, SpecialtiesFile, TraitsFile])) found.AddRange(PictureChecks.From(textOf).Find(
        [
            .. IconsIn(SpecialtiesFile, "SpecialtyTextureName"), .. IconsIn(TraitsFile, "TraitTextureName"),
            .. (allUnits ?? []).Where(unit => unit.Picture is not null).Select(unit => (unitsName, unit.Name, unit.Picture!)),
            .. (allSets?.Values ?? Enumerable.Empty<WeaponSetFacts>()).SelectMany(set => set.Pictures.Select(picture => (setsName, set.Name, picture))),
        ]));
        return found;

        // the icons of a file's specialties or weapon traits, each with the name it is listed under
        IEnumerable<(string File, string In, string Name)> IconsIn(string file, string property) => textOf(file) is not string text ? [] :
            Reading.Of(text, declaration => (declaration.Value as ObjectValue)?.Of("Descriptors").Items().OfType<PairValue>()
                .Select(pair => (Key: pair.First.Text() ?? "", Icon: (pair.Second as ObjectValue)?.Of(property).Text())).ToList())
            .SelectMany(icons => icons).Where(each => each.Icon is { Length: > 0 }).Select(each => (Path.GetFileName(file), each.Key, each.Icon!));
    }

    /// <summary>The names the MAP called Descriptors of a file's object has: the weapons' traits, the units' specialties; null without a text.</summary>
    private static HashSet<string>? KeysIn(string? text) => text is null ? null
        : [.. Reading.Of(text, declaration => (declaration.Value as ObjectValue)?.Of("Descriptors").Items().OfType<PairValue>().Select(pair => pair.First.Text()).OfType<string>().ToList()).SelectMany(keys => keys)];

    /// <summary>The damage levels of weapons, and armor levels of units, their families do not have.</summary>
    private static IEnumerable<LoadProblem> Levels(Func<string, string?> textOf, string damageText, bool looksAtAmmunition, List<UnitFacts>? units, string unitsName)
    {
        Dictionary<string, int> Counts(string list) => Reading.Of(damageText, declaration => (declaration.Value as ObjectValue)?.Of(list).Items().OfType<PairValue>()
            .Select(pair => (Family: pair.First.Name() ?? "", Count: pair.Second.Whole() ?? 0)).ToList()).SelectMany(counts => counts).GroupBy(each => each.Family).ToDictionary(same => same.Key, same => same.Last().Count, StringComparer.Ordinal);
        static IEnumerable<LoadProblem> Judge(string file, string name, IEnumerable<(string Family, int Level)> levels, Dictionary<string, int> counts) => levels.Distinct()
            .Select(each => !counts.TryGetValue(each.Family, out int most) ? new LoadProblem(LoadFault.UnknownFamily, file, name, each.Family)
                : each.Level < 1 || each.Level > most ? new LoadProblem(LoadFault.LevelOutOfRange, file, name, each.Family, Number: each.Level, Limit: most) : null).OfType<LoadProblem>();
        Dictionary<string, int> damage = Counts("DamageFamilyCounts"), armor = Counts("ResistanceFamilyCounts");
        if (looksAtAmmunition && damage.Count > 0)
            foreach (string file in AmmunitionFiles)
                if (textOf(file) is string text)
                    foreach (LoadProblem problem in Reading.Of(text, declaration => declaration.Value is ObjectValue { TypeName: "TAmmunitionDescriptor" } weapon
                        ? Tuple.Create(declaration.Name, UnitFacts.LevelsIn(weapon, "TDamageTypeRTTI").ToList()) : null).SelectMany(weapon => Judge(Path.GetFileName(file), weapon.Item1, weapon.Item2, damage)))
                        yield return problem;
        if (units is not null && armor.Count > 0)
            foreach (LoadProblem problem in units.SelectMany(unit => Judge(unitsName, unit.Name, unit.Armor, armor))) yield return problem;
    }
}
