using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EasyNdf.App.Controls;

/// <summary>
/// Home and End go to the first and last tab only from a tab itself. WPF's tab strip takes them from anything on its
/// page that leaves them alone, such as a button: Ctrl+Home meant for a file's text went to the Files tab.
/// </summary>
public static class TabKeys
{
    /// <summary>Watches every tab strip, before it acts on the key itself. Called once, as the app starts.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(TabControl), UIElement.KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key is Key.Home or Key.End && e.OriginalSource is not TabItem) e.Handled = true;
        }));
}
