using System.Collections;
using ARCWT.App;
using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>Brief event cues sent only to the currently selected, tracked stylus.</summary>
    [DisallowMultipleComponent]
    public sealed class MxInkHaptics : MonoBehaviour
    {
        [SerializeField] MxInkPointer pointer;
        [SerializeField] TeachingController lesson;
        [SerializeField] PaperCalibrator calibrator;
        [SerializeField, Range(0f, 1f)] float intensity = 0.35f;
        Coroutine pattern;
        public string LastCue { get; private set; }
        public int DispatchedPulses { get; private set; }

        void OnEnable()
        {
            if (lesson != null) { lesson.AttemptEvaluated += OnAttempt; lesson.CharacterCompleted += OnComplete; }
            if (calibrator != null) calibrator.CornerCaptured += OnCorner;
            PaperCalibrationStatus.CalibrationSucceeded += OnCalibrated;
        }
        void OnDisable()
        {
            if (lesson != null) { lesson.AttemptEvaluated -= OnAttempt; lesson.CharacterCompleted -= OnComplete; }
            if (calibrator != null) calibrator.CornerCaptured -= OnCorner;
            PaperCalibrationStatus.CalibrationSucceeded -= OnCalibrated;
            StopAllCoroutines(); pattern = null;
        }
        public static string CueFor(AttemptRecord record)
        {
            if (record.Fidelity != WritingInputFidelity.PhysicalPenTracking) return null;
            if (!record.Passed) return "retry";
            // Completion has its own stronger pattern; do not play two overlapping verdicts.
            if (record.Phase == TeachingPhase.Write && record.StrokeIndex == record.StrokeCount - 1) return null;
            return "pass";
        }
        void OnAttempt(AttemptRecord record) { var cue = CueFor(record); if (cue != null) Play(cue); }
        void OnComplete(CharacterDefinition _) { if (lesson.HasPhysicalPenTracking) Play("complete"); }
        void OnCorner() => Play("corner");
        void OnCalibrated(Vector2 _) => Play("calibrated");
        public void Play(string cue)
        {
            if (pointer == null || !pointer.IsPen || !pointer.IsTracked || intensity <= 0f) return;
            if (pattern != null) StopCoroutine(pattern);
            LastCue = cue;
            pattern = StartCoroutine(Pulses(cue));
        }
        IEnumerator Pulses(string cue)
        {
            int count = cue == "retry" ? 2 : cue == "complete" ? 3 : 1;
            float seconds = cue == "calibrated" ? 0.12f : cue == "corner" ? 0.025f : 0.055f;
            for (int i = 0; i < count; i++)
            {
                if (pointer == null || !pointer.IsTracked) yield break;
                if (pointer.Pulse(intensity, seconds)) DispatchedPulses++;
                yield return new WaitForSecondsRealtime(seconds + 0.07f);
            }
            pattern = null;
        }
        void OnApplicationFocus(bool focused) { if (!focused) { StopAllCoroutines(); pattern = null; } }
    }
}
