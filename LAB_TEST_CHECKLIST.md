# ARCWT — Quest 3 Lab Test Checklist

**Build under test:** `Builds/Quest/ARCWT-LabTest-v3.apk`
**Branch:** `feat/xr-writing-paper-calibration`
**Unity:** 6000.6.0f1 (Android Build Support: OpenJDK + SDK & NDK)
**Package:** `com.gatech.archinesewritingtutor` — versionName `0.4`, versionCode `2`
**SHA-256:** `2104026623FBA2525ABC0BD55B26087F1711373B6EEA722800678DC5EFA9E0AE`
**Size:** 60,889,131 bytes · arm64-v8a only · Vulkan · minSdk 32 / targetSdk 34

The previous build `ARCWT-LabTest-v2.apk` and tag `lab-quest3-2026-09-17-v2` are untouched and
remain the fallback.

---

## Read this before you start

**The writing input is a controller-ray proxy, not pen-tip tracking.** The app points a ray from
the right controller at the calibrated paper plane and treats that as the pen. A `PASS` means
*the proxy trajectory matched the target stroke* — it does **not** mean the system recognized
anything you wrote with a real pen. The headset panel states this on its second line, every
frame, on purpose. Do not report stroke recognition as a working feature.

The **≈5 mm registration figure is a target to measure, not a capability to assume.** Section 5
is where you find out what this build actually achieves.

---

## Controls (no keyboard needed)

| Control | Action |
|---|---|
| Right **trigger** | write on the paper (hold) — or capture a corner while calibrating |
| Right **A** | start / restart paper calibration |
| Right **B** | retry the current phase |
| Right **stick click** | replay the demonstration for this stroke |
| Left **X** / **Y** | previous / next character |

Editor/PC keyboard equivalents: `C` calibrate · `1`–`5` character · `R` retry · `G` replay ·
`T` restart · `N` skip · `F1` flat HUD.

The in-headset panel floats up and to the left and shows: execution mode, **input mode**,
calibration state, paper size, character, stroke *n/N*, phase, and the last PASS/RETRY.

---

## 1. APK installation and initial launch

- [ ] Quest 3 in Developer Mode, USB-C connected, **Allow USB debugging** accepted
- [ ] `adb devices` lists the headset as `device` (not `unauthorized`)
- [ ] `adb install -r Builds/Quest/ARCWT-LabTest-v3.apk`
- [ ] Verify the installed build is v3, not v2:
      `adb shell dumpsys package com.gatech.archinesewritingtutor | findstr versionName`
      → expect `versionName=0.4`
- [ ] Launch from **Library → Unknown Sources → ARChineseWritingTutor**
- [ ] App reaches the scene without crashing; note time-to-first-frame: ______ s

## 2. Passthrough visibility

- [ ] Passthrough is visible (you can see the room)
- [ ] The virtual paper and guide are composited over passthrough, not over black
- [ ] Passthrough is stable, not flickering, when you turn your head
- [ ] Lighting adequate for the real sheet to be visible: yes / no

Observations: ______________________________________________

## 3. Controller and button functionality

Confirm each control produces the logged effect (watch `adb logcat`, section 13).

- [ ] Right controller is tracked; a pointer pose exists
- [ ] **A** → panel shows `Capture TOP LEFT (1/3)`; log shows `calibration started`
- [ ] **Trigger** → captures a corner while calibrating; log shows `TOP LEFT captured at …`
- [ ] **B** → retries the phase; log shows `button B: retry phase …`
- [ ] **Stick click** → replays the demo; phase returns to WATCH, stroke number unchanged
- [ ] **X** / **Y** → previous / next character; log shows the new glyph and pinyin
- [ ] Holding a button does **not** repeat the action

If a control does nothing, record whether the log shows the button at all — that distinguishes
"binding missing" from "action ignored".

## 4. Calibration using a real paper sheet

- [ ] Place a real sheet flat on the desk; measure it with a ruler first
- [ ] Press **A** → `Capture TOP LEFT (1/3)`
- [ ] Aim at the sheet's top-left corner, pull trigger → `Capture TOP RIGHT (2/3)`
- [ ] Top-right corner, trigger → `Capture BOTTOM LEFT (3/3)`
- [ ] Bottom-left corner, trigger → `Calibration: Ready`
- [ ] Releasing that final trigger does **not** start a stroke
- [ ] Press **A** again mid-sequence and confirm it restarts cleanly

## 5. Paper dimensions compared with a physical ruler

```
Paper type:              A4 / Letter / other: ____________

Measured width:          ______ m      Panel width:   ______ m    Δ = ______ mm
Measured height:         ______ m      Panel height:  ______ m    Δ = ______ mm

Corner alignment error, by eye, at each corner:
   TL ______ mm   TR ______ mm   BL ______ mm   BR ______ mm
```

The ≈5 mm figure is the engineering target being measured here. Record what you get, whatever
it is. Repeat the calibration three times without moving the sheet and record the spread —
repeatability matters as much as any single number.

