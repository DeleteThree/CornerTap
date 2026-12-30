# CornerTap scrolling: design

Date: 2026-12-30. Revised the same day: Scroll is an action in the swipe drop-downs.

**(our call)** marks a choice made while writing this and not put to the user. *As X* names the existing feature a rule copies.

## Intent

The user wants CornerTap to do the scrolling Windows does today with two fingers, with control Windows does not give:

- Scrolling follows the fingers, as in Windows.
- Each zone can scroll with 2, 3 or 4 fingers, each with its own speed and coasting.
- Speeds can differ between zones in one profile, and between app profiles.

The user tried a throwaway test (`spike\ScrollSpike.cs`) and said "that was great". This brings its method into CornerTap. The test code is a reference, not a base to extend.

## Goals

- Match the feel of the test at the same settings.
- Make Scroll one more action, like **Hold left button**. Zones, layers, profiles, Windows locks, the INI file and the log work as they do now.
- Preset nothing. A swipe scrolls only where the user chose Scroll.

## Non-goals

- Diagonal, edge or one-finger scrolling, pinch to zoom, a reverse-direction setting.
- A profile-wide scroll setting. A user who wants the whole pad draws a zone that size.
- Changing Windows touchpad settings for the user.

## Anti-goals

- One touch must never both scroll and run another action, unless another finger lands (see below).
- Scrolling must never carry on after the user has moved to something else.
- An upgrade must never change what an existing setup does.

## Constraints

- One source file, C# 5, .NET Framework 4. No new dependencies.
- Nothing is sent from inside the mouse hook.
- The scrolling logic is testable with `CornerTap.exe --check`.

## Approaches

1. **Inside CornerTap, sending wheel input (chosen).** The test proved the feel, and zones and profiles already live here.
2. **A separate scrolling program.** Rejected. It would duplicate zones and profiles and clash with gestures.
3. **Simulated touch-screen input.** Rejected. It can select or drag by mistake.

## The Scroll action

Scroll is a new action type with two values, speed and coasting.

- It works only on **Swipe up, down, left and right** with 2, 3 or 4 fingers. Diagonal swipes, edge swipes and 1 finger do not offer it. *As Hold mouse button, which works only on Hold gestures.*
- It cannot be a step, a toggle side or a popup choice. *As Hold mouse button.*
- Each row carries its own action, so each has its own speed and coasting. To scroll both ways from either direction, set Scroll on both rows.

## Settings window

```
2 fingers - Swipes and edges
  Swipe up     [ Scroll, speed 2500, coasting 325 ms  v ]  Edit
  Swipe down   [ Scroll, speed 2500, coasting 325 ms  v ]  Edit
  Swipe left   [ Alt+Left                             v ]  Edit
  Swipe right  [ Alt+Right                            v ]  Edit

Action editor
  Action     [ Scroll  v ]
  Speed      [ 2500 ]
  Coasting   [  325 ] ms
  Follows your fingers until you lift them. Coasting 0 stops at once.
```

- The four rows gain **Scroll...** in the drop-down. It opens the action editor. *As the other choices ending in "...".*
- The row shows the action's label and has **Edit**. *As every action with details.* There are no number boxes on the row, because no row has them.
- **Speed** is 500 to 10000 and starts at 2500. **Coasting** is 0 to 1000 ms and starts at 325. These are the test's values. They are number boxes, *as Seconds for a pause*.
- With an unsuitable gesture chosen in the editor, the note reads "Only works on a straight swipe with 2, 3 or 4 fingers." and **OK** is off. *As Hold mouse button.*
- Tab counts, **Nothing**, and moving an action to another gesture need no change.

## Which action runs

- A movement gives the same swipe names as today, judged from where the fingers started: a diagonal first when it is within 22.5 degrees of one, then the straight direction. The existing lookup finds the action: profiles in list order, then zones from the top. *As any swipe.*
- If the action found is Scroll, scrolling starts. Otherwise nothing happens yet, and the swipe is judged at lift as today.
- **A diagonal with an action:** a slanted movement does not scroll. The diagonal fires at lift, as today, and the touch does not scroll later even if the fingers straighten.
- **An empty diagonal:** it falls back to the straight direction, as today, so it scrolls. *As any swipe.*
- **Once scrolling:** curving the fingers never fires a diagonal.
- **Later start beside a diagonal:** where a diagonal next to that direction has an action, the angle is judged at 3% of the pad height, not 1.2%, so that it is read reliably **(our call)**. Elsewhere scrolling starts as in the test.
- An unset or locked row falls through to the zone below. So a small zone can set only **Swipe up**, and **Swipe down** still comes from a larger zone under it. *As any swipe.*
- The zone where the fingers start decides, even if they leave it. *As any swipe.*

## Scrolling

- **Start:** when the fingers have moved 1.2% of the pad height, the test's value (3% beside a set diagonal, see above). Movement up to then is sent at once, so nothing is lost. There is no time limit. A swipe's 500 ms limit applies only to swipes judged at lift.
- **Direction:** once started, it follows the fingers both ways along that axis, with the starting row's settings, until lift. The opposite row's action does not run. With Scroll only on **Swipe up**, a scroll must begin upward but can then go down.
- **Speed:** wheel units sent for a movement of the full pad height. 120 units is one mouse wheel notch. Fractions carry over, so slow movement is not lost.
- **One result:** a touch that scrolls is used up. It runs no tap, double tap, roll, hold or swipe. *As a touch taken by a popup.*
- **Holds:** a hold set there still runs after 500 ms of rest, and that touch does not scroll. *As holds and swipes now.*
- **Another finger lands:** the scroll ends without coasting, and the touch is judged again from there with the higher count. *As now: a touch counts as the most fingers it had down, measured from when the last one landed.* So a late third finger still gives a 3-finger swipe or scroll. A few wheel units may already have been sent.
- **A finger lifts:** the scroll ends and coasting starts. Remaining fingers do nothing more. *As now: movement is not measured once a finger lifts.*
- **Resting fingers:** the scroll waits and continues when they move, even if the trackpad went quiet. *As Hold mouse button.*

