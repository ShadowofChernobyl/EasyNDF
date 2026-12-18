using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Pages;

/// <summary>
/// The nations the open mod adds (<see cref="ModNation"/>): the + at the top right of the Nations list opens New
/// Nation; a mod nation's row, in the accent colour, has Edit Nation…, Delete Nation… and Copy Code on its menu. A
/// nation units or divisions are in is not deleted: Show Them ticks it, so they are listed. WARNO only.
/// </summary>
public partial class UnitsPage
{
    /// <summary>Whether the Armory can make nations for the source's game: WARNO's.</summary>
    private bool MakesNations => loaded is not null && Game == GameTitle.Warno;

    /// <summary>The open mod's nations, when it is for the source's game and that game takes them.</summary>
    private IReadOnlyList<ModNation> ModNationsShown => Game == GameTitle.Warno && OpenMod.Game == Game ? OpenMod.Nations : [];

    /// <summary>
    /// The open mod's nations named at once, before the mods are applied again (which names those of every mod shown),
    /// so a nation just made is listed by its name.
    /// </summary>
    private void NoteModNationNames()
    {
        if (ModNationsShown.All(nation => UnitNames.ModNations.GetValueOrDefault(nation.Code) == nation.Name)) return;
        var names = new Dictionary<string, string>(UnitNames.ModNations);
        foreach (ModNation nation in ModNationsShown) names[nation.Code] = nation.Name;
        UnitNames.ModNations = names;
    }

    /// <summary>"+": New Nation, beside the button, on the side the list shows (NATO when it shows both).</summary>
    private void NewNationClicked(object sender, RoutedEventArgs e) =>
        OpenNationPopup((FrameworkElement)sender, null, filter.Side == "PACT" ? "PACT" : "NATO");

    /// <summary>A mod nation's menu: its name, then Edit Nation…, Delete Nation… and Copy Code.</summary>
    private void OpenNationMenu(ModNation nation, FrameworkElement row) => Menus.Show(row,
    [
        Menus.Heading(nation.Name),
        new MenuChoice(Texts.Get("Units.Nation.Menu.Edit"), () => OpenNationPopup(row, nation, nation.Side)),
        new MenuChoice(Texts.Get("Units.Nation.Menu.Delete"), () => _ = DeleteNation(nation)),
        Menus.Line,
        new MenuChoice(Texts.Get("Units.Nation.Menu.CopyCode"), () => Copy(nation.Code), Key: nation.Code),
    ]);

    /// <summary>New Nation (<paramref name="editing"/> null) or Edit Nation, beside an element.</summary>
    private void OpenNationPopup(FrameworkElement at, ModNation? editing, string startSide)
    {
        if (WhyChangesCannotBeMade() is string reason)
        {
            _ = MainView.Of(this).Messages.Tell(reason, DialogIcon.Error);
            return;
        }
        var byName = StringComparer.Create(Texts.Catalog.Culture, ignoreCase: true);
        List<(string Code, string Name)> gameNations = [.. GameUnits.Select(unit => unit.Nation).Where(code => code != "").Distinct()
            .Select(code => (code, UnitNames.Nation(code))).OrderBy(nation => nation.Item2, byName)];
        // a code the game or the mod's other nations have is taken, as are the game's divisions' countries
        HashSet<string> taken = [.. GameUnits.Select(unit => unit.Nation), .. GameDivisions.Select(division => division.Country),
            .. OpenMod.Nations.Where(nation => nation != editing).Select(nation => nation.Code)];
        NationPopup.Open(at, OpenMod.Name, editing, startSide, taken, gameNations, (nation, chosen) => KeepNation(editing, nation, chosen));
    }

