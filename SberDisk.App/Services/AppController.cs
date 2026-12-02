using SberDisk.Core.Storage;
using SberDisk.Fs;

namespace SberDisk.App.Services;

public sealed class AppController : IDisposable
{
    private readonly ConnectionStore _store = new();
    private readonly MountManager _mounts = new();
    private readonly System.Windows.Forms.NotifyIcon _tray;
    private readonly System.Windows.Forms.ContextMenuStrip _menu;
    private readonly System.Windows.Threading.DispatcherTimer _healthTimer;
    private SettingsWindow? _settings;
    private Icon? _whiteIcon;
    private Icon? _redIcon;
    private bool _disposed;

    public AppController()
    {
        _menu = new System.Windows.Forms.ContextMenuStrip();
        _menu.Items.Add("Настройки", null, (_, _) => ShowSettings());
        _menu.Items.Add("Выход", null, (_, _) => Exit());

        _tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "SberDisk Drive",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                ShowSettings();
            }
        };

        _whiteIcon = TrayIconFactory.Create(healthy: true);
        _redIcon = TrayIconFactory.Create(healthy: false);
        _tray.Icon = _redIcon;

        _mounts.Changed += (_, _) => UpdateTray();

        _healthTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(60)
        };
        _healthTimer.Tick += async (_, _) =>
        {
            try { await _mounts.HealthCheckAsync(); }
            catch { /* ignore */ }
        };
        _healthTimer.Start();
    }

    public ConnectionStore Store => _store;
    public MountManager Mounts => _mounts;

    public async Task StartAsync()
    {
        if (!WinFspPresence.IsCompatibleVersionInstalled(out var winfspDetail))
        {
            UpdateTray();
            var result = MessageBox.Show(
                (winfspDetail ?? "WinFsp не готов.") +
                "\n\nУстановить/обновить WinFsp 2.2 сейчас? Потребуются права администратора.",
                "SberDisk Drive",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
            {
                var ok = await WinFspInstaller.EnsureInstalledAsync();
                if (!ok)
                {
                    MessageBox.Show(
                        "Не удалось установить совместимый WinFsp.\n" +
                        "Скачайте вручную: " + (WinFspPresence.FindInstallerHint() ?? ""),
                        "SberDisk Drive",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        await _mounts.RemountAllAsync(
            _store.GetAll(),
            c => CredentialStore.GetPassword(c.ShareToken));
        UpdateTray();

        // Open settings on first run (no connections yet).
        if (_store.GetAll().Count == 0)
        {
            ShowSettings();
        }
    }

    public void ShowSettings()
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow(this);
            _settings.Closed += (_, _) => _settings = null;
        }

        _settings.Show();
        _settings.Activate();
        if (_settings.WindowState == System.Windows.WindowState.Minimized)
        {
            _settings.WindowState = System.Windows.WindowState.Normal;
        }
    }

    public async Task SaveAndMountAsync(ConnectionRecord record, string password)
    {
        CredentialStore.SavePassword(record.ShareToken, password);
        _store.Upsert(record);
        await _mounts.MountAsync(record, password);
        UpdateTray();
    }

    public void DeleteConnection(Guid id)
    {
        var existing = _store.Get(id);
        _mounts.Unmount(id);
        if (existing is not null)
        {
            CredentialStore.DeletePassword(existing.ShareToken);
        }

        _store.Remove(id);
        UpdateTray();
    }

    public void UpdateTray()
    {
        var connections = _store.GetAll();
        // White only when there is at least one connection and every connection is healthy.
        var healthy = connections.Count > 0 && _mounts.AllHealthy && !_mounts.HasFailures;
        _tray.Icon = healthy ? _whiteIcon : _redIcon;
        _tray.Text = healthy ? "SberDisk Drive — подключено" : "SberDisk Drive — есть ошибки";
    }

    public void Exit()
    {
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _healthTimer.Stop();
        _mounts.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
        _whiteIcon?.Dispose();
        _redIcon?.Dispose();
    }
}
