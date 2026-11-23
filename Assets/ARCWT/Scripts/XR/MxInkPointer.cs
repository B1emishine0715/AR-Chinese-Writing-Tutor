using ARCWT.App;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using UnityEngine.XR.OpenXR.Input;
using InkDevice = ARCWT.XR.MxInkInteractionProfile.MxInkDevice;

namespace ARCWT.XR
{
    public interface ITrackedPenPointer : IXrPointer
    {
        bool IsPen { get; }
        float Pressure { get; }
    }

    /// <summary>Prefer a connected MX Ink, retain ownership during brief tracking loss.</summary>
    [DefaultExecutionOrder(-300), DisallowMultipleComponent]
    public sealed class MxInkPointer : MonoBehaviour, ITrackedPenPointer
    {
        [SerializeField] Transform trackingSpace;
        [SerializeField] XrControllerPointer controllerFallback;
        [SerializeField] XrWritingInputSource writingSource;
        [SerializeField] PaperCalibrator calibrator;
        [SerializeField] TeachingController lesson;
        InkDevice device;
        readonly List<UnityEngine.XR.InputDevice> hapticDevices = new List<UnityEngine.XR.InputDevice>();
        InputAction hapticAction;
        void Awake()
        {
            hapticAction = new InputAction("MX Ink Haptic", InputActionType.PassThrough, "<MxInkDevice>/haptic");
            hapticAction.Enable();
        }
        void OnDestroy() { hapticAction?.Dispose(); }
        [SerializeField] PaperDepthOcclusion depth;
        bool bothHeld, bothLong;
        float bothStarted;
        bool contact, focus = true, backHeld, frontHeld, backLong, frontLong;
        float backStarted, frontStarted;
        const float LongPress = 1f;

        public bool IsPen => device != null && device.added && device.enabled;
        public float Pressure => IsPen ? Mathf.Clamp01(device.tip.ReadValue()) : 0f;
        public bool IsTracked => IsPen && device.devicePose.isTracked.isPressed && (device.devicePose.trackingState.ReadValue() & 3) == 3;
        public string Description => IsPen ? "MX Ink tracked tip" : controllerFallback != null ? controllerFallback.Description : "No controller";
        public bool IsPressed => IsPen ? contact : controllerFallback != null && controllerFallback.IsPressed;
        public string Status => !IsPen ? "MX Ink not active - controller mode" :
            $"MX Ink: {(IsTracked ? "TRACKED" : "TRACKING LOST")}  tip:{Pressure:F2}";

        void Update()
        {
            if (PcDevelopmentMode.Current == ExecutionMode.PcDevelopment) return;
            RefreshDevice();
            if (!IsPen) return;
            if (!focus || !IsTracked)
            {
                contact = false;
                bothHeld = backHeld = frontHeld = false;
                return;
            }
            float middle = device.middle.ReadValue();
            contact = Contact(Pressure, middle, contact);
            HandleButtons(device.back.isPressed, device.front.isPressed);
        }

        public static bool Contact(float pressure, float middle, bool wasContact) =>
            pressure >= (wasContact ? 0.03f : 0.08f) || middle >= (wasContact ? 0.2f : 0.35f);

        public void RefreshDevice()
        {
            InkDevice next = IsPen ? device : null;
            foreach (var input in InputSystem.devices)
            {
                if (!(input is InkDevice ink) || !ink.added || !ink.enabled) continue;
                next ??= ink;
                if (ink.devicePose.isTracked.isPressed) { next = ink; break; }
            }
            if (ReferenceEquals(next, device)) return;
            // Cancel before changing fidelity; no partial controller stroke becomes a pen attempt.
            if (writingSource != null) writingSource.CancelStroke();
            device = next;
            contact = false;
            bothHeld = backHeld = frontHeld = false;
            if (calibrator != null)
            {
                calibrator.CancelCalibration();
                // Without the guided flow, a new pen starts calibrating at once (lab behaviour).
                // With it, the flow asks for anchoring after the learner has chosen a picture.
                if (IsPen && LessonFlow.Active == null) calibrator.StartCalibration();
            }
            Debug.Log($"[ARCWT-MXINK] source={Description}, device={device?.deviceId}");
        }

        public bool TryGetPose(out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            if (!focus) return false;
            if (!IsPen) return controllerFallback != null && controllerFallback.TryGetPose(out position, out rotation);
            if (!IsTracked) return false;
            position = device.devicePose.position.ReadValue();
            rotation = device.devicePose.rotation.ReadValue();
            if (!Finite(position) || !Finite(rotation) || Quaternion.Dot(rotation, rotation) < 0.5f) return false;
            if (trackingSpace != null)
            {
                position = trackingSpace.TransformPoint(position);
                rotation = trackingSpace.rotation * rotation;
            }
            return true;
        }

