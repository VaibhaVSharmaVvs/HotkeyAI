using System.Globalization;
using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>What a compile is checked against.</summary>
public sealed record CompileOptions
{
    public PolicyOptions Policy { get; init; } = PolicyOptions.Default;

    /// <summary>The "Maximum steps per automation" setting.</summary>
    public int MaxSteps { get; init; } = BuilderSettings.DefaultMaxSteps;

    /// <summary>
    /// How many steps the automation had when it was opened, or 0 for a new one. A draft may keep
    /// that many even if the setting is now lower — lowering the setting must not lock an existing
    /// automation — but it may not grow past both.
    /// </summary>
    public int BaselineStepCount { get; init; }

    /// <summary>
    /// The engine's wall-clock cap on one run. Fixed waits adding up to more than this can never
    /// finish, so they are refused at compile time.
    /// </summary>
    /// <remarks>
    /// The value is owned by <c>ExecutionLimits.MaxDuration</c> in the engine, which Core cannot
    /// reference — Core must stay below the engine. It is passed in rather than duplicated as a
    /// policy bound: the agent hands over the engine's own value, and an engine test asserts this
    /// default equals it, so the two cannot drift silently.
    /// </remarks>
    public TimeSpan MaxRunDuration { get; init; } = TimeSpan.FromSeconds(120);
}

/// <summary>How much of a step the engine can confirm worked.</summary>
public enum StepVerification
{
    /// <summary>Every action that can carry a check carries one.</summary>
    Verified,

    /// <summary>Some do, some do not.</summary>
    PartlyVerified,

    /// <summary>None do: the engine will run it but cannot confirm any effect.</summary>
    Unverified,

    /// <summary>Nothing in the step can be checked, such as a fixed wait.</summary>
    NothingToVerify,

    /// <summary>The step has errors, so it compiled to nothing.</summary>
    NotCompiled,
}

/// <summary>Where one draft step landed in the compiled plan.</summary>
/// <param name="Step">Zero-based step index.</param>
/// <param name="FirstAction">Index of its first top-level action in the plan.</param>
/// <param name="ActionCount">Its top-level actions.</param>
/// <param name="Verified">Actions with a postcondition, nested ones included.</param>
/// <param name="Verifiable">Actions that could carry one, nested ones included.</param>
/// <param name="Summary">Its actions in a line, the way the preview describes them.</param>
/// <param name="Verification">The verdict the step's badge shows.</param>
public sealed record CompiledStep(
    int Step,
    int FirstAction,
    int ActionCount,
    int Verified,
    int Verifiable,
    string Summary,
    StepVerification Verification);

/// <summary>The outcome of compiling a draft.</summary>
/// <param name="Plan">
/// The plan, built from every step that compiled. Present even when there are errors, so the live
/// preview can show what is there so far; never saved unless <see cref="CanSave"/>.
/// </param>
/// <param name="Json">The plan exactly as it would be written to disk.</param>
/// <param name="Errors">Every problem, placed against a step and field where possible.</param>
/// <param name="Steps">One entry per draft step, in order.</param>
public sealed record DraftCompilation(
    Automation? Plan,
    string? Json,
    IReadOnlyList<DraftError> Errors,
    IReadOnlyList<CompiledStep> Steps)
{
    /// <summary>True only for a complete draft whose plan passed schema and policy validation.</summary>
    public bool CanSave => Plan is not null && Json is not null && Errors.Count == 0;

    /// <summary>The draft step a top-level action of <see cref="Plan"/> came from, or null.</summary>
    public int? StepOf(int actionIndex) =>
        Steps.FirstOrDefault(s =>
            actionIndex >= s.FirstAction && actionIndex < s.FirstAction + s.ActionCount)?.Step;
}

