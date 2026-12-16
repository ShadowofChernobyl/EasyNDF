using System.Windows.Input;

namespace EasyNdf.App;

/// <summary>Small checks on the keys held, shared by the lists' key handlers.</summary>
public static class KeyboardHelp
{
    /// <summary>
    /// Whether no modifier key is held, or Shift alone: Delete with Shift does the same as Delete but goes ahead without
    /// asking first (see MessageOverlay's Shift skip).
    /// </summary>
    public static bool NoneOrShift() => Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift;
}
