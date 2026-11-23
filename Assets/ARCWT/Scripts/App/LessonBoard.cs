using System;
using System.Collections.Generic;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>What the anchoring guide should show, assembled by <see cref="LessonFlow"/>.</summary>
    public struct AnchorView
    {
        public enum Stage { FindTip, Corners, Anchored, Checking, CheckDone }

        public Stage Mode;
        public CaptureMethod Method;
        public bool ControllerTipKnown;
        public int CornerIndex;
        public string Error;
        public Vector2 PaperSizeMeters;
        public PivotStatus Pivot;
        public RegistrationStatus Registration;
    }

    /// <summary>
    /// The floating board in front of the learner before any paper is involved:
    ///   Gallery  - "What would you like to write today?" picture cards
    ///   Anchor   - an illustrated, one-instruction-at-a-time guide to registering the sheet
    /// World-locked where it was summoned, never head-locked.
    /// </summary>
    public sealed class LessonBoard
    {
        public const float WidthUnits = 1200f;
        public const float HeightUnits = 980f;

        sealed class CardRefs
        {
            public LessonDefinition Lesson;
            public SpatialButton Button;
            public RectTransform Art;
            public Text Stars;
            public float Phase;
        }

        public RectTransform Root { get; private set; }

        public event Action<LessonDefinition> LessonChosen;
        public event Action<string> AnchorAction;

        readonly List<CardRefs> cards = new List<CardRefs>();
        readonly Image[] cornerDots = new Image[4];
        readonly Text[] cornerLabels = new Text[4];
        readonly Image[] stepDots = new Image[3];
        readonly Text[] stepLabels = new Text[3];

        RectTransform galleryView, anchorView, paperDiagram, progressFill, progressTrack;
        Text title, subtitle, anchorTitle, anchorHow, anchorProgress, anchorStatus;
        Image anchorStatusBg;
        SpatialButton primary, secondary, methodTip, methodRay, findTip, back;
        Text primaryLabel, secondaryLabel, methodTipLabel, methodRayLabel, findTipLabel;
        int pulseCorner = -1;
        float clock;

        public void Build()
        {
            if (Root != null) return;
            Root = Ui.Canvas("Lesson Board (generated)", WidthUnits, HeightUnits, 95);
            Ui.Card(Ui.Fill(Root, "Background"), UiPalette.WithAlpha(UiPalette.Paper, 0.97f), 1.6f);

            title = Ui.Text(Ui.Rect(Root, "Title", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(60f, -112f), new Vector2(-60f, -36f)), "", 48, UiPalette.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            subtitle = Ui.Text(Ui.Rect(Root, "Subtitle", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(62f, -160f), new Vector2(-60f, -110f)), "", 30, UiPalette.InkSoft);

            BuildStepper();
            BuildGallery();
            BuildAnchor();
        }

        public void Destroy()
        {
            if (Root != null) Ui.Destroy(Root.gameObject);
            Root = null;
            cards.Clear();
        }

        // ---- stepper ------------------------------------------------------------------------

        void BuildStepper()
        {
            string[] names = { "Choose a picture", "Anchor paper", "Learn" };
            var bar = Ui.Box(Root, "Stepper", new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(1000f, 60f));
            for (int i = 0; i < 3; i++)
            {
                float x = -340f + i * 340f;
                var dot = Ui.Box(bar, $"Step {i + 1}", new Vector2(0.5f, 0.5f), new Vector2(x - 110f, 0f), new Vector2(44f, 44f));
                stepDots[i] = Ui.Image(dot, UiPalette.Muted, UiSprites.Circle);
                Ui.Text(Ui.Fill(dot, "Number"), (i + 1).ToString(), 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                stepLabels[i] = Ui.Text(Ui.Box(bar, $"Step {i + 1} label", new Vector2(0.5f, 0.5f),
                    new Vector2(x + 30f, 0f), new Vector2(240f, 50f)), names[i], 28, UiPalette.InkSoft);
            }
        }

        void SetStep(int current)
        {
            for (int i = 0; i < 3; i++)
            {
                stepDots[i].color = i < current ? UiPalette.Jade : i == current ? UiPalette.Vermilion : UiPalette.Muted;
                stepLabels[i].color = i == current ? UiPalette.Ink : UiPalette.InkSoft;
                stepLabels[i].fontStyle = i == current ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        // ---- gallery ------------------------------------------------------------------------

        void BuildGallery()
        {
            galleryView = Ui.Rect(Root, "Gallery", Vector2.zero, Vector2.one, new Vector2(40f, 100f), new Vector2(-40f, -170f));
            var lessons = LessonCatalog.All;
            const float cw = 262f, ch = 224f, gap = 22f;
            for (int i = 0; i < 12; i++)
            {
                int col = i % 4, row = i / 4;
                var pos = new Vector2(-1.5f * (cw + gap) + col * (cw + gap), 1f * (ch + gap) - row * (ch + gap));
                if (i < lessons.Count) cards.Add(BuildCard(lessons[i], pos, new Vector2(cw, ch)));
                else BuildSurpriseCard(pos, new Vector2(cw, ch));
            }
        }

        CardRefs BuildCard(LessonDefinition lesson, Vector2 pos, Vector2 size)
        {
            var refs = new CardRefs { Lesson = lesson, Phase = cards.Count * 0.7f };
            var root = Ui.Box(galleryView, $"Card {lesson.Id}", new Vector2(0.5f, 0.5f), pos, size);
            var bg = Ui.Card(root, UiPalette.Card, 0.9f);
            var band = Ui.Rect(root, "Accent", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -12f), Vector2.zero);
            Ui.Panel(band, lesson.Accent, 0.4f);

            refs.Art = Ui.Box(root, "Picture", new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(124f, 124f));
            Ui.Raw(refs.Art, StrokeArt.Pictogram(lesson, 160));

            Ui.Text(Ui.Rect(root, "Title", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 44f), new Vector2(-10f, 84f)),
                lesson.Title, 30, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);

            Ui.Text(Ui.Rect(root, "Glyphs", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-70f, 44f)),
                GlyphLine(lesson), 26, UiPalette.InkSoft, TextAnchor.MiddleLeft);

            var starIcon = Ui.Box(root, "Star", new Vector2(1f, 0f), new Vector2(-60f, 26f), new Vector2(24f, 24f));
            Ui.Image(starIcon, UiPalette.Gold, UiSprites.Star);
            refs.Stars = Ui.Text(Ui.Box(root, "Stars", new Vector2(1f, 0f), new Vector2(-24f, 26f), new Vector2(56f, 30f)),
                "0", 24, UiPalette.InkSoft, TextAnchor.MiddleLeft);

            foreach (var c in lesson.Characters)
            {
                if (!c.IsChallenge) continue;
                Ui.Pill(root, "Challenge", new Vector2(1f, 1f), new Vector2(-62f, -34f), new Vector2(108f, 32f),
                    "+challenge", UiPalette.Amber, Color.white, 18, out _);
                break;
            }

            refs.Button = root.gameObject.AddComponent<SpatialButton>();
            refs.Button.Background = bg;
            refs.Button.Normal = UiPalette.Card;
            refs.Button.Hover = UiPalette.Hex(0xFFF1D6);
            refs.Button.HoverScale = 1.07f;
            refs.Button.OnClick = () => LessonChosen?.Invoke(lesson);
            return refs;
        }

        void BuildSurpriseCard(Vector2 pos, Vector2 size)
        {
            var root = Ui.Box(galleryView, "Card surprise", new Vector2(0.5f, 0.5f), pos, size);
            var bg = Ui.Card(root, UiPalette.Hex(0xFDF0E0), 0.9f);
            Ui.Text(Ui.Box(root, "Mark", new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(120f, 120f)),
                "?", 110, UiPalette.Vermilion, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Text(Ui.Rect(root, "Title", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 44f), new Vector2(-10f, 84f)),
                "Surprise me", 30, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Text(Ui.Rect(root, "Hint", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 8f), new Vector2(-10f, 44f)),
                "a random picture", 24, UiPalette.InkSoft, TextAnchor.MiddleCenter);
            var button = root.gameObject.AddComponent<SpatialButton>();
            button.Background = bg;
            button.Normal = UiPalette.Hex(0xFDF0E0);
            button.Hover = UiPalette.Hex(0xFFE2BF);
            button.HoverScale = 1.07f;
            button.OnClick = () =>
            {
                var all = LessonCatalog.All;
                LessonChosen?.Invoke(all[UnityEngine.Random.Range(0, all.Count)]);
            };
        }

        static string GlyphLine(LessonDefinition lesson)
        {
            var glyphs = new List<string>();
            bool hanzi = true;
            foreach (var c in lesson.Characters) hanzi &= TextSafety.CanRender(c.Glyph);
            var library = new BuiltInCharacterLibrary();
            foreach (var c in lesson.Characters)
            {
                string shown = c.Glyph;
                if (!hanzi && library.TryGet(c.Glyph, out var def)) shown = def.Pinyin;
                glyphs.Add(c.IsChallenge ? shown + "+" : shown);
            }
            return string.Join(hanzi ? "  " : " · ", glyphs);
        }

        public void ShowGallery(GuidedSession session, bool firstVisit)
        {
            Build();
            SetStep(0);
            Ui.Set(title, firstVisit ? "What would you like to write today?" : "Pick another picture");
            Ui.Set(subtitle, "Point and pull the trigger, or tap a card with the pen tip.");
            Ui.SetActive(galleryView, true);
            Ui.SetActive(anchorView, false);
            foreach (var card in cards)
            {
                int stars = session != null ? session.LessonStars(card.Lesson, out int max) : 0;
                Ui.Set(card.Stars, stars.ToString());
            }
        }

        // ---- anchoring guide ----------------------------------------------------------------

        void BuildAnchor()
        {
            anchorView = Ui.Rect(Root, "Anchor", Vector2.zero, Vector2.one, new Vector2(40f, 100f), new Vector2(-40f, -170f));

            // Left: an illustration of the sheet with the corner to touch next.
            paperDiagram = Ui.Box(anchorView, "Paper", new Vector2(0f, 0.5f), new Vector2(230f, 10f), new Vector2(300f, 420f));
            Ui.Card(paperDiagram, Color.white, 0.4f);
            Ui.Text(Ui.Box(paperDiagram, "Hint", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(240f, 80f)),
                "your paper", 26, UiPalette.Muted, TextAnchor.MiddleCenter, FontStyle.Italic);
            Vector2[] corners = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            for (int i = 0; i < 4; i++)
            {
                var dot = Ui.Box(paperDiagram, $"Corner {i + 1}", corners[i], Vector2.zero, new Vector2(56f, 56f));
                cornerDots[i] = Ui.Image(dot, UiPalette.Muted, UiSprites.Circle);
                cornerLabels[i] = Ui.Text(Ui.Fill(dot, "N"), (i + 1).ToString(), 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            }

            // Right: one instruction at a time.
            var right = Ui.Rect(anchorView, "Instructions", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(470f, 0f), Vector2.zero);
            anchorTitle = Ui.Text(Ui.Rect(right, "Do this", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -150f), new Vector2(-10f, -10f)),
                "", 48, UiPalette.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            anchorHow = Ui.Text(Ui.Rect(right, "How", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -290f), new Vector2(-10f, -160f)),
                "", 32, UiPalette.Ink, TextAnchor.UpperLeft);
            anchorProgress = Ui.Text(Ui.Rect(right, "Progress", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -340f), new Vector2(-10f, -296f)),
                "", 28, UiPalette.InkSoft, TextAnchor.MiddleLeft, FontStyle.Bold);

            progressTrack = Ui.Rect(right, "Bar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -364f), new Vector2(-40f, -348f));
            Ui.Panel(progressTrack, UiPalette.Line, 0.25f);
            progressFill = Ui.Rect(progressTrack, "Fill", Vector2.zero, new Vector2(0f, 1f));
            Ui.Panel(progressFill, UiPalette.Jade, 0.25f);

            var status = Ui.Rect(right, "Status", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -470f), new Vector2(-40f, -384f));
            anchorStatusBg = Ui.Panel(status, UiPalette.Jade, 0.6f);
            anchorStatus = Ui.Text(Ui.Fill(status, "Text", 14f), "", 28, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);

            primary = Ui.Button(right, "Primary", new Vector2(0f, 0f), new Vector2(170f, 60f), new Vector2(320f, 84f),
                "", UiPalette.Jade, Color.white, 32, () => AnchorAction?.Invoke("primary"), out primaryLabel);
            secondary = Ui.Button(right, "Secondary", new Vector2(0f, 0f), new Vector2(510f, 60f), new Vector2(320f, 84f),
                "", Color.white, UiPalette.Ink, 28, () => AnchorAction?.Invoke("secondary"), out secondaryLabel);

            methodTip = Ui.Button(anchorView, "Use controller tip", new Vector2(0f, 0f), new Vector2(150f, 20f), new Vector2(240f, 60f),
                "Controller tip", Color.white, UiPalette.Ink, 24, () => AnchorAction?.Invoke("method-tip"), out methodTipLabel);
            methodRay = Ui.Button(anchorView, "Use ray", new Vector2(0f, 0f), new Vector2(310f, 20f), new Vector2(140f, 60f),
                "Ray", Color.white, UiPalette.Ink, 24, () => AnchorAction?.Invoke("method-ray"), out methodRayLabel);
            findTip = Ui.Button(anchorView, "Find tip", new Vector2(0f, 0f), new Vector2(150f, 20f), new Vector2(240f, 60f),
                "Re-measure tip", Color.white, UiPalette.Ink, 22, () => AnchorAction?.Invoke("find-tip"), out findTipLabel);
            back = Ui.Button(anchorView, "Back", new Vector2(1f, 0f), new Vector2(-110f, 20f), new Vector2(200f, 60f),
                "All pictures", Color.white, UiPalette.InkSoft, 24, () => AnchorAction?.Invoke("back"), out _);
        }

        static readonly string[] CornerWords = { "TOP-LEFT", "TOP-RIGHT", "BOTTOM-LEFT", "BOTTOM-RIGHT" };

        public void ShowAnchor(AnchorView view, bool canGoBack)
        {
            Build();
            SetStep(1);
            Ui.SetActive(galleryView, false);
            Ui.SetActive(anchorView, true);
            Ui.SetActive(back, canGoBack);

            bool pen = view.Method == CaptureMethod.PenTip;
            bool controller = !pen;
            Ui.Set(title, "Anchor your paper");
            Ui.Set(subtitle, pen ? "Using the MX Ink pen tip" :
                view.Method == CaptureMethod.ControllerTip ? "Using the controller tip" : "Using the controller ray");

            // Decide everything first and toggle each element once: deactivating a button every
            // frame would reset its hover state and rebuild the canvas.
            bool showTip = false, showRay = false, showFind = false, showPrimary = false, showSecondary = false;
            float progress = -1f;
            string status = null;
            Color statusColor = UiPalette.Jade;
            pulseCorner = -1;

            switch (view.Mode)
            {
                case AnchorView.Stage.FindTip:
                    ShowCorners(-1, 0, false);
                    Ui.Set(anchorTitle, "First, find your controller tip");
                    Ui.Set(anchorHow, view.Pivot.Recording
                        ? "Keep the tip on the same spot and slowly tilt the controller in a circle."
                        : "Rest the bottom tip of the controller on one spot on the desk. Hold the trigger and slowly tilt it around for 3 seconds.");
                    Ui.Set(anchorProgress, view.Pivot.Recording ? $"Tilting... {view.Pivot.Samples} samples" : "Tip calibration");
                    progress = view.Pivot.Recording || view.Pivot.HasResult ? view.Pivot.Progress : 0f;
                    if (view.Pivot.HasResult)
                        status = view.Pivot.Message; statusColor = view.Pivot.Accepted ? UiPalette.Jade : UiPalette.Amber;
                    showRay = true;
                    Ui.Set(methodRayLabel, "Use ray");
                    methodRay.RectTransform.anchoredPosition = new Vector2(150f, 20f);
                    break;

                case AnchorView.Stage.Corners:
                {
                    int i = Mathf.Clamp(view.CornerIndex, 0, 2);
                    ShowCorners(i, i, false);
                    pulseCorner = i;
                    Ui.Set(anchorTitle, $"Touch the {CornerWords[i]} corner");
                    Ui.Set(anchorHow, pen ? "Hold the pen tip still on the corner until it buzzes, then lift."
                        : view.Method == CaptureMethod.ControllerTip
                            ? "Rest the controller tip exactly on the corner, then pull the trigger."
                            : "Aim the ray at the corner and pull the trigger.");
                    Ui.Set(anchorProgress, $"Corner {i + 1} of 3");
                    progress = i / 3f;
                    if (!string.IsNullOrEmpty(view.Error))
                        status = $"That didn't fit: {view.Error}. Let's start again from corner 1."; statusColor = UiPalette.Amber;
                    if (controller)
                    {
                        showTip = view.Method != CaptureMethod.ControllerTip;
                        showRay = view.Method != CaptureMethod.ControllerRay;
                        Ui.Set(methodTipLabel, view.ControllerTipKnown ? "Controller tip" : "Use controller tip");
                        Ui.Set(methodRayLabel, "Use ray");
                        if (view.Method == CaptureMethod.ControllerTip)
                        {
                            showFind = true;
                            findTip.RectTransform.anchoredPosition = new Vector2(150f, 20f);
                            methodRay.RectTransform.anchoredPosition = new Vector2(350f, 20f);
                        }
                        else
                        {
                            methodTip.RectTransform.anchoredPosition = new Vector2(150f, 20f);
                            methodRay.RectTransform.anchoredPosition = new Vector2(350f, 20f);
                        }
                    }
                    break;
                }

                case AnchorView.Stage.Anchored:
                    ShowCorners(3, 3, false);
                    Ui.Set(anchorTitle, "Paper anchored!");
                    Ui.Set(anchorHow, $"Your sheet measures {view.PaperSizeMeters.x * 100f:F1} x {view.PaperSizeMeters.y * 100f:F1} cm. " +
                                      "Keep it still from now on.");
                    Ui.Set(anchorProgress, "Want to know how well it lines up?");
                    progress = 1f;
                    showPrimary = true;
                    Ui.Set(primaryLabel, "Start learning");
                    showSecondary = true;
                    Ui.Set(secondaryLabel, "Check accuracy (mm)");
                    break;

                case AnchorView.Stage.Checking:
                {
                    int i = Mathf.Clamp(view.Registration.Corner, 0, 3);
                    ShowCorners(i, i, true);
                    pulseCorner = i;
                    Ui.Set(anchorTitle, $"Accuracy check: touch {CornerWords[i]}");
                    Ui.Set(anchorHow, pen ? "Touch the real corner with the pen tip and hold still."
                        : view.Method == CaptureMethod.ControllerTip
                            ? "Rest the controller tip on the real corner and pull the trigger."
                            : "Aim at the real corner and pull the trigger.");
                    Ui.Set(anchorProgress, $"{(view.Registration.FollowUp ? "5-minute check" : "Baseline")} - corner {i + 1} of 4");
                    progress = i / 4f;
                    showSecondary = true;
                    Ui.Set(secondaryLabel, "Cancel check");
                    break;
                }

                case AnchorView.Stage.CheckDone:
                {
                    ShowCorners(4, 4, true);
                    var r = view.Registration;
                    float max = r.FollowUpDone ? r.FollowUpMaxMm : r.BaselineMaxMm;
                    Ui.Set(anchorTitle, max <= 5f ? "Lined up nicely!" : max <= 10f ? "Close enough to practise" : "That's quite far off");
                    Ui.Set(anchorHow, CornerReport(r.LastPlanarMm) +
                        (r.FollowUpDone ? $"\nChange since baseline: up to {r.MaxDriftMm:F1} mm." :
                         "\nWe'll offer a re-check after five minutes of practice."));
                    Ui.Set(anchorProgress, $"Largest offset {max:F1} mm (target 5 mm)");
                    progress = 1f;
                    status = max <= 5f ? "Within the 5 mm target." : max <= 10f ? "Above the 5 mm target, still usable."
                        : "Consider anchoring again.";
                    statusColor = max <= 5f ? UiPalette.Jade : max <= 10f ? UiPalette.Amber : UiPalette.Vermilion;
                    showPrimary = true;
                    Ui.Set(primaryLabel, "Start learning");
                    showSecondary = max > 10f;
                    Ui.Set(secondaryLabel, "Anchor again");
                    break;
                }
            }

            Ui.SetActive(methodTip, showTip);
            Ui.SetActive(methodRay, showRay);
            Ui.SetActive(findTip, showFind);
            Ui.SetActive(primary, showPrimary);
            Ui.SetActive(secondary, showSecondary);
            SetProgress(progress);
            SetStatus(status, statusColor);
        }

        static string CornerReport(float[] mm)
        {
            if (mm == null || mm.Length < 4) return string.Empty;
            string[] names = { "TL", "TR", "BL", "BR" };
            var parts = new List<string>();
            for (int i = 0; i < 4; i++) if (mm[i] >= 0f) parts.Add($"{names[i]} {mm[i]:F1}");
            return "Offsets (mm): " + string.Join("   ", parts);
        }

        void ShowCorners(int current, int done, bool includeFourth)
        {
            for (int i = 0; i < 4; i++)
            {
                bool shown = i < 3 || includeFourth;
                Ui.SetActive(cornerDots[i], shown);
                if (!shown) continue;
                cornerDots[i].color = i < done ? UiPalette.Jade : i == current ? UiPalette.Vermilion : UiPalette.Muted;
                Ui.Set(cornerLabels[i], i < done ? "ok" : (i + 1).ToString());
                cornerDots[i].rectTransform.localScale = Vector3.one;
            }
        }

        void SetProgress(float value)
        {
            Ui.SetActive(progressTrack, value >= 0f);
            if (value < 0f) return;
            progressFill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
            progressFill.offsetMax = Vector2.zero;
        }

        void SetStatus(string text, Color color)
        {
            bool show = !string.IsNullOrEmpty(text);
            Ui.SetActive(anchorStatusBg, show);
            if (!show) return;
            anchorStatusBg.color = color;
            Ui.Set(anchorStatus, text);
        }

        /// <summary>Idle animation: gently bob the pictures, pulse the corner to touch.</summary>
        public void Tick(float dt)
        {
            if (Root == null) return;
            clock += dt;
            if (galleryView != null && galleryView.gameObject.activeSelf)
                foreach (var card in cards)
                {
                    float hover = card.Button != null ? card.Button.HoverAmount : 0f;
                    float bob = Mathf.Sin(clock * 2.2f + card.Phase) * (2f + hover * 6f);
                    card.Art.anchoredPosition = new Vector2(0f, -78f + bob);
                    card.Art.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(clock * 3.1f + card.Phase) * hover * 6f);
                }
            if (pulseCorner >= 0 && pulseCorner < 4 && cornerDots[pulseCorner] != null)
                cornerDots[pulseCorner].rectTransform.localScale = Vector3.one * (1f + 0.22f * (0.5f + 0.5f * Mathf.Sin(clock * 6f)));
        }
    }
}
