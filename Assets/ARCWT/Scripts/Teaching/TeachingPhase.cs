namespace ARCWT.Teaching
{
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
}
