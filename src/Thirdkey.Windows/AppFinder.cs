using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Thirdkey.Core.Policy;

namespace Thirdkey.Windows;

/// <summary>
/// Finds the apps in this PC's Start menu, and turns a chosen program file into a pickable app.
/// </summary>
/// <remarks>
/// Finding an app gives nothing permission to open it. That happens only when the user picks one in
/// the builder and saves.
/// </remarks>
public static class AppFinder
{
    /// <summary>Every app that could be picked, by name. Takes a moment: call it off the UI thread.</summary>
    /// <param name="report">Told about a source that could not be read.</param>
    public static IReadOnlyList<PickedApp> Find(Action<string>? report = null)
    {
        IReadOnlyList<PickedApp> found = [];

        // The shell's objects expect a single-threaded apartment, which a pool thread is not.
        var thread = new Thread(() => found = FindAll(report ?? (_ => { })))
        {
            IsBackground = true,
            Name = "Thirdkey app finder",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return found;
    }

    /// <summary>The app for a program file the user browsed to, or why it cannot be used.</summary>
    public static (PickedApp? App, string? Refusal) FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string? described = null;

        try
        {
            described = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription;
        }
        catch (IOException)
        {
            // The check below says what is wrong with it.
        }

        var name = PickedApp.CleanName(described);
        var app = Desktop(name.Length > 0 ? name : Path.GetFileNameWithoutExtension(path), path, []);

        return PickedAppCheck.Refuse(app) is { } refusal ? (null, refusal)
            : !File.Exists(path) ? (null, "That file could not be found.")
            : (app, null);
    }

    /// <summary>Whether a picked app is still on this PC.</summary>
    public static bool IsInstalled(PickedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Kind == PickedAppKind.Store ? StoreApps.IsInstalled(app.Target) : File.Exists(app.Target);
    }

    private static PickedApp Desktop(string name, string path, IReadOnlyList<string> arguments) =>
        new(
            PickedApp.CleanName(name),
            PickedAppKind.Desktop,
            path,
            arguments,
            PickedAppRules.ProcessNameOf(path, arguments));

    private static List<PickedApp> FindAll(Action<string> report)
    {
        var found = new List<PickedApp>();

        // Separately, so that one failing still leaves the other.
        foreach (var (source, read) in new (string, Func<IEnumerable<PickedApp>>)[]
                 {
                     ("Start menu", FromStartMenu),
                     ("Store apps", FromStore),
                 })
        {
            try
            {
                found.AddRange(read());
            }
#pragma warning disable CA1031 // The shell can fail in many ways, and none should take the builder down.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                report($"[apps] {source} could not be read: {ex.Message}");
            }
        }

        return
        [
            .. found
                .Where(a => a.DisplayName.Length > 0 && PickedAppCheck.Refuse(a) is null)
                .DistinctBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase),
        ];
    }

    private static List<PickedApp> FromStore() =>
    [
        .. StoreApps.List().Select(a => new PickedApp(
            PickedApp.CleanName(a.Name), PickedAppKind.Store, a.Id, [], StoreApps.ProcessNameOf(a.Id))),
    ];

    private static List<PickedApp> FromStartMenu()
    {
        var found = new List<PickedApp>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };

        // Windows Installer shortcuts point at an icon file in here, not at the program.
        var installer = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Installer");

        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                     Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                 })
        {
            if (folder.Length == 0 || !Directory.Exists(folder))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(folder, "*.lnk", options))
            {
                var name = Path.GetFileNameWithoutExtension(file);

                if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)
                    || ReadShortcut(file) is not { } shortcut
                    || WindowsPath.IsUnder(shortcut.Target, installer)
                    || !File.Exists(shortcut.Target))
                {
                    continue;
                }

                found.Add(Desktop(name, shortcut.Target, shortcut.Arguments));
            }
        }

        return found;
    }

    /// <summary>What a shortcut starts, or null when it does not start a file or cannot be read.</summary>
    private static (string Target, IReadOnlyList<string> Arguments)? ReadShortcut(string file)
    {
        const int read = 0;
        const int longestPath = 1024;

        // Matches INFOTIPSIZE, the longest arguments Windows' own shortcut window accepts, with room.
        const int longestArguments = 4096;

        object? link = null;

        try
        {
            link = Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), throwOnError: true)!);

            ((IPersistFile)link!).Load(file, read);
            var shortcut = (IShellLink)link;

            var target = new StringBuilder(longestPath);
            if (shortcut.GetPath(target, target.Capacity, 0, 0) != 0 || target.Length == 0)
            {
                return null;
            }

            var arguments = new StringBuilder(longestArguments);
            if (shortcut.GetArguments(arguments, arguments.Capacity) < 0)
            {
                return null;
            }

            return (Environment.ExpandEnvironmentVariables(target.ToString()), Split(arguments.ToString()));
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        {
            // One damaged shortcut is not a reason to lose the rest.
            return null;
        }
        finally
        {
            if (link is not null)
            {
                Marshal.ReleaseComObject(link);
            }
        }
    }

    /// <summary>Split shortcut options the way Windows would before the program sees them.</summary>
    internal static IReadOnlyList<string> Split(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return [];
        }

        // The first item follows different quoting rules, so a placeholder takes that place.
        var pointer = Native.CommandLineToArgv("x " + arguments, out var count);

        if (pointer == 0)
        {
            return [];
        }

        try
        {
            return
            [
                .. Enumerable.Range(1, Math.Max(0, count - 1))
                    .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, i * nint.Size)) ?? ""),
            ];
        }
        finally
        {
            Native.LocalFree(pointer);
        }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, nint data, uint flags);

        [PreserveSig]
        int GetIDList(out nint list);

        [PreserveSig]
        int SetIDList(nint list);

        [PreserveSig]
        int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);

        [PreserveSig]
        int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);

        [PreserveSig]
        int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);

        [PreserveSig]
        int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string text);

        [PreserveSig]
        int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
    }
}