/// <summary>
/// Turns a builder draft into a DSL plan, and a plan back into a draft.
/// </summary>
/// <remarks>
/// <para>
/// Pure functions with no Windows dependencies, so the round trip and the error mapping are tested
/// on Linux CI — the same reasoning that keeps <c>FuzzyMatcher</c> in Core. The form renders what
/// this returns and decides nothing.
/// </para>
/// <para>
/// <b>Compile</b> runs the plan through the same <see cref="PlanValidator"/> every other plan
/// goes through, then maps each error's JSON Pointer back through the compile to the step and
/// field that produced it. <b>Decompile</b> trusts an <see cref="ActionOrigin"/> only if
/// recompiling it reproduces the plan's primitives exactly; anything else becomes an
/// <see cref="AdvancedStep"/> rather than a guessed form.
/// </para>
/// </remarks>
public static class DraftCompiler
{
    /// <summary>
    /// The step in plain words for the builder's preview; the renderer's exact wording for an
    /// Advanced step, or for any entry <see cref="CatalogSummaries"/> does not describe.
    /// </summary>
    internal static string SummaryOf(
        DraftStep step, IReadOnlyList<HotkeyAction> actions, PolicyOptions policy)
    {
        if (step is CatalogStep catalog && ActionCatalog.Find(catalog.CatalogId) is { } entry)
        {
            string Value(string field) =>
                catalog.Values.TryGetValue(field, out var given) && given.Length > 0
                    ? given
                    : entry.Fields.FirstOrDefault(f => f.Name == field)?.Default ?? "";

            if (CatalogSummaries.Describe(entry.Id, Value, policy) is { } plain)
            {
                return plain;
            }
        }

        // "(shown below)" is true only in the full description, where the text follows.
        return string.Join("; ", actions.Select(a => PlanRenderer.DescribeAction(a, policy.PickedApps)))
            .Replace(" (shown below)", "", StringComparison.Ordinal);
    }

    /// <summary>Compile a draft and validate the result.</summary>
    public static DraftCompilation Compile(Draft draft, CompileOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        options ??= new CompileOptions();
        var policy = options.Policy;

        var errors = new List<DraftError>();
        var steps = draft.Steps ?? [];

        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            errors.Add(new(null, "name", "Give the automation a name."));
        }

        var hotkey = draft.Hotkey ?? [];
        if (hotkey.Count == 0)
        {
            errors.Add(new(null, "hotkey", "Press the key combination that should run it."));
        }

        if (steps.Count == 0)
        {
            errors.Add(new(null, null, "Add at least one step."));
        }

        if (steps.Count > options.MaxSteps && steps.Count > options.BaselineStepCount)
        {
            errors.Add(new(
                null,
                null,
                $"This automation has {steps.Count} steps; the limit is {options.MaxSteps}. "
                + "Remove a step, or raise \"Maximum steps per automation\" in Settings."));
        }

        var actions = new List<HotkeyAction>();
        var owners = new List<(int Step, IReadOnlyList<FieldPointer> Fields)>();
        var variables = new List<VariableDeclaration>();
        var variableOwners = new Dictionary<string, int>(StringComparer.Ordinal);
        var compiledSteps = new List<CompiledStep>();
        var total = 0;
        var capCrossed = false;
        long fixedWaitMs = 0;

        // Names an Advanced step already uses. A catalog step's positional ids and variables must
        // steer around them: raw actions keep the ids they had, so after a reorder or insert the
        // positional name a form step would take can already belong to one of them.
        var takenIds = new HashSet<string>(StringComparer.Ordinal);
        var takenVariables = new HashSet<string>(
            (draft.ExtraVariables ?? []).Select(v => v.Name), StringComparer.Ordinal);

        foreach (var advanced in steps.OfType<AdvancedStep>())
        {
            foreach (var action in Flatten(advanced.Actions ?? []))
            {
                if (action.Id is { Length: > 0 } id)
                {
                    takenIds.Add(id);
                }
            }
        }

