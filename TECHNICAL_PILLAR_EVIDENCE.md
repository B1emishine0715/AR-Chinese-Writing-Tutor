# ARCWT — Technical Pillar Evidence

Maps course technical pillars to what the code **actually does**, with the file that implements
it and the evidence that it works. Status is deliberately conservative:

| Status | Meaning |
|---|---|
| **Implemented** | In the build, and verified by an automated suite or a live XR session |
| **Partial** | In the build, but a material part is unverified or stands in for the real thing |
| **Planned** | Not in the build |

Nothing here is marked verified on the strength of a design intention, and nothing that needs
real hardware is marked verified at all — the Quest 3 lab session had not happened when this was
written.

---

## 1. Anchoring / registration — **Partial**

**What exists.** Manual three-corner controller-assisted registration. The user aims at the
physical sheet's top-left, top-right and bottom-left corners and pulls the trigger at each.
`PaperCalibration.Solve` builds an orthogonal rectangle from the three points: the width axis is
`normalize(TR−TL)`, the down axis is `(BL−TL)` with its width component projected out (so a
sloppy third point cannot produce a skewed frame), and the paper centre and rotation follow.

- `Assets/ARCWT/Scripts/XR/PaperCalibration.cs` — pure geometry, no Unity scene dependencies
- `Assets/ARCWT/Scripts/XR/PaperCalibrator.cs` — capture state machine, validation, visuals
- `Assets/ARCWT/Scripts/Teaching/PaperSurface.cs` — receives pose + size; stays XR-unaware

**Verified (automated, 13 assertions in group F):** a valid rectangle solves to the right width
and height and is applied to the paper; degenerate corners are rejected; **a failed solve leaves
the previous valid calibration in place**; the failure carries a plain-language reason; failure
restarts at the first corner; writing is suppressed the moment calibration starts and stays
suppressed until the capturing trigger is released.

**Not verified.** Accuracy against a physical sheet. Registration error, repeatability and drift
are all *unmeasured*. The ≈5 mm figure is a target, not an achieved result — sections 5 and 7 of
the lab checklist exist to measure it.

**Explicitly not claimed.** There is no computer-vision paper detection, no plane detection, no
spatial anchors and no MRUK. Registration is manual and survives only as long as tracking does.

## 2. XR interaction — **Implemented** (input path) / **Partial** (on-device)

**What exists.** A controller-driven pointer feeding the existing writing contract:

```
controller pose → ray → paper hit → normalized paper point → PointerDown/Moved/Up
```

- `Assets/ARCWT/Scripts/XR/XrControllerPointer.cs` — pose + press, Input System XR device first,
  rig anchor as fallback
- `Assets/ARCWT/Scripts/XR/XrWritingInputSource.cs` — ray → paper, contact state machine
- `Assets/ARCWT/Scripts/XR/XrLabControls.cs` — A / B / X / Y / stick-click bindings
- `Assets/ARCWT/Scripts/App/WritingInputRouter.cs` — exactly one source is ever live

**Verified live against the Meta XR Simulator** (OpenXR runtime "Meta XR Simulator", Quest 3
device profile), unattended via `ARCWT_AUTO_XR=1`:

- XR session comes up: `Execution mode: EditorXr — loader 'OpenXRLoader', display running`
- Both controllers enumerate with correct handedness:
  `MetaQuestTouchPlusControllerOpenXR` `[LeftHand]` and `…OpenXR1` `[RightHand]`
- Every bound control is present on the device: `devicePosition, deviceRotation, trigger,
  triggerPressed, primaryButton, secondaryButton, thumbstick, thumbstickClicked, grip, gripPressed`

**This was broken and is now fixed.** Before this milestone the Simulator produced *no controller
devices at all* — `RIGHT = NONE, LEFT = NONE, POINTER = NONE`, and `RuntimeActionBindings.json`
was literally `{"InputActionDefinitions": [],"InputActionSets": []}`. Cause: no OpenXR
interaction profile was enabled for Standalone, so OpenXR created no controller actions.
Enabling the legacy Oculus Touch profile alone was *not* enough — the runtime rejected its
binding paths with `XR_ERROR_PATH_UNSUPPORTED`. The Simulator advertises
`XR_META_touch_controller_plus`, so `MetaQuestTouchPlusControllerProfile` is now enabled for
**both** Standalone and Android, with the legacy Touch profile retained as a fallback.

