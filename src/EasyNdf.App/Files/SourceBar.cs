using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;

namespace EasyNdf.App.Files;

/// <summary>
/// The Source bar at the top of the Files tab: a raised strip with the game or mod the app works with (the same Source
/// list as on the Units tab, so choosing here chooses there), Add Its Files beside it, its folder, and how many of its
/// The Files tab's own buttons (<see cref="Tools"/>) sit at the bar's right; when they do not fit there beside a usable
/// folder, they go on one line of their own under it, never more.
/// </summary>
public sealed class SourceBar : Bevel
{
    // a set width: a dropdown otherwise grows to its widest item, and a mod's long name stretched it across the bar
    private readonly SourceChoice list = new() { Width = 260, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
    private readonly TextBlock path = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button addButton = new() { IsEnabled = false };
    private readonly TextBlock label = new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>⟳ beside the list: reads the source again.</summary>
    private readonly SourceRefreshButton refresh = new() { Margin = new Thickness(-4, 0, 8, 0) };

    /// <summary>Builds the bar; <see cref="Selection"/> gives it the sources.</summary>
    public SourceBar()
    {
        SetResourceReference(TopLeftProperty, "hi");
        SetResourceReference(BottomRightProperty, "lo");
        SetResourceReference(BackgroundProperty, "panel");
        Padding = new Thickness(8, 5, 8, 5);
        Margin = new Thickness(0, 0, 0, 8);

        label.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        path.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        addButton.Click += (_, _) => AddFilesRequested?.Invoke();

        // Add Its Files right beside the list it adds from, the folder after it
        addButton.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(list, Dock.Left);
        DockPanel.SetDock(refresh, Dock.Left);
        refresh.MatchHeightOf(list);
        DockPanel.SetDock(addButton, Dock.Left);
        row = new DockPanel { Children = { label, list, refresh, addButton, path } };
        DockPanel.SetDock(toolsLine, Dock.Right);
        Grid.SetRow(belowHost, 1);
        Child = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } }, Children = { row, belowHost } };
        // only the bar's width decides what shows, and what shows never changes that width: no back and forth
        SizeChanged += (_, e) => { if (e.WidthChanged) FitTools(); };
        ShowTexts();
        Texts.LanguageChanged += ShowTexts;
    }

    private readonly DockPanel row;

    /// <summary>The buttons, beside the folder or on the line under it.</summary>
    private readonly DockPanel toolsLine = new() { LastChildFill = false, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The line under the Source's parts, holding <see cref="toolsLine"/> when they do not fit beside them.</summary>
    private readonly ContentControl belowHost = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };

    /// <summary>The least room the folder keeps beside the buttons before they go under it.</summary>
    private const double LeastPathWidth = 120;

    /// <summary>
    /// How much wider the bar must be than the buttons need before they come back up beside the folder: a bar's width
    /// that moves a little with the line under it (a scroll bar showing) then never sends them back and forth.
    /// </summary>
    private const double ComeBackMargin = 40;

    private bool toolsBelow;

    /// <summary>The Files tab's buttons at the bar's right (Add Files…, Remove All and those between), in a panel.</summary>
    public Panel? Tools
    {
        get => tools;
        set
        {
            if (tools is not null) toolsLine.Children.Remove(tools);
            tools = value;
            if (tools is null) return;
            tools.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(tools, Dock.Left);
            toolsLine.Children.Insert(0, tools);
            toolsBelow = true;
            PutToolsBeside();
            FitTools();
        }
    }
    private Panel? tools;

    /// <summary>Puts the buttons beside the Source's parts when they fit there with room for the folder, else under them.</summary>
    private void FitTools()
    {
        if (tools is null || ActualWidth <= 0) return;
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double fixedParts = 0;
        foreach (FrameworkElement part in new FrameworkElement[] { label, list, refresh, addButton })
        {
            if (part.Visibility == Visibility.Collapsed) continue;
            part.Measure(infinite);
            fixedParts += part.DesiredSize.Width + part.Margin.Left + part.Margin.Right;
        }
        List<FrameworkElement> parts = [.. tools.Children.OfType<FrameworkElement>()];
        double gap = tools is SnappedRow snapped ? snapped.Gap : 0;
        var widths = new List<double>();
        foreach (FrameworkElement part in parts)
        {
            part.Measure(infinite);
            widths.Add(part.DesiredSize.Width + part.Margin.Left + part.Margin.Right);
        }
        double bar = ActualWidth - Padding.Left - Padding.Right - 2;
        double all = widths.Sum() + gap * (parts.Count - 1);
        // beside the folder while all of them fit there with room for it; under it otherwise. Only the bar's width and
        // the parts' own widths decide, never where the buttons are now (but for a margin before they come back up)
        double besideNeeds = fixedParts + 10 + all + LeastPathWidth;
        bool below = toolsBelow ? besideNeeds + ComeBackMargin > bar : besideNeeds > bar;
        if (below) PutToolsBelow(); else PutToolsBeside();
    }

    private void PutToolsBelow()
    {
        if (toolsBelow) return;
        toolsBelow = true;
        row.Children.Remove(toolsLine);
        toolsLine.Margin = new Thickness(0);
        belowHost.Content = toolsLine;
        belowHost.Visibility = Visibility.Visible;
    }

    private void PutToolsBeside()
    {
        if (!toolsBelow) return;
        toolsBelow = false;
        belowHost.Content = null;
        belowHost.Visibility = Visibility.Collapsed;
        toolsLine.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Insert(0, toolsLine);
    }

    /// <summary>The bar's own words, in the language in use.</summary>
    private void ShowTexts()
    {
        label.Text = Texts.Get("Files.Source");
        addButton.Content = Texts.Get("Files.Source.AddItsFiles");
        addButton.ToolTip = Texts.Get("Files.Source.AddItsFiles.Tip");
        ShowChosen();
        // the buttons' words are as long as the language makes them
        Dispatcher.BeginInvoke(FitTools, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>The list of sources, for the tutorial to outline.</summary>
    internal FrameworkElement SourceList => list;

    /// <summary>Add Its Files, for the tutorial to outline.</summary>
    internal Button AddItsFilesButton => addButton;

    /// <summary>Raised by Add Its Files.</summary>
    public event Action? AddFilesRequested;

    /// <summary>The sources the bar shows and chooses from: the main window's, shared with the other tabs.</summary>
    public SourceSelection? Selection
    {
        get => list.Selection;
        set
        {
            if (list.Selection is not null) list.Selection.Changed -= ShowChosen;
            list.Selection = value;
            refresh.Selection = value;
            if (value is not null) value.Changed += ShowChosen;
            ShowChosen();
        }
    }

    /// <summary>Whether Preview or Run export runs: Add Its Files then waits, as the Files tab's other buttons that add files do.</summary>
    public bool RunGoing
    {
        get => runGoing;
        set
        {
            runGoing = value;
            ShowChosen();
        }
    }
    private bool runGoing;

    /// <summary>
    /// Whether the source's files are listed as soon as it is chosen (the "Add the source's files" setting): Add Its
    /// Files is then not shown, as there is nothing left for it to add.
    /// </summary>
    public bool AddsFilesItself
    {
        get => addsFilesItself;
        set
        {
            addsFilesItself = value;
            addButton.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            FitTools();
        }
    }
    private bool addsFilesItself;

    /// <summary>The source's folder after the list; Add Its Files only once one is chosen, and not while a run goes.</summary>
    private void ShowChosen()
    {
        string? folder = list.Selection?.Chosen?.Folder;
        path.Text = folder ?? "";
        path.ToolTip = folder;
        addButton.IsEnabled = folder is not null && !runGoing;
        // why it is off, as its tooltip while it is
        OffReason.SetText(addButton, runGoing ? Texts.Get("Files.Off.Busy") : Texts.Get("Files.Source.Off.NoSource"));
    }

    /// <summary>Shows a source's name with a reading mark until it is chosen again (Reopen Last List); null to stop.</summary>
    public void ShowComing(string? name) => list.Coming = name;
}
