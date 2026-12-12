using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace EasyNdf.App.Dialogs;

/// <summary>A message box the game shows while it generates a mod: its title and its text.</summary>
public sealed record GameMessageBox(IntPtr Handle, string Title, string Text);

/// <summary>
/// Reads the message boxes a running program shows (such as the game's "NDF parsing error. Retry?" while it generates a
/// mod), so the Generate window can show what they say. Only reads: the box keeps waiting for its own answer.
/// </summary>
public static class GameMessageBoxes
{
    private const string DialogClass = "#32770";
    private const uint GetText = 0x000D, GetTextLength = 0x000E, AbortIfHung = 0x0002;

    /// <summary>The message boxes open now in processes of that name (no ".exe"); none when it is not running.</summary>
    public static List<GameMessageBox> Open(string processName)
    {
        HashSet<uint> ids = [];
        foreach (Process process in Process.GetProcessesByName(processName))
        {
            ids.Add((uint)process.Id);
            process.Dispose();
        }
        List<GameMessageBox> boxes = [];
        if (ids.Count == 0) return boxes;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || ClassOf(window) != DialogClass) return true;
            GetWindowThreadProcessId(window, out uint id);
            if (!ids.Contains(id)) return true;
            List<string> parts = [];
            EnumChildWindows(window, (child, _) =>
            {
                // the message itself: the box's text controls; the icon's has no text, and the buttons are left out
                if (ClassOf(child) == "Static" && TextOf(child) is { Length: > 0 } text) parts.Add(text);
                return true;
            }, IntPtr.Zero);
            boxes.Add(new GameMessageBox(window, TextOf(window), string.Join("\n", parts)));
            return true;
        }, IntPtr.Zero);
        return boxes;
    }

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(64);
        return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    /// <summary>A window's text, asked for with a time limit so a hung program cannot hold the app up.</summary>
    private static string TextOf(IntPtr window)
    {
        if (SendMessageTimeout(window, GetTextLength, IntPtr.Zero, IntPtr.Zero, AbortIfHung, 200, out IntPtr length) == IntPtr.Zero) return "";
        int size = (int)length;
        if (size <= 0) return "";
        var text = new StringBuilder(size + 1);
        return SendMessageTimeout(window, GetText, size + 1, text, AbortIfHung, 200, out _) == IntPtr.Zero ? "" : text.ToString().Replace("\r\n", "\n");
    }

    private delegate bool EnumProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, int wParam, StringBuilder lParam, uint flags, uint timeout, out IntPtr result);
}
