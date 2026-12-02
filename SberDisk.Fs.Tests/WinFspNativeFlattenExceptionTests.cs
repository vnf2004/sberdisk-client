namespace SberDisk.Fs.Tests;

public class WinFspNativeFlattenExceptionTests
{
    [Fact]
    public void FlattenException_Single_ReturnsMessage()
    {
        var ex = new InvalidOperationException("outer");
        Assert.Equal("outer", WinFspNative.FlattenException(ex));
    }

    [Fact]
    public void FlattenException_Chain_JoinsWithArrow()
    {
        var inner = new ArgumentException("inner");
        var mid = new InvalidOperationException("mid", inner);
        var outer = new Exception("outer", mid);

        Assert.Equal("outer → mid → inner", WinFspNative.FlattenException(outer));
    }
}
