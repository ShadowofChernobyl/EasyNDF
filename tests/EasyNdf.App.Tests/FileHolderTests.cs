using System.Diagnostics;
using System.IO;
using EasyNdf.App.Windowing;

namespace EasyNdf.App.Tests;

/// <summary>The program that has a file open, as the message of a mod that can't be deleted names it.</summary>
public sealed class FileHolderTests
{
    [Fact]
    public void The_program_that_has_a_file_open_is_named()
    {
        string file = Path.Combine(Path.GetTempPath(), "easyndf-test-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, "{}");
        Process? other = null;
        try
        {
            Assert.Null(FileHolder.NameOf(file));
            // the app itself is not another program
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) Assert.Null(FileHolder.NameOf(file));

            other = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", $"$held = [IO.File]::Open('{file}', 'Open', 'Read', 'ReadWrite'); 'held'; [Threading.Thread]::Sleep(60000)"])
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            Assert.Equal("held", other.StandardOutput.ReadLine());
            Assert.Equal("Windows PowerShell", FileHolder.NameOf(file));
        }
        finally
        {
            if (other is not null)
            {
                other.Kill();
                other.WaitForExit();
                other.Dispose();
            }
            File.Delete(file);
        }
    }
}
