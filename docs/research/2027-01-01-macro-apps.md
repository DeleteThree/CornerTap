# Macro apps and key injection: research for the CornerTap redesign

Date: 2027-01-01.

## Decision

Build our own engine. It is a small change. Do not make AutoHotkey the backend.

The likely causes of the failed Alt, H, V, F macro are fixable: wrong input type for text, no hold time, no gap between keys, and possibly the window-change cancel. These are inferences from the code. None is confirmed on Excel yet.

Marks used below. **[U]** means not verified, or from general knowledge or a forum. **[I]** means my inference.

## Tools

| Tool | Licence | Drive from outside |
|---|---|---|
| QMK | GPL-2.0-or-later [U] | keymap.json or C source, then flash |
| VIA | GPL-3.0 [U] | USB to QMK firmware; no documented CLI [U] |
| Vial | GPL [U] | Same kind as VIA; no documented CLI [U] |
| Boot Mapper Client | [U] | Builds a macro.hex file, then upload |
| RK software | Proprietary | None documented [U] |
| Razer Synapse 4 | Proprietary | Macro export and import files |
| Logitech G HUB | Proprietary | Lua scripts run inside G HUB |
| Corsair iCUE | Proprietary | Macro control by SDK [U] |
| Stream Deck | Proprietary | Plugin API and deep links [U] |
| AutoHotkey v2 | GPL v2 | Command line, script file or stdin, compile to exe |
| Pulover's Macro Creator | GPLv3 or MIT, sources disagree [U] | Exports AHK script; CLI [U] |
| PowerToys Keyboard Manager | MIT [U] | No macro engine |
| BetterTouchTool (macOS) | Proprietary | AppleScript, btt:// URL, CLI |
| Keyboard Maestro (macOS, added) | Proprietary | kmtrigger: URL, AppleScript |

