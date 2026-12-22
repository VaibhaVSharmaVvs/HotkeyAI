using System.Runtime.InteropServices;

namespace Thirdkey.Windows.Tests;

/// <summary>
/// The walk from a focused control outwards, on real windows. File Explorer itself is checked by hand:
/// BLD-RUN-25.
/// </summary>
public sealed class ExplorerFocusTests : IDisposable
{
    private delegate nint WindowProcedure(nint window, uint message, nint w, nint l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public string? Menu;
        public string Name;
    }

    [DllImport("user32.dll", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClass(ref WindowClass windowClass);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindow(
        uint extended, string className, string? title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern nint DefWindowProc(nint window, uint message, nint w, nint l);

    private const uint Child = 0x4000_0000;

    // Kept alive for as long as the class can be used.
    private static readonly WindowProcedure Procedure = DefWindowProc;

    private readonly nint top = CreateWindow(0, "Static", "Thirdkey test", 0, 0, 0, 100, 100, 0, 0, 0, 0);

    public void Dispose() => DestroyWindow(top);

    [Fact]
    public void ATextBoxInsideTheAddressBandIsTheAddressBar()
    {
        var windowClass = new WindowClass
        {
            Name = "Address Band Root",
            Procedure = Marshal.GetFunctionPointerForDelegate(Procedure),
        };
        RegisterClass(ref windowClass);

        var band = CreateWindow(0, "Address Band Root", null, Child, 0, 0, 50, 20, top, 1, 0, 0);
        var edit = CreateWindow(0, "Edit", null, Child, 0, 0, 50, 20, band, 2, 0, 0);

        Assert.NotEqual(0, edit);
        Assert.True(ExplorerFocus.IsAddressBar(edit, 0));
    }

    [Fact]
    public void ATextBoxAnywhereElseIsNot()
    {
        var edit = CreateWindow(0, "Edit", null, Child, 0, 0, 50, 20, top, 2, 0, 0);

        Assert.NotEqual(0, edit);
        Assert.False(ExplorerFocus.IsAddressBar(edit, 0));
    }

    [Fact]
    public void NoFocusIsNotTheAddressBar() => Assert.False(ExplorerFocus.IsAddressBar(0, 0));

    [Fact]
    public void AskingUiAutomationNeverThrows() =>
        // "Static" is neither a text box nor a list, so this goes all the way to UI Automation. Process 0
        // owns nothing, so the answer is always no.
        Assert.False(ExplorerFocus.IsAddressBar(top, 0));
}
