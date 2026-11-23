using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// The teaching state machine: which character, which stroke, which phase, what happened
    /// on the last attempt.
    ///
    /// Knows about paper coordinates and character data. Knows nothing about mice, headsets,
    /// cameras, OVR or XR - stroke trajectories arrive through <see cref="SubmitStroke"/> in
    /// normalized paper coordinates, whatever produced them, and renderers read state back
    /// through <see cref="Changed"/>.
    ///
    /// Per stroke:  Watch -> Trace -> Write.
    ///   Watch  : input ignored, demo animates, auto-advances after WatchDuration.
    ///   Trace  : pass -> Write (same stroke).      fail -> stay in Trace.
    ///   Write  : pass -> stroke complete, next stroke starts at Watch.  fail -> stay in Write.
    ///   Passing Write on the last stroke -> Complete.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeachingController : MonoBehaviour
    {
        [SerializeField] CharacterPlacement placement;
        [SerializeField] StrokeRecorder recorder;

        [Tooltip("Glyph to teach at startup. Must exist in the character library.")]
        [SerializeField] string glyph = BuiltInCharacterLibrary.Yong;

        [SerializeField] StrokeTolerances tolerances = new StrokeTolerances();

        [Header("Phase timing (seconds)")]
        [Tooltip("How long the Watch demonstration runs before handing over to Trace.")]
        [SerializeField] float watchSecondsPerStroke = 1.6f;

        [Tooltip("How long the learner's ink stays on screen as pass/fail feedback.")]
        [SerializeField] float feedbackHoldSeconds = 0.6f;

        readonly ICharacterLibrary library = new BuiltInCharacterLibrary();
        readonly List<Vector2> lastAttemptPaper = new List<Vector2>();
        readonly List<Vector2> lastAttemptCharacter = new List<Vector2>();

        CharacterDefinition character;
        float phaseClock;
        float inkHoldTimer;

        public CharacterPlacement Placement => placement;
        public StrokeRecorder Recorder => recorder;
        public ICharacterLibrary Library => library;
        public CharacterDefinition Character => character;
        public string Glyph => glyph;
        public StrokeTolerances Tolerances => tolerances;

        public int CurrentStrokeIndex { get; private set; }
        public TeachingPhase Phase { get; private set; } = TeachingPhase.Watch;
        public AttemptOutcome LastOutcome { get; private set; } = AttemptOutcome.None;
        public StrokeEvaluationResult LastResult { get; private set; }

        /// <summary>Attempts made since entering the current phase.</summary>
        public int AttemptsThisPhase { get; private set; }

        public int StrokeCount => character?.StrokeCount ?? 0;
        public bool IsComplete => Phase == TeachingPhase.Complete;

        /// <summary>
        /// Fidelity of whatever is currently feeding the recorder. Defaults to the proxy value
        /// when no source is attached: claiming real pen tracking must never be the fallback.
        /// </summary>
        public WritingInputFidelity InputFidelity =>
            recorder != null && recorder.Source != null
                ? recorder.Source.Fidelity
                : WritingInputFidelity.ProxyPointer;

        /// <summary>
        /// True when the active input measures the MX Ink tip rather than a controller ray.
        /// </summary>
        public bool HasPhysicalPenTracking =>
            InputFidelity == WritingInputFidelity.PhysicalPenTracking;

        /// <summary>Strokes already finished, i.e. drawn in the subdued completed style.</summary>
        public int CompletedStrokeCount =>
            Phase == TeachingPhase.Complete ? StrokeCount : CurrentStrokeIndex;

        public float WatchDuration => watchSecondsPerStroke;

        /// <summary>0..1 progress through the Watch demonstration, for the guide animation.</summary>
        public float WatchProgress01 => watchSecondsPerStroke <= 0f
            ? 1f
            : Mathf.Clamp01(phaseClock / watchSecondsPerStroke);

        public StrokeDefinition CurrentStroke =>
            character != null && CurrentStrokeIndex >= 0 && CurrentStrokeIndex < character.StrokeCount
                ? character.Strokes[CurrentStrokeIndex]
                : null;

        /// <summary>The attempt as recorded, in normalized paper coordinates.</summary>
        public IReadOnlyList<Vector2> LastAttemptPaper => lastAttemptPaper;

        /// <summary>The same attempt converted into character-box coordinates (what was evaluated).</summary>
        public IReadOnlyList<Vector2> LastAttemptCharacter => lastAttemptCharacter;

        /// <summary>Raised whenever visible state changes, so renderers and the HUD can refresh.</summary>
        public event Action<TeachingController> Changed;

        /// <summary>
        /// Raised exactly once per EVALUATED attempt, carrying the verdict together with the
        /// phase and stroke the attempt was made against.
        ///
        /// Listeners get the pre-transition context, so they never have to reconstruct "what was
        /// the learner actually doing" by diffing state after the state machine has already
        /// advanced. Attempts ignored during Watch/Complete do not raise this.
        /// </summary>
        public event Action<AttemptRecord> AttemptEvaluated;

        /// <summary>Raised once when the final stroke passes and the character is finished.</summary>
        public event Action<CharacterDefinition> CharacterCompleted;

        void Awake() => LoadCharacter(glyph);

        void OnEnable()
        {
            if (recorder != null) recorder.StrokeCompleted += OnStrokeCompleted;
        }

        void OnDisable()
        {
            if (recorder != null) recorder.StrokeCompleted -= OnStrokeCompleted;
        }

        void Update()
        {
            // Self-heal if Awake never ran. That happens in the editor with "Enter Play Mode
            // Options: Disable Scene Reload", which otherwise leaves the lesson with no
            // character loaded at all.
            if (character == null && !string.IsNullOrEmpty(glyph)) LoadCharacter(glyph);

            float dt = Time.deltaTime;
            phaseClock += dt;

            if (inkHoldTimer > 0f)
            {
                inkHoldTimer -= dt;
                if (inkHoldTimer <= 0f)
                {
                    ClearAttemptInk();
                    Changed?.Invoke(this);
                }
            }

            // Watch hands over to Trace on its own; no button press required.
            if (Phase == TeachingPhase.Watch && character != null &&
                phaseClock >= watchSecondsPerStroke)
                EnterTrace();
        }

        // ---- character selection -----------------------------------------------------------

        /// <summary>
        /// Load a character and restart the lesson from stroke 1 / Watch. Cancels any in-flight
        /// recording and clears temporary ink.
        /// </summary>
        public bool LoadCharacter(string newGlyph)
        {
            if (!library.TryGet(newGlyph, out var loaded))
            {
                Debug.LogError($"Character '{newGlyph}' is not in the character library.", this);
                return false;
            }

            glyph = newGlyph;
            character = loaded;
            CurrentStrokeIndex = 0;
            inkHoldTimer = 0f;
            ClearAttemptInk(cancelRecording: true);
            ClearFeedback();
            EnterWatch();
            return true;
        }

        /// <summary>Zero-based selection for the 1-5 development keys.</summary>
        public bool SelectCharacterAt(int index) =>
            library.TryGetAt(index, out var found) && LoadCharacter(found.Glyph);

        public void RestartCharacter() => LoadCharacter(glyph);

        /// <summary>
        /// Optional ordered subset of the library that X/Y and "next character" step through,
        /// set by the guided lesson flow. Null steps through the whole library.
        /// </summary>
        public IReadOnlyList<string> Playlist { get; set; }

        /// <summary>
        /// Step to the previous/next character, wrapping around the playlist (or the library when
        /// no playlist is set). Returns false when nothing could be loaded.
        /// </summary>
        public bool StepCharacter(int direction)
        {
            IReadOnlyList<string> order = Playlist != null && Playlist.Count > 0 ? Playlist : library.Glyphs;
            int count = order.Count;
            if (count == 0) return false;

            int current = 0;
            for (int i = 0; i < count; i++)
                if (order[i] == glyph) { current = i; break; }

            int next = ((current + direction) % count + count) % count;
            return LoadCharacter(order[next]);
        }

        // ---- explicit phase transitions ----------------------------------------------------

        // Phase entry deliberately does NOT clear LastResult / LastOutcome: the attempt that
        // triggered the transition is the feedback the learner just earned, so it stays
        // readable until the next attempt, an explicit retry, or a character change.
        void EnterWatch()
        {
            Phase = TeachingPhase.Watch;
            phaseClock = 0f;
            AttemptsThisPhase = 0;
            Changed?.Invoke(this);
        }

        void EnterTrace()
        {
            Phase = TeachingPhase.Trace;
            phaseClock = 0f;
            AttemptsThisPhase = 0;
            if (inkHoldTimer <= 0f) ClearAttemptInk();
            Changed?.Invoke(this);
        }

        void EnterWrite()
        {
            Phase = TeachingPhase.Write;
            phaseClock = 0f;
            AttemptsThisPhase = 0;
            // LastResult/LastOutcome are kept so the Trace success stays visible briefly.
            Changed?.Invoke(this);
        }

        /// <summary>The current stroke passed Write: keep it, then move on.</summary>
        void CompleteStroke()
        {
            if (character == null) return;

            if (CurrentStrokeIndex + 1 >= character.StrokeCount)
            {
                CompleteCharacter();
                return;
            }

            CurrentStrokeIndex++;
            EnterWatch();
        }

        void CompleteCharacter()
        {
            Phase = TeachingPhase.Complete;
            phaseClock = 0f;
            AttemptsThisPhase = 0;
            Changed?.Invoke(this);
            CharacterCompleted?.Invoke(character);
        }

        // ---- attempts ----------------------------------------------------------------------

        void OnStrokeCompleted(IReadOnlyList<Vector2> paperNormalizedPoints) =>
            SubmitStroke(paperNormalizedPoints);

        /// <summary>
        /// Evaluate one completed attempt. Input is in normalized paper coordinates; it is
        /// converted into character-box space so tolerances stay uniform regardless of the
        /// paper's aspect ratio.
        ///
        /// Attempts made during Watch or after Complete are ignored, not evaluated.
        /// </summary>
        public StrokeEvaluationResult SubmitStroke(IReadOnlyList<Vector2> paperNormalizedPoints)
        {
            if (character == null) return LastResult;
            if (Phase != TeachingPhase.Trace && Phase != TeachingPhase.Write)
            {
                // Watch / Complete: drawing must not affect evaluation or progression.
                ClearAttemptInk();
                return LastResult;
            }

            var stroke = CurrentStroke;
            if (stroke == null) return LastResult;

            lastAttemptPaper.Clear();
            lastAttemptCharacter.Clear();

            if (paperNormalizedPoints != null)
            {
                lastAttemptPaper.AddRange(paperNormalizedPoints);
                if (placement != null)
                    foreach (var p in paperNormalizedPoints)
                        lastAttemptCharacter.Add(placement.PaperToCharacter(p));
                else
                    lastAttemptCharacter.AddRange(paperNormalizedPoints);
            }

            // Hold the verdict in a local: the transitions below may reset published state,
            // and the caller must always get the result of the attempt it just submitted.
            var result = StrokeEvaluator.Evaluate(stroke.Points, lastAttemptCharacter, tolerances);
            LastResult = result;
            AttemptsThisPhase++;
            inkHoldTimer = feedbackHoldSeconds;

            // Captured before the transitions below move the state machine on, so listeners see
            // the attempt as it was made rather than where it landed.
            var record = new AttemptRecord(result, Phase, CurrentStrokeIndex, StrokeCount, glyph,
                                           InputFidelity);

            LastOutcome = result.Passed ? AttemptOutcome.Passed : AttemptOutcome.Failed;

            // Raised BEFORE the transition, so the events arrive in the order they happened:
            // the verdict for this stroke, and only then any character-completion that the
            // verdict caused. Listeners never need the controller's live state here because the
            // record already carries the attempt's full context.
            AttemptEvaluated?.Invoke(record);

            if (result.Passed)
            {
                if (Phase == TeachingPhase.Trace) EnterWrite();
                else CompleteStroke();
            }
            else Changed?.Invoke(this);

            return result;
        }

        // ---- development controls ----------------------------------------------------------

        /// <summary>Retry the current phase; after completion, restart the same character.</summary>
        public void RetryPhase()
        {
            if (character == null) return;
            inkHoldTimer = 0f;
            ClearAttemptInk(cancelRecording: true);
            ClearFeedback();

            switch (Phase)
            {
                case TeachingPhase.Watch: EnterWatch(); break;
                case TeachingPhase.Trace: EnterTrace(); break;
                case TeachingPhase.Write: EnterWrite(); break;
                case TeachingPhase.Complete: RestartCharacter(); break;
                default: Changed?.Invoke(this); break;
            }
        }

        /// <summary>
        /// Replay the demonstration for the stroke the learner is on, from whatever phase they
        /// are in, then continue Watch -> Trace -> Write as usual.
        ///
        /// Distinct from <see cref="RetryPhase"/>: retry repeats the learner's turn, replay
        /// repeats the teacher's. After completion, replay starts again from the first stroke.
        /// </summary>
        public void ReplayGuidance()
        {
            if (character == null) return;
            if (IsComplete)
            {
                RestartCharacter();
                return;
            }
            inkHoldTimer = 0f;
            ClearAttemptInk(cancelRecording: true);
            ClearFeedback();
            EnterWatch();
        }

        /// <summary>Development skip: Watch -> Trace -> Write -> stroke complete.</summary>
        public void SkipPhase()
        {
            if (character == null) return;
            inkHoldTimer = 0f;
            ClearAttemptInk(cancelRecording: true);

            switch (Phase)
            {
                case TeachingPhase.Watch: EnterTrace(); break;
                case TeachingPhase.Trace: EnterWrite(); break;
                case TeachingPhase.Write: CompleteStroke(); break;
            }
        }

        /// <summary>Forget the previous verdict (new character, or an explicit retry).</summary>
        void ClearFeedback()
        {
            LastResult = default;
            LastOutcome = AttemptOutcome.None;
        }

        void ClearAttemptInk(bool cancelRecording = false)
        {
            lastAttemptPaper.Clear();
            lastAttemptCharacter.Clear();
            // Timed feedback expiry preserves live ink; explicit lesson controls cancel it.
            if (recorder != null && (cancelRecording || !recorder.IsRecording)) recorder.Clear();
        }
    }
}
