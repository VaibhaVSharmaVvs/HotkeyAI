# Direction change: user-first, AI-assisted

Status: **proposal, December 2026.** Nothing here is built. `PLAN.md` remains the record of V1
as shipped; this document supersedes its *product direction* (who authors automations, and how)
and leaves its *architecture and safety controls* standing. Naming and the logo are in
[`brand.md`](brand.md).

---

## 1. The shift in one paragraph

V1 is an **AI-first** product: the only way to create an automation is to have an LLM (today, a
person running Claude Code) write a JSON plan, which the app then validates and runs. The new
direction makes it **user-first**: a person builds an automation themselves in a form —
*hotkey → steps (action + target)* — the way they would build a rule in a workflow tool, and the AI
becomes an **optional assistant** that fills in that same form from a sentence. The user always
sees, edits and approves the result before it can run.

| | V1 (today) | New direction |
|---|---|---|
| Primary author | An LLM, via Claude Code | The user, via a form |
| Role of AI | The only authoring path | An assistant that pre-fills the form |
| What the user reviews | A rendered JSON plan | The form they (or the AI) filled in, plus the same preview |
| Vocabulary the user sees | 25 engine primitives, `expect`, `onError`, variables | Everyday actions: *Open an app*, *Change wallpaper*, *Play/Pause* |
| Works with no AI at all | No (needs Claude Code) | **Yes** — the default path |

## 2. What does not change

This is a change of **authoring surface**, not of engine. Everything that makes the app safe and
dependable carries over untouched, and the plan deliberately reuses it:

- **The DSL is still the one contract.** A form-built automation compiles to the same
  `schema/hotkeyai-dsl-v1.schema.json` plan, goes through the same schema + policy validation,
  and is executed by the same `PlanExecutor`. There is no second engine and no second format.
- **All seven safety controls** in `PLAN.md` § Non-negotiable safety controls — panic key, step
  caps, allowlist validator, sensitive-window guard, trust-on-first-use, per-run confirmation of
  destructive actions, no secrets in logs, no egress without redaction.
- **"The LLM plans; the application executes."** Still true; the AI simply now hands its output
  to the user instead of to the approval queue.
- **Execution hierarchy, verification, version history, diff and rollback, the regression
  corpus.** The form is a new way in; none of these care how a plan was written.

That is the strongest argument for this direction: almost all of the hard, risky V1 work is
reusable, and what is new is mostly UI plus one well-bounded Core component (§4).

## 3. The model: Hotkey → Action → Target

Each automation is a short sequence the user reads left to right:

```
 WHEN  I press  Ctrl + Shift + M
 DO    Open an app            →  Spotify
 THEN  Play / Pause           →  (system-wide, no target)
```

| Concept | What the user picks | Maps to |
|---|---|---|
| **Hotkey** | A key combination, captured by pressing it | `trigger` (`type: hotkey`, `keys`) — already exists, with the live availability check from the hotkey-capture work |
| **Action** | One entry from a curated, searchable catalog | A **catalog action** (§4), which compiles to one or more DSL primitives |
| **Target** | Whatever that action acts on: an app, a folder, a file, a website, an image, a window, or nothing | The catalog action's parameters, filled by a picker suited to the type |

**On the word "respondent":** the rough idea called the third slot the *respondent*. Recommend
**Target** instead — it is the term people already know from Zapier, Power Automate and IFTTT,
and "respondent" reads as a person answering a survey. The UI label can be contextual
("Which app?", "Which folder?") so the generic word rarely appears at all.

**On the word "Trigger":** the UI says **Hotkey** everywhere a person reads it ("Hotkey",
"Change hotkey", "This hotkey is taken"). It is concrete, and it stays meaningful even if the
product name stops containing it. The DSL field keeps its name, `trigger`: it is part of the
contract every saved plan and the V2 structured-output schema depend on, and it is a
discriminated object so that non-hotkey triggers stay possible later. Renaming a JSON field to
change a UI label would break every plan on disk for no user-visible gain.

