using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Checks;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Files;

/// <summary>
/// What is said of a problem between WARNO's files (<see cref="LoadProblem"/>): a few words that follow the name of what
/// it is about, "Order Sell needs TSellModuleDescriptor".
/// </summary>
public static class LoadProblemTexts
{
    /// <summary>What is wrong, without a full stop.</summary>
    /// <param name="count">How many things it is said of at once: "Need …" of several.</param>
    public static string Of(LoadProblem problem, int count = 1)
    {
        string about = problem.About, other = problem.Other;
        return problem.Fault switch
        {
            LoadFault.SquadWeapons => Texts.Count("Files.Run.Stop.SquadWeapons", count),
            LoadFault.PlaneWeapons => Texts.Count("Files.Run.Stop.PlaneWeapons", count),
            LoadFault.NeedsModule => Texts.Count("Files.Run.Stop.NeedsModule", count, ("module", about)),
            LoadFault.OrderNeedsModule => Texts.Get("Files.Run.Stop.OrderNeedsModule", ("order", about), ("module", other)),
            LoadFault.AbilityNeedsModule => Texts.Get("Files.Run.Stop.AbilityNeedsModule", ("ability", StopNames.Ability(about)), ("module", other)),
            LoadFault.MainSalvos => Texts.Get("Files.Run.Stop.MainSalvos", ("boxes", problem.Number), ("salvos", problem.Limit)),
            LoadFault.PlaneDeploys => Texts.Get("Files.Run.Stop.PlaneDeploys"),
            LoadFault.DeploysNothing => Texts.Count("Files.Run.Stop.DeploysNothing", count),
            LoadFault.CirclesAndDives => Texts.Get("Files.Run.Stop.CirclesAndDives"),
            LoadFault.UpgradesItself => Texts.Count("Files.Run.Stop.UpgradesItself", count),
            LoadFault.UpgradesInCircle => Texts.Get("Files.Run.Stop.UpgradesInCircle", ("units", string.Join(", ", about.Split(' ').Select(StopNames.Of)))),
            LoadFault.NoLook => Texts.Get("Files.Run.Stop.NoLook", ("name", about)),
            LoadFault.TooManyWeaponsShown => Texts.Get("Files.Run.Stop.TooManyWeaponsShown", ("weapons", problem.Number), ("most", problem.Limit)),
            LoadFault.TooManyParts => Texts.Get("Files.Run.Stop.TooManyParts", ("parts", problem.Number), ("most", problem.Limit)),
            LoadFault.UnknownSpecialty => Texts.Get("Files.Run.Stop.UnknownSpecialty", ("name", about)),
            LoadFault.UnknownTrait => Texts.Get("Files.Run.Stop.UnknownTrait", ("name", about)),
            LoadFault.LevelOutOfRange => IsArmor(about)
                ? Texts.Get("Files.Run.Stop.ArmorLevel", ("family", UnitNames.ArmorFamily(about)), ("level", problem.Number), ("most", problem.Limit))
                : Texts.Get("Files.Run.Stop.DamageLevel", ("family", WeaponChoice.FamilyName(about).Replace('_', ' ').ToUpperInvariant()), ("level", problem.Number), ("most", problem.Limit)),
            LoadFault.UnknownFamily => Texts.Get(IsArmor(about) ? "Files.Run.Stop.UnknownArmor" : "Files.Run.Stop.UnknownDamage", ("name", about)),
            LoadFault.TransportCannotCarry => Texts.Get("Files.Run.Stop.TransportCannotCarry", ("transport", StopNames.Of(other)), ("unit", StopNames.Of(about))),
            LoadFault.LostSignatureUnit => Texts.Get("Files.Run.Stop.LostSignatureUnit", ("unit", StopNames.Of(about))),
            LoadFault.UnknownDivisionType => about == "" ? Texts.Count("Files.Run.Stop.NoDivisionType", count) : Texts.Get("Files.Run.Stop.UnknownDivisionType", ("name", about)),
            LoadFault.NoDeckNumber => about == "" ? Texts.Count("Files.Run.Stop.NoDeckNumber", count) : Texts.Get("Files.Run.Stop.UnitNoDeckNumber", ("unit", StopNames.Of(about))),
            LoadFault.CardNotInDivision => Texts.Get("Files.Run.Stop.CardNotInDivision", ("unit", StopNames.Of(about))),
            LoadFault.CardTransport => other == "" ? Texts.Get("Files.Run.Stop.CardNeedsTransport", ("unit", StopNames.Of(about)))
                : Texts.Get("Files.Run.Stop.CardTransport", ("unit", StopNames.Of(about)), ("transport", StopNames.Of(other))),
            LoadFault.CardVeterancy => Texts.Get("Files.Run.Stop.CardVeterancy", ("unit", StopNames.Of(about)), ("level", problem.Number)),
            LoadFault.CardUnits => Texts.Get("Files.Run.Stop.CardUnits", ("unit", StopNames.Of(about)), ("units", problem.Number), ("right", problem.Limit)),
            LoadFault.TooManyCards => Texts.Get("Files.Run.Stop.TooManyCards", ("cards", problem.Number), ("unit", StopNames.Of(about)), ("most", problem.Limit)),
            LoadFault.TooManyPoints => Texts.Get("Files.Run.Stop.TooManyPoints", ("points", problem.Number), ("most", problem.Limit)),
            LoadFault.SameId => Texts.Get("Files.Run.Stop.SameId", ("other", StopNames.Of(about))),
            LoadFault.MadeTwice => about == "" ? Texts.Get("Files.Run.Stop.MadeTwice", ("file", problem.File)) : Texts.Get("Files.Run.Stop.AlsoMadeIn", ("file", about)),
            LoadFault.LookTwice => Texts.Get("Files.Run.Stop.LookTwice", ("name", problem.In)),
            LoadFault.PictureTwice => Texts.Get("Files.Run.Stop.PictureTwice", ("name", problem.In)),
            _ => Texts.Get("Files.Run.Stop.NoPicture", ("name", about)),
        };
    }

