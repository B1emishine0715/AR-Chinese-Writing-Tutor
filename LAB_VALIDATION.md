# Quest 3 lab validation for 0.10.0

Use the Quest build `ARCWT-Lab-0.10.0.apk` (version code 8). Pair the MX Ink
with the headset before testing. The [README](README.md) contains the build
command.

## Paper registration

1. Tape a sheet with four clearly marked corners to the desk. Record its
   physical width and height in millimetres. Mark a normal seated observation
   position and keep the paper fixed for the entire trial.
2. Hold the MX Ink rear button for one second. Touch top left, top right and
   bottom left with the tip, holding it still until the marker advances and
   lifting between corners.
3. Immediately tap both pen side buttons together and release them. Independently
   touch all four marked corners in the prompted order. The fitted rectangle
   stays fixed while these reference points are sampled.
4. Continue writing and moving your head normally for five minutes. When the
   panel shows **5-MIN CHECK READY**, return to the observation position, tap
   both buttons, and sample the same four corners again. Restart calibration
   only when beginning a new trial. Tapping both buttons during a set cancels
   that trial. CSV rows from an interrupted trial remain identifiable by the
   missing corners or missing paired stage.
5. Repeat for each writer. Record any tracking loss, recentering, paper motion
   and recalibration separately. For a controller-ray comparison, use the
   same paper and observe the virtual outline against printed millimetre marks
   at the same observation position, immediately and after five minutes.
   The MX Ink CSV uses tracked touches. Label the ruler observations as a
   separate measurement method when comparing the two.

Retrieve the CSV from the debug build with the headset connected:

```sh
adb exec-out run-as com.gatech.archinesewritingtutor.inputtest \
  cat /sdcard/Android/data/com.gatech.archinesewritingtutor.inputtest/files/registration.csv \
  > registration.csv
```

The same rows also appear in the Android log under `[ARCWT-REGISTRATION]`.
Pair rows by trial ID and corner. `T0` and `T5` identify the baseline and
follow-up. `since_calibration_s` records when each point was captured. The
five-minute timer starts when the baseline set finishes.

From 0.11.0 the check also runs with controllers (from the guided flow's *Check
accuracy* button), and every row records the capture method in a new second
column, `method` (`pen_tip`, `controller_tip` or `controller_ray`). A
`registration.csv` written by 0.10.x is renamed to `registration-<date>-old.csv`
instead of being mixed with the new layout.

| Column | Meaning |
| --- | --- |
| `method` | How the touches were captured (0.11.0+) |
| `right_mm`, `up_mm` | Signed offset from the touched corner to the fitted corner in the paper's right and top directions |
| `height_mm` | Signed distance toward the readable face. Positive means the fit sits above the touched point |
| `planar_mm` | Magnitude of the two in-plane offsets |
| `change_3d_mm` | Change in the signed 3D offset from the baseline for the same corner. Applies to T5 |

Report all four corners, the maximum planar offset per set, the signed height
at each corner, and any tracking interruptions. The existing ~5 mm goal is a
reference for reporting. These estimates include stylus tracking and the
repeatability of physical touches. Photograph or record the outline against
the printed marks as a separate visual reference for systematic height error.

## Depth and interface

- Hold both pen side buttons for two seconds to toggle depth. The left
  controller stick click or keyboard F3 also toggles it. Accept the spatial
  data prompt for the enabled comparison. Wait for **Depth ON**. Test the
  same stroke and posture with depth off and on. Record whether the hand hides
  guide lines and digital ink, whether the guide reappears when the hand moves
  away, and whether the desk hides or flickers the guide. Depth is off at
  launch.
- The practice panel sits beside the paper. Check readability while writing
  and confirm it stays beside the sheet when you look away and back. Verify
  WATCH, TRACE, WRITE, stroke count, and the temporary PASS or RETRY reason.
  Hold left grip and click the left stick, or press keyboard F1, for diagnostics.
- Complete a full pen practice round including one deliberate RETRY and a
  subsequent PASS. Record whether each pen haptic cue is felt and whether the
  remaining guide is readable around the writing hand.

## Decisions after measurement

Compare initial error with change after five minutes before tuning the fit or
adding spatial anchors. Consider four-corner fitting if initial alignment is
the dominant issue. Test physical controller contact only after choosing a
repeatable contact point and measuring its offset from the controller's
tracked pose. Assess depth in the actual writing posture before trying a
tracked hand mesh or changing the shader's depth bias.
