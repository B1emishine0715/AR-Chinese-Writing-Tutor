using System.Collections.Generic;
using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    /// <summary>
    /// Draws the target character on the paper: completed strokes, the highlighted current
    /// stroke, its start and end points, a direction arrow, and a simple stroke-order
    /// animation.
    ///
    /// Every position is derived from character-box coordinates via CharacterPlacement, so the
    /// guide rescales automatically whenever the PaperSurface dimensions change. Visuals are
    /// generated at runtime and flagged DontSave, so they never bloat the scene file.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class StrokeGuideRenderer : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] CharacterPlacement placement;
        [Tooltip("Optional. When present and playing, drives current-stroke highlighting.")]
        [SerializeField] TeachingController controller;
        [SerializeField] string previewGlyph = BuiltInCharacterLibrary.Yong;

        [Header("Appearance")]
        [SerializeField] float guideLiftMeters = 0.0008f;
        [Tooltip("Stroke line width as a fraction of the character box side.")]
        [SerializeField] float strokeWidthFraction = 0.045f;
        [Tooltip("Marker size as a fraction of the character box side.")]
        [SerializeField] float markerSizeFraction = 0.075f;
        [SerializeField] int smoothingSubdivisions = 6;
        [SerializeField] bool showUpcomingStrokes = true;

        [Header("Colours")]
        [SerializeField] Color completedColor = new Color(0.55f, 0.56f, 0.60f, 0.55f);
        [SerializeField] Color currentColor = new Color(0.15f, 0.62f, 1f, 1f);
        [SerializeField] Color upcomingColor = new Color(0.5f, 0.5f, 0.5f, 0.18f);
        [SerializeField] Color startColor = new Color(0.20f, 0.85f, 0.35f, 1f);
        [SerializeField] Color endColor = new Color(1f, 0.40f, 0.25f, 1f);
        [SerializeField] Color runnerColor = new Color(1f, 1f, 1f, 0.95f);

        [Header("Phase presentation")]
        [Tooltip("Alpha applied to the target stroke during Write, where guidance is reduced.")]
        [Range(0f, 1f)]
        [SerializeField] float writeGuideAlpha = 0.14f;

        [Tooltip("Keep start/end dots during Write so the task stays understandable.")]
        [SerializeField] bool showMarkersInWrite = true;

        [Tooltip("Animate the current stroke during Watch. Timing comes from TeachingController.")]
        [SerializeField] bool animateWatchStroke = true;

        [Header("Writing cell")]
        [Tooltip("Outline the character box. Gives the lab a visible reference for checking that " +
                 "the guidance is square with the real sheet, and shows where to write.")]
        [SerializeField] bool showCellOutline = true;

        [SerializeField] Color cellColor = new Color(0.35f, 0.75f, 1f, 0.30f);

        readonly ICharacterLibrary library = new BuiltInCharacterLibrary();
        readonly List<LineRenderer> strokeLines = new List<LineRenderer>();
        readonly List<Vector2[]> smoothedStrokes = new List<Vector2[]>();

        Transform container;
        LineRenderer startMarker, endMarker, runnerMarker, arrowMarker, cellOutline;
        Material lineMaterial;
        CharacterDefinition character;
        PaperSurface subscribedPaper;
        bool rebuildRequested = true;

        CharacterDefinition Character
        {
            get
            {
                if (controller != null && controller.Character != null) return controller.Character;
                if (character == null) library.TryGet(previewGlyph, out character);
                return character;
            }
        }

        int CurrentStrokeIndex => controller != null ? controller.CurrentStrokeIndex : 0;
        bool CharacterComplete => controller != null && controller.IsComplete;

        /// <summary>
        /// The phase to present. Without a controller (edit-mode preview) the whole glyph is
        /// shown as if tracing, so the Inspector stays useful.
        /// </summary>
        TeachingPhase Phase => controller != null ? controller.Phase : TeachingPhase.Trace;

        int CompletedStrokeCount =>
            controller != null ? controller.CompletedStrokeCount : 0;

        bool WatchRunning => Application.isPlaying && animateWatchStroke &&
                             controller != null && Phase == TeachingPhase.Watch;

        void OnEnable()
        {
            rebuildRequested = true;
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
            DestroyVisuals();
        }

        void OnValidate() => rebuildRequested = true;

        void Subscribe()
        {
            var paper = placement != null ? placement.Paper : null;
            if (paper != null)
            {
                paper.Changed += OnPaperChanged;
                subscribedPaper = paper;
            }
            if (controller != null) controller.Changed += OnTeachingChanged;
        }

        void Unsubscribe()
        {
            if (subscribedPaper != null)
            {
                subscribedPaper.Changed -= OnPaperChanged;
                subscribedPaper = null;
            }
            if (controller != null) controller.Changed -= OnTeachingChanged;
        }

        void OnPaperChanged(PaperSurface _) => rebuildRequested = true;

        void OnTeachingChanged(TeachingController _) => rebuildRequested = true;

        void Update()
        {
            if (subscribedPaper == null && placement != null && placement.Paper != null)
            {
                Unsubscribe();
                Subscribe();
                rebuildRequested = true;
            }

            if (rebuildRequested)
            {
                rebuildRequested = false;
                Rebuild();
            }

            // Only Watch animates, and it is driven by the controller's phase clock so the
            // demonstration and the state machine can never drift apart.
            if (WatchRunning) UpdateWatchAnimation();
        }

        // ---- construction ------------------------------------------------------------------

        Material LineMaterial
        {
            get
            {
                if (lineMaterial != null) return lineMaterial;
                // Sprites/Default honours LineRenderer vertex colours and works under URP.
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                lineMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                return lineMaterial;
            }
        }

        void EnsureContainer()
        {
            var paper = placement != null ? placement.Paper : null;
            if (paper == null) return;

            if (container == null)
            {
                var go = new GameObject("GuideVisuals (generated)")
                {
                    hideFlags = HideFlags.DontSave
                };
                container = go.transform;
            }

            if (container.parent != paper.transform)
                container.SetParent(paper.transform, false);

            container.localPosition = Vector3.zero;
            container.localRotation = Quaternion.identity;
            container.localScale = Vector3.one;
        }

        LineRenderer CreateLine(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(container, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.material = LineMaterial;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        void DestroyVisuals()
        {
            strokeLines.Clear();
            smoothedStrokes.Clear();
            startMarker = endMarker = runnerMarker = arrowMarker = cellOutline = null;

            if (container != null)
            {
                if (Application.isPlaying) Destroy(container.gameObject);
                else DestroyImmediate(container.gameObject);
                container = null;
            }

            if (lineMaterial != null)
            {
                if (Application.isPlaying) Destroy(lineMaterial);
                else DestroyImmediate(lineMaterial);
                lineMaterial = null;
            }
        }

        void Rebuild()
        {
            var paper = placement != null ? placement.Paper : null;
            var glyph = Character;
            if (paper == null || glyph == null) { DestroyVisuals(); return; }

            EnsureContainer();
            if (container == null) return;

            float side = placement.SideMeters;
            float strokeWidth = Mathf.Max(0.0005f, side * strokeWidthFraction);
            float markerWidth = Mathf.Max(0.0008f, side * markerSizeFraction);

            // Rebuild the smoothed geometry (character box -> paper-local metres).
            smoothedStrokes.Clear();
            for (int i = 0; i < glyph.StrokeCount; i++)
                smoothedStrokes.Add(Smooth(glyph.Strokes[i].Points, smoothingSubdivisions));

            while (strokeLines.Count < glyph.StrokeCount)
                strokeLines.Add(CreateLine($"Stroke {strokeLines.Count + 1}"));
            for (int i = glyph.StrokeCount; i < strokeLines.Count; i++)
                if (strokeLines[i] != null) strokeLines[i].gameObject.SetActive(false);

            int current = Mathf.Clamp(CurrentStrokeIndex, 0, Mathf.Max(0, glyph.StrokeCount - 1));
            bool complete = CharacterComplete;
            int completedCount = complete ? glyph.StrokeCount : CompletedStrokeCount;
            var phase = Phase;

            for (int i = 0; i < glyph.StrokeCount; i++)
            {
                var line = strokeLines[i];
                line.gameObject.SetActive(true);
                line.widthMultiplier = strokeWidth;

                bool isCompleted = i < completedCount;
                bool isCurrent = !complete && !isCompleted && i == current;

                Color color;
                if (isCompleted) color = completedColor;
                else if (isCurrent) color = CurrentStrokeColor(phase);
                else
                {
                    color = upcomingColor;
                    if (!showUpcomingStrokes) color.a = 0f;
                }

                line.startColor = color;
                line.endColor = color;

                // Watch starts from nothing and reveals; every other phase shows the full path.
                float fraction = isCurrent && WatchRunning ? controller.WatchProgress01 : 1f;
                SetPositions(line, smoothedStrokes[i], paper, fraction);
            }

            EnsureMarkers(markerWidth);
            UpdateMarkers(paper, current, complete, markerWidth);
            UpdateCellOutline(paper, strokeWidth);
        }

        /// <summary>
        /// A thin rectangle around the character box, in the same coordinate pipeline as the
        /// strokes. Because it is derived from CharacterPlacement rather than drawn at a fixed
        /// size, it is only square on the paper if the placement maths is right - which makes it
        /// a usable alignment check against the physical sheet, not just decoration.
        /// </summary>
        void UpdateCellOutline(PaperSurface paper, float strokeWidth)
        {
            if (!showCellOutline)
            {
                if (cellOutline != null) cellOutline.gameObject.SetActive(false);
                return;
            }

            if (cellOutline == null) cellOutline = CreateLine("Cell Outline");
            cellOutline.gameObject.SetActive(true);
            cellOutline.widthMultiplier = Mathf.Max(0.0003f, strokeWidth * 0.30f);
            cellOutline.startColor = cellColor;
            cellOutline.endColor = cellColor;

            // Character-box corners (0,0)..(1,1) pushed through the normal conversion.
            cellOutline.positionCount = 5;
            cellOutline.SetPosition(0, LocalPoint(paper, new Vector2(0f, 0f)));
            cellOutline.SetPosition(1, LocalPoint(paper, new Vector2(1f, 0f)));
            cellOutline.SetPosition(2, LocalPoint(paper, new Vector2(1f, 1f)));
            cellOutline.SetPosition(3, LocalPoint(paper, new Vector2(0f, 1f)));
            cellOutline.SetPosition(4, LocalPoint(paper, new Vector2(0f, 0f)));
        }

        /// <summary>
        /// Watch and Trace show the target strongly; Write fades it right down so the learner
        /// reproduces the stroke rather than following a line.
        /// </summary>
        Color CurrentStrokeColor(TeachingPhase phase)
        {
            if (phase != TeachingPhase.Write) return currentColor;
            var faded = currentColor;
            faded.a *= writeGuideAlpha;
            return faded;
        }

        void EnsureMarkers(float markerWidth)
        {
            if (startMarker == null) startMarker = CreateLine("Start Marker");
            if (endMarker == null) endMarker = CreateLine("End Marker");
            if (runnerMarker == null) runnerMarker = CreateLine("Direction Runner");
            if (arrowMarker == null) arrowMarker = CreateLine("Direction Arrow");

            startMarker.widthMultiplier = markerWidth;
            endMarker.widthMultiplier = markerWidth * 0.9f;
            runnerMarker.widthMultiplier = markerWidth * 0.8f;
            arrowMarker.widthMultiplier = markerWidth * 0.45f;
        }

        void UpdateMarkers(PaperSurface paper, int current, bool complete, float markerWidth)
        {
            var phase = Phase;
            bool onStroke = !complete && current >= 0 && current < smoothedStrokes.Count;

            // Write keeps only the start/end dots (if enabled); Complete shows nothing.
            bool showDots = onStroke && (phase != TeachingPhase.Write || showMarkersInWrite);
            bool showArrow = onStroke && phase != TeachingPhase.Write;
            bool showRunner = onStroke && WatchRunning;

            startMarker.gameObject.SetActive(showDots);
            endMarker.gameObject.SetActive(showDots);
            arrowMarker.gameObject.SetActive(showArrow);
            runnerMarker.gameObject.SetActive(showRunner);
            if (!onStroke) return;

            var path = smoothedStrokes[current];
            if (path.Length < 2) return;

            SetDot(startMarker, paper, path[0], startColor);
            SetDot(endMarker, paper, path[path.Length - 1], endColor);

            // Arrow head at the stroke end, opening backwards along the final direction.
            var tip = path[path.Length - 1];
            var before = path[Mathf.Max(0, path.Length - 4)];
            var dir = (tip - before);
            if (dir.sqrMagnitude < 1e-10f) dir = Vector2.up;
            dir.Normalize();
            var normal = new Vector2(-dir.y, dir.x);
            // Arrow sized in character-box units, converted like everything else.
            float armCharacter = 0.06f;
            var leftArm = tip - dir * armCharacter + normal * armCharacter * 0.6f;
            var rightArm = tip - dir * armCharacter - normal * armCharacter * 0.6f;

            arrowMarker.positionCount = 3;
            arrowMarker.SetPosition(0, LocalPoint(paper, leftArm));
            arrowMarker.SetPosition(1, LocalPoint(paper, tip));
            arrowMarker.SetPosition(2, LocalPoint(paper, rightArm));
            arrowMarker.startColor = endColor;
            arrowMarker.endColor = endColor;
        }

        /// <summary>
        /// Reveals the current stroke in step with the controller's Watch clock, and runs the
        /// direction dot along it. No independent timer, so the demo always matches the phase.
        /// </summary>
        void UpdateWatchAnimation()
        {
            int current = Mathf.Clamp(CurrentStrokeIndex, 0, Mathf.Max(0, smoothedStrokes.Count - 1));
            if (CharacterComplete || current >= smoothedStrokes.Count) return;
            if (current >= strokeLines.Count || strokeLines[current] == null) return;

            var paper = placement != null ? placement.Paper : null;
            if (paper == null) return;

            float t = controller.WatchProgress01;
            SetPositions(strokeLines[current], smoothedStrokes[current], paper, t);

            if (runnerMarker != null && runnerMarker.gameObject.activeSelf)
            {
                var point = SampleAlong(smoothedStrokes[current], t);
                SetDot(runnerMarker, paper, point, runnerColor);
            }
        }

        // ---- helpers -----------------------------------------------------------------------

        Vector3 LocalPoint(PaperSurface paper, Vector2 characterPoint) =>
            paper.NormalizedToLocal3(placement.CharacterToPaper(characterPoint), guideLiftMeters);

        void SetPositions(LineRenderer line, Vector2[] characterPath, PaperSurface paper, float fraction)
        {
            if (characterPath == null || characterPath.Length < 2)
            {
                line.positionCount = 0;
                return;
            }

            fraction = Mathf.Clamp01(fraction);
            if (fraction >= 1f)
            {
                line.positionCount = characterPath.Length;
                for (int i = 0; i < characterPath.Length; i++)
                    line.SetPosition(i, LocalPoint(paper, characterPath[i]));
                return;
            }

            // Reveal the first `fraction` of the path, ending on an interpolated point.
            float exact = fraction * (characterPath.Length - 1);
            int whole = Mathf.FloorToInt(exact);
            float frac = exact - whole;
            int count = Mathf.Max(2, whole + 2);

            line.positionCount = count;
            for (int i = 0; i < count - 1; i++)
                line.SetPosition(i, LocalPoint(paper, characterPath[Mathf.Min(i, characterPath.Length - 1)]));

            var a = characterPath[Mathf.Min(whole, characterPath.Length - 1)];
            var b = characterPath[Mathf.Min(whole + 1, characterPath.Length - 1)];
            line.SetPosition(count - 1, LocalPoint(paper, Vector2.Lerp(a, b, frac)));
        }

        void SetDot(LineRenderer line, PaperSurface paper, Vector2 characterPoint, Color color)
        {
            var p = LocalPoint(paper, characterPoint);
            line.positionCount = 2;
            // A zero-length line does not render; nudge the second point so the round caps
            // form a dot.
            line.SetPosition(0, p);
            line.SetPosition(1, p + new Vector3(0.0002f, 0f, 0f));
            line.startColor = color;
            line.endColor = color;
        }

        static Vector2 SampleAlong(Vector2[] path, float t)
        {
            if (path == null || path.Length == 0) return Vector2.zero;
            if (path.Length == 1) return path[0];
            float exact = Mathf.Clamp01(t) * (path.Length - 1);
            int whole = Mathf.FloorToInt(exact);
            float frac = exact - whole;
            var a = path[Mathf.Min(whole, path.Length - 1)];
            var b = path[Mathf.Min(whole + 1, path.Length - 1)];
            return Vector2.Lerp(a, b, frac);
        }

        /// <summary>Catmull-Rom subdivision so hand-authored polylines read as brush strokes.</summary>
        static Vector2[] Smooth(IReadOnlyList<Vector2> points, int subdivisions)
        {
            if (points == null || points.Count == 0) return new Vector2[0];
            if (points.Count < 3 || subdivisions <= 1)
            {
                var copy = new Vector2[points.Count];
                for (int i = 0; i < points.Count; i++) copy[i] = points[i];
                return copy;
            }

            var result = new List<Vector2>((points.Count - 1) * subdivisions + 1);
            for (int i = 0; i < points.Count - 1; i++)
            {
                var p0 = points[Mathf.Max(0, i - 1)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Mathf.Min(points.Count - 1, i + 2)];

                for (int s = 0; s < subdivisions; s++)
                {
                    float t = s / (float)subdivisions;
                    result.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            result.Add(points[points.Count - 1]);
            return result.ToArray();
        }

        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                           (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
