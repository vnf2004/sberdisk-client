namespace SberDisk.Core.Tests;

public class ShareLinkTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ExtractToken_Empty_Throws(string? input)
    {
        Assert.Throws<ArgumentException>(() => ShareLink.ExtractToken(input!));
    }

    [Theory]
    [InlineData("RM2p8poryfF2Rqe", "RM2p8poryfF2Rqe")]
    [InlineData("  RM2p8poryfF2Rqe  ", "RM2p8poryfF2Rqe")]
    [InlineData("RM2p8poryfF2Rqe/", "RM2p8poryfF2Rqe")]
    public void ExtractToken_RawToken_ReturnsToken(string input, string expected)
    {
        Assert.Equal(expected, ShareLink.ExtractToken(input));
    }

    [Theory]
    [InlineData("https://files.sberdisk.ru/s/RM2p8poryfF2Rqe", "RM2p8poryfF2Rqe")]
    [InlineData("https://files.sberdisk.ru/S/RM2p8poryfF2Rqe/", "RM2p8poryfF2Rqe")]
    [InlineData("https://files.sberdisk.ru/s/RM2p8poryfF2Rqe?x=1", "RM2p8poryfF2Rqe")]
    [InlineData("https://files.sberdisk.ru/s/RM2p8poryfF2Rqe#frag", "RM2p8poryfF2Rqe")]
    public void ExtractToken_AbsoluteShareUrl_ReturnsToken(string input, string expected)
    {
        Assert.Equal(expected, ShareLink.ExtractToken(input));
    }

    [Theory]
    [InlineData("files.sberdisk.ru/s/Token123", "Token123")]
    [InlineData("prefix/s/Token123?q=1#h", "Token123")]
    public void ExtractToken_RelativeWithSlashS_ReturnsToken(string input, string expected)
    {
        Assert.Equal(expected, ShareLink.ExtractToken(input));
    }

    [Fact]
    public void NormalizeShareUrl_AlwaysCanonical()
    {
        Assert.Equal(
            "https://files.sberdisk.ru/s/RM2p8poryfF2Rqe",
            ShareLink.NormalizeShareUrl("RM2p8poryfF2Rqe"));
        Assert.Equal(
            "https://files.sberdisk.ru/s/RM2p8poryfF2Rqe",
            ShareLink.NormalizeShareUrl("https://files.sberdisk.ru/s/RM2p8poryfF2Rqe/?x=1"));
    }
}
