# Plan

The one plan for this project. It combines the product plan with the findings of a first-time
user review (December 2026). Design reasons and lessons live in
[docs/decisions.md](docs/decisions.md).

## What we are building

A free, open source Windows app. A person picks a **hotkey**, adds one or more **steps** (an
action and what it acts on), tests the result once, approves it, and from then on the key press
does the job. They can also describe the job in text and let AI fill in the same form.

It is for someone who wants a key press to do a small job and does not know AutoHotkey. They
should never need to read a manual, write a script or see JSON.

Two rules shape everything:

- **The form is the product.** The app is complete with AI switched off.
- **AI fills in the form and nothing else.** It never saves, approves or runs anything.

## Decisions

| Question | Answer | State |
|---|---|---|
| Who gets the app? | Anyone, free and open source, from GitHub | Decided |
| How deep can a workflow go in the form? | Steps in order, each with its own settings. No conditions, loops or values passed between steps | Decided |
| What does the AI take in? | Typed text only, no speech | Decided |
| Whose AI account pays? | Each person adds their own API key | Decided |
| How is a hotkey tested before saving? | One full run of the finished workflow, not a test per step | Recommended |
| Must it be tested before it can be saved? | No, but an untested one is labelled | Recommended |
| What does "publish" a hotkey mean? | Approve it and turn it on, on your own PC. Not shared with others | **Open**; the plan assumes this |
| Which AI provider comes first? | One, chosen by the 30-request test in Goal 3 | **Open** |
| What is the app called? | Thirdkey, with a new logo. Availability and legal checks are still to do | Decided, not cleared |
| Which licence? | See Goal 4 | **Open** |

## Where things stand

The engine, the form, saving with approval, editing, version history and test runs of saved
hotkeys are built. The builder is on the `feature/action-builder` branch and not yet merged. The
AI connection is not started.

The review found that a new user can build and run a simple hotkey without help, and that the
form is clear. It also found problems that stop or harm a new user. Those make up most of Goal 1.
It was one walkthrough under Wine, not on Windows and not with real users, so confirm each finding
on Windows before fixing it.

## Goal 1: Make the builder safe and complete

**Outcome:** four of five new users build a working two-step hotkey in under 2 minutes, and can
change and delete it, with no help.

Do first, in this order:

- [x] **Delete a hotkey.** Add Delete beside Edit, with a confirmation or Undo. The hotkey stops
      and the row goes at once.
- [x] **Warn before taking a common shortcut** such as Ctrl+C, V, X, Z, S or A, and suggest a free
      one. Today Ctrl+C is shown as "available" and saves.
- [x] **Say when a hotkey fails.** Show a short message with the reason and a button to fix it,
      and update the open list straight away. Today it only writes to a log.
