using System.Windows.Input;
using ICSharpCode.AvalonEdit;

namespace EasyNdf.App.Editor;

/// <summary>
/// Keeps the arrow keys in a text editor. One the editor has no use for (Ctrl+Up and Ctrl+Down) went on to WPF, which
/// moved the keyboard to the control nearest in that direction: a button of the window under a popup, drawn with its
/// frame and tooltip through the popup.
/// </summary>
public static class EditorArrowKeys
{
    /// <summary>Stops the arrow keys that neither the editor nor its scrolling used.</summary>
    public static void KeepIn(TextEditor editor) => editor.KeyDown += (_, e) =>
    {
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right) e.Handled = true;
    };
}
