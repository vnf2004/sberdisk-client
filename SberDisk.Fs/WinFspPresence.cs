using Microsoft.Win32;

namespace SberDisk.Fs;

public static class WinFspPresence
{
    public static bool IsInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WinFsp")
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\WinFsp");
            if (key is not null)
            {
                return true;
            }
        }
        catch
        {
            // ignore
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var dll = Path.Combine(programFiles, "WinFsp", "bin", "winfsp-x64.dll");
        return File.Exists(dll);
    }

    public static string? FindInstallerHint()
        => "https://github.com/winfsp/winfsp/releases/latest";
}
