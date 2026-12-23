using System.Windows;
using System.Windows.Controls;

namespace EasyNdf.App.Controls;

/// <summary>A line of a long list, made only when it scrolls into view, so a list of hundreds opens and changes at once.</summary>
/// <param name="Make">Makes the line's parts.</param>
public sealed record LazyLine(Func<FrameworkElement> Make);

/// <summary>Shows a <see cref="LazyLine"/>, made from its line when the list gives it one.</summary>
public sealed class LazyLineView : ContentControl
{
    /// <summary>Makes the line's parts when the list gives it its line.</summary>
    public LazyLineView()
    {
        Focusable = false;
        DataContextChanged += (_, _) => Content = (DataContext as LazyLine)?.Make();
    }
}
