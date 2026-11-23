using System.Collections.Generic;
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

        // Controller capture: ray (original) or the physical tip measured by pivot calibration.
        CaptureMethod controllerMethod = CaptureMethod.ControllerRay;
        bool controllerMethodChosen;
        bool hasCalibration;

        // Pivot calibration of the controller tip.
        const int MaxPivotSamples = 400;
        const float PivotSampleDegrees = 0.75f;
        readonly List<Vector3> pivotPositions = new List<Vector3>();
        readonly List<Quaternion> pivotRotations = new List<Quaternion>();
        bool pivotActive, pivotRecording, pivotNeedsRelease;
        // A press that began while the ray was on a guide button belongs to the UI, never to capture.
        bool uiPressHeld;
        PivotStatus pivotStatus;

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

        public bool IsCapturing => IsCalibrating || registration.Sampling || pivotActive;

        /// <summary>How a controller press becomes a corner. The pen always uses its tracked tip.</summary>
        public CaptureMethod ControllerMethod
        {
            get
            {
                // Ray until the learner explicitly picks tip capture (a saved tip alone does not switch).
                return controllerMethod == CaptureMethod.ControllerTip && !ControllerTip.Known
                    ? CaptureMethod.ControllerRay : controllerMethod;
            }
        }

        public CaptureMethod ActiveMethod => PenMode ? CaptureMethod.PenTip : ControllerMethod;
        public bool PivotActive => pivotActive;
        public PaperRegistrationCheck Registration => registration;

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

        void OnEnable()
        {
            PaperCalibrationStatus.CalibrationRequested += StartCalibration;
            PaperCalibrationStatus.RegistrationCheckRequested += ToggleRegistrationCheck;
            PaperCalibrationStatus.CaptureMethodRequested += SetControllerMethod;
            PaperCalibrationStatus.PivotCalibrationRequested += StartPivotCalibration;
            PaperCalibrationStatus.CancelCaptureRequested += AbortCapture;
            PublishStatus();
        }

        void OnDisable()
        {
            PaperCalibrationStatus.CalibrationRequested -= StartCalibration;
            PaperCalibrationStatus.RegistrationCheckRequested -= ToggleRegistrationCheck;
            PaperCalibrationStatus.CaptureMethodRequested -= SetControllerMethod;
            PaperCalibrationStatus.PivotCalibrationRequested -= StartPivotCalibration;
            PaperCalibrationStatus.CancelCaptureRequested -= AbortCapture;
            pivotActive = pivotRecording = false;
            pivotStatus = default;
            // Static status outlives this component (domain reload is disabled in this project).
            PaperCalibrationStatus.State = hasCalibration ? CalibrationStep.Calibrated.ToString() : CalibrationStep.Idle.ToString();
            PaperCalibrationStatus.Pivot = default;
            PaperCalibrationStatus.Registration = default;
            PaperCalibrationStatus.CapturedCount = 0;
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
            PublishLive();

            if (freshPress && !penMode && UiPointer.HasRayHover) uiPressHeld = true;
            if (!pressed) uiPressHeld = false;
            if (uiPressHeld)
            {
                penSampleCount = 0;
                return;
            }

            if (pivotActive)
            {
                UpdatePivot(tracked && !waitForTrackedRelease, pressed, position, rotation);
                penSampleCount = 0;
                return;
            }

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
                registration.Method = MethodLabel(ActiveMethod);
                registration.Capture(paper, position, Time.realtimeSinceStartup);
                suppressUntilRelease = true;
                CornerCaptured?.Invoke();
                PaperCalibrationStatus.RaiseCornerCaptured();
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
            => GetCapturePreview(position, rotation, out _);

        /// <summary>
        /// Capture preview from a full pose: the measured controller tip in tip mode, otherwise
        /// the ray behaviour below. The visible target and the captured point use this one path.
        /// </summary>
        public Vector3 GetCapturePreview(Vector3 position, Quaternion rotation, out bool surfaceHit)
        {
            if (!PenMode && ControllerMethod == CaptureMethod.ControllerTip)
            {
                surfaceHit = true;
                return ControllerTip.TipWorld(position, rotation);
            }
            return GetCapturePreview(new Ray(position, rotation * Vector3.forward), out surfaceHit);
        }

        /// <summary>True when the controller tip, not a ray, is what captures corners.</summary>
        public bool UsesControllerTip => !PenMode && ControllerMethod == CaptureMethod.ControllerTip;

        static string MethodLabel(CaptureMethod method) => method switch
        {
            CaptureMethod.PenTip => "pen_tip",
            CaptureMethod.ControllerTip => "controller_tip",
            _ => "controller_ray"
        };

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
            // Pen tip and controller (tip or ray) all produce independent touches; the CSV
            // records which method produced each row.
            if (Step != CalibrationStep.Calibrated || paper == null || pivotActive) return;
            registration.Method = MethodLabel(ActiveMethod);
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
            pivotActive = pivotRecording = false;
            pivotStatus = default;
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
            pivotActive = pivotRecording = false;
            pivotStatus = default;
            hasCalibration = false;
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
            PaperCalibrationStatus.RaiseCornerCaptured();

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
            hasCalibration = true;
            calibratedAt = Time.realtimeSinceStartup;
            suppressUntilRelease = true;
            Debug.Log($"[ARCWT-LAB] calibration succeeded: width {result.WidthMeters:F3} m, " +
                      $"height {result.HeightMeters:F3} m, method {MethodLabel(ActiveMethod)}");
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
            else if (UsesControllerTip)
                PaperCalibrationStatus.Detail = PaperCalibrationStatus.Detail
                    .Replace("aim, press trigger", "rest controller tip on corner, press trigger");
            PaperCalibrationStatus.SizeMeters = paper != null
                ? new Vector2(paper.WidthMeters, paper.HeightMeters)
                : Vector2.zero;
        }

        /// <summary>Per-frame values the guided flow reads (cheap struct copies).</summary>
        void PublishLive()
        {
            PaperCalibrationStatus.CapturedCount = IsCalibrating ? capturedCount : 0;
            PaperCalibrationStatus.Method = ActiveMethod;
            PaperCalibrationStatus.ControllerTipKnown = ControllerTip.Known;
            pivotStatus.Active = pivotActive;
            pivotStatus.Recording = pivotRecording;
            PaperCalibrationStatus.Pivot = pivotStatus;
            float now = Time.realtimeSinceStartup;
            PaperCalibrationStatus.Registration = new RegistrationStatus
            {
                Sampling = registration.Sampling,
                FollowUp = registration.FollowUp,
                Corner = registration.Corner,
                CornerName = registration.CornerName,
                BaselineDone = registration.BaselineDone,
                BaselineMaxMm = registration.BaselineMaxMm,
                FollowUpReady = registration.FollowUpReady(now),
                SecondsUntilFollowUp = registration.SecondsUntilFollowUp(now),
                FollowUpDone = registration.FollowUpDone,
                FollowUpMaxMm = registration.FollowUpMaxMm,
                MaxDriftMm = registration.MaxDriftMm,
                LastPlanarMm = registration.LastPlanarMm
            };
        }

        // ---- capture method and controller tip ----------------------------------------------

        public void SetControllerMethod(CaptureMethod method)
        {
            if (method == CaptureMethod.PenTip) return;
            controllerMethod = method;
            controllerMethodChosen = true;
            Debug.Log($"[ARCWT-LAB] controller capture method: {MethodLabel(ControllerMethod)}" +
                      (method == CaptureMethod.ControllerTip && !ControllerTip.Known ? " (tip not measured yet)" : ""));
            if (IsCalibrating) RefreshVisuals();
            PublishLive();
        }

        /// <summary>
        /// Begin measuring the controller tip: rest one physical point of the controller on a
        /// fixed spot, hold the trigger and tilt. Writing and corner capture pause meanwhile.
        /// </summary>
        public void StartPivotCalibration()
        {
            if (PenMode) return;
            registration.Reset();
            PaperCalibrationStatus.RegistrationDetail = null;
            writingSource?.CancelStroke();
            if (IsCalibrating)
            {
                Step = hasCalibration ? CalibrationStep.Calibrated : CalibrationStep.Idle;
                capturedCount = 0;
            }
            pivotActive = true;
            pivotRecording = false;
            RefreshVisuals();
            pivotPositions.Clear();
            pivotRotations.Clear();
            pivotStatus = new PivotStatus { Active = true, Message = "Hold the trigger with the tip on one spot, then tilt." };
            wasPressed = ReadCapturePress(Pointer, false);
            // The press that chose this step (a UI click) must not start recording.
            pivotNeedsRelease = wasPressed;
            if (writingSource != null) writingSource.SuppressWriting = true;
            Debug.Log("[ARCWT-LAB] pivot calibration started");
            PublishStatus();
            PublishLive();
        }

        void UpdatePivot(bool tracked, bool pressed, Vector3 position, Quaternion rotation)
        {
            if (pivotNeedsRelease)
            {
                if (!pressed) pivotNeedsRelease = false;
                return;
            }
            if (pressed && tracked)
            {
                pivotRecording = true;
                if (pivotPositions.Count < MaxPivotSamples &&
                    (pivotRotations.Count == 0 ||
                     Quaternion.Angle(pivotRotations[pivotRotations.Count - 1], rotation) >= PivotSampleDegrees))
                {
                    pivotPositions.Add(position);
                    pivotRotations.Add(rotation);
                }
                float spread = PivotCalibration.Spread(pivotRotations, pivotRotations.Count);
                pivotStatus.Samples = pivotPositions.Count;
                pivotStatus.Progress = Mathf.Clamp01(Mathf.Min(
                    pivotPositions.Count / (float)PivotCalibration.MinSamples,
                    spread / (PivotCalibration.MinSpreadDegrees * 1.5f)));
                return;
            }

            if (!pivotRecording) return;
            pivotRecording = false;
            var result = PivotCalibration.Solve(pivotPositions, pivotRotations);
            float rmsMm = result.RmsMeters * 1000f;
            bool accepted = result.Success && rmsMm <= 4f;
            pivotStatus.HasResult = true;
            pivotStatus.Accepted = accepted;
            pivotStatus.RmsMillimetres = rmsMm;
            pivotStatus.Samples = result.Samples;
            if (accepted)
            {
                ControllerTip.Save(result.TipLocal);
                controllerMethod = CaptureMethod.ControllerTip;
                controllerMethodChosen = true;
                pivotStatus.Message = $"Tip found! Consistency {rmsMm:F1} mm.";
                pivotActive = false;
            }
            else
            {
                pivotStatus.Message = result.Success
                    ? $"The tip moved too much ({rmsMm:F1} mm). Keep it on one spot and try again."
                    : $"Not yet: {result.Error}. Try again.";
                pivotPositions.Clear();
                pivotRotations.Clear();
            }
            Debug.Log($"[ARCWT-LAB] pivot calibration {(accepted ? "accepted" : "rejected")}: samples={result.Samples} " +
                      $"spread={result.SpreadDegrees:F1}deg rms={rmsMm:F2}mm tip=({result.TipLocal.x:F4}, {result.TipLocal.y:F4}, {result.TipLocal.z:F4}) " +
                      (result.Error ?? ""));
            suppressUntilRelease = true;
            PublishStatus();
            PublishLive();
        }

        /// <summary>Stop corner, registration or pivot capture, keeping the last good calibration.</summary>
        public void AbortCapture()
        {
            if (registration.Sampling) registration.Begin(Time.realtimeSinceStartup, calibratedAt);
            pivotActive = pivotRecording = false;
            pivotStatus = default;
            if (IsCalibrating)
            {
                Step = hasCalibration ? CalibrationStep.Calibrated : CalibrationStep.Idle;
                capturedCount = 0;
            }
            writingSource?.CancelStroke();
            suppressUntilRelease = true;
            Debug.Log("[ARCWT-LAB] capture cancelled by the guide");
            RefreshVisuals();
            PublishStatus();
            PublishLive();
        }

        // ---- visuals ------------------------------------------------------------------------

        void RefreshVisuals()
        {
            if (!showMarkers || !Application.isPlaying) return;
            EnsureVisuals();
            if (visualRoot == null) return;

            float markerSize = PenMode || UsesControllerTip ? PenMarkerSizeMeters * 1.5f : markerSizeMeters;
            if (PenMode) markerSize = PenMarkerSizeMeters;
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
