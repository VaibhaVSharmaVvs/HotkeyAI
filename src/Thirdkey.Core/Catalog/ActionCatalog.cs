using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Catalog;

/// <summary>
/// The builder's actions: everyday things a person wants a hotkey to do, each compiling to DSL
/// primitives the engine already executes.
/// </summary>
/// <remarks>
/// <para>
/// Only actions the engine can do today are here, plus <c>wait</c> for multi-step sequences. Entries
/// that need a new primitive (wallpaper, <c>open_url</c>, lock) arrive with that primitive.
/// </para>
/// <para>
/// Each entry makes the choices a plan author would otherwise have to know to make: the execution
/// hierarchy (<c>launch_process</c> with <c>argv</c> over keystrokes, <c>send_appcommand</c> over
/// focusing a player), an <c>expect</c> only where one of the five postconditions genuinely
/// confirms the effect, and timeouts inside the policy bounds and the 120-second run cap. Steps
/// with nothing honest to check are left unverified rather than given a check that proves nothing.
/// </para>
/// </remarks>
public static class ActionCatalog
{
    // Timeouts. Launches get long enough for a cold start of a heavy app; window operations are
    // quick or not happening; prompts leave the user a minute, inside the 120-second run cap.
    private const int LaunchMs = 15_000;
    private const int ReadyMs = 20_000;
    private const int WindowMs = 5_000;
    private const int CloseMs = 10_000;
    private const int OpenMs = 10_000;
    private const int PromptMs = 60_000;

    private static readonly FieldDefinition WaitUntilReady =
        new("waitUntilReady", "Wait until it's ready", FieldKind.Bool)
        {
            Required = false,
            Default = "true",
            NeedsProcess = true,
            Help = "Waits for its window before the next step runs.",
        };

