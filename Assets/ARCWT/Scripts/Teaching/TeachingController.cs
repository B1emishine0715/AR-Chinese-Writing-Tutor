using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    public enum TeachingState
    {
        Idle,
        AwaitingStroke,
        StrokePassed,
        StrokeFailed,
        CharacterComplete
    }

    /// <summary>
    /// The teaching state machine: which character, which stroke, what happened last.
    ///
    /// Knows about paper coordinates and character data. Knows nothing about mice, headsets,
    /// cameras, OVR or XR - stroke trajectories arrive through <see cref="SubmitStroke"/> in
    /// normalized paper coordinates, whatever produced them.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeachingController : MonoBehaviour
    {
        [SerializeField] CharacterPlacement placement;
        [SerializeField] StrokeRecorder recorder;

        [Tooltip("Glyph to teach. Only 永 exists in the built-in library for this milestone.")]
        [SerializeField] string glyph = BuiltInCharacterLibrary.Yong;

        [SerializeField] StrokeTolerances tolerances = new StrokeTolerances();

        [Tooltip("Advance to the next stroke automatically once one passes.")]
        [SerializeField] bool autoAdvanceOnPass = true;

        readonly ICharacterLibrary library = new BuiltInCharacterLibrary();

        CharacterDefinition character;
        readonly List<Vector2> lastAttemptPaper = new List<Vector2>();
        readonly List<Vector2> lastAttemptCharacter = new List<Vector2>();

        public CharacterPlacement Placement => placement;
        public StrokeRecorder Recorder => recorder;
        public CharacterDefinition Character => character;
        public string Glyph => glyph;
        public int CurrentStrokeIndex { get; private set; }
        public TeachingState State { get; private set; } = TeachingState.Idle;
        public StrokeEvaluationResult LastResult { get; private set; }
        public StrokeTolerances Tolerances => tolerances;

        public int StrokeCount => character?.StrokeCount ?? 0;
        public bool IsComplete => State == TeachingState.CharacterComplete;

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

        void Awake()
        {
            LoadCharacter(glyph);
        }

        void OnEnable()
        {
            if (recorder != null) recorder.StrokeCompleted += OnStrokeCompleted;
        }

        void OnDisable()
        {
            if (recorder != null) recorder.StrokeCompleted -= OnStrokeCompleted;
        }

        public bool LoadCharacter(string newGlyph)
        {
            if (!library.TryGet(newGlyph, out var loaded))
            {
                Debug.LogError($"Character '{newGlyph}' is not in the built-in library.", this);
                character = null;
                State = TeachingState.Idle;
                Changed?.Invoke(this);
                return false;
            }

            glyph = newGlyph;
            character = loaded;
            CurrentStrokeIndex = 0;
            LastResult = default;
            lastAttemptPaper.Clear();
            lastAttemptCharacter.Clear();
            State = TeachingState.AwaitingStroke;
            recorder?.Clear();
            Changed?.Invoke(this);
            return true;
        }

        void OnStrokeCompleted(IReadOnlyList<Vector2> paperNormalizedPoints) =>
            SubmitStroke(paperNormalizedPoints);

        /// <summary>
        /// Evaluate one completed attempt. Input is in normalized paper coordinates; it is
        /// converted into character-box space so tolerances stay uniform regardless of the
        /// paper's aspect ratio.
        /// </summary>
        public StrokeEvaluationResult SubmitStroke(IReadOnlyList<Vector2> paperNormalizedPoints)
        {
            if (character == null || State == TeachingState.CharacterComplete)
                return LastResult;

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

            LastResult = StrokeEvaluator.Evaluate(stroke.Points, lastAttemptCharacter, tolerances);

            if (LastResult.Passed)
            {
                State = TeachingState.StrokePassed;
                if (autoAdvanceOnPass) AdvanceStroke();
                else Changed?.Invoke(this);
            }
            else
            {
                State = TeachingState.StrokeFailed;
                Changed?.Invoke(this);
            }

            return LastResult;
        }

        public void AdvanceStroke()
        {
            if (character == null) return;
            if (CurrentStrokeIndex + 1 >= character.StrokeCount)
            {
                CurrentStrokeIndex = character.StrokeCount - 1;
                State = TeachingState.CharacterComplete;
            }
            else
            {
                CurrentStrokeIndex++;
                State = TeachingState.AwaitingStroke;
            }
            recorder?.Clear();
            Changed?.Invoke(this);
        }

        /// <summary>Clear the failed attempt and wait for the same stroke again.</summary>
        public void RetryStroke()
        {
            if (character == null) return;
            lastAttemptPaper.Clear();
            lastAttemptCharacter.Clear();
            LastResult = default;
            State = TeachingState.AwaitingStroke;
            recorder?.Clear();
            Changed?.Invoke(this);
        }

        public void RestartCharacter() => LoadCharacter(glyph);

        /// <summary>Development convenience: move on without passing.</summary>
        public void SkipStroke() => AdvanceStroke();
    }
}
