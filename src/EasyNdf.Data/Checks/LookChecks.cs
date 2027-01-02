using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>
/// The names the units' 3D models are registered under (a unit's MimeticName), and the seen-from-afar "ghosts" of them:
/// each registered once, and no look with more operators (what makes it move, sound and smoke) than the game has room for,
/// or mod generation stops.
/// </summary>
internal sealed class LookChecks
{
    /// <summary>The most operators the game has room for in one look, those its template gives it included: with more, WARNO makes no mod.</summary>
    public const int MostParts = 32;

    /// <summary>The files with the templates looks are made with, and the operators those give every look, under GameData.</summary>
    public static IReadOnlyList<string> TemplateFiles { get; } = ["Gameplay/Gfx/Templates/TemplateDepiction.ndf", "Gameplay/Gfx/Units/DepictionOperators.ndf"];

    /// <summary>The files that register them, under GameData.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "Generated/Gameplay/Gfx/Depictions/DepictionVehicles.ndf", "Generated/Gameplay/Gfx/Depictions/DepictionAerialUnits.ndf",
        "Generated/Gameplay/Gfx/Depictions/DepictionVehiclesShowroom.ndf", "Generated/Gameplay/Gfx/Depictions/DepictionAerialUnitsShowroom.ndf",
        "Generated/Gameplay/Gfx/Infanterie/DepictionInfantry.ndf", "Generated/Gameplay/Gfx/Depictions/DepictionHumans.ndf",
        "Generated/Gameplay/Gfx/Depictions/DepictionGhosts.ndf", "Generated/Gameplay/Gfx/Depictions/Pawns.ndf", "Generated/Gameplay/Gfx/Depictions/AirplanePawns.ndf",
    ];

    /// <summary>One name registered: in which file, and whether it is a ghost's.</summary>
    private sealed record Registered(string Key, string File, bool IsGhost);

    private readonly List<Registered> all = [];

    /// <summary>The looks with more operators than <see cref="MostParts"/>: in which file, the name each goes by there, its class or template, and how many.</summary>
    private readonly List<(string File, string Name, string Type, int Parts)> tooMany = [];

    /// <summary>Whether every one of the files was at hand, so a name not found is registered nowhere.</summary>
    public bool IsWhole { get; private init; }

    public static LookChecks From(Func<string, string?> textOf)
    {
        List<(string File, string? Text)> texts = [.. Files.Select(file => (file, textOf(file)))];
        var looks = new LookChecks { IsWhole = texts.All(each => each.Text is not null) };
        var made = new List<(string File, LookParts Look)>();
        var lists = new Dictionary<string, OperatorList>(StringComparer.Ordinal);
        foreach ((string file, string? text) in texts)
        {
            if (text is null) continue;
            string name = Path.GetFileName(file);
            foreach ((List<(string Key, bool IsGhost)> keys, List<LookParts> parts, string list, OperatorList? items) in Reading.Of(text, declaration =>
                Tuple.Create(KeysOf(declaration.Value).ToList(), LookParts.In(declaration), declaration.Name, OperatorList.Of(declaration.Value))))
            {
                looks.all.AddRange(keys.Select(key => new Registered(key.Key, name, key.IsGhost)));
                made.AddRange(parts.Select(part => (name, part)));
                if (items is not null && list != "") lists[list] = items;
            }
        }
        List<string?> templateTexts = [.. TemplateFiles.Select(textOf)];
        // without what the templates give, the operators of a look can't be counted
        if (templateTexts.Contains(null)) return looks;
        var templates = new Dictionary<string, OperatorList>(StringComparer.Ordinal);
        foreach (Declaration declaration in templateTexts.SelectMany(text => Reading.Of(text!, declaration => declaration)))
            if (declaration.TemplateParameters == "") { if (OperatorList.Of(declaration.Value) is OperatorList list) lists[declaration.Name] = list; }
            else templates[declaration.Name] = LookParts.In(declaration).FirstOrDefault()?.Operators ?? OperatorList.None;
        foreach ((string file, LookParts look) in made)
        {
            int parts = look.Type == "TDepictionDescriptor" ? look.Operators.Count(lists)
                : templates.TryGetValue(look.Type, out OperatorList? given) ? given.Count(lists) + (given.TakesTheLooksOwn ? look.Operators.Count(lists) : 0) : 0;
            if (parts > MostParts) looks.tooMany.Add((file, look.Name, look.Type, parts));
        }
        return looks;
    }

    /// <summary>The operators one look is given where it is made: the name it goes by there, its class or template, and them.</summary>
    private sealed record LookParts(string Name, string Type, OperatorList Operators)
    {
        /// <summary>The looks a declaration makes that are given operators, in its order: a unit's, and those of the parts it carries.</summary>
        public static List<LookParts> In(Declaration declaration)
        {
            var found = new List<LookParts>();
            void Look(NdfValue value, string name)
            {
                switch (value)
                {
                    case ObjectValue made:
                        if (made.Of("BlackHoleKey").Text() is { Length: > 0 } key) name = key;
                        foreach (Property property in made.Properties)
                            if (property.Name != "Operators") Look(property.Value, name);
                            else if (OperatorList.Of(property.Value) is OperatorList operators) found.Add(new LookParts(name, made.TypeName, operators));
                        break;
                    case ListValue list:
                        foreach (NdfValue item in list.Items) Look(item, name);
                        break;
                    case PairValue pair:
                        Look(pair.Second, pair.First.Text() ?? name);
                        break;
                }
            }
            Look(declaration.Value, declaration.Name);
            return found;
        }
    }

    /// <summary>A list of operators as it is written: how many of its own, the lists it takes in by name, and whether a template puts the look's own there.</summary>
    private sealed record OperatorList(int Own, IReadOnlyList<string> Lists, bool TakesTheLooksOwn)
    {
        public static OperatorList None { get; } = new(0, [], false);

        /// <summary>A list written out, or several joined with "+"; null for any other value.</summary>
        public static OperatorList? Of(NdfValue value)
        {
            int own = 0;
            bool takes = false, isList = false;
            var lists = new List<string>();
            void Add(NdfValue part)
            {
                switch (part)
                {
                    case ListValue list:
                        isList = true;
                        own += list.Items.Count;
                        break;
                    case BinaryValue { Operator: "+" } sum:
                        Add(sum.Left);
                        Add(sum.Right);
                        break;
                    case ScalarValue { Text: "<Operators>" }:
                        takes = isList = true;
                        break;
                    case ScalarValue named when named.Name() is string name:
                        lists.Add(name);
                        break;
                }
            }
            Add(value);
            // a value that is only another's name is a list where operators are given, and can be anything elsewhere
            return isList || lists.Count > 0 ? new OperatorList(own, lists, takes) : null;
        }

        /// <summary>How many there are; a list that is made in none of the files read counts as none, so a look is never said to have more than it has.</summary>
        public int Count(IReadOnlyDictionary<string, OperatorList> lists, int depth = 0) =>
            Own + (depth > 10 ? 0 : Lists.Sum(name => lists.TryGetValue(name, out OperatorList? list) ? list.Count(lists, depth + 1) : 0));
    }

    private static IEnumerable<(string Key, bool IsGhost)> KeysOf(NdfValue value)
    {
        if (value is not ObjectValue made) return [];
        // a template of one: TacticVehicleDepictionRegistration(BlackHoleKey = 'M1A1_Abrams_US' …)
        if (made.TypeName.EndsWith("DepictionRegistration", StringComparison.Ordinal)) return made.Of("BlackHoleKey").Text() is { Length: > 0 } key ? [(key, made.TypeName.StartsWith("Ghost", StringComparison.Ordinal))] : [];
        return made.TypeName switch
        {
            "TUnitMimeticRegistration" => made.Of("UnitMimetics").Items().OfType<PairValue>().Select(pair => pair.First.Text()).OfType<string>().Select(name => (name, false)),
            "TGhostMimeticRegistration" => made.Of("GhostMimetics").Items().OfType<PairValue>().Select(pair => pair.First.Text()).OfType<string>().Select(name => (name, true)),
            "TTransportedInfantryCatalogEntries" => made.Of("Entries").Items().OfType<ObjectValue>().SelectMany(entry => entry.Of("Identifier").Text() is not string name ? []
                : new[] { ("UnitMimetic", false), ("UnitMimeticGhost", true) }.Where(each => entry.Of(each.Item1) is not null).Select(each => (name, each.Item2))),
            _ => [],
        };
    }

    /// <summary>The names registered twice, the looks with too many operators, and the units whose name is registered nowhere.</summary>
    public IEnumerable<LoadProblem> Find(string unitsFile, IReadOnlyList<UnitFacts>? units)
    {
        foreach (var twice in all.GroupBy(each => (each.Key, each.IsGhost)).Where(same => same.Count() > 1))
            yield return new LoadProblem(LoadFault.LookTwice, twice.Last().File, twice.Key.Key);
        // said of the first unit that has the look, by its own name where none has
        foreach ((string file, string name, string type, int parts) in tooMany)
            yield return new LoadProblem(LoadFault.TooManyParts, file, name, units?.FirstOrDefault(unit => unit.Look == name)?.Name ?? "", type, parts, MostParts);
        if (units is null || !IsWhole) yield break;
        HashSet<string> registered = [.. all.Where(each => !each.IsGhost).Select(each => each.Key)];
        foreach (UnitFacts unit in units)
            if (unit.Look is string look && !registered.Contains(look)) yield return new LoadProblem(LoadFault.NoLook, unitsFile, unit.Name, look);
    }
}

