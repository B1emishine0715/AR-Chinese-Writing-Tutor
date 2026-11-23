using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// Turns pointer events from an <see cref="IWritingInputSource"/> into an ordered
    /// trajectory in NORMALIZED PAPER coordinates.
    ///
    /// Contains no knowledge of mice, headsets, cameras or XR of any kind.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StrokeRecorder : MonoBehaviour
    {
        [Tooltip("Component implementing IWritingInputSource.")]
        [SerializeField] MonoBehaviour inputSourceBehaviour;

        [Tooltip("Minimum spacing between recorded points, in normalized paper units.")]
        [SerializeField] float minPointSpacingNormalized = 0.004f;

        [SerializeField] int maxPoints = 4096;

        readonly List<Vector2> points = new List<Vector2>();
        IWritingInputSource source;
        bool subscribed;

        public IReadOnlyList<Vector2> Points => points;
        public int PointCount => points.Count;
        public bool IsRecording { get; private set; }

        /// <summary>
        /// While paused, new strokes are ignored and any stroke in progress is discarded. Used by
        /// the guided flow so selecting a lesson card or capturing a corner never leaves ink.
        /// </summary>
        public bool Paused
        {
            get => paused;
            set
            {
                if (paused == value) return;
                paused = value;
                // Only a stroke in progress is discarded: a finished stroke may still be in the
                // middle of being delivered to listeners (the last stroke completes a character).
                if (paused && IsRecording) Clear();
            }
        }

        bool paused;

        public IWritingInputSource Source
        {
            get
            {
                if (source == null) source = inputSourceBehaviour as IWritingInputSource;
                return source;
            }
        }

        public event Action StrokeBegan;
        public event Action<Vector2> PointAdded;
        public event Action<IReadOnlyList<Vector2>> StrokeCompleted;
        public event Action Cleared;

        /// <summary>Assign the input source at runtime (used by alternative front-ends and tests).</summary>
        public void SetInputSource(IWritingInputSource newSource)
        {
            Unsubscribe();
            source = newSource;
            inputSourceBehaviour = newSource as MonoBehaviour;
            if (isActiveAndEnabled) Subscribe();
        }

        void OnEnable() => Subscribe();
        void OnDisable() => Unsubscribe();

        void Subscribe()
        {
            if (subscribed) return;
            var s = Source;
            if (s == null)
            {
                Debug.LogError($"{nameof(StrokeRecorder)} has no {nameof(IWritingInputSource)} assigned.", this);
                return;
            }
            s.PointerDown += OnPointerDown;
            s.PointerMoved += OnPointerMoved;
            s.PointerUp += OnPointerUp;
            if (s is ICancellableWritingInputSource cancellable) cancellable.PointerCancelled += Clear;
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (!subscribed || source == null) { subscribed = false; return; }
            source.PointerDown -= OnPointerDown;
            source.PointerMoved -= OnPointerMoved;
            source.PointerUp -= OnPointerUp;
            if (source is ICancellableWritingInputSource cancellable) cancellable.PointerCancelled -= Clear;
            subscribed = false;
        }

        void OnPointerDown(Vector2 normalized)
        {
            if (paused) return;
            points.Clear();
            IsRecording = true;
            points.Add(normalized);
            StrokeBegan?.Invoke();
            PointAdded?.Invoke(normalized);
        }

        void OnPointerMoved(Vector2 normalized)
        {
            if (!IsRecording) return;
            if (points.Count >= maxPoints) return;
            if (points.Count > 0 &&
                Vector2.Distance(points[points.Count - 1], normalized) < minPointSpacingNormalized)
                return;

            points.Add(normalized);
            PointAdded?.Invoke(normalized);
        }

        void OnPointerUp()
        {
            if (!IsRecording) return;
            IsRecording = false;
            StrokeCompleted?.Invoke(points);
        }

        public void Clear()
        {
            points.Clear();
            IsRecording = false;
            Cleared?.Invoke();
        }

        /// <summary>Feed a complete trajectory directly, bypassing hardware.</summary>
        public void SubmitTrajectory(IReadOnlyList<Vector2> normalizedPoints)
        {
            points.Clear();
            if (normalizedPoints != null) points.AddRange(normalizedPoints);
            IsRecording = false;
            StrokeCompleted?.Invoke(points);
        }
    }
}