**Verified (automated, group E):** stick-click replays guidance; a held button does not repeat;
a press after release fires again; teaching buttons are inert during calibration; character
stepping wraps.

**Not verified.** Real Touch Plus hardware. The Simulator emulating a Quest 3 needing Touch Plus
is strong evidence that the device will too, but it is inference, not a measurement.

**Gaze / hand interaction for toggling guidance: Planned, not implemented.** XR Interaction
Toolkit is not in the project, adding it the day before a lab is an unjustified risk, and an
unvalidated hand-tracking path competing with a pen in the user's hand is worse than no path.
Guidance replay is bound to the right thumbstick click instead — one press, no new packages, and
it is covered by the automated suite.

## 3. Anchored / world-space UI — **Implemented**

**What exists.** A world-space canvas that lazily follows the head anchor, showing execution
mode, **input mode**, calibration state and reason, paper size, character, stroke *n/N*, phase,
last PASS/RETRY, and the control legend.

- `Assets/ARCWT/Scripts/App/LabStatusPanel.cs`

**Design decisions that are evidence in themselves.** `UnityEngine.UI.Text` with the built-in
`LegacyRuntime.ttf`, not TextMeshPro: TMP Essential Resources are not imported in this project
and without them TMP renders *nothing* in a build. The panel is placed up and to the left,
clear of a desk-height writing area, and follows with an exponential lag so it is readable
without chasing the head.

**Chinese glyph handling.** `Font.HasCharacter` gates the hanzi, and pinyin is diacritic-folded
(`yǒng` → `yong`) if the font lacks the combining forms. `HasCharacter` is *optimistic* for a
dynamic font — it reports OS-fallback coverage, and on this desktop returns `true` even for a
private-use codepoint — so it cannot be trusted as a hard gate. The real guarantee is that
**pinyin and meaning are always shown**, in both branches, so the lesson stays readable even if
the headset renders the hanzi as an empty box.

**Verified (automated, group G):** the panel renders; it states the input mode; it contains the
string denying pen tracking; it shows calibration, the stroke counter and the replay control;
pinyin and meaning are present regardless of branch; diacritic folding works.

**Not verified.** Readability in the headset, occlusion of the writing area, and whether the
hanzi actually renders on Quest's font stack. Sections 8 and 12 of the checklist.

## 4. Custom C# teaching and stroke-rendering logic — **Implemented**

**What exists.** The teaching engine is a self-contained assembly with **no XR references at
all** (`ARCWT.Teaching`, `"references": []`), which is what lets it be tested without a headset.

- `TeachingController.cs` — Watch → Trace → Write per stroke, explicit transitions
- `StrokeEvaluator.cs` — start/end distance, direction, mean and max path distance, length ratio
- `StrokeRecorder.cs` — pointer events → trajectory, in normalized paper coordinates
- `CharacterData.cs` — 一 十 大 木 永, hand-authored prototype geometry, confined to this file
- `CharacterPlacement.cs` — character box → paper, as a **square in metres**
- `App/StrokeGuideRenderer.cs` — completed / current / upcoming strokes, start and end dots,
  direction arrow, Watch animation driven by the controller's own phase clock, cell outline
- `App/InkRenderer.cs` — the learner's trajectory

**Three coordinate spaces, one authority.** character box (0..1)² → normalized paper (0..1)² →
paper-local metres → world. The character box maps to `fill × min(width, height)` metres, so a
non-A4 rectangle never distorts the glyph.

**Verified (automated, groups A, B, H):** Watch ignores input and auto-advances; a Trace pass
moves to Write on the same stroke; a Write pass advances the stroke and returns to Watch; a
failure holds position and is reported; the character completes after the last stroke; switching
character resets stroke, phase and verdict; the character box follows the shorter side and stays
centred on a 0.50 × 0.15 m sheet; guidance replay returns to Watch without losing the stroke and
is inert once complete.

**Prototype-quality caveat, stated in the source.** The glyph paths are developer-authored
polylines with correct stroke order and plausible direction. They are not calligraphic reference
outlines and model nothing about brush shape, pressure or proportion standards.

## 5. Tracking / registration validation — **Partial**

