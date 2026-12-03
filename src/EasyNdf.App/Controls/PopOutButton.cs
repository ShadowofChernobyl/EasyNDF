using System.Windows;
using System.Windows.Controls;

namespace EasyNdf.App.Controls;

/// <summary>
/// The four-corners button that opens a text in its own popup (beside a row's Value, above a rule's text box). Drawn as
/// lines, as the file filter's funnel is, so it stays sharp at any size and in any font (a font's ⤢ came out blurred).
/// </summary>
public static class PopOutButton
{
    public static Button Make(string tip, Action open)
    {
        var corners = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse("M 1,4 V 1 H 4 M 8,1 H 11 V 4 M 11,8 V 11 H 8 M 4,11 H 1 V 8"),
            StrokeThickness = 1.2, Width = 12, Height = 12,
            StrokeLineJoin = System.Windows.Media.PenLineJoin.Round,
            StrokeStartLineCap = System.Windows.Media.PenLineCap.Square, StrokeEndLineCap = System.Windows.Media.PenLineCap.Square,
        };
        var button = new Button { Content = corners, ToolTip = tip, Padding = new Thickness(6, 0, 6, 0) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
        corners.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => open();
        return button;
    }
}
