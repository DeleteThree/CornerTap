# UI enhancements, plan B: zones, gesture tabs, heights

## Header

Goal: zones and every gesture in view without hidden sections; one control height everywhere.
Spec: `docs/superpowers/specs/2026-12-30-ui-enhancements-design.md`. Plan A is already done: list index is priority, `Profile.IsDefault` exists, profile settings are always shown, and `SideList` reorders rows (`Action<int,int> Moved`, `DropAt`, drop-line paint method, `Mouse(msg, at)` for tests).

Files (in `C:\ClaudeCode\CornerTap`): `CornerTap.cs` (all code and self-tests), `README.md`, `docs/settings.png`. Branch `ui-enhancements`.
Line numbers below are from before plan A; find things by name with Grep.

Conventions:
- C# 5 only: no `?.`, `$""`, `nameof`, `=>` members or lambdas. Use `delegate`.
- Keep the dense one-file style. Give new controls a `Name`; tests find them by it.
- Colours from `Theme`. High contrast uses `SystemColors`. Scale pixels by `k`.
- Not in scope: new gestures, touch recognition, the Tuning page beyond control heights.
- Do not commit. The lead commits.

Build and test (PowerShell, project root; close CornerTap first; `--check` takes over 2 minutes, use timeout 600000):
`.\build.cmd nopause` then `Start-Process .\CornerTap.exe --check -Wait`, then Grep `check.txt` for `^FAIL`. There is only the whole `--check`.

## Task 1: Zone list beside the pad

Files: `CornerTap.cs`: `PadView.OnPaint` (~1200-1233); `SettingsForm` constructor rows `padhost` and `zonebar`, zone events (~2550-2566), `Around`, `FitPad`, `PlacePad`, `Columns` (~2594-2627), `Fill`, `CopyZone`, `DeleteZone`, `RenameZone`, `EndRename` (~2748-2774); zone rename and layout tests (~4483, ~4780).

Changes:
- Replace the `zonebar` row (caption, `zone` drop-down, hidden name box, buttons) with a column right of the pad: a `SideList` named `zonelist` (AccessibleName "Zones"), about 180 wide at 100%, as high as the pad, one line per zone name, cut with "..." and whole in the tooltip. Under it "Add zone" (`addzone`) and "..." (`zonemenu`, same menu as right-click).
- Index 0 = top layer and wins. New zones and duplicates are inserted at 0.
- `void MoveZone(int from, int to)`: the only mover, used by drag (`Moved`), Alt+Up/Down and the menu. Keeps the zone selected; `Dirty()`. A drop in place changes nothing.
- Menu (right-click, menu key, "..."; themed): Rename, Duplicate, Delete, Move up, Move down. Move items greyed at the ends and with one zone.
- F2 or Rename edits in place: put the existing `zonename` text box over the row. Enter keeps, Esc restores, leaving keeps. Reuse `RenameZone`/`EndRename`.
- List and pad selection stay in step both ways. Clicking the same spot again still picks the next zone under it (`PadView.Up`, unchanged).
- `PadView.OnPaint`: draw all zones from last to first (fill, outline, name), each in its own layer; then draw the selected zone's accent outline, gesture mark and handles over everything. The selected zone's fill no longer jumps to the front.
- No zones: the existing "Add a zone to start" panel (`empty`) replaces both pad and list.
- `FitPad`: pad width is the content width less the list; the pad shrinks to 160 high at least, the list with it, then the page scrolls. Never sideways. When the area right of the sidebar is under 720 wide, the list stays beside the pad and narrows to 140.

Tests: drag (through `Mouse`) and Alt+Up change the zone order in `cfg.Text()`; new and duplicate zones are first; rename Enter/Esc; selection sync both ways; empty state; no clipping at tested sizes and scales. Replace checks that use the `zone` drop-down.

Commands: build and `--check`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Gesture tabs by finger count

Files: `CornerTap.cs`: `SettingsForm` `Column`, `MakeRows`, `MakeRow`, `Lay`, `Arrange`, `Repick`, `MoreShown`, `Rows`, `Sync`, `Edit`, `Reveal` (~2776-2978); fields `more`, `common`, `extra`, `columns`, `moreOpen`, `moreFingers`, `switches`, `moregestures`; tests `CheckRows` (~4290-4445) and layout tests using `moregestures`/`morefingersN`.

