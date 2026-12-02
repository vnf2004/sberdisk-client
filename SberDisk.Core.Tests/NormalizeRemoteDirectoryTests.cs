using SberDisk.Core.Api;

namespace SberDisk.Core.Tests;

public class NormalizeRemoteDirectoryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("./")]
    public void NormalizeRemoteDirectory_EmptyOrDot_ReturnsRoot(string? path)
    {
        Assert.Equal("/", SberDiskShareClient.NormalizeRemoteDirectory(path));
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("///", "/")]
    [InlineData("/docs", "/docs")]
    [InlineData("/docs/", "/docs")]
    [InlineData("docs", "/docs")]
    [InlineData("docs/sub/", "/docs/sub")]
    [InlineData(@"docs\sub", "/docs/sub")]
    [InlineData(@"\docs\sub\", "/docs/sub")]
    public void NormalizeRemoteDirectory_NormalizesSeparatorsAndSlashes(string path, string expected)
    {
        Assert.Equal(expected, SberDiskShareClient.NormalizeRemoteDirectory(path));
    }
}
