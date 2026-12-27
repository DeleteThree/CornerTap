# Plan: conflict warnings and practice view

Update 2026-12-27: the practice window and recent-touch list were removed at the user's request; only the gesture warning remains.

Line numbers are approximate.

## Header

**Goal.** Warn about clashing Windows gestures; add a practice window and recent-touch list.

**Files.** Code and tests (`App.Check()`) are in `C:\ClaudeCode\CornerTap\CornerTap.cs`.

**Rules**
- C# 5 only (.NET 4 `csc`): no `$""`, `?.`, `=>` members, `out var`, `nameof`. No new dependencies. Non-ASCII uses `\u`.
- Keep the uncommitted mouse click changes. Do not commit, stash or restore.
- Never write Windows settings. Never put touches or window titles on disk, in the ini, in `check.txt` or on a network.
- No ini change, no change to which gestures fire or thresholds, no second copy of gesture rules, no notices or pop-ups.

**Build and test** every task (PowerShell). Pass means `ALL PASSED`.

    & C:\ClaudeCode\CornerTap\build.cmd nopause
    Start-Process C:\ClaudeCode\CornerTap\CornerTap.exe -ArgumentList '--check' -Wait
    Select-String -Path C:\ClaudeCode\CornerTap\check.txt -Pattern 'FAIL|ALL PASSED'

- An installed CornerTap is running from `%LOCALAPPDATA%\CornerTap`. Never stop a CornerTap process or touch that folder. These commands are safe.
- Run the repo exe only with `--check`. Other starts can open a blocking box or window.

## Task 1: One shared judge

1. `Recognizer` (~256-284): move `Finish`'s logic into one classify method giving gesture id, `Why`, duration ms and movement `max(|dx|,|dy|/Tall)`. `Finish` keeps its signature and result (id only when `Why.None`).
   - `enum Why { None, Off, TooManyFingers, HeldTooLong, MovedTooLittle, TooSlow, WrongWindow, OutsideZones, NoAction, Fired }`
   - Over 3 fingers: id null. Not moved: `n-tap`, `HeldTooLong` if over `tapMs`. Moved: the direction id even when rejected; test `MovedTooLittle` (under `swipeMin`) before `TooSlow` (over `SwipeMs`).
2. New `Verdict` (Why, id, fingers, ms, movement, limits, profile name, zone name, keys, gap, direction) and `static class Judge`:
   - `Verdict Decide(Recognizer q, long now, Config c, Func<Profile,bool> ok, bool enabled)`, no side effects.
   - `float Gap(Zone z, float x, float y, out string dir)`: larger axis distance outside the zone (0 inside); `dir` is the point's side ("above", "below", "left of", "right of").
   - First match wins: `Off`; classify reasons; `WrongWindow` (`c.Find` fails with `ok`, succeeds with all profiles; report that profile); `Fired` (`Find` succeeds); `OutsideZones` (start in no zone of any `ok` profile; report the nearest `ok` zone having this gesture, only if gap <= 10%); `NoAction` (inside a zone lacking the gesture; report it).
3. `Verdict` text (`bool practice`) and gesture label. Same meaning as:
   - "CornerTap is turned off"; "4 fingers; up to 3 are supported"
   - "Held 480 ms; the longest tap is 350 ms"; "Moved 5%; the shortest swipe is 7%"; "Took 700 ms; the longest swipe is 500 ms"
   - `Would fire in profile "YouTube", which doesn't match this window`
   - `Started 1% above "Bottom center" (YouTube)` (rounded, minimum 1), else "Not in a zone"
   - `"Bottom center" has no action for two-finger tap`
   - `Sent "l"`, practice `Would send "l"` (`KeySender.Show`)
4. `Front` (~237): add `static bool Read(out string title, out string app)` for the foreground window, false if it is our process. `Active(p)` uses it, same behavior.
5. `App.Done` (~688): `Read` once; `ok` = `p.Matches(title, app)`, always false for our window; call `Decide` with `on.Checked`. Call `ui.Gesture` as today (classify accepted it). Act only on `Fired`, in today's order: arm gate, restore cursor or suppress wheel, `Send`. The hook still uses `active`.

**Tests** (with `Sim`): one per `Why` except `None`, with text where it has numbers or names. Include y=.74 over `T=.75` ("1% above"), over 10% away, and a 58 ms swipe that fires.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 2: Conflict banner in Settings

1. New `static class Conflicts`, rules as a table (fingers, tap or swipe, value name, kind). Evaluate takes `Config` and a `Func<string,object>` reader; returns text (empty = hide) and warning or note.
   - Real reader: `HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad`, read-only.
   - Missing, unreadable or non-`int` is null. "On" is any int but 0 (this PC stores -1); never test "equals 1".

   | Configured in any profile | Value | Result |
   |---|---|---|
   | 3-finger tap | `ThreeFingerTapEnabled` not 0 | warning |
   | 3-finger swipe | `ThreeFingerSlideEnabled` not 0 | warning |
   | either | null | "Can't tell if Windows also uses this. Check its touchpad settings." |
   | 2-finger swipe | `PanEnabled` not 0 or null | mild note: some apps may still scroll; never advise turning scrolling off |
   | 1-finger, 2-finger tap | any | nothing |

   - One warning block: "Windows also uses three-finger swipes." (or "taps", "taps and swipes"); "Both will happen in: Profile > Zone" (at most two, then "and N more"); "In Windows, set three-finger swipes to \"Nothing\"."; for swipes, "This affects all directions."
