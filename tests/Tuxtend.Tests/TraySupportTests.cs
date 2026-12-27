namespace Tuxtend.Tests;

public class TraySupportTests
{
    [Theory]
    [InlineData("(true,)\n", true)]
    [InlineData(" true\n", true)]
    [InlineData("b true\n", true)]
    [InlineData("(false,)\n", false)]
    [InlineData(" false\n", false)]
    [InlineData("b false\n", false)]
    [InlineData("", null)]
    [InlineData("bogus", null)]
    [InlineData("true false", null)]
    public void ParseNameHasOwner_HandlesProbeFormats(string output, bool? expected)
    {
        Assert.Equal(expected, TraySupport.ParseNameHasOwner(output));
    }
}
