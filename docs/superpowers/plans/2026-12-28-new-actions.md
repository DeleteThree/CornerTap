# New actions Implementation Plan

**Lead:** run after `2026-12-28-flexible-layout.md`. STOP after Task 1 until the user has tried the trial build.

## Header

**Goal:** five action types (Open, Type text, Steps, Toggle, Popup) for every gesture.

**Spec:** `docs/superpowers/specs/2026-12-27-new-actions-design.md`. Read the sections your task names.

**Files:** `CornerTap.cs` (app and tests), `README.md`, `docs/settings.png`. Branch `new-actions`. Find code by name.

**Conventions:**
- C# 5 only: no `$""`, `?.`, `=>` members or `out var`. One file, no new dependencies.
- Layout containers only. Wrapping text uses `WrapLabel`. `Clipped.Find(control)` must stay empty (see `CheckClipped`).
- Tests are `Expect(s, what, got, want)` run by `--check`. They never open anything or send real input.
- Never delay the mouse hook. Never use the clipboard. Never run anything while loading or editing.
- Commit each task (not the trial). No push. End messages with `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`.

**Build and test** ("header's" commands; PowerShell, repo root):
```
cmd /c .\build.cmd nopause
Start-Process .\CornerTap.exe -ArgumentList --check -Wait
Select-String -Path check.txt -Pattern '^FAIL|ALL PASSED|FAILED$'
```

**Shared data shape (Task 2 makes it):**
- `enum DeedType { Key, Open, Text, Steps, Toggle, Popup, Pause }`; `enum Place { Gesture, Choice, Step }` (Choice = toggle side or popup choice).
- `class Deed { DeedType Type; string Value = "", Args = "", Name = ""; bool Enter; int Wait; List<Deed> Kids; }` with deep `Clone()`, `static Deed Key(string keys)`, `string Label()` (short label), `string Details()` (full text for tooltips).
- `Zone.Act` becomes `SortedDictionary<string, Deed>`.
- Allowed: Gesture: all but Pause. Choice: Key, Open, Text, Steps. Step: Key, Open, Text, Pause. Max 20 steps, 12 choices, Pause 50 to 60000 ms.

## Task 1: Trial build for popup focus and opening in front (then STOP)

Spec: "Early hands-on tests", "Popup", "Open". Commit nothing; leave `CornerTap.cs` alone.

**Make:** copy `CornerTap.cs` to `trial/Trial.cs` and hack the copy. In `App.Act`, intercept marker keys:
- `F13`: show the trial popup where the gesture was made, with two choices. A pick closes it, then types "trial ok é 😀" with `SendInput` Unicode into the window that was in front.
- `F14`: from a background STA thread, `Process.Start` Notepad with `UseShellExecute`. `F15`: the same for `https://example.com`. `F16`: nothing.

**Popup class `ActionPopup`** (write it so Task 4 can copy it): borderless topmost tool window, `ShowWithoutActivation`, `CreateParams` adds `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`, `WM_MOUSEACTIVATE` returns `MA_NOACTIVATE`, kept fully on the gesture's screen. While open: touches starting on the pad trigger nothing and the hook blocks nothing new (the opening gesture's `ClickGate` block stays). The touch in progress is used up. Close on an outside button down (seen in the hook, posted with `BeginInvoke`, click passes through), Esc (`RegisterHotKey` only while open), or a front window change.

**`trial/CornerTap.ini`** (version 4 format, one Everywhere profile), four corner zones, one finger:
- bottom left: `1-tap=F13`, `1-hold=F13`
- bottom right: `1-tap=F13`, `1-double=F16` (this makes the tap delayed)
- top left: `1-tap=F14`, `1-hold=F14`
- top right: `1-tap=F15`, `1-hold=F15`

Build with the `csc` line from `build.cmd` into `trial/CornerTapTrial.exe`. Do not start it. Do not run it with `--check`.

**Report** the exe path and these steps, then stop.
1. Exit CornerTap, then run `trial\CornerTapTrial.exe`.
2. With a text box in Firefox, then in an Office app: open the popup by tap (bottom left), delayed tap (bottom right) and hold (bottom left). Pick by tap and by press-click. Text must land in the box, no zone may fire, and lifting the held finger must not close it. Try Esc and an outside click.
3. Open Notepad and the website by tap and by hold. Each must come to the front.
4. Exit the trial and start CornerTap again.

