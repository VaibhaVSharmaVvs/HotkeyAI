using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Tests;

/// <summary>Which windows count as a terminal, and which key presses may still be sent there.</summary>
public sealed class TerminalInputTests
{
    [Theory]
    [InlineData("ConsoleWindowClass", "some-tool")]     // a console program owns its own window
    [InlineData("ConsoleWindowClass", null)]
    [InlineData("CASCADIA_HOSTING_WINDOW_CLASS", "WindowsTerminal")]
    [InlineData("cascadia_hosting_window_class", null)]
    [InlineData("mintty", "mintty")]
    [InlineData("HwndWrapper[powershell_ise]", "powershell_ise")]
    [InlineData("Window Class", "Alacritty")]
    [InlineData("Chrome_WidgetWin_1", "Hyper.exe")]
    public void ATerminalIsRecognised(string className, string? processName) =>
        Assert.True(TerminalInput.IsTerminal(className, processName));

    [Theory]
    [InlineData("Notepad", "Notepad")]
    [InlineData("Chrome_WidgetWin_1", "chrome")]
    [InlineData("Chrome_WidgetWin_1", "Code")]
    [InlineData("CabinetWClass", "explorer")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void AnythingElseIsNot(string? className, string? processName) =>
        Assert.False(TerminalInput.IsTerminal(className, processName));

    [Theory]
    [InlineData(KeyName.Alt, KeyName.Tab)]
    [InlineData(KeyName.Shift, KeyName.Alt, KeyName.Tab)]
    [InlineData(KeyName.Win, KeyName.D)]
    [InlineData(KeyName.Win, KeyName.Left)]
    public void SwitchingWindowsIsAllowed(params KeyName[] keys) =>
        Assert.True(TerminalInput.IsWindowChord(keys));

    [Theory]
    [InlineData(KeyName.Enter)]
    [InlineData(KeyName.Up)]
    [InlineData(KeyName.Tab)]
    [InlineData(KeyName.Ctrl, KeyName.V)]
    [InlineData(KeyName.Ctrl, KeyName.Shift, KeyName.V)]
    [InlineData(KeyName.Shift, KeyName.Insert)]
    [InlineData(KeyName.Ctrl, KeyName.M)]
    [InlineData(KeyName.Win, KeyName.V)]
    [InlineData(KeyName.Alt, KeyName.Space)]
    public void AnythingATerminalWouldActOnIsNot(params KeyName[] keys) =>
        Assert.False(TerminalInput.IsWindowChord(keys));
}
