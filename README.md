# AR Chinese Writing Tutor

A standalone Quest 3 passthrough AR prototype for guided Chinese character
practice. Built with Unity **6000.6.0f1**, OpenXR and C#; Android ARM64.

## In development: guided picture lessons (0.11.0)

Learners now pick a picture (tree, dog, sun, fish...), anchor the paper with an
illustrated corner guide, then learn the pictograph and the everyday word it grew
into. Practice uses a picture card and a small coach card placed beside the sheet,
and finishes with stars and a celebration. The mm corner-offset check now also
works with controllers, including controller **tip-touch** capture via pivot
calibration. The library grows from 5 to 18 characters (92 strokes). See
[Guided learner flow](GUIDED_FLOW.md) for the design, the mapping to the
professor's recommendations, and the headset test script. This work compiles
but has not yet been run in Unity 6000.6 or on a headset.

## Current prototype

The **0.10.0 lab build** adds registration measurements, a paper-side practice panel and optional Quest depth occlusion to the MX Ink workflow.
A paired Logitech MX Ink provides physical pen-tip tracking, pressure-triggered
writing and haptic feedback; otherwise the app retains controller-ray input.
Ordinary pen/ink recognition and automatic paper detection are not implemented.
See [MX Ink setup](MX_INK_INTEGRATION.md) and the [0.10.0 lab validation steps](LAB_VALIDATION.md).

The latest changes include:

- Automatic MX Ink selection, direct tip calibration/writing and event-based haptics.

- A continuous right-controller aiming ray and target, with tracking status,
  button counts and application version shown in the headset panel.
- A hidden opaque paper backdrop in XR, preserving the writing collider and
  guides while keeping the real hand and paper visible. Guide strokes can still
  overlay the hand when the optional depth comparison is disabled.
- Corrected ordered reference paths for **一、十、大、木、永** (15 strokes),
  with the displayed guide and evaluator using the same geometry.
- B retry and stick replay after character completion, plus cancellation of
  unfinished strokes when changing lessons or retrying.
- Regression checks and historical headset verification notes.

## Quest controls

| Control | Action |
| --- | --- |
| Right A | Start/restart three-corner calibration |
| Right trigger during calibration | Capture top-left, top-right, then bottom-left |
| Right trigger during practice | Hold to draw; release to submit |
| Right B | Retry the phase; restart the character after COMPLETE |
| Right-stick click | Replay guidance; restart the demonstration after COMPLETE |
| Left X / Y | Previous / next character (within the current lesson) |
| Left menu | Back to the picture gallery (guided flow) |
| Trigger on a card, or tap it with a tip | Select in the guided flow |

Practice progresses through WATCH, TRACE and WRITE for each stroke, then
COMPLETE. Calibration uses Unity colliders or a fallback point 0.6 m along the
ray; physical paper alignment accuracy has not been established. Intermittent
controller tracking loss remains a known limitation.

## Open and verify

Open this directory in Unity 6000.6.0f1 and use `Assets/Scenes/Main.unity`.
Install the editor's Android Build Support, SDK/NDK and OpenJDK modules for Quest
builds. From the repository root on macOS, run the existing play-mode suite:

```sh
mkdir -p Logs
ARCWT_M4_REPORT="$PWD/Logs/M4-verification.txt" \
  /Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath "$PWD" \
  -executeMethod ARCWT.EditorTools.M4Check.Run \
  -logFile "$PWD/Logs/M4-editor.log"
```

The suite exits when finished; do not add `-quit`. It covers software behavior,
not headset rendering, physical alignment or learning effectiveness.

To build with the identity of the MX Ink application, explicitly set the
overrides below; the build helper's defaults still refer to an older lab build:

```sh
mkdir -p Logs Builds/Quest
ARCWT_APPLICATION_ID=com.gatech.archinesewritingtutor.inputtest \
ARCWT_PRODUCT_NAME='AR Chinese Input Test' \
ARCWT_VERSION=0.10.0 \
ARCWT_VERSION_CODE=8 \
ARCWT_APK_PATH=Builds/Quest/ARCWT-Lab-0.10.0.apk \
ARCWT_REPORT=Logs/quest-build.txt \
  /Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath "$PWD" -buildTarget Android \
  -executeMethod ARCWT.EditorTools.LabBuild.BuildQuest \
  -logFile "$PWD/Logs/quest-build-editor.log"
```

This creates an APK locally; no APK is distributed in this source commit.
Application identity and version settings are restored after the build.

## Evidence and data provenance

- [Controller aiming and paper visibility](QUEST_INPUT_TEST.md): historical 0.6
  checks and headset observations.
- [Character audit](CHARACTER_AUDIT.md): historical 0.7 checks, reference sources
  and the correction to 永.
- [Control recovery](CONTROL_RECOVERY_CHECK.md): 0.8 checks and physical
  completion-to-retry verification.
- [Guided learner flow](GUIDED_FLOW.md): 0.11.0 design, recommendation mapping
  and test script.
- [Technical pillar evidence](TECHNICAL_PILLAR_EVIDENCE.md): earlier milestone
  documentation; consult the newer notes above for subsequent changes.

The notes reference local `Logs/` and `Builds/` artifacts, which are intentionally
excluded from Git along with Unity caches. Dates and version numbers in these
notes describe their original verification rounds.

The eighteen original Hanzi Writer Data files, pinned upstream revision, Arphic
Public License and derived source are included in
[`Assets/StreamingAssets/HanziWriterData`](Assets/StreamingAssets/HanziWriterData/README.txt).
Regenerate the reference paths with `python3 Tools/import_character_medians.py`.
The data license applies to the font-derived data, not independent application code.