```
Run 1 width ______  Run 2 width ______  Run 3 width ______   spread ______ mm
```

## 6. Virtual grid alignment

The guide draws a thin **cell outline** around the character box, derived from the same
coordinate pipeline as the strokes.

- [ ] The cell outline sits on the paper plane, not floating above or sunk below it
- [ ] The outline looks square (it is a square in metres by construction)
- [ ] The outline is centred on the sheet
- [ ] With a non-A4 sheet, the character still looks square and centred, not stretched

## 7. Drift under normal head movement

- [ ] Calibrate, then look away and back — the paper stays on the real sheet
- [ ] Stand up, take two steps, return — note any shift: ______ mm
- [ ] Lean in close (writing posture) — note any shift: ______ mm
- [ ] After 5 minutes of normal use, re-check corner alignment: ______ mm

## 8. Legibility at handwriting scale

- [ ] The character guide is readable at normal writing distance (~35–45 cm)
- [ ] Stroke start (green) and end (red) dots are distinguishable
- [ ] The direction arrow is visible and points the right way
- [ ] The current stroke is clearly distinct from completed and upcoming strokes
- [ ] The status panel does **not** obstruct the writing area
- [ ] Panel text is readable without moving your head

## 9. Watch / Trace / Write operation

Primary validation character: **永** (5 strokes). Use `X`/`Y` to reach it.

- [ ] WATCH animates the current stroke start→end, then advances on its own
- [ ] TRACE shows the full target stroke
- [ ] A reasonable traced stroke gives PASS and moves to WRITE
- [ ] WRITE fades the guide down but keeps the start/end dots
- [ ] A PASS in WRITE advances to the next stroke, which starts at WATCH
- [ ] A poor stroke gives RETRY with a readable reason, and does not advance
- [ ] Stick click replays the demo without losing your place
- [ ] Completing all 5 strokes reaches the completion state

Note whether the pass/fail thresholds feel right — **but do not tune them in the lab.** Record
the numbers from the log and tune afterwards against real data.

## 10. Audio feedback

Four cues, synthesized at runtime (no audio assets): rising pair = PASS, falling pair = RETRY,
three rising = character complete, short double = calibration succeeded.

- [ ] PASS cue plays on a passing stroke
- [ ] RETRY cue plays on a failing stroke, and is distinguishable from PASS
- [ ] Calibration success cue plays once, not repeatedly
- [ ] Character completion cue plays once, after the final stroke's PASS cue
- [ ] Cues are audible but not startling at lab volume
- [ ] Cues do not interfere with writing on the real sheet

## 11. Error handling and recovery

- [ ] Aim at nothing and pull the trigger → no stroke starts, no error spam
- [ ] Start a stroke, then sweep off the sheet while holding → stroke ends cleanly
      (log: `stroke end (ray left the paper)`)
- [ ] Put the right controller down / cover it → panel and log report tracking loss
      (log: `pointer tracking LOST`), and recover when it is picked up again
- [ ] Attempt a deliberately bad calibration (all three corners at nearly the same point)
      → rejected with a plain-language reason, **and the previous calibration still works**
- [ ] Press **A** during calibration → restarts from TOP LEFT
- [ ] Switch character mid-stroke → resets cleanly to stroke 1 / WATCH

## 12. Real-paper writing experience

This is the part the proxy cannot answer. Use an actual sheet and an ordinary pen.

- [ ] Can you comfortably hold a pen while holding the controller? (Likely not — record it.)
- [ ] Does the virtual guide help or hinder writing on the real sheet?
- [ ] Does the guide occlude what you have physically written?
- [ ] Is the passthrough sharp enough to see your own pen strokes?
- [ ] Would a fingertip or a tracked pen be a better input than a controller ray?

Written observations — this is the most valuable output of the session:

______________________________________________________________
______________________________________________________________
______________________________________________________________

## 13. Device logs and observations

Every significant event is logged with the `[ARCWT-LAB]` prefix: calibration start, each corner
with its world coordinates, success with width/height, failure with reason, stroke begin/end
with the end reason, pointer tracking loss and recovery, each PASS/RETRY with its metrics, and
each audio cue.

```bash
adb logcat -c
```

```bash
adb logcat -s Unity
```

Only the lab lines (Windows):

```bash
adb logcat | findstr ARCWT-LAB
```

Save a whole session to a file:

```bash
adb logcat | findstr ARCWT-LAB > lab-log.txt
```

If `adb` is not on PATH it ships with Unity's Android SDK:
`Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe`
(Unity Hub → Installs → ⋯ → Show in Explorer).

**Keep `lab-log.txt`.** Together with the measurements in sections 5 and 7 it is the evidence
base for the next milestone.

---

## What this session cannot establish

Meta XR Simulator verification (done, see `TECHNICAL_PILLAR_EVIDENCE.md`) does **not** stand in
for any of: passthrough quality, real controller ergonomics and tracking volume, physical paper
registration accuracy, drift over time, or pen-tip tracking — which does not exist in this
build at all. Those are exactly what this lab session is for.
