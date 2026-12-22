# Builder: manual test plan

The WPF builder in `Thirdkey.Ui` has no automated tests. This plan covers what a person has to
check by hand before the builder ships. The compiler, decompiler, store and settings underneath
it are covered by automated tests: `CatalogTests`, `CatalogAdversarialTests`, `BuilderSaveTests`,
`BuilderAdversarialTests`, `SettingsStorageTests` and `OriginExecutionTests`. Where an automated
test already proves the logic, the manual case checks only that the UI shows it in the right
place.

The safety controls cited here are in [`PLAN.md`](../../PLAN.md#safety-controls). The reasons
behind the behaviour are in [`docs/decisions.md`](../decisions.md).

## Conventions

- **IDs:** `BLD-<area>-<nn>`. Areas: `LIST`, `NEW`, `FLD` (fields), `STEP` (add/remove/reorder),
  `LIM` (limits), `ERR` (errors), `HK` (hotkey), `ADV` (Advanced), `APR` (approval), `EDIT`,
  `RUN`, `KB` (keyboard), `A11Y`, `UPG` (upgrade).
- **Priority:** P0 = blocks release (safety or data loss), P1 = core flow, P2 = polish.
- **Environment:** Windows 11, a published agent (`dotnet publish` both Agent and Cli into
  `%LOCALAPPDATA%\Thirdkey\app`), a standard user account (not elevated), Spotify installed and
  signed in, VS Code installed. Write down the build SHA for each run.
- **Folders:** automations live in `%LOCALAPPDATA%\Thirdkey\automations`. Settings are in
  `settings.json` next to them (see `AgentPaths`). Take a copy of the whole `Thirdkey` folder
  before the UPG cases.
- **Fixture plans:** `examples/spotify-play.json` (builder-made, reopens as forms) and
  `examples/media-play-pause.json` (V1, no `origin`, reopens as Advanced).
- **Recording results:** pass, fail or blocked, plus a screenshot for every fail. Log failures as
  issues that include the case ID, build SHA, steps and the agent log
  (`tray › Open log`).

## Implementation notes that affect this plan

1. **An unapproved automation cannot be opened in the builder.** `DashboardHost.LoadDraft` says
   *"Review and approve this automation first."* This is intended. BLD-APR-04 tests it.
2. **An unmatched builder step stays together as one Advanced card.** For example, a hand-edited
   *Open an app* is one card holding `launch_process` and `wait_for_window`. Actions with no
   `origin` (V1 plans) are one card each.
3. **An unsaved draft can be tested once per press of Test.** `DraftTestGate` decides what may run,
   and `DraftTestGateTests` and `AutomationRunnerTests` cover it. The cases below check the windows.
4. **Three bugs this plan used to list are fixed** and covered by automated tests: duplicate ids
   after moving an Advanced card (BLD-ADV-05), `[null]` in Edit as JSON (BLD-ADV-06) and fixed
   waits over 120 s (BLD-LIM-07). Check them by hand once.
5. **Labels changed after some cases were written.** Step badges now read Will be checked when it
   runs, Partly checked or Can't be checked, not Verified or Unverified. Where a case quotes the old words, expect the
   new ones.

---

## A. Start screen (list reuse)

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-LIST-01 | P1 | 3+ automations: approved and on, approved and off, pending | Open the dashboard from the tray | Title is **Automations**. Each row has its hotkey and one line saying what it does. The two approved rows have a switch. The pending row says **Waiting for review** and has a **Review** button instead of a switch. Search placeholder reads **Search by name or hotkey** |
| BLD-LIST-02 | P1 | Empty automations folder | Open the dashboard | **No automations yet. Choose New automation to build your first one.** No reference to anything "below" |
| BLD-LIST-03 | P1 | List focused | Press Ctrl+N. Then go back and click **New automation** | Both open the builder in New mode |
| BLD-LIST-04 | P1 | An approved automation | Expand its row | **Edit** is the first button, then Duplicate, Test run, Repair, History and Delete. Its tooltip is *Change its name, hotkey or steps* |
| BLD-LIST-05 | P2 | Any row | Hover the keycap, then the toggle in both states | Tooltips: **Change this hotkey**, **On — pressing the hotkey runs it**, **Off — the hotkey does nothing**. "Combination" appears nowhere |
| BLD-LIST-06 | P1 | — | More options › **Settings**. Switch **Start at login** on, sign out and in, then switch it off | Settings opens with *Start at login* and *Maximum steps per automation*. Thirdkey starts at login only while the switch is on |
| BLD-LIST-07 | P2 | 20+ automations | Search by part of a name, then by a hotkey ("ctrl shift p") | Same matching and ranking as before the change |
| BLD-LIST-08 | P0 | An approved automation that is on | Expand it, press **Delete**, then press its hotkey | The row goes at once and the hotkey does nothing. A bar reads **… deleted.** with **Undo**, which has focus |
| BLD-LIST-09 | P0 | BLD-LIST-08, with the automation switched off or marked as not working first | Press **Undo** | It comes back exactly as it was: approval, switch and History. One that was waiting for review is still waiting |
| BLD-LIST-10 | P1 | BLD-LIST-08 | Create a new automation with the same name, then press **Undo** | Undo refuses and the new one is untouched. The new one was on and did not take over the old one's state |
| BLD-LIST-11 | P1 | Dashboard open | Delete a plan file in Explorer | The row goes within about a second, without Reload |
| BLD-LIST-12 | P1 | No Thirdkey data folder (a new Windows account) | Start Thirdkey | The window opens, and a message says Thirdkey stays in the tray |
| BLD-LIST-13 | P0 | Thirdkey running, its window closed | Start it again from the Start menu, then again with the window open but behind another one | The window opens, or comes to the front. There is still one tray icon, and hotkeys still work |
| BLD-LIST-14 | P1 | Two automations named *Music* and *music* | Look at the list | Both rows say **Another automation has the same name** |
| BLD-LIST-15 | P1 | An automation that ran, and one that failed | Quit Thirdkey and start it again | Both rows still say when they last ran and how it went. After changing the steps of one, its old result is gone |
| BLD-LIST-16 | P1 | — | Press F1, or choose More options › **Help** | Help opens and names the panic key, Ctrl+Alt+Shift+Esc |
| BLD-LIST-17 | P2 | — | Open Settings, Help, Review, History, Repair, Test run and Paste a plan in turn, and press Esc in each | Each one closes. Esc on the list itself does nothing |

## B. New automation, including Spotify

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-NEW-01 | P1 | — | Open New automation | Name is empty with placeholder *e.g. Music*. Hotkey is **None** with **Set hotkey**. There is **one** empty step card reading **Choose an action**. Footer caption: **Saving approves it and turns it on.** Focus is in Name |
| BLD-NEW-02 | P0 | Spotify installed, not running. Ctrl+Shift+P is free | Name it *Music*. Set the hotkey to Ctrl+Shift+P. Step 1: **Open an app** → Spotify, leaving *Wait until it's ready* on. Add step 2: **Wait** → 1.5. Add step 3: **Play / Pause**. Watch the preview, then Save | The preview updates live and matches `dotnet run --project src/Thirdkey.Cli -- explain examples/spotify-play.json` line for line (ids `s1 s1b s2 s3`; "Hotkey Ctrl + Shift + P"). Badges read Verified, nothing to check, Unverified. Save returns to the list with **Music saved and turned on. Press Ctrl + Shift + P to run it.** The row is scrolled into view and tinted, shows as approved and on, and needs no Review |
| BLD-NEW-03 | P0 | BLD-NEW-02 saved | Close Spotify. Press Ctrl+Shift+P | Spotify starts, its window appears, and about 1.5 s later playback starts. The row says it ran and that some steps couldn't be checked |
| BLD-NEW-04 | P1 | BLD-NEW-02 saved | Open the saved file in a text editor | The JSON equals `examples/spotify-play.json` apart from name, description and hotkey. Each step's first action has an `origin`, and `wait_for_window` has none |
| BLD-NEW-05 | P1 | — | Build *Open an app* → Spotify with *Wait until it's ready* **off**, then *Play / Pause*. Save and run with Spotify closed | Saves. On a cold start, play may be lost because Spotify was not ready. This documents why the Wait step exists, not a defect |
| BLD-NEW-06 | P1 | An automation named *Music* exists | Create a new automation named *music!* (it slugs to `music.json`) and Save | Refused with the error **under Name** (*…already exists. Choose a different name.*). Nothing is written. The draft is kept. Naming it exactly *music* also shows a note under Name while typing |
| BLD-NEW-07 | P2 | — | Name the automation `   ` (spaces only), or `✓✓✓` | Spaces only: **Give it a name.** under Name. `✓✓✓`: saves as `automation.json`. A second such save is refused as already existing |
| BLD-NEW-08 | P2 | — | Name it with 300 characters and Save | A clear error (*Couldn't save: …*) in the banner, the draft kept, nothing approved. No crash |

## C. Every field kind

One case per `FieldKind` (`Core/Catalog/CatalogTypes.cs`). In each case, check that the error
appears **under that field** and that the step badge turns red.

| ID | Pri | Field kind (entry) | Steps | Expected |
|---|---|---|---|---|
| BLD-FLD-01 | P1 | App (*Open an app*) | Open the picker. Type "spo". Pick Spotify. Then pick an app shown as not installed | Three groups: *Popular apps*, *More on this PC*, *Not installed*. More apps appear shortly after it opens. An uninstalled app can be chosen but is marked as missing |
| BLD-FLD-01a | P0 | App | Compare the picker with the Start menu. Pick a desktop app that is not a popular one, save, press the hotkey | Desktop and Store apps are both listed, none twice. The approval box shows the program's location. The app opens |
| BLD-FLD-01b | P0 | App | Pick a Store app, such as Calculator. Save, press the hotkey | *Wait until it's ready* switches itself off. The app opens in front. It is not offered in *Open a file or folder in an app* or *Close an app* |
| BLD-FLD-01c | P0 | App | Browse to `cmd.exe`, to a program in Downloads, and to one on a mapped network drive | Each is refused with a reason, and nothing is selected |
| BLD-FLD-01d | P1 | App | Make hotkeys for Slack, Discord and Spotify. Let each app update itself, then press the hotkeys | They still open. If one does not, note its path before and after |
| BLD-FLD-01e | P0 | App | Copy a plan that opens a picked app to another PC, or another Windows account | It is refused, and the message says how to add the app |
| BLD-FLD-01f | P1 | App | Uninstall a picked app, press its hotkey, then open the hotkey for editing | The run fails and names the app. The form opens and marks the app as missing |
| BLD-FLD-01g | P1 | Action picker | Search for "type text", "volume", "spotify", then "oaa" and "xqz" | The first three find the actions you would expect first. Letters scattered through a name match nothing, except initials |
| BLD-FLD-02 | P1 | App that needs a process (*Switch to an app*) | Pick File Explorer, PowerShell, Teams or Outlook | Not selectable, or refused under the field: *…cannot tell which window belongs to…* |
| BLD-FLD-03 | P1 | Folder (*Open a folder*) | Browse to a folder inside your profile. Then type `D:\Data`. Then `C:\Users\<you>\..\Public`. Then a UNC path `\\server\share` | Browse starts inside the allowed root. The last three are each refused under the field. `D:\Data` offers *Let hotkeys use D:\Data…* if it exists. The other two say why they can't be allowed |
| BLD-FLD-04 | P1 | File (*Open a file*) | Pick a `.txt` in your profile, then a `.exe` or `.ps1` | `.txt` saves. `.exe` is refused **under the File field**, not as a banner |
| BLD-FLD-05 | P1 | Path (*Open a file or folder in an app*, VS Code) | Choose a project folder in your profile. Save. Run | VS Code opens that folder. A path outside the profile is refused under the field |
| BLD-FLD-06 | P1 | Url (*Open a website*) | Try `example.com`, `javascript:alert(1)`, `https://exa mple.com`, `HTTPS://EXAMPLE.COM`, `https://bücher.de` | The first three are refused under the field (**Enter a full web address…**). The last two save and open in the chosen browser |
| BLD-FLD-07 | P1 | Text (*Paste a snippet*) | Enter two lines, including leading spaces and an emoji. Save. Put the cursor in Notepad and run | Pasted exactly, with spaces, newlines and emoji intact. `${name}` in the text is refused under the field. Whitespace only is refused as required |
| BLD-FLD-08 | P1 | Seconds (*Wait*) | Use − and + and the arrow keys. Type `0`, `-1`, `1,5`, `31`, `abc`, `.5` | `.5` becomes `0.5`. The others are refused under the field with the 0.01–30 range. The stepper never goes outside 0.01–30 |
| BLD-FLD-09 | P1 | Choice (*Open a website* → Browser; *Show a notification* → Style) | Switch options with the mouse, then with ← → | The default is preselected (Your default browser / Information). The preview changes to match. A browser that is not installed shows a warning under the choice |
| BLD-FLD-10 | P1 | Bool (*Close an app* → Force; *Wait until it's ready*) | Toggle with the mouse and with Space | The preview changes (for example, `wait_for_window` disappears when *Wait until it's ready* is off) |
| BLD-FLD-11 | P1 | Composite (*Pick a project and open it*) | Folder = your projects folder, app = VS Code. Save. Run | The picker overlay lists the subfolders, and the one you pick opens in VS Code. It is one card in the builder and three lines in the preview |
| BLD-FLD-12 | P1 | *Ask me for text, then type it*, used twice in one automation | Add it twice with different questions. Save. Run in Notepad | Two prompts in order, each typing its own answer. No "declared more than once" error |
| BLD-FLD-13 | P2 | "If this step fails" | Set *Keep going* on a step that will fail (for example, *Switch to an app* on an app that is not running). Run | The run continues past that step. With *Stop*, the run ends there and the failure names the step |
| BLD-FLD-14 | P0 | Folder outside the profile | Type or browse to a folder on another drive. Choose *Let hotkeys use…*, then Cancel. Repeat and choose Allow. Save, press the hotkey | Cancel changes nothing. Allow clears the error, and the folder opens |
| BLD-FLD-15 | P0 | Folder outside the profile | Try `C:\`, `C:\Windows`, `C:\Program Files`, another account's folder, a network path, a mapped network drive, and a link to a folder | None can be allowed. Each says why |
| BLD-FLD-16 | P0 | Settings › *Folders hotkeys can use* | Add a whole second drive. Use it in a hotkey. Remove it and press the hotkey again | It works, then stops at once with a message. The list says the automation needs fixing |
| BLD-FLD-17 | P1 | Keys (*Press keys*) | Choose Ctrl and T. Then a key alone. Then Win+L, Ctrl+Alt+Delete, and the automation's own hotkey | The first two save. The last three are refused under the field |
| BLD-FLD-18 | P1 | *Press keys* Win+R, then *Type text* | Add both, in that order | The second step is refused and says which step opens the box |
| BLD-FLD-19 | P1 | Text (*Type text*) | Paste two lines into the field. Enter 1001 characters | The field keeps one line. Too much text is refused under it |
| BLD-FLD-20 | P1 | File (*Change wallpaper*) | Browse, then type the path of a `.txt` | Browse shows only pictures. The `.txt` is refused under the field |

## D. Add, remove and reorder

| ID | Pri | Steps | Expected |
|---|---|---|---|
| BLD-STEP-01 | P1 | Click **Add step**, then press Ctrl+Enter | Each adds a card at the end, scrolls it into view and opens its picker with search focused. Esc leaves the empty card in place |
| BLD-STEP-02 | P1 | Remove step 2 of 3 | The card collapses into a strip **Step 2 removed (…).** with **Undo**, and focus moves to Undo. Undo restores it in the same place with its values |
| BLD-STEP-03 | P1 | Remove a step, then add another | The Undo strip goes away after the next structural change |
| BLD-STEP-04 | P1 | Move a step with ↑ ↓, with Alt+Shift+↑/↓, and by dragging the handle | Order changes and the step numbers update. The preview ids renumber (`s1`, `s2`, …) in order. A screen reader announces the move (polite live region) |
| BLD-STEP-05 | P1 | Reorder *Open an app* below *Play / Pause* and Save | It saves, and the run order follows the new order |
| BLD-STEP-06 | P2 | Remove every step and Save | **Add at least one step.** appears under the Steps label, not in the banner. Nothing is saved |

## E. Limits

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-LIM-01 | P1 | Limit 10 (default) | Add steps up to 10 | At 10, **Add step** is disabled, with **You've reached the limit of 10 steps.** and a focusable **Change the limit in Settings** link. The counter reads "10 of 10" |
| BLD-LIM-02 | P1 | At the limit | Use the link. Set the limit to 12. Close the dialog | The builder re-reads the limit, Add step is enabled again and the counter reads "10 of 12" |
| BLD-LIM-03 | P0 | An automation with 12 steps saved under limit 12 | Lower the limit to 5. Press its hotkey. Then Edit it | It **still runs**. In the builder: an info banner (*…has 12 steps and your limit is now 5. It still runs…*), the counter "12 of 5" in Warning colour, Add step disabled, and editing, reordering and removing all work. Saving at 12 or fewer steps succeeds. Adding a 13th is impossible |
| BLD-LIM-04 | P1 | Limit 1 | New automation with one step. Save | Saves. Add step is disabled from the start |
| BLD-LIM-05 | P1 | Settings dialog | Type 0, then 51, then 999999, then text | Clamped on blur with **Choose a number from 1 to 50.** `settings.json` never holds an out-of-range value |
| BLD-LIM-06 | P1 | Limit 50, a hand-made plan with 67 *Pick a project* steps (201 actions) | Open it in the builder | The card that crosses 200 shows the card-level error and the banner names it. Save is refused |
| BLD-LIM-07 | P1 | Limit 10 | Add five **Wait** steps of 30 s | A banner says the waits total 150 seconds against the 120-second limit. Save is refused |

## F. Inline error placement

| ID | Pri | Steps | Expected |
|---|---|---|---|
| BLD-ERR-01 | P1 | New automation. Press Save straight away | Every missing field shows its own message under itself. Focus moves to the **first** one. The footer reads **N things to fix before saving. The first one is selected.** and is announced (assertive) |
| BLD-ERR-02 | P1 | Leave a field invalid without saving, then tab away | Its error appears only after it loses focus, then updates live as you type |
| BLD-ERR-03 | P1 | Cause a validator-only error (*Open a file* → `setup.exe`) | It appears under the File field. The UI never shows a raw JSON Pointer |
| BLD-ERR-04 | P1 | Cause an error the compiler cannot map to a field (an invalid Advanced step) | It appears on that card or in the banner. It is never dropped silently |
| BLD-ERR-05 | P2 | Fix every error | Badges return to normal, the banner disappears and the footer caption returns to normal |

## G. Hotkey

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-HK-01 | P0 | Another automation uses Ctrl+Shift+M | Set Ctrl+Shift+M in a new automation | The ChordField verdict appears in Danger. Save is refused with **Choose a different hotkey. …** under Hotkey |
| BLD-HK-02 | P0 | — | Try Ctrl+Alt+Shift+Esc (the panic key), Win+L, and a single key with no modifier | Each is refused as reserved or invalid. The panic key can never be bound |
| BLD-HK-03 | P0 | Editing an automation that uses Ctrl+Shift+P | Leave its hotkey unchanged and Save. Then set it to its own hotkey again | Its own hotkey is shown as **available**, and Save succeeds |
| BLD-HK-04 | P1 | — | Press a key the capture cannot map (a media key) | **That key can't be used in a hotkey. Try a letter, a number or F1–F12.** |
| BLD-HK-05 | P0 | Start capturing a hotkey (hotkeys suspended) | Switch to another window. Then click Back. Then press the panic key | Capture ends on focus loss and when leaving the view. The panic key works again as soon as capture ends |
| BLD-HK-06 | P1 | Editing an approved automation | Without saving, press its hotkey from another app | The **saved** version runs. The helper text says so |
| BLD-HK-07 | P0 | — | Set Ctrl+C, then V, X, Z, S and A, in the form and by clicking the keys in the list | Each shows an amber warning naming what is lost, and **Use Ctrl + Alt + …**, which sets a free combination. It can still be saved, and the form's approval box repeats the warning |
| BLD-HK-08 | P1 | A pasted plan that uses Ctrl+C | Press **Review** | The same warning shows above the plan. Long lines wrap, and nothing is cut off |

## H. Advanced steps

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-ADV-01 | P1 | `examples/media-play-pause.json` copied in and approved | Edit it | Every step is an Advanced card. The info banner reads *This automation was made outside the builder…*. Name, hotkey, reorder, remove and add all work |
| BLD-ADV-02 | P1 | Save BLD-ADV-01 unchanged | Compare the file before and after | Byte-identical apart from formatting. The approval stays valid and it still runs |
| BLD-ADV-03 | P1 | BLD-NEW-02 saved. Edit the JSON by hand to change `durationMs` to 2000, then approve it in the list | Edit it in the builder | Only the Wait step is an Advanced card. *Open an app* and *Play / Pause* are still forms |
| BLD-ADV-04 | P1 | An Advanced card | **Edit as JSON**. Enter invalid JSON, then `{"type":"wait","durationMs":"x"}`, then a valid `wait`. Apply each time | Errors appear under the box with a line hint. The valid one applies and the preview updates. Cancel restores. The warning line meets contrast (≥ 14 px bold, or Muted) |
| BLD-ADV-05 | P1 | BLD-ADV-03 state | Move the Advanced Wait card above *Open an app*. Then insert a new step at the top | Both save, with no duplicate-id error |
| BLD-ADV-06 | P1 | An Advanced card | Edit as JSON → `[null]` → Apply | An error on that card. The preview and errors keep updating, and the log has no `NullReferenceException` |
| BLD-ADV-07 | P0 | An Advanced card | Edit as JSON → a `launch_process` with `"path": "C:\\Windows\\System32\\cmd.exe"` → Apply → Save | Refused, because the validator still applies to Advanced JSON. Nothing is saved or approved |
| BLD-ADV-08 | P1 | A plan with `if`/`foreach`, approved | Edit it | Each `if`/`foreach` is a single Advanced card whose preview shows the nested lines |

## I. Save is approval, and only from the builder

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-APR-01 | P0 | — | Save a new automation from the builder | It runs on its hotkey straight away, with no Review prompt. The box that asks you to approve lists every step. The log reads *Created … in the builder; approved on save.* |
| BLD-APR-02 | P0 | — | Use **Advanced: have a plan as JSON? › Paste a plan…** to save a plan | Saved **pending**. It does not run until approved in the list (trust on first use is unchanged) |
| BLD-APR-03 | P0 | — | Copy a valid plan into the automations folder in Explorer (the folder watcher path). Then copy a builder-saved file under a new name | Both appear **pending** and do not run until approved, including the byte-identical copy |
| BLD-APR-04 | P0 | A pending (never approved) automation | Expand it and press Edit | Refused: *Review and approve this automation first…*. The builder does not open (see implementation note 1) |
| BLD-APR-05 | P0 | A builder-saved automation | Change it in a text editor | It shows as changed and stops running until it is approved again |
| BLD-APR-06 | P0 | Editing an approved automation in the builder | While the builder is open, change the file on disk in a text editor. Then Save in the builder | The builder's version is saved and approved, and the outside edit is overwritten. **Confirm with product** whether a warning about the outside change is wanted. Today there is none, and the outside version is only in history if the agent reloaded in between |
| BLD-APR-07 | P0 | — | `dotnet run --project src/Thirdkey.Cli -- list`, then `approve` | The CLI shows builder-saved files as approved and the others as pending. The CLI never approves without a prompt |

## J. Edit, version history and diff

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-EDIT-01 | P1 | BLD-NEW-02 saved | Edit it. Change the Wait to 2 s. Save | **Music saved. Version history has the previous version.** It runs with 2 s |
| BLD-EDIT-02 | P1 | BLD-EDIT-01 | Open History | Two versions, each saying in words what changed. Picking the old one says the wait goes back, and **Show the exact text** shows only `durationMs` and the origin's `seconds` value changing. Restoring the old version makes it pending again (the restore path, not the builder) |
| BLD-EDIT-03 | P1 | Edit mode | Make a change, then press Back, Esc, Cancel or the window close button | The **Discard your changes?** dialog. Keep editing is the default (Enter or Esc). Discard is an outline button. With no change, it leaves without asking |
| BLD-EDIT-04 | P1 | Edit mode, draft changed | Open the tray menu and choose Open | The window activates with the draft untouched |
| BLD-EDIT-05 | P1 | An automation that is switched **off** | Edit and Save | The caption says it stays off. It is still off afterwards and approved |
| BLD-EDIT-06 | P2 | Edit mode | Rename the automation and Save | The file name does not change, and the list shows the new name. No duplicate file |
| BLD-EDIT-07 | P1 | Edit mode | In Explorer, delete the file. Then Save | **…is no longer in the automations folder.** Nothing is created |

## K. Test run

| ID | Pri | Steps | Expected |
|---|---|---|---|
| BLD-RUN-01 | P0 | New, unsaved draft with no errors, choose **Test** | Every step is listed, with a warning that it is real and cannot be undone. Cancel has the focus and runs nothing. The hotkey does nothing afterwards |
| BLD-RUN-06 | P1 | Draft with an error, choose **Test** | *1 thing to fix before testing. It's selected.* Nothing runs |
| BLD-RUN-07 | P0 | Click into Notepad, open the app, build *Paste a snippet*, Test, Start | The app minimises, and the text lands in Notepad and never in the app. The small test window does not take the focus |
| BLD-RUN-08 | P0 | Draft with Wait 20 seconds, Test, Start. Press the panic key. Repeat with **Stop** | Both stop it within about 100 ms. *Test stopped.* No step is marked as failed |
| BLD-RUN-09 | P1 | Draft that opens an app that is not installed as step 2, Test, Start | The test window names step 2. Back in the form, step 2 shows why, until something is edited |
| BLD-RUN-10 | P1 | Finish a test and answer Yes, then save | The footer says *Tested.* The list row does not say *Not tested* |
| BLD-RUN-11 | P1 | Answer No, or edit anything after a Yes, then save | The approval box says it is not tested, and the row says *Not tested* |
| BLD-RUN-12 | P0 | Edit an Advanced step's JSON, then Test | Refused: it has to be saved first |
| BLD-RUN-13 | P0 | Open an automation for editing, change its file in a text editor, then Test | Refused: it was changed outside the builder |
| BLD-RUN-14 | P1 | Another app holds Ctrl+Alt+Shift+Esc | The test window says to use Stop |
| BLD-RUN-15 | P1 | During a test, choose Dashboard in the tray menu | The form is greyed out and the window cannot be closed until the test ends |
| BLD-RUN-20 | P0 | New draft that opens an app picked just now from *More on this PC*. Test, Start. Then cancel without saving | The box before the test shows where the program is. It opens. After cancelling, a plan file naming that app is still refused |
| BLD-RUN-02 | P1 | Saved automation, Test run from the list | Each step is listed with how it went. The run stops at a failing step, and **Copy details** copies the full transcript |
| BLD-RUN-03 | P0 | During a test run of BLD-NEW-02, press the panic key (Ctrl+Alt+Shift+Esc) while the Wait step runs | The run stops within about 100 ms. No further step runs. The result reads stopped |
| BLD-RUN-04 | P0 | Start a hotkey capture, then try to start a test run | The run is impossible while hotkeys are suspended |
| BLD-RUN-05 | P0 | Save an automation with *Close an app* (Notepad) and run it | The per-run confirmation overlay still appears. Approval on save does not skip it |
| BLD-RUN-16 | P0 | An automation that opens an app you do not have. Press its hotkey while typing in another app | A message in the corner names the step and the reason, with **Fix it** and **Dismiss**. Typing is not interrupted, and clicking **Dismiss** does not take focus. It goes after about 12 seconds, but not while the pointer is on it |
| BLD-RUN-17 | P1 | BLD-RUN-16, with the dashboard open, then closed | The open list says **Didn't finish** at once. **Fix it** opens the automation in the form with the reason at the top. With unsaved changes in another automation, it asks first |
| BLD-RUN-18 | P1 | Cancel a picker or a question, decline to close an app, or press the panic key | No failure message: you chose to stop it |
| BLD-RUN-19 | P2 | Press a second hotkey while one is still running | A message says the last hotkey is still running and how to stop it |
| BLD-RUN-21 | P0 | Automations that paste a snippet, type text, and press a key | Click into Windows Terminal, PowerShell, Command Prompt and a WSL window in turn, and press each hotkey | Nothing appears in the terminal. A message says why. The same hotkeys still work in Notepad |
| BLD-RUN-23 | P0 | The automations from BLD-RUN-21 | Press Win+R and then each hotkey. Repeat with Start open, with search open (Win+S), and with *Run new task* in Task Manager. Repeat Win+R with the modern Run dialog on (Settings › System › Advanced) | Nothing appears in the box. A message says why. Record what happens with the modern Run dialog, and its program name in Task Manager |
| BLD-RUN-24 | P0 | A pasted plan that presses Win+R, then types text, then presses Enter | Approve it and press its hotkey, with the classic Run box and with the modern one | The box opens and stays empty. A message says the hotkey can't type after opening it |
| BLD-RUN-25 | P0 | The automations from BLD-RUN-21, plus a pasted plan that presses Alt+D, then Ctrl+C | In File Explorer, press each hotkey with the cursor in the address bar, then while renaming a file, then in the folder search box | In the address bar, nothing is typed or pasted and Enter does nothing. A message says why. Alt+D and Ctrl+C still copy the folder path. Renaming and searching work as usual |
| BLD-RUN-22 | P1 | One automation that failed, one that worked, one that has never run | Press **Repair** on each | The failed one says which step failed and why, and **Go to step** opens the form at that step. The one that worked lists the steps that couldn't be checked. The one that has never run offers a test run |
| BLD-RUN-26 | P0 | *Type text*, *Press keys* Ctrl+A and *Paste a snippet*, each on a hotkey with Ctrl+Alt+Shift | In Notepad, press each hotkey and let go at once. Repeat holding it for one second, then for five | The first two arrive as written. The last sends nothing, and a message says to let go. No key stays stuck |
| BLD-RUN-27 | P1 | *Move an app's window*, for each position | Run each with the window normal, maximized and minimized. Repeat for *Main screen* and *Second screen*, with two screens and with one | The window lands where it says. With one screen it stays there. Note any gap at the edges |
| BLD-RUN-28 | P1 | *Open a website* with *Your default browser* | Run it, change the default browser in Windows, run it again | It opens in the default browser each time |
| BLD-RUN-29 | P1 | *Change wallpaper* and *Next wallpaper* | Run the first. Run the second with a picture background, then with a slideshow, on one and two screens | The picture changes. *Next wallpaper* says the background isn't a slideshow, then moves it on |
| BLD-RUN-30 | P1 | *Lock the PC*, as the last step and then followed by another step | Press the hotkey, then sign back in | The PC locks and apps are still running. Record what happens to the step after it |
| BLD-RUN-31 | P1 | Any automation | Choose **Duplicate**. Leave without saving. Duplicate again, set a hotkey and save | Leaving adds nothing. The copy has the same steps, its own name and hotkey, and the original is unchanged |
| BLD-RUN-32 | P1 | *Start from an example*, from the empty list and from a new automation | Open each one, set a hotkey, fill in what is missing and run it | Each opens with an empty hotkey and does what its description says |

## L. Keyboard only

| ID | Pri | Steps | Expected |
|---|---|---|---|
| BLD-KB-01 | P1 | Build and save BLD-NEW-02 with no mouse | It is possible from Ctrl+N to saved. ↑ ↓ ✕ come last in the tab order on each card. Focus is always visible (Accent border) |
| BLD-KB-02 | P1 | In a SearchDropdown, press Enter, Space, F4 and Alt+↓ to open it, arrow keys to move, Enter to pick and Esc to close | Esc closes only the popup and never leaves the builder |
| BLD-KB-03 | P1 | Press Ctrl+S with errors, and then with no errors | The same behaviour as the Save button |
| BLD-KB-04 | P2 | While capturing a hotkey, press Tab, Ctrl+S and Esc | Tab and Ctrl+S are captured. Esc stops listening and does not leave the builder |

## M. Accessibility and contrast

| ID | Pri | Steps | Expected |
|---|---|---|---|
| BLD-A11Y-01 | P1 | Inspect the builder with Accessibility Insights or Inspect.exe | Step cards are "Step i of n: …", pickers are ComboBox with expand/collapse, and fields are LabeledBy their label |
| BLD-A11Y-02 | P1 | Use Narrator: add a step, cause an error, run a test | The footer's assertive and polite live regions are announced. Reorder is announced. The error text is read with its field |
| BLD-A11Y-03 | P1 | Measure contrast with Colour Contrast Analyser | Input borders on cards are at least 3:1 (Faint on Raised, 3.8:1). Muted text is at least 4.5:1. Error text never sits on `Selection` below 12 px. The Advanced warning is not Faint at under 14 px |
| BLD-A11Y-04 | P2 | Measure hit targets | All at least 24 px high, including the text-link buttons (padding 4,6) |
| BLD-A11Y-05 | P2 | Turn off Windows animation effects (Settings › Accessibility › Visual effects) | Nothing loops or pulses, and the running-step highlight is a static border |
| BLD-A11Y-06 | P2 | Set Windows text scaling to 150% and resize to below 820 px | The preview moves below the form. Nothing is clipped |

## N. Upgrade path

| ID | Pri | Preconditions | Steps | Expected |
|---|---|---|---|---|
| BLD-UPG-01 | P0 | The previous release installed, with 3+ approved automations (one off, one with history) | Publish this build over it into the same folder, then start the agent | Every previously approved automation is still approved and runs on its hotkey. Disabled ones stay off. History is intact. No re-approval is asked for |
| BLD-UPG-02 | P0 | BLD-UPG-01 | Edit a V1 automation in the builder and Save | It opens as Advanced cards, saves approved, and still runs. The diff in history shows no change to the actions |
| BLD-UPG-03 | P0 | Agent stopped | Make `settings.json` empty, then `{ not json`, then `{"maxSteps": 0}`, then `{"maxSteps": 999}`, then a folder named `settings.json`. Start the agent each time | The agent always starts and the limit is 10, with one log line explaining why. Hotkeys work |
| BLD-UPG-04 | P1 | `settings.json` locked by another process (`$f=[IO.File]::Open($path,'Open','ReadWrite','None')`) | Open the builder, then change the limit | The builder opens with limit 10. Changing the limit shows *Could not save settings: …*. No crash |
| BLD-UPG-05 | P2 | `settings.json` contains `{"maxSteps": 7, "theme": "dark"}` | Change the limit to 8 | The limit is 8 and `theme` is still in the file |
| BLD-UPG-06 | P1 | Publish only the Agent, not the Cli (the mistake CLAUDE.md warns about) | Run `Thirdkey.Cli list` | Documents the failure (`MissingMethodException`). Release notes must say to publish both |

---

## Exit criteria

- Every P0 passes. Any P1 failure has a ticket with an owner and a decision.
- BLD-ADV-05, BLD-ADV-06 and BLD-LIM-07 pass by hand, as they do in the automated tests.
- The CI checks are green: `dotnet build`, `dotnet test`, the three `tools/schema-checks`
  scripts, and `validate`/`explain` on `examples/spotify-play.json`.
- A human peer review of the builder diff has been done, with the same bar as for any other code.
