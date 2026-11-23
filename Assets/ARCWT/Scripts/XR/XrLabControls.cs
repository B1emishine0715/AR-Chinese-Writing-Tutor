using ARCWT.App;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.XR
{
    /// <summary>
    /// Controller-only lab controls, so a standalone Quest needs no keyboard.
    ///
    ///   Right A (primaryButton)      start / restart paper calibration
    ///   Right B (secondaryButton)    retry the current phase / restart a completed character
    ///   Right stick (thumbstickClicked) replay this stroke / restart a completed character
    ///   Left  X (primaryButton)      previous character
    ///   Left  Y (secondaryButton)    next character
    ///   Right trigger                unchanged: writes, or captures a corner while calibrating
    ///
    /// These are additional to the keyboard shortcuts, which keep working on PC.
    /// Each action fires once per press; holding a button does not repeat.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XrLabControls : MonoBehaviour
    {
        public const string CalibrateLabel = "A";
        public const string RetryLabel = "B";
        public const string PreviousCharacterLabel = "X";
        public const string NextCharacterLabel = "Y";
        public const string ReplayLabel = "right stick click";

        [SerializeField] PaperCalibrator calibrator;
        [SerializeField] TeachingController controller;

        [SerializeField] PaperDepthOcclusion depth;
        bool depthHeld;

        bool calibrateHeld, retryHeld, previousHeld, nextHeld, replayHeld, menuHeld;

        public void Configure(PaperCalibrator paperCalibrator, TeachingController teachingController)
        {
            calibrator = paperCalibrator;
            controller = teachingController;
        }

        void Update()
        {
            // Strict handedness: a left-hand binding must never read the right controller.
            var right = XrControllerPointer.FindController(rightHand: true, requireHandedness: true);
            var left = XrControllerPointer.FindController(rightHand: false, requireHandedness: true);

            bool x = XrControllerPointer.IsButtonPressed(left, "primaryButton");
            bool y = XrControllerPointer.IsButtonPressed(left, "secondaryButton");
            if (Keyboard.current?.f1Key.wasPressedThisFrame == true) depth?.ToggleDiagnostics();

            // Left menu button: back to the picture gallery (guided flow).
            bool menu = XrControllerPointer.IsButtonPressed(left, "menuButton") ||
                        XrControllerPointer.IsButtonPressed(left, "menu") ||
                        XrControllerPointer.IsButtonPressed(left, "start");
            if (menu && !menuHeld)
            {
                Debug.Log("[ARCWT-LAB] left menu: open picture gallery");
                LessonNavigation.RequestHome();
            }
            menuHeld = menu;

            bool leftStick = XrControllerPointer.IsButtonPressed(left, "thumbstickClicked");
            if (leftStick && !depthHeld)
            {
                if (XrControllerPointer.IsButtonPressed(left, "gripPressed")) depth?.ToggleDiagnostics();
                else depth?.ToggleDepth();
            }
            if (Keyboard.current?.f3Key.wasPressedThisFrame == true) depth?.ToggleDepth();
            depthHeld = leftStick;

            ProcessButtons(
                calibrate: XrControllerPointer.IsButtonPressed(right, "primaryButton"),
                retry: XrControllerPointer.IsButtonPressed(right, "secondaryButton"),
                previousCharacter: x,
                nextCharacter: y,
                replayGuidance: XrControllerPointer.IsButtonPressed(right, "thumbstickClicked"));
        }

        /// <summary>
        /// Apply one frame of button state. Separated from device reading so the behaviour can
        /// be tested without a headset.
        /// </summary>
        public void ProcessButtons(bool calibrate, bool retry, bool previousCharacter,
                                   bool nextCharacter, bool replayGuidance = false)
        {
            if (calibrate && !calibrateHeld && calibrator != null)
            {
                Debug.Log("[ARCWT-LAB] button A: start calibration");
                calibrator.StartCalibration();
            }

            // Teaching controls are ignored mid-calibration so a stray press cannot change the
            // lesson while the user is aiming at corners.
            bool calibrating = calibrator != null && calibrator.IsCapturing;

            if (retry && !retryHeld && !calibrating && controller != null)
            {
                Debug.Log($"[ARCWT-LAB] button B: retry phase {controller.Phase}");
                controller.RetryPhase();
            }

            if (replayGuidance && !replayHeld && !calibrating && controller != null)
            {
                Debug.Log($"[ARCWT-LAB] {ReplayLabel}: replay demonstration for stroke " +
                          $"{controller.CurrentStrokeIndex + 1}");
                controller.ReplayGuidance();
            }

            if (previousCharacter && !previousHeld && !calibrating) StepCharacter(-1);
            if (nextCharacter && !nextHeld && !calibrating) StepCharacter(+1);

            calibrateHeld = calibrate;
            retryHeld = retry;
            previousHeld = previousCharacter;
            nextHeld = nextCharacter;
            replayHeld = replayGuidance;
        }

        void StepCharacter(int direction)
        {
            if (controller == null) return;
            // Steps through the current lesson when the guided flow set one, else the library.
            if (controller.StepCharacter(direction))
                Debug.Log($"[ARCWT-LAB] button {(direction < 0 ? PreviousCharacterLabel : NextCharacterLabel)}: " +
                          $"character {controller.Glyph} ({controller.Character?.Pinyin})");
        }
    }
}