**Lead:** wait for the user. If a test fails, do not continue without their decision. A fix for windows opening behind goes into the trial, then Task 3. Keep `trial/Trial.cs` for Tasks 3 and 4.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 2: Action model and settings file version 5

Spec: "What can go where", "Settings file".

**Change:** add the header's types; change `Zone.Act`, `Zone.Clone` (deep), `Config.Load/Text/Save`, `SetAct`, `Starter`, and every reader of `Act` (`PadView` paint and tooltip, `Rows`, `Gesture`, `ActionDialog` incl. `Notes`, `App.Act`, `Hook` users, test helpers `Full`, `Run`, `Seq`, `Acting`, `--shot`). Until later tasks, non-Key deeds do nothing when run, show `Label()`, and Edit on them does nothing.

**File format:** a plain value is a key. Otherwise `open:target`, `text:escaped`, `steps`, `toggle`, `popup`, and in steps `wait:ms`. Extra lines: `<path>.args`, `<path>.name`, `<path>.enter=1`, children `<path>.N`, where path is `id` or `id.N` or `id.N.M`.

```
4-tap=toggle
4-tap.1=steps
4-tap.1.2=wait:500
1-hold=popup
1-hold.1=text:Thanks!\nPat
1-hold.1.name=Thanks
```

- `text:` and `name` escape `\n`, `\\`, and `\s` for a space at either end. `open:` and `args` are stored as they are.
- Line order does not matter. Children sort by number; gaps close on save.
- Drop: unparsable keys, empty open or text, out-of-range pause, type not allowed in that place, children past the limits, empty steps or popup, toggle without two valid sides (use the first two valid). The rest loads.
- Write `version=5`. Before the first such save copy the old file: version 4 to `CornerTap.v4.ini`, 3 to `.v3.ini`, none or 2 to `.v2.ini`.
- `Label()`: a Key shows as `KeySender.Show`; else `Open: notepad` (file name without folder or extension; a web address as is), `Type: Thanks! Pat` (new lines as spaces), `3 steps`, `Toggle: 3 steps / <`, `Popup: 5 choices`. `Details()` includes the full Open target and arguments and every child.

**Tests** (new `CheckDeeds`; update `CheckFiles`): a version 4 sample gives the same `KeySender.Describe` output, also after saving, and `.v4.ini` equals it; a toggle with steps and a popup with 11 choices (new lines, backslashes, edge spaces, an emoji, the text "version=4", `name`, `enter`) survive save and reload; broken children, a one-sided toggle and misplaced types are dropped while the rest loads; v3 and v2 backups as before; `Label()` for each type; a clone is deep.

**Commands:** header's.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 3: Run Open, Type text, Steps and Toggle

Spec: "Running actions", "With the round 3 gestures", "Open", "Type text", "Toggle".

**Change:**
- `KeySender`: send Unicode text (`KEYEVENTF_UNICODE`, vk 0, one down and up per UTF-16 unit, `Tag` set). A new line is Shift+Enter; `Enter` adds one real Enter. Send in chunks of about 32 characters, each one `SendInput` call, never splitting a surrogate pair or a key press. Keep a pure builder so tests can describe the input.
- New `class Runner` with injected delegates: front window, send keys (with point), send text chunk, open(target, args) returning success, sleep. `Start(deed, window, point)` runs on one background thread; while busy, further starts are ignored (return false). `Stop()` cancels the remaining steps. Keep the execution method callable synchronously for tests.
- About 30 ms between steps. Check the front window before each step and between text chunks; if changed, stop. After an Open step, the next key or text step adopts the window then in front.
- Open: expand environment variables in target and args, `UseShellExecute`. On failure show a tray notification naming the target and stop. If the trial needed a bring-to-front fix (ask the lead; see `trial/Trial.cs`), apply it.
- `App.Act`: a gesture's plain Key is sent at once as today, never dropped. Everything else goes to the Runner with `Front.Window` taken now. Clicks inside Steps or Toggle land at the gesture's point (pointer put back). Keep the pointer and `gate` handling for hold and swipe.
- Toggle: a `Dictionary<Deed, int>` keyed by object, so it is per gesture per zone and resets on save and restart. It flips when the action is accepted, even if later stopped; not when ignored because busy.
- `Stop()` on unchecking Enabled, save and exit. The live line shows `Label()` and runs nothing.

