# CornerTap round 2: new actions and a flexible layout

Branch: `new-actions`, equal to `main` (48cfc87), which includes round 3 (new gestures) and mouse clicks.
"(user)" marks the user's decisions. "(my call)" marks the designer's.

## Intent

A gesture can only press a key, shortcut or mouse button today. Let it do more:

- Tap a corner to open email, or to type a home address.
- Tap once for YouTube at 2x, tap again for normal speed.
- Tap for a menu of five saved replies, and pick one.

Settings already cuts off names and text. Longer actions would make that worse, so the windows are rebuilt to fit their content (user).

## Goals

- Five new action types: Open, Type text, Steps, Toggle, Popup.
- They work with every gesture, including double tap, hold, edges and four fingers (user).
- Existing settings load and behave as before.
- No cut-off text in Settings or its dialogs, except where listed below.

## Non-goals

- A shared library of actions. Conditions, loops, variables or recording.
- Detecting an app's real state. Toggle only remembers what it did last.
- Running programs as administrator.
- New colors or themes. The rework changes size, placement and wrapping.

## Anti-goals

- Never delay the mouse. Slow work stays off the mouse hook's thread.
- Never type into a window the user did not aim at.
- Never touch the clipboard to type text.
- Never run anything while loading or editing settings.

## Constraints

