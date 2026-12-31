# CornerTap

Turn parts of your Windows trackpad into custom buttons and swipe areas, with different actions for different apps and websites.

For example, on YouTube you can tap the bottom corners to change the playback speed and swipe between them to skip back or ahead.

![CornerTap settings window](docs/settings.png)

## What it does

- **Zones:** draw areas on a picture of your trackpad, then move and resize them.
- **Gestures:** with one to four fingers: tap, double tap, hold, and swipes left, right, up, down and diagonally. With one finger, also swipes in from the left, right, top or bottom edge.
- **Directional taps:** with two to four fingers, put them down one after another for **Tap left to right** or **Tap right to left**.
- **Actions:** any key or shortcut, left, right or middle mouse click, or common actions such as volume, play/pause, switching tabs and the F13 to F24 keys.
- **Hold mouse button:** rest, then drag while the left, right or middle button stays down.
- **Scroll:** swipe with two, three or four fingers and the page follows them, with your own speed and coasting.
- **Open:** a program, folder, file or web address. Tap a corner to open your email.
- **Type text:** tap a corner to type your home address.
- **Steps:** several keys, texts and openings in a row, with pauses between them.
- **Toggle:** two actions taken in turn. Tap once for YouTube at 2x, tap again for normal speed.
- **Popup:** a menu of your own choices. Tap for a menu of five saved replies, and pick one.
- **Profiles:** use different zones everywhere, in chosen apps, or only when the window title contains certain text. Drag them into the order you want them tried.
- **Live view:** see your fingers and the last gesture it detected in the settings window.
- **Gesture warning:** Settings locks the gestures Windows already uses and tells you when one of yours is turned off.

## Requirements

- 64-bit Windows 10 or 11
- A precision touchpad. If Windows shows gesture options in its touchpad settings, you most likely have one.
- .NET Framework 4, which is included with Windows

So far it has only been used on one Windows 10 PC, with a trackpad that identifies itself as an Apple Magic Trackpad 2 and uses Microsoft's built-in driver. Reports from other hardware are welcome.

## Install

