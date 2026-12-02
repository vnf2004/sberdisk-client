using SberDisk.Core.Api;

namespace SberDisk.Core.Tests;

public class ShareMetaResponseTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("View", true)]
    [InlineData("ViewDownload", true)]
    [InlineData("Full", false)]
    [InlineData("full", false)]
    [InlineData("Upload", false)]
    [InlineData("ViewUpload", false)]
    public void IsReadOnly_ByMode(string? mode, bool expected)
    {
        var meta = new ShareMetaResponse { Mode = mode };
        Assert.Equal(expected, meta.IsReadOnly);
    }
}
