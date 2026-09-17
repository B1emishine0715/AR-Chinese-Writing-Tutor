# ARCWT — Quest 3 Lab Test Checklist

Target: tag `lab-quest3-2026-09-17-v2` on branch `feat/xr-writing-paper-calibration`
APK: `ARCWT-LabTest-v2.apk`
Unity: **6000.6.0f1** (with Android Build Support: OpenJDK + Android SDK & NDK)

## Controller controls (no keyboard needed)

| Control | Action |
|---|---|
| Right **trigger** | write on the paper (hold) — or capture a corner while calibrating |
| Right **A** | start / restart paper calibration |
| Right **B** | retry the current phase |
| Left **X** / **Y** | previous / next character |

Keyboard shortcuts still work in the Unity Editor: `C` calibrate, `1`–`5` character,
`R` retry, `T` restart, `N` skip, `F1` flat HUD.

An in-headset status panel floats up and to the left of your view. It shows mode, input,
calibration step, paper size, character, stroke, phase and the last PASS/RETRY.
Chinese characters depend on the headset's system font; pinyin and meaning are always shown.

## Before testing

- [ ] `git clone https://github.com/SimonPan42/AR-Chinese-Writing-Tutor.git`
- [ ] `git checkout lab-quest3-2026-09-17-v2`
- [ ] Open with Unity **6000.6.0f1**; wait for packages to restore (first open is slow)
- [ ] Quest 3: Developer Mode on (Meta Horizon app), connect USB-C, accept **Allow USB debugging**
- [ ] `adb devices` lists the headset as `device` (not `unauthorized`)
- [ ] Install: `adb install -r ARCWT-LabTest-v2.apk` — or Unity: *File > Build Profiles > Android > Build And Run*

## Smoke test

- [ ] App launches (Library > Unknown Sources) without crashing
- [ ] Status panel visible in the headset
- [ ] Passthrough visible behind the virtual paper
- [ ] Head tracking stable
- [ ] Right controller tracked; ray follows it
- [ ] No blocking errors in the log (see *Logs* below)

## Calibration

- [ ] Put a real sheet on the desk; measure it with a ruler
- [ ] Press **A** — panel shows `Capture TOP LEFT`
- [ ] Aim at the sheet's top-left corner, pull trigger — panel shows `Capture TOP RIGHT`
- [ ] Top-right corner, trigger — panel shows `Capture BOTTOM LEFT`
- [ ] Bottom-left corner, trigger — panel shows `Calibration: Ready`
- [ ] Compare panel `Paper: W x H m` with the ruler
- [ ] If the panel shows `FAILED: …`, capture again from TOP LEFT or press **A** to restart

## Writing test

Aim at the paper, **hold the trigger** to write, release to end the stroke. Press **Y** to move
to the next character. Test in order:

1. 一
2. 十
3. 木
4. 永

For each, note: ray stability · stroke continuity · jitter · trigger usability ·
PASS/RETRY behaviour · paper alignment · guide visibility

## Logs

Every key event is logged with the prefix `[ARCWT-LAB]`: calibration start, each corner,
success with width/height, failure with the reason, stroke begin/end, and each PASS/RETRY.

```
adb logcat -c
adb logcat -s Unity
```

Only the lab lines (Windows):

```
adb logcat | findstr ARCWT-LAB
```

Save a session to a file:

```
adb logcat | findstr ARCWT-LAB > lab-log.txt
```

If `adb` is not on PATH, Unity's Android SDK includes it under the Unity install:
`Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe`
(Unity Hub > Installs > ⋯ > Show in Explorer finds the install folder).

## Measurements

```
Paper:                A4 / Letter / other: ____

Real paper width:     ______ m
Calibrated width:     ______ m
Width error:          ______ m

Real paper height:    ______ m
Calibrated height:    ______ m
Height error:         ______ m

Approx corner alignment error:  ______ cm
Static jitter (ray on a still controller):  ______
Noticeable latency:   yes / no  ______
Stroke breaks:        count ____ / strokes ____
PASS strictness:      too strict / reasonable / too loose
```

## Do not fix blindly in the lab

If tolerances feel wrong, **record observations first**. Do not tune `StrokeTolerances`
or calibration limits without the measurements above.