1. Download [CornerTap.exe](https://github.com/DeleteThree/CornerTap/releases/latest/download/CornerTap.exe) and put it in a folder you want to keep. It saves its settings in `%LOCALAPPDATA%\CornerTap`, so every copy and every new version uses the same ones. If there are none there yet, it first copies a `CornerTap.ini` found next to itself.
2. Run it. The settings window opens the first time, with a sample YouTube profile.

Windows may warn that the app is from an unknown publisher, because it isn't signed.

### Build it yourself

If you'd rather not run a downloaded app, choose **Code > Download ZIP**, unzip it and double-click `build.cmd`. It creates `CornerTap.exe` using the compiler that comes with Windows.

### Using it

CornerTap runs in the notification area near the clock. Double-click its icon to open the settings, or right-click it to turn it off or exit.

### Run as administrator

Tick **Run as administrator** so that gestures, such as two-finger scrolling, also work over windows that run as administrator, such as Task Manager.

- Windows asks for permission once. CornerTap then restarts, and the box takes effect without **Save**.
- It copies itself to `%ProgramFiles%\CornerTap`, which only an administrator can change. Only that copy runs elevated. A scheduled task starts it without asking again, at sign-in if that box is ticked. Your settings and log stay where they were.
- What your gestures open (programs, files, links, commands) still runs without administrator rights.
- When you start a newer build, Windows asks once to update the copy. If you say no, it runs without the rights and the box says so.
- Unticking it removes the task and the copy.
- Your own account must be an administrator. Typing another account's password does not work.

To remove CornerTap, uncheck **Run as administrator**, then uncheck **Start CornerTap when I sign in to Windows**, save, exit the app and delete its folder. To remove your settings and log too, delete `%LOCALAPPDATA%\CornerTap`.

### The settings window

The sidebar on the left lists your profiles in the order they are tried: **Top one wins**. Click a profile to set it up, or point at it to see where it is active. **+ Add** puts a new one at the top. Below the list are **Tuning & log**, **Start CornerTap when I sign in to Windows**, **Run as administrator** and a link to Windows' touchpad settings. **Save** applies everything.

To change the order, drag a profile, or select it and press **Alt+Up** or **Alt+Down**. Right-click it for **Move up**, **Move down**, **Duplicate** and **Delete**.

A profile's settings are always shown at the top of its page:

- **Name**.
- **Active:** **Everywhere** or **Selected Applications**. **Choose...** picks the applications: move them from **Known apps** to **Selected**. Known apps are the ones that have a window open and the ones your profiles already use. **Browse...** adds another program.
- **Only when the window title contains (optional):** separate several texts with `;`.
- **Duplicate** and **Delete profile**.

**Default** applies everywhere. You can move it like any other profile, but you can't rename or delete it, or limit where it is active.

### Zones

The picture shows your trackpad. Click a zone to pick it. Drag it to move it, or drag an edge or corner to resize it. Where zones overlap, click again to pick the next one.

The list beside the picture shows the profile's zones. The top one is the top layer: where zones overlap, it wins. A gesture it has no action for goes to the zone below.

- **Add zone** puts a new zone at the top.
- Drag a zone in the list, or press **Alt+Up** or **Alt+Down**, to change its layer.
- Press **F2** to rename it. **Enter** keeps the name, **Esc** brings the old one back.
- The **...** button, or a right-click in the list, has **Rename**, **Duplicate**, **Delete**, **Move up** and **Move down**.

To move a zone with the keys, click the picture or Tab to it:

- **PageUp** and **PageDown** pick a zone.
- The arrows move it by 1% of the trackpad.
- **Shift** and the arrows move its right or bottom edge.

### Gestures and actions

There are four tabs, from **1 finger** to **4 fingers**. A tab shows all the gestures for that number of fingers: **Taps** in one column, **Swipes and edges** in the other. **Ctrl+Tab** and **Ctrl+Shift+Tab** go from tab to tab.

A tab shows how many of its gestures the zone has set, such as **1 finger (3)**. A warning triangle on it means one of them has a problem. Point at the tab to see which.

Each gesture has a row. Choose what it does from the drop-down. **Nothing** clears it.

Choices ending in **...** open the action editor. When a row has an **Edit** button, it opens the editor again. At the bottom of the editor, **Use for** moves the action to another gesture.

### Set by Windows

When a Windows touchpad setting uses a gesture, Windows wins. The gesture's row is greyed out and shows what Windows does with it, such as **Task view** or **Left-click**, in place of the drop-down. A choice made for each swipe direction in Windows shows as **Windows custom action**. CornerTap does not run its own action or block anything for it. An action you saved is kept; point at the row to see it.

- **Set by Windows** opens Windows' touchpad settings. Point at the row to see what to change there. Once you change it, the gesture works again within a second, without restarting CornerTap.
- **Override** is offered on every such row. A warning comes first: **Proceed Anyway** unlocks that gesture in that zone, **Cancel** changes nothing, and **Open Windows touchpad settings** takes you to Windows without overriding. CornerTap then blocks the click or scrolling Windows would make for it, but not Windows' own actions such as Task view, Search or volume, so this gesture and similar ones may not work as you expect.
- **Undo override** on an overridden row locks it again and keeps your action. Choosing **Nothing** also removes the override. Both changes apply when you save.

To use **Scroll**, change this Windows setting first. **Set by Windows** on the row takes you there.

| Fingers | Change in Windows | To change it back |
|---|---|---|
| 2 | Turn off **Drag two fingers to scroll**. | Turn it on again. |
| 3 | Set three-finger swipes to **Nothing**. | Choose your old setting again. |
| 4 | Set four-finger swipes to **Nothing**. | Choose your old setting again. |

For three and four fingers, note the old setting before you change it. It affects all swipe directions.

### Holding a mouse button

**Hold left button**, **Hold right button** and **Hold middle button** keep that button down while you drag. They only work on a **Hold** gesture.

1. Rest your fingers in the zone until the button goes down. That takes half a second, unless you change **Hold wait** under [Tuning](#tuning).
2. Drag. With one finger, Windows moves the pointer as usual. With two or more fingers still down, CornerTap moves it, following their average: a move across the whole trackpad is about the width of the main screen, faster or slower with Windows' pointer speed setting. It does not speed up with quick movements. For normal pointer behaviour, lift all but one finger. Dragging with three or four fingers has not been tested on a trackpad.
3. Lift the last finger. The button is released. A right-drag shows its menu then. A middle-drag scrolls where the program supports it.

While the button is held, scrolling is blocked and no other gesture runs. Pressing any mouse button releases it, and that press does nothing else. It is also released when you lock the PC or it sleeps, when you turn CornerTap off or exit it, when you save settings, and after 10 seconds without any report from the trackpad.

If you have swapped the mouse buttons in Windows, **left** and **right** mean the physical buttons, as they do for the **Left click** and **Right click** actions.

### Scrolling

**Scroll** makes the wheel follow your fingers. It works only on **Swipe up**, **Swipe down**, **Swipe left** and **Swipe right**, with two, three or four fingers. It can't be a step, a toggle side or a popup choice.

First [change the Windows setting](#set-by-windows) for that number of fingers. Then choose **Scroll...** from a row's drop-down.

| Setting | What it means | Default | Range |
|---|---|---|---|
| **Speed** | How far it scrolls when your fingers cross the whole height of the trackpad. 120 is one notch of a mouse wheel. | 2500 | 500 to 10000 |
| **Coasting (ms)** | How long scrolling carries on after you lift. This is the time it takes to slow to about a third. 0 stops at once. | 325 | 0 to 1000 |

Each row has its own speed and coasting. So zones and profiles can scroll differently.

**Starting**

- Put your fingers in the zone and swipe. Scrolling starts after a short movement: 1.2% of the trackpad's height. There is no time limit.
- It then follows your fingers both ways, up and down or left and right, until you lift. It uses the settings of the row that started it. With **Scroll** on **Swipe up** only, start upward. You can then go down.
- The zone where your fingers start decides, even if they leave it.
- You can rest your fingers and then carry on. A **Hold** set in the same spot still runs once your fingers have rested for the **Hold wait**, and that touch then does not scroll.
- A touch that scrolls does nothing else: no tap, hold or swipe.
- Add a finger and the scroll ends. The touch is then judged again with the new number of fingers, and can start a new scroll.
- It does not start while a popup is open, a mouse button is down or another action is still running.

**Diagonals**

- If a diagonal swipe has an action in that spot, a slanted movement runs the diagonal when you lift. It does not scroll.
- If the diagonal is empty, the movement scrolls up, down, left or right.
- Beside a diagonal with an action, you have to move 3% before scrolling starts, so the direction can be told apart.
- Curving your fingers while scrolling never runs a diagonal.

**Stopping**

- Lift a finger. The scroll ends and coasts. It does not coast if your fingers rested just before you lifted. The fingers still down do nothing more.
- Touch the trackpad to stop coasting.
- Press a mouse button. That ends a scroll or a coast, and the press still goes through.
- It also ends, without coasting, when the active window changes, when you lock the PC, sign out or it sleeps, when you turn CornerTap off or exit it, when you save settings, and after 10 seconds without any report from the trackpad.

While your fingers are scrolling, the pointer is held still and other wheel scrolling is blocked. This includes a separate mouse.

Windows sends the scrolling to a window of its choice, normally the one under the pointer. The speed is still the one set for the active window's profile.

**Scroll** also works while CornerTap's own window is in front, using the **Default** profile only. Other actions don't run there.

#### Apps that only move when you lift

Some apps, Excel among them, do not redraw CornerTap's scrolling while your fingers are moving. The page moves only once you lift. Let Windows scroll there instead:

1. Keep **Drag two fingers to scroll** turned on in Windows. CornerTap then leaves two-finger scrolling to Windows, shown as **Set by Windows**.
2. For each app where you want CornerTap's speed and coasting, add a profile with **Scroll** on **Swipe up** and **Swipe down**, and use **Override** on both rows.
3. In Firefox, also set `apz.windows.use_direct_manipulation` to `false` in `about:config` and restart it. Otherwise Firefox follows Windows' scrolling at the same time as CornerTap's.

Apps without such a profile scroll at Windows' own speed.

### Tuning

Click **Tuning & log** in the sidebar. It sets how CornerTap reads your fingers and whether touches are logged. Change a limit only if a gesture misfires. Click a profile to go back.

Each limit has its own value for one, two, three and four fingers. A touch uses the values for the most fingers it had down at once.

| Limit | What it means | 1 finger | 2 fingers | 3 fingers | 4 fingers | Range |
|---|---|---|---|---|---|---|
| **Longest tap (ms)** | A touch that lasts longer than this is not a tap. Raise it if taps are ignored. | 350 | 350 | 350 | 350 | 150 to 600 |
| **Hold wait (ms)** | How long the fingers rest before a **Hold** runs. Raise it if you hold by accident. | 500 | 500 | 500 | 500 | 200 to 1500 |
| **Swipe length (%)** | How far the fingers must move for a swipe, as a share of the trackpad's width. Lower it if swipes are missed. | 7 | 7 | 7 | 7 | 5 to 25 |
| **Side-to-side tap: time (ms)** | For **Tap left to right** and **Tap right to left**: the least time from the first finger landing to the last. Lower it if they are missed, raise it if plain taps count as them. | - | 25 | 40 | 70 | 10 to 200 |
| **Side-to-side tap: finger gap (%)** | For the same two gestures: the smallest sideways gap between neighbouring fingers, as a share of the trackpad's width. 0 turns it off. Lower it if they are missed, raise it if plain taps count as them. | - | 0 | 0 | 0 | 0 to 40 |

A touch that is under either side-to-side limit counts as a plain tap. A tap from one side to the other can last up to 700 ms, whatever **Longest tap** says.

**Reset limits** puts the defaults back in the boxes. Click **Save** to apply them.

**Last touch** shows your latest touch on a small trackpad:

- a numbered dot where each finger landed, in order
- an arrow if the fingers moved
- the narrowest sideways gap between two fingers

Beside it are the gesture's symbol and name, or why it counted as no gesture. A touch that scrolled is shown as its swipe, marked **(scrolled)**.

Below it is what that gesture would run in each profile: the profile, the zone, and the gesture. The profile that was in front at that touch is marked **(in front)**. **Set by Windows** means Windows has the gesture.

Under that is a table of what was measured, your limit, and ✓ or ✗ for each. It uses the values in the boxes, so you can try a change before you save it.

## The log

CornerTap writes a log to `CornerTap.log`, in `%LOCALAPPDATA%\CornerTap` with the settings. It is on by default and keeps 7 days; you can choose 1 to 90, or turn it off, on the **Tuning & log** page. Turning it off stops new lines, and the old ones are still removed as they age. If the file passes 10 MB, the oldest half is dropped. **Open log** opens it.

Every touch with two or more fingers is logged. A one-finger touch is logged only if it starts in a zone that has a one-finger gesture in a profile that applies to the active window.

Each touch gets a line when the fingers lift:

```
2026-12-29 14:03:07.412  2 fingers  120 ms  first-to-last 31 ms  gap 20%  moved 1%  landed 0@.41,.60 31@.61,.58  -> 2-rollright, profile Default, ran Key
```

- The date and time.
- The number of fingers and how long the touch lasted.
- `first-to-last`: the time from the first finger landing to the last. `gap`: the smallest sideways gap between neighbouring fingers. Neither is shown for one finger.
- `moved`: how far the touch moved.
- `landed`: for each finger, milliseconds after the first one, then `@` and where it landed: across and down, from 0 (left or top) to 1.
- After `->`: the gesture, the profile and the type of action that ran, or why nothing ran, such as `400 ms is over Longest tap 350` or `no action set here`.

A double tap, a hold, or a tap that waited to see whether a second one followed can add a second line, starting with `->`, when it runs.

When a held mouse button is released, a line says why, such as `-> released left button: fingers lifted`.

## Which profile is used

If more than one profile fits the active window, the one highest in the list wins. If it has no action for a gesture in that spot, the next one that fits is used. This goes for **Default** too: profiles below it are used only where it has no action.

So put the narrow profiles, such as one for a single website, above the broad ones. When there are profiles below **Default**, a note under the list says so.

Settings saved by an earlier version are converted so that the same profiles keep winning. Their order becomes: app and window title, window title only, app only, everywhere. A profile that applied everywhere becomes **Default**, the one already called that if there is one. If none did, an empty **Default** is added at the bottom.

## Known limits

- **Gestures Windows uses:** they are locked while the Windows setting is on, unless you override one. CornerTap then blocks a click or scrolling from Windows, but not its own actions such as Task view, Search or volume. That covers one-finger taps (**Tap with a single finger to single-click**), two-finger taps (**Tap with two fingers to right-click**), two-finger swipes (**Drag two fingers to scroll**), roll taps (**Pinch to zoom**) and three- and four-finger gestures (set them to "Nothing" in Windows). See **Set by Windows**. The action editor greys the same gestures. CornerTap changes no Windows settings.
- **One-finger swipes:** the pointer is held still for up to half a second when a touch starts in a swipe zone.
- **Double taps:** where one is set, single taps wait 0.3 seconds, and tap-and-drag does not work.
- **Clicks near a double tap:** where both a tap and a double tap are set, a press within the **Longest tap** time of touching is blocked, like any click in a tap zone, so it cannot drag. Rest a little longer before pressing. Where only a double tap is set, a click made during a touch or while a tap waits is held for a moment and delivered afterwards. Press-and-drag still works: the press goes through once the finger moves or stays down. Ctrl or Shift clicks may lose the modifier.
- **Holds:** a finger resting on the trackpad can trigger one.
- **Edge swipes:** the zone has to reach that edge of the trackpad.
- **Four fingers:** some trackpads cannot report four.
- **Older versions:** an older CornerTap ignores the order of your profiles, and drops the newer gestures, actions and settings if it saves the settings. The first time this version saves over an older format, it keeps a copy of the old file. Over the previous format, the copy is `CornerTap.v8.ini`.
- **Older programs:** some ignore small scroll steps, or scroll in jumps.
- **Two fingers:** with **Drag two fingers to scroll** off in Windows, two fingers scroll nothing where **Scroll** is not set.
- **Ctrl while scrolling:** holding Ctrl while scrolling or coasting zooms in many apps, as with any mouse wheel.
- **Sliding taps:** where **Scroll** is set, a tap that slides more than 1.2% of the trackpad's height may scroll a little instead.
- **Sideways swipes beside Scroll:** with **Scroll** on **Swipe up** or **Swipe down** and keys on **Swipe left** and **Swipe right**, a sideways swipe that begins with a small vertical movement scrolls instead.
- **Administrator windows:** Windows blocks typing into windows that run as administrator. It also blocks scrolling them, unless CornerTap runs as administrator too: tick **Run as administrator**. Without that, a held mouse button may not reach them either. After a drag there, the release may stay pending, and new holds are refused until another window is in front.
- **Ending CornerTap from Task Manager:** while it holds a mouse button, this can leave the button down. Click that button to clear it.
- **Toggles:** CornerTap only remembers what it did last, so a toggle can get out of step with the app.
- **Steps:** they stop when the active window changes, including when a step such as Alt+Tab changes it.
- **Slow programs:** after opening one, you may need a longer pause before the next step.
- **New lines in typed text:** they are sent as Shift+Enter, which doesn't send the message in most chat apps.
- **Taps:** clicks are blocked for half a second after a zone tap, so the tap doesn't also click. This includes clicks from a mouse.
- **Websites:** these are recognized by window title only, not by address.
- **Text boxes:** if you're typing, an action that sends a letter will type that letter.

## Privacy

CornerTap reads touch positions, the active window's title and app name, and system-wide mouse events, which it uses to block unwanted clicks, scrolling and pointer movement. Settings are stored in `%LOCALAPPDATA%\CornerTap\CornerTap.ini`.

The [log](#the-log) is on by default. It holds touch timings and positions, gesture names, profile names and action types, plus the reason when nothing ran. It never holds window titles, app names, keys, typed text or what **Open** opens. It stays on this PC: CornerTap has no network code.

Text you save to be typed is plain text in `CornerTap.ini`, its backups and `check.txt`, so don't save passwords. A settings file can make gestures open programs, so don't use one from someone you don't trust.

## Self-check

Run `CornerTap.exe --check` to test gesture detection, profiles and settings with simulated touches. The results are written to `check.txt`, which also includes a copy of the settings in the `CornerTap.ini` next to the app, or the sample ones if there is none. It does not read or change your saved settings in `%LOCALAPPDATA%`.

## License

[MIT](LICENSE)
