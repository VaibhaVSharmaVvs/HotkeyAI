using System.Text.RegularExpressions;

namespace Thirdkey.Core.Policy;

/// <summary>
/// Which programs may be picked, and what can be told about one from its file name.
/// </summary>
/// <remarks>
/// Part of safety control 2. Pure functions over text, so they are tested on Linux; the Windows
/// layer supplies the facts, such as where Downloads is and where a link really leads.
/// </remarks>
public static partial class PickedAppRules
{
    /// <summary>
    /// Programs whose job is to run other commands or scripts.
    /// </summary>
    /// <remarks>
    /// A plan may pass options to an app. For these, options are commands, so accepting one would be
    /// the shell action the DSL deliberately lacks. A list of names cannot be complete, and a copy
    /// under another name passes. The aim is to stop someone adding one without realising what it
    /// allows, not to stop someone determined to.
    /// </remarks>
    private static readonly HashSet<string> CommandTools = new(StringComparer.OrdinalIgnoreCase)
    {
        // Shells and terminals
        "cmd", "command", "powershell", "powershell_ise", "pwsh", "bash", "sh", "zsh", "wsl", "wslg", "ubuntu",
        "mintty", "git-bash", "git-cmd", "conhost", "openconsole", "wt", "windowsterminal", "conemu", "conemu64",
        "alacritty", "wezterm", "wezterm-gui",

        // Script and code runners
        "wscript", "cscript", "mshta", "python", "pythonw", "py", "pyw", "node", "deno", "bun", "ruby", "rubyw",
        "perl", "php", "java", "javaw", "dotnet", "autohotkey", "autohotkey32", "autohotkey64",
        "autohotkeyu32", "autohotkeyu64", "autoit3", "autoit3_x64",

        // Windows tools that load or run whatever they are given
        "explorer", "rundll32", "regsvr32", "regasm", "regsvcs", "installutil", "msbuild", "msiexec", "mmc",
        "control", "forfiles", "pcalua", "cmstp", "odbcconf", "hh", "msdt", "bitsadmin", "certutil", "wmic",
        "psexec", "psexec64", "runas",

        // Registry, services and scheduled tasks
        "reg", "regedit", "regedt32", "sc", "schtasks", "at", "net", "net1", "netsh",
    };

    /// <summary>File names that start something else and exit, so their process name says nothing.</summary>
    private static readonly string[] LauncherWords = ["launcher", "updater", "bootstrap", "_proxy"];

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{3,50}_[a-z0-9]{13}![A-Za-z0-9._\-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex StoreId { get; }

    /// <summary>Whether text is the ID of a packaged app: <c>family!application</c>.</summary>
    public static bool IsStoreId(string? text) => text is not null && StoreId.IsMatch(text);

    /// <summary>
    /// Why an app may not be picked or started, phrased for the user, or null if it may.
    /// </summary>
    /// <param name="app">The app.</param>
    /// <param name="blockedFolders">Downloads and temporary folders, as full paths.</param>
    public static string? Refuse(PickedApp app, IReadOnlyList<string> blockedFolders)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(blockedFolders);

        if (app.Kind == PickedAppKind.Store)
        {
            return !IsStoreId(app.Target) ? "Windows gave this app an ID Thirdkey does not recognise."
                : app.Arguments.Count > 0 ? "A Store app cannot have fixed options."
                : null;
        }

        var path = app.Target;

        // Before the general check, because a network path is absolute too.
        if (path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/')
        {
            return "Programs on a network drive can be changed by other people. Choose one installed on this PC.";
        }

        if (!WindowsPath.IsAbsolute(path) || WindowsPath.Normalise(path) is null)
        {
            return "Choose a program by its full path.";
        }

        if (!string.Equals(WindowsPath.Extension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return "Choose a program file ending in .exe.";
        }

        if (CommandTools.Contains(FileName(path)))
        {
            return $"{FileName(path)}.exe can run any command, so Thirdkey does not let hotkeys open it this way.";
        }

        return blockedFolders.Any(folder => WindowsPath.IsUnder(path, folder))
            ? "Programs in Downloads or a temporary folder can be replaced without you noticing. "
              + "Move or install it somewhere else first, then choose it again."
            : null;
    }

    /// <summary>
    /// The process a desktop program's windows belong to, or null when the file name does not say.
    /// </summary>
    /// <remarks>
    /// Squirrel, which installs Discord and older Slack, starts apps with
    /// <c>Update.exe --processStart App.exe</c>, and that one names the real process.
    /// </remarks>
    public static string? ProcessNameOf(string path, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(arguments);

        var name = FileName(path);

        if (string.Equals(name, "Update", StringComparison.OrdinalIgnoreCase))
        {
            for (var i = 0; i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], "--processStart", StringComparison.OrdinalIgnoreCase)
                    && arguments[i + 1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    return FileName(arguments[i + 1]);
                }
            }

            return null;
        }

        return name.Length == 0
            || CommandTools.Contains(name)
            || LauncherWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))
                ? null
                : name;
    }

    /// <summary>The last part of a path without its extension, for either kind of slash.</summary>
    private static string FileName(string path)
    {
        var leaf = path[(path.LastIndexOfAny(['\\', '/']) + 1)..].TrimEnd('.', ' ');
        return leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? leaf[..^4] : leaf;
    }
}
