using System.Collections.Generic;
using System.Text;

namespace ARCWT.Teaching
{
    /// <summary>Visual tone of a coach message, mapped to a colour by the UI.</summary>
    public enum CoachTone
    {
        Neutral,
        Watch,
        Trace,
        Write,
        Success,
        Retry,
        Celebrate,
        Warning
    }

    /// <summary>A short learner-facing message: a headline and one actionable line.</summary>
    public readonly struct CoachLine
    {
        public CoachLine(string headline, string detail, CoachTone tone)
        {
            Headline = headline;
            Detail = detail;
            Tone = tone;
        }

        public string Headline { get; }
        public string Detail { get; }
        public CoachTone Tone { get; }

        public override string ToString() => string.IsNullOrEmpty(Detail) ? Headline : $"{Headline} - {Detail}";
    }

    /// <summary>
    /// All learner-facing wording for the practice loop, in one testable place.
    ///
    /// Feedback names ONE thing to change, using the colours the guide actually draws
    /// (green start dot, red end dot, blue line, arrow), instead of reporting evaluator metrics.
    /// The metrics stay available in the diagnostics view and the lab log.
    /// </summary>
    public static class CoachScript
    {
        static readonly string[] Praise =
        {
            "Nice stroke!", "Beautiful!", "Spot on!", "Great control!", "Lovely line!", "You've got it!"
        };

        /// <summary>What the learner should do right now, for the current phase.</summary>
        public static CoachLine Instruction(TeachingPhase phase, bool penInput)
        {
            string tool = penInput ? "pen" : "trigger";
            switch (phase)
            {
                case TeachingPhase.Watch:
                    return new CoachLine("Watch", "See where the stroke starts and which way it goes.", CoachTone.Watch);
                case TeachingPhase.Trace:
                    return new CoachLine("Trace",
                        penInput ? "Draw over the blue line, from the green dot to the red dot."
                                 : "Hold the trigger and trace the blue line, green dot to red dot.",
                        CoachTone.Trace);
                case TeachingPhase.Write:
                    return new CoachLine("Write",
                        $"Now from memory! Only a faint guide is left. Use the {tool}.", CoachTone.Write);
                default:
                    return new CoachLine("Done!", "Every stroke is finished.", CoachTone.Celebrate);
            }
        }

        /// <summary>Friendly verdict for one evaluated attempt.</summary>
        public static CoachLine Verdict(StrokeEvaluationResult result, TeachingPhase phase, int strokeIndex,
            int attemptsThisPhase = 1)
        {
            if (!result.HasValue) return new CoachLine(string.Empty, string.Empty, CoachTone.Neutral);

            if (result.Passed)
            {
                string praise = Praise[((strokeIndex * 2) + (phase == TeachingPhase.Write ? 1 : 0)) % Praise.Length];
                string next = phase == TeachingPhase.Trace ? "Now try it with less help." : "On to the next stroke.";
                return new CoachLine(praise, next, CoachTone.Success);
            }

            string headline = attemptsThisPhase >= 3 ? "Keep going!" : "Almost!";
            return new CoachLine(headline, Tip(result, phase, attemptsThisPhase), CoachTone.Retry);
        }

        /// <summary>One concrete correction for a rejected attempt.</summary>
        public static string Tip(StrokeEvaluationResult result, TeachingPhase phase, int attemptsThisPhase = 1)
        {
            string tip;
            switch (result.Issue)
            {
                case StrokeIssue.TooFewPoints:
                    tip = "Too quick: press down and draw the whole stroke in one go."; break;
                case StrokeIssue.StartTooFar:
                    tip = "Start on the green dot."; break;
                case StrokeIssue.EndTooFar:
                    tip = "Finish on the red dot."; break;
                case StrokeIssue.WrongDirection:
                    tip = "Other way round: follow the arrow from green to red."; break;
                case StrokeIssue.PathOffTarget:
                case StrokeIssue.PathDeviates:
                    tip = phase == TeachingPhase.Write
                        ? "Close! Keep the shape you traced."
                        : "Stay closer to the blue line."; break;
                case StrokeIssue.TooShort:
                    tip = "A little short: keep going until the red dot."; break;
                case StrokeIssue.TooLong:
                    tip = "A little long: lift at the red dot."; break;
                default:
                    tip = "Try once more, slowly."; break;
            }
            // After several misses, offer the way out instead of letting frustration build.
            if (attemptsThisPhase >= 3) tip += " Need help? Replay the demo.";
            return tip;
        }

        static readonly Dictionary<string, string> StrokeEnglish = new Dictionary<string, string>
        {
            { "横", "horizontal" }, { "竖", "vertical" }, { "撇", "left-falling" }, { "捺", "right-falling" },
            { "点", "dot" }, { "折", "turn" }, { "钩", "hook" }, { "弯", "bend" }, { "提", "rise" }
        };

        /// <summary>
        /// "竖折 (shù zhé)" -> "shù zhé · vertical-turn". Pinyin and English stay readable even if
        /// the headset font cannot render the hanzi part of the name.
        /// </summary>
        public static string DescribeStroke(StrokeDefinition stroke)
        {
            if (stroke == null || string.IsNullOrEmpty(stroke.Name)) return string.Empty;
            string name = stroke.Name;
            int open = name.IndexOf('(');
            int close = name.IndexOf(')');
            string hanzi = (open > 0 ? name.Substring(0, open) : name).Trim();
            string pinyin = open >= 0 && close > open ? name.Substring(open + 1, close - open - 1).Trim() : string.Empty;

            var english = new StringBuilder();
            foreach (char c in hanzi)
            {
                if (!StrokeEnglish.TryGetValue(c.ToString(), out var word)) continue;
                if (english.Length > 0) english.Append('-');
                english.Append(word);
            }

            if (pinyin.Length == 0) return english.ToString();
            return english.Length == 0 ? pinyin : $"{pinyin} · {english}";
        }

        /// <summary>
        /// Stars for a finished character: 3 with no misses, 2 with at most one miss per stroke,
        /// otherwise 1. Finishing always earns at least one star.
        /// </summary>
        public static int Stars(int strokeCount, int misses)
        {
            if (misses <= 0) return 3;
            if (misses <= System.Math.Max(1, strokeCount)) return 2;
            return 1;
        }

        public static string StarHeadline(int stars) => stars >= 3 ? "Perfect!" : stars == 2 ? "Great job!" : "You did it!";
    }

    /// <summary>
    /// Counts the attempts on the current character so the celebration can award stars.
    /// Pure bookkeeping: feed it every <see cref="AttemptRecord"/> and reset on character change.
    /// </summary>
    public sealed class PracticeScore
    {
        public string Glyph { get; private set; }
        public int Passes { get; private set; }
        public int Misses { get; private set; }
        public int Streak { get; private set; }
        public int BestStreak { get; private set; }

        public void Reset(string glyph)
        {
            Glyph = glyph;
            Passes = Misses = Streak = 0;
        }

        public void Record(AttemptRecord record)
        {
            if (record.Glyph != Glyph) Reset(record.Glyph);
            if (record.Passed)
            {
                Passes++;
                Streak++;
                if (Streak > BestStreak) BestStreak = Streak;
            }
            else
            {
                Misses++;
                Streak = 0;
            }
        }

        public int StarsFor(int strokeCount) => CoachScript.Stars(strokeCount, Misses);
    }
}
