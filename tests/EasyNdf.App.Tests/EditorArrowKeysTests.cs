using System.Windows.Input;
using System.Windows.Interop;
using EasyNdf.App.Editor;
using ICSharpCode.AvalonEdit;

namespace EasyNdf.App.Tests;

/// <summary>
/// An arrow key a text editor has no use for (Ctrl+Down) ends there: WPF would move the keyboard to the nearest button,
/// which from a popup's editor is one of the window behind it.
/// </summary>
public sealed class EditorArrowKeysTests
{
    [Theory]
    [InlineData(Key.Down, true)]
    [InlineData(Key.Up, true)]
    [InlineData(Key.Left, true)]
    [InlineData(Key.Right, true)]
    [InlineData(Key.Escape, false)]
    [InlineData(Key.F3, false)]
    [InlineData(Key.Tab, false)]
    public void Only_the_arrow_keys_stay_in_the_editor(Key key, bool stays) => WindowThread.Run(() =>
    {
        var editor = new TextEditor();
        EditorArrowKeys.KeepIn(editor);
        using var source = new HwndSource(new HwndSourceParameters("editor", 100, 100) { WindowStyle = 0 }) { RootVisual = editor };
        var pressed = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        editor.RaiseEvent(pressed);
        Assert.Equal(stays, pressed.Handled);
    });
}
