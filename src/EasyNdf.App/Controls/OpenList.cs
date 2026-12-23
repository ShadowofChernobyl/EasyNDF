using System.Windows.Controls;
using System.Windows.Input;

namespace EasyNdf.App.Controls;

/// <summary>Whether a key belongs to an open drop-down list, for pop-ups that act on Esc and Enter themselves.</summary>
internal static class OpenList
{
    /// <summary>True while the key goes to an open list: Esc closes only the list, Enter only picks from it.</summary>
    public static bool Takes(KeyEventArgs e) => e.OriginalSource is ComboBoxItem or ComboBox { IsDropDownOpen: true };
}
