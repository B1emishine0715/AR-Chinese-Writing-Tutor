using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// One stroke: an ordered polyline in CHARACTER BOX coordinates,
    /// (0,0) bottom-left .. (1,1) top-right. No metres anywhere.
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
        public CharacterDefinition(string glyph, string pinyin, IReadOnlyList<StrokeDefinition> strokes)
        {
            Glyph = glyph;
            Pinyin = pinyin;
            Strokes = strokes;
        }

        public string Glyph { get; }
        public string Pinyin { get; }
        public IReadOnlyList<StrokeDefinition> Strokes { get; }
        public int StrokeCount => Strokes?.Count ?? 0;
    }

    /// <summary>
    /// Source of character data. Adding characters means adding to a library, never touching
    /// the recorder, the evaluator or the teaching state machine.
    /// </summary>
    public interface ICharacterLibrary
    {
        IReadOnlyList<string> Glyphs { get; }
        bool TryGet(string glyph, out CharacterDefinition character);
    }

    /// <summary>
    /// Hand-authored development data. Only 永 for this milestone.
    ///
    /// The coordinates below are a deliberate APPROXIMATION of the standard five-stroke order
    /// (点 dot, 横折 horizontal-turn, 竖钩 vertical-hook, 撇 left-falling, 捺 right-falling),
    /// placed by hand so the glyph reads legibly at development scale. They are not
    /// calligraphically exact outlines and are expected to be replaced by proper glyph data
    /// later; nothing outside this file depends on how they were produced.
    /// </summary>
    public sealed class BuiltInCharacterLibrary : ICharacterLibrary
    {
        readonly Dictionary<string, CharacterDefinition> characters =
            new Dictionary<string, CharacterDefinition>();
        readonly List<string> glyphs = new List<string>();

        public BuiltInCharacterLibrary()
        {
            Add(CreateYong());
        }

        void Add(CharacterDefinition character)
        {
            characters[character.Glyph] = character;
            if (!glyphs.Contains(character.Glyph)) glyphs.Add(character.Glyph);
        }

        public IReadOnlyList<string> Glyphs => glyphs;

        public bool TryGet(string glyph, out CharacterDefinition character) =>
            characters.TryGetValue(glyph ?? string.Empty, out character);

        public const string Yong = "永";

        static CharacterDefinition CreateYong()
        {
            var strokes = new[]
            {
                // 1. 点 - the dot on top, drawn downward to the right.
                new StrokeDefinition("点 (diǎn)",
                    new Vector2(0.50f, 0.97f),
                    new Vector2(0.52f, 0.92f),
                    new Vector2(0.55f, 0.87f)),

                // 2. 横折 - horizontal to the right, then turning down.
                new StrokeDefinition("横折 (héng zhé)",
                    new Vector2(0.24f, 0.78f),
                    new Vector2(0.33f, 0.80f),
                    new Vector2(0.42f, 0.81f),
                    new Vector2(0.49f, 0.80f),
                    new Vector2(0.50f, 0.75f),
                    new Vector2(0.50f, 0.70f)),

                // 3. 竖钩 - the long central vertical, hooking left at the foot.
                new StrokeDefinition("竖钩 (shù gōu)",
                    new Vector2(0.50f, 0.80f),
                    new Vector2(0.50f, 0.64f),
                    new Vector2(0.50f, 0.48f),
                    new Vector2(0.50f, 0.32f),
                    new Vector2(0.50f, 0.22f),
                    new Vector2(0.45f, 0.18f),
                    new Vector2(0.38f, 0.20f)),

                // 4. 撇 - left-falling sweep.
                new StrokeDefinition("撇 (piě)",
                    new Vector2(0.47f, 0.62f),
                    new Vector2(0.38f, 0.52f),
                    new Vector2(0.28f, 0.41f),
                    new Vector2(0.17f, 0.28f),
                    new Vector2(0.08f, 0.16f)),

                // 5. 捺 - right-falling sweep.
                new StrokeDefinition("捺 (nà)",
                    new Vector2(0.53f, 0.60f),
                    new Vector2(0.62f, 0.50f),
                    new Vector2(0.72f, 0.39f),
                    new Vector2(0.82f, 0.27f),
                    new Vector2(0.92f, 0.17f)),
            };

            return new CharacterDefinition(Yong, "yǒng", strokes);
        }
    }
}
