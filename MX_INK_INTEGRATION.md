# MX Ink integration — 0.9.3

This version adds a dedicated OpenXR interaction profile for Logitech MX Ink.
The app uses `/input/tip_logitech/pose`, tip force, the three side controls and
`/output/haptic`. These are the documented public paths in
[Logitech's OpenXR contract](https://logitech.github.io/mxink/OpenXR.html).
The profile is implemented in project code; no sample scene or external rig is
imported. Unity OpenXR 1.18.0 and the existing tracking origin remain in use.

For the current lab build and new headset controls, see [0.10.0 lab validation](LAB_VALIDATION.md).

## Pair and activate

Follow [Logitech's pairing guide](https://logitech.github.io/mxink/GetStartedWithStylus.html).
Pair the stylus to Quest, then wake it with a button and return to the app.
The HUD must show **MX INK - TRACKED PEN TIP** and **MX Ink: TRACKED**.
If it still shows controller mode, the dedicated stylus device is not active.

The app checks for already-connected devices at startup and for subsequent
connections. Either hand is supported. A disconnected/disabled pen restores
controller mode. Temporary loss of a connected pen's tracking pauses pen input
rather than changing to controller input halfway through a stroke.

## Pen workflow

1. On pen activation the app starts calibration. Touch the physical paper's
   top-left, top-right, then bottom-left corner with the tip. Keep the tip still
   until the corner is recorded, then lift it. Calibration uses tip pressure.
   Hold the **rear side button for one second** to recalibrate.
2. After calibration, follow WATCH, TRACE and WRITE as before. Touch the tip to
   the paper to start a stroke and lift it to submit. The middle pressure button
   can also enable writing while the tracked tip is near the paper plane.
3. **Rear short press:** retry the phase, or restart a completed character.
4. **Front short press:** replay guidance. **Front hold for one second:** next
   character. Short actions occur on release so a long press does not also retry.
5. Existing Touch A/B/X/Y/stick controls remain available on connected controllers.

Calibration captures measured tip positions, not ray intersections. Writing
projects those positions onto the calibrated plane, rejecting points outside
its bounds or more than 12 mm from the plane. The tolerance is configurable in
`XrWritingInputSource`; it needs real-device evaluation. Tip pressure uses
0.08/0.03 start/release thresholds to avoid chatter. These are normalized input
values, not a calibrated force measurement.

Input loss, focus loss, explicit lesson controls and device changes cancel
unfinished pen strokes without evaluating them. A held contact must be released
before writing resumes. Device changes invalidate calibration to avoid using a
controller-proxy plane as a physical pen surface.

## Haptic feedback

Pulses first use Logitech's recommended `UnityEngine.XR.InputDevice.SendHapticImpulse`
API, matching both the Logitech device name and the selected stylus hand. If
that API rejects the command, a dedicated `<MxInkDevice>/haptic` action sends
through `OpenXRInput.SendHapticImpulse`, filtered to the selected device and
only when its native OpenXR action handle exists. They never target a controller
chosen solely by handedness. Default amplitude is 0.35 (adjustable on `MxInkHaptics`).

| Event | Cue |
| --- | --- |
| Corner captured | One 25 ms pulse |
| Calibration success | One 120 ms pulse |
| Stroke accepted | One 55 ms pulse |
| Retry | Two 55 ms pulses, separated by 70 ms |
| Character complete | Three 55 ms pulses, separated by 70 ms |

The final WRITE verdict does not also trigger a PASS pulse. Pending cue patterns
stop on focus loss; new cues replace old patterns. Commands are suppressed if
the pen is untracked or absent. Logs distinguish native command acceptance from OpenXR action dispatch.
Neither alone proves the user felt the vibration.

## Verification and limits

- The 0.9.3 calibration update uses a 2 mm live pen marker and 3 mm corner markers.
  It averages five pressed samples within 2 mm of the first stable sample and
  draws the outline from the fitted paper surface. The play-mode suite passed
  **300 checks**, including hover rejection, sampling after movement and release
  between corners. Real-paper height remains to be measured.

- Unity 6000.6.0f1 play-mode suite: **296 passed, 0 failed**.
- Includes the prior 261 regressions and 35 MX Ink checks: native input layout,
  transformed pose, pressure, device selection/loss/removal, paper bounds/depth,
  cancellation, release gating, physical corner calibration and cue selection.
- Local reports: `Logs/M4-mxink.txt`, `Logs/mxink-tests.log`.
- The initial 0.9 hardware run recognized the right-hand Logitech stylus, received
  changing tip coordinates and completed physical three-point calibration. Its
  generic Input System haptic command was rejected. The 0.9.1 native XR API
  attempt also returned false. Version 0.9.2 adds a device-filtered OpenXR
  action fallback and an explicit binding-resolution regression check.
- On 2026-11-12 the user confirmed that the app displayed MX INK / TRACKED
  and that vibration could be felt during the 0.9.1 trial. Because the native
  API reported failure, that observation alone cannot distinguish app cues from
  the stylus's built-in tactile effects. The final OpenXR channel is checked separately.
- Final 0.9.2 was installed on Quest 3 with Android version code 6 and launched.
  The device log identifies a right-hand Logitech MX Ink, receives three tip
  touches, and solves a 0.229 m by 0.276 m paper. The native impulse call still
  returns false, but the dedicated OpenXR action resolves handle 129 with one
  bound output and dispatches all corner and calibration-success cues. No
  `xrApplyHapticFeedback` error is recorded for those cues. Local evidence:
  `Logs/quest-mxink-0.9.2.log`. Dispatch is not a measured actuator response.
- Android build: succeeded with 0 errors and 5 warnings; local build report
  `Logs/mxink-build.txt`. APK: `Builds/Quest/ARCWT-MxInk-0.9.2.apk`.
- Automated checks use synthetic device input. Real tracking alignment, stylus
  pressure comfort and felt haptics require headset validation.
- This tracks the MX Ink hardware tip. It does not recognize ink or ordinary
  pens and does not infer paper edges or anchors. Paper must stay in place after
  calibration. Pressure is used for contact, not calligraphic grading.
- Existing audio policy suppresses per-stroke audio for physical-pen input;
  haptic verdicts provide pen feedback, with completion/calibration audio retained.

## Reproduce

Open with Unity 6000.6.0f1. The main scene and Android/Standalone OpenXR settings
are already wired. If regenerating the wiring, run
`-executeMethod ARCWT.EditorTools.MxInkSetup.Run` in a batch editor session.
Run the normal `ARCWT.EditorTools.M4Check.Run` suite before building.

Build with `ARCWT.EditorTools.LabBuild.BuildQuest` and these environment values:

```sh
ARCWT_APPLICATION_ID=com.gatech.archinesewritingtutor.inputtest
ARCWT_PRODUCT_NAME='AR Chinese Input Test'
ARCWT_VERSION=0.9.3
ARCWT_VERSION_CODE=7
ARCWT_APK_PATH=Builds/Quest/ARCWT-MxInk-0.9.3.apk
ARCWT_REPORT=Logs/mxink-build.txt
```

Set them in the environment of the Unity process (as in the README build
example). The explicit Android version code prevents ambiguity with older
0.8 installations. The build driver requires the MX Ink feature to be enabled
and restores application identity/version settings after building.
