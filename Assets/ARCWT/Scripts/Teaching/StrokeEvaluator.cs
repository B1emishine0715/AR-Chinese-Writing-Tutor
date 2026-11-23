using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>Configurable pass/fail thresholds, all in character-box units.</summary>
    [Serializable]
    public sealed class StrokeTolerances
    {
        [Tooltip("Max distance between attempt start and target start.")]
        public float maxStartDistance = 0.16f;

        [Tooltip("Max distance between attempt end and target end.")]
        public float maxEndDistance = 0.16f;

        [Tooltip("Min dot product between attempt and target overall direction (1 = identical).")]
        public float minDirectionDot = 0.5f;

        [Tooltip("Max mean distance between resampled attempt and target paths.")]
        public float maxMeanPathDistance = 0.12f;

        [Tooltip("Max single worst-point distance between resampled paths.")]
        public float maxPathDistance = 0.25f;

        [Tooltip("Attempt path length divided by target path length must stay in this range.")]
        public float minLengthRatio = 0.45f;
        public float maxLengthRatio = 2.0f;

        [Tooltip("Attempts with fewer recorded points than this are rejected outright.")]
        public int minPointCount = 4;

        [Tooltip("Both paths are resampled to this many points before comparison.")]
        public int resampleCount = 32;
    }

    /// <summary>Which check rejected an attempt, in the evaluator's own priority order.</summary>
    public enum StrokeIssue
    {
        None,
        TooFewPoints,
        StartTooFar,
        EndTooFar,
        WrongDirection,
        PathOffTarget,
        PathDeviates,
        TooShort,
        TooLong,
        Other
    }

    /// <summary>Outcome of one comparison. Pure data.</summary>
    public readonly struct StrokeEvaluationResult
    {
        public bool Passed { get; }
        public string FailureReason { get; }
        public float StartDistance { get; }
        public float EndDistance { get; }
        public float DirectionDot { get; }
        public float MeanPathDistance { get; }
        public float MaxPathDistance { get; }
        public float LengthRatio { get; }
        public int PointCount { get; }
        public bool HasValue { get; }

        public StrokeEvaluationResult(bool passed, string failureReason, float startDistance,
            float endDistance, float directionDot, float meanPathDistance, float maxPathDistance,
            float lengthRatio, int pointCount)
        {
            Passed = passed;
            FailureReason = failureReason;
            StartDistance = startDistance;
            EndDistance = endDistance;
            DirectionDot = directionDot;
            MeanPathDistance = meanPathDistance;
            MaxPathDistance = maxPathDistance;
            LengthRatio = lengthRatio;
            PointCount = pointCount;
            HasValue = true;
        }

        public string Verdict => Passed ? "PASS" : "RETRY";

        /// <summary>
        /// The failing check as a value, so learner-facing feedback never has to parse numbers.
        /// Classified from the reason prefixes written by <see cref="StrokeEvaluator"/> in this file.
        /// </summary>
        public StrokeIssue Issue
        {
            get
            {
                if (!HasValue || Passed) return StrokeIssue.None;
                string r = FailureReason ?? string.Empty;
                if (r.StartsWith("too few points")) return StrokeIssue.TooFewPoints;
                if (r.StartsWith("start too far")) return StrokeIssue.StartTooFar;
                if (r.StartsWith("end too far")) return StrokeIssue.EndTooFar;
                if (r.StartsWith("wrong direction")) return StrokeIssue.WrongDirection;
                if (r.StartsWith("path off target")) return StrokeIssue.PathOffTarget;
                if (r.StartsWith("path deviates")) return StrokeIssue.PathDeviates;
                if (r.StartsWith("length ratio")) return LengthRatio < 1f ? StrokeIssue.TooShort : StrokeIssue.TooLong;
                return StrokeIssue.Other;
            }
        }

        public override string ToString() => HasValue
            ? $"{Verdict}  start={StartDistance:F3} end={EndDistance:F3} dir={DirectionDot:F2} " +
              $"mean={MeanPathDistance:F3} max={MaxPathDistance:F3} len={LengthRatio:F2} pts={PointCount}" +
              (Passed ? string.Empty : $"  <- {FailureReason}")
            : "(no attempt yet)";
    }

    /// <summary>
    /// Basic geometric stroke comparison - deliberately NOT handwriting recognition and not
    /// calligraphy grading. Operates purely on normalized 2D trajectories and has no
    /// dependency on Unity scene objects, paper, input hardware or XR.
    /// </summary>
    public static class StrokeEvaluator
    {
        public static StrokeEvaluationResult Evaluate(
            IReadOnlyList<Vector2> target,
            IReadOnlyList<Vector2> attempt,
            StrokeTolerances tolerances)
        {
            if (tolerances == null) tolerances = new StrokeTolerances();

            if (target == null || target.Count < 2)
                return Fail("target stroke is empty", 0);

            int attemptCount = attempt?.Count ?? 0;
            if (attemptCount < Mathf.Max(2, tolerances.minPointCount))
                return Fail($"too few points ({attemptCount})", attemptCount);

            int n = Mathf.Max(4, tolerances.resampleCount);
            var targetPath = Resample(target, n);
            var attemptPath = Resample(attempt, n);

            float startDistance = Vector2.Distance(attemptPath[0], targetPath[0]);
            float endDistance = Vector2.Distance(attemptPath[n - 1], targetPath[n - 1]);

            var targetDir = targetPath[n - 1] - targetPath[0];
            var attemptDir = attemptPath[n - 1] - attemptPath[0];
            float directionDot = (targetDir.sqrMagnitude < 1e-8f || attemptDir.sqrMagnitude < 1e-8f)
                ? 0f
                : Vector2.Dot(targetDir.normalized, attemptDir.normalized);

            float sum = 0f, worst = 0f;
            for (int i = 0; i < n; i++)
            {
                float d = Vector2.Distance(attemptPath[i], targetPath[i]);
                sum += d;
                if (d > worst) worst = d;
            }
            float meanPathDistance = sum / n;

            float targetLength = PathLength(targetPath);
            float attemptLength = PathLength(attemptPath);
            float lengthRatio = targetLength < 1e-6f ? 0f : attemptLength / targetLength;

            string reason = null;
            if (startDistance > tolerances.maxStartDistance)
                reason = $"start too far ({startDistance:F3} > {tolerances.maxStartDistance:F3})";
            else if (endDistance > tolerances.maxEndDistance)
                reason = $"end too far ({endDistance:F3} > {tolerances.maxEndDistance:F3})";
            else if (directionDot < tolerances.minDirectionDot)
                reason = $"wrong direction (dot {directionDot:F2} < {tolerances.minDirectionDot:F2})";
            else if (meanPathDistance > tolerances.maxMeanPathDistance)
                reason = $"path off target (mean {meanPathDistance:F3} > {tolerances.maxMeanPathDistance:F3})";
            else if (worst > tolerances.maxPathDistance)
                reason = $"path deviates (max {worst:F3} > {tolerances.maxPathDistance:F3})";
            else if (lengthRatio < tolerances.minLengthRatio || lengthRatio > tolerances.maxLengthRatio)
                reason = $"length ratio {lengthRatio:F2} outside " +
                         $"[{tolerances.minLengthRatio:F2}, {tolerances.maxLengthRatio:F2}]";

            return new StrokeEvaluationResult(reason == null, reason, startDistance, endDistance,
                directionDot, meanPathDistance, worst, lengthRatio, attemptCount);

            StrokeEvaluationResult Fail(string why, int count) =>
                new StrokeEvaluationResult(false, why, 0f, 0f, 0f, 0f, 0f, 0f, count);
        }

        /// <summary>Resample a polyline to exactly <paramref name="count"/> points, evenly by arc length.</summary>
        public static Vector2[] Resample(IReadOnlyList<Vector2> path, int count)
        {
            var result = new Vector2[count];
            if (path == null || path.Count == 0) return result;
            if (path.Count == 1)
            {
                for (int i = 0; i < count; i++) result[i] = path[0];
                return result;
            }

            float total = PathLength(path);
            if (total < 1e-7f)
            {
                for (int i = 0; i < count; i++) result[i] = path[0];
                return result;
            }

            float step = total / (count - 1);
            result[0] = path[0];
            result[count - 1] = path[path.Count - 1];

            int segment = 0;
            float segmentStart = 0f;
            float segmentLength = Vector2.Distance(path[0], path[1]);

            for (int i = 1; i < count - 1; i++)
            {
                float targetDistance = step * i;
                while (segment < path.Count - 2 && segmentStart + segmentLength < targetDistance)
                {
                    segmentStart += segmentLength;
                    segment++;
                    segmentLength = Vector2.Distance(path[segment], path[segment + 1]);
                }
                float t = segmentLength < 1e-7f ? 0f : (targetDistance - segmentStart) / segmentLength;
                result[i] = Vector2.Lerp(path[segment], path[segment + 1], Mathf.Clamp01(t));
            }

            return result;
        }

        public static float PathLength(IReadOnlyList<Vector2> path)
        {
            if (path == null || path.Count < 2) return 0f;
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += Vector2.Distance(path[i - 1], path[i]);
            return total;
        }
    }
}
