namespace Thirdkey.Core.Matching;

/// <summary>Something the builder's pickers can find.</summary>
/// <param name="Title">What it is called.</param>
/// <param name="Description">A line about it, or null.</param>
/// <param name="Keywords">Other words people use for it. Never shown.</param>
public sealed record WordSearchItem(string Title, string? Description = null, IReadOnlyList<string>? Keywords = null);

/// <summary>
/// Finds items by the words people type, for lists of names rather than of files.
/// </summary>
/// <remarks>
/// Not <see cref="FuzzyMatcher"/>, which accepts letters scattered through a path. Over a title
/// and a sentence that finds almost everything, so "spot" once listed fourteen actions. Here every
/// word typed has to begin a word of the item, sit inside its title, or be its initials.
/// </remarks>
public static class WordSearch
{
    /// <summary>Shorter than this, a match in the middle of a word is a coincidence.</summary>
    private const int MinInside = 3;

    private static readonly HashSet<string> Filler = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "for", "i", "in", "into", "it", "me", "my", "of", "on", "or", "some", "the", "to", "with",
    };

    /// <summary>The matching items, best first, with the title's matched letters for highlighting.</summary>
    /// <remarks>Equal matches keep the order they were given in. An empty query matches everything.</remarks>
    public static IReadOnlyList<(int Index, IReadOnlyList<int> TitlePositions)> Rank(
        IReadOnlyList<WordSearchItem> items, string query)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);

        var typed = Words(query).Select(w => w.Text).ToList();
        var wanted = typed.Where(w => !Filler.Contains(w)).ToList();

        // "the" on its own is somebody part way through a word.
        if (wanted.Count == 0)
        {
            wanted = typed;
        }

        var found = new List<(int Index, int Score, IReadOnlyList<int> Positions)>();

        for (var i = 0; i < items.Count; i++)
        {
            if (Match(items[i], wanted) is { } match)
            {
                found.Add((i, match.Score, match.Positions));
            }
        }

        return [.. found.OrderByDescending(f => f.Score).ThenBy(f => f.Index).Select(f => (f.Index, f.Positions))];
    }

    private static (int Score, IReadOnlyList<int> Positions)? Match(WordSearchItem item, List<string> wanted)
    {
        var title = Words(item.Title);
        var keywords = (item.Keywords ?? []).SelectMany(Words).Select(w => w.Text).ToList();
        var description = Words(item.Description ?? "").Select(w => w.Text).ToList();
        var positions = new SortedSet<int>();
        var score = 0;

        foreach (var word in wanted)
        {
            var best = InTitle(item.Title, title, word, positions);

            // "websites" and "apps" are the same question as "website" and "app".
            if (best == 0 && word.Length > MinInside && word.EndsWith('s'))
            {
                best = InTitle(item.Title, title, word[..^1], positions);
            }

            if (best == 0)
            {
                best = InList(keywords, word, exact: 45, start: 40);
            }

            if (best == 0)
            {
                best = InList(description, word, exact: 25, start: 20);
            }

            if (best == 0)
            {
                return null;
            }

            score += best;
        }

        return (score, [.. positions]);
    }

    private static int InTitle(
        string title, List<(string Text, int At)> words, string wanted, SortedSet<int> positions)
    {
        foreach (var exact in new[] { true, false })
        {
            foreach (var (text, at) in words)
            {
                if (exact
                    ? text.Equals(wanted, StringComparison.OrdinalIgnoreCase)
                    : text.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                {
                    positions.UnionWith(Enumerable.Range(at, wanted.Length));

                    // "folder" means "Open a folder" before "Open a file or folder in an app".
                    return (exact ? 100 : 80) + Math.Max(0, 10 - words.Count);
                }
            }
        }

        // "vsc" for Visual Studio Code.
        if (wanted.Length > 1
            && words.Count >= wanted.Length
            && wanted.Select((c, i) => char.ToUpperInvariant(c) == char.ToUpperInvariant(words[i].Text[0])).All(same => same))
        {
            positions.UnionWith(words.Take(wanted.Length).Select(w => w.At));
            return 60;
        }

        var inside = wanted.Length >= MinInside ? title.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) : -1;

        if (inside < 0)
        {
            return 0;
        }

        positions.UnionWith(Enumerable.Range(inside, wanted.Length));
        return 50;
    }

    private static int InList(List<string> words, string wanted, int exact, int start)
    {
        if (words.Contains(wanted, StringComparer.OrdinalIgnoreCase)
            || (wanted.Length > MinInside
                && wanted.EndsWith('s')
                && words.Contains(wanted[..^1], StringComparer.OrdinalIgnoreCase)))
        {
            return exact;
        }

        return words.Any(w => w.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) ? start : 0;
    }

    /// <summary>The words of a text and where each starts. A capital inside one, as in OneNote, is not a break.</summary>
    private static List<(string Text, int At)> Words(string text)
    {
        var words = new List<(string, int)>();
        var start = -1;

        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '+' or '#' or '\'');

            if (letter && start < 0)
            {
                start = i;
            }
            else if (!letter && start >= 0)
            {
                words.Add((text[start..i], start));
                start = -1;
            }
        }

        return words;
    }
}