        for (var index = 0; index < steps.Count; index++)
        {
            IReadOnlyList<CompiledPrimitive>? primitives = null;

            switch (steps[index])
            {
                case CatalogStep catalog:
                    var result = CompileAvoiding(catalog, index, policy, takenIds, takenVariables);
                    errors.AddRange(result.Errors);
                    primitives = result.Primitives;

                    if (primitives is not null)
                    {
                        foreach (var variable in result.Variables)
                        {
                            variables.Add(variable);
                            variableOwners.TryAdd(variable.Name, index);
                        }
                    }

                    break;

                case AdvancedStep { Actions.Count: > 0 } advanced
                    when HasNullAction(advanced.Actions):
                    // "[null]" in the Edit-as-JSON box deserialises to a list holding null without
                    // ever reaching the converter, so it arrives here rather than as a parse error.
                    errors.Add(new(index, null, "This advanced step has an empty (null) entry. Remove it from the JSON."));
                    break;

                case AdvancedStep { Actions.Count: > 0 } advanced:
                    primitives = [.. advanced.Actions.Select(a => new CompiledPrimitive(a))];
                    break;

                case AdvancedStep:
                    errors.Add(new(index, null, "This advanced step has no actions. Remove it."));
                    break;

                default:
                    errors.Add(new(index, null, "This step is empty. Choose an action or remove it."));
                    break;
            }

            if (primitives is null)
            {
                compiledSteps.Add(new(index, actions.Count, 0, 0, 0, "", StepVerification.NotCompiled));
                continue;
            }

            var first = actions.Count;
            foreach (var primitive in primitives)
            {
                actions.Add(primitive.Action);
                owners.Add((index, primitive.Fields));
            }

            var stepActions = primitives.Select(p => p.Action).ToList();
            var flat = Flatten(stepActions).ToList();
            total += flat.Count;
            fixedWaitMs += stepActions.OfType<WaitAction>().Sum(w => (long)w.DurationMs);

            // Named here because the validator can only say the plan as a whole is too big, and
            // one form step can compile to several primitives — the user needs to know which step
            // pushed it over, not that "the plan" did.
            if (!capCrossed && total > policy.MaxActions)
            {
                capCrossed = true;
                errors.Add(new(
                    index,
                    null,
                    $"Step {index + 1} takes this automation to {total} actions; the engine runs "
                    + $"at most {policy.MaxActions} in one automation. Remove steps or split "
                    + "this into two automations."));
            }

            var verifiable = flat.OfType<VerifiableAction>().ToList();
            var verified = verifiable.Count(a => a.Expect is not null);

            compiledSteps.Add(new(
                index,
                first,
                primitives.Count,
                verified,
                verifiable.Count,
                SummaryOf(steps[index], stepActions, policy),
                verifiable.Count == 0 ? StepVerification.NothingToVerify
                : verified == verifiable.Count ? StepVerification.Verified
                : verified == 0 ? StepVerification.Unverified
                : StepVerification.PartlyVerified));
        }

        // Only top-level fixed waits: they run unconditionally, so their sum is a floor on how long
        // the run takes. A wait inside an if or a loop may or may not run, and is left to the engine.
        if (fixedWaitMs > options.MaxRunDuration.TotalMilliseconds)
        {
            errors.Add(new(
                null,
                null,
                $"These steps wait {fixedWaitMs / 1000m:0.###} seconds in total. An automation can "
                + $"run for at most {options.MaxRunDuration.TotalSeconds:0.###} seconds, so this one "
                + "could never finish. Shorten or remove a Wait step."));
        }

        // Pressing its own hotkey cannot do anything: it is already running.
        for (var index = 0; index < steps.Count; index++)
        {
            if (steps[index] is CatalogStep { CatalogId: "press_keys" } press
                && press.Values?.GetValueOrDefault("keys") is { } pressed
                && KeyPress.Parse(pressed) is { } chord
                && chord.ToHashSet().SetEquals(hotkey))
            {
                errors.Add(new(index, "keys", "These keys are this automation's own hotkey. Choose different ones."));
            }
        }

        // The engine refuses these at run time (CommandBox), so the step could never work.
        var opener = actions.FindIndex(a => a is SendKeysAction keys && CommandBox.IsOpenedBy(keys.Keys));

