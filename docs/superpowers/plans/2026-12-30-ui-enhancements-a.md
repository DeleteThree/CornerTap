# UI enhancements, plan A: priority and profiles

## Header

Goal: list order is profile priority, set by dragging. Profile settings are always in view. Apps are chosen in a picker.
Spec: `docs/superpowers/specs/2026-12-30-ui-enhancements-design.md`. Plan B (zone list, gesture tabs, heights, README) follows; do not do it here.

Files (in `C:\ClaudeCode\CornerTap`): `CornerTap.cs` (all code and self-tests), `build.cmd`. Branch `ui-enhancements`.

Conventions:
- C# 5 only: no `?.`, `$""`, `nameof`, `=>` members or lambdas. Use `delegate`.
- Keep the dense one-file style. Give new controls a `Name`; tests find them by it.
- Colours from `Theme`. High contrast uses `SystemColors`. Scale pixels by `k`.
- Do not commit. The lead commits.

Build and test (PowerShell, project root; close CornerTap first; `--check` takes over 2 minutes, use timeout 600000):
`.\build.cmd nopause` then `Start-Process .\CornerTap.exe --check -Wait`, then Grep `check.txt` for `^FAIL`.
Tests are functions near lines 3950-5030 (`Expect(s, what, got, want)`). There is only the whole `--check`.

Shared across tasks: `Profile.IsDefault`; list index = priority (0 wins); `SideList` reorder (Task 2) is reused by plan B.

## Task 1: Priority, Default profile, file version 8

Files: `CornerTap.cs`: `Profile` (154-176), `Config` (185-413: `Clone`, `First`, `Resolve`, `Starter`, `Load`, `Text`, `Save`).

Changes:
- Add `public bool IsDefault` to `Profile`. The Default profile has name `Default`, `InApps` false, empty `Apps` and `Title`. Exactly one exists after every load.
- `First` and `Resolve` walk `Profiles` in list order. Drop the `for score = 3..0` loop. A gesture the winner does not set in that spot still falls through to the next matching profile. Within a profile the first matching zone wins, as now.
- `Text()` writes `version=8`, and `default=1` in the Default profile's section. `Load` reads `default=1`.
- `Load` reads `version`. Missing or below 8: convert in memory, in this order.
  1. Stable sort by the old rule, `Score` descending (app+title, title, app, everywhere). `List.Sort` is not stable; loop over scores instead.
  2. The first everywhere profile named `Default` (ignore case) gets the marker. Else the first everywhere profile gets it and is renamed `Default`. Other everywhere profiles stay ordinary.
  3. No everywhere profile: add an empty `Default` at the bottom.
  `Score` remains only for this sort.
- Version 8 is never sorted. Hand edits: the first `default=1` wins, later ones are ignored; no marker adds an empty Default at the bottom; `apps` and `title` on Default are ignored and its name is `Default`.
- `Starter()` and the missing-file path get the empty Default at the bottom too.
- `Save`: before the first overwrite of a version 7 file, copy it to `.v7.ini`. Keep the older suffixes for older files. A version 8 file is not copied.
- An upgrade alone does not mark the window as changed.
- Settings window guard, so the app keeps working: `+ Add` (line ~2536) inserts at index 0; Duplicate (~2537) inserts just below the original and clears `IsDefault`.

Tests (in `CheckFiles` / `CheckDeeds` area, lines ~3955-4080):
- A version 7 text with all four old kinds, ties and mixed order: the winning profile for sample (title, app) pairs is the same as before; saving and loading again changes nothing.
- Order wins, including Default on top; an unset gesture falls through.
- Each upgrade case and each hand-edit case ends with exactly one Default; the marker survives save and load.
- `.v7.ini` is written once.
- Update old expectations: "version 7" (~4031), inputs with `version=7` (~4061-4077) that now gain a Default or are re-sorted, and any most-specific-wins check.

Commands: build and `--check` as in the header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: One flat profile list with drag order

Files: `CornerTap.cs`: `SideList` (2228-2241), `Clipped.Cut` (the `SideList` branch, ~2201), `SettingsForm` sidebar in the constructor (2444-2592, events 2530-2578), `Under`, `FillSide`, `SideClick`, `PickRow`, `SideTip`, `DrawSide` (2651-2708), sidebar tests (~4888-4920).

Already true: `Profile.IsDefault` exists, list order is priority, `+ Add` inserts at 0, Duplicate inserts below the original.

Changes:
- `SideList` gets reordering, built for reuse by a zone list:
  - `internal Action<int,int> Moved` (from, to = final index).
  - `internal int DropAt` (-1 none, else insertion gap 0..Count) and a method the owner's draw handler calls to paint the drop line (accent; `SystemColors.Highlight` in high contrast).
  - Press on a row, move past `SystemInformation.DragSize`, release: call `Moved` if `to = gap > from ? gap - 1 : gap` differs from `from`. A drop in place does nothing and does not enable Save.
  - A timer scrolls (`TopIndex`) while the pointer is near or past an end. Esc or lost capture cancels; Esc must not reach the form.
  - The drag must still not change the selection (the reason moves are swallowed now).
  - `Mouse(msg, at)` must drive a whole drag from `--check`.
  - Remove `Heading` and the heading-row handling.
