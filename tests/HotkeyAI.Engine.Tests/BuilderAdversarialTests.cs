using System.Text;
using HotkeyAI.Core.Catalog;
using HotkeyAI.Core.Dsl;
using HotkeyAI.Core.Policy;
using HotkeyAI.Engine.Execution;
using HotkeyAI.Engine.Platform;
using HotkeyAI.Engine.Store;

namespace HotkeyAI.Engine.Tests;

/// <summary>
/// QA pass over save-is-approval, the settings file, and origin's effect on a run, beyond what
/// <see cref="BuilderSaveTests"/>, <see cref="SettingsStorageTests"/> and
/// <see cref="OriginExecutionTests"/> pin.
/// </summary>
/// <remarks>
/// Tests marked <c>Skip = "BUG: …"</c> describe behaviour that is wrong today and are written
/// against what should hold; removing the Skip is the regression test for the fix.
/// </remarks>
public sealed class BuilderAdversarialTests : IDisposable
{
    private static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\test"],
    };

    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "hotkeyai-builder-qa-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly MemoryApprovals approvals = new();

    private readonly List<string> logged = [];

    public BuilderAdversarialTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class MemoryApprovals : IApprovalStorage
    {
        private Dictionary<string, string> data = new(StringComparer.OrdinalIgnoreCase);

        public bool FailWrites { get; set; }

        public IReadOnlyDictionary<string, string> Read() => data;

        public void Write(IReadOnlyDictionary<string, string> approvals)
        {
            if (FailWrites)
            {
                throw new IOException("approvals file is locked");
            }

            data = new Dictionary<string, string>(approvals, StringComparer.OrdinalIgnoreCase);
        }
    }

    private AutomationStore Store() => new(approvals, Policy);

    private string PathOf(string fileName) => Path.Combine(directory, fileName);

    private StoredAutomation Loaded(string fileName) =>
        Store().Load(directory).Single(a => a.FileName == fileName);

    private static string Compiled(string app = "spotify", string name = "Music")
    {
        var result = DraftCompiler.Compile(
            new Draft
            {
                Name = name,
                Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.M],
                Steps =
                [
                    new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = app }),
                    new CatalogStep("media_play_pause", new Dictionary<string, string>()),
                ],
            },
            new CompileOptions { Policy = Policy });

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        return result.Json!;
    }

    // ------------------------------------------------------------------ file names

    [Theory]
    [InlineData("..\\x.json")]
    [InlineData("../x.json")]
    [InlineData("..")]
    [InlineData("a/b.json")]
    [InlineData("a\\b.json")]
    [InlineData("/abs.json")]
    [InlineData("C:\\abs.json")]
    [InlineData("\\\\server\\share\\x.json")]
    [InlineData("x.json.")]
    [InlineData("x.json ")]
    [InlineData(" ")]
    [InlineData("x.json:ads")]
    [InlineData("x.json\0.txt")]
    [InlineData("x.JSON.exe")]
    public void NamesThatCouldEscapeTheFolderOrMisnameTheFileAreRefusedOnEveryPlatform(string fileName)
    {
        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, fileName, Compiled(), replaceExisting: false));
        Assert.Empty(approvals.Read());
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
    }

    [Theory(Skip = "BUG: file-name check uses Path.GetInvalidFileNameChars(), which on Linux is only '\\0' and '/', so Linux CI accepts names Windows refuses; check an explicit Windows set instead")]
    [InlineData("x:ads.json")]
    [InlineData("a*.json")]
    [InlineData("a?.json")]
    [InlineData("a<b>.json")]
    [InlineData("a|b.json")]
    [InlineData("a\"b.json")]
    public void NamesWithCharactersWindowsForbidsAreRefusedOnEveryPlatform(string fileName)
    {
        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, fileName, Compiled(), replaceExisting: false));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void AnUpperCaseExtensionIsAcceptedAndLoadsApproved()
    {
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "Music.JSON", Compiled(), false));

        // Directory.EnumerateFiles("*.json") matches .JSON on Windows; on Linux it does not, so
        // only assert the approval when the file is listed at all.
        var listed = Store().Load(directory).SingleOrDefault(a => a.FileName == "Music.JSON");
        if (listed is not null)
        {
            Assert.Equal(ApprovalStatus.Approved, listed.Status);
        }
    }

    // ------------------------------------------------------------------ what gets approved

    [Fact]
    public void ReplacingADroppedNeverApprovedFileApprovesOnlyTheBuilderContent()
    {
        // The dropped content is gone, replaced by what the builder compiled. Approving the
        // builder's content here is honest; approving the dropped content would not be.
        var dropped = Compiled(app: "slack");
        File.WriteAllText(PathOf("music.json"), dropped);
        Assert.Equal(ApprovalStatus.New, Loaded("music.json").Status);

        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), replaceExisting: true));

        var automation = Loaded("music.json");
        Assert.Equal(ApprovalStatus.Approved, automation.Status);
        Assert.Equal("spotify", ((LaunchProcessAction)automation.Plan!.Actions[0]).App);
        Assert.NotEqual(AutomationStore.HashOf(dropped), automation.ContentHash);
    }

    [Fact]
    public void ReplacingATamperedFileApprovesTheBuilderContentNotTheTamperedContent()
    {
        var store = Store();
        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));
        File.WriteAllText(PathOf("music.json"), Compiled(app: "discord"));
        Assert.Equal(ApprovalStatus.Changed, Loaded("music.json").Status);

        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(app: "vscode"), true));

        var automation = Loaded("music.json");
        Assert.Equal(ApprovalStatus.Approved, automation.Status);
        Assert.Equal("vscode", ((LaunchProcessAction)automation.Plan!.Actions[0]).App);
    }

    [Fact]
    public void AnInvalidReplacementLeavesTheExistingFileAndItsApprovalAlone()
    {
        var store = Store();
        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));
        var before = File.ReadAllText(PathOf("music.json"));
        var approvedBefore = approvals.Read()["music.json"];

        var invalid = Compiled().Replace("\"spotify\"", "\"not-an-app\"", StringComparison.Ordinal);
        Assert.NotNull(store.SaveFromBuilderAndApprove(directory, "music.json", invalid, true));

        Assert.Equal(before, File.ReadAllText(PathOf("music.json")));
        Assert.Equal(approvedBefore, approvals.Read()["music.json"]);
        Assert.Equal(ApprovalStatus.Approved, Loaded("music.json").Status);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    public void ContentThatIsNotAPlanIsRefusedAndNothingIsWritten(string content)
    {
        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, "x.json", content, false));
        Assert.False(File.Exists(PathOf("x.json")));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void SavingOneAutomationDoesNotApproveOrDisturbAnother()
    {
        var store = Store();
        File.WriteAllText(PathOf("pending.json"), Compiled(name: "Pending"));

        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));

        Assert.Equal(ApprovalStatus.New, Loaded("pending.json").Status);
        Assert.Equal(["music.json"], approvals.Read().Keys);
    }

    [Fact]
    public void CrlfContentIsApprovedAsWhatLoadWillSee()
    {
        var crlf = Compiled().ReplaceLineEndings("\r\n");
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", "\r\n  " + crlf + "\r\n\r\n", false));

        Assert.Equal(ApprovalStatus.Approved, Loaded("music.json").Status);
    }

    [Fact]
    public void ContentWithALeadingByteOrderMarkIsRefusedOrApprovedButNeverSavedInert()
    {
        // A leading U+FEFF would be written as a UTF-8 BOM that File.ReadAllText strips on load,
        // so a save that accepted it would hash differently from what Load sees. Today the
        // validator refuses it; either that or a matching approval is fine, "saved" but inert is not.
        var why = Store().SaveFromBuilderAndApprove(directory, "music.json", "\uFEFF" + Compiled(), false);

        if (why is null)
        {
            Assert.Equal(ApprovalStatus.Approved, Loaded("music.json").Status);
        }
        else
        {
            Assert.False(File.Exists(PathOf("music.json")));
        }
    }

    [Fact(Skip = "BUG: an IOException from IApprovalStorage.Write escapes SaveFromBuilderAndApprove after the file is written; it should return a reason (the file then sits unapproved, which is the safe side)")]
    public void AnApprovalStoreThatCannotBeWrittenIsReportedNotThrown()
    {
        approvals.FailWrites = true;

        var why = Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false);

        Assert.NotNull(why);
        Assert.NotEqual(ApprovalStatus.Approved, Loaded("music.json").Status);
    }

    [Fact]
    public void AnApprovalStoreThatCannotBeWrittenNeverLeavesTheFileApproved()
    {
        approvals.FailWrites = true;

        try
        {
            Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false);
        }
        catch (IOException)
        {
            // Today it throws (see the skipped test above). Either way the file must not run.
        }

        if (File.Exists(PathOf("music.json")))
        {
            Assert.False(Loaded("music.json").IsRunnable);
        }
    }

    [Fact]
    public void TheFolderBeingAFileIsReportedNotThrown()
    {
        var notAFolder = Path.Combine(directory, "blocker");
        File.WriteAllText(notAFolder, "x");

        Assert.NotNull(Store().SaveFromBuilderAndApprove(notAFolder, "music.json", Compiled(), false));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void ANameTooLongForTheFileSystemIsReportedNotThrown()
    {
        var name = new string('a', 300) + ".json";

        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, name, Compiled(), false));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void ConcurrentCreatesOfOneNameNeverLeaveTheFileApprovedForContentItDoesNotHold()
    {
        // Exists-then-write is not atomic, so two creates can both pass the "already exists"
        // check. Whatever interleaving happens, the file must never be approved for content that
        // is not on disk: the hash is of what this call wrote, so a lost race is Changed (inert).
        var a = Compiled(app: "spotify");
        var b = Compiled(app: "slack");

        for (var round = 0; round < 25; round++)
        {
            var fileName = $"race{round}.json";
            Parallel.Invoke(
                () => Store().SaveFromBuilderAndApprove(directory, fileName, a, false),
                () => Store().SaveFromBuilderAndApprove(directory, fileName, b, false));

            var automation = Loaded(fileName);
            if (automation.Status == ApprovalStatus.Approved)
            {
                Assert.Equal(approvals.Read()[fileName], automation.ContentHash);
            }
        }
    }

    // ------------------------------------------------------------------ the other ways in

    [Fact]
    public void ApproveStillApprovesOnlyTheContentItWasShown()
    {
        // The reviewed StoredAutomation carries the hash of what the user read; a rewrite between
        // reading and approving must not inherit it.
        File.WriteAllText(PathOf("x.json"), Compiled(app: "spotify"));
        var reviewed = Loaded("x.json");

        File.WriteAllText(PathOf("x.json"), Compiled(app: "discord"));
        Store().Approve(reviewed);

        Assert.Equal(ApprovalStatus.Changed, Loaded("x.json").Status);
    }

    [Fact]
    public void AByteIdenticalCopyUnderAnotherNameIsNotApprovedByABuilderSave()
    {
        var content = Compiled();
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", content, false));

        File.Copy(PathOf("music.json"), PathOf("copy.json"));

        Assert.Equal(ApprovalStatus.New, Loaded("copy.json").Status);
    }

    // ------------------------------------------------------------------ settings

    private string SettingsFile => Path.Combine(directory, "settings.json");

    private JsonSettingsStorage Settings() => new(SettingsFile, logged.Add);

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n ")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("\"maxSteps\"")]
    [InlineData("""{ "maxSteps": null }""")]
    [InlineData("""{ "maxSteps": true }""")]
    [InlineData("""{ "maxSteps": -1 }""")]
    [InlineData("""{ "maxSteps": 10.5 }""")]
    [InlineData("""{ "maxSteps": 1e1 }""")]
    [InlineData("""{ "maxSteps": [10] }""")]
    [InlineData("""{ "maxSteps": 10 """)]
    public void BrokenSettingsMeanTheDefault(string content)
    {
        File.WriteAllText(SettingsFile, content);

        Assert.Equal(BuilderSettings.DefaultMaxSteps, Settings().Read().MaxSteps);
        Assert.NotEmpty(logged);
    }

    [Theory]
    [InlineData("""{ "maxSteps": 1 }""", 1)]
    [InlineData("""{ "maxSteps": 50 }""", 50)]
    [InlineData("""{ "MaxSteps": 20 }""", BuilderSettings.DefaultMaxSteps)]
    [InlineData("""{ "maxSteps": 10.0 }""", BuilderSettings.DefaultMaxSteps)]
    public void SettingsAtTheBoundsAndNearMisses(string content, int expected)
    {
        File.WriteAllText(SettingsFile, content);
        Assert.Equal(expected, Settings().Read().MaxSteps);
    }

    [Fact]
    public void ASettingsFileWithAByteOrderMarkIsRead()
    {
        File.WriteAllText(SettingsFile, """{ "maxSteps": 33 }""", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Assert.Equal(33, Settings().Read().MaxSteps);
    }

    [Fact]
    public void ARepeatedKeyDoesNotThrow()
    {
        File.WriteAllText(SettingsFile, """{ "maxSteps": 5, "maxSteps": 60 }""");

        var value = Settings().Read().MaxSteps;
        Assert.True(BuilderSettings.CheckMaxSteps(value) is null, $"{value} is outside the bounds.");
    }

    [Fact]
    public void AHugeSettingsFileDoesNotThrow()
    {
        var huge = "{ \"maxSteps\": 12, \"padding\": \"" + new string('x', 5_000_000) + "\" }";
        File.WriteAllText(SettingsFile, huge);

        Assert.Equal(12, Settings().Read().MaxSteps);
    }

    [Fact]
    public void ADeeplyNestedSettingsFileFallsBackRatherThanThrowing()
    {
        File.WriteAllText(SettingsFile, new string('[', 10_000) + new string(']', 10_000));

        Assert.Equal(BuilderSettings.DefaultMaxSteps, Settings().Read().MaxSteps);
    }

    [Fact]
    public void ALockedSettingsFileNeverThrows()
    {
        File.WriteAllText(SettingsFile, """{ "maxSteps": 7 }""");

        using (new FileStream(SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            // Windows refuses the read (defaults, logged); Linux has no mandatory locks and reads 7.
            var value = Settings().Read().MaxSteps;
            Assert.Contains(value, new[] { 7, BuilderSettings.DefaultMaxSteps });

            // Windows refuses the write: a reason, not an exception.
            _ = Settings().Write(new AgentSettings { MaxSteps = 9 });
        }
    }

    [Fact]
    public void ASettingsPathThatIsAFolderNeverThrows()
    {
        Directory.CreateDirectory(SettingsFile);

        Assert.Equal(BuilderSettings.DefaultMaxSteps, Settings().Read().MaxSteps);
        Assert.NotNull(Settings().Write(new AgentSettings { MaxSteps = 9 }));
    }

    [Fact(Skip = "BUG: JsonSettingsStorage.Write rewrites the file with maxSteps only, so keys written by a newer build (or by hand) are silently dropped the first time the limit is changed")]
    public void WritingTheLimitKeepsKeysItDoesNotOwn()
    {
        File.WriteAllText(SettingsFile, """{ "maxSteps": 7, "theme": "dark" }""");

        Assert.Null(Settings().Write(new AgentSettings { MaxSteps = 8 }));

        Assert.Contains("theme", File.ReadAllText(SettingsFile), StringComparison.Ordinal);
    }

    [Fact]
    public void AnOutOfRangeWriteLeavesTheExistingValueAlone()
    {
        Assert.Null(Settings().Write(new AgentSettings { MaxSteps = 20 }));
        Assert.NotNull(Settings().Write(new AgentSettings { MaxSteps = -5 }));
        Assert.NotNull(Settings().Write(new AgentSettings { MaxSteps = int.MaxValue }));

        Assert.Equal(20, Settings().Read().MaxSteps);
    }

    // ------------------------------------------------------------------ origin and the run

    private static FakeDesktop Desktop()
    {
        var desktop = new FakeDesktop();
        desktop.InstalledApps["spotify"] = @"C:\Users\test\AppData\Roaming\Spotify\Spotify.exe";
        desktop.OpenWindows.Add(new WindowRef(1, "Spotify", "Spotify Premium"));
        return desktop;
    }

    private static async Task<(ExecutionResult Result, List<string> Effects)> RunAsync(Automation plan)
    {
        var desktop = Desktop();
        var result = await new PlanExecutor(desktop, new PathGuard(Policy.AllowedRoots))
            .RunAsync(plan, CancellationToken.None);
        return (result, desktop.Effects);
    }

    [Fact]
    public async Task AnOriginThatLiesAboutTheActionDoesNotChangeWhatRuns()
    {
        // The origin claims "close Discord, forced" on every action. Nothing in the run may read it.
        var compiled = DraftCompiler.Compile(
            new Draft
            {
                Name = "Music",
                Hotkey = [KeyName.Ctrl, KeyName.Shift, KeyName.P],
                Steps =
                [
                    new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "spotify" }),
                    new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = "0.01" }),
                    new CatalogStep("media_play_pause", new Dictionary<string, string>()),
                ],
            },
            new CompileOptions { Policy = Policy });
        Assert.True(compiled.CanSave, string.Join("\n", compiled.Errors));

        var lie = new ActionOrigin
        {
            Catalog = "close_app",
            Version = 1,
            Step = 0,
            Params = [new OriginParam { Name = "app", Value = "discord" }, new OriginParam { Name = "force", Value = "true" }],
        };

        var honest = compiled.Plan!;
        var lying = honest with { Actions = [.. honest.Actions.Select(a => a with { Origin = lie })] };

        var (a, effectsA) = await RunAsync(honest);
        var (b, effectsB) = await RunAsync(lying);

        Assert.True(a.Succeeded, a.ToTranscript());
        Assert.Equal(effectsA, effectsB);
        Assert.DoesNotContain(effectsB, e => e.Contains("discord", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(
            a.Entries.Select(e => (e.ActionId, e.ActionType, e.Outcome, e.Verification, e.Detail)),
            b.Entries.Select(e => (e.ActionId, e.ActionType, e.Outcome, e.Verification, e.Detail)));
    }
}