        foreach (var index in Enumerable.Range(0, actions.Count)
            .Where(i => opener >= 0 && i > opener && owners[i].Step != owners[opener].Step)
            .Where(i => actions[i] is TypeTextAction
                || (actions[i] is SendKeysAction later && !TerminalInput.IsWindowChord(later.Keys)))
            .Select(i => owners[i].Step)
            .Distinct()
            .Where(i => steps[i] is CatalogStep))
        {
            errors.Add(new(
                index,
                null,
                $"Step {owners[opener].Step + 1} opens Start, search or the Run box. A hotkey can't type, paste or "
                + "press keys after that, because the text could run as a command. Remove one of the two steps."));
        }

        variables.AddRange(draft.ExtraVariables ?? []);

        var plan = new Automation
        {
            Name = (draft.Name ?? "").Trim(),
            Description = string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description.Trim(),
            Trigger = new Trigger { Keys = hotkey.Count == 0 ? [] : HotkeyChord.Normalise(hotkey) },
            Variables = variables,
            Actions = actions,
        };

        var json = JsonSerializer.Serialize(plan, DslJson.Indented);

        // Problems the form already reported in its own words are not repeated in the validator's.
        var placed = errors.Select(e => (e.Step, e.Field)).ToHashSet();

        foreach (var error in PlanValidator.Validate(json, policy).Errors)
        {
            // "No actions" and "too many actions" are the plan-level echo of something already
            // said about a step: none added, one that did not compile, or the one that crossed
            // the cap.
            if (error.Path == "/actions"
                && (steps.Count == 0
                    || capCrossed
                    || compiledSteps.Any(s => s.Verification == StepVerification.NotCompiled)))
            {
                continue;
            }

            var (step, field) = Place(error.Path, owners, variables, variableOwners);

            if (placed.Contains((step, field)))
            {
                continue;
            }

            errors.Add(new(step, field, error.Message));
        }

