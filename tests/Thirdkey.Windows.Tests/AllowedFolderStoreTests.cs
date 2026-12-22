using Thirdkey.Windows;

namespace Thirdkey.Windows.Tests;

public sealed class AllowedFolderStoreTests : IDisposable
{
    private static readonly string UserFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // On the system drive but outside the user's folder, where the temporary folder is not.
    private readonly string home = Path.Combine(
        Path.GetPathRoot(Environment.SystemDirectory)!, "thirdkey-tests-" + Guid.NewGuid().ToString("N"));

    private readonly string file;

    public AllowedFolderStoreTests()
    {
        Directory.CreateDirectory(Path.Combine(home, "Photos", "2026"));
        file = Path.Combine(home, "state", "folders.dat");
    }

    public void Dispose() => Directory.Delete(home, recursive: true);

    private AllowedFolderStore Open() => new(file, UserFolder);

    private string Photos => Path.Combine(home, "Photos");

    [Fact]
    public void AnAddedFolderIsRememberedAndCanBeRemoved()
    {
        Assert.Null(Open().Add(Photos + "\\"));
        Assert.Equal([Photos], Open().All);
        Assert.DoesNotContain("Photos", File.ReadAllText(file), StringComparison.Ordinal);

        Assert.Null(Open().Remove(Photos));
        Assert.Empty(Open().All);
    }

    [Fact]
    public void AFolderInsideOneAlreadyAllowedIsNotListedTwice()
    {
        var store = Open();
        Assert.Null(store.Add(Path.Combine(Photos, "2026")));
        Assert.Null(store.Add(Photos));
        Assert.Null(store.Add(Path.Combine(Photos, "2026")));

        Assert.Equal([Photos], store.All);
    }

    [Fact]
    public void FoldersThatMustStayOutOfReachAreRefused()
    {
        var store = Open();

        foreach (var folder in new[]
        {
            Path.GetPathRoot(Environment.SystemDirectory)!,
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Path.GetDirectoryName(UserFolder)!,
            @"\\localhost\c$",
            Path.Combine(home, "not-there"),
        })
        {
            Assert.NotNull(store.Add(folder));
        }

        Assert.Empty(store.All);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void AnEditedListAllowsNothing()
    {
        Assert.Null(Open().Add(Photos));
        File.WriteAllText(file, "[\"C:\\\\\"]");
        Assert.Empty(Open().All);
    }

    [Theory]
    [InlineData(0x25, true)]
    [InlineData(0x2E, true)]
    [InlineData(0x5B, true)]
    [InlineData(0x41, false)]
    [InlineData(0x0D, false)]
    [InlineData(0xA0, false)]
    public void KeysSharedWithTheNumberPadAreMarked(int key, bool extended) =>
        Assert.Equal(extended, WindowsInput.IsExtended((ushort)key));
}
