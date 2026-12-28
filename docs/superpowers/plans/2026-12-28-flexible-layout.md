# Flexible layout Implementation Plan

## Header

**Goal:** Settings and the gesture dialog resize and wrap, with no cut-off text. Today's actions only. Shippable on its own.

**Spec:** `docs/superpowers/specs/2026-12-27-new-actions-design.md`, section "Design: windows". Two columns stay at every size.

**Files:** `CornerTap.cs` (the whole app and its tests), `docs/settings.png`. Branch `new-actions`.

**Where things are** (`CornerTap.cs`, before this plan): `PadView` 580-653, `KeyBox` 655-663, `ActionDialog` 665-717, `Conflicts` 720-779, `SettingsForm` 781-998 (constructor 806-878, `Warn` 882-891, `Rows` 910-940), `Check` 1440-1479, `CheckList` 1480-1494, `--shot`/`Main` 1495-1519.

**Conventions:**
- C# 5 only (.NET Framework 4 `csc`): no `$""`, `?.`, `=>` members or `out var`.
- WinForms layout containers only (TableLayoutPanel, FlowLayoutPanel, Panel, Dock, AutoSize). No pixel positions. No new files or dependencies. No new colors.
- Match the dense style of the file. Keep `AutoScaleMode.Dpi` with a 96x96 basis. Numbers below are for 100%.
- Tests are `Expect(s, what, got, want)` calls run by `--check`. Tests never open anything or send real input.
- Commit at the end of each task. Do not push or merge. End messages with `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`.

**Build and test** (PowerShell, repo root):
```
cmd /c .\build.cmd nopause
Start-Process .\CornerTap.exe -ArgumentList --check -Wait
Select-String -Path check.txt -Pattern '^FAIL|ALL PASSED|FAILED$'
```
`build.cmd` pauses without `nopause`. Pass means `ALL PASSED`.

**Shared names (Task 1 makes them):**
- `class WrapLabel : Label`: wraps to its width and reports the needed height. A word wider than the line (a path) breaks anywhere.
- `static class Clipped { public static List<string> Find(Control root) }`: one line per layout fault, naming the control. Empty means fine.
- Every control a test may report has a `Name`.

## Task 1: Wrapping label and clipped-text finder

**Change in `CornerTap.cs`:**
- Add `WrapLabel` before `SettingsForm`. Override `GetPreferredSize(Size proposed)` and painting with `TextRenderer`, flags `WordBreak | TextBoxControl | NoPrefix` (same flags for measuring and drawing). `AutoSize = true`. It must grow its row when inside a TableLayoutPanel column or anchored left and right; handle a proposed width of 0 or 1 (use current or `MaximumSize` width).
- Add `Clipped.Find`. Walk all descendants with `Visible` true. Report:
  1. Text needs more room than the control has: Label, LinkLabel, WrapLabel (height at its width), Button, CheckBox, read-only TextBox (`KeyBox`), DropDownList ComboBox (widest item plus arrow button).
  2. A control sticks out of its parent's client area, unless the parent scrolls (`AutoScroll`).
  3. Two visible siblings overlap.
