using System;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// The physical sheet of paper the lesson is projected onto, and the authority for the
    /// project's paper coordinate system.
    ///
    /// Spaces:
    ///   normalized paper : (0,0) bottom-left .. (1,1) top-right, unitless
    ///   paper-local      : metres, origin at the paper centre, X right, Y up the page
    ///   world            : whatever this transform is parented into
    ///
    /// The readable face of the paper is local -Z (see <see cref="VisibleFaceLocalZ"/>), so the
    /// sheet can lie flat on a desk with this transform rotated (90,0,0): local +Y then points
    /// away from a viewer on the -Z side and local -Z points up.
    ///
    /// A4 (0.210 x 0.297) is only the development default. Any rectangular size works and
    /// requires no change to character data.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class PaperSurface : MonoBehaviour
    {
        public const float MinDimensionMeters = 0.01f;
        public const float MaxDimensionMeters = 5f;

        [Header("Physical size (metres) - A4 portrait is only the dev default")]
        [SerializeField] float widthMeters = 0.210f;
        [SerializeField] float heightMeters = 0.297f;

        [Header("Representation")]
        [Tooltip("Quad whose local scale is driven to the paper size.")]
        [SerializeField] Transform surface;
        [Tooltip("Collider used for pointer hit-testing; lives on the scaled quad.")]
        [SerializeField] BoxCollider surfaceCollider;
        [Tooltip("Local Z direction of the readable face. Unity's Quad faces -Z.")]
        [SerializeField] float visibleFaceLocalZ = -1f;

        bool dirty = true;

        public float WidthMeters => widthMeters;
        public float HeightMeters => heightMeters;
        public Vector2 SizeMeters => new Vector2(widthMeters, heightMeters);

        /// <summary>-1 or +1: the local Z direction that points out of the readable face.</summary>
        public float VisibleFaceLocalZ => visibleFaceLocalZ >= 0f ? 1f : -1f;

        /// <summary>Raised whenever the paper size changes, in play mode and in the editor.</summary>
        public event Action<PaperSurface> Changed;

        public void SetSize(float newWidthMeters, float newHeightMeters)
        {
            widthMeters = Mathf.Clamp(newWidthMeters, MinDimensionMeters, MaxDimensionMeters);
            heightMeters = Mathf.Clamp(newHeightMeters, MinDimensionMeters, MaxDimensionMeters);
            dirty = true;
            ApplyIfNeeded();
        }

        void OnEnable()
        {
            dirty = true;
            ApplyIfNeeded();
        }

        void OnValidate()
        {
            // OnValidate must not create or destroy objects, so only flag work here.
            widthMeters = Mathf.Clamp(widthMeters, MinDimensionMeters, MaxDimensionMeters);
            heightMeters = Mathf.Clamp(heightMeters, MinDimensionMeters, MaxDimensionMeters);
            dirty = true;
        }

        void Update()
        {
            ApplyIfNeeded();
        }

        void ApplyIfNeeded()
        {
            if (!dirty) return;
            dirty = false;

            if (surface != null)
            {
                var scale = new Vector3(widthMeters, heightMeters, 1f);
                if (surface.localScale != scale) surface.localScale = scale;
            }

            if (surfaceCollider != null)
            {
                // The collider rides the scaled quad, so a unit box is already paper-sized.
                surfaceCollider.center = Vector3.zero;
                surfaceCollider.size = new Vector3(1f, 1f, 0.002f);
            }

            Changed?.Invoke(this);
        }

        // ---- conversions -------------------------------------------------------------------

        public Vector2 NormalizedToLocal(Vector2 normalized) => new Vector2(
            (normalized.x - 0.5f) * widthMeters,
            (normalized.y - 0.5f) * heightMeters);

        public Vector2 LocalToNormalized(Vector2 local) => new Vector2(
            local.x / widthMeters + 0.5f,
            local.y / heightMeters + 0.5f);

        /// <summary>Paper-local point, lifted <paramref name="liftMeters"/> off the readable face.</summary>
        public Vector3 NormalizedToLocal3(Vector2 normalized, float liftMeters = 0f)
        {
            var local = NormalizedToLocal(normalized);
            return new Vector3(local.x, local.y, VisibleFaceLocalZ * liftMeters);
        }

        public Vector3 NormalizedToWorld(Vector2 normalized, float liftMeters = 0f) =>
            transform.TransformPoint(NormalizedToLocal3(normalized, liftMeters));

        public Vector2 WorldToNormalized(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            return LocalToNormalized(new Vector2(local.x, local.y));
        }

        /// <summary>World -> normalized, returning false when the point falls off the sheet.</summary>
        public bool TryWorldToNormalized(Vector3 world, out Vector2 normalized)
        {
            normalized = WorldToNormalized(world);
            return Contains(normalized);
        }

        public static bool Contains(Vector2 normalized) =>
            normalized.x >= 0f && normalized.x <= 1f &&
            normalized.y >= 0f && normalized.y <= 1f;

        public static Vector2 Clamp(Vector2 normalized) => new Vector2(
            Mathf.Clamp01(normalized.x),
            Mathf.Clamp01(normalized.y));
    }
}
