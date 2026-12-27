# New gestures plan

## Header

**Goal:** add the new gestures and four fingers; replace the Settings button grid with a list. Spec: `docs/superpowers/specs/2026-12-27-new-gestures-design.md`.

**Order:** Task 1, then **STOP** until the user reports.

**Files** (`C:\ClaudeCode\CornerTap`, branch `new-gestures`): `CornerTap.cs` (whole app), `build.cmd`, `README.md`.

**Conventions**
- One file, .NET Framework 4 compiler: C# 5 only (no `?.`, `$""`, `out var`, `=>` members). Keep the compact style.
- `Recognizer` and new gesture logic make no Windows calls, so `--check` can test them.
- Spots without new gestures behave as before.
- Self-check (PowerShell, repo root): `.\build.cmd nopause`; `Start-Process -Wait .\CornerTap.exe --check`; `Select-String 'FAIL|PASSED' check.txt`. New tests go in `Check()` using `Expect`.
- Commit product files by name, never `git add -A`. Leave `...specs/2026-12-27-new-actions-design.md` untracked and unchanged. Commit trailer: `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`.

**Gesture ids:** `"<fingers>-<name>"`, fingers 1-4. Names in table order: `tap double hold left right up down upleft upright downleft downright edgeleft edgeright edgetop edgebottom`. Edges are named by starting edge, one finger only.

## Task 1: Throwaway test build (then stop)

**Files:** only `spike\Spike.cs` (new, copied from `CornerTap.cs`). No product edits, no commit.

A small app reusing `Pad`, `Recognizer`, the raw input registration (flag 0x100, works in background) and the mouse hook. No mutex, tray, settings or key actions. It has one window: current mode, scrolling log, a large "click target" counting left downs, ups and double-clicks, a Clear button. Keys 1, 2, 3 switch mode. Closing unhooks. Append each log line, with ms time and mode, to `spike\spike-log.txt`.

**Mode 1, double tap (whole pad, one finger; the only mode that blocks)**
- Eat button messages arriving during a touch or within 300 ms after a tap's lift. Remember the button. Eat its matching up however late it comes (as `ClickGate.Up` does).
- Second one-finger tap starting within 300 ms: log `DOUBLE`, send nothing.
- Otherwise, at 300 ms (or when a second non-tap touch ends), send any held click as down+up with `KeySender.Tag` at the first tap's pointer position, move the pointer back, log `SINGLE sent`.
- A first touch that is not a tap releases a held click at once.
- Clicks with no touch and no pending tap always pass (external mouse).
- Log every hook button down/up: eaten or passed, ms since lift.

**Mode 2, edges.** Per touch log: finger count, first point as % (x,y), main direction (length >= 7%, height divided by 1.4), edge it counts as (moving inward from x <=5% or >=95%, y <=7% or >=93%), and whether contact confidence (page 0x0D, usage 0x47) was present.

**Mode 3, holds.** A hold: one finger, 500 ms after landing, not lifted or moved (`Recognizer` thresholds), started in a bottom corner (x <=25% or >=75%, y >=75%), no button message passed during the touch, not a palm (confidence missing on a pad that has reported it before). Use a WinForms timer; a still finger may send nothing. On firing: beep, bump a visible left/right count, log. Log palm skips.

**Build (the only test; do not run the exe):** `& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /out:spike\Spike.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll spike\Spike.cs`.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

**Lead: relay this to the user, then stop.**

Setup:
1. Right-click the CornerTap icon near the clock and choose **Exit** (your installed copy in `%LOCALAPPDATA%\CornerTap`).
2. In Windows touchpad settings, turn on "Tap twice and drag to multi-select".
3. Run `C:\ClaudeCode\CornerTap\spike\Spike.exe`.

Test 1 (press 1), pointer over the click target. Ten times each: a quick double tap; one lone tap; tap, pause, tap. Then try tap-twice-and-drag and one firm press-click.
Report: did a double tap ever register a click? Did a lone tap click exactly once, slightly late? Did anything stick (button held, text selecting by itself)?

Test 2 (press 2). Swipe inward from off the pad, 5 times on each of the four sides. Then tap once with four fingers.
Report: did Windows react by itself (panel, desktop switch, scroll)? Which sides felt unreliable? Did the log show 4 fingers?

Test 3 (press 3). Minimize the window. Use the pad normally for ten minutes without trying to hold. Note the left and right counts. Then hold a finger in a bottom corner a few times.
Report: the counts after ten minutes, and whether the deliberate holds beeped.

