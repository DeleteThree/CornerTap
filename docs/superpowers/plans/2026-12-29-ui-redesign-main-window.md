## Header

Goal: redesign CornerTap's main window (dark, sidebar, trackpad picture, gesture rows with drop-downs). Spec: `C:\ClaudeCode\CornerTap\docs\superpowers\specs\2026-12-29-ui-redesign-design.md` (read the parts your task touches). The action editor and pickers come in the editor plan.

Code: one file, `C:\ClaudeCode\CornerTap\CornerTap.cs`. Line numbers below are from commit f605e04; they shift, so Grep by name. Code map: `E:\llm\agent-runs\20261229-150617-qwen4.md`.

Global constraints:
- C# 5 only (no `$""`, no `?.`, `delegate(...)` as the file does), .NET 4 WinForms/System.Drawing, no libraries, CRLF, dense style.
- Do not change recognition, settings file format, gestures, actions or the tray menu. No light theme.
- Keep a control's name where it keeps its job (`--check` finds controls by name). Keep every non-layout test.
- Colours only from `Theme` (Task 1). Sizes scale by DPI (`k`, `Zoom`). Never scroll sideways.
- Own artwork; do not copy Hyper's name, art, colours or tilted pad.
- A copy of CornerTap may be running from `%LOCALAPPDATA%\CornerTap`: do not stop it or touch that folder.

Build: `./build.cmd nopause` (or csc with the flags in build.cmd; from Git Bash set `MSYS_NO_PATHCONV=1`). Test: `./CornerTap.exe --check`, wait for exit, exit code 0 = pass; read only the tail / FAILED lines of `check.txt` (it dumps settings first). In PowerShell use `Start-Process -Wait -PassThru`.

