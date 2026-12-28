# Directional taps

Approved 2026-12-28.

## Intent
The user taps with several fingers one after another, across the pad. The direction picks a different action. Example: three fingers, left to right, lands left finger first, so it touches longest.

## Behaviour
- Two new gestures for 2, 3 and 4 fingers: "Tap left to right" (`N-rollright`) and "Tap right to left" (`N-rollleft`). They take every action type a tap takes, including Popup and Toggle.
- A touch is a roll when all of these hold:
  - landing x is strictly increasing (rollright) or strictly decreasing (rollleft) in landing order;
  - first landing to last landing is at least 70 ms;
  - the whole touch lasts at most 700 ms;
  - it did not move and did not become a hold;
  - the fingers were all down together (landing count equals the maximum finger count);
  - an action for that roll id is set where the touch started, in an active profile.
- Otherwise the touch is judged exactly as before. So with no roll action set, a slow roll is a tap only within the normal tap limit.
- A roll runs at once on lift. It never counts as a tap or as half of a double tap. A tap already waiting for a double runs first.
- A roll suppresses the pad's own click the same way a tap with an action does.

## Approaches
1. Own gesture ids, judged in the recognizer from landing order and timing. **Chosen.** Small, and testable without hardware.
2. A direction option on the Tap gesture. Changes the action model and the file format for no gain.

## Measured (user's trackpad)
Normal taps: landing spread 0 ms, worst 52 ms. Rolls: 83 ms or more, lasting 250-550 ms, rarely 870 ms.

## Not included
Up and down rolls, one-finger sequences, adjustable timing.

## Windows touchpad conflicts (approved 2026-12-28)
Found in the first trial: with Windows' own two-finger right click and pinch to zoom on, a roll tap could leave the left button held, and a roll key could go to Firefox's address bar (likely pinch's Ctrl; not proven).

CornerTap reads `HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad` and changes nothing there.

| Value that is on (non-zero) | Greyed out | Windows setting to name |
|---|---|---|
| `TwoFingerTapEnabled` (and `TapsEnabled`) | 2-finger tap, double tap, roll taps | Tap with two fingers to right-click |
| `ThreeFingerTapEnabled` / `FourFingerTapEnabled` | that finger count's tap, double tap, roll taps | Three/Four-finger gestures: Taps |
| `ThreeFingerSlideEnabled` / `FourFingerSlideEnabled` | that finger count's swipes | Three/Four-finger gestures: Swipes |
| `ZoomEnabled` | roll taps with 2, 3 and 4 fingers | Pinch to zoom |

- A greyed gesture cannot be chosen in the gesture dialog. The dialog says which Windows setting to turn off and has a button that opens `ms-settings:devices-touchpad`.
- The values are read again when the dialog is used, so turning a setting off takes effect without restarting.
- A missing or unreadable value greys nothing.
- A saved gesture that is now greyed is kept, still runs, can still be edited or removed, and the Settings warning names it.
- The default gesture offered by "Add gesture" is never a greyed one.
- `PanEnabled` stays a note only. One-finger taps and the lower-right press are not affected.
