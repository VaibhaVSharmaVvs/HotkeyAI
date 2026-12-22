# Decisions and why

The reasons behind the design, kept so that nobody undoes one by accident. The plan is in
[PLAN.md](../PLAN.md). Observations about Windows itself are in
[spike-findings.md](spike-findings.md).

## How it is built

**A hotkey runs a plan, never generated code.** A plan is JSON that the app validates, shows in
words, compares, versions and restores. A generated script would allow none of that.

**The schema is the contract.** `schema/thirdkey-dsl-v1.schema.json` is written by hand. The C#
records are held to it by a test in both directions, and `docs/capabilities.md` is generated from
it. Its descriptions are read by AI, so write them for a reader who has never seen the format.

**Limits live in two places.** The schema holds only what AI structured output can express. Number
ranges, allowed folders, variable use and nesting are checked in `Core`'s policy layer.

**Three levels of nesting, on purpose.** A condition or loop may hold one more, and that one holds
plain actions only. This keeps the schema free of cycles, which structured output rejects, and
keeps every plan possible to analyse. The language has no memory between runs for the same reason.

**The most reliable method first.** Native call, then app arguments, then keystrokes. Keystrokes
cannot reach elevated windows.

**An action catalog sits between the form and the plan.** Each catalog entry compiles to ordinary
actions with the right checks and timeouts. Nothing runs a catalog entry directly, so there is no
second engine and no way round the safety controls.

- Each compiled step carries an `origin` note saying which form step made it. If the actions no
  longer match, the form shows an advanced step. It never guesses.
- Changing what an entry compiles to needs a new version. A saved plan is never rewritten
  silently, because the saved version is what the person approved.
- The step limit in Settings (default 10, 1 to 50) counts form steps. Lowering it never stops an
  existing hotkey. The engine's 200-action cap is separate and fixed.

**Two processes were planned; overlays run in the agent.** The picker, input, confirm and toast
windows are part of a run, so starting another process for each would add delay and a new way to
hang. The cost is that a crash there could take the hotkeys down, so `WpfPrompts` catches errors
and treats them as "cancelled".

**`Core` and `Engine` have no Windows code.** That is what lets the safety controls be tested on
Linux in CI.

**Version history is a folder of files, not a database.** It holds twenty small files per hotkey.
Snapshots are taken on load, so edits made in a text editor are kept too.

**The regression corpus holds 40 to 60 plans.** Fewer cannot cover the combinations, and more
cannot be read by a person.

## Trust and approval

**Unsigned files are loaded switched off, not refused.** Refusing them would block every plan
written by hand. Running them would let any program add a hotkey.

**Saving from the builder approves; nothing else does.** Asking people to approve their own form
twice teaches them to click through. The save prompt has no default button, so a stray Enter
cannot approve.

**An unapproved file cannot be opened for editing.** It must be reviewed first. An early design
would have let saving approve it. The code refuses, and that should stay.

**Changing only the hotkey in the app keeps the approval.** The app made that edit and knows
nothing else changed. Restoring an old version does need approval again.

**A picked app is named by what it starts.** The name in the plan ends in a fingerprint of the path
or Store ID and the shortcut's options, and is calculated each time the list is read. A plain name
would let anyone who can edit the list redirect an approved hotkey. The cost is that an app which
moves to a new folder must be chosen again.

**A picked app's process name is not used as proof that it opened.** It is only a guess from the file
name. A wrong guess would fail a step on a PC where the app opened perfectly.

**The folder watcher can only ask.** A dropped file is noticed and offered for review. It never
runs on its own.

**Closing an app asks every time.** A remembered yes would apply to different unsaved work.

**The engine can check effects, not intent.** It can see that a window appeared, not that it was
the right one. "Unverified" is the engine's word about one step. "Tested" is the person's word
about the whole hotkey, is tied to the exact version, and never decides whether it may run.

**An unsaved draft can be tested once.** This is the only way anything runs unapproved. The app holds
the version it listed and hands out a single-use ticket, so what runs cannot differ from what was
shown. A yes to "Did it do what you wanted?" is stored against that exact content.

**A test run is a real run.** A dry run would miss the failures worth finding, which only happen
against real windows.

## Hotkeys on Windows

**Expect to be the only hotkey manager.** Windows gives a combination to whoever asks first and
never says who holds it. Suggest a free one instead of trying to explain.

**All hotkeys pause while one is being captured,** including the panic key. Otherwise a taken
combination would run its automation instead of reaching the capture box. Never start a run during
capture.

**Some conflicts cannot be detected.** A combination held by another app's keyboard hook looks
free and then never fires.

**Start at login uses the per-user Run key.** Scheduled tasks need administrator rights. The Run
key also shows in Task Manager, where people look for software like this.

## Words and accessibility in the app

- Say **hotkey**, never "trigger" or "combination". Keep engine words away from the user:
  primitive, postcondition, expect, argv, plan, catalog.
- Labels ask a question: "Which app?", not "Target".
- Put each error under the field that caused it. Nothing important goes below the fold.
- Show only actions that work today. No "coming soon".
- Text contrast is at least 4.5:1 and input borders at least 3:1. Click targets are at least 24 px
  high. Everything works from the keyboard, and nothing loops or pulses.
- On a step card, the move and remove buttons come last in the tab order.

## Renaming the app