An automation has **one or more steps** (action + target pairs), run top to bottom — see §3.1.

### 3.1 Multi-step workflows

Multi-step is the normal case, not an extension: "open Spotify → press play" is two steps. The
engine has run multi-step plans since V1 (a plan is an ordered `actions` list); what the builder
adds is a way for a person to compose them without writing JSON. The rough parity target is what
people do with AutoHotkey hotkeys — a short sequence of app, window, media, text and file
actions — without its scripting.

```
 HOTKEY  Ctrl + Shift + P
 STEP 1  Open an app              →  Spotify          wait until it's ready ✓
 STEP 2  Wait                     →  1.5 seconds
 STEP 3  Play / Pause             →  (no target)
                                                     [+ Add step]
```

How a sequence behaves, and what the form exposes:

| Concern | Behaviour | In the form |
|---|---|---|
| **Order** | Steps run strictly top to bottom, one at a time. No parallel steps. | Drag handle and move up/down on each step |
| **Waiting for the previous step** | Catalog actions that start something wait for it to be ready before the next step runs: *Open an app* compiles to `launch_process` with a `process_running` check, plus `wait_for_window` when "wait until it's ready" is on (default). Apps that show a window before they accept input — Spotify and media keys is the known case — need an explicit *Wait* step. | "Wait until it's ready" toggle on actions that launch; a *Wait* catalog action (seconds) |
| **When a step fails** | Default **Stop**: the run ends and the failure names the step. *Keep going* maps to `onError: continue`. | "If this step fails: Stop / Keep going" per step, collapsed under *More* |
| **Passing data between steps** | Kept *inside* one catalog action in this phase: *Pick a project and open it* is one step to the user and three primitives (`list_directories` → `show_picker` → `launch_process`) underneath, with its variables generated. Exposing variables across user steps ("use the folder from step 2") is deferred: it is where a form turns into a programming language. | Not exposed; such plans show as Advanced steps |
| **Branching and loops** | Stay in the DSL (`if`, `foreach`). Imported or AI-written plans that use them open with those steps as **Advanced steps** (§4, point 3). | Read-only preview + "Edit as JSON" |
| **Verification** | Each step shows whether the engine can confirm it worked, from the compiled plan's `expect`. | ✓ or "unverified" badge per step, matching the preview |
| **Test run** | Test-run mode highlights the step currently running and stops at the failing one. | Existing test-run view, step-indexed |

**How many steps.** Users add, remove and reorder steps freely. A setting, **Maximum steps per
automation**, caps the builder: **default 10**, allowed **1 to 50**. Two different limits are in
play and must not be confused:

- the *setting* counts **user steps** in the form, and exists so a typo-sized mistake does not
  produce a 200-row form and so a user can keep automations small on purpose;
- the engine's existing caps — **200 compiled actions and 120 seconds per run**
  (`PLAN.md` safety control 1) — count **primitives** and are not configurable. One user step can
  compile to several primitives, so the compiler checks the compiled total too, and refuses with a
  message naming the step that pushed it over.

The setting is a builder preference, stored with the agent's settings; it never changes whether
an existing automation runs. Lowering it below an existing automation's step count leaves that
automation working and editable, but the form will not add steps to it until it is under the
limit.

## 4. The key design decision: an action catalog between the user and the DSL

The form cannot expose DSL primitives directly. `launch_process` with `argv`, `expect`,
`onError`, typed variables and allowed roots is an engineer's vocabulary — exactly what the target
user should never have to learn (`PLAN.md` § Context: "someone who does not know AutoHotkey").
Nor should the form get its own engine, which would bypass every safety control.

So introduce an **action catalog**: a versioned, data-driven list of user-facing actions, each of
which declares its form fields and how it compiles to DSL.

```
  Form (UI)                Action catalog (Core)                 DSL plan (Core)
  ─────────               ──────────────────────                ───────────────
  Action: Open an app  →  open_app { app: "spotify" }        →  launch_process { app: "spotify" }
  Target: Spotify                                                + expect window_exists
                                                                 + sensible timeout / onError
```

