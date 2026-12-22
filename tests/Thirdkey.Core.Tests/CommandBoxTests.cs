using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Tests;

/// <summary>Which programs run what is typed into them, and which key presses open one.</summary>
public sealed class CommandBoxTests
{
    [Theory]
    [InlineData("SearchHost")]
    [InlineData("searchhost.exe")]
    [InlineData("StartMenuExperienceHost")]
    [InlineData("SearchApp")]
    public void StartAndSearchAreRecognised(string processName) =>
        Assert.True(CommandBox.IsLauncher(processName));

    [Theory]
    [InlineData("explorer")]
    [InlineData("notepad")]
    [InlineData("")]
    [InlineData(null)]
    public void AnythingElseIsNot(string? processName) => Assert.False(CommandBox.IsLauncher(processName));

    [Theory]
    [InlineData(KeyName.Win)]
    [InlineData(KeyName.Esc, KeyName.Ctrl)]
    [InlineData(KeyName.Win, KeyName.R)]
    [InlineData(KeyName.Win, KeyName.S)]
    [InlineData(KeyName.Win, KeyName.X)]
    public void TheseKeysOpenOne(params KeyName[] keys) => Assert.True(CommandBox.IsOpenedBy(keys));

    [Theory]
    [InlineData(KeyName.R)]
    [InlineData(KeyName.Ctrl, KeyName.S)]
    [InlineData(KeyName.Win, KeyName.D)]
    [InlineData(KeyName.Win, KeyName.Shift, KeyName.S)]
    public void TheseDoNot(params KeyName[] keys) => Assert.False(CommandBox.IsOpenedBy(keys));
}
