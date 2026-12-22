using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>
/// What a saved plan does, step by step, in the words the builder uses.
/// </summary>
/// <remarks>
/// For reading at a glance. Whoever approves a plan is also shown <see cref="PlanRenderer"/>'s exact
/// description of it.
/// </remarks>
public static class PlanSummary
{
    /// <summary>One line per form step.</summary>
    public static IReadOnlyList<string> Steps(Automation plan, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        policy ??= PolicyOptions.Default;

        return [.. DraftCompiler.Decompile(plan, policy).Steps.Select(s => Of(s, policy))];
    }

    /// <summary>The whole plan on one line, such as "Open Spotify, then wait 2 seconds".</summary>
    public static string OneLine(Automation plan, PolicyOptions? policy = null)
    {
        var steps = Steps(plan, policy).Where(s => s.Length > 0).ToList();

        return string.Join(", then ", steps.Select((s, i) => i == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..]));
    }

    internal static string Of(DraftStep step, PolicyOptions policy) =>
        DraftCompiler.SummaryOf(step, step is AdvancedStep raw ? raw.Actions : [], policy);
}
