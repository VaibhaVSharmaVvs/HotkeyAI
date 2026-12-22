using System.Runtime.InteropServices;

namespace Thirdkey.Windows.Tests;

/// <summary>The Run box is recognised from the real dialog, and other dialogs are not mistaken for it.</summary>
public sealed class RunDialogTests
{
    // Not exported by name, but the ordinal has been stable since Windows 95.
    [DllImport("shell32.dll", EntryPoint = "#61", CharSet = CharSet.Unicode)]
    private static extern void RunFileDlg(
        nint owner, nint icon, string? folder, string title, string? description, uint flags);

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint owner, string text, string title, uint type);

    [Fact]
    public void TheRealRunBoxIsRecognised() =>
        Assert.True(Shown(title => RunFileDlg(0, 0, null, title, null, 0)));

    [Fact]
    public void AnOrdinaryDialogIsNot() => Assert.False(Shown(title => _ = MessageBox(0, "Hello", title, 0)));

    /// <summary>Show a dialog on its own thread, ask about it, and close it.</summary>
    private static bool Shown(Action<string> show)
    {
        var title = $"Thirdkey test {Guid.NewGuid():N}";
        var thread = new Thread(() => show(title)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        nint window = 0;
        Assert.True(
            SpinWait.SpinUntil(
                () => (window = Native.FindWindowEx(0, 0, "#32770", title)) != 0 && Native.IsWindowVisible(window),
                TimeSpan.FromSeconds(10)),
            "The dialog did not open.");

        try
        {
            return WindowsInput.IsRunDialog(window, Native.GetWindowClass(window), "tests");
        }
        finally
        {
            Native.PostMessage(window, Native.WM_CLOSE, 0, 0);
            thread.Join(TimeSpan.FromSeconds(5));
        }
    }
}
