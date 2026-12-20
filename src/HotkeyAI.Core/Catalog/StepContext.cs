using System.Globalization;
using HotkeyAI.Core.Dsl;
using HotkeyAI.Core.Policy;

namespace HotkeyAI.Core.Catalog;

/// <summary>
/// What a catalog entry's build function sees: the step's checked values, and the naming rules.
/// </summary>
/// <remarks>
/// Ids and variable names are derived from the step's position so they are unique across steps
/// and stable across recompiles: step 3 compiles to <c>s3</c>, <c>s3b</c>, <c>s3c</c> and
/// variables <c>s3_*</c>. That stability is what makes decompile(compile(x)) an exact comparison
/// rather than a fuzzy one. When those names are already taken by an Advanced step (raw actions
/// that kept their old ids after a reorder or insert), the compiler picks the first free prefix
/// in the fixed sequence <c>s3r2</c>, <c>s3r3</c>, … — still deterministic, and recoverable on
/// decompile from the step's first id.
/// </remarks>
public sealed class StepContext
{
    private readonly IReadOnlyDictionary<string, string> values;
    private readonly List<VariableDeclaration> variables = [];
    private readonly List<(string Field, string Message)> errors = [];

    internal StepContext(
        int step,
        IReadOnlyDictionary<string, string> values,
        bool keepGoing,
        PolicyOptions policy,
        string prefix)
    {
        Step = step;
        Prefix = prefix;
        this.values = values;
        KeepGoing = keepGoing;
        Policy = policy;
    }

    /// <summary>Zero-based position of the step in the draft.</summary>
    public int Step { get; }

    /// <summary>What this step's ids and variable names start with: <c>s3</c>, or <c>s3r2</c> on a clash.</summary>
    public string Prefix { get; }

    /// <summary>"If this step fails: keep going" rather than the default, stop.</summary>
    public bool KeepGoing { get; }

    public PolicyOptions Policy { get; }

    /// <summary>The <c>onError</c> every primitive of this step carries.</summary>
    public OnErrorBehaviour OnError => KeepGoing ? OnErrorBehaviour.Continue : OnErrorBehaviour.Abort;

    internal IReadOnlyList<VariableDeclaration> Variables => variables;

    internal IReadOnlyList<(string Field, string Message)> Errors => errors;

    /// <summary>A field's checked, normalised value. Empty for an optional field left blank.</summary>
    public string Value(string field) => values.TryGetValue(field, out var value) ? value : "";

    /// <summary>A <see cref="FieldKind.Bool"/> field.</summary>
    public bool Flag(string field) => Value(field) == "true";

    /// <summary>A <see cref="FieldKind.Seconds"/> field, in milliseconds.</summary>
    public int Milliseconds(string field) =>
        (int)Math.Round(
            decimal.Parse(Value(field), NumberStyles.Number, CultureInfo.InvariantCulture) * 1000m,
            MidpointRounding.AwayFromZero);

    /// <summary>The id of this step's <paramref name="index"/>th primitive: s3, s3b, s3c, …</summary>
    public string Id(int index) =>
        index == 0
            ? Prefix
            : string.Create(CultureInfo.InvariantCulture, $"{Prefix}{(char)('a' + index)}");

    /// <summary>Declare a variable private to this step, and return its name.</summary>
    public string Variable(string suffix, VariableType type)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{Prefix}_{suffix}");
        variables.Add(new VariableDeclaration { Name = name, Type = type });
        return name;
    }

    /// <summary>Report a problem against a field. The step then compiles to nothing.</summary>
    public void Fail(string field, string message) => errors.Add((field, message));
}