    /// <summary>What it is about: a unit, weapon, loadout or division, by its descriptor; its file for a name that is no descriptor's.</summary>
    public static string About(LoadProblem problem) => problem.Fault switch
    {
        LoadFault.LookTwice or LoadFault.PictureTwice => problem.File,
        LoadFault.TooManyParts when problem.About != "" => problem.About,
        _ => problem.In,
    };

    /// <summary>For a unit's look: the name it goes by in its file, and its class; null for anything else.</summary>
    public static (string Name, string Class)? LookOf(LoadProblem problem) => problem.Fault == LoadFault.TooManyParts ? (problem.In, problem.Other) : null;

    /// <summary>The name a rule that caused it wrote: a trait, specialty, picture… that isn't there; "" for a problem with none.</summary>
    public static string WrongName(LoadProblem problem) => problem.Fault is LoadFault.NoLook or LoadFault.UnknownSpecialty or LoadFault.UnknownTrait or LoadFault.UnknownFamily
        or LoadFault.UnknownDivisionType or LoadFault.NoPicture ? problem.About : "";

    /// <summary>What it does, for one the game makes the mod with and closes on later; null when it makes no mod.</summary>
    public static string? EffectOf(LoadProblem problem) => problem.Fault switch
    {
        LoadFault.TooManyWeaponsShown => Texts.Get("Files.Run.Stop.Closes.Selected"),
        LoadFault.UnknownSpecialty or LoadFault.UnknownTrait => Texts.Get("Files.Run.Stop.Closes.Armory"),
        LoadFault.UnknownDivisionType => Texts.Get("Files.Run.Stop.Closes.Divisions"),
        LoadFault.NoPicture => Texts.Get("Files.Run.Stop.Closes.Picture"),
        _ => null,
    };

    private static bool IsArmor(string family) => family.StartsWith("ResistanceFamily_", StringComparison.Ordinal);
}
