using System.Text.Json;
using Thirdkey.Core.Policy;

namespace Thirdkey.Engine.Store;

/// <summary>The allowed-folders list as bytes, before Windows encrypts it.</summary>
/// <remarks>Here rather than beside the encryption so that reading damaged or edited content is tested on Linux.</remarks>
public static class AllowedFoldersFile
{
    public static byte[] Write(IEnumerable<string> folders) => JsonSerializer.SerializeToUtf8Bytes(folders);

    /// <summary>Read the list, leaving out any folder that would not be allowed today.</summary>
    /// <param name="content">What <see cref="Write"/> produced.</param>
    /// <param name="protectedFolders">As for <see cref="AllowedFolderRules.Refuse"/>.</param>
    /// <exception cref="JsonException">The content is not a list of folders at all.</exception>
    public static AllowedFolderList Read(ReadOnlySpan<byte> content, IReadOnlyList<string> protectedFolders) =>
        new([
            .. (JsonSerializer.Deserialize<List<string?>>(content) ?? [])
                .OfType<string>()
                .Where(f => AllowedFolderRules.Refuse(f, protectedFolders) is null)
                .Select(AllowedFolderRules.Clean)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ]);
}
