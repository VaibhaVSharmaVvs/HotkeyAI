using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Platform;

namespace Thirdkey.Engine.Tests;

/// <summary>What the web, wallpaper, lock and keyboard actions do when they run.</summary>
public sealed class EverydayActionTests
{
    private sealed class LiveFolders : IAllowedFolders
    {
        public List<string> Folders { get; } = [];

        public IReadOnlyList<string> All => Folders;
    }

    private readonly FakeDesktop desktop = new();
    private readonly LiveFolders added = new();

    private Task<ExecutionResult> Run(params HotkeyAction[] actions) =>
        new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"], null, added)).RunAsync(new Automation
        {
            Name = "Test",
            Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.Alt, KeyName.K] },
            Variables = [new() { Name = "v", Type = VariableType.Text }],
            Actions = [.. actions.Select((a, i) => a with { Id = $"s{i}" })],
        });

    private static readonly GetClipboardAction ReadClipboard = new() { Into = "v" };

    [Fact]
    public async Task EachActionReachesWindows()
    {
        desktop.ExistingPaths.Add(@"C:\Users\test\a.jpg");

        var result = await Run(
            new OpenUrlAction { Url = "https://example.com/a" },
            new SetWallpaperAction { Path = @"C:\Users\test\a.jpg" },
            new NextWallpaperAction(),
            new LockPcAction());

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["web:https://example.com/a", @"wallpaper:C:\Users\test\a.jpg", "next-wallpaper", "lock"],
            desktop.Effects.Where(e => e != "release-modifiers"));
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("ms-settings:display")]
    [InlineData("secret words")]
    public async Task AnAddressFromTheClipboardIsCheckedAndNotLogged(string clipboard)
    {
        desktop.ClipboardText = clipboard;

        var result = await Run(ReadClipboard, new OpenUrlAction { Url = "${v}" });

        Assert.False(result.Succeeded);
        Assert.DoesNotContain(desktop.Effects, e => e.StartsWith("web:", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Entries, e => e.Detail.Contains(clipboard, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(@"C:\Windows\a.jpg")]
    [InlineData(@"C:\Users\test\a.exe")]
    [InlineData(@"C:\Users\test\missing.jpg")]
    public async Task ABackgroundThatIsNotAPictureInPlaceIsRefused(string path)
    {
        desktop.ExistingPaths.UnionWith([@"C:\Windows\a.jpg", @"C:\Users\test\a.exe"]);
        desktop.ClipboardText = path;

        Assert.False((await Run(ReadClipboard, new SetWallpaperAction { Path = "${v}" })).Succeeded);
        Assert.DoesNotContain(desktop.Effects, e => e.StartsWith("wallpaper:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutASlideshowTheNextWallpaperSaysSo()
    {
        desktop.Slideshow = false;

        var result = await Run(new NextWallpaperAction());

        Assert.False(result.Succeeded);
        Assert.Contains(result.Entries, e => e.Detail.Contains("isn't a slideshow", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheUsersOwnKeysSettleBeforeEachStepThatPressesOrTypes()
    {
        await Run(
            new SendKeysAction { Keys = [KeyName.Ctrl, KeyName.V], Repeat = 3 },
            new TypeTextAction { Text = new string('a', 100) },
            new LockPcAction());

        Assert.Equal(2, desktop.ModifierWaits);
    }

    [Fact]
    public async Task NothingIsSentWhileTheUserStillHoldsTheHotkey()
    {
        desktop.ModifiersStayHeld = true;

        Assert.False((await Run(new SendKeysAction { Keys = [KeyName.Ctrl, KeyName.V] })).Succeeded);
        Assert.False((await Run(new TypeTextAction { Text = "hello" })).Succeeded);
        Assert.DoesNotContain(desktop.Effects, e => e.StartsWith("keys:", StringComparison.Ordinal)
            || e.StartsWith("type:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnAllowedFolderWorksUntilItIsRemoved()
    {
        var open = new OpenPathAction { Path = @"D:\Photos" };
        Assert.False((await Run(open)).Succeeded);

        added.Folders.Add(@"D:\");
        Assert.True((await Run(open)).Succeeded);

        added.Folders.Clear();
        Assert.False((await Run(open)).Succeeded);
    }

    [Fact]
    public async Task AProgramInAnAllowedFolderIsNotStarted()
    {
        added.Folders.Add(@"D:\");
        desktop.ClipboardText = @"D:\tool.exe";

        Assert.False((await Run(ReadClipboard, new LaunchProcessAction { Path = "${v}" })).Succeeded);
        Assert.DoesNotContain(desktop.Effects, e => e.StartsWith("launch:", StringComparison.Ordinal));
    }

    [Fact]
    public void ALinkInAnAllowedFolderCannotLeadOutOfIt()
    {
        var guard = new PathGuard([], new LinkTo(@"C:\Windows\System32"), new AllowedFolderList([@"D:\"]));

        Assert.False(guard.IsAllowed(@"D:\link", out var reason));
        Assert.Contains("is a link", reason, StringComparison.Ordinal);
    }

    private sealed class LinkTo(string target) : IRealPath
    {
        public string? Resolve(string path) => target;
    }
}
