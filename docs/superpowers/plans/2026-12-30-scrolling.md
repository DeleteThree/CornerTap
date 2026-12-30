# Scrolling implementation plan

## Header

Goal: add a "Scroll" action for straight 2/3/4-finger swipes. The wheel follows the fingers and coasts after lift.
Spec (read the parts your task needs): `C:\ClaudeCode\CornerTap\docs\superpowers\specs\2026-12-30-scrolling-design.md`
Project `C:\ClaudeCode\CornerTap`, branch `scrolling`. All code is in `CornerTap.cs` (C# 5 only: no `?.`, `$""`, `nameof`, expression bodies). Line numbers are from before Task 1; search by name.
Follow the Hold mouse button feature (`DeedType.HoldButton`, `ButtonHold`) and the style around it. Add no other UI or behaviour.
`spike\ScrollSpike.cs` is reference only. Never commit `spike\` or `Capture.JPG`. Commit only your own files, ending with `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`.

Shared names (Task 1 creates the first line, Task 2 the second):
- `DeedType.Scroll` (last in the enum), `Deed.Speed`, `Deed.Coast`, `static bool Deed.Fits(DeedType t, string id)`.
- `class Scroller` (no Windows calls).

Build and test (PowerShell, in the project folder):
`.\build.cmd | Select-Object -Last 5; Start-Process .\CornerTap.exe -ArgumentList '--check' -Wait; Select-String -Path check.txt -Pattern 'FAIL' | Select-Object -First 30`
Tests are `Check...` methods using `Expect(...)` (about line 3803 on), called from `Check` (4701).

## Task 1: Scroll action type, config and settings

Files: `CornerTap.cs`.

Model (47-99):
- Add `Scroll` to `DeedType`. `Deed.Allowed` must give it for `Place.Gesture` only (check that it already does).
- `Deed`: `int Speed = 2500` (500..10000), `int Coast = 325` (0..1000 ms). `Label()`: `Scroll, speed 2500, coasting 325 ms`. `Details()` follows from it.
- `Deed.Fits`: HoldButton only on `GKind.Hold`; Scroll only on `GKind.Swipe` with `id[0] != '1'`; others true.

Config (188-436):
- Lines are `3-up=scroll: 2500` and `3-up.coast=325`. `Read`/`Write` handle both (model: `hold:` at 265 and the `.enter` subline).
- Speed or coasting unreadable or out of range drops the action. A missing `.coast` line means 0.
- `Load` (370): replace the HoldButton test with `Deed.Fits`.
- `Text()` writes `version=9`. `Save` (431): copy the old file when `n < 9`, adding `"8"` -> `.v8.ini`.
- Leave the `Upgrade()` condition `n < 8` as it is.
- `Zone.HasSwipe`, `Zone.HoldsPointer` and `Config.HasSwipe` count by gesture kind, so a Scroll row should already count. Prove it with a test; change them only if it fails.
- `Act()` (3761): for `Scroll` return `"scroll did not start"` before the runner, and before the pointer move and `wheelUntil`. A lift-judged swipe must never run a Scroll.

Editor (`ActionDialog`, 1462-1781):
- `TypeNames` gets "Scroll" (enum order). `Complete` gets a Scroll range case (the default case would treat it as a list).
- `PanelFor`: Speed and Coasting `NumericUpDown`s named `speed` and `coast` (model: the pause panel's Seconds; coasting unit "ms"), and a note. Put it before the pause fall-through.
- `Entered()` reads both.
- `Check()`: OK is off when `!Deed.Fits(Type, Id)`.
- Note text, updated in `Pick()` like `holdNote`: allowed gesture "Follows your fingers until you lift them. Coasting 0 stops at once.", otherwise "Only works on a straight swipe with 2, 3 or 4 fingers."

Rows (`SettingsForm`, 3170-3380):
- `MakeRow`: add "Scroll..." after "Popup..." only where `Deed.Fits(DeedType.Scroll, id)`.
- `Choose`: it calls `Edit(r.Id, DeedType.Scroll)`. `Sync`: selects "Scroll..." for a Scroll action. `Listed` stays false, so Edit shows.
- `StartAt` focus must be sensible for Scroll. No number boxes on the row. Locked rows need no change.

Tests (`--check`):
- Update the version-8 expectations in `CheckFiles` (about 4450) and `CheckPriority`/`CheckDeeds` (about 4385, 4492) where they mean "current version".
- New `CheckScrollConfig` (model: `CheckMouseSettings` 5746): save and load keeps speed and coast; each bad value and each wrong gesture (`1-up`, `2-upleft`, `2-tap`) is dropped; no `.coast` gives 0; a version 8 file keeps profile order and gets `.v8.ini`; `HasSwipe` is true for a 3-finger Scroll.
- Extend `CheckEditor` and `CheckRows`: "Scroll..." only on the allowed rows; the editor keeps both values; OK off for another gesture.

Verification: run the build-and-test command from the header.
Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Scroller class (logic only) and its tests

Files: `CornerTap.cs`: new `class Scroller` after `ButtonHold` (854-904), small additions to `Recognizer` (728-851), new `CheckScroll` called from `Check`. No Windows calls, no app wiring.
Spec sections: which action runs, scrolling, holds, fingers, coasting, ends.

`Recognizer`:
- Add `Scroll()`: sets `Used` and a `scrolled` flag. In `Update`, when `Active.Count > MaxFingers` and `scrolled`, clear both, so the touch is judged again with the higher count. `UseUp()` and a new touch clear `scrolled`, so a popup's use stays.
- Expose what Scroller needs: finger lifted (`lifted`), palm, last report time (`seen`).

`Scroller` interface (names may vary):
- `Update(Recognizer q, long now, Config cfg, Func<Profile,bool> ok, Func<string> refuse)`, called after each report. `refuse()` is asked once, just before starting; null means start.
- `event/Action<int units, bool sideways> Wheel`; `Active` (following fingers); `Coasting`; `Owner`.
- `bool Coast(long now)`: emits the next coasting step, false when finished.
- `Tick(long now)`: 10 s without reports ends it. `Stop()`: ends at once, no coasting.
- `Said(q)`: the log end for this touch, or null. `"3-up, profile Default, ran Scroll"` or `"3-up, <refuse reason>"`.

Deciding (once per touch and finger count):
- Only when `!Used && !Held`, no lift, no palm, `Active.Count == MaxFingers`, 2 to 4 fingers. No time limit.
- Direction and angle use `Judge`'s measure (`dx`, `dy / Tall`), so they match the lift-judged swipe. Distance is in pad heights: `dx * 1.6`, `dy`. Do not change `Tall`.
- Threshold 0.012 on the larger axis. If either diagonal next to that direction has an action here (`cfg.Resolve` of the diagonal id at `SX,SY`), threshold 0.03.
- At 3%, if the angle is within 22.5 degrees of that diagonal (same test as `Judge`) and it has an action, this touch never scrolls, even if the fingers straighten.
- Otherwise `cfg.Resolve(ids, SX, SY, ok, out id)`, ids = diagonal (only if the angle is diagonal) then straight. Start only if the action found is Scroll; else nothing until lift (or more fingers land).
- On start: if `refuse()` gives a reason, `q.Scroll()` and keep the reason. Else `q.Scroll()`, fix the axis and the row's Speed and Coast, and emit all movement so far.

Following:
- `units = (sideways ? -dx * 1.6 : dy) * Speed`, per change of the centroid, both directions; carry the fraction. Down is positive vertical; fingers right is negative horizontal. The opposite row is never run, and curving fires no diagonal.
- A finger lifts: end, start coasting; the other fingers do nothing, and it never resumes.
- More fingers land (`MaxFingers` grows): end without coasting and decide afresh.
- A new touch (`Start` changed): end without coasting.
- Resting or silent fingers, including after `Expire` empties `Active` and contacts return one by one: wait, do not treat as a lift.

Coasting:
- Start velocity = units sent in the last 80 ms / time since the first of those samples (at least 16 ms).
- None if Coast is 0, the last movement was 50 ms or more before lift, or speed is 200 units/s or less.
- Each step: `v *= exp(-dt / Coast)`, emit `v * dt` with carried fraction; finished below 40 units/s.

Tests in `CheckScroll` (model: `Sim` 3805, `CheckButtonHold` 4031; drive `Recognizer.Update` with explicit times):
- Movement: units for full-height movement, sign in all four directions, fixed axis, fractions carried.
- Lookup: Scroll in an upper zone; unset row falls through; set diagonal blocks (also if straightened later); empty diagonal falls back; no diagonal once scrolling; `cfg.Locked` row; app profile beats Default; 3% only beside a set diagonal.
- One result: after scrolling `Finish` is null and no hold fires; still tap, hold and key swipe send no wheel; reversing runs no opposite row.
- Fingers: third finger during a 2-finger scroll; one finger lifting first; rest long enough for `Expire`.
- Coasting and ends: coasts after a flick, not after a rest or with 0; nothing sent after `Stop`, 10 s silence, or a new touch; refused start sends nothing and `Said` gives the reason.

Verification: run the build-and-test command from the header.
Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: Wire Scroller into the app

Files: `CornerTap.cs`: `KeySender` (438-563), `Sequencer` (955-1023), `App` (3468-3800). Read `Scroller`, `Recognizer.Scroll` and `ButtonHold` first.

- `KeySender.Wheel(int units, bool sideways)`: one `SendInput` mouse event, flags `0x0800` vertical or `0x1000` horizontal, `data` = the signed units cast to `uint`, `extra = Tag` so `Hook` lets it pass.
- One `Scroller` in `App`. Its `Wheel` sink first compares `Front.Window` with the window at scroll start; if changed, `Stop()` and send nothing.
- `Raw` (3689): call `Update` after `p.Report` and before `Watch`/`Done`. `keep` also when this pad's Rec owns an active scroll. A lost touch that is not kept calls `Stop()`. A new touch on any pad calls `Stop()` (ends coasting).
- `refuse`, in order: first flush a waiting tap; then "popup open", "mouse button held", "another action still running" (`runner.Busy`); else null. Scroll does work in CornerTap's own window (Default profile only, which the lookup already gives). Change the live text (about line 2955) to "No actions except scrolling are sent while this window is in front."
- `Sequencer`: add a method for "a scroll is starting" doing what `Watch` (972-981) does once a touch is no tap: flush a waiting tap if this is the second touch, and release kept clicks. `Watch` alone waits for 4-5% movement or Tap max. If that flush opens a popup or starts an action, `refuse` then blocks the scroll.
- Coasting runs on one background thread: a step about every 8 ms, only while coasting, `timeBeginPeriod(1)`/`timeEndPeriod(1)` (winmm) around it, sleeping on an event otherwise. Guard every `Scroller` call (window thread, hook, coasting thread) with one lock. `Stop()` must guarantee nothing is sent after it returns.
- `Waits` (3744): call `Tick`; do not stop `timer` while a scroll is active.
- `Stop()` also: at every `LetGoHeld` call in `App` (lock, sign-out, sleep, exit, off, settings saved, lines 3523-3543), in the crash handlers (5876-5883) if reachable through `live`, in `OpenPopup`, and in `Hook` on any real button down (0x201, 0x204, 0x207, 0x20B; flag only, send nothing from the hook, and let the press through).
- `Hook` (3603): while a scroll is active, block real movement (0x200) and wheel (0x20A, 0x20E), beyond the 500 ms that `MaybeSwipe` covers. Not while coasting. Keep the lock cheap here (a volatile flag).
- `Done` (3717): if `Said(q)` is not null, it is the log line's end. One normal line per touch; live line and Last touch unchanged.

Tests (`--check`): in `CheckSequencer` (4211), a waiting tap runs once when a scroll starts, long before Tap max, and kept clicks are released. In `CheckScroll`, `Stop()` during coasting leaves no further wheel call. If `KeySender` has a describe helper that can cover `Wheel` without sending, check the flags, sign and tag (split building from sending, as `Build` does). The `--check` run must send no real wheel input.

Verification: run the build-and-test command from the header. Feel, and real windows, are checked by the user by hand.
Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: README

Files: `README.md` only. Read the spec's known limits, Windows lock and README sections, and check wording against the built UI strings in `CornerTap.cs`.

- Add `### Scrolling` after `### Holding a mouse button` (line 99), modelled on it: which rows offer it, Speed and Coasting (ranges, defaults), how it starts and stops, diagonals.
- In the Windows-gestures text (`### Set by Windows`, line 92, or the section the spec names "Gestures Windows uses"): for 2, 3 and 4 fingers, the Windows setting to change before Scroll can be used, and how to change it back.
- `## Known limits` (line 161): add every limit listed in the spec (elevated windows, old programs, two fingers with Windows scrolling off, Ctrl zooms, a sliding tap scrolls, sideways swipe beside vertical Scroll). Say Scroll also works in CornerTap's own window, with the Default profile.
- Mention `CornerTap.v8.ini` where the README describes old settings copies, if it does.
- Plain words, short sentences.

Tests: none new. Run the build-and-test command from the header once.
Verification:
Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