    /// <summary>Every entry, in picker order.</summary>
    public static IReadOnlyList<CatalogEntry> All { get; } =
    [
        new()
        {
            Id = "open_app",
            Version = 1,
            Group = CatalogGroup.Apps,
            Title = "Open an app",
            Description = "Start an app, or bring up the one that is already running.",
            Keywords = ["launch", "start", "run", "program", "application", "software"],
            Fields = [App("app", "App"), WaitUntilReady],
            Build = c => Launch(c, argv: [], argvField: null),
        },
        new()
        {
            Id = "open_app_with_path",
            Version = 1,
            Group = CatalogGroup.Apps,
            Title = "Open a file or folder in an app",
            Description = "Start an app with a file or folder, such as a project in your editor.",
            Keywords = ["launch", "start", "project", "document", "editor", "workspace", "directory"],
            Fields = [App("app", "App") with { TakesPath = true }, new("path", "File or folder", FieldKind.Path), WaitUntilReady],
            Build = c => Launch(c, argv: [c.Value("path")], argvField: "path"),
        },
        new()
        {
            Id = "switch_to_app",
            Version = 1,
            Group = CatalogGroup.Apps,
            Title = "Switch to an app",
            Description = "Bring the app's window to the front.",
            Keywords = ["focus", "show", "activate", "window", "bring", "front", "alt", "tab"],
            Fields = [App("app", "App", needsProcess: true)],
            Build = c =>
            {
                var process = ProcessOf(c);
                return
                [
                    new(
                        new FocusWindowAction
                        {
                            Id = c.Id(0),
                            Selector = new WindowSelector { ProcessName = process },
                            TimeoutMs = WindowMs,
                            OnError = c.OnError,
                            Expect = new ForegroundProcessIsExpectation { ProcessName = process },
                        },
                        [new("/selector", "app"), new("/expect", "app")]),
                ];
            },
        },
        new()
        {
            Id = "close_app",
            Version = 1,
            Group = CatalogGroup.Apps,
            Title = "Close an app",
            Description = "Close every window of the app. Asks you to confirm each time it runs.",
            Keywords = ["quit", "exit", "end", "stop", "kill", "shut"],
            Fields =
            [
                App("app", "App", needsProcess: true),
                new("force", "Force it closed", FieldKind.Bool)
                {
                    Required = false,
                    Default = "false",
                    Help = "Does not wait for the app to exit cleanly. Unsaved work is lost.",
                },
            ],
            // Unverified on purpose: no postcondition can say "this process is gone" (they assert
            // presence, never absence), and the engine's own report of how many it ended is the
            // honest record. The per-run confirmation is the executor's and is untouched here.
            Build = c =>
            [
                new(
                    new TerminateProcessAction
                    {
                        Id = c.Id(0),
                        ProcessName = ProcessOf(c),
                        Force = c.Flag("force"),
                        TimeoutMs = CloseMs,
                        OnError = c.OnError,
                    },
                    [new("/processName", "app"), new("/force", "force")]),
            ],
        },
        new()
        {
            Id = "maximize_window",
            Version = 1,
            Group = CatalogGroup.Windows,
            Title = "Maximize an app's window",
            Description = "Make the app's window fill the screen.",
            Keywords = ["full", "screen", "fullscreen", "bigger", "enlarge", "fill"],
            Fields = [App("app", "App", needsProcess: true)],
            // Unverified: window state is not one of the five checkable postconditions, and
            // window_exists would only prove the window was there beforehand.
            Build = c =>
            [
                new(
                    new MaximizeWindowAction
                    {
                        Id = c.Id(0),
                        Selector = new WindowSelector { ProcessName = ProcessOf(c) },
                        TimeoutMs = WindowMs,
                        OnError = c.OnError,
                    },
                    [new("/selector", "app")]),
            ],
        },
        new()
        {
            Id = "minimize_window",
            Version = 1,
            Group = CatalogGroup.Windows,
            Title = "Minimize an app's window",
            Description = "Send the app's window to the taskbar.",
            Keywords = ["hide", "smaller", "shrink", "taskbar"],
            Fields = [App("app", "App", needsProcess: true)],
            Build = c =>
            [
                new(
                    new MinimizeWindowAction
                    {
                        Id = c.Id(0),
                        Selector = new WindowSelector { ProcessName = ProcessOf(c) },
                        TimeoutMs = WindowMs,
                        OnError = c.OnError,
                    },
                    [new("/selector", "app")]),
            ],
        },
        new()
        {
            Id = "open_folder",
            Version = 1,
            Group = CatalogGroup.Files,
            Title = "Open a folder",
            Description = "Open a folder in File Explorer.",
            Keywords = ["directory", "explorer", "files", "downloads", "documents", "show"],
            Fields = [new("folder", "Folder", FieldKind.Folder)],
            // Unverified: path_exists would only restate that the folder was there to open.
            Build = c => [OpenPath(c, "folder")],
        },
        new()
        {
            Id = "open_file",
            Version = 1,
            Group = CatalogGroup.Files,
            Title = "Open a file",
            Description = "Open a file in the app Windows uses for it. Programs and scripts are refused.",
            Keywords = ["document", "pdf", "picture", "photo", "spreadsheet", "launch"],
            Fields = [new("file", "File", FieldKind.File)],
            Build = c => [OpenPath(c, "file")],
        },
        new()
        {
            Id = "pick_project_and_open",
            Version = 1,
            Group = CatalogGroup.Files,
            Title = "Pick a project and open it",
            Description = "List the folders in a folder, let you pick one, and open it in an app.",
            Keywords = ["choose", "select", "list", "code", "repository", "folder"],
            Fields =
            [
                new("folder", "Folder that holds your projects", FieldKind.Folder),
                App("app", "Open it in") with { Default = "vscode", TakesPath = true },
            ],
            Build = c =>
            {
                var candidates = c.Variable("folders", VariableType.PathList);
                var chosen = c.Variable("chosen", VariableType.Path);
                var app = CatalogApps.Find(c.Value("app"), c.Policy);
                var process = app is { ConfirmsLaunch: true } ? app.ProcessName : null;

                return
                [
                    new(
                        new ListDirectoriesAction
                        {
                            Id = c.Id(0),
                            Path = c.Value("folder"),
                            Depth = 1,
                            Into = candidates,
                            TimeoutMs = OpenMs,
                            OnError = c.OnError,
                        },
                        [new("/path", "folder")]),
                    new(
                        new ShowPickerAction
                        {
                            Id = c.Id(1),
                            Source = candidates,
                            Prompt = "Open which folder?",
                            Into = chosen,
                            TimeoutMs = PromptMs,
                            OnError = c.OnError,
                        },
                        [new("/source", "folder")]),
                    new(
                        new LaunchProcessAction
                        {
                            Id = c.Id(2),
                            App = c.Value("app"),
                            Argv = ["${" + chosen + "}"],
                            TimeoutMs = LaunchMs,
                            OnError = c.OnError,
                            Expect = process is null
                                ? null
                                : new ProcessRunningExpectation
                                {
                                    ProcessName = process,
                                    WithinMs = LaunchMs,
                                },
                        },
                        [new("/app", "app"), new("/argv", "app"), new("/expect", "app")]),
                ];
            },
        },
        new()
        {
            Id = "open_website",
            Version = 1,
            Group = CatalogGroup.Web,
            Title = "Open a website",
            Description = "Open a web address in the browser you choose.",
            Keywords = ["browser", "internet", "url", "link", "web", "page", "site", "online", "search"],
            Fields =
            [
                new("url", "Web address", FieldKind.Url),
                new("browser", "Browser", FieldKind.Choice)
                {
                    Default = "edge",
                    OptionsAreApps = true,
                    Options =
                    [
                        new("edge", "Microsoft Edge"),
                        new("chrome", "Google Chrome"),
                        new("firefox", "Firefox"),
                    ],
                },
            ],
            // A named browser because the engine has no "open in the default browser" primitive
            // yet: open_path takes filesystem paths under an allowed root, not URLs.
            Build = c =>
            {
                var browser = c.Value("browser");
                var process = CatalogApps.Find(browser)?.ProcessName;

                return
                [
                    new(
                        new LaunchProcessAction
                        {
                            Id = c.Id(0),
                            App = browser,
                            Argv = [c.Value("url")],
                            TimeoutMs = LaunchMs,
                            OnError = c.OnError,
                            Expect = process is null
                                ? null
                                : new ProcessRunningExpectation
                                {
                                    ProcessName = process,
                                    WithinMs = LaunchMs,
                                },
                        },
                        [new("/argv", "url"), new("/app", "browser"), new("/expect", "browser")]),
                ];
            },
        },
        Media(
            "media_play_pause", "Play / Pause", "Play or pause whatever is playing.", AppCommand.MediaPlayPause,
            ["music", "song", "audio", "video", "resume", "stop", "start"]),
        Media(
            "media_next", "Next track", "Skip to the next track.", AppCommand.MediaNextTrack,
            ["music", "song", "skip", "forward"]),
        Media(
            "media_previous", "Previous track", "Go back to the previous track.", AppCommand.MediaPreviousTrack,
            ["music", "song", "back", "rewind", "last"]),
        Media(
            "volume_up", "Volume up", "Turn the volume up a step.", AppCommand.VolumeUp,
            ["sound", "audio", "louder", "increase", "raise"]),
        Media(
            "volume_down", "Volume down", "Turn the volume down a step.", AppCommand.VolumeDown,
            ["sound", "audio", "quieter", "lower", "decrease", "reduce"]),
        Media(
            "volume_mute", "Mute / unmute", "Mute or unmute the sound.", AppCommand.VolumeMute,
            ["sound", "audio", "silence", "silent", "quiet", "volume"]),
        new()
        {
            Id = "paste_snippet",
            Version = 1,
            Group = CatalogGroup.Text,
            Title = "Paste a snippet",
            Description = "Put text on the clipboard, replacing what is there, and paste it with Ctrl+V.",
            Keywords = ["type", "write", "insert", "template", "signature", "email", "address", "phrase", "copy", "clipboard"],
            Fields = [new("text", "Text", FieldKind.Text)],
            // The clipboard write is verified exactly; the paste is not, because nothing can see
            // what the focused window did with Ctrl+V. Clipboard + paste rather than type_text so a
            // long snippet lands at once and keeps its formatting in apps that autocomplete.
            Build = c =>
            [
                new(
                    new SetClipboardAction
                    {
                        Id = c.Id(0),
                        Text = c.Value("text"),
                        OnError = c.OnError,
                        Expect = new ClipboardMatchesExpectation { Exactly = c.Value("text") },
                    },
                    [new("/text", "text"), new("/expect", "text")]),
                new(
                    new SendKeysAction
                    {
                        Id = c.Id(1),
                        Keys = [KeyName.Ctrl, KeyName.V],
                        OnError = c.OnError,
                    }),
            ],
        },
        new()
        {
            Id = "ask_and_type",
            Version = 1,
            Group = CatalogGroup.Text,
            Title = "Ask me for text, then type it",
            Description = "Show a box to type into, then type what you entered into the window you were in.",
            Keywords = ["write", "enter", "input", "prompt", "question", "fill"],
            Fields =
            [
                new("prompt", "Question to ask", FieldKind.Text) { Default = "Text to type" },
            ],
            Build = c =>
            {
                var typed = c.Variable("text", VariableType.Text);
                return
                [
                    new(
                        new ShowInputAction
                        {
                            Id = c.Id(0),
                            Prompt = c.Value("prompt"),
                            Into = typed,
                            TimeoutMs = PromptMs,
                            OnError = c.OnError,
                        },
                        [new("/prompt", "prompt")]),
                    new(
                        new TypeTextAction
                        {
                            Id = c.Id(1),
                            Text = "${" + typed + "}",
                            OnError = c.OnError,
                        }),
                ];
            },
        },
        new()
        {
            Id = "notify",
            Version = 1,
            Group = CatalogGroup.System,
            Title = "Show a notification",
            Description = "Show a short message in the corner of the screen.",
            Keywords = ["message", "alert", "popup", "reminder", "remind", "toast", "tell"],
            Fields =
            [
                new("message", "Message", FieldKind.Text),
                new("level", "Style", FieldKind.Choice)
                {
                    Default = "info",
                    Options =
                    [
                        new("info", "Information"),
                        new("warning", "Warning"),
                        new("error", "Error"),
                    ],
                },
            ],
            Build = c =>
            [
                new(
                    new NotifyAction
                    {
                        Id = c.Id(0),
                        Message = c.Value("message"),
                        Level = c.Value("level") switch
                        {
                            "warning" => NotifyLevel.Warning,
                            "error" => NotifyLevel.Error,
                            _ => NotifyLevel.Info,
                        },
                        OnError = c.OnError,
                    },
                    [new("/message", "message"), new("/level", "level")]),
            ],
        },
        new()
        {
            Id = "wait",
            Version = 1,
            Group = CatalogGroup.Flow,
            Title = "Wait",
            Description = "Pause before the next step, for apps that need a moment after opening.",
            Keywords = ["pause", "delay", "sleep", "hold", "timer", "seconds"],
            Fields =
            [
                new("seconds", "Seconds", FieldKind.Seconds)
                {
                    Default = "1",
                    Help = "Between 0.01 and 30 seconds.",
                },
            ],
            Build = c =>
            [
                new(
                    new WaitAction
                    {
                        Id = c.Id(0),
                        DurationMs = c.Milliseconds("seconds"),
                        OnError = c.OnError,
                    },
                    [new("/durationMs", "seconds")]),
            ],
        },
    ];