- [x] **Open any app.** List the apps installed on the PC and add Browse. See
      [the safety note](#letting-people-pick-any-app). Store apps and self-updating apps still need
      checking on Windows: BLD-FLD-01 to 01f in the [test plan](docs/qa/builder-test-plan.md).
- [x] **Test before saving.** Build the flow in [Testing before saving](#testing-before-saving).
      "Run only this step" is not built.
- [x] **Hide "Describe it with AI"** until Goal 3. Today it copies a prompt that only works with
      this repository open. Keep "Paste a plan" for advanced users, and label it that way.
- [x] **Add automated tests for `AutomationRunner`:** the panic key and the one-run-at-a-time
      rule. Test-before-save builds on them.

Then fix what confuses people:

- [x] Open the main window on first run, and whenever the app is started again.
- [x] Repair: say what failed in plain words and link to the step, instead of a prompt to paste.
- [x] History: describe a change in words, such as "Step 2 removed", instead of raw code.
- [x] Show one state, "Waiting for review", instead of "On" and "Needs review" together.
- [x] Review page: wrap long lines, so nothing is cut off above "I have read this".
- [x] Approval box on save: list every step. Today it shows the name, hotkey and step count.
- [x] Say "Will be checked when it runs" on steps that have never run, not a green "Checked".
- [x] Action search: add everyday words, match app names, drop scattered-letter matches.
- [x] List: add a one-line summary to each row, and warn about duplicate names.
- [x] Keep "last run" after the app restarts.
- [x] Website step: flag a browser that is not installed.
- [x] Add help inside the app, including the panic key, Ctrl+Alt+Shift+Esc.
- [x] Polish: replace developer words, make Esc close every dialog, fix "1 actions", rename
      "More" to what it holds, and put Start at login in Settings.

Before merging:

- [ ] Pass the [manual test plan](docs/qa/builder-test-plan.md) on a real Windows 11 PC.
- [ ] Get a human review, then merge to `main`.
- [ ] Watch five new users create, edit and delete a hotkey. Use what they struggle with, and the
      ten jobs they ask for, to order Goal 2.

## Goal 2: Cover everyday jobs

**Outcome:** at least 8 of the 10 jobs those five people ask for can be built in the form.

- [x] Add actions the engine already supports: snap a window to half a screen or another monitor,
      press a key combination, type fixed text.
- [x] Add new engine actions: open in the default browser, change wallpaper, next wallpaper in the
      Windows slideshow, lock the PC.
- [x] Let a person allow another folder or drive, besides their user folder. **Changes safety
      control 2.**
- [x] Duplicate a hotkey, and offer ready-made examples to start from.
- [ ] Run the manual cases for these on Windows 11. The wallpaper and lock actions, a second screen,
      and holding the hotkey while a step types cannot be tested anywhere else.
- [ ] Check the list against what the five people in Goal 1 ask for.

Later, only if users ask: hotkeys that work in one chosen app, export and backup, groups in the
list, screenshots, brightness, saving clipboard text to a file.

## Goal 3: Describe it and the form fills in

**Outcome:** at least 27 of 30 test requests produce the right actions and targets, and none is
saved without approval.

How it works:

1. The person adds their own API key in Settings. The app says that their provider will bill them
   and will receive the text they send.
2. They type a request, such as "Ctrl Shift M opens Spotify and plays music".
3. The app shows exactly what will be sent. Nothing leaves the PC until they press send.
4. The AI gets that text and the list of actions, and returns steps for the form. It never returns
   raw engine steps, because the user could not check them.
5. The app matches names such as "Spotify" on the PC. The list of installed apps is never sent.
6. The form opens with AI-filled fields marked. Anything unclear is left empty with a question.
   Anything the app cannot do is named.
7. The person edits, tests and approves, exactly as for a hand-built hotkey.

Work:

- [ ] Write the 30 requests and expected answers first, including vague and impossible ones.
- [ ] Define what the AI returns: name, hotkey, steps, open questions, unsupported parts.
- [ ] Compare a small and a large model on the 30 requests before choosing.
- [ ] Add, check and remove an API key. Store it encrypted for the Windows user, keep it out of
      logs and plans, and show the expected cost before the first call.
- [ ] Remove file paths from requests by default. This is part of safety control 7.
- [ ] Handle no internet, timeouts, a bad key, rate limits and unusable answers without losing the
      draft.
- [ ] Bring back "Describe it with AI" in the builder.

## Goal 4: Release it to the public

**Outcome:** three people outside the project install it from GitHub, restart, and still have
working hotkeys, with no terminal and no help.

Before announcing it:

- [ ] Confirm who owns the code and that it may be released, then choose a licence and add it.
- [ ] Scan the files and the full history for secrets and personal details. Replace anything that
      looks like a real credential in test data.
- [ ] Remove personal folder paths from `examples/` and `tools/`, so the examples work on any PC.
- [ ] Check dependency terms. JsonSchema.Net 9.4.0 has MIT source, but its ready-made package asks
      some revenue-earning users for a maintenance fee.
- [ ] Clear the name Thirdkey: trademark, domain, GitHub, Microsoft Store and winget searches, and
      a legal check.
- [x] Rename the app to Thirdkey, following the [rename rules](docs/decisions.md#renaming-the-app).
- [ ] Upgrade a real PC from Hotkey AI: every approved hotkey still works, and the app starts once at
      login. Check the tray icon there too.

For the release:

- [ ] Build an installer with update and uninstall, from public code, in CI.
- [ ] Choose how to sign it:

  | Option | Cost | Catch |
  |---|---|---|
  | [SignPath Foundation](https://signpath.org/terms) | Free for accepted open source projects | The project must already be released, so the first version would be unsigned |
  | Microsoft Store package | Free signing by Microsoft | The app must be packaged for the Store; not yet checked with global hotkeys |
  | Purchased certificate | [About $150 to $300 a year](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) | Needs a hardware token or hosted key, and can still show warnings at first |

- [ ] Test on a managed PC, where security software is most likely to block it.
- [ ] Write an install guide that explains the Windows warning, a contributing guide, and a
      private way to report security problems.
- [ ] State what leaves the PC: only an AI request the person sends. No usage tracking.

## Testing before saving

Test the finished workflow once, then save. Testing each step is slow and misses the most common
failure: each step works alone, but the next one starts before the app is ready.

1. With no errors in the form, the person presses Test. The app lists every step and says this is
   a real run that cannot be undone.
2. Start allows one run of exactly that version. It does not turn the hotkey on.
3. The app moves out of the way, so a step that acts on the current window does not act on the app
   itself. The panic key and every limit stay active. A test never starts while hotkeys are
   paused for capture, because the panic key is paused too.
4. If a step fails, the form marks it. The person fixes it and runs again from the start.
5. If it finishes, the app asks "Did it do what you wanted?" Only a yes marks it as tested. A run
   without errors can still do the wrong thing.
6. Saving lists the steps and asks for approval. Any later edit clears the tested mark.

A hotkey can be saved untested, with a "Not tested" label, because some cannot sensibly be tested
at that moment. "Run only this step" is offered only for steps that stand alone, such as opening
an app: pasting or pressing Play acts on whatever window is in front.

Where it lives: `DraftTestGate` in the engine decides what may be tested, with its own tests. **It
changes safety control 4.** A hand-written step whose JSON was edited in the builder must be saved
before it can be tested, because that JSON may have been pasted.

## Safety controls

Requirements, not polish. Code comments refer to these by number, so do not renumber them.

1. **Panic key and caps.** Ctrl+Alt+Shift+Esc stops the running automation and releases held keys.
   A run is limited to 200 actions and 120 seconds.
2. **Only known actions.** Unknown actions and fields are refused. There is no shell action. An
   app must be a known name, one the person picked on this PC, or sit in the user folder, and
   `open_path` refuses anything Windows executes, such as `.exe`, `.bat`, `.ps1`, `.lnk` and `.url`.
   Shells, terminals and script hosts open as a plain window but accept no commands, and known apps
   accept only listed options (`LaunchArguments.cs`). Any other program, picked or named by path,
   still accepts any arguments. Paths and arguments built from variables are checked again at run
   time. Files must be in the user folder or one the person has [allowed](#letting-people-allow-another-folder).
   `open_url` takes only `http` and `https` addresses, and `set_wallpaper` only pictures.
3. **Sensitive-window guard.** Before and during typing, refuse a Windows permission prompt, a
   credential prompt, a password field, an elevated window, a terminal (`TerminalInput.cs`), or the
   Run box, Start and Windows search (`CommandBox.cs`). In the last two groups, only key presses
   that switch or arrange windows are sent. After a hotkey opens the Run box, Start or search, it
   sends no other input for the rest of that run. In File Explorer's address bar, typing, pasting and
   Enter are refused; renaming files and searching a folder are not affected. Terminals are recognised by window class and
   program name; one built into another app, such as an editor, is not. Typing
   also stops if the front window changes. The password check covers Win32 and WinForms only. It
   does **not** see password fields in browsers, Electron or WPF apps.
4. **Nothing runs unapproved.** Approval is tied to the exact content of the file and stored under
   DPAPI, in a folder only the user and SYSTEM can write to. Saving from the builder approves,
   because the person just built and read it. A file that arrives any other way, or changes
   outside the app, stays inert until a person reviews it.
   *One exception:* the person may start one test run of an unsaved draft, only for a workflow open
   in the builder and only for the exact version whose steps they were just shown. Never for a
   pasted, imported or changed file. It approves nothing and turns nothing on.
5. **Ask before closing an app, every run.** The prompt says how many processes will close. It
   does not appear when there is nothing to close.
6. **Never log secrets.** Typed text, clipboard content and prompt answers are kept out of logs,
   based on where the value came from.
7. **Nothing leaves the PC.** Today there is no network code. Before Goal 3 ships, a request must
   be shown to the person first, with paths and window titles removed by default. Logs still hold
   window titles and picked paths, so treat a log as private before sharing it. Logs are kept for
   14 days and capped at 8 MB a file.

### Letting people allow another folder

This widens which files a hotkey can use, so it is part of control 2:

- The person allows a folder by name, from the form or in Settings, after a question that says every
  hotkey will be able to use it. Nothing in a plan can add one. The list is encrypted for their
  Windows account, and one that cannot be read allows nothing.
- It covers opening, listing and checking files and using a picture as the background. A program
  still cannot be started from there by its path, and `open_path` still refuses anything Windows
  executes.
- Refused: network folders and drives, Windows, installed programs, other accounts' files, and any
  folder or drive that contains one of those. So another drive can be allowed whole, but the one
  Windows is on cannot.
- A link inside an allowed folder that leads out of it is refused at run time.
- Removing a folder takes effect at once. A hotkey that opens something there in a chosen app keeps
  working until it is edited, because an app's arguments are not checked when it runs.

### Letting people pick any app

This widens what a hotkey can start, so it is part of control 2. The design was reviewed and
approved in December 2026:

- The person chooses the app in the form, from the Start menu or with Browse. Saving adds it to a
  list on that PC, encrypted for their Windows account. Nothing else adds to the list. A test
  before saving can start an app just picked, in that one run only, and leaves it off the list.
- The plan names the app by a fingerprint of what will be started. If the entry is edited, the
  hotkey stops working instead of starting something else.
- A plan that names an app not on this PC's list is refused. One that names an app on the list is
  reviewed like any other, and the review shows the program's location.
- Command tools, programs on a network drive, and programs in Downloads or a temporary folder
  cannot be picked. This is checked again at every start.

Not covered: a program replaced by another file at the same path. The well-known apps have the same
limit.

## Risks

| Risk | What the plan does |
|---|---|
| People may not want a form at all | Five-person test before Goal 3 |
| AI fills in something plausible but wrong | Empty fields instead of guesses, every step shown at approval, one test before saving |
| A test run does something that cannot be undone | Steps listed first, closing an app still asks, panic key active, test optional |
| Security software blocks the app | Expected for software that registers hotkeys and types. Test on a managed PC, sign it, explain it |
| Someone shares a harmful hotkey file or a fake copy of the app | Outside files need review; one official download page |
| Another hotkey tool holds the keys | Check on capture, suggest a free one, and say so when it fails |
| Private details in the public repository | Clean files and history before announcing |

## Not in this plan

Speech, a gallery of shared hotkeys, mouse clicks and buttons inside other apps, conditions and
loops in the form, triggers other than a hotkey, and anything that remembers a value between runs,
such as toggles. The engine already runs conditions and loops; the form shows them as an advanced
step.

Owners and dates are open.