Properties that make this work:

1. **Lives in `HotkeyAI.Core`, no Windows dependencies**, so compile and decompile are pure
   functions tested on Linux CI — the same reasoning as `FuzzyMatcher` living in Core. The WPF
   form renders what the catalog describes and decides nothing.
2. **Compiles to a fully verified plan.** Each catalog entry bakes in the right execution-hierarchy
   choice, the right `expect`, a timeout and an `onError`. Users get verification without knowing
   the word; the catalog author (us) makes the choice once, correctly.
3. **Round-trips.** Each compiled group of primitives carries an `origin` annotation
   (`{ "catalog": "open_app", "version": 1, "params": { … } }`). Opening a saved automation
   re-reads the origins and shows the form. If the primitives no longer match what the origin
   would compile to (hand-edited, or AI-written raw DSL), the step is shown honestly as an
   **Advanced step** — read-only preview, editable as JSON — rather than guessed at.
   *Schema impact:* `origin` is a new optional, non-executing property on actions. Additive, so
   it can stay in `schemaVersion: 1`; it must still be added schema-first with a `description`,
   and it must stay inside the structured-output subset.
4. **Catalog entries are versioned.** Changing what `open_app` compiles to is a new catalog
   version; existing automations keep their compiled plan (which is what was approved) until the
   user re-saves. A compiled plan is never silently rewritten — that would defeat approval.
5. **Gated like primitives.** A catalog entry needs: a definition, compile + decompile tests, a
   golden in `tests/corpus`, and a line in a generated `docs/catalog.md`. Same "every step is
   gated by a test" rule CLAUDE.md applies to primitives.

### 4.1 Starting catalog

Grouped the way the picker will show them. "New primitive" means the engine cannot do it today.

| Group | Catalog action | Target | Compiles to | Status |
|---|---|---|---|---|
| Apps | Open an app | App (from the registry + installed apps) | `launch_process` `app` | ✅ today |
| Apps | Open an app with a file or folder | App + path | `launch_process` `app` + `argv` | ✅ today |
| Apps | Switch to an app | App / window | `focus_window` | ✅ today |
| Apps | Close an app | App | `terminate_process` (confirms every run) | ✅ today |
| Windows | Maximize / minimize / move the window | Window, monitor | `maximize_window` / `minimize_window` / `move_window` | ✅ today |
| Files | Open a folder / file | Path | `open_path` | ✅ today |
| Files | Pick a project and open it | Folder + app | `list_directories` → `show_picker` → `launch_process` | ✅ today (the `project-launcher` example) |
| Web | Open a website | URL + browser | `launch_process` `app: chrome` + `argv: [url]` | ✅ today, but needs a named browser |
| Web | Open a website in the default browser | URL | — | ⚠ **new primitive** (`open_url`): `open_path` requires an allowed root and cannot take a URL |
| Media | Play/Pause, Next, Previous, Volume up/down, Mute | none | `send_appcommand` | ✅ today |
| Text | Paste a snippet | Text | `set_clipboard` + `send_keys` Ctrl+V, or `type_text` | ✅ today |
| Text | Ask me for text, then type it | Prompt label | `show_input` → `type_text` | ✅ today |
| System | Change wallpaper | Image file | — | ⚠ **new primitive** (`set_wallpaper`) |
| System | Next wallpaper in the Windows slideshow | none (uses the slideshow set in Settings) | — | ⚠ **new primitive** (`advance_wallpaper_slideshow`), via `IDesktopWallpaper::AdvanceSlideshow`. No app state needed: Windows keeps the slideshow position |
| System | Lock the PC | none | — | ⚠ new primitive (`lock_workstation`) |
| System | Show a notification | Text | `notify` | ✅ today |

Around two-thirds of the starting catalog needs **no engine work** — it is UI over primitives
that already execute on real Windows. Wallpaper, the user's own headline example, is the
exception and is a scheduled task in §7, not an assumption.

