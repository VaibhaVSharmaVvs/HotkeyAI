using System.Xml;
using System.Xml.Linq;

namespace Thirdkey.Core.Policy;

/// <summary>What a Store app's own manifest says about the process it runs as.</summary>
public static class StoreManifest
{
    /// <summary>
    /// The process an app's windows belong to, without <c>.exe</c>, or null if that is not reliable.
    /// </summary>
    /// <remarks>
    /// Only for ordinary desktop programs shipped in a package. A true Store app's window belongs to
    /// a shared Windows process, <c>ApplicationFrameHost</c>, so a step that closed or switched to
    /// "its" process would act on nothing, or on another app.
    /// </remarks>
    /// <param name="manifest">The content of <c>AppxManifest.xml</c>.</param>
    /// <param name="applicationId">The part of the app's ID after the <c>!</c>.</param>
    public static string? ProcessNameOf(string manifest, string applicationId)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        try
        {
            // The default settings refuse a DTD, so a manifest cannot pull in anything else.
            using var reader = XmlReader.Create(new StringReader(manifest));

            var application = XDocument.Load(reader)
                .Descendants()
                .FirstOrDefault(e =>
                    e.Name.LocalName == "Application"
                    && string.Equals(e.Attribute("Id")?.Value, applicationId, StringComparison.OrdinalIgnoreCase));

            if (application?.Attribute("Executable")?.Value is not { Length: > 0 } executable)
            {
                return null;
            }

            var desktop =
                application.Attribute("EntryPoint")?.Value == "Windows.FullTrustApplication"
                || application.Attributes().Any(a =>
                    (a.Name.LocalName == "RuntimeBehavior" && a.Value is ("packagedClassicApp" or "win32App"))
                    || (a.Name.LocalName == "TrustLevel" && a.Value == "mediumIL"));

            return desktop ? PickedAppRules.ProcessNameOf(executable, []) : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
