namespace Thirdkey.Core.Policy;

/// <summary>
/// Which arguments <c>launch_process</c> may pass to a program.
/// </summary>
/// <remarks>
/// <para>
/// Part of safety control 2. Passing arguments as a list stops them being parsed as a command line
/// on the way to a program, but says nothing about what the program does with them. This keeps
/// "there is no shell action" true for programs that would run an argument as a command.
/// </para>
/// <list type="bullet">
/// <item>Shells, terminals and script hosts take no arguments. They still open as a plain window,
/// and <c>terminal</c> also takes a starting folder.</item>
/// <item>File Explorer takes one full path, under the same rule as <c>open_path</c>.</item>
/// <item>Known apps take files, folders and addresses, plus a short list of options. An allowlist,
/// because browsers and Electron apps have hundreds of options and add more.</item>
/// <item>Any other program, which only a path under an allowed root can name, is unrestricted: its
/// options cannot be known here.</item>
/// </list>
/// <para>
/// Checked twice, like every path: by the validator on what the plan says, and by the executor on
/// the resolved program and the interpolated arguments. Refusals name an argument by position and
/// never quote it, because at run time it may hold clipboard text and a refusal is logged.
/// </para>
/// </remarks>
public static class LaunchArguments
{
    /// <summary>Programs, by logical or file name, that treat an argument as something to run.</summary>
    private static readonly HashSet<string> NoArguments = new(StringComparer.OrdinalIgnoreCase)
    {
        "powershell", "pwsh", "powershell_ise", "cmd", "conhost", "openconsole",
        "bash", "sh", "zsh", "dash", "fish", "nu", "busybox", "wsl", "git-bash", "git-cmd",
        "mintty", "alacritty", "wezterm", "wezterm-gui", "conemu", "conemu64", "ssh",
        "wscript", "cscript", "mshta", "rundll32", "regsvr32", "regasm", "regsvcs", "installutil",
        "msbuild", "msiexec", "forfiles", "schtasks", "wmic", "winget", "update",
        "python", "pythonw", "py", "pyw", "node", "deno", "bun", "ruby", "rubyw", "perl", "php",
        "autohotkey", "autohotkey32", "autohotkey64",
    };

    private static readonly HashSet<string> Terminals =
        new(StringComparer.OrdinalIgnoreCase) { "terminal", "wt", "windowsterminal" };

    private static readonly string[] ChromiumOptions =
    [
        "--new-window", "--new-tab", "--incognito", "--inprivate", "--guest", "--kiosk",
        "--start-maximized", "--start-fullscreen", "--app=", "--app-id=", "--profile-directory=",
    ];

    private static readonly string[] FirefoxOptions =
        ["-new-window", "-new-tab", "-private-window", "-private", "-url", "-search", "-kiosk", "-P"];

    private static readonly string[] EditorOptions =
    [
        "-n", "--new-window", "-r", "--reuse-window", "-g", "--goto", "-d", "--diff",
        "-a", "--add", "--profile", "--disable-extensions",
    ];

