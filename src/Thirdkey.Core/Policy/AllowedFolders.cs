namespace Thirdkey.Core.Policy;

/// <summary>Folders and drives the user has allowed on this PC, besides their own user folder.</summary>
public interface IAllowedFolders
{
    /// <summary>Full paths, in the order they were allowed.</summary>
    IReadOnlyList<string> All { get; }
}

/// <summary>A fixed list of allowed folders.</summary>
public sealed record AllowedFolderList(IReadOnlyList<string> All) : IAllowedFolders
{
    public static AllowedFolderList Empty { get; } = new([]);
}

/// <summary>Which folders a person may allow.</summary>
/// <remarks>
/// Part of safety control 2. Pure functions over text, so they are tested on Linux; the Windows
/// layer supplies the facts, such as where Windows is installed and what kind of drive a letter is.
/// </remarks>
public static class AllowedFolderRules
{
    /// <summary>Why a folder may not be allowed, phrased for the user, or null if it may.</summary>
    /// <param name="folder">The folder or drive, as a full path.</param>
    /// <param name="protectedFolders">
    /// Folders that must stay out of reach: Windows, installed programs and other people's files.
    /// </param>
    public static string? Refuse(string? folder, IReadOnlyList<string> protectedFolders)
    {
        ArgumentNullException.ThrowIfNull(protectedFolders);

        if (string.IsNullOrWhiteSpace(folder))
        {
            return "Choose a folder.";
        }

        // Before the general check, because a network path is absolute too.
        if (IsNetworkPath(folder))
        {
            return NetworkRefusal;
        }

        if (!WindowsPath.IsAbsolute(folder)
            || WindowsPath.Normalise(folder) is null
            || folder.Any(c => c < ' ' || c is '"' or '<' or '>' or '|' or '*' or '?' or '$')
            || folder.IndexOf(':', 2) >= 0)
        {
            return "Choose a folder by its full path, such as D:\\Photos.";
        }

        // Both ways round: a folder that holds Windows gives access to Windows.
        if (protectedFolders.Any(p => WindowsPath.IsUnder(folder, p)))
        {
            return "That folder belongs to Windows, to installed programs or to another account, so "
                + "hotkeys can't use it.";
        }

        if (protectedFolders.Any(p => WindowsPath.IsUnder(p, folder)))
        {
            return $"{folder} also holds Windows, installed programs or other people's files. Choose a "
                + "folder inside it instead.";
        }

        return null;
    }

    public const string NetworkRefusal =
        "Folders on a network can be changed by other people, so hotkeys can't use them. Choose one on this PC.";

    /// <summary>Whether a path starts with two slashes, as network and device paths do.</summary>
    public static bool IsNetworkPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Length >= 2 && (path[0] is '\\' or '/') && (path[1] is '\\' or '/');
    }

    /// <summary>
    /// A folder spelled the one way it is stored and shown: backslashes, and a trailing one only for
    /// a whole drive.
    /// </summary>
    public static string Clean(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        var text = folder.Trim().Replace('/', '\\').TrimEnd('\\');
        return text.Length == 2 && text[1] == ':' ? text + "\\" : text;
    }
}
