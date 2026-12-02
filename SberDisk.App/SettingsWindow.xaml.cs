using System.Collections.ObjectModel;
using System.Windows;
using SberDisk.App.Services;
using SberDisk.Core.Services;
using SberDisk.Core.Storage;
using SberDisk.Fs;

namespace SberDisk.App;

public partial class SettingsWindow : Window
{
    private readonly AppController _controller;
    private readonly ObservableCollection<ConnectionRow> _rows = new();

    public SettingsWindow(AppController controller)
    {
        InitializeComponent();
        _controller = controller;
        ConnectionsGrid.ItemsSource = _rows;
        AutostartCheck.IsChecked = AutostartService.IsEnabled();
        _controller.Mounts.Changed += (_, _) => Dispatcher.Invoke(Reload);
        Reload();
    }

    private void Reload()
    {
        _rows.Clear();
        var statuses = _controller.Mounts.GetStatuses().ToDictionary(s => s.ConnectionId);
        foreach (var c in _controller.Store.GetAll())
        {
            statuses.TryGetValue(c.Id, out var st);
            _rows.Add(new ConnectionRow
            {
                Id = c.Id,
                DriveLetter = c.DriveLetter + ":",
                ShareUrl = c.ShareUrl,
                PasswordMask = string.IsNullOrEmpty(CredentialStore.GetPassword(c.ShareToken)) ? "(нет)" : "********",
                ModeText = c.ReadOnly ? "только чтение" : "чтение/запись",
                StatusText = st is null ? "не подключено" : (st.Ok ? "OK" : ("Ошибка: " + st.Error))
            });
        }

        StatusText.Text = WinFspPresence.IsInstalled()
            ? $"WinFsp: установлен. Подключений: {_rows.Count}"
            : "WinFsp: НЕ установлен — диски не будут монтироваться.";
        _controller.UpdateTray();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _controller.Mounts.RemountAllAsync(
            _controller.Store.GetAll(),
            c => CredentialStore.GetPassword(c.ShareToken));
        Reload();
    }

    private void AutostartCheck_Changed(object sender, RoutedEventArgs e)
    {
        AutostartService.SetEnabled(AutostartCheck.IsChecked == true);
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var editor = new ConnectionEditorWindow(null)
        {
            Owner = this
        };
        if (editor.ShowDialog() == true && editor.Result is not null)
        {
            await _controller.SaveAndMountAsync(editor.Result, editor.Password);
            Reload();
        }
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (ConnectionsGrid.SelectedItem is not ConnectionRow row)
        {
            MessageBox.Show(this, "Выберите подключение.", "SberDisk Drive");
            return;
        }

        var existing = _controller.Store.Get(row.Id);
        if (existing is null)
        {
            return;
        }

        var editor = new ConnectionEditorWindow(existing)
        {
            Owner = this
        };
        if (editor.ShowDialog() == true && editor.Result is not null)
        {
            await _controller.SaveAndMountAsync(editor.Result, editor.Password);
            Reload();
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ConnectionsGrid.SelectedItem is not ConnectionRow row)
        {
            MessageBox.Show(this, "Выберите подключение.", "SberDisk Drive");
            return;
        }

        if (MessageBox.Show(this, "Удалить подключение?", "SberDisk Drive",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _controller.DeleteConnection(row.Id);
        Reload();
    }

    private sealed class ConnectionRow
    {
        public Guid Id { get; set; }
        public string DriveLetter { get; set; } = "";
        public string ShareUrl { get; set; } = "";
        public string PasswordMask { get; set; } = "";
        public string ModeText { get; set; } = "";
        public string StatusText { get; set; } = "";
    }
}
