using ARCWT.App;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.XR
{
    public enum CalibrationStep
    {
        Idle,
        CaptureTopLeft,
        CaptureTopRight,
        CaptureBottomLeft,
        Calibrated,
        Failed
    }

    /// <summary>
    /// Manual three-point paper calibration driven by the XR pointer.
    ///
    ///   C (or StartCalibration)  -> aim at TOP LEFT,  press trigger
    ///                            -> aim at TOP RIGHT, press trigger
    ///                            -> aim at BOTTOM LEFT, press trigger
    ///                            -> PaperSurface pose + width + height updated
    ///
    /// Writing is suppressed while calibrating, so the capture trigger never draws ink.
    /// A failed solve leaves the previous calibration untouched and stays in calibration mode.
    ///
    /// Capture point: where the pointer ray meets any collider (so a real sheet's corners can be
    /// captured by touching them on a desk), falling back to a fixed distance along the ray when
    /// nothing is hit - which is what makes this usable in an empty simulator room.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PaperCalibrator : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] PaperSurface paper;
        [SerializeField] XrWritingInputSource writingSource;
        [SerializeField] MonoBehaviour pointerBehaviour;

        [Header("Capture")]
        [Tooltip("Used when the pointer ray hits nothing: capture this far along the ray.")]
        [SerializeField] float fallbackCaptureDistance = 0.6f;

        [SerializeField] float maxCaptureRayDistance = 10f;
        [SerializeField] LayerMask captureMask = ~0;

        [Tooltip("Ignore a second capture within this many seconds (trigger debounce).")]
        [SerializeField] float captureCooldownSeconds = 0.35f;

        [Header("Limits")]
        [SerializeField] CalibrationLimits limits = new CalibrationLimits();

        [Header("Visuals")]
        [SerializeField] bool showMarkers = true;
        [SerializeField] float markerSizeMeters = 0.012f;
        [SerializeField] Color markerColor = new Color(1f, 0.85f, 0.2f, 1f);
        [SerializeField] Color previewColor = new Color(0.2f, 0.9f, 1f, 0.9f);

        static readonly string[] CornerNames = { "TOP LEFT", "TOP RIGHT", "BOTTOM LEFT" };

        const float PenMarkerSizeMeters = 0.003f;
        const int PenStableFrames = 5;
        const float PenStableRadiusMeters = 0.002f;
        readonly PaperRegistrationCheck registration = new();
        int penSampleCount;
        Vector3 penSampleStart;
        Vector3 penSampleSum;

        readonly Vector3[] captured = new Vector3[3];
        int capturedCount;
        bool wasPressed;
        float cooldownUntil;
        float calibratedAt;

        // The trigger press that captures the last corner must not also start a stroke, so
        // writing stays suppressed until that press is released.
        bool suppressUntilRelease;
        bool waitForTrackedRelease;

        IXrPointer pointer;
        Transform visualRoot;
        LineRenderer[] markers;
        LineRenderer previewRect;
        Material lineMaterial;

        public CalibrationStep Step { get; private set; } = CalibrationStep.Idle;
        public CalibrationError LastError { get; private set; } = CalibrationError.None;
        public bool IsCalibrating =>
            Step == CalibrationStep.CaptureTopLeft ||
            Step == CalibrationStep.CaptureTopRight ||
            Step == CalibrationStep.CaptureBottomLeft;

        public bool IsCapturing => IsCalibrating || registration.Sampling;

        public int CapturedCount => capturedCount;
        public event System.Action CornerCaptured;
        bool PenMode => Pointer is ITrackedPenPointer pen && pen.IsPen;

        IXrPointer Pointer
        {
            get
            {
                if (pointer == null) pointer = pointerBehaviour as IXrPointer;
                return pointer;
            }
        }

        void OnEnable() => PublishStatus();

        void OnDisable()
        {
            registration.Reset();
            PaperCalibrationStatus.RegistrationDetail = null;
            if (writingSource != null) writingSource.SuppressWriting = false;
            DestroyVisuals();
        }

        void Update()
        {
            // Keyboard C stays as the PC/Editor shortcut; controllers use XrLabControls.
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.cKey.wasPressedThisFrame) StartCalibration();

            var p = Pointer;

            // Track the trigger even while idle, so a trigger already held when calibration
            // starts is never mistaken for a fresh corner capture.
            bool penMode = p is ITrackedPenPointer pen && pen.IsPen;
            bool pressed = ReadCapturePress(p, wasPressed);
            Vector3 position = default;
            Quaternion rotation = Quaternion.identity;
            bool tracked = p != null && p.TryGetPose(out position, out rotation);
            if (!tracked) waitForTrackedRelease = true;
            else if (!pressed) waitForTrackedRelease = false;
            bool freshPress = pressed && !wasPressed;
            wasPressed = pressed;

            if (suppressUntilRelease && (p == null || !p.IsPressed)) suppressUntilRelease = false;
            PaperCalibrationStatus.RegistrationDetail = registration.Instruction(Time.realtimeSinceStartup);
            if (writingSource != null) writingSource.SuppressWriting = IsCapturing || suppressUntilRelease;

            if (!IsCapturing || !tracked || waitForTrackedRelease || !pressed)
            {
                penSampleCount = 0;
                return;
            }
            if (Time.unscaledTime < cooldownUntil) return;

            if (penMode)
            {
                if (!freshPress && penSampleCount == 0) return;
                if (penSampleCount == 0 ||
                    (position - penSampleStart).sqrMagnitude > PenStableRadiusMeters * PenStableRadiusMeters)
                {
                    penSampleStart = position;
                    penSampleSum = Vector3.zero;
                    penSampleCount = 0;
                }
                penSampleSum += position;
                if (++penSampleCount < PenStableFrames) return;
                position = penSampleSum / penSampleCount;
                penSampleCount = 0;
            }
            else
            {
                if (!freshPress) return;
                position = ResolveCapturePoint(position, rotation);
            }

            cooldownUntil = Time.unscaledTime + captureCooldownSeconds;
            if (registration.Sampling)
            {
                registration.Capture(paper, position, Time.realtimeSinceStartup);
                suppressUntilRelease = true;
                CornerCaptured?.Invoke();
            }
            else Capture(position);
        }

        static bool ReadCapturePress(IXrPointer pointer, bool wasPressed)
        {
            // Middle-button contact is useful for writing, but calibration requires touching the paper.
            if (pointer is ITrackedPenPointer pen && pen.IsPen)
                return MxInkPointer.Contact(pen.Pressure, 0f, wasPressed);
            return pointer != null && pointer.IsPressed;
        }

        /// <summary>Inject the pointer (tests and alternative front-ends).</summary>
        public void SetPointer(IXrPointer xrPointer)
        {
            pointer = xrPointer;
            pointerBehaviour = xrPointer as MonoBehaviour;
        }

        /// <summary>Plain-language reason for the in-headset status panel and the lab log.</summary>
        public static string Describe(CalibrationError error) => error switch
        {
            CalibrationError.WidthTooSmall => "top corners too close together",
            CalibrationError.HeightTooSmall => "bottom-left too close to top-left",
            CalibrationError.PointsNearlyCollinear => "corners nearly in a straight line",
            CalibrationError.NonFinitePoint => "invalid tracking data",
            _ => "unknown error"
        };

        Vector3 ResolveCapturePoint(Vector3 position, Quaternion rotation)
            => GetCapturePreview(new Ray(position, rotation * Vector3.forward), out _);

        // The visible target and captured point must use exactly the same calculation.
        public Vector3 GetCapturePreview(Ray ray, out bool surfaceHit)
        {
            if (PenMode)
            {
                surfaceHit = false;
                return ray.origin;
            }
            surfaceHit = Physics.Raycast(ray, out var hit, maxCaptureRayDistance, captureMask,
                    QueryTriggerInteraction.Collide);
            if (surfaceHit)
                return hit.point;

            return ray.GetPoint(fallbackCaptureDistance);
        }

        // ---- public API ---------------------------------------------------------------------

        public void ToggleRegistrationCheck()
        {
            if (!PenMode || Step != CalibrationStep.Calibrated || paper == null) return;
            if (registration.Begin(Time.realtimeSinceStartup, calibratedAt))
            {
                writingSource?.CancelStroke();
                wasPressed = ReadCapturePress(Pointer, false);
                penSampleCount = 0;
                if (writingSource != null) writingSource.SuppressWriting = true;
            }
            PaperCalibrationStatus.RegistrationDetail = registration.Instruction(Time.realtimeSinceStartup);
        }

        /// <summary>Begin (or restart) calibration. Previous calibration stays applied until a new solve succeeds.</summary>
        public void StartCalibration()
        {
            registration.Reset();
            PaperCalibrationStatus.RegistrationDetail = null;
            writingSource?.CancelStroke();
            wasPressed = ReadCapturePress(Pointer, false);
            penSampleCount = 0;
            capturedCount = 0;
            LastError = CalibrationError.None;
            Step = CalibrationStep.CaptureTopLeft;
            cooldownUntil = Time.unscaledTime + captureCooldownSeconds;

            // Block writing at once rather than waiting for this component's next Update, so
            // the frame calibration starts can never produce ink.
            if (writingSource != null) writingSource.SuppressWriting = true;

            Debug.Log("[ARCWT-LAB] calibration started - capture TOP LEFT");
            RefreshVisuals();
            PublishStatus();
        }

        public void CancelCalibration()
        {
            registration.Reset();
            PaperCalibrationStatus.RegistrationDetail = null;
            penSampleCount = 0;
            capturedCount = 0;
            Step = CalibrationStep.Idle;
            suppressUntilRelease = false;
            writingSource?.CancelStroke();
            PublishStatus();
            if (writingSource != null) writingSource.SuppressWriting = false;
            RefreshVisuals();
            PublishStatus();
        }

        /// <summary>Capture the next corner. Exposed so tests and debug controls can drive it.</summary>
        public void Capture(Vector3 worldPoint)
        {
            if (!IsCalibrating) return;

            captured[capturedCount] = worldPoint;
            Debug.Log($"[ARCWT-LAB] {CornerNames[capturedCount]} captured at " +
                      $"({worldPoint.x:F3}, {worldPoint.y:F3}, {worldPoint.z:F3})");
            capturedCount++;
            CornerCaptured?.Invoke();

            Step = capturedCount switch
            {
                1 => CalibrationStep.CaptureTopRight,
                2 => CalibrationStep.CaptureBottomLeft,
                _ => Step
            };

            if (capturedCount >= 3) Apply();

            RefreshVisuals();
            PublishStatus();
        }

        /// <summary>Solve the three captured corners and push the result onto the PaperSurface.</summary>
        public CalibrationResult Apply()
        {
            var result = PaperCalibration.Solve(captured[0], captured[1], captured[2], limits);

            if (!result.Success)
            {
                // Keep the previous valid calibration and stay in calibration mode.
                LastError = result.Error;
                Step = CalibrationStep.CaptureTopLeft;
                capturedCount = 0;
                Debug.LogWarning($"[ARCWT-LAB] calibration failed: {Describe(result.Error)} " +
                                 "- capture TOP LEFT again or press A to restart");
                PublishStatus();
                return result;
            }

            if (paper != null)
            {
                // PaperSurface stays XR-unaware: it just receives a pose and a size.
                paper.transform.SetPositionAndRotation(result.Center, result.Rotation);
                paper.SetSize(result.WidthMeters, result.HeightMeters);
            }

            LastError = CalibrationError.None;
            Step = CalibrationStep.Calibrated;
            calibratedAt = Time.realtimeSinceStartup;
            suppressUntilRelease = true;
            Debug.Log($"[ARCWT-LAB] calibration succeeded: width {result.WidthMeters:F3} m, " +
                      $"height {result.HeightMeters:F3} m");
            PublishStatus();

            // After PublishStatus, so any listener that reads the published size sees the new one.
            PaperCalibrationStatus.RaiseCalibrationSucceeded(
                new Vector2(result.WidthMeters, result.HeightMeters));
            return result;
        }

        /// <summary>Solve from explicit corners without touching pointer state (used by tests).</summary>
        public CalibrationResult CalibrateFrom(Vector3 topLeft, Vector3 topRight, Vector3 bottomLeft)
        {
            captured[0] = topLeft;
            captured[1] = topRight;
            captured[2] = bottomLeft;
            capturedCount = 3;
            var result = Apply();
            RefreshVisuals();
            return result;
        }

        // ---- HUD status ---------------------------------------------------------------------

        void PublishStatus()
        {
            PaperCalibrationStatus.State = Step.ToString();
            PaperCalibrationStatus.Calibrated = Step == CalibrationStep.Calibrated;
            PaperCalibrationStatus.Error = LastError == CalibrationError.None ? null : Describe(LastError);
            PaperCalibrationStatus.Detail = Step switch
            {
                CalibrationStep.CaptureTopLeft => LastError == CalibrationError.None
                    ? "Capture TOP LEFT (1/3) - aim, press trigger"
                    : $"FAILED: {Describe(LastError)}. Capture TOP LEFT again, or press A to restart",
                CalibrationStep.CaptureTopRight => "Capture TOP RIGHT (2/3) - aim, press trigger",
                CalibrationStep.CaptureBottomLeft => "Capture BOTTOM LEFT (3/3) - aim, press trigger",
                CalibrationStep.Calibrated => "Ready",
                _ => "Not calibrated - press A to calibrate"
            };
            if (PenMode)
                PaperCalibrationStatus.Detail = PaperCalibrationStatus.Detail
                    .Replace("aim, press trigger", "hold pen tip on corner until captured")
                    .Replace("press A", "hold pen rear 1s");
            PaperCalibrationStatus.SizeMeters = paper != null
                ? new Vector2(paper.WidthMeters, paper.HeightMeters)
                : Vector2.zero;
        }

        // ---- visuals ------------------------------------------------------------------------

        void RefreshVisuals()
        {
            if (!showMarkers || !Application.isPlaying) return;
            EnsureVisuals();
            if (visualRoot == null) return;

            float markerSize = PenMode ? PenMarkerSizeMeters : markerSizeMeters;
            for (int i = 0; i < markers.Length; i++)
            {
                bool show = i < capturedCount;
                markers[i].gameObject.SetActive(show);
                if (!show) continue;
                markers[i].widthMultiplier = markerSize;
                SetDot(markers[i], captured[i], markerColor);
            }

            // Preview rectangle once all three corners exist.
            bool showPreview = Step == CalibrationStep.Calibrated && paper != null;
            previewRect.gameObject.SetActive(showPreview);
            if (showPreview)
            {
                var tl = paper.NormalizedToWorld(new Vector2(0f, 1f));
                var tr = paper.NormalizedToWorld(Vector2.one);
                var bl = paper.NormalizedToWorld(Vector2.zero);
                var br = paper.NormalizedToWorld(new Vector2(1f, 0f));
                previewRect.widthMultiplier = markerSize * 0.25f;
                previewRect.positionCount = 5;
                previewRect.SetPosition(0, tl);
                previewRect.SetPosition(1, tr);
                previewRect.SetPosition(2, br);
                previewRect.SetPosition(3, bl);
                previewRect.SetPosition(4, tl);
                previewRect.startColor = previewColor;
                previewRect.endColor = previewColor;
            }
        }

        void EnsureVisuals()
        {
            if (visualRoot != null) return;

            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            lineMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };

            var root = new GameObject("CalibrationVisuals (generated)") { hideFlags = HideFlags.DontSave };
            visualRoot = root.transform;

            markers = new LineRenderer[3];
            for (int i = 0; i < markers.Length; i++) markers[i] = CreateLine($"Corner {i + 1}");
            previewRect = CreateLine("Preview Rect");
        }

        LineRenderer CreateLine(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(visualRoot, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.material = lineMaterial;
            line.numCapVertices = 4;
            line.alignment = LineAlignment.View;
            line.widthMultiplier = markerSizeMeters;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        void SetDot(LineRenderer line, Vector3 world, Color color)
        {
            line.positionCount = 2;
            line.SetPosition(0, world);
            line.SetPosition(1, world + new Vector3(0.0002f, 0f, 0f));
            line.startColor = color;
            line.endColor = color;
        }

        void DestroyVisuals()
        {
            if (visualRoot != null)
            {
                if (Application.isPlaying) Destroy(visualRoot.gameObject);
                else DestroyImmediate(visualRoot.gameObject);
                visualRoot = null;
            }
            if (lineMaterial != null)
            {
                if (Application.isPlaying) Destroy(lineMaterial);
                else DestroyImmediate(lineMaterial);
                lineMaterial = null;
            }
            markers = null;
            previewRect = null;
        }
    }
}
