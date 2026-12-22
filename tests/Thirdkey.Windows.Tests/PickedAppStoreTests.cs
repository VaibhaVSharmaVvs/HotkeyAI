using System.Text;
using Thirdkey.Core.Policy;

namespace Thirdkey.Windows.Tests;

public sealed class PickedAppStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("thirdkey-apps-").FullName;

    private static readonly PickedApp Paint =
        new("Paint", PickedAppKind.Desktop, @"C:\Apps\paint.exe", ["b c"], "paint");

    private static readonly PickedApp Notes =
        new("Notes", PickedAppKind.Desktop, @"C:\Apps\notes.exe", [], "notes");

    private string File => Path.Combine(folder, "apps.dat");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void AddedAppsAreKeptEncryptedAndFoundByAnotherReader()
    {
        var store = new PickedAppStore(File);
        Assert.Null(store.Find(Paint.Name));

        Assert.Null(store.Add([Paint]));
        Assert.Null(store.Add([Notes, Paint]));

        Assert.Equal(2, new PickedAppStore(File).All.Count);
        Assert.Equal(Paint.Target, store.Find(Paint.Name)?.Target);
        Assert.DoesNotContain("paint.exe", Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(File)), StringComparison.Ordinal);
    }

    [Fact]
    public void AListThatWasNotEncryptedHereIsIgnored()
    {
        System.IO.File.WriteAllText(File, """[{"DisplayName":"x","Kind":"Desktop","Target":"C:\\a.exe"}]""");

        Assert.Empty(new PickedAppStore(File).All);
    }

    [Fact]
    public void ALockedListIsNotOverwritten()
    {
        var store = new PickedAppStore(File);
        Assert.Null(store.Add([Paint]));

        using (new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.NotNull(store.Add([Notes]));
        }

        Assert.Equal([Paint.Name], new PickedAppStore(File).All.Select(a => a.Name));
    }

    // ------------------------------------------------------------- picking a file

    private static string System32(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);

    [Fact]
    public void AnInstalledProgramCanBePickedAndResolves()
    {
        var (app, refusal) = AppFinder.FromFile(System32("notepad.exe"));

        Assert.Null(refusal);
        var resolved = new AppResolver(new PickedAppList([app!])).ResolveForLaunch(app!.Name);
        Assert.Equal(System32("notepad.exe"), resolved.Path);
        Assert.Equal(app.DisplayName, resolved.DisplayName);
    }

    [Fact]
    public void ACommandToolOrATemporaryFileCannotBePicked()
    {
        var copy = Path.Combine(folder, "app.exe");
        System.IO.File.Copy(System32("notepad.exe"), copy);

        Assert.NotNull(AppFinder.FromFile(System32("cmd.exe")).Refusal);
        Assert.NotNull(AppFinder.FromFile(copy).Refusal);
        Assert.NotNull(AppFinder.FromFile(Path.Combine(folder, "missing.exe")).Refusal);
    }

    [Fact]
    public void AnUninstalledAppIsMissingRatherThanRefused()
    {
        var resolved = new AppResolver(new PickedAppList([Paint])).ResolveForLaunch(Paint.Name);

        Assert.Null(resolved.Path);
        Assert.Null(resolved.Refusal);
        Assert.Equal("Paint", resolved.DisplayName);
    }

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("--processStart Discord.exe", new[] { "--processStart", "Discord.exe" })]
    [InlineData("""--profile-directory="Profile 1" x""", new[] { "--profile-directory=Profile 1", "x" })]
    public void ShortcutOptionsAreSplitAsWindowsWould(string text, string[] expected) =>
        Assert.Equal(expected, AppFinder.Split(text));
}
