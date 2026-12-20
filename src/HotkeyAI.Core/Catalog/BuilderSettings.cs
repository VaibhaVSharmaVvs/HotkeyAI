using HotkeyAI.Core.Policy;

namespace HotkeyAI.Core.Catalog;

/// <summary>
/// The builder's "Maximum steps per automation" setting and its bounds.
/// </summary>
/// <remarks>
/// <para>
/// Counts <b>user steps</b> in the form, not compiled primitives (<c>docs/direction-user-first.md</c>
/// §3.1). It is a builder preference: it never decides whether an existing automation runs, and an
/// automation already over the limit stays editable — the builder only refuses to grow it. The
/// engine's own caps (200 primitives, 120 seconds) are separate, fixed, and enforced regardless.
/// </para>
/// <para>
/// In Core so the bounds are one rule, tested on Linux, that the settings file, the host and the
/// compiler all share.
/// </para>
/// </remarks>
public static class BuilderSettings
{
    public const int DefaultMaxSteps = 10;

    /// <summary>Inclusive bounds for the setting.</summary>
    public static Range<int> MaxStepsRange { get; } = new(1, 50);

    /// <summary>Why a value cannot be used, or null if it can.</summary>
    public static string? CheckMaxSteps(int value) =>
        MaxStepsRange.Contains(value)
            ? null
            : $"Maximum steps per automation must be between {MaxStepsRange.Min} and "
              + $"{MaxStepsRange.Max}; {value} is outside that.";
}

/// <summary>The agent's user preferences, as stored.</summary>
public sealed record AgentSettings
{
    /// <summary>Maximum steps per automation in the builder.</summary>
    public int MaxSteps { get; init; } = BuilderSettings.DefaultMaxSteps;

    public static AgentSettings Default { get; } = new();
}
