using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using EasyNdf.App.Text;

namespace EasyNdf.App.Units;

/// <summary>
/// The small ⟳ button beside a Source list: reads the source again, as after a game update or a mod changed outside
/// the app, without restarting or choosing another source and back. Every tab showing the source follows
/// (<see cref="SourceSelection.Refresh"/>). The arrow is drawn as lines, as the file filter's funnel is, so it stays
/// sharp at any size and in any font.
/// </summary>
public sealed class SourceRefreshButton : Button
{
    /// <summary>Makes the button as tall as the Source list beside it, whatever its row gives.</summary>
    public void MatchHeightOf(FrameworkElement list)
    {
        VerticalAlignment = VerticalAlignment.Center;
        SetBinding(HeightProperty, new System.Windows.Data.Binding(nameof(ActualHeight)) { Source = list });
    }

    /// <summary>The sources it reads again; set with the Source list's.</summary>
    public SourceSelection? Selection { get; set; }

    /// <summary>Builds the button.</summary>
    public SourceRefreshButton()
    {
        SetResourceReference(StyleProperty, "IconButton");
        // an arc of three quarters of a circle, with an arrowhead at its end
        var arrow = new Path
        {
            Data = Geometry.Parse("M 10.2,3.6 A 4.6,4.6 0 1 0 10.6,8.2 M 10.4,0.8 V 3.9 H 7.3"),
            StrokeThickness = 1.2, Width = 12, Height = 12,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square,
        };
        arrow.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
        Content = arrow;
        Padding = new Thickness(6, 0, 6, 0);
        Margin = new Thickness(4, 0, 0, 0);
        ShowTexts();
        Texts.LanguageChanged += ShowTexts;
        Click += (_, _) => Selection?.Refresh();
    }

    private void ShowTexts()
    {
        ToolTip = Texts.Get("Units.SourceRefresh.Tip");
        System.Windows.Automation.AutomationProperties.SetName(this, Texts.Get("Units.SourceRefresh.Tip"));
    }
}
