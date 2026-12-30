# Windows settings win

## Intent
A gesture that Windows also uses must be obviously in conflict. Windows wins. The user changes this only on purpose.

## Approaches
1. Grey out in Settings only; saved actions still fire. Rejected: two actions would run.
2. Lock in Settings and stop saved actions firing. **Chosen.**
3. As 2, with an override for every gesture. Rejected: override is for one-finger taps only.

## Design
- **New rule:** `TapsEnabled` on ("Tap with a single finger to single-click") covers `1-tap` and `1-double`. Not `1-hold`.
- **Existing rules** stay.
- **Scrolling:** `PanEnabled` on ("Drag two fingers to scroll") covers every two-finger swipe, diagonals included. The row shows "Scroll". No Override. Two-finger taps, roll taps and hold are not covered. The old "may still scroll" note is gone.
- **Unknown Windows value:** not locked, as today.
- **Locked row:** name, picture and drop-down greyed. Drop-down disabled. No Edit button. A saved action is still shown, grey, and is kept in the ini.
- **Label:** "Set by Windows" (replaces "Used by Windows" everywhere). It is a link that opens `ms-settings:devices-touchpad`. An edge warning is still shown with it.
- **Tooltip** on every part of the row: "This gesture is controlled by Windows. To use it here, <fix> in Windows touchpad settings." `<fix>` is `Conflicts.Fix` text.
- **Runtime:** a locked gesture behaves exactly as if it had no action (no action, no input blocking). Turning the Windows setting off brings it back without restarting CornerTap.
- **Override** (`1-tap`, `1-double` only): a second link, "Override", on the locked row. It unlocks that gesture in that zone, and is saved in the ini. An overridden row works as normal and its tooltip says Windows also uses it. Choosing "Nothing" removes the override. Override applies when Settings are saved.
- **Edit dialog:** locked gestures are greyed in its gesture list; an overridden one is not.
- **Warning banner:** says locked gestures with actions are turned off, not that they clash. An overridden gesture is warned about as a clash.
- **README:** describe the lock and the override.
- **`--check`:** cover the new rule, locked runtime behaviour, override round-trip through the ini, and row state.

## Left to the builder
Ini key name, link layout, how often runtime re-reads the registry (no read on the input path per touch report).
