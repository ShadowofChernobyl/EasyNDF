using System.Text.Json.Nodes;
using EasyNdf.App.Mods;
using EasyNdf.App.Units;
using EasyNdf.Data;

namespace EasyNdf.App.Pages;

/// <summary>
/// The side, nations, role, type tab and switches of the left column, kept for the next start and for a source read again
/// (<see cref="KeptFilters"/>).
/// </summary>
public partial class UnitsPage
{
    /// <summary>Keeps the filters as they are now. Those a weapon's units are listed with are not the user's: the ones from before them are kept.</summary>
    private void KeepFilters()
    {
        if (loaded is null) return;
        UnitFilters now = filtersBeforeWeapon ?? new UnitFilters("", filter.Side, [.. filter.Nations], filter.Role, filter.OnlyInDivision, filter.OnlyModded, filter.Factory);
        KeptFilters.Keep(Game, KeptFilters.Units, new JsonObject
        {
            ["side"] = now.Side, ["nations"] = KeptFilters.Array(now.Nations), ["role"] = now.Role, ["type"] = now.Factory,
            ["onlyInDivision"] = now.OnlyInDivision, ["onlyModded"] = now.OnlyModded,
        });
    }

    /// <summary>
    /// Sets the filters kept for the game, for a source just read. A nation, role or tab it no longer has is left out: it
    /// would hide every unit, with nothing on screen to untick. Those of the mods that are on count, as their units come a
    /// moment later.
    /// </summary>
    private void SetKeptFilters()
    {
        if (loaded is null || KeptFilters.Of(Game, KeptFilters.Units) is not JsonObject kept) return;
        IReadOnlyList<Mod> running = ModStack.RunningFor(Game);
        HashSet<string> nations = NationsKnown();
        HashSet<string> types = [.. loaded.Catalog.Units.Select(unit => unit.Factory), .. running.SelectMany(mod => mod.Tabs).Select(tab => tab.Factory)];
        string side = KeptFilters.Text(kept, "side"), role = KeptFilters.Text(kept, "role"), type = KeptFilters.Text(kept, "type");
        SetFilters(new UnitFilters("", UnitNames.SidesOf(Game).Contains(side) ? side : "", [.. KeptFilters.Texts(kept, "nations").Where(nations.Contains)],
            loaded.Catalog.Units.Any(unit => unit.Role == role) ? role : "", KeptFilters.Flag(kept, "onlyInDivision"), KeptFilters.Flag(kept, "onlyModded"), types.Contains(type) ? type : ""));
    }

    /// <summary>The nations a tick can be for (<see cref="KeptFilters.NationsKnown"/>), with those the open mod adds, which are listed before any unit is of them.</summary>
    private HashSet<string> NationsKnown() => [.. KeptFilters.NationsKnown(loaded?.Catalog.Units ?? [], Game), .. ModNationsShown.Select(nation => nation.Code)];

    /// <summary>"Remember filters" was switched: on, those set now are kept; off, none are.</summary>
    public void FiltersSettingChanged()
    {
        if (!KeptFilters.AreKept)
        {
            KeptFilters.LetGo();
            return;
        }
        KeepFilters();
        WeaponsView.KeepFilters();
    }
}