        return new DraftCompilation(plan, json, errors, compiledSteps);
    }

    /// <summary>
    /// Reopen a plan as a draft.
    /// </summary>
    /// <remarks>
    /// A step is shown as a form only when its origin names a current catalog entry at the current
    /// version and recompiles — at the step index the origin records — to exactly the primitives
    /// that follow, compared as canonical JSON, origin included. Everything else becomes an
    /// Advanced step holding the raw actions. Never a guess: a form that showed the wrong thing
    /// would be edited and saved as the wrong thing.
    /// <para>
    /// Recompiling at the recorded index, and keeping a non-matching step's actions together as one
    /// Advanced step, means one hand edit does not knock the steps after it out of the form, and
    /// opening and re-saving a plan leaves untouched steps byte for byte as they were. Only an
    /// action added or removed by hand shifts later steps, whose ids are then renumbered on save.
    /// </para>
    /// </remarks>
    public static Draft Decompile(Automation plan, PolicyOptions? policy = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        policy ??= PolicyOptions.Default;

        var declared = plan.Variables
            .GroupBy(v => v.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Type, StringComparer.Ordinal);

        var steps = new List<DraftStep>();
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var actions = plan.Actions;
        var i = 0;

        while (i < actions.Count)
        {
            // Actions before any origin were not written by the builder: one raw step each, so the
            // user can delete or reorder around them individually.
            if (actions[i].Origin is null)
            {
                steps.Add(new AdvancedStep([actions[i]]));
                i++;
                continue;
            }

            // A step is its origin'd action plus the origin-less ones after it. Kept together when
            // it does not match, so the step count — and with it every later step's index, id and
            // variable names — stays what it was, and re-saving does not renumber untouched steps.
            var end = i + 1;
            while (end < actions.Count && actions[end].Origin is null)
            {
                end++;
            }

            var group = actions.Skip(i).Take(end - i).ToList();

            if (TryMatch(group, declared, policy) is { } match)
            {
                steps.Add(match.Step);
                claimed.UnionWith(match.Variables);

                // Hand-added actions after a step that otherwise matches: the step stays a form,
                // and what was added follows it as raw actions.
                if (match.Length < group.Count)
                {
                    steps.Add(new AdvancedStep(group.Skip(match.Length).ToList()));
                }
            }
            else
            {
                steps.Add(new AdvancedStep(group));
            }

            i = end;
        }

        return new Draft
        {
            Name = plan.Name,
            Description = plan.Description,
            Hotkey = plan.Trigger.Keys,
            Steps = steps,
            ExtraVariables = [.. plan.Variables.Where(v => !claimed.Contains(v.Name))],
        };
    }

    // ---------------------------------------------------------------------------------

    private sealed record StepResult(
        IReadOnlyList<CompiledPrimitive>? Primitives,
        IReadOnlyList<VariableDeclaration> Variables,
        IReadOnlyDictionary<string, string> Values,
        IReadOnlyList<DraftError> Errors);

    private sealed record Match(CatalogStep Step, int Length, IReadOnlyList<string> Variables);

    private static Match? TryMatch(
        List<HotkeyAction> actions,
        Dictionary<string, VariableType> declared,
        PolicyOptions policy)
    {
        const int start = 0;

        if (actions[start].Origin is not { } origin
            || origin.Step < 0
            || ActionCatalog.Find(origin.Catalog) is not { } entry
            || entry.Version != origin.Version)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var param in origin.Params)
        {
            if (!values.TryAdd(param.Name, param.Value))
            {
                return null;
            }
        }

        var keepGoing = actions[start] switch
        {
            VerifiableAction v => v.OnError == OnErrorBehaviour.Continue,
            WaitAction w => w.OnError == OnErrorBehaviour.Continue,
            _ => false,
        };

        var step = new CatalogStep(entry.Id, values, keepGoing);
        // The prefix the step was compiled with is recoverable from its first id: s3, or s3r2 when
        // s3 was taken. Anything else is not something this compiler wrote.
        var prefix = PrefixOf(origin.Step);
        if (actions[start].Id is { } id && IsAlternatePrefix(id, origin.Step))
        {
            prefix = id;
        }

        var result = CompileStep(step, origin.Step, policy, prefix);

        if (result.Primitives is not { } primitives
            || result.Errors.Count > 0
            || start + primitives.Count > actions.Count)
        {
            return null;
        }

        for (var k = 0; k < primitives.Count; k++)
        {
            if (!string.Equals(Canonical(primitives[k].Action), Canonical(actions[start + k]), StringComparison.Ordinal))
            {
                return null;
            }
        }

        foreach (var variable in result.Variables)
        {
            if (!declared.TryGetValue(variable.Name, out var type) || type != variable.Type)
            {
                return null;
            }
        }

        return new Match(
            step with { Values = result.Values },
            primitives.Count,
            [.. result.Variables.Select(v => v.Name)]);
    }

    private static string Canonical(HotkeyAction action) =>
        JsonSerializer.Serialize<HotkeyAction>(action, DslJson.Options);

    /// <summary>Check one catalog step's fields and build its primitives.</summary>
    private static string PrefixOf(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"s{index + 1}");

    private static string PrefixOf(int index, int attempt) =>
        attempt <= 1
            ? PrefixOf(index)
            : string.Create(CultureInfo.InvariantCulture, $"s{index + 1}r{attempt}");

    /// <summary><c>s{n}r{k}</c> with k ≥ 2: a prefix <see cref="CompileAvoiding"/> could have chosen.</summary>
    private static bool IsAlternatePrefix(string id, int index)
    {
        var head = PrefixOf(index) + "r";
        return id.StartsWith(head, StringComparison.Ordinal)
            && int.TryParse(id.AsSpan(head.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var k)
            && k >= 2
            && string.Equals(PrefixOf(index, k), id, StringComparison.Ordinal);
    }

    /// <summary>
    /// Compile a catalog step under the first prefix in the fixed sequence s{n}, s{n}r2, s{n}r3, …
    /// whose ids and variables are all free, then mark them taken.
    /// </summary>
    /// <remarks>
    /// Deterministic: the same draft always picks the same prefix, so round trips and goldens hold.
    /// With no clash — every plan the builder writes without hand edits — it is plain s{n}.
    /// </remarks>
    private static StepResult CompileAvoiding(
        CatalogStep step,
        int index,
        PolicyOptions policy,
        HashSet<string> takenIds,
        HashSet<string> takenVariables)
    {
        const int attempts = 100;
        StepResult result = CompileStep(step, index, policy, PrefixOf(index));

        for (var attempt = 2; attempt <= attempts && result.Primitives is not null && Clashes(result); attempt++)
        {
            result = CompileStep(step, index, policy, PrefixOf(index, attempt));
        }

        // Out of attempts (a pathological draft): keep the last try, and let the validator report
        // the duplicate against the step.
        if (result.Primitives is { } primitives)
        {
            takenIds.UnionWith(Flatten(primitives.Select(p => p.Action)).Select(a => a.Id).OfType<string>());
            takenVariables.UnionWith(result.Variables.Select(v => v.Name));
        }

        return result;

        bool Clashes(StepResult candidate) =>
            Flatten(candidate.Primitives!.Select(p => p.Action)).Any(a => a.Id is { } id && takenIds.Contains(id))
            || candidate.Variables.Any(v => takenVariables.Contains(v.Name));
    }

    private static bool HasNullAction(IEnumerable<HotkeyAction?> actions) =>
        actions.Any(a => a switch
        {
            null => true,
            IfAction branch => HasNullAction(branch.Then ?? []) || HasNullAction(branch.Else ?? []),
            ForEachAction loop => HasNullAction(loop.Body ?? []),
            _ => false,
        });

    private static StepResult CompileStep(CatalogStep step, int index, PolicyOptions policy, string prefix)
    {
        var errors = new List<DraftError>();
        var raw = step.Values ?? new Dictionary<string, string>();

        if (string.IsNullOrWhiteSpace(step.CatalogId))
        {
            errors.Add(new(index, null, "Choose an action for this step, or remove it."));
            return new StepResult(null, [], raw, errors);
        }

        if (ActionCatalog.Find(step.CatalogId) is not { } entry)
        {
            errors.Add(new(index, null, $"\"{step.CatalogId}\" is not an action Thirdkey knows."));
            return new StepResult(null, [], raw, errors);
        }

        foreach (var name in raw.Keys)
        {
            if (!entry.Fields.Any(f => string.Equals(f.Name, name, StringComparison.Ordinal)))
            {
                errors.Add(new(index, name, $"\"{entry.Title}\" has no field called \"{name}\"."));
            }
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in entry.Fields)
        {
            var given = raw.TryGetValue(field.Name, out var value) ? value : null;
            var (normalised, problem) = Check(field, given, policy);

            if (problem is not null)
            {
                errors.Add(new(index, field.Name, problem));
            }

            values[field.Name] = normalised;
        }

        if (errors.Count > 0)
        {
            return new StepResult(null, [], values, errors);
        }

        var context = new StepContext(index, values, step.KeepGoing, policy, prefix);
        var primitives = entry.Build(context).ToList();

        if (context.Errors.Count > 0 || primitives.Count == 0)
        {
            errors.AddRange(context.Errors.Select(e => new DraftError(index, e.Field, e.Message)));
            if (primitives.Count == 0 && context.Errors.Count == 0)
            {
                errors.Add(new(index, null, $"\"{entry.Title}\" produced nothing to run."));
            }

            return new StepResult(null, [], values, errors);
        }

        var origin = new ActionOrigin
        {
            Catalog = entry.Id,
            Version = entry.Version,
            Step = index,
            Params = [.. entry.Fields.Select(f => new OriginParam { Name = f.Name, Value = values[f.Name] })],
        };

        primitives[0] = primitives[0] with { Action = primitives[0].Action with { Origin = origin } };

        return new StepResult(primitives, context.Variables, values, errors);
    }

    /// <summary>Check one field, returning its normalised value and any problem.</summary>
    private static (string Value, string? Problem) Check(
        FieldDefinition field, string? given, PolicyOptions policy)
    {
        // Text is taken verbatim — a snippet's leading spaces or trailing newline are the user's.
        var text = given ?? field.Default ?? "";
        if (field.Kind != FieldKind.Text)
        {
            text = text.Trim();
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return field switch
            {
                { Kind: FieldKind.Bool } => ("false", null),
                { Required: false } => ("", null),
                { Kind: FieldKind.App } => ("", "Choose an app."),
                { Kind: FieldKind.Choice } => ("", $"Choose a {field.Label.ToLowerInvariant()}."),
                _ => ("", $"{field.Label} is required."),
            };
        }

        // No escape exists for template syntax, so text that looks like a variable reference would
        // be read as one: refused here, where the user can fix it, instead of failing validation
        // with a message about variables they never declared.
        if (field.Kind is not (FieldKind.Bool or FieldKind.Choice or FieldKind.Seconds or FieldKind.App)
            && text.Contains("${", StringComparison.Ordinal))
        {
            return (text, "This cannot contain \"${\": Thirdkey would read it as a variable.");
        }

        switch (field.Kind)
        {
            case FieldKind.App:
                var app = CatalogApps.Find(text, policy);
                if (app is null)
                {
                    return (text, "Choose an app from the list.");
                }

                if (field.TakesPath && !app.TakesPath)
                {
                    return (app.Name, $"{app.DisplayName} is a Store app, and Thirdkey cannot open a file "
                                      + "or folder in one yet. Choose another app.");
                }

                return field.NeedsProcess && app.ProcessName is null
                    ? (app.Name, $"Thirdkey cannot tell which window belongs to {app.DisplayName}, "
                                 + "so this action cannot target it. Choose another app.")
                    : (app.Name, null);

            case FieldKind.Folder or FieldKind.File or FieldKind.Path:
                if (!WindowsPath.IsAbsolute(text))
                {
                    return (text, "Choose a full path, such as C:\\Users\\you\\Documents.");
                }

                if (ForbiddenInPath(text) is { } bad)
                {
                    return (text, $"A Windows path cannot contain {bad}. Choose the file or folder again.");
                }

                // Checked here as well as by the validator because a path passed as an argument
                // (open_app_with_path) is not a field the validator knows to treat as a path. No
                // roots means no path is allowed (PolicyOptions.AllowedRoots), the same answer the
                // validator and the run-time guard give.
                var roots = policy.Roots;

                if (roots.Count == 0)
                {
                    return (text, "No folders are allowed for automations on this machine, so a path "
                                  + "cannot be used here.");
                }

                if (!roots.Any(root => WindowsPath.IsUnder(text, root)))
                {
                    return (text, "Hotkeys aren't allowed to use this folder yet.");
                }

                return field.IsPicture && !Pictures.IsPicture(text)
                    ? (text, Pictures.Refusal)
                    : (text, null);

            case FieldKind.Keys:
                if (KeyPress.Parse(text) is not { } keys)
                {
                    return (text, "Choose the keys to press again.");
                }

                return KeyPress.Problem(keys) is { } unusable
                    ? (KeyPress.Format(keys), unusable)
                    : (KeyPress.Format(keys), null);

            case FieldKind.Url:
                return IsWebAddress(text)
                    ? (text, null)
                    : (text, "Enter a full web address starting with https:// or http://.");

            case FieldKind.Seconds:
                if (!decimal.TryParse(
                        text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds))
                {
                    return (text, "Enter a number of seconds, such as 1.5.");
                }

                var ms = (int)Math.Round(Math.Min(seconds, 1_000_000m) * 1000m, MidpointRounding.AwayFromZero);
                if (!policy.WaitDuration.Contains(ms))
                {
                    return (text, string.Create(
                        CultureInfo.InvariantCulture,
                        $"Enter between {policy.WaitDuration.Min / 1000m:0.###} and "
                        + $"{policy.WaitDuration.Max / 1000m:0.###} seconds."));
                }

                return ((ms / 1000m).ToString("0.###", CultureInfo.InvariantCulture), null);

            case FieldKind.Choice:
                return field.Options.Any(o => string.Equals(o.Value, text, StringComparison.Ordinal))
                    ? (text, null)
                    : (text, "Choose one of: " + string.Join(", ", field.Options.Select(o => o.Label)) + ".");

            case FieldKind.Bool:
                return text.ToLowerInvariant() switch
                {
                    "true" => ("true", null),
                    "false" => ("false", null),
                    _ => (text, "Must be true or false."),
                };

            case FieldKind.Text when field.IsTyped && text.Any(char.IsControl):
                // A line break types as Enter, which sends a chat message or runs a command.
                return (text, "Typed text has to fit on one line. Use Paste a snippet for more, or add a "
                              + "Press keys step for Enter.");

            case FieldKind.Text when field.IsTyped && text.Length > TypedTextLimit:
                return (text, $"Typing this would take too long. Use up to {TypedTextLimit} characters, or "
                              + "Paste a snippet.");

            default:
                return (text, null);
        }
    }

    /// <summary>Longest text a step types. At the engine's pace that is about ten seconds.</summary>
    private const int TypedTextLimit = 1000;

    /// <summary>
    /// A character Windows refuses anywhere in a path, described for the user, or null. A colon is
    /// allowed only as the drive separator; anywhere else it names an alternate data stream.
    /// </summary>
    /// <remarks>An explicit set rather than <c>Path.GetInvalidPathChars()</c>, which differs by OS.</remarks>
    private static string? ForbiddenInPath(string path)
    {
        for (var i = 0; i < path.Length; i++)
        {
            var c = path[i];

            if (c < ' ')
            {
                return "a control character";
            }

            if (c is '"' or '<' or '>' or '|' or '*' or '?')
            {
                return $"\"{c}\"";
            }

            if (c == ':' && !(i == 1 && char.IsAsciiLetter(path[0])))
            {
                return "\":\" except after the drive letter";
            }
        }

        return null;
    }

    /// <summary>Whether a web address can be opened. <see cref="WebAddress"/> has the rule.</summary>
    public static bool IsWebAddress(string? text) => WebAddress.IsAllowed(text);

    /// <summary>Map a validator pointer back to the step and field that produced it.</summary>
    private static (int? Step, string? Field) Place(
        string pointer,
        List<(int Step, IReadOnlyList<FieldPointer> Fields)> owners,
        List<VariableDeclaration> variables,
        Dictionary<string, int> variableOwners)
    {
        if (pointer.StartsWith("/name", StringComparison.Ordinal))
        {
            return (null, "name");
        }

        if (pointer.StartsWith("/description", StringComparison.Ordinal))
        {
            return (null, "description");
        }

        if (pointer.StartsWith("/trigger", StringComparison.Ordinal))
        {
            return (null, "hotkey");
        }

        var segments = pointer.Split('/');

        if (segments.Length >= 3
            && segments[1] == "variables"
            && int.TryParse(segments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var v)
            && v < variables.Count
            && variableOwners.TryGetValue(variables[v].Name, out var owner))
        {
            return (owner, null);
        }

        if (segments.Length < 3
            || segments[1] != "actions"
            || !int.TryParse(segments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var a)
            || a >= owners.Count)
        {
            return (null, null);
        }

        var (step, fields) = owners[a];
        var rest = pointer[("/actions/" + segments[2]).Length..];

        var best = fields
            .Where(f => f.Location.Length == 0
                        || rest == f.Location
                        || rest.StartsWith(f.Location + "/", StringComparison.Ordinal))
            .OrderByDescending(f => f.Location.Length)
            .FirstOrDefault();

        return (step, best?.Field);
    }

    private static IEnumerable<HotkeyAction> Flatten(IEnumerable<HotkeyAction?> actions)
    {
        foreach (var action in actions)
        {
            if (action is null)
            {
                continue;
            }

            yield return action;

            var nested = action switch
            {
                IfAction branch => branch.Then.Concat(branch.Else),
                ForEachAction loop => loop.Body,
                _ => [],
            };

            foreach (var inner in Flatten(nested))
            {
                yield return inner;
            }
        }
    }
}
