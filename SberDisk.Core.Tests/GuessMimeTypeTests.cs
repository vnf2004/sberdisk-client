using SberDisk.Core.Api;

namespace SberDisk.Core.Tests;

public class GuessMimeTypeTests
{
    [Theory]
    [InlineData("setup.EXE", "application/x-msdownload")]
    [InlineData("pkg.deb", "application/octet-stream")]
    [InlineData("a.zip", "application/zip")]
    [InlineData("doc.pdf", "application/pdf")]
    [InlineData("pic.PNG", "image/png")]
    [InlineData("pic.jpg", "image/jpeg")]
    [InlineData("pic.jpeg", "image/jpeg")]
    [InlineData("anim.gif", "image/gif")]
    [InlineData("notes.txt", "text/plain")]
    [InlineData("data.json", "application/json")]
    [InlineData("cfg.xml", "application/xml")]
    [InlineData("clip.mp4", "video/mp4")]
    [InlineData("unknown.bin", "application/octet-stream")]
    [InlineData("noext", "application/octet-stream")]
    public void GuessMimeType_KnownAndUnknown(string fileName, string expected)
    {
        Assert.Equal(expected, SberDiskShareClient.GuessMimeType(fileName));
    }
}
