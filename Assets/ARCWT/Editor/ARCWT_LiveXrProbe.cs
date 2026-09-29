// Editor-only XR input diagnostic. Logging only: it never changes runtime behaviour or scene
// state, and it is INERT unless ARCWT_XR_DIAG=1 or ARCWT_AUTO_XR=1 is set in the environment,
// so ordinary editor work is unaffected.
//
// This is what established that the Meta XR Simulator was producing no controller devices at
// all, which turned out to be a missing OpenXR interaction profile rather than a code fault.
// Keep it: the same question will come up again against real hardware.
using System;
using System.Collections.Generic;
using System.Linq;
using ARCWT.App;
using ARCWT.XR;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ARCWT.EditorTools
{
    /// <summary>
    /// Watches a live Play Mode session and logs what the XR runtime actually delivers:
    /// the Input System device list, the resolved controllers, real button edges, the
    /// controller pose and whether the writing ray hits the paper.
    ///
    /// Every line is prefixed [ARCWT-LIVE] so it can be extracted from Editor.log, and it is
    /// kept separate from the product's own [ARCWT-LAB] lines: [ARCWT-LAB] proves the
    /// application reacted, [ARCWT-LIVE] proves the runtime supplied the input.
    /// </summary>
    [InitializeOnLoad]
    public static class LiveXrProbe
    {
        const string Tag = "[ARCWT-LIVE]";

        static bool armed;
        static bool wasPlaying;
        static double nextPoseLog;
        static int lastDeviceCount = -1;
        static Vector3 lastLoggedPosition = Vector3.positiveInfinity;
        static Quaternion lastLoggedRotation = Quaternion.identity;
        static string lastCalibrationState;
        static readonly Dictionary<string, bool> ButtonState = new Dictionary<string, bool>();

        static LiveXrProbe()
        {
            if (Environment.GetEnvironmentVariable("ARCWT_XR_DIAG") != "1" &&
                Environment.GetEnvironmentVariable("ARCWT_AUTO_XR") != "1")
                return;

            EditorApplication.update += Update;
            Debug.Log($"{Tag} probe loaded - open Assets/Scenes/Main.unity, press Play, " +
                      "then use the Meta XR Simulator window.");
        }

        [MenuItem("ARCWT/Live XR Probe/Log snapshot now")]
        static void LogSnapshot()
        {
            DumpDevices(force: true);
            var described = XrControllerPointer.DescribeXrDevices();
            Debug.Log($"{Tag}   [product view] DescribeXrDevices -> {described.Count} controller(s)");
            foreach (var line in described) Debug.Log($"{Tag}   [product view] {line}");
        }

        static void Update()
        {
            bool playing = EditorApplication.isPlaying;

            if (playing && !wasPlaying)
            {
                armed = true;
                lastDeviceCount = -1;
                lastCalibrationState = null;
                lastLoggedPosition = Vector3.positiveInfinity;
                ButtonState.Clear();
                Debug.Log($"{Tag} ==== play mode started ====");
                LogRuntime();
            }
            else if (!playing && wasPlaying)
            {
                Debug.Log($"{Tag} ==== play mode stopped ====");
                armed = false;
            }
            wasPlaying = playing;
            if (!armed) return;

            DumpDevices(force: false);
            PollController();
            PollCalibration();
        }

        static void LogRuntime()
        {
            var status = PcDevelopmentMode.XrStatus;
            Debug.Log($"{Tag} mode={PcDevelopmentMode.Current} loader={status.LoaderLabel} " +
                      $"display={status.DisplayLabel} device='{status.LoadedDeviceName}' running={status.IsRunning}");

            var router = UnityEngine.Object.FindAnyObjectByType<WritingInputRouter>();
            Debug.Log($"{Tag} routed input source = {(router != null ? router.ActiveSourceName : "(no router)")}");
        }

        /// <summary>Log the whole device list whenever it changes (devices appear late).</summary>
        static void DumpDevices(bool force)
        {
            int count = InputSystem.devices.Count;
            if (!force && count == lastDeviceCount) return;
            lastDeviceCount = count;

            Debug.Log($"{Tag} --- Input System devices ({count}) ---");
            foreach (var d in InputSystem.devices)
            {
                string usages = d.usages.Count > 0 ? string.Join(",", d.usages.Select(u => u.ToString())) : "-";
                Debug.Log($"{Tag}   name='{d.name}' layout='{d.layout}' usages=[{usages}] " +
                          $"class='{d.description.deviceClass}' product='{d.description.product}' " +
                          $"added={d.added} enabled={d.enabled}");
            }

            // Both production rules, because they differ: the pointer accepts a controller with
            // no handedness usage, the button bindings require handedness.
            var rightStrict = FindController(true, requireHandedness: true);
            var leftStrict = FindController(false, requireHandedness: true);
            var lenient = FindController(true, requireHandedness: false);

            Debug.Log($"{Tag}   RIGHT (handedness required, used for A/B/trigger bindings) = " +
                      $"{(rightStrict != null ? rightStrict.name : "NONE")}");
            Debug.Log($"{Tag}   LEFT  (handedness required, used for X/Y bindings)          = " +
                      $"{(leftStrict != null ? leftStrict.name : "NONE")}");
            Debug.Log($"{Tag}   POINTER (handedness optional, used for pose + write)        = " +
                      $"{(lenient != null ? lenient.name : "NONE")}");

            var probe = lenient ?? rightStrict;
            if (probe != null)
            {
                var wanted = new[] { "devicePosition", "deviceRotation", "trigger", "triggerPressed",
                                     "primaryButton", "secondaryButton", "thumbstick", "thumbstickClicked",
                                     "grip", "gripPressed" };
                var present = wanted.Where(c => probe.TryGetChildControl<InputControl>(c) != null);
                Debug.Log($"{Tag}   controls present on '{probe.name}': [{string.Join(", ", present)}]");
            }
        }

        /// <summary>
        /// The exact rule XrControllerPointer.FindController uses, replicated here so this
        /// temporary probe needs no edit to production code (that helper is internal to ARCWT.XR).
        /// </summary>
        static InputDevice FindController(bool rightHand, bool requireHandedness)
        {
            InputDevice anyController = null;
            var wanted = rightHand
                ? UnityEngine.InputSystem.CommonUsages.RightHand
                : UnityEngine.InputSystem.CommonUsages.LeftHand;

            foreach (var device in InputSystem.devices)
            {
                if (device == null || !device.added || !device.enabled) continue;
                if (!LooksLikeXrController(device)) continue;

                anyController ??= device;

                foreach (var usage in device.usages)
                    if (usage == wanted) return device;
            }
            return requireHandedness ? null : anyController;
        }

        static bool LooksLikeXrController(InputDevice device)
        {
            if (device is UnityEngine.InputSystem.XR.XRController) return true;
            var layout = device.layout ?? string.Empty;
            if (layout.IndexOf("XRController", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var deviceClass = device.description.deviceClass ?? string.Empty;
            return deviceClass.IndexOf("XRController", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void PollController()
        {
            var right = FindController(true, requireHandedness: true);
            var left = FindController(false, requireHandedness: true);
            var lenient = FindController(true, requireHandedness: false);

            // Button edges: logged once on press and once on release, never per frame.
            Edge(right, "triggerPressed", "RIGHT trigger");
            Edge(right, "primaryButton", "RIGHT A");
            Edge(right, "secondaryButton", "RIGHT B");
            Edge(left, "primaryButton", "LEFT X");
            Edge(left, "secondaryButton", "LEFT Y");

            // If no handed device exists, the button bindings are dead but the pointer may still
            // work - log that case explicitly rather than showing silence.
            if (right == null && lenient != null)
            {
                Edge(lenient, "triggerPressed", "UNHANDED controller trigger");
                Edge(lenient, "primaryButton", "UNHANDED controller primaryButton");
                Edge(lenient, "secondaryButton", "UNHANDED controller secondaryButton");
            }

            // Analogue trigger too, in case the bound profile exposes no triggerPressed control.
            var axisDevice = right ?? lenient;
            if (axisDevice != null)
            {
                var axis = axisDevice.TryGetChildControl<AxisControl>("trigger");
                if (axis != null) EdgeRaw("trigger axis", axis.ReadValue() >= 0.5f, $"value={axis.ReadValue():F2}");
            }

            var pointer = UnityEngine.Object.FindAnyObjectByType<XrControllerPointer>();
            if (pointer == null) return;

            // The production contact decision, not my own reading of the control.
            EdgeRaw("pointer.IsPressed", pointer.IsPressed, $"source={pointer.PoseSourceLabel}");

            if (!pointer.TryGetPose(out var position, out var rotation))
            {
                if (EditorApplication.timeSinceStartup >= nextPoseLog)
                {
                    nextPoseLog = EditorApplication.timeSinceStartup + 2.0;
                    Debug.Log($"{Tag} pose: NONE (pointer source={pointer.PoseSourceLabel})");
                }
                return;
            }

            // Throttled, and only when the pose actually moves: this is the proof of live tracking.
            float moved = Vector3.Distance(position, lastLoggedPosition);
            float turned = Quaternion.Angle(rotation, lastLoggedRotation);
            if ((moved <= 0.01f && turned <= 2f) || EditorApplication.timeSinceStartup < nextPoseLog) return;

            nextPoseLog = EditorApplication.timeSinceStartup + 0.4;
            lastLoggedPosition = position;
            lastLoggedRotation = rotation;

            var forward = rotation * Vector3.forward;
            string ray = "ray: (no writing source)";
            var source = UnityEngine.Object.FindAnyObjectByType<XrWritingInputSource>();
            if (source != null)
            {
                ray = source.TryResolveRay(new Ray(position, forward), out var normalized, out _)
                    ? $"ray HITS paper at ({normalized.x:F3}, {normalized.y:F3})"
                    : "ray misses paper";
            }

            Debug.Log($"{Tag} pose src={pointer.PoseSourceLabel} tracked={pointer.UsingTrackedDevice} " +
                      $"pos=({position.x:F3},{position.y:F3},{position.z:F3}) " +
                      $"fwd=({forward.x:F2},{forward.y:F2},{forward.z:F2}) {ray}");
        }

        /// <summary>Log calibration progress so corner captures are visible without the HUD.</summary>
        static void PollCalibration()
        {
            string state = $"{PaperCalibrationStatus.State} | {PaperCalibrationStatus.Detail} | " +
                           $"calibrated={PaperCalibrationStatus.Calibrated} " +
                           $"size=({PaperCalibrationStatus.SizeMeters.x:F3},{PaperCalibrationStatus.SizeMeters.y:F3})";
            if (state == lastCalibrationState) return;
            lastCalibrationState = state;
            Debug.Log($"{Tag} calibration -> {state}");
        }

        static void Edge(InputDevice device, string control, string label)
        {
            if (device == null) return;
            var button = device.TryGetChildControl<ButtonControl>(control);
            if (button == null) return;
            EdgeRaw(label, button.isPressed, control);
        }

        static void EdgeRaw(string label, bool pressed, string detail)
        {
            ButtonState.TryGetValue(label, out bool previous);
            if (pressed == previous) return;
            ButtonState[label] = pressed;
            Debug.Log($"{Tag} BUTTON {label} {(pressed ? "PRESSED" : "released")} ({detail})");
        }
    }
}
