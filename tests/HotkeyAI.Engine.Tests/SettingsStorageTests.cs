using HotkeyAI.Core.Catalog;
using HotkeyAI.Engine.Store;

namespace HotkeyAI.Engine.Tests;

/// <summary>The settings file: defaults when missing, defaults and a log line when broken.</summary>
public sealed class SettingsStorageTests : IDisposable
{
    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "hotkeyai-settings-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly List<string> logged = [];

    private string File => Path.Combine(directory, "settings.json");

    private JsonSettingsStorage Storage() => new(File, logged.Add);

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void AMissingFileMeansDefaultsAndIsNotAnError()
    {
        Assert.Equal(BuilderSettings.DefaultMaxSteps, Storage().Read().MaxSteps);
        Assert.Empty(logged);
    }

    [Fact]
    public void WrittenSettingsReadBack()
    {
        Assert.Null(Storage().Write(new AgentSettings { MaxSteps = 25 }));
        Assert.Equal(25, Storage().Read().MaxSteps);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("""{ "maxSteps": "ten" }""")]
    [InlineData("""{ "maxSteps": 0 }""")]
    [InlineData("""{ "maxSteps": 51 }""")]
    [InlineData("""{ "maxSteps": 99999999999 }""")]
    public void ACorruptOrOutOfRangeFileFallsBackToDefaultsAndSaysSo(string content)
    {
        Directory.CreateDirectory(directory);
        System.IO.File.WriteAllText(File, content);

        Assert.Equal(BuilderSettings.DefaultMaxSteps, Storage().Read().MaxSteps);
        Assert.Single(logged);
    }

    [Fact]
    public void UnknownKeysAreIgnored()
    {
        Directory.CreateDirectory(directory);
        System.IO.File.WriteAllText(File, """{ "maxSteps": 7, "theme": "dark" }""");

        Assert.Equal(7, Storage().Read().MaxSteps);
        Assert.Empty(logged);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void AnOutOfRangeValueIsRefusedAndNotWritten(int value)
    {
        Assert.NotNull(Storage().Write(new AgentSettings { MaxSteps = value }));
        Assert.False(System.IO.File.Exists(File));
    }

    [Fact]
    public void AWriteLeavesNoTemporaryFileBehind()
    {
        Assert.Null(Storage().Write(new AgentSettings { MaxSteps = 12 }));
        Assert.Null(Storage().Write(new AgentSettings { MaxSteps = 13 }));

        Assert.Equal(["settings.json"], Directory.GetFiles(directory).Select(Path.GetFileName));
        Assert.Equal(13, Storage().Read().MaxSteps);
    }
}
