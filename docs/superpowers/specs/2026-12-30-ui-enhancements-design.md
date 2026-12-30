# Settings window, round two: design

Status: approved 2026-12-30, including the choices marked "(call)" (a designer's choice, not asked for).
Builds on `2026-12-29-ui-redesign-design.md` and `2026-12-30-windows-lock-design.md`. What is not named here stays.

## Goal

Priority is visible and set by dragging. Profile settings, zones and gestures, diagonals included, are all in view without hidden sections.

## Scope

The profile list, profile settings, app picker, zone list, gesture tabs and one shared control height.

Not in scope: new gestures (all four diagonals already exist for 1 to 4 fingers, under More gestures), changes to touch recognition, the Tuning & log page beyond control heights, dragging zones between profiles.

## Priority and data

- **Rule:** the top matching profile wins. "Most specific wins" goes away. A gesture the winner does not set in that spot still falls through to the next matching profile. Within a profile, the top zone wins, as now.
- **Default:** the file has no such thing today; a profile without apps or title is only shown as "Default". One profile now carries a marker, `default=1`. It has no apps and no title, and is always named Default. There is always exactly one.
- **File version 8.** Order in the file is the priority. The first Save of an older file keeps a `.v7.ini` copy, as earlier upgrades did.

**Upgrade.** A file with a version below 8, or none, is converted in memory when loaded:

1. Sort the profiles by the old rule: app and title, title, app, everywhere. Ties keep their file order. The same profile wins as before.
2. The everywhere profile named "Default" gets the marker; if there is none, the first everywhere profile. It is then shown as Default, so another name such as "Everywhere" is lost (call). Other everywhere profiles stay ordinary.
3. With no everywhere profile, an empty Default is added at the bottom. It does nothing until it has zones.

Version 8 files are never sorted. If one was edited by hand: the first marker counts, a missing Default is added at the bottom, and apps or a title on Default are ignored.

## Profile list

- One flat list, one line per profile, name only. The "All apps" and "Apps" headings go. The tooltip still tells the apps and title.
- Drag a row; a line shows where it will land. The list scrolls near its ends. Esc cancels.
- Keyboard: Alt+Up and Alt+Down move the selected row. Right-click, or the menu key, offers Move up, Move down, Duplicate and Delete.
- The moved profile stays selected. The new order counts after Save, like every change.
- Caption above the list: "Top one wins".
- When Default is above another profile, a note under the list says: "Default is above 2 profiles. Its gestures win over theirs in the same spot."
- **+ Add** puts the new profile at the top, so it works at once (call). **Duplicate** puts the copy just below the original (call). A copy of Default is an ordinary everywhere profile.
- Default cannot be renamed or deleted. Those controls are greyed, with the reason in a tooltip.

## Profile settings

Always shown above the pad, for the selected profile. The "Profile settings" button and the separate title go, as the Name field shows the name.

- Row 1: **Name**, **Active** [Everywhere / Selected Applications], the chosen apps, **Choose...**
- Row 2: **Only when the window title contains (optional)**, **Duplicate**, **Delete profile**.
- The app names are read-only text, cut with "..." and whole in the tooltip. They change only through the picker (call).
- Everywhere greys the apps and Choose. The names are kept, as now.
- For Default, both rows stay, greyed except Duplicate, with "Default applies everywhere".
- Save still refuses a Selected Applications profile without an app. It selects that profile and focuses Choose.
- The old help text goes. Its two-finger note moves to the 2 fingers tab.

## App picker

A dark dialog titled "Selected Applications". Left: **Known apps**. Right: **Selected**. Between them: **>** and **<**.

- Known apps: programs with an open window now, plus apps used in any profile (call). Each shows its process name and, if open, its window title. Selected apps are not repeated on the left.
- A filter box sits above the left list.
- Double-click or Enter moves the chosen row. Delete removes on the right. Several rows can be chosen at once.
- **Browse...** opens the Windows file window for `.exe` files and adds the file's name without ".exe". Only the name is matched, not the folder.
- Names already saved stay, even if the app is not running. Duplicates are dropped, ignoring case and ".exe".
- OK applies, Cancel changes nothing. The saved format is unchanged.
- A new profile still named "New profile" takes the first app's name, as now.

## Zone list

Right of the pad, about 180 wide and as high as the pad. It replaces the Zone drop-down.

- One line per zone, name only. The top zone is the top layer, on the pad and in use. The file already works this way.
- Dragging, Alt+Up/Down and the right-click menu work as in the profile list. The menu has Rename, Duplicate, Delete, Move up and Move down.
- F2 renames in place: Enter keeps, Esc restores.
- Under the list: **Add zone** and **...** with the same menu.
- Choosing in the list selects on the pad, and the other way round. Clicking a spot again still picks the next zone under it.
- The pad draws every zone in its layer order. The selected zone's outline and handles are drawn over all, so it can always be edited (call). Today the whole selected zone jumps to the front, which would hide the effect of sorting.
- New and duplicated zones go on top (call).
- With no zones, the "Add a zone to start" message takes the place of the pad and list.

## Gesture tabs

Four tabs, **1 finger** to **4 fingers**, replace More gestures and the split between common and other gestures.

- Each tab has every gesture for that number: **Taps** on the left (tap, double tap, hold, and the left/right taps from 2 fingers), **Swipes and edges** on the right (four straight, four diagonal; edges on 1 finger only). That is 15 rows on the first tab and 13 on the others. Rows never move.
- A tab shows how many gestures the zone sets: "2 fingers (3)". This keeps set gestures findable on tabs that are not open. If one of them is blocked by Windows or has an edge problem, the tab also shows the warning triangle, with the reason in the tooltip.
- The open tab stays the same when another zone or profile is picked, until the window closes (call). It starts on 1 finger.
- If the action editor moves an action to another number of fingers, that tab opens at that row.
- A tab above what the trackpad reports says "This trackpad reports up to N fingers." It stays usable.
- Keyboard: Left and Right on the tabs, Ctrl+Tab from anywhere on the page.
- Override, the banner and the edge notes work as they do now.
- A gesture Windows has shows, in place of the drop-down, what Windows does with it (greyed, read only): "Left-click", "Right-click", "Task view", "Switch apps" and so on, or "Windows custom action" when the setting does not name it. A diagonal swipe names both directions it may count as. The **Set by Windows** link stays. The saved action is kept, and the tooltip names it.

## Heights and sizes

- One height, 28 at 100% scale, for buttons, drop-downs, text and number fields, tabs, list rows and the control line of a gesture row. Text is centred on the same line in all of them. This holds on both pages and in the dialogs. Save and Close match too. A gesture row with a note keeps its second line.
- WinForms text boxes size themselves to their font, so they sit in a bordered frame of the shared height.
- Default window 1200x800, least 960x660. Unchanged.
- From top to bottom: settings, banner if any, pad with zone list, live line, tabs, gesture rows. The pad is up to 340 high, which it reaches at the default size with the banner. The gesture rows scroll on their own under the tabs, and start at the top on another tab, zone or profile. A shorter window shrinks the pad, keeping at least three rows in view, to 160 at the least; only then does the page scroll. Never sideways.
- Under 720 wide right of the sidebar, the two gesture columns stack, as now. The zone list stays beside the pad and narrows to 140.

## Edge cases

- A drop in the same place changes nothing and does not enable Save.
- With one profile (Default) or one zone, the move commands are greyed.
- Long names are cut with "..." and whole in the tooltip.
- An unsaved upgrade does not count as a change: opening and closing asks nothing.
- Lists stay real list controls, so screen readers read name and position. High contrast uses system colours for the selection and the drop line.

## Testing

Add to `--check`:

1. Upgrade: for profiles of all four old kinds, with ties and in mixed order, the winner is the same before and after. A second load changes nothing.
2. List order wins, including Default on top, and an unset gesture falls through.
3. Default: marker survives save and load; all upgrade cases above end with exactly one; it cannot be renamed or deleted.
4. Moving a profile and a zone changes the saved order. Both drag and keys call the same move.
5. Each of the 54 gestures is on exactly one tab, and the tab counts are right.
6. App picker: add, remove, browsed name, duplicates, Cancel.
7. Shared height, and nothing cut off, at the sizes and scales already checked.

Replace the old checks for most-specific-wins, sidebar grouping and More gestures. By hand, once: drag in both lists, and look at one `--shot` picture per plan. No other picture or mutation tests.

README: rewrite "Which profile is used", "The settings window", "Zones" and "Gestures and actions"; renew the picture.

## Delivery

Two plans. **A:** priority, upgrade, profile list, profile settings, app picker. **B:** zone list, gesture tabs, shared heights, README. The app works after each.
