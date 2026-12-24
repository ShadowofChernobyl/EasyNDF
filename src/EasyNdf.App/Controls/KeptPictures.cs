using System.Windows;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>
/// Keeps the cards of a list as ready pictures, which the graphics card only moves as the list scrolls. Tuned for
/// speed: WPF draws everything in sight again for each frame of a scroll, and some hundred cards, each with its
/// picture, borders, texts and outlined numbers, took it longer than a frame lasts: the Armory's weapons moved a dozen
/// times a second. A card that changes (chosen, or under the mouse) has its picture made again, no other. A kept picture
/// looks as the card itself: its text keeps the edges Windows gives it, which it can only over a solid background, so
/// only cards are kept, not lines of text on the list's own. Keep it that way when tidying.
/// </summary>
public sealed class KeptPictures
{
    private readonly BitmapCache cache = new() { SnapsToDevicePixels = true, EnableClearType = true };

    /// <summary>Keeps a card, or a row of them, as a picture, or lets go of it.</summary>
    public void Keep(UIElement cards, bool keep)
    {
        BitmapCache? wanted = keep ? cache : null;
        if (!ReferenceEquals(cards.CacheMode, wanted)) cards.CacheMode = wanted;
    }

    /// <summary>Keeps a row of cards for as long as it is shown, in a list that makes each row anew as it comes into sight.</summary>
    public void KeepRow(FrameworkElement row)
    {
        Keep(row, true);
        // laid out, and again when the list's zoom or the interface size gives it another width
        row.SizeChanged += (_, _) => FitTo(row);
    }

    /// <summary>
    /// Makes the pictures as large as the cards are drawn on this screen (its scaling, the interface size and the list's
    /// zoom), so none is stretched. Asked at each layout, as any of them can change.
    /// </summary>
    /// <param name="cards">One of the cards or rows kept.</param>
    public void FitTo(Visual cards)
    {
        if (PresentationSource.FromVisual(cards)?.RootVisual is not Visual window || !window.IsAncestorOf(cards)) return;
        double scale = cards.TransformToAncestor(window).TransformBounds(new Rect(0, 0, 1, 1)).Width * VisualTreeHelper.GetDpi(cards).DpiScaleX;
        if (scale > 0 && Math.Abs(cache.RenderAtScale - scale) > 0.0001) cache.RenderAtScale = scale;
    }

    /// <summary>Whether a picture as wide as this, in the list's own units, can be kept: a larger one would be made smaller, and blurred.</summary>
    public bool CanKeep(double width) => width * cache.RenderAtScale <= RenderCapability.MaxHardwareTextureSize.Width;
}
