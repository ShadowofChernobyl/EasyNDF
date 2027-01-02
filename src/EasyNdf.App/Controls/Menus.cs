using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EasyNdf.App.Controls;

/// <summary>One item of a right-click menu: its text, whether it can be used now, and what it does.</summary>
/// <param name="Label">The text.</param>
/// <param name="Run">What it does.</param>
/// <param name="IsEnabled">Whether it can be used now; a disabled item is shown dim.</param>
/// <param name="Key">The key that does the same, such as "Ctrl+V", shown at the item's right; "" for none.</param>
/// <param name="Tip">The item's tooltip; "" for none.</param>
/// <param name="Symbol">A symbol before the text, such as a rule type's; "" for none.</param>
/// <param name="SymbolColour">The theme colour the symbol is drawn in.</param>
/// <param name="IsHeading">A heading at the top of the menu rather than an item (see <see cref="Menus.Heading"/>).</param>
/// <param name="Choices">The items of a menu of its own, opened at its right; null for an item that does something.</param>
/// <param name="HeaderRuns">For an item with a menu of its own: a click on it (or Enter) does <paramref name="Run"/>, its main choice, while hovering still opens its menu.</param>
public sealed record MenuChoice(string Label, Action Run, bool IsEnabled = true, string Key = "", string Tip = "", string Symbol = "", string SymbolColour = "ink", bool IsHeading = false,
    IReadOnlyList<MenuChoice?>? Choices = null, bool HeaderRuns = false)
{
    /// <summary>
    /// An item that opens a menu of its own, at its right, with <paramref name="choices"/>; with <paramref name="onClick"/>,
    /// a click on the item itself does that (its menu's main choice).
    /// </summary>
    public static MenuChoice Submenu(string label, IReadOnlyList<MenuChoice?> choices, Action? onClick = null) =>
        new(label, onClick ?? (() => { }), IsEnabled: choices.Any(choice => choice is not null), Choices: choices, HeaderRuns: onClick is not null);
}

/// <summary>
/// Right-click menus (the HTML app's <c>showMenu</c>), drawn by the ContextMenu style in Styles/Controls.xaml. A null
/// item is left out, and <see cref="Line"/> draws a line between groups.
/// </summary>
public static class Menus
{
    /// <summary>A line between two groups of items.</summary>
    public static readonly MenuChoice Line = new("-", () => { });

    /// <summary>
    /// A heading at the top of a menu, naming what it is for (#ctx .hd), such as the weapon right-clicked: small, dim,
    /// and not an item to choose.
    /// </summary>
    public static MenuChoice Heading(string text) => new(text, () => { }, IsEnabled: false, IsHeading: true);

    /// <summary>Opens a menu where the mouse is, and gives it back.</summary>
    /// <param name="owner">The element right-clicked.</param>
    /// <param name="items">The items, in order.</param>
    public static ContextMenu Show(FrameworkElement owner, IEnumerable<MenuChoice?> items)
    {
        ContextMenu menu = Build(items);
        menu.PlacementTarget = owner;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
        last = menu;
        return menu;
    }

    /// <summary>Opens a menu 2 pixels under a button, such as a ▾, and gives it back.</summary>
    public static ContextMenu ShowBelow(FrameworkElement button, IEnumerable<MenuChoice?> items)
    {
        ContextMenu menu = Build(items);
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.VerticalOffset = 2;
        menu.IsOpen = true;
        last = menu;
        return menu;
    }

    /// <summary>Opens a menu just above a button, as a menu at the foot of a list opens.</summary>
    public static void ShowAbove(FrameworkElement button, IEnumerable<MenuChoice?> items)
    {
        ContextMenu menu = Build(items);
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.VerticalOffset = -2;
        menu.IsOpen = true;
        last = menu;
    }

    /// <summary>The menu opened last.</summary>
    private static ContextMenu? last;

    /// <summary>Whether a menu opened here is open.</summary>
    public static bool IsOpen => last?.IsOpen == true;

    /// <summary>Closes the menu opened here, if it is open (the tutorial, going to a step outside it).</summary>
    public static void CloseOpen()
    {
        if (last is { IsOpen: true } menu) menu.IsOpen = false;
    }

    /// <summary>An item of the open menu by its text, for the tutorial to point at; null when no menu is open or none has it.
    /// An item in a submenu that is shut gives the submenu's own item, to open first.</summary>
    public static MenuItem? OpenItem(string label) => last is { IsOpen: true } menu ? Find(menu.Items, label) : null;

    private static MenuItem? Find(ItemCollection items, string label)
    {
        foreach (MenuItem item in items.OfType<MenuItem>())
        {
            if (AutomationProperties.GetName(item) == label) return item;
            if (item.HasItems && Find(item.Items, label) is { } inner) return item.IsSubmenuOpen ? inner : item;
        }
        return null;
    }

