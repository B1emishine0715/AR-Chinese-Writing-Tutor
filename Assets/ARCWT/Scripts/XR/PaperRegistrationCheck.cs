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
        bool Waiting { get; set; }
        bool FollowUp { get; set; }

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
            Sampling = true;
            return true;
        }

        public void Reset()
        {
            Sampling = Waiting = FollowUp = false;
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
            string row = FormattableString.Invariant(
                $"{trial},{(FollowUp ? "T5" : "T0")},{now - calibrationTime:F2},{CornerNames[corner]},{mm.x:F2},{mm.y:F2},{mm.z:F2},{planar:F2},{drift:F2}");
            record(row);

            if (++corner < Corners.Length) return;
            Sampling = false;
            summaryUntil = now + 4f;
            if (!FollowUp)
            {
                Waiting = true;
                repeatAt = now + RepeatAfterSeconds;
            }
        }

        static void SaveRow(string row)
        {
            Debug.Log($"[ARCWT-REGISTRATION] {row}");
            try
            {
                string path = Path.Combine(Application.persistentDataPath, "registration.csv");
                bool hasHeader = File.Exists(path) && new FileInfo(path).Length > 0;
                string header = "trial,stage,since_calibration_s,corner,right_mm,up_mm,height_mm,planar_mm,change_3d_mm\n";
                File.AppendAllText(path, (hasHeader ? "" : header) + row + "\n");
            }
            catch (IOException error) { Debug.LogWarning($"[ARCWT-REGISTRATION] CSV write failed: {error.Message}"); }
            catch (UnauthorizedAccessException error) { Debug.LogWarning($"[ARCWT-REGISTRATION] CSV write failed: {error.Message}"); }
        }
    }
}
