# Light mode

Approved 2027-01-01.

## Intent
CornerTap is dark only. Offer Auto (system), Light and Dark.

## Behaviour
- A "Theme" list beside the log settings: Auto (system), Light, Dark. Default Auto.
- Saved in CornerTap.ini as global `theme=auto|light|dark`. Missing or unknown value means auto.
- Auto follows the Windows app mode: `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, DWORD `AppsUseLightTheme` (1 or missing = light, 0 = dark).
- The choice applies on Save, like other settings. In Auto, a Windows change applies while running.
- Applies to the settings window, dialogs, menus (including tray), popup, custom drawing and title bars.
- High Contrast still overrides everything with system colours.
- The app icon is unchanged. Scroll bars keep the Windows light look.

## How
Give each `Theme` colour a dark and a light value. Keep dark values as they are.
Starting light values (tune to pass the contrast test):

| Name | Light |
|---|---|
| Window | FFFFFF |
| Side | EBECEE |
| Panel | F4F5F6 |
| Field | EEF0F2 |
| Border | 757C83 |
| Text | 1C1E20 |
| Secondary | 4A5056 |
| Greyed | 686E75 |
| Accent | A85100 |
| OnAccent | FFFFFF |

Open windows must recolour when the effective theme changes, including colours set once at construction, custom drawing, and title bars.

## Approaches
- Two values per existing colour (chosen): one set of windows.
- A second set of light windows: double upkeep. Rejected.

## Non-goals
Custom colours, per-profile themes, new icon.

## Checks
- The "theme contrast" self-test covers both themes.
- Tests for ini load/save of `theme` and for resolving Auto.
- README mentions the option.
