# Hold and drag with several fingers

## Problem

Windows moves the pointer for one finger only. A two-finger **Hold right button** could not drag while both fingers stayed down.

## Drag

- While a hold keeps a button down and the owning trackpad has two or more fingers, CornerTap moves the pointer (class `DragMover`, called from `ButtonHold.After`). With one finger Windows moves it.
- A move is the average of the movements of the fingers present in this report and the last. A finger landing or lifting never makes the pointer jump. Part pixels are carried over.
- A move across the whole pad is the primary screen's width, times Windows' pointer speed / 10. Vertical movement is corrected for the pad's shape (`Recognizer.Tall`). There is no acceleration.
- Moves are sent as **absolute** mouse input over the virtual desktop (`KeySender.Move`). Windows would scale and accelerate relative input, so the fixed gain could not be kept. Cursor position and screen sizes are read per-monitor DPI aware.
- They carry `KeySender.Tag`, so CornerTap's mouse hook passes them through.
- Every release of the button (lift, timeout, click, switch off) stops the movement at once. Movement happens only on trackpad reports.

## Hold wait

- A limit per finger count, like Tap max: `holdms1` to `holdms4` in the ini, one row on the Tuning page, restored by **Reset limits**.
- Default 500 ms, range 200 to 1500, step 50. Like the other limits it applies to all profiles.
- The ini version stays 9. A missing key means 500.

## Hint

A row on the 2, 3 and 4 finger tabs set to a choice that holds a button shows, under the row: "Drag with the fingers you're holding, or lift all but one for normal pointer speed."

## To test on a trackpad

- Speed and feel of a two-finger drag.
- Three and four fingers: Windows may act on those gestures itself.
- Lifting to one finger during a drag: Windows should take over.
- Dragging across monitors and over elevated windows.
