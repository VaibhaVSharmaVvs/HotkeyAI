namespace Thirdkey.Core.Policy;

/// <summary>Which files can be a desktop background.</summary>
public static class Pictures
{
    /// <summary>The picture types Windows accepts as a background on every edition.</summary>
    public static IReadOnlyList<string> Extensions { get; } =
        [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"];

    /// <summary>Whether a path names a picture, by its extension.</summary>
    public static bool IsPicture(string path) =>
        WindowsPath.Extension(path) is { } extension
        && Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    /// <summary>What to say about a file that is not one.</summary>
    public static string Refusal { get; } =
        "Choose a picture: a file ending in " + string.Join(", ", Extensions.SkipLast(1)) + " or " + Extensions[^1] + ".";
}
