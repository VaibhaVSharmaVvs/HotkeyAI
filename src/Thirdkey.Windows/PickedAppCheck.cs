using Thirdkey.Core.Policy;

namespace Thirdkey.Windows;

/// <summary>
/// Applies <see cref="PickedAppRules"/> to a real file, following links first.
/// </summary>
/// <remarks>
/// Used when an app is picked and again every time it is started. A folder can be turned into a link
/// to somewhere else after the pick, and a drive letter can be a network drive.
/// </remarks>
internal static class PickedAppCheck
{
    private static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");

    private static readonly Lazy<IReadOnlyList<string>> Blocked = new(FindBlocked);

    /// <summary>Why this app may not be used, or null if it may.</summary>
    internal static string? Refuse(PickedApp app)
    {
        if (PickedAppRules.Refuse(app, Blocked.Value) is { } refusal)
        {
            return refusal;
        }

        return app.Kind == PickedAppKind.Desktop && RealPath(app.Target) is { } real
            ? PickedAppRules.Refuse(app with { Target = real }, Blocked.Value)
            : null;
    }

    private static string? RealPath(string path)
    {
        const string network = @"UNC\";
        var real = new WindowsRealPath().Resolve(path);

        return real is not null && real.StartsWith(network, StringComparison.Ordinal)
            ? @"\\" + real[network.Length..]
            : real;
    }

    private static List<string> FindBlocked()
    {
        string?[] folders =
        [
            KnownFolder(Downloads),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
        ];

        // Each under its real path too: the temporary folder is often given in its short 8.3 form.
        return
        [
            .. folders
                .SelectMany(f => new[] { f, f is null ? null : RealPath(f) })
                .OfType<string>()
                .Where(WindowsPath.IsAbsolute)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private static string? KnownFolder(Guid id)
    {
        if (Native.SHGetKnownFolderPath(id, 0, 0, out var pointer) != 0)
        {
            return null;
        }

        try
        {
            return System.Runtime.InteropServices.Marshal.PtrToStringUni(pointer);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem(pointer);
        }
    }
}
