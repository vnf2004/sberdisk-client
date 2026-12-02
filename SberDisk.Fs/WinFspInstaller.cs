using System.Diagnostics;

namespace SberDisk.Fs;

public static class WinFspInstaller
{
    private const string DownloadUrl =
        "https://github.com/winfsp/winfsp/releases/download/v2.0/winfsp-2.0.23075.msi";

    public static async Task<bool> EnsureInstalledAsync(CancellationToken ct = default)
    {
        if (WinFspPresence.IsInstalled())
        {
            return true;
        }

        var tempMsi = Path.Combine(Path.GetTempPath(), "winfsp-setup.msi");
        using (var http = new HttpClient())
        {
            await using var remote = await http.GetStreamAsync(DownloadUrl, ct).ConfigureAwait(false);
            await using var local = File.Create(tempMsi);
            await remote.CopyToAsync(local, ct).ConfigureAwait(false);
        }

        var psi = new ProcessStartInfo
        {
            FileName = "msiexec.exe",
            Arguments = $"/i \"{tempMsi}\" /qn /norestart",
            UseShellExecute = true,
            Verb = "runas"
        };

        using var process = Process.Start(psi);
        if (process is null)
        {
            return false;
        }

        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        return WinFspPresence.IsInstalled();
    }
}