2. `SettingsForm` (~495-499):
   - Drop the three-finger paragraph; keep the other two at about `(600,416,384,72)`.
   - Banner panel at about `(600,488,384,150)`: text plus "Open touchpad settings" button (same start as the link). Amber for warning or unknown, neutral for note only, hidden when empty. The longest case must fit.
   - Move the existing link to about `(600,646,180,20)`. Window size unchanged.
   - Refresh from the edited `cfg` at the end of the constructor, in `Dirty()` and in `OnActivated`.

**Tests:** values 0, -1 (4294967295), 4 and null, with and without a matching action, for 3-finger tap, 3-finger swipe and 2-finger swipe. 1-finger and 2-finger tap: nothing. Three zones: "and 1 more".

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Lead step after Task 2: registry meaning check (needs the user)

User changes, lead reads: `Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad | Select-Object ThreeFinger*,PanEnabled`.

1. User notes the current three-finger choices.
2. User sets taps to "Nothing"; read. Another choice; read.
3. Same for swipes; ask if directions are separate.
4. User restores the originals.

If 0 is not "Nothing" or directions differ, fix table, tests and spec. All are 0 now. Tasks 3-4 need not wait.

## Task 3: Practice window

1. `PadView` (~348-416): add a read-only flag (no drag, select or resize cursors) and a last trail: start dot `(SX,SY)`, line to `(LX,LY)`.
2. New `PracticeForm` "CornerTap practice" (`SettingsForm.UiFont`, DPI autoscale), top to bottom: "Pretend I'm in:" list; "Nothing is sent." plus settings used; a turned-off note (real touches ignored); pad; "Fingers 1 | Start 50%, 74% | 58 ms | Moved 12%"; "Swipe left: IGNORED" or fired, then the reason; about 180 px free at the bottom for Task 4.
3. Target list:
   - Open windows, then "Profile: X" entries; refresh on drop-down.
   - List in `Front` via `EnumWindows`: visible, titled, not ours, not tool or cloaked (`DwmGetWindowAttribute` 14), not "Program Manager". Default: first non-topmost (the last used).
   - Read the title at each judgment; if `IsWindow` fails, say it closed and ask for another.
   - Window: `ok` = `p.Matches`. Profile: only that one, remembered by index and name (Save replaces objects).
4. Config: the edited one while Settings is open (`SettingsForm` exposes `cfg` and `dirty` read-only), else saved. Say "Using your unsaved changes", "Using Settings' current values" or "Using saved settings". Pad shows zones of `ok` profiles. Refresh on activate, change and touch.
5. Open from a tray "Practice" item and a Settings "Practice" button at about `(482,640,94,34)`, wired by a public event (constructor unchanged). `App.ShowPractice()` mirrors `ShowSettings()`.
6. `App.Raw` redraws the practice pad like `ui.Touch()`. When a touch ends with `Form.ActiveForm == practice`, `Done` passes it to the form, which calls `Decide(..., enabled: true)`. Never send keys or move the cursor. Otherwise do not judge.
7. Blocking: `static bool PracticeBlock(bool fingersDown, bool overPad, bool inFront)`, true only if all three. In `App.Hook` (~648):
   - The practice branch handles untagged events even when turned off; existing blocking still needs `on.Checked`; with no practice window nothing changes.
   - `fingersDown`: any pad has contacts. `overPad`: `GetCursorPos` inside the pad's screen rectangle.
   - If true, eat `0x200`, `0x20A`, `0x20E`.
   - Button downs use a second, practice-only `ClickGate`, called only when over the pad and in front, `touching` = the result. Ups always use its `Up`.
   - Arm it when practice recognizes a tap over the pad.

**Tests:** all eight `PracticeBlock` combinations.

Do not launch the window.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Task 4: Recent real touches and README

1. New `class RecentLog`, memory only: newest first, max 20 (time, app, title, gesture label, reason, count), "last seen" time, `Clear()`. Add takes recognizer, `Verdict`, config, app, title, time.
   - Every add updates "last seen".
   - List only if `Fired`, or duration <= 1000 ms, 1-3 fingers, and start within 5% (`Judge.Gap`, 0 inside) of a zone in any profile with an action for that finger count (`Act` key's first digit).
   - Merge into the newest when window, gesture, `Why` and zone match (not text): count up, update time and text.
2. `App` owns one. In `Done`, after any action, fired or not, add inside `try/catch`, only if `Front.Read` was true. Reuse the `Verdict`; never re-judge. Refresh practice if open.
3. `PracticeForm` bottom: "Recent real touches"; "Last touch seen: HH:mm:ss" or "none yet"; read-only scrolling list (time, trimmed window, gesture and reason, "x3" if merged); "Kept in memory until exit." and Clear.
4. `README.md` (keep existing edits):
   - "What it does": the gesture warning; practice window with recent touches.
   - Three-finger known limit: Settings warns and links to Windows; CornerTap changes no Windows settings.
   - Privacy: replace "It doesn't record them". About 20 recent touches, with app names and window titles, stay in memory until exit or Clear, never saved or sent.

**Tests** (synthetic names): 25 distinct leave 20; repeats merge; a long pointer move only updates "last seen"; a short unfired touch near a zone is listed; four fingers are not; `Clear` empties.

**Limits:** Run only the tests named in this task, and the existing suite once at the end of the task. No mutation testing, and no screenshots or headless-browser runs, unless this task says so. Keep command output short (for example `| tail -30` or a grep); never print whole logs or large files. In PHP projects, run `php -l` on every PHP file the task changed.

## Lead step at end: checks by hand (needs the user)

Ask the user to exit the installed copy first (single-instance lock). Check: practice sends nothing; a practice swipe over the pad leaves the pointer still and buttons stay reachable; a real touch gets listed; the banner clears on return from Windows settings.