- Exemptions (the spec's "..." places): a control with `AutoEllipsis` or a ComboBox is skipped for rule 1 only when its `Tag` is the string `"ellipsis"`. Skip editable TextBoxes, TrackBars and internal children of composite controls (scroll bars).
- In `Main`, move `SetProcessDPIAware`, `EnableVisualStyles` and `SetCompatibleTextRenderingDefault(false)` above the `--check` branch, so tests measure as the app does. Set `Environment.ExitCode` to 1 when any test fails or `Check` throws.

**Tests:** add `static void CheckClipped(StringBuilder s)` and call it from `Check`. Build small off-screen hosts: a too-narrow Button is reported by name; a child outside a non-scrolling panel is reported; the same in a scrolling panel is not; two overlapping siblings are reported; a well-laid-out panel gives nothing; a `WrapLabel` with a 200-character path without spaces, 200 px wide, is several lines high and gives nothing; the `"ellipsis"` tag exempts.

**Commands:** the header's three.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 2: Rebuild the Settings window

**Change:** `SettingsForm` (constructor, `Warn`, `Rows`, `Cell`, `Show`, `Fill`, `Gesture`), `PadView`, `Conflicts.Evaluate`. Remove the `L`/`Put`/`Btn` pixel helpers, `GestureWidth`, `TooWide` and the "gesture names fit the list" test in `CheckList`.

**Window:**
- Sizable with a maximize button. Opens at 1200x800, or the screen's working area if smaller. Minimum 960x660 including the frame, or the working area if smaller.
- Remember the size (and maximized state) in a static field until the app exits. Not in the ini.
- Below the minimum content size the content area scrolls (`AutoScroll` with `AutoScrollMinSize`). The bottom bar is docked outside it, so Save and Close stay visible.

**Layout, top to bottom:**
1. Profile row: Profile dropdown, New profile, Duplicate, Delete profile. Then Name, Active, apps box, Pick an app; then "Only when the window title contains (optional)" with its box. Boxes and dropdowns take spare width.
2. Separator, then two columns, 57% / 43%.
   - Left: help line (wraps); pad picture (takes spare height, keeps its 560:328 shape, centered); live line (`WrapLabel`, fixed room for two lines so the pad doesn't jump); Add zone, Duplicate, Delete zone; the two sliders with their labels.
   - Right: Zone dropdown, Name box, "Gestures in this zone" with Add gesture, then the gesture list, which takes spare height and is the only thing that scrolls there.
3. Warning strip: full width, `WrapLabel` that grows, keeps its "Open touchpad settings" button, hidden when empty. It covers nothing.
4. Bottom bar: start-at-sign-in checkbox, "Open Windows touchpad settings" link, Save, Close.

All buttons auto-size to their text.

**Gesture rows:** line 1 is finger count and gesture name (wraps) with Edit and Remove; line 2 is the action (`WrapLabel`, full width, same blue); line 3 the edge warning when present, same orange. Rows grow. The two help paragraphs (now `help`) go at the end of the list, shown also when there is no zone. Keep the `shown` cache and the kept scroll position. No horizontal scroll bar. An action label past 120 characters is cut with "..." (tooltip has the full text, `Tag="ellipsis"`).

**"..." places and tooltips** (one `ToolTip` on the form):
- `PadView`: tooltip on a zone whose text did not all fit, listing name and every gesture. Set it on mouse move only when the zone changes.
- Profile and zone dropdowns: tooltip with the full name; `DropDownWidth` widened to the longest item when the list opens; `Tag="ellipsis"`.
- Live line longer than two lines: trimmed with "...", tooltip has the full text.
- Warning names (`Conflicts.Short`): add a `bool full` parameter or an overload of `Evaluate` that keeps names whole, and use it for the strip's tooltip. Existing `CheckConflicts` output must not change.

**For Task 4's tests:** give the constructor's Windows-settings reader as a field, `internal Func<string, object> Read = Conflicts.Read;`, used by `Warn()`, and make `Warn` callable from tests. Name the controls.

Nothing in loading or saving settings changes. `--shot` must still work.

**Tests:** add to `CheckClipped`: build a `SettingsForm` for the built-in starter settings off-screen (pads null, no-op save, never call Save), at its opening size, and expect `Clipped.Find` to give nothing.

**Commands:** the header's three.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 3: Rebuild the gesture dialog

**Change:** `ActionDialog`. Keep its public members (`Result`, `Id`, `Notes`, constructor `(Zone z, string id)`) and behavior.

- Resizable. Opens 480 wide and as tall as its content needs. Minimum 420x380. Never larger than the working area.
- Top row: Fingers and Gesture dropdowns. Then the notes (`WrapLabel`; "Already set: ..." grows it, never cut off). Then "Click the box, then press the key or shortcut:", the key box, "Or choose a common action:", the presets list. Lists and boxes take the spare width.
- If too tall, the middle scrolls. OK and Cancel are docked at the bottom and always visible.
- Changing Fingers or Gesture keeps the key entered so far (already so; keep it).
- Put the middle's controls in one panel: a later plan adds action types there.
- A key text too long for `KeyBox` must stay readable: make the box multiline and word-wrapped, or grow it, whichever keeps `ProcessCmdKey` capture working.

**Tests:** add to `CheckClipped`: the dialog for add and for edit, with a zone holding `Ctrl+Alt+Shift+Win+MediaPreviousTrack` on `4-tap` and edge gestures, at opening size and at minimum size, expects nothing from `Clipped.Find`. Existing `Notes` tests in `CheckList` still pass.

**Commands:** the header's three.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## Task 4: Full clipped-text check, visual check, screenshot

**Change:** `CheckClipped` in `CornerTap.cs`; layout fixes it turns up; `docs/settings.png`.

**Test matrix** (spec "Testing", "Clipped text"):
- Data: 120-character profile, zone, app-list and window-title strings, including one long word without spaces; a zone with every gesture of `GestureDef.All` for 1 to 4 fingers (edges on 1 finger, one of them in a zone that does not reach its edge); long key combinations; the longest warning (all 3- and 4-finger taps and swipes on, two long "profile > zone" names, "and N more", plus a setting that returns null and the two-finger note); a long "Last gesture" live line.
- Sizes: Settings at minimum, opening and 2048x1112; dialog at minimum and opening.
- Scales: 100%, 125%, 150%. Simulate with a method on each form, for example `Zoom(float k)`, that multiplies the font size and calls `Scale(k, k)`; `k` is the target scale divided by the machine's real DPI/96. Scale the minimum and opening sizes by the same factor (at 150% the minimum is 1440x990).
- Windows limits a top-level form to the screen size. Lay out so that the requested client size is really reached (for example `TopLevel = false` inside a hidden host form), and fail if the size differs.
- Also expect Save and Close to be inside the window when the form is 900x600 (screen smaller than the minimum).
- One `Expect` per window, size and scale, with the joined fault list as `got` and `""` as `want`.
- Keep the run fast: reuse the data; dispose every form.

Fix every fault in the layout, not by exempting controls. Only the spec's "..." table may be exempt.

**Visual check (screenshots allowed here, because overlap tests cannot judge how the windows look):** run `Start-Process .\CornerTap.exe -ArgumentList --shot -Wait` with no `CornerTap.ini` in the repo root. Read `shot1.png` and `shot2.png` once each. Look for bad spacing, a squashed pad, uneven columns. Fix and repeat at most twice. Then copy `shot1.png` over `docs/settings.png` (sample settings only) and delete both shot files.

**Commands:** the header's three, then the `--shot` command.

**Limits:** "Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed."

## After this plan (lead)

The layout can be released alone. Ask the user to look at both windows at 100% and 150%. Releasing, or installing to `%LOCALAPPDATA%\CornerTap` (they must Exit from the tray first), is the user's call. Then run `2026-12-28-new-actions.md`.
