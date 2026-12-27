# CornerTap round 1: conflict warnings and practice view

Update 2026-12-27: the practice window and recent-touch list were removed at the user's request; only the gesture warning remains.

Items marked (D) are the designer's calls, not the user's.

## Intent

CornerTap fails silently. One swipe was ignored because it started 1% below a zone. Another lasted 58 ms and did nothing. The user could not see why. The code has no minimum-time rule, so 58 ms itself was not the cause. Windows can also act on the same three-finger gesture, and only static text says so.

## Goals

- Warn in Settings when a configured gesture clashes with a Windows gesture, and open the right Windows page.
- Explain any touch in a practice window, sending nothing.
- Show about 20 recent real touches from other apps, with the outcome and reason.

## Non-goals

- New gestures or actions (rounds 2 to 4).
- Fixing the "works only while a diagnostic recorder runs" report. This round only gathers evidence.
- Changing which gestures fire, or any threshold.

## Anti-goals

- Never write Windows settings.
- Never write touches or window titles to disk, the ini, `check.txt` or a network.
- No tray notices or pop-ups about conflicts.
- No second copy of the gesture rules, or explanations could differ from real behavior.

## Constraints

- One file, `CornerTap.cs`, built by `build.cmd` with the .NET Framework 4 compiler. No new dependencies.
- Keep the uncommitted mouse click changes in `CornerTap.cs` and `README.md`.
- No change to the ini format.
- Settings edits still reach real touches only on Save.

## Approaches

**Conflict warnings.** Picked by the user: a live banner in Settings. Small and never nags, but unseen while Settings is closed. Not picked: adding a tray notice (can nag), or warning while assigning an action (misses existing setups).

**Practice view.** Picked by the user: a separate window plus recent real touches. It explains failures in real use, but holds window titles in memory. Not picked: expanding the live line in Settings (no room, no window choice), or a practice window alone (says nothing about real use).

## Behavior

### One shared judge

One function decides the outcome of a finished touch. Real touches and practice both use it. It takes the touch, a config and the target window, and returns the gesture, profile, zone, action and one reason. It has no side effects.

The first matching reason wins:

| Reason | Example text |
|---|---|
| Turned off (real touches only) | CornerTap is turned off |
| Too many fingers | 4 fingers; up to 3 are supported |
| Held too long for a tap | Held 480 ms; the longest tap is 350 ms |
| Moved too little | Moved 5%; the shortest swipe is 7% |
| Too slow | Took 700 ms; the longest swipe is 500 ms |
| Wrong window | Would fire in profile "YouTube", which doesn't match this window |
| Outside zones | Started 1% above "Bottom center" |
| No action | "Bottom center" has no action for two-finger tap |
| Fired | Sent "l" (real) or Would send "l" (practice) |

- Movement is the value the recognizer compares with its limit, so vertical movement is already scaled.
- "Outside zones" names the nearest zone that has an action for this gesture in a matching profile. Beyond 10% it says only "Not in a zone" (D).
- "Sent" does not claim the app accepted it.
- Real touches keep today's order of work: decide, block clicks or scrolling, send. Recording comes last, so a recording fault cannot stop an action.

### Conflict banner

It replaces the three-finger paragraph on the right side of Settings. The other help text and link stay.

```
+------------------------------------------------+
| ! Windows also uses three-finger swipes.       |
|   Both will happen in: YouTube > Bottom center |
|   In Windows, set three-finger swipes to       |
|   "Nothing". This affects all directions.      |
|   [Open touchpad settings]                     |
+------------------------------------------------+
```

| Configured in any profile | Windows value | Result |
|---|---|---|
| Three-finger tap | `ThreeFingerTapEnabled` not 0 | Warning |
| Three-finger swipe | `ThreeFingerSlideEnabled` not 0 | Warning |
| Either of these | Value missing or unreadable | "Can't tell if Windows also uses this. Check its touchpad settings." |
| Two-finger swipe | `PanEnabled` not 0, or missing | Mild note: some apps may still scroll. No advice to turn scrolling off |
| One-finger gestures, two-finger tap | Any | Nothing; CornerTap already blocks those clicks |

- The banner uses the edited settings, including unsaved ones. It rechecks after each edit and whenever Settings comes to the front.
- It lists up to two zones, then "and N more" (D). Tap and swipe warnings share one banner. With nothing to report, it is hidden.
- Keep the rules as a table, so later rounds can add gestures.

