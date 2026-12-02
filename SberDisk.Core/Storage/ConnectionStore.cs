using System.Text.Json;

namespace SberDisk.Core.Storage;

public sealed class ConnectionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;
    private readonly object _gate = new();
    private List<ConnectionRecord> _items = [];

    public ConnectionStore(string? filePath = null)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SberDisk");
        Directory.CreateDirectory(dir);
        _filePath = filePath ?? Path.Combine(dir, "connections.json");
        Load();
    }

    public IReadOnlyList<ConnectionRecord> GetAll()
    {
        lock (_gate)
        {
            return _items.Select(Clone).ToList();
        }
    }

    public ConnectionRecord? Get(Guid id)
    {
        lock (_gate)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            return item is null ? null : Clone(item);
        }
    }

    public void Upsert(ConnectionRecord record)
    {
        lock (_gate)
        {
            var idx = _items.FindIndex(x => x.Id == record.Id);
            var copy = Clone(record);
            copy.ShareUrl = ShareLink.NormalizeShareUrl(copy.ShareUrl);
            copy.DriveLetter = NormalizeLetter(copy.DriveLetter);
            if (idx >= 0)
            {
                _items[idx] = copy;
            }
            else
            {
                _items.Add(copy);
            }

            SaveUnlocked();
        }
    }

    public bool Remove(Guid id)
    {
        lock (_gate)
        {
            var removed = _items.RemoveAll(x => x.Id == id) > 0;
            if (removed)
            {
                SaveUnlocked();
            }

            return removed;
        }
    }

    public static string NormalizeLetter(string letter)
    {
        letter = (letter ?? "").Trim().TrimEnd(':').ToUpperInvariant();
        if (letter.Length != 1 || letter[0] < 'A' || letter[0] > 'Z')
        {
            throw new ArgumentException("Буква диска должна быть A-Z.");
        }

        return letter;
    }

    private void Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_filePath))
            {
                _items = [];
                return;
            }

            var json = File.ReadAllText(_filePath);
            _items = JsonSerializer.Deserialize<List<ConnectionRecord>>(json, JsonOptions) ?? [];
        }
    }

    private void SaveUnlocked()
    {
        var json = JsonSerializer.Serialize(_items, JsonOptions);
        File.WriteAllText(_filePath, json);
    }

    private static ConnectionRecord Clone(ConnectionRecord source) => new()
    {
        Id = source.Id,
        DriveLetter = source.DriveLetter,
        ShareUrl = source.ShareUrl,
        AutoConnect = source.AutoConnect,
        ReadOnly = source.ReadOnly,
        DisplayName = source.DisplayName
    };
}
