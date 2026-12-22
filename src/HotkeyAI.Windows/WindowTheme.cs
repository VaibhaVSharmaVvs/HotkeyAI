using System.Runtime.InteropServices;

namespace HotkeyAI.Windows;

/// <summary>
/// Makes a window's frame match the app's theme: the title bar, and the Mica backdrop.
/// </summary>
/// <remarks>
/// WPF draws the client area but the title bar belongs to the shell, so a dark window opens with
/// a white caption unless it asks otherwise. It reads as a rendering bug rather than a choice.
/// <para>
/// Every attribute here is advisory. Dark captions need Windows 10 20H1 and Mica needs Windows 11
/// 22H2; on anything older the call fails and the window simply keeps the default frame, which is
/// why the results are checked only where the caller needs to know.
/// </para>
/// </remarks>
public static partial class WindowTheme
{
    private const int UseImmersiveDarkMode = 20;
    private const int SystemBackdropType = 38;
    private const int BackdropMica = 2;

    /// <summary>The first build with <c>DWMWA_SYSTEMBACKDROP_TYPE</c>: Windows 11 22H2.</summary>
    private const int FirstMicaBuild = 22621;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(
        nint window, int attribute, in int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmExtendFrameIntoClientArea(nint window, in Margins margins);

    /// <summary>Ask the shell to draw this window's caption dark or light.</summary>
    public static void UseTitleBar(nint window, bool dark)
    {
        if (window == 0)
        {
            return;
        }

        var on = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(window, UseImmersiveDarkMode, in on, sizeof(int));
    }

    /// <summary>Whether this build of Windows can draw Mica at all.</summary>
    public static bool SupportsMica => Environment.OSVersion.Version.Build >= FirstMicaBuild;

    /// <summary>
    /// Put the Mica backdrop behind a window. True only if the shell accepted it.
    /// </summary>
    /// <remarks>
    /// Mica shows only through pixels the app leaves transparent, so on success the caller must
    /// clear its own background — and on failure must not, or an older Windows gets a black
    /// window. The frame is extended over the whole client area first, because DWM only paints a
    /// backdrop into frame it owns.
    /// </remarks>
    public static bool TryUseMica(nint window)
    {
        if (window == 0 || !SupportsMica)
        {
            return false;
        }

        var whole = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };

        if (DwmExtendFrameIntoClientArea(window, in whole) < 0)
        {
            return false;
        }

        var mica = BackdropMica;
        return DwmSetWindowAttribute(window, SystemBackdropType, in mica, sizeof(int)) >= 0;
    }
}