    /// <summary>
    /// Every right-click menu of the app goes as the wheel is turned, and what is under the mouse scrolls: an open menu keeps
    /// the mouse to itself, so the list under it could not be scrolled until the menu was closed. Called once, as the app
    /// starts.
    /// </summary>
    public static void GoWhenScrolled() =>
        EventManager.RegisterClassHandler(typeof(ContextMenu), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler((sender, e) =>
        {
            var menu = (ContextMenu)sender;
            // only a menu too long for the screen keeps the wheel, while the mouse is over it: it opens under the mouse, so
            // without a move the wheel is turned over the menu
            for (DependencyObject? part = e.OriginalSource as DependencyObject; part is not null && !ReferenceEquals(part, menu);
                 part = (part is Visual ? VisualTreeHelper.GetParent(part) : null) ?? LogicalTreeHelper.GetParent(part))
                if (part is ScrollViewer { ScrollableHeight: > 0 }) return;
            e.Handled = true;
            menu.IsOpen = false;
            if (menu.PlacementTarget is not UIElement target || PresentationSource.FromVisual(target)?.RootVisual is not UIElement root
                || root.InputHitTest(Mouse.GetPosition(root)) is not UIElement under) return;
            foreach (RoutedEvent wheel in new[] { UIElement.PreviewMouseWheelEvent, UIElement.MouseWheelEvent })
            {
                var again = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = wheel };
                under.RaiseEvent(again);
                if (again.Handled) return;
            }
        }));

    /// <summary>Makes a menu without opening it.</summary>
    public static ContextMenu Build(IEnumerable<MenuChoice?> items)
    {
        var menu = new ContextMenu();
        AddItems(menu.Items, items);
        return menu;
    }

    /// <summary>Adds the items to a menu, or to an item's own menu.</summary>
    private static void AddItems(ItemCollection into, IEnumerable<MenuChoice?> items)
    {
        foreach (MenuChoice item in items.OfType<MenuChoice>())
        {
            if (ReferenceEquals(item, Line)) { into.Add(new Separator()); continue; }
            if (item.IsHeading) { into.Add(HeadingItem(item.Label)); continue; }
            var entry = new MenuItem { Header = HeaderOf(item), IsEnabled = item.IsEnabled, InputGestureText = Text.KeyNames.Of(item.Key) };
            AutomationProperties.SetName(entry, item.Label);
            if (item.Tip != "") entry.ToolTip = item.Tip;
            // a dim item's tip says why it is dim, such as which file to add first
            ToolTipService.SetShowOnDisabled(entry, true);
            if (item.Choices is not null)
            {
                AddItems(entry.Items, item.Choices);
                if (item.HeaderRuns) RunOnHeaderClick(entry, item.Run);
            }
            else entry.Click += (_, _) => item.Run();
            into.Add(entry);
        }
    }

    /// <summary>
    /// Makes a click on an item with a menu of its own (or Enter on it) do <paramref name="run"/> and close the menu;
    /// clicks inside its own menu and hovering, which opens that menu, are left as they are.
    /// </summary>
    private static void RunOnHeaderClick(MenuItem entry, Action run)
    {
        void Run()
        {
            DependencyObject? at = entry;
            while (at is not null and not ContextMenu) at = LogicalTreeHelper.GetParent(at) ?? System.Windows.Media.VisualTreeHelper.GetParent(at);
            if (at is ContextMenu menu) menu.IsOpen = false;
            run();
        }
        entry.PreviewMouseLeftButtonUp += (_, e) =>
        {
            // only the item's own line, not an item of its menu
            if (OwnerOf(e.OriginalSource as DependencyObject) != entry) return;
            e.Handled = true;
            Run();
        };
        entry.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.OriginalSource != entry) return;
            e.Handled = true;
            Run();
        };
    }

    /// <summary>The menu item a part of a menu belongs to (the nearest one above it); null for none.</summary>
    private static MenuItem? OwnerOf(DependencyObject? part)
    {
        while (part is not null and not MenuItem)
            part = part is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part);
        return part as MenuItem;
    }

    /// <summary>
    /// A heading's line: 11 pixels, dim; the mouse and the keys pass over it. A heading too long for the menu wraps onto
    /// another line rather than being cut: a tooltip could not show it, as the mouse passes over the line.
    /// </summary>
    private static MenuItem HeadingItem(string text)
    {
        var heading = new TextBlock { Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = HeadingWidest };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return new MenuItem { Header = heading, Focusable = false, IsHitTestVisible = false };
    }

    /// <summary>The widest a heading's line is let make its menu; longer, it wraps.</summary>
    private const double HeadingWidest = 360;

    /// <summary>An item's text, after its symbol when it has one (18 pixels wide, in its colour, as in the rule list).</summary>
    private static object HeaderOf(MenuChoice item)
    {
        if (item.Symbol == "") return item.Label;
        FrameworkElement symbol = FolderGlyph.For(item.Symbol, item.SymbolColour, 18);
        symbol.Margin = new Thickness(0, 0, 6, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { symbol, new TextBlock { Text = item.Label } } };
    }
}
