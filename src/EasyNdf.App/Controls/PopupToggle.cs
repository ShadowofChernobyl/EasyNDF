using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace EasyNdf.App.Controls;

/// <summary>
/// A second click on a button closes the panel or menu it opened. Both close at a press anywhere outside them, on their
/// own button too, and the button's click then opened them again, so they never closed. For the whole app: the press that
/// closes a button's own panel or menu is no click on the button as well.
/// </summary>
public static class PopupToggle
{
    /// <summary>What the panel or menu that got the last press outside it belongs to, and when that press was.</summary>
    private static readonly WeakReference<UIElement?> pressedOutsideOf = new(null);
    private static int pressedAt;

    /// <summary>The longest a click takes from its press to its release, in milliseconds.</summary>
    private const int LongestClick = 1000;

    /// <summary>Starts it for the whole app; called once.</summary>
    public static void Register()
    {
        // an open panel gets every press before what lies under the mouse, an open menu each one outside it
        EventManager.RegisterClassHandler(typeof(Popup), UIElement.PreviewMouseLeftButtonDownEvent,
            new MouseButtonEventHandler((popup, e) => Note(((Popup)popup).PlacementTarget, e)), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(ContextMenu), Mouse.PreviewMouseDownOutsideCapturedElementEvent, new MouseButtonEventHandler((sender, e) =>
        {
            // a right-click menu belongs to what was right-clicked, but a click on that is a click
            if (sender is ContextMenu { Placement: not PlacementMode.MousePoint } menu) Note(menu.PlacementTarget, e);
        }), handledEventsToo: true);
        // the same press, as it then comes to the button
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((button, e) =>
        {
            if (e.Timestamp == pressedAt && IsNoted(button)) e.Handled = true;
        }));
    }

    /// <summary>For what opens a panel at the mouse's release and is no button, such as a link: whether this click's press closed that panel.</summary>
    /// <param name="opener">What the panel is placed at.</param>
    /// <param name="release">The release.</param>
    public static bool ClosedBy(UIElement opener, MouseButtonEventArgs release)
    {
        bool closed = IsNoted(opener) && release.Timestamp - pressedAt < LongestClick;
        pressedOutsideOf.SetTarget(null);
        return closed;
    }

    private static void Note(UIElement? opener, MouseButtonEventArgs press)
    {
        if (press.ChangedButton != MouseButton.Left) return;
        pressedOutsideOf.SetTarget(opener);
        pressedAt = press.Timestamp;
    }

    private static bool IsNoted(object opener) => pressedOutsideOf.TryGetTarget(out UIElement? noted) && ReferenceEquals(noted, opener);
}
