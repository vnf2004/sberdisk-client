using SberDisk.Core.Storage;

namespace SberDisk.Core.Tests;

public class ConnectionStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _filePath;

    public ConnectionStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SberDisk.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _filePath = Path.Combine(_tempDir, "connections.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // ignore cleanup races
        }
    }

    [Fact]
    public void GetAll_NewStore_Empty()
    {
        var store = new ConnectionStore(_filePath);
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Upsert_AddAndGet_RoundTrip()
    {
        var store = new ConnectionStore(_filePath);
        var id = Guid.NewGuid();
        store.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "t:",
            ShareUrl = "RM2p8poryfF2Rqe",
            AutoConnect = true,
            ReadOnly = true,
            DisplayName = "Common"
        });

        var got = store.Get(id);
        Assert.NotNull(got);
        Assert.Equal(id, got!.Id);
        Assert.Equal("T", got.DriveLetter);
        Assert.Equal("https://files.sberdisk.ru/s/RM2p8poryfF2Rqe", got.ShareUrl);
        Assert.Equal("Common", got.DisplayName);
        Assert.True(got.AutoConnect);
        Assert.True(got.ReadOnly);
        Assert.Equal("RM2p8poryfF2Rqe", got.ShareToken);
    }

    [Fact]
    public void Upsert_SameId_Updates()
    {
        var store = new ConnectionStore(_filePath);
        var id = Guid.NewGuid();
        store.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "T",
            ShareUrl = "TokenA",
            DisplayName = "A"
        });
        store.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "U",
            ShareUrl = "TokenB",
            DisplayName = "B",
            ReadOnly = true
        });

        var all = store.GetAll();
        Assert.Single(all);
        Assert.Equal("U", all[0].DriveLetter);
        Assert.Equal("https://files.sberdisk.ru/s/TokenB", all[0].ShareUrl);
        Assert.Equal("B", all[0].DisplayName);
        Assert.True(all[0].ReadOnly);
    }

    [Fact]
    public void GetAll_ReturnsClones()
    {
        var store = new ConnectionStore(_filePath);
        var id = Guid.NewGuid();
        store.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "T",
            ShareUrl = "TokenA",
            DisplayName = "Original"
        });

        var list = store.GetAll();
        list[0].DisplayName = "Mutated";

        Assert.Equal("Original", store.Get(id)!.DisplayName);
    }

    [Fact]
    public void Remove_ExistingAndMissing()
    {
        var store = new ConnectionStore(_filePath);
        var id = Guid.NewGuid();
        store.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "T",
            ShareUrl = "TokenA"
        });

        Assert.True(store.Remove(id));
        Assert.False(store.Remove(id));
        Assert.Empty(store.GetAll());
    }

    [Fact]
    public void Persistence_ReloadFromDisk()
    {
        var id = Guid.NewGuid();
        var store1 = new ConnectionStore(_filePath);
        store1.Upsert(new ConnectionRecord
        {
            Id = id,
            DriveLetter = "T",
            ShareUrl = "TokenPersist",
            DisplayName = "Saved"
        });

        var store2 = new ConnectionStore(_filePath);
        var got = store2.Get(id);
        Assert.NotNull(got);
        Assert.Equal("Saved", got!.DisplayName);
        Assert.Equal("https://files.sberdisk.ru/s/TokenPersist", got.ShareUrl);
    }
}
