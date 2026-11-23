using System.Collections.Generic;
using System.Text;
using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>
    /// Colours for the learner UI: rice-paper cards, ink text, a vermilion seal accent and
    /// one colour per teaching phase. Light cards were chosen because they stay legible over
    /// passthrough in a normally lit room.
    /// </summary>
    public static class UiPalette
    {
        public static readonly Color Paper = Hex(0xFFF8EC);
        public static readonly Color Card = Hex(0xFFFFFF);
        public static readonly Color Ink = Hex(0x2B2B33);
        public static readonly Color InkSoft = Hex(0x6E6E7A);
        public static readonly Color Line = Hex(0xE6DCCB);
        public static readonly Color Vermilion = Hex(0xD9412B);
        public static readonly Color Jade = Hex(0x2E9E6E);
        public static readonly Color Sky = Hex(0x2F80D9);
        public static readonly Color Amber = Hex(0xE8961C);
        public static readonly Color Gold = Hex(0xF5B92E);
        public static readonly Color Rose = Hex(0xE0607E);
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.22f);
        public static readonly Color Muted = Hex(0xCFC8BC);

        public static Color Hex(int rgb, float alpha = 1f) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

        public static Color ForTone(CoachTone tone)
        {
            switch (tone)
            {
                case CoachTone.Watch: return Sky;
                case CoachTone.Trace: return Jade;
                case CoachTone.Write: return Vermilion;
                case CoachTone.Success: return Jade;
                case CoachTone.Retry: return Amber;
                case CoachTone.Celebrate: return Gold;
                case CoachTone.Warning: return Vermilion;
                default: return InkSoft;
            }
        }

        public static Color ForPhase(TeachingPhase phase)
        {
            switch (phase)
            {
                case TeachingPhase.Watch: return Sky;
                case TeachingPhase.Trace: return Jade;
                case TeachingPhase.Write: return Vermilion;
                default: return Gold;
            }
        }

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
    }

    /// <summary>
    /// Procedurally generated sprites (rounded panel, circle, ring, star), so the UI needs no
    /// imported art and no editor-only built-in resources.
    /// </summary>
    public static class UiSprites
    {
        const int Size = 64;
        static Sprite rounded, circle, ring, star;

        /// <summary>9-sliced rounded rectangle; corner radius = 24 canvas units at multiplier 1.</summary>
        public static Sprite Rounded => rounded != null ? rounded : rounded = Build("ARCWT Rounded", RoundedAlpha, 24);
        public static Sprite Circle => circle != null ? circle : circle = Build("ARCWT Circle", CircleAlpha, 0);
        public static Sprite Ring => ring != null ? ring : ring = Build("ARCWT Ring", RingAlpha, 0);
        public static Sprite Star => star != null ? star : star = Build("ARCWT Star", StarAlpha, 0);

        delegate float AlphaAt(float x, float y);

        static Sprite Build(string name, AlphaAt alpha, int border)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f)) * 255f);
                pixels[y * Size + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        static float RoundedAlpha(float x, float y)
        {
            const float r = 24f;
            float dx = Mathf.Max(r - x, x - (Size - r), 0f);
            float dy = Mathf.Max(r - y, y - (Size - r), 0f);
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            return r - d + 0.5f;
        }

        static float CircleAlpha(float x, float y)
        {
            float c = Size * 0.5f;
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
            return c - 1f - d + 0.5f;
        }

        static float RingAlpha(float x, float y)
        {
            float c = Size * 0.5f;
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
            float outer = c - 1f - d + 0.5f;
            float inner = d - (c - 9f) + 0.5f;
            return Mathf.Min(outer, inner);
        }

        static float StarAlpha(float x, float y)
        {
            // Supersampled point-in-polygon for a five-pointed star.
            var poly = StarPolygon(Size * 0.5f, Size * 0.5f, Size * 0.48f, Size * 0.2f);
            int inside = 0;
            for (int sy = 0; sy < 4; sy++)
            for (int sx = 0; sx < 4; sx++)
                if (Contains(poly, x - 0.5f + (sx + 0.5f) / 4f, y - 0.5f + (sy + 0.5f) / 4f)) inside++;
            return inside / 16f;
        }

        static Vector2[] StarPolygon(float cx, float cy, float outer, float inner)
        {
            var points = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float r = (i % 2 == 0) ? outer : inner;
                points[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return points;
        }

        static bool Contains(Vector2[] poly, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > y) != (poly[j].y > y) &&
                    x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }
    }

    /// <summary>
    /// Rasterises polylines (pictograms, character medians) into small anti-aliased textures.
    ///
    /// The headset font is not guaranteed to contain hanzi, so every character the learner must
    /// SEE is drawn from the same stroke data the evaluator uses, never typed as text.
    /// Work is bounded per segment (only pixels near a segment are visited) and cached by key.
    /// </summary>
    public static class StrokeArt
    {
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        /// <summary>Picture-lesson line art in the lesson's accent colour.</summary>
        public static Texture2D Pictogram(LessonDefinition lesson, int size = 192)
        {
            if (lesson == null) return null;
            string key = $"pic:{lesson.Id}:{size}";
            if (cache.TryGetValue(key, out var hit) && hit != null) return hit;
            var colors = new Color[lesson.Picture.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = lesson.Accent;
            var tex = Render(lesson.Picture, colors, size, 0.032f, 0.06f, key);
            cache[key] = tex;
            return tex;
        }

        /// <summary>
        /// The character drawn from its medians. Strokes before <paramref name="completed"/> are
        /// ink, the current one is highlighted and the rest are pale, so the picture card fills in
        /// as the learner progresses. Pass completed = StrokeCount for the finished character.
        /// </summary>
        public static Texture2D Glyph(CharacterDefinition character, int completed, int size = 192,
            bool highlightCurrent = true)
        {
            if (character == null) return null;
            completed = Mathf.Clamp(completed, 0, character.StrokeCount);
            string key = $"glyph:{character.Glyph}:{completed}:{highlightCurrent}:{size}";
            if (cache.TryGetValue(key, out var hit) && hit != null) return hit;

            var lines = new List<IReadOnlyList<Vector2>>();
            var colors = new Color[character.StrokeCount];
            for (int i = 0; i < character.StrokeCount; i++)
            {
                lines.Add(character.Strokes[i].Points);
                colors[i] = i < completed ? UiPalette.Ink
                    : i == completed && highlightCurrent ? UiPalette.Vermilion
                    : UiPalette.Muted;
            }
            var tex = Render(lines, colors, size, 0.065f, 0.08f, key);
            cache[key] = tex;
            return tex;
        }

        /// <summary>Generic rasteriser: polylines in (0,0)-(1,1), y up; width as a fraction of size.</summary>
        public static Texture2D Render<T>(IReadOnlyList<T> lines, IReadOnlyList<Color> colors, int size,
            float widthFraction, float padding, string name) where T : IReadOnlyList<Vector2>
        {
            var coverage = new float[size * size];
            var owner = new int[size * size];
            for (int i = 0; i < owner.Length; i++) owner[i] = -1;

            float half = Mathf.Max(0.75f, widthFraction * size * 0.5f);
            float inner = size * (1f - 2f * padding);
            float offset = size * padding;

            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                if (line == null) continue;
                for (int s = 0; s + 1 < line.Count || (line.Count == 1 && s == 0); s++)
                {
                    Vector2 a = line[s] * inner + Vector2.one * offset;
                    Vector2 b = (line.Count == 1 ? line[s] : line[s + 1]) * inner + Vector2.one * offset;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - half - 1));
                    int x1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + half + 1));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - half - 1));
                    int y1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + half + 1));
                    Vector2 ab = b - a;
                    float len2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                        float d = Vector2.Distance(p, a + ab * t);
                        float c = Mathf.Clamp01(half - d + 0.5f);
                        int idx = y * size + x;
                        // Later strokes paint over earlier ones where they overlap.
                        if (c > 0f && (c >= coverage[idx] || li > owner[idx]))
                        {
                            coverage[idx] = Mathf.Max(coverage[idx], c);
                            owner[idx] = li;
                        }
                    }
                }
            }

            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (owner[i] < 0) { pixels[i] = new Color32(0, 0, 0, 0); continue; }
                Color c = colors != null && owner[i] < colors.Count ? colors[owner[i]] : UiPalette.Ink;
                c.a *= coverage[i];
                pixels[i] = c;
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }

    /// <summary>Builders for runtime uGUI hierarchies. Everything is DontSave.</summary>
    public static class Ui
    {
        static Font font;

        public static Font Font
        {
            get
            {
                // Unity's built-in runtime font ships with every build; no asset import required.
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        /// <summary>A world-space canvas of <paramref name="widthUnits"/> x <paramref name="heightUnits"/>.</summary>
        public static RectTransform Canvas(string name, float widthUnits, float heightUnits, int sortingOrder = 90)
        {
            var go = new GameObject(name, typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
            var canvas = go.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = sortingOrder;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(widthUnits, heightUnits);
            return rect;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var go = new GameObject(name, typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        /// <summary>Fixed-size rect centred on an anchor point.</summary>
        public static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            Vector2? pivot = null)
        {
            var rect = Rect(parent, name, anchor, anchor);
            rect.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Fill(Transform parent, string name, float padding = 0f) =>
            Rect(parent, name, Vector2.zero, Vector2.one, new Vector2(padding, padding), new Vector2(-padding, -padding));

        public static Image Image(RectTransform rect, Color color, Sprite sprite = null, float cornerScale = 1f)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (sprite != null)
            {
                image.sprite = sprite;
                if (sprite.border.sqrMagnitude > 0f)
                {
                    image.type = UnityEngine.UI.Image.Type.Sliced;
                    // Smaller multiplier = larger corners.
                    image.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.05f, cornerScale);
                }
                else image.preserveAspect = true;
            }
            return image;
        }

        public static Image Panel(RectTransform rect, Color color, float cornerScale = 1f) =>
            Image(rect, color, UiSprites.Rounded, cornerScale);

        public static RawImage Raw(RectTransform rect, Texture texture = null)
        {
            var raw = rect.gameObject.AddComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            return raw;
        }

        public static Text Text(RectTransform rect, string text, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var label = rect.gameObject.AddComponent<Text>();
            label.font = Font;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = true;
            label.raycastTarget = false;
            label.text = TextSafety.Safe(text);
            return label;
        }

        /// <summary>Set text through the font-safety filter.</summary>
        public static void Set(Text label, string text)
        {
            if (label == null) return;
            string safe = TextSafety.Safe(text);
            if (label.text != safe) label.text = safe;
        }

        /// <summary>
        /// Rounded button with a soft drop shadow. <paramref name="fill"/> brightens on hover;
        /// the label is returned so callers can change it later.
        /// </summary>
        public static SpatialButton Button(RectTransform parent, string name, Vector2 anchor, Vector2 position,
            Vector2 size, string label, Color fill, Color textColor, int fontSize, System.Action onClick,
            out Text text)
        {
            var root = Box(parent, name, anchor, position, size);
            var shadow = Rect(root, "Shadow", Vector2.zero, Vector2.one, new Vector2(2f, -6f), new Vector2(2f, -6f));
            Panel(shadow, UiPalette.Shadow, 0.8f);
            var face = Fill(root, "Face");
            var bg = Panel(face, fill, 0.8f);
            text = Text(Fill(face, "Label", 8f), label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);

            var button = root.gameObject.AddComponent<SpatialButton>();
            button.Background = bg;
            button.Normal = fill;
            button.Hover = Color.Lerp(fill, Color.white, fill.grayscale > 0.85f ? 0f : 0.18f);
            if (fill.grayscale > 0.85f) button.Hover = UiPalette.Hex(0xFFF1D6);
            button.OnClick = onClick;
            return button;
        }

        /// <summary>Coloured rounded label (phase pill, badges).</summary>
        public static Text Pill(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            string label, Color fill, Color textColor, int fontSize, out Image background)
        {
            var root = Box(parent, name, anchor, position, size);
            background = Panel(root, fill, 0.7f);
            return Text(Fill(root, "Label", 6f), label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        /// <summary>A panel with a drop shadow, filling <paramref name="rect"/>.</summary>
        public static Image Card(RectTransform rect, Color color, float cornerScale = 1f)
        {
            var shadow = Rect(rect, "Shadow", Vector2.zero, Vector2.one, new Vector2(4f, -10f), new Vector2(4f, -10f));
            Panel(shadow, UiPalette.Shadow, cornerScale);
            return Panel(Fill(rect, "Face"), color, cornerScale);
        }

        public static void SetActive(Component c, bool active)
        {
            if (c != null && c.gameObject.activeSelf != active) c.gameObject.SetActive(active);
        }

        /// <summary>Destroy a generated hierarchy in play or edit mode.</summary>
        public static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }

    /// <summary>
    /// Keeps text legible when the runtime font lacks a character: pinyin diacritics fold to
    /// plain letters and unrenderable hanzi are dropped (the hanzi the learner needs are drawn
    /// as textures anyway). <c>Font.HasCharacter</c> is optimistic for dynamic fonts, so this
    /// is a best effort, not a guarantee.
    /// </summary>
    public static class TextSafety
    {
        static readonly Dictionary<char, bool> known = new Dictionary<char, bool>();

        public static bool CanRender(char c)
        {
            if (c < 128 || char.IsWhiteSpace(c)) return true;
            if (known.TryGetValue(c, out bool ok)) return ok;
            var f = Ui.Font;
            ok = f != null && f.HasCharacter(c);
            known[c] = ok;
            return ok;
        }

        public static bool CanRender(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            foreach (char c in text)
                if (!CanRender(c)) return false;
            return true;
        }

        public static string Safe(string text)
        {
            if (string.IsNullOrEmpty(text) || CanRender(text)) return text ?? string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (CanRender(c)) { sb.Append(c); continue; }
                string folded = Fold(c);
                if (folded != null) sb.Append(folded);
            }
            return sb.ToString().Replace("  ", " ");
        }

        static string Fold(char c)
        {
            try
            {
                string decomposed = c.ToString().Normalize(NormalizationForm.FormD);
                var sb = new StringBuilder();
                foreach (char d in decomposed)
                    if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(d) !=
                        System.Globalization.UnicodeCategory.NonSpacingMark && CanRender(d))
                        sb.Append(d);
                return sb.Length > 0 ? sb.ToString() : null;
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }

    /// <summary>Small easing helpers for playful but short animations.</summary>
    public static class Ease
    {
        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        public static float OutCubic(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);

        /// <summary>Frame-rate independent exponential approach.</summary>
        public static float Approach(float current, float target, float sharpness, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
    }
}
