using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Store;

namespace Thirdkey.Windows;

/// <summary>
/// The apps the user has picked on this PC, encrypted for their Windows account.
/// </summary>
/// <remarks>
/// Only the builder adds to it, when the user saves a step that opens the app. It has the same
/// protection and the same limit as <see cref="DpapiApprovalStorage"/>: it stops something editing a
/// file, and does not stop malware already running as this user.
/// <para>
/// A list that cannot be decrypted reads as empty, so the hotkeys that used it stop working rather
/// than start something else.
/// </para>
/// </remarks>
public sealed class PickedAppStore(string path) : IPickedApps
{
    // Part of the encryption: changing it makes every existing list unreadable.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Thirdkey.apps.v1");

    private readonly Lock gate = new();
    private (DateTime Written, long Length)? stamp;
    private PickedAppList cached = PickedAppList.Empty;

    /// <summary>Every app on the list.</summary>
    public IReadOnlyCollection<PickedApp> All => Current().All;

    public PickedApp? Find(string? name) => Current().Find(name);

    /// <summary>Add apps, returning null or why the list could not be saved.</summary>
    public string? Add(IEnumerable<PickedApp> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);

        lock (gate)
        {
            try
            {
                // Read again rather than trusting the cache, and let a locked file throw: writing
                // over a list that could not be read would drop every app already on it.
                var existing = Read();
                var added = apps.Where(a => existing.Find(a.Name) is null).ToList();

                if (added.Count == 0)
                {
                    return null;
                }

                var content = PickedAppsFile.Write(existing.All.Concat(added));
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
                return $"The app could not be added to this PC's list: {ex.Message}";
            }
        }
    }

    /// <summary>The list, read again only when the file has changed.</summary>
    private PickedAppList Current()
    {
        lock (gate)
        {
            var file = new FileInfo(path);
            (DateTime, long)? now = file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;

            if (now is null)
            {
                stamp = null;
                return PickedAppList.Empty;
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
                    return PickedAppList.Empty;
                }
            }

            return cached;
        }
    }

    private PickedAppList Read()
    {
        if (!File.Exists(path))
        {
            return PickedAppList.Empty;
        }

        try
        {
            var content = ProtectedData.Unprotect(
                File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);

            return new PickedAppList(PickedAppsFile.Read(content));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return PickedAppList.Empty;
        }
    }
}
