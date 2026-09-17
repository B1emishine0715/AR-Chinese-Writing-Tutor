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
    public sealed class XrWritingInputSource : MonoBehaviour, IWritingInputSource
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

        public string SourceName => "XR Controller";
        public bool IsWriting { get; private set; }
        public bool HasValidPoint { get; private set; }
        public Vector2 NormalizedPoint { get; private set; }

        /// <summary>Last world-space point where the ray met the paper, for debug visuals.</summary>
        public Vector3 LastWorldPoint { get; private set; }

        /// <summary>Current ray, exposed so a debug visual can draw it.</summary>
        public Ray CurrentRay { get; private set; }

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
            // Never leave a stroke dangling when the source is switched away from.
            EndStrokeIfWriting();
            HasValidPoint = false;
            wasPressed = false;
        }

        void Update()
        {
            var p = Pointer;
            if (p == null || paper == null)
            {
                HasPose = false;
                HasValidPoint = false;
                EndStrokeIfWriting();
                wasPressed = false;
                return;
            }

            HasPose = p.TryGetPose(out var position, out var rotation);

            // Edge detection uses the RAW trigger state. Tracking the suppressed state instead
            // would make a trigger still held when calibration finishes look like a fresh
            // press, starting a phantom stroke the moment suppression lifts.
            bool rawPressed = HasPose && p.IsPressed;
            bool pressed = rawPressed && !SuppressWriting;

            HasValidPoint = false;
            if (HasPose)
            {
                CurrentRay = new Ray(position, rotation * Vector3.forward);
                if (TryResolveRay(CurrentRay, out var normalized, out var worldPoint))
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
                // A stroke may only begin on a fresh press that is already on the paper.
                bool freshPress = pressed && !wasPressed;
                if (freshPress && hasPoint)
                {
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
                if (endStrokeWhenHitLost) EndStrokeIfWriting("ray left the paper");
                return;
            }

            PointerMoved?.Invoke(normalized);
        }

        void EndStrokeIfWriting(string reason = "source disabled")
        {
            if (!IsWriting) return;
            IsWriting = false;
            Debug.Log($"[ARCWT-LAB] stroke end ({reason})");
            PointerUp?.Invoke();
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