The app was called Hotkey AI and is now **Thirdkey**. "AI" was misleading, because the app works
without it. The name has not been cleared: trademark, domain, Microsoft Store and winget searches
and a legal check come before release.

Three places still say the old name on purpose. **Do not "finish" the rename there:**

1. **Approval key** (`DpapiApprovalStorage.cs`, `"HotkeyAI.approvals.v1"`): it is part of the
   encryption. Changing it cancels every approval.
2. **Agent lock** (`AgentPaths.AgentMutex`): old and new agents share it, so they cannot run side by
   side and fight over the hotkeys.
3. **Where to find the old data** (`AgentPaths.LegacyRoot`, `Autostart.LegacyValueName`).

On its first start, the agent brings over what the old app left behind:

- **Data folder** (`StoreMigration.cs`): from `%LOCALAPPDATA%\HotkeyAI` to
  `%LOCALAPPDATA%\Thirdkey`, item by item. Renaming the whole folder would not work, because
  installing the app creates the new folder first. Nothing is overwritten: where both folders have
  the same file, the old one stays put and the log says so. A failure is shown and retried on the
  next start. The old `app` folder is left for the user to delete.
- **Start at login** (`Autostart.cs`): the new entry is written before the old one is removed. An
  entry switched off in Task Manager stays off.

`list` and `approve` bring the data over too, unless an agent is running. Then they ask the user to
quit it first.

Going back to the old app means moving the files back by hand: the old version does not look in the
new folder.

The logo is drawn by `tools/icon/make_icon.py`. Still to check on a real PC: an upgrade with approved
hotkeys, and the tray icon on light and dark taskbars at 100% and 150% scaling.

## Deleting, and messages about hotkeys

- **Delete offers Undo instead of asking first.** The hotkey stops at once, which is what someone
  deleting a misbehaving hotkey needs. Undo lasts while the dashboard is open.
- **Undo cannot approve anything.** It puts back the approval the same content had before, so a plan
  that was waiting for review still is. It never overwrites a newer file of the same name.
- **Deleting clears the approval, the on/off switch and the "not working" mark**, so a new automation
  with the same name starts clean. Saved versions stay in the versions folder.
- **Common shortcuts are a warning, not a block.** Someone may want Ctrl+S to do something else.
- **The failure message never takes focus**, because the person is probably typing in another app.
  Endings they chose, such as cancelling a picker or pressing the panic key, show no message.

## Making the state of a hotkey clear

- **Repair explains and links to the step.** It used to build a prompt to paste into an AI tool,
  which needed this repository open.
- **The review page shows the steps in words and the exact description.** The words are easier to
  read. The exact description is what the person approves, so it stays on the page.
- **History compares steps, not text.** If the text differs and the steps do not, it says so and
  points at the exact text rather than showing nothing.
- **The last run is kept in `runs.json`, without its transcript**, because a transcript can hold what
  someone typed. It is dropped when the steps change, so an old result never describes a new version.
- **Two automations may have the same name.** It is a warning, because each has its own file and
  hotkey.
- **Starting Thirdkey again opens its window.** A second copy never runs.

## Everyday actions

- **Press keys is chosen from a list, not captured.** Tab, Esc and Win+Left would work the window
  instead of reaching a capture box. Keys whose symbol depends on the keyboard's language are left
  out of the list.
- **Some key presses are refused in the form**: the panic key, Win+L and Ctrl+Alt+Delete, which
  Windows does not accept from apps, and the hotkey the step belongs to. A step that types after one
  that opens Start, search or the Run box is refused there too, because the engine would refuse it.
- **The engine waits up to three seconds for the person to let go of the hotkey** before it types or
  presses keys, then the step fails and says so. Otherwise Ctrl+V after Ctrl+Alt+N reaches the app as
  Ctrl+Alt+V. Releasing the keys for them would let the hotkey's own letter repeat into the app. This
  applies to existing hotkeys as well.
- **Type text takes one line.** A line break would press Enter, which sends a message in a chat.
- **Open a website starts with the default browser.** The three named browsers compile to the same
  steps as before, so saved hotkeys reopen as forms.
- **Next wallpaper never turns a slideshow on**, because that would replace the person's background.
- **Network folders cannot be allowed.** Someone else can change what is in them. It is a rule in
  `AllowedFolderRules`, and could be relaxed if users ask.
- **A copy of a hotkey opens unsaved, without its keys.** Two cannot share a hotkey, and saving asks
  for approval as usual.
- **Examples are drafts in the app, not files.** Nothing runs until the person saves one, and none
  suggests a hotkey.

## Known limits

- A window moved to half the screen can leave a gap of a few pixels, because Windows counts the
  invisible border of a window as part of it.

- Store apps can be opened, but not with a file or folder. Most cannot be switched to or closed
  either, because their windows belong to a shared Windows process.
- Older Windows Installer shortcuts are missing from the app list, because they point at an icon
  file instead of the program. Browse works for them.
- Typing into an elevated window is refused. That it would otherwise fail silently was never
  observed.
- Multi-monitor moves have been run on one display only.
- `work-environment.json` rearranges windows that are already open. That is intended, but can
  surprise people.
- `thirdkey import` and `thirdkey logs` are stubs.
- Saving clipboard text to a file is not supported. If added, it must ask before overwriting and
  must never write to the automations folder, or a plan could rewrite itself past approval.
