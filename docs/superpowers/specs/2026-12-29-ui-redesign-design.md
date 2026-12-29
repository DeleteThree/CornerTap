# CornerTap settings: dark, picture-first redesign

Status: approved by the user, 2026-12-29. "(call)" marks the designer's own choice.

## Why

Assigning a tap means opening a dialog, and unset gestures are invisible. The user finds Hyper's "Hydra Connect" intuitive: a trackpad picture, then rows with a gesture diagram and an action drop-down. They approved that idea, in dark.

## Goals

- A simple action takes one drop-down, no pop-up.
- Common gestures always show, even unset.
- Dark, one accent colour, our own artwork.
- Nothing that works today is lost.

**Not in scope:** gesture recognition, the settings file format, new gestures or actions, a light theme or theme switch, the tray menu, per-monitor DPI.

## Constraints and approach

One file, `CornerTap.cs`: C# 5, .NET 4, WinForms and System.Drawing only, built by `build.cmd`. Do not copy Hyper's name, art, icons, colours or tilted pad.

- **A, recolour the current form:** cheapest, but keeps the clutter.
- **B, new layout, owner-drawn WinForms: chosen.** One small exe, existing logic.
- **C, WPF:** nicer drawing, but rewrites the window and its checks.
- **WebView2:** rejected; needs a runtime and extra DLLs.

## Main window

```
+-----------+-----------------------------------------+
| ALL APPS  | Browser            [Profile settings v] |
|  Default  |        +-----------------------+        |
| APPS      |        |   trackpad + zones    |        |
| >Browser  |        +-----------------------+        |
|  + Add    | live line                               |
|           | Zone [Top left v] [Add zone] [...]      |
| Tuning    | TAPS               | SWIPES AND EDGES   |
|  & log    | (o) Tap  [Copy  v] | (->) Right [ -- v] |
|           | More gestures                           |
| [] Start  +-----------------------------------------+
| Touchpad  |                          [Save] [Close] |
+-----------+-----------------------------------------+
```

The sidebar, picture, zone bar and Save bar stay put. The rows below scroll.

### Sidebar

- Profiles sit under "All apps" (Active: Everywhere) or "Apps" (In these apps). Grouping is display only: never reorder `Config.Profiles`, because order breaks ties.
- A second line shows the apps and any title filter, cut with a tooltip.
- **+ Add** does what New profile does today, then opens its settings.
- Then "Tuning & log", "Start CornerTap when I sign in to Windows" (still applied by Save), and "Open Windows touchpad settings".

### Profile settings

Opens in place above the picture; closed by default. Holds Name, Active, apps, Pick an app, title filter, Duplicate, Delete, and today's help on which profile wins. Save opens it when a profile lacks its app.

### Picture and zones

- Every gesture belongs to a zone, so **both columns show the selected zone**.
- Keep drag to move, 8-way resize, 1% snap, minimum size, live finger dots and the live line. Zones show only their name.
- Clicking a spot again selects the next zone under it.
- The zone drop-down stays (call), for overlapping zones and screen readers. "..." holds Rename, Duplicate and Delete.
- Selecting a row draws its gesture in the zone: dots for taps, a double ring for double tap, a filled ring for hold, numbered dots for roll taps, arrows for swipes. Edge arrows start at the rim. Live fingers replace it while touching.
- No profiles: show "Add a profile to start". No zones: show "Add a zone to start" and a button. Hide the rows in both cases.

## Gesture rows

A row is a diagram, a name, a drop-down, and an Edit button when the action is not a listed preset.

The user was shown "Corners and edges" as the second title. It is "Swipes and edges" here (call): corners are zones, chosen on the picture.

| | Taps | Swipes and edges |
|---|---|---|
| Common (call) | One finger: tap, double tap, hold. Two, three and four fingers: tap | One finger: swipe left, right, up, down; swipe from left, right, top, bottom edge |
| More: 1 finger | none | 4 diagonals |
| More: 2, 3 or 4 fingers, each | double tap, hold, tap left to right, tap right to left | 4 swipes, 4 diagonals |

All 54 combinations: 14 common, 40 under More.

- "More gestures" is an in-place section, closed by default, with a 1/2/3/4 finger switch. It keeps the note on how many fingers this trackpad reports.
- **A set gesture is never hidden.** When a zone is selected, its set uncommon gestures show below the common rows instead of under More. Rows only move then, never while editing.
- An edge row whose zone misses that edge is grey, can't be set, and says "Zone must touch the left edge". If already set, it stays editable with that warning.

### Drop-down contents

