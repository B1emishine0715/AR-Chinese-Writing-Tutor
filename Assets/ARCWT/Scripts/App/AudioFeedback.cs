using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    /// <summary>
    /// Short non-visual cues for the four events a learner cannot always see: stroke accepted,
    /// stroke rejected, character finished, paper calibrated.
    ///
    /// Clips are SYNTHESIZED at runtime rather than imported. The project ships no audio assets,
    /// and generating a few hundred milliseconds of tone costs nothing, so the feature adds no
    /// binary files, no import settings and no addressable/streaming concerns to the APK.
    ///
    /// Honesty rule: when the active input is a proxy (which is every implementation in this
    /// build) the pass/fail cues describe the PROXY trajectory. If a real pen-tracking source is
    /// ever added, <see cref="suppressAutomaticCuesForPhysicalPen"/> stops the system from
    /// chiming as though it had measured a pen stroke it cannot actually see; only explicitly
    /// confirmed events (character complete, calibration) would still sound.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioFeedback : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] TeachingController controller;

        [Header("Options")]
        [Tooltip("Master switch. Audio is optional and must never be required to use the app.")]
        [SerializeField] bool audioEnabled = true;

        [Range(0f, 1f)]
        [SerializeField] float volume = 0.5f;

        [Tooltip("With a real pen-tracking source, do not chime per stroke - the system would " +
                 "be implying it measured a pen trajectory. No effect while input is a proxy.")]
        [SerializeField] bool suppressAutomaticCuesForPhysicalPen = true;

        [Tooltip("Ignore repeat cues of the same kind fired within this many seconds.")]
        [SerializeField] float minSecondsBetweenCues = 0.08f;

        const int SampleRate = 44100;

        AudioSource output;
        AudioClip passClip, retryClip, completeClip, calibratedClip;
        AudioClip hoverClip, clickClip, selectClip, cornerClip;
        float nextAllowedCue;
        string lastCueName;

        /// <summary>Cues played since enable, for tests and the lab log.</summary>
        public int CueCount { get; private set; }

        /// <summary>Name of the most recent cue, or null.</summary>
        public string LastCue { get; private set; }

        public bool AudioEnabled
        {
            get => audioEnabled;
            set => audioEnabled = value;
        }

        void OnEnable()
        {
            EnsureOutput();

            if (controller != null)
            {
                controller.AttemptEvaluated += OnAttemptEvaluated;
                controller.CharacterCompleted += OnCharacterCompleted;
            }

            // Static event: unsubscribing in OnDisable is mandatory, because with domain reload
            // disabled the subscription would otherwise survive into the next play session and
            // fire on a destroyed component.
            PaperCalibrationStatus.CalibrationSucceeded += OnCalibrationSucceeded;
            PaperCalibrationStatus.CornerCaptured += OnCornerCaptured;
        }

        void OnDisable()
        {
            if (controller != null)
            {
                controller.AttemptEvaluated -= OnAttemptEvaluated;
                controller.CharacterCompleted -= OnCharacterCompleted;
            }
            PaperCalibrationStatus.CalibrationSucceeded -= OnCalibrationSucceeded;
            PaperCalibrationStatus.CornerCaptured -= OnCornerCaptured;
        }

        // ---- events -------------------------------------------------------------------------

        void OnAttemptEvaluated(AttemptRecord record)
        {
            // A proxy verdict may sound; a pen-tracking verdict may not, unless explicitly allowed.
            if (record.Fidelity == WritingInputFidelity.PhysicalPenTracking &&
                suppressAutomaticCuesForPhysicalPen)
                return;

            if (record.Passed) Play(passClip, "pass");
            else Play(retryClip, "retry");
        }

        void OnCharacterCompleted(CharacterDefinition _) => Play(completeClip, "character-complete");

        void OnCalibrationSucceeded(Vector2 _) => Play(calibratedClip, "calibrated");

        // A short tick confirms each captured corner without looking away from the paper.
        void OnCornerCaptured() => Play(cornerClip, "corner", 0.6f);

        /// <summary>
        /// Interface sounds for the guided flow: "hover", "click", "select". Quieter than the
        /// teaching cues so they never compete with a verdict.
        /// </summary>
        public void PlayUi(string cue)
        {
            EnsureOutput();
            switch (cue)
            {
                case "hover": Play(hoverClip, "ui-hover", 0.25f); break;
                case "click": Play(clickClip, "ui-click", 0.5f); break;
                case "select": Play(selectClip, "ui-select", 0.6f); break;
            }
        }

        // ---- playback -----------------------------------------------------------------------

        void Play(AudioClip clip, string cueName, float gain = 1f)
        {
            if (!audioEnabled || clip == null) return;

            // De-duplicate: one logical event must never produce a burst of identical cues.
            if (cueName == lastCueName && Time.unscaledTime < nextAllowedCue) return;
            nextAllowedCue = Time.unscaledTime + minSecondsBetweenCues;
            lastCueName = cueName;

            EnsureOutput();
            if (output == null) return;

            output.PlayOneShot(clip, volume * gain);
            CueCount++;
            LastCue = cueName;
            Debug.Log($"[ARCWT-LAB] audio cue {cueName}");
        }

        void EnsureOutput()
        {
            if (output != null) return;

            output = GetComponent<AudioSource>();
            if (output == null) output = gameObject.AddComponent<AudioSource>();
            output.playOnAwake = false;
            // 2D: a status cue should not be positioned in the room or attenuate with head motion.
            output.spatialBlend = 0f;
            output.loop = false;

            // Explicit null checks, not ??=: Unity overloads == so a destroyed asset compares
            // equal to null, and ??= would bypass that and keep a dead reference.
            if (passClip == null) passClip = Chime("ARCWT_Pass", new[] { 660f, 880f }, 0.10f);
            if (retryClip == null) retryClip = Chime("ARCWT_Retry", new[] { 300f, 220f }, 0.11f);
            if (completeClip == null) completeClip = Chime("ARCWT_Complete", new[] { 660f, 880f, 1175f }, 0.10f);
            if (calibratedClip == null) calibratedClip = Chime("ARCWT_Calibrated", new[] { 520f, 780f }, 0.08f);
            if (hoverClip == null) hoverClip = Chime("ARCWT_Hover", new[] { 1320f }, 0.025f);
            if (clickClip == null) clickClip = Chime("ARCWT_Click", new[] { 990f, 1320f }, 0.03f);
            if (selectClip == null) selectClip = Chime("ARCWT_Select", new[] { 523f, 659f, 784f, 1047f }, 0.06f);
            if (cornerClip == null) cornerClip = Chime("ARCWT_Corner", new[] { 1175f }, 0.04f);
        }

        // ---- synthesis ----------------------------------------------------------------------

        /// <summary>
        /// A short sequence of enveloped sine tones. Distinguishable by contour rather than by
        /// loudness: rising = accepted, falling = retry, three rising = finished.
        /// </summary>
        static AudioClip Chime(string name, float[] frequencies, float secondsPerTone)
        {
            int perTone = Mathf.Max(1, Mathf.RoundToInt(SampleRate * secondsPerTone));
            var samples = new float[perTone * frequencies.Length];

            for (int t = 0; t < frequencies.Length; t++)
            {
                float frequency = frequencies[t];
                for (int i = 0; i < perTone; i++)
                {
                    float time = i / (float)SampleRate;
                    float progress = i / (float)perTone;

                    // Raised-cosine envelope: no click at either edge, which matters a lot for a
                    // cue played repeatedly next to someone's ears.
                    float envelope = 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * Mathf.Clamp01(progress)));

                    samples[t * perTone + i] =
                        Mathf.Sin(2f * Mathf.PI * frequency * time) * envelope * 0.6f;
                }
            }

            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
