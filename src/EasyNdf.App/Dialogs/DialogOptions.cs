using System.Windows;
using EasyNdf.App.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>What the message window offers, as the HTML app's <c>dialog(msg, o)</c> takes it.</summary>
public sealed record DialogOptions
{
    /// <summary>The icon left of the message; none unless named.</summary>
    public DialogIcon Icon { get; init; }

    /// <summary>The first button, drawn bold: "OK" unless named.</summary>
    public string Ok { get; init; } = "OK";

    /// <summary>A middle button for a second choice, such as "Keep both"; none when null.</summary>
    public string? Alternative { get; init; }

    /// <summary>
    /// Whether the middle button is the default instead of the first: drawn bold, with the keyboard focus, so Enter
    /// presses it. "Keep both" is the default wherever it is offered beside "Replace", as it loses nothing.
    /// </summary>
    public bool AlternativeIsDefault { get; init; }

    /// <summary>
    /// Whether the last button (Cancel) is the default instead of the first: drawn bold, with the keyboard focus, so Enter
    /// presses it, as Escape does. For a question whose first button can lose work, such as running an update again over a
    /// failed one, or whose safe answer is No.
    /// </summary>
    public bool CancelIsDefault { get; init; }

    /// <summary>Tooltips that say what the first, middle and last buttons do; the general ones when null.</summary>
    public string? OkTip { get; init; }

    /// <inheritdoc cref="OkTip"/>
    public string? AlternativeTip { get; init; }

    /// <inheritdoc cref="OkTip"/>
    public string? CancelTip { get; init; }

    /// <summary>
    /// A heading above the message's words, in the headings' colour, beside the icon, such as "WARNO Tactical
    /// Overhaul: Update Available"; none when null.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>A second paragraph of the message, closer under the first than an empty line would leave it; none when null.</summary>
    public string? Then { get; init; }

    /// <summary>
    /// Whether an action started with Shift held goes ahead without this question though it shows more than words, such as a
    /// list of what goes with it.
    /// </summary>
    public bool ShiftSkips { get; init; }

    /// <summary>The tooltip over the message's words, such as the whole path of the file they are about; none when null.</summary>
    public string? MessageTip { get; init; }

    /// <summary>Something at the left of the buttons, on their row, such as a "Please don't show again" tick; none when null.</summary>
    public UIElement? BesideButtons { get; init; }

    /// <summary>The last button: "Cancel" unless named.</summary>
    public string Cancel { get; init; } = Texts.Get("Common.Cancel");

    /// <summary>
    /// A button after the last one that stops the whole task, such as "Cancel" beside "Skip" when one question is asked
    /// for each of many things; Escape presses it. None when null.
    /// </summary>
    public string? Stop { get; init; }

    /// <summary>Whether the window only tells something: then it has an OK button alone.</summary>
    public bool InfoOnly { get; init; }

    /// <summary>A checkbox's text, such as "Do the same for any other duplicates in this batch"; no checkbox when null.</summary>
    public string? CheckText { get; init; }

    /// <summary>A text box under the message, with this text in it, selected (the HTML app's <c>dlgIn</c>); none when null.</summary>
    public string? Input { get; init; }

    /// <summary>Something shown under the message, such as a table comparing two files.</summary>
    public UIElement? Extra { get; init; }

    /// <summary>
    /// Something shown under the text box, answered with it, such as the game of a new mod under its name; none when
    /// null.
    /// </summary>
    public UIElement? UnderInput { get; init; }

    /// <summary>
    /// Dim, smaller words under the text box that explain the question, so the question itself can stay short; none when
    /// null.
    /// </summary>
    public string? Note { get; init; }

    /// <summary>The text box's grey hint while it is empty, such as "Folder name"; none when null.</summary>
    public string? Placeholder { get; init; }

    /// <summary>Whether the first button stays off until something is typed in the text box.</summary>
    public bool NeedsInput { get; init; }
}

/// <summary>The icon of a message, which says what kind of message it is.</summary>
public enum DialogIcon
{
    /// <summary>No icon: the message only asks for a name.</summary>
    None,
    /// <summary>What was asked for did not happen.</summary>
    Error,
    /// <summary>It can lose work, can't be undone, or may not work in the game.</summary>
    Warning,
    /// <summary>A harmless question.</summary>
    Question,
}

/// <summary>Which button closed the message window. Escape counts as <see cref="Cancel"/>.</summary>
public enum DialogChoice
{
    /// <summary>The first button.</summary>
    Ok,
    /// <summary>The middle button.</summary>
    Alternative,
    /// <summary>The last button, or Escape.</summary>
    Cancel,
    /// <summary>The stop button after the last one (<see cref="DialogOptions.Stop"/>), or Escape when it shows.</summary>
    Stop,
}

/// <summary>The answer: the button pressed, and whether the checkbox was ticked.</summary>
/// <param name="Choice">The button pressed.</param>
/// <param name="IsChecked">Whether the checkbox was ticked.</param>
/// <param name="Text">What the text box held, for a question with one.</param>
public sealed record DialogAnswer(DialogChoice Choice, bool IsChecked, string Text = "");
