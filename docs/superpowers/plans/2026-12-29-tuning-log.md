# Tuning limits and gesture log: implementation plan

## Header

**Goal.** Tap, roll, spacing and swipe limits per finger count (1-4); a "Tuning & log" tab in Settings; a gesture log. Ships in one version with `2026-12-29-mouse-hold.md`; run this plan first.
**Spec.** `C:\ClaudeCode\CornerTap\docs\superpowers\specs\2026-12-29-tuning-log-hold-design.md`
**Files.** `C:\ClaudeCode\CornerTap\CornerTap.cs` (whole app and self-test), `README.md`, `.gitignore`. Line numbers are approximate; Grep for names.

**Conventions.**
- One C# file, CRLF, C# 5 only (no `$""`, `?.`, `nameof`, `=>` members). No libraries. Match the dense style.
- Keep the uncommitted roll-tap fix in `CornerTap.cs`. No commits, no branches.
- Ignore `logbuild\`. Do not touch `%LOCALAPPDATA%\CornerTap`.
- Nothing slow or file-related in the mouse hook.
- Tests are `Check*` methods using `Expect(s, name, got, want)`, listed in `Check` (~L2596-2640). `--check` runs them all.
- Build and test (PowerShell, in `C:\ClaudeCode\CornerTap`):
  `& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /out:CornerTap.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll CornerTap.cs`
  `$p = Start-Process .\CornerTap.exe --check -Wait -PassThru; $p.ExitCode; Select-String 'FAIL|ALL PASSED' check.txt | Select-Object -Last 15`

**Shared names.**
- `class Limits { int Tap; int Roll; float Spacing; float Swipe; }`; `Config.Of(int fingers)` returns the row, fingers clamped to 1..4.
- `Config.Log` (bool, true), `Config.LogDays` (int, 7).
- A touch always uses the row of `Recognizer.MaxFingers`.
- `class GestureLog` (Task 2); log file `CornerTap.log` next to the ini.

## Task 1: Per-finger-count limits and settings file version 7

**Change `CornerTap.cs`.**
- Config (~L173-359). Replace `TapMs` and `SwipeMin` with `Limits` rows and `Of(n)`. Defaults by 1/2/3/4 fingers: Tap 350 all; Roll -/25/40/70 ms; Spacing 0 (off) all; Swipe .07 all. Clamps: Tap 150-600, Roll 10-200, Spacing 0-.40, Swipe .05-.25. `Clone` (~L177) deep-copies rows. Add `Log`, `LogDays` (1-90).
- Load (~L297-337). New global keys, before the first profile: `tapms1`..`tapms4`, `swipemin1`..`swipemin4` (percent), `rollms2`..`rollms4`, `spacing2`..`spacing4` (percent), `log=1|0`, `logdays=`. Old `tapms` / `swipemin` fill all four rows. A numbered key wins whatever the line order (collect both, apply after the loop). Unreadable or missing gives the default; out of range is clamped.
- Text (~L338-349): `version=7`; write only numbered keys, plus `log` and `logdays`.
- Save (~L350-358): back up when the old version is not "7"; version "6" copies to `.v6.ini`; older versions keep their present names.
- Recognizer (~L569-652).
  - Keep landing y as well as `landX` and `landT`.
  - `RollGapMs` is replaced by `Of(n).Roll`.
  - Spacing: sort landing x, take the smallest gap between neighbours (share of pad width). A touch counts as a roll only if `Of(n).Spacing == 0` or the gap >= Spacing (allow .0005 float error). A touch failing Roll or Spacing is judged as a plain tap with that row's Tap.
  - `Finish(long now, Config c, bool holdSet = false, Func<string,bool> rollSet = null)`. It must not change state (Settings and App both call it for one lift).
  - Expose read-only measurements, valid after the lift until the next touch starts: fingers, duration ms, roll ms (first to last landing; absent for one finger), spacing (absent for one finger), moved (distance start to end, dy divided by `Tall`, as the swipe test measures it), and per finger landing (ms after first, x, y).
  - Add `string Why(long now, Config c)` for a lift where `Finish` returns null or no tap/swipe applies: e.g. `410 ms is over Tap max 350`, `moved 5% is under Swipe 7%`, `swipe took 620 ms, over 500`, `held`, `hold time passed`, `palm`, `more than 4 fingers`, `touch already used`. Derive it from the same conditions as `Finish`; do not let the two drift.
  - `MaybeSwipe` (~L622) takes its threshold from `Of(MaxFingers)`.
- Call sites of the old fields: Hook tap time (~L1918), `Sequencer.Watch` (~L718), `App.Done` (~L1993), `SettingsForm.TouchEnd` (~L1831), test helper `Run` (~L2061), `CheckHolds` (~L2162). Also the two sliders in SettingsForm (~L1599-1604, L1634, L1660, `Labels` ~L1731): for now make them read row 1 and write all four rows (Task 3 removes them).

**Tests.**
- New `CheckLimits`: give the four rows different Tap, Roll and Swipe values and check each finger count obeys its own (both sides of each); a 2-finger roll with fingers 20% apart passes with Spacing 15% and at 12% apart becomes `2-tap`; Spacing 0 changes nothing; a 3-finger roll fails on one close pair; `Why` text for an over-long tap.
- `CheckRolls` boundaries (25/24, 40/38, 72/69) must still pass with defaults.
- `CheckFiles` (~L2498) and `CheckDeeds` (~L2428): expect `version=7`. Add: a version 6 file with `tapms=300`, `swipemin=9` gives four equal rows and a byte-equal `.v6.ini`; a numbered key beats the old key in either order; a v7 file with distinct values, `log=0`, `logdays=30` survives save and load; out-of-range values clamp. Delete the temp backups.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Gesture log

Needs Task 1: `Config.Of/Log/LogDays`, the Recognizer measurements and `Why`.

**New class `GestureLog` in `CornerTap.cs`** (testable, no window code).
- `GestureLog(string path)`; `bool On`; `int Days`; `void Add(string text)` (stamps local time `yyyy-MM-dd HH:mm:ss.fff`); `void Flush()` (returns when queued lines are written); `void Trim()`.
- A queue and one background thread do all file work (`System.Threading` only). `Add` never blocks on disk and never throws. A failed write drops the lines; gestures carry on.
- Pruning: remove lines older than `Days` x 24 h at start, on the first line of a new day (checked even when `On` is false), and when `Days` changes. If the file passes 10 MB, drop the oldest half at a line boundary. Make the clock and size limit settable for tests.
- `On == false` writes no new lines; the old file stays and still ages out.
- A static method builds the line, two spaces between fields:
  `2 fingers  120 ms  roll 31 ms  spacing 20%  moved 1%  landed 0@.41,.60 31@.61,.58  -> 2-rollright, profile Default, ran Key`
  One finger omits roll and spacing.

**App hooks** (App ~L1843-2046, Sequencer ~L699-766).
- Create it in the ctor (path: ini folder, `CornerTap.log`), apply `Log`/`LogDays`; apply again in the Settings save callback (~L1890); `Flush` on `ApplicationExit`.
- One line per touch at lift, from `Done` (~L1989), including touches ended by the stale expiry in `Raw` (~L1966).
- Log all touches with 2+ fingers. Log a 1-finger touch only if its start point lies where some `1-*` gesture is set in a profile that applies to the active window.
- End of line: gesture id, profile name and action type, or one reason nothing ran: `Why(...)` text, `no action set here`, `CornerTap in front`, `popup open`, `switched off`, `another action still running`. `Done` returns early when disabled; log before returning.
- Make `Sequencer.Result` report what happened to this touch (ran now, waiting for a second tap, nothing). A waiting tap's lift line says so. Double tap, hold (run from `Waits` ~L2002) and a delayed tap get a second line when they run: `-> 1-tap, profile X, ran Open`. `Ran` can also fire for an earlier pending tap during `Result`; that is its second line, not this touch's outcome.
- Never log window titles, app names, keys, typed text or Open targets. Only `DeedType` names and profile names.
- `.gitignore`: add `CornerTap.log` and `logbuild-hold/`.

**Tests.** New `CheckLog`, using a temp file: exact line for a 2-finger match and for a reason; one-finger line omits roll and spacing; old lines pruned and newer kept; a small test size limit drops the oldest half; unwritable path (a folder) does not throw and `Flush` returns; `On = false` adds nothing. Extend `CheckSequencer` (~L2309) for the three `Result` outcomes.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: "Tuning & log" tab

Needs Task 1 (`Config.Of`, measurements, `Why`) and Task 2 (`GestureLog`).

**SettingsForm (~L1532-1841).**
- A `TabControl` fills the window above the bottom bar, with tabs `Gestures` and `Tuning & log`. The present `content` panel moves into the first tab and keeps its name. The second tab has its own scrolling panel `tuning`. The bottom bar stays outside; Save covers both. Both tabs scroll if too small; keep minimum size 960x660 and DPI scaling (`MinContent` ~L1703, `Zoom` ~L1705).
- Remove the `swipe` and `tap` sliders, their labels, events and `Labels()`. The live "Last gesture" line on Gestures stays.
- Second tab, top to bottom:
  1. Table of `NumericUpDown` boxes, columns 1-4 fingers, rows: Tap max (ms, 150-600, step 10), Roll min (ms, 10-200), Spacing min (%, 0-40, note "0 = off"), Swipe distance (%, 5-25). Roll and Spacing are blank for one finger. No Range row. Names `tap1`, `roll2`, `spacing2`, `swipe1` and so on. One short line of help per limit: Roll min is first to last finger landing; Spacing min is the smallest sideways gap between neighbouring fingers.
  2. `resetlimits` button "Reset limits": puts defaults in the boxes; Save still applies them.
  3. `last` label: `Last touch: 2 fingers, 120 ms, roll 31 ms, spacing 20% -> left to right`, plus `, moved 12%` when the fingers moved. If nothing matched: `-> nothing: ` and the `Why` text. A held touch shows `-> hold`.
  4. `[x] Keep a log for [7] days   [Open log]` (`logon`, `logdays` 1-90, `openlog`).
- Changes write into the form's `cfg` clone and call `Dirty()`; respect `loading`.
- `TouchStart/Watch/Held/TouchEnd` (~L1826-1834): update `last` from the clone's (unsaved) values, calling `Finish` with `rollSet` accepting every roll and `holdSet` false.
- Open log: the App hands the form an `Action` that calls `log.Flush()`, creates the file if missing and opens it in the default text program (fall back to `notepad.exe`; catch errors). The form's ctor callers in tests pass none.

**Tests.** Extend `CheckWindows` (~L2841): lay out both tabs at the existing sizes and scales (100/125/150%), selecting each tab; read `Unshown`, `Laid` and the fault checker (~L2728-2840) and teach them tab pages if needed. Keep the Save/Close-visible and no-sideways-scroll checks, the latter for both panels. Add to the same method: typing values then saving gives them in the saved `Config`; Reset limits restores defaults and enables Save; `last` changes when Tap max changes and a touch is replayed. No screenshots: the layout check covers it.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: README

**Change `README.md`.**
- "Using it" (~L43): the two tabs; what each of the four limits means, per finger count, its default and range; "Reset limits"; "Last touch" updates before saving.
- A short log section: `CornerTap.log` next to the app, on by default for 7 days (1-90), 10 MB cap, "Open log"; which touches are logged; how to read a line, with the example from Task 2.
- "Known limits" (~L60): going back to an older version loses the new settings; `CornerTap.v6.ini` is the backup.
- "Privacy" (~L81-85): replace "It doesn't record them". Say the log is on by default and holds touch timings and positions, gesture names, profile names and action types; never window titles, app names, keys, typed text or Open targets. It stays on this PC; there is no network code. Keep the plain-text warning.

Check every statement against `CornerTap.cs` (Grep the names).

**Tests.** None new. **Commands.** Build and test as in the Header, once.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
