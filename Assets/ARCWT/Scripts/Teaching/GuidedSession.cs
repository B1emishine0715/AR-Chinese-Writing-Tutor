using System;
using System.Collections.Generic;

namespace ARCWT.Teaching
{
    /// <summary>The learner-facing steps of one session, in order.</summary>
    public enum GuidedStep
    {
        /// <summary>Browse the picture gallery and pick something to learn.</summary>
        ChooseLesson,

        /// <summary>Register the real sheet by touching its corners.</summary>
        AnchorPaper,

        /// <summary>Watch / Trace / Write on the anchored paper.</summary>
        Learn,

        /// <summary>A character is finished: stars, then next / again / lessons.</summary>
        Celebrate
    }

    /// <summary>
    /// The session-level state machine that sits above <see cref="TeachingController"/>:
    ///
    ///   ChooseLesson --pick--> AnchorPaper --anchored--> Learn --complete--> Celebrate
    ///        ^                     ^  (skipped when already anchored)            |
    ///        |                     +---- recalibrate during Learn ----------------+
    ///        +-------------------------- "All lessons" ----------------------------+
    ///
    /// Pure C#: it knows lessons, steps and stars, never UI, XR or MonoBehaviours, so the
    /// whole flow is testable without a headset.
    /// </summary>
    public sealed class GuidedSession
    {
        readonly Dictionary<string, int> bestStars = new Dictionary<string, int>();

        public GuidedStep Step { get; private set; } = GuidedStep.ChooseLesson;
        public LessonDefinition Lesson { get; private set; }
        public int CharacterIndex { get; private set; }
        public int LastStars { get; private set; }

        public LessonCharacter Character =>
            Lesson != null && CharacterIndex >= 0 && CharacterIndex < Lesson.Count
                ? Lesson.Characters[CharacterIndex]
                : null;

        public bool HasNextCharacter => Lesson != null && CharacterIndex + 1 < Lesson.Count;

        public LessonCharacter NextCharacter => HasNextCharacter ? Lesson.Characters[CharacterIndex + 1] : null;

        /// <summary>Raised after every step or character change.</summary>
        public event Action<GuidedSession> Changed;

        /// <summary>Best stars ever earned for a glyph this session (0 = not finished yet).</summary>
        public int BestStars(string glyph) =>
            glyph != null && bestStars.TryGetValue(glyph, out int s) ? s : 0;

        /// <summary>Stars earned across a lesson, and the maximum available.</summary>
        public int LessonStars(LessonDefinition lesson, out int max)
        {
            max = 0;
            if (lesson == null) return 0;
            int total = 0;
            foreach (var c in lesson.Characters)
            {
                max += 3;
                total += BestStars(c.Glyph);
            }
            return total;
        }

        /// <summary>Pick a lesson. Goes straight to Learn when the paper is already anchored.</summary>
        public void ChooseLesson(LessonDefinition lesson, bool paperReady, int startIndex = 0)
        {
            if (lesson == null || lesson.Count == 0) return;
            Lesson = lesson;
            CharacterIndex = Math.Max(0, Math.Min(startIndex, lesson.Count - 1));
            LastStars = 0;
            Step = paperReady ? GuidedStep.Learn : GuidedStep.AnchorPaper;
            Changed?.Invoke(this);
        }

        /// <summary>The paper was anchored (or re-anchored).</summary>
        public void PaperAnchored()
        {
            if (Step != GuidedStep.AnchorPaper) return;
            Step = Lesson != null ? GuidedStep.Learn : GuidedStep.ChooseLesson;
            Changed?.Invoke(this);
        }

        /// <summary>
        /// Calibration started from outside the guide (A button, pen activation, an accuracy
        /// check): show the anchoring guide. Allowed from any step; without a lesson, finishing
        /// the anchoring returns to the gallery.
        /// </summary>
        public void RecalibrationStarted()
        {
            if (Step == GuidedStep.AnchorPaper) return;
            Step = GuidedStep.AnchorPaper;
            Changed?.Invoke(this);
        }

        /// <summary>The current character was finished with <paramref name="stars"/> stars.</summary>
        public void CharacterCompleted(int stars)
        {
            if (Step != GuidedStep.Learn) return;
            LastStars = Math.Max(1, Math.Min(3, stars));
            var c = Character;
            if (c != null && LastStars > BestStars(c.Glyph)) bestStars[c.Glyph] = LastStars;
            Step = GuidedStep.Celebrate;
            Changed?.Invoke(this);
        }

        /// <summary>Move to the next character in the lesson. False at the end of the lesson.</summary>
        public bool AdvanceCharacter()
        {
            if (!HasNextCharacter) return false;
            CharacterIndex++;
            LastStars = 0;
            Step = GuidedStep.Learn;
            Changed?.Invoke(this);
            return true;
        }

        /// <summary>Jump to a character of the current lesson (X/Y or a chip on the picture card).</summary>
        public bool SelectCharacter(string glyph)
        {
            if (Lesson == null) return false;
            int index = Lesson.IndexOf(glyph);
            if (index < 0) return false;
            bool changed = index != CharacterIndex || Step == GuidedStep.Celebrate;
            CharacterIndex = index;
            if (Step == GuidedStep.Celebrate) Step = GuidedStep.Learn;
            if (changed) Changed?.Invoke(this);
            return true;
        }

        /// <summary>Practise the same character again.</summary>
        public void PracticeAgain()
        {
            if (Lesson == null) return;
            LastStars = 0;
            Step = GuidedStep.Learn;
            Changed?.Invoke(this);
        }

        /// <summary>Back to the gallery. Stars are kept.</summary>
        public void OpenGallery()
        {
            Step = GuidedStep.ChooseLesson;
            Changed?.Invoke(this);
        }
    }
}
