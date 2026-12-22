using System.Text.Json;
using System.Text.Json.Nodes;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>
/// Says what changed between two versions of a plan, in words: "Step 2 removed: Wait 1 second".
/// </summary>
/// <remarks>
/// A summary, so it never stands alone: a difference it has no words for is reported as one rather
/// than left out, and the exact text is a click away wherever this is shown.
/// </remarks>
public static class PlanChanges
{
    private const string Unexplained = "Something changed that the steps don't show. Look at the exact text.";

    private sealed record Step(string Key, string Kind, bool KeepGoing, string Body, string Summary);

    /// <summary>The changes from one version to the next, or null if either cannot be read.</summary>
    /// <param name="before">The earlier plan, as JSON.</param>
    /// <param name="after">The later plan, as JSON.</param>
    /// <param name="policy">Supplies the names of picked apps.</param>
    /// <returns>One line per change. Empty if they are the same plan.</returns>
    public static IReadOnlyList<string>? Describe(string before, string after, PolicyOptions? policy = null)
    {
        try
        {
            return JsonSerializer.Deserialize<Automation>(before, DslJson.Options) is { } old
                && JsonSerializer.Deserialize<Automation>(after, DslJson.Options) is { } now
                    ? Describe(old, now, policy)
                    : null;
        }
        catch (JsonException)
        {
            // Not a plan. The caller says so.
            return null;
        }
    }

    /// <summary>The changes from one plan to the next, one line each. Empty if they are the same.</summary>
    public static IReadOnlyList<string> Describe(Automation before, Automation after, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        policy ??= PolicyOptions.Default;

        if (Text(before) == Text(after))
        {
            return [];
        }

        var said = new List<string>();

        if (before.Name != after.Name)
        {
            said.Add($"Renamed from \u201c{before.Name}\u201d to \u201c{after.Name}\u201d");
        }

        var oldKeys = PlanRenderer.DescribeTrigger(before.Trigger);
        var newKeys = PlanRenderer.DescribeTrigger(after.Trigger);

        if (oldKeys != newKeys)
        {
            said.Add($"Hotkey changed from {oldKeys} to {newKeys}");
        }

        if ((before.Description ?? "") != (after.Description ?? ""))
        {
            said.Add("Description changed");
        }

        Compare(StepsOf(before, policy), StepsOf(after, policy), said);

        return said.Count > 0 ? said : [Unexplained];
    }

    private static string Text(Automation plan) => JsonSerializer.Serialize(plan, DslJson.Options);

    private static List<Step> StepsOf(Automation plan, PolicyOptions policy) =>
        [.. DraftCompiler.Decompile(plan, policy).Steps.Select(s => Read(s, policy))];

    private static Step Read(DraftStep step, PolicyOptions policy)
    {
        var summary = PlanSummary.Of(step, policy);

        if (step is CatalogStep form)
        {
            var body = form.CatalogId + "\n" + JsonSerializer.Serialize(
                form.Values.OrderBy(v => v.Key, StringComparer.Ordinal).ToDictionary(v => v.Key, v => v.Value));

            return new($"{form.KeepGoing}\n{body}", form.CatalogId, form.KeepGoing, body, summary);
        }

        // Ids and origins are renumbered when a step moves, which is not a change to what it does.
        var actions = JsonSerializer.SerializeToNode(((AdvancedStep)step).Actions, DslJson.Options);
        StripNumbering(actions);
        var text = actions?.ToJsonString() ?? "";
        return new(text, "", false, text, summary);
    }

    private static void StripNumbering(JsonNode? node)
    {
        if (node is JsonObject action)
        {
            action.Remove("id");
            action.Remove("origin");

            foreach (var (_, child) in action)
            {
                StripNumbering(child);
            }
        }
        else if (node is JsonArray list)
        {
            foreach (var child in list)
            {
                StripNumbering(child);
            }
        }
    }

    private static void Compare(List<Step> before, List<Step> after, List<string> said)
    {
        var kept = Longest(before, after);
        var removed = Enumerable.Range(0, before.Count).Except(kept.Select(k => k.Old)).ToList();
        var added = Enumerable.Range(0, after.Count).Except(kept.Select(k => k.New)).ToList();
        var lines = new List<(int At, string Line)>();

        // The same step in another place.
        foreach (var from in removed.ToList())
        {
            var to = added.FindIndex(a => after[a].Key == before[from].Key);

            if (to >= 0)
            {
                lines.Add((added[to], $"Step {from + 1} moved to {added[to] + 1}: {before[from].Summary}"));
                removed.Remove(from);
                added.RemoveAt(to);
            }
        }

        // The same kind of step in the same gap was edited. Then, whatever else took a place in it.
        foreach (var sameKind in new[] { true, false })
        {
            foreach (var from in removed.ToList())
            {
                var to = added.FindIndex(a =>
                    Gap(from, old: true) == Gap(a, old: false)
                    && (!sameKind || after[a].Kind == before[from].Kind));

                if (to >= 0)
                {
                    lines.Add((added[to], Edited(before[from], after[added[to]], added[to] + 1)));
                    removed.Remove(from);
                    added.RemoveAt(to);
                }
            }
        }

        lines.AddRange(removed.Select(r => (r, $"Step {r + 1} removed: {before[r].Summary}")));
        lines.AddRange(added.Select(a => (a, $"Step {a + 1} added: {after[a].Summary}")));
        said.AddRange(lines.OrderBy(l => l.At).Select(l => l.Line));

        // Which unchanged steps it sits between, counted from the top.
        int Gap(int index, bool old) => kept.Count(k => (old ? k.Old : k.New) < index);
    }

    private static string Edited(Step was, Step now, int number)
    {
        if (was.Body == now.Body)
        {
            return now.KeepGoing
                ? $"Step {number} now keeps going if it fails: {now.Summary}"
                : $"Step {number} now stops the automation if it fails: {now.Summary}";
        }

        return was.Summary == now.Summary
            ? $"Step {number} changed: {now.Summary}"
            : $"Step {number} changed. It was: {was.Summary}. Now: {now.Summary}";
    }

    /// <summary>The longest run of steps that are the same and in the same order.</summary>
    private static List<(int Old, int New)> Longest(List<Step> a, List<Step> b)
    {
        var length = new int[a.Count + 1, b.Count + 1];

        for (var i = a.Count - 1; i >= 0; i--)
        {
            for (var j = b.Count - 1; j >= 0; j--)
            {
                length[i, j] = a[i].Key == b[j].Key
                    ? length[i + 1, j + 1] + 1
                    : Math.Max(length[i + 1, j], length[i, j + 1]);
            }
        }

        var pairs = new List<(int, int)>();

        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            if (a[i].Key == b[j].Key)
            {
                pairs.Add((i++, j++));
            }
            else if (length[i + 1, j] >= length[i, j + 1])
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return pairs;
    }
}
