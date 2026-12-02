using System.Runtime.InteropServices;
using System.Text;

namespace SberDisk.Fs;

public static class WinFspNative
{
    /// <summary>
    /// Prepares native WinFsp loading: PATH / SetDllDirectory, version check.
    /// Call before touching any Fsp.* types.
    /// </summary>
    public static void EnsureReady()
    {
        if (!WinFspPresence.IsCompatibleVersionInstalled(out var detail))
        {
            throw new InvalidOperationException(detail);
        }

        var bin = Path.Combine(WinFspPresence.GetInstallDir()!, "bin");
        SetDllDirectory(bin);

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!path.Split(';').Any(p => string.Equals(p, bin, StringComparison.OrdinalIgnoreCase)))
        {
            Environment.SetEnvironmentVariable("PATH", bin + ";" + path);
        }
    }

    public static string FlattenException(Exception ex)
    {
        var sb = new StringBuilder();
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (sb.Length > 0)
            {
                sb.Append(" → ");
            }

            sb.Append(cur.Message);
        }

        return sb.ToString();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDllDirectory(string lpPathName);
}
