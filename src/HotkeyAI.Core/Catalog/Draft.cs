using HotkeyAI.Core.Dsl;

namespace HotkeyAI.Core.Catalog;

/// <summary>
/// An automation as the builder holds it: a hotkey and an ordered list of steps.
/// </summary>
/// <remarks>
/// The form's model, not a second plan format. It exists only between the form and
/// <see cref="DraftCompiler"/>, which turns it into an ordinary <see cref="Automation"/>.
/// </remarks>
public sealed record Draft
{
    public string Name { get; init; } = "";

    public string? Description { get; init; }

    /// <summary>The key combination, as captured. Normalised on compile.</summary>
    public IReadOnlyList<KeyName> Hotkey { get; init; } = [];

    public IReadOnlyList<DraftStep> Steps { get; init; } = [];

    /// <summary>
    /// Variables the plan declared that no catalog step generates — the ones Advanced steps use.
    /// Carried through untouched so reopening and re-saving a plan does not drop them.
    /// </summary>
    public IReadOnlyList<VariableDeclaration> ExtraVariables { get; init; } = [];
}

/// <summary>One step of a draft.</summary>
public abstract record DraftStep;

/// <summary>A step built from a catalog entry: what the form edits.</summary>
/// <param name="CatalogId">Which <see cref="CatalogEntry"/>.</param>
/// <param name="Values">Field name to the text the user entered. Missing fields take their default.</param>
/// <param name="KeepGoing">"If this step fails: keep going". False means stop, the default.</param>
public sealed record CatalogStep(
    string CatalogId, IReadOnlyDictionary<string, string> Values, bool KeepGoing = false) : DraftStep;

/// <summary>
/// Raw DSL actions the builder will not pretend to understand as a form.
/// </summary>
/// <remarks>
/// Anything decompile cannot match exactly to a catalog entry lands here: hand-edited or
/// AI-written primitives, <c>if</c>/<c>foreach</c>, steps from an older catalog version. Compiled
/// back out verbatim, so opening and saving a plan never rewrites what the user did not touch.
/// </remarks>
public sealed record AdvancedStep(IReadOnlyList<HotkeyAction> Actions) : DraftStep;

/// <summary>A problem with a draft, placed where the form can show it.</summary>
/// <param name="Step">Zero-based step index, or null for the automation as a whole.</param>
/// <param name="Field">
/// The field: a catalog field name when <paramref name="Step"/> is set; <c>name</c>,
/// <c>description</c> or <c>hotkey</c> when it is not. Null when no single field is to blame.
/// </param>
/// <param name="Message">What is wrong, phrased for the user.</param>
public sealed record DraftError(int? Step, string? Field, string Message);
