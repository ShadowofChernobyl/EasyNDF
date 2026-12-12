using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Controls;
using EasyNdf.App.Text;
using EasyNdf.App.Units;

namespace EasyNdf.App.Files;

/// <summary>
/// The Source bar at the top of the Files tab: a raised strip with the game or mod the app works with (the same Source
/// list as on the Units tab, so choosing here chooses there), Add Its Files beside it, its folder, and how many of its
/// files the list holds.
/// </summary>
public sealed class SourceBar : Bevel
{
    // a set width: a dropdown otherwise grows to its widest item, and a mod's long name stretched it across the bar
    private readonly SourceChoice list = new() { Width = 260, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
    private readonly TextBlock path = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock listedCount = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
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
        listedCount.SetResourceReference(TextBlock.ForegroundProperty, "ok");
        addButton.Click += (_, _) => AddFilesRequested?.Invoke();

        // Add Its Files right beside the list it adds from, the folder after it
        addButton.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(listedCount, Dock.Right);
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(list, Dock.Left);
        DockPanel.SetDock(refresh, Dock.Left);
        refresh.MatchHeightOf(list);
        DockPanel.SetDock(addButton, Dock.Left);
        Child = new DockPanel { Children = { listedCount, label, list, refresh, addButton, path } };
        ShowTexts();
        Texts.LanguageChanged += ShowTexts;
    }

    /// <summary>The bar's own words, in the language in use.</summary>
    private void ShowTexts()
    {
        label.Text = Texts.Get("Files.Source");
        addButton.Content = Texts.Get("Files.Source.AddItsFiles");
        addButton.ToolTip = Texts.Get("Files.Source.AddItsFiles.Tip");
        ShowChosen();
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

    /// <summary>"✓ 17 of its files listed": how many files of the source the list holds; nothing for none.</summary>
    public void ShowListedCount(int count) => listedCount.Text = count > 0 ? Texts.CountWide("Files.Source.Listed", count) : "";
}