### QMK, VIA, Vial
- QMK JSON steps: down, up, tap, delay, beep, text. Loops and conditions need C. Up to 32 JSON macros. [QMK macros](https://docs.qmk.fm/feature_macros), [send_string](https://docs.qmk.fm/features/send_string)
- QMK hold time for a tap (`TAP_CODE_DELAY`) defaults to 0. It is raised when taps fail to register.
- QMK dynamic macros record on the keyboard. The docs do not say timing is recorded. [Dynamic macros](https://docs.qmk.fm/features/dynamic_macros)
- VIA steps: tap, down, up, delay, plain text, chord (downs in order, ups reversed). It has a recorder [U details]. [Source](https://raw.githubusercontent.com/the-via/app/main/src/utils/macro-api/macro-api.common.ts)
- Vial steps: tap, hold, release, delay, text. Steps can be reordered. It records, but its manual says recording is not the most reliable method. 16 macros by default. [Vial manual](https://get.vial.today/manual/macros.html)
- Firmware macros know nothing about windows or focus [I].

### Boot Mapper Client and RK
- Boot Mapper: a Custom Macro tab where you type characters per slot, then upload. Down, up and delay support is [U]. No official docs found. [Guide](https://github.com/unxmaal/mechkeys_howto), [thread](https://geekhack.org/index.php?topic=58945.0)
- RK: no official manual found. A third-party editor shows steps with press, down or up; key, modifier, mouse or wheel; and delay in ms. [rk-kb-macro-editor](https://github.com/ecornell/rk-kb-macro-editor)
- A guide says the RK web launcher records, sets delays and loops [U]. [Guide](https://rkgamingstore.com/blogs/community/how-to-create-a-keyboard-macro)

### Razer, Logitech, Corsair
- Synapse 4: record (with countdown) or add by hand. Steps: keys, mouse, another macro, program, website, command line, text, loops. [Razer transcript](https://dl.razerzone.com/videos/transcripts/Transcript_How%20to%20create%20macros%20in%20Razer%20Synapse%204_EN.pdf)
- Synapse playback: once, N times, toggle, while held. Users report bugs in toggle and held modes [U]. [Forum](https://insider.razer.com/razer-synapse-4-55/suggestion-for-synapse-on-press-while-holding-on-release-macro-mode-93892)
- G HUB modes: No Repeat, Repeat While Holding, Toggle, Sequence. Onboard memory supports only simple No Repeat macros. [Logitech](https://support.logi.com/hc/articles/22102343233943)
- G HUB scripting is Lua with press, release and press-and-release calls. [Logitech](https://support.logi.com/hc/en-us/articles/360023177534)
- The older Logitech Gaming Software records delays, or uses a manual default of 500 ms. [Logitech](https://support.logi.com/hc/en-us/articles/360023236514)
- iCUE: toggle and repeat-constantly modes, recorded delays. [Corsair](https://www.corsair.com/explorer/gamer/mice/how-to-create-an-auto-click-macro-in-icue/) Forum users report erratic results at 0 ms delay [U].

### Stream Deck
- Multi-actions run a list with a delay step. Multi-actions cannot nest. A two-state "switch" variant exists [U]. [Elgato](https://help.elgato.com/hc/en-us/articles/360027960912-Elgato-Stream-Deck-Multi-Actions)
- Defaults from a search snippet, page blocked (403) [U]: 100 ms between actions, adjustable since 5.3 (fixed 200 ms in 5.2), plus a separate key hold duration because too short loses presses. [Elgato](https://help.elgato.com/hc/en-us/articles/7092527123725)

### AutoHotkey v2
- A full language: down, up, text, mouse, run, loops, conditions, window waits and per-window hotkeys.
- `Send` uses SendInput by default. SendInput adds no delay. The older SendEvent mode defaults to 10 ms between keys. [Send](https://www.autohotkey.com/docs/v2/lib/Send.htm), [SetKeyDelay](https://www.autohotkey.com/docs/v2/lib/SetKeyDelay.htm)
- It adds a dummy Ctrl to stop a lone Alt or Win opening a menu in some hotkey cases. [A_MenuMaskKey](https://www.autohotkey.com/docs/v2/lib/A_MenuMaskKey.htm)
- A forum answer for ribbon sequences uses SendEvent with pauses between the Alt steps [U]. [Thread](https://www.autohotkey.com/boards/viewtopic.php?t=121415)
- [Command line](https://www.autohotkey.com/docs/v2/Scripts.htm), [licence](https://www.autohotkey.com/docs/v2/license.htm)

### Pulover, PowerToys, BetterTouchTool, Keyboard Maestro
- Pulover: AHK-based recorder with loops and conditions. Last version 5.4.1, 2021. [SourceForge](https://sourceforge.net/projects/pulovers-macro-creator/)
- PowerToys: remaps to a key, shortcut, text, app or URL, optionally per app. No sequences or delays. It cannot act on elevated windows unless elevated. [Docs](https://learn.microsoft.com/en-us/windows/powertoys/keyboard-manager)
- BetterTouchTool: action sequences, If/Else, wait-for-condition, loops. Delays are non-blocking (cancellable timers exist) or blocking. [Control flow](https://docs.folivora.ai/docs/actions/control-flow/), [CLI](https://docs.folivora.ai/docs/scripting/cli/)
- Keyboard Maestro: outside triggers only were checked. [URL](https://wiki.keyboardmaestro.com/trigger/URL), [script](https://wiki.keyboardmaestro.com/trigger/Script)

### What was not found
- Record, cancel and focus behaviour is undocumented or unchecked for most vendor tools. Do not assume any of them cancels on a window change.
- The window control seen is in AutoHotkey, PowerToys (per app) and BetterTouchTool (conditions).

## SendInput and Office KeyTips

### Documented facts
- Events in one `SendInput` call are inserted in order, without other input mixed in. The call does not reset the keyboard, so held keys interfere. Elevated targets block it silently. [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)
- `KEYEVENTF_UNICODE` arrives as `VK_PACKET`, not as the letter's key. `KEYEVENTF_SCANCODE` sends the scan code and ignores the virtual key. [KEYBDINPUT](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-keybdinput)
- A lone Alt tap turns ribbon KeyTips on. [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/5183229/keytips-with-just-the-alt-key)

### What CornerTap does now
- A key step sends all downs and all ups in one call. Hold time is zero (`KeySender.Send`).
- A text step sends every character as Unicode (`BuildText`).
- Keys carry a virtual key and a scan code. This is fine.
- Steps are cancelled if the foreground window handle changes (`Do`).

### Likely causes of the failure [I]
1. H, V, F as a text step go in as `VK_PACKET`. KeyTips probably ignore it, so the letters land in the cell. No source confirms this for Excel.
2. Alt goes down and up with no hold. The next key can arrive before KeyTips open. This fits "typed vf" (H lost) and "typed hvf" (Alt not taken).
3. If KeyTips or a menu change the foreground window, the rest is cancelled. Not checked.
4. A still-held or stuck modifier turns the Alt tap into something else.

### Proposed fix [I]
- Send shortcut letters as real keys. Keep Unicode for the text step only.
- Send down and up as separate calls. Hold 30 ms. Wait 100 ms between steps. Wait 150 ms after a lone Alt. Make these adjustable. These numbers are starting points to test, not documented values.
- Before starting, wait (with a time limit) until Ctrl, Shift, Alt and Win are physically up.
- Try scan codes only if virtual keys still fail.
- Test in Excel with a logged run: Alt H V F as four key steps.

### Avoiding the ribbon
Microsoft lists Ctrl+Alt+V for Paste Special. The dialog then takes a letter. This is steadier than KeyTips if paste is the goal. [Excel shortcuts](https://support.microsoft.com/en-us/accessibility/excel/keyboard-shortcuts-in-excel) Note that Alt H V F is "paste formulas" in current Excel [U]; check what the user wants.

## Features common to most tools
- An ordered, editable list of steps.
- Tap, key down, key up, delay, text.
- Mouse buttons.
- A recorder, often with optional timing.
- Default delay and hold settings.
- Repeat modes: once, N times, while held, toggle.
- Launch program or URL.
- Loops and conditions only in the larger tools.

## Features that matter for robustness
1. Separate down and up steps.
2. Non-zero default hold and gap, adjustable per macro.
3. Release every key the macro holds on finish, cancel, error and app exit.
4. Wait for physical modifiers to be released.
5. Virtual keys for shortcuts, Unicode for text.
6. A clear stop: trigger again, or Esc.
7. A better focus rule: same process, not same window handle. Offer "ignore window changes" per macro.
8. One macro at a time.
9. A warning about elevated windows.
10. Self-tests on the generated event list, without sending input.

## Own engine or external backend

| Point | Own engine | AutoHotkey backend |
|---|---|---|
| Work | Small: new step types, timing, release, focus rule | Script generation, escaping, process control, status back |
| Power | What we add | Full language |
| Dependency | None; stays one file | AHK must be installed or shipped |
| Licence | Ours | GPL v2 terms apply if we ship it |
| Stop and held keys | Full control | Killing the process can leave keys down [I] |
| Antivirus | Unchanged | Script runners and compiled scripts may be flagged [U] |
| Injection limits | SendInput | The same by default |

Other backends fit worse. PowerToys has no macros. Vendor tools need their own hardware or have no documented control. Pulover is AHK with an old release.

### Suggested shape
1. Steps: Tap (with hold), Down, Up, Delay, Text, Open. Add mouse click later.
2. Keep existing ini lines working. A current key line means Tap.
3. Timing defaults in settings, with a per-step override.
4. Release tracking and the new focus rule.
5. Later: recorder, then repeat while held and toggle.
6. Skip loops and conditions. Users who need them can use an Open step to run their own .ahk script.
