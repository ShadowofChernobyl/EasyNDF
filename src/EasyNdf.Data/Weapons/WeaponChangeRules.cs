using System.Text.Json.Nodes;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Languages;
using EasyNdf.Engine.Rules;
using static EasyNdf.Data.Divisions.DivisionChangeRules;

namespace EasyNdf.Data.Weapons;

/// <summary>
/// The mod's weapons as ordinary rules, for its "Weapons" Armory preset, under a group for each weapon. First its
/// changes to the game's own weapons: an Edit rule giving the weapon's ammunition the values the user changed. Then the
/// weapons it adds: a Clone rule that copies the original ammunition in its file and gives the copy its own values, and
/// for each loadout given the copy, a Replace rule pointing that loadout (WeaponDescriptor.ndf) at the copy in place of
/// the original. Like the units' rules (<see cref="Units.UnitChangeRules"/>), they are made again whenever the mod's
/// weapons change, are locked, and are run by the export like any rule. Each game's rules use its own properties and
/// forms: Steel Division 2's (<see cref="SteelDivisionAmmunition"/>) are written for its mods only, and what it lacks
/// is left out, never written WARNO's way.
/// </summary>
public sealed class WeaponChangeRules
{
    /// <summary>The key, under <see cref="DivisionChangeRules.ArmoryKey"/>, of the weapon a rule is for, by its ammunition's descriptor.</summary>
    public const string WeaponKey = "Weapon";

    /// <summary>The file the units' loadouts are in, which a copy's Replace rules change.</summary>
    public const string LoadoutsFile = "WeaponDescriptor.ndf";

    /// <summary>Where the game keeps its ammunition, as the loadouts name it: "$/GFX/Weapon/Ammo_X".</summary>
    public const string ReferencePrefix = "$/GFX/Weapon/";

    /// <summary>
    /// What the Armory keeps of a rule (its <see cref="DivisionChangeRules.ChangeKey"/>): "New" for the rules of a
    /// weapon the mod adds, "Edit" for those of its changes to one of the game's weapons.
    /// </summary>
    public const string NewChange = "New", EditChange = "Edit";

    /// <summary>The operator that sets a single value, such as a number.</summary>
    private const string SetValue = "Set To [int, float, string, boolean]";

    /// <summary>The operator that sets a whole list, such as the traits.</summary>
    private const string SetList = "Set To [list, object]";

    /// <summary>
    /// The games whose every Armory change to weapons is written as rules: changes to the game's weapons, and new
    /// weapons (copies) given to units' loadouts. The other games get only the changes to their own weapons' values
    /// that <see cref="Writes(GameTitle, string)"/> allows: Steel Division 2's loadouts are laid out otherwise
    /// (SalvoStockIndex, Salves padded with -1, "~/" references; see the notes, section 3.1), and a copy is of no use
    /// to a unit that cannot be given it.
    /// </summary>
    private static readonly IReadOnlyList<GameTitle> GamesWrittenInFull = [GameTitle.Warno];

    /// <summary>
    /// Whether the Armory can write a change to one of a weapon's values (<see cref="WeaponField"/>, or a property kept
    /// as written) for a game: any for WARNO; for Steel Division 2, those its ammunition has a property for.
    /// </summary>
    public static bool Writes(GameTitle game, string field) =>
        GamesWrittenInFull.Contains(game) || (game == GameTitle.SteelDivision2 && SteelDivisionAmmunition.Of(field) is not null);

    /// <summary>
    /// Whether the Armory can write a change to one of this weapon's values for a game: as <see cref="Writes(GameTitle, string)"/>,
    /// and for Steel Division 2's level of damage, only a weapon whose kind of damage has one (AP).
    /// </summary>
    public static bool Writes(GameTitle game, string field, Weapon weapon)
    {
        if (!Writes(game, field)) return false;
        if (GamesWrittenInFull.Contains(game) || SteelDivisionAmmunition.Of(field)?.Form != SteelDivisionAmmunition.Form.DamageLevel) return true;
        return SteelDivisionAmmunition.HasLevel(weapon);
    }

