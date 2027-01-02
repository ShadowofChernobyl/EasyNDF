using System.Runtime.InteropServices;

namespace EasyNdf.App.Windowing;

/// <summary>Which program has a file open, as Windows' Restart Manager tells it.</summary>
public static class FileHolder
{
    /// <summary>
    /// The name of a program, other than this one, that has a file open, as Windows shows it: "Notepad++", "Windows PowerShell".
    /// Null when there is none, or Windows doesn't say (a file on another computer).
    /// </summary>
    public static string? NameOf(string path)
    {
        if (RmStartSession(out uint session, 0, new char[KeyLength + 1]) != 0) return null;
        try
        {
            if (RmRegisterResources(session, 1, [path], 0, null, 0, null) != 0) return null;
            uint count = 0, reasons = 0;
            ProcessInfo[] programs = [];
            // it says how many there are first; one more can come before they are asked for
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int answer = RmGetList(session, out uint needed, ref count, programs, ref reasons);
                if (answer == 0) return programs.Take((int)count).Where(each => each.ProcessId != Environment.ProcessId).Select(each => each.Name.Trim()).FirstOrDefault(name => name != "");
                if (answer != MoreData) return null;
                programs = new ProcessInfo[needed];
                count = needed;
            }
            return null;
        }
        finally { _ = RmEndSession(session); }
    }

    private const int KeyLength = 32, MoreData = 234;

    /// <summary>RM_PROCESS_INFO.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessInfo
    {
        public int ProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME StartTime;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceName;
        public int Kind;
        public uint Status, SessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool CanRestart;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, int flags, [Out] char[] key);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint fileCount, string[] files, uint programCount, IntPtr[]? programs, uint serviceCount, string[]? services);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] ProcessInfo[] programs, ref uint reasons);
}
