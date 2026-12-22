using System.Globalization;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>
/// What a builder step does, in the words a person would use: "Open Spotify and wait until it's
/// ready", not "Launch spotify; Wait for the window with process "Spotify" to appear".
/// </summary>
/// <remarks>
/// Only the builder's live preview reads these. The approval text — "Show every detail", Review,
/// <c>thirdkey explain</c> — stays <see cref="PlanRenderer"/>'s exact description of the compiled
/// plan, which is what the user is actually approving and what the golden previews pin. A summary
/// can therefore be friendly without being the thing anyone signs off on.
/// <para>
/// Pure and Windows-free like the rest of the catalog, so it is tested on Linux CI. An entry with
/// no summary here falls back to the renderer's wording rather than to nothing.
/// </para>
/// </remarks>
public static class CatalogSummaries
{
    private const int QuoteLimit = 40;

    /// <summary>Describe one step, or null if this entry has no plain-language summary.</summary>
    /// <param name="catalogId">The step's catalog entry.</param>
    /// <param name="value">A field's value, already defaulted; empty when unset.</param>
    /// <param name="policy">Supplies the names of picked apps. Null for the known apps only.</param>
    public static string? Describe(string catalogId, Func<string, string> value, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(value);

        var app = AppName(value("app"), policy ?? PolicyOptions.Default);

        return catalogId switch
        {
            "open_app" => $"Open {app}{ReadySuffix(value)}",
            "open_app_with_path" => $"Open {Leaf(value("path"), "a file or folder")} in {app}{ReadySuffix(value)}",
            "switch_to_app" => $"Switch to {app}",
            "close_app" => Bool(value("force"))
                ? $"Force {app} closed (asks you first)"
                : $"Close {app} (asks you first)",
            "maximize_window" => $"Maximize {app}",
            "minimize_window" => $"Minimize {app}",
            "snap_window" => value("position") == "maximized"
                ? $"Make {app} fill the {Screen(value("monitor"))}"
                : $"Move {app} to {Place(value("position"))}{OnScreen(value("monitor"))}",
            "open_folder" => $"Open the {Leaf(value("folder"), "chosen")} folder",
            "open_file" => $"Open {Leaf(value("file"), "a file")}",
            "pick_project_and_open" =>
                $"Ask which project in {Leaf(value("folder"), "a folder")} to open, then open it in {app}",
            "open_website" => $"Open {Host(value("url"))} in {Browser(value("browser"))}",
            "media_play_pause" => "Play or pause what's playing",
            "media_next" => "Skip to the next track",
            "media_previous" => "Go back to the previous track",
            "volume_up" => "Turn the volume up",
            "volume_down" => "Turn the volume down",
            "volume_mute" => "Mute or unmute the sound",
            "paste_snippet" => $"Paste {Quote(value("text"), "some text")}",
            "type_text" => $"Type {Quote(value("line"), "some text")}",
            "press_keys" => KeyPress.Parse(value("keys")) is { } keys
                ? $"Press {PlanRenderer.DescribeTrigger(new Trigger { Keys = keys })}"
                : "Press some keys",
            "ask_and_type" => $"Ask {Quote(value("prompt"), "for some text")}, then type the answer",
            "notify" => $"Show the message {Quote(value("message"), "you write")}",
            "change_wallpaper" => $"Set the desktop background to {Leaf(value("picture"), "a picture")}",
            "next_wallpaper" => "Show the next desktop background",
            "lock_pc" => "Lock the PC",
            "wait" => $"Wait {Seconds(value("seconds"))}",
            _ => null,
        };
    }

    private static string AppName(string name, PolicyOptions policy) =>
        CatalogApps.Find(name, policy)?.DisplayName ?? (name.Length > 0 ? name : "an app");

    private static string ReadySuffix(Func<string, string> value) =>
        Bool(value("waitUntilReady")) ? " and wait until it's ready" : "";

    private static bool Bool(string text) =>
        string.Equals(text.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The last part of a path — "Downloads", "notes.txt" — which is what people call it.</summary>
    private static string Leaf(string path, string fallback)
    {
        var trimmed = path.Trim().TrimEnd('\\', '/');

        if (trimmed.Length == 0)
        {
            return fallback;
        }

        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        var leaf = cut >= 0 ? trimmed[(cut + 1)..] : trimmed;

        // "C:" alone, from a drive root.
        return leaf.Length > 0 ? leaf : trimmed;
    }

    private static string Host(string url)
    {
        var text = url.Trim();

        if (text.Length == 0)
        {
            return "a website";
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Host.Length > 0
            ? (uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host)
            : url.Trim();
    }

    private static string Browser(string value) => value switch
    {
        "chrome" => "Google Chrome",
        "firefox" => "Firefox",
        "edge" => "Microsoft Edge",
        _ => "your default browser",
    };

    private static string Place(string value) => value switch
    {
        "right_half" => "the right half",
        "top_half" => "the top half",
        "bottom_half" => "the bottom half",
        "top_left_quarter" => "the top left corner",
        "top_right_quarter" => "the top right corner",
        "bottom_left_quarter" => "the bottom left corner",
        "bottom_right_quarter" => "the bottom right corner",
        "centered" => "the middle",
        _ => "the left half",
    };

    private static string Screen(string value) => value switch
    {
        "primary" => "main screen",
        "secondary" => "second screen",
        _ => "screen",
    };

    private static string OnScreen(string value) =>
        value is "primary" or "secondary" ? $" of the {Screen(value)}" : "";

    private static string Quote(string text, string fallback)
    {
        // One line, and short: the preview is a summary, and a pasted paragraph would swamp it.
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (line.Length == 0)
        {
            return fallback;
        }

        return line.Length > QuoteLimit
            ? $"\u201c{line[..(QuoteLimit - 1)].TrimEnd()}\u2026\u201d"
            : $"\u201c{line}\u201d";
    }

    private static string Seconds(string text)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var s))
        {
            return "a moment";
        }

        var shown = s.ToString("0.##", CultureInfo.InvariantCulture);
        return s == 1 ? "1 second" : $"{shown} seconds";
    }
}
