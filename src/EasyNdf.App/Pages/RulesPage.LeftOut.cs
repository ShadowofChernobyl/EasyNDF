using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Text;
using EasyNdf.Data;

namespace EasyNdf.App.Pages;

/// <summary>
/// After an import: the files the mod file left out, in a list. A click on one opens its rule, where it is chosen again;
/// once the rule is closed the list comes back without it, until every file is there or the list is closed.
/// </summary>
public partial class RulesPage
{
    /// <summary>The list a rule was opened from, waiting to come back: its files, the one clicked, and its rule.</summary>
    private (List<LeftOutFile> Files, LeftOutFile Opened, JsonObject Rule)? listOfLeftOut;

    private static bool HasFile(string storedName) => AppData.Current.ModFileStore.PathOf(storedName) is not null;

    private static bool HasPicture(string name) => ModFolders.FindPicture(name) is not null;

    private Task ShowLeftOut(List<LeftOutFile> files) => ListPopup.Show(Messages, DialogIcon.Warning, Texts.Count("Rules.Mod.LeftOut", files.Count), Texts.Count("Rules.Mod.LeftOut.Text", files.Count),
        [.. files.Select(file => new PopupLine(file.Name, Texts.Get(file.IsDamaged ? "Rules.Mod.LeftOut.Damaged" : "Rules.Mod.LeftOut.Missing"), file.Rule != "" ? file.Rule : Texts.Get("Rules.Rule.Unnamed"), Open: () => OpenLeftOut(files, file)))]);

    private void OpenLeftOut(List<LeftOutFile> files, LeftOutFile file)
    {
        if (file.RuleIn(AppData.Current.Mods) is not var (mod, rule)) return;
        ShowRule(mod, rule);
        OpenRuleWindow();
        if (MainView.Of(this).IsRuleOpen) listOfLeftOut = (files, file, rule);
    }

    /// <summary>
    /// Brings the list back once the rule opened from it is closed. Left for the Armory from there (Show in Armory, for a
    /// unit's picture), it waits until this tab is shown again.
    /// </summary>
    internal void ShowLeftOutAgain() => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        MainView view = MainView.Of(this);
        bool isInUse = IsVisible && (!view.IsPoppedOut(view.RulesTabItem) || Window.GetWindow(this)?.IsActive == true);
        if (listOfLeftOut is not var (files, opened, rule) || !isInUse || view.IsRuleOpen || Messages.IsOpen) return;
        listOfLeftOut = null;
        // the rule may have been given another name in its popup
        LeftOutFile now = opened with { Rule = JsonValues.AsText(rule["Name"]) };
        List<LeftOutFile> still = [.. files.Select(file => file == opened ? now : file).Where(file => file.IsStillOut(AppData.Current.Mods, HasFile, HasPicture))];
        if (still.Count > 0) _ = ShowLeftOut(still);
    });
}
