using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Thirdkey.Core.Policy;

/// <summary>How a picked app is started.</summary>
public enum PickedAppKind
{
    /// <summary>An <c>.exe</c>, started directly.</summary>
    Desktop,

    /// <summary>A packaged app, started by the ID Windows gives it.</summary>
    Store,
}

/// <summary>
/// An app the user picked on this PC, beyond the ones in <see cref="AppRegistry"/>.
/// </summary>
/// <remarks>
/// A plan refers to it by <see cref="Name"/>, which ends in a fingerprint of what will be started.
/// The name is always calculated and never stored, so an edited entry gets a different name and the
/// plans that used the old one stop finding it. That is what keeps an approval honest: the approved
/// text pins the program, not just a label that something else could redirect.
/// </remarks>
/// <param name="DisplayName">What the user reads. Clean it with <see cref="CleanName"/> first.</param>
/// <param name="Kind">How it is started.</param>
/// <param name="Target">The full path of the executable, or the Store app's ID.</param>
/// <param name="Arguments">Fixed options from its shortcut. Always empty for a Store app.</param>
/// <param name="ProcessName">
/// The process that owns its windows, without <c>.exe</c>, or null when that is not reliable.
/// Null means a step can open the app but cannot switch to it, close it or wait for it.
/// </param>
public sealed record PickedApp(
    string DisplayName,
    PickedAppKind Kind,
    string Target,
    IReadOnlyList<string> Arguments,
    string? ProcessName)
{
    private const int FingerprintLength = 32;
    private static readonly SearchValues<char> Hex = SearchValues.Create("0123456789abcdefABCDEF");
    private const int LongestSlug = 40;
    private const int LongestDisplayName = 80;

    /// <summary>What a plan's <c>app</c> field holds, such as <c>photoshop-3f…</c>.</summary>
    public string Name => $"{Slug(DisplayName)}-{Fingerprint()}";

    /// <summary>What the review screen shows: the program and its fixed options.</summary>
    public string Location =>
        Kind == PickedAppKind.Store
            ? $"Store app {Target}"
            : string.Join(' ', new[] { Target }.Concat(
                Arguments.Select(a => a.Length == 0 || a.Contains(' ', StringComparison.Ordinal) ? $"\"{a}\"" : a)));

    /// <summary>Whether another entry starts exactly the same thing, whatever it is called.</summary>
    public bool IsSameProgramAs(PickedApp other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Fingerprint() == other.Fingerprint();
    }

    /// <summary>Whether a name has the shape of a picked app's, whether or not it is on the list.</summary>
    public static bool LooksLikeName(string? name)
    {
        if (name is null || name.Length <= FingerprintLength + 1)
        {
            return false;
        }

        var tail = name.AsSpan(name.Length - FingerprintLength);
        return name[^(FingerprintLength + 1)] == '-' && !tail.ContainsAnyExcept(Hex);
    }

    /// <summary>
    /// A shortcut's name made safe to show in an approval: one line, visible characters only, short.
    /// </summary>
    /// <remarks>
    /// Any program can write a shortcut, and this text sits beside the location the user is asked to
    /// check. Control and direction-changing characters could hide or reorder that location.
    /// </remarks>
    public static string CleanName(string? raw)
    {
        var text = new StringBuilder();

        foreach (var c in raw ?? "")
        {
            var category = char.GetUnicodeCategory(c);

            text.Append(category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || char.IsWhiteSpace(c)
                ? ' '
                : category is UnicodeCategory.Control or UnicodeCategory.Format ? "" : c);
        }

        var clean = string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= LongestDisplayName ? clean : clean[..LongestDisplayName].TrimEnd();
    }

    private string Fingerprint()
    {
        // Windows paths and app IDs ignore case. Lengths come first so that no two different entries
        // can run together into the same text.
        var parts = new List<string> { Kind.ToString(), Target.ToLowerInvariant() };
        parts.AddRange(Arguments);

        var text = new StringBuilder();
        foreach (var part in parts)
        {
            text.Append(CultureInfo.InvariantCulture, $"{part.Length}:{part}\n");
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))
            [..FingerprintLength];
    }

    private static string Slug(string text)
    {
        var slug = new StringBuilder();

        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }

            if (slug.Length == LongestSlug)
            {
                break;
            }
        }

        var trimmed = slug.ToString().Trim('-');
        return trimmed.Length > 0 ? trimmed : "app";
    }
}

/// <summary>Looks up the apps the user has picked on this PC.</summary>
public interface IPickedApps
{
    /// <summary>The picked app with this <see cref="PickedApp.Name"/>, ignoring case, or null.</summary>
    PickedApp? Find(string? name);
}

/// <summary>A fixed set of picked apps.</summary>
public sealed class PickedAppList(IEnumerable<PickedApp> apps) : IPickedApps
{
    private readonly Dictionary<string, PickedApp> byName = apps
        .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>No picked apps, which is the safe default.</summary>
    public static PickedAppList Empty { get; } = new([]);

    /// <summary>Every app in the set.</summary>
    public IReadOnlyCollection<PickedApp> All => byName.Values;

    public PickedApp? Find(string? name) => name is null ? null : byName.GetValueOrDefault(name);
}