1. Nothing (removes the action).
2. Key or shortcut..., Type text..., Open..., Steps..., Toggle..., Popup... These open the editor.
3. On hold rows only: Hold left, right or middle button.
4. The presets, Left click to Screenshot. F13 to F24 stay in the editor's list (call).

The closed box shows the current action's label. Cancelling the editor restores the old choice. A choice only counts once confirmed: arrows and the wheel on a closed drop-down never change it.

### Conflicts with Windows

- **Unset and blocked** (`Conflicts.Blocker`): grey diagram and text, plus "Used by Windows". The drop-down still takes focus; opening it shows the Windows setting to turn off and "Open touchpad settings", nothing else.
- **Set and blocked:** normal and editable, with a warning mark and the same reason.
- The banner becomes one line above the columns with Details (today's full text) and "Open touchpad settings". Recheck when the window is activated, as today.

## Other pages and saving

Tuning & log replaces the picture and rows: same controls, ranges and help, restyled. Save and Close are unchanged: Save covers both pages and validates; Close asks "Save your changes?".

## Action editor

- `ActionDialog` stays, restyled, with every field, limit, note and nested editor it has now.
- From a row it opens on the chosen type. If the row already has that type, it opens filled in.
- Fingers and Gesture move to the bottom as "Use for" (call), so an action can still move to another gesture.
- Dark versions of the message boxes, app picker and runtime popup menu. The popup changes colours only; it must still never take focus. Windows' file and folder pickers stay native.

## Look

| Use | Colour |
|---|---|
| Window / sidebar | `#17181A` / `#111214` |
| Panel / field | `#1F2123` / `#2A2D30` |
| Control border | `#757C83` |
| Text / secondary / greyed | `#ECEDEE` / `#A9AFB5` / `#8F959C` |
| Accent | `#FF9F45`, with `#17181A` text on it |

- The accent (call) continues today's orange finger dots: selection, focus, live fingers, Save. Warnings use a triangle and words, not a second colour.
- Keep text contrast at 4.5:1 and control borders at 3:1; these values do on panels and fields.
- Segoe UI 9pt.
- Ask Windows for a dark title bar and scroll bars. If it refuses, keep the native ones; never fail.

## Access and sizes

- **Keyboard:** Tab order is sidebar, profile, picture, zone bar, rows, Save, Close. The picture is one Tab stop: Page Up/Down picks a zone, arrows move it 1%, Shift+arrows move its right or bottom edge. Always show focus. Enter, Space, F4 or Alt+Down opens a drop-down.
- **Screen reader:** build on real Button, ComboBox, CheckBox and list controls. Each drop-down's name includes the fingers and gesture; its description holds any warning. The picture reports the selected zone and its position.
- **High contrast:** use system colours only, and switch live when Windows does.
- **DPI:** system-aware as today; check 100, 125 and 150%.
- **Size:** default 1200x800, minimum 960x660, limited to the screen, remembered as today. The picture shrinks to 160 high before anything is lost. When the area right of the sidebar is under 720 wide, the columns stack. Never scroll sideways. (All before scaling.)

## Checks

- `--check` keeps every recognition, settings, conflict, tuning and editor test. Keep control names where the control keeps its job. Replace tests only for removed controls (tabs, Edit/Remove rows), and extend `Clipped` to the new controls.
- New tests that matter:
  1. Every valid gesture has exactly one row; set uncommon ones are visible with More closed.
  2. Choosing a preset, Nothing and a mouse hold changes the zone and enables Save; cancelling the editor changes nothing.
  3. Blocked rows cannot be set; set conflicting rows can be edited.
  4. Closed drop-downs ignore arrows and the wheel; picture keys move and resize a zone.
  5. Grouping profiles does not change their saved order.
  6. Nothing is cut at the sizes and scales tested today, including stacked columns.
- `--shot` keeps `shot1.png` (main) and `shot2.png` (editor) and adds `shot3.png` (Tuning & log). Look at them once per plan; no screenshot test suite.
- By hand once: high contrast, Narrator on one row, and the real trackpad.

## Delivery

1. **Plan 1, main window:** colours, sidebar, picture, rows and drop-downs, Tuning & log, checks. The old editor still opens, in its light look. Try the dark drop-down and scroll bar first; they are the main risk.
2. **Plan 2, editor and pickers:** editor, message boxes, app picker, popup menu, then README and `docs/settings.png`.

The tuning-log and mouse-hold work is uncommitted in the same file. Commit it first, but only if the user says so.

**Left to the builder:** class structure, spacing, diagram details, how dark controls are drawn, wording not quoted here.
