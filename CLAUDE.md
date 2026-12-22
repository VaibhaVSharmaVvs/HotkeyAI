# Thirdkey

Windows tray app: a global hotkey fires a validated automation plan, which the engine
executes, verifies, and can roll back. See `PLAN.md` for what is being built and the safety
controls, and `docs/decisions.md` for why the design is the way it is.

**Stack:** C# / .NET 10 (LTS), WPF. Two processes — `Thirdkey.Agent` (tray, always resident,
owns the hotkey pump, and hosts the overlays, dashboard and builder) and `Thirdkey.Cli`.
`Thirdkey.Ui` is a WPF library the agent hosts, not a process of its own. `Thirdkey.Core` targets plain `net10.0` with no Windows dependencies.

## The one thing to understand

The LLM plans; the application executes. Those are separate, always. A plan is a **validated
JSON artefact**, never generated code — which is what makes it previewable, diffable,
versionable, and safe to run on a keypress.

**Users build automations in the form.** The builder compiles form steps into a plan through the
action catalog (`src/Thirdkey.Core/Catalog`). Automations can also be written by hand or in Claude
Code against the schema, which is a normal task in this repo. The app does not call any AI yet;
Goal 3 in `PLAN.md` adds that, and it will fill in the form rather than write plans. Comments
that say "V2" mean that step.

## Authoring an automation

The contract is `schema/thirdkey-dsl-v1.schema.json` — draft 2020-12, and authoritative. Read
it before writing a plan; do not infer the shape from the examples alone. `docs/capabilities.md`
is the readable summary of the same thing.

1. Read the schema, particularly the `description` on each action and property. They state the
   real constraints, including the numeric bounds the schema itself cannot express.
2. Write the plan to `examples/<name>.json` (or the live automations folder once the agent
   exists).
3. **Validate before claiming it works:**
   ```powershell
   dotnet run --project src/Thirdkey.Cli -- validate <file>
   dotnet run --project src/Thirdkey.Cli -- validate <file> --json   # for a fix loop
   ```
   Errors carry a JSON Pointer and say what to change. Exit codes: `0` valid, `1` invalid,
   `2` bad usage or unreadable file — so a loop can branch on them without parsing output.
4. **Check the plan says what you meant**, not just that it parses:
   ```powershell
   dotnet run --project src/Thirdkey.Cli -- explain <file>
   ```
   This prints the same preview the UI will show, including which actions are `(unverified)`.
   An automation that validates but explains wrongly is still wrong.
5. Iterate on validator errors until clean. Do not hand-wave a plan as correct without running
   the validator — schema validity is cheap to check and expensive to guess at.

### Rules that matter when writing plans

- **Follow the execution hierarchy.** Native API → app CLI/arguments → UI Automation →
  synthetic input, in that order. Prefer `launch_process` with `argv` over focusing a window
  and sending keystrokes. Prefer `send_appcommand` over focusing a media player. `send_keys` is
  a last resort — it cannot reach elevated windows and fails *silently* there.
- **Prefer `app` over `path`** on `launch_process`. Naming a logical application lets the engine
  resolve the executable from its registry, which is what makes a plan survive machine changes
  and app updates. A name ending in 32 hex digits is an app someone picked on their own PC. It works
  only there, so never write one into an example.
- **Add an `expect` wherever it is meaningful.** An action with no postcondition is reported to
  the user as unverified. Only five checks are verifiable — see `Postcondition` in the schema.
  Don't invent verification that isn't real.
- **Declare every variable** in `variables` before using it, with the right type. The policy
  layer checks dataflow: reading an undeclared variable, reading one nothing ever writes, or
  writing the wrong type (a `list_directories` produces a `pathList`, and picking from one
  yields a `path`, not `text`) are all errors.
- **Respect the numeric bounds** stated in each property's `description`. The schema cannot
  encode them — they are enforced by the policy layer, which is why they are written down.
- **`launch_process` with a `path` needs an allowed root**, and a path built from a variable is
  refused because it cannot be checked before the plan runs. Prefer `app`.
- **Nesting:** three action levels. `if`/`foreach` may contain one more `if`/`foreach`, and that
  inner one may contain leaf actions only. Deliberate limit — keeps plans statically analysable
  and the schema non-recursive.
- **Never put secrets in a plan.** Plans are plain JSON on disk.
- **`argv` is a list of separate arguments**, never a command line. No quoting, no escaping, no
  shell metacharacter meaning. There is deliberately no shell primitive.

## Repo layout

```
schema/     thirdkey-dsl-v1.schema.json   the contract, hand-authored, source of truth
docs/       capabilities.md                generated from the schema; do not hand-edit
            decisions.md                   why the design is the way it is
            spike-findings.md              what was observed about Windows; keep as evidence
            qa/builder-test-plan.md        manual test plan for the builder
examples/   reference automations          also the regression corpus + first-run examples
tools/      schema-checks/                 Python schema hygiene + example validation
src/        Thirdkey.Core                  DSL, schema, validators — no Windows deps
            Thirdkey.Engine                executor + safety controls, against IDesktop
            Thirdkey.Windows               Win32 IDesktop -- the only project using Win32
            Thirdkey.Cli                   validate / explain / run / list / approve / autostart
            Thirdkey.Agent                 tray host: hotkeys, panic key, execution log, dashboard
            Thirdkey.Ui                    overlays, tray icon, dashboard, builder
tests/      Thirdkey.Core.Tests            conformance, validators, error quality
            Thirdkey.Engine.Tests          safety controls and execution, via FakeDesktop
            Thirdkey.Windows.Tests         the pure decisions in the Win32 layer; Windows-only
            corpus/plans                   59 golden plans: the regression suite
            corpus/rendered                their pinned previews, one file per plan
            Shared/                        linked into both cross-platform test projects
```

