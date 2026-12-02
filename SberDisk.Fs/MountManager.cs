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
        if (!WinFspPresence.IsInstalled())
        {
            SetStatus(connection, false, "WinFsp не установлен.");
            return;
        }

        SberDiskShareClient? client = null;
        FileSystemHost? host = null;
        try
        {
            Unmount(connection.Id, raiseEvent: false);

            var letter = ConnectionStore.NormalizeLetter(connection.DriveLetter);
            connection.DriveLetter = letter;

            var (connected, meta) = await SberDiskShareClient.ConnectAsync(connection.ShareUrl, password, ct)
                .ConfigureAwait(false);
            client = connected;

            var readOnly = connection.ReadOnly || meta.IsReadOnly;
            connection.ReadOnly = readOnly;
            connection.DisplayName = meta.Name;

            var fs = new SberDiskFileSystem(client, readOnly, meta.Name ?? "SberDisk");
            host = new FileSystemHost(fs);
            var mountPoint = letter + ":";
            var result = host.Mount(mountPoint);
            if (result < 0)
            {
                throw new InvalidOperationException(
                    $"Не удалось смонтировать {mountPoint} (код {result}). Возможно, буква занята.");
            }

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
            SetStatus(connection, false, ex.Message);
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
            if (raiseEvent)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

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
