using System.Diagnostics;
using Thirdkey.Engine.Platform;

namespace Thirdkey.Windows;

/// <summary>Process launch, lookup and termination.</summary>
public sealed class WindowsProcesses(AppResolver resolver) : IProcesses
{
    private const int NeedsElevation = 740;

    public ValueTask<AppResolution> ResolveAsync(string logicalName, CancellationToken cancellationToken) =>
        ValueTask.FromResult(resolver.ResolveForLaunch(logicalName));

    public ValueTask LaunchStoreAppAsync(string storeId, CancellationToken cancellationToken)
    {
        StoreApps.Launch(storeId);
        return ValueTask.CompletedTask;
    }

    public ValueTask LaunchAsync(
        string executablePath,
        IReadOnlyList<string> argv,
        string? workingDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(argv);

        var start = new ProcessStartInfo
        {
            FileName = executablePath,

            // The load-bearing line. ArgumentList passes each element as a separate argument,
            // and UseShellExecute stays false, so nothing on this path is ever parsed as a
            // command line. A plan variable containing "; del /q *" is an argument, not a
            // command — which is why the DSL can afford to have no shell primitive at all.
            UseShellExecute = false,
        };

        foreach (var argument in argv)
        {
            start.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            start.WorkingDirectory = workingDirectory;
        }

        try
        {
            using var process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == NeedsElevation)
        {
            throw new InvalidOperationException(
                "This app needs administrator rights, and Thirdkey does not have them. Open it yourself.", ex);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<bool> IsRunningAsync(string processName, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Count(processName) > 0);

    public ValueTask<int> CountAsync(string processName, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Count(processName));

    public ValueTask<int> TerminateAsync(
        string processName, bool force, CancellationToken cancellationToken)
    {
        var acted = 0;

        foreach (var process in Process.GetProcessesByName(Trim(processName)))
        {
            using (process)
            {
                try
                {
                    if (force)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    else
                    {
                        // Ask the main window to close so the application can save. Only fall
                        // back to Kill when it has no window to ask.
                        if (!process.CloseMainWindow())
                        {
                            process.Kill();
                        }
                    }

                    acted++;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Already gone, or protected. The postcondition is what decides whether the
                    // action succeeded, so swallowing here does not hide a failure.
                }
            }
        }

        return ValueTask.FromResult(acted);
    }

    /// <summary>
    /// How many processes carry this name. Counted the same way termination selects them, so the
    /// number in the confirmation prompt is the number that will be killed.
    /// </summary>
    private static int Count(string processName)
    {
        var running = Process.GetProcessesByName(Trim(processName));
        try
        {
            return running.Length;
        }
        finally
        {
            foreach (var process in running)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// Process.GetProcessesByName wants the name without the extension, and plans write both.
    /// </summary>
    private static string Trim(string processName) =>
        processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;
}
