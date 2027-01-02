namespace EasyNdf.Data.Checks;

/// <summary>What is wrong between WARNO's files as the mods leave them (<see cref="LoadChecks"/>).</summary>
public enum LoadFault
{
    // ---- a unit against what it is made of ----

    /// <summary>A squad's turret (TTurretInfanterieDescriptor) on a unit that is no squad.</summary>
    SquadWeapons,

    /// <summary>A bomb turret on a unit that is no plane.</summary>
    PlaneWeapons,

    /// <summary>A module that works only with another one the unit lacks (About: the module it needs, Other: the one that needs it).</summary>
    NeedsModule,

    /// <summary>An order that needs a module the unit lacks (About: the order, Other: the module).</summary>
    OrderNeedsModule,

    /// <summary>An ability that acts on its own unit, which has no module to take effects (About: the ability, Other: the module).</summary>
    AbilityNeedsModule,

    /// <summary>A plane whose weapon set has a different number of ammo boxes (Number, Salves) and marks of its main salvos (Limit, SalvoIsMainSalvo).</summary>
    MainSalvos,

    /// <summary>A plane set to deploy its weapons.</summary>
    PlaneDeploys,

    /// <summary>A unit that deploys and has no weapon set.</summary>
    DeploysNothing,

    /// <summary>A plane that both circles its target and dives at it.</summary>
    CirclesAndDives,

    /// <summary>A unit set as an upgrade of itself.</summary>
    UpgradesItself,

    /// <summary>Units each set as an upgrade of the next, back to the first (About: the units, in turn).</summary>
    UpgradesInCircle,

    /// <summary>A unit whose 3D model's name (MimeticName) no file registers (About: the name).</summary>
    NoLook,

    /// <summary>More weapons with an ammo box of their own than the game shows (Number, Limit). It closes when the unit is selected.</summary>
    TooManyWeaponsShown,

    /// <summary>A specialty UnitSpecialties.ndf does not have (About). The game closes in its Armory.</summary>
    UnknownSpecialty,

    // ---- a weapon ----

    /// <summary>A trait WeaponTraits.ndf does not have (About). The game closes in its Armory.</summary>
    UnknownTrait,

    /// <summary>A damage or armor level (Number) its family (About) does not have: they go from 1 to Limit.</summary>
    LevelOutOfRange,

    /// <summary>A damage or armor family DamageResistance.ndf does not have (About).</summary>
    UnknownFamily,

    // ---- a division and its battlegroups ----

    /// <summary>A transport (Other) of a unit (About) of the division that carries no units, or not that one.</summary>
    TransportCannotCarry,

    /// <summary>A signature unit (About) the division does not have.</summary>
    LostSignatureUnit,

    /// <summary>A division type DivisionTypes.ndf does not have (About; empty for none given). The game closes on the division screen.</summary>
    UnknownDivisionType,

    /// <summary>A unit of a battlegroup (About; empty for the division itself) with no number in DeckSerializer.ndf.</summary>
    NoDeckNumber,

    /// <summary>A battlegroup's card of a unit (About) the division does not have.</summary>
    CardNotInDivision,

    /// <summary>A battlegroup's card whose unit (About) can't ride in its transport (Other), or needs one (Other empty).</summary>
    CardTransport,

    /// <summary>A battlegroup's card of a unit (About) at a veterancy the division does not offer it at (Number, from 1).</summary>
    CardVeterancy,

    /// <summary>A battlegroup's card with a number of units (Number) that is neither 1 nor the division's (Limit).</summary>
    CardUnits,

    /// <summary>More cards of a unit (About, Number) in a battlegroup than the division allows (Limit).</summary>
    TooManyCards,

    /// <summary>A battlegroup whose cards cost more than the division's activation points (Limit).</summary>
    TooManyPoints,

    // ---- any file ----

    /// <summary>A DescriptorId another descriptor has too (About).</summary>
    SameId,

    /// <summary>A name made twice (About: the other file; empty for the same one).</summary>
    MadeTwice,

    /// <summary>A 3D model's name registered twice.</summary>
    LookTwice,

    /// <summary>
    /// A look with more operators ("moving parts") than the game has room for (Number, Limit). In is the look's name, About the
    /// unit that has it (empty for none), Other its class or template, which is what the run's log calls it.
    /// </summary>
    TooManyParts,

    /// <summary>A picture's name given twice.</summary>
    PictureTwice,

    /// <summary>A picture no file gives (About). The game closes when it is to be shown.</summary>
    NoPicture,
}

/// <summary>Something wrong between WARNO's files that stops mod generation, or closes the game later on.</summary>
/// <param name="Fault">What is wrong.</param>
/// <param name="File">The file to change, by name.</param>
/// <param name="In">What it is about there, by descriptor or key.</param>
/// <param name="About">The unit, module, ability… the fault names; see <see cref="LoadFault"/>.</param>
/// <param name="Other">The second one it names.</param>
/// <param name="Number">The number it is about.</param>
/// <param name="Limit">The number it should be, or go up to.</param>
public sealed record LoadProblem(LoadFault Fault, string File, string In, string About = "", string Other = "", int Number = 0, int Limit = 0)
{
    /// <summary>Whether WARNO makes the mod all the same, and closes later: in its Armory, on the division screen or in battle.</summary>
    public bool ClosesLater => Fault is LoadFault.TooManyWeaponsShown or LoadFault.UnknownSpecialty or LoadFault.UnknownTrait or LoadFault.UnknownDivisionType or LoadFault.NoPicture;
}
