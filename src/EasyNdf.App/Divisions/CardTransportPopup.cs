using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.App.Units;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Divisions;

/// <summary>
/// The pop-up for a battlegroup card's transport, opened from the transport button on its tile: the transports the
/// division gives the card's unit as Add a Card lists them (<see cref="TransportChoice"/>), the card's own marked, laid
/// out as the Transports pop-up of a division's unit (<see cref="DivisionTransportPopup"/>). Done, Enter or a
/// double-click keeps the choice; Cancel, Esc or a click outside leaves the card as it is.
/// </summary>
public static class CardTransportPopup
{
    /// <summary>The pop-up's width, and the most its list grows to before it scrolls, as the Transports pop-up's.</summary>
    private const double Width = 419, ListHeight = 495;

    /// <summary>Opens the pop-up from a card's transport button.</summary>
    /// <param name="button">The button clicked.</param>
    /// <param name="unit">The card's unit.</param>
    /// <param name="divisionName">The division's name, for the pop-up's second line.</param>
    /// <param name="rule">How the division has the unit: its transports, and whether it can go without one.</param>
    /// <param name="transport">The card's transport; null for none.</param>
    /// <param name="units">The source's units by descriptor.</param>
    /// <param name="isFirstSide">Whether a unit is on the game's first side, for its nation's mark.</param>
    /// <param name="keep">Gives the card another transport, or none.</param>
    public static void Open(FrameworkElement button, Unit unit, string divisionName, DivisionUnit rule, string? transport,
        IReadOnlyDictionary<string, Unit> units, Func<Unit, bool> isFirstSide, Action<string?> keep)
    {
        FloatingPanel floating = MainView.Of(button).Floating;
        var choice = new TransportChoice(rule, transport, units, isFirstSide, [], listHeight: ListHeight);
        void Keep()
        {
            floating.Close();
            if (choice.Chosen != transport) keep(choice.Chosen);
        }
        choice.DoubleClicked += Keep;

        var title = new TextBlock { Text = Texts.Get("Divisions.Battlegroup.AddCard.Transport"), FontWeight = FontWeights.Bold };
        var sub = new TextBlock { Text = unit.Name + " · " + divisionName, FontSize = 11, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        var parts = new StackPanel { Children = { title, sub, choice.SearchBox, choice.Filters, choice.List } };
        if (choice.NoTransport is not null) parts.Children.Add(choice.NoTransport);
        var done = new Button { Content = Texts.Get("Divisions.Veterancy.Popup.Done") };
        done.Click += (_, _) => Keep();
        // Cancel at the right of Done: the pop-up closes, the card left as it is
        var cancel = new Button { Content = Texts.Get("Common.Cancel"), ToolTip = Texts.Get("Common.Cancel.Tip"), Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => floating.Close();
        parts.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { done, cancel } });

        var box = new Bevel { Child = parts, Padding = new Thickness(9, 7, 9, 8), Width = Width, Focusable = true, FocusVisualStyle = null };
        box.SetResourceReference(Bevel.TopLeftProperty, "hi");
        box.SetResourceReference(Bevel.BottomRightProperty, "lo");
        box.SetResourceReference(Bevel.BackgroundProperty, "panel");
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Escape or Key.Enter)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Keep();
            else floating.Close();
        };
        floating.ShowOverApp(box, floating.Close);
        // the keyboard goes to the search box, so typing finds a transport at once and Esc closes the pop-up
        box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => choice.SearchBox.Focus());
    }
}
