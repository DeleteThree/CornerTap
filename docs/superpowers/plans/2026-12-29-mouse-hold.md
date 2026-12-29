# Mouse button hold: implementation plan

## Header

**Goal.** A new action "Hold mouse button" (left, right, middle) on a Hold gesture: the button goes down after the 500 ms rest, the user drags with one finger, it releases when the last finger lifts. It must never stay down.
**Spec.** `C:\ClaudeCode\CornerTap\docs\superpowers\specs\2026-12-29-tuning-log-hold-design.md`
**Files.** `C:\ClaudeCode\CornerTap\CornerTap.cs` (whole app and self-test), `README.md`, `.gitignore`.

**Order.** Task 1 first (it can run before `2026-12-29-tuning-log.md`; it needs the user). Tasks 2-5 need that plan finished: they use `GestureLog`, ini version 7 and the new `Recognizer.Finish`. Line numbers below are from before that plan; Grep for names.

**Conventions.**
- One C# file, CRLF, C# 5 only (no `$""`, `?.`, `nameof`, `=>` members). No libraries.
- No commits, no branches. Ignore `logbuild\`. Do not touch `%LOCALAPPDATA%\CornerTap`.
- Our own input carries `KeySender.Tag`; `KeySender.Press("LButton")` / `LetGo("LButton")` send only down / up (~L429).
- Nothing slow in the mouse hook; send input from it with `BeginInvoke` (as ~L1902).
- Tests are `Check*` methods using `Expect(s, name, got, want)`, listed in `Check` (~L2596-2640).
- Build and test (PowerShell, in `C:\ClaudeCode\CornerTap`):
  `& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /out:CornerTap.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll CornerTap.cs`
  `$p = Start-Process .\CornerTap.exe --check -Wait -PassThru; $p.ExitCode; Select-String 'FAIL|ALL PASSED' check.txt | Select-Object -Last 15`

**Shared names.** `DeedType.HoldButton`, `Deed.Value` = `left` / `right` / `middle`, ini value `hold: right`; `class ButtonHold` (Task 3).

## Task 1: Trackpad test with a throwaway build

**Question to answer.** After a multi-finger hold drops to one finger, does Windows move the pointer with that finger?

**Build.** Copy `CornerTap.cs` to `logbuild-hold\CornerTap.cs` and change only the copy. Add `logbuild-hold/` to `.gitignore` if absent.
- Every hold, 1-4 fingers, whatever the settings (in `Waits` ~L2002, when `HoldDue` is true): for one finger first `SetCursorPos` to the touch start as `Act` (~L2015) does; then `KeySender.Press("LButton")`; set a flag. Run no configured action.
- While the flag is set, in `Hook` (~L1895), before the existing blocking: let movement (0x200) through; block wheel (0x20A, 0x20E); a real button down releases and is blocked, as is its up.
- Release (`LetGo("LButton")`, once) when: `Active.Count` reaches 0 in `Raw` (~L1966); a new touch starts; the app exits; or 15 s pass (a separate WinForms timer).
- Keep the main timer running while the flag is set.
- Build with the Header's csc line, using `/out:logbuild-hold\CornerTap.exe logbuild-hold\CornerTap.cs`. Do not run it; do not press Save in it.

**The lead gives the user these steps.**
1. Exit the running CornerTap (tray, Exit). Run `C:\ClaudeCode\CornerTap\logbuild-hold\CornerTap.exe`.
2. Open Notepad with a few lines of text.
3. One finger: rest it half a second over the text, then move. Pass: text gets selected.
4. Two fingers: rest half a second, lift one, move the other. Pass: the pointer moves and selects text. Fail: the pointer stays put.
5. Repeat step 4 with three fingers (and four if they use it).
6. After each try lift all fingers. Pass: moving again selects nothing.
7. Exit the test build; start the usual CornerTap. If a button seems stuck, click the trackpad.

**Outcome.** Record pass/fail for 1, 2, 3, 4 fingers in this file under this task.
- All pass: continue as written.
- Multi-finger fails: one-finger hold still works, and Tasks 2-5 are still built. Before Task 2, ask the user whether to offer the action on the one-finger hold only (recommended) or also on the others.
- One finger fails too: stop and report to the user.

**Tests.** None. **Commands.** The build only.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

(The throwaway build needs no suite run.)

**Result (2026-12-29, user's trackpad):** pass for 1, 2 and 3 fingers. 4 not reported. Continue as written.

## Task 2: Action type, settings file and dialog

**Change `CornerTap.cs`.**
- `DeedType` (~L47): add `HoldButton` last. Grep `DeedType.` and `Type ==` and handle every switch.
- `Deed` (~L51-98): allowed only at `Place.Gesture`, never in a popup choice, step or toggle side. `Label()` gives "Hold left button" (right, middle); `Details()` to match.
- Read (~L229-257) and Write (~L281-289): prefix `hold: ` with `left|right|middle`; anything else is a broken line. On load, drop it on any gesture that is not `1-hold`..`4-hold` (kind `GKind.Hold`), like other broken lines.
- `ActionDialog` (~L1004-1296): `TypeNames` gets "Hold mouse button" (order must match the enum). `PanelFor` needs its own branch before the last fall-through (which is Pause): a Left / Right / Middle choice and a short help line (rest half a second, drag with one finger, lift to release). Add cases to `Complete`, `Entered` and the existing-value fill.
- On a non-hold gesture the panel explains "Only works on a Hold gesture." and OK stays disabled. `Check()` (~L1218) must look at the current gesture id, and `Pick()` (~L1295) must call it when the fingers or gesture change.
- If Task 1's outcome limits it to one finger, allow only `1-hold`, in load and dialog, with matching text.
- `App.Act` (~L2015): for `HoldButton`, do nothing yet (never pass it to the runner).

**Tests.**
- New `CheckMouseSettings`: `hold: left|right|middle` on `2-hold` survives save and load; `hold: left` on `1-tap`, a popup choice with it, and `hold: up` are dropped; label text.
- `CheckEditor` (~L2914): OK disabled on a tap, enabled on a hold, and follows a gesture change in the add dialog.
- `CheckWindows` (~L2841) already lays out every type; it must pass for the new panel.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 3: `ButtonHold` class and its tests

A testable class holding the button state, with no Windows calls inside. Read `Recognizer` (~L569-652) first: `Expire`, `Update`, `Start`, `Active`.

**Interface.**
- Ctor: `Action<string,bool> send` (button, down), `Func<string,bool> isDown`, `Action<string> released` (cause, for the log).
- `bool Down`; `bool Begin(Recognizer owner, string button, long now)`: false if already down or a release is still pending; otherwise one press, remember `owner` and `owner.Start`.
- `void After(Recognizer q, long now)`: called after each report has been applied. Ignore other recognizers. Otherwise note the time, then: `q.Start` differs from the remembered value: release, "lift report lost"; `q.Active.Count == 0`: release, "fingers lifted"; else stay down. Dropping 2 to 1 finger, more fingers and palm change nothing.
- `void Tick(long now)`: no report for 10 s (includes a removed trackpad): release, "no reports for 10 s". Also retries a pending release.
- `void Release(string cause)`: safe to call any number of times; one `released` call per press. After sending up, a later `Tick` checks `isDown`; if still down (lock or UAC screen), send up again until it reports up.
- `void RealPress()`: releases, and ends retrying.

**Lost lift and the 2 s expiry.** `Recognizer.Expire` (2 s) must not end a held touch by itself: some pads stop reporting a resting finger. `Expire` then `Update` with the same contact near its old place restores the touch and keeps `Start`; a different contact starts a new touch with a new `Start`. Confirm this in `Update`, including for 3 fingers reduced to 1 (positions in `Active` must stay current). Fix `Recognizer` only if a test shows it does not hold.

**Tests.** New `CheckButtonHold` with a fake sender list, driving a real `Recognizer` as `CheckQuiet` (~L2215) does: one press at begin, second `Begin` refused; lifting 2 to 1 keeps it down; last lift gives exactly one release; 3 s silence then the same finger keeps it down; lost lift then a new touch elsewhere releases, and that touch still judges as a tap; late lift-only report releases; 10 s silence releases, 9 s does not; reports from another recognizer are ignored; `Release` twice sends one up; `isDown` stuck true resends each `Tick` until false; `RealPress` stops retrying.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: Wire it into the app

Needs `ButtonHold` (Task 3) and `GestureLog`. Change `App` (~L1843-2046) and `Main` (~L2968).

- `send` uses `KeySender.Press`/`LetGo` with `LButton`/`RButton`/`MButton`. `isDown` uses `GetAsyncKeyState` 1, 2 or 4 (physical buttons, same as SendInput, so swapped buttons need nothing). `released` logs `-> released left button: <cause>`.
- `Act`: `HoldButton` calls `Begin` with the recognizer that held, after the existing 1-finger `SetCursorPos`. Pass that recognizer through from `Waits`. If the runner is busy, do not start and log `another action still running`; if `Begin` refuses, do not start.
- `Raw` (~L1966): after `p.Report`, call `After(p.Rec, t)` before any `Done`. While this pad's button is down and `Expire` returned true, apply the report first and do not call `Done` or the first-finger setup (`seq.Start`, `Cursor0`) for a touch that continues; a new touch gets the normal setup after the release.
- `Waits` (~L2002): call `Tick`; keep the timer running while down or a release is pending. No other hold or tap runs while down.
- `Hook` (~L1895), checked first when down: movement passes; wheel is blocked; any real button down (0x201, 0x204, 0x207, 0x20B) calls `RealPress` via `BeginInvoke`, is blocked, and its matching up is blocked too (reuse `ClickGate`'s ups set if it fits). Also allow this while the tray checkbox is off, if a release is pending.
- Release on: tray "Enabled" off; Save in Settings (~L1890); `ApplicationExit`; `Application.ThreadException` (release, then show `ThreadExceptionDialog` and exit on Abort, keeping today's behaviour); `AppDomain.UnhandledException` and `ProcessExit`; `SystemEvents.SessionSwitch` (lock, console or remote disconnect, logoff), `SessionEnding`, `PowerModeChanged` (suspend). Set thread exception handlers before the first form is created; unsubscribe `SystemEvents` on exit.

**Tests.** Extend `CheckButtonHold`: `Release` with each app cause is harmless when nothing is down. Put any new hook decision in a small static method (message, down state) and check: move passes, wheel blocks, button down releases and blocks. The real wiring is checked by hand in Task 5.

**Commands.** Build and test as in the Header.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 5: README and hand checks

**Change `README.md`.**
- "Using it": the action; only on a Hold gesture; rest, drag with one finger, lift lifting the last finger releases (right-drag shows its menu then; middle scrolls where the program supports it). Scrolling is blocked and no other gesture runs meanwhile; a click releases.
- "Known limits": ending CornerTap from Task Manager can leave the button down (click that button to clear it); input may not reach programs run as administrator; released after 10 s without any trackpad report.
- State only what Task 1 showed about multi-finger holds. The log section mentions release lines.

**The lead gives the user these checks** (test build from the repo folder, usual CornerTap exited): right-drag a file, left-drag a window, middle-scroll a page, each with 1 finger and with 2; lock the screen mid-drag (Win+L) and confirm no button is stuck; rest a finger still for more than 10 s and look in the log for the 10 s cause; change a limit and watch "Last touch". Installing is a separate step the user approves.

**Tests.** None new. **Commands.** Build and test as in the Header, once.

Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.
