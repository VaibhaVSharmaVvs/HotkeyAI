# Name and identity

Companion to [`direction-user-first.md`](direction-user-first.md). Status: **proposal, December
2026 — no name chosen, nothing renamed.**

## Why rename

- **"AI" is now wrong.** The product is user-first; AI is an optional assistant. A name that
  leads with AI promises the opposite of the direction, and makes the app look broken to anyone
  who never turns the assistant on.
- **"Hotkey" undersells it.** It names the trigger, not the outcome. The product is *one keypress
  → a small workflow you built*; "hotkey" alone sounds like a key-remapper.

## What the name should do

1. Suggest **keypress → something happens** (trigger and flow), not AI.
2. Feel like a tool the **user** wields — fits user-first.
3. Short, pronounceable, works as an exe and namespace (`<Name>.Core`, `name.exe`).
4. Ownable: not a common dictionary word in software (those are taken and unsearchable).

## Shortlist

| Name | Idea | For | Against |
|---|---|---|---|
| **Keywright** | A *wright* is a maker (playwright, shipwright): the person who crafts with keys | Says *you* build it — the exact shift in direction. Distinctive, searchable, sounds considered rather than cute | Less instantly self-explanatory; needs a tagline |
| **Keyflow** | Key + workflow | Most self-explanatory name here: trigger → flow in one word | Generic compound; very likely already used by something |
| **Chordal** | A key combination is a *chord* | Elegant, sophisticated, accurate jargon; pairs well with a refined logo | Musical association may confuse; "Chord" itself is crowded |
| **Onpress** | "On press, do…" — reads like the rule itself | Describes the mental model literally | Flat; sounds like a WordPress plugin |
| **Lever** | Small press, large result — mechanical advantage | Strong metaphor, short | Common word; also close to *Solulever*, which is either a nice nod or a confusion — company's call |
| **Cue** | A keypress cues a sequence | Very short, friendly | Common word, crowded, unsearchable |

**Recommendation: Keywright**, with **Keyflow** as the fallback if the availability check kills
the first. Suggested tagline: *"Your shortcuts, your way."* or *"Build the shortcut you wish
Windows had."*

**Not verified:** no trademark, domain, GitHub org, Microsoft Store or winget name search has
been run for any of these. That check is task A1 and must happen before the decision, not after.
The final choice is a product/company decision.

## Rename checklist

Taken from the code as it stands, so nothing is guessed. Most of it is mechanical; three items
are not, and are marked ⚠.

| Item | Where | Note |
|---|---|---|
| Solution, projects, namespaces | `HotkeyAI.slnx`, `src/HotkeyAI.*`, `tests/HotkeyAI.*`, `RootNamespace` in each `.csproj` | Mechanical; one commit, no behaviour change, CI both jobs green |
| Executables | `AssemblyName` `hotkeyai` (Cli) and `hotkeyai-agent` (Agent) | Changes the published file names and every doc example |
| ⚠ Store folder | `AgentPaths.cs`: `%LOCALAPPDATA%\HotkeyAI` | **Migrate, don't abandon.** On first start of the renamed agent: if the old folder exists and the new does not, move it (same volume, so the protected DACL travels with it — verify on a real machine), then re-run the ACL audit. Old folder left in place = user's automations silently "gone" |
| ⚠ Approval store entropy | `DpapiApprovalStorage.cs`: `"HotkeyAI.approvals.v1"` | **Keep the literal as is.** It is never shown to anyone, and changing it makes every existing approval undecryptable — every automation drops to unapproved. Add a comment saying why it still says HotkeyAI |
| ⚠ Autostart entry | `Autostart.cs`: Run value `"Hotkey AI"` | Remove the old value and write the new one in the same step, or the old agent and the new one both launch at login and fight over the hotkeys |
| Schema identity | `schema/hotkeyai-dsl-v1.schema.json`: file name, `$id` (`hotkeyai.local`), `title`, root `description` | Descriptions are prompt material — reword "Hotkey AI automation". Rename file + all references (`DslSchema.cs`, tools, CI, docs) together |
| Generated docs | `docs/capabilities.md` | Regenerate, never hand-edit |
| Golden previews | `tests/corpus/rendered` | Regenerate only if the product name appears in rendered text; read the diff |
| Env var | `HOTKEYAI_UPDATE_GOLDENS` in `CorpusTests.cs` + CLAUDE.md | Rename, update both |
| Docs | `README.md`, `CLAUDE.md`, `PLAN.md` header, this folder | `PLAN.md` keeps its history; add a one-line "formerly Hotkey AI" |
| Assets | `assets/hotkeyai.*`, `assets/logo.svg` | Replaced by the new logo (below) |
| Repository | GitHub repo name | GitHub redirects the old URL; update the clone URL in docs anyway |

Order: decide name → logo → one rename PR (code + migration + upgrade test) → docs PR. Acceptance
for the rename PR: a machine with the current build and approved automations upgrades, and every
automation is still approved, still bound to its hotkey, and still starts at login — once.

## Logo brief (later task)

**What is wrong with the current one** (`assets/logo.svg`): a glossy cyan keycap with gradients, a
gloss highlight and a drop shadow — a 2010-era app-icon style. More practically, it fails where it
is seen most: at **16 × 16 in the tray**, gradients turn to mush, the thin looped glyph disappears,
and it cannot adapt to Windows 11's light and dark taskbars.

**Brief for the replacement:**

- **Idea:** one press becomes a flow. Directions worth sketching:
  1. A keycap outline whose lower edge continues into a single line that turns into an arrow.
  2. Three connected nodes in a row — trigger, action, target — the product's model as a mark.
  3. A monogram of the chosen name's initial cut from a keycap shape.
- **Style:** flat, geometric, no gradients or shadows; consistent with Windows 11 Fluent icons.
  One accent colour plus neutrals.
- **Must work:** in one colour (light and dark tray), at 16, 20, 24 and 32 px with hand-tuned
  small sizes, and at 256 px for the installer and Store.
- **Deliverables:** master SVG, monochrome SVG, tray-tuned small sizes, and the `.ico` built with
  `python tools/icon/make_icon.py .` (needs headless Chrome; design-time only).
- **Done when:** recognisable in the actual tray at 100% and 150% scaling on both themes —
  checked on a real screen, not only in a design tool.
