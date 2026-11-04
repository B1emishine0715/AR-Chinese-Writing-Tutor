# Quest controller aiming test

This local build adds a continuous right-controller ray and target marker to the
existing writing scene. The yellow corner markers in the original v3 build only
appeared after a calibration trigger press; they were not a live aiming cursor.

- App: **AR Chinese Input Test**, version **0.6**
- Package: `com.gatech.archinesewritingtutor.inputtest`
- APK: `Builds/Quest/ARCWT-InputTest-v5.apk`
- Editor: Unity **6000.6.0f1**, Android ARM64

## Headset check

1. Open **AR Chinese Input Test** and close the Quest system menu.
2. Move the right controller without pressing anything. A ray and its target
   should follow it. Cyan means a virtual surface was hit; amber means a fallback
   point in space. Pressing the trigger turns the aiming visuals white.
3. Press **A**. Aim, then briefly pull and release the trigger for each corner:
   top left, top right, bottom left. The live target previews the same point that
   the calibrator will record. Recorded corner markers remain yellow.
4. Check the panel's tracking status and A/B/Trigger press counts if input seems
   unresponsive. `[ARCWT-INPUT]` device, focus and button messages also appear in
   Android logs.
5. In Quest, the solid paper backdrop is hidden so it cannot cover the real hand
   and paper. Character guides, ink, cell outline and calibration markers remain
   visible, and the paper collider remains active for aiming and writing. The
   desktop editor retains its backdrop. This is not depth-based hand occlusion:
   guide strokes can still overlay the hand in the passthrough image.

The app still uses controller aiming as a writing proxy. It does not detect the
real desk or paper automatically: calibration intersects Unity scene colliders,
or uses a point 0.6 m along the ray when there is no collider. Seeing a point over
a physical paper corner does not establish its physical depth.

## Local verification

The M4 play-mode suite passed **100 checks, 0 failures**, including seven checks
for pre-trigger ray visibility, target placement, calibration preview, absence of
visual colliders, and hiding the pointer when tracking is lost. The editor tests
do not establish headset rendering or real-paper registration accuracy.

Reports for version 0.6: `Logs/M4-paper-overlay.txt` and
`Logs/paper-overlay-build.txt`. The same 100 checks passed after hiding the XR
paper backdrop.

The version 0.6 Android build succeeded with 0 errors and 6 warnings.
The v5 APK is 60,893,407 bytes, with SHA-256
`c8715b7a88ea1f6230d50a49e354d29aba4d0308143829d05d30c9654380862d`.
Installed and launched on the connected Quest 3 on 2026-10-15. Android package
inspection confirmed version 0.6. `Logs/quest-v5-launch.log` confirms the paper
backdrop is disabled, the app has focus, and right Touch Plus controller tracking
is available after initialization. The user confirmed the live ray is visible
and the real hand/paper are visible with the backdrop removed.

`Logs/quest-v5-calibration.log` records a successful three-corner calibration
(0.269 m x 0.321 m), passing TRACE and WRITE attempts after calibration, and
completion of the character 永. These are controller-proxy interaction results;
physical paper dimensions and registration accuracy have not been verified.

The build helper accepts `ARCWT_APPLICATION_ID`, `ARCWT_PRODUCT_NAME`,
`ARCWT_VERSION`, `ARCWT_APK_PATH` and `ARCWT_REPORT` environment overrides. App
identity and version settings are restored when the build finishes.