    /// <summary>
    /// The options each known app accepts, by logical name and by the file name it resolves to. An
    /// entry ending in <c>=</c> takes a value in the same argument.
    /// </summary>
    private static readonly Dictionary<string, string[]> Options =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["chrome"] = ChromiumOptions,
            ["edge"] = ChromiumOptions,
            ["msedge"] = ChromiumOptions,
            ["firefox"] = FirefoxOptions,
            ["vscode"] = EditorOptions,
            ["code"] = EditorOptions,
            ["cursor"] = EditorOptions,
            ["notepad"] = [],
            ["spotify"] = [],
            ["slack"] = [],
            ["teams"] = [],
            ["ms-teams"] = [],
            ["discord"] = [],
            ["outlook"] = [],
            ["olk"] = [],
            ["obsidian"] = [],
        };

    /// <summary>Whether a program may be started with these arguments.</summary>
    /// <param name="program">A logical app name, or the path of an executable.</param>
    /// <param name="argv">The arguments, one per element.</param>
    /// <param name="interpolated">
    /// True once variables have been replaced. Before that, a part that depends on a variable is
    /// left for the run-time check.
    /// </param>
    /// <param name="reason">Why it was refused, when it was.</param>
    public static bool IsAllowed(
        string program, IReadOnlyList<string> argv, bool interpolated, out string reason)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(argv);

        reason = "";

        if (argv.Count == 0)
        {
            return true;
        }

        var name = NameOf(program);

        if (Terminals.Contains(name))
        {
            if (argv.Count == 2
                && argv[0] is "-d" or "--startingDirectory"
                && IsPlainPath(argv[1], interpolated)
                // Windows Terminal reads a semicolon as the start of another command.
                && !argv[1].Contains(';', StringComparison.Ordinal))
            {
                return true;
            }

            reason = "Windows Terminal would run its arguments as a command, so a hotkey can only "
                + "open it on its own or in a starting folder: \"-d\", then a full folder path "
                + "with no semicolon in it.";
            return false;
        }

        if (RunsItsArguments(name))
        {
            reason = $"\"{name}\" would run its arguments as a command or script, so a hotkey can "
                + "only open it on its own. Remove the arguments. To start it in a folder, set "
                + "workingDirectory instead.";
            return false;
        }

        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase))
        {
            if (IsExplorerPath(argv, interpolated))
            {
                return true;
            }

            reason = "File Explorer can be given one full path to a folder or document, or "
                + "\"/select,\" and a full path. It would run a program, script or shortcut, so "
                + "those are refused, along with other options.";
            return false;
        }

        if (!Options.TryGetValue(name, out var options))
        {
            return true;
        }

        for (var i = 0; i < argv.Count; i++)
        {
            // Trimmed because Chromium trims an argument before deciding whether it is an option.
            // It also reads a leading "/" as one.
            var argument = argv[i].Trim();

            if (argument.Length == 0
                || argument[0] is not ('-' or '/')
                || options.Any(o => o.EndsWith('=')
                    ? argument.StartsWith(o, StringComparison.Ordinal)
                    : argument.Equals(o, StringComparison.Ordinal)))
            {
                continue;
            }

            reason = $"Argument {i + 1} is an option hotkeys may not pass to \"{name}\", because "
                + "some options make an app run other programs. "
                + (options.Length == 0
                    ? "Only files, folders and addresses are allowed here."
                    : "Allowed options: " + string.Join(", ", options) + ".");
            return false;
        }

        return true;
    }

    /// <summary>A logical name as it is, or an executable's file name without <c>.exe</c>.</summary>
    /// <remarks>
    /// Uses <see cref="WindowsPath"/> so that a trailing dot or space, which Windows drops, does not
    /// make one program look like another. Windows also adds a missing <c>.exe</c> itself.
    /// </remarks>
    private static string NameOf(string program)
    {
        var name = WindowsPath.FileName(program) ?? program;

        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".com", StringComparison.OrdinalIgnoreCase)
            ? name[..^4]
            : name;
    }

    private static bool RunsItsArguments(string name) =>
        NoArguments.Contains(name)
        // python3.12 and similar.
        || NoArguments.Contains(name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.'))
        // cmd runs a batch file, and parses the arguments again as it does.
        || name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
        // A short name such as PROGRA~1 hides which program this is.
        || (name.LastIndexOf('~') is >= 0 and var tilde
            && tilde + 1 < name.Length
            && char.IsAsciiDigit(name[tilde + 1]));

    private static bool IsExplorerPath(IReadOnlyList<string> argv, bool interpolated)
    {
        const string select = "/select,";

        // Selecting highlights an item in its folder and never opens it, so any file is fine.
        if (argv[0].StartsWith(select, StringComparison.OrdinalIgnoreCase))
        {
            var rest = argv[0][select.Length..];
            var target = argv.Count == 1 ? rest : argv.Count == 2 && rest.Length == 0 ? argv[1] : "";

            return IsPlainPath(target, interpolated)
                   && !target.Contains(',', StringComparison.Ordinal);
        }

        // Explorer splits its command line at commas, so each part has to pass on its own.
        return argv.Count == 1
               && IsPlainPath(argv[0], interpolated)
               && argv[0].Split(',').All(part => ShellOpen.IsAllowed(part, out _));
    }

    /// <summary>A full path with no quote in it, or one that depends on a variable not yet known.</summary>
    private static bool IsPlainPath(string value, bool interpolated) =>
        !value.Contains('"', StringComparison.Ordinal)
        && (WindowsPath.IsAbsolute(value)
            || (!interpolated && value.StartsWith("${", StringComparison.Ordinal)));
}
