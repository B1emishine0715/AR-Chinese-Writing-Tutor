using System.Text;
using ARCWT.App;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ARCWT.XR
{
    /// <summary>Visible aiming and on-device evidence of the input actually received.</summary>
    [DisallowMultipleComponent]
    public sealed class XrDeviceFeedback : MonoBehaviour
    {
        XrWritingInputSource source;
        PaperCalibrator calibrator;
        LineRenderer beam, dot;
        Material material;
        bool aHeld, bHeld, triggerHeld;
        int aCount, bCount, triggerCount;
        string lastDevices;
        float nextSnapshot;

        void Awake()
        {
            source = GetComponent<XrWritingInputSource>();
            calibrator = GetComponent<PaperCalibrator>();
        }

        void OnEnable()
        {
            lastDevices = null;
            Debug.Log($"[ARCWT-INPUT] feedback enabled, version={Application.version}");
        }

        void OnApplicationFocus(bool focused) =>
            Debug.Log($"[ARCWT-INPUT] application focus={focused}");

        void OnApplicationPause(bool paused) =>
            Debug.Log($"[ARCWT-INPUT] application paused={paused}");

        void LateUpdate()
        {
            if (PcDevelopmentMode.Current == ExecutionMode.PcDevelopment) return;
            var right = XrControllerPointer.FindController(true, true);
            bool a = XrControllerPointer.IsButtonPressed(right, "primaryButton");
            bool b = XrControllerPointer.IsButtonPressed(right, "secondaryButton");
            bool trigger = source != null && source.Pointer != null && source.Pointer.IsPressed;
            Count(a, ref aHeld, ref aCount, "A");
            Count(b, ref bHeld, ref bCount, "B");
            Count(trigger, ref triggerHeld, ref triggerCount, "Trigger");
            ControllerStatus.Summary = right == null ? "Right controller: NOT FOUND"
                : source != null && source.HasPose ? "Right controller: TRACKED"
                : "Right controller: NOT TRACKED";
            ControllerStatus.Buttons = $"A:{aCount}  B:{bCount}  Trigger:{triggerCount}";
            var pen = source != null ? source.Pointer as MxInkPointer : null;
            ControllerStatus.PenActive = pen != null && pen.IsPen;
            if (ControllerStatus.PenActive)
            {
                ControllerStatus.Summary = pen.Status;
                ControllerStatus.Buttons = "Tracking actual pen tip; contact pressure enables writing";
            }

            if (Time.unscaledTime >= nextSnapshot)
            {
                nextSnapshot = Time.unscaledTime + 2f;
                Snapshot(right);
            }
            DrawPointer(trigger);
        }

        static void Count(bool pressed, ref bool held, ref int count, string name)
        {
            if (pressed && !held)
            {
                count++;
                Debug.Log($"[ARCWT-INPUT] {name} down, count={count}");
            }
            held = pressed;
        }

        void Snapshot(InputDevice right)
        {
            var sb = new StringBuilder();
            foreach (var d in InputSystem.devices)
            {
                sb.Append(d.deviceId).Append(':').Append(d.layout).Append('[')
                  .Append(string.Join(",", d.usages)).Append("] enabled=").Append(d.enabled)
                  .Append(" A=").Append(d.TryGetChildControl<ButtonControl>("primaryButton") != null)
                  .Append(" trigger=").Append(d.TryGetChildControl<AxisControl>("trigger") != null)
                  .Append("; ");
            }
            sb.Append("selectedRight=").Append(right?.deviceId.ToString() ?? "NONE");
            string devices = sb.ToString();
            if (devices != lastDevices)
            {
                Debug.Log("[ARCWT-INPUT] devices: " + devices);
                lastDevices = devices;
            }
            // Comparing APIs distinguishes layout selection from runtime delivery problems.
            if (Debug.isDebugBuild)
            {
                var native = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
                native.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out var nativeA);
                native.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out var nativeTrigger);
                float trigger = right?.TryGetChildControl<AxisControl>("trigger")?.ReadValue() ?? 0f;
                Debug.Log($"[ARCWT-INPUT] sample focus={Application.isFocused} right={right?.layout ?? "NONE"} " +
                    $"A={aHeld} trigger={trigger:F2} pose={source != null && source.HasPose} " +
                    $"nativeValid={native.isValid} nativeA={nativeA} nativeTrigger={nativeTrigger:F2}");
            }
        }

        void DrawPointer(bool pressed)
        {
            bool visible = source != null && source.enabled && source.HasPose;
            if (!visible)
            {
                if (beam != null) beam.enabled = false;
                if (dot != null) dot.enabled = false;
                return;
            }
            EnsureVisuals();
            if (beam == null) return;
            var ray = source.CurrentRay;
            if (source.UsingPen)
            {
                // The tip marker is where writing happens, so it is always drawn.
                dot.widthMultiplier = 0.002f;
                dot.enabled = true;
                dot.startColor = dot.endColor = pressed ? Color.white : Color.cyan;
                dot.SetPosition(0, ray.origin);
                dot.SetPosition(1, ray.origin + Vector3.up * 0.0002f);

                // The pen aims at cards through exactly the same ray the controller uses, so
                // selection always worked - it was simply invisible, which is not something a
                // learner can aim. The beam is strictly an aiming aid for choosing, though:
                // while writing it would hang out of the pen across the learner's own strokes,
                // so it is limited to the steps where there is something to aim at. During
                // practice the cards still answer the ray and still light up on hover.
                bool capturing = calibrator != null &&
                    (calibrator.IsCalibrating || calibrator.Registration.Sampling || calibrator.PivotActive);
                bool selecting = LessonFlow.Active == null
                    ? SpatialButton.Active.Count > 0 && !pressed
                    : LessonFlow.Selecting;
                if (capturing || !selecting)
                {
                    beam.enabled = false;
                    return;
                }
                bool hovering = UiPointer.HasRayHover;

                var penColor = hovering
                    ? (pressed ? Color.white : new Color(0.95f, 0.45f, 0.75f))
                    : new Color(0.45f, 0.85f, 1f);
                var penEnd = hovering ? UiPointer.RayHoverPoint : ray.GetPoint(0.45f);
                beam.enabled = true;
                beam.startColor = beam.endColor = penColor;
                beam.SetPosition(0, ray.origin);
                beam.SetPosition(1, penEnd);
                if (hovering)
                {
                    var penMarker = penEnd - ray.direction * 0.003f;
                    dot.widthMultiplier = 0.007f;
                    dot.startColor = dot.endColor = penColor;
                    dot.SetPosition(0, penMarker);
                    dot.SetPosition(1, penMarker + Vector3.up * 0.0002f);
                }
                return;
            }
            bool calibrating = calibrator != null && (calibrator.IsCalibrating || calibrator.Registration.Sampling ||
                                                      calibrator.PivotActive);
            if (calibrating && calibrator.UsesControllerTip || calibrator != null && calibrator.PivotActive)
            {
                // Touch capture: show where the measured tip is instead of a ray.
                var tip = calibrator.PivotActive && !ControllerTip.Known
                    ? ray.origin : ControllerTip.TipWorld(ray.origin, source.CurrentRotation);
                beam.enabled = false;
                dot.enabled = true;
                dot.widthMultiplier = 0.004f;
                dot.startColor = dot.endColor = pressed ? Color.white : new Color(1f, 0.85f, 0.2f);
                dot.SetPosition(0, tip);
                dot.SetPosition(1, tip + Vector3.up * 0.0002f);
                return;
            }
            Vector3 target;
            bool surfaceHit;
            if (!calibrating && UiPointer.HasRayHover)
            {
                // Pointing at a card: end the beam on it, in the interface colour.
                var hover = UiPointer.RayHoverPoint;
                var uiColor = pressed ? Color.white : new Color(0.95f, 0.45f, 0.75f);
                beam.enabled = dot.enabled = true;
                dot.widthMultiplier = 0.007f;
                beam.startColor = beam.endColor = uiColor;
                dot.startColor = dot.endColor = uiColor;
                beam.SetPosition(0, ray.origin);
                beam.SetPosition(1, hover);
                var m = hover - ray.direction * 0.003f;
                dot.SetPosition(0, m);
                dot.SetPosition(1, m + Vector3.up * 0.0002f);
                return;
            }
            if (calibrating) target = calibrator.GetCapturePreview(ray.origin, source.CurrentRotation, out surfaceHit);
            else
            {
                surfaceHit = source.HasValidPoint;
                target = surfaceHit ? source.LastWorldPoint : ray.GetPoint(0.6f);
            }
            var color = pressed ? Color.white : surfaceHit ? Color.cyan : new Color(1f, 0.65f, 0.1f);
            beam.enabled = dot.enabled = true;
            dot.widthMultiplier = 0.009f;
            beam.startColor = beam.endColor = color;
            dot.startColor = dot.endColor = color;
            beam.SetPosition(0, ray.origin);
            beam.SetPosition(1, target);
            // A short rounded line makes a dot without adding a collider to the raycast scene.
            var marker = target - ray.direction * 0.003f;
            dot.SetPosition(0, marker);
            dot.SetPosition(1, marker + Vector3.up * 0.0002f);
        }

        void EnsureVisuals()
        {
            if (beam != null) return;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            beam = MakeLine("Controller aim", 0.0025f);
            dot = MakeLine("Controller target", 0.009f);
        }

        LineRenderer MakeLine(string name, float width)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.numCapVertices = 6;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        void OnDisable()
        {
            if (beam != null) Destroy(beam.gameObject);
            if (dot != null) Destroy(dot.gameObject);
            if (material != null) Destroy(material);
            beam = dot = null;
            material = null;
            ControllerStatus.Summary = "Controller feedback inactive";
            ControllerStatus.PenActive = false;
        }
    }
}