## Conventions

- **Schema first.** Adding a primitive means: schema (with a written `description`) → the C#
  record → regenerate `docs/capabilities.md`. Never the other way round; a bidirectional
  conformance test fails if the records and schema disagree.
- **Descriptions are prompt material.** Every `description` in the schema is read by a planner.
  Write them for a model that has never seen this DSL, and state the policy bounds there since
  the schema can't encode them.
- **Keep the schema inside the structured-output subset** — no `minimum`/`maxLength`/`if`/`not`.
  Those constraints belong in the policy validator, so the schema can be handed to an AI API
  unchanged. `tools/schema-checks/check_schema.py` enforces this.
- **The picker's ranking lives in `Core`, not in the WPF project.** `FuzzyMatcher` is a pure
  function with tests that run on Linux CI, because ranking is the only part of an overlay that
  can be quietly wrong: showing the right items in the wrong order looks fine in a screenshot and
  costs someone the wrong project. `Thirdkey.Ui` renders what it is told and decides nothing.
- **`Thirdkey.Core` and `Thirdkey.Engine` stay free of Windows dependencies.** The engine
  reaches the OS only through `IDesktop`, which is what makes the safety controls testable —
  step caps, the panic key, the sensitive-window guard and the path guard all have tests that
  run on Linux CI. Anything touching Win32 belongs in `Thirdkey.Windows` or above it.
  CI has two build jobs, and the split *is* the enforcement: `core-and-engine-on-linux` builds and
  tests those four projects by name on Ubuntu, so a Windows reference creeping into either one
  fails there immediately; `everything-on-windows` covers the Win32 layer, the overlays, the tray
  and the dashboard. Adding a project to the Linux job, or referencing a Windows project from
  Core or Engine, is the thing to refuse — not the existence of the Windows job, which V1's WPF
  UI requires.
- **Adding a primitive means teaching the executor too**, not just the schema and the renderer.
  `PlanExecutor.DispatchAsync` has a case per action; the fallback returns a failure naming the
  omission rather than silently doing nothing.
- Safety controls (panic key, step caps, sensitive-window guard, trust-on-first-use signing)
  are requirements, not polish. See `PLAN.md` § Safety controls before touching
  the executor or the store.

## Commands

### The regression corpus

`tests/corpus/plans` holds 59 plans that must survive every change to the DSL, and
`tests/corpus/rendered` holds the preview each one produces. Between them they pin what an
automation *means*: the validator's verdict, the round trip through JSON, and the text a user
reads before approving. Fifteen are realistic automations; the rest each pin one dimension —
a postcondition type, a predicate, a nesting depth, a selector field — and
`catalog-every-entry` pins what each builder catalog action (`src/Thirdkey.Core/Catalog`)
compiles to. Regenerate that one only when a catalog entry's version is bumped.

Changing the renderer deliberately means regenerating the previews and **reading the diff**:

```powershell
$env:THIRDKEY_UPDATE_GOLDENS = "1"; dotnet test tests/Thirdkey.Core.Tests; $env:THIRDKEY_UPDATE_GOLDENS = $null
```

Regenerating without reading the diff defeats the test. A corpus plan is also executed against
`FakeDesktop`, which is what catches a primitive added to the schema and the records but never
taught to `PlanExecutor.DispatchAsync`.

```powershell
# authoring an automation
dotnet run --project src/Thirdkey.Cli -- validate examples/my-plan.json
dotnet run --project src/Thirdkey.Cli -- validate examples/my-plan.json --json
dotnet run --project src/Thirdkey.Cli -- explain  examples/my-plan.json
dotnet run --project src/Thirdkey.Cli -- schema           # print the contract

# running a plan that prompts
dotnet run --project src/Thirdkey.Cli -- run examples/my-plan.json          # console prompts
dotnet run --project src/Thirdkey.Cli -- run examples/my-plan.json --ui     # the real overlays

# the resident agent (it is windowed, so anything console-shaped is a CLI verb)
dotnet run --project src/Thirdkey.Cli -- list                 # what is installed and approved
dotnet run --project src/Thirdkey.Cli -- approve              # review and approve pending plans
dotnet run --project src/Thirdkey.Cli -- autostart on|off|status

# publishing: always both, into one folder. They share Thirdkey.Engine.dll, so publishing one
# leaves the other bound to a stale copy and it dies with MissingMethodException.
dotnet publish src/Thirdkey.Agent -c Release -o "$env:LOCALAPPDATA\Thirdkey\app"
dotnet publish src/Thirdkey.Cli   -c Release -o "$env:LOCALAPPDATA\Thirdkey\app"

# whole-repo checks (both run in CI)
python tools/schema-checks/check_schema.py schema/thirdkey-dsl-v1.schema.json
python tools/schema-checks/validate_examples.py .
python tools/schema-checks/gen_capabilities.py . --check

# the app icon. Only when the logo changes: the .ico is committed, because MSBuild's
# ApplicationIcon needs a file on disk and Thirdkey.Ui embeds the same file for the tray.
# Needs headless Chrome to rasterise the SVG — a design-time dependency, never a build one.
python tools/icon/make_icon.py .
dotnet build
dotnet test
```

Adding a primitive means all of: schema (with a `description`) → the C# record and its
`[DslType]` → a case in `PlanRenderer.DescribeAction` → an example that exercises it →
regenerate `docs/capabilities.md`. Every one of those is gated by a test or a CI check, so
skipping a step fails the build rather than shipping a half-added primitive.
