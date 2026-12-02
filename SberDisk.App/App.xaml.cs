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
}
