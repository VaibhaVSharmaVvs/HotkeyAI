using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Store;

namespace Thirdkey.Windows;

/// <summary>
/// The folders and drives the user has let hotkeys use, encrypted for their Windows account.
/// </summary>
/// <remarks>
/// Safety control 2. Only the person, answering a question in the app, adds to it; a plan cannot. It
/// has the same protection and the same limit as <see cref="PickedAppStore"/>. A list that cannot be
/// decrypted reads as empty, so hotkeys lose access rather than gain it.
/// </remarks>
/// <param name="path">The file.</param>
/// <param name="userFolder">The user's own folder, which hotkeys can use already.</param>
public sealed class AllowedFolderStore(string path, string userFolder) : IAllowedFolders
{
    // Part of the encryption: changing it makes every existing list unreadable.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Thirdkey.folders.v1");

    private readonly Lock gate = new();
    private readonly IReadOnlyList<string> protectedFolders = Protected(userFolder);
    private (DateTime Written, long Length)? stamp;
    private AllowedFolderList cached = AllowedFolderList.Empty;

    /// <summary>The list, read again only when the file has changed.</summary>
    public IReadOnlyList<string> All
    {
        get
        {
            lock (gate)
            {
                var file = new FileInfo(path);
                (DateTime, long)? now = file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;

                if (now is null)
                {
                    stamp = null;
                    return [];
                }

                if (now != stamp)
                {
                    try
                    {
                        cached = Read();
                        stamp = now;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Not remembered, so the next look tries again.
                        return [];
                    }
                }

                return cached.All;
            }
        }
    }

    /// <summary>Why a folder cannot be allowed, phrased for the user, or null if it can.</summary>
    public string? Refuse(string folder)
    {
        if (AllowedFolderRules.Refuse(folder, protectedFolders) is { } refusal)
        {
            return refusal;
        }

        try
        {
            // A drive letter can stand for a folder on another computer. Asked before anything that
            // touches the drive, which can hang when that computer is off.
            if (new DriveInfo(folder[..1]).DriveType == DriveType.Network)
            {
                return AllowedFolderRules.NetworkRefusal;
            }

            if (!Directory.Exists(folder))
            {
                return $"{folder} isn't there. Choose a folder that exists.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"{folder} could not be checked: {ex.Message}";
        }

        // The run-time guard follows links, so allowing one would not work. Name where it leads.
        return new WindowsRealPath().Resolve(folder) is { } actual
            && !string.Equals(
                WindowsPath.Normalise(actual), WindowsPath.Normalise(folder), StringComparison.Ordinal)
                ? $"{folder} is a link to {actual}. Choose that folder instead."
                : null;
    }

    /// <summary>Allow a folder, returning null or why it was not.</summary>
    public string? Add(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        var clean = AllowedFolderRules.Clean(folder);
        return Refuse(clean) ?? Change(list => list.Any(f => WindowsPath.IsUnder(clean, f))
            ? list
            : [.. list.Where(f => !WindowsPath.IsUnder(f, clean)), clean]);
    }

    /// <summary>Take a folder off the list, returning null or why it could not be saved.</summary>
    public string? Remove(string folder) =>
        Change(list => [.. list.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))]);

    private string? Change(Func<IReadOnlyList<string>, IReadOnlyList<string>> change)
    {
        lock (gate)
        {
            try
            {
                // Read again rather than trusting the cache, and let a locked file throw: writing over
                // a list that could not be read would drop every folder already on it.
                var content = AllowedFoldersFile.Write(change(Read().All));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                // Write, then move, so an interrupted write cannot leave half a list.
                var temporary = path + ".tmp";
                File.WriteAllBytes(
                    temporary, ProtectedData.Protect(content, Entropy, DataProtectionScope.CurrentUser));
                File.Move(temporary, path, overwrite: true);
                stamp = null;
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                return $"The list of folders could not be saved: {ex.Message}";
            }
        }
    }

    private AllowedFolderList Read()
    {
        if (!File.Exists(path))
        {
            return AllowedFolderList.Empty;
        }

        try
        {
            return AllowedFoldersFile.Read(
                ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser),
                protectedFolders);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return AllowedFolderList.Empty;
        }
    }

    private static List<string> Protected(string userFolder)
    {
        // Every account's files: the folder this user's own is in. Not when that is a whole drive,
        // which would put the rest of the drive out of reach too.
        var accounts = Path.GetDirectoryName(userFolder);
        var isDrive = accounts is null || Path.GetPathRoot(accounts) == accounts;

        return
        [
            .. new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                isDrive ? userFolder : accounts!,
            }.Where(f => f.Length > 0),
        ];
    }
}