**What exists.** Diagnostics designed so the lab produces evidence rather than impressions.
Every significant event is logged under `[ARCWT-LAB]`: calibration start, each captured corner
with world coordinates, success with measured width and height, failure with reason, stroke
begin and end *with the reason it ended*, pointer tracking loss and recovery, each PASS/RETRY
with its metric values, and each audio cue.

Editor-side tooling, all inert unless explicitly invoked:

- `Assets/ARCWT/Editor/ARCWT_M4Check.cs` — 93-assertion play-mode suite
- `Assets/ARCWT/Editor/ARCWT_AutoXrRun.cs` — unattended XR session smoke test
- `Assets/ARCWT/Editor/ARCWT_LiveXrProbe.cs` — device/pose/button diagnostic
- `Assets/ARCWT/Editor/ARCWT_LabBuild.cs` — reproducible APK build

**A robustness fix found by live testing, not by reasoning.** With controllers present but idle,
the Simulator reports a zero rotation. The pointer took the "device" branch, failed its
finiteness check and returned *no pose at all*, instead of falling back to the rig anchor that
was still being driven. On a Quest that means a briefly untracked controller kills the pointer.
`XrControllerPointer.TryGetPose` now accepts the device pose only when it is usable and
otherwise falls through to the anchor — confirmed in a follow-up Simulator run.

**Not verified.** Everything numeric: registration error, repeatability, drift. No measurement
of physical accuracy has been taken, because it cannot be taken without the headset and a ruler.

## 6. Non-visual feedback — **Implemented** (in-engine) / **Partial** (on-device)

**What exists.** Four short cues, **synthesized at runtime** — the project ships no audio assets,
so this adds no binary files, no import settings and no streaming concerns to the APK.

- `Assets/ARCWT/Scripts/App/AudioFeedback.cs`

| Event | Cue |
|---|---|
| Stroke accepted (proxy) | two rising tones |
| Stroke rejected | two falling tones |
| Character complete | three rising tones |
| Calibration succeeded | short double tone |

Tones use a raised-cosine envelope so there is no click at either edge, and playback is 2D so a
status cue does not swim around the room. Audio is optional (`audioEnabled`), volume-adjustable,
and de-duplicated so one logical event cannot produce a burst.

**The honesty rule is in the code, not just the docs.** `AttemptRecord` carries the input
fidelity with the verdict, and `suppressAutomaticCuesForPhysicalPen` means that if a real
pen-tracking source is ever added, the per-stroke cues stop — because chiming per stroke would
imply the system had measured a pen trajectory it cannot see. Only explicitly confirmed events
(calibration, character completion) would still sound.

**Verified (automated, group D):** a pass plays exactly one pass cue; a failure plays exactly one
retry cue; completion plays its own cue *after* the final pass cue; calibration success plays
exactly one cue and travels over the static event; a repeat inside the debounce window is
dropped; disabling audio plays nothing; a destroyed component does not keep receiving the static
calibration event.

**Not verified.** Audibility and comfort in the headset at lab volume. Section 10.

---

## The product distinction, stated once more

**Controller-ray writing is an instrumented proxy.** `WritingInputFidelity` has exactly two
values and every source in this build returns `ProxyPointer`:

- `MouseWritingInputSource` → `ProxyPointer`
- `XrWritingInputSource` → `ProxyPointer` (hard-coded, not serialized, so it cannot be flipped
  in the Inspector to overstate what the build does)

`PhysicalPenTracking` exists so the distinction is expressible and testable. Nothing returns it.
A `PASS` in this build means the proxy trajectory matched the target — never that a pen stroke
on paper was recognized. The in-headset panel and the PC HUD both state this continuously, and
the evaluation log line records `via proxy` on every verdict.

## Automated verification summary

```
M4 verification: 93 passed, 0 failed

A. teaching events      B. replay guidance    C. input fidelity
D. audio feedback       E. lab controls       F. calibration
G. status panel         H. teaching regression
```

Reproduce:

```bash
Unity.exe -batchmode -projectPath . -executeMethod ARCWT.EditorTools.M4Check.Run
```

Exit code 0 means every assertion passed. Set `ARCWT_M4_REPORT` to capture the per-assertion
report.

## What no amount of simulator testing establishes

Passthrough quality · real controller ergonomics and tracking volume · physical paper
registration accuracy · drift over a session · pen-tip tracking, which does not exist here.
