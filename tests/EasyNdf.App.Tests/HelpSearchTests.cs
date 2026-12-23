using EasyNdf.App.Help;

namespace EasyNdf.App.Tests;

public class HelpSearchTests
{
    [Fact]
    public void AKeyPressIsFoundAsItIsTyped()
    {
        string page = WikiHtml.SearchText("<td><kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>U</kbd></td><td>Usage readout on or off.</td>");
        Assert.Contains(WikiHtml.KeysJoined("Ctrl+Shift+U"), page);
        Assert.Contains(WikiHtml.KeysJoined("Ctrl + Shift + U"), page);
        Assert.Contains("usage readout", page, StringComparison.OrdinalIgnoreCase);
    }
}
