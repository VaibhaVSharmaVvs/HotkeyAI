using System.Text.Json;
using System.Text.Json.Serialization;
using Thirdkey.Core.Policy;

namespace Thirdkey.Engine.Store;

/// <summary>The picked-apps list as bytes, before Windows encrypts it.</summary>
/// <remarks>
/// Here rather than beside the encryption so that reading damaged or edited content is tested on
/// Linux. Names are not written: <see cref="PickedApp.Name"/> is calculated from what is read, so
/// an entry changed in the file comes back under a different name.
/// </remarks>
public static class PickedAppsFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    private sealed record Entry(
        string? DisplayName, PickedAppKind Kind, string? Target, List<string?>? Arguments, string? ProcessName);

    public static byte[] Write(IEnumerable<PickedApp> apps) =>
        JsonSerializer.SerializeToUtf8Bytes(
            apps.Select(a => new Entry(a.DisplayName, a.Kind, a.Target, [.. a.Arguments], a.ProcessName)),
            Options);

    /// <summary>Read the list, leaving out any entry that is incomplete or would not be allowed today.</summary>
    /// <exception cref="JsonException">The content is not a picked-apps list at all.</exception>
    public static IReadOnlyList<PickedApp> Read(ReadOnlySpan<byte> content)
    {
        var apps = new List<PickedApp>();

        foreach (var entry in JsonSerializer.Deserialize<List<Entry?>>(content, Options) ?? [])
        {
            if (entry is not { DisplayName: { } display, Target: { } target }
                || (entry.Arguments ?? []).Contains(null))
            {
                continue;
            }

            var app = new PickedApp(
                PickedApp.CleanName(display),
                entry.Kind,
                target,
                [.. (entry.Arguments ?? []).OfType<string>()],
                string.IsNullOrWhiteSpace(entry.ProcessName) ? null : entry.ProcessName);

            if (PickedAppRules.Refuse(app, []) is null)
            {
                apps.Add(app);
            }
        }

        return apps;
    }
}