**Tests** (new `CheckRunner`, fake window, sender, opener and sleep): text input for accents, an emoji, a new line and the final Enter; step order; a window switch stops the rest; after Open the new window is accepted and checked from then; a second start while busy does nothing; failed Open stops; `Stop()` stops; toggle alternates, two gestures stay separate, a cloned config starts at First; through `Sequencer`, a delayed tap runs a toggle once.

**Commands:** header's.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 4: Popup

Spec: "Popup", "With the round 3 gestures".

**Change:** copy `ActionPopup` and its hook, hotkey and close handling from `trial/Trial.cs`. Then:
- A `WrapLabel` row per choice (`Name`, else `Label()`), hover highlight, scrolls if too tall. Opens at the gesture's point, fully on that screen.
- Before opening, any held clicks are already sent (check each `Sequencer` path to `Run`), and every touch on the pad is used up (a `Recognizer` method such as `UseUp()` so `Finish`, hold and pointer blocking give nothing until all fingers lift).
- While open: no zone actions or blocking, except the opening gesture's block. A touch starting while open never triggers, even if the popup closes before its lift. Lifting the held finger does not close it; sliding it does not pick.
- Close on: pick, outside button down (click still reaches its target), Esc (hotkey registered only while open), front window change (checked by timer), Enabled unchecked, save, exit.
- Pick: close first, then hand the choice to `Runner` with the window that was in front at opening. For a mouse click choice, move the pointer back to the gesture's point first.
- A popup while the Runner is busy is ignored, as other non-key actions are.

**Tests** (new `CheckPopup`, no visible window or real input): a touch in progress when it opens gives no gesture and no hold; a touch started while open gives nothing after closing; held clicks are sent before `Run`; a pick runs with the opening window; off-screen popup with 12 long choices stays within a given screen rectangle and `Clipped.Find` gives nothing. Keep placement and state logic pure so this is possible.

**Commands:** header's.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 5: Editor, layout checks, README

Spec: "Gesture dialog", "Editor fields", "Where \"...\" is still allowed", "Security and privacy", "README update".

**Change `ActionDialog`:** `Result` becomes a `Deed`; add an "Action" dropdown with a panel per type. A nested mode (no Fingers or Gesture, titled e.g. "Popup choice 2", "Step 3", "Toggle: First") takes a `Place` that limits the types. Edit a clone, so Cancel discards nested edits too. Entries survive switching type, Fingers or Gesture. OK waits until complete.
- Key: today's key box and common actions.
- Open: target box, "File..." and "Folder..." buttons, "Program arguments (optional)". On OK strip surrounding quotes and add `https://` to `www.`. Do not check it exists.
- Type text: multiline box, "Press Enter at the end", note "Saved as plain text. Don't store passwords here." Tabs become spaces, also when pasted.
- Steps: list with Add, Edit, Remove, Up, Down (max 20). Pause entered in seconds (0.05 to 60). Suggest a pause when a key or text step directly follows Open.
- Toggle: rows "First" and "Then", each with Edit.
- Popup: list with the same five buttons (max 12); each choice has "Name in menu".

**Also:** `Rows` shows `Label()` (cut past 120 characters), tooltip `Details()`; Edit works for every type.

**Tests:** extend `CheckClipped` with every type in the Settings list and each dialog mode, including a long path without spaces and a long name, at the existing sizes and scales. Test the pure parts: tidying the Open target, tab replacement, completeness per type, the pause suggestion.

**README:** "What it does": new actions with the spec's examples. "Known limits": no typing into administrator windows; toggles can get out of step; steps stop when the window changes (so does a step such as Alt+Tab); slow programs need a longer pause; a new line is Shift+Enter; older versions drop new actions on save. "Privacy": saved text is plain text in the ini, its backups and `check.txt`, so no passwords; don't use an ini from someone you don't trust.

**Screenshot (allowed, for `docs/settings.png`):** with no `CornerTap.ini` in the repo root, add sample actions of the new types in the `--shot` branch only, run `Start-Process .\CornerTap.exe -ArgumentList --shot -Wait`, read `shot1.png` and `shot2.png` once, copy `shot1.png` to `docs/settings.png`, delete both.

**Commands:** header's, then `--shot`.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## After this plan (lead)

Delete `trial/`. Ask the user to try new line and emoji in a chat app and Notepad, the YouTube toggle, Esc and outside clicks, both windows at 100% and 150%. If a very fast pick is ignored, end the opening block once it has caught the opening gesture's clicks.
