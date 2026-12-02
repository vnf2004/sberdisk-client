namespace SberDisk.Fs.Tests;

public class MountManagerTests
{
    [Fact]
    public void EmptyManager_HasExpectedFlags()
    {
        using var mounts = new MountManager();

        Assert.Empty(mounts.GetStatuses());
        Assert.False(mounts.HasAnyConnections);
        Assert.False(mounts.HasFailures);
        Assert.False(mounts.AllHealthy);
    }

    [Fact]
    public void Unmount_UnknownId_DoesNotThrow()
    {
        using var mounts = new MountManager();
        mounts.Unmount(Guid.NewGuid());
        Assert.Empty(mounts.GetStatuses());
    }
}
