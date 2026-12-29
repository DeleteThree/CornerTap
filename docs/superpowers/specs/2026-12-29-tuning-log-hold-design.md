# Tuning, gesture log and mouse-button hold

Draft 2026-12-29, waiting for the user's approval. "(My call)" marks a choice the designer made that the user has not seen.

Replaces two points of `2026-12-28-roll-tap-design.md`: the single 70 ms roll minimum, and "adjustable timing" being left out.

## Intent

Gestures are sometimes misread, and the limits that decide them are fixed or shared by all finger counts. The user wants to see what a touch measured, change the limits per finger count, and look back at misreads. The user also wants to drag with a mouse button held: right-drag with the menu on release, left-drag, and middle-button scrolling.

**Goals**

- Every misread touch can be explained from the log or the "Last touch" line.
- Tap, roll, spacing and swipe limits are set per finger count.
- A hold gesture can hold down a mouse button until the user lifts.
- One version, including the roll fix already uncommitted in `CornerTap.cs`: fingers in the same report have no order, and the roll minimum is 25/40/70 ms for 2/3/4 fingers.

**Non-goals:** limits per app or profile; tunable hold time (500 ms), roll maximum (700 ms) or swipe time (500 ms); automatic tuning; charts; holding keyboard keys.

**Anti-goals**

- A button that stays down after the user has lifted.
- A log that slows the mouse or holds typed text or window titles.
- A practice window or recent-touch list. The user had one removed. "Last touch" stays one line.

**Constraints:** one C# file, .NET 4 `csc`, no libraries. Nothing slow in the mouse hook. Settings must still fit its minimum size and scale with DPI.

## Approaches

Where the limits go:

1. **A second tab in Settings. Chosen by the user.** One window, one Save.
2. A separate Tuning window. Leaves the first page alone, but adds a second window with its own save rules.

How a held button ends:

1. **Release on lift. Chosen by the user.** Matches a real button. Needs protection against lost lift reports.
2. Tap to release. Allows lifting mid-drag, but a forgotten tap leaves the button down.

## Limits

They apply to all profiles.

| Fingers | Tap max | Roll min | Spacing min | Swipe min |
|---|---|---|---|---|
| 1 | 350 ms | - | - | 7% |
| 2 | 350 ms | 25 ms | off | 7% |
| 3 | 350 ms | 40 ms | off | 7% |
| 4 | 350 ms | 70 ms | off | 7% |
| Range | 150-600 | 10-200 (my call) | 0 = off, to 40% (my call) | 5-25 |

- A touch uses the row of the most fingers it had down together. This holds everywhere a limit is read: judging the touch, blocking clicks, and waiting for a double tap.
- **Roll min:** time from the first to the last finger landing.
- **Spacing min:** the smallest sideways gap between fingers that are next to each other across the pad, where they landed, as a share of pad width. It only decides whether a tap counts as left-to-right or right-to-left.
- A touch that fails Roll min or Spacing min is judged as a plain tap, with that row's Tap max.
- Measured on the user's pad: two-finger rolls are about 19-22% apart and plain two-finger taps 10-13%. If Spacing is wanted for 2 fingers, 15-16% separates them. Three-finger rolls have gaps of about 12-13%, so they need a lower value.

## Settings window

