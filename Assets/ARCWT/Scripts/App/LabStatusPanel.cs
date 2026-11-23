using System.Text;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>Paper-side practice feedback, with an optional detailed lab view.</summary>
    [DisallowMultipleComponent]
    public sealed class LabStatusPanel : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] TeachingController controller;
        [SerializeField] PaperSurface paper;
        [SerializeField] WritingInputRouter router;

        [SerializeField] float panelWidthMeters = 0.16f;
        [SerializeField] float paperGapMeters = 0.025f;
        [SerializeField] bool showDiagnostics;

        float noticeUntil;
        string notice;

        public void ShowNotice(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 3f;
            Refresh();
        }

        public void ToggleDiagnostics()
        {
            showDiagnostics = !showDiagnostics;
            Refresh();
        }

        [Header("Behaviour")]
        [SerializeField] bool showInPcMode;
        [SerializeField] float refreshSeconds = 0.1f;

        const float CanvasWidthUnits = 700f;
        const float CanvasHeightUnits = 560f;

        Transform root;
        Text label;
        Font font;
        float nextRefresh;
        float verdictUntil;
        RectTransform panelRect;

        public bool IsVisible => root != null && root.gameObject.activeSelf;

        /// <summary>Last text pushed to the panel (for tests and diagnostics).</summary>
        public string CurrentText { get; private set; } = string.Empty;

        void OnEnable()
        {
            if (controller != null) controller.AttemptEvaluated += OnAttemptEvaluated;
        }

        void OnDisable()
        {
            if (controller != null) controller.AttemptEvaluated -= OnAttemptEvaluated;

            if (root != null)
            {
                if (Application.isPlaying) Destroy(root.gameObject);
                else DestroyImmediate(root.gameObject);
                root = null;
                label = null;
            }
        }

        /// <summary>
        /// One log line per evaluated attempt. The record carries the phase and stroke the
        /// attempt was made against, so this no longer has to infer them by diffing controller
        /// state after the state machine has already advanced.
        /// </summary>
        void OnAttemptEvaluated(AttemptRecord record)
        {
            verdictUntil = Time.unscaledTime + 3f;
            var r = record.Result;
            string context = $"{record.Glyph} stroke {record.StrokeNumber}/{record.StrokeCount} " +
                             $"{record.Phase.ToString().ToUpperInvariant()}";
            // The verdict is only ever as good as the input that produced it.
            string source = record.Fidelity == WritingInputFidelity.PhysicalPenTracking
                ? "pen" : "proxy";

            if (record.Passed)
                Debug.Log($"[ARCWT-LAB] evaluation PASS ({context}) via {source} " +
                          $"start={r.StartDistance:F3} end={r.EndDistance:F3} " +
                          $"mean={r.MeanPathDistance:F3} pts={r.PointCount}");
            else
                Debug.Log($"[ARCWT-LAB] evaluation RETRY ({context}) via {source} {r.FailureReason}");
        }

        void LateUpdate()
        {
            bool visible = showInPcMode || PcDevelopmentMode.Current != ExecutionMode.PcDevelopment;
            // The guided flow's coach card replaces the compact practice view; this panel then
            // only appears as the detailed diagnostics view, on the other side of the sheet.
            bool guided = LessonFlow.Active != null && LessonFlow.Active.Controller == controller && controller != null;
            if (guided && !showDiagnostics) visible = false;
            if (visible) EnsureBuilt();
            if (root != null && root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible || root == null) return;

            PlaceBesidePaper();

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + refreshSeconds;
                Refresh();
            }
        }

        /// <summary>Recompose the panel text immediately.</summary>
        public void Refresh()
        {
            CurrentText = showDiagnostics && string.IsNullOrEmpty(PaperCalibrationStatus.RegistrationDetail)
                ? Compose() : ComposePractice();
            if (label == null) return;
            bool large = showDiagnostics && string.IsNullOrEmpty(PaperCalibrationStatus.RegistrationDetail);
            bool needsInstruction = !PaperCalibrationStatus.Calibrated ||
                                    !string.IsNullOrEmpty(PaperCalibrationStatus.RegistrationDetail);
            panelRect.sizeDelta = new Vector2(CanvasWidthUnits,
                large ? CanvasHeightUnits : needsInstruction || CurrentText.Contains("RETRY:") ? 220f : 155f);
            float scale = (large ? 0.34f : panelWidthMeters) / CanvasWidthUnits;
            panelRect.localScale = Vector3.one * scale;
            label.fontSize = large ? 30 : 43;
            label.text = CurrentText;
        }

        string ComposePractice()
        {
            if (!string.IsNullOrEmpty(PaperCalibrationStatus.RegistrationDetail))
                return PaperCalibrationStatus.RegistrationDetail;
            if (!PaperCalibrationStatus.Calibrated)
                return PaperCalibrationStatus.Detail;
            if (Time.unscaledTime < noticeUntil) return notice;
            if (controller == null || controller.Character == null) return "Ready";

            string phase = $"{controller.Phase.ToString().ToUpperInvariant()}  {controller.CurrentStrokeIndex + 1}/{controller.StrokeCount}";
            if (Time.unscaledTime >= verdictUntil) return phase;
            if (controller.LastOutcome == AttemptOutcome.Passed) return phase + "\nPASS";
            if (controller.LastOutcome == AttemptOutcome.Failed) return phase + "\nRETRY: " + controller.LastResult.FailureReason;
            return phase;
        }

        string Compose()
        {
            var sb = new StringBuilder(320);

            sb.Append("ARCWT ").Append(Application.version).Append("   Mode: ")
              .Append(PcDevelopmentMode.Current).Append('\n');

            // Stated before anything else on the panel: an observer must not be able to watch a
            // PASS appear and conclude the system recognized a real pen stroke.
            sb.Append("Input: ")
              .Append(router != null ? router.InputModeLabel : "SIMULATED (controller ray) - not pen tracking")
              .Append('\n');

            sb.Append(PaperCalibrationStatus.DepthDetail ?? "Depth OFF").Append('\n');
            sb.Append(ControllerStatus.Summary).Append('\n');
            sb.Append("Press counts: ").Append(ControllerStatus.Buttons).Append('\n');

            sb.Append("Calibration: ")
              .Append(PaperCalibrationStatus.Calibrated ? "Ready" : PaperCalibrationStatus.Detail)
              .Append('\n');

            if (paper != null)
            {
                bool capturing = PaperCalibrationStatus.State != null &&
                                 PaperCalibrationStatus.State.StartsWith("Capture");
                sb.Append("Paper: ").Append(paper.WidthMeters.ToString("F3")).Append(" x ")
                  .Append(paper.HeightMeters.ToString("F3")).Append(" m")
                  .Append(PaperCalibrationStatus.Calibrated ? string.Empty
                          : capturing ? " (calibrating)" : " (not calibrated)")
                  .Append('\n');
            }

            if (controller != null && controller.Character != null)
            {
                var c = controller.Character;
                sb.Append("Character: ").Append(DescribeCharacter(c)).Append('\n');
                sb.Append("Stroke ").Append(controller.CurrentStrokeIndex + 1).Append('/')
                  .Append(controller.StrokeCount)
                  .Append("   Phase: ").Append(controller.Phase.ToString().ToUpperInvariant())
                  .Append('\n');

                sb.Append("Last: ");
                switch (controller.LastOutcome)
                {
                    case AttemptOutcome.Passed: sb.Append("PASS"); break;
                    case AttemptOutcome.Failed:
                        sb.Append("RETRY - ").Append(controller.LastResult.FailureReason); break;
                    default: sb.Append('-'); break;
                }
                sb.Append('\n');
            }
            else sb.Append("Character: (none)\n");

            if (ControllerStatus.PenActive)
                sb.Append("Pen: rear tap retry / hold 1s calibrate\nFront tap replay / hold 1s next character\nTip contact or middle squeeze to write");
            else sb.Append(controller != null && controller.IsComplete
                ? "A calibrate  B restart character\nX/Y character  Stick replay character"
                : "A calibrate  B retry  X/Y character\nTrigger write  Stick replay demo");
            return sb.ToString();
        }

        /// <summary>
        /// "永 (yǒng, forever)" when the font can draw the hanzi, otherwise a pinyin-led form
        /// that says so. Never emits a character the font would render as an empty box.
        /// </summary>
        string DescribeCharacter(CharacterDefinition c)
        {
            string pinyin = Renderable(c.Pinyin) ? c.Pinyin : Fold(c.Pinyin);
            return Renderable(c.Glyph)
                ? $"{c.Glyph} ({pinyin}, {c.Meaning})"
                : $"{pinyin} ({c.Meaning}) [hanzi not in headset font]";
        }

        /// <summary>True when every character in the text exists in the panel font.</summary>
        bool Renderable(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            var f = ResolveFont();
            if (f == null) return false;

            foreach (char ch in text)
            {
                if (char.IsWhiteSpace(ch)) continue;
                if (!f.HasCharacter(ch)) return false;
            }
            return true;
        }

        /// <summary>
        /// Strip diacritics so accented pinyin degrades to ASCII ("yǒng" -> "yong") instead of
        /// disappearing, on a font that lacks the combining forms.
        /// </summary>
        static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            try
            {
                var decomposed = text.Normalize(System.Text.NormalizationForm.FormD);
                var sb = new StringBuilder(decomposed.Length);
                foreach (char ch in decomposed)
                {
                    if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) !=
                        System.Globalization.UnicodeCategory.NonSpacingMark)
                        sb.Append(ch);
                }
                return sb.ToString();
            }
            catch (System.Exception)
            {
                // Normalization is not guaranteed on every scripting backend; the raw string is
                // still better than throwing inside a HUD refresh.
                return text;
            }
        }

        // ---- world-space canvas -----------------------------------------------------------

        void EnsureBuilt()
        {
            if (root != null) return;

            // Created with RectTransform up front: adding a Canvas/Graphic to a plain GameObject
            // swaps its Transform for a RectTransform and invalidates earlier references.
            var go = new GameObject("LabStatusPanel (generated)", typeof(RectTransform))
            {
                hideFlags = HideFlags.DontSave
            };
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            root = go.transform;

            panelRect = (RectTransform)go.transform;
            panelRect.pivot = new Vector2(1f, 0.5f);

            var background = new GameObject("Background", typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
            background.transform.SetParent(root, false);
            var image = background.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.62f);
            image.raycastTarget = false;
            Stretch((RectTransform)background.transform, 0f);

            var textGo = new GameObject("Text", typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
            textGo.transform.SetParent(root, false);
            label = textGo.AddComponent<Text>();
            label.font = ResolveFont();
            label.fontSize = 30;
            label.lineSpacing = 1.05f;
            label.color = Color.white;
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            Stretch((RectTransform)textGo.transform, 18f);

            Refresh();
        }

        Font ResolveFont()
        {
            if (font != null) return font;
            // Unity's built-in runtime font ships with every build; no asset import required.
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }

        static void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        void PlaceBesidePaper()
        {
            if (paper == null) return;
            if (root.parent != paper.transform) root.SetParent(paper.transform, false);
            bool guided = LessonFlow.Active != null && LessonFlow.Active.Controller == controller && controller != null;
            // Reader's right in paper-local x is -VisibleFaceLocalZ. Guided: opposite the coach card.
            float readerRight = -paper.VisibleFaceLocalZ;
            float side = guided ? readerRight * (LessonFlow.Active.RightHanded ? 1f : -1f) : -1f;
            root.localPosition = new Vector3(side * (paper.WidthMeters * 0.5f + paperGapMeters), 0f,
                paper.VisibleFaceLocalZ * 0.004f);
            root.localRotation = paper.VisibleFaceLocalZ < 0f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            bool leftPivot = (paper.VisibleFaceLocalZ < 0f) == (side < 0f);
            panelRect.pivot = new Vector2(leftPivot ? 1f : 0f, 0.5f);
        }
    }
}
