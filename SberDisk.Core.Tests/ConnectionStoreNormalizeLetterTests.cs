using SberDisk.Core.Storage;

namespace SberDisk.Core.Tests;

public class ConnectionStoreNormalizeLetterTests
{
    [Theory]
    [InlineData("a", "A")]
    [InlineData("T", "T")]
    [InlineData("z:", "Z")]
    [InlineData("  b:  ", "B")]
    public void NormalizeLetter_Valid(string input, string expected)
    {
        Assert.Equal(expected, ConnectionStore.NormalizeLetter(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AA")]
    [InlineData("1")]
    [InlineData(":")]
    public void NormalizeLetter_Invalid_Throws(string? input)
    {
        Assert.Throws<ArgumentException>(() => ConnectionStore.NormalizeLetter(input!));
    }
}
