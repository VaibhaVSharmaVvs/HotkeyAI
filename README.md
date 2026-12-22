<img src="assets/thirdkey.png" width="96" align="right" alt="Thirdkey">

# Thirdkey

Press a hotkey, and Windows does a small job for you. Build it in a form: pick a hotkey, add steps
such as "Open Spotify" and "Play", then save. No scripting.

Windows only, and still in development: there is no installer yet, so you build it from source.

Thirdkey was called Hotkey AI. To upgrade, quit the old app from its tray menu, then install and
start this one. Your hotkeys, approvals and start-at-login setting come with you.

- **[PLAN.md](PLAN.md)**: what is being built next, and the safety controls
- **[docs/decisions.md](docs/decisions.md)**: why it works the way it does
- **[CLAUDE.md](CLAUDE.md)**: how to work in this repository and write automations by hand

## Status

| | |
|---|---|
| ✅ | The engine: 29 actions, checks that each step worked, and all the safety controls |
| ✅ | The form: hotkey, steps, live preview, save with approval, and editing (on `feature/action-builder`) |
| ✅ | Version history with compare and restore, test runs, start at login |
| ✅ | A command line: `validate`, `explain`, `schema`, `apps`, `run`, `list`, `approve`, `autostart` |
| ✅ | Delete with undo, a warning before taking a common shortcut, and a message when a hotkey fails |
| ✅ | Open any app installed on this PC, picked from a list or with Browse |
| ✅ | Test a workflow once before saving it |
| ⬜ | Describe a hotkey in text and let AI fill in the form, with your own API key |
| ⬜ | An installer and a public release |

Under the form, each hotkey is a JSON file you can read, version and restore. You can also write
one by hand.

Author, inspect and run automations:

```powershell
dotnet run --project src/Thirdkey.Cli -- explain  examples/project-launcher.json
dotnet run --project src/Thirdkey.Cli -- validate examples/project-launcher.json --json
dotnet run --project src/Thirdkey.Cli -- apps                    # what resolves here
dotnet run --project src/Thirdkey.Cli -- run examples/project-launcher.json --dry-run
dotnet run --project src/Thirdkey.Cli -- run examples/project-launcher.json --ui
```

Then install the agent, which is what makes hotkeys live. It is a windowed process, so anything
console-shaped is a CLI verb:

```powershell
dotnet publish src/Thirdkey.Agent -c Release -o "$env:LOCALAPPDATA\Thirdkey\app"
dotnet publish src/Thirdkey.Cli   -c Release -o "$env:LOCALAPPDATA\Thirdkey\app"

$app = "$env:LOCALAPPDATA\Thirdkey\app"
& "$app\thirdkey.exe" list              # state of every automation
& "$app\thirdkey.exe" approve            # read each plan, then approve
& "$app\thirdkey.exe" autostart on       # start at login
& "$app\thirdkey-agent.exe"              # register hotkeys and listen
```

The agent appears in the notification area. Windows 11 hides new tray icons behind the chevron —
drag it onto the taskbar to pin it. Left-click opens the dashboard; right-click gives the menu.

Nothing runs until you have approved it. Saving in the form asks for approval. A file that arrives
any other way, or is changed outside the app, does nothing until you review it. Switching an
automation off is separate and does not withdraw approval.

## How it works

```
hotkey pressed
      ↓
  validated plan  ──►  executor  ──►  observer: did the postcondition hold?
      ↑                                     │
  built in the form,                         ├─ yes → done
  or written by hand                         └─ no  → failure report → repair
```

Three ideas carry the design:

1. **The planner and the executor are separate.** A plan is data, so it can be validated,
   previewed, diffed, and rolled back. Generating a script instead would make all four
   impossible.
2. **There is an execution hierarchy.** Native API → app CLI → UI Automation → synthetic
   input. `launch_process("Code.exe", path)` beats twelve simulated UI steps, and play/pause is
   a media-key press the shell routes to whoever owns playback — no window to find at all.
3. **AI is optional, and never runs anything.** When it is added, it will fill in the form once.
   Pressing the hotkey never calls it.

## Getting started

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) (`winget install
Microsoft.DotNet.SDK.10`) and, for the schema checks, Python with `jsonschema`.

```powershell
python tools/schema-checks/check_schema.py schema/thirdkey-dsl-v1.schema.json
python tools/schema-checks/validate_examples.py .
```

## A plan

```json
{
  "schemaVersion": 1,
  "name": "Project Launcher",
  "trigger": { "type": "hotkey", "keys": ["CTRL", "ALT", "P"] },
  "variables": [
    { "name": "candidates", "type": "pathList" },
    { "name": "selected", "type": "path" }
  ],
  "actions": [
    { "id": "s1", "type": "list_directories", "path": "…\\Projects", "into": "candidates" },
    { "id": "s2", "type": "show_picker", "source": "candidates", "into": "selected" },
    { "id": "s3", "type": "launch_process", "app": "vscode", "argv": ["${selected}"],
      "expect": { "type": "window_exists",
                  "selector": { "processName": "Code", "titleContains": "${selected.name}" } } }
  ]
}
```

Full examples in [`examples/`](examples/).

## Use one hotkey manager

Thirdkey expects to be the only global hotkey manager running. Windows hands a combination to
whichever application asks for it first and tells the loser nothing useful, so a second manager —
AutoHotkey, a vendor utility, a gaming overlay — produces shortcuts that silently stop working,
on either side, with no way to tell which app is holding what.

If you already run AutoHotkey for this, the answer is to retire the scripts that collide rather
than to run both. Not knowing AutoHotkey is the reason this exists.

## A note on antivirus

This app registers global hotkeys, synthesises keyboard input, and spawns processes — which is
also what a keylogger does. Expect Defender or any EDR to flag it. That's a correct signal about
the *capability*, not a false positive to dismiss, and it's a reason to read the [safety controls](PLAN.md#safety-controls)
before trusting an automation you didn't author.
