namespace Thirdkey.Core.Tests;

public sealed class LiveCountTests
{
    [Theory]
    [InlineData(0, 0, "No automations yet")]
    [InlineData(1, 1, "1 automation is on")]
    [InlineData(3, 3, "3 automations are on")]
    [InlineData(0, 1, "0 of 1 automation is on")]
    [InlineData(1, 3, "1 of 3 automations is on")]
    [InlineData(2, 3, "2 of 3 automations are on")]
    public void TheCountReadsAsASentence(int live, int total, string expected) =>
        Assert.Equal(expected, LiveCount.Describe(live, total));
}
