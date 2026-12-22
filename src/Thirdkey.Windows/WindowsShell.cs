using System.Diagnostics;
using System.Runtime.InteropServices;
using Thirdkey.Engine.Platform;

namespace Thirdkey.Windows;

/// <summary>The default browser, the desktop background and the lock screen.</summary>
/// <remarks>No policy here: the executor has already checked every address and path.</remarks>
public sealed class WindowsShell : IShell
{
    private static readonly Guid DesktopWallpaper = new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");

    /// <summary>The background is set to a slideshow.</summary>
    private const int SlideshowConfigured = 0x2;

    private const int Forward = 0;

    public ValueTask OpenWebAddressAsync(string address, CancellationToken cancellationToken)
    {
        // UseShellExecute hands the address to whichever browser is the default.
        using var process = Process.Start(new ProcessStartInfo { FileName = address, UseShellExecute = true });
        return ValueTask.CompletedTask;
    }

    public ValueTask SetWallpaperAsync(string path, CancellationToken cancellationToken)
    {
        // No monitor means every monitor.
        WithWallpaper(w => Check(w.SetWallpaper(null, path), "Windows could not use that picture"));
        return ValueTask.CompletedTask;
    }

    public ValueTask<bool> NextWallpaperAsync(CancellationToken cancellationToken)
    {
        var advanced = false;

        WithWallpaper(w =>
        {
            Check(w.GetStatus(out var state), "Windows could not say whether the background is a slideshow");

            if ((state & SlideshowConfigured) != 0)
            {
                Check(w.AdvanceSlideshow(null, Forward), "Windows could not show the next background");
                advanced = true;
            }
        });

        return ValueTask.FromResult(advanced);
    }

    public ValueTask LockAsync(CancellationToken cancellationToken)
    {
        // Says only that the request was accepted. A policy that turns locking off makes it fail.
        if (!Native.LockWorkStation())
        {
            throw new InvalidOperationException(
                "Windows would not lock the PC: " + Marshal.GetPInvokeErrorMessage(Marshal.GetLastWin32Error()));
        }

        return ValueTask.CompletedTask;
    }

    private static void WithWallpaper(Action<IDesktopWallpaper> use)
    {
        var type = Type.GetTypeFromCLSID(DesktopWallpaper, throwOnError: true)!;
        var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(type)!;

        try
        {
            use(wallpaper);
        }
        finally
        {
            Marshal.ReleaseComObject(wallpaper);
        }
    }

    private static void Check(int result, string problem)
    {
        if (result < 0)
        {
            throw new InvalidOperationException(
                $"{problem}: {Marshal.GetExceptionForHR(result)?.Message ?? $"error 0x{result:X8}"}");
        }
    }

    /// <summary>
    /// Declared in full up to the last method used, because COM calls by position.
    /// </summary>
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig]
        int SetWallpaper(
            [MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);

        void GetWallpaper();

        void GetMonitorDevicePathAt();

        void GetMonitorDevicePathCount();

        void GetMonitorRect();

        void SetBackgroundColor();

        void GetBackgroundColor();

        void SetPosition();

        void GetPosition();

        void SetSlideshow();

        void GetSlideshow();

        void SetSlideshowOptions();

        void GetSlideshowOptions();

        [PreserveSig]
        int AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitor, int direction);

        [PreserveSig]
        int GetStatus(out int state);
    }
}
