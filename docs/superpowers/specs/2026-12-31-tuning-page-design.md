# Tuning page that explains itself

## Problem

The user could not tell what the limits on **Tuning & log** did, "side to side tap spacing" most of all, or which one to change.

## Design

- One intro line: change a limit only if a gesture misfires.
- The limits table keeps its 1 to 4 finger columns. Each row has a plain name and, under it, what it does and when to raise or lower it.
- Names: Longest tap (ms), Hold wait (ms), Swipe length (%), Side-to-side tap: time (ms), Side-to-side tap: finger gap (%). The log and README use the same words.
- **Last touch** is a picture: numbered dots in landing order (fingers of one report share a number), a movement arrow, and the narrowest sideways gap with its percentage.
- Beside it: finger count, the gesture's symbol and name, or why there is no gesture.
- A table: touch length, time first to last finger, narrowest gap, distance moved, rest before moving. Each has the value, the limit for that finger count and a verdict.
- The kept touch is judged again when a box changes or on Reset limits.
- One line under the logging controls says what the log is for.

## Judging once

`Recognizer.Report` marks the measurements with the same tests `Judge` and `Roll` use. `Snapshot` keeps the last touch, as the next one reuses the recognizer. `Distance` is the number Swipe length is compared with. `Rest` runs from the last landing to the first movement, or to the lift.

## What it would run

- A touch that did run something while it was down (a scroll, a held button let go early) is shown as that gesture, "(scrolled)" for a scroll. Its measurement rows pass. "No gesture" is only for touches that ran nothing. `Recognizer.Took` remembers it.
- Under the picture, one line per profile: "Profile → Zone : symbol gesture", found with `Config.Resolve` as if that profile were in front, the default included. An inherited zone says "(from Default)". The profile in front at the touch says "(in front)".
- With no line: "Set by Windows", or that nothing is set. The list follows unsaved settings.
