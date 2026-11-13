using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    /// <summary>
    /// Draws what the user actually wrote, straight from the recorder's normalized paper
    /// trajectory. Purely visual feedback; the evaluator never looks at this.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InkRenderer : MonoBehaviour
    {
        [SerializeField] PaperSurface paper;
        [SerializeField] StrokeRecorder recorder;
        [SerializeField] TeachingController controller;

        [SerializeField] float inkLiftMeters = 0.0016f;
        [Tooltip("Ink width in metres, scaled by the paper's shorter side relative to A4.")]
        [SerializeField] float inkWidthMeters = 0.0035f;
        [SerializeField] Color writingColor = new Color(0.1f, 0.1f, 0.12f, 1f);
        [SerializeField] Color passColor = new Color(0.20f, 0.80f, 0.35f, 1f);
        [SerializeField] Color failColor = new Color(1f, 0.35f, 0.30f, 1f);

        LineRenderer line;
        Material material;

        void OnEnable()
        {
            EnsureLine();
            if (recorder != null)
            {
                recorder.StrokeBegan += OnStrokeBegan;
                recorder.PointAdded += OnPointAdded;
                recorder.StrokeCompleted += OnStrokeCompleted;
                recorder.Cleared += OnCleared;
            }
            if (controller != null) controller.Changed += OnTeachingChanged;
        }

        void OnDisable()
        {
            if (recorder != null)
            {
                recorder.StrokeBegan -= OnStrokeBegan;
                recorder.PointAdded -= OnPointAdded;
                recorder.StrokeCompleted -= OnStrokeCompleted;
                recorder.Cleared -= OnCleared;
            }
            if (controller != null) controller.Changed -= OnTeachingChanged;

            if (line != null) Destroy(line.gameObject);
            if (material != null) Destroy(material);
            line = null;
            material = null;
        }

        void EnsureLine()
        {
            if (line != null || paper == null) return;

            var shader = Resources.Load<Shader>("PaperDepthLine") ??
                             Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            material = new Material(shader) { hideFlags = HideFlags.DontSave };

            var go = new GameObject("Ink (generated)") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(paper.transform, false);
            line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.material = material;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            ApplyWidth();
            SetColor(writingColor);
        }

        void ApplyWidth()
        {
            if (line == null || paper == null) return;
            // Keep ink visually proportional to the sheet.
            float scale = Mathf.Min(paper.WidthMeters, paper.HeightMeters) / 0.21f;
            line.widthMultiplier = Mathf.Max(0.0004f, inkWidthMeters * scale);
        }

        void OnStrokeBegan()
        {
            EnsureLine();
            ApplyWidth();
            SetColor(writingColor);
            if (line != null) line.positionCount = 0;
        }

        void OnPointAdded(Vector2 normalized)
        {
            EnsureLine();
            if (line == null || paper == null) return;
            int index = line.positionCount;
            line.positionCount = index + 1;
            line.SetPosition(index, paper.NormalizedToLocal3(normalized, inkLiftMeters));
        }

        void OnStrokeCompleted(System.Collections.Generic.IReadOnlyList<Vector2> _) { }

        void OnCleared()
        {
            if (line != null) line.positionCount = 0;
        }

        void OnTeachingChanged(TeachingController c)
        {
            if (line == null || !c.LastResult.HasValue) return;
            SetColor(c.LastResult.Passed ? passColor : failColor);
        }

        void SetColor(Color color)
        {
            if (line == null) return;
            line.startColor = color;
            line.endColor = color;
        }
    }
}
