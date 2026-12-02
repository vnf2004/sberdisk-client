using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using SberDisk.App.Services;

namespace SberDisk.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private AppController? _controller;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // WinFsp mounts created by an elevated process are invisible to normal Explorer.
        if (IsElevated() && RelaunchUnelevated())
        {
            Shutdown();
            return;
        }

        _mutex = new Mutex(true, @"Local\SberDisk.Drive", out var created);
        if (!created)
        {
            MessageBox.Show("SberDisk Drive уже запущен.", "SberDisk Drive",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _controller = new AppController();
        Exit += (_, _) =>
        {
            _controller?.Dispose();
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
        };

        try
        {
            await _controller.StartAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка запуска: " + ex.Message, "SberDisk Drive",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool RelaunchUnelevated()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                return false;
            }

            // explorer.exe starts the child at medium integrity even when we are elevated.
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "explorer.exe"),
                Arguments = "\"" + exe + "\"",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
