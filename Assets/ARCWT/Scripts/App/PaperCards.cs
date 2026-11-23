using System;
using System.Collections.Generic;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>
    /// Stands at the far edge of the paper like a copybook model propped up behind the sheet:
    /// the picture, the character it became, its sound, meaning and story. It fills in stroke by
    /// stroke as the learner writes, and turns into the celebration when the character is done.
    /// </summary>
    public sealed class PictureCard
    {
        public const float WidthUnits = 600f;
        public const float HeightUnits = 760f;

        public RectTransform Root { get; private set; }
        public event Action<string> Action;

        RectTransform lessonView, celebrateView, artBox, chipsRow;
        RawImage pictureArt, glyphArt;
        Text lessonTitle, lessonCount, pinyin, meaning, story, caption, challenge;
        Image lessonPill, challengeBg;
        readonly List<Image> chipBgs = new List<Image>();
        readonly List<Text> chipTexts = new List<Text>();
        readonly List<RectTransform> chips = new List<RectTransform>();

        readonly Image[] bigStars = new Image[3];
        Text celebrateTitle, celebrateLine, celebrateSub;
        SpatialButton nextButton, againButton, lessonsButton;
        Text nextLabel;

        float morphClock, celebrateClock;
        int starsEarned;
        string lessonId;

        public void Build()
        {
            if (Root != null) return;
            Root = Ui.Canvas("Picture Card (generated)", WidthUnits, HeightUnits, 92);
            Ui.Card(Ui.Fill(Root, "Background"), UiPalette.WithAlpha(UiPalette.Paper, 0.97f), 1.2f);

            lessonView = Ui.Fill(Root, "Lesson");
            var pill = Ui.Box(lessonView, "Lesson pill", new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(540f, 64f));
            lessonPill = Ui.Panel(pill, UiPalette.Jade, 0.7f);
            lessonTitle = Ui.Text(Ui.Fill(pill, "Title", 18f), "", 30, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            lessonCount = Ui.Text(Ui.Fill(pill, "Count", 18f), "", 28, Color.white, TextAnchor.MiddleRight, FontStyle.Bold);

            chipsRow = Ui.Box(lessonView, "Chips", new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(540f, 64f));

            artBox = Ui.Box(lessonView, "Art", new Vector2(0.5f, 1f), new Vector2(0f, -340f), new Vector2(330f, 330f));
            Ui.Panel(artBox, Color.white, 0.8f);
            pictureArt = Ui.Raw(Ui.Fill(artBox, "Picture", 14f));
            glyphArt = Ui.Raw(Ui.Fill(artBox, "Glyph", 14f));
            caption = Ui.Text(Ui.Box(lessonView, "Caption", new Vector2(0.5f, 1f), new Vector2(0f, -526f), new Vector2(520f, 36f)),
                "", 22, UiPalette.InkSoft, TextAnchor.MiddleCenter, FontStyle.Italic);

            pinyin = Ui.Text(Ui.Rect(lessonView, "Pinyin", new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(30f, 120f), new Vector2(0f, 200f)),
                "", 62, UiPalette.Ink, TextAnchor.MiddleRight, FontStyle.Bold);
            meaning = Ui.Text(Ui.Rect(lessonView, "Meaning", new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(24f, 120f), new Vector2(-30f, 200f)),
                "", 40, UiPalette.InkSoft, TextAnchor.MiddleLeft);
            story = Ui.Text(Ui.Rect(lessonView, "Story", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(36f, 18f), new Vector2(-36f, 120f)),
                "", 26, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Italic);

            var badge = Ui.Box(lessonView, "Challenge", new Vector2(1f, 1f), new Vector2(-90f, -196f), new Vector2(150f, 40f));
            challengeBg = Ui.Panel(badge, UiPalette.Amber, 0.6f);
            challenge = Ui.Text(Ui.Fill(badge, "Text"), "Challenge", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);

            BuildCelebration();
        }

        void BuildCelebration()
        {
            celebrateView = Ui.Fill(Root, "Celebrate");
            for (int i = 0; i < 3; i++)
            {
                var s = Ui.Box(celebrateView, $"Star {i + 1}", new Vector2(0.5f, 1f), new Vector2((i - 1) * 150f, i == 1 ? -120f : -140f),
                    new Vector2(i == 1 ? 140f : 116f, i == 1 ? 140f : 116f));
                bigStars[i] = Ui.Image(s, UiPalette.Gold, UiSprites.Star);
            }
            celebrateTitle = Ui.Text(Ui.Box(celebrateView, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -262f), new Vector2(560f, 80f)),
                "", 60, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            celebrateLine = Ui.Text(Ui.Box(celebrateView, "Line", new Vector2(0.5f, 1f), new Vector2(0f, -330f), new Vector2(560f, 56f)),
                "", 34, UiPalette.Ink, TextAnchor.MiddleCenter);
            celebrateSub = Ui.Text(Ui.Box(celebrateView, "Sub", new Vector2(0.5f, 1f), new Vector2(0f, -384f), new Vector2(560f, 50f)),
                "", 26, UiPalette.InkSoft, TextAnchor.MiddleCenter, FontStyle.Italic);

            nextButton = Ui.Button(celebrateView, "Next", new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(440f, 88f),
                "", UiPalette.Jade, Color.white, 34, () => Action?.Invoke("next"), out nextLabel);
            againButton = Ui.Button(celebrateView, "Again", new Vector2(0.5f, 0f), new Vector2(-115f, 136f), new Vector2(210f, 76f),
                "Again", Color.white, UiPalette.Ink, 28, () => Action?.Invoke("again"), out _);
            lessonsButton = Ui.Button(celebrateView, "Lessons", new Vector2(0.5f, 0f), new Vector2(115f, 136f), new Vector2(210f, 76f),
                "Pictures", Color.white, UiPalette.Ink, 28, () => Action?.Invoke("lessons"), out _);
            Ui.Text(Ui.Box(celebrateView, "Hint", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(560f, 40f)),
                "Point and pull the trigger, or tap with the pen", 22, UiPalette.InkSoft, TextAnchor.MiddleCenter);
        }

        public void Destroy()
        {
            if (Root != null) Ui.Destroy(Root.gameObject);
            Root = null;
            chips.Clear();
            chipBgs.Clear();
            chipTexts.Clear();
        }

        /// <summary>Show the lesson view for the current character.</summary>
        public void ShowLesson(GuidedSession session, CharacterDefinition character, int completedStrokes)
        {
            Build();
            Ui.SetActive(lessonView, true);
            Ui.SetActive(celebrateView, false);
            var lesson = session?.Lesson;
            if (lesson == null || character == null) return;

            if (lessonId != lesson.Id) RebuildChips(lesson);
            lessonId = lesson.Id;
            lessonPill.color = lesson.Accent;
            Ui.Set(lessonTitle, lesson.Title.ToUpperInvariant());
            Ui.Set(lessonCount, $"{session.CharacterIndex + 1} / {lesson.Count}");

            var library = new BuiltInCharacterLibrary();
            for (int i = 0; i < chips.Count; i++)
            {
                var c = lesson.Characters[i];
                bool current = i == session.CharacterIndex;
                int stars = session.BestStars(c.Glyph);
                chipBgs[i].color = current ? lesson.Accent : stars > 0 ? UiPalette.Jade : UiPalette.Line;
                chipTexts[i].color = current || stars > 0 ? Color.white : UiPalette.Ink;
                string label = c.Glyph;
                if (!TextSafety.CanRender(label) && library.TryGet(c.Glyph, out var def)) label = def.Pinyin;
                Ui.Set(chipTexts[i], stars > 0 ? $"{label} {new string('*', stars)}" : label);
            }

            pictureArt.texture = StrokeArt.Pictogram(lesson, 192);
            glyphArt.texture = StrokeArt.Glyph(character, completedStrokes, 192);
            Ui.Set(pinyin, character.Pinyin);
            Ui.Set(meaning, character.Meaning);
            var lc = session.Character;
            Ui.Set(story, lc != null ? lc.Story : string.Empty);
            Ui.SetActive(challengeBg, lc != null && lc.IsChallenge);
        }

        void RebuildChips(LessonDefinition lesson)
        {
            foreach (var chip in chips) Ui.Destroy(chip.gameObject);
            chips.Clear();
            chipBgs.Clear();
            chipTexts.Clear();
            float w = 150f, gap = 18f;
            float start = -(lesson.Count - 1) * (w + gap) * 0.5f;
            for (int i = 0; i < lesson.Count; i++)
            {
                var chip = Ui.Box(chipsRow, $"Chip {i + 1}", new Vector2(0.5f, 0.5f), new Vector2(start + i * (w + gap), 0f), new Vector2(w, 56f));
                chipBgs.Add(Ui.Panel(chip, UiPalette.Line, 0.6f));
                chipTexts.Add(Ui.Text(Ui.Fill(chip, "Text"), "", 32, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Bold));
                chips.Add(chip);
            }
        }

        /// <summary>Swap to the celebration: stars pop in one after another.</summary>
        public void ShowCelebration(GuidedSession session, CharacterDefinition character)
        {
            Build();
            Ui.SetActive(lessonView, false);
            Ui.SetActive(celebrateView, true);
            starsEarned = session != null ? session.LastStars : 1;
            celebrateClock = 0f;

            bool lessonDone = session == null || !session.HasNextCharacter;
            Ui.Set(celebrateTitle, lessonDone && session != null && session.Lesson != null && session.Lesson.Count > 1
                ? "Lesson complete!" : CoachScript.StarHeadline(starsEarned));
            Ui.Set(celebrateLine, character != null ? $"You wrote {character.Pinyin} - {character.Meaning}" : "");
            if (lessonDone && session?.Lesson != null)
            {
                int total = session.LessonStars(session.Lesson, out int max);
                Ui.Set(celebrateSub, $"{total} of {max} stars in {session.Lesson.Title}");
                Ui.Set(nextLabel, "Choose a new picture");
            }
            else
            {
                var next = session?.NextCharacter;
                var library = new BuiltInCharacterLibrary();
                string nextName = next != null && library.TryGet(next.Glyph, out var def) ? $"{def.Pinyin} ({def.Meaning})" : "next";
                Ui.Set(celebrateSub, next != null && next.IsChallenge ? "Up next is a challenge character!" : "Ready for the next one?");
                Ui.Set(nextLabel, $"Next: {nextName}");
            }
            for (int i = 0; i < 3; i++) bigStars[i].rectTransform.localScale = Vector3.zero;
        }

        public void Tick(float dt)
        {
            if (Root == null) return;
            if (lessonView != null && lessonView.gameObject.activeSelf)
            {
                // The picture slowly turns into the character and back: picture -> character.
                morphClock += dt;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(morphClock / 2.2f, 1.6f) - 0.3f);
                var pc = pictureArt.color; pc.a = 1f - t; pictureArt.color = pc;
                var gc = glyphArt.color; gc.a = Mathf.Max(0.12f, t); glyphArt.color = gc;
                Ui.Set(caption, t < 0.5f ? "the picture..." : "...became this character");
            }
            if (celebrateView != null && celebrateView.gameObject.activeSelf)
            {
                celebrateClock += dt;
                for (int i = 0; i < 3; i++)
                {
                    float local = (celebrateClock - 0.15f - i * 0.22f) / 0.35f;
                    float s = local <= 0f ? 0f : Ease.OutBack(local);
                    bool earned = i < starsEarned;
                    bigStars[i].rectTransform.localScale = Vector3.one * s;
                    bigStars[i].color = earned ? UiPalette.Gold : UiPalette.Muted;
                    bigStars[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, earned ? Mathf.Sin(celebrateClock * 2f + i) * 6f : 0f);
                }
            }
        }
    }

    /// <summary>
    /// The small world-locked panel beside the paper (professor's recommendation 4): only the
    /// phase, the stroke and the verdict, plus one line telling the learner what to do now.
    /// </summary>
    public sealed class CoachCard
    {
        public const float WidthUnits = 640f;
        public const float HeightUnits = 520f;

        public RectTransform Root { get; private set; }
        public event Action<string> Action;

        Text phaseLabel, strokeCount, strokeName, headline, detail, verdictHead, verdictDetail, hints;
        Image phasePill, verdictBg, watchFill;
        RectTransform verdict, watchBar, dotsRow;
        SpatialButton checkButton;
        Text checkLabel;
        readonly List<Image> dots = new List<Image>();
        float verdictUntil, verdictShownAt, clock;
        int currentDot = -1;

        public void Build()
        {
            if (Root != null) return;
            Root = Ui.Canvas("Coach Card (generated)", WidthUnits, HeightUnits, 93);
            Ui.Card(Ui.Fill(Root, "Background"), UiPalette.WithAlpha(UiPalette.Card, 0.97f), 1.2f);

            var pill = Ui.Box(Root, "Phase", new Vector2(0f, 1f), new Vector2(150f, -50f), new Vector2(240f, 66f));
            phasePill = Ui.Panel(pill, UiPalette.Sky, 0.7f);
            phaseLabel = Ui.Text(Ui.Fill(pill, "Label"), "WATCH", 36, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            strokeCount = Ui.Text(Ui.Rect(Root, "Stroke count", new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, -86f), new Vector2(-30f, -16f)),
                "", 32, UiPalette.InkSoft, TextAnchor.MiddleRight, FontStyle.Bold);

            watchBar = Ui.Box(Root, "Watch bar", new Vector2(0f, 1f), new Vector2(150f, -94f), new Vector2(240f, 10f));
            Ui.Panel(watchBar, UiPalette.Line, 0.2f);
            var fill = Ui.Rect(watchBar, "Fill", Vector2.zero, new Vector2(0f, 1f));
            watchFill = Ui.Panel(fill, UiPalette.Sky, 0.2f);

            dotsRow = Ui.Box(Root, "Stroke dots", new Vector2(0.5f, 1f), new Vector2(0f, -136f), new Vector2(580f, 34f));
            strokeName = Ui.Text(Ui.Rect(Root, "Stroke name", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -200f), new Vector2(-30f, -160f)),
                "", 28, UiPalette.InkSoft, TextAnchor.MiddleCenter, FontStyle.Italic);

            headline = Ui.Text(Ui.Rect(Root, "Headline", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -262f), new Vector2(-30f, -206f)),
                "", 42, UiPalette.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            detail = Ui.Text(Ui.Rect(Root, "Detail", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -370f), new Vector2(-30f, -262f)),
                "", 30, UiPalette.Ink, TextAnchor.UpperLeft);

            verdict = Ui.Rect(Root, "Verdict", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -376f), new Vector2(-18f, -206f));
            verdictBg = Ui.Panel(verdict, UiPalette.Jade, 0.8f);
            verdictHead = Ui.Text(Ui.Rect(verdict, "Head", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -70f), new Vector2(-22f, -10f)),
                "", 44, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            verdictDetail = Ui.Text(Ui.Rect(verdict, "Detail", Vector2.zero, Vector2.one, new Vector2(22f, 10f), new Vector2(-22f, -72f)),
                "", 30, Color.white, TextAnchor.UpperLeft);

            hints = Ui.Text(Ui.Rect(Root, "Hints", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(30f, 86f), new Vector2(-30f, 126f)),
                "", 22, UiPalette.InkSoft, TextAnchor.MiddleCenter);
            Ui.Button(Root, "Replay", new Vector2(1f, 0f), new Vector2(-206f, 48f), new Vector2(124f, 58f),
                "Replay", Color.white, UiPalette.Ink, 24, () => Action?.Invoke("replay"), out _);
            Ui.Button(Root, "Pictures", new Vector2(1f, 0f), new Vector2(-72f, 48f), new Vector2(124f, 58f),
                "Pictures", Color.white, UiPalette.Ink, 24, () => Action?.Invoke("lessons"), out _);
            checkButton = Ui.Button(Root, "Accuracy check", new Vector2(0f, 0f), new Vector2(150f, 48f), new Vector2(250f, 58f),
                "", UiPalette.Amber, Color.white, 22, () => Action?.Invoke("check"), out checkLabel);
            Ui.SetActive(checkButton, false);
            Ui.SetActive(verdict, false);
        }

        public void Destroy()
        {
            if (Root != null) Ui.Destroy(Root.gameObject);
            Root = null;
            dots.Clear();
        }

        void EnsureDots(int count)
        {
            if (dots.Count == count) return;
            foreach (var d in dots) Ui.Destroy(d.gameObject);
            dots.Clear();
            float spacing = Mathf.Min(46f, 560f / Mathf.Max(1, count));
            float start = -(count - 1) * spacing * 0.5f;
            for (int i = 0; i < count; i++)
            {
                var r = Ui.Box(dotsRow, $"Dot {i + 1}", new Vector2(0.5f, 0.5f), new Vector2(start + i * spacing, 0f), new Vector2(28f, 28f));
                dots.Add(Ui.Image(r, UiPalette.Line, UiSprites.Circle));
            }
        }

        /// <summary>Refresh from the teaching state. <paramref name="hintLine"/> lists hardware shortcuts.</summary>
        public void Show(TeachingController lesson, bool penInput, string hintLine, string checkPrompt)
        {
            Build();
            if (lesson == null || lesson.Character == null) return;
            var phase = lesson.Phase;
            var instruction = CoachScript.Instruction(phase, penInput);

            phasePill.color = UiPalette.ForPhase(phase);
            Ui.Set(phaseLabel, phase == TeachingPhase.Complete ? "DONE" : phase.ToString().ToUpperInvariant());
            Ui.Set(strokeCount, phase == TeachingPhase.Complete ? $"{lesson.StrokeCount} strokes"
                : $"Stroke {lesson.CurrentStrokeIndex + 1} of {lesson.StrokeCount}");
            Ui.SetActive(watchBar, phase == TeachingPhase.Watch);
            if (phase == TeachingPhase.Watch)
            {
                var r = watchFill.rectTransform;
                r.anchorMax = new Vector2(lesson.WatchProgress01, 1f);
                r.offsetMax = Vector2.zero;
            }

            EnsureDots(lesson.StrokeCount);
            currentDot = phase == TeachingPhase.Complete ? -1 : lesson.CurrentStrokeIndex;
            for (int i = 0; i < dots.Count; i++)
            {
                dots[i].color = i < lesson.CompletedStrokeCount ? UiPalette.Jade
                    : i == currentDot ? UiPalette.ForPhase(phase) : UiPalette.Line;
                if (i != currentDot) dots[i].rectTransform.localScale = Vector3.one;
            }

            Ui.Set(strokeName, phase == TeachingPhase.Complete ? string.Empty : CoachScript.DescribeStroke(lesson.CurrentStroke));
            Ui.Set(headline, instruction.Headline + (phase == TeachingPhase.Write && lesson.AttemptsThisPhase == 0 ? "!" : ""));
            Ui.Set(detail, instruction.Detail);
            Ui.Set(hints, hintLine);

            bool checkVisible = !string.IsNullOrEmpty(checkPrompt);
            Ui.SetActive(checkButton, checkVisible);
            if (checkVisible) Ui.Set(checkLabel, checkPrompt);
        }

        /// <summary>Show a verdict banner over the instruction for a few seconds.</summary>
        public void ShowVerdict(CoachLine line, float seconds = 2.6f)
        {
            Build();
            verdictBg.color = UiPalette.ForTone(line.Tone);
            Ui.Set(verdictHead, line.Headline);
            Ui.Set(verdictDetail, line.Detail);
            verdictShownAt = Time.unscaledTime;
            verdictUntil = Time.unscaledTime + seconds;
            Ui.SetActive(verdict, true);
        }

        public void ClearVerdict()
        {
            verdictUntil = 0f;
            if (verdict != null) Ui.SetActive(verdict, false);
        }

        public bool VerdictVisible => verdict != null && verdict.gameObject.activeSelf;

        public void Tick(float dt)
        {
            if (Root == null) return;
            clock += dt;
            if (currentDot >= 0 && currentDot < dots.Count)
                dots[currentDot].rectTransform.localScale = Vector3.one * (1.1f + 0.25f * (0.5f + 0.5f * Mathf.Sin(clock * 5f)));
            if (verdict.gameObject.activeSelf)
            {
                if (Time.unscaledTime >= verdictUntil) Ui.SetActive(verdict, false);
                else
                {
                    float age = Time.unscaledTime - verdictShownAt;
                    verdict.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Ease.OutBack(age / 0.25f));
                }
            }
        }
    }
}
