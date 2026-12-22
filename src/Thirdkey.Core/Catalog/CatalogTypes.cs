using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Catalog;

/// <summary>How the builder should ask for a field's value.</summary>
public enum FieldKind
{
    /// <summary>A logical application from <see cref="CatalogApps"/>, or one the user picked.</summary>
    App,

    /// <summary>An absolute path to a folder.</summary>
    Folder,

    /// <summary>An absolute path to a file.</summary>
    File,

    /// <summary>An absolute path to a file or a folder.</summary>
    Path,

    /// <summary>An <c>http</c> or <c>https</c> address.</summary>
    Url,

    /// <summary>Free text.</summary>
    Text,

    /// <summary>A duration in seconds, as a decimal number.</summary>
    Seconds,

    /// <summary>One of <see cref="FieldDefinition.Options"/>.</summary>
    Choice,

    /// <summary><c>true</c> or <c>false</c>.</summary>
    Bool,

    /// <summary>Keys to press together, as <see cref="KeyPress.Format"/> writes them.</summary>
    Keys,
}

/// <summary>The picker group a catalog entry is listed under.</summary>
public enum CatalogGroup
{
    Apps,
    Windows,
    Files,
    Web,
    Media,
    Text,
    System,
    Flow,
}

/// <summary>One option of a <see cref="FieldKind.Choice"/> field.</summary>
/// <param name="Value">What is stored in the draft and the origin.</param>
/// <param name="Label">What the user reads.</param>
public sealed record ChoiceOption(string Value, string Label);

/// <summary>One form field of a catalog entry.</summary>
/// <param name="Name">Stable key, used in drafts, origins and error mapping.</param>
/// <param name="Label">What the form shows next to the field.</param>
/// <param name="Kind">Which picker to use, and how the value is checked.</param>
public sealed record FieldDefinition(string Name, string Label, FieldKind Kind)
{
    /// <summary>Whether the step can be saved with this field empty.</summary>
    public bool Required { get; init; } = true;

    /// <summary>Pre-filled value, in the same text form a user would enter.</summary>
    public string? Default { get; init; }

    /// <summary>The allowed values of a <see cref="FieldKind.Choice"/> field.</summary>
    public IReadOnlyList<ChoiceOption> Options { get; init; } = [];

    /// <summary>
    /// For a <see cref="FieldKind.Choice"/> field: an option whose value is an app's name can be
    /// flagged when that app is not installed.
    /// </summary>
    public bool OptionsAreApps { get; init; }

    /// <summary>One line of help under the field, if it needs one.</summary>
    public string? Help { get; init; }

    /// <summary>
    /// For an <see cref="FieldKind.App"/> field: only apps whose process the engine can name are
    /// usable, because the step targets the app's window or process rather than launching it. For a
    /// <see cref="FieldKind.Bool"/> field: it can only be on for such an app.
    /// </summary>
    public bool NeedsProcess { get; init; }

    /// <summary>
    /// For an <see cref="FieldKind.App"/> field: the step hands the app a file or folder, which a
    /// picked Store app cannot be given.
    /// </summary>
    public bool TakesPath { get; init; }

    /// <summary>For a <see cref="FieldKind.File"/> field: only pictures.</summary>
    public bool IsPicture { get; init; }

    /// <summary>
    /// For a <see cref="FieldKind.Text"/> field: it is typed key by key, so it must be one line of a
    /// reasonable length.
    /// </summary>
    public bool IsTyped { get; init; }
}

/// <summary>Which part of a compiled primitive a form field produced.</summary>
/// <param name="Location">
/// JSON Pointer relative to the primitive, such as <c>/app</c> or <c>/argv</c>. An error at or
/// below it is reported against <paramref name="Field"/>.
/// </param>
/// <param name="Field">The field name.</param>
public sealed record FieldPointer(string Location, string Field);

/// <summary>One DSL primitive a step compiled to, with where its fields came from.</summary>
public sealed record CompiledPrimitive(HotkeyAction Action, IReadOnlyList<FieldPointer> Fields)
{
    /// <summary>A primitive with no field mapping.</summary>
    public CompiledPrimitive(HotkeyAction action)
        : this(action, [])
    {
    }
}

/// <summary>
/// One user-facing action in the builder: a form, and how it compiles to DSL primitives.
/// </summary>
/// <remarks>
/// Compile-only sugar over the DSL (<c>docs/decisions.md</c>). Nothing executes a
/// catalog entry; it produces an ordinary plan that goes through the same validation, approval and
/// executor as any other. Changing what an entry compiles to means bumping <see cref="Version"/>,
/// so an automation saved under the old version reopens as Advanced steps rather than being
/// silently reinterpreted.
/// </remarks>
public sealed class CatalogEntry
{
    /// <summary>Stable id, written into every origin. Never rename one.</summary>
    public required string Id { get; init; }

    /// <summary>Bumped whenever what this entry compiles to changes.</summary>
    public required int Version { get; init; }

    public required CatalogGroup Group { get; init; }

    /// <summary>What the picker shows, phrased as something a person wants done.</summary>
    public required string Title { get; init; }

    /// <summary>One line under the title.</summary>
    public required string Description { get; init; }

    /// <summary>
    /// Other words people use for this, for the picker's search. Not part of what it compiles to,
    /// so changing them needs no new <see cref="Version"/>.
    /// </summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>The form, in display order. Also the order params are written to the origin.</summary>
    public IReadOnlyList<FieldDefinition> Fields { get; init; } = [];

    /// <summary>Produce the primitives. Runs only once every field has been checked.</summary>
    internal Func<StepContext, IReadOnlyList<CompiledPrimitive>> Build { get; init; } = _ => [];
}