## 5. The builder (form) experience

Lives in the existing dashboard (`HotkeyAI.Ui`), replacing "paste a plan" as the primary
"New automation" path. Wireframe-level only; no hi-fi until the flow is validated.

```
┌ New automation ─────────────────────────────────────────────┬─ Preview ────────────────┐
│ Name   [ Music                                    ]          │ When Ctrl+Shift+M:       │
│                                                              │  1. Open Spotify    ✓    │
│ HOTKEY [ Ctrl + Shift + M ]  ● available                     │  2. Play / Pause  (unver.)│
│                                                              │                          │
│ DO   1 [ Open an app      ▾]  →  [ Spotify           ▾]   ✕  │ Nothing runs until you   │
│      2 [ Play / Pause     ▾]  →  (no target needed)        ✕  │ save.                    │
│      [+ Add step]                                            │                          │
│                                                              │                          │
│ ✨ Describe it instead…                                       │                          │
│                                   [ Test run ]  [ Save ]     │                          │
└──────────────────────────────────────────────────────────────┴──────────────────────────┘
```

- **Hotkey:** the existing `ChordField` + availability check. Conflicts with another automation
  or a system shortcut are shown inline before save, not discovered on keypress.
- **Action:** a searchable, grouped picker ranked by the existing `FuzzyMatcher`.
- **Target:** a picker matched to the action — installed apps (the `apps` resolver), a folder or
  file dialog constrained to the allowed roots, a URL box, an image picker. Free-text paths are
  the exception, not the default.
- **Preview** is `PlanRenderer` output, live, including `(unverified)` markers. It is the same
  text the approval flow shows today, so there is still exactly one description of what a plan
  does.
- **Validation inline:** policy errors already carry a JSON Pointer; the catalog maps pointers
  back to the form field that produced them, so "path outside allowed roots" lands under the
  folder picker, not in a status line below the fold (a known gap in `PLAN.md`).
- **Test run** reuses test-run mode.
- **Save = approve, for in-app edits only** *(decided December 2026)*. The user has just built and
  read the automation in the app, so signing it on save is honest — making them approve their own
  form a second time trains click-through. Save shows one confirmation that says so in plain words
  — the automation's name, its hotkey, its step count, and that the hotkey will run it without
  asking — with Cancel focused and no default button, so a reflexive Enter cannot approve. Files that arrive any other way (folder watcher, `import`, AI output that
  bypassed the form) keep the trust-on-first-use gate exactly as today.

## 6. The AI assistant

**Principle: the AI fills the form; the user is the author.** The assistant never saves, never
approves, never runs.

Flow:

1. The user clicks **Describe it instead…** and types *"Ctrl+Shift+M opens Spotify and starts
   playing"*.
2. The assistant returns catalog steps — not raw DSL — and they appear in the form with the
   AI-filled fields highlighted.
3. Where the request is ambiguous (which browser? which folder?), the assistant leaves the field
   empty and flagged rather than guessing; the form will not save with an empty required field.
4. The user edits, test-runs, saves. From here it is indistinguishable from a hand-built
   automation, which is the point.

Why the assistant targets the **catalog** rather than the DSL:

- A smaller, flatter output schema means more reliable structured output and cheaper calls —
  probably within reach of the smallest model tier (worth the A/B already noted in `PLAN.md`).
- Output lands in a form a non-technical user can check; a raw plan they cannot.
- **Fallback:** when no catalog action fits, the assistant may emit raw DSL steps, which arrive as
  Advanced steps (§4, point 3). The request is also logged locally as a catalog gap, which is the
  evidence for what to add next.

Delivery in two stages, both using the same catalog schema:

| Stage | Mechanism | Needs |
|---|---|---|
| **Bridge (no API key)** | Copy a generated prompt → any AI chat → paste the reply back into the form. The dashboard already does this for full plans; retarget it at catalog output. | No egress, no key. Ships first. |
| **In-app API** | One call with structured output against the catalog schema. | The three user decisions already listed in `PLAN.md` § No planner in the application (key storage in DPAPI, model + cost shown before each call, generated output goes through review). **Plus control 7: path/title redaction at the boundary is a release gate**, not a follow-up. |

