using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>What the checks between files need to know of a weapon set (TWeaponManagerModuleDescriptor).</summary>
internal sealed record WeaponSetFacts(string Name, int Boxes, int? MainSalvos, IReadOnlyList<string> Turrets, int BoxesShown, IReadOnlyList<string> Traits, IReadOnlyList<string> Pictures)
{
    /// <summary>Reads a weapon set; null for a declaration that is none.</summary>
    public static WeaponSetFacts? From(Declaration declaration)
    {
        if (declaration.Value is not ObjectValue { TypeName: UnitFacts.WeaponSetClass } set || declaration.IsUnnamed || declaration.TemplateParameters != "") return null;
        List<ObjectValue> turrets = [.. set.Of("TurretDescriptorList").Items().OfType<ObjectValue>()];
        List<ObjectValue> weapons = [.. turrets.SelectMany(turret => turret.Of("MountedWeaponDescriptorList").Items().OfType<ObjectValue>())];
        return new WeaponSetFacts(declaration.Name, set.Of("Salves").Items().Count, set.Of("SalvoIsMainSalvo") is ListValue main ? main.Items.Count : null,
            [.. turrets.Select(turret => turret.TypeName).Distinct()],
            weapons.Where(weapon => !weapon.Of("HideInInterface").IsTrue()).Select(weapon => weapon.Of("AmmoBoxIndex").Whole() ?? 0).Distinct().Count(),
            [.. weapons.SelectMany(weapon => weapon.Of("TraitsToken").Items()).Select(Reading.Text).OfType<string>().Distinct()],
            [.. weapons.Select(weapon => weapon.Of("InterfaceWeaponTexture").Text()).OfType<string>().Where(picture => picture != "").Distinct()]);
    }
}

/// <summary>
/// A unit against the modules it is made of, its orders, abilities and weapons, and the units it is an upgrade of: what
/// WARNO asks of each unit when it makes a mod. Every unit of the game keeps to these.
/// </summary>
internal static class UnitChecks
{
    private const string Generic = "TGenericMovementModuleDescriptor", Land = "TLandMovementModuleDescriptor", Helicopter = "THelicopterMovementModuleDescriptor",
        Airplane = "TAirplaneMovementModuleDescriptor", Deploys = "TWeaponDeploymentModuleDescriptor", TakesEffects = "TEffectApplierModuleDescriptor";

    /// <summary>The modules that work only with another: any one of the second's.</summary>
    private static readonly (string Module, string[] Needs)[] Pairs =
    [
        (Airplane, [Generic]), (Helicopter, [Generic]), (Land, [Generic]), (Deploys, [Generic]),
        ("TTransporterModuleDescriptor", [Land, Helicopter]), ("TSellModuleDescriptor", [Land, Helicopter]), ("TAutoCoverModuleDescriptor", [Land]),
        ("TScannerConfigurationDescriptor", ["TReverseScannerWithIdentificationDescriptor"]), ("TReverseScannerWithIdentificationDescriptor", ["TVisibilityModuleDescriptor"]),
        ("TGroupableUnitModuleDescriptor", ["TStateEngineUnitModuleDescriptor"]), ("TGroupableUnitModuleDescriptor", ["TStateEngineSubUnitModuleDescriptor"]),
    ];

    /// <summary>The module each order needs; the artillery orders need an artillery weapon, which the weapon checks look for.</summary>
    private static readonly Dictionary<string, string> OrderModules = new(StringComparer.Ordinal)
    {
        ["AirplaneAttack"] = "TAirplaneModuleDescriptor", ["AirplaneEvacuate"] = "TAirplaneModuleDescriptor", ["AirplaneMoveAndEngage"] = "TAirplaneModuleDescriptor",
        ["AirplanePatrol"] = "TAirplaneModuleDescriptor", ["AirplaneShoot"] = "TAirplaneModuleDescriptor", ["AIAirplaneAutoManage"] = "TAirplaneModuleDescriptor",
        ["AssaultDistrict"] = "TLinkToDistrictModuleDescriptor", ["EnterDistrict"] = "TLinkToDistrictModuleDescriptor",
        ["ChangeAltitude"] = Helicopter, ["GoDown"] = Helicopter, ["GoUp"] = Helicopter, ["Land"] = Helicopter,
        ["FollowFormation"] = Generic, ["FollowUnit"] = Generic, ["QuickMove"] = Generic, ["Reverse"] = Generic, ["SmartMove"] = Generic,
        ["Sell"] = "TSellModuleDescriptor", ["SupplyUnit"] = "TSupplyModuleDescriptor", ["AISupply"] = "TSupplyModuleDescriptor", ["UseCapacite"] = "TCapaciteModuleDescriptor",
    };