    /// <summary>
    /// Create or Done: the nation kept in the mod, its chosen picture kept first as a flag the size of the game's. A
    /// nation moved to the other side takes its units and divisions in the mod with it.
    /// </summary>
    private void KeepNation(ModNation? editing, ModNation nation, string? chosen)
    {
        if (chosen is not null)
        {
            if (KeepPicture(chosen, WriteFlag) is not string kept)
            {
                _ = MainView.Of(this).Messages.Tell(Texts.Get("Divisions.Pane.Emblem.Picture.NotKept", ("file", chosen)), DialogIcon.Error);
                return;
            }
            nation.FlagFile = kept;
        }
        ChangeDivisions(mod =>
        {
            int at = editing is null ? -1 : mod.Nations.FindIndex(each => each.Code == editing.Code);
            if (at < 0) mod.Nations.Add(nation);
            else mod.Nations[at] = nation;
            if (editing is null || editing.Side == nation.Side) return;
            foreach (Data.Units.UnitValues unit in mod.UnitEdits.Cast<Data.Units.UnitValues>().Concat(mod.Units).Where(unit => unit.Nation == nation.Code))
                unit.Side = nation.Side;
            foreach (ModDivision division in mod.Divisions.Where(division => division.Country == nation.Code)) division.Side = nation.Side;
        });
    }

    /// <summary>
    /// Delete Nation…: asked first, then taken out of the mod. One that units or divisions of the mod are in stays;
    /// Show Them ticks it in the list, so they are shown.
    /// </summary>
    private async Task DeleteNation(ModNation nation)
    {
        MessageOverlay messages = MainView.Of(this).Messages;
        int units = OpenMod.UnitEdits.Cast<Data.Units.UnitValues>().Concat(OpenMod.Units).Count(unit => unit.Nation == nation.Code);
        int divisions = OpenMod.Divisions.Count(division => division.Country == nation.Code);
        if (units + divisions > 0)
        {
            // only what there is: "1 unit", "2 divisions", or both
            IEnumerable<string> parts = new[] { units > 0 ? Texts.Count("Units.Nation.Delete.Units", units) : null, divisions > 0 ? Texts.Count("Units.Nation.Delete.Divisions", divisions) : null }.OfType<string>();
            string message = Texts.Get("Units.Nation.Delete.InUse", ("nation", nation.Name), ("what", string.Join(", ", parts)));
            if (await messages.Confirm(message, Texts.Get("Units.Nation.Delete.ShowThem"), DialogIcon.Warning)) ShowNationUsers(nation.Code);
            return;
        }
        if (!await messages.Confirm(Texts.Get("Units.Nation.Delete.Ask", ("nation", nation.Name)), Texts.Get("Units.Nation.Delete.Ok"), DialogIcon.Warning)) return;
        if (ChangeDivisions(mod => mod.Nations.RemoveAll(each => each.Code == nation.Code)) && filter.Nations.Remove(nation.Code)) ShowFiltered();
    }

    /// <summary>Show Them: the nation ticked alone, on both sides, so its units and divisions are listed.</summary>
    private void ShowNationUsers(string code)
    {
        filter.Nations.Clear();
        filter.Nations.Add(code);
        filter.Side = "";
        FillSideChoices();
        ShowFiltered();
    }

    /// <summary>
    /// Writes a picture as a flag the size of the game's (<see cref="NationPopup.FlagWidth"/> by
    /// <see cref="NationPopup.FlagHeight"/>), a plain .png; the whole picture is fitted to it.
    /// </summary>
    private static bool WriteFlag(string source, string target)
    {
        try
        {
            BitmapFrame picture;
            using (FileStream file = File.OpenRead(source))
            {
                picture = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                picture.Freeze();
            }
            var drawn = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(drawn, BitmapScalingMode.HighQuality);
            using (DrawingContext drawing = drawn.RenderOpen())
                drawing.DrawImage(picture, new Rect(0, 0, NationPopup.FlagWidth, NationPopup.FlagHeight));
            var flag = new RenderTargetBitmap(NationPopup.FlagWidth, NationPopup.FlagHeight, 96, 96, PixelFormats.Pbgra32);
            flag.Render(drawn);
            var encoder = new PngBitmapEncoder { Interlace = PngInterlaceOption.Off };
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(flag, PixelFormats.Bgra32, null, 0)));
            using FileStream written = File.Create(target);
            encoder.Save(written);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }
}
