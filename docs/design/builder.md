# Builder: UX spec (wireframe level)

Status: **design proposal, December 2026.** Implements `docs/direction-user-first.md` §3, §3.1,
§4.1, §5 and §6 (bridge stage only). Wireframes only. There is no new design system: every
element below is either an existing `Fluent` / `Palette` component used by name, or a **NEW**
component described in existing tokens (see §10). No hi-fi mockups until the §9 usability
session in the direction doc has been run on these wireframes.

Product name: the UI keeps saying "Hotkey AI" wherever it says it today (window title, tray,
Start at login) until Goal A/F in the direction doc renames it. This spec adds no new mention of
the product name.

**Vocabulary rule for every string in this spec:** the UI word is **Hotkey**, never "Trigger" or
"combination". No DSL terms reach the user: not "primitive", "expect", "postcondition",
"onError", "argv", "plan JSON", "variable" or "catalog". "Plan" appears only on the secondary
paste screen, where the user really is handling a plan file.

---

## 1. Screen inventory and navigation

Everything lives in the existing `DashboardWindow` (860 × 700 default, min 640 × 480, 20 px
margin, `Palette.Surface`). Views swap with the existing `Slide()` cross-slide. No new windows
except the small Settings and Discard dialogs, both built with `Fluent.Dialog`.

```
                         ┌──────────────────────────┐
   tray ▸ Open ─────────▶│ A. Automations (list)    │◀───────── Save / Cancel / Back
                         │    start screen, reused  │
                         └──┬───────────┬───────┬───┘
            New automation  │      Edit │       │ Settings (toolbar)
            (Ctrl+N)        ▼           ▼       ▼
                         ┌──────────────────────┐   ┌───────────────────┐
                         │ B. Builder           │   │ D. Settings dialog│
                         │   New / Edit mode    │   │  Maximum steps    │
                         └──┬───────────────────┘   └───────────────────┘
     "Describe it with AI…" │  "Paste a plan…"          ▲
                            ▼                           │ "Change the limit in Settings"
                         ┌──────────────────────────┐   │  (from B at the step limit)
                         │ C. Describe it with AI   │───┘
                         │   = today's Authoring()  │
                         │   view, renamed          │  Back returns to B, draft intact
                         └──────────────────────────┘
```

| View | Built from | Notes |
|---|---|---|
| **A. Automations** | `DashboardWindow` list view, reused as-is except the changes below | Still the start screen |
| **B. Builder** | **NEW** view, replaces `Authoring()` as the target of the primary button | New and Edit modes; one instance per visit, thrown away on leaving |
| **C. Describe it with AI** | Today's `Authoring()` view, renamed, otherwise unchanged in behaviour | Secondary. Plans saved here still need approval (trust-on-first-use is unchanged for this path) |
| **D. Settings** | `Fluent.Dialog(this, "Settings", 480, …)`, `SizeToContent.Height` | Holds *Maximum steps per automation* |
| Discard dialog | `Fluent.Dialog` | §5.2 |
| Review, Test run, History, Repair, Diff, Hotkey capture | Existing, unchanged except copy in §1.1 | Still reached from the list |

### 1.1 Changes to the start screen (A)

Minimal; the list, rows, keycap, toggle, dot, expand/collapse, verdict tick and search all stay.

| Where | Today | Becomes |
|---|---|---|
| Title (`Header()`) | Hotkeys | **Automations** |
| Search placeholder | Search by name or combination | **Search by name or hotkey** |
| Primary button | `Fluent.Primary("New hotkey", Add, ShowNew)` | `Fluent.Primary("New automation", Add, ShowBuilderNew)`. Shortcut **Ctrl+N** while the list has focus |
| Toolbar | Reload, Folder, Log | Reload, Folder, Log, **Settings** (`Fluent.IconButton(Setting, "Settings", …, tooltip: "Builder settings")`). NEW glyph `Setting` |
| Empty list | No hotkeys yet. Add one below to get started. *(wrong today: nothing is below)* | **No automations yet. Choose New automation to build your first one.** |
| Keycap tooltip | Change this combination | **Change this hotkey** |
| Toggle tooltips | On — pressing the combination runs it / Off — the combination does nothing | **On — pressing the hotkey runs it** / **Off — the hotkey does nothing** |
| Row details, buttons | Review?, Test run?, Repair, History | **Edit**, Review?, Test run?, Repair, History. Edit = `Fluent.IconButton(Edit, "Edit", …, tooltip: "Change its name, hotkey or steps")`. NEW glyph `Edit`. First, because it is the most common thing you came to the row for |
| Repair dialog result text | …bring the corrected JSON back to New hotkey below. | **…then paste the corrected plan into New automation › Paste a plan.** |
| Save confirmation (status line) | — | **Music saved and turned on. Press Ctrl + Shift + P to run it.** The saved row is scrolled into view and its card tints to `RaisedHover` for one `Motion.Enter` and back (reuse `Tint()`) |

The "Start at login" switch stays in the toolbar this round (open question Q5).

### 1.2 Where the paste-JSON / AI-prompt flow lives now (C)

Two quiet links at the bottom of the Builder's step list (§2), both opening the **same** view C,
which is today's `Authoring()` with copy changes only:

| Link text in Builder | Lands on C with focus in |
|---|---|
| **Rather describe it in words? Describe it with AI…** | the description box (step 1) |
| **Have a plan from Claude Code? Paste a plan…** | the paste box (step 3), scrolled into view |

View C copy: title **Describe it with AI**; step labels **Describe what it should do** /
**Choose the hotkey** / **Paste the plan it gives you**; button **Copy prompt for Claude Code**
(unchanged); caption under the title, `Fluent.Caption`: **AI writes a plan from your description.
You paste it back here, and you approve it in the list before it can run.** The hotkey already
captured in the Builder is carried into C's `ChordField`. Back (←) on C returns to the Builder
with the draft intact, not to the list. Saving on C behaves exactly as today (to the list, needs
approval). The in-app AI assistant that fills the Builder form is out of scope this round (§11).

---

## 2. Builder layout

### 2.1 Grid

Window client area at the default size is ≈ 844 × 661 px, so ≈ 804 px wide inside the 20 px
margin. Builder root is a `Grid` with `Margin = 20`:

