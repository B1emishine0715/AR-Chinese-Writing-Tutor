using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>Result of a pivot (tool-tip) calibration.</summary>
    public readonly struct PivotResult
    {
        public PivotResult(bool success, Vector3 tipLocal, Vector3 pivotWorld, float rmsMeters,
            float spreadDegrees, int samples, string error)
        {
            Success = success;
            TipLocal = tipLocal;
            PivotWorld = pivotWorld;
            RmsMeters = rmsMeters;
            SpreadDegrees = spreadDegrees;
            Samples = samples;
            Error = error;
        }

        public bool Success { get; }

        /// <summary>Tip position in the tracked pose's local frame (metres).</summary>
        public Vector3 TipLocal { get; }

        /// <summary>The fixed point the tip rested on (world, metres).</summary>
        public Vector3 PivotWorld { get; }

        /// <summary>Root-mean-square distance of each sample's predicted tip from the pivot.</summary>
        public float RmsMeters { get; }

        /// <summary>Largest angle between any sample's orientation and the first one.</summary>
        public float SpreadDegrees { get; }

        public int Samples { get; }
        public string Error { get; }
    }

    /// <summary>
    /// Classic pivot calibration: the controller is rotated while one physical point on it rests
    /// on a fixed spot. For every sample i, R_i * tip + t_i = pivot. Stacking [R_i | -I] and
    /// solving the 6x6 normal equations gives the tip offset (local) and the pivot (world) in
    /// the least-squares sense; the residual is reported as a quality measure.
    ///
    /// Pure maths: no scene, no devices, so it is covered by the play-mode suite with synthetic
    /// poses.
    /// </summary>
    public static class PivotCalibration
    {
        public const int MinSamples = 30;
        public const float MinSpreadDegrees = 20f;

        public static PivotResult Solve(IReadOnlyList<Vector3> positions, IReadOnlyList<Quaternion> rotations)
        {
            int n = Mathf.Min(positions?.Count ?? 0, rotations?.Count ?? 0);
            float spread = Spread(rotations, n);
            if (n < MinSamples)
                return Fail($"need at least {MinSamples} samples (got {n})", n, spread);
            if (spread < MinSpreadDegrees)
                return Fail($"tilt the controller more ({spread:F0} of {MinSpreadDegrees:F0} degrees)", n, spread);

            var ata = new double[6, 6];
            var atb = new double[6];
            for (int i = 0; i < n; i++)
            {
                var m = Matrix4x4.Rotate(rotations[i]);
                var t = positions[i];
                // Row r of A_i = [R_r0 R_r1 R_r2 | -e_r], b_r = -t_r.
                for (int r = 0; r < 3; r++)
                {
                    var row = new double[6];
                    row[0] = m[r, 0];
                    row[1] = m[r, 1];
                    row[2] = m[r, 2];
                    row[3 + r] = -1.0;
                    double b = -t[r];
                    for (int a = 0; a < 6; a++)
                    {
                        if (row[a] == 0.0) continue;
                        atb[a] += row[a] * b;
                        for (int c = 0; c < 6; c++) ata[a, c] += row[a] * row[c];
                    }
                }
            }

            if (!SolveLinear(ata, atb, out var x))
                return Fail("poses are degenerate - tilt in more than one direction", n, spread);

            var tip = new Vector3((float)x[0], (float)x[1], (float)x[2]);
            var pivot = new Vector3((float)x[3], (float)x[4], (float)x[5]);

            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                var predicted = positions[i] + rotations[i] * tip;
                sum += (predicted - pivot).sqrMagnitude;
            }
            float rms = (float)System.Math.Sqrt(sum / n);

            if (tip.magnitude > 0.3f)
                return new PivotResult(false, tip, pivot, rms, spread, n, "tip is implausibly far from the controller");
            return new PivotResult(true, tip, pivot, rms, spread, n, null);
        }

        static PivotResult Fail(string why, int n, float spread) =>
            new PivotResult(false, Vector3.zero, Vector3.zero, float.PositiveInfinity, spread, n, why);

        /// <summary>Largest angle from the first orientation.</summary>
        public static float Spread(IReadOnlyList<Quaternion> rotations, int count)
        {
            if (rotations == null || count < 2) return 0f;
            float max = 0f;
            for (int i = 1; i < count; i++) max = Mathf.Max(max, Quaternion.Angle(rotations[0], rotations[i]));
            return max;
        }

        /// <summary>Gaussian elimination with partial pivoting on a small dense system.</summary>
        static bool SolveLinear(double[,] a, double[] b, out double[] x)
        {
            int n = b.Length;
            var m = (double[,])a.Clone();
            var v = (double[])b.Clone();
            x = new double[n];
            for (int col = 0; col < n; col++)
            {
                int best = col;
                for (int r = col + 1; r < n; r++)
                    if (System.Math.Abs(m[r, col]) > System.Math.Abs(m[best, col])) best = r;
                if (System.Math.Abs(m[best, col]) < 1e-9) return false;
                if (best != col)
                {
                    for (int c = 0; c < n; c++) { double tmp = m[col, c]; m[col, c] = m[best, c]; m[best, c] = tmp; }
                    double tv = v[col]; v[col] = v[best]; v[best] = tv;
                }
                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] / m[col, col];
                    if (f == 0.0) continue;
                    for (int c = col; c < n; c++) m[r, c] -= f * m[col, c];
                    v[r] -= f * v[col];
                }
            }
            for (int r = n - 1; r >= 0; r--)
            {
                double s = v[r];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / m[r, r];
            }
            return true;
        }
    }

    /// <summary>
    /// The measured controller tip, persisted across sessions. Stored in the controller pose's
    /// local frame, so it only applies to the same pose source (the writing pointer).
    /// </summary>
    public static class ControllerTip
    {
        const string Key = "ARCWT.ControllerTip.v1";

        static bool loaded;
        static bool known;
        static Vector3 offset;

        public static bool Known { get { Load(); return known; } }
        public static Vector3 Offset { get { Load(); return offset; } }

        public static void Save(Vector3 tipLocal)
        {
            offset = tipLocal;
            known = loaded = true;
            PlayerPrefs.SetString(Key, FormattableString(tipLocal));
            PlayerPrefs.Save();
        }

        public static void Forget()
        {
            known = false;
            loaded = true;
            PlayerPrefs.DeleteKey(Key);
        }

        public static Vector3 TipWorld(Vector3 position, Quaternion rotation) => position + rotation * Offset;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            var text = PlayerPrefs.GetString(Key, string.Empty);
            var parts = text.Split(',');
            known = parts.Length == 3 &&
                    float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out offset.x) &&
                    float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out offset.y) &&
                    float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out offset.z);
        }

        static string FormattableString(Vector3 v) =>
            System.FormattableString.Invariant($"{v.x:R},{v.y:R},{v.z:R}");
    }
}
