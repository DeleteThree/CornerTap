# CornerTap round 3: new gestures

Branch `new-gestures`, built on 235d6f3. "(user)" marks the user's decisions. "(my call)" marks the designer's.

## Intent

A zone has 15 possible gestures today. Add double tap, hold, diagonal swipes, edge swipes and four fingers, so a small pad can do more. Keep Settings easy to read as the choices grow.

## Goals

- The new gestures work in zones and profiles like the old ones.
- Existing settings behave exactly as before.

## Non-goals

- New action types. An action is still one key string.
- Hold-and-tap, edge sliding, pinch, rotate and drag (round 4).

## Constraints

- One file, built by `build.cmd` with the .NET Framework 4 compiler.
- Spots without a new gesture keep today's timing and blocking.

## Approaches

**Settings**
- **List of what's set. Chosen (user).** Short, but unused gestures show only in the Add dialog.
- **Tabs per finger count.** Shows every choice, but there are four tabs to check.

**Recognition**
- **Extend the current recognizer and give it a clock. Chosen (my call).** One place settles tap against hold against swipe, and `--check` can test it.
- **A separate detector per gesture.** Detectors can disagree and fire twice.

## Decisions

### Gestures and ini names

One table holds each gesture's name, label and kind. The loader, Settings, blocking and warnings all use it, so round 4 can add rows.

| Gesture | Ini name after the finger count |
|---|---|
| Tap, straight swipes | `tap` `left` `right` `up` `down` (unchanged) |
| Double tap, hold | `double` `hold` |
| Diagonals | `upleft` `upright` `downleft` `downright` |
| Edge swipes, named by starting edge | `edgeleft` `edgeright` `edgetop` `edgebottom` |

Finger counts are 1 to 4. Edge swipes are one finger only (my call): with more fingers, some always start away from the rim. Five fingers still do nothing.

Example: `4-tap=Win+Tab`, `1-edgeleft=BrowserBack`.

### Which gesture wins

A movement can fit up to three gestures. Try them in this order: edge, diagonal, straight. A more specific profile still comes first: try all three in it before moving to the next profile (my call).

- **Diagonal:** within 22.5 degrees of a true diagonal, corrected for pad shape as now. Its length is measured along the slant (my call). If no diagonal is set there, today's straight-swipe rule applies unchanged (user).
- **Edge:** the first reported point is in the rim strip and the main movement is inward. The strip is 5% of the pad's width at the sides, 7% of its height at the top and 10% at the bottom (tuned in the test build). The zone must contain that point. If no matching edge swipe is set, it is an ordinary swipe.
- **Corners:** the main direction decides. From the top left corner, mostly right is a left-edge swipe and mostly down is a top-edge swipe (my call).
- Swipe length and the 0.5 s limit are as today.

### Hold

- Fires 500 ms after the last finger lands (my call), if no finger lifted and the touch hasn't moved. Use a timer, since a still finger may send no reports.
- The touch is then used up. It can't also be a tap or swipe.
- Where a hold is set, a tap must end before the hold fires, even if "Longest tap" is 600 ms. Elsewhere that slider works as now.
- Moving the pointer and then resting doesn't fire it. Resting a finger still from the start does, which is a stated limit.
- A press-click that reaches Windows cancels the hold, so click-and-drag works.
- If the trackpad marks a contact as a palm, it can't be a hold (my call). Other gestures ignore this mark, as today.

### Double tap

- Two taps with the same finger count, both in the zone. The second must start within 300 ms of the first lifting.
- Where one is set, a single tap waits those 300 ms, or until a second touch that started in time is settled. If that touch isn't a matching tap, run the single tap first, then judge the second touch normally.
- If the front window changes, settings are saved or CornerTap is turned off during the wait, drop the single tap (my call).
- **Double tap set, but no single tap:** hold back Windows' click during the wait, then send that same click if no second tap comes (my call). Ordinary clicking still works there, about 0.3 s late. Otherwise a double tap would also double-click.
- A held click is sent where the first tap happened, then the pointer goes back (my call). If the front window has changed, drop it. If CornerTap is turned off or settings are saved during the wait, send it at once (my call).
- "Set" follows normal profile fallback, so a double tap in an Everywhere profile also delays taps in other profiles at that spot.

### Blocking clicks, movement and scrolling

