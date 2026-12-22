using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>A step as the form numbers and describes it.</summary>
/// <param name="Index">Zero-based.</param>
/// <param name="Summary">What it does, in the builder's words.</param>
public sealed record LocatedStep(int Index, string Summary);

/// <summary>
/// Finds the form step a plan's action belongs to.
/// </summary>
/// <remarks>
/// One form step can compile to several actions, so an action's position in the plan is not the
/// step number a person sees.
/// </remarks>
public static class StepLocator
{
    /// <summary>The step holding this action, or null if it cannot be placed.</summary>
    /// <param name="plan">The plan that ran.</param>
    /// <param name="actionId">The action's id. A hand-written action may have none.</param>
    /// <param name="policy">The policy the builder runs under.</param>
    public static LocatedStep? Find(Automation plan, string? actionId, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (string.IsNullOrEmpty(actionId))
        {
            return null;
        }

        var position = plan.Actions.ToList().FindIndex(a => Holds(a, actionId));

        if (position < 0)
        {
            return null;
        }

        var step = Steps(plan, policy)?.FirstOrDefault(s =>
            position >= s.FirstAction && position < s.FirstAction + s.ActionCount);

        return step is null ? null : new LocatedStep(step.Step, step.Summary);
    }

    /// <summary>
    /// Every step of a plan and which of its actions belong to it, or null if they do not line up.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="policy">The policy the builder runs under.</param>
    public static IReadOnlyList<CompiledStep>? Steps(Automation plan, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var draft = DraftCompiler.Decompile(plan, policy);
        var compiled = DraftCompiler.Compile(
            draft,
            new CompileOptions
            {
                Policy = policy ?? PolicyOptions.Default,
                BaselineStepCount = draft.Steps.Count,
            });

        // Positions only line up if every step compiled back to what the plan holds.
        return compiled.Steps.Sum(s => s.ActionCount) == plan.Actions.Count ? compiled.Steps : null;
    }

    /// <summary>The action with this id, however deeply nested, or null.</summary>
    public static HotkeyAction? Action(IEnumerable<HotkeyAction> actions, string? id)
    {
        ArgumentNullException.ThrowIfNull(actions);

        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        foreach (var action in actions)
        {
            if (string.Equals(action.Id, id, StringComparison.Ordinal))
            {
                return action;
            }

            if (Action(Children(action), id) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    private static bool Holds(HotkeyAction action, string id) => Action([action], id) is not null;

    private static IEnumerable<HotkeyAction> Children(HotkeyAction action) => action switch
    {
        IfAction a => a.Then.Concat(a.Else),
        ForEachAction a => a.Body,
        _ => [],
    };
}