Git: branch `ui-redesign`, commit after the task, message ends `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. No push, no merge. Never commit `Capture.JPG`, shot or check files.

## Task 1: Dark theme, drop-down and scroll bar trial

This is the main risk; prove it first.

Add near the UI helpers (by `WrapLabel`, 1639):
- `static class Theme`: Window #17181A, Side #111214, Panel #1F2123, Field #2A2D30, Border #757C83, Text #ECEDEE, Secondary #A9AFB5, Greyed #8F959C, Accent #FF9F45, OnAccent #17181A. They are properties returning the matching SystemColors when `SystemInformation.HighContrast`. `Apply(Control root)` recolours a tree (buttons flat with Border; the Tag "accent" marks Save). `DarkTitle(Form)` (DwmSetWindowAttribute 20, then 19). `DarkScroll(Control)` (SetWindowTheme "DarkMode_Explorer"). `Menu(ContextMenuStrip)` sets a dark renderer on that menu only, never `ToolStripManager`.
- `class DarkCombo : ComboBox`: owner-drawn items and closed box (use `ControlStyles.UserPaint` or equivalent so `DrawToBitmap` shows it), accent selection and focus ring, ellipsis, dark drop list and its scroll bar (GetComboBoxInfo, then `DarkScroll` on the list handle). Subclasses can override item drawing (greyed entries).
- Property `bool ConfirmOnly` and event `Chosen`. When ConfirmOnly and closed: swallow arrows, Home/End, PageUp/Down, typed characters and mouse wheel in `WndProc` (so tests can SendMessage); the wheel scrolls the parent instead. Enter, Space, F4, Alt+Down open. `Chosen` fires once, after the list closes on a confirmed choice; Esc or click away restores the old index and fires nothing. Arrowing inside the open list must not fire it. Internal `Confirm(int index)` does what a confirmed pick does, for tests.

Every Win32 call is in try/catch: if refused, keep the native look. If dark scroll bars need more than SetWindowTheme, try uxtheme ordinal 135 in try/catch; if still light, keep native and say so. If the drop-down cannot be made dark reliably, use the native ComboBox with Field/Text colours and report it.

Trial: a temporary `--trial` argument in Main that shows a dark form with a DarkCombo (30 items) and an AutoScroll panel on screen, opens the list, saves a `CopyFromScreen` PNG and exits. A screenshot is allowed here because only a real screen shows themed scroll bars. Remove `--trial` before committing.

Tests (in `CornerTap.cs`, new `CheckTheme` called from `Check`, 3268): ConfirmOnly ignores VK_DOWN, a character and WM_MOUSEWHEEL; `Confirm` changes the index and raises `Chosen` once; Text, Secondary and Accent on Window/Panel/Field and OnAccent on Accent reach 4.5:1, Border 3:1 on Window (skip in high contrast; if a spec colour fails, report it, do not change it).

Commands: build, `--trial` once, `--check`. Report what stayed native. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Window shell: sidebar, profile settings, banner, Tuning page

`SettingsForm` (1771-2162): fields 1777-1785, helpers 1788-1885, ctor 1897-2006, `Show`/`Fill` 2052-2065, `Warn` 2042, `PickApp` 2112, `Save` 2125, `MinContent` 2024.

Layout: sidebar (Side colour, fixed scaled width) | right area. Call `Theme.Apply`, `DarkTitle`, `DarkScroll`; reapply in `OnSystemColorsChanged`. Use `DarkCombo` for combos. Save is accent.
- Sidebar: owner-drawn ListBox named `profile` (replaces the combo) with unselectable headers "All apps" (Active = Everywhere) and "Apps" (In these apps). Two lines per profile: name; "Default"-style subtitle or apps and title filter, ellipsis plus tooltip. Map row to profile index; never reorder `Config.Profiles` (order breaks ties). Under it: "+ Add" (name `newprofile`: what New profile does, then opens settings), "Tuning && log" (`tuninglink`), the startup CheckBox, the touchpad link (keep names).
- Right header: profile name and toggle button `profilesettingsbutton`. Panel `profilesettings`, closed by default, opens in place above the picture: name, Active, apps, Pick an app, title filter, Duplicate, Delete, and the "If more than one profile fits a window..." help moved out of `Rows()`.
- `Save()` "needs an app": select that profile, open the panel, then show the message.
- Banner: one line above the gesture area, warning triangle plus short text, `details` button (shows today's full text) and `touchpad`. Still rechecked on activate. No amber.
- Remove TabControl `tabs`. `internal void Page(bool tuning)` swaps the profile area for the existing `Tuning(...)` panel (same controls and names, restyled); picking a profile returns. Save/Close bar stays on both pages with today's behaviour.
- Picture, zone bar and gesture list move into the new right column unchanged. Delete the 880x460 `AutoScrollMinSize`; the gesture area scrolls vertically only.

Tests: in `CheckWindows` (3517) replace the tab loop with both `Page` values (keep sizes, scales, Save/Close checks). Add: with profiles of mixed modes, sidebar grouping leaves saved order unchanged (`Config.Text()` before and after selecting and saving); Save with a missing app leaves `profilesettings` visible without a message box (factor the open step so the test can call it). `CheckTuning` passes unchanged.

Commands: build, `--check`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: Trackpad picture and zone bar

`PadView` (1060-1153: `Hit` 1068, `Find` 1076, mouse 1082-1110, `Lines` 1112, `OnPaint` 1126-1152), zone bar handlers in the `SettingsForm` ctor (1971-1980), `FitPad` 2019, live handlers 2141-2162.

PadView:
- Dark trackpad drawing with Theme colours; selected zone and live fingers in Accent. Zones show only their name.
- Keep drag move, 8-way resize, 1% snap, minimum size. A click without drag on an already selected spot selects the next zone under it.
- One Tab stop (`Selectable`, `TabStop`, `IsInputKey`): PageUp/PageDown pick zone, arrows move 1%, Shift+arrows move the right/bottom edge, same limits as dragging, raising `Edited`. Always draw focus. AccessibleName reports selected zone and position, updated on change.
- `string Gesture` property (id or null) draws it inside the selected zone: dots for taps; double ring = double tap; filled ring = hold; numbered dots = roll taps in order; arrows for swipes and diagonals; edge arrows start at the rim. Live fingers replace it while touching. Put the drawing in one static method `DrawMark(Graphics, RectangleF, string id, Color)` so Task 4's row diagrams reuse it.

Zone bar: `Zone [combo] [Add zone] [...]`. "..." opens a `Theme.Menu` with Rename, Duplicate, Delete. Rename shows the existing name box in place of the combo until Enter or focus leaves (Esc restores). Keep control names for the combo, name box and Add.

Picture height shrinks down to 160 (scaled) before the rows get squeezed out. Picture, zone bar and live line stay put while rows scroll.

Empty states: no profiles shows "Add a profile to start"; no zones shows "Add a zone to start" with a button (`addfirstzone`). Both hide the gesture area.

Tests (new `CheckPicture` in `Check`): send keys through an internal method: PageDown changes `Sel`; Right moves 1%; Shift+Right widens; stops at the pad edge and at minimum size; `Edited` raised. Second click on overlapping zones selects the other one. Empty states show the right text and hide rows. Keep the existing tooltip test (3473).

Commands: build, `--check`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: Gesture rows and drop-downs

Replace `Rows()` (2067-2102), `EditGesture` (2103-2111), the `addgesture` button and Edit/Remove rows. Uses `GestureDef` (18-45: `Fits`, `Valid`, ids "fingers-name"), `Zone.Warning` (125), `Conflicts.Blocker(id, Read)` (1573), `KeySender.Presets` (414), `DarkCombo`, `PadView.DrawMark`.

Rows: diagram, name, drop-down, Edit button. Two columns titled "Taps" (tap, double, hold, roll) and "Swipes and edges".
- Common Taps: 1-tap, 1-double, 1-hold, 2-, 3-, 4-tap. Common Swipes: 1-finger left, right, up, down, four edges. The other 40 valid ids are under "More gestures": in place, closed by default, with a 1/2/3/4 finger switch and the note on how many fingers the trackpad reports.
- Uncommon gestures already set in the zone show below the common rows instead. Decide this when a zone is selected; never move rows while editing.
- Edge row whose zone misses that edge: grey, disabled for setting, shows "Zone must touch the X edge". If already set: editable, with warning.
- Put the placement logic in a static method the tests can call.

Drop-down items in order: "Nothing" (removes); "Key or shortcut...", "Type text...", "Open...", "Steps...", "Toggle...", "Popup..."; on hold rows only "Hold left button", "Hold right button", "Hold middle button"; presets "Left click" to "Screenshot" (not F13-F24). `ConfirmOnly = true`, act on `Chosen`. The closed box shows the current action's `Label()` (ellipsis, tooltip). Edit button shows when the set action is not a listed preset or mouse hold.

Editor: open the old `ActionDialog` (1226-1535; ctors 1273-1282) for that gesture. It must accept a gesture id with no action yet, and a start type (`internal void StartAt(DeedType)`: no effect if the action already has that type). If the user changes Fingers/Gesture there, keep today's move behaviour. Cancel restores the old choice and changes nothing. Every change marks Save enabled.

Blocked (`Blocker` non-null): unset row has grey diagram and name plus "Used by Windows"; its drop-down still takes focus and lists only the setting to turn off and "Open touchpad settings" (the first does nothing). Set row stays editable with warning triangle and the same reason. Update on activate without losing focus or rebuilding.

Selecting or focusing a row sets the picture's `Gesture`. Screen reader: each drop-down's AccessibleName has fingers and gesture, AccessibleDescription the warning. Tab order: sidebar, profile, picture, zone bar, rows, Save, Close. Create row controls once and reuse them.

Tests (new `CheckRows`): every valid id has exactly one row; set uncommon ones visible with More closed; preset, Nothing and mouse hold change the zone and enable Save (via `Confirm`); cancelling the editor changes nothing (inject the dialog opener); blocked unset rows offer no action, set blocked rows are editable; edge out of reach; closed row drop-downs ignore arrows and wheel.

Commands: build, `--check`. Commit.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 5: Fit, clipping checks and shots

`Clipped` (1722-1769), `CheckWindows` (3517-3587), `Crowded` (3484), sizing (1995-2030), `Shot` and `--shot` (3729-3755).

- Right area under 720 (scaled) wide: the two columns stack. Default 1200x800, minimum 960x660, limited to screen, remembered (as today). Check order: all layout rules apply before DPI scaling.
- Extend `Clipped` to the new owner-drawn controls (sidebar rows, PadView labels, diagrams) wherever text could be cut without ellipsis and tooltip.
- `CheckWindows`: run crowded settings with More open and closed, profile settings open, both pages, empty states, at all current sizes and 100/125/150%, including a stacked width. No horizontal scroll bar anywhere.
- `--shot`: `shot1.png` main, `shot2.png` editor (as now), new `shot3.png` Tuning & log.

Screenshots are needed once because colour and drawing cannot be asserted: run `--shot`, look at shot1.png and shot3.png once, fix what is visibly wrong. No screenshot suite.

Tests: the `CheckWindows` changes above.

Commands: build, `--check`, `--shot`. Commit. Report the checks left for the user: high contrast on/off while open, Narrator on one row, a real trackpad.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