    /// <summary>Whether the Armory can add weapons (copies of the game's) to a mod of a game, and give them to units.</summary>
    public static bool AddsWeapons(GameTitle game) => GamesWrittenInFull.Contains(game) || game == GameTitle.SteelDivision2;

    /// <summary>
    /// Whether a game keeps a weapon's level of damage inside its kind of damage, as Steel Division 2's
    /// "EArmeType/AP_26" does; WARNO keeps them apart (Family and Index).
    /// </summary>
    public static bool KeepsLevelInDamageType(GameTitle game) => game == GameTitle.SteelDivision2;

    /// <summary>
    /// For a game that keeps a weapon's level of damage inside its kind of damage (<see cref="KeepsLevelInDamageType"/>),
    /// the kind of damage a weapon is given with a new level, as the file writes it, which the Armory then keeps as the
    /// choice of the kind of damage, so the two are never written apart; null for a game that keeps them apart, or a
    /// weapon whose damage has no level.
    /// </summary>
    public static string? LevelAsDamageType(GameTitle game, Weapon weapon, int level) =>
        KeepsLevelInDamageType(game) ? SteelDivisionAmmunition.DamageTypeWithLevel(weapon, level) : null;

    /// <summary>
    /// The property of a game's ammunition a value is in, as the Weapon pane names it: Steel Division 2's own
    /// ("PorteeMaximale" for the range), or null for a value it does not have; for WARNO, <paramref name="warnoProperty"/>.
    /// </summary>
    public static string? PropertyIn(GameTitle game, string field, string warnoProperty) =>
        game == GameTitle.SteelDivision2 ? SteelDivisionAmmunition.Of(field)?.Name : warnoProperty;

    private readonly TextCatalog texts;
    private readonly GameTitle game;
    private readonly JsonArray rules = [];

    /// <summary>The game's loadouts by descriptor, where a weapon shown on its mounts (<see cref="Weapon.ShownOnMount"/>) has its picture and traits changed.</summary>
    private IReadOnlyDictionary<string, Loadout> loadouts = new Dictionary<string, Loadout>();

    private WeaponChangeRules(TextCatalog texts, GameTitle game)
    {
        this.texts = texts;
        this.game = game;
    }

