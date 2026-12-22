namespace Thirdkey.Core.Catalog;

/// <summary>A ready-made automation to start from.</summary>
/// <param name="Description">What it does, and what is left to fill in.</param>
/// <param name="Draft">
/// The steps. The hotkey is always left for the person to choose: they know which keys they use.
/// </param>
public sealed record ExampleDraft(string Description, Draft Draft);

/// <summary>The examples offered to someone starting a new automation.</summary>
/// <remarks>
/// Drafts, not files in <c>examples/</c>. They open in the form, unsaved, so nothing here runs until
/// the person has read, tested and saved it like anything else they build.
/// </remarks>
public static class Examples
{
    /// <summary>The examples, simplest first.</summary>
    /// <param name="userFolder">The person's own folder, for the ones that open something in it.</param>
    public static IReadOnlyList<ExampleDraft> All(string userFolder) =>
    [
        Example(
            "Open a website",
            "Opens a page in your browser. You fill in the address.",
            Step("open_website")),
        Example(
            "Play music",
            "Opens Spotify and starts playing.",
            Step("open_app", ("app", "spotify"), ("waitUntilReady", "true")),
            Step("wait", ("seconds", "2")),
            Step("media_play_pause")),
        Example(
            "Two windows side by side",
            "Opens a browser and Notepad, and gives each half of the screen. Swap in your own apps.",
            Step("open_app", ("app", "edge"), ("waitUntilReady", "true")),
            Step("snap_window", ("app", "edge"), ("position", "left_half")),
            Step("open_app", ("app", "notepad"), ("waitUntilReady", "true")),
            Step("snap_window", ("app", "notepad"), ("position", "right_half"))),
        Example(
            "Sign off an email",
            "Pastes a closing line where you are typing. Add your name to it.",
            Step("paste_snippet", ("text", "Kind regards,\n"))),
        Example(
            "Open Downloads",
            "Opens your Downloads folder.",
            Step("open_folder", ("folder", userFolder.TrimEnd('\\') + @"\Downloads"))),
        Example(
            "New wallpaper",
            "Shows the next picture, if your background is a slideshow.",
            Step("next_wallpaper")),
        Example(
            "Lock my PC",
            "Locks the screen. Your apps keep running.",
            Step("lock_pc")),
    ];

    private static ExampleDraft Example(string name, string description, params DraftStep[] steps) =>
        new(description, new Draft { Name = name, Steps = steps });

    private static CatalogStep Step(string id, params (string Field, string Value)[] values) =>
        new(id, values.ToDictionary(v => v.Field, v => v.Value, StringComparer.Ordinal));
}