- Two tabs: **Gestures** (today's content, minus the two sliders) and **Tuning & log**. The bottom bar stays below both, and Save covers both.
- Tuning & log, top to bottom:
  - The table above as number boxes, without the Range row. Roll and Spacing are blank for one finger. A note says "0 = off" for Spacing.
  - **Reset limits** puts the defaults in the boxes; Save still applies them (my call).
  - `Last touch: 2 fingers, 120 ms, roll 31 ms, spacing 20% -> left to right`
  - `[x] Keep a log for [7] days   [Open log]`. Days: 1-90 (my call).
- "Last touch" is judged with the values in the boxes, before saving, so a change can be tried at once. If nothing matched, it gives the reason, such as `-> nothing: 410 ms is over Tap max`. It shows swipe distance when the fingers moved.
- The live label on the Gestures tab stays as it is.
- Each tab scrolls if it does not fit.

## Gesture log

- `CornerTap.log`, plain text, next to the exe. One line per touch, written at the lift.
- Example (one line in the file):

  `2026-12-29 10:56:12.418  2 fingers  120 ms  roll 31 ms  spacing 20%  moved 1%  landed 0@.41,.60 31@.61,.58  -> 2-rollright, profile Default, ran Key`

- `landed` is milliseconds after the first finger, then x,y as shares of the pad.
- The end of the line is the gesture, profile and action type, or the reason nothing ran: over a limit (with value and limit), palm, no action set here, CornerTap in front, popup open, or switched off. If several apply, one is enough.
- A double tap, a hold and a tap that waited for a second tap get a second line when they run. A mouse hold also logs its release and the cause.
- Logged touches: all with two or more fingers, and one-finger touches that start where a one-finger gesture is set. Other one-finger pointer movement is skipped (my call).
- Never logged: window titles, app names, keys, typed text, or targets of Open. Profile names are logged, and those may name an app (my call).
- Lines older than the chosen days are removed at start, on the first line of a new day, and when Save changes the days. If the file passes 10 MB, the oldest half goes (my call). The user's test log grew about 14 KB in 25 minutes.
- Lines are queued and written on another thread, never from the hook. If writing fails, gestures carry on and the lines are dropped.
- Switching the log off stops new lines. The old file stays, and still ages out.
- **Open log** writes queued lines first, then opens the file in the default text program.
- The log is on with 7 days for new and upgraded installs, as in the sketch. (My call that this includes upgrades.)

## Holding a mouse button

**Setting it up**

- New action type **Hold mouse button**, with Left, Right or Middle.
- It works only directly on a Hold gesture (1-4 fingers), not inside Steps, Toggle or Popup. For another gesture, the dialog explains this and OK stays disabled.

**Using it**

1. Rest the finger(s) for 500 ms. The button goes down at the pointer. A one-finger hold first puts the pointer back where the touch began, as today.
2. Move one finger to drag. After a hold with more fingers, lift to one finger first; lifting the extra ones does not release the button.
3. Lift the last finger. The button goes up, and the program shows its menu or drops the item.

While the button is down:

- Pointer movement passes. Scrolling is blocked, because Windows turns two-finger movement into scrolling.
- Landing more fingers, or a palm, changes nothing. No other gesture runs.
- A real button press releases the held button, and that press is blocked (my call).
- A mouse hold does not start while another action is still running (my call).

**Never leaving it down**

One release routine handles every case and is safe to call twice.

| Case | What happens |
|---|---|
| Last finger lifts | Release |
| Lift report lost, then a new touch | After 2 s of silence, a report that does not continue the held touch releases first. The new touch then counts normally. |
| No report at all for 10 s, including a removed trackpad | Release (my call, see below) |
| Tray checkbox off, Save in Settings, exit | Release |
| Unhandled error or normal process end | Release, best effort |
| Lock, user switch, sleep | Release |
| Release fails, as on the lock or UAC screen | Repeat until Windows reports the button up, or the user presses a real button |

- **Why 10 s:** some pads stop reporting a finger that rests still. A short limit would drop a file mid-drag, or stop a middle-button scroll where the finger rests off-centre. Today's 2 s expiry must therefore not end a held touch by itself. The log shows whether the 10 s limit is ever reached.
- The timer keeps running while a button is down, since the 10 s check cannot depend on reports.
- **Not covered:** ending the process in Task Manager. Clicking that button once clears it. As today, input may not reach programs run as administrator.

**To prove first:** that Windows moves the pointer with the remaining finger after a multi-finger hold drops to one. Nothing measured so far shows this. Try it on the user's trackpad before building the rest of this part. If it fails, one-finger holds still work, and the user decides about the others.

## Settings file

`version=7`. New global keys, before the first profile:

- `tapms1`-`tapms4`, `swipemin1`-`swipemin4` (percent)
- `rollms2`-`rollms4`, `spacing2`-`spacing4` (percent, 0 = off)
- `log=1` or `0`, `logdays=7`
- Action value: `hold: left`, `hold: right` or `hold: middle`

Migration:

- An old `tapms` or `swipemin` fills all four counts. A numbered key wins over it, whatever the order. Only numbered keys are written.
- Missing or unreadable values get the default. Values out of range are clamped.
- A `hold:` action on any other gesture is ignored on load, like other broken lines.
- The first save copies the old file to `CornerTap.v6.ini`, following the existing backup pattern.
- An older CornerTap ignores the new keys and loses them if it saves. The README already warns about this.

## Self-tests (`CornerTap.exe --check`)

- **Limits:** each finger count uses its own row for tap, roll and swipe. A 2-finger roll at 20% passes and one at 12% becomes a plain tap with Spacing at 15%. Spacing off changes nothing.
- **Settings file:** a version 6 file gives four equal tap and swipe values and a `.v6.ini` backup. Version 7 survives save and load, including `hold:`. `hold:` on a tap is dropped.
- **Mouse hold,** with a fake sender: one press at the hold; lifting from two fingers to one keeps it down; the last lift gives exactly one release; so do a lost lift followed by a new touch, 10 s of silence, and disabling. Three seconds of silence, then the same finger, keeps it down.
- **Log:** line format for a match and for a reason; pruning by age and by size; an unwritable file does not throw.
- **Window:** extend the existing layout check to both tabs at its usual sizes and scales.

By hand on the trackpad: right-drag a file, left-drag a window, middle-scroll a page, each with one finger and with two; lock the screen mid-drag; change a limit and watch "Last touch".

## Left to the builder

- Class and control names, tab control styling, exact wording and widths.
- How landing positions are kept in the recognizer. It has x and time today; the log also needs y.
- How the log's queue and thread work, and how the release routine is wired to Windows events.
- README: the new tab, the new action, the log, and the privacy text, which now says CornerTap "doesn't record" touches. Make sure git ignores `CornerTap.log`.

Suggested split: plan 1 is limits, settings file, tab and log. Plan 2 is the mouse hold, starting with the trackpad test. Release both as one version.
