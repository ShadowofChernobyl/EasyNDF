using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>A line of a <see cref="ListPopup"/>.</summary>
/// <param name="Name">What it is about: a unit's or a file's name; the whole line for one with no <paramref name="What"/>.</param>
/// <param name="Kind">Its kind, dim: "Weapon"; without one, <paramref name="What"/> takes its place too.</param>
/// <param name="What">What there is to know of it.</param>
/// <param name="IsBad">Whether that is drawn in red.</param>
/// <param name="End">What follows it, drawn whole when there is no room for all of it: "place 1 → 2".</param>
/// <param name="Open">What a click on the line opens, once the popup has closed; null for a line that only tells.</param>
public sealed record PopupLine(string Name, string Kind = "", string What = "", bool IsBad = false, Action? Open = null, string End = "")
{
    /// <summary>The line's tooltip; null where each of its texts has its own.</summary>
    public string? Tip { get; init; }
}

/// <summary>
/// The app's popup for a list of things to know: an icon, a short heading, one line of words, the list, and Close. A click
/// on a line that opens something closes the popup and opens it.
/// </summary>
internal static class ListPopup
{
    /// <summary>The most lines drawn; what is left is counted under them.</summary>
    private const int MostLines = 200;

    public static async Task Show(MessageOverlay messages, DialogIcon icon, string title, string text, IReadOnlyList<PopupLine> lines)
    {
        Action? open = null;
        Bevel? list = lines.Count == 0 ? null : List(lines, clicked =>
        {
            open = clicked;
            messages.Close(DialogChoice.Ok);
        });
        await messages.Ask(text, new DialogOptions { Icon = icon, Title = title, Extra = list, InfoOnly = true, Ok = Texts.Get("Files.Run.RemovedNames.Close") });
        open?.Invoke();
    }

    /// <summary>The lines in their sunken box, which scrolls, for a popup with other buttons than Close.</summary>
    /// <param name="clicked">Given what a line clicked opens.</param>
    /// <param name="nameWidth">The room for the lines' names.</param>
    public static Bevel List(IReadOnlyList<PopupLine> lines, Action<Action> clicked, double nameWidth = 190)
    {
        var rows = new StackPanel();
        foreach (PopupLine line in lines.Take(MostLines)) rows.Children.Add(Row(line, line == lines[^1], clicked, nameWidth));
        if (lines.Count > MostLines) rows.Children.Add(Row(new PopupLine(Texts.Get("Files.Run.DeckNames.More", ("count", Texts.Number(lines.Count - MostLines)))), true, clicked, nameWidth));
        var well = new Bevel { Child = new ScrollViewer { Content = rows, MaxHeight = 312, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }, Margin = new Thickness(0, 0, 0, 10) };
        well.SetResourceReference(Bevel.TopLeftProperty, "lo");
        well.SetResourceReference(Bevel.BottomRightProperty, "hi");
        well.SetResourceReference(Bevel.BackgroundProperty, "well");
        return well;
    }

    private static Border Row(PopupLine line, bool isLast, Action<Action> clicked, double nameWidth)
    {
        var cells = new Grid { VerticalAlignment = VerticalAlignment.Center };
        if (line.What == "" && line.Kind == "") cells.Children.Add(Cell(line.Name, line.IsBad ? "warn" : "ink", wraps: true));
        else
        {
            foreach (GridLength width in new[] { new GridLength(nameWidth), new GridLength(line.Kind == "" ? 0 : 110), new GridLength(1, GridUnitType.Star) }) cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            string color = line.IsBad ? "warn" : "ink";
            FrameworkElement[] made = [Cell(line.Name, "ink"), Cell(line.Kind, "muted"), line.End == "" ? Cell(line.What, color) : WithEnd(Cell(line.What, color), Cell(line.End, color))];
            for (int at = 0; at < made.Length; at++)
            {
                Grid.SetColumn(made[at], at);
                cells.Children.Add(made[at]);
            }
        }
        var row = new Border { Child = cells, MinHeight = 26, Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(0, 0, 0, isLast ? 0 : 1), Background = Brushes.Transparent };
        row.SetResourceReference(Border.BorderBrushProperty, "line");
        if (line.Tip is string tip)
        {
            row.ToolTip = tip;
            foreach (TextBlock cell in cells.Children.OfType<TextBlock>()) cell.ToolTip = null;
        }
        if (line.Open is not Action open) return row;
        row.Cursor = Cursors.Hand;
        row.Focusable = true;
        row.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "KeyboardFocusOutline");
        System.Windows.Automation.AutomationProperties.SetName(row, string.Join(", ", new[] { line.Name, line.Kind, line.What, line.End }.Where(part => part != "")));
        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "sel");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; clicked(open); };
        row.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            clicked(open);
        };
        return row;
    }

    /// <summary>A text and what follows it: the text is cut short when they don't both fit.</summary>
    private static Grid WithEnd(TextBlock text, TextBlock end)
    {
        var both = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, HorizontalAlignment = HorizontalAlignment.Left };
        end.TextTrimming = TextTrimming.None;
        Grid.SetColumn(end, 1);
        both.Children.Add(text);
        both.Children.Add(end);
        return both;
    }

    private static TextBlock Cell(string text, string color, bool wraps = false)
    {
        var cell = new TextBlock { Text = text, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (wraps) cell.TextWrapping = TextWrapping.Wrap;
        else
        {
            cell.TextTrimming = TextTrimming.CharacterEllipsis;
            cell.ToolTip = text == "" ? null : text;
        }
        cell.SetResourceReference(TextBlock.ForegroundProperty, color);
        return cell;
    }
}
