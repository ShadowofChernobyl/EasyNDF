using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// The Armory's Change 3D Model window: a unit's own model, or one of the user's own for it (see
/// <see cref="OwnModel"/>), chosen in the 3D Model panel. Done keeps the choice as the unit's, written as rules in the
/// Mods tab; Cancel closes without keeping it.
/// </summary>
public partial class OwnModelWindow : UserControl
{
    private Func<OwnModel?, bool> done = _ => true;
    private Func<byte[], string, string> keep = (_, name) => name;
    private string descriptor = "";

    public OwnModelWindow()
    {
        InitializeComponent();
        // Done and Cancel under the game units, and what went wrong under the checks
        FootHolder.Children.Clear();
        Panel.FootLeft = HintText;
        Panel.FootRight = FootButtons;
        Panel.PreviewMouseDown += (_, _) => Touched();
        Panel.PreviewKeyDown += (_, _) => Touched();
        Panel.PreviewDrop += (_, _) => Touched();
        // a squad's list of soldier models has a narrower view: the window fits it
        Panel.SquadModeChanged += FitSize;
    }

    /// <summary>Opens the window for a unit.</summary>
    /// <param name="unit">The unit changed, as the Armory shows it.</param>
    /// <param name="copied">The unit whose look it has (itself, or for a unit the mod adds, the unit it is made from): its model's parts are the ones a file must have.</param>
    /// <param name="source">Where its model is read from.</param>
    /// <param name="current">The model of the user's own it has; null for its own.</param>
    /// <param name="keepFile">Keeps a model's file with the app's pictures, under a name; returns where.</param>
    /// <param name="onDone">Gives the unit the model chosen (null for the copied unit's own); false when it could not be kept, which keeps the window open.</param>
    /// <param name="gameUnits">The game's units, whose models the unit can take.</param>
    /// <param name="held">A squad's soldiers' weapons, for its 3D view; null for none.</param>
    /// <param name="ownLists">The squads the mods make with soldier models of their own, by descriptor, for Game Units.</param>
    public void Open(Unit unit, Unit copied, UnitSource source, OwnModel? current, Func<byte[], string, string> keepFile, Func<OwnModel?, bool> onDone, IReadOnlyList<Unit> gameUnits,
        IReadOnlyList<Models.ModelViewer.HeldWeapon>? held = null, IReadOnlyDictionary<string, EasyNdf.Data.Models.SquadModelList>? ownLists = null)
    {
        isFullSize = false;
        Models.ModelRenderer.Warm();
        descriptor = unit.Descriptor;
        keep = keepFile;
        done = onDone;
        HintText.Text = "";
        Visibility = Visibility.Visible;
        FitSize();
        Panel.Descriptor = unit.Descriptor;
        Panel.AwaitsName = false;
        Panel.Held = held;
        Panel.OwnLists = ownLists;
        touched = false;
        Panel.Open(copied, source, current, gameUnits, unit.Name);
        Dispatcher.BeginInvoke(() => Box.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Done waits for a choice that can be used; the checks say why one cannot, so the foot says only what went wrong keeping one.</summary>
    private void PanelChanged()
    {
        HintText.Text = "";
        DoneButton.IsEnabled = !Panel.Blocks;
    }

    /// <summary>
    /// Whether the user did anything in the panel since it opened (a click, a key, a file dropped). Done with nothing
    /// done closes the window and writes nothing: it wrote a new copy of the model's files each time.
    /// </summary>
    private bool touched;

    /// <summary>The choice when the user first did something in the panel, to tell whether it changed since (<see cref="CloseAsking"/>).</summary>
    private string firstChoice = "";

    /// <summary>The user did something in the panel: the choice as it was is kept the first time, before it changes.</summary>
    private void Touched()
    {
        if (!touched) firstChoice = Panel.ChoiceKey;
        touched = true;
    }

    /// <summary>Whether the choice was changed since the window opened, so closing without Done would drop it.</summary>
    private bool Changed => touched && Panel.ChoiceKey != firstChoice;

    /// <summary>True while "Discard your changes?" is asked, so a second click outside does not ask again.</summary>
    private bool askingToClose;

    /// <summary>
    /// Closes the window by Escape or a click outside it: once the choice was changed (a squad's models moved, added
    /// or taken off; another model chosen) it asks first, as New Unit does, since a stray click would drop it.
    /// </summary>
    private async Task CloseAsking()
    {
        if (askingToClose || !IsOpen) return;
        if (Changed)
        {
            askingToClose = true;
            try
            {
                if (!await MainView.Of(this).Messages.Confirm(Texts.Get("Rules.DiscardChanges"), Texts.Get("Rules.Discard"), DialogIcon.Warning)) return;
            }
            finally { askingToClose = false; }
        }
        Close();
    }

    /// <summary>True while Done asks about a missing part, so a second click does not ask again.</summary>
    private bool askingDone;

    private async void DoneClicked(object sender, RoutedEventArgs e)
    {
        if (!DoneButton.IsEnabled || askingDone) return;
        if (!touched)
        {
            Close();
            return;
        }
        // WARNO closes while it starts on a model without them: said in red, Cancel goes back to fix it
        if (Panel.UsesOwn && Panel.MissingParts is { Count: > 0 } missing)
        {
            askingDone = true;
            bool anyway;
            try
            {
                anyway = (await MainView.Of(this).Messages.Ask(Texts.Get("Units.OwnModel.MissingPoint.Ask", ("name", string.Join(", ", missing))), new DialogOptions
                {
                    Icon = DialogIcon.Error,
                    Title = Texts.Get("Units.OwnModel.MissingPoint.Title"),
                    Ok = Texts.Get("Units.OwnModel.MissingPoint.Anyway"),
                    CancelIsDefault = true,
                })).Choice == DialogChoice.Ok;
            }
            finally { askingDone = false; }
            if (!anyway || !IsOpen) return;
        }
        OwnModel? chosen;
        // the files kept now go again if the change is refused: each try would otherwise leave another copy behind
        var keptNow = new List<string>();
        try
        {
            chosen = Panel.UsesOwn ? Panel.Keep(descriptor, (bytes, name) =>
            {
                string kept = keep(bytes, name);
                keptNow.Add(kept);
                return kept;
            }) : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            HintText.Text = Texts.Get("Units.OwnModel.NotKept", ("problem", problem.Message));
            HintText.ToolTip = HintText.Text;
            DeleteKept(keptNow);
            return;
        }
        if (done(chosen)) Close();
        else DeleteKept(keptNow);
    }

    /// <summary>Deletes the model files kept for a change that was not made after all.</summary>
    private static void DeleteKept(List<string> files)
    {
        foreach (string file in files)
        {
            try { File.Delete(file); }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Whether the window is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    private void CancelClicked(object sender, RoutedEventArgs e) => Close();

    private void Close()
    {
        Visibility = Visibility.Collapsed;
        Panel.Close();
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        // Undo and Redo take back the window's own changes to a squad's list; the app under it keeps its Undo (it takes
        // none while the window is open)
        ModifierKeys keys = Keyboard.Modifiers;
        if (keys.HasFlag(ModifierKeys.Control) && !keys.HasFlag(ModifierKeys.Alt) && e.Key is Key.Z or Key.Y)
        {
            e.Handled = true;
            Panel.UndoSquad(redo: e.Key == Key.Y || keys.HasFlag(ModifierKeys.Shift));
            return;
        }
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        _ = CloseAsking();
    }

    private void BackdropPressed(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Backdrop)) _ = CloseAsking();
    }

    private void BoxPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void BackdropResized(object sender, SizeChangedEventArgs e) => FitSize();

    /// <summary>Whether the window fills the app's window, chosen with its full-size button; never kept, so it always opens at its usual size.</summary>
    private bool isFullSize;

    private void FullSizeClicked(object sender, RoutedEventArgs e)
    {
        isFullSize = !isFullSize;
        FitSize();
    }

    /// <summary>2080 wide and the panel 880 high (a squad's list: 1443 by 820), or as much as a smaller window has.</summary>
    private void FitSize()
    {
        if (Backdrop.ActualWidth <= 0) return;
        FullSizeButton.Content = isFullSize ? "\uE923" : "\uE922";
        FullSizeButton.ToolTip = Texts.Get(isFullSize ? "Main.Restore.Tip" : "Main.Maximize.Tip");
        System.Windows.Automation.AutomationProperties.SetName(FullSizeButton, (string)FullSizeButton.ToolTip);
        if (isFullSize)
        {
            // as large as the app's window: the panel takes all the height the title and foot leave
            Box.Width = Backdrop.ActualWidth;
            Box.MaxHeight = Backdrop.ActualHeight;
            Panel.Height = Math.Max(200, Backdrop.ActualHeight - 70);
            return;
        }
        Box.Width = Math.Min(Panel.IsSquad ? 1443 : 2080, Backdrop.ActualWidth * 0.96);
        Box.MaxHeight = Backdrop.ActualHeight * 0.96;
        Panel.Height = Math.Max(200, Math.Min(Panel.IsSquad ? 820 : 880, Backdrop.ActualHeight * 0.96 - 70));
    }
}
