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

    [Theory]
    [InlineData("Edit", "ComboBox", "ComboBoxEx32", "msctls_progress32", "Address Band Root", "ReBarWindow32")]
    [InlineData("TextBox", "PART_AutoSuggestBox", "FileExplorerAddressBarGrid")]
    public void TheAddressBarIsRecognised(params string[] around) => Assert.True(CommandBox.IsAddressBar(around));

    [Theory]
    [InlineData("TextBox", "FileExplorerSearchBox")]                         // searching a folder
    [InlineData("Edit", "DirectUIHWND", "SHELLDLL_DefView", "CabinetWClass")]  // renaming a file
    [InlineData]
    public void RenamingAndSearchingAreNot(params string[] around) => Assert.False(CommandBox.IsAddressBar(around));

    [Theory]
    [InlineData(true, KeyName.Ctrl, KeyName.C)]
    [InlineData(true, KeyName.Alt, KeyName.D)]
    [InlineData(true, KeyName.Win, KeyName.D)]
    [InlineData(true, KeyName.Esc)]
    [InlineData(false, KeyName.Enter)]
    [InlineData(false, KeyName.Down)]
    [InlineData(false, KeyName.C)]
    [InlineData(false, KeyName.Ctrl, KeyName.V)]
    [InlineData(false, KeyName.Ctrl, KeyName.M)]
    [InlineData(false, KeyName.Shift, KeyName.Insert)]
    public void OnlyKeysThatCannotRunAnythingAreSafeThere(bool safe, params KeyName[] keys) =>
        Assert.Equal(safe, CommandBox.IsSafeInAddressBar(keys));
}