AI being optional is a feature: the product must be complete with the assistant switched off.

## 7. Phased plan

ProtrackLite framing: Goals (measurable outcomes) → Tasks (deliverables) → Activities left to
the task owner. Estimates are one developer, focused sessions; **sequencing guidance, not
commitments**. Owner is the developer unless stated.

### 🎯 Goal A — Decide the name and identity (≈2 days, owner: product decision)
Outcome: one chosen name, cleared for use, and a logo brief.
- A1. Pick from the shortlist in `brand.md`; **run a trademark, domain and Microsoft Store name
  check** before committing (not done — see `brand.md`).
- A2. Approve the rename checklist in `brand.md`, including the approval-store migration.
Acceptance: written decision recorded in this file; checks attached.

### 🎯 Goal B — Action catalog in Core (≈1.5 weeks)
Outcome: every ✅ row in §4.1 compiles to a valid, verified plan and round-trips.
- B1. Catalog format + loader in `HotkeyAI.Core` (no Windows deps).
- B2. `origin` property — schema first, with description; regenerate `docs/capabilities.md`.
- B3. Compile and decompile, with the "Advanced step" fallback.
- B4. Generated `docs/catalog.md` + CI freshness check, mirroring `gen_capabilities.py --check`.
- B5. A corpus golden per catalog action.
Acceptance: compile → validate is clean for every entry; decompile(compile(x)) == x; a
hand-edited plan decompiles to Advanced steps, never to a wrong form. All on Linux CI.

### 🎯 Goal C — The builder (≈2 weeks)
Outcome: a new user creates a working two-step automation without docs or AI.
- C1. Builder view in the dashboard: hotkey, steps (add, remove, reorder), targets, live preview.
  The automation list stays the start screen; each row gains *Edit*.
- C1a. Maximum-steps setting (default 10, 1–50) and the compiled-size check against the engine's
  200-action cap (§3.1).
- C2. Target pickers (apps, folder/file within allowed roots, URL, image).
- C3. JSON-Pointer → form-field error mapping.
- C4. Save-is-approval for in-app edits; TOFU unchanged for everything else (tests for both).
- C5. Edit an existing automation through the form; version history + diff unchanged.
Acceptance: the usability check in §9; existing approval and history tests still pass.

### 🎯 Goal D — AI assistant (≈1 week bridge, ≈1.5 weeks API)
Outcome: a one-sentence description fills a correct form for the common cases.
- D1. Catalog-targeted prompt + paste-back into the form (bridge).
- D2. Ambiguity handling: empty-and-flagged fields, never guessed values.
- D3. In-app API mode behind a setting, off by default, after the three decisions + redaction.
- D4. Eval: a fixed set of ~30 descriptions scored against expected catalog output; run per
  model tier before choosing one.
Acceptance: eval score threshold agreed before D3 ships (proposed ≥ 90% exact-match on catalog
action + target); zero cases where AI output saves without user review.

### 🎯 Goal E — Close the catalog gaps (≈1.5 weeks)
Outcome: the user's own headline example — change wallpaper — works.
- E1. `set_wallpaper`, `advance_wallpaper_slideshow`, `open_url`, `lock_workstation` — each the full "adding a primitive"
  sequence in CLAUDE.md (schema → record → renderer → executor → example → docs), plus a
  `write_file` decision already pending in `PLAN.md` § Open items.
- E2. **Decide** persistent state before building anything that needs memory between runs, such
  as toggles or cycling through a folder ourselves (§8). Decision, then design, then code — not
  discovered mid-implementation. "Next wallpaper" does **not** need it: Windows keeps the slideshow
  position, and the engine only asks it to move on.

