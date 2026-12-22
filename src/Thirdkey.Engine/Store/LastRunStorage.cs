using System.Text.Json;
using System.Text.Json.Serialization;

namespace Thirdkey.Engine.Store;

/// <summary>What happened the last time an automation ran.</summary>
/// <param name="When">When it ended.</param>
/// <param name="Succeeded">Whether it got to the end.</param>
/// <param name="Unverified">How many actions ran without the engine confirming any effect.</param>
/// <param name="Steps">Which steps it ran, as <see cref="Execution.LastRuns.StepsKey"/> gives it.</param>
public sealed record LastRun(DateTimeOffset When, bool Succeeded, int Unverified, string Steps)
{
    /// <summary>Why it did not finish, in plain words, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The zero-based form step it stopped at, or null if that is not known.</summary>
    public int? FailedStep { get; init; }

    /// <summary>Whether the person ended it, rather than a step failing.</summary>
    public bool Stopped { get; init; }

    /// <summary>Zero-based form steps that failed and were set to keep going.</summary>
    public IReadOnlyList<int> SkippedSteps { get; init; } = [];

    /// <summary>The execution log. Empty for a run from before the app last started.</summary>
    /// <remarks>Not stored: the log file holds it already, and is deleted on a schedule.</remarks>
    [JsonIgnore]
    public string Transcript { get; init; } = "";
}

/// <summary>Where the last run of each automation is kept.</summary>
public interface ILastRunStorage
{
    /// <summary>The stored runs, by file name. Empty if there are none or they cannot be read.</summary>
    IReadOnlyDictionary<string, LastRun> Read();

    /// <summary>Replace what is stored.</summary>
    void Write(IReadOnlyDictionary<string, LastRun> runs);
}

/// <summary>
/// The last runs, as a plain JSON file.
/// </summary>
/// <remarks>
/// Plain, like the switched-off list: it says what happened and decides nothing about what may
/// run. A file that is missing or broken costs a line in the list and is logged.
/// </remarks>
public sealed class JsonLastRunStorage(string path, Action<string>? log = null) : ILastRunStorage
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public IReadOnlyDictionary<string, LastRun> Read()
    {
        try
        {
            if (File.Exists(path)
                && JsonSerializer.Deserialize<Dictionary<string, LastRun?>>(File.ReadAllText(path), Options) is { } runs)
            {
                return runs
                    .Where(r => r.Value is { Steps: not null, SkippedSteps: not null })
                    .ToDictionary(r => r.Key, r => r.Value!, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            log?.Invoke($"Could not read the last runs ({ex.Message}); starting without them.");
        }

        return new Dictionary<string, LastRun>(StringComparer.OrdinalIgnoreCase);
    }

    public void Write(IReadOnlyDictionary<string, LastRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        // Written beside it and moved into place, so a crash part way leaves the old file.
        var temporary = path + ".tmp";

        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(
                    runs.OrderBy(r => r.Key, StringComparer.Ordinal).ToDictionary(r => r.Key, r => r.Value), Options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Could not save the last runs: {ex.Message}");
        }
    }
}