Changes:
- Remove "More gestures" and the common/other split. Four tabs `fingers1`..`fingers4`, "1 finger" to "4 fingers", above the gesture rows. Radio buttons with `Appearance.Button` give Left/Right for free. Ctrl+Tab (and Ctrl+Shift+Tab) switches tabs from anywhere on the settings page.
- Each tab has every gesture of its count in two columns. Left "Taps": tap, double tap, hold, then left/right taps (roll) from 2 fingers. Right "Swipes and edges": 4 straight, 4 diagonal, then 4 edges on 1 finger only. 15 rows on tab 1, 13 on the others, 54 in all. Rows never move. Keep row control names (`gesture-ID`, `edit-ID` and so on).
- Tab text shows the number set in the selected zone, e.g. "2 fingers (3)" (no number for 0). If a set gesture on that tab shows a warning (Windows block or edge problem, the same condition that shows the row's `warn-` mark), the tab shows the warning triangle (`Triangle`) and its tooltip gives the reason.
- The open tab stays when zone or profile changes, until the window closes; it starts at 1 finger.
- If the action editor moves an action to another finger count, open that tab and focus the row (`Reveal`).
- "This trackpad reports up to N fingers." shows only on tabs above N. Those tabs stay usable.
- Move the `help` label's two-finger note from profile settings to the 2 fingers tab: "Two fingers: a tap replaces right-click in the zone. A swipe may still scroll the page in some apps."
- Keep unchanged: Set by Windows, Override, the banner and edge notes.
- Columns still stack when the area right of the sidebar is under 720 wide.

Tests: each of the 54 ids is on exactly one tab and column; counts per tab; warning mark and tooltip; tab kept across zone and profile change; move to another count opens it; reported text on the right tabs; Ctrl+Tab. Replace all More gestures and `Places` checks.

Commands: build and `--check`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: One shared control height

Files: `CornerTap.cs`: `Theme.Apply`, `DarkCombo`, `KeyBox`, `SideList`, `GestureRow.Arrange`, `SettingsForm` helpers (`Btn`, `Number`, constructor, Tuning page, `MeasureItem`), `ActionDialog`, `MsgBox.Lay`, `AppPicker`, `CheckWindows` and the dialog layout checks.

Changes:
- One constant: 28 at 100% scale (`(int)Math.Round(28 * k)`). It applies to buttons, drop-downs, text and number fields, tabs, list rows and the control line of a gesture row, on the settings page, Tuning page and all dialogs, Save and Close included. Text is centred on one line.
- Buttons: fixed height, width still fits the text.
- `DarkCombo`: set `ItemHeight` so the closed box is that height; the open list still works.
- Text boxes and `NumericUpDown` size to the font: put each borderless inside a bordered frame panel of the shared height, centred, with an accent border on focus. Clicking the frame focuses the box. The frame takes the box's enabled look and tooltips. The inner box keeps its `Name`, `AccessibleName` and events. Multi-line boxes are not framed. In high contrast keep visible borders from system colours.
- A gesture row with a note keeps its second line.
- Default size 1200x800 and minimum 960x660 stay. Order top to bottom: settings, banner if any, pad with zone list, live line, tabs, gesture rows. Pad shrinks to 160 first, then the page scrolls; never sideways.

Tests: every control of these kinds has the shared height on each page and dialog at the sizes and scales already checked; nothing is cut off (`Clipped`; update its `SideList` and framed-box handling); tab order still reaches the framed boxes.

Commands: build and `--check`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: README, picture, final check

Files: `README.md`, `docs/settings.png`; `CornerTap.cs` only to fix what the picture shows.

Changes:
- Rewrite "Which profile is used" (~137-146): the top matching profile wins; drag or Alt+Up/Down to order; Default is a normal row, draggable, cannot be renamed or deleted; unset gestures fall through; older files are converted keeping the same winners.
- Rewrite "The settings window" (~50-54), "Zones" (~56-66: list beside the pad, top is the top layer, F2, menu, drag) and "Gestures and actions" (~68-74: four tabs).
- Update the "Profiles" bullet (~21), "Known limits" (~158: the copy made is now `CornerTap.v7.ini`) and any other mention of "More gestures", "Pick an app" or "In these apps".
- Check each claim against the code (Grep), not memory.
- Renew `docs/settings.png` with `--shot` (arguments are in `Main`, Grep `"--shot"`) and look at it once. This picture is required: it is the README image and the only visual check of the new layout.

Tests: none new.

Commands: build, `--check`, one `--shot`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