- **Taps:** as today. A double tap blocks clicks until half a second after its second lift.
- **Holds:** nothing is blocked while waiting. Once fired, block clicks, movement and scrolling until all fingers lift, and clicks for half a second more. Put the pointer back where the touch began before running a one-finger hold, as swipes do.
- **Diagonals:** the same as straight swipes.
- **Edges:** hold the pointer only for touches that start in the strip of an edge set in that zone. A zone with only edge swipes leaves the pointer alone elsewhere.
- Double tap and hold must not count as swipes here. Today's code treats anything but `tap` as one.
- Tap-and-drag does not work where a double tap is set (tested; accepted by the user as a limit). Pressing and dragging does. The Add dialog, under Double tap, and the README say so. Very quick press-clicks may not work in tap or double-tap zones.

### Four fingers and Windows

- Same gestures as three fingers (user). This PC's trackpad reports five finger slots.
- Trackpads may support only three contacts. A four-finger touch could then look like a three-finger one. If the trackpad's maximum can be read, the dialog says "This trackpad reports up to 3 fingers." Don't disable the choice (my call), as another trackpad may be used.
- Add `FourFingerTapEnabled` and `FourFingerSlideEnabled` to the conflict check. Both exist on this PC.
- Double taps count as taps, and diagonals as swipes. Holds give no warning (my call), since Windows shouldn't see them as taps.
- Combine three- and four-finger conflicts in one message. Three-finger messages keep their current wording.

### Settings window

A scrolling list replaces the button grid, in the same space:

```
Gestures in this zone              [Add gesture]
One finger    Tap          <            [Edit] [Remove]
One finger    Double tap   Play / pause [Edit] [Remove]
Four fingers  Swipe up     Task view    [Edit] [Remove]
```

- Sort by finger count, then in table order. An empty list says "No gestures yet."
- **Add gesture** opens one dialog: Fingers, Gesture, then today's key box and common actions. The actions round can replace that lower part.
- **Edit** opens the same dialog filled in. Fingers and gesture can be changed there too (my call).
- Choosing a gesture that is already set shows its action and "Already set. OK replaces it."
- Remove doesn't ask first, because nothing is final until Save (my call).
- Offer only the edges the zone reaches. If the zone is later moved away, its row says "Zone must touch the left edge" (my call).
- Short notes in the dialog: double tap delays single taps here; a hold can fire if a finger rests here.

### Pad picture and live text

- Zones list gestures in the same order, such as `1x double tap  Play / pause`, and cut off with "..." when full.
- The "Last gesture" line uses the profile being edited and the same rules as real use, including waits. Holds show as they fire.
- It explains fallbacks: "One finger, swipe up-right, used as swipe up -> K".

### Settings file

- Save as `version=4`. Versions 2 and 3 still load.
- Before the first version 4 save, copy the old file to `CornerTap.v3.ini` (or `.v2.ini` for version 2). Read the version from its own line, not by searching the whole file.
- An older CornerTap ignores the new gestures and loses them if it saves.
- The parked new-actions design also uses version 4. It must move to 5.

## Early hands-on tests

Use a throwaway build that only logs, plus blocking for test 1. Do this before the Settings work. If one fails, stop and tell the user.

1. **Double tap:** with Windows' tap-and-drag on, are both clicks held back, and does a lone tap still click once?
2. **Edges:** swipe in from off the pad on all four sides. Where is the first point, and does Windows react itself?
3. **Holds:** use the pad normally for ten minutes with a hold in a bottom corner. Count accidental holds from thumbs and palms.

## Testing with --check

- All 15 old gestures give the same results. A version 3 sample loads, saves and reloads the same.
- All new gestures and four-finger ones are recognized; five fingers give nothing.
- Diagonals: at the angle limits, and falling back when unset.
- Edges: just inside and outside the strip, each corner direction, zone not at the rim, and falling back.
- Holds: fires once, no tap after, canceled by movement, an early lift or a click, and correct with "Longest tap" at 600.
- Double taps: in time, too late, different finger counts, tap then swipe, no wait where unset, and click held then sent.
- Profile order with a straight swipe in one profile and a diagonal in another.
- Four-finger warnings alone and combined with three.

View Settings once by hand, at normal and enlarged display scaling.

## README

Update the gesture list, screenshot and four-finger warning. Add limits: single taps wait where a double tap is set; a resting finger can trigger a hold; edge swipes need a zone at the rim; some trackpads can't report four fingers.

## Left to the builder

- Class names, timer type, list control, spacing and exact note wording.
- How the live text and real use share the rules.
- How to read the trackpad's maximum finger count. Skip the note if it isn't simple.
