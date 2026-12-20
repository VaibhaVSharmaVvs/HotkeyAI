using System.Text.Json.Serialization;

namespace HotkeyAI.Core.Dsl;

/// <summary>
/// Which builder catalog entry produced a step, and with what form values.
/// </summary>
/// <remarks>
/// <para>
/// Non-executing bookkeeping. The executor, the policy validator and <see cref="PlanRenderer"/>
/// all ignore it: it exists only so the in-app builder can reopen a saved automation as the form
/// it was built from (<c>docs/direction-user-first.md</c> §4, point 3).
/// </para>
/// <para>
/// Written on the <b>first</b> primitive of each builder step only; the primitives that follow it
/// without an origin belong to the same step. Putting it on every primitive would repeat the
/// params on each one and make the plan noisier to read and diff, and it would add nothing the
/// decompiler needs: it recompiles the origin and demands an exact match with the primitives that
/// follow, so a primitive inserted or removed by hand is caught either way.
/// </para>
/// <para>
/// Params are a list of name/value text pairs rather than a map because the schema must stay
/// inside the structured-output subset, which forbids free-form objects.
/// </para>
/// </remarks>
public sealed record ActionOrigin
{
    /// <summary>The catalog entry id, such as <c>open_app</c>.</summary>
    [JsonPropertyName("catalog")] public required string Catalog { get; init; }

    /// <summary>The catalog entry's version when the step was compiled.</summary>
    [JsonPropertyName("version")] public required int Version { get; init; }

    /// <summary>Zero-based position of the step in the builder's list.</summary>
    [JsonPropertyName("step")] public required int Step { get; init; }

    /// <summary>The form values, one per field, in the entry's field order.</summary>
    [JsonPropertyName("params")] public IReadOnlyList<OriginParam> Params { get; init; } = [];
}

/// <summary>One builder form field and the text entered for it.</summary>
public sealed record OriginParam
{
    [JsonPropertyName("name")] public required string Name { get; init; }

    [JsonPropertyName("value")] public required string Value { get; init; }
}
