using System.Diagnostics.CodeAnalysis;

namespace Thirdkey.Core.Policy;

/// <summary>Which web addresses a hotkey may open.</summary>
/// <remarks>
/// Part of safety control 2. Windows gives an address to whichever program claims its scheme, so
/// anything but <c>http</c> and <c>https</c> could start a program: <c>file:</c>, <c>ms-settings:</c>
/// and every scheme an installed app has registered.
/// </remarks>
public static class WebAddress
{
    /// <summary>An absolute http or https address with a host and no whitespace.</summary>
    /// <remarks>
    /// The address is passed to a browser as one argument, so whitespace or a leading dash could
    /// otherwise be read as a browser option; requiring the scheme rules out both.
    /// </remarks>
    public static bool IsAllowed(string? text) => TryRead(text, out _);

    /// <summary>Read an address, giving the form to hand to Windows.</summary>
    /// <param name="text">The address.</param>
    /// <param name="address">
    /// The same address with characters such as quotes percent-encoded, so that it cannot end the
    /// browser's argument early.
    /// </param>
    public static bool TryRead(string? text, [NotNullWhen(true)] out string? address)
    {
        address = null;

        if (string.IsNullOrWhiteSpace(text)
            || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.Host.Length == 0
            || !text.StartsWith(uri.Scheme + "://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        address = uri.AbsoluteUri;
        return true;
    }
}
