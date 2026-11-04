# Quest control recovery — version 0.8

## Changes

- B retries the current phase during Watch/Trace/Write. At Complete it restarts the same character at stroke 1 / Watch, clearing attempts, verdict, and completion progress.
- Right-stick click replays the current stroke; at Complete it restarts the character demonstration from stroke 1.
- Explicit retry, replay, character change, restart and development skip cancel any in-flight recording. Releasing that old trigger cannot submit ink into the new lesson state. A fresh press can write again.
- The headset completion panel now says `B restart character` and `Stick replay character`.
- Lesson controls preserve paper position, rotation and size.

## Verification

`Logs/M4-controls-recovery.txt`: 261 checks passed, 0 failed. Includes all five characters, phase transitions, completion recovery, X/Y wraparound, held-button debounce, calibration input blocking, and release after cancelled strokes.

Unity's editor log also contains a startup SearchDatabase indexing exception and unavailable desktop XR runtime messages; the play-mode verification suite completed with exit code 0. These are not headset verification.

The same play-mode suite was rerun before source publication on 2026-11-04
with Unity 6000.6.0f1: **261 passed, 0 failed**, exit code 0. Local report:
`Logs/M4-prepush-2026-11-04.txt`. The character importer also reproduced both
derived source copies byte-for-byte. This rerun did not include a new Android
build or a new headset test; the device observations below are from October.

## Physical acceptance test

In **AR Chinese Input Test** version **0.8**, finish a character until COMPLETE, release the trigger, then press right-controller B. Expect stroke 1 / WATCH followed by TRACE, with the paper still in place. During TRACE or WRITE, B should clear the current attempt without switching characters. After completion, right-stick click should restart the demonstration. X/Y should select the previous/next character.

## Build and deployment

- Android ARM64/IL2CPP build succeeded: 0 errors, 6 warnings (`Logs/controls-recovery-build.txt`).
- APK: `Builds/Quest/ARCWT-InputTest-v7.apk`, versionName 0.8.
- Installed successfully on Quest 3 and launched `com.gatech.archinesewritingtutor.inputtest`.
- Device package inspection confirms version 0.8. Startup log confirms application focus and recovered right-controller tracking (`Logs/quest-v8-controls-launch.log`).
- Follow-up device log confirms physical Complete → B recovery: at 16:25:03 B was received in Complete, followed by successful stroke 1 TRACE at 16:25:05 and WRITE at 16:25:07 (`Logs/quest-v8-retry-physical.log`).
- A subsequent device capture shows the 0.8 HUD, TRACKED right controller and a visible cyan aiming ray (`Logs/quest-v8-ray-check.png`). This confirms that captured moment; it does not rule out intermittent loss reported by the user.