    /// <summary>The entry with this id, or null.</summary>
    public static CatalogEntry? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    // ---------------------------------------------------------------------------------

    private static FieldDefinition App(string name, string label, bool needsProcess = false) =>
        new(name, label, FieldKind.App) { NeedsProcess = needsProcess };

    /// <summary>The checked app's process name. Only called where the field needs one.</summary>
    private static string ProcessOf(StepContext c) =>
        CatalogApps.Find(c.Value("app"), c.Policy)?.ProcessName
        ?? throw new InvalidOperationException(
            "An app field marked NeedsProcess reached Build without a process name.");

    /// <summary>
    /// Launch by logical app name, confirm the process started, and optionally wait for its
    /// window — the "open" half of nearly every multi-step automation.
    /// </summary>
    private static List<CompiledPrimitive> Launch(
        StepContext c, IReadOnlyList<string> argv, string? argvField)
    {
        var app = CatalogApps.Find(c.Value("app"), c.Policy);
        var process = app?.ProcessName;
        var fields = new List<FieldPointer> { new("/app", "app"), new("/expect", "app") };

        if (argvField is not null)
        {
            fields.Add(new("/argv", argvField));
        }

        var primitives = new List<CompiledPrimitive>
        {
            new(
                new LaunchProcessAction
                {
                    Id = c.Id(0),
                    App = c.Value("app"),
                    Argv = argv,
                    TimeoutMs = LaunchMs,
                    OnError = c.OnError,
                    Expect = process is null || app is not { ConfirmsLaunch: true }
                        ? null
                        : new ProcessRunningExpectation { ProcessName = process, WithinMs = LaunchMs },
                },
                fields),
        };

        if (!c.Flag("waitUntilReady"))
        {
            return primitives;
        }

        if (process is null)
        {
            c.Fail(
                "waitUntilReady",
                $"Thirdkey cannot tell which window belongs to {app?.DisplayName ?? c.Value("app")}, "
                + "so it cannot wait for it. Turn this off and add a Wait step after this one.");
            return primitives;
        }

        var selector = new WindowSelector { ProcessName = process };

        // The expect restates what wait_for_window waited for, which is honest here: the window
        // existing is exactly the effect this primitive exists to produce.
        primitives.Add(new(
            new WaitForWindowAction
            {
                Id = c.Id(1),
                Selector = selector,
                TimeoutMs = ReadyMs,
                OnError = c.OnError,
                Expect = new WindowExistsExpectation { Selector = selector },
            },
            [new("", "waitUntilReady"), new("/selector", "app"), new("/expect", "app")]));

        return primitives;
    }

    private static CompiledPrimitive OpenPath(StepContext c, string field) =>
        new(
            new OpenPathAction
            {
                Id = c.Id(0),
                Path = c.Value(field),
                TimeoutMs = OpenMs,
                OnError = c.OnError,
            },
            [new("/path", field)]);

    /// <summary>
    /// A system-wide media or volume key. Broadcast rather than aimed at a player, which is the
    /// execution hierarchy in miniature, and unverified because playback state is not observable.
    /// </summary>
    private static CatalogEntry Media(
        string id, string title, string description, AppCommand command, IReadOnlyList<string> keywords) =>
        new()
        {
            Id = id,
            Version = 1,
            Group = CatalogGroup.Media,
            Title = title,
            Description = description,
            Keywords = keywords,
            Fields = [],
            Build = c =>
            [
                new(new SendAppCommandAction { Id = c.Id(0), Command = command, OnError = c.OnError }),
            ],
        };
}