/// <summary>The pictures units, weapons and divisions show, by the names the banks give them: each once, and each there.</summary>
internal sealed class PictureChecks
{
    /// <summary>The files with a bank of pictures (TBUCKToolAdditionalTextureBank), under GameData.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "Generated/UserInterface/Textures/ButtonTexturesUnites.ndf", "Generated/UserInterface/Textures/ButtonTexturesPawns.ndf", "Generated/UserInterface/Textures/DivisionTextures.ndf",
        "Generated/UserInterface/Textures/MinimapIcons.ndf", "Generated/UserInterface/Textures/RTSNatoTextures.ndf", "Generated/UserInterface/Textures/StrategicRTSNatoTextures.ndf",
        "Generated/UserInterface/Textures/SpecialityIconTextures.ndf", "Generated/UserInterface/Textures/WeaponTextures.ndf", "Generated/UserInterface/UISpecificCountriesInfos.ndf",
        "Gameplay/UI/Resources/Textures/Textures.ndf", "UserInterface/Style/DefaultStyle/StyleTextures.ndf", "UserInterface/Textures/BattleOrderTextures.ndf",
        "UserInterface/Use/Common/BUCKTextureBank.ndf", "UserInterface/Use/Common/CommonTextures.ndf", "UserInterface/Use/Common/UICommonLDHint_ressources.ndf",
        "UserInterface/Use/InGame/UIInGameLDHint_ressources.ndf", "UserInterface/Use/InGame/UseInGameTextures.ndf", "UserInterface/Use/OutGame/UseOutGameTextures.ndf",
        "UserInterface/Use/ShowRoom/UseShowRoomTextures.ndf", "UserInterface/Use/Strategic/UIStrategicLDHint_ressources.ndf", "UserInterface/Use/Strategic/UseStrategicTextures.ndf",
    ];

    private readonly List<(string Name, string File)> all = [];
    private bool isWhole;

    public static PictureChecks From(Func<string, string?> textOf)
    {
        List<(string File, string? Text)> texts = [.. Files.Select(file => (file, textOf(file)))];
        var pictures = new PictureChecks { isWhole = texts.All(each => each.Text is not null) };
        foreach ((string file, string? text) in texts)
            if (text is not null) pictures.all.AddRange(Reading.Of(text, declaration => NamesIn(declaration.Value).ToList()).SelectMany(names => names).Select(name => (name, Path.GetFileName(file))));
        return pictures;
    }

    private static IEnumerable<string> NamesIn(NdfValue value) => value is ObjectValue { TypeName: "TBUCKToolAdditionalTextureBank" } bank
        ? bank.Of("Textures").Items().OfType<PairValue>().Select(pair => pair.First.Text()).OfType<string>() : [];

    /// <summary>The names two banks give (one bank giving a name twice is the value check's to find), and the pictures shown that no bank gives.</summary>
    /// <param name="shown">Each picture shown: the file, what shows it there, and its name.</param>
    public IEnumerable<LoadProblem> Find(IEnumerable<(string File, string In, string Name)> shown)
    {
        foreach (var same in all.GroupBy(each => each.Name).Where(same => same.Select(each => each.File).Distinct().Count() > 1))
            yield return new LoadProblem(LoadFault.PictureTwice, same.Last().File, same.Key, same.First().File);
        if (!isWhole) yield break;
        HashSet<string> given = [.. all.Select(each => each.Name)];
        foreach ((string file, string where, string name) in shown)
            if (!given.Contains(name)) yield return new LoadProblem(LoadFault.NoPicture, file, where, name);
    }
}
