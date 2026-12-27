using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>
/// The names the units' 3D models are registered under (a unit's MimeticName), and the seen-from-afar "ghosts" of them:
/// each registered once, or mod generation stops.
/// </summary>
internal sealed class LookChecks
{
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

    /// <summary>Whether every one of the files was at hand, so a name not found is registered nowhere.</summary>
    public bool IsWhole { get; private init; }

    public static LookChecks From(Func<string, string?> textOf)
    {
        List<(string File, string? Text)> texts = [.. Files.Select(file => (file, textOf(file)))];
        var looks = new LookChecks { IsWhole = texts.All(each => each.Text is not null) };
        foreach ((string file, string? text) in texts)
            if (text is not null) looks.all.AddRange(Reading.Of(text, declaration => KeysOf(declaration.Value).ToList()).SelectMany(keys => keys).Select(key => new Registered(key.Key, Path.GetFileName(file), key.IsGhost)));
        return looks;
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

    /// <summary>The names registered twice, and the units whose name is registered nowhere.</summary>
    public IEnumerable<LoadProblem> Find(string unitsFile, IReadOnlyList<UnitFacts>? units)
    {
        foreach (var twice in all.GroupBy(each => (each.Key, each.IsGhost)).Where(same => same.Count() > 1))
            yield return new LoadProblem(LoadFault.LookTwice, twice.Last().File, twice.Key.Key);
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