- Sidebar: caption `ordercaption` "Top one wins" above the list. Rows are one line, name only, cut with "..." with the tooltip giving name, apps and title. Remove "All apps"/"Apps" headings and `sideRows` (row index = profile index). Update the `Clipped` branch to one-line rows.
- `internal void MoveProfile(int from, int to)`: the only mover. Drag, Alt+Up/Down and menu items call it. The moved profile stays selected; calls `Dirty()`.
- Alt+Up/Down on the list moves the selected profile; suppress the ListBox's own handling.
- Right-click or menu key on a row opens a themed menu (`Theme.Menu`): Move up, Move down, Duplicate, Delete. Right-click selects that row first. Grey Move up/down at the ends (both with one profile). Delete on Default is greyed with `ToolTipText` "Default cannot be deleted". Duplicate and Delete reuse the existing button handlers (make them methods).
- Label `ordernote` under the list, shown when Default has N >= 1 profiles below it: "Default is above N profiles. Its gestures win over theirs in the same spot." For 1: "Default is above 1 profile. Its gestures win over that profile's in the same spot." Refresh on every fill and move.
- The list stays a real `ListBox` with names as items, so screen readers read name and position.

Tests: update sidebar tests. Add: a drag through `Mouse` and `MoveProfile` via Alt+Up both change the order written by `cfg.Text()`; drop in place leaves Save disabled; Esc cancels; menu greying for one profile and for Default; the note's text and visibility; new profile on top; copy just below.

Commands: build and `--check`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: Profile settings always in view

Files: `CornerTap.cs`: `SettingsForm` rows `first` and `settings` in the constructor (~2444-2500, events ~2536-2545), `Around` (2612), `Settings(bool)` (2647), `Show` (2741), `PickApp` (2979), `NeedsApp` and `Save` (2993-3013), tests that call `f.Settings(..)` or name `profilesettings`, `apps` (~4783-4920).

Changes:
- Remove the `first` row (`profiletitle`, `profilesettingsbutton`), `settingsOpen` and `Settings(bool)`. The settings block sits above the pad, always shown.
- Row 1: Name (`profilename`), Active (`active`: "Everywhere", "Selected Applications"), chosen apps, button `pickapp` "Choose...".
- Row 2: title box with caption "Only when the window title contains (optional)", Duplicate, Delete profile.
- Chosen apps (`apps`) becomes a read-only `Label` with `AutoEllipsis`, `Tag="ellipsis"`, showing `p.Apps`; tooltip holds the whole text. It changes only through Choose. Remove the `TextChanged` handler; `PickApp` sets `Pr.Apps`, refreshes the label and calls `Dirty()`.
- Everywhere greys apps and Choose; `Apps` is kept in memory.
- Default: everything greyed except Duplicate. Show "Default applies everywhere" as its tooltip reason on the greyed controls (name, Delete and the rest). Disabled controls get no mouse messages: show the tip from the parent container's `MouseMove` with `GetChildAtPoint`.
- Remove the "most specific" help text. Keep the `help` label with only: "Two fingers: a tap replaces right-click in the zone. A swipe may still scroll the page in some apps." (plan B moves it to the 2 fingers tab).
- `Save` refuses Selected Applications with no app: select that profile and focus Choose.
- Both rows must fit at minimum window size 960x660 and every scale `--check` already tests. `MinContent`/`FitPad` count the block's height.

Tests: update the layout and sidebar tests. Add: settings visible without any click; greying for Everywhere and for Default; names survive Everywhere and back; Save refusal selects the profile.

Commands: build and `--check`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: App picker

Files: `CornerTap.cs`: new class `AppPicker : Form` next to `MsgBox` (~2040), replace `SettingsForm.PickApp` (2979-2990), new checks plus the window layout checks (`CheckWindows`, ~4768). Follow `MsgBox` for `Theme.Apply`, `Theme.DarkTitle`, scaling and a `Zoom(float)` for tests.

Changes:
- Dark dialog titled "Selected Applications". Left "Known apps", right "Selected", buttons `>` and `<` between, filter box above the left list, `Browse...`, `OK`, `Cancel`. Both lists allow multi-select.
- Known apps = programs with an open window (`Process.GetProcesses`, non-empty `MainWindowTitle`, not CornerTap) plus every app named in any profile. Not all installed apps. Each row shows the process name and, if open, the window title (cut with "..."). Selected names are not repeated on the left. One row per name, ignoring case and `.exe`.
- The constructor takes the running list (name, title pairs) and the config, so tests pass fake processes.
- Double-click or Enter moves the chosen rows across (Enter must not press OK); Delete removes on the right.
- Browse opens `OpenFileDialog` for `*.exe` and adds the file name without `.exe` through a method `Browsed(path)` that tests call. Only the name is matched.
- Saved names stay listed when not running. Duplicates are dropped ignoring case and `.exe`.
- OK returns the string in the current format (names joined by `; `, as `Profile.Matches` splits it). Cancel changes nothing and does not enable Save. OK with no change does not either.
- A profile still named "New profile" takes the first app's name with a capital first letter, as `PickApp` does now.

Tests: add, remove, browsed path, duplicates, Cancel, filter, known list from fake processes plus profiles, new-profile rename; no clipping at the scales used for other dialogs.

Extra step (this task only): render one settings picture with `--shot` (arguments are in `Main`, ~line 5099), write it outside the repository, and look at it once. It is the only way to check the new profile layout.

Commands: build, `--check`, one `--shot`.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
