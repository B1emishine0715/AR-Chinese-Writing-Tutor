namespace ARCWT.Teaching
{
    /// <summary>
    /// How truthfully the active input source measures what the learner physically wrote.
    ///
    /// This is a PRODUCT-LEVEL HONESTY CONTRACT, not a rendering detail. The controller-ray
    /// adapter is an instrumented proxy: it measures where a controller was pointed, which is
    /// not the same as measuring a pen tip on paper. Nothing in the system may present a proxy
    /// result as though a real pen stroke had been recognized.
    /// </summary>
    public enum WritingInputFidelity
    {
        /// <summary>
        /// Instrumented stand-in for the real thing (mouse on PC, controller ray in XR).
        /// Evaluation results are meaningful for testing the teaching logic only.
        /// </summary>
        ProxyPointer,

        /// <summary>
        /// A sensor that actually tracks the physical pen tip. No such implementation exists
        /// in this build; the value exists so the distinction is expressible and testable.
        /// </summary>
        PhysicalPenTracking
    }

    /// <summary>
    /// How the current stroke is being taught.
    ///
    /// Each stroke runs Watch -> Trace -> Write. Passing Write completes the stroke and the
    /// next one starts again at Watch; passing Write on the last stroke completes the
    /// character.
    /// </summary>
    public enum TeachingPhase
    {
        /// <summary>Demonstration. Input is ignored; the stroke animates start to end.</summary>
        Watch,

        /// <summary>Learner draws with the target stroke fully visible.</summary>
        Trace,

        /// <summary>Learner draws again with the target guide substantially reduced.</summary>
        Write,

        /// <summary>Every stroke has passed Write.</summary>
        Complete
    }

    /// <summary>Result of the most recent attempt within the current phase.</summary>
    public enum AttemptOutcome
    {
        None,
        Passed,
        Failed
    }

    /// <summary>
    /// One evaluated attempt, described in the context it was made in rather than the context
    /// the state machine moved on to.
    ///
    /// <see cref="Fidelity"/> travels with the verdict deliberately: a PASS produced by a proxy
    /// pointer means "the proxy trajectory matched", never "the learner's pen stroke was
    /// recognized", and consumers must be able to tell the difference without guessing.
    /// </summary>
    public readonly struct AttemptRecord
    {
        public AttemptRecord(StrokeEvaluationResult result, TeachingPhase phase, int strokeIndex,
            int strokeCount, string glyph, WritingInputFidelity fidelity)
        {
            Result = result;
            Phase = phase;
            StrokeIndex = strokeIndex;
            StrokeCount = strokeCount;
            Glyph = glyph;
            Fidelity = fidelity;
        }

        public StrokeEvaluationResult Result { get; }

        /// <summary>The phase the attempt was made in (before any resulting transition).</summary>
        public TeachingPhase Phase { get; }

        /// <summary>Zero-based stroke the attempt was made against.</summary>
        public int StrokeIndex { get; }

        public int StrokeCount { get; }
        public string Glyph { get; }

        /// <summary>How truthfully the input that produced this attempt measured the learner.</summary>
        public WritingInputFidelity Fidelity { get; }

        public bool Passed => Result.Passed;

        /// <summary>One-based stroke number, for anything a human reads.</summary>
        public int StrokeNumber => StrokeIndex + 1;
    }
}
