using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// One stroke: an ordered polyline in CHARACTER BOX coordinates,
    /// (0,0) bottom-left .. (1,1) top-right. No metres, no pixels, no paper aspect ratio.
    /// </summary>
    [Serializable]
    public sealed class StrokeDefinition
    {
        [SerializeField] string name;
        [SerializeField] Vector2[] points;

        public StrokeDefinition(string name, params Vector2[] points)
        {
            this.name = name;
            this.points = points ?? Array.Empty<Vector2>();
        }

        public string Name => name;
        public IReadOnlyList<Vector2> Points => points;
        public int PointCount => points == null ? 0 : points.Length;
        public Vector2 Start => points[0];
        public Vector2 End => points[points.Length - 1];
    }

    /// <summary>An ordered set of strokes making up one character.</summary>
    public sealed class CharacterDefinition
    {
        public CharacterDefinition(string glyph, string pinyin, string meaning,
            IReadOnlyList<StrokeDefinition> strokes)
        {
            Glyph = glyph;
            Pinyin = pinyin;
            Meaning = meaning;
            Strokes = strokes;
        }

        /// <summary>The hanzi itself, e.g. "木".</summary>
        public string Glyph { get; }

        /// <summary>Pinyin with tone marks, e.g. "mù".</summary>
        public string Pinyin { get; }

        /// <summary>Short English meaning, e.g. "wood".</summary>
        public string Meaning { get; }

        public IReadOnlyList<StrokeDefinition> Strokes { get; }
        public int StrokeCount => Strokes?.Count ?? 0;

        public override string ToString() => $"{Glyph} ({Pinyin}, {Meaning}) - {StrokeCount} strokes";
    }

    /// <summary>
    /// Source of character data. Adding characters means adding to a library, never touching
    /// the recorder, the evaluator, the teaching state machine or the renderers.
    /// </summary>
    public interface ICharacterLibrary
    {
        /// <summary>Glyphs in teaching order (simple first).</summary>
        IReadOnlyList<string> Glyphs { get; }

        int Count { get; }

        bool TryGet(string glyph, out CharacterDefinition character);

        /// <summary>Zero-based lookup used by the 1-5 development selector.</summary>
        bool TryGetAt(int index, out CharacterDefinition character);
    }

    /// <summary>
    /// Hand-authored prototype geometry for the course milestone.
    ///
    /// These paths are PROTOTYPE DEVELOPER GLYPHS: enough points, in the correct stroke order
    /// and with plausible stroke direction, for the characters to be recognizable and for the
    /// geometric evaluator to work. They are NOT calligraphic reference outlines and make no
    /// claim to model brush shape, pressure or proportion standards.
    ///
    /// All path definitions are confined to this file, so better data (a real glyph dataset)
    /// can replace them later without touching anything else in the system.
    ///
    /// Coordinates are character-box normalized: (0,0) bottom-left, (1,1) top-right, y up.
    /// </summary>
    public sealed class BuiltInCharacterLibrary : ICharacterLibrary
    {
        public const string Yi = "一";
        public const string Shi = "十";
        public const string Da = "大";
        public const string Mu = "木";
        public const string Yong = "永";

        readonly Dictionary<string, CharacterDefinition> characters =
            new Dictionary<string, CharacterDefinition>();
        readonly List<string> glyphs = new List<string>();

        public BuiltInCharacterLibrary()
        {
            // Teaching order: fewest strokes first.
            Add(CreateYi());
            Add(CreateShi());
            Add(CreateDa());
            Add(CreateMu());
            Add(CreateYong());
        }

        void Add(CharacterDefinition character)
        {
            characters[character.Glyph] = character;
            if (!glyphs.Contains(character.Glyph)) glyphs.Add(character.Glyph);
        }

        public IReadOnlyList<string> Glyphs => glyphs;
        public int Count => glyphs.Count;

        public bool TryGet(string glyph, out CharacterDefinition character) =>
            characters.TryGetValue(glyph ?? string.Empty, out character);

        public bool TryGetAt(int index, out CharacterDefinition character)
        {
            character = null;
            if (index < 0 || index >= glyphs.Count) return false;
            return characters.TryGetValue(glyphs[index], out character);
        }

        // ---- 一 yī "one" : 1 stroke -------------------------------------------------------

        static CharacterDefinition CreateYi() => new CharacterDefinition(Yi, "yī", "one",
            new[]
            {
                // 横 - left to right, with the slight rise a brush stroke naturally has.
                new StrokeDefinition("横 (héng)",
                    new Vector2(0.10f, 0.480f),
                    new Vector2(0.32f, 0.500f),
                    new Vector2(0.56f, 0.512f),
                    new Vector2(0.78f, 0.512f),
                    new Vector2(0.90f, 0.500f)),
            });

        // ---- 十 shí "ten" : 2 strokes -----------------------------------------------------

        static CharacterDefinition CreateShi() => new CharacterDefinition(Shi, "shí", "ten",
            new[]
            {
                new StrokeDefinition("横 (héng)",
                    new Vector2(0.10f, 0.560f),
                    new Vector2(0.35f, 0.572f),
                    new Vector2(0.62f, 0.576f),
                    new Vector2(0.90f, 0.565f)),

                new StrokeDefinition("竖 (shù)",
                    new Vector2(0.50f, 0.920f),
                    new Vector2(0.50f, 0.700f),
                    new Vector2(0.50f, 0.450f),
                    new Vector2(0.50f, 0.100f)),
            });

        // ---- 大 dà "big" : 3 strokes ------------------------------------------------------

        static CharacterDefinition CreateDa() => new CharacterDefinition(Da, "dà", "big",
            new[]
            {
                new StrokeDefinition("横 (héng)",
                    new Vector2(0.12f, 0.740f),
                    new Vector2(0.38f, 0.752f),
                    new Vector2(0.64f, 0.756f),
                    new Vector2(0.90f, 0.745f)),

                // 撇 - starts above the horizontal, crosses it, sweeps down-left.
                new StrokeDefinition("撇 (piě)",
                    new Vector2(0.52f, 0.930f),
                    new Vector2(0.50f, 0.780f),
                    new Vector2(0.44f, 0.580f),
                    new Vector2(0.32f, 0.340f),
                    new Vector2(0.16f, 0.120f)),

                // 捺 - from the crossing point, sweeping down-right.
                new StrokeDefinition("捺 (nà)",
                    new Vector2(0.52f, 0.730f),
                    new Vector2(0.62f, 0.550f),
                    new Vector2(0.73f, 0.360f),
                    new Vector2(0.86f, 0.120f)),
            });

        // ---- 木 mù "wood" : 4 strokes -----------------------------------------------------

        static CharacterDefinition CreateMu() => new CharacterDefinition(Mu, "mù", "wood",
            new[]
            {
                new StrokeDefinition("横 (héng)",
                    new Vector2(0.10f, 0.700f),
                    new Vector2(0.36f, 0.712f),
                    new Vector2(0.64f, 0.716f),
                    new Vector2(0.92f, 0.705f)),

                new StrokeDefinition("竖 (shù)",
                    new Vector2(0.51f, 0.900f),
                    new Vector2(0.51f, 0.660f),
                    new Vector2(0.51f, 0.380f),
                    new Vector2(0.51f, 0.080f)),

                new StrokeDefinition("撇 (piě)",
                    new Vector2(0.48f, 0.640f),
                    new Vector2(0.38f, 0.520f),
                    new Vector2(0.26f, 0.370f),
                    new Vector2(0.13f, 0.200f)),

                new StrokeDefinition("捺 (nà)",
                    new Vector2(0.54f, 0.640f),
                    new Vector2(0.64f, 0.520f),
                    new Vector2(0.76f, 0.370f),
                    new Vector2(0.89f, 0.200f)),
            });

        // ---- 永 yǒng "forever" : 5 strokes ------------------------------------------------

        static CharacterDefinition CreateYong() => new CharacterDefinition(Yong, "yǒng", "forever",
            new[]
            {
                new StrokeDefinition("点 (diǎn)",
                    new Vector2(0.50f, 0.970f),
                    new Vector2(0.52f, 0.920f),
                    new Vector2(0.55f, 0.870f)),

                new StrokeDefinition("横折 (héng zhé)",
                    new Vector2(0.24f, 0.780f),
                    new Vector2(0.33f, 0.800f),
                    new Vector2(0.42f, 0.810f),
                    new Vector2(0.49f, 0.800f),
                    new Vector2(0.50f, 0.750f),
                    new Vector2(0.50f, 0.700f)),

                new StrokeDefinition("竖钩 (shù gōu)",
                    new Vector2(0.50f, 0.800f),
                    new Vector2(0.50f, 0.640f),
                    new Vector2(0.50f, 0.480f),
                    new Vector2(0.50f, 0.320f),
                    new Vector2(0.50f, 0.220f),
                    new Vector2(0.45f, 0.180f),
                    new Vector2(0.38f, 0.200f)),

                new StrokeDefinition("撇 (piě)",
                    new Vector2(0.47f, 0.620f),
                    new Vector2(0.38f, 0.520f),
                    new Vector2(0.28f, 0.410f),
                    new Vector2(0.17f, 0.280f),
                    new Vector2(0.08f, 0.160f)),

                new StrokeDefinition("捺 (nà)",
                    new Vector2(0.53f, 0.600f),
                    new Vector2(0.62f, 0.500f),
                    new Vector2(0.72f, 0.390f),
                    new Vector2(0.82f, 0.270f),
                    new Vector2(0.92f, 0.170f)),
            });
    }
}
