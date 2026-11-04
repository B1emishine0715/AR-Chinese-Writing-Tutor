using System.Text;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>
    /// Minimal in-headset status panel for hardware lab sessions, plus the [ARCWT-LAB] result log.
    ///
    /// The IMGUI DebugHud draws to the flat screen, which a Quest does not show inside the
    /// headset. This panel is a small world-space canvas that lazily follows the existing head
    /// anchor (no extra rig or camera). It is shown in every XR mode and hidden in PC
    /// development, where the flat HUD already covers it.
    ///
    /// Text uses UnityEngine.UI.Text with Unity's built-in font: TextMeshPro would need its
    /// Essential Resources imported into the project, and without them TMP renders nothing in a
    /// build. That font has no CJK coverage, so the hanzi is only shown when the font can
    /// actually draw it - see <see cref="Renderable"/>. Showing an empty box would be worse than
    /// showing the pinyin.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LabStatusPanel : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] TeachingController controller;
        [SerializeField] PaperSurface paper;
        [SerializeField] WritingInputRouter router;

        [Tooltip("Head anchor to follow, e.g. OVRCameraRig/TrackingSpace/CenterEyeAnchor. Falls back to Camera.main.")]
        [SerializeField] Transform headAnchor;

        [Header("Placement in head space (metres)")]
        [Tooltip("Up and to the left of the view centre, clear of a desk-height writing area.")]
        [SerializeField] Vector3 offset = new Vector3(-0.20f, 0.12f, 0.70f);
        [SerializeField] float panelWidthMeters = 0.34f;
        [SerializeField] float followSharpness = 5f;

        [Header("Behaviour")]
        [SerializeField] bool showInPcMode;
        [SerializeField] float refreshSeconds = 0.1f;

        const float CanvasWidthUnits = 700f;
        const float CanvasHeightUnits = 560f;

        Transform root;
        Text label;
        Font font;
        float nextRefresh;
        bool placed;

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
            if (visible) EnsureBuilt();
            if (root != null && root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible || root == null) return;

            Follow();

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + refreshSeconds;
                Refresh();
            }
        }

        /// <summary>Recompose the panel text immediately.</summary>
        public void Refresh()
        {
            CurrentText = Compose();
            if (label != null) label.text = CurrentText;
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

            sb.Append(controller != null && controller.IsComplete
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

            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(CanvasWidthUnits, CanvasHeightUnits);
            float scale = panelWidthMeters / CanvasWidthUnits;
            rect.localScale = new Vector3(scale, scale, scale);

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
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            Stretch((RectTransform)textGo.transform, 18f);

            placed = false;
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

        void Follow()
        {
            var head = headAnchor != null && headAnchor.gameObject.activeInHierarchy
                ? headAnchor
                : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return;   // no tracked head yet: keep the last pose, never throw

            var targetPosition = head.TransformPoint(offset);
            var toPanel = targetPosition - head.position;
            if (toPanel.sqrMagnitude < 1e-6f) return;
            var targetRotation = Quaternion.LookRotation(toPanel, head.up);

            if (!placed)
            {
                root.SetPositionAndRotation(targetPosition, targetRotation);
                placed = true;
                return;
            }

            // Lazy follow: comfortable to read, and stays put through small head motion.
            float t = 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime);
            root.SetPositionAndRotation(Vector3.Lerp(root.position, targetPosition, t),
                                        Quaternion.Slerp(root.rotation, targetRotation, t));
        }
    }
}
