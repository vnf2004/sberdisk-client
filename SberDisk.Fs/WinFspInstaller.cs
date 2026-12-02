using System.Diagnostics;

namespace SberDisk.Fs;

public static class WinFspInstaller
{
    public const string DownloadUrl =
        "https://github.com/winfsp/winfsp/releases/download/v2.2/winfsp-2.2.26323.msi";

    public static async Task<bool> EnsureInstalledAsync(CancellationToken ct = default)
    {
        if (WinFspPresence.IsCompatibleVersionInstalled(out _))
        {
            return true;
        }

        var tempMsi = Path.Combine(Path.GetTempPath(), "winfsp-2.2.26323.msi");
        using (var http = new HttpClient())
        {
            await using var remote = await http.GetStreamAsync(DownloadUrl, ct).ConfigureAwait(false);
            await using var local = File.Create(tempMsi);
            await remote.CopyToAsync(local, ct).ConfigureAwait(false);
        }

        var psi = new ProcessStartInfo
        {
            FileName = "msiexec.exe",
            // INSTALLLEVEL=1000 includes developer/.NET components
            Arguments = $"/i \"{tempMsi}\" /qn /norestart INSTALLLEVEL=1000",
            UseShellExecute = true,
            Verb = "runas"
        };

        using var process = Process.Start(psi);
        if (process is null)
        {
            return false;
        }

        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        return WinFspPresence.IsCompatibleVersionInstalled(out _);
    }
}
