using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>Why a calibration attempt was rejected.</summary>
    public enum CalibrationError
    {
        None,
        NonFinitePoint,
        WidthTooSmall,
        HeightTooSmall,
        PointsNearlyCollinear
    }

    /// <summary>Configurable safety guards. Engineering minimums, not measurements.</summary>
    [System.Serializable]
    public sealed class CalibrationLimits
    {
        [Tooltip("Minimum accepted paper width in metres.")]
        public float minWidthMeters = 0.03f;

        [Tooltip("Minimum accepted paper height in metres.")]
        public float minHeightMeters = 0.03f;

        [Tooltip("Minimum angle (degrees) between the width edge and the captured height edge.")]
        [Range(1f, 89f)]
        public float minCornerAngleDegrees = 15f;
    }

    /// <summary>Result of solving three captured corners into a paper pose and size.</summary>
    public readonly struct CalibrationResult
    {
        public bool Success { get; }
        public CalibrationError Error { get; }
        public Vector3 Center { get; }
        public Quaternion Rotation { get; }
        public float WidthMeters { get; }
        public float HeightMeters { get; }

        CalibrationResult(bool success, CalibrationError error, Vector3 center, Quaternion rotation,
            float width, float height)
        {
            Success = success;
            Error = error;
            Center = center;
            Rotation = rotation;
            WidthMeters = width;
            HeightMeters = height;
        }

        public static CalibrationResult Fail(CalibrationError error) =>
            new CalibrationResult(false, error, Vector3.zero, Quaternion.identity, 0f, 0f);

        public static CalibrationResult Ok(Vector3 center, Quaternion rotation, float w, float h) =>
            new CalibrationResult(true, CalibrationError.None, center, rotation, w, h);

        public string Describe() => Success
            ? $"{WidthMeters:F3} m x {HeightMeters:F3} m"
            : Error.ToString();
    }

    /// <summary>
    /// Three-corner paper solve. Pure maths - no scene objects, no XR, no Unity components -
    /// so it can be tested directly with synthetic points.
    ///
    /// Convention: the captured corners are TOP-LEFT, TOP-RIGHT and BOTTOM-LEFT of the sheet as
    /// the writer reads it.
    ///
    ///     TL ------- TR      widthDirection  = normalize(TR - TL)
    ///     |                  width           = |TR - TL|
    ///     |                  downVector      = (BL - TL) with its widthDirection component
    ///     BL                                   removed, so the result is exactly rectangular
    ///                        height          = |downVector|
    ///
    /// The rectangle is forced orthogonal on purpose: hand-captured corners are never perfectly
    /// square, and a skewed parallelogram would quietly distort every normalized coordinate.
    ///
    /// The resulting rotation matches PaperSurface's local frame: local +X spans the width,
    /// local +Y points up the page, local +Z is X cross Y.
    /// </summary>
    public static class PaperCalibration
    {
        public static CalibrationResult Solve(Vector3 topLeft, Vector3 topRight, Vector3 bottomLeft,
            CalibrationLimits limits)
        {
            if (limits == null) limits = new CalibrationLimits();

            if (!IsFinite(topLeft) || !IsFinite(topRight) || !IsFinite(bottomLeft))
                return CalibrationResult.Fail(CalibrationError.NonFinitePoint);

            var widthVector = topRight - topLeft;
            float width = widthVector.magnitude;
            if (width < limits.minWidthMeters)
                return CalibrationResult.Fail(CalibrationError.WidthTooSmall);

            var widthDirection = widthVector / width;

            var rawDown = bottomLeft - topLeft;
            if (rawDown.magnitude < limits.minHeightMeters)
                return CalibrationResult.Fail(CalibrationError.HeightTooSmall);

            // Reject near-collinear captures before relying on the projection.
            float angle = Vector3.Angle(widthDirection, rawDown.normalized);
            if (angle < limits.minCornerAngleDegrees || angle > 180f - limits.minCornerAngleDegrees)
                return CalibrationResult.Fail(CalibrationError.PointsNearlyCollinear);

            // Remove any component along the width edge so the sheet is a true rectangle.
            var downVector = rawDown - Vector3.Dot(rawDown, widthDirection) * widthDirection;
            float height = downVector.magnitude;
            if (height < limits.minHeightMeters)
                return CalibrationResult.Fail(CalibrationError.HeightTooSmall);

            var downDirection = downVector / height;

            // PaperSurface local frame: +X across the page, +Y up the page.
            var up = -downDirection;
            var forward = Vector3.Cross(widthDirection, up).normalized;
            if (!IsFinite(forward) || forward.sqrMagnitude < 0.5f)
                return CalibrationResult.Fail(CalibrationError.PointsNearlyCollinear);

            var rotation = Quaternion.LookRotation(forward, up);
            var center = topLeft + widthDirection * (width * 0.5f) + downDirection * (height * 0.5f);

            if (!IsFinite(center) || float.IsNaN(rotation.x))
                return CalibrationResult.Fail(CalibrationError.NonFinitePoint);

            return CalibrationResult.Ok(center, rotation, width, height);
        }

        static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
              float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
