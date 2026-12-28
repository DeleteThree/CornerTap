# CornerTap

Turn parts of your Windows trackpad into custom buttons and swipe areas, with different actions for different apps and websites.

For example, on YouTube you can tap the bottom corners to change the playback speed and swipe between them to skip back or ahead.

![CornerTap settings window](docs/settings.png)

## What it does

- **Zones:** draw areas on a picture of your trackpad, then move and resize them.
- **Gestures:** with one to four fingers: tap, double tap, hold, and swipes left, right, up, down and diagonally. With one finger, also swipes in from the left, right, top or bottom edge.
- **Directional taps:** with two to four fingers, put them down one after another for **Tap left to right** or **Tap right to left**.
- **Actions:** any key or shortcut, left, right or middle mouse click, or common actions such as volume, play/pause, switching tabs and the F13 to F24 keys.
- **Open:** a program, folder, file or web address. Tap a corner to open your email.
- **Type text:** tap a corner to type your home address.
- **Steps:** several keys, texts and openings in a row, with pauses between them.
- **Toggle:** two actions taken in turn. Tap once for YouTube at 2x, tap again for normal speed.
- **Popup:** a menu of your own choices. Tap for a menu of five saved replies, and pick one.
- **Profiles:** use different zones everywhere, in chosen apps, or only when the window title contains certain text.
- **Live view:** see your fingers and the last gesture it detected in the settings window.
- **Gesture warning:** Settings warns you when a gesture you use clashes with one of Windows' own.

## Requirements

- 64-bit Windows 10 or 11
- A precision touchpad. If Windows shows gesture options in its touchpad settings, you most likely have one.
- .NET Framework 4, which is included with Windows

So far it has only been used on one Windows 10 PC, with a trackpad that identifies itself as an Apple Magic Trackpad 2 and uses Microsoft's built-in driver. Reports from other hardware are welcome.

## Install

1. Download [CornerTap.exe](https://github.com/DeleteThree/CornerTap/releases/latest/download/CornerTap.exe) and put it in a folder you want to keep. It saves its settings next to itself.
2. Run it. The settings window opens the first time, with a sample YouTube profile.

Windows may warn that the app is from an unknown publisher, because it isn't signed.

### Build it yourself

If you'd rather not run a downloaded app, choose **Code > Download ZIP**, unzip it and double-click `build.cmd`. It creates `CornerTap.exe` using the compiler that comes with Windows.

### Using it

CornerTap runs in the notification area near the clock. Double-click its icon to open the settings, or right-click it to turn it off or exit.

To remove it, uncheck **Start CornerTap when I sign in to Windows**, save, exit the app and delete the folder.

## Which profile is used

If more than one profile fits the active window, the most specific one goes first:

1. App and window title
2. Window title only
3. App only
4. Everywhere

If that profile has no action for a gesture in that spot, the next matching profile is used.

## Known limits

- **Three- and four-finger gestures:** Windows has its own. Set those to "Nothing" in Windows' touchpad settings, or both will happen. Settings warns you and links to Windows; CornerTap changes no Windows settings.
- **Taps and roll taps:** while Windows' **Tap with two fingers to right-click** or **Pinch to zoom** is on, the gestures they clash with are greyed out in the gesture dialog, as are three- and four-finger gestures Windows uses. The dialog says what to turn off. Gestures you already saved are kept, and Settings warns you about them.
- **Two-finger swipes:** these may also scroll the page in some apps.
- **One-finger swipes:** the pointer is held still for up to half a second when a touch starts in a swipe zone.
- **Double taps:** where one is set, single taps wait 0.3 seconds, and tap-and-drag does not work.
- **Clicks near a double tap:** where both a tap and a double tap are set, a press within the **Longest tap** time of touching is blocked, like any click in a tap zone, so it cannot drag. Rest a little longer before pressing. Where only a double tap is set, a click made during a touch or while a tap waits is held for a moment and delivered afterwards. Press-and-drag still works: the press goes through once the finger moves or stays down. Ctrl or Shift clicks may lose the modifier.
- **Holds:** a finger resting on the trackpad can trigger one.
- **Edge swipes:** the zone has to reach that edge of the trackpad.
- **Four fingers:** some trackpads cannot report four.
- **Older versions:** an older CornerTap drops the newer gestures and actions if it saves the settings.
- **Administrator windows:** Windows blocks typing into windows that run as administrator.
- **Toggles:** CornerTap only remembers what it did last, so a toggle can get out of step with the app.
- **Steps:** they stop when the active window changes, including when a step such as Alt+Tab changes it.
- **Slow programs:** after opening one, you may need a longer pause before the next step.
- **New lines in typed text:** they are sent as Shift+Enter, which doesn't send the message in most chat apps.
- **Taps:** clicks are blocked for half a second after a zone tap, so the tap doesn't also click. This includes clicks from a mouse.
- **Websites:** these are recognized by window title only, not by address.
- **Text boxes:** if you're typing, an action that sends a letter will type that letter.

## Privacy

CornerTap reads touch positions, the active window's title and app name, and system-wide mouse events, which it uses to block unwanted clicks, scrolling and pointer movement. It doesn't record them, and it has no network code. Settings are stored in `CornerTap.ini` next to the app.

Text you save to be typed is plain text in `CornerTap.ini`, its backups and `check.txt`, so don't save passwords. A settings file can make gestures open programs, so don't use one from someone you don't trust.

## Self-check

Run `CornerTap.exe --check` to test gesture detection, profiles and settings with simulated touches. The results are written to `check.txt`, which also includes a copy of your settings.

## License

[MIT](LICENSE)