### Practice window

Opened from a **Practice** button in Settings and a **Practice** item in the tray menu (D). It can stay open beside Settings.

```
+- CornerTap practice ---------------------------+
| Pretend I'm in: [Firefox - Cats - YouTube   v] |
| Nothing is sent. Using your unsaved changes.   |
| [ pad: zones, fingers, start dot, last trail ] |
| Fingers 1 | Start 50%, 74% | 58 ms | Moved 12% |
| Swipe left: IGNORED                            |
| Started 1% above "Bottom center" (YouTube)     |
|                                                |
| Recent real touches     Last touch seen: 14:02 |
| 14:02:10 Firefox - Cats - YouTube              |
|          Tap: sent "<"                         |
| 14:01:55 Firefox - Cats - YouTube              |
|          Swipe left: started 1% above          |
|          "Bottom center"                       |
| Kept in memory until exit.             [Clear] |
+------------------------------------------------+
```

- **Target:** the list shows open windows, then profiles by name (D). A window's title is read at each touch, so a changed browser tab counts. A profile target means only that profile applies. The default is the last window used before CornerTap (D). If a chosen window closes, the view says so and asks for another.
- **Settings used:** the edited settings while Settings is open, otherwise the saved ones. The view says which.
- **When it judges:** only while the practice window is in front.
- **Turned off:** it still judges, and notes that real touches are being ignored.
- **Blocking (user's choice):** so practice can't click into other apps, block pointer movement, clicks and scrolling while fingers are down (plus the usual short click block after a tap), only when the pointer is over the pad drawing and the practice window is in front. To reach the buttons, start a touch with the pointer outside the drawing. A real mouse is affected only during such a touch.

### Recent real touches

- Keep the last 20. Clear and exit empty the list.
- Skip touches made while a CornerTap window is in front.
- Pointer moves and scrolls are touches too, and would push out useful entries. So list a touch only if it fired, or if it lasted 1 second or less and started inside or within 5% of a zone, in any profile, that has an action for that finger count (D). Four or more fingers are not listed.
- Consecutive entries with the same window, gesture and reason merge into one with a count (D).
- "Last touch seen" updates for every touch in another app, listed or not. If it does not change there, Windows is not delivering touches. That is evidence for the recorder report.
- Each entry is judged once, with the settings active at that moment.

### README

Update "What it does", the three-finger known limit, and Privacy. Privacy now says nothing is recorded. It must say that about 20 recent touches, with app names and window titles, are kept in memory until exit or Clear, and never saved or sent.

## Registry meanings to check

Values are in `HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad`.

- **Documented by Microsoft:** `PanEnabled` is 0 or 1, default 1. This PC stores "on" as 4294967295, so test for "not 0", never "equals 1".
- **Unverified:** that 0 means "Nothing" for the three-finger values. Microsoft doesn't document it, as far as I found, and one guide disagrees for taps.
- **Unverified:** that three-finger swipes are one setting for all directions.
- **Unverified:** Windows 11 behavior, including its custom per-direction options.

Check before finishing the banner. The user changes the settings; the builder only reads:

1. Note the current three-finger choices in Windows touchpad settings.
2. Set taps to "Nothing" and read the value. Repeat with another choice.
3. Do the same for swipes. Note whether directions can be set separately.
4. Restore the original choices.

If 0 does not mean "Nothing", correct the rule table and this spec. These values are all 0 on this PC now, so expect no warning before step 2.

## Testing

Add to `CornerTap.exe --check`, using simulated touches and passed-in registry values:

- One case per judge reason, including a start 1% outside a zone and a 58 ms swipe that fires.
- Conflict table: 0, 4294967295, 4 and missing, with and without a matching action.
- Recent list: stays at 20, merges repeats, skips a long pointer move.

Also test the blocking decision: blocked only with fingers down, pointer over the pad and practice in front.

By hand: practice sends nothing; a practice swipe over the pad does not move the pointer, and the buttons stay reachable; a real touch appears in the list; the banner clears after returning from Windows settings.

## Left to the builder

Names, code structure, sizes, colors, exact wording (same meaning), how the pad drawing is reused, and how open windows are listed.
