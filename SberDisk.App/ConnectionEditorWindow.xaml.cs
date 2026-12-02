using System.IO;
using System.Windows;
using SberDisk.Core;
using SberDisk.Core.Api;
using SberDisk.Core.Storage;

namespace SberDisk.App;

public partial class ConnectionEditorWindow : Window
{
    private readonly ConnectionRecord? _existing;

    public ConnectionRecord? Result { get; private set; }
    public string Password { get; private set; } = "";

    public ConnectionEditorWindow(ConnectionRecord? existing)
    {
        InitializeComponent();
        _existing = existing;

        var used = DriveInfo.GetDrives().Select(d => d.Name[0]).ToHashSet();
        for (var c = 'Z'; c >= 'D'; c--)
        {
            if (!used.Contains(c) || (existing is not null && existing.DriveLetter == c.ToString()))
            {
                DriveLetterBox.Items.Add(c.ToString());
            }
        }

        if (existing is not null)
        {
            Title = "Изменить подключение";
            DriveLetterBox.SelectedItem = existing.DriveLetter;
            ShareUrlBox.Text = existing.ShareUrl;
            AutoConnectCheck.IsChecked = existing.AutoConnect;
            var saved = CredentialStore.GetPassword(existing.ShareToken);
            if (!string.IsNullOrEmpty(saved))
            {
                PasswordBox.Password = saved;
            }
        }
        else
        {
            Title = "Добавить подключение";
            if (DriveLetterBox.Items.Count > 0)
            {
                DriveLetterBox.SelectedIndex = 0;
            }
        }
    }

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        try
        {
            if (DriveLetterBox.SelectedItem is null)
            {
                throw new InvalidOperationException("Выберите букву диска.");
            }

            var url = ShareUrlBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new InvalidOperationException("Укажите ссылку шаринга.");
            }

            var password = PasswordBox.Password;
            IsEnabled = false;
            HintText.Text = "Проверка подключения…";

            var (client, meta) = await SberDiskShareClient.ConnectAsync(url, password);
            client.Dispose();

            Result = new ConnectionRecord
            {
                Id = _existing?.Id ?? Guid.NewGuid(),
                DriveLetter = DriveLetterBox.SelectedItem.ToString()!,
                ShareUrl = ShareLink.NormalizeShareUrl(url),
                AutoConnect = AutoConnectCheck.IsChecked == true,
                ReadOnly = meta.IsReadOnly,
                DisplayName = meta.Name
            };
            Password = password;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
            HintText.Text = "Исправьте данные и повторите.";
            IsEnabled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
