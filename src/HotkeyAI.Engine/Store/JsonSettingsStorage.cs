using System.Text.Json;
using System.Text.Json.Nodes;
using HotkeyAI.Core.Catalog;

namespace HotkeyAI.Engine.Store;

/// <summary>Where the agent's preferences are kept.</summary>
public interface ISettingsStorage
{
    /// <summary>The stored settings, or defaults for anything missing or unusable.</summary>
    AgentSettings Read();

    /// <summary>Store new settings.</summary>
    /// <returns>Null on success, or why they were not stored.</returns>
    string? Write(AgentSettings settings);
}

/// <summary>
/// The agent's preferences, as a plain JSON file.
/// </summary>
/// <remarks>
/// <para>
/// Plain and unprotected, like the switched-off list: a preference, not a permission. Nothing here
/// decides whether an automation may run — the step limit only shapes what the builder will add.
/// </para>
/// <para>
/// A missing file means defaults. A corrupt file, or a value outside its bounds, also means
/// defaults, and is logged: a broken preference must never stop the agent starting, and silently
/// "fixing" it without a trace would leave the user wondering why their setting reverted.
/// </para>
/// </remarks>
public sealed class JsonSettingsStorage(string path, Action<string>? log = null) : ISettingsStorage
{
    private const string MaxStepsKey = "maxSteps";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AgentSettings Read()
    {
        string text;

        try
        {
            if (!File.Exists(path))
            {
                return AgentSettings.Default;
            }

            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Could not read settings ({ex.Message}); using defaults.");
            return AgentSettings.Default;
        }

        try
        {
            using var document = JsonDocument.Parse(text);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                log?.Invoke("Settings file is not a JSON object; using defaults.");
                return AgentSettings.Default;
            }

            var settings = AgentSettings.Default;

            if (document.RootElement.TryGetProperty(MaxStepsKey, out var maxSteps))
            {
                if (maxSteps.ValueKind == JsonValueKind.Number
                    && maxSteps.TryGetInt32(out var value)
                    && BuilderSettings.CheckMaxSteps(value) is null)
                {
                    settings = settings with { MaxSteps = value };
                }
                else
                {
                    log?.Invoke(
                        $"Settings: {MaxStepsKey} is {maxSteps.GetRawText()}, which is not usable; "
                        + $"using the default of {BuilderSettings.DefaultMaxSteps}.");
                }
            }

            return settings;
        }
        catch (JsonException ex)
        {
            log?.Invoke($"Settings file is not valid JSON ({ex.Message}); using defaults.");
            return AgentSettings.Default;
        }
    }

    public string? Write(AgentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (BuilderSettings.CheckMaxSteps(settings.MaxSteps) is { } problem)
        {
            return problem;
        }

        // Keys this build does not own — written by a newer build, or by hand — are kept: the
        // existing object is updated in place rather than replaced. A file that is not a JSON
        // object is replaced, and logged, since Read already treats it as defaults.
        var root = new JsonObject();

        try
        {
            if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject existing)
            {
                root = existing;
            }
        }
        catch (JsonException ex)
        {
            log?.Invoke($"Settings file is not valid JSON ({ex.Message}); rewriting it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Could not read settings before saving: {ex.Message}");
            return $"Could not save settings: {ex.Message}";
        }

        root[MaxStepsKey] = settings.MaxSteps;

        // Written to a temporary file and moved into place, so a crash or a full disk mid-write
        // leaves the old file rather than a truncated one.
        var temporary = path + ".tmp";

        try
        {
            var directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(temporary, root.ToJsonString(Options));
            File.Move(temporary, path, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            log?.Invoke($"Could not save settings: {ex.Message}");
            return $"Could not save settings: {ex.Message}";
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Could not remove {file}: {ex.Message}");
        }
    }
}