Then close Spike, restart your CornerTap and say you are done (the lead reads `spike\spike-log.txt`).
If a test fails, stop.

## Task 2: Gesture table, recognition, settings file, warnings

Delete `spike\` first.
**File:** `CornerTap.cs`.

**Table.** `enum GKind { Tap, Double, Hold, Swipe, Diagonal, Edge }`; `class GestureDef` with `Name, Label, Kind` and a static `All` in Header order. Labels: Tap, Double tap, Hold, Swipe left (etc.), Swipe up-left (etc.), Swipe from left edge (etc.). Add helpers for an id's table index and full label ("Four fingers, swipe up"). It replaces `Config.G` and `SettingsForm.G`/`GN`; `FN` gains "Four fingers". Keep the grid working until Task 4.

**Loader, save.** Accept fingers 1-4 and table names; ignore edges unless 1 finger. Write `version=4`. In `Save`, read the old version from its own `version=` line, not by `Contains`: 3 copies to `CornerTap.v3.ini`, 2 or none to `.v2.ini`.

**Zone.** `HasSwipe(fingers)` counts only Swipe, Diagonal, Edge (today anything but `tap`). Add `static bool InStrip(edge, x, y)`: 5% of width at sides, 7% of height at top, 10% at bottom (tested in Task 1). `Config.HasSwipe` (holds the pointer) is true for a straight or diagonal swipe, or a set edge whose strip contains the point.

**Recognizer.** Fingers 1-4; five give nothing. `Finish(now, tapMs, swipeMin)` returns `string[]` candidate ids, preferred first, or null. Tap: `{n-tap}`. Movement keeps the 500 ms limit. With `dx`, `dy = (LY-SY)/Tall`, in this order:
1. Edge (1 finger): `SX,SY` in a strip, main direction inward, `max(|dx|,|dy|) >= swipeMin`. In corners the main direction picks.
2. Diagonal: `min/max >= tan(22.5 deg)`, `sqrt(dx*dx+dy*dy) >= swipeMin`.
3. Straight: today's rule.

**Resolve.** `Config.Resolve(string[] ids, float x, float y, Func<Profile,bool> ok, out string id)` returns the zone holding the start point. Profiles go by score as in `First`; try all ids in one before the next.

**Callers.** `App.Done` and `SettingsForm.Gesture` use `Resolve`. Pointer restore, wheel block and gate arming follow its kind. When the id is not the first candidate, the live line says "One finger, swipe up-right, used as swipe up -> K".

**Conflicts.** Tap rules match tap or double; swipe rules match any swipe kind; holds nothing. Add `FourFingerTapEnabled`, `FourFingerSlideEnabled`. One message: three only keeps today's wording; four only says "four-finger"; both with the same kinds "three- and four-finger taps"; different kinds "three-finger taps, and four-finger swipes". Use the phrase in lines 1 and 3; add "This affects all directions." if any swipes.

**Tests** (`Run` uses `Resolve`):
- The 15 old gestures give the same results.
- A version 3 sample loads, saves (now 4, `.v3.ini` made) and reloads the same;
- Every new swipe id and four fingers recognized; five give nothing.
- Diagonals at both sides of the angle limit; fallback to straight when unset.
- Edges: inside and outside the strip, each corner direction, zone not at the rim, fallback; edge-only zone holds no pointer outside the strip.
- Straight in a more specific profile beats diagonal in a less specific one, and the reverse.
- `double` and `hold` do not count as swipes.
- Four-finger warnings alone and with three.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: Hold and double tap

**File:** `CornerTap.cs` (`Recognizer`, `ClickGate`, `Pad.Report`, `App`, `SettingsForm.Gesture`, `Front`, `Check`).

**Recognizer hold.** Track last landing, lifts, palm. `HoldDue(now)` fires once: 500 ms after the last landing, all fingers still down, not moved, not palm, not canceled. Afterwards `Finish` returns null and `Held` is true. `CancelHold()` for a click that reaches Windows. `Finish` also takes `holdSet`: then a touch lasting 500 ms past the last landing is no tap, even with `TapMs` 600.

**Palm.** `Pad.Report`: confidence is usage 0x47 from `HidP_GetUsages`. A contact is a palm only if it lacks it and this pad has reported it before. Only holds care.

**Sequencer** (new pure class; App and Settings each own one). Inputs: touch start, touch result (candidates, start point, time, window), hold fired, `Tick(now, window)`, `Cancel`. Callbacks: run id/zone; send or drop held click.
- A tap where `n-double` resolves (normal profile fallback) waits. Elsewhere it runs at once.
- A second touch starting within 300 ms keeps it waiting until that touch settles. A same-finger-count tap in the double's zone runs only the double. Anything else (swipe, hold, long, other count or zone): run the single, then the second normally.
- No second touch in 300 ms: run the single.
- Front window changed: drop single and click. `Cancel` (settings saved, turned off): drop single, send held click at once.

**App.**
- A WinForms timer (about 15 ms, on only while a finger is down or something waits) calls `HoldDue` and `Tick`.
- Hold that resolves: if one finger, `SetCursorPos(Cursor0)`, then send. While `Held` and fingers are down, the hook eats movement, wheel and clicks; at lift `gate.Arm`. A hold that resolves nowhere leaves the touch alone.
- A button down the hook passes calls `CancelHold()` on each pad.
- Taps and doubles arm the gate at their lift.
- Zone with `n-double` but no `n-tap`: keep the click (in touch or wait), don't discard it. `ClickGate` records button and pointer position and eats the matching up however late. Send with `KeySender.Send("LButton"/"RButton"/"MButton")` at that position, then restore the pointer. A first touch that is not a tap releases it at once; a double drops it. Apply any Task 1 timing findings from the lead.
- `Cancel` on Settings save and on unchecking "Enabled".
- Add `Front.Window`.

**Settings live line.** Its sequencer uses the edited profile, the same waits and its own timer. App forwards touch start, result and hold. Holds show as they fire; keep "used as" and "(no action here in this profile)".

**Tests** (explicit times):
- Hold fires once, no tap after; canceled by movement, early lift, click; palm blocks hold, not tap.
- `TapMs` 600, 550 ms touch: tap without a hold set, nothing with one.
- Double in time; too late; different finger count; tap then swipe (single first); no wait without a double.
- Double without tap: click held then sent; dropped on double and on window change; sent on `Cancel`.
- `ClickGate` eats a late up after the click was sent.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: Settings list, dialog, pad picture, README

**Files:** `CornerTap.cs` (`SettingsForm`, `ActionDialog`, `PadView.OnPaint`, `Pad`, `--shot` in `Main`), `README.md`, `docs\settings.png`.

**List.** Replace finger headers, the `act` grid and `EditAction` in the same area (x 600-984, y 204-410) with "Gestures in this zone", an **Add gesture** button and an `AutoScroll` panel of rows: fingers, gesture, action, **Edit**, **Remove** (no confirm). Sort by fingers, then table order. Empty: "No gestures yet." Disabled with no zone. Scale rows made after `PerformLayout` for DPI; dispose old rows. An edge row whose zone no longer overlaps that strip shows "Zone must touch the left edge" (etc.).

**Dialog.** `ActionDialog` gets Fingers and Gesture combos above the key box and common actions; OK, Cancel (no "Remove action"). Edit opens filled in; changing fingers or gesture removes the old id. Offer edges only for one finger and only those the zone overlaps (plus the edited row's). Empty keys on OK changes nothing. Keep the `KeySender.Parse` error. Note lines:
- another action on this id: "Already set: <action>. OK replaces it."
- Double tap: "Single taps here will wait 0.3 s. Tap-and-drag will not work here."
- Hold: "A finger resting here can trigger this."
- Four fingers, known pad maximum below 4: "This trackpad reports up to 3 fingers." (still selectable)

**Max fingers.** `Pad.MaxContacts` (0 = unknown) from HID feature value page 0x0D usage 0x55: open by raw input name (0x20000007), `CreateFile` with no access, `HidD_GetFeature`, `HidP_GetUsageValue` (type 2). Offsets: caps 8 feature report length, caps 60 feature value cap count, cap 2 report id. Fail silently; use the largest of known pads. If it exceeds about 30 lines, skip the note and say so.

**Pad picture.** Same order, lines like `1x double tap  Play / pause`, ending "..." when the zone is full.

**README.** Update the gesture list and four-finger warning. Add limits: single taps wait, and tap-and-drag does not work, where a double tap is set (do not try to fix this); a resting finger can trigger a hold; edge swipes need a zone at the rim; some trackpads can't report four fingers; an older CornerTap drops new gestures if it saves.

**Screenshot (required: layout can't be checked otherwise).** Update `--shot` for the new dialog, with a few sample gestures set there only. Build with no `CornerTap.ini` beside the exe (never delete one without asking). Run `Start-Process -Wait .\CornerTap.exe --shot` at most twice, view `shot1.png` and `shot2.png`, copy `shot1.png` to `docs\settings.png`, delete the shots.

**Tests:** self-check. Tell the lead the user must still view Settings at normal and enlarged scaling.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
