using Thirdkey.Core.Catalog;
using Thirdkey.Core.Matching;

namespace Thirdkey.Core.Tests;

/// <summary>What the builder's pickers find for the words people type.</summary>
public sealed class WordSearchTests
{
    private static List<string> Actions(string query)
    {
        // As the picker builds them: an action with an app field is found by the names of the apps.
        var items = ActionCatalog.All
            .Select(e => new WordSearchItem(
                e.Title,
                e.Description,
                [
                    .. e.Keywords,
                    .. e.Fields.Any(f => f.Kind == FieldKind.App) ? ["Spotify", "Visual Studio Code"] : Array.Empty<string>(),
                    .. e.Fields.SelectMany(f => f.Options).Select(o => o.Label),
                ]))
            .ToList();

        return [.. WordSearch.Rank(items, query).Select(r => ActionCatalog.All[r.Index].Id)];
    }

    [Theory]
    [InlineData("open an app", "open_app")]
    [InlineData("launch", "open_app")]
    [InlineData("spotify", "open_app")]
    [InlineData("quit app", "close_app")]
    [InlineData("hide", "minimize_window")]
    [InlineData("full screen", "maximize_window")]
    [InlineData("type text", "type_text")]
    [InlineData("signature", "paste_snippet")]
    [InlineData("snap", "snap_window")]
    [InlineData("shortcut", "press_keys")]
    [InlineData("lock", "lock_pc")]
    [InlineData("background", "change_wallpaper")]
    [InlineData("website", "open_website")]
    [InlineData("websites", "open_website")]
    [InlineData("chrome", "open_website")]
    [InlineData("louder", "volume_up")]
    [InlineData("skip song", "media_next")]
    [InlineData("silence", "volume_mute")]
    [InlineData("pause", "media_play_pause")]
    [InlineData("delay", "wait")]
    [InlineData("reminder", "notify")]
    [InlineData("FOLDER", "open_folder")]
    public void EverydayWordsFindTheActionFirst(string query, string id) =>
        Assert.Equal(id, Actions(query).FirstOrDefault());

    [Fact]
    public void TypeTextAlsoFindsPaste() => Assert.Contains("paste_snippet", Actions("type text"));

    [Theory]
    [InlineData("xyz")]
    [InlineData("open zebra")]
    [InlineData("oap")]
    [InlineData("pflder")]
    public void LettersScatteredThroughATextAreNotAMatch(string query) => Assert.Empty(Actions(query));

    [Fact]
    public void AnAppNameFindsOnlyActionsThatUseApps() =>
        Assert.Equal(
            ActionCatalog.All.Where(e => e.Fields.Any(f => f.Kind == FieldKind.App)).Select(e => e.Id),
            Actions("spot"));

    [Fact]
    public void AppsAreFoundByInitialsAndByTheirShortName()
    {
        WordSearchItem[] apps = [new("Calculator"), new("Visual Studio Code", null, ["vscode"]), new("OneNote")];

        Assert.Equal(1, Assert.Single(WordSearch.Rank(apps, "vsc")).Index);
        Assert.Equal(1, Assert.Single(WordSearch.Rank(apps, "vscode")).Index);
        Assert.Equal(1, Assert.Single(WordSearch.Rank(apps, "code")).Index);
        Assert.Equal(2, Assert.Single(WordSearch.Rank(apps, "note")).Index);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!?")]
    public void NothingToLookForKeepsEverythingInOrder(string query) =>
        Assert.Equal(ActionCatalog.All.Select(e => e.Id), Actions(query));

    [Fact]
    public void ASmallWordOnItsOwnStillSearches() =>
        Assert.NotEmpty(WordSearch.Rank([new("The Archive"), new("Paint")], "the"));

    [Fact]
    public void TheMatchedLettersOfTheTitleAreReported()
    {
        var match = Assert.Single(WordSearch.Rank([new("Open a folder")], "fol op"));
        Assert.Equal([0, 1, 7, 8, 9], match.TitlePositions);
    }

    [Fact]
    public void AMatchInTheKeywordsHighlightsNothing() =>
        Assert.Empty(Assert.Single(WordSearch.Rank([new("Wait", null, ["pause"])], "pause")).TitlePositions);
}