## Coasting

- The starting speed is measured over the last 80 ms before lift. It then falls away smoothly. The coasting time is how long it takes to fall to about a third.
- There is no coasting at 0, or if the fingers rested 50 ms before lifting.
- Any touch on the pad stops it, as in the test.

## What ends a scroll or a coast

- *As Hold mouse button:* a mouse button press, lock, sign-out, sleep, exit, switching CornerTap off, saving settings, or 10 seconds without trackpad reports. The button press itself goes through.
- *As Steps:* a change of front window.

None of these start coasting.

A scroll does not start while a popup is open, while an action holds a mouse button, or while another action is still running. *As Hold mouse button.* The touch is then used up, and the log gives the existing reason.

## Windows settings

The existing swipe locks apply with no change.

| Fingers | Must be changed in Windows |
|---|---|
| 2 | "Drag two fingers to scroll" off |
| 3 | Three-finger swipes set to "Nothing" |
| 4 | Four-finger swipes set to "Nothing" |

A locked row shows what Windows does, keeps the user's action, and has **Set by Windows**. There is no **Override**. *As any swipe.*

## Where the scrolling goes

- The front app chooses the profile. *As any gesture.*
- Windows chooses the window that receives the wheel. Normally that is the one under the pointer, even if it is not in front. The front app's speed still applies.
- CornerTap's scrolling carries its own tag, so the hook's wheel blocking lets it pass. *As all input CornerTap sends.*

## CornerTap's own window

Scroll works there, as the one exception to "no actions while this window is in front" (the user's choice). Only the **Default** profile's zones apply, since app profiles never match CornerTap. Other actions still do not run there. The window's own note says scrolling is the exception.

## Config file

```
version=9
3-up=scroll: 2500
3-up.coast=325
```

- One line for the action and a sub-line for the extra value. *As `text:` with `.enter`, and `hold: left`.*
- An unreadable or out-of-range speed or coasting drops the action. So does Scroll on a gesture that does not allow it. *As `wait:` and `hold:`.* A missing `.coast` line means 0 **(our call)**.
- The version rises to 9, and the first **Save** keeps the old file as `CornerTap.v8.ini`. *As when the earlier actions were added, in versions 5 and 7.*
- The profile re-sort in `Upgrade()` must still run only for files below version 8. Running it on a version 8 file would undo the user's profile order.
- An older CornerTap drops Scroll actions if it saves. *As the README already says for newer actions.*

## Log and live line

- A scrolling touch gets one normal line at lift, ending for example `-> 3-up, profile Default, ran Scroll`. *As any gesture.*
- The live line and **Last touch** need no change.

## Known limits

- Windows does not let CornerTap scroll windows running as administrator, unless CornerTap does too.
- Some older programs ignore small wheel steps or scroll in jumps.
- With Windows two-finger scrolling off, two fingers scroll nothing where Scroll is not set.
- Holding Ctrl while scrolling or coasting zooms in many apps, as with any wheel.
- Where Scroll is set, a tap that slides more than 1.2% scrolls a little instead. Still 3-finger taps in the log sample moved 0.4% or less. The sample had no 2 or 4 finger taps.
- With Scroll on up and down and keys on left and right, a sideways swipe that begins with a small vertical movement scrolls instead.

## README

- Add a **Scrolling** section, modelled on **Holding a mouse button**: what it does, which gestures it works on, speed and coasting, what ends it.
- In **Gestures Windows uses**, give the setting to change for each finger count and how to change it back.
- Add the known limits above.

## Testing

Put the scrolling logic in a class with no Windows calls. It takes finger positions and times and gives wheel steps. Add to `--check`:

1. **Movement:** units for a full-height movement, sign both ways, fixed axis, carried fractions.
2. **Lookup:** Scroll in an upper zone, an unset row falling through, a set diagonal blocking the scroll, an empty one falling back to it, no diagonal once scrolling, a Windows lock, and an app profile ahead of Default.
3. **One result per touch:** a scroll runs nothing else. A still tap, a hold and a key swipe still run and send no wheel. Reversing does not run the opposite row.
4. **Fingers:** a third finger landing during a 2-finger scroll, one finger lifting first, and a rest long enough for the trackpad to go quiet.
5. **Coasting and ends:** coasts after a flick, not after a rest or at 0. Nothing is sent after any of the listed ends.
6. **Config:** Scroll survives save and load, bad values and wrong gestures are dropped, and a version 8 file keeps its profile order and gets its copy.
7. **Settings:** Scroll is offered only on the allowed rows, and the editor keeps its values and turns **OK** off for other gestures.

By hand, in the user's own apps: feel compared with the test, quick 2, 3 and 4 finger taps where Scroll is set, and sideways key swipes beside a vertical Scroll. If those misfire, raise the 1.2% start.

## Left to the builder

- Class and method names, and how coasting is timed. It should step about every 8 ms, off the window thread, and only while coasting. Stopping must be safe between threads.
- The speeds at which a coast is worth starting and ends. The test used 200 and 40 units a second.
- The horizontal scale. The test used a pad shape of 1.6. Do not change the recognizer's `Tall`, which gestures depend on.
- How a used-up touch becomes free again when another finger lands.
