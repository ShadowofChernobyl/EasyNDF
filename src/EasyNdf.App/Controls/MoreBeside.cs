using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace EasyNdf.App.Controls;

/// <summary>
/// The head of the Unit and Weapon panes: the name and what it is, with one ⋯ at the right whose menu holds what can
/// be done with the unit or weapon.
/// </summary>
public static class MoreBeside
{
    /// <summary>Puts a ⋯ button at the right of a title, level with its first line.</summary>
    /// <param name="title">The title, which has the rest of the width.</param>
    /// <param name="tip">The button's tooltip, which a screen reader says too.</param>
    /// <param name="choices">The menu's items, asked for at each click, so they are as the tab is then.</param>
    public static DockPanel Title(UIElement title, string tip, Func<IEnumerable<MenuChoice?>> choices)
    {
        var more = new Button
        {
            Content = "⋯", ToolTip = tip, Style = (Style)Application.Current.FindResource("IconButton"),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0),
        };
        AutomationProperties.SetName(more, tip);
        more.Click += (_, _) => Menus.ShowBelow(more, choices());
        DockPanel.SetDock(more, Dock.Right);
        return new DockPanel { Children = { more, title } };
    }
}
