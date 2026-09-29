using System;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.App
{
    /// <summary>
    /// PC development input: click and drag over the PaperSurface to simulate writing.
    ///
    /// Uses the Input System package (the project is configured for the new input backend
    /// only, so legacy UnityEngine.Input would throw). Raycasts the pointer against the
    /// paper collider and converts hits into normalized paper coordinates. Points that miss
    /// the sheet are ignored.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MouseWritingInputSource : MonoBehaviour, IWritingInputSource
    {
        [SerializeField] PaperSurface paper;

        [Tooltip("Camera the pointer ray is cast from. Falls back to Camera.main.")]
        [SerializeField] Camera sourceCamera;

        [SerializeField] LayerMask raycastMask = ~0;
        [SerializeField] float maxRayDistance = 50f;

        public string SourceName => "Mouse (PC, proxy)";

        /// <summary>A mouse is a development stand-in for the pen, never a measurement of it.</summary>
        public WritingInputFidelity Fidelity => WritingInputFidelity.ProxyPointer;

        public bool IsWriting { get; private set; }
        public bool HasValidPoint { get; private set; }
        public Vector2 NormalizedPoint { get; private set; }

        /// <summary>Last pointer ray hit position in world space, for debugging.</summary>
        public Vector3 LastWorldPoint { get; private set; }

        public event Action<Vector2> PointerDown;
        public event Action<Vector2> PointerMoved;
        public event Action PointerUp;

        public PaperSurface Paper => paper;

        public void Configure(PaperSurface paperSurface, Camera camera)
        {
            paper = paperSurface;
            sourceCamera = camera;
        }

        Camera ActiveCamera
        {
            get
            {
                if (sourceCamera != null && sourceCamera.isActiveAndEnabled) return sourceCamera;
                return Camera.main;
            }
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            var camera = ActiveCamera;
            if (camera == null || paper == null)
            {
                HasValidPoint = false;
                return;
            }

            var screenPosition = mouse.position.ReadValue();
            HasValidPoint = TryResolve(camera, screenPosition, out var normalized);
            if (HasValidPoint) NormalizedPoint = normalized;

            bool pressed = mouse.leftButton.wasPressedThisFrame;
            bool released = mouse.leftButton.wasReleasedThisFrame;
            bool held = mouse.leftButton.isPressed;

            if (!IsWriting && pressed && HasValidPoint)
            {
                IsWriting = true;
                PointerDown?.Invoke(NormalizedPoint);
                return;
            }

            if (IsWriting)
            {
                if (released || !held)
                {
                    IsWriting = false;
                    PointerUp?.Invoke();
                }
                else if (HasValidPoint)
                {
                    PointerMoved?.Invoke(NormalizedPoint);
                }
            }
        }

        /// <summary>Screen point -> normalized paper coordinate. False when the ray misses the sheet.</summary>
        public bool TryResolve(Camera camera, Vector2 screenPosition, out Vector2 normalized)
        {
            normalized = default;
            if (camera == null || paper == null) return false;

            var ray = camera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out var hit, maxRayDistance, raycastMask, QueryTriggerInteraction.Collide))
                return false;

            // Only the configured sheet counts.
            if (hit.collider.GetComponentInParent<PaperSurface>() != paper) return false;

            LastWorldPoint = hit.point;
            return paper.TryWorldToNormalized(hit.point, out normalized);
        }

        void OnDisable()
        {
            if (IsWriting)
            {
                IsWriting = false;
                PointerUp?.Invoke();
            }
            HasValidPoint = false;
        }
    }
}
