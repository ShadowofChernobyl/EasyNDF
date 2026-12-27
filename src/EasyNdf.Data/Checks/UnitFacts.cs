using EasyNdf.Engine.Ndf;

namespace EasyNdf.Data.Checks;

/// <summary>What the checks between files need to know of a unit (TEntityDescriptor).</summary>
internal sealed class UnitFacts
{
    public required string Name { get; init; }

    /// <summary>Its DescriptorId.</summary>
    public string Id { get; private set; } = "";

    /// <summary>The classes of its modules, those of shared modules (~/SellModuleDescriptor) and templates (AirplaneMovementDescriptor) included.</summary>
    public HashSet<string> Modules { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether one of its modules is made in a file these checks do not read, so a module it seems to lack may be that one.</summary>
    public bool HasUnknownModule { get; private set; }

    public string? WeaponSet { get; private set; }

    /// <summary>Its abilities, by descriptor.</summary>
    public IReadOnlyList<string> Abilities { get; private set; } = [];

    /// <summary>The list of orders it takes, by name; null when it has none or writes its own.</summary>
    public string? OrderList { get; private set; }

    /// <summary>The orders it takes, where it writes them itself.</summary>
    public IReadOnlyList<string> Orders { get; private set; } = [];

    /// <summary>The name its 3D model is registered under.</summary>
    public string? Look { get; private set; }

    public IReadOnlyList<string> Tags { get; private set; } = [];

    /// <summary>The tags of the units it carries; null when it is no transport.</summary>
    public IReadOnlyList<string>? Carries { get; private set; }

    public string? UpgradeFrom { get; private set; }

    /// <summary>The Armory tab it is in: "Tanks".</summary>
    public string? Factory { get; private set; }

    /// <summary>A plane's ways to attack.</summary>
    public IReadOnlyList<string> Ways { get; private set; } = [];

    public IReadOnlyList<string> Specialties { get; private set; } = [];

    /// <summary>The picture on its card (ButtonTexture), by name; null for none. The game closes on one that isn't there, though not on its MenuIconTexture.</summary>
    public string? Picture { get; private set; }

    /// <summary>Its armor levels: each family with its level.</summary>
    public IReadOnlyList<(string Family, int Level)> Armor { get; private set; } = [];

    /// <summary>Reads a unit; null for a declaration that is none.</summary>
    /// <param name="shared">The class of each shared module and template, by name (<see cref="SharedModules"/>).</param>
    public static UnitFacts? From(Declaration declaration, IReadOnlyDictionary<string, string> shared)
    {
        if (declaration.Value is not ObjectValue { TypeName: "TEntityDescriptor" } entity || declaration.IsUnnamed || declaration.TemplateParameters != "") return null;
        var unit = new UnitFacts { Name = declaration.Name, Id = entity.Of("DescriptorId") is ScalarValue { Kind: ScalarKind.Guid } id ? id.Text.ToLowerInvariant() : "" };
        foreach (NdfValue item in entity.Of("ModulesDescriptors").Items())
        {
            // a module with a name of its own ("Weapons is TX(…)", or a pair) stands for what it names
            NdfValue module = item switch { AssignValue named => named.Value, PairValue pair => pair.Second, _ => item };
            if (module is not ObjectValue made)
            {
                if (module.Name() is not string name) { unit.HasUnknownModule |= module is not ScalarValue { Kind: ScalarKind.Nil }; continue; }
                if (name.StartsWith("WeaponDescriptor_", StringComparison.Ordinal)) { unit.WeaponSet = name; unit.Modules.Add(WeaponSetClass); }
                else if (shared.TryGetValue(name, out string? known)) unit.Modules.Add(known);
                else unit.HasUnknownModule = true;
                continue;
            }
            string type = shared.GetValueOrDefault(made.TypeName, made.TypeName);
            unit.Modules.Add(type);
            // a template no file these checks read makes: its class is not known
            if (!IsClass(type)) unit.HasUnknownModule = true;
            unit.Read(type, made);
        }
        return unit;
    }

    /// <summary>Whether a name is a class's (TSellModuleDescriptor) rather than a template's (VehicleApparenceModuleDescriptor).</summary>
    private static bool IsClass(string type) => type.Length > 1 && type[0] == 'T' && char.IsAsciiLetterUpper(type[1]);

    /// <summary>The class of a weapon set, the module a unit's $/GFX/Weapon/WeaponDescriptor_… stands for.</summary>
    public const string WeaponSetClass = "TWeaponManagerModuleDescriptor";

    private void Read(string type, ObjectValue module)
    {
        switch (type)
        {
            case "TCapaciteModuleDescriptor":
                Abilities = [.. module.Of("DefaultSkillList").Items().Select(Reading.Name).OfType<string>()];
                break;
            case "TOrderableModuleDescriptor":
                OrderList = module.Of("UnlockableOrders").Name();
                Orders = [.. module.Of("UnlockableOrders").Items().Select(Reading.Name).OfType<string>()];
                break;
            case "TTagsModuleDescriptor":
                Tags = [.. module.Of("TagSet").Items().Select(Reading.Text).OfType<string>()];
                break;
            case "TTransporterModuleDescriptor":
                Carries = [.. module.Of("TransportableTagSet").Items().Select(Reading.Text).OfType<string>()];
                break;
            case "TUnitUIModuleDescriptor":
                UpgradeFrom = module.Of("UpgradeFromUnit").Name();
                Specialties = [.. module.Of("SpecialtiesList").Items().Select(Reading.Text).OfType<string>()];
                Picture = module.Of("ButtonTexture").Text() is { Length: > 0 } picture ? picture : null;
                break;
            case "TProductionModuleDescriptor":
                Factory = module.Of("FactoryType").Name();
                break;
            case "TAirplaneMovementModuleDescriptor":
                Ways = [.. module.Of("AttackStrategiesDescriptorsSortedByPriority").Items().Select(way => way is ObjectValue own ? own.TypeName : way.Name()).OfType<string>()];
                break;
            case "TDamageModuleDescriptor":
                Armor = [.. LevelsIn(module, "TResistanceTypeRTTI")];
                break;
        }
        if (module.Of("MimeticName").Text() is { Length: > 0 } look) Look = look;
    }

    /// <summary>The family and level of each TResistanceTypeRTTI or TDamageTypeRTTI in an object.</summary>
    public static IEnumerable<(string Family, int Level)> LevelsIn(NdfValue value, string type) => value switch
    {
        ObjectValue item when item.TypeName == type => item.Of("Family").Name() is string family && item.Of("Index").Whole() is int level ? [(family, level)] : [],
        ObjectValue item => item.Properties.SelectMany(property => LevelsIn(property.Value, type)),
        ListValue list => list.Items.SelectMany(each => LevelsIn(each, type)),
        _ => [],
    };
}

/// <summary>
/// The class behind each module units share and each template they are made with, by name: SellModuleDescriptor is a
/// TSellModuleDescriptor, AirplaneMovementDescriptor makes a TAirplaneMovementModuleDescriptor.
/// </summary>
internal static class SharedModules
{
    /// <summary>The files that make them, under GameData.</summary>
    public static IReadOnlyList<string> Files { get; } =
        ["Gameplay/Unit/ModulesStandard.ndf", "Gameplay/Unit/Tactic/ModulesStandard.ndf", "Gameplay/Unit/CriticalEffects.ndf"];

    /// <summary>The classes the texts of these files give their names, a later text's over an earlier one's.</summary>
    public static Dictionary<string, string> From(IEnumerable<string> texts)
    {
        var made = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string text in texts)
            foreach ((string Name, string Type) each in Reading.Of(text, declaration => declaration is { IsUnnamed: false, TypeName: not "" } ? new Tuple<string, string>(declaration.Name, declaration.TypeName) : null)
                .Select(found => (found.Item1, found.Item2)))
                made[each.Name] = each.Type;
        foreach (string name in made.Keys.ToList())
        {
            string type = made[name];
            for (int step = 0; step < 10 && made.TryGetValue(type, out string? next) && next != type; step++) type = next;
            made[name] = type;
        }
        return made;
    }
}
