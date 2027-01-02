using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using EasyNdf.App.Text;

namespace EasyNdf.App;

/// <summary>Small helpers for keys, shared by the lists and the pop-ups.</summary>
public static class KeyboardHelp
{
    /// <summary>
    /// Whether no modifier key is held, or Shift alone: Delete with Shift does the same as Delete but goes ahead without
    /// asking first (see MessageOverlay's Shift skip).
    /// </summary>
    public static bool NoneOrShift() => Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift;

    /// <summary>
    /// Runs what a key in a list asks first, such as Delete; the list has the keyboard again after. The question takes it,
    /// and the arrow keys, Ctrl+A and Delete did nothing in the list until the next click.
    /// </summary>
    public static async Task AskFromList(Func<Task> asks)
    {
        IInputElement? list = Keyboard.FocusedElement;
        await asks();
        if (list is UIElement { IsVisible: true } and not Window) list.Focus();
    }

    /// <summary>
    /// For the whole app: Enter on a Cancel button, or on a ×, clicks it. The pop-ups take Enter as Done wherever the keyboard is,
    /// as it follows a value typed or a click on −, +; on Cancel or ×, reached with Tab, it kept the changes. Called once.
    /// </summary>
    public static void CancelTakesEnter() =>
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is not Button { Content: string text } cancel || (text != "×" && text != Texts.Get("Common.Cancel"))) return;
            e.Handled = true;
            cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, cancel));
        }));
}
