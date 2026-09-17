# ARCWT — Quest 3 Lab Test Checklist

Target: tag `lab-quest3-2026-09-17` on branch `feat/xr-writing-paper-calibration`
Unity: **6000.6.0f1** (with Android Build Support: OpenJDK + Android SDK & NDK)

## Read first: two ways to test

The dev controls are **keyboard-only** (`C` calibrate, `1`–`5` character, `R` retry, `T` restart,
`N` skip, `F1` HUD) and the debug HUD is IMGUI, which is expected **not** to be visible inside
the headset.

| Path | Use it for | Needs |
|---|---|---|
| **A. APK on Quest** | launch, passthrough, tracking, controller ray, writing 永 | adb; a Bluetooth keyboard paired to Quest for `C` / `1`–`5` |
| **B. Quest Link + Unity Editor Play Mode** | calibration, all characters, HUD readouts (width/height, PASS/RETRY) on the PC screen | Meta Quest Link app, set as the active OpenXR runtime |

Do the smoke test with A. Do calibration + measurements with B unless a keyboard is paired.

## Before testing

- [ ] `git clone https://github.com/SimonPan42/AR-Chinese-Writing-Tutor.git`
- [ ] `git checkout lab-quest3-2026-09-17`
- [ ] Open with Unity **6000.6.0f1**; wait for packages to restore (first open is slow)
- [ ] Quest 3: Developer Mode on (Meta Horizon app), connect USB-C, accept **Allow USB debugging**
- [ ] `adb devices` lists the headset as `device` (not `unauthorized`)
- [ ] Install: `adb install -r ARCWT-LabTest.apk` — or Unity: *File > Build Profiles > Android > Build And Run*
- [ ] Path B only: Quest Link connected, Link set as active OpenXR runtime, HUD shows `mode : EditorXr`

## Smoke test

- [ ] App launches (Library > Unknown Sources) without crashing
- [ ] Passthrough visible behind the virtual paper
- [ ] Head tracking stable
- [ ] Right controller tracked; ray follows it
- [ ] No blocking errors: `adb logcat -s Unity`

## Calibration (right controller trigger captures each corner)

- [ ] Put a real sheet on the desk; note its size with a ruler
- [ ] Press `C`
- [ ] Capture **TOP LEFT**
- [ ] Capture **TOP RIGHT**
- [ ] Capture **BOTTOM LEFT**
- [ ] Virtual paper snaps to the sheet; compare HUD `paper : W x H` with the ruler

## Writing test

Aim at the paper, **hold the trigger** to write, release to end the stroke. Test in order:

1. 一
2. 十
3. 木
4. 永

For each, note: ray stability · stroke continuity · jitter · trigger usability ·
PASS/RETRY behaviour · paper alignment · guide visibility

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