    /// <summary>What is wrong with the units.</summary>
    /// <param name="file">The units' file, by name.</param>
    /// <param name="units">The units.</param>
    /// <param name="sets">The weapon sets, by name; null when they are not known.</param>
    /// <param name="orders">Each list of orders, by name; null when they are not known.</param>
    /// <param name="onItself">The abilities that act on their own unit; null when they are not known.</param>
    public static IEnumerable<LoadProblem> Find(string file, IReadOnlyList<UnitFacts> units, IReadOnlyDictionary<string, WeaponSetFacts>? sets,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? orders, IReadOnlySet<string>? onItself)
    {
        foreach (UnitFacts unit in units)
        {
            LoadProblem Problem(LoadFault fault, string about = "", string other = "", int number = 0, int limit = 0) => new(fault, file, unit.Name, about, other, number, limit);
            bool Has(string module) => unit.Modules.Contains(module);
            // a unit with a module whose class is not known may have the one it seems to lack
            if (!unit.HasUnknownModule)
            {
                var lacks = new HashSet<string>(StringComparer.Ordinal);
                foreach ((string module, string[] needs) in Pairs)
                    if (Has(module) && !needs.Any(Has) && lacks.Add(needs[0])) yield return Problem(LoadFault.NeedsModule, needs[0], module);
                IReadOnlyList<string> taken = unit.OrderList is string list && orders?.TryGetValue(list, out IReadOnlyList<string>? listed) == true ? listed : unit.Orders;
                foreach (IGrouping<string, string> order in taken.Where(OrderModules.ContainsKey).Distinct().GroupBy(order => OrderModules[order]))
                    if (!Has(order.Key) && lacks.Add(order.Key)) yield return Problem(LoadFault.OrderNeedsModule, order.First(), order.Key);
                if (!Has(TakesEffects) && unit.Abilities.FirstOrDefault(ability => onItself?.Contains(ability) == true) is string acting)
                    yield return Problem(LoadFault.AbilityNeedsModule, acting, TakesEffects);
                if (Has(Deploys) && unit.WeaponSet is null) yield return Problem(LoadFault.DeploysNothing);
            }
            if (Has(Deploys) && Has(Airplane)) yield return Problem(LoadFault.PlaneDeploys);
            if (unit.Ways.Contains("TRotateAroundAttackStrategyDescriptor") && unit.Ways.Any(way => way is "DiveAttackStrategyDescriptor" or "TDiveAttackStrategyDescriptor"))
                yield return Problem(LoadFault.CirclesAndDives);
            if (unit.WeaponSet is null || sets?.TryGetValue(unit.WeaponSet, out WeaponSetFacts? set) != true) continue;
            if (!unit.HasUnknownModule && set!.Turrets.Contains("TTurretInfanterieDescriptor") && !Has("TInfantrySquadModuleDescriptor")) yield return Problem(LoadFault.SquadWeapons, unit.WeaponSet);
            if (!unit.HasUnknownModule && set!.Turrets.Contains("TTurretBombardierDescriptor") && !Has(Airplane)) yield return Problem(LoadFault.PlaneWeapons, unit.WeaponSet);
            if (Has("TAirplaneModuleDescriptor") && set!.Boxes != (set.MainSalvos ?? 0)) yield return Problem(LoadFault.MainSalvos, unit.WeaponSet, number: set.Boxes, limit: set.MainSalvos ?? 0);
            if (set!.BoxesShown > LoadChecks.MostWeaponsShown) yield return Problem(LoadFault.TooManyWeaponsShown, unit.WeaponSet, number: set.BoxesShown, limit: LoadChecks.MostWeaponsShown);
        }
        foreach (LoadProblem circle in Circles(file, units)) yield return circle;
    }

    /// <summary>The units that are, step by step, an upgrade of themselves: each circle once.</summary>
    private static IEnumerable<LoadProblem> Circles(string file, IReadOnlyList<UnitFacts> units)
    {
        var from = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (UnitFacts unit in units) if (unit.UpgradeFrom is string upgrade) from.TryAdd(unit.Name, upgrade);
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (string start in from.Keys)
        {
            var path = new List<string>();
            string? at = start;
            while (at is not null && done.Add(at))
            {
                path.Add(at);
                at = from.GetValueOrDefault(at);
            }
            int back = at is null ? -1 : path.IndexOf(at);
            if (back < 0) continue;
            List<string> circle = path[back..];
            yield return circle.Count == 1 ? new LoadProblem(LoadFault.UpgradesItself, file, circle[0])
                : new LoadProblem(LoadFault.UpgradesInCircle, file, circle[0], string.Join(" ", circle.Skip(1)));
        }
    }
}
