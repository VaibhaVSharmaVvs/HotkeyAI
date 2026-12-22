using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Thirdkey.Windows.Tests;

/// <summary>The parts of the rename from Hotkey AI that live in Windows itself.</summary>
public sealed class RenameTests : IDisposable
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string Approved =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private const string Agent = @"C:\new\thirdkey-agent.exe";

    private readonly string name = @"Software\ThirdkeyTests-" + Guid.NewGuid().ToString("N")[..8];

    private readonly RegistryKey root;

    public RenameTests() => root = Registry.CurrentUser.CreateSubKey(name, writable: true);

    public void Dispose()
    {
        root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(name, throwOnMissingSubKey: false);
    }

    [Fact]
    public void StartAtLoginMovesToTheNewNameExactlyOnce()
    {
        using var run = root.CreateSubKey(Run, writable: true);
        run.SetValue("Hotkey AI", "\"C:\\old\\hotkeyai-agent.exe\"");
        run.SetValue("Something else", "left alone");

        Autostart.BringOverLegacyEntry(root, Agent);
        Autostart.BringOverLegacyEntry(root, Agent);

        Assert.Equal($"\"{Agent}\"", run.GetValue("Thirdkey"));
        Assert.Null(run.GetValue("Hotkey AI"));
        Assert.Equal(2, run.GetValueNames().Length);
    }

    [Fact]
    public void StartAtLoginStaysOffForSomeoneWhoNeverTurnedItOn()
    {
        using var run = root.CreateSubKey(Run, writable: true);

        Autostart.BringOverLegacyEntry(root, Agent);

        Assert.Empty(run.GetValueNames());
    }

    [Fact]
    public void AnEntrySwitchedOffInTaskManagerStaysOff()
    {
        byte[] off = [3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8];
        using var run = root.CreateSubKey(Run, writable: true);
        using var approved = root.CreateSubKey(Approved, writable: true);
        run.SetValue("Hotkey AI", "old");
        approved.SetValue("Hotkey AI", off, RegistryValueKind.Binary);

        Autostart.BringOverLegacyEntry(root, Agent);

        Assert.Equal(off, approved.GetValue("Thirdkey"));
        Assert.Null(approved.GetValue("Hotkey AI"));
    }

    [Fact]
    public void ApprovalsWrittenUnderTheOldNameCanStillBeRead()
    {
        var path = Path.Combine(Path.GetTempPath(), name.Split('\\')[^1] + ".dat");

        try
        {
            // Spelled out here rather than shared with the code: the point is that it never changes.
            File.WriteAllBytes(path, ProtectedData.Protect(
                JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["a.json"] = "hash" }),
                Encoding.UTF8.GetBytes("HotkeyAI.approvals.v1"),
                DataProtectionScope.CurrentUser));

            Assert.Equal("hash", new DpapiApprovalStorage(path).Read()["a.json"]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
