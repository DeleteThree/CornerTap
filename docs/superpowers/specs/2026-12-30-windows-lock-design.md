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

## Change, 2026-12-31: Override everywhere
Replaces the one-finger-tap limit on Override above (approach 3 is now chosen).
- **Where:** every "Set by Windows" row offers Override.
- **Popup** on every Override click, text exactly: "Adding a custom gesture action to a gesture controlled by Windows could cause this gesture and other similar gesture actions to not function as desired. It is recommended that you disable Windows' control of this gesture in Windows touchpad settings before proceeding."
- **Buttons:** "Cancel" (nothing changes), "Proceed Anyway" (unlocks that gesture in that zone), "Open Windows touchpad settings" (closes the popup, opens Windows, no override). Escape and closing the popup mean Cancel.
- **Undo:** an overridden row shows an "Undo override" link. It locks the row again and keeps the saved action. Applies on Save.
- Choosing "Nothing" still removes the override.
- CornerTap's mouse filter blocks what Windows does with an overridden gesture only when it is a click or scrolling. Windows' own shell actions (Task view, Search, volume) still run.

## Left to the builder
Ini key name, link layout, how often runtime re-reads the registry (no read on the input path per touch report).
