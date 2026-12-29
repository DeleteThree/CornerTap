## Header

Goal: give the action editor, message boxes, app picker and runtime popup menu the dark look, then update the docs. Run after the main-window plan (`2026-12-29-ui-redesign-main-window.md`, same folder). Spec: `C:\ClaudeCode\CornerTap\docs\superpowers\specs\2026-12-29-ui-redesign-design.md`.

Code: one file, `C:\ClaudeCode\CornerTap\CornerTap.cs`. Line numbers below are from commit f605e04, before the main-window plan; Grep by name. Code map (same commit): `E:\llm\agent-runs\20261229-150617-qwen4.md`.

Already there from the main-window plan: `static class Theme` (colour properties that fall back to system colours in high contrast; `Apply(Control)`, `DarkTitle(Form)`, `DarkScroll(Control)`, `Menu(ContextMenuStrip)`; Tag "accent" marks the primary button) and `class DarkCombo : ComboBox` (`ConfirmOnly` false by default). Read their signatures before use.

Global constraints:
- C# 5 only (no `$""`, no `?.`, `delegate(...)` as the file does), .NET 4 WinForms/System.Drawing, no libraries, CRLF, dense style.
- Colours only: do not change what any dialog does, its fields, limits, notes or control names.
- Windows file/folder pickers and the tray menu stay as they are. A refused dark-mode call keeps the native look and never fails.
- A copy of CornerTap may be running from `%LOCALAPPDATA%\CornerTap`: do not stop it or touch that folder.

Build: `./build.cmd nopause` (or csc with the flags in build.cmd; from Git Bash set `MSYS_NO_PATHCONV=1`). Test: `./CornerTap.exe --check`, wait for exit, exit code 0 = pass; read only the tail / FAILED lines of `check.txt`. In PowerShell use `Start-Process -Wait -PassThru`.

Git: branch `ui-redesign`, commit after the task, message ends `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. No push, no merge. Never commit `Capture.JPG`, shot or check files.

## Task 1: Dark action editor

`ActionDialog` (1226-1535: `Build` 1284-1345, `PanelFor` 1347-1423, `Grow` 1481, `Zoom` 1496, `DrawGesture` 1525), `KeyBox` (1155-1172, white background at 1157), `DeedList` (1175-1223).

- `Theme.Apply` and `DarkTitle` on the dialog, including nested ones and panels built later when the type changes. `DarkScroll` on the middle area, lists and multiline text.
- Combos become `DarkCombo` (not ConfirmOnly). The gesture combo keeps its greyed items (`Theme.Greyed`, no SystemColors).
- Style TextBox, ListBox, CheckBox, NumericUpDown and buttons; OK is accent. Disabled OK must still look disabled with readable text.
- The blocked-gesture note: warning triangle and `Theme.Text`, not orange (1304).
- Move the Fingers and Gesture row (`toprow`, 1290-1307) with its note and blocked row to the bottom of the middle area under a caption "Use for". Action type comes first. Tab order follows the visual order. Nested editors have no such row.
- Opening from a row on a chosen type already works (`StartAt`); do not change it.

Tests: `CheckEditor` (3667), `CheckBlocked` (3228) and `CheckWindows` dialog loops (3557-3583) must pass. Add to `CheckEditor`: the "Use for" controls sit below the `type` control; `StartAt` with another type selects it, with the same type keeps the filled fields.

Screenshot once, because colours cannot be asserted: `./CornerTap.exe --shot`, look at `shot2.png`.

Commands: build, `--check`, `--shot`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Dark message boxes

Add `static class Msg { static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) }` with a dark Form: wrapped text, DPI scaling, centred on owner (on screen if none, then shown in the taskbar), OK / OKCancel / YesNo / YesNoCancel as needed. Keep each call site's default button, Esc and close-box result, and its icon meaning (warning = drawn triangle). Text must be selectable or copyable with Ctrl+C. Long error text wraps and never runs off screen.

Replace every `MessageBox.Show` (Grep; at f605e04: 1449, 1962, 1987, 2128, 2135, 2252, 3757, 3767). If `Msg` itself throws, fall back to `MessageBox.Show`. Leave `ThreadExceptionDialog` (3761) alone.

Tests (new `CheckMsg`, never shown modally; factor out an internal form builder): for each button set the form has those buttons, the accept and cancel results match MessageBox, and `Clipped.Find` is empty with a 400-character message at 100/125/150% (same `Unshown`/zoom pattern as `CheckWindows`).

Commands: build, `--check`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: App picker and runtime popup menu

- App picker: `PickApp` (2112-2123) is a ContextMenuStrip; pass it through `Theme.Menu`. Same items and behaviour. Do not touch the tray menu (2217).
- `ActionPopup` (1658-1719): change colours only (the SystemColors at 1669-1684 become `Theme` colours; hover uses Accent with OnAccent). Do not change `ShowWithoutActivation`, `CreateParams`, `WndProc`, sizing or placement: the popup must still never take focus. `DarkScroll` on its scrolling panel only if it needs no focus or activation.

Tests: `CheckPopup` (3318) must pass unchanged. Add to it: the popup background is `Theme.Panel` (or the system colour in high contrast).

Commands: build, `--check`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: README and picture

- `C:\ClaudeCode\CornerTap\README.md`: update every passage that describes tabs, Add/Edit/Remove gesture, New/Copy/Delete profile buttons or the old layout (Grep for them). Describe the sidebar, Profile settings, picture and zone bar, rows and drop-downs, More gestures, Tuning & log, and the picture's keys (PageUp/PageDown, arrows, Shift+arrows). Plain short sentences.
- `C:\ClaudeCode\CornerTap\docs\settings.png`: a new picture of the main window from made-up data. Do not use the repo's `CornerTap*.ini` or the installed settings. Build, copy `CornerTap.exe` into a new empty folder in your scratch directory with a small sample `CornerTap.ini` (an Everywhere profile and one app profile, two zones, a few actions; format as `Config.Save`, 181-400), run `--shot` there, copy `shot1.png` over `docs\settings.png`. A screenshot is needed because the picture is the deliverable. Look at it once.

Tests: none new.

Commands: build, `--check`. Commit (README and png; code only if a fix was needed).

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
