using System.Diagnostics;
using System.IO;

namespace EasyNdf.App.Mods;

/// <summary>
/// Where Export Mod, To Clipboard, writes the package it puts on the clipboard as a file (as File Explorer copies a
/// file): a folder of this run's own in the temporary folder, so pasting into a folder, Discord or an email gives the
/// .mod.zip. Each copy replaces the one before, which the clipboard no longer holds. A run's folder is cleared at the
/// next start rather than as the app closes, so a copy not yet pasted can still be pasted after EasyNDF is closed; and
/// only the folders of runs that have ended are cleared, so two EasyNDF windows never take each other's copy.
/// </summary>
public static class ModClipboard
{
    /// <summary>The folder every run's own folder is in.</summary>
    private static string Root => Path.Combine(Path.GetTempPath(), "EasyNDF", "Clipboard");

    /// <summary>This run's folder, named after its process id.</summary>
    private static string OwnFolder => Path.Combine(Root, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// A fresh place for the package of a mod: this run's folder emptied, then the path of the file to write in it.
    /// </summary>
    public static string NewPackagePath(string fileName)
    {
        string folder = OwnFolder;
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, fileName);
    }

    /// <summary>
    /// At start: the folders of runs that have ended are deleted, with what they held. A folder still in use by another
    /// EasyNDF is kept; one that cannot be deleted now is left for the next start.
    /// </summary>
    public static void ClearEndedRuns()
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            foreach (string folder in Directory.GetDirectories(Root))
            {
                if (int.TryParse(Path.GetFileName(folder), out int id) && id != Environment.ProcessId && IsEasyNdfRunning(id)) continue;
                try { Directory.Delete(folder, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Whether a process of this id is running and is an EasyNDF (an ended run's id may have been reused).</summary>
    private static bool IsEasyNdfRunning(int id)
    {
        try
        {
            using Process process = Process.GetProcessById(id);
            return !process.HasExited && string.Equals(process.ProcessName, Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
}
