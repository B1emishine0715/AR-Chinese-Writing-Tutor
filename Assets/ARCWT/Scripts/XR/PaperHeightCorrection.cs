using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>
    /// Removes the systematic height error left by a three-corner solve.
    ///
    /// PaperCalibration puts the sheet exactly through the three captured points, so whatever bias
    /// the reported tip pose carries at capture time becomes a permanent property of the plane. A
    /// stylus held near-vertical to tap a corner and held at a writing slant a minute later does
    /// not report its tip in the same place relative to the paper, so the fitted plane can end up
    /// floating above the real sheet. Strokes are then graded against a surface the pen never
    /// reaches, and a tip resting on real paper reads as "not on the paper" at all.
    ///
    /// The stylus force sensor is independent physical evidence. When it reports contact the tip
    /// IS touching the real sheet, whatever the pose claims. The signed distance from that tip to
    /// the fitted plane is therefore the plane's own height error - measured where the learner
    /// actually writes, at the angle they actually hold the pen.
    ///
    /// Pure maths, no scene objects, so the median and every guard can be tested directly.
    /// </summary>
    public sealed class PaperHeightCorrection
    {
        /// <summary>Contact samples required before a correction is trusted.</summary>
        public const int RequiredSamples = 48;

        /// <summary>Below this the fit is already as good as the pen can be read.</summary>
        public const float MinCorrectionMeters = 0.0015f;

        /// <summary>A disagreement larger than this is a bad calibration, not a height bias.</summary>
        public const float MaxCorrectionMeters = 0.030f;

        /// <summary>Spread above this describes a moving tip, not a resting surface.</summary>
        public const float MaxSpreadMeters = 0.010f;

        readonly List<float> samples = new List<float>(RequiredSamples * 2);
        readonly List<float> sorted = new List<float>(RequiredSamples * 2);

        /// <summary>True once this calibration has had its one correction decided.</summary>
        public bool Resolved { get; private set; }

        /// <summary>Signed shift that was applied along the paper normal, in metres.</summary>
        public float AppliedMeters { get; private set; }

        public int SampleCount => samples.Count;

        /// <summary>A new calibration replaces the plane, so its height error must be re-measured.</summary>
        public void Reset()
        {
            samples.Clear();
            sorted.Clear();
            Resolved = false;
            AppliedMeters = 0f;
        }

        /// <summary>Record one signed tip-to-plane distance taken while the tip reported contact.</summary>
        public void Add(float signedDistanceMeters)
        {
            if (Resolved || !float.IsFinite(signedDistanceMeters)) return;
            samples.Add(signedDistanceMeters);
        }

        /// <summary>
        /// The correction to apply, once enough contact samples agree on it. Median rather than
        /// mean: samples caught while the tip was lifting away are outliers and must not drag the
        /// surface with them.
        /// </summary>
        public bool TryResolve(out float correctionMeters, out string reason)
        {
            correctionMeters = 0f;
            reason = null;
            if (Resolved) return false;
            if (samples.Count < RequiredSamples) return false;

            sorted.Clear();
            sorted.AddRange(samples);
            sorted.Sort();

            float median = Median(sorted);
            float spread = Percentile(sorted, 0.75f) - Percentile(sorted, 0.25f);

            // Disagreement means the samples are not describing one resting surface. Drop them and
            // keep measuring rather than moving the sheet to a number nobody can stand behind.
            if (spread > MaxSpreadMeters)
            {
                samples.Clear();
                reason = $"samples disagree ({spread * 1000f:F1} mm spread)";
                return false;
            }

            if (Mathf.Abs(median) > MaxCorrectionMeters)
            {
                samples.Clear();
                reason = $"offset {median * 1000f:F1} mm too large to be a height bias";
                return false;
            }

            Resolved = true;

            if (Mathf.Abs(median) < MinCorrectionMeters)
            {
                reason = $"already aligned ({median * 1000f:F1} mm)";
                return false;
            }

            correctionMeters = median;
            AppliedMeters = median;
            return true;
        }

        static float Median(List<float> s) =>
            s.Count % 2 == 1 ? s[s.Count / 2] : 0.5f * (s[s.Count / 2 - 1] + s[s.Count / 2]);

        static float Percentile(List<float> s, float t)
        {
            float index = Mathf.Clamp(t * (s.Count - 1), 0f, s.Count - 1);
            int low = Mathf.FloorToInt(index);
            int high = Mathf.Min(low + 1, s.Count - 1);
            return Mathf.Lerp(s[low], s[high], index - low);
        }
    }
}
