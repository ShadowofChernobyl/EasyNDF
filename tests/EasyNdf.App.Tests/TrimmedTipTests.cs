using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyNdf.App.Controls;

namespace EasyNdf.App.Tests;

/// <summary>A text cut short with "…" says itself whole on hover, unless a tooltip around it does, which it then does not cover.</summary>
public sealed class TrimmedTipTests
{
    private const string Name = "Course corrections";

    private static readonly Lazy<bool> Registered = new(() => { TrimmedTip.Register(); return true; });

    private static TextBlock Laid(double width)
    {
        var text = new TextBlock { Text = Name, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left };
        text.Measure(new Size(width, 30));
        text.Arrange(new Rect(0, 0, width, 30));
        return text;
    }

    private static object? TipUnderTheMouse(TextBlock text)
    {
        Assert.True(Registered.Value);
        text.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        return text.ToolTip;
    }

    [Theory]
    [InlineData(40, Name)]
    [InlineData(400, null)]
    public void A_text_that_does_not_fit_is_its_own_tooltip(double width, string? tip) =>
        WindowThread.Run(() => Assert.Equal(tip, TipUnderTheMouse(Laid(width))));

    [Fact]
    public void A_text_left_to_its_surroundings_gets_none() => WindowThread.Run(() =>
    {
        TextBlock text = Laid(40);
        TrimmedTip.LeaveToSurroundings(text);
        Assert.Null(TipUnderTheMouse(text));
        Assert.True(TrimmedTip.IsCut(text));
        Assert.False(TrimmedTip.IsCut(Laid(400)));
    });
}
