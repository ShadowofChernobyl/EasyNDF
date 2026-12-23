using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// A type's activation-point costs on a line under its heading in a division's unit list: a button for each card,
/// showing what that card costs, then a dashed + to add a card. The cards stay on one line, which scrolls sideways when
/// a freedom deck's dozens of them do not fit; the + stays in view at its end. Clicking a card's button opens a small pop-up under it to choose its cost,
/// or to take the card away. The wheel never changes a cost, so scrolling the list cannot change one by accident.
/// </summary>
public static class CostButtons
{
    /// <summary>The highest cost the pop-up offers, unless a card already costs more.</summary>
    private const int HighestOffered = 4;

    /// <summary>The buttons for one type's costs.</summary>
    /// <param name="factory">The type's code: "Tanks".</param>
    /// <param name="costs">What each card of the type costs, the first card's first.</param>
    /// <param name="editing">What changes the division's costs, saved in the open mod.</param>
    public static FrameworkElement Build(string factory, IReadOnlyList<int> costs, IDivisionEditing editing)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        // costs the Armory cannot change for this division (shared with others, say) are shown, switched off with the reason
        string? whyOff = editing.WhyDetailCannotChange(Data.Divisions.DivisionDetail.Costs);
        for (int card = 0; card < costs.Count; card++)
        {
            int chosen = card;
            Button button = CostButton(costs[card]);
            button.Margin = new Thickness(0, 0, 2, 2);
            button.ToolTip = Texts.Get("Divisions.Cost.Tip", ("card", Texts.Number(card + 1)), ("cost", Texts.Number(costs[card])));
            MarkIfChanged(button, factory, card);
            button.Click += (_, _) => OpenChoice(button, factory, chosen, costs[chosen], editing);
            SwitchOff(button, whyOff);
            row.Children.Add(button);
        }
        var add = new Button { Style = (Style)Application.Current.FindResource("DashedButton"), Content = "+", Padding = new Thickness(0), Width = 20, Height = 20, MinWidth = 20, MinHeight = 20, FontSize = 12.5, Margin = new Thickness(0, 0, 2, 2) };
        add.ToolTip = Texts.Get("Divisions.Pane.AddSlot.Tip");
        System.Windows.Automation.AutomationProperties.SetName(add, (string)add.ToolTip);
        add.Click += (_, _) => editing.AddCost(factory);
        SwitchOff(add, whyOff);
        add.VerticalAlignment = VerticalAlignment.Top;
        // one line that scrolls sideways, with its scrollbar under it only when the cards do not fit
        var scroller = new ScrollViewer
        {
            Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, HorizontalAlignment = HorizontalAlignment.Left,
        };
        // the wheel over the line scrolls the unit list as anywhere else on it: the line itself has nothing to scroll up or down
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (e.Handled || scroller.Parent is not UIElement around) return;
            e.Handled = true;
            around.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = scroller });
        };
        DockPanel.SetDock(add, Dock.Right);
        return new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Left, Children = { add, scroller } };
    }

    /// <summary>A button switched off with the reason as its tooltip; left as it is when there is none.</summary>
    private static void SwitchOff(Button button, string? why)
    {
        if (why is null) return;
        button.IsEnabled = false;
        OffReason.SetText(button, why);
    }

    /// <summary>
    /// A card's cost the open mod changed, or a card it adds: its tooltip says what changed it (see
    /// <see cref="DivisionMarks"/>). Unlike other changed values, it keeps its colour and has no "*": the
    /// colours tell the costs apart, and a row of marked costs looked out of place.
    /// </summary>
    private static void MarkIfChanged(Button button, string factory, int card)
    {
        string CostOf(Data.Divisions.Division division) =>
            division.Costs.TryGetValue(factory, out IReadOnlyList<int>? costs) && card < costs.Count ? Texts.Number(costs[card]) : "";
        if (DivisionMarks.TipIfChanged(["Costs:" + factory], CostOf) is string tip) button.ToolTip = tip;
    }

    /// <summary>A cost in its sunken box, coloured by how dear it is.</summary>
    private static Button CostButton(int cost)
    {
        var button = new Button { Style = (Style)Application.Current.FindResource("CostButton"), Content = Texts.Number(cost) };
        button.SetResourceReference(Control.ForegroundProperty, CostColour(cost));
        return button;
    }

    /// <summary>The theme colour a cost is drawn in: 1 as fine, 2 as caution, 3 and more as dear.</summary>
    public static string CostColour(int cost) => cost <= 1 ? "ok" : cost == 2 ? "caution" : "warn";

    /// <summary>
    /// The pop-up under a card's button: which type and card, the costs to choose from with the current one outlined, and
    /// Remove. A choice, Esc or a click elsewhere closes it.
    /// </summary>
    private static void OpenChoice(Button owner, string factory, int card, int current, IDivisionEditing editing)
    {
        var popup = new Popup { PlacementTarget = owner, Placement = PlacementMode.Bottom, VerticalOffset = 2, StaysOpen = false, AllowsTransparency = true };
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        Button? currentButton = null;
        // a card that already costs more than is offered keeps its cost among the choices
        int highest = Math.Max(HighestOffered, current);
        for (int cost = 1; cost <= highest; cost++)
        {
            int picked = cost;
            Button choice = CostButton(cost);
            choice.Click += (_, _) =>
            {
                popup.IsOpen = false;
                if (picked != current) editing.ChangeCost(factory, card, picked);
            };
            // the current cost outlined in the accent colour
            var holder = new Border { Child = choice, Margin = new Thickness(0, 0, 3, 0), BorderThickness = new Thickness(1) };
            if (cost == current)
            {
                holder.SetResourceReference(Border.BorderBrushProperty, "accent");
                currentButton = choice;
            }
            choices.Children.Add(holder);
        }
        var remove = new Button { Content = Texts.Get("Divisions.Cost.Remove"), Margin = new Thickness(6, 0, 0, 0), ToolTip = Texts.Get("Divisions.Cost.Remove.Tip") };
        remove.Click += (_, _) =>
        {
            popup.IsOpen = false;
            editing.RemoveCost(factory, card);
        };
        choices.Children.Add(remove);
        var title = new TextBlock { Text = Texts.Get("Divisions.Cost.Title", ("type", UnitNames.Factory(factory)), ("card", Texts.Number(card + 1))), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 5) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var box = new Bevel { Child = new StackPanel { Children = { title, choices } }, Padding = new Thickness(8, 6, 8, 7) };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                popup.IsOpen = false;
                return;
            }
            // number keys: 1 to 4 (or to the card's own higher cost) pick that cost, the one after the highest shown removes it
            if (Keyboard.Modifiers != ModifierKeys.None || DigitOf(e.Key) is not int digit) return;
            if (digit >= 1 && digit <= highest)
            {
                e.Handled = true;
                popup.IsOpen = false;
                if (digit != current) editing.ChangeCost(factory, card, digit);
            }
            else if (digit == highest + 1)
            {
                e.Handled = true;
                popup.IsOpen = false;
                editing.RemoveCost(factory, card);
            }
        };
        popup.Child = box;
        // the keyboard goes to the current cost, so Esc works at once
        popup.Opened += (_, _) => currentButton?.Focus();
        popup.IsOpen = true;
    }

    /// <summary>The number a key types, from the row above the letters or the number pad; null for any other key.</summary>
    private static int? DigitOf(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => key - Key.D0,
        >= Key.NumPad0 and <= Key.NumPad9 => key - Key.NumPad0,
        _ => null,
    };
}
