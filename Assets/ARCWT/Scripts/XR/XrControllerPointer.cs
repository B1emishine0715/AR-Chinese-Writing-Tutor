using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ARCWT.XR
{
    /// <summary>
    /// "Where is the writing pointer, and is it pressed?" - deliberately separated from
    /// "what does that mean for the paper".
    ///
    /// A tracked controller implements this today. A fingertip or a physical pen can implement
    /// the same three members later without the writing source changing at all.
    /// </summary>
    public interface IXrPointer
    {
        /// <summary>Human-readable source description for the HUD.</summary>
        string Description { get; }

        /// <summary>True when a tracked pose is available this frame.</summary>
        bool TryGetPose(out Vector3 position, out Quaternion rotation);

        /// <summary>True while the contact/write control is held.</summary>
        bool IsPressed { get; }
    }

    /// <summary>
    /// Reads the pose and trigger of an XR controller.
    ///
    /// Primary source is the Input System's XR device (loader-agnostic: it works with OpenXR,
    /// and would work with any other loader that reports controllers), whose pose is reported
    /// in XR-origin space and converted to world through <see cref="trackingSpace"/>.
    ///
    /// Fallback is a plain Transform - typically OVRCameraRig/TrackingSpace/RightHandAnchor -
    /// so the rig's own anchors are used when they are the thing actually being driven. No
    /// competing rig is created and no Meta-specific API is referenced.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XrControllerPointer : MonoBehaviour, IXrPointer
    {
        public enum Handedness { Right, Left }

        [Header("Device")]
        [SerializeField] Handedness hand = Handedness.Right;

        [Tooltip("XR origin / tracking space. Input System XR poses are relative to this.")]
        [SerializeField] Transform trackingSpace;

        [Tooltip("Fallback tracked transform, e.g. OVRCameraRig/TrackingSpace/RightHandAnchor.")]
        [SerializeField] Transform anchorFallback;

        [Header("Contact")]
        [Tooltip("Trigger axis value at or above which the pointer counts as pressed.")]
        [Range(0.05f, 1f)]
        [SerializeField] float triggerThreshold = 0.5f;

        [Tooltip("Also accept the grip control as a contact, which some simulators bind more easily.")]
        [SerializeField] bool acceptGrip = false;

        InputDevice cachedDevice;
        bool cachedFromDevice;

        /// <summary>How the pose was obtained this frame, for diagnostics.</summary>
        public string PoseSourceLabel { get; private set; } = "none";

        public string Description => $"XR Controller ({hand})";

        public bool HasPose { get; private set; }

        public void Configure(Transform xrTrackingSpace, Transform fallbackAnchor)
        {
            trackingSpace = xrTrackingSpace;
            anchorFallback = fallbackAnchor;
        }

        public bool TryGetPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;

            var device = ResolveDevice();
            var tracked = device?.TryGetChildControl<ButtonControl>("isTracked");
            if (tracked != null && !tracked.isPressed)
            {
                HasPose = false;
                cachedFromDevice = false;
                PoseSourceLabel = "controller not tracked";
                return false;
            }
            // OpenXR aim pose is the pointing direction; grip pose is the held handle.
            string positionPath = device?.TryGetChildControl<Vector3Control>("pointerPosition") != null
                ? "pointerPosition" : "devicePosition";
            string rotationPath = device?.TryGetChildControl<QuaternionControl>("pointerRotation") != null
                ? "pointerRotation" : "deviceRotation";
            if (device != null &&
                TryReadControl<Vector3Control>(device, positionPath, out var localPosition) &&
                TryReadControl<QuaternionControl>(device, rotationPath, out var localRotation))
            {
                var origin = trackingSpace != null ? trackingSpace : transform.parent;
                if (origin != null)
                {
                    position = origin.TransformPoint(localPosition);
                    rotation = origin.rotation * localRotation;
                }
                else
                {
                    position = localPosition;
                    rotation = localRotation;
                }

                // Only accept the device pose if it is actually usable. A controller that is
                // present but idle, asleep or untracked reports a zero rotation, and taking that
                // branch unconditionally would drop the pointer altogether - even though the rig
                // anchor below is still being driven and would have served perfectly well.
                if (IsFinite(position) && IsFinite(rotation))
                {
                    cachedFromDevice = true;
                    PoseSourceLabel = "input system XR device";
                    HasPose = true;
                    return true;
                }
            }

            var node = hand == Handedness.Right ? UnityEngine.XR.XRNode.RightHand : UnityEngine.XR.XRNode.LeftHand;
            var nativeDevice = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            bool nativeTracked = nativeDevice.isValid &&
                nativeDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out var isTracked) && isTracked;
            if (anchorFallback != null && nativeTracked)
            {
                position = anchorFallback.position;
                rotation = anchorFallback.rotation;
                cachedFromDevice = false;
                PoseSourceLabel = "rig anchor";
                HasPose = IsFinite(position) && IsFinite(rotation);
                return HasPose;
            }

            cachedFromDevice = false;
            PoseSourceLabel = "none";
            HasPose = false;
            return false;
        }

        public bool IsPressed
        {
            get
            {
                var device = ResolveDevice();
                if (device == null) return false;

                if (TryReadButton(device, "triggerPressed", out var pressed) && pressed)
                    return true;

                if (TryReadControl<AxisControl>(device, "trigger", out var axis) &&
                    axis >= triggerThreshold)
                    return true;

                if (acceptGrip)
                {
                    if (TryReadButton(device, "gripPressed", out var grip) && grip) return true;
                    if (TryReadControl<AxisControl>(device, "grip", out var gripAxis) &&
                        gripAxis >= triggerThreshold) return true;
                }

                return false;
            }
        }

        /// <summary>True when an actual XR input device (not the anchor fallback) is driving us.</summary>
        public bool UsingTrackedDevice => cachedFromDevice;

        // ---- device resolution --------------------------------------------------------------

        InputDevice ResolveDevice()
        {
            if (cachedDevice != null && cachedDevice.added && cachedDevice.enabled) return cachedDevice;

            cachedDevice = FindController(hand == Handedness.Right);
            return cachedDevice;
        }

        static InputDevice FindController(bool rightHand) => FindController(rightHand, requireHandedness: false);

        /// <summary>
        /// Locate an XR controller. With <paramref name="requireHandedness"/> false, a controller
        /// that reports no handedness is accepted as a fallback (fine for the single writing
        /// pointer). Button bindings pass true so a left-hand binding can never silently read
        /// the right controller.
        /// </summary>
        internal static InputDevice FindController(bool rightHand, bool requireHandedness)
        {
            InputDevice anyController = null;
            var wanted = rightHand ? CommonUsages.RightHand : CommonUsages.LeftHand;

            foreach (var device in InputSystem.devices)
            {
                if (device == null || !device.added || !device.enabled) continue;
                if (!LooksLikeXrController(device)) continue;

                anyController ??= device;

                foreach (var usage in device.usages)
                    if (usage == wanted)
                        return device;
            }

            // No handedness usage reported (some runtimes/simulators omit it): take what we have.
            return requireHandedness ? null : anyController;
        }

        /// <summary>Read a named button on a controller; false when the device or control is absent.</summary>
        internal static bool IsButtonPressed(InputDevice device, string controlName) =>
            device != null && TryReadButton(device, controlName, out var pressed) && pressed;

        static bool LooksLikeXrController(InputDevice device)
        {
            // A stylus is not a Touch controller, even though it derives from XRController.
            if (device is MxInkInteractionProfile.MxInkDevice) return false;
            if ((device.description.product ?? "").IndexOf("Logitech", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (device is UnityEngine.InputSystem.XR.XRController) return true;
            var layout = device.layout ?? string.Empty;
            if (layout.IndexOf("XRController", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var deviceClass = device.description.deviceClass ?? string.Empty;
            return deviceClass.IndexOf("XRController", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool TryReadControl<T>(InputDevice device, string path, out Vector3 value)
            where T : InputControl<Vector3>
        {
            value = default;
            var control = device.TryGetChildControl<T>(path);
            if (control == null) return false;
            value = control.ReadValue();
            return true;
        }

        static bool TryReadControl<T>(InputDevice device, string path, out Quaternion value)
            where T : InputControl<Quaternion>
        {
            value = default;
            var control = device.TryGetChildControl<T>(path);
            if (control == null) return false;
            value = control.ReadValue();
            return true;
        }

        static bool TryReadControl<T>(InputDevice device, string path, out float value)
            where T : InputControl<float>
        {
            value = 0f;
            var control = device.TryGetChildControl<T>(path);
            if (control == null) return false;
            value = control.ReadValue();
            return true;
        }

        /// <summary>
        /// Non-generic on purpose: ButtonControl derives from InputControl&lt;float&gt;, so a
        /// generic overload here would be ambiguous with the axis reader.
        /// </summary>
        static bool TryReadButton(InputDevice device, string path, out bool value)
        {
            value = false;
            var control = device.TryGetChildControl<ButtonControl>(path);
            if (control == null) return false;
            value = control.isPressed;
            return true;
        }

        static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
              float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        static bool IsFinite(Quaternion q) =>
            !(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w)) &&
            q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.0001f;

        /// <summary>Devices currently visible to the Input System, for the diagnostics HUD.</summary>
        public static List<string> DescribeXrDevices()
        {
            var result = new List<string>();
            foreach (var device in InputSystem.devices)
            {
                if (device == null || !LooksLikeXrController(device)) continue;
                var usages = string.Join(",", device.usages);
                result.Add($"{device.layout}[{usages}] added={device.added} enabled={device.enabled}");
            }
            return result;
        }
    }
}
