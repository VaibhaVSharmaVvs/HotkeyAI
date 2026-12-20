using System.Text.Json;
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

        try
        {
            var directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                path,
                JsonSerializer.Serialize(
                    new Dictionary<string, int> { [MaxStepsKey] = settings.MaxSteps }, Options));

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Could not save settings: {ex.Message}");
            return $"Could not save settings: {ex.Message}";
        }
    }
}