| Row | Height | Content |
|---|---|---|
| 0 | Auto | Header: `Fluent.GlyphButton(Back, "Back to automations", …, Palette.Text)` + title TextBlock 26 SemiBold (same as today's `Authoring()` header). Title: **New automation** / **Edit {Name}** |
| 1 | Auto | Draft-level error banner (collapsed when there is none, §5.4) |
| 2 | * | Body: columns `[*] [20] [280]` → form ScrollViewer (`SlimScrollBar`) ≈ 504 px, gap, Preview pane 280 px |
| 3 | Auto | Footer, **pinned** (outside the scroller): `Fluent.Divider()`, then a 2-column grid: footer caption (left, *) and `Fluent.Buttons(...)` (right) |

The footer is pinned because the known gap in today's `Authoring()` view is that every message
lands in `pageStatus` below the fold. In the Builder nothing important is printed below the
fold: field errors sit under their fields, and the footer caption is always visible.

### 2.2 Preview: side pane, collapsing below at narrow widths

**Decision: side pane at ≥ 820 px window width; below the steps (as an expander, open by
default) under 820 px.**

- A *live* preview only helps if it is visible while you edit. Below the steps it scrolls out
  of view after about two step cards at 700 px height, which defeats it.
- At 860 px the form column is still ≈ 504 px, and a step card needs ≈ 440 px (picker 260 +
  three 32 px glyph buttons + handle + badge). It fits without wrapping.
- At the 640 px minimum a 280 px pane would leave ≈ 300 px for the cards, which is too narrow.
  So `SizeChanged` on the window moves the pane: under 820 px it moves into the form stack after
  the AI/paste links, inside a `Fluent.ExpanderTemplate(Read)` titled **Preview**.
- The default window size is not changed. Resizing a window when you navigate is jarring, and
  860 px works.

### 2.3 Wireframe: New mode, default size, Spotify example filled in

```
┌ Hotkey AI ──────────────────────────────────────────────────────────────────── _ □ ✕ ┐
│                                                                                      │
│  ←  New automation                                                                   │
│                                                                                      │
│ ┌─ form, scrolls (≈504) ──────────────────────────────┐    ┌─ Preview (280) ───────┐ │
│ │ Name                                                │    │ When you press        │ │
│ │ [ Spotify play                                    ] │    │ [Ctrl + Shift + P]    │ │
│ │                                                     │    │                       │ │
│ │ Hotkey                                              │    │ 1 Open Spotify and    │ │
│ │ [Ctrl + Shift + P]  ( Change )                      │    │   wait until it's     │ │
│ │ Available.                                          │    │   ready   ✓ Verified  │ │
│ │ A hotkey held by another app's keyboard hook (some  │    │ 2 Wait 1.5 seconds    │ │
│ │ AutoHotkey scripts, push-to-talk) looks free here   │    │ 3 Play / Pause        │ │
│ │ and then never fires.                               │    │           Unverified  │ │
│ │                                                     │    │                       │ │
│ │ Steps                                    3 of 10    │    │ 1 of 2 steps that can │ │
│ │ ┌─────────────────────────────────────────────────┐ │    │ be checked is checked.│ │
│ │ │ ⋮⋮ (1) [ Open an app                    ▾ ] ↑ ↓ ✕│ │    │                       │ │
│ │ │        Which app?                               │ │    │ ▸ Show every detail   │ │
│ │ │        [ Spotify                        ▾ ]     │ │    │                       │ │
│ │ │        ☑ Wait until it's ready                  │ │    │ Nothing runs until    │ │
│ │ │        ✓ Verified                  ▸ More       │ │    │ you save.             │ │
│ │ └─────────────────────────────────────────────────┘ │    └───────────────────────┘ │
│ │ ┌─────────────────────────────────────────────────┐ │                              │
│ │ │ ⋮⋮ (2) [ Wait                           ▾ ] ↑ ↓ ✕│ │                              │
│ │ │        How long?                                │ │                              │
│ │ │        [ − ][ 1.5 ][ + ] seconds                │ │                              │
│ │ │                                    ▸ More       │ │                              │
│ │ └─────────────────────────────────────────────────┘ │                              │
│ │ ┌ (3) Play / Pause … ┐                              │                              │
│ │ ( + Add step )                                      │                              │
│ │                                                     │                              │
│ │ Rather describe it in words? Describe it with AI…   │                              │
│ │ Have a plan from Claude Code? Paste a plan…         │                              │
│ └─────────────────────────────────────────────────────┘                              │
│ ──────────────────────────────────────────────────────────────────────────────────── │
│ Saving approves it and turns it on.    ( ✕ Cancel ) ( ▶ Test run ) [✓ Save and turn on]│
└──────────────────────────────────────────────────────────────────────────────────────┘
```

`( … )` = `Fluent.IconButton` (flat, outlined), `[✓ … ]` = `Fluent.Primary` (filled, one per
screen), `[ … ▾ ]` = NEW `SearchDropdown` (§3.2), `⋮⋮` = NEW drag handle, `(1)` = NEW
`StepBadge`.

### 2.4 Wireframe: narrow window (< 820 px), preview below

```
┌ Hotkey AI ───────────────────────────────────────── _ □ ✕ ┐
│  ←  New automation                                        │
│ ┌ form, scrolls ────────────────────────────────────────┐ │
│ │ Name / Hotkey / Steps …  (as above, full width)       │ │
│ │ ( + Add step )                                        │ │
│ │ Describe it with AI… · Paste a plan…                  │ │
│ │ ▾ Preview                                             │ │
│ │   When you press [Ctrl + Shift + P] …                 │ │
│ └───────────────────────────────────────────────────────┘ │
│ ───────────────────────────────────────────────────────── │
│ Saving approves it…     ( Cancel ) ( Test run ) [ Save ]  │
└───────────────────────────────────────────────────────────┘
```

Under 700 px the footer caption wraps onto its own line above the buttons. That is a two-row
footer grid, not a truncated caption.

### 2.5 Form sections

| Section | Component | Spec |
|---|---|---|
| Section labels "Name", "Hotkey", "Steps" | TextBlock, 13 Medium `Palette.Soft`, margin `0,18,0,8` (same as today's `Step()` label text, without the number circle) | The step count "3 of 10" is right-aligned on the Steps label row, 12 `Palette.Muted` |
| Name | `Fluent.Input(new TextBox)`, single line | Placeholder via the `SearchBox` trick (hint TextBlock behind the box): **e.g. Music**. Required. Max 80 characters, enforced by `MaxLength`. Autofocus in New mode |
| Hotkey | Existing `ChordField`, with the changes in §3.6 | Availability verdict under it, plus the hook caveat line copied from `HotkeyCaptureWindow` (11 px, Muted) |
| Steps | Vertical `StackPanel` of NEW `StepCard`s (§3), 8 px apart | Then **Add step** (§4), then the two links (§1.2) |
| Preview | NEW `PreviewPane` (§2.6) | |

### 2.6 Preview pane

A `Fluent.Card` (`Raised`, `Edge`, radius 8, padding 14), with its own vertical scroll when it is
taller than the body.

```
When you press                       ← 12 Muted
[Ctrl + Shift + P]                   ← keycap, same template as the list's Keycap (non-interactive)

1  Open Spotify and wait until       ← 12.5 Text; number 12 Muted, Consolas
   it's ready          ✓ Verified    ← NEW VerifyBadge (§3.5)
2  Wait 1.5 seconds                  ← no badge: nothing to check
3  Play / Pause         Unverified

1 of 2 steps that can be checked     ← 11.5 Muted
is checked.

▸ Show every detail                  ← Fluent.ExpanderTemplate(Read), collapsed
   (exact text from PlanRenderer, in Fluent.CodePanel, 11.5 Consolas — identical to what Review shows)

Nothing runs until you save.         ← 11.5 Muted, always last
```

- **One line per user step**, numbered like the step cards. The plain sentence comes from the
  compile result (each step's catalog summary). Step numbers in the preview **must match** the
  card numbers. `PlanRenderer` numbers compiled actions, and *Open an app* compiles to more than
  one, so the raw render cannot be the main preview. It lives under **Show every detail**, which
  keeps "exactly one description of what a plan does" true: the detail text *is* the approval
  text.
- **Empty state** (no steps with an action chosen): **Your automation appears here as you build
  it.** plus **Nothing runs until you save.**
- **Stale state**: while a compile is pending (debounced 300 ms after the last change), the pane
  stays as it was. No spinner: it is fast, and a flickering spinner on every keystroke is noise.
  If the draft does not compile, the steps that did compile are shown and the broken step's line
  reads **3  Not finished — see step 3** in `Palette.Warning`.
- Renderer wording: `PlanRenderer` prints **"Trigger"** today, and that text shows under *Show
  every detail* and in Review. Changing it to **"Hotkey"** is a renderer change and needs the
  goldens regenerated and the diff read (CLAUDE.md). Recommend doing it in the Builder PR.
- AutomationProperties: pane `Name = "Preview"`. The step list is a plain text region (no
  LiveSetting: announcing every keystroke's recompile would be unusable).

---

## 3. Step card

### 3.1 Anatomy

NEW `StepCard`: a `Fluent.Card` (radius 8) with padding `12,10,12,12`. It must expose
`ControlType.Group` to UI Automation. `Border` has no automation peer, so subclass it and
return a `FrameworkElementAutomationPeer` with `AutomationControlType.Group`.

```
 col:  24   8   20  10        *                     32  32  32
     ┌─────────────────────────────────────────────────────────┐
row1 │ ⋮⋮      (2)    [ Action picker               ▾ ]  ↑  ↓  ✕ │
     │                                                         │
row2 │                 Field label                             │   ← indent 62 px (aligns to picker)
     │                 [ field control                ]        │
     │                 helper text / inline error              │
     │                 (repeat per field)                      │
     │                                                         │
row3 │                 ✓ Verified                     ▸ More   │
row4 │                 (More, when open:)                      │
     │                 If this step fails                      │
     │                 [ Stop the automation | Keep going ]    │
     │                 Stop is safest: later steps often       │
     │                 depend on this one.                     │
     └─────────────────────────────────────────────────────────┘
```

| Element | Component | Behaviour |
|---|---|---|
| Drag handle `⋮⋮` | NEW: `Fluent.Glyph(GripperBarVertical, 14, Muted)` in a 24 × 32 transparent hit area, `Cursor = SizeAll`, **not a tab stop** (the keyboard uses ↑ ↓) | §3.4 |
| Step number | NEW `StepBadge`: today's `DashboardWindow.Step()` circle (20 × 20, `Selection` fill, `Edge` border, number 11 `Accent`), moved into `Fluent` | States in §5.6 |
| Action picker | NEW `SearchDropdown` (§3.2), stretches. Placeholder **Choose an action** | Changing the action keeps a field's value if the new action has a field of the same kind and key (for example App → App), and clears it otherwise. No confirm; it is undoable by choosing the old action again, because values are kept per action for the life of the card |
| Move up / Move down | `Fluent.GlyphButton(Up, "Move step up")` / `(Down, "Move step down")`. NEW glyphs | Disabled on the first and last card. Shortcuts with focus anywhere in the card: **Alt+Shift+↑ / Alt+Shift+↓**. Focus stays on the same control in the moved card |
| Remove | `Fluent.GlyphButton(Cross, "Remove step")` | No confirm dialog. The card is replaced in place by an undo strip (§3.7) |
| ↑ ↓ ✕ visibility | Opacity 0.45 at rest, 1.0 when the card has `IsMouseOver` or `IsKeyboardFocusWithin`. **Opacity, not Visibility**, so they stay in the tab order and the UIA tree | Keeps ten cards from looking like a wall of buttons |
| Fields | Per field kind, §3.3. Each field is label (12.5 Medium `Soft`) → control → helper (11.5 `Muted`) → error slot (§5.3) | Rendered from the action's field list. The card decides nothing |
| Verify badge | NEW `VerifyBadge` (§3.5) | From the compile result for that step |
| More | `Expander` with `Fluent.ExpanderTemplate(ChevronDown)`, header **More**, collapsed by default. Opens automatically if it holds a non-default value (Keep going), so a non-default setting is never hidden | Contains *If this step fails* |
| If this step fails | NEW `Segmented` (§3.3): **Stop the automation** (default) / **Keep going** | Helper: **Stop is safest: later steps often depend on this one.** |

Card AutomationProperties `Name`: **"Step 2 of 3: Wait, 1.5 seconds"** (number, total, action
name, short summary). It is updated on every change.

### 3.2 Action picker (`SearchDropdown`)

Closed state: looks like `Fluent.Input`: radius 6, padding `10,8`, 13 px text. On a `Raised` card
the fill is **`Palette.Surface`** so the field reads as a well and not as more card, with the
border **`Palette.Faint`** (contrast in §8.4). Selected action in `Text`, placeholder in `Muted`,
`ChevronDown` 12 `Muted` at the right. Focus border `Accent`, like every other input.

Opens on click, **Enter**, **Space**, **F4** or **Alt+↓**, and automatically when a step is
added (§4). The popup is a WPF `Popup` (not an `OverlayWindow`: it must not take foreground from
the dashboard), placement Bottom, width = max(picker width, 340), holding a `Fluent.Card`:

```
┌──────────────────────────────────────────────┐
│ 🔍 [ Search actions                        ] │  ← Fluent.SearchBox, focused on open
├──────────────────────────────────────────────┤
│ Apps                                         │  ← group header 11.5 SemiBold Muted, not selectable
│ ▌Open an app                                 │  ← selected row: Selection fill + Accent left bar
│   Start an app, like Spotify or Notepad      │  ← description 11.5 Muted
│  Open an app with a file or folder           │
│  Switch to an app                            │
│  Close an app                                │
│ Windows                                      │
│  …                                           │
├──────────────────────────────────────────────┤
│ 14 actions            ↑↓ move  Enter choose  Esc close │ ← Fluent.HintBar + KeyHint
└──────────────────────────────────────────────┘
```

- **Empty query:** grouped, in catalog order. Group order: **Apps, Windows, Files, Web, Media,
  Text, System, Flow**. A group with no actions is not shown.
- **Typing:** a flat list ranked by the existing `FuzzyMatcher` over name + description, with the
  matched characters highlighted exactly as `PickerWindow.Highlighted` does (extract it into
  `Fluent` so both use one implementation). The group name is right-aligned on each row, 11
  `Muted`.
- **No match:** **No action matches "{query}".** and under it **Try another word, or describe
  it with AI.** The second sentence is a link button that opens view C.
- Keys: ↑ ↓ PgUp PgDn Ctrl+N/Ctrl+P (as `PickerWindow`), Enter chooses, Esc closes without
  change and returns focus to the picker, Tab closes without change and moves focus on. Clicking
  outside closes without change.
- Max visible height: 9 rows (the same `VisibleRows` as `PickerWindow`), then a `SlimScrollBar`.
- Only actions that work today appear. Unbuilt actions (wallpaper, open in default browser,
  lock) are **not** shown as "coming soon": the UI does not promise roadmap.

The same `SearchDropdown` is the App picker (§3.3). For a Choice field with more than 3 options
it is used with the search box hidden.

### 3.3 Fields, by field kind

Labels are contextual ("Which app?") so the word "Target" never appears.

| Kind | Control | Copy and behaviour |
|---|---|---|
| **App** | `SearchDropdown` over installed and known apps. Row: app name, with secondary text **Not found on this PC** in `Warning` for known-but-missing apps | Label **Which app?** Placeholder **Choose an app**. If the chosen app is not found: under the field, `Alert` glyph + `Warning` text **Spotify wasn't found on this PC. This step will fail until it's installed.** Save is **allowed** (the plan is valid, and the automation may roam to a PC that has it). Edit mode shows the same warning on load |
| **Folder** / **File** | Read-write `Fluent.Input` (path, 13 px, `CharacterEllipsis`, full path in the tooltip) + `Fluent.IconButton(Folder, "Browse…")` opening `Microsoft.Win32.OpenFolderDialog` / `OpenFileDialog` with the initial directory set to the first allowed folder | Label **Which folder?** / **Which file?** If one action takes either: two buttons, **Choose folder…** and **Choose file…**. Outside the allowed folders: inline error **This is outside the folders automations can use ({root}). Choose a folder inside it.** Typing is allowed (for pasting a path) but Browse is the primary way in |
| **URL** | `Fluent.Input`, single line | Label **Web address**. Placeholder **https://example.com**. On losing focus a missing scheme gets `https://` added, with helper **Added https:// at the start.** Not http(s): **Enter a web address starting with https:// or http://.** *Open a website* also has an App field **Which browser?**, filtered to browsers, until the default-browser action exists |
| **Text** (long) | `Fluent.Input`, `AcceptsReturn`, `MinLines 2`, `MaxLines 6` | Label per action (**Text to paste**). Helper, always shown: **Saved as plain text on this PC — don't put passwords here.** |
| **Text** (short) | `Fluent.Input`, single line | E.g. **Question to show** with placeholder **e.g. Ticket number?** |
| **Seconds** | NEW `NumberStepper`: `GlyphButton(Remove "−")`, `Fluent.Input` 64 px (centred), `GlyphButton(Add "+")`, then a unit TextBlock **seconds** in `Muted` | Step 0.5. Range **0.1 to 30** (policy bound 10–30 000 ms). ↑ / ↓ in the box step the value. Out of range or not a number: clamp on blur, plus error **Choose between 0.1 and 30 seconds.** One decimal place. A comma decimal separator is accepted (current culture) |
| **Choice**, ≤ 3 options | NEW `Segmented` | E.g. *If this step fails*. Arrow keys move the selection; it is one tab stop |
| **Choice**, > 3 options | `SearchDropdown` without the search box | E.g. *Move the window* → **Where?** (Left half, Right half, …, in the order the catalog gives) |
| **Bool** | `Fluent.Check(text, on, changed, Palette.Accent)` | E.g. **Wait until it's ready** (default on), helper **Waits for its window before the next step.** A checkbox rather than a `Switch`: it is an option on this step, not something that turns itself on or off |
| **None** | TextBlock 12 `Muted` | **Nothing else to choose.** (Media actions) |

Required fields that are empty show no error until the field has been visited or Save/Test run
has been pressed (§5.3).

### 3.4 Reorder

- **Mouse:** press on the handle and drag. The card follows the pointer vertically
  (`TranslateTransform`, opacity 0.7). A 2 px `Accent` insertion line shows between cards at the
  drop position. Release drops it. **Esc** during the drag cancels. Implement with mouse capture
  on the handle, not OLE `DragDrop`: it is in-window only, and OLE drag has a modal loop and
  cursor behaviour that is hard to style.
- **Keyboard:** Move up/down buttons, or Alt+Shift+↑/↓.
- After any move, every card renumbers, the preview recompiles, and screen readers hear **"Step
  moved to position 2 of 3"** (a LiveRegion `Polite` TextBlock, visually hidden, in the steps
  section).

### 3.5 Verify badge (`VerifyBadge`)

A small inline row: glyph 11 + text 11.5. Three states, taken from the compile result:

| State | Look | Tooltip |
|---|---|---|
| **Verified** | `Tick` + **Verified**, `Palette.Accent` | **The app checks this worked: {check, e.g. "Spotify's window appears within 10 seconds"}.** |
| **Unverified** | `Info` + **Unverified**, `Palette.Muted` | **The app can't confirm this step did anything. It will run, and the result is marked unverified. Use Test run to check it yourself.** |
| none | nothing | (Wait, Show a notification: nothing to check) |

Cyan, not green: `Palette` reserves green (`Good`) for *your* verdict ("Works") and cyan for what
the machine reports. Note that `TestRunWindow` currently colours verified lines `Good`. The
Builder follows the documented rule, and the frontend engineer should align `TestRunWindow`
afterwards or leave it alone deliberately (Q8).

### 3.6 Changes to `ChordField` (reused, small changes)

- Constructor takes the **file name being edited** (empty in New mode) and passes it to
  `host.CheckHotkey(fileName, chord)`. Today it always passes `""`, so in Edit mode an
  automation's own hotkey would be reported as taken.
- Constructor takes a `required` flag for the idle helper text. Builder, required: **Required.
  Choose Set hotkey, then press the keys together.** View C keeps today's optional text, with
  "combination" replaced by "hotkey": **Optional. Leave it unset and the plan can name one
  later.**
- Button text **Set combination** → **Set hotkey**. It stays **Change** once set.
- Listening helper: **Hold Ctrl, Alt, Shift or Win and press a key. Esc stops listening.**
- A non-modifier key that `KeyCapture` cannot map (for example F13 or a media key) is ignored
  silently today. Show **That key can't be used in a hotkey. Try a letter, a number or F1–F12.**
- Verdict colours unchanged: `Good` when available, `Danger` when not. In the Builder an
  unavailable hotkey **blocks Save** (§5.5). View C keeps today's "kept either way" behaviour.

### 3.7 Remove and undo

Removing a card collapses it (`Fluent.Motion.Reveal(card, false)`) and puts a 36 px strip in its
place: **Step 2 removed (Wait 1.5 seconds).**, then `Fluent.IconButton(Back, "Undo")`. The strip
stays until the next structural change (add, remove, move) or until you leave the Builder. Undo
puts the step back at the same position with its values. Focus after removal goes to the Undo
button. After the next structural change it goes to the next card's picker, or to the previous
card's if it was the last one.

### 3.8 Advanced step

Shown in Edit mode for any top-level action group that did not come from the form, or whose
actions no longer match what the form would produce (hand-edited, Claude-written,
`if`/`foreach`). **One Advanced card per top-level DSL action**, so a branch or loop is one card
and can still be reordered. Each Advanced card counts as **one step** toward the maximum.

```
┌─────────────────────────────────────────────────────────┐
│ ⋮⋮  (3)  Advanced step                          ↑  ↓  ✕ │  ← title 13 Medium Text, no picker
│          This step was written as a plan, so it can't   │  ← Caption, Muted
│          be shown as a form. Here's what it does:       │
│          ┌───────────────────────────────────────────┐  │
│          │ If C:\Work exists:                        │  │  ← Fluent.CodePanel, MaxHeight 160,
│          │   Open C:\Work with its default app       │  │    the PlanRenderer lines for this
│          │   (unverified)                            │  │    action only
│          └───────────────────────────────────────────┘  │
│          Unverified                ( {} Edit as JSON )  │
└─────────────────────────────────────────────────────────┘
```

- **Edit as JSON** (NEW glyph `Code`) swaps the CodePanel for a `Fluent.Input` TextBox in Consolas
  12, `AcceptsReturn`, `MinLines 6`, `MaxLines 16`, holding the JSON of this one action. It has
  two buttons: `Fluent.IconButton(Tick, "Apply")` and `Fluent.IconButton(Cross, "Cancel")`.
  Apply recompiles the whole draft. Errors land under the box, with the JSON Pointer turned into
  a line hint (**Line 4: "durationMs" must be a number.**). An Advanced step is never converted
  back into a form.
- Above it, in `Faint` 11: **Only edit this if you know the plan format.** That is the one
  place the word "plan" appears in the Builder.
- An existing V1 automation (no form history) opens as **all** Advanced steps. That is
  intended and honest: the alternative is guessing. Banner in that case (an info banner, `Info`
  glyph, `Muted` border): **This automation was made outside the builder, so its steps are shown
  as written. You can still change the name and hotkey, reorder or remove steps, and add new
  ones.**
- You cannot *add* an Advanced step from the Builder. That is what view C is for.

---

## 4. Add step

`Fluent.IconButton(Add, "Add step", …, Palette.Accent, "Add a step at the end")`, left-aligned
under the last card, margin `0,4,0,0`.

- Click → a new empty card is appended (`Motion.Reveal`), scrolled into view, and its action
  picker **opens immediately** with the search box focused. Esc leaves an empty card in place,
  which you can remove or fill.
- Shortcut: **Ctrl+Enter** anywhere in the Builder.
- **At the limit** (count ≥ maximum): the button is disabled (existing 0.4 opacity), and the
  line beside it, 12 `Muted`, says **You've reached the limit of 10 steps.** followed by a link
  button **Change the limit in Settings**. The link is focusable even though the disabled button
  is not; it opens dialog D, and on close the Builder re-reads the limit. Add step also carries
  `AutomationProperties.HelpText` = the same sentence.
- **Already over a lowered limit** (Edit mode, count > maximum): it works and is fully editable,
  including reorder, remove and edit. Add step is disabled. Info banner at the top of the Steps
  section: **This automation has 12 steps and your limit is now 10. It still runs, and you can
  change or remove steps. You can add steps again once it has fewer than 10.** The step counter
  reads **12 of 10** in `Warning`.
- The step counter "n of max" always reflects the setting.

### 4.1 Settings dialog (D)

`Fluent.Dialog(owner, "Settings", 480, …)` with `SizeToContent.Height`, padding 22.

```
Settings                                   ← Fluent.Heading
Builder                                    ← 13 Medium Soft
Maximum steps per automation               ← 12.5 Text
[ − ][ 10 ][ + ]                           ← NumberStepper, integer, step 1, range 1–50
New automations can have up to this many steps. Lowering it never stops an
existing automation from running.          ← Fluent.Caption
                                   ( ✕ Close )
```

The value applies immediately, as the Start at login switch does. There is no Save button.
Out of range: clamp on blur, with the error **Choose a number from 1 to 50.** Default **10**.

---

## 5. States

### 5.1 Empty builder (New mode)

Name empty (placeholder **e.g. Music**), Hotkey **None** with **Set hotkey**, and **one empty step
card** with its picker reading **Choose an action** (not zero cards: it saves a click and shows
what a step looks like). Preview shows its empty state. Footer caption: **Saving approves it and
turns it on.** Save is enabled; pressing it reveals the missing fields (§5.3). Focus: Name.

### 5.2 Unsaved changes on leaving

"Dirty" = the draft differs from the state it opened with (New: anything filled in; Edit: any
difference from the decompiled draft). On **Back**, **Cancel**, **Esc** (unhandled by an inner
control), **closing the window**, or **Edit** on another row from a re-opened list, while dirty:

```
Discard your changes?                     ← Fluent.Heading
Spotify play hasn't been saved. If you leave now, your changes are lost.
                       [ Keep editing ]  ( Discard )
```

`Fluent.Dialog`, 420 wide. **Keep editing** = `Fluent.Primary`, default and focused (Enter or
Esc keep you editing). **Discard** = button with `Fluent.OutlineButtonTemplate(Palette.Danger)`,
never filled. Going to view C (AI/paste links) is **not** leaving: the draft is kept.
`DashboardWindow.Open()` from the tray while the Builder is showing must **not** reset or leave
it: it activates the window as it is.

### 5.3 Inline field errors

- Under the field that caused it, in the error slot: `Fluent.Glyph(Error, 12, Danger)` + text 12
  `Danger`, wrapping. The field border turns `Danger` (it overrides the rest border, and focus
  still shows `Accent`). The card's `StepBadge` turns `Danger` (§5.6).
- Mapping comes from the compile result: every error has a step index and field key, or is
  draft-level. **The UI never parses messages.** If an error arrives without a mapping, it is
  shown as draft-level, never dropped.
- Timing: a field's error shows once the field has lost focus at least once, or after the first
  Save/Test run attempt. After that, errors update live with the debounced compile.
- On Save/Test run with errors: nothing is saved. Focus moves to the **first** field in error
  (scrolled into view), and the footer caption becomes **2 things to fix before saving. The first
  one is selected.** (`Danger`, LiveRegion `Assertive`).
- Required-field copy: **Choose an app.** · **Choose a folder.** · **Enter a web address.** ·
  **Enter the text to paste.** · **Choose an action for this step.** · **Give it a name.** ·
  **Set a hotkey. This automation needs one to run.**

### 5.4 Draft-level errors

Errors that belong to no one field go in the banner (grid row 1): a `Fluent.Card` with a
`Danger` border, `Error` glyph, and one line per error in 12.5 `Text`.

| Case | Copy | Shown where |
|---|---|---|
| No steps | **Add at least one step.** | Under the Steps label, not the banner (it has a place) |
| Name already used by another automation | **You already have an automation called "Music". Choose another name.** | Under Name |
| Total fixed waits over the 120 s run limit | **These steps wait 130 seconds in total. An automation can run for at most 120 seconds.** | Banner |
| Compiled-size cap (200 actions), §5.5 | see below | The step that crossed it, plus the banner |
| Unmapped validator error | the validator's message, verbatim | Banner |
| Save failed for I/O reasons | **Couldn't save: {reason}. Your changes are still here.** | Banner |

### 5.5 Hotkey taken or reserved, and the size cap

- **Taken or reserved:** `ChordField` shows `availability.Message` in `Danger` (as today). On Save,
  the error under Hotkey reads **Choose a different hotkey. {message}** and Save is refused.
  This blocks Save because Save turns the automation on, and an automation that is on but cannot
  hold its hotkey is the amber "on, but not running" state the list warns about.
- In Edit mode the automation's **own** current hotkey is available (§3.6).
- **Compiled size:** the compile reports the first step at which the running total of compiled
  actions passes 200. That card gets a card-level error under its header: **This step makes the
  automation too long to run: it needs 214 actions behind the scenes, and the limit is 200.
  Remove a step or split this into two automations.** The banner says **Step 7 makes this
  automation too long to run.**, and clicking that line focuses step 7.

### 5.6 `StepBadge` states

| State | Fill / border / number |
|---|---|
| Normal | `Selection` / `Edge` / `Accent` |
| Has an error | `Selection` / `Danger` / `Danger` |
| Running (test run) | `Accent` / `Accent` / `Surface` |
| Finished, verified | `Selection` / `Accent` / `Accent`, with a `Tick` next to it |
| Finished, unverified | `Selection` / `Edge` / `Text`, with **Unverified** next to it |
| Failed | `Danger` / `Danger` / `Surface` |
| Not reached | opacity 0.5 |

### 5.7 Saving and saved

- **Button copy (honest about what Save does):**
  - New: **Save and turn on**. Caption: **Saving approves it and turns it on.**
  - Edit, currently on: **Save changes**. Caption: **Saving approves this version. The hotkey
    keeps working.**
  - Edit, currently off: **Save changes**. Caption: **Saving approves this version. It stays off
    until you switch it on.** (Q2)
  - Edit, currently awaiting approval (it arrived through the folder): an info banner on open:
    **This automation came from outside the app and hasn't been approved. Read every step:
    saving approves it.** (Q3)
- **Saving:** the Primary button is disabled and reads **Saving…**, all fields are read-only, and
  Cancel is disabled. Usually instant; no spinner.
- **Saved:** slide back to the list (`Slide(forward: false)`). The status line reads **Spotify play
  saved and turned on. Press Ctrl + Shift + P to run it.** (New), or **Spotify play saved. Version
  history has the previous version.** (Edit). The row is scrolled into view and tinted (§1.1).
- While editing, the **old** version stays live: pressing its hotkey runs what was last saved.
  The hotkey helper text in Edit mode says so: **Until you save, this hotkey runs the saved
  version.**

### 5.8 Test run from the Builder

Runs the **current draft** without saving (Q1: this needs a new host path, because today's test
run requires an approved file). It runs inline in the Builder rather than in `TestRunWindow`, so
the highlight lands on *your* cards:

1. **Test run** is refused like Save if there are errors (§5.3). The footer caption reads **Fix
   the steps marked in red to test run.**
2. Any `ChordField` listening is released **before** the run starts. The run must never start
   while hotkeys, including the panic key, are suspended. Assert this in code.
3. During the run: all fields are read-only, the footer shows **Running step 2 of 3 · Wait 1.5
   seconds** (left) and `Fluent.IconButton(Cross, "Stop", …, Palette.Danger, "Stop the run. The
   panic key also works.")` in place of Test run. Save and Cancel are disabled. The running card
   gets the Running badge plus a 2 px `Accent` left border. Finished cards show their result
   badge (§5.6). The scroller keeps the running card in view.
4. Actions that confirm every run (*Close an app*) still show the existing confirm overlay.
   Test run is a real run.
5. When it ends, the dashboard is brought back to the front (`ForegroundWindow.Force`), because
   the run usually moved focus to another app. A result strip appears above the footer (a
   `Fluent.Card`, not the banner):
   - All verified: **Finished, and every step was checked.** (`Accent`)
   - Some unverified: **Finished, but 1 step ran unverified, so nothing confirmed it did
     anything. Did it do what you meant?** (`Text`)
   - Failed: **Stopped at step 3: {reason}** (`Danger`). The failed card shows the reason in its
     error slot. Later cards are "not reached".
   - Stopped by you: **Stopped.**
   - It also has `Fluent.ExpanderTemplate(Document)` **Show what happened**, which holds the
     transcript in a `Fluent.CodePanel` (`MaxHeight 200`), and `Fluent.IconButton(Document, "Copy
     transcript")`.
6. Any edit clears the result strip and the result badges.
7. No "It works" verdict here: a draft has no file to record it against. Recording the verdict
   stays on the list's test run (Q6).

---

## 6. Copy reference

Every string introduced or changed, in one place. Sentence case throughout, as today.

| Id | Text |
|---|---|
| list.title | Automations |
| list.search | Search by name or hotkey |
| list.new | New automation |
| list.settings / tooltip | Settings / Builder settings |
| list.empty | No automations yet. Choose New automation to build your first one. |
| row.edit / tooltip | Edit / Change its name, hotkey or steps |
| row.keycap.tooltip | Change this hotkey |
| row.toggle.on / off | On — pressing the hotkey runs it / Off — the hotkey does nothing |
| builder.title.new / edit | New automation / Edit {Name} |
| builder.back | Back to automations |
| builder.name.label / placeholder | Name / e.g. Music |
| builder.hotkey.label | Hotkey |
| builder.hotkey.idle | Required. Choose Set hotkey, then press the keys together. |
| builder.hotkey.set / change | Set hotkey / Change |
| builder.hotkey.listening | Hold Ctrl, Alt, Shift or Win and press a key. Esc stops listening. |
| builder.hotkey.unmappable | That key can't be used in a hotkey. Try a letter, a number or F1–F12. |
| builder.hotkey.hook | A hotkey held by another app's keyboard hook (some AutoHotkey scripts, push-to-talk) looks free here and then never fires. |
| builder.hotkey.editLive | Until you save, this hotkey runs the saved version. |
| builder.steps.label / count | Steps / {n} of {max} |
| step.picker.placeholder | Choose an action |
| step.picker.search | Search actions |
| step.picker.none | No action matches "{query}". · Try another word, or describe it with AI. |
| step.up / down / remove | Move step up / Move step down / Remove step |
| step.removed / undo | Step {n} removed ({summary}). / Undo |
| step.more | More |
| step.onfail.label / stop / continue / help | If this step fails / Stop the automation / Keep going / Stop is safest: later steps often depend on this one. |
| step.none | Nothing else to choose. |
| badge.verified / unverified | Verified / Unverified (tooltips in §3.5) |
| advanced.title / body | Advanced step / This step was written as a plan, so it can't be shown as a form. Here's what it does: |
| advanced.edit / apply / cancel / warn | Edit as JSON / Apply / Cancel / Only edit this if you know the plan format. |
| advanced.allBanner | This automation was made outside the builder, so its steps are shown as written. You can still change the name and hotkey, reorder or remove steps, and add new ones. |
| add.button / tooltip | Add step / Add a step at the end |
| add.limit / link | You've reached the limit of {max} steps. / Change the limit in Settings |
| add.overLimit | This automation has {n} steps and your limit is now {max}. It still runs, and you can change or remove steps. You can add steps again once it has fewer than {max}. |
| links.ai / links.paste | Rather describe it in words? Describe it with AI… / Have a plan from Claude Code? Paste a plan… |
| preview.title / when | Preview / When you press |
| preview.empty | Your automation appears here as you build it. |
| preview.unfinished | Not finished — see step {n} |
| preview.checked | {a} of {b} steps that can be checked is checked. / {a} of {b} steps that can be checked are checked. |
| preview.detail | Show every detail |
| preview.footer | Nothing runs until you save. |
| footer.cancel / test / stop | Cancel / Test run / Stop |
| footer.save.new / edit / saving | Save and turn on / Save changes / Saving… |
| footer.caption.new / editOn / editOff | Saving approves it and turns it on. / Saving approves this version. The hotkey keeps working. / Saving approves this version. It stays off until you switch it on. |
| footer.errors | {n} things to fix before saving. The first one is selected. (1 → "1 thing to fix before saving. It's selected.") |
| footer.testBlocked | Fix the steps marked in red to test run. |
| footer.running | Running step {i} of {n} · {summary} |
| pending.banner | This automation came from outside the app and hasn't been approved. Read every step: saving approves it. |
| saved.new / edit | {Name} saved and turned on. Press {Hotkey} to run it. / {Name} saved. Version history has the previous version. |
| discard.title / body / keep / discard | Discard your changes? / {Name or "This automation"} hasn't been saved. If you leave now, your changes are lost. / Keep editing / Discard |
| test.ok / unverified / failed / stopped | Finished, and every step was checked. / Finished, but {n} step(s) ran unverified, so nothing confirmed they did anything. Did it do what you meant? / Stopped at step {i}: {reason} / Stopped. |
| test.details / copy | Show what happened / Copy transcript |
| settings.title / section / label / help / range | Settings / Builder / Maximum steps per automation / New automations can have up to this many steps. Lowering it never stops an existing automation from running. / Choose a number from 1 to 50. |
| C.title / caption | Describe it with AI / AI writes a plan from your description. You paste it back here, and you approve it in the list before it can run. |
| repair.copied | Copied. Paste it into Claude Code in the Hotkey AI repository, then paste the corrected plan into New automation › Paste a plan. |

### 6.1 Starting catalog: picker copy

For the ✅ rows of direction §4.1, plus *Wait* from §3.1. The catalog owns these strings at
runtime; this table is the proposed wording for the catalog author.

| Group | Action | Description (picker row) | Fields |
|---|---|---|---|
| Apps | Open an app | Start an app, like Spotify or Notepad | Which app? · ☑ Wait until it's ready |
| Apps | Open an app with a file or folder | Open something in a particular app | Which app? · Which file or folder? |
| Apps | Switch to an app | Bring an app that's already open to the front | Which app? |
| Apps | Close an app | Quit an app. You'll be asked to confirm each time | Which app? (helper: **You'll be asked to confirm every time this runs.**) |
| Windows | Maximize a window | Make an app's window fill the screen | Which app? |
| Windows | Minimize a window | Hide an app's window to the taskbar | Which app? |
| Windows | Move a window | Snap an app's window to part of a screen | Which app? · Where? · Which screen? (This screen / Main screen / Second screen) |
| Files | Open a folder or file | Open it the way double-clicking would | Which folder or file? |
| Files | Pick a project and open it | Choose from the folders inside one folder, then open it | Which folder holds them? · Open it with (app). Helper: **When you press the hotkey, you pick one from a list.** |
| Web | Open a website | Open a web page in a browser you choose | Web address · Which browser? |
| Media | Play / Pause · Next track · Previous track · Volume up · Volume down · Mute | Control whatever is playing | none |
| Text | Paste a snippet | Paste text you've saved | Text to paste |
| Text | Ask me for text, then type it | Show a box, then type what you enter | Question to show |
| System | Show a notification | Show a message in the corner of the screen | Message |
| Flow | Wait | Pause before the next step | How long? (seconds) |

### 6.2 Worked walkthrough: Spotify (keyboard only)

Goal: **Ctrl + Shift + P** opens Spotify and starts playing.

1. On the list, press **Ctrl+N**. The Builder slides in, with focus in **Name**. Type **Spotify
   play**.
2. **Tab** → **Set hotkey**. Press **Enter**: it says *Listening…*, and every hotkey is paused.
   Press **Ctrl+Shift+P**. The field shows `Ctrl + Shift + P` with **Available.** in green, and
   listening stops (hotkeys come back).
3. **Tab** → step 1's picker. Press **Enter**, type **open app**, and press **Enter** on *Open an
   app*. **Tab** → *Which app?*, **Enter**, type **spot**, **Enter** on *Spotify*. *Wait until
   it's ready* is already ticked. Preview: **1 Open Spotify and wait until it's ready ✓
   Verified**.
4. **Ctrl+Enter** adds step 2, with its picker already open. Type **wait**, **Enter**. **Tab** →
   seconds box, type **1.5**. Preview: **2 Wait 1.5 seconds**. (Why: Spotify shows its window
   before it accepts media keys. See direction §3.1.)
5. **Ctrl+Enter** → type **play**, **Enter** on *Play / Pause*. The card says *Nothing else to
   choose.* Preview: **3 Play / Pause — Unverified**.
6. **Tab** to **Test run**, **Enter**. Spotify opens, step 1 lights up and then gets ✓, step 2
   runs, step 3 runs, and the dashboard comes back: **Finished, but 1 step ran unverified, so
   nothing confirmed it did anything. Did it do what you meant?** Music is playing, so yes.
7. **Ctrl+S** (or Tab to **Save and turn on**, Enter). Back on the list: **Spotify play saved
   and turned on. Press Ctrl + Shift + P to run it.** The new row has a cyan dot.

---

## 7. Keyboard

### 7.1 Focus order (Builder)

1. Back (←)
2. Name
3. Set hotkey / Change
4. For each step card, top to bottom: action picker → its fields in order (Browse after its
   path box; − box + for steppers) → option checkboxes → **Edit as JSON** (Advanced only) →
   **More** → (inside More, when open) If this step fails → Move up → Move down → Remove
5. Undo (when a removed-step strip is showing, in the removed card's place)
6. Add step (or **Change the limit in Settings** when Add step is disabled)
7. Describe it with AI… → Paste a plan…
8. Preview pane: **Show every detail** (the only tab stop in it)
9. Footer: Cancel → Test run / Stop → Save

The visual order puts ↑ ↓ ✕ at the top right of a card, but they come **last** in its tab order,
so Tab goes straight from the action to its fields. Build the controls in this order in the
visual tree and position them with Grid columns. Do not use `TabIndex`; it breaks as soon as
cards are added.

### 7.2 Shortcuts

| Key | Where | Does |
|---|---|---|
| Ctrl+N | List | New automation |
| Ctrl+S | Builder | Save (same as the button, including the error behaviour) |
| Ctrl+Enter | Builder | Add step (and open its picker) |
| Alt+Shift+↑ / ↓ | Focus inside a step card | Move the step |
| Esc | Builder, unhandled by an inner control | Back (discard prompt if dirty) |
| Esc | Inside a `SearchDropdown` popup, a drag, or `ChordField` listening | Closes / cancels that only. It is marked handled so it never also leaves the Builder |
| Enter / Space / F4 / Alt+↓ | Closed `SearchDropdown` | Open it |
| ↑ ↓ | `NumberStepper` box | Step the value |
| ← → | `Segmented` | Move the selection |

While `ChordField` is listening, **every** key goes to the capture (today's behaviour), so
Tab, Ctrl+S and Esc-to-leave do not work until capture ends. The listening helper text says how
to stop.

### 7.3 Hotkey suspension caveat (capture)

`ChordField.Listen()` calls `host.SuspendHotkeys()`, which releases **every** hotkey, **including
the panic key**, until capture ends on a key, Esc or focus loss. The Builder must:

- never start a Test run while a suspension is held (§5.8 step 2);
- release on view change (Back, links to view C) and on window deactivation, as `ChordField`
  already does on `LostKeyboardFocus`;
- not add a second capture surface. The Builder uses the inline `ChordField`, not
  `HotkeyCaptureWindow` (that stays the list's quick rebind from the keycap).

Repeat the low-level-hook caveat under the field (builder.hotkey.hook). It is the one thing
the availability check cannot detect.

---

## 8. Accessibility

### 8.1 AutomationProperties

| Element | Name | Other |
|---|---|---|
| Back | Back to automations | via `GlyphButton` (already sets Name from the tooltip) |
| Name box | Name | `HelpText` = current error, if any |
| ChordField button | "Hotkey: Ctrl + Shift + P. Change" / "Hotkey: none. Set hotkey" | `HelpText` = verdict text |
| Step card (Group) | Step {i} of {n}: {action}, {summary} | `HelpText` = first error on the card |
| Action picker | Action for step {i}: {action or "none chosen"} | `ControlType.ComboBox`. Expand/collapse pattern on the popup |
| Picker search box | Search actions | |
| Picker rows | {action}, {group}. {description} | List items, `IsSelected` follows the highlight |
| Field controls | the field label (e.g. "Which app?, step 1") | `LabeledBy` the label TextBlock. `HelpText` = error, then helper |
| Browse… | Browse for a folder, step {i} | |
| Stepper − / + | Decrease seconds / Increase seconds | Box Name "How long, in seconds" |
| Segmented | If this step fails | `ControlType.List` + `SelectionItem` per option, or a `RadioButton` group |
| Verify badge | Verified / Unverified | `HelpText` = tooltip |
| Drag handle | Drag to reorder step {i} | Not focusable. Keyboard path is Move up/down |
| Add step | Add step | `HelpText` = the limit sentence when disabled |
| Footer caption | (text) | `LiveSetting = Assertive` for errors, `Polite` for running/progress |
| Reorder announcer | (hidden TextBlock) | `LiveSetting = Polite` |
| Result strip | (text) | `LiveSetting = Polite` |

Raise `AutomationEvents.LiveRegionChanged` after changing any LiveSetting text. WPF does not
raise it on its own.

### 8.2 Hit targets

| Control | Size | Verdict |
|---|---|---|
| `IconButton` (padding 12/7, 14 px glyph) | ≈ 33 px high | OK (≥ 24) |
| `GlyphButton` ↑ ↓ ✕ (padding 9/7) | ≈ 32 × 30 | OK |
| Drag handle | 24 × 32 (specified) | OK |
| `Fluent.Check` box | 18 px box, but the label is part of the hit area | OK, because the label is clickable |
| `Fluent.Switch` | 40 × 20 | **Below 24 px high.** The Builder does not use it. On the list it is unchanged (existing) |
| `SearchDropdown` closed | ≈ 34 px | OK |
| Link buttons (AI / Paste / Settings) | text-only | Give them padding `4,6` so they are ≥ 24 px high |

### 8.3 Motion

Only the existing `Fluent.Motion` durations (all ≤ 200 ms, ease-out). Card add/remove uses
`Motion.Reveal`, view changes use `Slide()`, and reorder does not animate (the card simply moves).
Nothing loops or pulses, including the running-step highlight (a static border, no pulse).

### 8.4 Contrast (WCAG 2.1, computed from the `Palette` hex values)

| Foreground | on Surface `#0B0E14` | on Raised `#161B22` | on Selection `#21262D` | Use |
|---|---|---|---|---|
| Text `#F0F6FC` | 17.8 | 15.9 | 14.0 | body |
| Soft `#C9D1D9` | 12.5 | 11.2 | 9.9 | section and field labels |
| Muted `#8B949E` | 6.3 | 5.6 | 5.0 | helper text, captions. Passes AA for small text |
| Faint `#6E7681` | 4.2 | **3.8** | **3.3** | **Fails 4.5:1 for small text.** Only for disabled text (exempt) and the Advanced warning line, which must therefore be ≥ 14 px bold or move to `Muted` |
| Accent `#00D2FF` | 10.7 | 9.6 | 8.5 | badges, step numbers, focus |
| Danger `#F85149` | 5.8 | 5.2 | 4.5 | errors. Just passes on Selection, so error text must never sit on `Selection` at below 12 px |
| Warning `#D29922` | 7.7 | 6.9 | 6.0 | not-found, over-limit |
| Surface on Accent (Primary button text) | 10.7 | | | OK |

**Non-text contrast, Should fix:** `Edge #30363D` is **1.4:1** on `Raised` and 1.6:1 on `Surface`,
which fails WCAG 1.4.11 (3:1) for **input boundaries**. Today's `Fluent.Input` and `SearchBox`
fields are hard to find for low-vision users. In the Builder, inputs on a card use **`Surface`
fill + `Faint` border** (3.8:1 against `Raised`, which passes). Implement this as an optional
`border` argument on `Fluent.Input`, not as a fork. Cards keep `Edge` (a card border is
decorative, and the fill difference is enough). Applying the same fix to the list's search box
is a separate decision (Q7).

Focus is always visible: every template sets an `Accent` border on `IsKeyboardFocused` /
`IsKeyboardFocusWithin` (Accent on Raised 9.6:1). The NEW components must do the same.

---

## 9. What the frontend needs from the backend (assumed host contract, to confirm)

None of these exist today. The names are **proposals**; the backend/catalog owner decides.
Everything goes through `IDashboardHost`, so the window stays a renderer.

| Need | Proposed shape | Used by |
|---|---|---|
| Catalog for the picker | `GetCatalog()` → groups → actions {id, name, description, group, fields[{key, kind, label, required, default, choices, min, max, helper}]} | §3.2, §3.3 |
| Compile a draft | `CompileDraft(draft)` → {per-step summary + verify state + check text, errors[{stepIndex?, fieldKey?, message}], compiledActionCount, firstStepOverCap?, fullPreview} | preview, errors, badges, size cap |
| Open for edit | `LoadDraft(fileName)` → draft with catalog steps and Advanced steps {rawJson, previewLines} | Edit mode |
| Save from the Builder | `SaveDraft(draft, fileName?)` → error or file name. Signs (approves) it, and enables it when new | §5.7 (save-is-approval, direction Q2) |
| Installed apps | `ListApps(filter?)` → {id, displayName, found} | App field |
| Allowed folders | `AllowedRoots` | Browse initial folder, error copy |
| Test run a draft | `TestRunDraftAsync(draft, IProgress<RunStep>, ct)`, with `RunStep` gaining a **user step index** | §5.8 |
| Setting | `MaxStepsPerAutomation { get; set; }`, 1–50, default 10, persisted with the agent's settings (no settings store exists yet) | §4 |
| `CheckHotkey(fileName, keys)` | **exists**. Pass the edited file name | §3.6 |

---

## 10. NEW components (all in `HotkeyAI.Ui`, built from existing tokens)

| Component | Built from | Notes |
|---|---|---|
| `StepCard` | `Fluent.Card` subclass with a Group automation peer | §3.1 |
| `StepBadge` | Today's `DashboardWindow.Step()` circle, moved to `Fluent` | §5.6 states |
| `SearchDropdown` | Input-styled toggle button + `Popup` + `Fluent.Card` + `Fluent.SearchBox` + a ListBox with `PickerWindow`'s row style and highlight + `Fluent.HintBar` | Action picker, App picker, long Choice. Ranking via `FuzzyMatcher` (Core) |
| Match highlighter | Extract `PickerWindow.Highlighted` into `Fluent` | Shared by the picker overlay and `SearchDropdown` |
| `NumberStepper` | Two `GlyphButton`s + a `Fluent.Input` + unit text | Seconds (decimal) and max-steps (integer) |
| `Segmented` | A row of `ToggleButton`s on one `Selection` track, radius 6. Selected = `Accent` fill + `Surface` text. Focus = `Accent` border | ≤ 3 choices |
| `VerifyBadge` | `Fluent.Glyph` + TextBlock | §3.5 |
| `PreviewPane` | `Fluent.Card` + keycap template + `Fluent.ExpanderTemplate` + `Fluent.CodePanel` | §2.6 |
| Banner | `Fluent.Card` with a `Danger` (error) or `Edge` (info) border + glyph + text | Draft errors, over-limit, pending, all-Advanced |
| Undo strip | TextBlock + `IconButton(Back, "Undo")` | §3.7 |
| Link button | Flat Button, no border, `Accent` text, underline on hover/focus, padding `4,6` | AI / Paste / Settings links |
| Discard dialog | `Fluent.Dialog` + `Primary` + `OutlineButtonTemplate(Danger)` | §5.2 |
| Settings dialog | `Fluent.Dialog` + `NumberStepper` | §4.1 |
| Glyphs | `Setting` U+E713, `Edit` U+E70F, `Up` U+E74A, `Down` U+E74B, `GripperBarVertical` U+E784, `Code` U+E943, `Remove` U+E738 | **Check each against the Segoe MDL2 chart** before adding, as `Fluent.cs` requires (two glyphs there have been wrong before) |
| `Fluent.Input` border option | Optional border brush parameter | §8.4 contrast fix |

Reused unchanged: `Fluent.Primary`, `IconButton`, `GlyphButton`, `Check`, `Card`, `Divider`,
`Heading`, `Caption`, `CodePanel`, `SlimScrollBar`, `ExpanderTemplate`, `OutlineButtonTemplate`,
`Motion.*`, `Dialog`, `Buttons`, the keycap template, `Slide()`, `Tint()`, and `ChordField` with
the §3.6 changes.

---

## 11. Out of scope (this round)

- The in-app AI assistant filling the form, AI-highlighted fields, empty-and-flagged ambiguity
  (direction §6, Goal D). View C keeps today's copy-prompt → paste flow only.
- Retargeting the bridge prompt at catalog output (D1).
- Actions needing new engine work: change wallpaper, next wallpaper in the slideshow, open in
  the default browser, lock the PC. They are not shown in the picker.
- Passing data between steps, variables, branching or loops in the form (they appear only as
  Advanced steps).
- Creating Advanced steps from the Builder. Converting Advanced steps back into a form.
- Duplicate step, duplicate automation, step templates.
- Hi-fi visuals, new colours, the logo, the rename.
- A step summary line on list rows.
- Non-hotkey starts (on login, schedule).
- Changing `TestRunWindow`, `DiffWindow`, History, Review behaviour (copy only where listed).

## 12. Open questions for the product owner

1. **Test run of an unsaved draft.** Today a test run requires approval ("a dropped file
   must not be one click from running"). A draft in the Builder is not a dropped file: the user
   is looking at every step. Recommend allowing a draft test run (§5.8). It needs a new host path
   and an explicit decision, because it touches the approval rule.
2. **Saving an automation that is switched off.** Recommend that Save keeps it off (honest copy
   in §5.7). The alternative is "Save always turns it on". Your call.
3. **Editing a pending (unapproved) automation from the folder.** Saving it in the Builder
   approves it. Recommend allowing this with the banner in §5.7, since the user has read it as
   a form. The alternative is requiring Review first and only then allowing Edit.
4. **Decompile granularity:** one Advanced card per top-level action (recommended, keeps
   reordering), or one Advanced card for a whole run of unrecognised actions?
5. **Settings home:** move *Start at login* into the new Settings dialog, so the toolbar has one
   settings entry point, or keep it in the toolbar as now?
6. **Verdict after a draft test run:** should a successful draft test run offer "It works" and
   record it against the automation once it is saved? (Health is bound to the content hash, so
   it would carry over if nothing changes before Save.)
7. **Input contrast fix** (`Edge` → `Faint` field borders, §8.4): Builder only this round, or the
   whole dashboard (search box, view C, Repair)?
8. **Verified colour:** cyan (`Accent`, per the `Palette` rule) in the Builder, while
   `TestRunWindow` uses green (`Good`). Align `TestRunWindow` to cyan, or accept the
   inconsistency?
9. **Changing an action on a filled step** clears incompatible fields without asking (§3.1).
   Acceptable, or confirm when more than one field would be lost?

## 13. Verified vs not verified

- **Verified from the code:** window size and margins (`DashboardWindow` ctor), every `Palette`
  hex and the contrast ratios (computed), `Fluent` component names and paddings, glyph code
  points currently in `Fluent.cs`, `ChordField` passing `""` to `CheckHotkey`, the test run
  requiring approval (`WhyNotTestable`), `RunStep` having no step index, the `PlanRenderer`
  numbering of compiled actions and its "Trigger" label (corpus goldens), the wait bound (10–30 000
  ms) in the schema, and the absence of a settings store.
- **Not verified:** the new glyph code points (check the chart), `OpenFolderDialog` behaviour in
  this app's process (it is .NET 8+ WPF, so it should exist on .NET 10), the catalog field
  model (not built yet), and whether `HotkeyChord.Normalise`/`CheckHotkey` refuse a chord with
  no modifier. The Builder relies on the availability message for that.
