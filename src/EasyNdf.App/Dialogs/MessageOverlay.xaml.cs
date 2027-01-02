using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>
/// The message window: asks a question and gives back the answer (see <see cref="Ask"/>), or tells something (see
/// <see cref="Tell"/>). One question is open at a time.
/// </summary>
public partial class MessageOverlay : UserControl
{
    private TaskCompletionSource<DialogAnswer>? answer;

    /// <summary>Makes the window, hidden until it is asked something.</summary>
    public MessageOverlay()
    {
        InitializeComponent();
        // 36rem wide, or 92% of the app's width when the app is narrower than that; never taller than 92% of the app
        SizeChanged += (_, _) =>
        {
            Box.Width = Math.Min(576, ActualWidth * 0.92);
            Box.MaxHeight = Math.Max(120, ActualHeight * 0.92);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(StopButton.Visibility == Visibility.Visible ? DialogChoice.Stop : DialogChoice.Cancel); }
            // Enter in the text box answers OK
            else if (e.Key == Key.Enter && Input.IsKeyboardFocused)
            {
                e.Handled = true;
                if (OkButton.IsEnabled) Close(DialogChoice.Ok);
            }
        };
    }

    /// <summary>Whether a question is open.</summary>
    public bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>
    /// Shows a question, and gives back which button answered it. The first button has the keyboard focus, so Enter
    /// presses it and Escape cancels.
    /// </summary>
    public Task<DialogAnswer> Ask(string message, DialogOptions options)
    {
        // an action started with Shift held goes ahead without asking, as the user expects from many apps
        if (IsShiftSkip(options)) return Task.FromResult(new DialogAnswer(DialogChoice.Ok, false));
        ShowMessage(message);
        if (options.Then is { Length: > 0 } then)
        {
            MessageMore.Children.Add(new TextBlock { Text = then, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            MessageMore.Visibility = Visibility.Visible;
        }
        Message.ToolTip = options.MessageTip;
        TitleText.Text = options.Title ?? "";
        TitleText.Visibility = options.Title is null ? Visibility.Collapsed : Visibility.Visible;
        IconBox.Visibility = options.Icon == DialogIcon.None ? Visibility.Collapsed : Visibility.Visible;
        ErrorIcon.Visibility = options.Icon == DialogIcon.Error ? Visibility.Visible : Visibility.Collapsed;
        WarningIcon.Visibility = options.Icon == DialogIcon.Warning ? Visibility.Visible : Visibility.Collapsed;
        QuestionIcon.Visibility = options.Icon == DialogIcon.Question ? Visibility.Visible : Visibility.Collapsed;
        Extra.Content = options.Extra;
        Extra.Visibility = options.Extra is null ? Visibility.Collapsed : Visibility.Visible;
        UnderInput.Content = options.UnderInput;
        UnderInput.Visibility = options.UnderInput is null ? Visibility.Collapsed : Visibility.Visible;
        Input.Visibility = options.Input is null ? Visibility.Collapsed : Visibility.Visible;
        Input.Tag = options.Placeholder;
        needsInput = options.NeedsInput;
        Input.Text = options.Input ?? "";
        ShowOkButtonState();
        NoteText.Text = options.Note ?? "";
        NoteText.Visibility = options.Note is null ? Visibility.Collapsed : Visibility.Visible;
        // the note sits close under the box it explains
        Input.Margin = new Thickness(0, 0, 0, options.Note is null ? 10 : 4);
        Check.Content = options.CheckText;
        Check.IsChecked = false;
        Check.Visibility = options.CheckText is null ? Visibility.Collapsed : Visibility.Visible;
        OkButton.Content = options.Ok;
        AlternativeButton.Content = options.Alternative;
        AlternativeButton.Visibility = options.Alternative is null ? Visibility.Collapsed : Visibility.Visible;
        // the default button is drawn bold: the first one, or the middle or last one when it is the default
        bool cancelFirst = options.CancelIsDefault && !options.InfoOnly;
        bool alternativeFirst = !cancelFirst && options.AlternativeIsDefault && options.Alternative is not null;
        Button bold = cancelFirst ? CancelButton : alternativeFirst ? AlternativeButton : OkButton;
        // (the others cleared, not set to null, so they keep the app's own button look)
        foreach (Button button in new[] { OkButton, AlternativeButton, CancelButton })
            if (button != bold) button.ClearValue(StyleProperty);
        bold.Style = (Style)FindResource("GoButton");
        CancelButton.Content = options.Cancel;
        OkButton.ToolTip = options.OkTip ?? Texts.Get("Common.Message.Ok.Tip");
        AlternativeButton.ToolTip = options.AlternativeTip ?? Texts.Get("Common.Message.Alternative.Tip");
        CancelButton.ToolTip = options.CancelTip ?? Texts.Get("Common.Message.Cancel.Tip");
        CancelButton.Visibility = options.InfoOnly ? Visibility.Collapsed : Visibility.Visible;
        StopButton.Content = options.Stop;
        StopButton.Visibility = options.Stop is null || options.InfoOnly ? Visibility.Collapsed : Visibility.Visible;
        BesideButtons.Content = options.BesideButtons;
        BesideButtons.Visibility = options.BesideButtons is null ? Visibility.Collapsed : Visibility.Visible;
        // the buttons are used again for every question: their row is laid out again for the new words
        Buttons.InvalidateMeasure();

        answer = new TaskCompletionSource<DialogAnswer>();
        Visibility = Visibility.Visible;
        // the text box has the focus, its text selected, when there is one; else the first button. Only once the box is laid
        // out: the first time it shows, its controls can't take the focus before that, and the keys would reach the app behind
        Dispatcher.BeginInvoke(() =>
        {
            if (options.Input is null) { bold.Focus(); return; }
            Input.Focus();
            Input.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        return answer.Task;
    }

    /// <summary>
    /// Shows the message's words. A line wholly in backticks (`D:\Steam\…\base.zip`) is shown in the code font, in a
    /// sunken box of its own as the app's fields are, so a path reads apart from the sentence around it.
    /// </summary>
    private void ShowMessage(string message)
    {
        MessageMore.Children.Clear();
        // a heading alone leaves no empty line under it
        Message.Visibility = message == "" ? Visibility.Collapsed : Visibility.Visible;
        string[] lines = message.Split('\n');
        int first = Array.FindIndex(lines, IsCodeLine);
        MessageMore.Visibility = first < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (first < 0) { Message.Text = message; return; }
        Message.Text = string.Join('\n', lines[..first]).TrimEnd();
        var words = new List<string>();
        foreach (string line in lines[first..])
        {
            if (!IsCodeLine(line)) { words.Add(line); continue; }
            AddWords(words);
            MessageMore.Children.Add(CodeBox(line.Trim()[1..^1]));
        }
        AddWords(words);
    }

    /// <summary>Whether a line of a message is code alone: in backticks, with none inside.</summary>
    private static bool IsCodeLine(string line)
    {
        string trimmed = line.Trim();
        return trimmed.Length > 2 && trimmed[0] == '`' && trimmed.IndexOf('`', 1) == trimmed.Length - 1;
    }

    /// <summary>The plain lines gathered since the last code line, as one wrapped text under it; then none are left.</summary>
    private void AddWords(List<string> words)
    {
        string text = string.Join('\n', words).Trim();
        words.Clear();
        if (text != "") MessageMore.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
    }

    /// <summary>A code line's box: sunken, the page's colour inside, the code font at its usual size, wrapping when long.</summary>
    private static Controls.Bevel CodeBox(string code)
    {
        var text = new TextBlock { Text = code, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "mono");
        var box = new Controls.Bevel { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 10, 0, 10), Child = text };
        box.SetResourceReference(Controls.Bevel.TopLeftProperty, "lo");
        box.SetResourceReference(Controls.Bevel.BottomRightProperty, "hi");
        box.SetResourceReference(Controls.Bevel.BackgroundProperty, "bg");
        return box;
    }

    /// <summary>Whether the question's first button waits for something to be typed (<see cref="DialogOptions.NeedsInput"/>).</summary>
    private bool needsInput;

    private void InputChanged(object sender, TextChangedEventArgs e) => ShowOkButtonState();

    /// <summary>The first button is off while the text box is empty, for a question that needs an answer typed.</summary>
    private void ShowOkButtonState() => OkButton.IsEnabled = !needsInput || Input.Text.Trim() != "";

    /// <summary>
    /// Whether the question is skipped as answered with its first button: Shift is held (the click or key that asked
    /// it was made with Shift) and the question is a plain confirmation, with only its first button and Cancel. Messages
    /// that tell something, report an error, or want a choice, a tick or a typed answer always show, and so do those
    /// whose Cancel is the default button, as going ahead is the unusual answer there.
    /// </summary>
    private static bool IsShiftSkip(DialogOptions options) =>
        ShiftAtLastAction
        && !options.InfoOnly && options.Icon != DialogIcon.Error && !options.CancelIsDefault
        && options.Alternative is null && options.Stop is null
        && options.Input is null && options.CheckText is null
        // a line of text under the question is fine; a control to pick something in is not
        && (options.ShiftSkips || (options.BesideButtons is null && options.Extra is null or TextBlock)) && options.UnderInput is null;

    /// <summary>
    /// Whether Shift was held at the last click or action key (Delete, Enter...). Shift is read when the user acts,
    /// not when the question comes up: a question that comes later, while the user types a capital letter, still
    /// shows. Typing a character key ends the skip; Shift, Ctrl and Alt on their own change nothing.
    /// </summary>
    private static bool ShiftAtLastAction;

    static MessageOverlay() => InputManager.Current.PreProcessInput += (_, e) =>
    {
        switch (e.StagingItem.Input)
        {
            case MouseButtonEventArgs:
                ShiftAtLastAction = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                break;
            case KeyEventArgs key when key.RoutedEvent == Keyboard.PreviewKeyDownEvent:
                Key pressed = key.Key == Key.System ? key.SystemKey : key.Key;
                if (IsModifier(pressed)) break;
                ShiftAtLastAction = !IsCharacterKey(pressed) && key.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Shift);
                break;
        }
    };

    private static bool IsModifier(Key key) => key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
        or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock;

    /// <summary>Keys that type a character in a text box: letters, digits, punctuation, the number pad and Space.</summary>
    private static bool IsCharacterKey(Key key) => key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9
        or >= Key.NumPad0 and <= Key.Divide or >= Key.Oem1 and <= Key.OemBackslash or Key.Space;

    /// <summary>Asks a yes-or-no question: whether the first button was pressed.</summary>
    public async Task<bool> Confirm(string message, string okText, DialogIcon icon)
    {
        DialogAnswer reply = await Ask(message, new DialogOptions { Ok = okText, Icon = icon });
        return reply.Choice == DialogChoice.Ok;
    }

    /// <summary>
    /// Asks for a name (the HTML app's <c>askName</c>): the text typed, without spaces around it or dots and spaces at its
    /// end; "" when cancelled.
    /// </summary>
    public async Task<string> AskName(string message, string start = "") => await AskName(message, new DialogOptions { Input = start });

    /// <summary>Asks for a name as <see cref="AskName(string, string)"/> does, with other options (a note, a hint).</summary>
    public async Task<string> AskName(string message, DialogOptions options)
    {
        DialogAnswer reply = await Ask(message, options with { Input = options.Input ?? "" });
        return reply.Choice == DialogChoice.Ok ? reply.Text.Trim().TrimEnd(' ', '.') : "";
    }

    /// <summary>Tells something, with an OK button alone, and waits until it is closed.</summary>
    public Task Tell(string message, DialogIcon icon) => Ask(message, new DialogOptions { InfoOnly = true, Icon = icon });

    /// <summary>Closes the window with the given answer.</summary>
    public void Close(DialogChoice choice)
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        Extra.Content = null;
        UnderInput.Content = null;
        BesideButtons.Content = null;
        TaskCompletionSource<DialogAnswer>? waiting = answer;
        answer = null;
        waiting?.SetResult(new DialogAnswer(choice, Check.IsChecked == true, Input.Text));
    }

    private void OkClicked(object sender, RoutedEventArgs e) => Close(DialogChoice.Ok);

    private void AlternativeClicked(object sender, RoutedEventArgs e) => Close(DialogChoice.Alternative);

    private void CancelClicked(object sender, RoutedEventArgs e) => Close(DialogChoice.Cancel);

    private void StopClicked(object sender, RoutedEventArgs e) => Close(DialogChoice.Stop);
}
