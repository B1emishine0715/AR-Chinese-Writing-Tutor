using System;
using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>
    /// Turns a tracked XR pointer into the project's existing writing contract.
    ///
    ///     controller pose -> ray -> PaperSurface hit -> normalized paper point -> PointerDown/Moved/Up
    ///
    /// Nothing downstream (StrokeRecorder, StrokeEvaluator, TeachingController) can tell that the
    /// points came from XR rather than from the mouse.
    ///
    /// The ray is only how the world-space hit point is obtained today. A tracked pen tip or a
    /// fingertip can feed <see cref="TrySubmitWorldPoint"/> directly instead, without touching
    /// the contact state machine or the coordinate conversion.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XrWritingInputSource : MonoBehaviour, IWritingInputSource, ICancellableWritingInputSource
    {
        [Header("Wiring")]
        [SerializeField] PaperSurface paper;

        [Tooltip("Component implementing IXrPointer (pose + press).")]
        [SerializeField] MonoBehaviour pointerBehaviour;

        [Header("Ray")]
        [SerializeField] LayerMask raycastMask = ~0;
        [SerializeField] float maxRayDistance = 10f;

        [Header("Behaviour")]
        [Tooltip("End the stroke immediately when the ray leaves the paper while still pressed.")]
        [SerializeField] bool endStrokeWhenHitLost = true;

        IXrPointer pointer;
        bool wasPressed;

        // Tracking-loss reporting. Starts "unknown" so the first resolved state is always
        // logged, giving the lab log a definite record of whether the controller was ever seen.
        bool? hadPose;

        public bool UsingPen => Pointer is ITrackedPenPointer pen && pen.IsPen;
        public string SourceName => UsingPen ? "MX Ink tracked tip" : "XR Controller (proxy)";
        public WritingInputFidelity Fidelity => UsingPen
            ? WritingInputFidelity.PhysicalPenTracking : WritingInputFidelity.ProxyPointer;
        [Tooltip("How far the tip may sit from the calibrated plane and still count as on the paper.")]
        [SerializeField] float maxPenDistanceMeters = 0.025f;

        [Tooltip("How long a press keeps looking for the paper before it is given up on.")]
        [SerializeField] float strokeStartGraceSeconds = 0.3f;

        bool waitForRelease;

        // A press that lands while the tip is not yet resolved on the sheet. Holding it lets the
        // stroke start the moment the point resolves, instead of throwing the press away.
        float pressLatchedUntil = -1f;

        readonly PaperHeightCorrection heightCorrection = new PaperHeightCorrection();

        public event Action PointerCancelled;

        // Cancelling never grades the partial stroke. A held input must be released before reuse.
        public void CancelStroke()
        {
            IsWriting = false;
            HasValidPoint = false;
            waitForRelease = true;
            PointerCancelled?.Invoke();
        }

        public bool IsWriting { get; private set; }
        public bool HasValidPoint { get; private set; }
        public Vector2 NormalizedPoint { get; private set; }

        /// <summary>Last world-space point where the ray met the paper, for debug visuals.</summary>
        public Vector3 LastWorldPoint { get; private set; }

        /// <summary>Current ray, exposed so a debug visual can draw it.</summary>
        public Ray CurrentRay { get; private set; }

        /// <summary>Current pointer orientation (the ray alone cannot recover the controller tip).</summary>
        public Quaternion CurrentRotation { get; private set; } = Quaternion.identity;

        XrUiPointer uiPointer;

        void OnEnable()
        {
            uiPointer ??= new XrUiPointer(this);
            ARCWT.App.UiPointer.Register(uiPointer);
            // A fresh calibration is a different plane, so its height error must be re-measured.
            ARCWT.App.PaperCalibrationStatus.CalibrationSucceeded += OnCalibrated;
        }

        void OnCalibrated(Vector2 _)
        {
            heightCorrection.Reset();
            ARCWT.App.PaperCalibrationStatus.HeightDetail = null;
        }

        public bool HasPose { get; private set; }

        /// <summary>Set by the calibrator so aiming at corners never draws ink.</summary>
        public bool SuppressWriting { get; set; }

        public event Action<Vector2> PointerDown;
        public event Action<Vector2> PointerMoved;
        public event Action PointerUp;

        public PaperSurface Paper => paper;

        public IXrPointer Pointer
        {
            get
            {
                if (pointer == null) pointer = pointerBehaviour as IXrPointer;
                return pointer;
            }
        }

        public string PointerDescription => Pointer != null ? Pointer.Description : "(no pointer)";

        public void Configure(PaperSurface paperSurface, IXrPointer xrPointer)
        {
            paper = paperSurface;
            pointer = xrPointer;
            pointerBehaviour = xrPointer as MonoBehaviour;
        }

        void OnDisable()
        {
            ARCWT.App.PaperCalibrationStatus.CalibrationSucceeded -= OnCalibrated;
            if (uiPointer != null) ARCWT.App.UiPointer.Unregister(uiPointer);
            // Never leave a stroke dangling when the source is switched away from.
            CancelStroke();
            HasValidPoint = false;
            wasPressed = false;
            // Re-report tracking from scratch when this source is routed back in.
            hadPose = null;
        }

        void Update()
        {
            var p = Pointer;
            if (p == null || paper == null)
            {
                HasPose = false;
                HasValidPoint = false;
                CancelStroke();
                wasPressed = false;
                return;
            }

            HasPose = p.TryGetPose(out var position, out var rotation);
            ReportTracking(HasPose, p);

            // Edge detection uses the RAW trigger state. Tracking the suppressed state instead
            // would make a trigger still held when calibration finishes look like a fresh
            // press, starting a phantom stroke the moment suppression lifts.
            bool rawPressed = p.IsPressed;
            if (!HasPose || SuppressWriting)
            {
                if (IsWriting) CancelStroke();
                // Never invent a down edge after tracking or focus recovers with a held input.
                if (!HasPose) waitForRelease = true;
            }
            if (HasPose && !rawPressed) waitForRelease = false;
            bool pressed = HasPose && rawPressed && !SuppressWriting && !waitForRelease;

            HasValidPoint = false;
            if (HasPose)
            {
                CurrentRay = new Ray(position, rotation * Vector3.forward);
                CurrentRotation = rotation;

                // Tip force is independent physical evidence that the pen is on the real sheet,
                // so the plane's own height error is measurable before anything is resolved
                // against that plane.
                if (UsingPen && rawPressed && !SuppressWriting) SamplePenHeight(position);

                Vector2 normalized;
                Vector3 worldPoint;
                bool hit = UsingPen
                    ? TryResolvePen(position, out normalized, out worldPoint)
                    : TryResolveRay(CurrentRay, out normalized, out worldPoint);
                if (hit)
                {
                    HasValidPoint = true;
                    NormalizedPoint = normalized;
                    LastWorldPoint = worldPoint;
                }
            }

            Step(pressed, HasValidPoint, NormalizedPoint);
            wasPressed = rawPressed;
        }

        /// <summary>
        /// The contact state machine. Kept free of ray/device concepts so a pen tip can drive it.
        /// Begin and End fire exactly once per stroke.
        /// </summary>
        void Step(bool pressed, bool hasPoint, Vector2 normalized)
        {
            if (!IsWriting)
            {
                // A stroke still may only begin from a fresh press - a held input never starts
                // one - but requiring the point to already be resolved ON that frame threw the
                // press away whenever it was not. With a tracked pen the tip reaches the real
                // sheet a few frames after the force sensor reports contact, so the learner
                // pressed, nothing happened, and they had to lift and press again. Latch the
                // press for a moment instead and start as soon as the point resolves.
                bool freshPress = pressed && !wasPressed;
                if (freshPress) pressLatchedUntil = Time.unscaledTime + Mathf.Max(0f, strokeStartGraceSeconds);
                if (!pressed) pressLatchedUntil = -1f;

                if (pressed && hasPoint && Time.unscaledTime <= pressLatchedUntil)
                {
                    pressLatchedUntil = -1f;
                    IsWriting = true;
                    Debug.Log($"[ARCWT-LAB] stroke begin at ({normalized.x:F3}, {normalized.y:F3})");
                    PointerDown?.Invoke(normalized);
                }
                return;
            }

            if (!pressed)
            {
                EndStrokeIfWriting(HasPose ? (SuppressWriting ? "writing suppressed" : "trigger released")
                                           : "tracking lost");
                return;
            }

            if (!hasPoint)
            {
                // Ray left the sheet mid-stroke: end cleanly rather than bridging the gap.
                if (endStrokeWhenHitLost) CancelStroke();
                return;
            }

            PointerMoved?.Invoke(normalized);
        }

        /// <summary>
        /// Log controller tracking loss and recovery once per transition, never per frame.
        /// Losing the pose mid-stroke also ends the stroke (handled in Step); this exists so the
        /// lab log still shows tracking dropouts that happen while nobody is writing.
        /// </summary>
        void ReportTracking(bool hasPose, IXrPointer p)
        {
            if (hadPose.HasValue && hadPose.Value == hasPose) return;

            bool first = !hadPose.HasValue;
            hadPose = hasPose;

            if (hasPose)
                Debug.Log($"[ARCWT-LAB] pointer tracking {(first ? "available" : "regained")} " +
                          $"({p.Description})");
            else
                Debug.LogWarning($"[ARCWT-LAB] pointer tracking {(first ? "unavailable" : "LOST")} " +
                                 $"({p.Description}) - aim and writing are unavailable");
        }

        void EndStrokeIfWriting(string reason = "source disabled")
        {
            if (!IsWriting) return;
            IsWriting = false;
            Debug.Log($"[ARCWT-LAB] stroke end ({reason})");
            PointerUp?.Invoke();
        }

        /// <summary>
        /// Shift the calibrated plane onto the surface the pen actually rests on.
        ///
        /// The three-corner solve passes exactly through its captured points, so any bias in the
        /// reported tip pose survives as a height error and the sheet ends up floating above the
        /// real paper. Only samples taken inside the sheet count: a tip resting on the desk beside
        /// the paper says nothing about where the paper is.
        /// </summary>
        void SamplePenHeight(Vector3 tip)
        {
            if (paper == null || heightCorrection.Resolved) return;
            if (!ARCWT.App.PaperCalibrationStatus.Calibrated) return;
            if (!float.IsFinite(tip.x) || !float.IsFinite(tip.y) || !float.IsFinite(tip.z)) return;

            var normal = paper.transform.forward;
            float distance = Vector3.Dot(tip - paper.transform.position, normal);
            if (!float.IsFinite(distance) ||
                Mathf.Abs(distance) > PaperHeightCorrection.MaxCorrectionMeters) return;
            if (!paper.TryWorldToNormalized(tip - normal * distance, out _)) return;

            heightCorrection.Add(distance);
            if (!heightCorrection.TryResolve(out float correction, out string reason))
            {
                if (reason != null) Debug.Log($"[ARCWT-LAB] paper height: {reason}");
                return;
            }

            paper.transform.position += normal * correction;
            ARCWT.App.PaperCalibrationStatus.HeightDetail =
                $"Paper height corrected {correction * 1000f:F1} mm";
            Debug.Log($"[ARCWT-LAB] paper height corrected by {correction * 1000f:F1} mm " +
                      $"from {PaperHeightCorrection.RequiredSamples} tip-contact samples");
        }

        /// <summary>Project a measured tip onto a nearby calibrated paper plane, never along its aim ray.</summary>
        public bool TryResolvePen(Vector3 tip, out Vector2 normalized, out Vector3 worldPoint)
        {
            normalized = default; worldPoint = default;
            if (paper == null || !ARCWT.App.PaperCalibrationStatus.Calibrated) return false;
            if (!float.IsFinite(tip.x) || !float.IsFinite(tip.y) || !float.IsFinite(tip.z)) return false;
            float distance = Vector3.Dot(tip - paper.transform.position, paper.transform.forward);
            if (Mathf.Abs(distance) > maxPenDistanceMeters) return false;
            worldPoint = tip - paper.transform.forward * distance;
            return paper.TryWorldToNormalized(worldPoint, out normalized);
        }

        /// <summary>Ray -> paper hit -> normalized paper coordinate. False when it misses the sheet.</summary>
        public bool TryResolveRay(Ray ray, out Vector2 normalized, out Vector3 worldPoint)
        {
            normalized = default;
            worldPoint = default;
            if (paper == null) return false;

            if (!Physics.Raycast(ray, out var hit, maxRayDistance, raycastMask,
                    QueryTriggerInteraction.Collide))
                return false;

            if (hit.collider.GetComponentInParent<PaperSurface>() != paper) return false;

            worldPoint = hit.point;
            return paper.TryWorldToNormalized(hit.point, out normalized);
        }

        /// <summary>
        /// Future-facing entry point: hand in a world-space contact point obtained any way at all
        /// (tracked pen tip, fingertip, CV) and get the same normalized conversion and rejection
        /// rules the ray path uses.
        /// </summary>
        public bool TrySubmitWorldPoint(Vector3 world, out Vector2 normalized)
        {
            normalized = default;
            return paper != null && paper.TryWorldToNormalized(world, out normalized);
        }
    }
}