- One file, `CornerTap.cs`, built by `build.cmd` (C# 5, .NET Framework 4). WinForms layout containers only, no new dependencies.
- `CornerTap.ini` stays editable by hand.
- Windows blocks our input to windows running as administrator.

## Approaches

**Storing actions**
- **A. One line per action.** Rejected: escaping is fragile and hard to edit by hand.
- **B. Library of named actions.** Rejected for now: needs another window, and handling for renames.
- **C. Numbered child lines with a nested editor. Chosen (user).** Readable, and simple actions stay on one line. No reuse between zones, but duplicating a zone copies its actions.

**Layout**
- **A. New flexible layout. Chosen (user).** The window resizes, text wraps, rows grow, nothing sits at a fixed pixel spot.
- **B. Bigger window, wider boxes.** Less work. Rejected (user): long names would be cut off again.

## Build order

1. **Layout first**, with today's actions and the clipping check (my call). It fixes a current problem, can be released alone, and the action editor needs it.
2. Early hands-on tests 1 and 2.
3. Actions: settings file, running, editor, popup.

## Design: windows

### Settings window

```
| Profile [v] [New] [Duplicate] [Delete]              |
| Name [    ]  Active [v] [apps    ] [Pick an app]    |
| Only when the title contains [                    ] |
|-----------------------------------------------------|
| Help line              | Zone [v]  Name [         ] |
| +--------------------+ | Gestures     [Add gesture] |
| |    pad picture     | | 1x Hold    [Edit] [Remove] |
| +--------------------+ |    Type: 12 Long Street,   |
| Last gesture: ...      |    Springfield...          |
| [Zone buttons]         | (list scrolls)             |
| [Two sliders]          |                            |
|-----------------------------------------------------|
| Windows gesture warning, only when needed           |
| [x] Start at sign-in   Touchpad link [Save] [Close] |
```

- **Size (my call):** resizable, with a maximize button. Opens at 1200x800 or the working area if smaller. Minimum 960x660 including the frame, which fits 2048x1112 and a 1366x768 screen (1366x728 above the taskbar). The size is remembered until exit, not in the ini.
- **Stretches:** the columns share the width, about 57% to 43%. The pad picture (which keeps its shape) and the gesture list take the spare height. Boxes and dropdowns take the spare width.
- **Wraps:** labels, notes, the warning, gesture names and actions. Paths without spaces break anywhere.
- **Gesture rows:** the action goes below the gesture and gets the full width. "Zone must touch the left edge" is a third line. Rows grow.
- **Scrolls:** only the gesture list. The help paragraphs move to its end (my call).
- **Live line:** keeps space for two lines, so the pad doesn't jump.
- **Warning:** a full-width strip that grows. It no longer covers the help text.
- **Buttons** are as wide as their text needs.

### Where "..." is still allowed

| Place | Full text |
|---|---|
| Pad picture, when a zone is full | Tooltip on the zone, and the gesture list |
| Closed profile and zone dropdowns | Tooltip and Name box; the open list widens to fit |
| Live line past two lines | Tooltip |
| Action labels past 120 characters (my call) | Tooltip and the editor |
| Names in the Windows gesture warning, as today | Tooltip |

### Gesture dialog

`ActionDialog` keeps Fingers, Gesture and the notes. An action type list replaces the key box (user).

```
Fingers [One finger v]   Gesture [Tap v]
Already set: Mute. OK replaces it.
Action  [Popup v]
| Thanks - Type: Thanks! Pat    |
| Open email - Open: mailto:    |
[Add] [Edit] [Remove] [Up] [Down]
                    [OK] [Cancel]
```

- Opens 480 wide and as tall as needed. Resizable, at least 420x380, never larger than the working area (my call).
- Lists and the text box take the spare space. If it is still too tall, the middle scrolls. OK and Cancel stay visible.
- Changing Fingers or Gesture keeps the action entered so far.
- Add and Edit in a list, and Edit on a toggle side, open the same dialog without Fingers and Gesture, titled for example "Popup choice 2". At most three levels.

### Scaling

- Sizes above are for 100% and grow with Windows' scaling, read at startup as now. The minimum is 1200x825 at 125% and 1440x990 at 150%.
- If the working area is smaller, it becomes the minimum and the content scrolls. Save and Close stay visible.
- On a second screen with other scaling, Windows stretches the window. It may look soft, but nothing moves.

## Design: actions

### What can go where

| Place | Allowed types |
|---|---|
| Gesture | Key, Open, Type text, Steps, Toggle, Popup |
| Toggle side, popup choice | Key, Open, Type text, Steps |
| Step | Key, Open, Type text, Pause |

"Key" is everything available today, including mouse clicks. Up to 20 steps and 12 popup choices (my call).

### Settings file

```
version=5
1-tap=<
1-double=open:C:\Tools\app.exe
1-double.args=--new "My file"
4-tap=toggle
4-tap.1=steps
4-tap.1.1=>
4-tap.1.2=wait:500
4-tap.1.3=>
4-tap.2=<
1-hold=popup
1-hold.1=text:Thanks!\nPat
1-hold.1.name=Thanks
1-hold.1.enter=1
```

- A plain value is a key, as now.
- `text:` and `name` use `\n` for a new line, `\\` for a backslash and `\s` for a space at either end. `open:` and `args` are stored as they are (my call).
- `name` labels a popup choice. `enter=1` presses Enter at the end. `wait:` is 50 to 60000 milliseconds (my call).
- Children sort by number, in any line order. Gaps close on save.
- Invalid entries are dropped, as today. So is a toggle without two valid sides, or an empty list.
- **Upgrade (user):** copy a version 4 file to `CornerTap.v4.ini` before the first version 5 save. Versions 2 and 3 still load and keep their backup names.
- An older CornerTap drops the new actions if it saves.

### Editor fields

- **Key:** today's key box and common actions.
- **Open:** a box for a program, folder, file or web address, file and folder browse buttons, and optional "Program arguments". Remove quotes around a path and add `https://` to `www.` (my call). Don't check that the target exists; a drive may be offline.
- **Type text:** a multi-line box and "Press Enter at the end". Note: "Saved as plain text. Don't store passwords here." Pasted tabs become spaces (my call), because Tab would change fields.
- **Steps:** the list. Pause is in seconds. Suggest a pause when a key or text step directly follows Open.
- **Toggle:** rows "First" and "Then", each with Edit.
- **Popup:** the list. Each choice has "Name in menu"; if empty, the menu shows the short label.

Cancel discards everything, including nested edits. Switching type and back keeps entries until the dialog closes. OK is disabled until the action is complete (both my call).

Short labels: `Open: notepad`, `Type: Thanks! Pat`, `3 steps`, `Toggle: 3 steps / <`, `Popup: 5 choices`. The list's tooltip gives full details, including the full Open target.

### Running actions

- **Plain keys** are sent immediately and never dropped, as today.
- **Everything else** runs on one background thread, one at a time. While it is busy, other non-key actions are ignored, not queued (my call).
- Leave about 30 ms between steps (my call).
- Unchecking Enabled, saving or exiting stops the remaining steps (my call).
- **Window check:** remember the front window when the gesture finishes or the hold fires. Check it before each step and between chunks of text. If it changed, stop.
- **After an Open step** the front window may change. The next key or text step uses the window then in front, and the check continues from there.
- A key step that changes windows, such as Alt+Tab, stops the rest. This is a stated limit.

### With the round 3 gestures

- **Delayed single tap:** the existing wait applies. If the window changes meanwhile, nothing runs. A toggle changes sides only when the tap runs.
- **Place:** popups open, and clicks inside Steps or Toggle land, where the gesture was made, as delayed clicks do now (my call).
- **Hold:** the action starts while the finger is down. Lifting it doesn't stop typing or close a popup. Blocking lasts until all fingers lift, as now. Picking needs a new touch; sliding the same finger doesn't pick (my call).
- **Touch in progress:** when a popup opens, any touch already on the pad is used up.
- **Held clicks:** send them before a popup opens, so they can't close it or land in it (my call). Send each shortcut or text chunk as one unit, so a held click can't split it.

### Open

- Windows opens the target as if double-clicked. `mailto:` works. Expand variables such as `%USERPROFILE%` (my call).
- On failure, show a notification naming the target and stop (my call).
- Risk: the new window may open behind the current one. See the early tests.

### Type text

- Send Unicode input, so accents and emoji work with any keyboard layout.
- A new line is Shift+Enter, which doesn't send in most chat apps. The checkbox adds one real Enter.
- Send long text in chunks. Never split an emoji or key press.

### Toggle

- Runs First, then Then, and so on. Memory is per gesture per zone, and resets on restart or save.
- It changes sides when an action starts, even if later stopped (my call). An ignored gesture doesn't change it.

### Popup

- A small list kept fully on that screen. Long names wrap. It never takes focus, so the text cursor stays put.
- It closes on a pick, an outside click, Esc, a front window change, turning CornerTap off or saving. An outside click still reaches its target (both my call).
- Esc is reserved only while it is open.
- After a pick, close first, then run with the window that was in front at opening. For a mouse click, first return the pointer (my call).
- **Zones pause while it is open:** no actions or blocking, except the block left by the opening gesture. A touch that starts while it is open never triggers a zone, even if the popup closes before the lift.
- That block lasts half a second after the lift, so a very fast pick may be ignored. If noticeable, end it once it has caught the opening gesture's own clicks.

## Security and privacy

- An ini can now make gestures open programs. The real risk is using someone else's ini, so the README warns about it.
- Saved text is plain text in the ini, and in `check.txt` after `--check`.
- CornerTap keeps no record of what it types or opens.

## Early hands-on tests

Try 1 and 2 in a throwaway build before the action work. If one fails, stop and tell the user.

1. **Popup focus:** over a text box in Firefox and an Office app, open by tap, delayed tap and hold. Pick by tap and press-click. Text must land in the box, no zone may fire, and lifting the held finger must not close it.
2. **Open in front:** open a program and a website, by tap and by hold. Check that they come to the front.
3. **Later, full build:** a new line and an emoji in a chat app and Notepad; the YouTube toggle; Esc and outside clicks.

## Testing

Add to `--check`. No test may open anything or send real input.

- **Clipped text:** build both windows off-screen, with normal display settings, long names, a long path, every gesture and action type, and the longest warning. Lay out at minimum, opening size and 2048x1112, at simulated 100%, 125% and 150%. Fail, naming the control, if text needs more room than it has, a control sticks out of a parent that doesn't scroll, or neighbors overlap. Skip only the "..." table. This replaces the "gesture names fit the list" check.
- **Old settings:** a version 4 sample gives the same key input, also after saving as version 5, and is backed up first.
- **Nested settings:** a toggle with steps and a popup with 11 choices survive save and reload, with new lines, backslashes, edge spaces, an emoji and the text "version=4".
- **Bad settings:** broken children, a one-sided toggle and misplaced types are dropped; the rest loads.
- **Typed text:** correct input for accents, an emoji, a new line and the final Enter.
- **Running,** with a pretend clock, window and sender: order is kept, a window switch stops the rest except after Open, a repeat while busy does nothing.
- **Toggle:** alternates, keeps gestures separate, resets on save.
- **Round 3:** a delayed tap runs a toggle once, a popup uses up the touch in progress, held clicks go out first.

Other existing checks must still pass. By hand, look at both windows at 100% and 150%.

## README update

- **Screenshot:** replace `docs/settings.png`, using sample settings only.
- **What it does:** the new actions, with the examples above.
- **Known limits:** no typing into administrator windows; toggles can get out of step; steps stop when the window changes; slow programs need a longer pause; a new line is Shift+Enter. Extend "Older versions".
- **Privacy:** saved text is plain text in the ini and `check.txt`, so no passwords. Don't use an ini from someone you don't trust.

## Left to the builder

- Class names, the action object's shape, layout containers and list control.
- Thread signaling, text chunk size, and how to notice a front window change.
- Exact spacing and label wording.
- How to bring opened windows forward, if test 2 shows it is needed.
