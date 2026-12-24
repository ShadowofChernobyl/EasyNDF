using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using EasyNdf.App.Units;

namespace EasyNdf.App.Controls;

/// <summary>
/// Keeps the unit tiles in a scrolling box as ready pictures (<see cref="KeptPictures"/>), as the Armory's lists keep
/// their rows (<see cref="LinesPanel"/>): a division's cards and a battlegroup's, whose tiles sit in grids under their
/// types' headings. Only those in sight and half a screen above and below are kept, as a big division has thousands,
/// and none while a bar is dragged, when each step changes them all.
/// </summary>
public sealed class KeptTiles
{
    private readonly ScrollViewer scroller;
    private readonly Func<Panel?> grids;
    private readonly KeptPictures pictures = new();

    /// <summary>The tiles kept now, and those kept before the last <see cref="Follow"/>.</summary>
    private HashSet<UIElement> kept = [], before = [];

    /// <summary>Follows a scrolling box.</summary>
    /// <param name="scroller">The box.</param>
    /// <param name="grids">The panel with the grids of tiles in it; null while it has none.</param>
    public KeptTiles(ScrollViewer scroller, Func<Panel?> grids)
    {
        this.scroller = scroller;
        this.grids = grids;
        scroller.ScrollChanged += (_, e) => { if (ReferenceEquals(e.OriginalSource, scroller)) Follow(); };
        scroller.IsVisibleChanged += (_, _) => Follow();
    }

    /// <summary>Keeps the tiles in sight now, and lets go of the others: at each scroll, and once new tiles are laid out.</summary>
    public void Follow()
    {
        (kept, before) = (before, kept);
        kept.Clear();
        if (scroller.IsVisible && !LayoutDrag.IsUnderWay && scroller.ViewportHeight > 0 && grids() is Panel panel && panel.IsDescendantOf(scroller)) KeepInSight(panel);
        foreach (UIElement tile in before)
            if (!kept.Contains(tile)) pictures.Keep(tile, false);
        before.Clear();
    }

    private void KeepInSight(Panel panel)
    {
        double from = -scroller.ViewportHeight / 2, to = scroller.ViewportHeight * 1.5;
        foreach (UniformGrid grid in panel.Children.OfType<UniformGrid>())
        {
            if (!grid.IsVisible || grid.RenderSize.Height <= 0) continue;
            Rect at = grid.TransformToAncestor(scroller).TransformBounds(new Rect(grid.RenderSize));
            if (at.Bottom < from || at.Top > to) continue;
            // the list's zoom
            double scale = at.Height / grid.RenderSize.Height;
            foreach (UIElement place in grid.Children)
            {
                double top = at.Top + VisualTreeHelper.GetOffset(place).Y * scale;
                // a place with no tile yet, or the + at a row's end, has nothing to keep
                if (top > to || top + place.RenderSize.Height * scale < from || !HoldsTile(place)) continue;
                if (kept.Count == 0) pictures.FitTo(place);
                pictures.Keep(place, true);
                kept.Add(place);
            }
        }
    }

    /// <summary>Whether a place in a grid holds a unit's tile: a division's, or a battlegroup's, whose tile has the mark of where a dragged card drops beside it.</summary>
    private static bool HoldsTile(UIElement place) => place is Border { Child: UnitTile or Grid { Children: [UnitTile, ..] } };
}
