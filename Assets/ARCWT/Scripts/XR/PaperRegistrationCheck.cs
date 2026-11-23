using System;
using System.IO;
using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.XR
{
    // Independent tip touches are compared to the existing fit in paper-local coordinates.
    // The measurement never changes the fit or feeds the teaching stroke recorder.
    public sealed class PaperRegistrationCheck
    {
        const float RepeatAfterSeconds = 300f;
        static readonly Vector2[] Corners =
        {
            new(0, 1), new(1, 1), new(0, 0), new(1, 0)
        };
        static readonly string[] CornerNames = { "TOP LEFT", "TOP RIGHT", "BOTTOM LEFT", "BOTTOM RIGHT" };
        readonly Action<string> record;
        readonly Vector3[] baseline = new Vector3[4];
        string trial;
        int corner;
        float calibrationTime;
        float repeatAt;
        float summaryUntil;
        float maxOffset;

        public PaperRegistrationCheck(Action<string> record = null)
        {
            this.record = record ?? SaveRow;
        }

        public bool Sampling { get; private set; }
        public bool Waiting { get; private set; }
        public bool FollowUp { get; private set; }

        /// <summary>How touches are captured, written to every CSV row: pen_tip, controller_tip or controller_ray.</summary>
        public string Method { get; set; } = "pen_tip";

        public int Corner => corner;
        public string CornerName => CornerNames[Mathf.Clamp(corner, 0, CornerNames.Length - 1)];
        public bool BaselineDone { get; private set; }
        public float BaselineMaxMm { get; private set; }
        public bool FollowUpDone { get; private set; }
        public float FollowUpMaxMm { get; private set; }
        public float MaxDriftMm { get; private set; }

        /// <summary>Planar offsets of the current/most recent set (TL, TR, BL, BR); -1 = not sampled.</summary>
        public float[] LastPlanarMm { get; } = { -1f, -1f, -1f, -1f };

        public bool FollowUpReady(float now) => Waiting && now >= repeatAt;
        public float SecondsUntilFollowUp(float now) => Waiting ? Mathf.Max(0f, repeatAt - now) : 0f;

        public string Instruction(float now)
        {
            if (Sampling) return $"{(FollowUp ? "5-MIN CHECK" : "BASELINE")} {corner + 1}/4\nTouch {CornerNames[corner]}";
            if (Waiting && now >= repeatAt) return "5-MIN CHECK READY\nTap both pen buttons";
            if (Waiting && now < summaryUntil) return $"Baseline max {maxOffset:F1} mm\nResume practice";
            if (FollowUp && now < summaryUntil) return $"5-min max {maxOffset:F1} mm\nMeasurement saved";
            return null;
        }

        public bool Begin(float now, float calibratedAt)
        {
            if (Sampling)
            {
                Reset();
                return false;
            }
            if (Waiting && now < repeatAt) return false;
            FollowUp = Waiting;
            Waiting = false;
            if (!FollowUp)
            {
                trial = Guid.NewGuid().ToString("N");
                calibrationTime = calibratedAt;
            }
            corner = 0;
            maxOffset = 0;
            MaxDriftMm = 0f;
            for (int i = 0; i < LastPlanarMm.Length; i++) LastPlanarMm[i] = -1f;
            if (FollowUp) FollowUpDone = false;
            else BaselineDone = FollowUpDone = false;
            Sampling = true;
            return true;
        }

        public void Reset()
        {
            Sampling = Waiting = FollowUp = false;
            BaselineDone = FollowUpDone = false;
            summaryUntil = 0;
        }

        public void Capture(PaperSurface paper, Vector3 touch, float now)
        {
            if (!Sampling) return;

            Vector3 fitted = paper.NormalizedToLocal3(Corners[corner]);
            Vector3 delta = fitted - paper.transform.InverseTransformPoint(touch);
            Vector3 mm = new(delta.x * 1000f, delta.y * 1000f, delta.z * paper.VisibleFaceLocalZ * 1000f);
            float planar = new Vector2(mm.x, mm.y).magnitude;
            maxOffset = Mathf.Max(maxOffset, planar);
            float drift = FollowUp ? (mm - baseline[corner]).magnitude : 0f;
            if (!FollowUp) baseline[corner] = mm;
            LastPlanarMm[corner] = planar;
            MaxDriftMm = Mathf.Max(MaxDriftMm, drift);
            string row = FormattableString.Invariant(
                $"{trial},{Method},{(FollowUp ? "T5" : "T0")},{now - calibrationTime:F2},{CornerNames[corner]},{mm.x:F2},{mm.y:F2},{mm.z:F2},{planar:F2},{drift:F2}");
            record(row);

            if (++corner < Corners.Length) return;
            Sampling = false;
            summaryUntil = now + 4f;
            if (!FollowUp)
            {
                Waiting = true;
                repeatAt = now + RepeatAfterSeconds;
                BaselineDone = true;
                BaselineMaxMm = maxOffset;
            }
            else
            {
                FollowUpDone = true;
                FollowUpMaxMm = maxOffset;
            }
        }

        static void SaveRow(string row)
        {
            Debug.Log($"[ARCWT-REGISTRATION] {row}");
            try
            {
                string path = Path.Combine(Application.persistentDataPath, "registration.csv");
                const string header = "trial,method,stage,since_calibration_s,corner,right_mm,up_mm,height_mm,planar_mm,change_3d_mm";
                // Files written by 0.10.x have no method column: keep them apart rather than mix layouts.
                if (File.Exists(path) && new FileInfo(path).Length > 0)
                {
                    using (var reader = new StreamReader(path))
                    {
                        if (reader.ReadLine() != header) { reader.Close(); File.Move(path, Path.Combine(Application.persistentDataPath, $"registration-{DateTime.Now:yyyyMMdd-HHmmss}-old.csv")); }
                    }
                }
                bool hasHeader = File.Exists(path) && new FileInfo(path).Length > 0;
                File.AppendAllText(path, (hasHeader ? "" : header + "\n") + row + "\n");
            }
            catch (IOException error) { Debug.LogWarning($"[ARCWT-REGISTRATION] CSV write failed: {error.Message}"); }
            catch (UnauthorizedAccessException error) { Debug.LogWarning($"[ARCWT-REGISTRATION] CSV write failed: {error.Message}"); }
        }
    }
}
