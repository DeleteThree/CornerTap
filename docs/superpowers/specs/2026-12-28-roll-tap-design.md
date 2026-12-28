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
