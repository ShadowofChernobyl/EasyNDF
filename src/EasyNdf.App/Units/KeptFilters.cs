using System.Text.Json.Nodes;
using EasyNdf.Data;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The Armory's filters kept for the next start ("Remember filters" in Settings), for each game: those of the units, which
/// the divisions and battlegroups share, and those of the weapons. What is typed in a find box is not kept: a list would
/// start out cut short by a search made long ago.
/// </summary>
public static class KeptFilters
{
    /// <summary>The setting that switches it on or off.</summary>
    public const string Setting = "rememberArmoryFilters";

    /// <summary>The lists that have filters, as the app's state names them.</summary>
    public const string Units = "units", Weapons = "weapons";

    /// <summary>What the app's state keeps them as.</summary>
    internal const string StateKey = "armoryFilters";

    /// <summary>Whether the filters are kept.</summary>
    public static bool AreKept => AppData.Current.Settings[Setting]?.GetValue<bool>() != false;

    /// <summary>A list's filters as they were kept for a game; null when there are none, or they are not kept.</summary>
    public static JsonObject? Of(GameTitle game, string list) => AreKept ? ((AppData.Current.State[StateKey] as JsonObject)?[game.Id] as JsonObject)?[list] as JsonObject : null;

    /// <summary>Keeps a list's filters for a game; nothing is written when they are as they were.</summary>
    public static void Keep(GameTitle game, string list, JsonObject filters)
    {
        if (!AreKept) return;
        if (AppData.Current.State[StateKey] is not JsonObject games) AppData.Current.State[StateKey] = games = [];
        if (games[game.Id] is not JsonObject lists) games[game.Id] = lists = [];
        if (JsonNode.DeepEquals(lists[list], filters)) return;
        lists[list] = filters;
        AppData.Current.SaveState();
    }

    /// <summary>The setting was switched off: nothing is left of them, so switched on again it starts from those set then.</summary>
    public static void LetGo()
    {
        if (AppData.Current.State.Remove(StateKey)) AppData.Current.SaveState();
    }

    /// <summary>
    /// The nations a tick can be for: those of the units, and those of the mods whose changes show, whose units come a moment
    /// later. A tick for any other would hide everything, with no line on screen to take it off.
    /// </summary>
    public static HashSet<string> NationsKnown(IEnumerable<Unit> units, GameTitle game) =>
        [.. units.Select(unit => unit.Nation), .. (Pages.UnitsPage.ArmoryShowsModChanges ? Mods.ModStack.RunningFor(game) : []).SelectMany(mod => mod.Nations).Select(nation => nation.Code)];

    /// <summary>A text of the filters kept; "" for none.</summary>
    public static string Text(JsonObject filters, string name) => filters[name] is JsonValue value && value.TryGetValue(out string? text) ? text : "";

    /// <summary>A switch of the filters kept; off for none.</summary>
    public static bool Flag(JsonObject filters, string name) => filters[name] is JsonValue value && value.TryGetValue(out bool on) && on;

    /// <summary>A list of texts of the filters kept; empty for none.</summary>
    public static IEnumerable<string> Texts(JsonObject filters, string name) =>
        (filters[name] as JsonArray ?? []).Select(each => each is JsonValue value && value.TryGetValue(out string? text) ? text : null).OfType<string>();

    /// <summary>A list of texts as it is kept, in an order that does not depend on the clicks.</summary>
    public static JsonArray Array(IEnumerable<string> texts) => [.. texts.Order(StringComparer.Ordinal).Select(text => (JsonNode?)text)];
}