    /// <summary>
    /// The rules for the mod's changes to the game's weapons, then for the weapons it adds, in the order it keeps them.
    /// The changes come first, so a weapon copied from a changed one is copied with the changes, as the Armory shows it.
    /// A change to a weapon the game does not have, and a copy of one, get none; nor do the weapons added to a mod of a
    /// game the Armory does not add weapons to (<see cref="AddsWeapons"/>).
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's weapons, before the mod's changes.</param>
    /// <param name="texts">The language the rules are named in.</param>
    /// <param name="loadoutName">The names of the units with a loadout, by the loadout's descriptor, for the rules' names.</param>
    /// <param name="loadouts">
    /// The game's loadouts by descriptor: from WARNO v210942 on, a weapon's picture and traits are changed in the mounted
    /// weapons that fire it there (<see cref="Weapon.ShownOnMount"/>). Without them, those changes are not written.
    /// </param>
    public static JsonArray For(Mod mod, IReadOnlyList<Weapon> game, TextCatalog texts, Func<string, string> loadoutName,
        IReadOnlyDictionary<string, Loadout>? loadouts = null)
    {
        var byDescriptor = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in game) byDescriptor.TryAdd(weapon.Descriptor, weapon);
        var writer = new WeaponChangeRules(texts, mod.Game) { loadouts = loadouts ?? new Dictionary<string, Loadout>() };
        foreach (WeaponEdit edit in mod.WeaponEdits)
        {
            if (edit.ChangesNothing || !byDescriptor.TryGetValue(edit.Descriptor, out Weapon? gameWeapon)) continue;
            bool onMounts = gameWeapon.ShownOnMount && (edit.Picture is not null || edit.Traits is not null);
            // what the Armory cannot write for the mod's game is left out, never written WARNO's way
            bool onAmmunition = writer.ValueActions(edit, gameWeapon).Count > 0;
            bool onMissile = writer.MissileActions(edit, gameWeapon).Count > 0;
            if (!onAmmunition && !onMounts && !onMissile) continue;
            writer.Group(gameWeapon.Name);
            if (onAmmunition) writer.EditRule(edit, gameWeapon);
            if (onMounts) writer.MountRules(edit.Descriptor, edit.Descriptor, edit.Picture, edit.Traits, EditRuleName(gameWeapon, texts), EditChange);
            if (onMissile) writer.MissileRule(edit, gameWeapon);
        }
        if (!AddsWeapons(mod.Game)) return writer.rules;
        // a copy may be made from an earlier copy, which is made by then
        var made = new HashSet<string>(byDescriptor.Keys, StringComparer.Ordinal);
        foreach (ModWeapon weapon in mod.Weapons)
        {
            if (!made.Contains(weapon.MadeFrom)) continue;
            made.Add(weapon.Descriptor);
            string madeFromName = byDescriptor.TryGetValue(weapon.MadeFrom, out Weapon? original) ? original.Name
                : mod.Weapons.FirstOrDefault(each => each.Descriptor == weapon.MadeFrom)?.Name ?? weapon.MadeFrom;
            writer.Group(weapon.Name);
            Weapon? gameWeapon = GameWeaponOf(weapon, mod, byDescriptor);
            writer.CloneRule(weapon, madeFromName, gameWeapon, AsCopied(weapon, mod, byDescriptor));
            foreach (string loadout in weapon.Loadouts)
            {
                writer.LoadoutRule(weapon, loadout, loadoutName(loadout));
                // from WARNO v210942 on, the copy's own picture and traits are its mounted weapons'
                if (gameWeapon?.ShownOnMount == true && (weapon.Picture is not null || weapon.Traits is not null))
                    writer.MountRules(weapon.MadeFrom, weapon.Descriptor, weapon.Picture, weapon.Traits,
                        weapon.Name + ": " + texts.Get("Weapons.Rule.Loadout", ("units", loadoutName(loadout))), NewChange, loadout);
            }
        }
        return writer.rules;
    }

    /// <summary>The weapon a copy is made of as it is by then: the game's with the mod's change to it, or an earlier copy; null when it is not found.</summary>
    private static Weapon? AsCopied(ModWeapon copy, Mod mod, Dictionary<string, Weapon> game, int depth = 0)
    {
        if (game.TryGetValue(copy.MadeFrom, out Weapon? original)) return WeaponEdit.Of(mod, copy.MadeFrom)?.Apply(original) ?? original;
        return depth < mod.Weapons.Count && mod.Weapons.FirstOrDefault(each => each.Descriptor == copy.MadeFrom) is ModWeapon earlier
            && AsCopied(earlier, mod, game, depth + 1) is Weapon from ? earlier.Apply(from) : null;
    }

    /// <summary>
    /// Whether a weapon, by its descriptor, is a bomb: a game weapon's own, or the weapon a mod's copy is made from,
    /// down to the game's.
    /// </summary>
    public static Func<string, bool> BombsFor(Mod mod, IReadOnlyList<Weapon> game)
    {
        Func<string, Weapon?> gameWeapon = GameWeaponFor(mod, game);
        return descriptor => gameWeapon(descriptor) is Weapon root && LoadoutRules.IsBomb(root);
    }

    /// <summary>
    /// The game's weapon a weapon is, by its descriptor: itself, or for the mod's copy the game's weapon it was copied
    /// from (through copies of copies); null when neither.
    /// </summary>
    public static Func<string, Weapon?> GameWeaponFor(Mod mod, IReadOnlyList<Weapon> game)
    {
        var byDescriptor = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in game) byDescriptor.TryAdd(weapon.Descriptor, weapon);
        return descriptor =>
        {
            string from = descriptor;
            for (int step = 0; step <= mod.Weapons.Count && !byDescriptor.ContainsKey(from); step++)
            {
                if (mod.Weapons.FirstOrDefault(each => each.Descriptor == from) is not ModWeapon added) return null;
                from = added.MadeFrom;
            }
            return byDescriptor.TryGetValue(from, out Weapon? root) ? root : null;
        };
    }

    /// <summary>
    /// What a mounted weapon of each weapon is given besides its ammunition, by the weapon's descriptor, for the rules of
    /// units' loadouts (<see cref="LoadoutRules.ActionsFor"/>): from WARNO v210942 on, the game's weapon's name, text keys,
    /// picture and traits, with the mod's own picture and traits where it changes them; for a weapon the mod adds, those
    /// of the game's weapon it is made from, with its own. Empty for a weapon not shown on its mounts.
    /// </summary>
    /// <param name="mod">The mod.</param>
    /// <param name="game">The game's weapons, before the mod's changes.</param>
    public static Func<string, IReadOnlyList<(string Property, string Value)>> MountValuesFor(Mod mod, IReadOnlyList<Weapon> game)
    {
        var byDescriptor = new Dictionary<string, Weapon>(StringComparer.Ordinal);
        foreach (Weapon weapon in game) byDescriptor.TryAdd(weapon.Descriptor, weapon);
        return descriptor =>
        {
            if (byDescriptor.TryGetValue(descriptor, out Weapon? weapon))
            {
                WeaponEdit? edit = mod.WeaponEdits.FirstOrDefault(each => each.Descriptor == descriptor);
                return weapon.MountValues(edit?.Picture, edit?.Traits);
            }
            if (mod.Weapons.FirstOrDefault(each => each.Descriptor == descriptor) is not ModWeapon added) return [];
            // the nearest picture and traits up the copies it is made from, then the game's weapon's
            string? picture = added.Picture;
            IReadOnlyList<string>? traits = added.Traits;
            string from = added.MadeFrom;
            for (int step = 0; step <= mod.Weapons.Count && !byDescriptor.ContainsKey(from); step++)
            {
                ModWeapon? earlier = mod.Weapons.FirstOrDefault(each => each.Descriptor == from);
                if (earlier is null) return [];
                picture ??= earlier.Picture;
                traits ??= earlier.Traits;
                from = earlier.MadeFrom;
            }
            return byDescriptor.TryGetValue(from, out Weapon? root) ? root.MountValues(picture, traits) : [];
        };
    }

    /// <summary>
    /// The rules giving a weapon shown on its mounts (<see cref="Weapon.ShownOnMount"/>) its picture and traits: for each
    /// of the game's loadouts (or only <paramref name="onlyLoadout"/>), an Edit rule on WeaponDescriptor.ndf setting them
    /// in every mounted weapon there that fires <paramref name="ammunition"/>.
    /// </summary>
    /// <param name="ammunition">The ammunition the mounted weapons fire in the game's loadouts.</param>
    /// <param name="weapon">The weapon the rules are for, by descriptor (a copy's own, for a copy).</param>
    /// <param name="picture">Its picture's texture; null to leave it.</param>
    /// <param name="traits">Its traits; null to leave them.</param>
    /// <param name="name">The rules' name.</param>
    /// <param name="change">What the Armory keeps of the rules (<see cref="NewChange"/>, <see cref="EditChange"/>).</param>
    /// <param name="onlyLoadout">The one loadout to change, or null for every loadout.</param>
    private void MountRules(string ammunition, string weapon, string? picture, IReadOnlyList<string>? traits, string name, string change, string? onlyLoadout = null)
    {
        foreach ((string descriptor, Loadout loadout) in loadouts)
        {
            if (onlyLoadout is not null && descriptor != onlyLoadout) continue;
            var actions = new JsonArray();
            foreach (LoadoutMount mount in loadout.Turrets.SelectMany(turret => turret.Mounts).Where(mount => mount.Ammunition == ammunition))
            {
                if (picture is not null) actions.Add(Action(LoadoutRules.MountPropertyPath(mount, Weapon.PictureProperty), SetValue, "\"" + picture + "\""));
                if (traits is not null) actions.Add(Action(LoadoutRules.MountPropertyPath(mount, Weapon.TraitsProperty), SetList, Weapon.TraitsText(traits)));
            }
            if (actions.Count == 0) continue;
            Rule(new JsonObject
            {
                ["Name"] = name,
                ["Kind"] = "Edit",
                ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, descriptor)),
                ["Actions"] = actions,
            }, LoadoutsFile, weapon, "Edit", change);
        }
    }

    /// <summary>
    /// The game's weapon a copy is made from, through the copies it may be made from in turn: its scale and kind of
    /// damage are the copy's. Null when none is the game's.
    /// </summary>
    private static Weapon? GameWeaponOf(ModWeapon copy, Mod mod, IReadOnlyDictionary<string, Weapon> game)
    {
        string from = copy.MadeFrom;
        for (int step = 0; step <= mod.Weapons.Count; step++)
        {
            if (game.TryGetValue(from, out Weapon? weapon)) return weapon;
            from = mod.Weapons.FirstOrDefault(each => each.Descriptor == from)?.MadeFrom ?? "";
        }
        return null;
    }

    /// <summary>The name of a change's rule, which the Armory's marks name: "Canon AP 120mm: changed in the Armory".</summary>
    public static string EditRuleName(Weapon gameWeapon, TextCatalog texts) => gameWeapon.Name + ": " + texts.Get("Weapons.Rule.Changed");

    /// <summary>The name of a copy's rule, which the Armory's marks name: "M256 DU: copy of Canon AP 120mm".</summary>
    public static string CopyRuleName(ModWeapon weapon, string madeFromName, TextCatalog texts) =>
        weapon.Name + ": " + texts.Get("Weapons.Rule.Copy", ("weapon", madeFromName));

    /// <summary>A change to one of the game's weapons: an Edit rule on its ammunition giving it the values the user changed.</summary>
    private void EditRule(WeaponEdit edit, Weapon gameWeapon) => Rule(new JsonObject
    {
        ["Name"] = EditRuleName(gameWeapon, texts),
        ["Kind"] = "Edit",
        ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, edit.Descriptor)),
        ["Actions"] = ValueActions(edit, gameWeapon),
    }, gameWeapon.File, edit.Descriptor, "Edit", EditChange);

    /// <summary>
    /// A change to the speed or acceleration of one of the game's weapons that keeps them in its missile
    /// (<see cref="Weapon.SpeedInMissile"/>): an Edit rule on its missile in MissileDescriptors.ndf, on DefaultConfig only.
    /// </summary>
    private void MissileRule(WeaponEdit edit, Weapon gameWeapon) => Rule(new JsonObject
    {
        ["Name"] = EditRuleName(gameWeapon, texts),
        ["Kind"] = "Edit",
        ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, MissileSpeeds.DescriptorOf(gameWeapon.Missile!))),
        ["Actions"] = MissileActions(edit, gameWeapon),
    }, MissileSpeeds.File, edit.Descriptor, "Edit", EditChange);

    /// <summary>The actions on a weapon's missile for the speed and acceleration given; none when it keeps them in its ammunition.</summary>
    private JsonArray MissileActions(WeaponValues values, Weapon gameWeapon)
    {
        var actions = new JsonArray();
        if (game == GameTitle.SteelDivision2 || !gameWeapon.SpeedInMissile || gameWeapon.Missile is null) return actions;
        // given another missile, the weapon has that one's speed: the old missile is left as the game has it
        if (values.Chosen("MissileDescriptor") is string other && other != gameWeapon.Missile) return actions;
        if (!values.Over(gameWeapon).SpeedInMissile) return actions;
        foreach (string field in MissileSpeeds.Fields)
            if (values.Given(field) is double value) actions.Add(Action(MissileSpeeds.Target(field), SetValue, MissileSpeeds.Written(value)));
        return actions;
    }

    /// <summary>
    /// The copy's ammunition: a copy of its original, with new GUIDs (Steel Division 2's hit roll has its own too), given
    /// its own values in the game's forms. Nothing else is touched: it keeps its original's picture, flash, sound,
    /// missile and the rest.
    /// </summary>
    /// <param name="gameWeapon">The game's weapon it is made from, for Steel Division 2's scale and kind of damage.</param>
    /// <param name="copied">Its original as it is when copied, with the mod's changes; null when not known.</param>
    private void CloneRule(ModWeapon weapon, string madeFromName, Weapon? gameWeapon, Weapon? copied) => Rule(new JsonObject
    {
        ["Name"] = CopyRuleName(weapon, madeFromName, texts),
        ["Kind"] = "Clone",
        ["Params"] = new JsonObject { ["Source"] = weapon.MadeFrom, ["NewName"] = weapon.Descriptor },
        ["Actions"] = game == GameTitle.SteelDivision2 && gameWeapon is not null ? SteelDivisionValueActions(weapon, gameWeapon) : WarnoValueActions(weapon, copied, gameWeapon?.ShownOnMount == true, gameWeapon?.SpeedInMissile == true),
    }, weapon.File, weapon.Descriptor, "Clone", NewChange);

    /// <summary>
    /// A loadout given the copy: every place it names the original ammunition names the copy instead. Only that
    /// loadout's descriptor is changed, so the other units keep the original.
    /// </summary>
    private void LoadoutRule(ModWeapon weapon, string loadout, string unitNames) => Rule(new JsonObject
    {
        ["Name"] = weapon.Name + ": " + texts.Get("Weapons.Rule.Loadout", ("units", unitNames)),
        ["Kind"] = "Replace",
        ["Conditions"] = new JsonArray(Condition(Conditions.DescriptorTitle, loadout)),
        ["Params"] = new JsonObject
        {
            ["Find"] = LoadoutRules.AmmunitionReference(weapon.MadeFrom, game), ["Replace"] = LoadoutRules.AmmunitionReference(weapon.Descriptor, game),
        },
    }, LoadoutsFile, weapon.Descriptor, "Loadout", NewChange);

    /// <summary>
    /// The values given, each an action on the property of the ammunition the game the rules are for keeps it in,
    /// written as that game writes it (<see cref="WarnoValueActions"/>, <see cref="SteelDivisionValueActions"/>).
    /// </summary>
    /// <param name="values">The values given.</param>
    /// <param name="gameWeapon">The weapon they are given to, as the game has it: its scale, and its kind of damage.</param>
    private JsonArray ValueActions(WeaponValues values, Weapon gameWeapon) =>
        game == GameTitle.SteelDivision2 ? SteelDivisionValueActions(values, gameWeapon) : WarnoValueActions(values, gameWeapon, gameWeapon.ShownOnMount, gameWeapon.SpeedInMissile);

    /// <summary>
    /// WARNO's actions for the values given, on its ammunition's properties, written as WARNO writes them. A weapon shown
    /// on its mounts (<paramref name="shownOnMount"/>, WARNO v210942 on) has its picture and traits there instead
    /// (<see cref="MountRules"/>), so they are left out here; so are a speed and acceleration kept in its missile
    /// (<paramref name="speedInMissile"/>, <see cref="MissileRule"/>).
    /// </summary>
    private static JsonArray WarnoValueActions(WeaponValues values, Weapon? before, bool shownOnMount = false, bool speedInMissile = false)
    {
        var actions = new JsonArray();
        // a weapon that is no guided missile any more has a speed of its own
        if (speedInMissile && before is not null) (speedInMissile, before) = values.Over(before).SpeedInMissile ? (true, before) : (false, before.OfKind(""));
        if (!shownOnMount && values.Picture is string picture) actions.Add(Action("InterfaceWeaponTexture", SetValue, "\"" + picture + "\""));
        // the traits as the game writes them: ['MOTION', 'F&F', 'HEAT']
        if (!shownOnMount && values.Traits is IReadOnlyList<string> traits)
            actions.Add(Action("TraitsToken", SetList, "[" + string.Join(", ", traits.Select(token => "'" + token + "'")) + "]"));
        foreach (WeaponStat stat in WeaponStat.All)
            if (values.Given(stat.Field) is double value && !(speedInMissile && MissileSpeeds.IsField(stat.Field)) && (before is null || stat.Field != WeaponChoice.SalvosOnPosition))
                // a value its ammunition does not have is added to it: the arc of a shell made an artillery one
                actions.Add(Action(stat.Target, before is not null && stat.Read(before) is null && !stat.Target.Contains(ActionApplier.PathSeparator) ? "Add Property" : SetValue, stat.Written(value)));
        foreach (WeaponChoice choice in WeaponChoice.All)
            if (values.Chosen(choice.Field) is string written) actions.Add(Action(choice.Field, before is not null && choice.Read(before) is null && WeaponPartners.Adds(values, choice.Field) ? "Add Property" : SetValue, written));
        if (before is null) return actions;
        // the values that go with a switch, as the weapon has them once it is changed (WeaponChoice.Set)
        Weapon after = values.Over(before);
        string? had = before.FileValue(WeaponChoice.SalvosOnPosition), has = after.FileValue(WeaponChoice.SalvosOnPosition);
        if (had != has) actions.Add(Action(WeaponChoice.SalvosOnPosition, has is null ? ActionApplier.RemovePropertyOperator : had is null ? "Add Property" : SetValue, has ?? ""));
        if (values.Chosen(WeaponChoice.NoReflexOnPriority) is null && after.FileValue(WeaponChoice.NoReflexOnPriority) is string reflex && reflex != before.FileValue(WeaponChoice.NoReflexOnPriority))
            actions.Add(Action(WeaponChoice.NoReflexOnPriority, SetValue, reflex));
        return actions;
    }

    /// <summary>
    /// Steel Division 2's actions for the values given, as its Ammunition.ndf writes them (<see cref="SteelDivisionAmmunition"/>):
    /// each on its own property, found by name wherever it is in the ammunition (its hit roll's chances to hit by their
    /// key), with numbers in the files' forms: distances as ((N) * Metre) in the files' own units, the level of damage
    /// inside the kind of damage ("EArmeType/AP_30"). The picture is written as WARNO's is; the traits, and the values
    /// its ammunition does not have, are not written at all. A level is written before the kind of damage chosen, so a
    /// kind chosen wins, as the Armory shows it.
    /// </summary>
    private static JsonArray SteelDivisionValueActions(WeaponValues values, Weapon gameWeapon)
    {
        var actions = new JsonArray();
        if (values.Picture is string picture && SteelDivisionAmmunition.Of(WeaponField.Picture) is SteelDivisionAmmunition.Property texture)
            actions.Add(Action(texture.Name, SetValue, "\"" + picture + "\""));
        foreach (WeaponStat stat in WeaponStat.All)
        {
            if (values.Given(stat.Field) is not double value || SteelDivisionAmmunition.Of(stat.Field) is not SteelDivisionAmmunition.Property property) continue;
            if (SteelDivisionAmmunition.Written(property, value, gameWeapon) is string written) actions.Add(Action(property.Name, SetValue, written));
        }
        foreach (WeaponChoice choice in WeaponChoice.All)
            if (values.Chosen(choice.Field) is string written && SteelDivisionAmmunition.Of(choice.Field) is SteelDivisionAmmunition.Property property)
                actions.Add(Action(property.Name, SetValue, written));
        return actions;
    }

    // ---- making rules ----

    /// <summary>A group heading for a weapon's rules.</summary>
    private void Group(string weaponName) => rules.Add(new JsonObject
    {
        ["Name"] = weaponName,
        ["Kind"] = "Group",
        ["Enabled"] = true,
        ["LogicGate"] = "All",
        ["Conditions"] = new JsonArray(),
        ["Actions"] = new JsonArray(),
        ["Params"] = new JsonObject(),
        [ArmoryKey] = new JsonObject { [ShowsKey] = "Group" },
    });

    /// <summary>Adds a rule with what every rule has, and what the Armory knows of it.</summary>
    private void Rule(JsonObject rule, string file, string descriptor, string shows, string change)
    {
        rule["Enabled"] = true;
        rule["LogicGate"] = "All";
        rule["Conditions"] ??= new JsonArray();
        rule["Actions"] ??= new JsonArray();
        rule["Params"] ??= new JsonObject();
        // a weapon's rules go together: a loadout pointed at a copy never made would leave its unit without the weapon
        rule[ArmoryKey] = new JsonObject { [FileKey] = file, [WeaponKey] = descriptor, [ShowsKey] = shows, [ChangeKey] = change, [LockedKey] = true };
        rules.Add(rule);
    }
}
