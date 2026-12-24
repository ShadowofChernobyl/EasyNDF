using System.IO;
using EasyNdf.Data;

namespace EasyNdf.App;

/// <summary>
/// Keeps each mod's folder in the Mods folder laid out as the mod is (<see cref="ModFileViews"/>): every mod at start,
/// and a mod again whenever it is saved, in the background. Saves come quickly while a mod is changed, so only the last
/// text of a mod is laid out, a moment after the changes stop.
/// </summary>
public static class ModFolders
{
    private static ModFileViews? views;

    /// <summary>The folders to lay out, each with its mod's text, or a copy of the mod with its rules put away.</summary>
    private static readonly Dictionary<string, (byte[]? Text, Mod? Copy)> waiting = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object gate = new();
    private static Task worker = Task.CompletedTask;

    /// <summary>How long after a save a mod's folder is laid out, so a run of changes lays it out once.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    /// <summary>The views of the user's data; null for data in memory only.</summary>
    public static ModFileViews? Views => views;

    /// <summary>Starts keeping the mods' folders: each laid out again after each save, and every one of them as the app starts (<see cref="LayOutAll"/>).</summary>
    public static void Start(AppData data)
    {
        if (data.Folders is not AppFolders folders) return;
        views = new ModFileViews(folders.Mods, data.ModFileStore, folders.Pictures, data.ModStore.FolderLock);
        ModFileViews.PictureFinder = views.FindPicture;
        data.ModStore.FileRenamed += (from, to) => views.Rename(from, to);
        data.ModStore.Saved += (stem, text) => Queue(stem, text, null);
    }

    /// <summary>
    /// Lays out every mod's folder, in the background, from the copies the Undo history keeps. Tuned for speed: writing
    /// every mod out for this took most of a second while the window waited to open. Keep it that way when tidying.
    /// </summary>
    /// <param name="data">The app's data, with the mods as the copies are of them.</param>
    /// <param name="packedCopies">A copy of each mod, in the mods' order, with its rules put away.</param>
    public static void LayOutAll(AppData data, IEnumerable<Mod> packedCopies)
    {
        if (views is null) return;
        foreach ((Mod mod, Mod copy) in data.Mods.Zip(packedCopies))
            if (data.ModStore.FileStemOf(mod) is string stem) Queue(stem, null, copy);
    }

    /// <summary>Where a picture the app kept is now, by the path a mod names it by; null when it is nowhere.</summary>
    public static string? FindPicture(string kept)
    {
        try { return views?.FindPicture(Path.GetFileName(kept)); }
        catch (Exception problem) when (problem is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A mod's text, or a copy of it, to lay out its folder from, the newest kept.</summary>
    private static void Queue(string stem, byte[]? text, Mod? copy)
    {
        lock (gate)
        {
            waiting[stem] = (text, copy);
            if (!worker.IsCompleted) return;
            worker = Task.Run(Work);
        }
    }

    private static async Task Work()
    {
        while (true)
        {
            await Task.Delay(Settle);
            (string Stem, byte[]? Text, Mod? Copy)[] batch;
            lock (gate)
            {
                if (waiting.Count == 0) return;
                batch = [.. waiting.Select(pair => (pair.Key, pair.Value.Text, pair.Value.Copy))];
                waiting.Clear();
            }
            foreach ((string stem, byte[]? text, Mod? copy) in batch)
            {
                // a folder laid out is for the user to look at: nothing in it is worth stopping the app for
                try
                {
                    if (text is not null) views?.Sync(stem, System.Text.Encoding.UTF8.GetString(text));
                    else if (copy is not null) views?.Sync(stem, copy);
                }
                catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { }
            }
            views?.RemoveEmptyWaitingFolders();
            views?.PrepareFinding();
        }
    }
}