        static bool Finite(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);
        static bool Finite(Quaternion p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z) && float.IsFinite(p.w);

        public bool Pulse(float amplitude, float seconds)
        {
            if (!focus || !IsTracked) return false;
            // Unity's generic Input System haptic command is not implemented by this runtime.
            // Logitech recommends XR.InputDevice.SendHapticImpulse. Match the actual stylus
            // and its hand so a Touch controller never receives a pen verdict by accident.
            bool right = false, left = false;
            foreach (var usage in device.usages)
            {
                right |= usage == UnityEngine.InputSystem.CommonUsages.RightHand;
                left |= usage == UnityEngine.InputSystem.CommonUsages.LeftHand;
            }
            hapticDevices.Clear();
            UnityEngine.XR.InputDevices.GetDevices(hapticDevices);
            bool sent = false;
            foreach (var output in hapticDevices)
            {
                if (!output.isValid || output.name.IndexOf("Logitech", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool outputRight = (output.characteristics & UnityEngine.XR.InputDeviceCharacteristics.Right) != 0;
                bool outputLeft = (output.characteristics & UnityEngine.XR.InputDeviceCharacteristics.Left) != 0;
                if ((!right && !left) || (right != outputRight) || (left != outputLeft)) continue;
                bool hasCaps = output.TryGetHapticCapabilities(out var capabilities);
                sent = output.SendHapticImpulse(0, Mathf.Clamp01(amplitude), Mathf.Clamp(seconds, 0.01f, 0.3f));
                Debug.Log($"[ARCWT-MXINK] haptic capabilities query={hasCaps} impulse={capabilities.supportsImpulse} channels={capabilities.numChannels}");
                Debug.Log($"[ARCWT-MXINK] native haptic target={output.name} hand={(right ? "right" : "left")} accepted={sent}");
                break;
            }
            if (!sent && hapticAction != null)
            {
                ulong handle = OpenXRInput.GetActionHandle(hapticAction, device);
                Debug.Log($"[ARCWT-MXINK] OpenXR haptic action handle={handle} controls={hapticAction.controls.Count}");
                if (handle != 0)
                {
                    OpenXRInput.SendHapticImpulse(hapticAction, Mathf.Clamp01(amplitude), 0f,
                        Mathf.Clamp(seconds, 0.01f, 0.3f), device);
                    sent = true; // This API reports dispatch, not actuator acknowledgement.
                }
            }
            Debug.Log($"[ARCWT-MXINK] haptic device={device.deviceId} dispatched={sent} amplitude={amplitude:F2} duration={seconds:F2}");
            return sent;
        }

        void HandleButtons(bool back, bool front)
        {
            if (back && front)
            {
                if (!bothHeld)
                {
                    bothHeld = true;
                    bothLong = false;
                    bothStarted = Time.unscaledTime;
                }
                if (!bothLong && Time.unscaledTime - bothStarted >= 2f)
                {
                    bothLong = true;
                    depth?.ToggleDepth();
                }
                return;
            }
            if (bothHeld)
            {
                if (!back && !front)
                {
                    if (!bothLong) calibrator?.ToggleRegistrationCheck();
                    bothHeld = backHeld = frontHeld = false;
                }
                return;
            }
            if (back && !backHeld) { backStarted = Time.unscaledTime; backLong = false; }
            if (front && !frontHeld) { frontStarted = Time.unscaledTime; frontLong = false; }
            if (back && !backLong && Time.unscaledTime - backStarted >= LongPress)
            {
                backLong = true;
                writingSource?.CancelStroke();
                calibrator?.StartCalibration();
                Pulse(0.25f, 0.05f);
            }
            bool calibrating = calibrator != null && calibrator.IsCapturing;
            if (front && !frontLong && Time.unscaledTime - frontStarted >= LongPress)
            {
                frontLong = true;
                if (!calibrating && lesson != null)
                {
                    writingSource?.CancelStroke();
                    lesson.StepCharacter(+1);
                    Pulse(0.2f, 0.04f);
                }
            }
            if (!back && backHeld && !backLong && !calibrating) { writingSource?.CancelStroke(); lesson?.RetryPhase(); }
            if (!front && frontHeld && !frontLong && !calibrating) { writingSource?.CancelStroke(); lesson?.ReplayGuidance(); }
            backHeld = back; frontHeld = front;
        }

        void OnApplicationFocus(bool value)
        {
            focus = value;
            if (!value) { writingSource?.CancelStroke(); contact = false; bothHeld = backHeld = frontHeld = false; }
        }
    }
}
