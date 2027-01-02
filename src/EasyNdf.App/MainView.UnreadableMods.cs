using System.Windows;
using System.Windows.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Pages;
using EasyNdf.App.Text;
using EasyNdf.App.Windowing;
using EasyNdf.Data;

namespace EasyNdf.App;

/// <summary>"Mod Not Loaded": the popup for mods whose files can't be read. They are missing from every list, and nothing else says so.</summary>
public partial class MainView
{
    /// <summary>How long the popup is gone before it comes back with a mistake still there, so Try Again is seen to have read the file.</summary>
    private static readonly TimeSpan GoneFor = TimeSpan.FromMilliseconds(120);

    /// <summary>
    /// Says which mods' files could not be read, and where the mistake is, each time the app opens until they can be.
    /// Try Again reads them once more, as often as asked to: a mod that can be read by then is there as if it had been from
    /// the start, in its old place and on if it was (<see cref="Mods.ModStack"/>).
    /// </summary>
    public async Task TellOfUnreadableMods()
    {
        ModStore store = AppData.Current.ModStore;
        while (store.Unreadable.Count > 0 && await AsksToReadAgain([.. store.Unreadable]))
        {
            await Task.Delay(GoneFor);
            IReadOnlyList<Mod> joined = store.ReadAgain();
            if (joined.Count == 0) continue;
            foreach (Mod mod in joined) SessionLog.Write("Mods", "Loaded " + mod.Name);
            AppData.Current.TellModsChanged(new ModsChange(PresetsAdded: true));
            RulesTab.Model.Refresh();
            // the states kept so far have no such mods: Undo would delete their files
            History.Forget();
            Notices.Say(joined.Count == 1 ? Texts.Get("Rules.Mod.Loaded", ("mod", joined[0].Name)) : Texts.CountWide("Rules.Mod.Loaded.Mods", joined.Count), NoticeKind.Done);
        }
    }

    /// <summary>Asks about one mod with its mistake in words and a button to its folder, about more with a list of them, each line opening its folder. Whether to read the files again.</summary>
    private async Task<bool> AsksToReadAgain(UnreadableMod[] files)
    {
        foreach (UnreadableMod file in files) SessionLog.Write("Mods", $"Not loaded: {file.Mod} ({file.Fault}{(file.Line > 0 ? ", line " + file.Line : "")})");
        // Windows can take a moment to say which program has a file open
        string?[] programs = await Task.Run(() => files.Select(file => file.Fault == ModFileFault.Held ? FileHolder.NameOf(file.Path) : null).ToArray());
        string close = Texts.Get("Files.Run.RemovedNames.Close");
        var options = new DialogOptions
        {
            Icon = DialogIcon.Error,
            Title = files.Length == 1 ? Texts.Get("Rules.Mod.NotLoaded") : Texts.CountWide("Rules.Mod.NotLoaded.Mods", files.Length),
            Ok = Texts.Get("Rules.Mod.NotDeleted.TryAgain"),
            OkTip = Texts.Get(files.Length == 1 ? "Rules.Mod.NotLoaded.TryAgain.Tip" : "Rules.Mod.NotLoaded.TryAgain.Mods.Tip"),
            Cancel = close,
            CancelTip = close,
        };
        DialogAnswer answer = files.Length == 1
            ? await Messages.Ask(WhatIsWrong(files[0], programs[0]), options with { MessageTip = files[0].Path, BesideButtons = files[0].Fault == ModFileFault.Held ? null : OpenFolderButton(files[0].Path) })
            : await Messages.Ask(Texts.Get("Rules.Mod.NotLoaded.Mods.Text"), options with
            {
                Extra = ListPopup.List([.. files.Zip(programs, (file, program) => new PopupLine(file.Mod, "", InShort(file, program), Open: () => FilesPage.ShowInExplorer(file.Path)) { Tip = InShort(file, program) + "\n" + file.Path })],
                    clicked: open => open(), nameWidth: 236),
            });
        return answer.Choice == DialogChoice.Ok;
    }

    private static Button OpenFolderButton(string file)
    {
        var button = new Button { Content = Texts.Get("Rules.Mod.NotLoaded.OpenFolder"), ToolTip = Texts.Get("Rules.Mod.NotLoaded.OpenFolder.Tip"), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => FilesPage.ShowInExplorer(file);
        return button;
    }

    /// <summary>A mod file's mistake, and what to do about it.</summary>
    /// <param name="program">The program that has the file open; null when none has, or Windows doesn't say.</param>
    public static string WhatIsWrong(UnreadableMod file, string? program) => Filled(WordsFor(file, program).Message, file, program);

    /// <summary>A mod file's mistake in a few words, for its line in the list.</summary>
    /// <inheritdoc cref="WhatIsWrong" path="/param"/>
    public static string InShort(UnreadableMod file, string? program) => file is { Fault: ModFileFault.Other, Reason: [char first, ..] }
        ? char.ToUpper(first, System.Globalization.CultureInfo.CurrentCulture) + file.Reason[1..]
        : Filled(WordsFor(file, program).Line, file, program);

    private static string Filled(string text, UnreadableMod file, string? program) =>
        Texts.Get(text, ("mod", file.Mod), ("line", Texts.Number(file.Line)), ("name", file.Name), ("program", program), ("reason", file.Reason));

    /// <summary>The names of the texts for a mistake: its message, and its line in the list.</summary>
    private static (string Message, string Line) WordsFor(UnreadableMod file, string? program) => file.Fault switch
    {
        ModFileFault.NameTwice => ("Rules.Mod.NotLoaded.NameTwice", "Rules.Mod.NotLoaded.InShort.NameTwice"),
        ModFileFault.Missing => ("Rules.Mod.NotLoaded.Missing", "Rules.Mod.NotLoaded.InShort.Missing"),
        ModFileFault.CommaTooMany => ("Rules.Mod.NotLoaded.CommaTooMany", "Rules.Mod.NotLoaded.InShort.CommaTooMany"),
        ModFileFault.Mistake => ("Rules.Mod.NotLoaded.Mistake", "Rules.Mod.NotLoaded.InShort.Mistake"),
        ModFileFault.EndsEarly => ("Rules.Mod.NotLoaded.EndsEarly", "Rules.Mod.NotLoaded.InShort.EndsEarly"),
        ModFileFault.Empty => ("Rules.Mod.NotLoaded.Empty", "Rules.Mod.NotLoaded.InShort.Empty"),
        ModFileFault.NotUtf8 => ("Rules.Mod.NotLoaded.NotUtf8", "Rules.Mod.NotLoaded.InShort.NotUtf8"),
        ModFileFault.Held when program is not null => ("Rules.Mod.NotDeleted.HeldBy", "Rules.Mod.NotLoaded.InShort.HeldBy"),
        ModFileFault.Held => ("Rules.Mod.NotDeleted.Held", "Rules.Mod.NotLoaded.InShort.Held"),
        ModFileFault.Refused => ("Rules.Mod.NotLoaded.Refused", "Rules.Mod.NotLoaded.InShort.Refused"),
        _ => (file.Reason == "" ? "Rules.Mod.NotLoaded.Other" : "Rules.Mod.NotLoaded.OtherReason", "Rules.Mod.NotLoaded.InShort.Other"),
    };
}
