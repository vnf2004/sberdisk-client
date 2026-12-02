using System.Runtime.InteropServices;
using Fsp;
using SberDisk.Core.Api;
using SberDisk.Core.Storage;

namespace SberDisk.Fs;

public sealed class MountManager : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, LiveMount> _live = new();
    private readonly Dictionary<Guid, MountStatus> _status = new();

    public event EventHandler? Changed;

    public IReadOnlyList<MountStatus> GetStatuses()
    {
        lock (_gate)
        {
            return _status.Values.OrderBy(s => s.DriveLetter).ToList();
        }
    }

    public bool HasAnyConnections
    {
        get
        {
            lock (_gate) return _status.Count > 0;
        }
    }

    public bool HasFailures
    {
        get
        {
            lock (_gate) return _status.Values.Any(s => !s.Ok);
        }
    }

    public bool AllHealthy
    {
        get
        {
            lock (_gate) return _status.Count > 0 && _status.Values.All(s => s.Ok);
        }
    }

    public async Task MountAsync(ConnectionRecord connection, string? password, CancellationToken ct = default)
    {
        SberDiskShareClient? client = null;
        FileSystemHost? host = null;
        try
        {
            WinFspNative.EnsureReady();

            Unmount(connection.Id, raiseEvent: false);

            var letter = ConnectionStore.NormalizeLetter(connection.DriveLetter);
            connection.DriveLetter = letter;

            var (connected, meta) = await SberDiskShareClient.ConnectAsync(connection.ShareUrl, password, ct)
                .ConfigureAwait(false);
            client = connected;

            var readOnly = connection.ReadOnly || meta.IsReadOnly;
            connection.ReadOnly = readOnly;
            connection.DisplayName = meta.Name;

            var volumeName = string.IsNullOrWhiteSpace(meta.Name) ? "SberDisk" : meta.Name!;
            var fs = new SberDiskFileSystem(client, readOnly, volumeName);
            // Mount as a normal drive letter (no UNC Prefix).
            // Network Prefix (\\SberDisk\...) makes Explorer show "location unavailable"
            // unless the WinFsp network provider is fully configured.
            host = new FileSystemHost(fs)
            {
                FileSystemName = "SberDisk"
            };
            var mountPoint = letter + ":";
            var result = host.Mount(mountPoint, null, false, 0);
            if (result < 0)
            {
                throw new InvalidOperationException(
                    $"Не удалось смонтировать {mountPoint} (код 0x{result:X8}). Возможно, буква занята.");
            }

            NotifyExplorerDriveChanged();

            lock (_gate)
            {
                _live[connection.Id] = new LiveMount(connection, client, host);
                client = null;
                host = null;
            }

            SetStatus(connection, true, null);
        }
        catch (Exception ex)
        {
            host?.Dispose();
            client?.Dispose();
            SetStatus(connection, false, WinFspNative.FlattenException(ex));
        }
    }

    public void Unmount(Guid connectionId, bool raiseEvent = true)
    {
        LiveMount? existing;
        lock (_gate)
        {
            _live.TryGetValue(connectionId, out existing);
            _live.Remove(connectionId);
            _status.Remove(connectionId);
        }

        if (existing is not null)
        {
            try { existing.Host.Unmount(); } catch { /* ignore */ }
            try { existing.Host.Dispose(); } catch { /* ignore */ }
            try { existing.Client.Dispose(); } catch { /* ignore */ }
            NotifyExplorerDriveChanged();
            if (raiseEvent)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private static void NotifyExplorerDriveChanged()
    {
        try
        {
            // SHCNE_DRIVEADD | SHCNE_DRIVEREMOVED | SHCNF_FLUSH
            SHChangeNotify(0x00000100 | 0x00000080, 0x1000, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // ignore
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public async Task RemountAllAsync(
        IEnumerable<ConnectionRecord> connections,
        Func<ConnectionRecord, string?> passwordProvider,
        CancellationToken ct = default)
    {
        foreach (var connection in connections.Where(c => c.AutoConnect))
        {
            ct.ThrowIfCancellationRequested();
            await MountAsync(connection, passwordProvider(connection), ct).ConfigureAwait(false);
        }
    }

    public async Task HealthCheckAsync(CancellationToken ct = default)
    {
        List<LiveMount> snapshot;
        lock (_gate)
        {
            snapshot = _live.Values.ToList();
        }

        foreach (var mount in snapshot)
        {
            try
            {
                _ = await mount.Client.GetMetaAsync(ct).ConfigureAwait(false);
                SetStatus(mount.Connection, true, null);
            }
            catch (Exception ex)
            {
                SetStatus(mount.Connection, false, ex.Message);
            }
        }
    }

    public void Dispose()
    {
        List<Guid> ids;
        lock (_gate)
        {
            ids = _live.Keys.Concat(_status.Keys).Distinct().ToList();
        }

        foreach (var id in ids)
        {
            Unmount(id, raiseEvent: false);
        }
    }

    private void SetStatus(ConnectionRecord connection, bool ok, string? error)
    {
        lock (_gate)
        {
            _status[connection.Id] = new MountStatus(connection.Id, connection.DriveLetter, ok, error);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class LiveMount
    {
        public LiveMount(ConnectionRecord connection, SberDiskShareClient client, FileSystemHost host)
        {
            Connection = connection;
            Client = client;
            Host = host;
        }

        public ConnectionRecord Connection { get; }
        public SberDiskShareClient Client { get; }
        public FileSystemHost Host { get; }
    }
}

public sealed record MountStatus(Guid ConnectionId, string DriveLetter, bool Ok, string? Error);