### 🎯 Goal F — Rename and rebrand (≈1 week, after A)
Outcome: no user-visible "Hotkey AI" remains; existing installs keep their automations and
approvals.
- F1. Execute the rename checklist in `brand.md`.
- F2. New logo per the brief; regenerate the `.ico` with `tools/icon/make_icon.py`.
Acceptance: an install with existing approved automations upgrades and every automation is still
approved and runs.

**Recommended order:** A → B → C → E → D → F. Catalog and builder first because they are the
product with AI switched off; the bridge version of D can slot in any time after B. F last among
code work because it touches every project and is easiest on a quiet codebase — but A (the
decision) first, so nothing new is named twice.

## 8. Gaps this direction exposes

- **Persistent state.** Counters, toggles and cycling through a list ourselves all need memory between runs; the
  DSL deliberately has none (a plan is a pure function of its inputs). Needs its own design: where
  state lives, what happens on edit and rollback, how it shows in the preview. Flagged in
  `PLAN.md` already; this direction makes it more pressing because toggles are natural in a form.
  Before adding it, check whether Windows already keeps the state, as it does for the wallpaper
  slideshow. If it does, asking Windows is simpler and safer than keeping a copy.
- **Toggles.** "Same hotkey turns dark mode on, then off" is a persistent-state case in disguise.
- **Triggers beyond hotkeys** (on login, on schedule, on app launch). The schema's `trigger` is
  discriminated by `type`, so it is extensible; explicitly a **non-goal** for this phase.
- **Catalog breadth vs. depth.** Every entry is a maintenance and test commitment. Grow it from
  logged catalog gaps (§6), not from a wishlist.

## 9. Success metrics

Measured locally, opt-in, nothing leaves the machine (control 7).

| Metric | Target | How |
|---|---|---|
| Time to first working automation, new user, no docs | < 2 min | Moderated session, 5 people |
| Automations built without the AI assistant | Tracked, no target — it shows whether AI-optional is real | Local counter |
| AI drafts saved with no user edit vs. edited vs. discarded | Tracked; discarded > 30% is a red flag | Local counter |
| Catalog-gap requests (AI fell back to raw DSL) | Trending down release over release | Local log |
| Validation errors reaching the user on save | ≈ 0 for form-built automations | Local counter |

## 10. Non-goals for this phase

- Mouse, coordinates or UI Automation actions — unchanged from V1.
- A visual node/flowchart editor. A vertical list of steps covers the use cases in §4.1; a canvas
  is a lot of UI for branching that most automations do not need.
- Sharing or a marketplace of automations. Reopens trust-on-first-use, code signing and the
  SOC2/ISO 27001 items in `PLAN.md` before it could be considered.
- Non-hotkey triggers (§8).

## 11. Risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| The catalog grows into a second, worse DSL | Medium | High | Catalog is compile-only sugar over the DSL, never executed directly; Advanced steps cover the rest |
| Form and plan drift (decompile shows the wrong thing) | Medium | High | Round-trip tests on Linux CI; mismatches always become Advanced steps |
| Save-is-approval is used as a path around TOFU | Low | High | Only the in-app form path signs on save; tests assert watcher/import/paste paths stay gated |
| Wallpaper — the headline example — needs engine work | **Certain** | Medium | Scheduled as Goal E; set-an-image and advance-the-Windows-slideshow, neither needing app state |
| Rename breaks existing approvals | Medium | High | DPAPI entropy and store path migration in `brand.md`; upgrade test in Goal F |
| No evidence yet that target users want a form over a sentence | **High** | High | Run the §9 session on a paper/Figma wireframe **before** Goal C; this is founder intuition until then |

## 12. Open decisions (yours, not the code's)

1. The name (Goal A).
2. ~~Save-is-approval for in-app edits~~ — **decided: yes**, with an on-screen confirmation on
   every builder save (§5). Editing in the builder is offered for approved automations only; a
   pending one is reviewed and approved first.
3. Whether persistent state (toggles, counters) is in scope for this phase at all. Wallpaper no
   longer depends on it.
4. Whether the in-app API assistant is part of this phase or follows it; the bridge alone already
   delivers "AI assists when needed".
