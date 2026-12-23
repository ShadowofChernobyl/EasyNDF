using System.IO;
using System.Text.Json.Nodes;
using EasyNdf.Data;
using EasyNdf.Data.Game;

namespace EasyNdf.App.Files;

/// <summary>
/// The folders exported to last, newest first, each with the game whose files went there, so Steel Division 2 files are
/// not offered a WARNO mod's folder. A folder kept before its game was, is judged by where it is and what it is named.
/// </summary>
public static class RecentExportFolders
{
    /// <summary>How many folders are kept for each game.</summary>
    private const int Kept = 10;

    private const string FoldersKey = "recentExportFolders", GamesKey = "recentExportFolderGames";

    private static List<string> All(JsonObject settings) =>
        settings[FoldersKey] is JsonArray kept ? [.. kept.Select(JsonValues.AsText).Where(folder => folder.Length > 0)] : [];

    /// <summary>The game whose files went to a folder; null when nothing says.</summary>
    /// <param name="settings">The app's settings, where the folders are kept.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="installs">The games found on this computer, with their folders.</param>
    public static GameTitle? GameOf(JsonObject settings, string folder, IEnumerable<(GameTitle Game, string Folder)> installs) =>
        GameTitle.WithId((settings[GamesKey] as JsonObject)?[folder] is JsonValue id && id.TryGetValue(out string? text) ? text : null)
        ?? GameTitle.OfPath(Path.Combine(folder, "file"), installs);

    /// <summary>The folders kept for a game, newest first: its own, and those nothing tells the game of. Every folder for no game.</summary>
    public static List<string> For(JsonObject settings, GameTitle? game, IReadOnlyList<(GameTitle Game, string Folder)> installs) =>
        [.. All(settings).Where(folder => game is null || (GameOf(settings, folder, installs) ?? game) == game)];

    /// <summary>Keeps a folder first among the recent ones, as one the game's files went to.</summary>
    public static void Remember(JsonObject settings, string folder, GameTitle? game)
    {
        List<string> recent = [folder, .. All(settings).Where(other => !string.Equals(other, folder, StringComparison.OrdinalIgnoreCase))];
        JsonObject games = settings[GamesKey] as JsonObject ?? [];
        // one entry a folder, whatever its capitals were when it was typed
        foreach (string same in games.Select(each => each.Key).Where(each => string.Equals(each, folder, StringComparison.OrdinalIgnoreCase)).ToList()) games.Remove(same);
        if (game is not null) games[folder] = game.Id;
        // as many for each game, so the exports of one don't push out the other's
        List<string> kept = [.. recent.GroupBy(each => (string?)games[each] ?? "").SelectMany(group => group.Take(Kept)).OrderBy(recent.IndexOf)];
        foreach (string gone in games.Select(each => each.Key).Except(kept).ToList()) games.Remove(gone);
        settings[FoldersKey] = new JsonArray([.. kept.Select(each => (JsonNode)each)]);
        settings[GamesKey] = games.DeepClone();
    }

    /// <summary>
    /// The folders' names for their buttons: each folder's own, and where two have the same one, the nearest folder
    /// above that tells them apart after it: "WTOArma (Steam)", "WTOArma (Share)".
    /// </summary>
    public static IReadOnlyList<string> Labels(IReadOnlyList<string> folders)
    {
        // each folder's path from its own name up to its drive
        List<string[]> paths = [.. folders.Select(folder => Path.TrimEndingDirectorySeparator(folder).Split('\\', '/').Where(part => part != "").Reverse().ToArray())];
        string NameOf(int at) => paths[at].Length > 0 ? paths[at][0] : folders[at];
        var labels = new List<string>();
        for (int at = 0; at < folders.Count; at++)
        {
            int[] same = [.. Enumerable.Range(0, folders.Count).Where(other => other != at && string.Equals(NameOf(other), NameOf(at), StringComparison.OrdinalIgnoreCase))];
            string? apart = same.Length == 0 ? null : paths[at].Skip(1)
                .Where((part, up) => same.All(other => !string.Equals(paths[other].ElementAtOrDefault(up + 1), part, StringComparison.OrdinalIgnoreCase))).FirstOrDefault();
            labels.Add(same.Length == 0 ? NameOf(at) : apart is null ? folders[at] : NameOf(at) + " (" + apart + ")");
        }
        return labels;
    }
}
